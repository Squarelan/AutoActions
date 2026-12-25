using System.Globalization;
using System.Reflection;
using System.Runtime.InteropServices;
using AutoActions.Audio;
using AutoActions.Displays;
using AutoActions.Profiles;
using AutoActions.Profiles.Actions;
using AutoActions.Threading;
using AutoActions.Views;
using AudioSwitcher.AudioApi.CoreAudio;
using CodectoryCore;
using CodectoryCore.Windows.Icons;
using System.Windows.Controls;
using Wpf.Ui.Controls;

namespace AutoActions.RegressionTests;

internal static class AuditFixTests
{
    public static IEnumerable<(string Name, Action Body)> Cases()
    {
        yield return ("AuditFix.DisplayInteropStructSizes", DisplayInteropStructSizes);
        yield return ("AuditFix.AudioEndpointPreserveSigAndBlobLayout", AudioEndpointPreserveSigAndBlobLayout);
        yield return ("AuditFix.HdrControllerPInvokeSignatures", HdrControllerPInvokeSignatures);
        yield return ("AuditFix.DisplayActionOfflineDescriptionDoesNotThrow", DisplayActionOfflineDescriptionDoesNotThrow);
        yield return ("AuditFix.FixAssignmentsHandlesNegativeAndDuplicatePositions", FixAssignmentsHandlesNegativeAndDuplicatePositions);
        yield return ("AuditFix.ProfileGuidEmptyGeneratesNewGuid", ProfileGuidEmptyGeneratesNewGuid);
        yield return ("AuditFix.UnrelatedDanglingProfileDoesNotBlockReferenceCanSave", UnrelatedDanglingProfileDoesNotBlockReferenceCanSave);
        yield return ("AuditFix.ThreadManagerRemovesExactThread", ThreadManagerRemovesExactThread);
        yield return ("AuditFix.UpdaterRejectsUntrustedDownloadUrls", UpdaterRejectsUntrustedDownloadUrls);
        yield return ("AuditFix.UpdaterReplacesAndCleansReadOnlyFiles", UpdaterReplacesAndCleansReadOnlyFiles);
        yield return ("AuditFix.ExternalUrlValidatorRejectsNonHttpSchemes", ExternalUrlValidatorRejectsNonHttpSchemes);
        yield return ("AuditFix.DisplayAllDisplaysFollowsCultureChange", DisplayAllDisplaysFollowsCultureChange);
        yield return ("AuditFix.ShFileInfoMatchesUnicodeAbi", ShFileInfoMatchesUnicodeAbi);
        yield return ("AuditFix.MonitorManagerAndSettingsBindingsSucceed", MonitorManagerAndSettingsBindingsSucceed);
    }

    private static void DisplayInteropStructSizes()
    {
        Check.Equal(156, Marshal.SizeOf<DEVMODE>(), "DEVMODEA must be 156 bytes to match Win32.");
        Check.Equal(8, Marshal.SizeOf<POINTL>(), "POINTL must be two 32-bit ints (8 bytes).");
        Check.Equal((nint)70, Marshal.OffsetOf<DEVMODE>(nameof(DEVMODE.dmFormName)));
        Check.Equal((nint)102, Marshal.OffsetOf<DEVMODE>(nameof(DEVMODE.dmLogPixels)));
        Check.Equal(0x10, (int)DisplayDeviceStateFlags.VGACompatible);
    }

    private static void AudioEndpointPreserveSigAndBlobLayout()
    {
        Assembly audio = typeof(CoreAudioController).Assembly;
        Type endpoint = audio.GetType("AudioSwitcher.AudioApi.CoreAudio.Interfaces.IMMEndpoint", true)!;
        MethodInfo getDataFlow = endpoint.GetMethod("GetDataFlow")!;
        Check.True((getDataFlow.GetMethodImplementationFlags() & MethodImplAttributes.PreserveSig) != 0,
            "IMMEndpoint.GetDataFlow must declare [PreserveSig] to match the Win32 COM ABI.");

        Type blob = audio.GetType("AudioSwitcher.AudioApi.CoreAudio.Interfaces.Blob", true)!;
        Check.Equal((nint)0, Marshal.OffsetOf(blob, "Length"), "tagBLOB.cbSize must be at offset 0.");
        Check.Equal((nint)IntPtr.Size, Marshal.OffsetOf(blob, "Data"), "tagBLOB.pBlobData must follow cbSize.");
    }

    private static void HdrControllerPInvokeSignatures()
    {
        Type native = typeof(HDRController);
        Check.Equal(typeof(void), native.GetMethod(nameof(HDRController.SetGlobalHDRState))!.ReturnType);
        Check.Equal(typeof(void), native.GetMethod(nameof(HDRController.SetHDRState))!.ReturnType);
        foreach (string getter in new[] { nameof(HDRController.GetGlobalHDRState), nameof(HDRController.GetHDRState) })
        {
            var attr = native.GetMethod(getter)!.ReturnParameter.GetCustomAttribute<MarshalAsAttribute>();
            Check.True(attr?.Value == UnmanagedType.I1, $"{getter} must marshal C++ 1-byte bool with UnmanagedType.I1.");
        }
    }

