using System.ComponentModel;
using System.Reflection;
using System.Runtime.CompilerServices;
using System.Runtime.InteropServices;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Data;
using System.Windows.Interop;
using System.Windows.Markup;
using System.Windows.Media;
using CodectoryCore.UI.Wpf;
using Wpf.Ui.Controls;

namespace AutoActions.RegressionTests;

internal static class WindowMotionTests
{
    public static IEnumerable<(string Name, Action Body)> Cases()
    {
        yield return ("WindowMotion.native_caption_and_chrome_contract", NativeCaption);
        foreach (bool dark in new[] { false, true })
            yield return ($"WindowMotion.caption_hover_and_press.{(dark ? "dark" : "light")}", () => CaptionHover(dark));
        yield return ("WindowMotion.native_caption_press_and_cancel", CaptionPress);
        yield return ("WindowMotion.disabled_animations_finish_immediately", ReducedMotion);
        yield return ("WindowMotion.reenabled_motion_release_restores_base_opacity", ReenabledMotion);
        yield return ("WindowMotion.cancelled_close_hides_without_exiting", CloseToTray);
        yield return ("WindowMotion.repeated_show_hide_keeps_window_clickable", RepeatedShowHide);
        yield return ("WindowMotion.updater_busy_close_remains_cancelled", BusyUpdater);
    }

    private static void NativeCaption()
    {
        using var surface = new FluentTestSurface();
        MainWindowBase window = Mount(surface);
        int style = GetWindowLong(new WindowInteropHelper(window).Handle, -16);
        Console.WriteLine($"WindowStyle={window.WindowStyle}; GWL_STYLE=0x{style:X8}; ClientAreaAnimation={SystemParameters.ClientAreaAnimation}; MinimizeAnimation={SystemParameters.MinimizeAnimation}");
        Check.Equal(0x00C00000, style & 0x00C00000, "WS_CAPTION must remain present for native DWM transitions.");
        Check.Equal(0x000F0000, style & 0x000F0000, "Keep system menu, resize, minimize and maximize capabilities.");
        Check.False(window.AllowsTransparency, "Do not replace the native window with a layered screenshot surface.");
        var chrome = System.Windows.Shell.WindowChrome.GetWindowChrome(window);
        Check.Equal(48d, chrome.CaptionHeight);
        Check.Equal(TimeSpan.FromMilliseconds(120), ((Duration)Application.Current.FindResource("FluentFeedbackDuration")).TimeSpan);
        Check.False(Application.Current.Resources.MergedDictionaries.Last().Contains("FluentWindowTransitionDuration"), "Native window transitions must not expose an unused app-side duration.");
        Check.Equal(new Thickness(6), chrome.ResizeBorderThickness);
        Check.False(chrome.UseAeroCaptionButtons);
        Check.False(TitleBar(window).ForceShutdown);
        Check.True(FluentTestSurface.Descendants<System.Windows.Documents.AdornerDecorator>(window).Any());
        foreach (var (name, hit) in new[] { ("PART_MinimizeButton", 8), ("PART_MaximizeButton", 9), ("PART_CloseButton", 20) })
            Check.Equal((IntPtr)hit, Send(window, 0x0084, hit, Button(window, name)), "Keep native caption hit testing, including HTMAXBUTTON for Snap.");
    }

    private static void CaptionHover(bool dark)
    {
        using var surface = new FluentTestSurface(dark);
        MainWindowBase window = Mount(surface);
        window.SetResourceReference(Window.BackgroundProperty, "WindowBackgroundBrush");
        string theme = dark ? "dark" : "light";
        surface.Capture($"WindowMotion.caption.{theme}.normal");
        foreach (var (name, hit, restore) in new[] { ("PART_MinimizeButton", 8, false), ("PART_MaximizeButton", 9, false), ("PART_MaximizeButton", 9, true), ("PART_CloseButton", 20, false) })
        {
            TitleBar(window).SetCurrentValue(Wpf.Ui.Controls.TitleBar.IsMaximizedProperty, restore);
            surface.Refresh();
            TitleBarButton button = Button(window, name);
            if (restore) Check.Equal(TitleBarButtonType.Restore, button.ButtonType);
            string state = restore ? "9.restore" : hit.ToString();
            Send(window, 0x0084, hit, button);
            Pump(surface, 180);
            Check.True(button.Background is SolidColorBrush { Color.A: > 0 }, "The real native hover path must not resolve to Transparent.");
            surface.Capture($"WindowMotion.caption.{theme}.{state}.hover");
            Send(window, 0x00A1, hit, button);
            Pump(surface, 180);
            Check.True(button.Opacity < 0.9, $"Pressed opacity must remain visible while held; received {button.Opacity}.");
            surface.Capture($"WindowMotion.caption.{theme}.{state}.pressed");
            Send(window, 0x02A2, 0, button);
            Pump(surface, 180);
            Check.True(button.Background is SolidColorBrush { Color.A: 0 });
            Check.Equal(1d, button.Opacity);
        }
    }

