using System.Globalization;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Data;
using System.Windows.Media;
using AutoActions.Displays;
using AutoActions.Profiles.Actions;
using AutoActions.Views;

namespace AutoActions.RegressionTests;

internal static class FluentActionEditorTests
{
    public static IEnumerable<(string Name, Action Body)> Cases()
    {
        foreach (bool editing in new[] { false, true })
        foreach (bool dark in new[] { false, true })
        foreach (var size in new[] { (Width: 620, Height: 610), (Width: 500, Height: 500) })
        foreach (double scale in new[] { 1d, 1.5d })
        {
            string name = $"Fluent.ActionEditor.{(editing ? "edit" : "add")}.{(dark ? "dark" : "light")}.{size.Width}x{size.Height}.{scale * 100:0}pct";
            yield return (name, () => Layout(editing, dark, size.Width, size.Height, scale, name));
        }
        foreach (bool dark in new[] { false, true })
        {
            string name = $"Fluent.ActionEditor.switching_actions.{(dark ? "dark" : "light")}";
            yield return (name, () => SwitchActions(dark, name));
        }
    }

    private static void Layout(bool editing, bool dark, int width, int height, double scale, string name)
    {
        using var surface = new ActionEditorSurface(editing, dark, width, height, scale, windowChrome: true);
        string previousName = Display.AllDisplays.Name;
        try
        {
            Display.AllDisplays.Name = "所有显示器 · 中文超长设备名称（办公主屏与高分辨率扩展显示器）";
            surface.Refresh();
            surface.Capture(name + ".default");
            Check.Equal(editing, surface.Adder.EditMode);
            Check.Equal(!editing, surface.ActionTypeSelector.IsVisible, "Editing must hide the entire action-type selector card.");
            if (editing) AssertCollapsedSelectorCard(surface);
            AssertTitleBar(surface);
            AssertLiveBinding(surface.ResolutionBox, "ResolutionText");
            AssertLiveBinding(surface.RefreshRateBox, "RefreshRateText");
            AssertFooter(surface);
            AssertDeviceName(surface);
            Check.False(surface.ResolutionBox.IsEnabled);
            Check.False(surface.RefreshRateBox.IsEnabled);
            surface.Action.ChangeResolution = true;
            surface.Action.ChangeRefreshRate = true;
            surface.Refresh();
            surface.Capture(name + ".invalid-empty");
            Check.False(surface.SaveButton.IsEnabled);
            Check.Equal(Visibility.Visible, surface.ErrorText.Visibility);
            Check.True(surface.ErrorText.Text.Any(character => character >= '一' && character <= '鿿'), "Validation must contain readable Chinese, not only an error color.");
            surface.Type(surface.ResolutionBox, "2560×1440");
            Check.Equal(new System.Drawing.Size(2560, 1440), surface.Action.Resolution);
            Check.False(surface.SaveButton.IsEnabled, "The missing refresh rate must still block saving.");
            surface.Type(surface.RefreshRateBox, "144");
            Check.Equal(144, surface.Action.RefreshRate);
            Check.True(surface.SaveButton.IsEnabled);
            Check.Equal(Visibility.Collapsed, surface.ErrorText.Visibility);
            AssertScrollingFooter(surface, name + ".valid");
            surface.Type(surface.RefreshRateBox, "无效刷新率");
            Check.False(surface.SaveButton.IsEnabled);
            Check.Equal("无效刷新率", surface.RefreshRateBox.Text);
            surface.Capture(name + ".invalid-draft");
            AssertFooter(surface);
            surface.Action.ChangeRefreshRate = false;
            surface.Refresh();
            Check.True(surface.SaveButton.IsEnabled, "A disabled field must not block valid settings.");
        }
        finally { Display.AllDisplays.Name = previousName; }
    }

    private static void AssertCollapsedSelectorCard(ActionEditorSurface surface)
    {
        FrameworkElement? collapsed = null;
        for (DependencyObject? parent = VisualTreeHelper.GetParent(surface.ActionTypeSelector); parent != null; parent = VisualTreeHelper.GetParent(parent))
            if (parent is FrameworkElement { Visibility: Visibility.Collapsed } element) { collapsed = element; break; }
        Check.True(collapsed != null, "Editing must collapse the action-type card, not just hide its pixels.");
        Check.Equal(0d, collapsed!.DesiredSize.Height, "The collapsed selector card must not reserve layout height.");
    }

    private static void AssertTitleBar(ActionEditorSurface surface)
    {
        var window = (Window)surface.Harness.Root;
        var titleBar = window.Template.FindName("FluentTitleBar", window) as Wpf.Ui.Controls.TitleBar;
        Check.True(titleBar != null, "The real FluentWindowStyle must render its WPF-UI TitleBar.");
        surface.Harness.AssertVisible(titleBar!, "Fluent 标题栏");
        Check.Equal(surface.Adder.Title, titleBar!.Title);
        Check.Equal(48d, titleBar.ActualHeight);
        Check.Equal(48d, System.Windows.Shell.WindowChrome.GetWindowChrome(window).CaptionHeight);
        Check.False(titleBar.ForceShutdown, "An isolated caption button must not shut down another application.");
    }

