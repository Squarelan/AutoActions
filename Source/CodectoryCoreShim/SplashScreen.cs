// Vendored: SplashScreen from CodectoryCore.UI.Wpf.
// API used by AutoActionsDaemon: parameterless ctor, SetImageFromBitmap(Bitmap),
// settable Text, Show(), Close().
using System;
using System.Drawing;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Interop;
using System.Windows.Media;
using System.Windows.Media.Imaging;

namespace CodectoryCore.UI.Wpf
{
    public class SplashScreen : Window
    {
        private readonly System.Windows.Controls.Image _image = new System.Windows.Controls.Image();
        private readonly TextBlock _textBlock = new TextBlock
        {
            HorizontalAlignment = HorizontalAlignment.Center,
            Visibility = Visibility.Collapsed, // startup splash has no text - no band below the logo
            Foreground = System.Windows.Media.Brushes.White,
            Margin = new Thickness(0, 6, 0, 10),
            FontSize = 14
        };

        public SplashScreen()
        {
            WindowStyle = WindowStyle.None;
            ResizeMode = ResizeMode.NoResize;
            ShowInTaskbar = false;
            SizeToContent = SizeToContent.WidthAndHeight;
            WindowStartupLocation = WindowStartupLocation.CenterScreen;
            Topmost = true;
            // Follow the image's alpha so no dark band shows around/under the logo.
            WindowStyle = WindowStyle.None;
            Background = System.Windows.Media.Brushes.Transparent;
            AllowsTransparency = true;

            var stack = new StackPanel();
            // The source SplashScreen.png is much larger than what the original
            // splash window showed; cap the display size so the window stays
            // compact regardless of the image's native resolution.
            _image.MaxWidth = 320;
            _image.MaxHeight = 320;
            _image.Stretch = Stretch.Uniform;
            _image.SizeChanged += (sender, e) =>
                _image.Clip = new RectangleGeometry(new Rect(e.NewSize), 16, 16);
            stack.Children.Add(_image);
            stack.Children.Add(_textBlock);
            Content = stack;
        }

        public string Text
        {
            get => _textBlock.Text;
            set
            {
                _textBlock.Text = value;
                _textBlock.Visibility = string.IsNullOrEmpty(value) ? Visibility.Collapsed : Visibility.Visible;
            }
        }

        public void SetImageFromBitmap(Bitmap bitmap)
        {
            if (bitmap == null)
                return;

            IntPtr hBitmap = IntPtr.Zero;
            try
            {
                hBitmap = bitmap.GetHbitmap();
                var source = Imaging.CreateBitmapSourceFromHBitmap(
                    hBitmap, IntPtr.Zero, Int32Rect.Empty, BitmapSizeOptions.FromEmptyOptions());
                source.Freeze();
                _image.Source = source;
            }
            catch
            {
                // A failed splash image must not break startup.
            }
            finally
            {
                if (hBitmap != IntPtr.Zero)
                    DeleteObject(hBitmap);
            }
        }

        [System.Runtime.InteropServices.DllImport("gdi32.dll")]
        private static extern bool DeleteObject(IntPtr hObject);
    }
}
