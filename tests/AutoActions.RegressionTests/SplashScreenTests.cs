using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using System.Windows.Threading;
using AutoActions.ProjectResources;
using AutoActions.Updater;
using SplashWindow = CodectoryCore.UI.Wpf.SplashScreen;

namespace AutoActions.RegressionTests;

internal static class SplashScreenTests
{
    public static IEnumerable<(string Name, Action Body)> Cases()
    {
        foreach (bool updating in new[] { false, true })
        foreach (bool dark in new[] { false, true })
        foreach (double scale in new[] { 1d, 1.5d })
            yield return ($"Splash.rounded_{(updating ? "updating" : "startup")}.{(dark ? "dark" : "light")}.{scale * 100:0}pct",
                () => RoundedImage(updating, dark, scale));
    }

    private static void RoundedImage(bool updating, bool dark, double scale)
    {
        LanguageOption.ApplyLanguage("zh-Hans");
        var application = new System.Windows.Application
        {
            ShutdownMode = ShutdownMode.OnExplicitShutdown,
            Resources = UpdaterApplication.CreateResources(dark)
        };
        var window = new SplashWindow
        {
            ShowActivated = false, Topmost = false,
            WindowStartupLocation = WindowStartupLocation.Manual, Left = -30000, Top = -30000
        };
        IntPtr foreground = WinAPIFunctions.GetForegroundWindow();
        try
        {
            using var bitmap = ProjectLocales.SplashScreen;
            window.SetImageFromBitmap(bitmap);
            if (updating) window.Text = ProjectLocales.Updating;
            window.Show();
            Refresh(window);
            Image image = FluentTestSurface.Descendants<Image>(window).Single();
            TextBlock text = FluentTestSurface.Descendants<TextBlock>(window).Single();
            Check.Equal(320d, image.ActualWidth);
            Check.Equal(160d, image.ActualHeight);
            Check.True(window.AllowsTransparency && window.WindowStyle == WindowStyle.None);
            Check.False(window.ShowInTaskbar);
            Check.Equal(updating ? Visibility.Visible : Visibility.Collapsed, text.Visibility);
            if (updating)
            {
                Check.Equal(ProjectLocales.Updating, text.Text);
                Rect textBounds = text.TransformToAncestor(window).TransformBounds(new Rect(text.RenderSize));
                Check.True(textBounds.Bottom <= window.ActualHeight && textBounds.Top >= image.ActualHeight,
                    "Update status must remain visible below the logo, not clipped by its rounded corners.");
            }
            else Check.Equal(image.ActualHeight, window.ActualHeight);
            var capture = Capture(window, scale);
            string name = $"splash-{(updating ? "updating" : "startup")}-{(dark ? "dark" : "light")}-{scale * 100:0}";
            Save(capture, name);
            Point origin = image.TransformToAncestor(window).Transform(new Point());
            foreach (Point corner in new[] { new Point(1, 1), new Point(319, 1), new Point(1, 159), new Point(319, 159) })
                Check.Equal((byte)0, Pixel(capture, origin.X + corner.X, origin.Y + corner.Y, scale)[3],
                    "Splash image corners must be transparent, not an opaque white rectangle.");
            Check.Equal((byte)255, Pixel(capture, origin.X + 16, origin.Y + 1, scale)[3], "Rounded edges must not shrink the logo surface.");
            Check.Equal((byte)255, Pixel(capture, origin.X + 5, origin.Y + 80, scale)[3], "Only the corner area should be clipped.");
            byte[] center = Pixel(capture, origin.X + 160, origin.Y + 80, scale);
            Check.True(center[2] > center[1] + 30 && center[2] > center[0] + 30,
                "The original red AutoActions mark must remain visible.");
            Check.Equal(foreground, WinAPIFunctions.GetForegroundWindow(), "The isolated splash must not take foreground focus.");
            window.Text = string.Empty;
            Refresh(window);
            Check.Equal(Visibility.Collapsed, text.Visibility);
            Check.Equal(160d, window.ActualHeight, "Hiding status text must not leave a band below the splash.");
        }
        finally { window.Close(); application.Shutdown(); }
    }

    private static void Refresh(Window window)
    {
        var frame = new DispatcherFrame();
        window.Dispatcher.BeginInvoke(DispatcherPriority.ApplicationIdle, new Action(() => frame.Continue = false));
        Dispatcher.PushFrame(frame);
        window.UpdateLayout();
    }

    private static RenderTargetBitmap Capture(Window window, double scale)
    {
        var image = new RenderTargetBitmap((int)Math.Ceiling(window.ActualWidth * scale),
            (int)Math.Ceiling(window.ActualHeight * scale), 96 * scale, 96 * scale, PixelFormats.Pbgra32);
        image.Render(window);
        return image;
    }

    private static byte[] Pixel(BitmapSource image, double x, double y, double scale)
    {
        var pixel = new byte[4];
        image.CopyPixels(new Int32Rect((int)(x * scale), (int)(y * scale), 1, 1), pixel, 4, 0);
        return pixel;
    }

    private static void Save(BitmapSource image, string name)
    {
        string? directory = Environment.GetEnvironmentVariable("AUTOACTIONS_EDITOR_EVIDENCE");
        if (string.IsNullOrEmpty(directory)) return;
        Directory.CreateDirectory(directory);
        var encoder = new PngBitmapEncoder();
        encoder.Frames.Add(BitmapFrame.Create(image));
        using var stream = File.Create(Path.Combine(directory, name + ".png"));
        encoder.Save(stream);
    }
}