    private static void CaptionPress()
    {
        using var surface = new FluentTestSurface();
        MainWindowBase window = Mount(surface);
        TitleBarButton button = Button(window, "PART_MaximizeButton");
        Send(window, 0x0084, 9, button);
        Send(window, 0x00A1, 9, button);
        Pump(surface, 180);
        Check.True(button.Opacity < 0.9, "Native caption down must have pressed feedback, not only an unobservable IsPressed trigger.");
        Send(window, 0x02A2, 0, button);
        Pump(surface, 180);
        Check.Equal(1d, button.Opacity, "Leaving/cancelling the caption press must restore its normal opacity.");
        Check.True(window.IsHitTestVisible && button.IsHitTestVisible);
        Check.Equal(WindowState.Normal, window.WindowState, "Cancelling a press must not maximize the window.");
    }

    private static void ReducedMotion()
    {
        Type? motion = typeof(MainWindowBase).Assembly.GetType("CodectoryCore.UI.Wpf.WindowMotion");
        MethodInfo? duration = motion?.GetMethod("FeedbackDuration", BindingFlags.Static | BindingFlags.NonPublic);
        Check.True(duration != null, "Feedback needs a testable reduced-motion duration policy.");
        Check.Equal(TimeSpan.Zero, (TimeSpan)duration!.Invoke(null, [false])!);
        Check.Equal(TimeSpan.FromMilliseconds(120), (TimeSpan)duration.Invoke(null, [true])!);
        using var surface = new FluentTestSurface();
        MainWindowBase window = Mount(surface);
        var button = Button(window, "PART_MinimizeButton");
        MethodInfo apply = motion!.GetMethod("AnimateOpacity", BindingFlags.Static | BindingFlags.NonPublic)!;
        apply.Invoke(null, [button, 0.72, (TimeSpan)duration.Invoke(null, [false])!, true]);
        Check.Equal(0.72, button.Opacity, "Disabled animation must apply feedback in the calling turn, without a dispatcher tick.");
        apply.Invoke(null, [button, 1d, TimeSpan.Zero, false]);
        Check.Equal(1d, button.Opacity);
        Check.False(button.HasAnimatedProperties, "Cancelled feedback must not leave an animation clock attached.");
        window.Hide();
        Check.False(window.IsVisible, "Native hiding must finish synchronously, without an app-side timer.");
        window.Show();
        Check.True(window.IsVisible && window.Opacity == 1 && window.IsHitTestVisible);
    }

    private static void ReenabledMotion()
    {
        using var surface = new FluentTestSurface();
        MainWindowBase window = Mount(surface);
        TitleBarButton button = Button(window, "PART_MinimizeButton");
        button.Opacity = 1d;
        Type motion = typeof(MainWindowBase).Assembly.GetType("CodectoryCore.UI.Wpf.WindowMotion")!;
        MethodInfo apply = motion.GetMethod("AnimateOpacity", BindingFlags.Static | BindingFlags.NonPublic)!;
        apply.Invoke(null, [button, 0.72, TimeSpan.Zero, true]);
        Check.Equal(0.72, (double)button.GetAnimationBaseValue(UIElement.OpacityProperty));
        apply.Invoke(null, [button, 1d, TimeSpan.FromMilliseconds(120), false]);
        Check.Equal(1d, (double)button.GetAnimationBaseValue(UIElement.OpacityProperty), "Release must restore base opacity before its first animation tick.");
        Pump(surface, 180);
        Check.Equal(1d, (double)button.GetAnimationBaseValue(UIElement.OpacityProperty), "Re-enabling animation before release must restore the normal base opacity.");
        Check.Equal(1d, button.Opacity, "FillBehavior.Stop must not return to the disabled-motion pressed opacity.");
    }

    private static void CloseToTray()
    {
        using var surface = new FluentTestSurface();
        MainWindowBase window = Mount(surface);
        bool closed = false;
        IntPtr handle = new WindowInteropHelper(window).Handle;
        window.Closed += (_, _) => closed = true;
        int closeRequests = 0;
        CancelEventHandler hide = (_, e) => { closeRequests++; e.Cancel = true; window.Hide(); };
        window.Closing += hide;
        var close = Button(window, "PART_CloseButton");
        Send(window, 0x0084, 20, close);
        Send(window, 0x00A1, 20, close);
        Send(window, 0x00A2, 20, close);
        surface.Refresh();
        Check.Equal(1, closeRequests, "Native close must still reach the existing Closing handler exactly once.");
        Check.False(closed);
        Check.False(window.IsVisible);
        Check.Equal(handle, new WindowInteropHelper(window).Handle);
        Check.True(Application.Current != null, "Closing to tray must not call Application.Shutdown.");
        window.Show();
        surface.Refresh();
        Check.True(window.IsVisible && window.Opacity == 1 && window.IsHitTestVisible);
        Send(window, 0x0084, 20, close);
        Send(window, 0x00A1, 20, close);
        Send(window, 0x00A2, 20, close);
        surface.Refresh();
        Check.Equal(2, closeRequests, "Reopened windows must continue accepting caption clicks.");
        Check.False(window.IsVisible || closed);
        window.Closing -= hide;
    }