    private static void AssertLiveBinding(TextBox box, string property)
    {
        Binding? binding = BindingOperations.GetBinding(box, TextBox.TextProperty);
        Check.Equal(property, binding?.Path?.Path, "Keep the existing string draft binding.");
        Check.Equal(UpdateSourceTrigger.PropertyChanged, binding!.UpdateSourceTrigger, "Do not regress to LostFocus validation.");
        Check.True(binding.Converter == null, "Draft input must not pass through a numeric converter.");
    }

    private static void AssertFooter(ActionEditorSurface surface)
    {
        Button save = surface.SaveButton;
        Button cancel = surface.CancelButton;
        Check.True(save.IsDefault, "The primary submit button must be IsDefault.");
        Check.True(cancel.IsCancel, "The cancel button must be IsCancel.");
        Check.Equal(AutoActions.ProjectResources.ProjectLocales.OK, save.Content as string);
        Check.Equal(AutoActions.ProjectResources.ProjectLocales.Close, cancel.Content as string);
        foreach (Button button in new[] { save, cancel })
        {
            surface.Harness.AssertVisible(button, button.IsDefault ? "确定" : "取消");
            Check.True(button.ActualHeight >= 32, "Footer buttons must remain usable at compact sizes.");
            for (DependencyObject? parent = VisualTreeHelper.GetParent(button); parent != null; parent = VisualTreeHelper.GetParent(parent))
                Check.False(parent is ScrollViewer, "Submit/cancel must be outside the scrolling body.");
        }
        Rect submitBounds = surface.Harness.Bounds(save);
        Rect cancelBounds = surface.Harness.Bounds(cancel);
        Check.False(submitBounds.IntersectsWith(cancelBounds), "Footer buttons must not overlap.");
    }

    private static void AssertScrollingFooter(ActionEditorSurface surface, string name)
    {
        var scroll = FluentTestSurface.Descendants<ScrollViewer>(surface.View)
            .SingleOrDefault(viewer => FluentTestSurface.Descendants<DisplayActionView>(viewer).Any());
        Check.True(scroll != null, "The action body must have a real ScrollViewer, separate from the fixed footer.");
        scroll!.ScrollToTop();
        surface.Refresh();
        Rect save = surface.Harness.Bounds(surface.SaveButton);
        Rect cancel = surface.Harness.Bounds(surface.CancelButton);
        AssertFooter(surface);
        surface.Capture(name + ".top");
        scroll.ScrollToBottom();
        surface.Refresh();
        AssertFooter(surface);
        Check.Equal(save, surface.Harness.Bounds(surface.SaveButton), "Scrolling must not move the submit button.");
        Check.Equal(cancel, surface.Harness.Bounds(surface.CancelButton), "Scrolling must not move the cancel button.");
        Check.True(scroll.ScrollableWidth <= 1, "The editor must not require horizontal scrolling for Chinese fields.");
        surface.Capture(name + ".bottom");
    }

    private static void AssertDeviceName(ActionEditorSurface surface)
    {
        ComboBox selector = FluentTestSurface.Descendants<ComboBox>(surface.View).Single(combo =>
            BindingOperations.GetBinding(combo, ItemsControl.ItemsSourceProperty)?.Path?.Path == "AllDisplays");
        TextBlock? text = FluentTestSurface.Descendants<TextBlock>(selector).FirstOrDefault(block => block.Text == Display.AllDisplays.Name);
        Check.True(text != null, "The real selection template must render the Chinese display name.");
        var formatted = new FormattedText(text!.Text, CultureInfo.CurrentUICulture, text.FlowDirection,
            new Typeface(text.FontFamily, text.FontStyle, text.FontWeight, text.FontStretch), text.FontSize,
            text.Foreground, VisualTreeHelper.GetDpi(text).PixelsPerDip);
        bool fits = formatted.WidthIncludingTrailingWhitespace <= text.ActualWidth + 1;
        bool wraps = text.TextWrapping != TextWrapping.NoWrap;
        bool tooltip = Equals(text.ToolTip, text.Text) || Equals(selector.ToolTip, text.Text);
        Check.True(fits || wraps || tooltip, "A long Chinese device name must wrap or expose its complete text in a ToolTip.");
    }

    private static void SwitchActions(bool dark, string name)
    {
        using var surface = new ActionEditorSurface(dark: dark, width: 500, height: 500);
        surface.Action.ChangeResolution = true;
        surface.Type(surface.ResolutionBox, "1920x");
        Check.False(surface.SaveButton.IsEnabled);
        surface.SelectAction(typeof(RunProgramAction));
        Check.True(surface.Adder.ContentControlViewModel is RunProgramAction);
        Check.Equal(1, FluentTestSurface.Descendants<RunProgramActionView>(surface.View).Count());
        Check.False(surface.SaveButton.IsEnabled, "An empty run-program path must remain invalid; no program is executed.");
        surface.Capture(name + ".run-program");
        surface.SelectAction(typeof(DisplayAction));
        Check.Equal(1, FluentTestSurface.Descendants<DisplayActionView>(surface.View).Count());
        surface.Action.ChangeRefreshRate = true;
        surface.Type(surface.RefreshRateBox, "165");
        Check.True(surface.SaveButton.IsEnabled, "The new action must subscribe to current live validation.");
        AssertFooter(surface);
        surface.Capture(name + ".display");
    }
}
