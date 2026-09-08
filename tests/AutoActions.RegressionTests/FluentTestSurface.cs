using System.Runtime.InteropServices;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Documents;
using System.Windows.Input;
using System.Windows.Interop;
using System.Windows.Markup;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using System.Windows.Threading;

namespace AutoActions.RegressionTests;

internal sealed class FluentTestSurface : IDisposable
{
    private readonly DeviceEnvironment devices = new();
    private readonly IntPtr foreground = GetForegroundWindow();
    private readonly System.Windows.Application application;
    private HwndSource? source;
    private Window? window;
    public FrameworkElement Root { get; private set; }
    public double Scale { get; }

    public FluentTestSurface(bool dark = false, int width = 620, int height = 610, double scale = 1)
    {
        Check.True(System.Windows.Application.Current == null, "Each WPF case must run in its own child process.");
        LanguageOption.ApplyLanguage("zh-Hans");
        application = new System.Windows.Application { ShutdownMode = ShutdownMode.OnExplicitShutdown };
        application.Resources = (ResourceDictionary)XamlReader.Parse($$"""
            <ResourceDictionary xmlns="http://schemas.microsoft.com/winfx/2006/xaml/presentation"
                xmlns:x="http://schemas.microsoft.com/winfx/2006/xaml"
                xmlns:ui="clr-namespace:Wpf.Ui.Markup;assembly=Wpf.Ui"
                xmlns:core="clr-namespace:CodectoryCore.UI.Wpf;assembly=CodectoryCore.UI.Wpf">
                <ResourceDictionary.MergedDictionaries>
                    <ui:ThemesDictionary Theme="{{(dark ? "Dark" : "Light")}}" />
                    <ui:ControlsDictionary />
                    <ResourceDictionary Source="/AutoActions;component/Controls/AppResources.xaml" />
                </ResourceDictionary.MergedDictionaries>
                <core:SizeTextConverter x:Key="SizeTextConverter" />
                <core:InvertBooleanConverter x:Key="InvertBooleanConverter" />
                <core:EnumLocaleConverter x:Key="EnumLocaleConverter" />
                <core:VisibilityBooleanConverter x:Key="VisibilityBooleanConverter" />
                <core:ConverterChain x:Key="InvertVisibilityBooleanConverter">
                    <core:InvertBooleanConverter />
                    <core:VisibilityBooleanConverter />
                </core:ConverterChain>
            </ResourceDictionary>
            """);
        if (dark)
            application.Resources.MergedDictionaries.Add(new ResourceDictionary
            {
                Source = new Uri("/AutoActions;component/Theming/DarkColors.xaml", UriKind.Relative)
            });
        AutoActions.Theming.FluentThemeSetup.Apply(dark ? AutoActions.Theming.Theme.Dark : AutoActions.Theming.Theme.Light);
        Scale = scale;
        Root = new Border
        {
            Width = width, Height = height, Focusable = true,
            UseLayoutRounding = true, SnapsToDevicePixels = true,
            Background = Resource<Brush>("WindowBackgroundBrush")
        };
        TextElement.SetForeground(Root, Resource<Brush>("ForegroundBrush"));
        TextElement.SetFontFamily(Root, new FontFamily("Segoe UI Variable Text, Segoe UI, Microsoft YaHei UI"));
        TextElement.SetFontSize(Root, 14);
    }

    public static T Resource<T>(string key) where T : class =>
        System.Windows.Application.Current.TryFindResource(key) as T
        ?? throw new InvalidOperationException($"Missing real WPF resource '{key}' ({typeof(T).Name}); merge production dictionaries before retrying.");

    public void Mount(FrameworkElement content)
    {
        Check.True(source == null, "A fixture may mount only one root.");
        ((Border)Root).Child = new AdornerDecorator { Child = content };
        // An owned off-screen HWND permits real WPF keyboard navigation, without showing the product or invoking its startup.
        source = new HwndSource(new HwndSourceParameters("AutoActions isolated Fluent fixture")
        {
            Width = (int)Root.Width, Height = (int)Root.Height,
            PositionX = -30000, PositionY = -30000,
            WindowStyle = unchecked((int)0x90000000), ExtendedWindowStyle = 0x08000080
        }) { RootVisual = Root };
        Refresh();
    }

