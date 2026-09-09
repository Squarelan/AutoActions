using AutoActions.Profiles.Actions;
using System.Diagnostics;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using System.Windows.Threading;

namespace AutoActions.RegressionTests;

internal static class TrayLayoutTests
{
    public static IEnumerable<(string Name, Action Body)> Cases()
    {
        foreach (bool dark in new[] { false, true })
        foreach (double scale in new[] { 1d, 1.5d, 2d })
        foreach (string mode in new[] { "compact", "anchor", "edge", "long" })
        {
            string name = $"TrayLayout.{mode}.{(dark ? "dark" : "light")}.{scale * 100:0}";
            yield return (name, () => Verify(mode, dark, scale));
        }
        yield return ("TrayLayout.PlacementCandidates", PlacementCandidates);
        yield return ("TrayLayout.ReducedMotion", ReducedMotion);
    }

    private static void Verify(string mode, bool dark, double scale)
    {
        using var surface = new FluentTestSurface(dark, 560, 460, scale);
        surface.Mount(new TextBlock { Text = "托盘菜单布局隔离测试" });
        Globals.Instance.Settings = new UserAppSettings();
        string title = mode == "long" ? string.Concat(Enumerable.Repeat("很长的中文应用与配置名称_", 8)) : "桌面场景 · 中文";
        Globals.Instance.Settings.ActionShortcuts.Add(new ProfileActionShortcut(
            new CloseProgramAction { ProcessName = "NoSuchProcess_TrayLayoutFixture" }, title));
        var menu = new ContextMenu { Style = FluentTestSurface.Resource<Style>("TrayContextMenuStyle"),
            Placement = PlacementMode.AbsolutePoint, HorizontalOffset = mode == "edge" ? SystemParameters.WorkArea.Right - 2 : 128,
            VerticalOffset = SystemParameters.WorkArea.Top + 128 };
        new TrayMenuHelper().RebuildMenuItems(menu);
        try
        {
            menu.IsOpen = true;
            surface.Refresh();
            var body = (FrameworkElement)menu.Template.FindName("Border", menu);
            double initialTranslation = body.RenderTransform.Value.OffsetY;
            var owner = (MenuItem)menu.Items[2];
            owner.IsSubmenuOpen = true;
            surface.Refresh();
            var popup = FluentTestSurface.Descendants<Popup>(owner).Single();
            Check.True(popup.IsOpen && popup.Child is FrameworkElement, "Actual WPF-UI submenu must open.");
            var child = (FrameworkElement)popup.Child;
            var flyout = (FrameworkElement)owner.Template.FindName("SubmenuBorder", owner);
            Rect initialRow = ScreenBounds(owner), initialFlyout = ScreenBounds(flyout);
            Settle(body, flyout);
            surface.Refresh();
            Rect row = ScreenBounds(owner), bounds = ScreenBounds(flyout);
            double dpi = VisualTreeHelper.GetDpi(owner).DpiScaleX;
            double gap = bounds.Left >= row.Right - 1 ? bounds.Left - row.Right : row.Left - bounds.Right;
            Console.WriteLine($"width={menu.ActualWidth}; initialY={initialTranslation}; initial={initialRow}/{initialFlyout}; settled={row}/{bounds}; gap={gap}; dpi={dpi}");
            Capture(menu, child, $"{mode}-{(dark ? "dark" : "light")}-{scale * 100:0}", scale, dark);
            Check.True(menu.ActualWidth >= 132 && menu.ActualWidth <= 134, "Root menu must shrink by about two 14-DIP Chinese glyphs without changing submenus.");
            Check.True(Math.Abs(initialTranslation) < 0.01, "Parent must not translate underneath an opening submenu.");
            Check.True(Math.Abs(initialFlyout.Top - initialRow.Top) <= 1.5, "Submenu must align from its opening frame.");
            Check.True(Math.Abs(bounds.Top - row.Top) <= 1.5, "Submenu must stay aligned after motion settles.");
            Check.True(Math.Abs(gap - 4 * dpi) <= 1.5, "Either-side placement must retain a 4 DIP gap.");
            if (mode == "edge") Check.True(bounds.Right <= row.Left, "Right screen edge must flip the submenu left.");
            if (mode == "long")
            {
                Check.True(flyout.ActualWidth <= 360, "Long labels must not stretch the flyout beyond 360 DIP.");
                Check.Equal(title, (string)((MenuItem)owner.Items[0]).ToolTip);
                Check.True(FluentTestSurface.Descendants<TextBlock>((DependencyObject)owner.Items[0])
                    .Any(text => text.Text == title && text.TextTrimming == TextTrimming.CharacterEllipsis));
            }
        }
        finally { menu.IsOpen = false; }
    }

