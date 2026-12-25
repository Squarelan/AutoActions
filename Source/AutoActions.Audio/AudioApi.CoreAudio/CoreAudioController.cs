using System;
using System.Collections.Generic;
using System.Linq;
using System.Linq.Expressions;
using System.Threading;
using System.Threading.Tasks;
using AudioSwitcher.AudioApi.CoreAudio.Interfaces;
using AudioSwitcher.AudioApi.CoreAudio.Threading;

namespace AudioSwitcher.AudioApi.CoreAudio
{
    /// <summary>
    ///     Enumerates Windows System Devices.
    ///     Stores the current devices in memory to avoid calling the COM library when not required
    /// </summary>
    public sealed class CoreAudioController : AudioController<CoreAudioDevice>, ISystemAudioEventClient
    {
        private readonly ReaderWriterLockSlim _lock = new ReaderWriterLockSlim();

        private IMMDeviceEnumerator _innerEnumerator;
        private HashSet<CoreAudioDevice> _deviceCache = new HashSet<CoreAudioDevice>();

        public CoreAudioController()
        {
            ComThread.Invoke(() =>
            {
                // ReSharper disable once SuspiciousTypeConversion.Global
                _innerEnumerator = new MMDeviceEnumeratorComObject() as IMMDeviceEnumerator;

                if (_innerEnumerator == null)
                    return;

                _notificationClient = new MMNotificationClient(this);
                _innerEnumerator.RegisterEndpointNotificationCallback(_notificationClient);
            });

            RefreshSystemDevices();
        }

        ~CoreAudioController()
        {
            Dispose(false);
        }

        private int _disposed;

        protected override void Dispose(bool disposing)
        {
            if (Interlocked.Exchange(ref _disposed, 1) != 0)
                return;

            var enumerator = _innerEnumerator;
            var client = _notificationClient;
            _innerEnumerator = null;
            _notificationClient = null;
            if (enumerator != null)
            {
                ComThread.BeginInvoke(() =>
                {
                    try
                    {
                        if (client != null)
                            enumerator.UnregisterEndpointNotificationCallback(client);
                    }
                    catch { }
                });
            }

            List<CoreAudioDevice> cached = null;
            var lockAcquired = _lock.AcquireWriteLockNonReEntrant();
            try
            {
                if (_deviceCache != null)
                {
                    cached = _deviceCache.ToList();
                    _deviceCache.Clear();
                }
            }
            finally
            {
                if (lockAcquired)
                    _lock.ExitWriteLock();
            }

            if (cached != null)
            {
                foreach (var device in cached)
                {
                    try { device.Dispose(); }
                    catch { }
                }
            }

            GC.SuppressFinalize(this);
        }

        public override CoreAudioDevice GetDevice(Guid id, DeviceState state)
        {
            var acquiredLock = _lock.AcquireReadLockNonReEntrant();

            try
            {
                return _deviceCache.FirstOrDefault(x => x.Id == id && state.HasFlag(x.State));
            }
            finally
            {
                if (acquiredLock)
                    _lock.ExitReadLock();
            }
        }

        private CoreAudioDevice GetDevice(string realId)
        {
            var acquiredLock = _lock.AcquireReadLockNonReEntrant();

            try
            {
                return _deviceCache.FirstOrDefault(x => String.Equals(x.RealId, realId, StringComparison.InvariantCultureIgnoreCase));
            }
            finally
            {
                if (acquiredLock)
                    _lock.ExitReadLock();
            }
        }

        private void RefreshSystemDevices()
        {
            ComThread.Invoke(() =>
            {
                _deviceCache = new HashSet<CoreAudioDevice>();
                IMMDeviceCollection collection;
                _innerEnumerator.EnumAudioEndpoints(EDataFlow.All, EDeviceState.All, out collection);

                using (var coll = new MMDeviceCollection(collection))
                {
                    foreach (var mDev in coll)
                        CacheDevice(mDev);
                }
            });
        }

