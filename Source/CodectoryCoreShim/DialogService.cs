// Vendored: DialogService + window/user-control bases from CodectoryCore.UI.Wpf.
// DialogService.ShowDialogModal(viewModel, size) resolves the view through the
// application-level DataTemplates (App.xaml maps each dialog view-model to its
// view) and hosts the view-model in a modal window.
using System;
using System.Windows;
using System.Windows.Controls;

namespace CodectoryCore.UI.Wpf
{
    public class DialogService
    {
        public void ShowDialogModal(object contentViewModel)
            => ShowDialogModal(contentViewModel, new System.Drawing.Size(600, 400));

        public void ShowDialogModal(object contentViewModel, System.Drawing.Size size)
        {
            if (contentViewModel == null)
                return;

            var window = new Window
            {
                Content = contentViewModel,
                DataContext = contentViewModel,
                Width = size.Width,
                Height = size.Height,
                SizeToContent = SizeToContent.Manual,
                WindowStartupLocation = WindowStartupLocation.CenterScreen,
                ShowInTaskbar = false,
                MinWidth = Math.Min(size.Width, 500),
                MinHeight = Math.Min(size.Height, 400)
            };

            // Match the main window's themed look: same background brush (follows
            // the light/dark theme), same font, app icon, and centered over the
            // main window instead of the screen.
            if (Application.Current?.TryFindResource("FluentWindowStyle") is Style windowStyle)
                window.Style = windowStyle;
            window.SetResourceReference(Window.BackgroundProperty, "WindowBackgroundBrush");
            window.SetResourceReference(Window.ForegroundProperty, "ForegroundBrush");
            window.SetResourceReference(Window.FontFamilyProperty, "WinUIFontFamily");

            var owner = Application.Current?.MainWindow;
            if (owner != null && owner != window && owner.IsLoaded && owner.IsVisible)
            {
                window.Owner = owner;
                window.WindowStartupLocation = WindowStartupLocation.CenterOwner;
                if (owner.Icon != null)
                    window.Icon = owner.Icon;
            }
            else if (owner?.Icon != null)
            {
                window.Icon = owner.Icon;
            }

            // Dialog view-models may expose a Title; bind silently (no-op when the
            // property does not exist on the view-model).
            window.SetBinding(Window.TitleProperty, new System.Windows.Data.Binding("Title"));

            window.SourceInitialized += (s, e) => MicaBackdropHelper.TryApply(window);
            WindowMotion.Attach(window);
            window.ShowDialog();
        }
    }

    public class MainWindowBase : Window
    {
        public MainWindowBase()
        {
            // Windows 11: Mica backdrop (falls back to the solid themed
            // background on older systems).
            SourceInitialized += (s, e) => MicaBackdropHelper.TryApply(this);
            DataContextChanged += (s, e) =>
            {
                if (DialogService != null)
                    PushToDataContext(this, DialogService);
            };
            WindowMotion.Attach(this);
        }

        public static readonly DependencyProperty DialogServiceProperty =
            DependencyProperty.Register(nameof(DialogService), typeof(DialogService), typeof(MainWindowBase),
                new PropertyMetadata(null, OnDialogServiceChanged));

        public DialogService DialogService
        {
            get => (DialogService)GetValue(DialogServiceProperty);
            set => SetValue(DialogServiceProperty, value);
        }

        private static void OnDialogServiceChanged(DependencyObject d, DependencyPropertyChangedEventArgs e)
        {
            if (d is MainWindowBase window && e.NewValue is DialogService service)
                PushToDataContext(window, service);
        }

        private static void PushToDataContext(MainWindowBase window, DialogService service)
        {
            if ((window.DataContext as BaseViewModel) is BaseViewModel vm)
                vm.DialogService = service;
        }
    }

    public class UserControlBase : UserControl
    {
        public UserControlBase()
        {
            DataContextChanged += (s, e) =>
            {
                if (DialogService != null)
                    PushToDataContext(this, DialogService);
            };
        }

        public static readonly DependencyProperty DialogServiceProperty =
            DependencyProperty.Register(nameof(DialogService), typeof(DialogService), typeof(UserControlBase),
                new PropertyMetadata(null, OnDialogServiceChanged));

        public DialogService DialogService
        {
            get => (DialogService)GetValue(DialogServiceProperty);
            set => SetValue(DialogServiceProperty, value);
        }

        private static void OnDialogServiceChanged(DependencyObject d, DependencyPropertyChangedEventArgs e)
        {
            if (d is UserControlBase control && e.NewValue is DialogService service)
                PushToDataContext(control, service);
        }

        private static void PushToDataContext(UserControlBase control, DialogService service)
        {
            if ((control.DataContext as BaseViewModel) is BaseViewModel vm)
                vm.DialogService = service;
        }
    }
}