    private static void RepeatedShowHide()
    {
        using var surface = new FluentTestSurface();
        MainWindowBase window = Mount(surface);
        var visible = new ToggleButton { IsChecked = true };
        window.SetBinding(Window.VisibilityProperty, new Binding(nameof(ToggleButton.IsChecked))
        { Source = visible, Mode = BindingMode.TwoWay, Converter = new VisibilityBooleanConverter() });
        for (int index = 0; index < 6; index++)
        {
            window.Hide();
            Check.False(window.IsVisible);
            Check.Equal(false, visible.IsChecked);
            visible.IsChecked = true;
            surface.Refresh();
            Check.True(window.IsVisible && window.Opacity == 1 && window.IsHitTestVisible);
        }
        Check.True(BindingOperations.IsDataBound(window, Window.VisibilityProperty));
        CancelEventHandler cancel = (_, e) => e.Cancel = true;
        window.Closing += cancel;
        window.Close();
        Check.True(window.IsVisible && window.Opacity == 1 && window.IsHitTestVisible);
        Check.Equal((IntPtr)9, Send(window, 0x0084, 9, Button(window, "PART_MaximizeButton")));
        window.Closing -= cancel;
    }

    private static void BusyUpdater()
    {
        using var surface = new FluentTestSurface();
        LoadStyles();
        var window = new AutoActions.Updater.UpdaterWindow(["--fixture-only", "unused", "unused"]);
        surface.MountWindow(window);
        window.Close();
        Check.True(window.IsBusy && window.IsVisible && window.IsHitTestVisible);
        Check.False(TitleBar(window).ShowClose);
        window.Complete(new AutoActions.Updater.UpdateResult(1, new InvalidOperationException("fixture"), AutoActions.Updater.UpdateStage.Preparing, false, false));
    }

    private static MainWindowBase Mount(FluentTestSurface surface)
    {
        ResourceDictionary styles = LoadStyles();
        var window = new MainWindowBase { Style = (Style)styles["FluentWindowStyle"], Title = "AutoActions 窗口动效", Content = new Border() };
        surface.MountWindow(window);
        return window;
    }

    private static ResourceDictionary LoadStyles([CallerFilePath] string caller = "")
    {
        string root = Environment.GetEnvironmentVariable("AUTOACTIONS_UI_SOURCE_ROOT")
            ?? System.IO.Path.GetFullPath(System.IO.Path.Combine(System.IO.Path.GetDirectoryName(caller)!, "..", ".."));
        var styles = (ResourceDictionary)XamlReader.Parse(System.IO.File.ReadAllText(System.IO.Path.Combine(root, "Source", "AutoActions", "Controls", "2_DefaultControls.xaml")));
        Application.Current.Resources.MergedDictionaries.Add(styles);
        return styles;
    }

    private static TitleBar TitleBar(Window window) => (TitleBar)window.Template.FindName("FluentTitleBar", window);
    private static TitleBarButton Button(Window window, string name) => (TitleBarButton)TitleBar(window).Template.FindName(name, TitleBar(window));
    private static IntPtr Send(Window window, int message, int hit, FrameworkElement button)
    {
        Point point = button.PointToScreen(new Point(button.ActualWidth / 2, button.ActualHeight / 2));
        int packed = unchecked((ushort)(short)Math.Round(point.X) | ((ushort)(short)Math.Round(point.Y) << 16));
        return SendMessage(new WindowInteropHelper(window).Handle, message, (IntPtr)hit, (IntPtr)packed);
    }

    private static void Pump(FluentTestSurface surface, int milliseconds)
    {
        var elapsed = System.Diagnostics.Stopwatch.StartNew();
        while (elapsed.ElapsedMilliseconds < milliseconds) { surface.Refresh(); Thread.Sleep(10); }
        surface.Refresh();
    }

    [DllImport("user32.dll", EntryPoint = "GetWindowLongW")]
    private static extern int GetWindowLong(IntPtr window, int index);
    [DllImport("user32.dll", EntryPoint = "SendMessageW")]
    private static extern IntPtr SendMessage(IntPtr window, int message, IntPtr wParam, IntPtr lParam);
}