        private CoreAudioDevice GetOrAddDeviceFromRealId(string deviceId)
        {
            //This pre-check here may prevent more com objects from being created
            var device = GetDevice(deviceId);
            if (device != null)
                return device;

            return ComThread.Invoke(() =>
            {
                IMMDevice mDevice;
                _innerEnumerator.GetDevice(deviceId, out mDevice);

                if (mDevice == null)
                    return null;

                return CacheDevice(mDevice);
            });
        }

        private IEnumerable<CoreAudioDevice> RemoveFromRealId(string deviceId)
        {
            var lockAcquired = _lock.AcquireWriteLockNonReEntrant();
            try
            {
                var devicesToRemove =
                    _deviceCache.Where(x => String.Equals(x.RealId, deviceId, StringComparison.InvariantCultureIgnoreCase)).ToList();

                _deviceCache.RemoveWhere(x => String.Equals(x.RealId, deviceId, StringComparison.InvariantCultureIgnoreCase));

                return devicesToRemove;
            }
            finally
            {
                if (lockAcquired)
                    _lock.ExitWriteLock();
            }
        }

        private CoreAudioDevice CacheDevice(IMMDevice mDevice)
        {
            if (!DeviceIsValid(mDevice))
                return null;

            string id;
            mDevice.GetId(out id);
            var device = GetDevice(id);

            if (device != null)
                return device;

            var lockAcquired = _lock.AcquireWriteLockNonReEntrant();

            try
            {
                device = _deviceCache.FirstOrDefault(x => String.Equals(x.RealId, id, StringComparison.InvariantCultureIgnoreCase));
                if (device != null)
                    return device;

                device = new CoreAudioDevice(mDevice, this);
                _deviceCache.Add(device);

                return device;
            }
            finally
            {
                if (lockAcquired)
                    _lock.ExitWriteLock();
            }
        }

        private static bool DeviceIsValid(IMMDevice device)
        {
            try
            {
                string id;
                EDeviceState state;
                device.GetId(out id);
                device.GetState(out state);

                return true;
            }
            catch
            {
                return false;
            }
        }

        private void RaiseAudioDeviceChanged(DeviceChangedEventArgs e)
        {
            OnAudioDeviceChanged(this, e);
        }

        public override bool SetDefaultDevice(CoreAudioDevice dev)
        {
            if (dev == null)
                return false;

            var oldDefault = dev.IsPlaybackDevice ? DefaultPlaybackDevice : DefaultCaptureDevice;

            try
            {
                PolicyConfig.SetDefaultEndpoint(dev.RealId, ERole.Console);
                PolicyConfig.SetDefaultEndpoint(dev.RealId, ERole.Multimedia);
                return dev.IsDefaultDevice;
            }
            catch
            {
                return false;
            }
            finally
            {
                //Raise the default changed event on the old device
                if (oldDefault != null && !oldDefault.IsDefaultDevice)
                    RaiseAudioDeviceChanged(new DefaultDeviceChangedEventArgs(oldDefault));
            }
        }

        public override bool SetDefaultCommunicationsDevice(CoreAudioDevice dev)
        {
            if (dev == null)
                return false;

            var oldDefault = dev.IsPlaybackDevice ? DefaultPlaybackCommunicationsDevice : DefaultCaptureCommunicationsDevice;

            try
            {
                PolicyConfig.SetDefaultEndpoint(dev.RealId, ERole.Communications);

                return dev.IsDefaultCommunicationsDevice;
            }
            catch
            {
                return false;
            }
            finally
            {
                //Raise the default changed event on the old device
                if (oldDefault != null && !oldDefault.IsDefaultCommunicationsDevice)
                    RaiseAudioDeviceChanged(new DefaultDeviceChangedEventArgs(oldDefault, true));
            }
        }

