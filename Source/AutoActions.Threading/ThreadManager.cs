using System;
using System.Collections.Generic;
using System.Linq;
using Microsoft.Win32;

namespace AutoActions.Threading
{
    public class ThreadManager : IDisposable
    {

        public event EventHandler<string> NewLog;
        public DateTime _lastWakeup = DateTime.MinValue;
        public bool IsActive { get; private set; } = false;

        readonly object _lockThreadAcces = new object();
        private bool _disposed;

        readonly List<IManagedThread> _managedThreds = new List<IManagedThread>();

        internal List<IManagedThread> ManagedThreds
        {
            get
            {
                lock (_lockThreadAcces)
                    return _managedThreds.ToList();
            }
        }

        public ThreadManager()
        {
            SystemEvents.PowerModeChanged += SystemEvents_PowerModeChanged;
        }

        private void SystemEvents_PowerModeChanged(object sender, PowerModeChangedEventArgs e)
        {
            if (e.Mode == PowerModes.Suspend)
                Sleep();
            else if (e.Mode == PowerModes.Resume)
                WakeUp();
        }

        private void WakeUp()
        {
            List<IManagedThread> threads = null;
            lock (_lockThreadAcces)
            {
                _lastWakeup = DateTime.Now;
                if (IsActive)
                    threads = _managedThreds.ToList();
            }
            NewLog?.Invoke(this, "Waking up...");
            if (threads != null)
                InternalStartThreads(threads);
        }

        private void Sleep()
        {
            List<IManagedThread> threads;
            lock (_lockThreadAcces)
            {
                threads = _managedThreds.ToList();
            }
            NewLog?.Invoke(this, "Going to sleep...");
            InternalStopThreads(threads);
        }

        public void Add(IManagedThread thread)
        {
            if (thread == null)
                throw new ArgumentNullException(nameof(thread));
            lock (_lockThreadAcces)
            {
                if (!_managedThreds.Contains(thread))
                    _managedThreds.Add(thread);
            }
        }

        public void Remove(IManagedThread thread)
        {
            if (thread == null)
                throw new ArgumentNullException(nameof(thread));
            lock (_lockThreadAcces)
            {
                if (!_managedThreds.Remove(thread))
                    throw new Exception("Couldn't remove thread.");
            }
        }


        public void StartThreads()
        {
            while (true)
            {
                DateTime lastWakeup;
                lock (_lockThreadAcces)
                    lastWakeup = _lastWakeup;
                if ((DateTime.Now - lastWakeup).TotalSeconds > 10)
                    break;
                System.Threading.Thread.Sleep(100);
            }
            List<IManagedThread> threads;
            lock (_lockThreadAcces)
            {
                if (IsActive)
                    return;
                IsActive = true;
                threads = _managedThreds.ToList();
            }
            NewLog?.Invoke(this, "Starting threads...");
            InternalStartThreads(threads);
            NewLog?.Invoke(this, "Threads started.");
        }

        private void InternalStartThreads(List<IManagedThread> threads)
        {
            foreach (IManagedThread thread in threads)
                if (!thread.ManagedThreadIsActive)
                    thread.StartManagedThread();
        }

        public void StopThreads()
        {
            List<IManagedThread> threads;
            lock (_lockThreadAcces)
            {
                if (!IsActive)
                    return;
                IsActive = false;
                threads = _managedThreds.ToList();
            }
            InternalStopThreads(threads);
        }

        private void InternalStopThreads(List<IManagedThread> threads)
        {
            NewLog?.Invoke(this, "Stopping threads...");

            foreach (IManagedThread thread in threads)
                if (thread.ManagedThreadIsActive)
                    thread.StopManagedThread();
            NewLog?.Invoke(this, "Threads stopped.");
        }

        public void Dispose()
        {
            if (_disposed)
                return;
            _disposed = true;
            SystemEvents.PowerModeChanged -= SystemEvents_PowerModeChanged;
            StopThreads();
        }
    }
}
