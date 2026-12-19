using System;
using System.IO;
using System.Linq;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using MazandashtInvoiceStudio.Core;
using MazandashtInvoiceStudio.Services;
namespace MazandashtInvoiceStudio
{
    public partial class MainWindow
    {
        internal void RunWorkspaceSmoke()
        {
            ShowSettingsHub();Pump();var tabs=InlineContent.Content as TabControl;
            if(tabs==null || tabs.Items.Count!=6 || Application.Current.Windows.Count!=1)throw new InvalidOperationException("Workspace tabs created extra windows or omitted a settings area.");
            if(string.IsNullOrWhiteSpace(ClockDateText.Text) || string.IsNullOrWhiteSpace(ClockTimeText.Text) || ReminderManagerButton==null || CalculatorLauncherButton==null)throw new InvalidOperationException("Jalali clock, reminder, or standalone calculator controls did not initialize.");
            if(!File.Exists(Path.Combine(AppDomain.CurrentDomain.BaseDirectory,"MazandashtCalculator.exe")))throw new InvalidOperationException("Standalone calculator executable was not bundled beside the invoice workspace.");
            var communicationSettings=((TabItem)tabs.Items[5]).Content as DockPanel;
            if(communicationSettings==null || InvoiceCommunicationService.Channels.Count!=9)throw new InvalidOperationException("Channel-specific communication settings are missing.");
            var definitions=((TabItem)tabs.Items[0]).Content as TabControl;
            if(definitions==null || definitions.Items.Count!=6)throw new InvalidOperationException("Six base-data definition groups are not available.");
            ((CustomerManagerWindow)((TabItem)definitions.Items[0]).Content).RunAccountUiSmoke();Pump();SaveWorkspaceImage("v090-accounts.png");
            var basketPanel=(DockPanel)((TabItem)definitions.Items[1]).Content;
            var basketTop=(StackPanel)basketPanel.Children[0];
            var basketActions=basketTop.Children.OfType<WrapPanel>().First();
            var addBasket=basketActions.Children.OfType<Button>().FirstOrDefault(button=>button.Name=="AddDefinitionRowButton");
            var registerBasket=basketActions.Children.OfType<Button>().FirstOrDefault(button=>button.Name=="DefinitionCommitButton");
            var basketGrid=((Grid)basketPanel.Children.OfType<Grid>().First()).Children.OfType<DataGrid>().First();
            if(addBasket==null || registerBasket==null || !basketGrid.Columns.Any(column=>Convert.ToString(column.Header)=="رنگ سبد"))
                throw new InvalidOperationException("Basket editor is missing explicit add/register controls or color selector.");
            int basketRows=basketGrid.Items.Count;
            addBasket.RaiseEvent(new RoutedEventArgs(ButtonBase.ClickEvent));Pump();
            if(basketGrid.Items.Count!=basketRows+1)throw new InvalidOperationException("Add basket row button did not create an editable row.");
            int refreshCargo=Catalog.SaveCargo("Tab refresh citrus",0m,0m);
            int refreshBasket=Catalog.SaveBasket("Tab refresh basket",0.375m);
            definitions.SelectedIndex=3;Pump();
            var productPanel=(DockPanel)((TabItem)definitions.Items[3]).Content;
            var productGrid=((Grid)productPanel.Children.OfType<Grid>().First()).Children.OfType<DataGrid>().First();
            if(!productGrid.Columns.Any(column=>Convert.ToString(column.Header)=="سبد انتخابی" && column is DataGridComboBoxColumn) ||
               !productGrid.Columns.Any(column=>Convert.ToString(column.Header)=="وزن خالی سبد" && column.IsReadOnly))
                throw new InvalidOperationException("Product editor does not select a registered basket or derive its tare as read-only.");
            var cargoColumn=productGrid.Columns.OfType<DataGridComboBoxColumn>().Single(column=>Convert.ToString(column.Header)=="نوع مرکبات");
            var basketColumn=productGrid.Columns.OfType<DataGridComboBoxColumn>().Single(column=>Convert.ToString(column.Header)=="سبد انتخابی");
            if(!cargoColumn.ItemsSource.Cast<Models.CargoType>().Any(item=>item.Id==refreshCargo) || !basketColumn.ItemsSource.Cast<Models.Basket>().Any(item=>item.Id==refreshBasket))
                throw new InvalidOperationException("Switching tabs did not refresh newly registered cargo/basket choices.");
            definitions.SelectedIndex=1;Pump();
            if(basketGrid.Items.Count!=basketRows+1)throw new InvalidOperationException("Switching tabs discarded an unsaved definition row.");
            var defaults=(StackPanel)FinanceEditor(true);var rate=defaults.Children.OfType<TextBox>().First(x=>Equals(x.Tag,"TaxPercent"));var enabled=defaults.Children.OfType<CheckBox>().First(x=>Equals(x.Tag,"TaxEnabled"));decimal originalTax=invoice.Options.TaxPercent;
            rate.Text="13";enabled.IsChecked=true;defaults.Children.OfType<Button>().Last().RaiseEvent(new RoutedEventArgs(ButtonBase.ClickEvent));
            if(NewPolicy().TaxPercent!=13 || invoice.Options.TaxPercent!=originalTax)throw new InvalidOperationException("Default policy changed current invoice.");
            var editor=(StackPanel)FinanceEditor(false);editor.Children.OfType<TextBox>().First(x=>Equals(x.Tag,"TaxPercent")).Text="7";editor.Children.OfType<ComboBox>().First(x=>Equals(x.Tag,"DiscountMode")).SelectedIndex=1;editor.Children.OfType<TextBox>().First(x=>Equals(x.Tag,"DiscountValue")).Text="5";editor.Children.OfType<Button>().Last().RaiseEvent(new RoutedEventArgs(ButtonBase.ClickEvent));
            if(invoice.Options.TaxPercent!=7 || invoice.Financial.Discount!=invoice.Subtotal*.05m || NewPolicy().TaxPercent!=13)throw new InvalidOperationException("Per-invoice discount/tax leaked to defaults.");
            ShowSettingsHub(4);Pump();if(Application.Current.Windows.Count!=1)throw new InvalidOperationException("Transfer opened a second window.");InlineClose_Click(this,new RoutedEventArgs());
            FullScreen_Click(this,new RoutedEventArgs());Pump();if(WindowStyle!=WindowStyle.None || WindowState!=WindowState.Maximized)throw new InvalidOperationException("Always-full-screen mode did not engage.");WindowState=WindowState.Minimized;Pump();WindowState=WindowState.Normal;Pump();if(WindowState!=WindowState.Maximized)throw new InvalidOperationException("Restoring a minimized main window did not return it to full screen.");
            About_Click(this,new RoutedEventArgs());Pump();if(!InlineTitle.Text.Contains("MindMazan"))throw new InvalidOperationException("About page missing.");SaveWorkspaceImage("v06-about.png");InlineClose_Click(this,new RoutedEventArgs());
            var receiptSmokePayment=new Models.Payment {Method="نقدی",Amount=1m,PaymentDate=DateTime.Today,IsConfirmed=true,Notes="آزمون رسید مستقل"};invoice.Payments.Add(receiptSmokePayment);PaymentsGrid.Items.Refresh();
            IssueOnly_Click(this,new RoutedEventArgs());Pump();if(invoice.Status!="صادرشده" || !LinesGrid.IsReadOnly || !PrintButton.IsEnabled || !PrintManagementButton.IsEnabled || !PreviewManagementButton.IsEnabled)throw new InvalidOperationException("Issuance did not persist, lock editing, or enable the customer and management print modes.");
            if(ProductCombo.IsEnabled)throw new InvalidOperationException("Issued invoice still allows product selection.");
            int rows=invoice.Lines.Count;AddLine_Click(this,new RoutedEventArgs());if(invoice.Lines.Count!=rows)throw new InvalidOperationException("Issued document accepted editing.");
            var messagePanel=(DockPanel)BuildInvoiceCommunicationPanel(invoice);var messageScroll=messagePanel.Children.OfType<ScrollViewer>().Single();var messageFields=(StackPanel)messageScroll.Content;var messageText=messageFields.Children.OfType<TextBox>().Last();
            if(!messageText.Text.Contains(PersianText.Digits(invoice.InvoiceNumber)))throw new InvalidOperationException("Invoice communication composer does not include the Persian-formatted invoice number.");
            Preview_Click(this,new RoutedEventArgs());Pump();var invoicePreview=InlineContent.Content as DockPanel;var invoiceToolbar=invoicePreview?.Children.OfType<WrapPanel>().SingleOrDefault();var previewButtons=invoiceToolbar?.Children.OfType<Button>().Select(button=>Convert.ToString(button.Content)).ToArray();
            if(InlinePanel.Visibility!=Visibility.Visible || Application.Current.Windows.Count!=1 || previewButtons==null || !previewButtons.Contains("چاپ…") || !previewButtons.Contains("ذخیرهٔ تصویر PNG") || !previewButtons.Contains("ذخیرهٔ PDF") || !previewButtons.Contains("تناسب با پهنای صفحه") || !invoiceToolbar.Children.OfType<TextBlock>().Any(label=>Convert.ToString(label.Text).Contains("کاغذ:")))throw new InvalidOperationException("Read-only invoice preview, print action, paper-size label, fit-to-width zoom or PNG/PDF export controls failed.");InlineClose_Click(this,new RoutedEventArgs());
            PreviewManagement_Click(this,new RoutedEventArgs());Pump();var managementPreview=InlineContent.Content as DockPanel;var managementViewer=managementPreview?.Children.OfType<FlowDocumentPageViewer>().SingleOrDefault();var managementDocument=managementViewer?.Document as System.Windows.Documents.FlowDocument;var managementToolbar=managementPreview?.Children.OfType<WrapPanel>().SingleOrDefault();
            if(managementDocument==null || managementToolbar==null || !new System.Windows.Documents.TextRange(managementDocument.ContentStart,managementDocument.ContentEnd).Text.Contains("نسخهٔ داخلی مدیریت") || !managementToolbar.Children.OfType<Button>().Any(button=>Convert.ToString(button.Content)=="تناسب با پهنای صفحه") || !managementToolbar.Children.OfType<Button>().Any(button=>Convert.ToString(button.Content)=="چاپ…") || !managementToolbar.Children.OfType<TextBlock>().Any(label=>Convert.ToString(label.Text).Contains("کاغذ:")))throw new InvalidOperationException("Internal management preview, print button, paper-size label, or fit-to-width zoom controls did not open.");InlineClose_Click(this,new RoutedEventArgs());
            Settlement_Click(this,new RoutedEventArgs());Pump();var settlementPanel=InlineContent.Content as StackPanel;var settlementGrids=settlementPanel?.Children.OfType<DataGrid>().ToArray();
            if(settlementGrids==null || settlementGrids.Length<2 || !settlementGrids[0].Columns.Any(column=>Convert.ToString(column.Header)=="رسید") || !settlementGrids[0].Columns.Any(column=>Convert.ToString(column.Header)=="چاپ") || !settlementGrids[1].Columns.Any(column=>Convert.ToString(column.Header)=="برگه") || !settlementGrids[1].Columns.Any(column=>Convert.ToString(column.Header)=="چاپ"))
                throw new InvalidOperationException("Per-row payment and bank-allocation preview/print controls are missing from settlement.");
            InlineClose_Click(this,new RoutedEventArgs());PreviewPaymentReceipt(invoice,receiptSmokePayment);Pump();var receiptPreview=InlineContent.Content as DockPanel;var receiptViewer=receiptPreview?.Children.OfType<FlowDocumentPageViewer>().SingleOrDefault();var receiptDocument=receiptViewer?.Document as System.Windows.Documents.FlowDocument;var receiptToolbar=receiptPreview?.Children.OfType<WrapPanel>().SingleOrDefault();
            if(receiptDocument==null || receiptToolbar==null || !new System.Windows.Documents.TextRange(receiptDocument.ContentStart,receiptDocument.ContentEnd).Text.Contains("آزمون رسید مستقل") || !receiptToolbar.Children.OfType<Button>().Any(button=>Convert.ToString(button.Content)=="چاپ…"))throw new InvalidOperationException("Stored per-row payment receipt preview or its print toolbar failed.");InlineClose_Click(this,new RoutedEventArgs());
            if(!AmountWordsSummary.Text.Contains(invoice.Options.Currency))throw new InvalidOperationException("Money in words not displayed.");
            SaveWorkspaceImage("v06-workspace.png");ShowSettingsHub(0);Pump();SaveWorkspaceImage("v06-base-data.png");InlineClose_Click(this,new RoutedEventArgs());
        }
        private void SaveWorkspaceImage(string name)
        {var bitmap=new RenderTargetBitmap((int)ActualWidth,(int)ActualHeight,96,96,PixelFormats.Pbgra32);bitmap.Render(this);using(var output=File.Create(Path.Combine(Database.DataDirectory,name))){var png=new PngBitmapEncoder();png.Frames.Add(BitmapFrame.Create(bitmap));png.Save(output);}}
    }
}