        public override CoreAudioDevice GetDefaultDevice(DeviceType deviceType, Role role)
        {
            var enumerator = _innerEnumerator;
            if (enumerator == null)
                return null;

            string devId = ComThread.Invoke(() =>
            {
                IMMDevice dev = null;
                try
                {
                    int hr = enumerator.GetDefaultAudioEndpoint(deviceType.AsEDataFlow(), role.AsERole(), out dev);
                    if (hr != 0 || dev == null)
                        return null;
                    dev.GetId(out string id);
                    return id;
                }
                catch
                {
                    return null;
                }
                finally
                {
                    if (dev != null && System.Runtime.InteropServices.Marshal.IsComObject(dev))
                        System.Runtime.InteropServices.Marshal.ReleaseComObject(dev);
                }
            });

            if (String.IsNullOrEmpty(devId))
                return null;

            return GetDevice(devId);
        }

        public override IEnumerable<CoreAudioDevice> GetDevices(DeviceType deviceType, DeviceState state)
        {
            var acquiredLock = _lock.AcquireReadLockNonReEntrant();

            try
            {
                return _deviceCache.Where(x =>
                    (x.DeviceType == deviceType || deviceType == DeviceType.All)
                    && state.HasFlag(x.State)).ToList();
            }
            finally
            {
                if (acquiredLock)
                    _lock.ExitReadLock();
            }
        }

        private MMNotificationClient _notificationClient;

        void ISystemAudioEventClient.OnDeviceStateChanged(string deviceId, EDeviceState newState)
        {
            var dev = GetOrAddDeviceFromRealId(deviceId);

            if (dev != null)
                RaiseAudioDeviceChanged(new DeviceStateChangedEventArgs(dev, newState.AsDeviceState()));
        }

        void ISystemAudioEventClient.OnDeviceAdded(string deviceId)
        {
            var dev = GetOrAddDeviceFromRealId(deviceId);

            if (dev != null)
                RaiseAudioDeviceChanged(new DeviceAddedEventArgs(dev));
        }

        void ISystemAudioEventClient.OnDeviceRemoved(string deviceId)
        {
            var devicesRemoved = RemoveFromRealId(deviceId);

            foreach (var dev in devicesRemoved)
            {
                RaiseAudioDeviceChanged(new DeviceRemovedEventArgs(dev));
                dev.Dispose();
            }
        }

        void ISystemAudioEventClient.OnDefaultDeviceChanged(EDataFlow flow, ERole role, string deviceId)
        {
            //Ignore multimedia, it seems to fire a console event anyway
            if (role == ERole.Multimedia)
                return;

            var dev = GetOrAddDeviceFromRealId(deviceId);

            if (dev == null)
                return;

            Task.Factory.StartNew(() =>
            {
                RaiseAudioDeviceChanged(new DefaultDeviceChangedEventArgs(dev, role == ERole.Communications));
            });
        }

        private static readonly Dictionary<PropertyKey, Expression<Func<IDevice, object>>> PropertykeyToLambdaMap = new Dictionary<PropertyKey, Expression<Func<IDevice, object>>>
        {
            {PropertyKeys.PKEY_DEVICE_INTERFACE_FRIENDLY_NAME, x => x.InterfaceName},
            {PropertyKeys.PKEY_DEVICE_DESCRIPTION, x => x.Name},
            {PropertyKeys.PKEY_DEVICE_FRIENDLY_NAME, x => x.FullName},
            {PropertyKeys.PKEY_DEVICE_ICON, x => x.Icon},
        };

        void ISystemAudioEventClient.OnPropertyValueChanged(string deviceId, PropertyKey key)
        {
            var dev = GetOrAddDeviceFromRealId(deviceId);

            if(dev == null)
                return;

            if (PropertykeyToLambdaMap.ContainsKey(key))
            {
                RaiseAudioDeviceChanged(DevicePropertyChangedEventArgs.FromExpression(dev, PropertykeyToLambdaMap[key]));
                return;
            }

            //Unknown property changed
            RaiseAudioDeviceChanged(new DevicePropertyChangedEventArgs(dev));
        }

    }
}