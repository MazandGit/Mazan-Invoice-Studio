using System;
using System.Windows;
namespace MazandashtInvoiceStudio
{
    public partial class MainWindow
    {
        private void ApplyInvoiceTax_Click(object sender,RoutedEventArgs e)
        {
            if(!CanEditInvoice())return;
            try
            {
                decimal rate=Read(TaxRateBox);if(rate<0 || rate>100)throw new ArgumentException("نرخ ارزش افزوده باید بین صفر تا صد باشد.");
                decimal previous=invoice.Options.TaxPercent;bool enabled=invoice.Options.TaxEnabled;
                invoice.Options.TaxPercent=rate;invoice.Options.TaxEnabled=rate>0;
                try{var check=invoice.Financial;}catch{invoice.Options.TaxPercent=previous;invoice.Options.TaxEnabled=enabled;throw;}
                RefreshTotals();TotalsAdjustmentError.Text="";
            }
            catch(Exception ex){TotalsAdjustmentError.Text=ex.Message;}
        }
    }
}
