using System.Runtime.CompilerServices;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Markup;
using System.Xml.Linq;
using AutoActions.Theming;

namespace AutoActions.RegressionTests;

internal static class FluentMainWindowTests
{
    public static IEnumerable<(string Name, Action Body)> Cases()
    {
        foreach (bool dark in new[] { false, true })
        foreach (var size in new[] { (Width: 1080, Height: 720), (Width: 800, Height: 560) })
        foreach (double scale in new[] { 1d, 1.5d })
        {
            string name = $"Fluent.MainWindow.{(dark ? "dark" : "light")}.{size.Width}x{size.Height}.{scale * 100:0}pct";
            yield return (name, () => RenderNavigation(dark, size.Width, size.Height, scale, name));
        }
    }

    private static void RenderNavigation(bool dark, int width, int height, double scale, string name)
    {
        using var surface = new FluentTestSurface(dark, width, height, scale);
        XNamespace wpf = "http://schemas.microsoft.com/winfx/2006/xaml/presentation";
        XNamespace x = "http://schemas.microsoft.com/winfx/2006/xaml";
        XElement app = XDocument.Load(SourcePath("App.xaml")).Root!;
        XElement resources = new(app.Element(wpf + "Application.Resources")!.Element(wpf + "ResourceDictionary")!);
        foreach (XAttribute attribute in app.Attributes().Where(attribute => attribute.IsNamespaceDeclaration))
            resources.SetAttributeValue(attribute.Name, attribute.Value);
        QualifyLocalNamespaces(resources);
        foreach (XAttribute source in resources.Descendants().Attributes("Source"))
            if (source.Value.Replace('\\', '/') == "Controls/AppResources.xaml")
                source.Value = "/AutoActions;component/Controls/AppResources.xaml";
        Application.Current.Resources = (ResourceDictionary)XamlReader.Parse(resources.ToString());
        if (dark) Application.Current.Resources.MergedDictionaries.Add(new ResourceDictionary
        {
            Source = new Uri("/AutoActions;component/Theming/DarkColors.xaml", UriKind.Relative)
        });
        FluentThemeSetup.Apply(dark ? Theme.Dark : Theme.Light);

        XElement view = XDocument.Load(SourcePath("Views/AutoActionsMainView.xaml")).Root!;
        // Keep the real view tree/styles, replacing only startup and persistence hooks with an inert host.
        view.Name = wpf + "Window";
        view.Attribute(x + "Class")?.Remove();
        view.Attribute("Loaded")?.Remove();
        view.Attribute("Closing")?.Remove();
        view.Elements().Where(element => element.Name.LocalName is "Window.DataContext" or "MainWindowBase.DialogService" or "Interaction.Triggers").Remove();
        QualifyLocalNamespaces(view);
        Window window = (Window)XamlReader.Parse(view.ToString());
        window.DataContext = new ShellData();
        surface.MountWindow(window);
        var navigation = (TabControl)window.FindName("MainNavigation");
        Check.Equal(5, navigation.Items.Count);
        var titleBar = FluentTestSurface.Descendants<Wpf.Ui.Controls.TitleBar>(window).Single();
        surface.AssertVisible(titleBar, "Shared title bar");
        Check.True(titleBar.ActualHeight >= 48);
        for (int index = 0; index < navigation.Items.Count; index++)
        {
            navigation.SetCurrentValue(System.Windows.Controls.Primitives.Selector.SelectedIndexProperty, index);
            surface.Refresh();
            var selected = (TabItem)navigation.Items[index];
            Check.True(selected.IsSelected);
            foreach (TabItem item in navigation.Items) surface.AssertVisible(item, "Main navigation entry");
            var host = (ContentPresenter)navigation.Template.FindName("PART_SelectedContentHost", navigation);
            Check.True(host.Content != null && host.ActualWidth >= 560 && host.ActualHeight >= 380);
            surface.Capture(name + ".page-" + index);
            if (index == 4 && width == 800) VerifySettingsReachability(surface, window, name);
        }
        Console.WriteLine("Real source XAML and all five view bodies rendered with inert ShellData and fake devices; AutoActions.App/AutoActionsDaemon were not constructed.");
    }

