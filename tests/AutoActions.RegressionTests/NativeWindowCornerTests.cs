using System.Runtime.InteropServices;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Interop;
using System.Windows.Media;
using AutoActions.Updater;
using CodectoryCore.UI.Wpf;

namespace AutoActions.RegressionTests;

internal static class NativeWindowCornerTests
{
    public static IEnumerable<(string Name, Action Body)> Cases()
    {
        foreach (string kind in new[] { "main", "dialog", "updater" })
        foreach (bool dark in new[] { false, true })
            yield return ($"NativeCorners.{kind}.{(dark ? "dark" : "light")}", () => WindowCorners(kind, dark));
        yield return ("NativeCorners.no_custom_region_blocks_system_rounding", RegionContract);
        yield return ("NativeCorners.dwm_glass_excludes_custom_caption", CaptionGlassContract);
    }

    private static Window CreateWindow(string kind)
    {
        if (kind == "updater") return new UpdaterWindow([]);
        Window window = kind == "main" ? new MainWindowBase() : new Window();
        window.Style = (Style)Application.Current.FindResource("FluentWindowStyle");
        window.Title = "AutoActions native window fixture";
        window.Content = new TextBlock { Text = "Native Windows 11 corners", Margin = new Thickness(24) };
        if (kind == "dialog") window.SourceInitialized += (_, _) => MicaBackdropHelper.TryApply(window);
        return window;
    }

    private static void WindowCorners(string kind, bool dark)
    {
        using var surface = new FluentTestSurface(dark, 720, 460);
        var window = CreateWindow(kind);
        surface.MountWindow(window);
        AssertNativeCorners(window);
        window.Width += 40;
        window.Height += 30;
        surface.Refresh();
        AssertNativeCorners(window);
        window.Hide();
        window.Show();
        surface.Refresh();
        AssertNativeCorners(window);
    }

    private static void CaptionGlassContract()
    {
        using var surface = new FluentTestSurface(width: 720, height: 460);
        var window = CreateWindow("main");
        surface.MountWindow(window);
        var chrome = System.Windows.Shell.WindowChrome.GetWindowChrome(window);
        Check.Equal(0d, chrome.GlassFrameThickness.Top,
            "DWM glass must not cover the custom title bar and paint a second set of caption buttons.");
        Check.True(chrome.GlassFrameThickness.Bottom > 0,
            "Keep a nonzero glass edge so WindowChrome does not create a rounding-blocking window region.");
        AssertNativeCorners(window);
    }

    private static void RegionContract()
    {
        using var surface = new FluentTestSurface(width: 720, height: 460);
        var window = CreateWindow("main");
        surface.MountWindow(window);
        if (Environment.OSVersion.Version.Build < 22000) return;
        Check.Equal(0, WindowRegion(new WindowInteropHelper(window).Handle),
            "WindowChrome must not create a custom HRGN that prevents native DWM corner rounding.");
    }

    internal static void AssertNativeCorners(Window window)
    {
        Check.Equal(WindowState.Normal, window.WindowState);
        Check.False(window.AllowsTransparency, "Main windows must not use per-pixel layered transparency for fake corners.");
        var glass = System.Windows.Shell.WindowChrome.GetWindowChrome(window).GlassFrameThickness;
        Check.Equal(0d, glass.Top, "Only the app may draw caption buttons.");
        Check.Equal(Math.Max(1, window.ActualHeight), glass.Bottom,
            "Bottom-only glass must cover the full window at every size, without a fixed screen-height limit.");
        if (Environment.OSVersion.Version.Build < 22000) return;
        IntPtr handle = new WindowInteropHelper(window).Handle;
        int result = DwmGetWindowAttribute(handle, 33, out int preference, sizeof(int));
        int region = WindowRegion(handle);
        Console.WriteLine($"Window={window.GetType().Name}; cornerPreference={preference}; region={region}; HRESULT={result}");
        Check.Equal(0, result);
        Check.Equal(2, preference, "Windows 11 normal windows must explicitly request DWMWCP_ROUND.");
        Check.Equal(0, region, "Custom window regions disable native rounded corners even when DWM is requested.");
        if (Environment.OSVersion.Version.Build >= 22621)
        {
            Check.Equal(0, DwmGetWindowAttribute(handle, 38, out int backdrop, sizeof(int)));
            Check.Equal(2, backdrop, "Requesting rounded corners must preserve the existing Mica backdrop.");
            Check.True(window.Background is SolidColorBrush { Color.A: 0 }, "Mica must remain visible behind the client area.");
        }
    }

    private static int WindowRegion(IntPtr handle)
    {
        IntPtr region = CreateRectRgn(0, 0, 0, 0);
        Check.True(region != IntPtr.Zero);
        try { return GetWindowRgn(handle, region); }
        finally { DeleteObject(region); }
    }

    [DllImport("dwmapi.dll")]
    private static extern int DwmGetWindowAttribute(IntPtr hwnd, int attribute, out int value, int size);
    [DllImport("user32.dll")]
    private static extern int GetWindowRgn(IntPtr hwnd, IntPtr region);
    [DllImport("gdi32.dll")]
    private static extern IntPtr CreateRectRgn(int left, int top, int right, int bottom);
    [DllImport("gdi32.dll")]
    private static extern bool DeleteObject(IntPtr value);
}