    private static void DisplayActionOfflineDescriptionDoesNotThrow()
    {
        using var devices = new DeviceEnvironment();
        var action = new DisplayAction
        {
            DisplayUID = 99999,
            ChangeHDR = true,
            EnableHDR = true
        };
        string description = action.ActionDescription;
        Check.True(description.Contains("99999", StringComparison.Ordinal));
    }

    private static void FixAssignmentsHandlesNegativeAndDuplicatePositions()
    {
        var settings = new UserAppSettings();
        Globals.Instance.Settings = settings;
        foreach (int pos in new[] { -5, 0, 0, 0, 99 })
        {
            var app = new ApplicationItem($"App{pos}", $@"C:\Fixture\app_{Guid.NewGuid():N}.exe");
            var assignment = ApplicationProfileAssignment.NewAssigment(app);
            assignment.Position = pos;
        }
        Globals.Instance.FixAssignments();
        int[] positions = settings.ApplicationProfileAssignments.Select(a => a.Position).OrderBy(p => p).ToArray();
        Check.True(positions.SequenceEqual([0, 1, 2, 3, 4]),
            $"Positions must normalize to 0..4 without hanging; observed [{string.Join(",", positions)}].");
    }

    private static void ProfileGuidEmptyGeneratesNewGuid()
    {
        var profile = new Profile { GUID = Guid.Empty };
        Check.False(profile.GUID == Guid.Empty, "Assigning Guid.Empty must generate a non-empty GUID.");
    }

    private static void UnrelatedDanglingProfileDoesNotBlockReferenceCanSave()
    {
        var profiles = ProfileTests.NewProfiles("A", "B", "Broken");
        profiles[2].ApplicationStarted.Add(new ReferenceProfileAction { ReferenceGuid = Guid.NewGuid() });
        var adder = new ProfileActionAdder(profiles[0], ProfileActionListType.Started);
        adder.ActionType = adder.ProfileActions.Single(t => t.ActionType == typeof(ReferenceProfileAction));
        ((ReferenceProfileAction)adder.ProfileAction).ReferenceGuid = profiles[1].GUID;
        Check.True(adder.CanCreate, "A dangling reference in an unrelated profile must not block saving valid references.");
    }

    private static void ThreadManagerRemovesExactThread()
    {
        using var manager = new ThreadManager();
        var first = new DummyManagedThread();
        var second = new DummyManagedThread();
        var third = new DummyManagedThread();
        manager.Add(first);
        manager.Add(second);
        manager.Add(third);
        manager.Remove(second);
        manager.StartThreads();
        Check.True(first.ManagedThreadIsActive, "First thread must remain managed.");
        Check.False(second.ManagedThreadIsActive, "Removed second thread must not be started.");
        Check.True(third.ManagedThreadIsActive, "Third thread must remain managed.");
    }

    private static void UpdaterRejectsUntrustedDownloadUrls()
    {
        Uri valid1 = AutoActions.Updater.Program.ValidateDownloadUri("https://github.com/Squarelan/AutoActions/releases/download/v1.11.2/pkg.zip");
        Uri valid2 = AutoActions.Updater.Program.ValidateDownloadUri("https://objects.githubusercontent.com/github-production-release-asset/pkg.zip");
        Check.Equal("github.com", valid1.IdnHost);
        Check.Equal("objects.githubusercontent.com", valid2.IdnHost);

        foreach (string bad in new[]
        {
            "http://github.com/Squarelan/AutoActions/releases/download/v1.11.2/pkg.zip",
            "https://evilgithub.com/pkg.zip",
            "https://example.com/pkg.zip",
            "file:///C:/Windows/System32/calc.exe",
            "not a url"
        })
        {
            Check.Throws<InvalidDataException>(() => AutoActions.Updater.Program.ValidateDownloadUri(bad));
        }
    }

    private static void UpdaterReplacesAndCleansReadOnlyFiles()
    {
        using var fixture = new UpdaterTests.Fixture();
        fixture.Put("app.txt", "old");
        fixture.Put("obsolete.txt", "old-obsolete");
        File.SetAttributes(Path.Combine(fixture.Install, "app.txt"), FileAttributes.ReadOnly);
        File.SetAttributes(Path.Combine(fixture.Install, "obsolete.txt"), FileAttributes.ReadOnly);
        fixture.Pack([("app.txt", "new")], ["obsolete.txt"]);
        UpdaterTests.Apply(fixture);
        Check.Equal("new", fixture.Read("app.txt"));
        Check.False(File.Exists(Path.Combine(fixture.Install, "obsolete.txt")));
    }

