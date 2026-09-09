using System.IO;
using System.Windows;
using Newtonsoft.Json.Linq;

namespace AutoActions.RegressionTests;

internal static class WindowPlacementTests
{
    private static readonly Rect[] WorkAreas = { new(0, 0, 1920, 1040), new(-1920, 0, 1920, 1040) };
    private static readonly Size Minimum = new(800, 560);

    public static IEnumerable<(string Name, Action Body)> Cases()
    {
        yield return ("WindowPlacement.json_round_trip_keeps_position_and_maximized", RoundTrip);
        yield return ("WindowPlacement.geometry_does_not_notify_device_settings", GeometryIsNotADeviceSetting);
        yield return ("WindowPlacement.normal_and_maximized_keep_normal_bounds", NormalAndMaximized);
        yield return ("WindowPlacement.minimized_keeps_previous_restore_state", Minimized);
        yield return ("WindowPlacement.invalid_bounds_do_not_overwrite_placement", InvalidBounds);
        yield return ("WindowPlacement.negative_monitor_coordinates_survive_restore", NegativeMonitors);
        yield return ("WindowPlacement.removed_monitor_moves_to_nearest_work_area", RemovedMonitor);
        yield return ("WindowPlacement.changed_work_area_clamps_size_and_position", ChangedWorkArea);
        yield return ("WindowPlacement.legacy_settings_use_optional_defaults", LegacySettings);
        yield return ("WindowPlacement.invalid_settings_are_not_saved", InvalidSettings);
        yield return ("WindowPlacement.isolated_window_restores_bounds_before_maximizing", RestoreWindow);
        yield return ("WindowPlacement.small_work_area_keeps_window_visible", SmallWorkArea);
    }

    private static void RoundTrip()
    {
        using var devices = new DeviceEnvironment();
        using var temp = new TestDirectory();
        string file = Path.Combine(temp.Path, "settings.json");
        File.WriteAllText(file, """{"WindowSize":"1000,700","WindowPosition":"-1200,80","WindowMaximized":true}""");
        var settings = UserAppSettings.ReadSettings(file);
        Check.Equal(new Size(1000, 700), settings.WindowSize);
        UserAppSettings.SaveSettings(settings, file);
        var json = JObject.Parse(File.ReadAllText(file));
        Check.Equal("-1200,80", (string?)json["WindowPosition"], "Saved settings must retain normal-window position.");
        Check.Equal(true, (bool?)json["WindowMaximized"], "Saved settings must retain maximized state.");
        Check.False(File.ReadAllText(file).Contains("System.Windows.Point"), "Placement must not need a new polymorphic type allowance.");
    }

    private static void GeometryIsNotADeviceSetting()
    {
        var settings = new UserAppSettings();
        int notifications = 0;
        settings.PropertyChanged += (_, _) => notifications++;
        settings.WindowSize = new Size(1000, 700);
        settings.WindowPosition = new Point(-1200, 80);
        settings.WindowMaximized = true;
        Check.Equal(0, notifications, "Geometry must not invoke the daemon's device-setting callback or save each pixel.");
    }

    private static void NormalAndMaximized()
    {
        var settings = new UserAppSettings();
        var normal = new Rect(-1400, 100, 1000, 700);
        Check.True(WindowPlacement.Capture(settings, normal, Rect.Empty, WindowState.Normal));
        Check.Equal(normal.Location, settings.WindowPosition!.Value);
        Check.Equal(normal.Size, settings.WindowSize);
        Check.False(WindowPlacement.Capture(settings, normal, Rect.Empty, WindowState.Normal));
        Check.True(WindowPlacement.Capture(settings, WorkAreas[1], normal, WindowState.Maximized));
        Check.Equal(normal.Location, settings.WindowPosition!.Value);
        Check.Equal(normal.Size, settings.WindowSize);
        Check.True(settings.WindowMaximized);
    }

    private static void Minimized()
    {
        var settings = new UserAppSettings();
        var normal = new Rect(100, 90, 1000, 700);
        var minimized = new Rect(-32000, -32000, 160, 28);
        foreach (var previous in new[] { WindowState.Normal, WindowState.Maximized })
        {
            WindowPlacement.Capture(settings, normal, normal, previous);
            WindowPlacement.Capture(settings, minimized, normal, WindowState.Minimized);
            Check.Equal(normal.Location, settings.WindowPosition!.Value);
            Check.Equal(normal.Size, settings.WindowSize);
            Check.Equal(previous == WindowState.Maximized, settings.WindowMaximized);
        }
    }

    private static void InvalidBounds()
    {
        var normal = new Rect(100, 90, 1000, 700);
        var settings = new UserAppSettings();
        WindowPlacement.Capture(settings, normal, normal, WindowState.Normal);
        foreach (var invalid in new[] { Rect.Empty, new Rect(-32000, 0, 1000, 700),
            new Rect(0, -32000, 1000, 700), new Rect(double.NaN, 0, 1000, 700),
            new Rect(0, 0, double.PositiveInfinity, 700), new Rect(0, 0, 1000, double.NaN), new Rect(0, 0, 0, 0) })
        {
            Check.False(WindowPlacement.Capture(settings, invalid, invalid, WindowState.Normal));
            Check.False(WindowPlacement.Capture(settings, normal, invalid, WindowState.Maximized));
            Check.False(WindowPlacement.Capture(settings, normal, invalid, WindowState.Minimized));
            Check.Equal(normal.Location, settings.WindowPosition!.Value);
            Check.Equal(normal.Size, settings.WindowSize);
            Check.False(settings.WindowMaximized);
        }
    }

