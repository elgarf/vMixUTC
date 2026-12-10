using System;
using System.Globalization;
using System.Windows.Data;
using System.Windows.Markup;

namespace vMixController.Converters
{
    /// <summary>
    /// Converts a <see cref="CultureInfo"/> to its display name for the language menu.
    /// The built-in NativeName for zh-CN is "中文(中国)"; this maps it to the clearer
    /// "简体中文(中国)" while leaving every other locale on its NativeName.
    /// </summary>
    public class CultureDisplayNameConverter : MarkupExtension, IValueConverter
    {
        private static IValueConverter _instance;

        /// <summary>
        /// Static instance of this converter.
        /// </summary>
        public static IValueConverter Instance => _instance ?? (_instance = new CultureDisplayNameConverter());

        public object Convert(object value, Type targetType, object parameter, CultureInfo culture)
        {
            if (value is CultureInfo ci)
            {
                if (ci.Name == "zh-CN")
                    return "简体中文(中国)";
                return ci.NativeName;
            }
            return value;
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
