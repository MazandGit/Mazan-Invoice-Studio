using System;
using System.IO;
using System.Linq;
using System.Windows;
using System.Windows.Documents;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using MazandashtInvoiceStudio.Core;
using MazandashtInvoiceStudio.Models;
using MazandashtInvoiceStudio.Services;
namespace MazandashtInvoiceStudio
{
    public partial class MainWindow
    {
        internal void RunV050Smoke()
        {
            var activeInvoice=invoice;
            if(invoice.Options.Kind!="purchase" || KindCombo.SelectedIndex!=1 || InvoiceKindTabs.SelectedIndex!=1 || InvoiceHeading.Text!="فاکتور خرید")throw new InvalidOperationException("A new invoice did not default to purchase.");
            NewInvoice();
            if(invoice.Options.Kind!="purchase" || KindCombo.SelectedIndex!=1 || InvoiceKindTabs.SelectedIndex!=1 || InvoiceHeading.Text!="فاکتور خرید")throw new InvalidOperationException("The New Invoice action did not default to purchase.");
            var saleHeaderInvoice=new Invoice {InvoiceNumber="SALE-HEADER-100",Options=NewPolicy("sale")};
            var saleHeaderDocument=InvoiceDocument.Printable(saleHeaderInvoice);string saleHeaderText=new TextRange(saleHeaderDocument.ContentStart,saleHeaderDocument.ContentEnd).Text;
            if(!saleHeaderText.Contains("فاکتور فروش"))throw new InvalidOperationException("The sale invoice print header was not preserved.");
            LoadDraft(activeInvoice);KindCombo.SelectedIndex=0;
            invoice.CustomerName="طرف حساب آزمایشی";CustomerCombo.Text=invoice.CustomerName;
            invoice.Options.PartyDetails="نشانی آزمایشی | شناسه ملی: ۰۰۰۰۰۰۰۰۰۰ | کدپستی: ۰۰۰۰۰۰۰۰۰۰";
            invoice.Options.IssuerDetails="مرکز خرید و فروش محصولات کشاورزی | تلفن: ۰۱۱۰۰۰۰۰۰۰۰";
            invoice.Options.SaleMode="consignment";invoice.Options.OwnerName="صاحب بار آزمایشی";
            TaxRateBox.Text="9";ApplyInvoiceTax_Click(this,new RoutedEventArgs());invoice.Options.Freight=123;
            invoice.Options.CommissionPercent=5;invoice.Options.MoneyRoundStep=100;
            decimal price=invoice.Lines[0].Price;
            Database.SetSetting("DisplayCurrencyCode","TOMAN");Database.SetSetting("DisplayCurrencySymbol","تومان");Database.SetSetting("DisplayCurrencyDecimals","0");
            if(InvoiceDocument.DisplayCurrencyCode()!="TOMAN"||InvoiceDocument.DisplayCurrencyLabel()!="تومان"||InvoiceDocument.DisplayMoneyValue(invoice,123m)!=12.3m||invoice.Lines[0].Price!=price||invoice.Options.Freight!=123)
                throw new InvalidOperationException("Toman display preference changed the rial ledger or was not applied to display.");
            using(var currencyConnection=Database.Open())using(var currencyCommand=currencyConnection.CreateCommand())
            {
                currencyCommand.CommandText=@"INSERT OR REPLACE INTO ExchangeRates(FromCurrencyCode,ToCurrencyCode,RateToRialExact,EffectiveAt,Source,Notes,CreatedAt)
VALUES('USD','IRR','650000',@date,'smoke','display conversion test',@now)";
                currencyCommand.Parameters.AddWithValue("@date",DateTime.Today.ToString("yyyy-MM-dd",System.Globalization.CultureInfo.InvariantCulture));
                currencyCommand.Parameters.AddWithValue("@now",DateTime.UtcNow.ToString("o",System.Globalization.CultureInfo.InvariantCulture));currencyCommand.ExecuteNonQuery();
            }
            Database.SetSetting("DisplayCurrencyCode","USD");Database.SetSetting("DisplayCurrencySymbol","دلار");Database.SetSetting("DisplayCurrencyDecimals","2");
            if(InvoiceDocument.DisplayCurrencyCode()!="USD"||InvoiceDocument.DisplayCurrencyLabel()!="دلار"||InvoiceDocument.DisplayMoneyValue(invoice,650000m)!=1m)
                throw new InvalidOperationException("Foreign display-currency conversion did not use the saved rial exchange rate.");
            if(Database.GetSetting("BaseCurrencyCode")!="IRR"||Database.GetSetting("CurrencyUnit")!="ریال"||invoice.Lines[0].Price!=price||invoice.Options.Freight!=123)
                throw new InvalidOperationException("Changing display currency altered persisted rial values or the permanent base currency.");
            Database.SetSetting("DisplayCurrencyCode","IRR");Database.SetSetting("DisplayCurrencySymbol","ریال");Database.SetSetting("DisplayCurrencyDecimals","0");
            IssueDateBox.Text="0508";Date_LostFocus(this,new RoutedEventArgs());if(!JalaliDate.Format(invoice.IssueDate).EndsWith("/05/08",StringComparison.Ordinal))throw new InvalidOperationException("Jalali shortcut UI failed.");
            RefreshTotals();decimal exact=invoice.Total;invoice.Options.ShowDecimals=false;
            if(invoice.Total!=exact)throw new InvalidOperationException("Display decimals changed calculations.");
            invoice.Options.ShowDecimals=true;
            Database.SaveInvoice(invoice);var loaded=Database.LoadInvoiceByUid(invoice.Uid);
            if(loaded.Options.TaxPercent!=9 || loaded.Options.SaleMode!="consignment" || loaded.Options.Freight!=123 || loaded.Total!=invoice.Total || loaded.Options.PartyDetails!=invoice.Options.PartyDetails)
                throw new InvalidOperationException("Invoice policy snapshot roundtrip failed.");
            invoice.Options.ShowPayments=false;
            foreach(string paper in new[]{"A4","A5"})
            {
                Database.SetSetting("PrintPaper",paper);
                var document=InvoiceDocument.Printable(invoice);string text=new TextRange(document.ContentStart,document.ContentEnd).Text;
                if(text.Contains("ریز پرداخت‌ها") || text.Contains("دریافت از خریدار"))throw new InvalidOperationException("Hidden payments leaked into print.");
                if(!text.Contains("مالیات بر ارزش افزوده") || !text.Contains("جمع ستون‌ها") || !text.Contains("صورت صاحب بار"))throw new InvalidOperationException("Professional invoice sections missing.");
                SavePrint(document,"v05-sale-"+paper+".png");
            }
            Database.SetSetting("PrintShowCustomerPhone","False");
            Database.SetSetting("PrintTitleFontSize","23");
            Database.SetSetting("PrintColumnWidthsA5","18,82,32,42,45,38,48");
            string previousPhone=invoice.CustomerPhone;invoice.CustomerPhone="09119998877";
            var configured=InvoiceDocument.Build(invoice);
            string configuredText=new TextRange(configured.ContentStart,configured.ContentEnd).Text;
            if(configuredText.Contains("۰۹۱۱۹۹۹۸۸۷۷") || configuredText.Contains("09119998877"))throw new InvalidOperationException("Hidden customer phone leaked into print.");
            var header=configured.Blocks.OfType<Table>().First();
            if(Math.Abs(header.RowGroups[0].Rows[0].Cells[1].Blocks.OfType<Paragraph>().First().FontSize-23*.85)>.001)
                throw new InvalidOperationException("Configured title font size was ignored.");
            var configuredItems=configured.Blocks.OfType<Table>().Skip(2).First();
            double ratio=configuredItems.Columns[1].Width.Value/configuredItems.Columns[0].Width.Value;
            if(Math.Abs(ratio-82d/18)>.001)throw new InvalidOperationException("Paper-specific print column widths were ignored.");
            invoice.CustomerPhone=previousPhone;
            Database.SetSetting("PrintShowCustomerPhone","True");Database.SetSetting("PrintTitleFontSize","19");
            KindCombo.SelectedIndex=1;invoice.Options.SaleMode="cash";UpdatePolicyLabels();
            var purchase=InvoiceDocument.Printable(invoice);string purchaseText=new TextRange(purchase.ContentStart,purchase.ContentEnd).Text;
            if(!purchaseText.Contains("فاکتور خرید") || !purchaseText.Contains("فروشنده: طرف حساب آزمایشی") || purchaseText.Contains("خریدار: مازندشت"))throw new InvalidOperationException("Purchase party roles failed.");
            ExcelArchive.Upsert(invoice);
            using(var book=new ClosedXML.Excel.XLWorkbook(ExcelArchive.EffectivePath)) {if(!book.Worksheets.Contains("خرید") || book.Worksheet("فاکتورها").Cell(1,27).GetString()!="مالیات")throw new InvalidOperationException("Extended Excel archive missing purchase/tax fields.");}
            if(LinesGrid.Columns.Any(c=>c.Visibility==Visibility.Visible && c.ActualWidth<35))throw new InvalidOperationException("Column layout collapsed under workspace scaling.");
            SavePrint(purchase,"v05-purchase-A5.png");Database.SetSetting("PrintPaper","A4");
            Database.SetSetting("UiScale","80");ApplyAppearance();Pump();if(Math.Abs(((ScaleTransform)WorkspaceRoot.LayoutTransform).ScaleX-.8)>.001 || LinesGrid.Columns.Any(c=>c.Visibility==Visibility.Visible && c.ActualWidth<35))throw new InvalidOperationException("Manual UI scaling failed.");Database.SetSetting("UiScale","100");ApplyAppearance();Pump();
            SettingsNavButton.RaiseEvent(new RoutedEventArgs(System.Windows.Controls.Primitives.ButtonBase.ClickEvent));Pump();
            if(InlinePanel.Visibility!=Visibility.Visible || Application.Current.Windows.Cast<Window>().Count(w=>w.IsVisible)!=1 || NavigationRail.Width!=64 || WorkspaceRoot.ColumnDefinitions[0].Width.Value!=64 || SettingsNavButton.ContextMenu!=null)throw new InvalidOperationException("Settings navigation expanded or opened a dropdown instead of using the fixed rail.");
            InlineClose_Click(this,new RoutedEventArgs());Finance_Click(this,new RoutedEventArgs());Pump();
            if(InlinePanel.Visibility!=Visibility.Visible)throw new InvalidOperationException("Finance inline panel failed.");
            InlineClose_Click(this,new RoutedEventArgs());Appearance_Click(this,new RoutedEventArgs());Pump();
            if(InlinePanel.Visibility!=Visibility.Visible)throw new InvalidOperationException("Appearance inline panel failed.");
            var appearanceEditor=InlineContent.Content as System.Windows.Controls.StackPanel;
            var animation=appearanceEditor?.Children.OfType<System.Windows.Controls.ComboBox>().SingleOrDefault(c=>Equals(c.Tag,"AnimationLevel"));
            if(animation==null || animation.Items.Count!=3)throw new InvalidOperationException("Appearance settings do not expose three animation levels.");
            string previousAnimationLevel=Database.GetSetting("AnimationLevel","1");animation.SelectedIndex=2;
            appearanceEditor.Children.OfType<System.Windows.Controls.Button>().Last().RaiseEvent(new RoutedEventArgs(System.Windows.Controls.Primitives.ButtonBase.ClickEvent));
            if(Database.GetSetting("AnimationLevel")!="2" || AnimationLevel!=2)throw new InvalidOperationException("The selected animation level was not persisted.");
            Database.SetSetting("AnimationLevel",previousAnimationLevel);
            InlineClose_Click(this,new RoutedEventArgs());KindCombo.SelectedIndex=0;RefreshTotals();Pump();
            Database.SetSetting("Column.sale.8.font","Tahoma");Database.SetSetting("Column.sale.8.size","14");Database.SetSetting("Column.sale.8.color","#176B5B");Database.SetSetting("PrintMonochrome","False");ApplyAppearance();
            var styled=InvoiceDocument.Printable(invoice);var amountCell=styled.Blocks.OfType<Table>().Skip(2).First().RowGroups[0].Rows[1].Cells.Last();
            if(amountCell.FontSize!=14 || ((SolidColorBrush)amountCell.Foreground).Color!=(Color)ColorConverter.ConvertFromString("#176B5B"))throw new InvalidOperationException("Per-kind column typography/color failed.");
            SavePrint(styled,"v05-configured-column-A4.png");Database.SetSetting("Column.sale.8.size","12");Database.SetSetting("Column.sale.8.color","#172536");Database.SetSetting("PrintMonochrome","True");ApplyAppearance();Pump();
            Preview_Click(this,new RoutedEventArgs());Pump();if(InlinePanel.Visibility!=Visibility.Visible || !(InlineContent.Content is System.Windows.Controls.FlowDocumentPageViewer))throw new InvalidOperationException("Actual inline preview failed.");InlineClose_Click(this,new RoutedEventArgs());
            Dispatcher.BeginInvoke(new Action(()=>{if(NoticeLayer.Visibility!=Visibility.Visible)throw new InvalidOperationException("Inline confirmation not shown.");RaiseKey(System.Windows.Input.Key.Enter);if(NoticeLayer.Visibility!=Visibility.Visible)throw new InvalidOperationException("Enter accepted confirmation.");((System.Windows.Controls.Button)NoticeButtons.Children[NoticeButtons.Children.Count-1]).RaiseEvent(new RoutedEventArgs(System.Windows.Controls.Primitives.ButtonBase.ClickEvent));}));
            if(UiNotice.Show("آزمون تأیید درون‌صفحه‌ای","آزمون",MessageBoxButton.YesNo)!=MessageBoxResult.No || Application.Current.Windows.Cast<Window>().Count(w=>w.IsVisible)!=1)throw new InvalidOperationException("Inline confirmation default-No failed.");Pump();
            var bitmap=new RenderTargetBitmap((int)ActualWidth,(int)ActualHeight,96,96,PixelFormats.Pbgra32);bitmap.Render(this);
            SaveBitmap(bitmap,"v05-workspace.png");
        }
        private static void SavePrint(FlowDocument document,string name)
        {PrintEvidence.Save(document,name);}
        private static void SaveBitmap(BitmapSource bitmap,string name)
        {using(var stream=File.Create(Path.Combine(Database.DataDirectory,name))){var png=new PngBitmapEncoder();png.Frames.Add(BitmapFrame.Create(bitmap));png.Save(stream);}}
    }
}
