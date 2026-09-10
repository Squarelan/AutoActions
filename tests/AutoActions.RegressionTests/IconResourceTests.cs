using System.Security.Cryptography;
using System.Windows;
using System.Windows.Media.Imaging;
using AutoActions.Updater;
using AutoActions.ProjectResources;

namespace AutoActions.RegressionTests;

internal static class IconResourceTests
{
    public static IEnumerable<(string Name, Action Body)> Cases()
    {
        yield return ("Icons.main_updater_and_tray_share_rounded_resources", EmbeddedResources);
        yield return ("Icons.title_bar_uses_compact_wave_not_reduced_wordmark", TitleBarFrame);
    }

    private static void EmbeddedResources()
    {
        var application = new System.Windows.Application();
        try
        {
            byte[] main = Read("AutoActions");
            byte[] updater = Read("AutoActions.Updater");
            Check.Equal(Convert.ToHexString(SHA256.HashData(main)), Convert.ToHexString(SHA256.HashData(updater)),
                "Main and updater windows must embed the same rounded multi-size icon.");
            Check.Equal(10, (int)BitConverter.ToUInt16(main, 4));
            using var tray = ProjectLocales.MainIcon;
            using var stream = new MemoryStream();
            tray.Save(stream);
            Check.Equal(Convert.ToHexString(SHA256.HashData(main)), Convert.ToHexString(SHA256.HashData(stream.ToArray())),
                "The tray resource must embed the same icon as both executables.");
            using var logo = ProjectLocales.Logo;
            Check.Equal(1237, logo.Width);
            Check.Equal(0, (int)logo.GetPixel(0, 0).A);
        }
        finally { application.Shutdown(); }
    }

    private static void TitleBarFrame()
    {
        using var surface = new FluentTestSurface(width: 620, height: 460);
        var window = UpdaterSurfaceTests.Mount(surface, false, []);
        var titleBar = (Wpf.Ui.Controls.TitleBar)window.Template.FindName("FluentTitleBar", window);
        var image = titleBar.Icon as Wpf.Ui.Controls.ImageIcon
            ?? throw new InvalidOperationException("The title bar must expose its real ImageIcon.");
        var source = image.Source as BitmapSource
            ?? throw new InvalidOperationException("The title bar icon must expose a decoded bitmap.");
        Check.True(source.PixelWidth <= 64,
            $"The title bar must use a compact ICO frame, not a scaled-down full wordmark; got {source.PixelWidth}px.");
    }

    private static byte[] Read(string assembly)
    {
        using var resource = System.Windows.Application.GetResourceStream(
            new Uri($"pack://application:,,,/{assembly};component/Logo.ico"))!.Stream;
        using var buffer = new MemoryStream();
        resource.CopyTo(buffer);
        return buffer.ToArray();
    }
}
