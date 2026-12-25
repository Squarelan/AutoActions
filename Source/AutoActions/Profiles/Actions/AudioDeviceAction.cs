using AutoActions.Audio;
using AutoActions.ProjectResources;
using Newtonsoft.Json;
using System;
using System.Linq;

namespace AutoActions.Profiles.Actions
{
    [JsonObject(MemberSerialization.OptIn)]
    public class AudioDeviceAction : ProfileActionBase
    {

        public override bool CanSave => HasRequiredDevices(
            ChangePlaybackDevice, ChangePlaybackDevice ? PlaybackDevice : null,
            ChangeRecordDevice, ChangeRecordDevice ? RecordDevice : null);

        private static bool HasRequiredDevices(bool changePlayback, AudioDevice playbackDevice,
            bool changeRecord, AudioDevice recordDevice) =>
            (changePlayback || changeRecord) &&
            (!changePlayback || playbackDevice != null) &&
            (!changeRecord || recordDevice != null);
        public override string CannotSaveMessage => ProjectLocales.MessageMissingAudioDevice;

        public override string ActionTypeName => ProjectLocales.AudioAction;


        private Guid _playbackDeviceID = Guid.Empty;

        [JsonProperty]
        public Guid PlaybackDeviceID { get => _playbackDeviceID; set { _playbackDeviceID = value; OnPropertyChanged(); OnPropertyChanged(nameof(PlaybackDevice)); } }


        public AudioDevice PlaybackDevice { get => AudioController.Instance.OutputAudioDevices.FirstOrDefault(d => d.ID.Equals(PlaybackDeviceID)); set { PlaybackDeviceID = value?.ID ?? Guid.Empty; } }


        private bool _setOutput = false;

        [JsonProperty]
        public bool ChangePlaybackDevice { get => _setOutput; set { _setOutput = value; OnPropertyChanged(); } }


        private Guid _recodDeviceID =Guid.Empty;

        [JsonProperty]
        public Guid RecordDeviceID { get => _recodDeviceID; set { _recodDeviceID = value; OnPropertyChanged(); OnPropertyChanged(nameof(RecordDevice)); } }



        public AudioDevice RecordDevice { get => AudioController.Instance.InputAudioDevices.FirstOrDefault(d => d.ID.Equals(RecordDeviceID)); set { RecordDeviceID = value?.ID ?? Guid.Empty; } }

        private bool _setInput = false;

        [JsonProperty]
        public bool ChangeRecordDevice { get => _setInput; set { _setInput = value; OnPropertyChanged(); } }


        public override string ActionDescription => $"[{(PlaybackDevice != null && ChangePlaybackDevice ?  PlaybackDevice.Name : string.Empty)} {(RecordDevice != null && ChangeRecordDevice ? RecordDevice.Name : string.Empty)}]";


        public AudioDeviceAction() : base()
        {
        }

        public override ActionEndResult RunAction(ApplicationChangedType applicationChangedType)
        {
            try
            {
                bool changePlayback = ChangePlaybackDevice;
                bool changeRecord = ChangeRecordDevice;
                AudioDevice playbackDevice = changePlayback ? PlaybackDevice : null;
                AudioDevice recordDevice = changeRecord ? RecordDevice : null;
                if (!HasRequiredDevices(changePlayback, playbackDevice, changeRecord, recordDevice))
                    return new ActionEndResult(false, CannotSaveMessage, null);

                if (changePlayback)
                {
                    CallNewLog(new CodectoryCore.Logging.LogEntry($"Setting playback device to {playbackDevice.Name}"));
                    playbackDevice.SetAsDefault();
                }
                if (changeRecord)
                {
                    CallNewLog(new CodectoryCore.Logging.LogEntry($"Setting record audio device to {recordDevice.Name}"));
                    recordDevice.SetAsDefault();
                }
                return new ActionEndResult(true);
            }
            catch (Exception ex)
            {
                return new ActionEndResult(false, ex.Message, ex);
            }
        }
    }
}
