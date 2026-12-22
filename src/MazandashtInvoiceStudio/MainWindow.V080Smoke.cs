using System;
using System.IO;
using System.Linq;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Documents;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using MazandashtInvoiceStudio.Models;
using MazandashtInvoiceStudio.Services;
using MazandashtInvoiceStudio.Core;

namespace MazandashtInvoiceStudio
{
    public partial class MainWindow
    {
        internal void RunV080Smoke()
        {
            if(!new Typeface(AppTypography.Resolve(),FontStyles.Normal,FontWeights.Normal,FontStretches.Normal).TryGetGlyphTypeface(out var glyph) || !glyph.CharacterToGlyphMap.ContainsKey('م') || glyph.FontUri.ToString().IndexOf("vazirmatn",StringComparison.OrdinalIgnoreCase)<0)
                throw new InvalidOperationException("Bundled Persian typeface could not be resolved.");
            InlineClose_Click(this,new RoutedEventArgs());
            invoice=new Invoice {InvoiceNumber="LAYOUT-080",CustomerName="طرف حساب آزمایشی",CustomerCode="۰۰۰۷",CustomerPhone="۰۹۱۱۰۰۰۰۰۰۰"};
            int b=Catalog.SaveBasket("سبد آبی صادراتی",.625m,null,"#3478B8");int c=Catalog.SaveCargo("پرتقال تامسون",2.75m,45000m);
            Catalog.SaveProductCombination(c,b,"تامسون ممتاز باغ شمال");ReloadCatalog();LoadDraft(invoice);
            SetProductComboSelection(ProductCombo.Items.Cast<object>().OfType<CatalogProduct>().Single(p=>p.CargoId==c && p.BasketId==b));AddSelectedProduct_Click(this,new RoutedEventArgs());
            var line=invoice.Lines.Single();line.BasketCount=24;line.GrossWeight=420.5m;
            FocusLine(0,0);Pump();var name=FindChild<TextBox>(LinesGrid.Columns[0].GetCellContent(line));name.Text="تامسون دست‌چین — نام نمایشی سفارش";
            if(!CommitGrid(LinesGrid))throw new InvalidOperationException("Display name edit failed.");
            FocusLine(0,5);Pump();var loss=FindChild<TextBox>(LinesGrid.Columns[5].GetCellContent(line));loss.Text="۲٫۷۵";
            if(!CommitGrid(LinesGrid) || line.LossPercent!=2.75m || !line.ProductName.Contains("نام نمایشی"))throw new InvalidOperationException("Fractional loss/name UI failed.");
            invoice.Payments.Add(new Payment {Method="چک",Amount=1000000m,ChequeNumber="۰۰۱۲۳۴",Bank="بانک نمونه",DueDate=DateTime.Today.AddDays(30)});
            invoice.Payments.Add(new Payment {Method="انتقال بانکی",Amount=500000m,PaymentDate=DateTime.Today,IsConfirmed=true,TrackingCode="۰۰۷۸۹"});
            NotesBox.Text="اقلام، وزن و شرایط پرداخت پیش از امضا بررسی شوند.";invoice.Notes=NotesBox.Text;
            CustomerCombo.Text=invoice.CustomerName;PaymentsExpander.IsExpanded=false;
            InvoiceKindTabs.SelectedIndex=0;RefreshTotals();Pump();
            if(InvoiceKindTabs.FlowDirection!=FlowDirection.RightToLeft||InvoiceKindTabs.Items.Count!=2||InvoiceKindTabs.ActualHeight<50||InvoiceKindTabs.ActualWidth<300)
                throw new InvalidOperationException("Sale/purchase tabs must use the readable full-width right-to-left header rail.");
            var saleTab=InvoiceKindTabs.Items[0] as System.Windows.Controls.TabItem;var purchaseTab=InvoiceKindTabs.Items[1] as System.Windows.Controls.TabItem;
            double saleTabCenter=saleTab.PointToScreen(new Point(saleTab.ActualWidth/2,saleTab.ActualHeight/2)).X;
            double purchaseTabCenter=purchaseTab.PointToScreen(new Point(purchaseTab.ActualWidth/2,purchaseTab.ActualHeight/2)).X;
            if(saleTab.ActualWidth<InvoiceKindTabs.ActualWidth*.45||purchaseTab.ActualWidth<InvoiceKindTabs.ActualWidth*.45||saleTabCenter<=purchaseTabCenter)
                throw new InvalidOperationException("The sale tab must occupy the first right-to-left segment with balanced, readable tab widths.");
            if(LinesGrid.ActualWidth<InvoiceWorkspace.ActualWidth*.85)throw new InvalidOperationException("Invoice rows are squeezed beside the product toolbar instead of filling the card.");
            InvoiceScroll.ScrollToTop();Pump();SaveWorkspaceImage("v080-sale-workspace.png");
            InvoiceScroll.ScrollToBottom();Pump();
            var totalsPosition=TotalSummary.TransformToAncestor(InvoiceScroll).Transform(new Point(0,0));
            if(totalsPosition.Y<0 || totalsPosition.Y+TotalSummary.ActualHeight>InvoiceScroll.ActualHeight+5)throw new InvalidOperationException("Totals cannot be reached with the workspace scroll bar.");
            SaveWorkspaceImage("v080-payments-and-totals.png");InvoiceScroll.ScrollToTop();Pump();
            foreach(string kind in new[]{"sale","purchase"})
            {
                InvoiceKindTabs.SelectedIndex=kind=="purchase"?1:0;Pump();
                if(invoice.Options.Kind!=kind)throw new InvalidOperationException("Separate purchase/sale tabs did not change document kind.");
                foreach(string paper in new[]{"A4","A5"})
                {
                    Database.SetSetting("PrintPaper",paper);Database.SetSetting("PrintMonochrome",(paper=="A5").ToString());var doc=InvoiceDocument.Printable(invoice);
                    string text=new TextRange(doc.ContentStart,doc.ContentEnd).Text;
                    if(text.Contains("افت ٪") || text.Contains("وزن افت") || !text.Contains("سررسید چک") || !text.Contains("پرداخت / وصول") || !text.Contains("امضای "+invoice.CustomerName) || !text.Contains("امضای حسابدار / نمایندهٔ مجموعه"))
                        throw new InvalidOperationException("Customer print exposed internal loss or omitted cheque dates/named signatures.");
                    var paginator=((IDocumentPaginatorSource)doc).DocumentPaginator;paginator.ComputePageCount();
                    for(int page=0;page<paginator.PageCount;page++)
                    {
                        PrintEvidence.Save(doc,"v080-"+kind+"-"+paper+"-page"+(page+1)+".png",page);
                    }
                    if(paper=="A4" && paginator.PageCount!=1)throw new InvalidOperationException("A standard one-item/two-payment A4 invoice should fit with both signature sections on one page; actual pages: "+paginator.PageCount);
                }
            }
            InvoiceScroll.ScrollToTop();Pump();SaveWorkspaceImage("v080-purchase-workspace.png");
            Database.SetSetting("PrintPaper","A4");
            // Enough rows to exercise real pagination and retain the signature text after the final row.
            for(int index=0;index<35;index++)invoice.Lines.Add(new InvoiceLine {ProductName="محصول آزمایشی چندصفحه‌ای "+index,BasketName="سبد",GrossWeight=10m,Price=100m});
            var multiple=InvoiceDocument.Printable(invoice);var pages=((IDocumentPaginatorSource)multiple).DocumentPaginator;pages.ComputePageCount();
            if(pages.PageCount<2 || !new TextRange(multiple.ContentStart,multiple.ContentEnd).Text.Contains(ReceiptWording.Payments))throw new InvalidOperationException("Multi-page invoice lost content/signatures.");
            RunManagementPrintDocumentsSmoke();
        }
    }
}
