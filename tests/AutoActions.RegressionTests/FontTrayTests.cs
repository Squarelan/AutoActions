using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;

namespace AutoActions.RegressionTests;

internal static class FontTrayTests
{
    public static IEnumerable<(string Name, Action Body)> Cases()
    {
        foreach (bool dark in new[] { false, true })
        foreach (double scale in new[] { 1d, 1.5d })
        {
            string name = $"FontTray.{(dark ? "dark" : "light")}.{scale * 100:0}pct";
            yield return (name, () => Verify(dark, scale, name));
        }
    }

    private static void Verify(bool dark, double scale, string name)
    {
        using var surface = new FluentTestSurface(dark, 560, 460, scale);
        FontFamily body = FluentTestSurface.Resource<FontFamily>("WinUIFontFamily");
        FontFamily display = FluentTestSurface.Resource<FontFamily>("WinUIDisplayFontFamily");
        Check.True(body.Source.StartsWith("Segoe UI Variable Text", StringComparison.Ordinal));
        Check.True(display.Source.StartsWith("Segoe UI Variable Display", StringComparison.Ordinal));
        Check.Equal(body.Source, FluentTestSurface.Resource<FontFamily>("ContentControlThemeFontFamily").Source);
        var title = new TextBlock { Text = "标准 WinUI 字体 · 中文", Style = FluentTestSurface.Resource<Style>("FluentTitleText") };
        var text = new TextBlock { Text = "AutoActions 2560 × 1440 / 显示器动作", Style = FluentTestSurface.Resource<Style>("FluentBodyText") };
        var button = new Button { Content = "打开 AutoActions", Style = FluentTestSurface.Resource<Style>("DefaultButton"), HorizontalAlignment = HorizontalAlignment.Left, Margin = new Thickness(0, 12, 0, 12) };
        var menuStyle = FluentTestSurface.Resource<Style>("TrayContextMenuStyle");
        var itemStyle = FluentTestSurface.Resource<Style>("TrayMenuItemStyle");
        Check.True(menuStyle.BasedOn?.TargetType == typeof(ContextMenu), "Tray must reuse the installed Fluent menu template.");
        Check.True(itemStyle.BasedOn?.TargetType == typeof(MenuItem), "Tray items must retain the library's submenu/keyboard behavior.");
        var menu = new ContextMenu { Style = menuStyle, HorizontalAlignment = HorizontalAlignment.Left };
        Globals.Instance.Settings = new UserAppSettings();
        var helper = new TrayMenuHelper();
        int opened = 0, closed = 0;
        helper.OpenViewRequested += (_, _) => opened++;
        helper.CloseApplicationRequested += (_, _) => closed++;
        helper.RebuildMenuItems(menu);
        Check.Equal(5, menu.Items.Count);
        Check.False(((MenuItem)menu.Items[1]).IsEnabled);
        Check.False(((MenuItem)menu.Items[2]).IsEnabled);
        Globals.Instance.Settings.ActionShortcuts.Add(new ProfileActionShortcut(
            new AutoActions.Profiles.Actions.CloseProgramAction { ProcessName = "NoSuchProcess_FontTrayFixture" }, "桌面场景 · 中文"));
        helper.RebuildMenuItems(menu);
        Check.True(((MenuItem)menu.Items[2]).IsEnabled);
        Check.Equal(1, ((MenuItem)menu.Items[2]).Items.Count);
        ((MenuItem)menu.Items[0]).RaiseEvent(new RoutedEventArgs(MenuItem.ClickEvent));
        ((MenuItem)menu.Items[4]).RaiseEvent(new RoutedEventArgs(MenuItem.ClickEvent));
        Check.Equal(1, opened);
        Check.Equal(1, closed);
        var panel = new StackPanel { Margin = new Thickness(24) };
        panel.Children.Add(title);
        panel.Children.Add(text);
        panel.Children.Add(button);

        surface.Mount(panel);
        Check.Equal(28d, title.FontSize);
        Check.Equal(FontWeights.SemiBold, title.FontWeight);
        Check.Equal(display.Source, title.FontFamily.Source);
        Check.Equal(body.Source, text.FontFamily.Source);
        Check.Equal(body.Source, button.FontFamily.Source);
        Check.Equal(body.Source, menu.FontFamily.Source);
        menu.Placement = System.Windows.Controls.Primitives.PlacementMode.AbsolutePoint;
        menu.HorizontalOffset = 24;
        menu.VerticalOffset = 24;
        try
        {
            menu.IsOpen = true;
            Settle(surface);
            Check.True(menu.IsOpen && menu.ActualWidth >= 132 && menu.ActualWidth <= 134);
        Check.True(FluentTestSurface.Descendants<DependencyObject>(menu).Any(child => child.GetType().FullName == "Wpf.Ui.Controls.EffectThicknessDecorator"), "Render the real WPF-UI menu surface, not a replacement template.");
            surface.Capture(name + ".fonts");
            Capture(menu, name + ".menu", scale);
            var actions = (MenuItem)menu.Items[2];
            actions.SetCurrentValue(MenuItem.IsSubmenuOpenProperty, true);
            Settle(surface);
            Check.True(actions.IsSubmenuOpen);
            var popup = FluentTestSurface.Descendants<System.Windows.Controls.Primitives.Popup>(actions).Single();
            Check.True(popup.IsOpen && popup.Child is FrameworkElement);
            Capture((FrameworkElement)popup.Child, name + ".submenu", scale);
            actions.SetCurrentValue(MenuItem.IsSubmenuOpenProperty, false);
            menu.RaiseEvent(new System.Windows.Input.KeyEventArgs(System.Windows.Input.Keyboard.PrimaryDevice,
                PresentationSource.FromVisual(menu), Environment.TickCount, System.Windows.Input.Key.Escape)
                { RoutedEvent = System.Windows.Input.Keyboard.KeyDownEvent });
            surface.Refresh();
            Check.False(menu.IsOpen, "Escape must dismiss the menu.");
        }
        finally { menu.IsOpen = false; }
    }
    private static void Settle(FluentTestSurface surface)
    {
        var frame = new System.Windows.Threading.DispatcherFrame();
        var timer = new System.Windows.Threading.DispatcherTimer { Interval = TimeSpan.FromMilliseconds(240) };
        timer.Tick += (_, _) => { timer.Stop(); frame.Continue = false; };
        timer.Start();
        System.Windows.Threading.Dispatcher.PushFrame(frame);
        surface.Refresh();
    }

    private static void Capture(FrameworkElement visual, string name, double scale)
    {
        string? directory = Environment.GetEnvironmentVariable("AUTOACTIONS_EDITOR_EVIDENCE");
        if (string.IsNullOrEmpty(directory)) return;
        Directory.CreateDirectory(directory);
        visual = (FrameworkElement)(PresentationSource.FromVisual(visual)?.RootVisual ?? visual);
        var image = new System.Windows.Media.Imaging.RenderTargetBitmap(
            (int)Math.Ceiling(visual.ActualWidth * scale), (int)Math.Ceiling(visual.ActualHeight * scale),
            96 * scale, 96 * scale, PixelFormats.Pbgra32);
        image.Render(visual);
        var encoder = new System.Windows.Media.Imaging.PngBitmapEncoder();
        encoder.Frames.Add(System.Windows.Media.Imaging.BitmapFrame.Create(image));
        using var stream = File.Create(Path.Combine(directory, name + ".png"));
        encoder.Save(stream);
    }}