    private static void VerifySettingsReachability(FluentTestSurface surface, Window window, string name)
    {
        var language = FluentTestSurface.Descendants<ComboBox>(window).Single(combo =>
            System.Windows.Data.BindingOperations.GetBinding(combo, System.Windows.Controls.Primitives.Selector.SelectedValueProperty)?.Path?.Path == "Language");
        language.BringIntoView();
        surface.Refresh();
        AssertInViewports(surface, language, "Complete language field");
        surface.Capture(name + ".page-4.language-end");
        var add = FluentTestSurface.Descendants<Button>(window).Single(button =>
            System.Windows.Data.BindingOperations.GetBinding(button, Button.CommandProperty)?.Path?.Path.Trim() == "AddActionShortcutCommand");
        add.BringIntoView();
        var outer = FluentTestSurface.Descendants<ScrollViewer>(window).Single(scroll =>
            scroll.Content is ContentPresenter { Name: "PART_SelectedContentHost" });
        outer.ScrollToRightEnd();
        surface.Refresh();
        Check.True(Math.Abs(outer.HorizontalOffset - outer.ScrollableWidth) < 1, "Capture must reach the horizontal scroll end.");
        AssertInViewports(surface, add, "Shortcut add button");
        surface.Capture(name + ".page-4.shortcuts-end");
    }

    private static void AssertInViewports(FluentTestSurface surface, FrameworkElement target, string label)
    {
        surface.AssertVisible(target, label);
        Rect bounds = surface.Bounds(target);
        for (DependencyObject? parent = System.Windows.Media.VisualTreeHelper.GetParent(target); parent != null;
            parent = System.Windows.Media.VisualTreeHelper.GetParent(parent))
        {
            if (parent is ScrollContentPresenter viewport)
            {
                Rect visible = surface.Bounds(viewport);
                visible.Inflate(1, 1);
                Check.True(visible.Contains(bounds), $"{label} remains clipped by scroll viewport {visible}; target={bounds}.");
            }
        }
    }
    private static void QualifyLocalNamespaces(XElement root)
    {
        foreach (XElement element in root.DescendantsAndSelf())
            if (element.Name.NamespaceName.StartsWith("clr-namespace:", StringComparison.Ordinal) && !element.Name.NamespaceName.Contains(";assembly=", StringComparison.Ordinal))
                element.Name = XName.Get(element.Name.LocalName, element.Name.NamespaceName + ";assembly=AutoActions");
        foreach (XAttribute attribute in root.DescendantsAndSelf().Attributes().Where(attribute => attribute.IsNamespaceDeclaration))
            if (attribute.Value.StartsWith("clr-namespace:", StringComparison.Ordinal) && !attribute.Value.Contains(";assembly=", StringComparison.Ordinal))
                attribute.Value += ";assembly=AutoActions";
    }

    private static string SourcePath(string relative, [CallerFilePath] string caller = "")
    {
        string root = Environment.GetEnvironmentVariable("AUTOACTIONS_UI_SOURCE_ROOT")
            ?? Path.GetFullPath(Path.Combine(Path.GetDirectoryName(caller)!, "..", ".."));
        return Path.Combine(root, "Source", "AutoActions", relative);
    }

    private sealed class ShellData
    {
        public UserAppSettings Settings { get; } = new() { GlobalAutoActions = false, AutoStart = false, AutoUpdate = false, CheckForNewVersion = false };
        public bool ShowView { get; set; } = true;
        public bool HDRIsActive { get; set; }
        public object? CurrentApplication => null;
        public object? CurrentProfile => null;
        public object[] LastActions => [];
        public string Version => typeof(AutoActions.Views.StatusView).Assembly.GetName().Version!.ToString(3);
    }
}
