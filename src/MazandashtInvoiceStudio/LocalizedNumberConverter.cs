using System;
using System.Globalization;
using System.Windows.Data;
using MazandashtInvoiceStudio.Core;
namespace MazandashtInvoiceStudio
{
    public sealed class LocalizedNumberConverter : IValueConverter
    {
        public object Convert(object value,Type targetType,object parameter,CultureInfo culture)
            => PersianText.Digits(System.Convert.ToDecimal(value??0,CultureInfo.InvariantCulture).ToString("0.############################",CultureInfo.InvariantCulture));
        public object ConvertBack(object value,Type targetType,object parameter,CultureInfo culture)
        {
            if(!LocalizedNumberParser.TryParseDecimal(System.Convert.ToString(value),out decimal result))throw new FormatException("عدد معتبر وارد کنید.");
            if(targetType==typeof(int)) { if(result!=decimal.Truncate(result) || result>int.MaxValue || result<int.MinValue)throw new FormatException("تعداد سبد باید عدد صحیح باشد.");return (int)result; }
            return result;
        }
    }
}
