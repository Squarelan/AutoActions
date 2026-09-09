using System.Reflection;
using System.Windows;
using AutoActions.Views;

namespace AutoActions.RegressionTests;

internal static class WindowPlacementPersistenceTests
{
    public static IEnumerable<(string Name, Action Body)> Cases()
    {
        yield return ("WindowPlacement.save_failure_retries_on_hide_without_new_geometry", RetryOnHide);
    }

    private static void RetryOnHide()
    {
        using var devices = new DeviceEnvironment();
        using var directory = new TestDirectory();
        object? oldBase = AppContext.GetData("APP_CONTEXT_BASE_DIRECTORY");
        var loaded = typeof(Globals).GetProperty(nameof(Globals.SettingsLoadedOnce))!;
        object? oldLoaded = loaded.GetValue(Globals.Instance);
        AppDomain.CurrentDomain.SetData("APP_CONTEXT_BASE_DIRECTORY", directory.Path + Path.DirectorySeparatorChar);
        string path = Path.Combine(directory.Path, "UserSettings.json");
        Check.Equal(directory.Path + Path.DirectorySeparatorChar, AppDomain.CurrentDomain.BaseDirectory);
        var window = new AutoActionsMainView(false);
        try
        {
            var settings = new UserAppSettings { WindowSize = new Size(900, 600), WindowPosition = new Point(80, 70) };
            Globals.Instance.Settings = settings;
            loaded.SetValue(Globals.Instance, true);
            UserAppSettings.SaveSettings(settings, path);
            string original = File.ReadAllText(path);
            int notifications = 0;
            settings.PropertyChanged += (_, _) => notifications++;
            var changed = new Rect(150, 120, 1024, 700);
            WindowPlacement.Capture(settings, changed, changed, WindowState.Normal);
            Field("_placementRestored").SetValue(window, true);
            Field("_placementDirty").SetValue(window, true);
            using (var locked = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.Read))
            {
                Method("FlushWindowPlacement").Invoke(window, null);
                Check.Equal(original, File.ReadAllText(path), "Failed replacement must retain the previous complete file.");
                Check.True((bool)Field("_placementDirty").GetValue(window)!, "Failed save must retain pending window geometry.");
            }
            Method("Window_IsVisibleChanged").Invoke(window, new object[]
            {
                window, new DependencyPropertyChangedEventArgs(UIElement.IsVisibleProperty, true, false)
            });
            Check.False((bool)Field("_placementDirty").GetValue(window)!, "Successful hide-time retry clears dirty state.");
            var restored = UserAppSettings.ReadSettings(path);
            Check.Equal(changed.Location, restored.WindowPosition!.Value);
            Check.Equal(changed.Size, restored.WindowSize);
            Check.Equal(0, notifications, "Geometry retries must not trigger device settings callbacks.");
        }
        finally
        {
            window.Close();
            loaded.SetValue(Globals.Instance, oldLoaded);
            AppDomain.CurrentDomain.SetData("APP_CONTEXT_BASE_DIRECTORY", oldBase);
        }
    }

    private static FieldInfo Field(string name) => typeof(AutoActionsMainView).GetField(name, BindingFlags.Instance | BindingFlags.NonPublic)!;
    private static MethodInfo Method(string name) => typeof(AutoActionsMainView).GetMethod(name, BindingFlags.Instance | BindingFlags.NonPublic)!;
}
