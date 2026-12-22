using System;
using System.Globalization;
using System.Windows.Controls;
using System.Windows.Data;
using MazandashtInvoiceStudio.Core;
namespace MazandashtInvoiceStudio
{
    public sealed class LocalizedNumberConverter : IValueConverter
    {
        public object Convert(object value,Type targetType,object parameter,CultureInfo culture)
        {
            if(value==null||value==DBNull.Value||value==System.Windows.DependencyProperty.UnsetValue)value=0m;
            return PersianText.Digits(System.Convert.ToDecimal(value,CultureInfo.InvariantCulture).ToString("0.############################",CultureInfo.InvariantCulture));
        }
        public object ConvertBack(object value,Type targetType,object parameter,CultureInfo culture)
        {
            if(!LocalizedNumberParser.TryParseDecimal(System.Convert.ToString(value),out decimal result))return Binding.DoNothing;
            if(targetType==typeof(int))
                return result==decimal.Truncate(result) && result<=int.MaxValue && result>=int.MinValue?(object)(int)result:Binding.DoNothing;
            return result;
        }
    }

    public sealed class LocalizedNumberValidationRule:ValidationRule
    {
        public bool IsInteger {get;set;}
        public override ValidationResult Validate(object value,CultureInfo cultureInfo)
        {
            if(!LocalizedNumberParser.TryParseDecimal(System.Convert.ToString(value,cultureInfo),out decimal number))
                return new ValidationResult(false,"عدد معتبر وارد کنید؛ از ارقام فارسی، عربی یا لاتین استفاده کنید.");
            if(IsInteger && (number!=decimal.Truncate(number) || number>int.MaxValue || number<int.MinValue))
                return new ValidationResult(false,"تعداد سبد باید عدد صحیح باشد.");
            return ValidationResult.ValidResult;
        }
    }
}
