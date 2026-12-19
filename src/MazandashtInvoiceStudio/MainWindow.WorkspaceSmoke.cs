using System;
using System.Data;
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
            SettingsNavButton.RaiseEvent(new RoutedEventArgs(ButtonBase.ClickEvent));Pump();var tabs=InlineContent.Content as TabControl;
            if(tabs==null || tabs.Items.Count!=8 || tabs.SelectedIndex!=0 || Application.Current.Windows.Count!=1)throw new InvalidOperationException("Base-data navigation did not open the central hub with employee and contact books in its definition section.");
            var navigationButtons=(NavigationScroll.Content as StackPanel)?.Children.OfType<Button>().ToArray();
            string settingsName=System.Windows.Automation.AutomationProperties.GetName(SettingsNavButton);
            if(navigationButtons==null || navigationButtons.Length!=10 || !navigationButtons.Any(button=>ReferenceEquals(button,SettingsNavButton)) ||
                navigationButtons.Any(button=>new[]{"ProductNavButton","BasketNavButton","CargoNavButton","TransferNavButton"}.Contains(button.Name)) ||
                string.IsNullOrWhiteSpace(settingsName) || !settingsName.Contains("اطلاعات پایه"))
                throw new InvalidOperationException("Catalog shortcuts were not consolidated into the accessible base-data navigation item.");
            if(string.IsNullOrWhiteSpace(ClockDateText.Text) || string.IsNullOrWhiteSpace(ClockTimeText.Text) || ReminderManagerButton==null || CalculatorLauncherButton==null)throw new InvalidOperationException("Jalali clock, reminder, or standalone calculator controls did not initialize.");
            if(!File.Exists(Path.Combine(AppDomain.CurrentDomain.BaseDirectory,"MazandashtCalculator.exe")))throw new InvalidOperationException("Standalone calculator executable was not bundled beside the invoice workspace.");
            var printSettings=((TabItem)tabs.Items[2]).Content as SettingsWindow;
            var employeeBook=((TabItem)tabs.Items[6]).Content as EmployeeDirectoryView;
            var contactBook=((TabItem)tabs.Items[7]).Content as ContactBookView;
            if(printSettings==null || employeeBook==null || contactBook==null)throw new InvalidOperationException("Print settings, employee registry, and account-backed contact books are missing from the central information hub.");
            printSettings.RunPrintSettingsUiSmoke();
            employeeBook.RunEmployeeUiSmoke();contactBook.RunContactBookUiSmoke();
            DependencyObject weighbridgeParent=QuickInvoiceWeighbridgeRowButton;
            while(weighbridgeParent!=null && !ReferenceEquals(weighbridgeParent,ControlFields))weighbridgeParent=System.Windows.LogicalTreeHelper.GetParent(weighbridgeParent);
            if(ReferenceEquals(weighbridgeParent,ControlFields) || !ReferenceEquals(InvoiceWeighbridgePanel.Parent,LinesGrid.Parent))
                throw new InvalidOperationException("Quick weighbridge registration must remain beside the invoice line grid, not in the right tools column.");
            var communicationSettings=((TabItem)tabs.Items[5]).Content as DockPanel;
            if(communicationSettings==null || InvoiceCommunicationService.Channels.Count!=9)throw new InvalidOperationException("Channel-specific communication settings are missing.");
            var definitions=((TabItem)tabs.Items[0]).Content as TabControl;
            string[] baseDataSections={"حساب اشخاص","سبدها","انواع مرکبات / نوع بار","محصولات (ترکیب مرکبات و سبد)","بانک‌ها","روش‌های پرداخت"};
            if(definitions==null || definitions.Items.Count!=baseDataSections.Length ||
                baseDataSections.Any(section=>!definitions.Items.OfType<TabItem>().Any(tab=>string.Equals(Convert.ToString(tab.Header),section,StringComparison.Ordinal))))
                throw new InvalidOperationException("Base-data hub omitted accounts, baskets, cargo/product details, banks, or payment methods.");
            ((CustomerManagerWindow)((TabItem)definitions.Items[0]).Content).RunAccountUiSmoke();Pump();SaveWorkspaceImage("v090-accounts.png");
            var basketPanel=(DockPanel)((TabItem)definitions.Items[1]).Content;
            var basketTop=(StackPanel)basketPanel.Children[0];
            var basketActions=basketTop.Children.OfType<WrapPanel>().First();
            var addBasket=basketActions.Children.OfType<Button>().FirstOrDefault(button=>button.Name=="AddDefinitionRowButton");
            var registerBasket=basketActions.Children.OfType<Button>().FirstOrDefault(button=>button.Name=="DefinitionCommitButton");
            var basketGrid=((Grid)basketPanel.Children.OfType<Grid>().First()).Children.OfType<DataGrid>().First();
            string[] basketFields={"نام سبد","وزن خالی (کیلوگرم)","رنگ سبد","وضعیت"};
            if(addBasket==null || registerBasket==null || basketFields.Any(field=>!basketGrid.Columns.Any(column=>Convert.ToString(column.Header)==field)))
                throw new InvalidOperationException("Base-data basket editor omitted name, tare, color, or active status.");
            int basketRows=basketGrid.Items.Count;
            var sortedBasketView=basketGrid.ItemsSource as DataView;
            if(sortedBasketView==null)throw new InvalidOperationException("The base-data basket table is not bound to its editable data view.");
            sortedBasketView.Sort="Name ASC";
            addBasket.RaiseEvent(new RoutedEventArgs(ButtonBase.ClickEvent));Pump();
            if(basketGrid.Items.Count!=basketRows+1 || sortedBasketView.Sort.Length!=0 ||
               !ReferenceEquals(basketGrid.Items[0],basketGrid.SelectedItem))
                throw new InvalidOperationException("Add basket row button did not clear sorting, insert, and select the new editable row at the top of the table.");
            int refreshCargo=Catalog.SaveCargo("Tab refresh citrus",5.5m,1250m);
            int refreshBasket=Catalog.SaveBasket("Tab refresh basket",0.375m);
            Catalog.SaveProductCombination(refreshCargo,refreshBasket,"Tab refresh product");
            definitions.SelectedIndex=2;Pump();
            var cargoPanel=(DockPanel)((TabItem)definitions.Items[2]).Content;
            var cargoGrid=((Grid)cargoPanel.Children.OfType<Grid>().First()).Children.OfType<DataGrid>().First();
            string[] cargoFields={"نام مرکبات","افت درصد","فی پیش‌فرض","وضعیت"};
            if(cargoFields.Any(field=>!cargoGrid.Columns.Any(column=>Convert.ToString(column.Header)==field)))
                throw new InvalidOperationException("Base-data cargo definitions omitted default loss, price, or active status.");
            definitions.SelectedIndex=3;Pump();
            var productPanel=(DockPanel)((TabItem)definitions.Items[3]).Content;
            var productGrid=((Grid)productPanel.Children.OfType<Grid>().First()).Children.OfType<DataGrid>().First();
            string[] productFields={"نوع مرکبات","سبد انتخابی","وزن خالی سبد","نام محصول","وضعیت"};
            if(productFields.Any(field=>!productGrid.Columns.Any(column=>Convert.ToString(column.Header)==field)) ||
               !productGrid.Columns.Any(column=>Convert.ToString(column.Header)=="نوع مرکبات" && column is DataGridComboBoxColumn) ||
               !productGrid.Columns.Any(column=>Convert.ToString(column.Header)=="سبد انتخابی" && column is DataGridComboBoxColumn) ||
               !productGrid.Columns.Any(column=>Convert.ToString(column.Header)=="وزن خالی سبد" && column.IsReadOnly))
                throw new InvalidOperationException("Product editor omitted its cargo, basket, derived tare, display name, or active status fields.");
            var productTop=(StackPanel)productPanel.Children[0];
            var analysisBorder=productTop.Children.OfType<Border>().FirstOrDefault(border=>(border.Child as StackPanel)?.Children.OfType<TextBlock>().Any(text=>text.Name=="ProductAnalysisText")==true);
            var analysisText=(analysisBorder?.Child as StackPanel)?.Children.OfType<TextBlock>().FirstOrDefault(text=>text.Name=="ProductAnalysisText");
            var analysisInput=(analysisBorder?.Child as StackPanel)?.Children.OfType<WrapPanel>().FirstOrDefault()?.Children.OfType<TextBox>().ToArray();
            var analysisRow=productGrid.Items.Cast<DataRowView>().FirstOrDefault(row=>Convert.ToString(row["CargoName"])=="Tab refresh citrus");
            if(analysisText==null || analysisInput==null || analysisInput.Length!=2 || analysisRow==null)
                throw new InvalidOperationException("Product editor omitted the sample-weight analysis controls or registered smoke product.");
            productGrid.SelectedItem=analysisRow;Pump();
            if(!analysisText.Text.Contains("وزن خالی هر سبد") || !analysisText.Text.Contains("افت وزنی نمونه") || !analysisText.Text.Contains("خالص پس از افت"))
                throw new InvalidOperationException("Selected product analysis did not show basket tare, percent-derived loss weight, and net result.");
            var cargoColumn=productGrid.Columns.OfType<DataGridComboBoxColumn>().Single(column=>Convert.ToString(column.Header)=="نوع مرکبات");
            var basketColumn=productGrid.Columns.OfType<DataGridComboBoxColumn>().Single(column=>Convert.ToString(column.Header)=="سبد انتخابی");
            if(!cargoColumn.ItemsSource.Cast<Models.CargoType>().Any(item=>item.Id==refreshCargo) || !basketColumn.ItemsSource.Cast<Models.Basket>().Any(item=>item.Id==refreshBasket))
                throw new InvalidOperationException("Switching tabs did not refresh newly registered cargo/basket choices.");
            definitions.SelectedIndex=1;Pump();
            if(basketGrid.Items.Count!=basketRows+1)throw new InvalidOperationException("Switching tabs discarded an unsaved definition row.");
            string policyKey="DefaultInvoicePolicy."+invoice.Options.Kind;string originalPolicy=Database.GetSetting(policyKey,"");bool hadOriginalPolicy;
            using(var connection=Database.Open())using(var command=connection.CreateCommand()){command.CommandText="SELECT COUNT(*) FROM Settings WHERE Key=@key";command.Parameters.AddWithValue("@key",policyKey);hadOriginalPolicy=Convert.ToInt32(command.ExecuteScalar())>0;}
            var defaults=(StackPanel)FinanceEditor(true);var rate=defaults.Children.OfType<TextBox>().First(x=>Equals(x.Tag,"TaxPercent"));var enabled=defaults.Children.OfType<CheckBox>().First(x=>Equals(x.Tag,"TaxEnabled"));decimal originalTax=invoice.Options.TaxPercent;decimal originalWeightStep=invoice.RoundingUnit;string originalWeightDirection=invoice.RoundingDirection;decimal originalMoneyStep=invoice.Options.MoneyRoundStep;string originalMoneyDirection=invoice.Options.MoneyRoundDirection;
            rate.Text="13";enabled.IsChecked=true;defaults.Children.OfType<ComboBox>().First(x=>Equals(x.Tag,"WeightRoundStep")).SelectedIndex=1;defaults.Children.OfType<ComboBox>().First(x=>Equals(x.Tag,"WeightRoundDirection")).SelectedIndex=1;defaults.Children.OfType<TextBox>().First(x=>Equals(x.Tag,"MoneyRoundStep")).Text="25";defaults.Children.OfType<ComboBox>().First(x=>Equals(x.Tag,"MoneyRoundDirection")).SelectedIndex=1;defaults.Children.OfType<Button>().Last().RaiseEvent(new RoutedEventArgs(ButtonBase.ClickEvent));
            var savedDefault=NewPolicy();
            if(savedDefault.TaxPercent!=13 || savedDefault.WeightStep!=1 || savedDefault.WeightDirection!="up" || savedDefault.MoneyRoundStep!=25 || savedDefault.MoneyRoundDirection!="up" || invoice.Options.TaxPercent!=originalTax || invoice.RoundingUnit!=originalWeightStep || invoice.RoundingDirection!=originalWeightDirection || invoice.Options.MoneyRoundStep!=originalMoneyStep || invoice.Options.MoneyRoundDirection!=originalMoneyDirection)throw new InvalidOperationException("Default rounding policy changed the current invoice or was not saved for new invoices.");
            var editor=(StackPanel)FinanceEditor(false);editor.Children.OfType<TextBox>().First(x=>Equals(x.Tag,"TaxPercent")).Text="7";editor.Children.OfType<ComboBox>().First(x=>Equals(x.Tag,"DiscountMode")).SelectedIndex=1;editor.Children.OfType<TextBox>().First(x=>Equals(x.Tag,"DiscountValue")).Text="5";editor.Children.OfType<ComboBox>().First(x=>Equals(x.Tag,"WeightRoundStep")).SelectedIndex=2;editor.Children.OfType<ComboBox>().First(x=>Equals(x.Tag,"WeightRoundDirection")).SelectedIndex=2;editor.Children.OfType<TextBox>().First(x=>Equals(x.Tag,"MoneyRoundStep")).Text="50";editor.Children.OfType<ComboBox>().First(x=>Equals(x.Tag,"MoneyRoundDirection")).SelectedIndex=2;editor.Children.OfType<Button>().Last().RaiseEvent(new RoutedEventArgs(ButtonBase.ClickEvent));
            var currentFinance=invoice.Financial;decimal expectedPayable=decimal.Floor(currentFinance.BeforeRounding/50m)*50m;
            if(invoice.Options.TaxPercent!=7 || invoice.Financial.Discount!=invoice.Subtotal*.05m || invoice.Options.WeightStep!=2 || invoice.Options.WeightDirection!="down" || invoice.RoundingUnit!=2 || invoice.RoundingDirection!="down" || invoice.Options.MoneyRoundStep!=50 || invoice.Options.MoneyRoundDirection!="down" || currentFinance.Payable!=expectedPayable || NewPolicy().TaxPercent!=13 || NewPolicy().MoneyRoundStep!=25)throw new InvalidOperationException("Per-invoice rounding/discount/tax settings changed their scope or produced an incorrect payable total.");
            if(hadOriginalPolicy)Database.SetSetting(policyKey,originalPolicy);else using(var connection=Database.Open())using(var command=connection.CreateCommand()){command.CommandText="DELETE FROM Settings WHERE Key=@key";command.Parameters.AddWithValue("@key",policyKey);command.ExecuteNonQuery();}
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
