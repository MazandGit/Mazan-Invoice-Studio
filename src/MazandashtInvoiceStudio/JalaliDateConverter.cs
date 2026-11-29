using System;
using System.Globalization;
using System.Windows.Data;
using MazandashtInvoiceStudio.Core;
namespace MazandashtInvoiceStudio
{
    public sealed class JalaliDateConverter:IValueConverter
    {
        public object Convert(object value,Type targetType,object parameter,CultureInfo culture)=>value==null?"":PersianText.Digits(JalaliDate.Format((DateTime)value));
        public object ConvertBack(object value,Type targetType,object parameter,CultureInfo culture)
        {
            string text=System.Convert.ToString(value);if(string.IsNullOrWhiteSpace(text) && Nullable.GetUnderlyingType(targetType)!=null)return null;
            if(!JalaliDate.TryParse(text,DateTime.Today,out DateTime result))throw new FormatException("تاریخ شمسی معتبر وارد کنید.");return result;
        }
    }
}