    private static void NegativeMonitors()
    {
        var left = new Rect(-1400, 100, 1000, 700);
        Check.Equal(left, WindowPlacement.FitToWorkArea(left, Minimum, WorkAreas));
        var above = new Rect(-1000, -900, 1000, 700);
        Check.Equal(above, WindowPlacement.FitToWorkArea(above, Minimum,
            new[] { WorkAreas[0], new Rect(-1280, -1024, 1280, 984) }));
    }

    private static void RemovedMonitor()
    {
        var old = new Rect(3500, 900, 1000, 700);
        Check.Equal(new Rect(920, 340, 1000, 700), WindowPlacement.FitToWorkArea(old, Minimum, WorkAreas));
        Check.Equal(new Rect(-1000, 100, 1000, 700),
            WindowPlacement.FitToWorkArea(new Rect(100, 100, 1000, 700), Minimum, new[] { WorkAreas[1] }));
    }

    private static void ChangedWorkArea()
    {
        var area = new Rect(40, 48, 1240, 672);
        Check.Equal(area, WindowPlacement.FitToWorkArea(new Rect(-50, -30, 1920, 1080), Minimum, new[] { area }));
        Check.Equal(new Rect(100, 100, 800, 560),
            WindowPlacement.FitToWorkArea(new Rect(100, 100, 10, 10), Minimum, WorkAreas));
    }

    private static void LegacySettings()
    {
        using var devices = new DeviceEnvironment();
        using var temp = new TestDirectory();
        string file = Path.Combine(temp.Path, "settings.json");
        File.WriteAllText(file, "{}");
        var empty = UserAppSettings.ReadSettings(file);
        Check.Equal(new Size(1080, 720), empty.WindowSize);
        Check.Equal<Point?>(null, empty.WindowPosition);
        Check.False(empty.WindowMaximized);
        File.WriteAllText(file, """{"WindowSize":"1024,768","Language":"zh-Hans"}""");
        var old = UserAppSettings.ReadSettings(file);
        Check.Equal(new Size(1024, 768), old.WindowSize);
        Check.Equal("zh-Hans", old.Language);
        Check.Equal<Point?>(null, old.WindowPosition);
        Check.False(old.WindowMaximized);
        var typed = JObject.Parse(File.ReadAllText(file));
        typed.AddFirst(new JProperty("$type", typeof(UserAppSettings).FullName + ", " + typeof(UserAppSettings).Assembly.GetName().Name));
        File.WriteAllText(file, typed.ToString());
        Check.Equal(old.WindowSize, UserAppSettings.ReadSettings(file).WindowSize);
    }

    private static void InvalidSettings()
    {
        using var devices = new DeviceEnvironment();
        using var temp = new TestDirectory();
        string file = Path.Combine(temp.Path, "settings.json");
        File.WriteAllText(file, """{"WindowSize":"NaN,Infinity","WindowPosition":"-32000,-32000"}""");
        var settings = UserAppSettings.ReadSettings(file);
        Check.Equal(new Size(1080, 720), settings.WindowSize);
        Check.Equal<Point?>(null, settings.WindowPosition);
        settings.WindowSize = Size.Empty;
        settings.WindowPosition = new Point(double.NaN, 0);
        UserAppSettings.SaveSettings(settings, file);
        string json = File.ReadAllText(file);
        Check.False(json.Contains("NaN") || json.Contains("Infinity") || json.Contains("-32000"));
    }

    private static void RestoreWindow()
    {
        var settings = new UserAppSettings { WindowSize = new Size(1000, 700),
            WindowPosition = new Point(-1400, 100), WindowMaximized = true };
        var window = new Window { Width = 1080, Height = 720, MinWidth = 800, MinHeight = 560 };
        try
        {
            WindowPlacement.Restore(window, settings, WorkAreas);
            Check.Equal(WindowState.Maximized, window.WindowState);
            Check.Equal(WindowStartupLocation.Manual, window.WindowStartupLocation);
            Check.Equal(settings.WindowSize.Width, window.Width);
            Check.Equal(settings.WindowSize.Height, window.Height);
            Check.Equal(-1400d, window.Left);
            Check.Equal(100d, window.Top);
            Check.Equal<Application?>(null, Application.Current, "Tests must not start the real application.");
        }
        finally { window.Close(); }
    }

    private static void SmallWorkArea()
    {
        var window = new Window { Width = 1080, Height = 720, MinWidth = 800, MinHeight = 560 };
        var area = new Rect(0, 30, 640, 450);
        try
        {
            WindowPlacement.Restore(window, new UserAppSettings(), new[] { area });
            Check.Equal(area, new Rect(window.Left, window.Top, window.Width, window.Height));
            Check.True(window.MinWidth <= area.Width && window.MinHeight <= area.Height);
        }
        finally { window.Close(); }
    }
}
