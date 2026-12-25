#nullable enable
using System;
using System.Collections.Generic;
using System.ComponentModel;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Interop;
using System.Windows.Media;
using System.Windows.Media.Animation;
using System.Windows.Threading;

namespace CodectoryCore.UI.Wpf
{
    // Keep window transitions native. This only fills WPF-UI's non-client button feedback gap.
    internal sealed class WindowMotion
    {
        private static readonly DependencyPropertyDescriptor BackgroundDescriptor =
            DependencyPropertyDescriptor.FromProperty(Control.BackgroundProperty, typeof(Control));
        private readonly Window window;
        private readonly Dictionary<int, Control> buttons = new();
        private readonly Dictionary<Control, SolidColorBrush?> backgrounds = new();
        private HwndSource? source;
        private Control? pressed;
        private double normalOpacity;

        private WindowMotion(Window window)
        {
            this.window = window;
            window.ContentRendered += OnContentRendered;
            window.Closed += OnClosed;
        }

        internal static void Attach(Window window) => _ = new WindowMotion(window);
        internal static TimeSpan FeedbackDuration(bool animationsEnabled) =>
            animationsEnabled ? TimeSpan.FromMilliseconds(120) : TimeSpan.Zero;

        private TimeSpan Duration
        {
            get
            {
                if (!SystemParameters.ClientAreaAnimation || !SystemParameters.MinimizeAnimation)
                    return FeedbackDuration(false);
                return window.TryFindResource("FluentFeedbackDuration") is Duration { HasTimeSpan: true } duration
                    ? duration.TimeSpan : FeedbackDuration(true);
            }
        }

        private void OnContentRendered(object? sender, EventArgs e)
        {
            window.ContentRendered -= OnContentRendered;
            // WPF-UI installs its hook in ContentRendered. Add ours afterwards so it observes,
            // but never consumes, messages before the library handles the native caption click.
            window.Dispatcher.BeginInvoke(DispatcherPriority.Loaded, new Action(() =>
            {
                if (PresentationSource.FromVisual(window) is not HwndSource hwndSource
                    || window.Template?.FindName("FluentTitleBar", window) is not Control titleBar) return;
                foreach (var (hit, name) in new[] { (8, "PART_MinimizeButton"), (9, "PART_MaximizeButton"), (20, "PART_CloseButton") })
                {
                    if (titleBar.Template?.FindName(name, titleBar) is not Control button) continue;
                    buttons.Add(hit, button);
                    backgrounds.Add(button, button.Background as SolidColorBrush);
                    BackgroundDescriptor.AddValueChanged(button, OnBackgroundChanged);
                }
                source = hwndSource;
                source.AddHook(OnWindowMessage);
            }));
        }

        private void OnBackgroundChanged(object? sender, EventArgs e)
        {
            if (sender is not Control button || !backgrounds.TryGetValue(button, out SolidColorBrush? previous)
                || ReferenceEquals(previous, button.Background)) return;
            if (button.Background is not SolidColorBrush target)
            {
                backgrounds[button] = null;
                return;
            }
            backgrounds[button] = target;
            TimeSpan duration = Duration;
            if (duration == TimeSpan.Zero) return;
            Color from = previous?.Color ?? target.Color;
            SolidColorBrush animated = target.CloneCurrentValue();
            backgrounds[button] = animated;
            button.SetCurrentValue(Control.BackgroundProperty, animated);
            animated.BeginAnimation(SolidColorBrush.ColorProperty, new ColorAnimation(from, target.Color, duration)
            {
                FillBehavior = FillBehavior.Stop
            });
        }

        private IntPtr OnWindowMessage(IntPtr hwnd, int message, IntPtr wParam, IntPtr lParam, ref bool handled)
        {
            switch (message)
            {
                case 0x00A1: // WM_NCLBUTTONDOWN
                    ResetPressed(true);
                    if (buttons.TryGetValue(unchecked((int)wParam.ToInt64()), out Control? button) && button.IsVisible && button.IsEnabled)
                    {
                        pressed = button;
                        normalOpacity = (double)button.GetAnimationBaseValue(UIElement.OpacityProperty);
                        AnimateOpacity(button, 0.72, Duration, true);
                    }
                    break;
                case 0x00A2: // WM_NCLBUTTONUP
                    ResetPressed(false);
                    break;
                case 0x02A2: // WM_NCMOUSELEAVE
                case 0x001F: // WM_CANCELMODE
                case 0x0215: // WM_CAPTURECHANGED
                case 0x0006 when (wParam.ToInt64() & 0xFFFF) == 0: // WA_INACTIVE
                case 0x0018 when wParam == IntPtr.Zero: // WM_SHOWWINDOW: hidden
                    ResetPressed(true);
                    break;
            }
            return IntPtr.Zero;
        }

        private void ResetPressed(bool immediate)
        {
            if (pressed == null) return;
            Control button = pressed;
            pressed = null;
            AnimateOpacity(button, normalOpacity, immediate ? TimeSpan.Zero : Duration, false);
        }

        private static void AnimateOpacity(Control button, double target, TimeSpan duration, bool hold)
        {
            double from = button.Opacity;
            button.BeginAnimation(UIElement.OpacityProperty, null);
            if (!hold) button.SetCurrentValue(UIElement.OpacityProperty, target);
            if (duration == TimeSpan.Zero)
            {
                button.SetCurrentValue(UIElement.OpacityProperty, target);
                return;
            }
            button.BeginAnimation(UIElement.OpacityProperty, new DoubleAnimation(from, target, duration)
            {
                FillBehavior = hold ? FillBehavior.HoldEnd : FillBehavior.Stop
            });
        }

        private void OnClosed(object? sender, EventArgs e)
        {
            window.ContentRendered -= OnContentRendered;
            window.Closed -= OnClosed;
            ResetPressed(true);
            if (source is { IsDisposed: false }) source.RemoveHook(OnWindowMessage);
            foreach (Control button in backgrounds.Keys)
                BackgroundDescriptor.RemoveValueChanged(button, OnBackgroundChanged);
            backgrounds.Clear();
            buttons.Clear();
        }
    }
}
