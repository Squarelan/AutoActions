using System;
using System.Globalization;
using System.Linq;
using System.Windows.Data;
using System.Windows.Media.Imaging;

namespace CodectoryCore.UI.Wpf
{
    public sealed class CompactIconConverter : IValueConverter
    {
        public object Convert(object value, Type targetType, object parameter, CultureInfo culture)
        {
            if (value is BitmapFrame frame && frame.Decoder is IconBitmapDecoder decoder)
                return decoder.Frames.Where(image => image.PixelWidth <= 64)
                    .OrderByDescending(image => image.PixelWidth).FirstOrDefault() ?? value;
            return value;
        }

        public object ConvertBack(object value, Type targetType, object parameter, CultureInfo culture)
            => throw new NotSupportedException();
    }
}
