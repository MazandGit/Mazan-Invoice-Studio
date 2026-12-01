using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;

namespace MazandashtInvoiceStudio
{
    public partial class MainWindow
    {
        private void InvoiceKindTabs_SelectionChanged(object sender,SelectionChangedEventArgs e)
        {
            if(invoice==null || loadingPolicy || e.Source!=InvoiceKindTabs)return;
            KindCombo.SelectedIndex=InvoiceKindTabs.SelectedIndex;
        }
        private void SaleMode_SelectionChanged(object sender,SelectionChangedEventArgs e)
        {
            if(invoice==null || loadingPolicy)return;
            invoice.Options.SaleMode=SaleModeChoice.SelectedIndex==1?"consignment":"cash";
            RefreshTotals();
        }
        private void UpdateInvoiceHeader()
        {
            TaxRateBox.Text=Number(invoice.Options.TaxEnabled?invoice.Options.TaxPercent:0);
            PanelDiscountLabel.Text=invoice.Options.DiscountMode=="percent"?"تخفیف ٪":"تخفیف مبلغی";
            bool purchase=invoice.Options.Kind=="purchase";
            InvoiceKindTabs.SelectedIndex=purchase?1:0;
            SaleModeChoice.SelectedIndex=invoice.Options.SaleMode=="consignment"?1:0;
            InvoiceHeading.Text=purchase?"فاکتور خرید":"فاکتور فروش";
            InvoiceHeading.Foreground=(Brush)new BrushConverter().ConvertFromString(purchase?"#284F78":"#176B5B");
            InvoiceSubheading.Text=purchase?"ثبت فروشنده، کنترل وزن و افت و برنامهٔ پرداخت به فروشنده":"ثبت خریدار، شرح محصول و شرایط تحویل و دریافت وجه";
        }
    }
}
