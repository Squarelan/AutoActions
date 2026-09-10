using System.Runtime.ExceptionServices;
using System.Runtime.InteropServices;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Interop;
using System.Windows.Markup;
using System.Windows.Media;
using System.Windows.Threading;
using CodectoryCore.UI.Wpf;
using Drawing = System.Drawing;

namespace AutoActions.RegressionTests;

internal static class DialogChromeTests
{
    public static IEnumerable<(string Name, Action Body)> Cases()
    {
        foreach (string kind in new[] { "info", "logs", "license", "application", "action", "uwp", "nested-uwp" })
        foreach (bool dark in new[] { false, true })
            yield return ($"DialogChrome.{kind}.{(dark ? "dark" : "light")}.real_modal_caption", () => Modal(kind, dark));
    }

    private static void Modal(string kind, bool dark)
    {
        using var surface = new FluentTestSurface(dark, 1080, 1000);
        var resources = Application.Current.Resources;
        resources["BitmapToBitmapImageConverter"] = new BitmapToBitmapImageConverter();
        var style = new Style(typeof(Window), (Style)resources["FluentWindowStyle"]);
        style.Setters.Add(new Setter(Window.ShowActivatedProperty, false));
        resources["FluentWindowStyle"] = style;
        string view = kind switch
        {
            "info" => "AutoActionsInfoView", "logs" => "AutoActionsLogsView", "license" => "AutoActionsLicenseView",
            "application" or "nested-uwp" => "ApplicationAdderView", "action" => "ProfileActionAdderView", "uwp" => "UWPApplicationDialogView",
            _ => throw new InvalidOperationException("Unknown dialog fixture.")
        };
        EventManager.RegisterClassHandler(typeof(Window), Window.LoadedEvent, new RoutedEventHandler((sender, _) =>
        {
            if (sender is Window loaded)
                WinAPIFunctions.UseImmersiveDarkMode(new WindowInteropHelper(loaded).Handle, dark);
        }));
        resources[new DataTemplateKey(typeof(Demo))] = XamlReader.Parse($"""
            <DataTemplate xmlns="http://schemas.microsoft.com/winfx/2006/xaml/presentation" xmlns:v="clr-namespace:AutoActions.Views;assembly=AutoActions"><v:{view}/></DataTemplate>
            """);
        var owner = new MainWindowBase { Style = style, Title = "Safe owner" };
        surface.MountWindow(owner);
        Application.Current.MainWindow = owner;
        for (int opening = 0; opening < 2; opening++)
        {
            Exception? failure = null;
            Window? dialog = null;
            Application.Current.Dispatcher.BeginInvoke(DispatcherPriority.ApplicationIdle, new Action(() =>
            {
                try
                {
                    dialog = Application.Current.Windows.Cast<Window>().Single(window => window != owner && window.IsVisible);
                    Check.True(ReferenceEquals(owner, dialog.Owner), "Exercise the real owned ShowDialog path, not a standalone test Window.");
                    dialog.UpdateLayout();
                    DwmFlush();
                    AssertSingleCaption(dialog, dark, kind + $"-open{opening}");
                    MicaBackdropHelper.TryApply(dialog);
                    Refresh(dialog);
                    AssertSingleCaption(dialog, dark, kind + $"-open{opening}-reapplied");
                    dialog.Width += 60;
                    dialog.Height = Math.Max(700, dialog.Height - 100);
                    Refresh(dialog);
                    AssertSingleCaption(dialog, dark, kind + $"-open{opening}-resized");
                    Check.True(dialog.Owner == owner && !IsWindowEnabled(new WindowInteropHelper(owner).Handle), "Modal ownership must remain unchanged after resizing.");
                    if (kind == "nested-uwp") NestedUwp(owner, dialog, dark);
                }
                catch (Exception error) { failure = error; }
                finally { dialog?.Close(); }
            }));
            new DialogService().ShowDialogModal(new Demo { Title = kind },
                new Drawing.Size(kind == "info" ? 600 : kind is "logs" or "license" ? 700 : 800,
                    kind is "info" or "logs" or "license" ? 1000 : 600));
            if (failure != null) ExceptionDispatchInfo.Capture(failure).Throw();
            Check.True(IsWindowEnabled(new WindowInteropHelper(owner).Handle), "Closing a modal dialog must return control to the owner.");
        }
    }

