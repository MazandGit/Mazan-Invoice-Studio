using System;
using System.Globalization;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Data;
using MazandashtInvoiceStudio.Core;
namespace MazandashtInvoiceStudio
{
    public sealed class JalaliDateConverter:IValueConverter
    {
        public object Convert(object value,Type targetType,object parameter,CultureInfo culture)=>value==null?"":PersianText.Digits(JalaliDate.Format((DateTime)value));
        public object ConvertBack(object value,Type targetType,object parameter,CultureInfo culture)
        {
            string text=System.Convert.ToString(value);
            if(string.IsNullOrWhiteSpace(text))return Nullable.GetUnderlyingType(targetType)!=null?null:Binding.DoNothing;
            return JalaliDate.TryParse(text,DateTime.Today,out DateTime result)?(object)result:Binding.DoNothing;
        }
    }

    public sealed class JalaliDateValidationRule:ValidationRule
    {
        public override ValidationResult Validate(object value,CultureInfo cultureInfo)
        {
            string text=System.Convert.ToString(value,cultureInfo);
            if(string.IsNullOrWhiteSpace(text) || JalaliDate.TryParse(text,DateTime.Today,out _))return ValidationResult.ValidResult;
            return new ValidationResult(false,"تاریخ شمسی معتبر نیست؛ نمونه: ۱۴۰۵/۰۵/۰۸ یا ۰۵۰۸.");
        }
    }
}