    public void MountWindow(Window host)
    {
        Check.True(source == null, "A fixture may mount only one root.");
        host.Width = Root.Width;
        host.Height = Root.Height;
        host.Left = -30000;
        host.Top = -30000;
        host.WindowStartupLocation = WindowStartupLocation.Manual;
        host.ShowInTaskbar = false;
        host.ShowActivated = false;
        window = host;
        Root = host;
        host.Show();
        source = (HwndSource)PresentationSource.FromVisual(host);
        Refresh();
    }

    public void Refresh()
    {
        var size = new Size(Root.Width, Root.Height);
        Root.Measure(size);
        Root.Arrange(new Rect(size));
        Root.UpdateLayout();
        var frame = new DispatcherFrame();
        Dispatcher.CurrentDispatcher.BeginInvoke(DispatcherPriority.ApplicationIdle, new Action(() => frame.Continue = false));
        Dispatcher.PushFrame(frame);
        Root.UpdateLayout();
        Check.Equal(foreground, GetForegroundWindow(), "The isolated fixture must not change the user's foreground window.");
    }

    public void FocusWithTab(Control target)
    {
        Check.True(source != null, "Mount the fixture before keyboard navigation.");
        Keyboard.Focus(Root);
        for (int attempt = 0; attempt < 40; attempt++)
        {
            foreach (int message in new[] { 0x0100, 0x0101 })
            {
                var input = new MSG { hwnd = source!.Handle, message = message, wParam = (IntPtr)KeyInterop.VirtualKeyFromKey(Key.Tab), time = Environment.TickCount };
                ((IKeyboardInputSink)source).TranslateAccelerator(ref input, ModifierKeys.None);
            }
            Refresh();
            if (target.IsKeyboardFocusWithin) return;
        }
        throw new InvalidOperationException($"Tab navigation did not reach {target.GetType().Name} ({target.Name}).");
    }

    public RenderTargetBitmap Capture(string name)
    {
        Refresh();
        var image = new RenderTargetBitmap((int)Math.Round(Root.Width * Scale), (int)Math.Round(Root.Height * Scale),
            96 * Scale, 96 * Scale, PixelFormats.Pbgra32);
        image.Render(Root);
        string? directory = Environment.GetEnvironmentVariable("AUTOACTIONS_EDITOR_EVIDENCE");
        if (!string.IsNullOrWhiteSpace(directory))
        {
            Directory.CreateDirectory(directory);
            var encoder = new PngBitmapEncoder();
            encoder.Frames.Add(BitmapFrame.Create(image));
            using var stream = File.Create(Path.Combine(directory, name + ".png"));
            encoder.Save(stream);
            Console.WriteLine($"PNG {Path.GetFullPath(Path.Combine(directory, name + ".png"))} ({image.PixelWidth}x{image.PixelHeight}; RTB {96 * Scale} DPI)");
        }
        return image;
    }

    public static IEnumerable<T> Descendants<T>(DependencyObject root) where T : DependencyObject
    {
        for (int index = 0; index < VisualTreeHelper.GetChildrenCount(root); index++)
        {
            DependencyObject child = VisualTreeHelper.GetChild(root, index);
            if (child is T match) yield return match;
            foreach (T descendant in Descendants<T>(child)) yield return descendant;
        }
    }

    public Rect Bounds(FrameworkElement element) => element.TransformToAncestor(Root).TransformBounds(new Rect(element.RenderSize));

    public void AssertVisible(FrameworkElement element, string label)
    {
        Rect bounds = Bounds(element);
        Check.True(element.IsVisible && bounds.Width > 0 && bounds.Height > 0, $"{label} must be visible.");
        Check.True(bounds.Left >= -0.5 && bounds.Top >= -0.5 && bounds.Right <= Root.Width + 0.5 && bounds.Bottom <= Root.Height + 0.5,
            $"{label} is clipped: {bounds}, viewport {Root.Width}x{Root.Height} DIP.");
    }

    [DllImport("user32.dll")]
    private static extern IntPtr GetForegroundWindow();

    public void Dispose()
    {
        if (window != null) window.Close();
        else if (source != null) { source.RootVisual = null; source.Dispose(); }
        if (Root is Border border) border.Child = null;
        application.Shutdown();
        devices.Dispose();
    }
}
