using System.Runtime.CompilerServices;
using System.Runtime.InteropServices;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Interop;
using System.Windows.Media;
using System.Windows.Threading;
using System.Xml.Linq;
using AutoActions.Updater;

namespace AutoActions.RegressionTests;

internal static class UpdaterSurfaceTests
{
    public static IEnumerable<(string Name, Action Body)> Cases()
    {
        yield return ("Updater.Surface.shared_fluent_window_contract", WindowContract);
        yield return ("Updater.Surface.native_caption_light", () => NativeCaption(false));
        yield return ("Updater.Surface.native_caption_dark", () => NativeCaption(true));
        yield return ("Updater.Surface.idle_without_update", Idle);
        yield return ("Updater.Surface.success_closes_only_on_result", Success);
        foreach (bool dark in new[] { false, true })
        foreach (int width in new[] { 620, 520 })
            yield return ($"Updater.Surface.{(dark ? "dark" : "light")}_{width}", () => ProgressSurface(dark, width));
        yield return ("Updater.Surface.failure_before_install", () => Failure(false, false));
        yield return ("Updater.Surface.failure_after_restart", () => Failure(true, true));
    }

    private static void NativeCaption(bool dark)
    {
        var application = new System.Windows.Application { ShutdownMode = ShutdownMode.OnExplicitShutdown };
        application.Resources = UpdaterApplication.CreateResources(dark);
        var window = new UpdaterWindow([])
        {
            WindowStartupLocation = WindowStartupLocation.Manual,
            Left = -30000, Top = -30000, ShowInTaskbar = false
        };
        IntPtr foreground = WinAPIFunctions.GetForegroundWindow();
        try
        {
            window.Show();
            var frame = new DispatcherFrame();
            window.Dispatcher.BeginInvoke(DispatcherPriority.ApplicationIdle, new Action(() => frame.Continue = false));
            Dispatcher.PushFrame(frame);
            var titleBar = (Wpf.Ui.Controls.TitleBar)window.Template.FindName("FluentTitleBar", window);
            if (Environment.OSVersion.Version.Build >= 22621)
            {
                int result = DwmGetWindowAttribute(new WindowInteropHelper(window).Handle, 20, out int nativeDark, sizeof(int));
                Console.WriteLine($"Theme={(dark ? "dark" : "light")}; Foreground={((SolidColorBrush)titleBar.Foreground).Color}; DWM dark={nativeDark}; HRESULT={result}");
                Check.Equal(0, result, "The native title-bar theme must be readable when Mica is supported.");
                Check.Equal(dark ? 1 : 0, nativeDark,
                    $"The native title-bar backdrop must match the WPF theme: dark={dark}, DWM dark={nativeDark}.");
            }
            else
            {
                var expected = (SolidColorBrush)application.FindResource("WindowBackgroundBrush");
                Check.Equal(expected.Color, ((SolidColorBrush)window.Background).Color,
                    "Without Mica the title bar must retain the solid themed background.");
            }
            Check.Equal(foreground, WinAPIFunctions.GetForegroundWindow(), "The updater fixture must not steal foreground focus.");
        }
        finally
        {
            window.Close();
            application.Shutdown();
        }
    }

    [DllImport("dwmapi.dll")]
    private static extern int DwmGetWindowAttribute(IntPtr hwnd, int attribute, out int value, int size);

    private static void WindowContract()
    {
        string file = SourcePath("Source/AutoActions.Updater/UpdaterWindow.xaml");
        Check.True(File.Exists(file));
        XElement root = XDocument.Load(file).Root!;
        Check.Equal("{StaticResource FluentWindowStyle}", (string?)root.Attribute("Style"));
        Check.Equal("620", (string?)root.Attribute("Width"));
        Check.Equal("460", (string?)root.Attribute("Height"));
        Check.Equal("520", (string?)root.Attribute("MinWidth"));
        Check.Equal("360", (string?)root.Attribute("MinHeight"));
    }

    private static void Idle()
    {
        using var surface = new FluentTestSurface(width: 520, height: 360);
        var window = Mount(surface, false, []);
        Check.False(window.IsBusy);
        Check.True(window.CloseButton.IsEnabled && window.HeadingText.Text.Contains("主程序"));
        Check.Equal(Visibility.Collapsed, window.ProgressPanel.Visibility);
        window.ApplyProgress(new UpdateProgress(UpdateStage.Downloading, Completed: 10, Total: 20));
        Check.False(window.IsBusy);
        surface.AssertVisible(window.HeadingText, "Idle Chinese instruction");
        surface.AssertVisible(window.CloseButton, "Idle close action");
        surface.Capture("updater-idle");
        window.CloseButton.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
        Check.False(window.IsVisible);
    }

