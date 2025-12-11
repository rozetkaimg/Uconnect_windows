using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Data;
using Microsoft.UI.Xaml.Media;
using System;

namespace Uconnect.Converters
{
    public partial class EqualityToBrushConverter : IValueConverter
    {
        public object Convert(object value, Type targetType, object parameter, string language)
        {
            if (value == null || parameter == null) return null;

            string valStr = value.ToString();
            string paramStr = parameter.ToString();

        
            if (paramStr == "On" && (valStr == "Adapt" || valStr == "Light" || valStr == "Medium" || valStr == "Deep"))
            {
                return (SolidColorBrush)Application.Current.Resources["SystemControlHighlightAccentBrush"];
            }

            if (valStr.Equals(paramStr, StringComparison.OrdinalIgnoreCase))
            {
                var brush = (SolidColorBrush)Application.Current.Resources["SystemControlHighlightAccentBrush"];
                return brush;
            }

            return new SolidColorBrush(Microsoft.UI.Colors.Transparent);
        }

        public object ConvertBack(object value, Type targetType, object parameter, string language) => throw new NotImplementedException();
    }

    public partial class EqualityToForegroundConverter : IValueConverter
    {
        public object Convert(object value, Type targetType, object parameter, string language)
        {
            if (value == null || parameter == null) return Application.Current.Resources["TextFillColorPrimaryBrush"];

            string valStr = value.ToString();
            string paramStr = parameter.ToString();

            if (paramStr == "On" && (valStr == "Adapt" || valStr == "Light" || valStr == "Medium" || valStr == "Deep"))
            {
                return new SolidColorBrush(Microsoft.UI.Colors.White);
            }

            if (valStr.Equals(paramStr, StringComparison.OrdinalIgnoreCase))
            {
                return new SolidColorBrush(Microsoft.UI.Colors.White);
            }

            return Application.Current.Resources["TextFillColorPrimaryBrush"];
        }

        public object ConvertBack(object value, Type targetType, object parameter, string language) => throw new NotImplementedException();
    }
}