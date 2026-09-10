using System;
using System.Globalization;
using System.Windows;
using System.Windows.Data;

namespace CodectoryCore.UI.Wpf
{
    public sealed class BottomGlassFrameConverter : IValueConverter
    {
        public object Convert(object value, Type targetType, object parameter, CultureInfo culture)
            => new Thickness(0, 0, 0, value is double height ? Math.Max(1, height) : 1);

        public object ConvertBack(object value, Type targetType, object parameter, CultureInfo culture)
            => throw new NotSupportedException();
    }
}
