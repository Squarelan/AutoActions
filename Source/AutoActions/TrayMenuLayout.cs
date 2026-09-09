using System;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Media;
using System.Windows.Media.Animation;
using System.Windows.Threading;

namespace AutoActions
{
    internal static class TrayMenuLayout
    {
        internal static void Configure(ContextMenu menu)
        {
            menu.Opened -= OnOpened;
            menu.Opened += OnOpened;
        }

        private static void OnOpened(object sender, RoutedEventArgs args)
        {
            var menu = (ContextMenu)sender;
            menu.Dispatcher.BeginInvoke(DispatcherPriority.Normal, new Action(() =>
            {
                if (menu.IsOpen && menu.Template?.FindName("Border", menu) is FrameworkElement surface)
                    ShowSurface(surface, SystemParameters.ClientAreaAnimation && SystemParameters.MenuAnimation);
            }));
        }

        internal static void ShowSurface(FrameworkElement surface, bool animate)
        {
            // A translating parent leaves a child Popup anchored at its old screen position.
            var translation = surface.RenderTransform as TranslateTransform;
            if (translation == null || translation.IsFrozen)
                surface.RenderTransform = translation = new TranslateTransform();
            // A completed local clock overrides the template storyboard layer without moving the surface.
            translation.BeginAnimation(TranslateTransform.YProperty, new DoubleAnimation(0, 0, new Duration(TimeSpan.Zero)));
            translation.Y = 0;
            surface.BeginAnimation(UIElement.OpacityProperty, null);
            surface.Opacity = 1;
            if (!animate) return;
            var duration = (Duration)surface.FindResource("TrayMenuFadeDuration");
            surface.BeginAnimation(UIElement.OpacityProperty, new DoubleAnimation(0, 1, duration)
            {
                FillBehavior = FillBehavior.Stop,
                EasingFunction = new QuadraticEase { EasingMode = EasingMode.EaseOut }
            });
        }
    }

    internal sealed class TrayMenuItem : MenuItem
    {
        public TrayMenuItem() => SubmenuOpened += OnSubmenuOpened;

        public override void OnApplyTemplate()
        {
            base.OnApplyTemplate();
            if (!(Template?.FindName("Popup", this) is Popup popup) ||
                !(Template.FindName("SubmenuBorder", this) is Border surface)) return;
            popup.PlacementTarget = this;
            popup.Placement = PlacementMode.Custom;
            popup.HorizontalOffset = popup.VerticalOffset = 0;
            surface.MinWidth = (double)FindResource("TraySubmenuMinWidth");
            surface.MaxWidth = (double)FindResource("TraySubmenuMaxWidth");
            double gap = (double)FindResource("TraySubmenuGap");
            popup.CustomPopupPlacementCallback = (popupSize, targetSize, offset) =>
                GetPlacements(popupSize, targetSize, surface.Margin, gap,
                    FlowDirection == FlowDirection.RightToLeft || SystemParameters.MenuDropAlignment);
        }

        internal static CustomPopupPlacement[] GetPlacements(Size popup, Size target, Thickness shadow, double gap, bool preferLeft)
        {
            var right = new CustomPopupPlacement(new Point(target.Width + gap - shadow.Left, -shadow.Top), PopupPrimaryAxis.Vertical);
            var left = new CustomPopupPlacement(new Point(-popup.Width + shadow.Right - gap, -shadow.Top), PopupPrimaryAxis.Vertical);
            return preferLeft ? new[] { left, right } : new[] { right, left };
        }

        private void OnSubmenuOpened(object sender, RoutedEventArgs args)
        {
            if (!ReferenceEquals(args.OriginalSource, this)) return;
            Dispatcher.BeginInvoke(DispatcherPriority.Normal, new Action(() =>
            {
                if (IsSubmenuOpen && Template?.FindName("SubmenuBorder", this) is FrameworkElement surface)
                    TrayMenuLayout.ShowSurface(surface, SystemParameters.ClientAreaAnimation && SystemParameters.MenuAnimation);
            }));
        }
    }
}