    private static void ProgressSurface(bool dark, int width)
    {
        using var directory = new TestDirectory();
        using var surface = new FluentTestSurface(dark, width, width == 620 ? 460 : 360, width == 620 ? 1 : 1.5);
        var window = Mount(surface, dark, ["false", "unused-fixture.zip", directory.Path, "UnusedFixture"]);
        try
        {
            string suffix = $"{(dark ? "dark" : "light")}-{width}";
            Check.True(window.IsBusy);
            Check.False(window.CloseButton.IsEnabled);
            Check.Equal(directory.Path, window.InstallationText.Text);
            var titleBar = (Wpf.Ui.Controls.TitleBar)window.Template.FindName("FluentTitleBar", window);
            Check.False(titleBar.ShowClose);
            window.Close();
            surface.Refresh();
            Check.True(window.IsVisible, "Busy Window.Closing must cancel system close.");
            foreach (UpdateStage stage in Enum.GetValues<UpdateStage>())
            {
                if (stage is UpdateStage.Completed or UpdateStage.Failed) continue;
                window.ApplyProgress(new UpdateProgress(stage, "中文更新包 / 示例文件.dll", 2, 8));
                Check.Equal(stage, window.CurrentStage);
                Check.Equal(25d, window.StageProgress.Value);
                Check.False(window.StageProgress.IsIndeterminate);
                if (stage == UpdateStage.Downloading || (!dark && width == 620))
                    surface.Capture($"updater-{stage}-{suffix}");
            }
            window.ApplyProgress(new UpdateProgress(UpdateStage.Downloading, Completed: 512));
            Check.True(window.StageProgress.IsIndeterminate && window.ProgressText.Text.Contains("总量未知"));
            Check.Equal(0d, window.StageProgress.Value);
            surface.Capture($"updater-unknown-{suffix}");
            window.ApplyProgress(new UpdateProgress(UpdateStage.Completed));
            Check.True(window.IsBusy && window.IsVisible, "Completed progress cannot close before the result.");
            window.ApplyProgress(new UpdateProgress(UpdateStage.Failed));
            Check.True(window.IsBusy && window.IsVisible, "Failed progress must wait for the result.");
            var error = new IOException("Technical fixture error: 中文.dll", new UnauthorizedAccessException("inner detail"));
            window.Complete(new UpdateResult(1, error, UpdateStage.Restarting, true, false));
            Check.True(window.SummaryText.Text.Contains("文件已更新") && window.SummaryText.Text.Contains("启动失败"));
            Check.True(window.ErrorDetails.Text.Contains(error.ToString()));
            Check.True(window.CloseButton.IsEnabled && titleBar.ShowClose && window.ErrorDetails.IsReadOnly);
            window.ErrorDetails.SelectAll();
            Check.True(ApplicationCommands.Copy.CanExecute(null, window.ErrorDetails));
            window.ApplyProgress(new UpdateProgress(UpdateStage.Installing, "late callback", 7, 8));
            Check.Equal(UpdateStage.Restarting, window.CurrentStage);
            Check.Equal(Visibility.Collapsed, window.ProgressPanel.Visibility);
            surface.Refresh();
            surface.AssertVisible(window.CloseButton, "Failure close action");
            surface.AssertVisible(window.CopyErrorButton, "Copy details action");
            surface.Capture($"updater-failure-top-{suffix}");
            window.BodyScrollViewer.ScrollToBottom();
            surface.Refresh();
            surface.AssertVisible(window.ErrorDetails, "Scrollable technical details");
            surface.Capture($"updater-failure-details-{suffix}");
        }
        finally
        {
            if (window.IsBusy) window.Complete(new UpdateResult(1, null, UpdateStage.Preparing, false, false));
        }
    }

    private static void Failure(bool installed, bool started)
    {
        using var surface = new FluentTestSurface(width: 620, height: 460);
        var window = Mount(surface, false, ["invalid harmless fixture"]);
        var stage = started ? UpdateStage.CleaningTemporary : UpdateStage.Preparing;
        window.Complete(new UpdateResult(7, new IOException("Harmless failure fixture"), stage, installed, started));
        Check.False(window.IsBusy);
        Check.True(window.IsVisible && window.CloseButton.IsEnabled);
        Check.False(window.SummaryText.Text.Contains("回滚"));
        Check.True(window.ErrorDetails.Text.Contains(stage.ToString()));
        if (started) Check.True(window.SummaryText.Text.Contains("已启动"));
        else Check.False(window.SummaryText.Text.Contains("文件已更新"));
        surface.Capture($"updater-failure-{stage}");
        window.Close();
        Check.False(window.IsVisible);
    }

    private static void Success()
    {
        using var surface = new FluentTestSurface(width: 620, height: 460);
        var window = Mount(surface, false, ["invalid harmless fixture"]);
        window.ApplyProgress(new UpdateProgress(UpdateStage.Completed));
        Check.True(window.IsBusy && window.IsVisible);
        window.Complete(new UpdateResult(0, null, UpdateStage.Completed, true, true));
        Check.False(window.IsBusy || window.IsVisible);
    }

    internal static UpdaterWindow Mount(FluentTestSurface surface, bool dark, string[] args)
    {
        var resources = UpdaterApplication.CreateResources(dark);
        Check.Equal(dark ? 4 : 3, resources.MergedDictionaries.Count);
        Check.True(resources.MergedDictionaries[0] is Wpf.Ui.Markup.ThemesDictionary);
        Check.True(resources.MergedDictionaries[1] is Wpf.Ui.Markup.ControlsDictionary);
        Check.True(resources.MergedDictionaries[2].Source.OriginalString.Contains("/AutoActions.Updater;component/Controls/"));
        if (dark) Check.True(resources.MergedDictionaries[^1].Source.OriginalString.Contains("DarkColors"));
        System.Windows.Application.Current.Resources = resources;
        var window = new UpdaterWindow(args);
        surface.MountWindow(window);
        // RTB cannot capture DWM Mica; use the shared solid fallback for off-screen evidence.
        window.SetResourceReference(Control.BackgroundProperty, "WindowBackgroundBrush");
        surface.Refresh();
        Check.Equal(FluentTestSurface.Resource<System.Windows.Media.FontFamily>("WinUIFontFamily").Source, window.FontFamily.Source);
        Check.Equal(FluentTestSurface.Resource<System.Windows.Media.FontFamily>("WinUIDisplayFontFamily").Source, window.HeadingText.FontFamily.Source);
        return window;
    }

    private static string SourcePath(string relative, [CallerFilePath] string caller = "") => Path.Combine(
        Environment.GetEnvironmentVariable("AUTOACTIONS_UI_SOURCE_ROOT")
        ?? Path.GetFullPath(Path.Combine(Path.GetDirectoryName(caller)!, "..", "..")), relative);
}
