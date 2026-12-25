using System;

namespace AudioSwitcher.AudioApi.Sandbox
{
    public class SandboxDevice : Device
    {
        public DeviceType type;
        public string interfaceName;
        public DeviceIcon icon;
        public Guid id;
        public bool isMuted;
        public string name;
        public DeviceState state;
        public string fullName;

        public SandboxDevice(IAudioController controller)
            : base(controller)
        {
        }

        public override Guid Id
        {
            get { return id; }
        }

        public override string InterfaceName
        {
            get { return interfaceName; }
        }

        public override string Name
        {
            get { return name; }
            set { }
        }

        public override string FullName
        {
            get { return fullName; }
        }

        public override DeviceIcon Icon
        {
            get { return icon; }
        }

        public override DeviceState State
        {
            get { return state; }
        }

        public override DeviceType DeviceType
        {
            get { return type; }
        }

        public override bool IsMuted
        {
            get { return isMuted; }
        }

        private int _volume;

        public override int Volume
        {
            get => _volume;
            set
            {
                _volume = value;
                VolumeChanged?.Invoke(this, new DeviceVolumeChangedEventArgs(this, value));
            }
        }

        public override bool Mute(bool mute)
        {
            return isMuted = mute;
        }

        public override event EventHandler<DeviceChangedEventArgs> VolumeChanged;
    }
}