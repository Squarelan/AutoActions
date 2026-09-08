using System.Windows;
using System.Windows.Automation.Peers;
using System.Windows.Automation.Provider;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Documents;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Media.Imaging;

namespace AutoActions.RegressionTests;

internal static class FluentPrimitiveTests
{
    public static IEnumerable<(string Name, Action Body)> Cases()
    {
        foreach (bool dark in new[] { false, true })
        foreach (double scale in new[] { 1d, 1.5d })
        {
            string name = $"Fluent.Primitives.{(dark ? "dark" : "light")}.{scale * 100:0}pct";
            yield return (name, () => States(dark, scale, name));
        }
    }

    private static void States(bool dark, double scale, string name)
    {
        using var surface = new FluentTestSurface(dark, 960, 480, scale);
        var grid = new Grid { Margin = new Thickness(24) };
        foreach (double width in new[] { 204d, 236d, 236d, 236d }) grid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(width) });
        grid.RowDefinitions.Add(new RowDefinition { Height = new GridLength(64) });
        for (int row = 0; row < 6; row++) grid.RowDefinitions.Add(new RowDefinition { Height = new GridLength(52) });
        Add(grid, new TextBlock { Text = $"Fluent 原语 · {(dark ? "深色" : "浅色")} · {scale * 100:0}%", FontSize = 20, FontWeight = FontWeights.SemiBold }, 0, 0, 4);
        Add(grid, new TextBlock { Text = "真实资源 / 控件" }, 1, 0);
        Add(grid, new TextBlock { Text = "默认" }, 1, 1);
        Add(grid, new TextBlock { Text = "禁用" }, 1, 2);
        Add(grid, new TextBlock { Text = "键盘 Tab 焦点" }, 1, 3);
        string[] styles = ["DefaultButton", "FluentPrimaryButton", "DefaultTextBox", "StyledComboBox", "StyledComboBox"];
        var focus = new List<Control>();
        for (int row = 0; row < styles.Length; row++)
        {
            string key = styles[row];
            Add(grid, new TextBlock { Text = key + (row == 4 ? "（可编辑）" : ""), FontSize = 12, TextWrapping = TextWrapping.Wrap }, row + 2, 0);
            for (int column = 1; column <= 3; column++)
            {
                Control control = Create(key, row == 4);
                control.Name = $"Primitive_{row}_{column}";
                control.Style = FluentTestSurface.Resource<Style>(key);
                control.IsEnabled = column != 2;
                control.IsTabStop = column == 3;
                control.Margin = new Thickness(0, 0, 16, 0);
                Add(grid, control, row + 2, column);
                if (column == 3) focus.Add(control);
            }
        }
        surface.Mount(grid);
        RenderTargetBitmap baseline = surface.Capture(name + ".default-disabled");
        var focusedImages = new List<(Control Control, BitmapSource Image)>();
        foreach (Control control in focus)
        {
            surface.FocusWithTab(control);
            focusedImages.Add((control, surface.Capture(name + ".focus-" + control.Name)));
            Console.WriteLine($"FOCUS {control.Name}: keyboard={control.IsKeyboardFocusWithin}; device={InputManager.Current.MostRecentInputDevice?.GetType().Name}; adorners={AdornerLayer.GetAdornerLayer(control)?.GetAdorners(control)?.Length ?? 0}");
        }
        foreach (Control control in FluentTestSurface.Descendants<Control>(grid).Where(control => control.Name.StartsWith("Primitive_", StringComparison.Ordinal)))
        {
            surface.AssertVisible(control, control.Name);
            Check.True(control.ActualHeight >= 32, $"{control.Name} must meet the 32 DIP control minimum.");
            if (control is TextBox box) Check.True(box.Template.FindName("PART_ContentHost", box) != null, "DefaultTextBox must preserve PART_ContentHost.");
            if (control is ComboBox combo)
            {
                if (combo.IsEditable)
                {
                    var editor = combo.Template.FindName("PART_EditableTextBox", combo) as TextBox;
                    Check.True(editor != null, "StyledComboBox must preserve PART_EditableTextBox.");
                    Check.True(editor!.Background is SolidColorBrush brush && brush.Color.A == 0,
                        "The editable region must not cover the shared normal/disabled background.");
                    Rect inner = editor.TransformToAncestor(combo).TransformBounds(new Rect(editor.RenderSize));
                    Check.True(inner.Top >= 1 && inner.Bottom <= combo.ActualHeight - 1,
                        "The editable region must stay inside the outer border.");
                }
                var toggle = combo.Template.FindName("ToggleButton", combo) as ToggleButton;
                Check.True(toggle != null, "StyledComboBox must have its real dropdown toggle.");
                var background = toggle!.Template.FindName("Border", toggle) as Border;
                Check.True(background != null, "StyledComboBox must have its real background Border.");
                Rect painted = background!.TransformToAncestor(combo).TransformBounds(new Rect(background.RenderSize));
                Check.True(painted.Width >= combo.ActualWidth - 1 && painted.Height >= combo.ActualHeight - 1,
                    $"{combo.Name}: selection background {painted.Width:0.##}x{painted.Height:0.##} must fill control {combo.ActualWidth:0.##}x{combo.ActualHeight:0.##} DIP.");
            }
        }
        AssertBrush("WindowBackgroundBrush", dark ? "#FF202020" : "#FFF3F3F3");
        AssertBrush("AccentBrush", dark ? "#FFFF8585" : "#FFC42B39");
        foreach (var focused in focusedImages) AssertFocusPixels(surface, focused.Control, baseline, focused.Image);
        var button = (Button)focus[0];
        int invoked = 0;
        button.Command = new CodectoryCore.UI.Wpf.RelayCommand<object>(_ => invoked++);
        var peer = new ButtonAutomationPeer(button);
        ((IInvokeProvider)peer.GetPattern(PatternInterface.Invoke)).Invoke();
        surface.Refresh();
        Check.Equal(1, invoked, "A real Button must still execute its command.");
        var input = (TextBox)focus[2];
        input.SetCurrentValue(TextBox.TextProperty, "中文 2560×1440");
        Check.Equal("中文 2560×1440", input.Text);
    }

    private static Control Create(string style, bool editable) => style switch
    {
        "DefaultButton" => new Button { Content = new TextBlock { Text = "取消操作" } },
        "FluentPrimaryButton" => new Button { Content = new TextBlock { Text = "确定保存" } },
        "DefaultTextBox" => new TextBox { Text = "1920×1080" },
        "StyledComboBox" => new ComboBox { ItemsSource = new[] { "主显示器 · 中文", "第二显示器" }, SelectedIndex = 0, IsEditable = editable },
        _ => throw new ArgumentOutOfRangeException(nameof(style))
    };

    private static void Add(Grid grid, FrameworkElement element, int row, int column, int span = 1)
    {
        element.VerticalAlignment = VerticalAlignment.Center;
        Grid.SetRow(element, row);
        Grid.SetColumn(element, column);
        Grid.SetColumnSpan(element, span);
        grid.Children.Add(element);
    }

    private static void AssertBrush(string key, string expected) =>
        Check.Equal(expected, FluentTestSurface.Resource<SolidColorBrush>(key).Color.ToString(), $"{key} must match DESIGN.md.");

    private static void AssertFocusPixels(FluentTestSurface surface, Control control, BitmapSource before, BitmapSource after)
    {
        Rect bounds = surface.Bounds(control);
        bounds.Inflate(4, 4);
        int left = Math.Max(0, (int)Math.Floor(bounds.Left * surface.Scale));
        int top = Math.Max(0, (int)Math.Floor(bounds.Top * surface.Scale));
        int width = Math.Min(before.PixelWidth - left, (int)Math.Ceiling(bounds.Width * surface.Scale));
        int height = Math.Min(before.PixelHeight - top, (int)Math.Ceiling(bounds.Height * surface.Scale));
        var area = new Int32Rect(left, top, width, height);
        var a = new byte[width * height * 4];
        var b = new byte[a.Length];
        before.CopyPixels(area, a, width * 4, 0);
        after.CopyPixels(area, b, width * 4, 0);
        int changed = 0;
        int edge = (int)Math.Ceiling(7 * surface.Scale);
        for (int y = 0; y < height; y++)
        for (int x = 0; x < width; x++)
        {
            if (x >= edge && x < width - edge && y >= edge && y < height - edge) continue;
            int offset = (y * width + x) * 4;
            if (a[offset] != b[offset] || a[offset + 1] != b[offset + 1] || a[offset + 2] != b[offset + 2]) changed++;
        }
        Check.True(changed >= 8, $"{control.Name}: keyboard focus must visibly change the control edge, not only the text caret ({changed} changed pixels).");
    }
}
