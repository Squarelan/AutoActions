using System.Drawing;
using System.Reflection;
using System.Runtime.CompilerServices;
using AutoActions.Audio;
using AutoActions.Displays;
using AutoActions.Profiles.Actions;
using AudioSwitcher.AudioApi.CoreAudio;
using CodectoryCore;
using CodectoryCore.UI.Wpf;

namespace AutoActions.RegressionTests;

internal static class DeviceActionTests
{
    public static void MissingDisplayCannotSave()
    {
        using var devices = new DeviceEnvironment();
        var action = MissingDisplay();
        Check.False(action.CanSave, "A missing selected display must make the action unsavable.");
    }

    public static void MissingDisplayRunFailsExplicitly()
    {
        using var devices = new DeviceEnvironment();
        var action = MissingDisplay();
        ExplicitFailure(action, action.RunAction(default));
    }

    public static void PartiallyMissingAudioCannotSave(bool playbackExists)
    {
        using var devices = new DeviceEnvironment(playbackExists, !playbackExists);
        var action = new AudioDeviceAction
        {
            ChangePlaybackDevice = true,
            ChangeRecordDevice = true,
            PlaybackDeviceID = DeviceEnvironment.PlaybackId,
            RecordDeviceID = DeviceEnvironment.RecordId
        };
        Check.False(action.CanSave, "Every selected audio change must have a device; one valid target is insufficient.");
        action.ChangePlaybackDevice = playbackExists;
        action.ChangeRecordDevice = !playbackExists;
        Check.True(action.CanSave, "Selecting only the available device must remain valid.");
    }

    public static void MissingAudioRunFailsExplicitly(bool playback)
    {
        using var devices = new DeviceEnvironment();
        var action = new AudioDeviceAction
        {
            ChangePlaybackDevice = playback,
            ChangeRecordDevice = !playback,
            PlaybackDeviceID = DeviceEnvironment.PlaybackId,
            RecordDeviceID = DeviceEnvironment.RecordId
        };
        ExplicitFailure(action, action.RunAction(default));
    }

    private static DisplayAction MissingDisplay() => new()
    {
        DisplayUID = 17,
        ChangeRefreshRate = true,
        RefreshRate = 60
    };

    private static void ExplicitFailure(ProfileActionBase action, ActionEndResult result)
    {
        Check.False(result.Success, "A missing target must return a failed action result.");
        Check.False(result.ErrorObject is NullReferenceException, "Report an unavailable device, not an accidental null dereference.");
        Check.True(!string.IsNullOrWhiteSpace(result.ErrorInfo), "Device failure must have an explanatory message.");
        Check.Equal(action.CannotSaveMessage, result.ErrorInfo, "Execution must report the same validation failure as CanSave.");
    }
}

internal sealed class DeviceEnvironment : IDisposable
{
    internal static readonly Guid PlaybackId = new("11111111-1111-1111-1111-111111111111");
    internal static readonly Guid RecordId = new("22222222-2222-2222-2222-222222222222");
    private readonly FieldInfo displaySlot = typeof(DisplayManagerHandler).GetField("_instance", BindingFlags.Static | BindingFlags.NonPublic)!;
    private readonly FieldInfo audioSlot = typeof(AudioController).GetField("_instance", BindingFlags.Static | BindingFlags.NonPublic)!;
    private readonly object? previousDisplay;
    private readonly object? previousAudio;

    internal DeviceEnvironment(bool playbackExists = false, bool recordExists = false)
    {
        previousDisplay = displaySlot.GetValue(null);
        previousAudio = audioSlot.GetValue(null);
        // Skip constructors that enumerate hardware; only identity/list getters are exercised.
        var audio = (AudioController)RuntimeHelpers.GetUninitializedObject(typeof(AudioController));
        SetField(audio, "_outputAudioDevices", playbackExists ? new List<AudioDevice> { IdentityDevice(PlaybackId) } : new List<AudioDevice>());
        SetField(audio, "_inputAudioDevices", recordExists ? new List<AudioDevice> { IdentityDevice(RecordId) } : new List<AudioDevice>());
        displaySlot.SetValue(null, new EmptyDisplayManager());
        audioSlot.SetValue(null, audio);
    }

    public void Dispose()
    {
        audioSlot.SetValue(null, previousAudio);
        displaySlot.SetValue(null, previousDisplay);
    }

    private static AudioDevice IdentityDevice(Guid id)
    {
        var core = (CoreAudioDevice)RuntimeHelpers.GetUninitializedObject(typeof(CoreAudioDevice));
        SetField(core, "_realId", id.ToString("B"));
        return new AudioDevice(core);
    }

    private static void SetField(object instance, string name, object value) =>
        instance.GetType().GetField(name, BindingFlags.Instance | BindingFlags.NonPublic)!.SetValue(instance, value);

    private sealed class EmptyDisplayManager : IDisplayManagerBase
    {
        public bool GlobalHDRIsActive => false;
        public GraphicsCardType GraphicsCardType => GraphicsCardType.OTHER;
        public bool SelectedHDR { get; set; }
        public DispatchingObservableCollection<Display> Displays { get => throw Unexpected(); set => throw Unexpected(); }
        public event EventHandler HDRIsActiveChanged { add { } remove { } }
        public event EventHandler<Exception> ExceptionThrown { add { } remove { } }
        public List<Display> GetActiveMonitors() => new();
        public void ActivateHDR() => throw Unexpected();
        public void DeactivateHDR() => throw Unexpected();
        public ColorDepth GetColorDepth(Display display) => throw Unexpected();
        public bool GetHDRState(Display display) => throw Unexpected();
        public int GetRefreshRate(Display display) => throw Unexpected();
        public Size GetResolution(Display display) => throw Unexpected();
        public uint GetUID(uint displayUD) => throw Unexpected();
        public void LoadKnownDisplays(List<Display> knownMonitors) => throw Unexpected();
        public void SetColorDepth(Display display, ColorDepth colorDepth) => throw Unexpected();
        public void SetRefreshRate(Display display, int refreshRate) => throw Unexpected();
        public void SetResolution(Display display, Size resolution) => throw Unexpected();
        private static Exception Unexpected() => new InvalidOperationException("A missing-target test attempted a device operation.");
    }
}
