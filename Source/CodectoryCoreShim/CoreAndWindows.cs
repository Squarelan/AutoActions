// Vendored: CodectoryCore (VersionExtension), CodectoryCore.Windows (AutoStart),
// CodectoryCore.Windows.Icons (IconHelper) and the (unused, but imported)
// CodectoryCore.Windows.FileSystem namespace.
using System;
using System.Drawing;
using System.Reflection;
using System.Runtime.InteropServices;
using System.Diagnostics;
using System.Windows;
using Microsoft.Win32;

namespace CodectoryCore
{
    public static class VersionExtension
    {
        /// <summary>
        /// Major.Minor.Build of the assembly version (revision dropped).
        /// </summary>
        public static Version ApplicationVersion(Assembly assembly)
        {
            Version version = assembly.GetName().Version;
            return new Version(version.Major, version.Minor, Math.Max(version.Build, 0));
        }
    }
}

namespace CodectoryCore.Windows
{
    public static class AutoStart
    {
        private const string RunKey = @"Software\Microsoft\Windows\CurrentVersion\Run";

        /// <summary>Registers the executable in the current user's Run key.</summary>
        public static void Activate(string name, string exePath)
        {
            using (RegistryKey key = Registry.CurrentUser.OpenSubKey(RunKey, true))
            {
                if (key != null)
                    key.SetValue(name, $"\"{exePath}\"");
            }
        }

        /// <summary>Removes the executable from the current user's Run key.</summary>
        public static void Deactivate(string name, string exePath)
        {
            using (RegistryKey key = Registry.CurrentUser.OpenSubKey(RunKey, true))
            {
                // Only remove when the stored path matches, so a foreign entry with
                // the same name is left alone.
                if (key == null)
                    return;
                object existing = key.GetValue(name);
                if (existing == null || existing.ToString().Replace("\"", "").Equals(exePath, StringComparison.OrdinalIgnoreCase))
                    key.DeleteValue(name, false);
            }
        }
    }

    /// <summary>Static window helpers (named after the original library's class).</summary>
    public static class Window
    {
        [DllImport("user32.dll")]
        private static extern bool SetForegroundWindow(IntPtr hWnd);

        [DllImport("user32.dll")]
        private static extern bool ShowWindow(IntPtr hWnd, int nCmdShow);

        private const int SW_RESTORE = 9;

        /// <summary>Brings a specific window handle to the front.</summary>
        public static void BringWindowToFront(IntPtr handle)
        {
            if (handle == IntPtr.Zero)
                return;
            ShowWindow(handle, SW_RESTORE);
            SetForegroundWindow(handle);
        }

        /// <summary>Brings the first matching process's main window to the front.</summary>
        public static void BringMainWindowToFront(string processName)
        {
            Process[] processes = Process.GetProcessesByName(processName);
            try
            {
                foreach (Process process in processes)
                {
                    if (process.MainWindowHandle != IntPtr.Zero)
                    {
                        BringWindowToFront(process.MainWindowHandle);
                        break;
                    }
                }
            }
            finally
            {
                foreach (Process process in processes)
                    process.Dispose();
            }
        }
    }
}

namespace CodectoryCore.UI.Wpf
{
    public static class UIServices
    {
        private static bool _isBusy;

        /// <summary>
        /// Pumps the dispatcher until idle with a wait cursor (standard WPF busy
        /// pattern used before long-running UWP enumeration work).
        /// </summary>
        public static void SetBusyState()
        {
            if (_isBusy)
                return;
            _isBusy = true;
            try
            {
                System.Windows.Input.Mouse.OverrideCursor = System.Windows.Input.Cursors.Wait;
                Application.Current?.Dispatcher.Invoke(() => { }, System.Windows.Threading.DispatcherPriority.ContextIdle);
            }
            finally
            {
                System.Windows.Input.Mouse.OverrideCursor = null;
                _isBusy = false;
            }
        }
    }
}

namespace CodectoryCore.Windows.FileSystem
{
    // Intentionally empty: ApplicationItem.cs imports this namespace but uses no
    // symbol from it. The empty namespace keeps the using directive valid.
}

namespace CodectoryCore.Windows.Icons
{
    public static class IconHelper
    {
        [StructLayout(LayoutKind.Sequential, CharSet = CharSet.Unicode)]
        private struct SHFILEINFO
        {
            public IntPtr hIcon;
            public int iIcon;
            public uint dwAttributes;
            [MarshalAs(UnmanagedType.ByValTStr, SizeConst = 260)]
            public string szDisplayName;
            [MarshalAs(UnmanagedType.ByValTStr, SizeConst = 80)]
            public string szTypeName;
        }

        private const uint SHGFI_ICON = 0x000000100;
        private const uint SHGFI_LARGEICON = 0x000000000;

        [DllImport("shell32.dll", CharSet = CharSet.Unicode)]
        private static extern IntPtr SHGetFileInfo(string pszPath, uint fileAttributes, ref SHFILEINFO psfi, uint fileInfoSize, uint flags);

        [DllImport("user32.dll")]
        private static extern bool DestroyIcon(IntPtr hIcon);

        /// <summary>Returns the shell icon (32x32) of the file as a Bitmap.</summary>
        public static Bitmap GetFileIcon(string filePath)
        {
            if (string.IsNullOrEmpty(filePath))
                return null;

            SHFILEINFO info = new SHFILEINFO();
            IntPtr result = SHGetFileInfo(filePath, 0, ref info, (uint)Marshal.SizeOf<SHFILEINFO>(), SHGFI_ICON | SHGFI_LARGEICON);
            if (result == IntPtr.Zero || info.hIcon == IntPtr.Zero)
                return null;

            try
            {
                using (Icon icon = Icon.FromHandle(info.hIcon))
                using (Bitmap raw = icon.ToBitmap())
                    return (Bitmap)raw.Clone();
            }
            finally
            {
                DestroyIcon(info.hIcon);
            }
        }
    }
}
