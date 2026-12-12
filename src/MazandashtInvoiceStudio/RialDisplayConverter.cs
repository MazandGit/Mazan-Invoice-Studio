using System;
using System.Globalization;
using System.Windows.Data;
using MazandashtInvoiceStudio.Core;
using MazandashtInvoiceStudio.Services;

namespace MazandashtInvoiceStudio
{
    public sealed class RialDisplayConverter : IValueConverter
    {
        public object Convert(object value,Type targetType,object parameter,CultureInfo culture)
        {
            try
            {
                decimal rial=System.Convert.ToDecimal(value??0m,CultureInfo.InvariantCulture);
                decimal shown=FinancialLedgerService.ConvertRialForDisplay(rial,Database.GetSetting("DisplayCurrencyCode","IRR"),DateTime.Today);
                return PersianText.Digits(shown.ToString("0.############################",CultureInfo.InvariantCulture));
            }
            catch{return "—";}
        }

        public object ConvertBack(object value,Type targetType,object parameter,CultureInfo culture)
        {
            if(!LocalizedNumberParser.TryParseDecimal(System.Convert.ToString(value,culture),out decimal shown))return Binding.DoNothing;
            try{return FinancialLedgerService.ConvertDisplayToRial(shown,Database.GetSetting("DisplayCurrencyCode","IRR"),DateTime.Today);}
            catch{return Binding.DoNothing;}
        }
    }
}