    private static void PlacementCandidates()
    {
        var placements = TrayMenuItem.GetPlacements(new Size(184, 81), new Size(160, 35), new Thickness(12, 10, 12, 30), 4, false);
        Check.Equal(new Point(152, -10), placements[0].Point);
        Check.Equal(new Point(-176, -10), placements[1].Point);
        Check.Equal(PopupPrimaryAxis.Vertical, placements[0].PrimaryAxis);
        var mirrored = TrayMenuItem.GetPlacements(new Size(184, 81), new Size(160, 35), new Thickness(12, 10, 12, 30), 4, true);
        Check.Equal(placements[1].Point, mirrored[0].Point);
    }

    private static void ReducedMotion()
    {
        using var surface = new FluentTestSurface();
        var border = new Border { RenderTransform = new TranslateTransform(0, -90), Opacity = 0.2 };
        surface.Mount(border);
        TrayMenuLayout.ShowSurface(border, false);
        Check.Equal(0d, border.RenderTransform.Value.OffsetY);
        Check.Equal(1d, border.Opacity);
    }

    private static Rect ScreenBounds(FrameworkElement element) =>
        new(element.PointToScreen(new Point()), element.PointToScreen(new Point(element.ActualWidth, element.ActualHeight)));

    private static void Settle(params FrameworkElement[] elements)
    {
        bool Settled() => elements.All(element => Math.Abs(element.RenderTransform.Value.OffsetY) < 0.01 && element.Opacity > 0.999);
        if (Settled()) return;
        var frame = new DispatcherFrame();
        var elapsed = Stopwatch.StartNew();
        var timer = new DispatcherTimer(DispatcherPriority.Background) { Interval = TimeSpan.FromMilliseconds(10) };
        timer.Tick += (_, _) => { if (Settled() || elapsed.Elapsed > TimeSpan.FromSeconds(2)) frame.Continue = false; };
        timer.Start();
        try { Dispatcher.PushFrame(frame); }
        finally { timer.Stop(); }
        Check.True(Settled(), "Menu motion must reach a stable endpoint.");
    }

    private static void Capture(FrameworkElement menu, FrameworkElement child, string name, double scale, bool dark)
    {
        string? folder = Environment.GetEnvironmentVariable("AUTOACTIONS_EDITOR_EVIDENCE");
        if (string.IsNullOrEmpty(folder)) return;
        Directory.CreateDirectory(folder);
        menu = (FrameworkElement)(PresentationSource.FromVisual(menu)?.RootVisual ?? menu);
        child = (FrameworkElement)(PresentationSource.FromVisual(child)?.RootVisual ?? child);
        var first = Render(menu, scale);
        var second = Render(child, scale);
        Save(first, Path.Combine(folder, name + "-root.png"));
        Save(second, Path.Combine(folder, name + "-submenu.png"));
        Rect a = ScreenBounds(menu), b = ScreenBounds(child), bounds = Rect.Union(a, b);
        double dpi = VisualTreeHelper.GetDpi(menu).DpiScaleX;
        var drawing = new DrawingVisual();
        using (var context = drawing.RenderOpen())
        {
            context.DrawRectangle(new SolidColorBrush(dark ? Color.FromRgb(24, 24, 24) : Color.FromRgb(225, 225, 225)), null,
                new Rect(0, 0, bounds.Width / dpi, bounds.Height / dpi));
            context.DrawImage(first, new Rect((a.X - bounds.X) / dpi, (a.Y - bounds.Y) / dpi, a.Width / dpi, a.Height / dpi));
            context.DrawImage(second, new Rect((b.X - bounds.X) / dpi, (b.Y - bounds.Y) / dpi, b.Width / dpi, b.Height / dpi));
        }
        var combined = new RenderTargetBitmap((int)Math.Ceiling(bounds.Width / dpi * scale), (int)Math.Ceiling(bounds.Height / dpi * scale),
            96 * scale, 96 * scale, PixelFormats.Pbgra32);
        combined.Render(drawing);
        Save(combined, Path.Combine(folder, name + "-layout.png"));
    }

    private static RenderTargetBitmap Render(FrameworkElement visual, double scale)
    {
        var image = new RenderTargetBitmap((int)Math.Ceiling(visual.ActualWidth * scale), (int)Math.Ceiling(visual.ActualHeight * scale),
            96 * scale, 96 * scale, PixelFormats.Pbgra32);
        image.Render(visual);
        return image;
    }

    private static void Save(BitmapSource image, string path)
    {
        var encoder = new PngBitmapEncoder();
        encoder.Frames.Add(BitmapFrame.Create(image));
        using var stream = File.Create(path);
        encoder.Save(stream);
    }
}