    private static void NestedUwp(Window owner, Window parent, bool dark)
    {
        var key = new DataTemplateKey(typeof(Demo));
        var templates = Application.Current.Resources;
        object original = templates[key];
        templates[key] = XamlReader.Parse("""
            <DataTemplate xmlns="http://schemas.microsoft.com/winfx/2006/xaml/presentation" xmlns:v="clr-namespace:AutoActions.Views;assembly=AutoActions"><v:UWPApplicationDialogView/></DataTemplate>
            """);
        Exception? error = null;
        Window? child = null;
        Application.Current.Dispatcher.BeginInvoke(DispatcherPriority.ApplicationIdle, new Action(() =>
        {
            try
            {
                child = Application.Current.Windows.Cast<Window>().Single(window => window != owner && window != parent && window.IsVisible);
                AssertSingleCaption(child, dark, "nested-uwp-child");
                Check.False(IsWindowEnabled(new WindowInteropHelper(parent).Handle), "A nested dialog must disable the application picker while open.");
            }
            catch (Exception failure) { error = failure; }
            finally { child?.Close(); }
        }));
        try { new DialogService().ShowDialogModal(new Demo { Title = "UWP" }, new Drawing.Size(800, 600)); }
        finally { templates[key] = original; }
        if (error != null) ExceptionDispatchInfo.Capture(error).Throw();
        Check.True(IsWindowEnabled(new WindowInteropHelper(parent).Handle), "Closing UWP selection must return to the application picker.");
        AssertSingleCaption(parent, dark, "nested-uwp-parent-return");
    }

    private static void Refresh(Window window)
    {
        var frame = new DispatcherFrame();
        window.Dispatcher.BeginInvoke(DispatcherPriority.ApplicationIdle, new Action(() => frame.Continue = false));
        Dispatcher.PushFrame(frame);
        window.UpdateLayout();
        DwmFlush();
    }

    private static void AssertSingleCaption(Window window, bool dark, string name)
    {
        NativeWindowCornerTests.AssertNativeCorners(window);
        var title = FluentTestSurface.Descendants<Wpf.Ui.Controls.TitleBar>(window).Single();
        var button = (FrameworkElement)title.Template.FindName("PART_MinimizeButton", title);
        Rect bounds = button.TransformToAncestor(window).TransformBounds(new Rect(button.RenderSize));
        DpiScale dpi = VisualTreeHelper.GetDpi(window);
        using var bitmap = new Drawing.Bitmap((int)Math.Ceiling(window.ActualWidth * dpi.DpiScaleX),
            (int)Math.Ceiling(window.ActualHeight * dpi.DpiScaleY));
        using (var graphics = Drawing.Graphics.FromImage(bitmap))
        {
            IntPtr dc = graphics.GetHdc();
            try { Check.True(PrintWindow(new WindowInteropHelper(window).Handle, dc, 2), "Native caption capture must succeed."); }
            finally { graphics.ReleaseHdc(dc); }
        }
        string? directory = Environment.GetEnvironmentVariable("AUTOACTIONS_EDITOR_EVIDENCE");
        if (!string.IsNullOrEmpty(directory))
        {
            Directory.CreateDirectory(directory);
            bitmap.Save(Path.Combine(directory, $"dialog-{name}-{(dark ? "dark" : "light")}.png"), Drawing.Imaging.ImageFormat.Png);
        }
        Drawing.Color background = bitmap.GetPixel((int)((bounds.Left + 4) * dpi.DpiScaleX),
            (int)((bounds.Top + 8) * dpi.DpiScaleY));
        var columns = new HashSet<int>();
        for (int y = (int)((bounds.Top + 8) * dpi.DpiScaleY); y < (bounds.Top + 22) * dpi.DpiScaleY; y++)
        for (int x = (int)((bounds.Left + 4) * dpi.DpiScaleX); x < (bounds.Right - 4) * dpi.DpiScaleX; x++)
        {
            Drawing.Color pixel = bitmap.GetPixel(x, y);
            if (Math.Abs(pixel.R - background.R) + Math.Abs(pixel.G - background.G) + Math.Abs(pixel.B - background.B) >= 12)
                columns.Add(x);
        }
        double width = columns.Count == 0 ? 0 : (columns.Max() - columns.Min() + 1) / dpi.DpiScaleX;
        Console.WriteLine($"Native minimize glyph width: {width:0.##} DIP; columns: {columns.Count}; dialog: {name}");
        Check.True(width >= 6, "The native capture must contain the visible WPF minimize glyph, not an empty frame.");
        Check.True(width <= 14, $"The minimize glyph spans {width:0.##} DIP: DWM is drawing an extra caption over the WPF button.");
    }

    public sealed class Demo : DialogViewModelBase
    {
        public Version Version => new(1, 11, 1);
        public Version NewestVersion => Version;
        public bool NewUpdateAvailabe => false;
        public DateTime LastReleaseDate => new(2026, 9, 10);
        public string ChangeLog => "Safe dialog chrome fixture";
        public object[] Entries => [];
        public object? LoadedCommand => null;
    }

    [DllImport("user32.dll")]
    private static extern bool IsWindowEnabled(IntPtr hwnd);
    [DllImport("user32.dll")]
    private static extern bool PrintWindow(IntPtr hwnd, IntPtr dc, uint flags);
    [DllImport("dwmapi.dll")]
    private static extern int DwmFlush();
}
