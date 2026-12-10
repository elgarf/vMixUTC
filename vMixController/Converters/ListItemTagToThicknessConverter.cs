using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Text;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Data;
using System.Windows.Markup;

namespace vMixController.Converters
{
    [ValueConversion(typeof(string), typeof(Thickness))]
    public class ListItemTagToThicknessConverter : MarkupExtension, IValueConverter
    {
        private static IValueConverter _instance;

        /// <summary>
        /// Static instance of this converter.
        /// </summary>
        public static IValueConverter Instance => _instance ?? (_instance = new ListItemTagToThicknessConverter());

        public object Convert(object value, Type targetType, object parameter, CultureInfo culture)
        {
            var val = (string)value;
            // Guard against a null binding source; the sibling ListItemTagConverter already
            // handles this (Helpers.EscapeAt returns "" for null).
            if (val == null)
                return new Thickness();
            // Use the same separator as the sibling ListItemTag converters ('~', Helpers.EscapeSymbol)
            // instead of the hard-coded '@'. The tag data is delimited by '~', so '@' never matched
            // and the thickness always fell back to the default (all-zero) margin.
            var ts = val.Split(Helpers.EscapeSymbol[0]);

            if (ts.Length >= 2)
                val = ts[1];
            else
                val = null;

            return string.IsNullOrWhiteSpace((string)val) ? new Thickness() : new Thickness(8, 0, 0, 0);
        }

        public object ConvertBack(object value, Type targetType, object parameter, CultureInfo culture)
        {
            throw new NotImplementedException();
        }

        public override object ProvideValue(IServiceProvider serviceProvider)
        {
            return Instance;
        }
    }
}
