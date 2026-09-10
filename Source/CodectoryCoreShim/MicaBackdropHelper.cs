// Native rounded corners on Windows 11; Mica requires Windows 11 22H2.
// Earlier versions keep the solid themed background.
using System;
using System.Runtime.InteropServices;
using System.Windows;
using System.Windows.Interop;
using System.Windows.Media;
using System.Windows.Shell;

namespace CodectoryCore.UI.Wpf
{
    public static class MicaBackdropHelper
    {
        private const int DWMWA_WINDOW_CORNER_PREFERENCE = 33;
        private const int DWMWCP_ROUND = 2;
        private const int DWMWA_SYSTEMBACKDROP_TYPE = 38;
        private const int DWMSBT_MAINWINDOW = 2; // Mica

        private static readonly bool IsSupported = Environment.OSVersion.Version.Build >= 22621;

        [DllImport("dwmapi.dll")]
        private static extern int DwmSetWindowAttribute(IntPtr hwnd, int attribute, ref int value, int size);

        [StructLayout(LayoutKind.Sequential)]
        private struct MARGINS
        {
            public int cxLeftWidth;
            public int cxRightWidth;
            public int cyTopHeight;
            public int cyBottomHeight;
        }

        [DllImport("dwmapi.dll")]
        private static extern int DwmExtendFrameIntoClientArea(IntPtr hwnd, ref MARGINS margins);

        /// <summary>
        /// Applies the Mica backdrop to a window whose HWND already exists
        /// (call from OnSourceInitialized / SourceInitialized). Returns false
        /// when the OS does not support it - the caller then keeps its solid
        /// themed background.
        /// </summary>
        public static bool TryApply(Window window)
        {
            if (window == null || Environment.OSVersion.Version.Build < 22000)
                return false;

            try
            {
                IntPtr hwnd = new WindowInteropHelper(window).Handle;
                if (hwnd == IntPtr.Zero)
                    return false;

                int corners = DWMWCP_ROUND;
                DwmSetWindowAttribute(hwnd, DWMWA_WINDOW_CORNER_PREFERENCE, ref corners, sizeof(int));
                if (!IsSupported) return false;

                // WindowChrome owns glass margins; overwriting them redraws native caption buttons over the custom title bar.
                if (WindowChrome.GetWindowChrome(window) == null)
                {
                    var margins = new MARGINS { cxLeftWidth = -1, cxRightWidth = -1, cyTopHeight = -1, cyBottomHeight = -1 };
                    DwmExtendFrameIntoClientArea(hwnd, ref margins);
                }

                int backdrop = DWMSBT_MAINWINDOW;
                int hr = DwmSetWindowAttribute(hwnd, DWMWA_SYSTEMBACKDROP_TYPE, ref backdrop, sizeof(int));
                if (hr != 0)
                    return false;

                // WPF paints its own surface - make it transparent so the DWM
                // backdrop shows through, otherwise the solid background wins.
                HwndSource.FromHwnd(hwnd).CompositionTarget.BackgroundColor = Colors.Transparent;
                window.Background = Brushes.Transparent;
                return true;
            }
            catch
            {
                return false;
            }
        }
    }
}
