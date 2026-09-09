using System;
using System.Collections.Generic;
using System.Linq;
using System.Runtime.InteropServices;
using System.Windows;
using System.Windows.Media;

namespace AutoActions
{
    internal static class WindowPlacement
    {
        internal static bool IsValid(Size size) => double.IsFinite(size.Width) && double.IsFinite(size.Height)
            && size.Width > 0 && size.Height > 0;

        internal static bool IsValid(Point point) => double.IsFinite(point.X) && double.IsFinite(point.Y)
            && point.X != -32000 && point.Y != -32000;

        private static bool IsValid(Rect bounds) => !bounds.IsEmpty && IsValid(bounds.Location)
            && IsValid(bounds.Size) && double.IsFinite(bounds.Right) && double.IsFinite(bounds.Bottom);

        internal static bool Capture(Window window, UserAppSettings settings) => Capture(settings,
            new Rect(window.Left, window.Top, window.ActualWidth, window.ActualHeight),
            window.RestoreBounds, window.WindowState);

        internal static bool Capture(UserAppSettings settings, Rect current, Rect restore, WindowState state)
        {
            Rect normal = state == WindowState.Normal ? current : restore;
            if (!IsValid(normal)) return false;
            lock (UserAppSettings._settingsLock)
            {
                bool maximized = state == WindowState.Minimized ? settings.WindowMaximized : state == WindowState.Maximized;
                if (settings.WindowPosition == normal.Location && settings.WindowSize == normal.Size
                    && settings.WindowMaximized == maximized) return false;
                settings.WindowPosition = normal.Location;
                settings.WindowSize = normal.Size;
                settings.WindowMaximized = maximized;
                return true;
            }
        }

        internal static Rect FitToWorkArea(Rect bounds, Size minimum, IReadOnlyList<Rect> workAreas)
        {
            var areas = workAreas.Where(IsValid).ToArray();
            if (areas.Length == 0) throw new ArgumentException("At least one valid work area is required.", nameof(workAreas));
            if (!IsValid(bounds)) bounds = new Rect(areas[0].Location, new Size(1080, 720));
            Rect target = areas.OrderByDescending(area => IntersectionArea(bounds, area))
                .ThenBy(area => DistanceSquared(bounds, area)).First();
            double width = Math.Min(target.Width, Math.Max(minimum.Width, bounds.Width));
            double height = Math.Min(target.Height, Math.Max(minimum.Height, bounds.Height));
            return new Rect(Math.Clamp(bounds.Left, target.Left, target.Right - width),
                Math.Clamp(bounds.Top, target.Top, target.Bottom - height), width, height);
        }

        private static double IntersectionArea(Rect bounds, Rect area)
        {
            bounds.Intersect(area);
            return bounds.IsEmpty ? 0 : bounds.Width * bounds.Height;
        }

        private static double DistanceSquared(Rect bounds, Rect area)
        {
            double x = bounds.Left + bounds.Width / 2;
            double y = bounds.Top + bounds.Height / 2;
            double dx = x - Math.Clamp(x, area.Left, area.Right);
            double dy = y - Math.Clamp(y, area.Top, area.Bottom);
            return dx * dx + dy * dy;
        }

        internal static void Restore(Window window, UserAppSettings settings) => Restore(window, settings, GetWorkAreas(window));

        internal static void Restore(Window window, UserAppSettings settings, IReadOnlyList<Rect> workAreas)
        {
            Size size = settings.WindowSize;
            Point position = settings.WindowPosition ?? new Point(
                workAreas[0].Left + (workAreas[0].Width - size.Width) / 2,
                workAreas[0].Top + (workAreas[0].Height - size.Height) / 2);
            Rect bounds = FitToWorkArea(new Rect(position, size), new Size(window.MinWidth, window.MinHeight), workAreas);
            window.WindowState = WindowState.Normal;
            window.WindowStartupLocation = WindowStartupLocation.Manual;
            window.MinWidth = Math.Min(window.MinWidth, bounds.Width);
            window.MinHeight = Math.Min(window.MinHeight, bounds.Height);
            window.Left = bounds.Left;
            window.Top = bounds.Top;
            window.Width = bounds.Width;
            window.Height = bounds.Height;
            window.WindowState = settings.WindowMaximized ? WindowState.Maximized : WindowState.Normal;
        }

        private static IReadOnlyList<Rect> GetWorkAreas(Window window)
        {
            var areas = new List<Rect>();
            DpiScale dpi = VisualTreeHelper.GetDpi(window);
            MonitorEnum callback = (IntPtr monitor, IntPtr hdc, ref NativeRect rectangle, IntPtr data) =>
            {
                var info = new MonitorInfo { Size = Marshal.SizeOf<MonitorInfo>() };
                if (GetMonitorInfo(monitor, ref info))
                {
                    // Win32 work areas are pixels; the system-DPI-aware window stores DIPs.
                    Rect area = new Rect(info.Work.Left / dpi.DpiScaleX, info.Work.Top / dpi.DpiScaleY,
                        (info.Work.Right - info.Work.Left) / dpi.DpiScaleX,
                        (info.Work.Bottom - info.Work.Top) / dpi.DpiScaleY);
                    if (IsValid(area))
                    {
                        if ((info.Flags & 1) != 0) areas.Insert(0, area);
                        else areas.Add(area);
                    }
                }
                return true;
            };
            EnumDisplayMonitors(IntPtr.Zero, IntPtr.Zero, callback, IntPtr.Zero);
            if (areas.Count == 0) areas.Add(SystemParameters.WorkArea);
            return areas;
        }

        [StructLayout(LayoutKind.Sequential)]
        private struct NativeRect
        {
            public int Left, Top, Right, Bottom;
        }

        [StructLayout(LayoutKind.Sequential)]
        private struct MonitorInfo
        {
            public int Size;
            public NativeRect Monitor, Work;
            public uint Flags;
        }

        private delegate bool MonitorEnum(IntPtr monitor, IntPtr hdc, ref NativeRect rectangle, IntPtr data);

        [DllImport("user32.dll")]
        [return: MarshalAs(UnmanagedType.Bool)]
        private static extern bool EnumDisplayMonitors(IntPtr hdc, IntPtr clip, MonitorEnum callback, IntPtr data);

        [DllImport("user32.dll", CharSet = CharSet.Unicode)]
        [return: MarshalAs(UnmanagedType.Bool)]
        private static extern bool GetMonitorInfo(IntPtr monitor, ref MonitorInfo info);
    }
}
