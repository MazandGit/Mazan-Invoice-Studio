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
                string code=FinancialLedgerService.DisplayCurrencyCode();
                decimal shown=FinancialLedgerService.ConvertRialForDisplay(rial,code,DateTime.Today);
                int decimals=FinancialLedgerService.DisplayCurrencyDecimals();
                string format=decimals>0?"#,0."+new string('0',decimals):
                    string.Equals(code,"IRR",StringComparison.OrdinalIgnoreCase)?"#,0.################":"#,0";
                return PersianText.Digits(shown.ToString(format,CultureInfo.InvariantCulture));
            }
            catch{return "—";}
        }

        public object ConvertBack(object value,Type targetType,object parameter,CultureInfo culture)
        {
            if(!LocalizedNumberParser.TryParseDecimal(System.Convert.ToString(value,culture),out decimal shown))return Binding.DoNothing;
            try{return FinancialLedgerService.ConvertDisplayToRial(shown,FinancialLedgerService.DisplayCurrencyCode(),DateTime.Today);}
            catch{return Binding.DoNothing;}
        }
    }
}