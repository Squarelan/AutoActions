// Windows 11 Mica backdrop for plain WPF windows. The recipe: DWM system
// backdrop attribute + a transparent render target + a transparent window
// background. Silently does nothing below Windows 11 22H2 (build 22621) -
// the app then keeps its solid themed background.
using System;
using System.Runtime.InteropServices;
using System.Windows;
using System.Windows.Interop;
using System.Windows.Media;

namespace CodectoryCore.UI.Wpf
{
    public static class MicaBackdropHelper
    {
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
            if (!IsSupported || window == null)
                return false;

            try
            {
                IntPtr hwnd = new WindowInteropHelper(window).Handle;
                if (hwnd == IntPtr.Zero)
                    return false;

                // The DWM backdrop only composes over the extended frame; without
                // this the transparent WPF surface renders as plain black.
                var margins = new MARGINS { cxLeftWidth = -1, cxRightWidth = -1, cyTopHeight = -1, cyBottomHeight = -1 }; // sheet of glass
                DwmExtendFrameIntoClientArea(hwnd, ref margins);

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
