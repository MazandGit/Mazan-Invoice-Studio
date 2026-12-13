using System;
using System.IO;
using System.Linq;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using MazandashtInvoiceStudio.Services;
namespace MazandashtInvoiceStudio
{
    public partial class MainWindow
    {
        private static void WaitForImport(Func<bool> done)
        {
            var deadline=DateTime.UtcNow.AddSeconds(20);
            while(!done()&&DateTime.UtcNow<deadline){Pump();System.Threading.Thread.Sleep(10);}Pump();
            if(!done())throw new InvalidOperationException("Import UI did not finish its asynchronous operation.");
        }
        internal void RunV110Smoke()
        {
            string previous=Database.GetSetting("AnimationLevel","1");
            try
            {
                Database.SetSetting("AnimationLevel","0");
                double workspaceWidth=InvoiceScroll.ActualWidth;
                TransferNavButton.Focus();OpenNavigation(TransferNavButton);Pump();
                if(navigationFlyout?.IsOpen!=true||navigationAction==null||navigationAction.ActualWidth!=216||NavigationRail.ActualWidth!=64||InvoiceScroll.ActualWidth!=workspaceWidth)throw new InvalidOperationException("Navigation flyout changed workspace size or failed to expand.");
                var actionLeft=navigationAction.PointToScreen(new Point(0,0));var ownerLeft=TransferNavButton.PointToScreen(new Point(0,0));
                if(actionLeft.X>=ownerLeft.X-100)throw new InvalidOperationException("RTL navigation did not expand to the physical left.");
                var image=new RenderTargetBitmap(216,48,96,96,PixelFormats.Pbgra32);image.Render(navigationAction);
                using(var output=File.Create(Path.Combine(Database.DataDirectory,"v110-navigation-flyout.png"))){var png=new PngBitmapEncoder();png.Frames.Add(BitmapFrame.Create(image));png.Save(output);}
                navigationAction.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));Pump();
                if(navigationFlyout.IsOpen||!(InlineContent.Content is TabControl hub)||hub.SelectedIndex!=4)throw new InvalidOperationException("Expanded navigation action did not route to import workspace.");
                var transfer=((TabItem)hub.Items[4]).Content as TabControl;
                if(transfer==null||transfer.Items.Count!=3)throw new InvalidOperationException("Import workspace has no separate financial and weighbridge paths.");
                var weighbridgeTab=((TabItem)transfer.Items[2]).Content as StackPanel;
                var weighbridgeTemplate=weighbridgeTab?.Children.OfType<WrapPanel>().SelectMany(p=>p.Children.OfType<Button>()).SingleOrDefault(b=>b.Name=="WeighbridgeTemplateButton");
                var weighbridgeCatalog=weighbridgeTab?.Children.OfType<DataGrid>().SingleOrDefault(g=>g.Name=="WeighbridgeColumnCatalogGrid");
                if(weighbridgeTemplate==null||weighbridgeCatalog==null||!weighbridgeCatalog.ItemsSource.Cast<MazandashtInvoiceStudio.Services.WeighbridgeColumnDefinition>().Any(d=>d.Key=="WEIGH.RECORD_ID"))
                    throw new InvalidOperationException("Weighbridge column catalog or template export is missing.");
                transfer.SelectedIndex=1;Pump();
                var finance=((TabItem)transfer.Items[1]).Content as StackPanel;
                var schema=finance?.Children.OfType<ComboBox>().SingleOrDefault(c=>c.Name=="FinancialImportGroup");
                if(schema==null||schema.Items.Count!=3||!finance.Children.OfType<WrapPanel>().SelectMany(p=>p.Children.OfType<Button>()).Any(b=>b.Name=="StageFinancialImportButton"))throw new InvalidOperationException("Financial schemas or explicit staging are missing.");
                string fixture=Path.Combine(Database.DataDirectory,"ui-import-110.xlsx");
                var account=customers.First();var product=Catalog.Products().First();
                using(var workbook=new ClosedXML.Excel.XLWorkbook())
                {
                    var lines=workbook.Worksheets.Add("بارنامه دلخواه");string[] headers={"InvoiceNumber","IssueDate","CustomerCode","ProductName","GrossWeight","BasketCount","Price","Discount","TaxPercent"};
                    string[] values={"UI-FI-110",DateTime.Today.ToString("yyyy-MM-dd",System.Globalization.CultureInfo.InvariantCulture),account.Code,product.Name,"100.125","1","1000.25","10.50","0"};
                    for(int i=0;i<headers.Length;i++){lines.Cell(1,i+1).Value=headers[i];lines.Cell(2,i+1).Value=values[i];}
                    var payments=workbook.Worksheets.Add("واریزهای دلخواه");string[] payHeaders={"ExternalKey","InvoiceNumber","Method","Amount","ConfirmationState","PaymentDate"};string[] payValues={"ui-payment-110","UI-FI-110","نقدی","25.125","confirmed",values[1]};
                    for(int i=0;i<payHeaders.Length;i++){payments.Cell(1,i+1).Value=payHeaders[i];payments.Cell(2,i+1).Value=payValues[i];}workbook.SaveAs(fixture);
                }
                var reader=(Func<string,System.Threading.Tasks.Task>)finance.Tag;var reading=reader(fixture);
                WaitForImport(()=>reading.IsCompleted);if(reading.IsFaulted)throw reading.Exception;
                var stage=finance.Children.OfType<WrapPanel>().SelectMany(p=>p.Children.OfType<Button>()).Single(b=>b.Name=="StageFinancialImportButton");
                var queued=finance.Children.OfType<ListBox>().Single(b=>b.Name=="FinancialImportQueue");
                stage.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));stage.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));Pump();
                if(queued.Items.Count!=1)throw new InvalidOperationException("Import staging duplicated the same source sheet or failed to stage it.");
                schema.SelectedIndex=2;finance.Children.OfType<ComboBox>().Single(c=>c.Name=="FinancialImportSheet").SelectedIndex=1;
                WaitForImport(()=>finance.IsEnabled);
                var sourceGrid=finance.Children.OfType<DataGrid>().First();var numberColumn=sourceGrid.Columns.Single(c=>Convert.ToString(c.Header)=="InvoiceNumber");
                sourceGrid.ScrollIntoView(sourceGrid.Items[0],numberColumn);Pump();
                var codeCell=numberColumn.GetCellContent(sourceGrid.Items[0]) as TextBlock;
                if(codeCell==null||codeCell.FlowDirection!=FlowDirection.LeftToRight||codeCell.Text!="UI-FI-110")throw new InvalidOperationException("RTL import preview reversed the Latin document identifier.");
                stage.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
                if(queued.Items.Count!=2)throw new InvalidOperationException("Arbitrarily named invoice and payment sheets did not stage together.");
                var preview=finance.Children.OfType<WrapPanel>().SelectMany(p=>p.Children.OfType<Button>()).Single(b=>b.Name=="FinancialImportPreview");
                var commit=finance.Children.OfType<WrapPanel>().SelectMany(p=>p.Children.OfType<Button>()).Single(b=>b.Name=="FinancialImportCommit");
                preview.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));WaitForImport(()=>finance.IsEnabled);
                if(!commit.IsEnabled)throw new InvalidOperationException("Mapped financial UI preview rejected valid staged invoice/payment data: "+string.Join(";",finance.Children.OfType<TextBlock>().Select(t=>t.Text)));
                SaveWorkspaceImage("v110-financial-import.png");commit.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));WaitForImport(()=>finance.IsEnabled);
                var importedRow=Database.LoadInvoices().Rows.Cast<System.Data.DataRow>().Single(r=>Convert.ToString(r["شماره"])=="UI-FI-110");
                var imported=Database.LoadInvoiceByUid(Convert.ToString(importedRow["شناسه یکتا"]));
                if(imported.Paid!=25.125m||imported.DiscountAmount!=10.50m||imported.Lines[0].GrossWeight!=100.125m||queued.Items.Count!=0||commit.IsEnabled)throw new InvalidOperationException("Staged UI commit lost precision or did not reset its committed plan.");
                InlineClose_Click(this,new RoutedEventArgs());Journal_Click(this,new RoutedEventArgs());
                var until=DateTime.UtcNow.AddSeconds(15);while(journalLoading!=null&&!journalLoading.IsCompleted&&DateTime.UtcNow<until){Pump();System.Threading.Thread.Sleep(10);}Pump();
                if(journalLoading==null||!journalLoading.IsCompleted)throw new InvalidOperationException("Journal did not finish loading.");
                if(!InlineTitle.Text.Contains("روزنامه")||Application.Current.Windows.Count!=1)throw new InvalidOperationException("Journal failed to open inline.");
                SaveWorkspaceImage("v110-journal.png");InlineClose_Click(this,new RoutedEventArgs());
                FullScreenButton.Focus();Pump();if(navigationOwner!=FullScreenButton||navigationFlyout.IsOpen!=true)throw new InvalidOperationException("Keyboard focus did not expose the icon label.");
                CloseNavigation();
                Database.SetSetting("AnimationLevel","2");ProductNavButton.Focus();OpenNavigation(ProductNavButton);Pump();
                if(!navigationAction.HasAnimatedProperties)throw new InvalidOperationException("Enabled navigation animation was not started.");
                CloseNavigation();
            }
            finally{CloseNavigation();Database.SetSetting("AnimationLevel",previous);}
        }
    }
}