    private static void ExternalUrlValidatorRejectsNonHttpSchemes()
    {
        foreach (string bad in new[] { "", "   ", "file:///C:/Windows/System32/cmd.exe", "cmd.exe", "javascript:alert(1)" })
            Check.False(Globals.OpenExternalUrl(bad), $"Unsafe external target must be rejected: {bad}");
    }

    private static void DisplayAllDisplaysFollowsCultureChange()
    {
        CultureInfo previous = CultureInfo.CurrentUICulture;
        try
        {
            CultureInfo.CurrentUICulture = CultureInfo.GetCultureInfo("en");
            string en = Display.AllDisplays.Name;
            CultureInfo.CurrentUICulture = CultureInfo.GetCultureInfo("zh-Hans");
            string zh = Display.AllDisplays.Name;
            Check.Equal("All displays", en);
            Check.Equal("所有显示器", zh);
        }
        finally
        {
            CultureInfo.CurrentUICulture = previous;
        }
    }

    private static void ShFileInfoMatchesUnicodeAbi()
    {
        Type shFileInfoType = typeof(IconHelper).GetNestedType("SHFILEINFO", BindingFlags.NonPublic)!;
        int expectedSize = IntPtr.Size == 8 ? 696 : 692;
        Check.Equal(expectedSize, Marshal.SizeOf(shFileInfoType), "SHFILEINFOW must match the Win32 Unicode ABI.");

        Check.True(IconHelper.GetFileIcon(@"C:\__NonExistent_SHGetFileInfo_Probe__\missing.exe") == null,
            "Non-existent path must return null without crashing.");

        using var icon = IconHelper.GetFileIcon(Environment.ProcessPath!);
        Check.True(icon != null && icon.Width > 0 && icon.Height > 0,
            "Current process executable icon must load cleanly without stack corruption.");
    }

    private static void MonitorManagerAndSettingsBindingsSucceed()
    {
        var stub = new StubDisplayManager();
        Check.True(stub.GlobalAutoActions, "GlobalAutoActions must start true when SelectedHDR is false.");
        stub.GlobalAutoActions = false;
        Check.True(stub.SelectedHDR, "Setting GlobalAutoActions=false must set SelectedHDR=true.");
        stub.SelectedHDR = false;
        Check.True(stub.GlobalAutoActions, "Setting SelectedHDR=false must restore GlobalAutoActions=true.");

        var settings = new UserAppSettings
        {
            AutoStart = true,
            Language = "zh-Hans"
        };
        settings.ApplicationProfiles.Add(new Profile { Name = "HDR" });
        Globals.Instance.Settings = settings;

        using var surface = new FluentTestSurface(dark: true, width: 1000, height: 800);
        System.Windows.Application.Current.Resources["WrapPanelTemplate"] =
            System.Windows.Markup.XamlReader.Parse(
                "<ItemsPanelTemplate xmlns=\"http://schemas.microsoft.com/winfx/2006/xaml/presentation\"><WrapPanel Orientation=\"Horizontal\"/></ItemsPanelTemplate>");
        var monitorView = new MonitorManagerView { DataContext = stub };
        var settingsView = new UserAppSettingsView { DataContext = settings };
        var host = new StackPanel();
        host.Children.Add(monitorView);
        host.Children.Add(settingsView);
        surface.Mount(host);

        var monitorSwitches = FluentTestSurface.Descendants<ToggleSwitch>(monitorView).ToList();
        Check.True(monitorSwitches.Count > 0, "MonitorManagerView must render the GlobalAutoActions ToggleSwitch.");
        Check.True(monitorSwitches[0].IsChecked == true, "GlobalAutoActions ToggleSwitch must bind to true.");

        var settingsSwitches = FluentTestSurface.Descendants<ToggleSwitch>(settingsView).ToList();
        Check.True(settingsSwitches.Count >= 9, "UserAppSettingsView must render all setting switches.");
        Check.True(settingsSwitches[0].IsChecked == true, "AutoStart ToggleSwitch must bind to true.");

        var combos = FluentTestSurface.Descendants<ComboBox>(settingsView).ToList();
        Check.Equal(2, combos.Count, "UserAppSettingsView must render DefaultProfile and Language dropdowns.");
        Check.Equal(1, combos[0].Items.Count, "DefaultProfile ComboBox must contain the configured profile.");
        Check.Equal(5, combos[1].Items.Count, "Language ComboBox must contain all 5 language options.");
        Check.Equal("zh-Hans", combos[1].SelectedValue?.ToString(), "Language ComboBox must select zh-Hans.");
    }

    private sealed class StubDisplayManager : DisplayManagerBase
    {
        public override GraphicsCardType GraphicsCardType => GraphicsCardType.OTHER;
        public override List<Display> GetActiveMonitors() => new();
        public override void SetColorDepth(Display display, ColorDepth colorDepth) { }
    }

    private sealed class DummyManagedThread : IManagedThread
    {
        public bool ManagedThreadIsActive { get; private set; }
        public void StartManagedThread() => ManagedThreadIsActive = true;
        public void StopManagedThread() => ManagedThreadIsActive = false;
    }
}
