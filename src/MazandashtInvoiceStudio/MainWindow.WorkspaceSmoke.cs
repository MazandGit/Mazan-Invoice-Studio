using System;
using System.Data;
using System.IO;
using System.Linq;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Documents;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using MazandashtInvoiceStudio.Core;
using MazandashtInvoiceStudio.Services;
using MazandashtInvoiceStudio.Views;
namespace MazandashtInvoiceStudio
{
    public partial class MainWindow
    {
        private static bool ContainsMenuHeader(ItemsControl items, string header)
        {
            foreach (object child in items.Items)
            {
                if (child is MenuItem menuItem)
                {
                    if (string.Equals(Convert.ToString(menuItem.Header), header, StringComparison.Ordinal) || ContainsMenuHeader(menuItem, header))
                        return true;
                }
            }
            return false;
        }

        private static T FindLogicalChildByName<T>(DependencyObject parent, string name) where T : FrameworkElement
        {
            if (parent == null) return null;
            if (parent is T candidate && string.Equals(candidate.Name, name, StringComparison.Ordinal)) return candidate;
            foreach (object child in LogicalTreeHelper.GetChildren(parent))
            {
                if (child is DependencyObject dependency)
                {
                    T match = FindLogicalChildByName<T>(dependency, name);
                    if (match != null) return match;
                }
            }
            return null;
        }

        internal void RunWorkspaceSmoke()
        {
            App.SetSmokeProgress("UI smoke: workspace: opening settings hub");
            SettingsNavButton.RaiseEvent(new RoutedEventArgs(ButtonBase.ClickEvent));Pump();var tabs=InlineContent.Content as TabControl;
            int totalWindows=Application.Current?.Windows.Count??0;
            int visibleWindows=Application.Current?.Windows.Cast<Window>().Count(window=>window.IsVisible)??0;
            bool canManageUsers=UserSecurityService.HasPermission(AppPermission.ManageUsers);
            if(tabs==null || tabs.Items.Count!=8 || tabs.SelectedIndex!=0 || visibleWindows!=1)
                throw new InvalidOperationException("The settings book did not open its product, data, security and software-preference sections (tabs="+
                    (tabs?.Items.Count??-1)+", selected="+(tabs?.SelectedIndex??-1)+", manage-users="+canManageUsers+
                    ", visible-windows="+visibleWindows+", total-windows="+totalWindows+").");
            string[] topMenus={"پرونده","ثبت و عملیات","دفاتر","اطلاعات پایه","تنظیمات","نمایش","راهنما"};
            if(MainMenuBar.Items.Count!=topMenus.Length || topMenus.Any(title=>!ContainsMenuHeader(MainMenuBar,title)) ||
                !ContainsMenuHeader(MainMenuBar,"گزارش و تحلیل فاکتورها") || !ContainsMenuHeader(MainMenuBar,"تخصیص تراکنش از دفتر بانک") ||
                !ContainsMenuHeader(MainMenuBar,"روش‌های پرداخت") || !ContainsMenuHeader(MainMenuBar,"تحلیل گردش بانک"))
                throw new InvalidOperationException("The standard top menu omitted a workspace, report, settings detail or transaction-level route.");
            var popupItemText = NewSaleInvoiceMenuItem.Foreground as SolidColorBrush;
            var topMenuText = FileMenu.Foreground as SolidColorBrush;
            var topMenuSurface = (MainMenuBar.Parent as Border)?.Background as SolidColorBrush;
            var contextMenu = LinesGrid.ContextMenu;
            var contextItemText = contextMenu?.Items.OfType<MenuItem>().FirstOrDefault()?.Foreground as SolidColorBrush;
            var contextMenuText = contextMenu?.Foreground as SolidColorBrush;
            var contextMenuSurface = contextMenu?.Background as SolidColorBrush;
            var sharedMenuStyle = Application.Current.Resources[typeof(MenuItem)] as Style;
            bool highlightedMenuContrast = sharedMenuStyle?.Triggers.OfType<Trigger>().Any(trigger =>
                trigger.Property == MenuItem.IsHighlightedProperty &&
                trigger.Setters.OfType<Setter>().Any(setter => setter.Property == Control.ForegroundProperty &&
                    setter.Value is SolidColorBrush textBrush && textBrush.Color == Color.FromRgb(20, 61, 46)) &&
                trigger.Setters.OfType<Setter>().Any(setter => setter.Property == Control.BackgroundProperty &&
                    setter.Value is SolidColorBrush surfaceBrush && surfaceBrush.Color == Color.FromRgb(229, 241, 233))) == true;
            if (popupItemText == null || popupItemText.Color != Color.FromRgb(24, 59, 48) ||
                contextItemText == null || contextItemText.Color != Color.FromRgb(24, 59, 48) ||
                contextMenuText == null || contextMenuText.Color != Color.FromRgb(24, 59, 48) ||
                contextMenuSurface == null || contextMenuSurface.Color != Colors.White || !highlightedMenuContrast ||
                topMenuText == null || topMenuText.Color != Color.FromRgb(241, 251, 245) ||
                topMenuSurface == null || topMenuSurface.Color != Color.FromRgb(21, 63, 53))
                throw new InvalidOperationException("Popup and context-menu text must remain dark on light surfaces, while the main menu keeps light text on its dark surface.");
            if(!ClockWidget.IsVisible || string.IsNullOrWhiteSpace(ClockDateText.Text) || string.IsNullOrWhiteSpace(ClockTimeText.Text) ||
                InvoiceControls.Visibility!=Visibility.Collapsed || InvoiceToolsToggleButton.Visibility!=Visibility.Collapsed || CurrentInvoiceMenuItem.Visibility!=Visibility.Collapsed || InvoiceOperationsMenu.Visibility!=Visibility.Collapsed || InvoiceToolsMenuItem.Visibility!=Visibility.Collapsed)
                throw new InvalidOperationException("The independent clock disappeared or the contextual invoice tools remained open in another workspace.");
            string[] tabIdentities=tabs.Items.OfType<TabItem>().Select(tab=>Convert.ToString(tab.Tag)).ToArray();
            Style tabStyle=Application.Current.Resources[typeof(TabItem)] as Style;
            if(tabIdentities.Any(string.IsNullOrWhiteSpace)||!tabIdentities.Contains("settings")||!tabIdentities.Contains("imports")||!tabIdentities.Contains("people")||
                tabStyle==null||!tabStyle.Triggers.OfType<Trigger>().Any(trigger=>trigger.Property==FrameworkElement.TagProperty)||!tabStyle.Triggers.OfType<MultiDataTrigger>().Any())
                throw new InvalidOperationException("Tabs must carry semantic identities and use the shared category-colored tab style.");
            var navigationButtons=(NavigationScroll.Content as StackPanel)?.Children.OfType<Button>().ToArray();
            string settingsName=System.Windows.Automation.AutomationProperties.GetName(SettingsNavButton);
            if(navigationButtons==null || navigationButtons.Length!=8 || !navigationButtons.Any(button=>ReferenceEquals(button,SettingsNavButton)) ||
                navigationButtons.Any(button=>new[]{"ProductNavButton","BasketNavButton","CargoNavButton","TransferNavButton","NewInvoiceNavButton","ArchiveNavButton","JournalNavButton","BankLedgerNavButton","MiscPurchaseLedgerNavButton","UserManagementNavButton","AboutNavButton"}.Contains(button.Name)) ||
                !navigationButtons.Any(button=>button.Name=="RegistrationNavButton"&&System.Windows.Automation.AutomationProperties.GetName(button).Contains("ثبت")) ||
                !navigationButtons.Any(button=>button.Name=="InvoiceBookNavButton"&&System.Windows.Automation.AutomationProperties.GetName(button).Contains("دفتر فاکتور")) ||
                !navigationButtons.Any(button=>button.Name=="FinanceBankBookNavButton"&&System.Windows.Automation.AutomationProperties.GetName(button).Contains("دفتر مالی")) ||
                !navigationButtons.Any(button=>button.Name=="PurchaseBookNavButton"&&System.Windows.Automation.AutomationProperties.GetName(button).Contains("دفتر خرید")) ||
                !navigationButtons.Any(button=>button.Name=="EmployeeBookNavButton"&&System.Windows.Automation.AutomationProperties.GetName(button).Contains("دفتر کارکنان")) ||
                string.IsNullOrWhiteSpace(settingsName) || !settingsName.Contains("اطلاعات پایه"))
                throw new InvalidOperationException("The navigation rail does not consolidate registration or expose the requested books with accessible labels.");
            App.SetSmokeProgress("UI smoke: workspace: navigation books");
            RunNavigationBooksSmoke();
            App.SetSmokeProgress("UI smoke: workspace: settings views");
            SettingsNavButton.RaiseEvent(new RoutedEventArgs(ButtonBase.ClickEvent));Pump();tabs=InlineContent.Content as TabControl;
            if(string.IsNullOrWhiteSpace(ClockDateText.Text) || string.IsNullOrWhiteSpace(ClockTimeText.Text) || ReminderManagerButton==null || CalculatorLauncherButton==null)throw new InvalidOperationException("Jalali clock, reminder, or standalone calculator controls did not initialize.");
            if(!File.Exists(Path.Combine(AppDomain.CurrentDomain.BaseDirectory,"MazandashtCalculator.exe")))throw new InvalidOperationException("Standalone calculator executable was not bundled beside the invoice workspace.");
            var printSettings=((TabItem)tabs.Items[2]).Content as SettingsWindow;
            var contactBook=((TabItem)tabs.Items[6]).Content as ContactBookView;
            var userBook=((TabItem)tabs.Items[7]).Content as UserManagementWindow;
            if(printSettings==null || contactBook==null || userBook==null)throw new InvalidOperationException("Print settings, account-backed contact book, or managed-user settings are missing from the settings book.");
            App.SetSmokeProgress("UI smoke: workspace: print settings");
            printSettings.RunPrintSettingsUiSmoke();
            App.SetSmokeProgress("UI smoke: workspace: employee directory");
            var employeeBook=new EmployeeDirectoryView();employeeBook.RunEmployeeUiSmoke();
            App.SetSmokeProgress("UI smoke: workspace: contact book");
            contactBook.RunContactBookUiSmoke();
            DependencyObject weighbridgeParent=QuickInvoiceWeighbridgeRowButton;
            while(weighbridgeParent!=null && !ReferenceEquals(weighbridgeParent,ControlFields))weighbridgeParent=System.Windows.LogicalTreeHelper.GetParent(weighbridgeParent);
            if(ReferenceEquals(weighbridgeParent,ControlFields) || !ReferenceEquals(InvoiceWeighbridgePanel.Parent,LinesGrid.Parent))
                throw new InvalidOperationException("Quick weighbridge registration must remain beside the invoice line grid, not in the right tools column.");
            var communicationSettings=((TabItem)tabs.Items[5]).Content as DockPanel;
            if(communicationSettings==null || InvoiceCommunicationService.Channels.Count!=9)throw new InvalidOperationException("Channel-specific communication settings are missing.");
            var communicationChannel=FindLogicalChildByName<ComboBox>(communicationSettings,"CommunicationChannelSelector");
            var communicationMode=FindLogicalChildByName<ComboBox>(communicationSettings,"CommunicationModeSelector");
            var communicationMethod=FindLogicalChildByName<ComboBox>(communicationSettings,"CommunicationHttpMethodSelector");
            var communicationEndpoint=FindLogicalChildByName<TextBox>(communicationSettings,"CommunicationEndpointField");
            var communicationRequest=FindLogicalChildByName<TextBox>(communicationSettings,"CommunicationRequestTemplateField");
            var communicationApiSecret=FindLogicalChildByName<PasswordBox>(communicationSettings,"CommunicationApiSecretField");
            if(communicationSettings.FlowDirection!=FlowDirection.RightToLeft || communicationChannel?.FlowDirection!=FlowDirection.RightToLeft ||
                communicationMode?.FlowDirection!=FlowDirection.RightToLeft || communicationMethod?.FlowDirection!=FlowDirection.LeftToRight ||
                communicationEndpoint?.FlowDirection!=FlowDirection.LeftToRight || communicationRequest?.FlowDirection!=FlowDirection.LeftToRight ||
                communicationApiSecret?.FlowDirection!=FlowDirection.LeftToRight)
                throw new InvalidOperationException("Communication settings did not keep Persian controls RTL while preserving endpoint, method, request-template, and secret fields as LTR.");
            var definitions=((TabItem)tabs.Items[0]).Content as TabControl;
            string[] baseDataSections={"حساب اشخاص","سبدها","انواع مرکبات / نوع بار","محصولات (ترکیب مرکبات و سبد)","بانک‌ها","روش‌های پرداخت"};
            if(definitions==null || definitions.Items.Count!=baseDataSections.Length ||
                baseDataSections.Any(section=>!definitions.Items.OfType<TabItem>().Any(tab=>string.Equals(Convert.ToString(tab.Header),section,StringComparison.Ordinal))))
                throw new InvalidOperationException("Base-data hub omitted accounts, baskets, cargo/product details, banks, or payment methods.");
            App.SetSmokeProgress("UI smoke: workspace: account editor");
            ((CustomerManagerWindow)((TabItem)definitions.Items[0]).Content).RunAccountUiSmoke();Pump();SaveWorkspaceImage("v090-accounts.png");
            App.SetSmokeProgress("UI smoke: workspace: basket editor");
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
            App.SetSmokeProgress("UI smoke: workspace: cargo/product editor");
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
            App.SetSmokeProgress("UI smoke: workspace: numeric spinner presentation");
            TaxRateBox.ApplyTemplate();
            var taxSpinnerUp=TaxRateBox.Template.FindName("PART_NumericSpinnerUp",TaxRateBox) as RepeatButton;
            var taxSpinnerDown=TaxRateBox.Template.FindName("PART_NumericSpinnerDown",TaxRateBox) as RepeatButton;
            if(!NumericSpinner.GetIsEnabled(TaxRateBox)||taxSpinnerUp==null||taxSpinnerDown==null||
                taxSpinnerUp.Visibility!=Visibility.Visible||taxSpinnerDown.Visibility!=Visibility.Visible||
                !taxSpinnerUp.IsEnabled||!taxSpinnerDown.IsEnabled)
                throw new InvalidOperationException("Numeric invoice inputs must display both enabled up/down stepper arrows.");
            App.SetSmokeProgress("UI smoke: workspace: default financial policy");
            string policyKey="DefaultInvoicePolicy."+invoice.Options.Kind;string originalPolicy=Database.GetSetting(policyKey,"");bool hadOriginalPolicy;
            using(var connection=Database.Open())using(var command=connection.CreateCommand()){command.CommandText="SELECT COUNT(*) FROM Settings WHERE Key=@key";command.Parameters.AddWithValue("@key",policyKey);hadOriginalPolicy=Convert.ToInt32(command.ExecuteScalar())>0;}
            var defaults=(StackPanel)FinanceEditor(true);var rate=defaults.Children.OfType<TextBox>().First(x=>Equals(x.Tag,"TaxPercent"));var enabled=defaults.Children.OfType<CheckBox>().First(x=>Equals(x.Tag,"TaxEnabled"));decimal originalTax=invoice.Options.TaxPercent;decimal originalWeightStep=invoice.RoundingUnit;string originalWeightDirection=invoice.RoundingDirection;decimal originalMoneyStep=invoice.Options.MoneyRoundStep;string originalMoneyDirection=invoice.Options.MoneyRoundDirection;
            rate.Text="13";enabled.IsChecked=true;defaults.Children.OfType<ComboBox>().First(x=>Equals(x.Tag,"WeightRoundStep")).SelectedIndex=1;defaults.Children.OfType<ComboBox>().First(x=>Equals(x.Tag,"WeightRoundDirection")).SelectedIndex=1;defaults.Children.OfType<TextBox>().First(x=>Equals(x.Tag,"MoneyRoundStep")).Text="25";defaults.Children.OfType<ComboBox>().First(x=>Equals(x.Tag,"MoneyRoundDirection")).SelectedIndex=1;defaults.Children.OfType<Button>().Last().RaiseEvent(new RoutedEventArgs(ButtonBase.ClickEvent));
            var savedDefault=NewPolicy();
            if(savedDefault.TaxPercent!=13 || savedDefault.WeightStep!=1 || savedDefault.WeightDirection!="up" || savedDefault.MoneyRoundStep!=25 || savedDefault.MoneyRoundDirection!="up" || invoice.Options.TaxPercent!=originalTax || invoice.RoundingUnit!=originalWeightStep || invoice.RoundingDirection!=originalWeightDirection || invoice.Options.MoneyRoundStep!=originalMoneyStep || invoice.Options.MoneyRoundDirection!=originalMoneyDirection)throw new InvalidOperationException("Default rounding policy changed the current invoice or was not saved for new invoices.");
            App.SetSmokeProgress("UI smoke: workspace: per-invoice financial policy");
            var editor=(StackPanel)FinanceEditor(false);editor.Children.OfType<TextBox>().First(x=>Equals(x.Tag,"TaxPercent")).Text="7";editor.Children.OfType<ComboBox>().First(x=>Equals(x.Tag,"DiscountMode")).SelectedIndex=1;editor.Children.OfType<TextBox>().First(x=>Equals(x.Tag,"DiscountValue")).Text="5";editor.Children.OfType<ComboBox>().First(x=>Equals(x.Tag,"WeightRoundStep")).SelectedIndex=2;editor.Children.OfType<ComboBox>().First(x=>Equals(x.Tag,"WeightRoundDirection")).SelectedIndex=2;editor.Children.OfType<TextBox>().First(x=>Equals(x.Tag,"MoneyRoundStep")).Text="50";editor.Children.OfType<ComboBox>().First(x=>Equals(x.Tag,"MoneyRoundDirection")).SelectedIndex=2;editor.Children.OfType<Button>().Last().RaiseEvent(new RoutedEventArgs(ButtonBase.ClickEvent));
            var currentFinance=invoice.Financial;decimal expectedPayable=decimal.Floor(currentFinance.BeforeRounding/50m)*50m;
            if(invoice.Options.TaxPercent!=7 || invoice.Financial.Discount!=invoice.Subtotal*.05m || invoice.Options.WeightStep!=2 || invoice.Options.WeightDirection!="down" || invoice.RoundingUnit!=2 || invoice.RoundingDirection!="down" || invoice.Options.MoneyRoundStep!=50 || invoice.Options.MoneyRoundDirection!="down" || currentFinance.Payable!=expectedPayable || NewPolicy().TaxPercent!=13 || NewPolicy().MoneyRoundStep!=25)throw new InvalidOperationException("Per-invoice rounding/discount/tax settings changed their scope or produced an incorrect payable total.");
            if(hadOriginalPolicy)Database.SetSetting(policyKey,originalPolicy);else using(var connection=Database.Open())using(var command=connection.CreateCommand()){command.CommandText="DELETE FROM Settings WHERE Key=@key";command.Parameters.AddWithValue("@key",policyKey);command.ExecuteNonQuery();}
            App.SetSmokeProgress("UI smoke: workspace: import workspace and full-screen mode");
            ShowSettingsHub(4);Pump();if(Application.Current.Windows.Cast<Window>().Count(window=>window.IsVisible)!=1)throw new InvalidOperationException("Transfer opened a second visible window.");InlineClose_Click(this,new RoutedEventArgs());
            FullScreen_Click(this,new RoutedEventArgs());Pump();if(WindowStyle!=WindowStyle.None || WindowState!=WindowState.Maximized)throw new InvalidOperationException("Always-full-screen mode did not engage.");WindowState=WindowState.Minimized;Pump();WindowState=WindowState.Normal;Pump();if(WindowState!=WindowState.Maximized)throw new InvalidOperationException("Restoring a minimized main window did not return it to full screen.");
            About_Click(this,new RoutedEventArgs());Pump();if(!InlineTitle.Text.Contains("MindMazan"))throw new InvalidOperationException("About page missing.");SaveWorkspaceImage("v06-about.png");InlineClose_Click(this,new RoutedEventArgs());
            var receiptSmokePayment=new Models.Payment {Method="نقدی",Amount=1m,PaymentDate=DateTime.Today,IsConfirmed=true,Notes="آزمون رسید مستقل"};invoice.Payments.Add(receiptSmokePayment);PaymentsGrid.Items.Refresh();
            if(invoice.Options.Kind=="sale"&&!invoice.ManualNetAmount.HasValue)
            {
                decimal smokeSaleNetAmount=invoice.Subtotal;
                if(smokeSaleNetAmount<=0m)throw new InvalidOperationException("The sale-issuance smoke requires a positive synthetic product subtotal.");
                SaleNetAmountBox.Text=Number(smokeSaleNetAmount);
                if(invoice.ManualNetAmount!=smokeSaleNetAmount)throw new InvalidOperationException("The independent sale amount field did not retain the smoke agreement.");
            }
            if(NoticeLayer.Visibility==Visibility.Visible)
                throw new InvalidOperationException("A notice was left open before the invoice-issuance smoke.");
            string issuanceNotice=null;
            Dispatcher.BeginInvoke(new Action(() =>
            {
                if(NoticeLayer.Visibility!=Visibility.Visible)return;
                issuanceNotice=NoticeText.Text;
                App.SetSmokeProgress("UI smoke: workspace: issue notice: "+issuanceNotice);
                Button dismissButton=NoticeButtons.Children.OfType<Button>().LastOrDefault();
                dismissButton?.RaiseEvent(new RoutedEventArgs(ButtonBase.ClickEvent));
            }));
            App.SetSmokeProgress("UI smoke: workspace: issuing invoice; kind="+invoice.Options.Kind+"; status="+invoice.Status+
                "; customer="+(!string.IsNullOrWhiteSpace(invoice.CustomerName))+"; lines="+invoice.Lines.Count+
                "; payments="+invoice.Payments.Count+"; tax="+TaxRateBox.Text);
            IssueOnly_Click(this,new RoutedEventArgs());
            App.SetSmokeProgress("UI smoke: workspace: issue handler returned; status="+invoice.Status+
                "; notice="+(issuanceNotice??"none"));
            Pump();
            if(issuanceNotice!=null)throw new InvalidOperationException("Invoice issuance was blocked: "+issuanceNotice);
            if(invoice.Status!="صادرشده" || !PrintButton.IsEnabled || !PrintManagementButton.IsEnabled || !PreviewManagementButton.IsEnabled)
                throw new InvalidOperationException("Issuance did not persist or enable the customer and management print modes.");
            IssueOnly_Click(this,new RoutedEventArgs());
            IssuePrint_Click(this,new RoutedEventArgs());
            if(invoice.Status!="صادرشده")
                throw new InvalidOperationException("An issued invoice was reissued or changed status through an issue/print handler.");
            AuthenticatedUserSession issuedEditSmokeSession=UserSecurityService.CurrentSession;
            try
            {
                UserSecurityService.ActivateSession(new AuthenticatedUserSession
                {UserId="workspace-issued-operator",Username="workspace-issued-operator",DisplayName="اپراتور آزمون",Role="operator",IsTestSession=true});
                SetEditorState();
                if (!InvoiceMessageButton.IsEnabled || !InvoiceMessageMenuItem.IsEnabled)
                    throw new InvalidOperationException("Invoice messaging was hidden after issuance for a user who has invoice-view permission.");
                if(!LinesGrid.IsReadOnly || ProductCombo.IsEnabled || SaveDraftButton.IsEnabled || TotalsAdjustments.IsEnabled ||
                    !PaymentsGrid.IsReadOnly || AddPaymentButton.IsEnabled || AddInvoicePaymentMenuItem.IsEnabled ||
                    SettleInvoiceButton.IsEnabled || SettleInvoiceMenuItem.IsEnabled ||
                    ReturnInvoiceToDraftButton.IsEnabled || ReturnInvoiceToDraftMenuItem.IsEnabled)
                    throw new InvalidOperationException("Issued invoice remained editable without the explicit issued-invoice permission or payment authority.");
                int rows=invoice.Lines.Count;AddLine_Click(this,new RoutedEventArgs());
                if(invoice.Lines.Count!=rows)throw new InvalidOperationException("Issued document accepted an edit from a user without the explicit permission.");
            }
            finally
            {
                if(issuedEditSmokeSession!=null)UserSecurityService.ActivateSession(issuedEditSmokeSession);else UserSecurityService.ClearSession();
            }
            SetEditorState();
            if(LinesGrid.IsReadOnly || !ProductCombo.IsEnabled || !SaveDraftButton.IsEnabled || !TotalsAdjustments.IsEnabled ||
                PaymentsGrid.IsReadOnly || !AddPaymentButton.IsEnabled || !AddInvoicePaymentMenuItem.IsEnabled ||
                !SettleInvoiceButton.IsEnabled || !SettleInvoiceMenuItem.IsEnabled ||
                IssuePrintButton.IsEnabled || DeleteInvoiceButton.IsEnabled ||
                !ReturnInvoiceToDraftButton.IsEnabled || !ReturnInvoiceToDraftMenuItem.IsEnabled)
                throw new InvalidOperationException("The permitted issued-invoice editor did not enable safe edits while keeping payment authority separate from re-issuance and deletion.");
            string returnActionOriginalStatus=invoice.Status;
            invoice.Status="ارسال‌شده برای چاپ";
            SetEditorState();
            if(ReturnInvoiceToDraftButton.IsEnabled || ReturnInvoiceToDraftMenuItem.IsEnabled)
                throw new InvalidOperationException("The pre-print return action stayed enabled after the invoice entered the print-submitted state.");
            invoice.Status=returnActionOriginalStatus;
            SetEditorState();
            var messagePanel=(DockPanel)BuildInvoiceCommunicationPanel(invoice);
            var messageScroll=messagePanel.Children.OfType<ScrollViewer>().Single();
            var messageFields=(StackPanel)messageScroll.Content;
            var messageCard=messageFields.Children.OfType<Border>().Single();
            var messageText=messageCard.Child as TextBox;
            var recipientField=messageFields.Children.OfType<StackPanel>().SelectMany(field=>field.Children.OfType<TextBox>()).Single();
            var messageHeader=messagePanel.Children.OfType<Border>().First();
            var messageHeaderLabels=(StackPanel)messageHeader.Child;
            var messageContext=messageHeaderLabels.Children.OfType<TextBlock>().ElementAt(1);
            var messageFooter=messagePanel.Children.OfType<WrapPanel>().Single();
            var messageSendButton=messageFooter.Children.OfType<Button>().First();
            var messageChannel=((StackPanel)messageFields.Children[0]).Children.OfType<ComboBox>().Single();
            bool expectedPurchaseMessage=invoice.Options.Kind=="purchase";
            if(messagePanel.FlowDirection!=FlowDirection.RightToLeft || messageFields.FlowDirection!=FlowDirection.RightToLeft ||
                messageText==null || messageText.FlowDirection!=FlowDirection.RightToLeft || messageText.TextAlignment!=TextAlignment.Right ||
                recipientField.FlowDirection!=FlowDirection.LeftToRight || recipientField.TextAlignment!=TextAlignment.Left ||
                messageChannel==null || messageChannel.FlowDirection!=FlowDirection.RightToLeft ||
                messageSendButton.FlowDirection!=FlowDirection.RightToLeft ||
                !messageText.Text.Contains(PersianText.Digits(invoice.InvoiceNumber)) ||
                !messageContext.Text.Contains(expectedPurchaseMessage?"خرید و پرداخت به فروشنده":"فروش و دریافت از خریدار"))
                throw new InvalidOperationException("The issued invoice composer lost its tab-specific context, persisted summary, or correct RTL/LTR control directions.");
            App.SetSmokeProgress("UI smoke: workspace: invoice preview and exports");
            Preview_Click(this,new RoutedEventArgs());Pump();
            var invoicePreview=InlineContent.Content as DockPanel;
            var invoiceToolbar=invoicePreview?.Children.OfType<WrapPanel>().SingleOrDefault();
            var invoicePreviewViewer=invoicePreview?.Children.OfType<FlowDocumentPageViewer>().SingleOrDefault();
            var invoicePreviewMetadata=invoicePreviewViewer?.Tag as PrintPreviewMetadata;
            var previewButtons=invoiceToolbar?.Children.OfType<Button>().Select(button=>Convert.ToString(button.Content)).ToArray();
            var previewButtonNames=invoiceToolbar?.Children.OfType<Button>()
                .Select(button=>System.Windows.Automation.AutomationProperties.GetName(button)).ToArray();
            var invoicePageLabel=invoiceToolbar?.Children.OfType<TextBlock>().FirstOrDefault(label=>
                System.Windows.Automation.AutomationProperties.GetName(label)=="شماره و تعداد صفحه‌های پیش‌نمایش فاکتور");
            int actualInvoicePageCount=invoicePreviewViewer?.Document is FlowDocument previewDocument?GetDocumentPageCount(previewDocument):0;
            if(InlinePanel.Visibility!=Visibility.Visible || Application.Current.Windows.Cast<Window>().Count(window=>window.IsVisible)!=1 ||
                previewButtons==null || !previewButtons.Any(text=>text.StartsWith("چاپ کل فاکتور",StringComparison.Ordinal)) ||
                !previewButtons.Contains("ذخیرهٔ تصویر PNG") || !previewButtons.Contains("ذخیرهٔ PDF") ||
                !previewButtons.Contains("تناسب با پهنای صفحه") ||
                !invoiceToolbar.Children.OfType<TextBlock>().Any(label=>Convert.ToString(label.Text).Contains("کاغذ:")) ||
                invoicePageLabel==null || !Convert.ToString(invoicePageLabel.Text).Contains("از") ||
                previewButtonNames==null || !previewButtonNames.Contains("رفتن به صفحهٔ اول فاکتور") ||
                !previewButtonNames.Contains("رفتن به صفحهٔ قبلی فاکتور") || !previewButtonNames.Contains("رفتن به صفحهٔ بعدی فاکتور") ||
                !previewButtonNames.Contains("رفتن به صفحهٔ آخر فاکتور") ||
                invoicePreviewMetadata==null || !invoicePreviewMetadata.IsPrintable || invoicePreviewMetadata.PageCount!=actualInvoicePageCount ||
                invoicePreviewMetadata.BeforePrint==null || invoicePreviewMetadata.AfterPrint==null)
                throw new InvalidOperationException("The issued invoice preview did not expose page navigation/count, all-pages printing and export controls, or the durable print-submission callback needed to disable later pre-print correction.");
            InlineClose_Click(this,new RoutedEventArgs());
            App.SetSmokeProgress("UI smoke: workspace: management preview");
            PreviewManagement_Click(this,new RoutedEventArgs());Pump();
            var managementPreview=InlineContent.Content as DockPanel;
            var managementViewer=managementPreview?.Children.OfType<FlowDocumentPageViewer>().SingleOrDefault();
            var managementDocument=managementViewer?.Document as System.Windows.Documents.FlowDocument;
            var managementMetadata=managementViewer?.Tag as PrintPreviewMetadata;
            var managementToolbar=managementPreview?.Children.OfType<WrapPanel>().SingleOrDefault();
            if(managementDocument==null || managementToolbar==null || !new System.Windows.Documents.TextRange(managementDocument.ContentStart,managementDocument.ContentEnd).Text.Contains("نسخهٔ داخلی مدیریت") ||
                managementMetadata==null || !managementMetadata.IsPrintable || managementMetadata.BeforePrint==null || managementMetadata.AfterPrint==null ||
                !managementToolbar.Children.OfType<Button>().Any(button=>Convert.ToString(button.Content)=="تناسب با پهنای صفحه") ||
                !managementToolbar.Children.OfType<Button>().Any(button=>Convert.ToString(button.Content)=="چاپ…") ||
                !managementToolbar.Children.OfType<TextBlock>().Any(label=>Convert.ToString(label.Text).Contains("کاغذ:")))
                throw new InvalidOperationException("Internal management preview, print button, paper-size label, or fit-to-width zoom controls did not open.");
            InlineClose_Click(this,new RoutedEventArgs());
            App.SetSmokeProgress("UI smoke: workspace: settlement controls");
            Settlement_Click(this,new RoutedEventArgs());Pump();var settlementPanel=InlineContent.Content as StackPanel;var settlementGrids=settlementPanel?.Children.OfType<DataGrid>().ToArray();
            if(settlementGrids==null || settlementGrids.Length<2 || !settlementGrids[0].Columns.Any(column=>Convert.ToString(column.Header)=="رسید") || !settlementGrids[0].Columns.Any(column=>Convert.ToString(column.Header)=="چاپ") || !settlementGrids[1].Columns.Any(column=>Convert.ToString(column.Header)=="برگه") || !settlementGrids[1].Columns.Any(column=>Convert.ToString(column.Header)=="چاپ"))
                throw new InvalidOperationException("Per-row payment and bank-allocation preview/print controls are missing from settlement.");
            App.SetSmokeProgress("UI smoke: workspace: payment receipt preview");
            InlineClose_Click(this,new RoutedEventArgs());PreviewPaymentReceipt(invoice,receiptSmokePayment);Pump();var receiptPreview=InlineContent.Content as DockPanel;var receiptViewer=receiptPreview?.Children.OfType<FlowDocumentPageViewer>().SingleOrDefault();var receiptDocument=receiptViewer?.Document as System.Windows.Documents.FlowDocument;var receiptToolbar=receiptPreview?.Children.OfType<WrapPanel>().SingleOrDefault();
            if(receiptDocument==null || receiptToolbar==null || !new System.Windows.Documents.TextRange(receiptDocument.ContentStart,receiptDocument.ContentEnd).Text.Contains("آزمون رسید مستقل") || !receiptToolbar.Children.OfType<Button>().Any(button=>Convert.ToString(button.Content)=="چاپ…"))throw new InvalidOperationException("Stored per-row payment receipt preview or its print toolbar failed.");InlineClose_Click(this,new RoutedEventArgs());
            App.SetSmokeProgress("UI smoke: workspace: final screenshot capture");
            if(!AmountWordsSummary.Text.Contains(invoice.Options.Currency))throw new InvalidOperationException("Money in words not displayed.");
            SaveWorkspaceImage("v06-workspace.png");ShowSettingsHub(0);Pump();SaveWorkspaceImage("v06-base-data.png");InlineClose_Click(this,new RoutedEventArgs());
        }
        private void RunNavigationBooksSmoke()
        {
            App.SetSmokeProgress("UI smoke: workspace: registration book");
            RegistrationNavButton.RaiseEvent(new RoutedEventArgs(ButtonBase.ClickEvent));Pump();
            var registration=InlineContent.Content as TabControl;
            var registrationPage=registration?.Items.Count>0?((TabItem)registration.Items[0]).Content as DockPanel:null;
            var registrations=registrationPage?.Children.OfType<ScrollViewer>().Select(viewer=>viewer.Content).OfType<UniformGrid>().FirstOrDefault();
            var importPage=registration?.Items.Count>1?((TabItem)registration.Items[1]).Content as DockPanel:null;
            var imports=importPage?.Children.OfType<UniformGrid>().FirstOrDefault();
            if(registration==null||registration.Name!="RegistrationWorkflowTabs"||registration.Items.Count!=3||registrations==null||registrations.Children.Count<7||imports==null||
                registrations.Children.OfType<Button>().All(button=>!(System.Windows.Automation.AutomationProperties.GetName(button)??"").Contains("فاکتور فروش"))||
                registrations.Children.OfType<Button>().All(button=>!(System.Windows.Automation.AutomationProperties.GetName(button)??"").Contains("باسکول"))||
                imports.Children.OfType<Button>().All(button=>!(System.Windows.Automation.AutomationProperties.GetName(button)??"").Contains("فاکتور و پرداخت"))||
                imports.Children.OfType<Button>().All(button=>!(System.Windows.Automation.AutomationProperties.GetName(button)??"").Contains("دفتر باسکول")))
                throw new InvalidOperationException("The registration hub does not expose daily entry and batch-import actions in its tabbed workflow.");
            InlineClose_Click(this,new RoutedEventArgs());
            App.SetSmokeProgress("UI smoke: workspace: registration import route");
            ImportDataMenuItem.RaiseEvent(new RoutedEventArgs(MenuItem.ClickEvent));Pump();
            if(!(InlineContent.Content is TabControl importedRegistration) || importedRegistration.SelectedIndex!=1)
                throw new InvalidOperationException("The top-menu file-import route did not open the matching registration tab.");
            InlineClose_Click(this,new RoutedEventArgs());
            App.SetSmokeProgress("UI smoke: workspace: registration reference route");
            OpenRegistrationReference_Click(this,new RoutedEventArgs());Pump();
            if(!(InlineContent.Content is TabControl referenceRegistration) || referenceRegistration.SelectedIndex!=2)
                throw new InvalidOperationException("The registration-reference route did not select its matching tab.");
            InlineClose_Click(this,new RoutedEventArgs());

            App.SetSmokeProgress("UI smoke: workspace: invoice book");
            InvoiceBookNavButton.RaiseEvent(new RoutedEventArgs(ButtonBase.ClickEvent));
            App.SetSmokeProgress("UI smoke: workspace: invoice book click returned; pumping dispatcher");
            Pump();
            App.SetSmokeProgress("UI smoke: workspace: invoice book dispatcher pumped; retrieving tab control");
            var invoiceBook=InlineContent.Content as TabControl;
            App.SetSmokeProgress("UI smoke: workspace: invoice book tab control retrieved; counting tabs");
            int invoiceBookItemCount=invoiceBook?.Items.Count??0;
            App.SetSmokeProgress("UI smoke: workspace: invoice book tab count read ("+invoiceBookItemCount+"); retrieving register page");
            var invoiceList=invoiceBookItemCount>0?((TabItem)invoiceBook.Items[0]).Content as DockPanel:null;
            App.SetSmokeProgress("UI smoke: workspace: invoice book register page retrieved; locating grid");
            var invoiceGrid=invoiceList?.Children.OfType<DataGrid>().FirstOrDefault();
            App.SetSmokeProgress("UI smoke: workspace: invoice book grid retrieved; retrieving analysis page");
            var invoiceAnalysis=invoiceBookItemCount>1?((TabItem)invoiceBook.Items[1]).Content as TabControl:null;
            App.SetSmokeProgress("UI smoke: workspace: invoice book analysis page retrieved; reading grid binding");
            object invoiceGridSource=invoiceGrid?.ItemsSource;
            App.SetSmokeProgress("UI smoke: workspace: invoice book grid binding read; reading analysis tabs");
            int invoiceAnalysisItemCount=invoiceAnalysis?.Items.Count??0;
            App.SetSmokeProgress("UI smoke: workspace: invoice book analysis tab count read ("+invoiceAnalysisItemCount+"); reading grid name");
            string invoiceGridName=invoiceGrid?.Name;
            App.SetSmokeProgress("UI smoke: workspace: invoice book checks ready");
            string[] invoiceContextHeaders=invoiceGrid?.ContextMenu?.Items.OfType<MenuItem>()
                .Select(item=>Convert.ToString(item.Header)).ToArray();
            if(invoiceBook==null||invoiceBookItemCount!=2||invoiceGridSource==null||invoiceAnalysisItemCount!=3||
                !string.Equals(invoiceGridName,"InvoiceBookGrid",StringComparison.Ordinal)||invoiceContextHeaders==null||
                !invoiceContextHeaders.Contains("بازکردن فاکتور منتخب")||!invoiceContextHeaders.Contains("بازخوانی دفتر فاکتورها"))
                throw new InvalidOperationException("The invoice book did not provide its searchable register, analysis tabs, or row-level open/refresh context menu.");
            if(InlineActionBar.Visibility!=Visibility.Visible||!PrintInlinePageButton.IsEnabled||
                !System.Windows.Automation.AutomationProperties.GetName(PrintInlinePageButton).Contains("چاپ"))
                throw new InvalidOperationException("The report book did not expose the fixed bottom print action.");
            App.SetSmokeProgress("UI smoke: workspace: opening report print preview");
            PrintInlinePage_Click(this,new RoutedEventArgs());Pump();
            var reportPreviewViewer=ReportPrintDocument.FindActivePageViewer(InlineContent.Content as FrameworkElement);
            if(reportPreviewViewer==null||!InlineTitle.Text.Contains("پیش‌نمایش چاپ")||InlineActionBar.Visibility!=Visibility.Visible)
                throw new InvalidOperationException("The fixed report action did not open a paginated preview while preserving the pinned operation bar.");
            var reportPreviewLayout=System.Windows.LogicalTreeHelper.GetParent(reportPreviewViewer) as DockPanel;
            var reportPreviewToolbar=reportPreviewLayout?.Children.OfType<WrapPanel>().SingleOrDefault();
            var reportZoomSlider=reportPreviewToolbar?.Children.OfType<Slider>().SingleOrDefault();
            if(reportZoomSlider==null)throw new InvalidOperationException("The report print preview omitted its interactive zoom slider.");
            double reportZoomBefore=reportPreviewViewer.Zoom;
            double reportZoomTarget=reportZoomBefore<190?Math.Min(200,reportZoomBefore+10):Math.Max(35,reportZoomBefore-10);
            reportZoomSlider.Value=reportZoomTarget;
            if(Math.Abs(reportPreviewViewer.Zoom-reportZoomTarget)>.1)
                throw new InvalidOperationException("The zoom control did not apply the selected scale to the report print preview.");
            CloseInlineSubpage();Pump();
            if(!ReferenceEquals(InlineContent.Content,invoiceBook))
                throw new InvalidOperationException("Returning from report print preview did not restore the previous report tab.");
            App.SetSmokeProgress("UI smoke: workspace: invoice book checks passed; closing book");
            InlineClose_Click(this,new RoutedEventArgs());
            App.SetSmokeProgress("UI smoke: workspace: invoice book closed");
            App.SetSmokeProgress("UI smoke: workspace: invoice analysis route");
            InvoiceAnalysisMenuItem.RaiseEvent(new RoutedEventArgs(MenuItem.ClickEvent));
            App.SetSmokeProgress("UI smoke: workspace: invoice analysis click returned; pumping dispatcher");
            Pump();
            App.SetSmokeProgress("UI smoke: workspace: invoice analysis dispatcher pumped; checking selection");
            if(!(InlineContent.Content is TabControl analyzedInvoiceBook) || analyzedInvoiceBook.SelectedIndex!=1)
                throw new InvalidOperationException("The top-menu invoice-analysis route did not select the analysis tab.");
            App.SetSmokeProgress("UI smoke: workspace: invoice analysis selection passed; closing book");
            InlineClose_Click(this,new RoutedEventArgs());
            App.SetSmokeProgress("UI smoke: workspace: invoice analysis book closed");

            App.SetSmokeProgress("UI smoke: workspace: finance and bank books");
            FinanceBankBookNavButton.RaiseEvent(new RoutedEventArgs(ButtonBase.ClickEvent));Pump();
            var financeBook=InlineContent.Content as TabControl;
            var financialAnalysis=financeBook!=null&&financeBook.Items.Count>2?((TabItem)financeBook.Items[2]).Content as TabControl:null;
            var bankAnalysisPage=financeBook!=null&&financeBook.Items.Count>3?((TabItem)financeBook.Items[3]).Content as DockPanel:null;
            var bankAnalysisGrid=bankAnalysisPage?.Children.OfType<DataGrid>().SingleOrDefault(grid=>grid.Name=="BankAccountAnalysisGrid");
            var salesBalancePage=financeBook!=null&&financeBook.Items.Count>4?((TabItem)financeBook.Items[4]).Content as DockPanel:null;
            var salesBalanceGrid=salesBalancePage?.Children.OfType<DataGrid>().SingleOrDefault(grid=>grid.Name=="SalesBalanceReportGrid");
            if(financeBook==null||financeBook.Items.Count!=5||!(((TabItem)financeBook.Items[0]).Content is DockPanel)||
                !(((TabItem)financeBook.Items[1]).Content is DockPanel)||financialAnalysis==null||financialAnalysis.Items.Count!=2||
                bankAnalysisGrid==null||salesBalanceGrid==null)
                throw new InvalidOperationException("The financial and bank book must combine the journal, bank ledger, financial analysis, bank analysis and consolidated sales-balance report.");
            var bankGrid=((DockPanel)((TabItem)financeBook.Items[1]).Content).Children.OfType<DataGrid>()
                .SingleOrDefault(grid=>grid.Name=="BankTransactionManagerGrid");
            string[] bankHeaders={"تاریخ","ساعت","نوع عملیات","طرف حساب","گروه","زیرگروه","مبلغ برداشت","مبلغ واریز","مانده محاسباتی"};
            string[] bankBindings={"DateLabel","TimeLabel","OperationType","CustomerName","GroupName","SubgroupName","WithdrawalLabel","DepositLabel","CalculatedBalanceLabel"};
            string[] actualBankHeaders=bankGrid?.Columns.Take(bankHeaders.Length).Select(column=>Convert.ToString(column.Header)).ToArray();
            string[] actualBankBindings=bankGrid?.Columns.Take(bankBindings.Length).OfType<DataGridTextColumn>()
                .Select(column=>(column.Binding as System.Windows.Data.Binding)?.Path?.Path).ToArray();
            if(bankGrid==null||actualBankHeaders==null||actualBankHeaders.Length!=bankHeaders.Length||
                !bankHeaders.SequenceEqual(actualBankHeaders)||actualBankBindings==null||!bankBindings.SequenceEqual(actualBankBindings))
                throw new InvalidOperationException("Bank transaction table must start with date, time, operation, counterparty, group, subgroup, withdrawal, deposit and calculated balance.");
            App.SetSmokeProgress("UI smoke: workspace: journal and bank ledger load");
            WaitForImport(()=>journalLoading!=null&&journalLoading.IsCompleted);
            InlineClose_Click(this,new RoutedEventArgs());
            App.SetSmokeProgress("UI smoke: workspace: bank transactions menu route");
            BankTransactionsMenuItem.RaiseEvent(new RoutedEventArgs(MenuItem.ClickEvent));Pump();
            if(!(InlineContent.Content is TabControl bankTransactionsRoute) || bankTransactionsRoute.SelectedIndex!=1)
                throw new InvalidOperationException("The top-menu bank-transaction route did not select the transaction manager tab.");
            App.SetSmokeProgress("UI smoke: workspace: bank transaction view reload");
            WaitForImport(()=>journalLoading!=null&&journalLoading.IsCompleted);
            InlineClose_Click(this,new RoutedEventArgs());

            App.SetSmokeProgress("UI smoke: workspace: purchase book");
            PurchaseBookNavButton.RaiseEvent(new RoutedEventArgs(ButtonBase.ClickEvent));Pump();
            var purchaseBook=InlineContent.Content as TabControl;
            if(purchaseBook==null||purchaseBook.Items.Count!=4||!(((TabItem)purchaseBook.Items[0]).Content is DockPanel)||
                !(((TabItem)purchaseBook.Items[1]).Content is MiscellaneousPurchaseView)||!(((TabItem)purchaseBook.Items[2]).Content is BasketLedgerWindow)||
                !(((TabItem)purchaseBook.Items[3]).Content is TabControl))
                throw new InvalidOperationException("The purchase book did not combine invoice, miscellaneous-purchase, basket and analysis views.");
            InlineClose_Click(this,new RoutedEventArgs());
            App.SetSmokeProgress("UI smoke: workspace: purchase analysis route");
            PurchaseAnalysisMenuItem.RaiseEvent(new RoutedEventArgs(MenuItem.ClickEvent));Pump();
            if(!(InlineContent.Content is TabControl analyzedPurchaseBook) || analyzedPurchaseBook.SelectedIndex!=3)
                throw new InvalidOperationException("The top-menu purchase-analysis route did not select its matching tab.");
            InlineClose_Click(this,new RoutedEventArgs());

            App.SetSmokeProgress("UI smoke: workspace: employee book");
            EmployeeBookNavButton.RaiseEvent(new RoutedEventArgs(ButtonBase.ClickEvent));Pump();
            if(InlinePanel.Visibility!=Visibility.Visible||InlineTitle.Text!="دفتر کارکنان")
                throw new InvalidOperationException("The employee register is not available as a dedicated navigation book.");
            InlineClose_Click(this,new RoutedEventArgs());
            App.SetSmokeProgress("UI smoke: workspace: employee book closed; checking work-ledger route");
            if(EmployeeWorkLedgerMenuItem.Visibility!=Visibility.Visible || !ContainsMenuHeader(MainMenuBar,"دفتر کارکرد کارکنان"))
                throw new InvalidOperationException("The protected employee work-ledger route is missing from the books menu.");
            App.SetSmokeProgress("UI smoke: workspace: work-ledger route verified; raising menu click");
            EmployeeWorkLedgerMenuItem.RaiseEvent(new RoutedEventArgs(MenuItem.ClickEvent));
            App.SetSmokeProgress("UI smoke: workspace: work-ledger menu click returned; pumping dispatcher");
            Pump();
            App.SetSmokeProgress("UI smoke: workspace: work-ledger dispatcher pumped; retrieving view");
            var workLedger=inlineSourceWindow as EmployeeWorkLedgerView;
            if(workLedger==null || InlinePanel.Visibility!=Visibility.Visible || InlineTitle.Text!="دفتر کارکرد کارکنان")
                throw new InvalidOperationException("The employee work-ledger menu route did not open its workspace view.");
            App.SetSmokeProgress("UI smoke: workspace: employee ledger administrator smoke");
            workLedger.RunEmployeeLedgerUiSmoke();
            AuthenticatedUserSession originalLedgerSmokeSession = UserSecurityService.CurrentSession;
            try
            {
                UserSecurityService.ActivateSession(new AuthenticatedUserSession
                {
                    UserId = "employee-work-ledger-ui-accountant", Username = "employee-work-ledger-ui-accountant",
                    DisplayName = "حسابدار آزمون رابط کارکرد", Role = "accountant", IsTestSession = true
                });
                App.SetSmokeProgress("UI smoke: workspace: employee ledger accountant smoke");
                var accountantWorkLedger = new EmployeeWorkLedgerView();
                accountantWorkLedger.RunEmployeeLedgerUiSmoke();
            }
            finally
            {
                if (originalLedgerSmokeSession != null) UserSecurityService.ActivateSession(originalLedgerSmokeSession);
                else UserSecurityService.ClearSession();
            }
            InlineClose_Click(this,new RoutedEventArgs());
            App.SetSmokeProgress("UI smoke: workspace: weighbridge journal-source access");
            RunWeighbridgeReadOnlyAccessSmoke();

            App.SetSmokeProgress("UI smoke: workspace: help and branding book");
            HelpNavButton.RaiseEvent(new RoutedEventArgs(ButtonBase.ClickEvent));Pump();
            var help=InlineContent.Content as TabControl;
            if(help==null||help.Name!="HelpBrandingTabs"||help.Items.Count!=3||!ReferenceEquals(((TabItem)help.Items[2]).Content,mindMazanAboutView)||
                !InlineTitle.Text.Contains("راهنما")||!InlineTitle.Text.Contains("MindMazan"))
                throw new InvalidOperationException("Help, software promotion, branding and developer information were not combined into one book.");
            InlineClose_Click(this,new RoutedEventArgs());
        }

        private void RunWeighbridgeReadOnlyAccessSmoke()
        {
            AuthenticatedUserSession original = UserSecurityService.CurrentSession;
            try
            {
                UserSecurityService.ActivateSession(new AuthenticatedUserSession
                {
                    UserId = "weighbridge-viewer-ui-smoke", Username = "weighbridge-viewer-ui-smoke",
                    DisplayName = "مشاهده‌گر آزمون باسکول", Role = "viewer", IsTestSession = true
                });
                if (!UserSecurityService.HasPermission(AppPermission.ViewInvoices) ||
                    !UserSecurityService.HasPermission(AppPermission.ViewWeighbridgeLedger) ||
                    UserSecurityService.HasPermission(AppPermission.EditWeighbridgeLedger) ||
                    UserSecurityService.HasPermission(AppPermission.ImportWeighbridgeLedger))
                    throw new InvalidOperationException("The viewer role does not have the expected dedicated weighbridge permissions.");
                try { WeighbridgeLedgerService.LoadRows(); }
                catch (UnauthorizedAccessException ex)
                {
                    throw new InvalidOperationException("The viewer role was denied read access to the weighbridge service.", ex);
                }

                bool manualWriteDenied = false;
                try { WeighbridgeLedgerService.SaveManual(null); }
                catch (UnauthorizedAccessException) { manualWriteDenied = true; }
                bool importReviewDenied = false;
                try { WeighbridgeImportService.Analyze(null); }
                catch (UnauthorizedAccessException) { importReviewDenied = true; }
                bool importWriteDenied = false;
                try { WeighbridgeImportService.CommitBatch(null); }
                catch (UnauthorizedAccessException) { importWriteDenied = true; }
                bool evidenceWriteDenied = false;
                try { EvidenceAttachmentService.SaveSettlement(null, null, false, "", null, false); }
                catch (UnauthorizedAccessException) { evidenceWriteDenied = true; }
                if (!manualWriteDenied || !importReviewDenied || !importWriteDenied || !evidenceWriteDenied)
                    throw new InvalidOperationException("The view-only role bypassed one or more weighbridge import or write service boundaries.");
                if (WeighbridgeImportEditor() is DockPanel)
                    throw new InvalidOperationException("A view-only user opened the batch-import editor.");

                var tabs = WeighbridgeTemplateEditor() as TabControl;
                var ledger = tabs != null && tabs.Items.Count > 1 ? ((TabItem)tabs.Items[1]).Content as DockPanel : null;
                var grid = ledger?.Children.OfType<DataGrid>().SingleOrDefault();
                var actions = ledger?.Children.OfType<StackPanel>().SingleOrDefault()?.Children.OfType<WrapPanel>().SingleOrDefault();
                var add = actions?.Children.OfType<Button>().SingleOrDefault(button => Convert.ToString(button.Content).Contains("افزودن"));
                var transport = actions?.Children.OfType<Button>().SingleOrDefault(button => Convert.ToString(button.Content).Contains("هزینهٔ حمل"));
                var confirm = grid?.Columns.SingleOrDefault(column => Convert.ToString(column.Header) == "ثبت");
                var ledgerContextMenu = grid?.ContextMenu;
                var ledgerContextItems = ledgerContextMenu?.Items.OfType<MenuItem>().ToArray();
                if (tabs == null || ledger == null || grid == null || !grid.IsReadOnly ||
                    add == null || add.Visibility != Visibility.Collapsed ||
                    transport == null || transport.Visibility != Visibility.Collapsed ||
                    confirm == null || confirm.Visibility != Visibility.Collapsed ||
                    ledgerContextItems == null || !ledgerContextItems.Any(item => Convert.ToString(item.Header) == "بررسی و ثبت این ردیف" && !item.IsEnabled) ||
                    !ledgerContextItems.Any(item => Convert.ToString(item.Header) == "افزودن ردیف مستقل" && !item.IsEnabled) ||
                    !ledgerContextItems.Any(item => Convert.ToString(item.Header) == "بارگذاری مجدد دفتر" && item.IsEnabled) ||
                    grid.Items.OfType<WeighbridgeLedgerUiRow>().Any(row => row.IsDraft || row.CanEdit))
                    throw new InvalidOperationException("A view-only user could edit a weighbridge record through the linked source view.");

                UserSecurityService.ClearSession();
                if (WeighbridgeTemplateEditor() is TabControl)
                    throw new InvalidOperationException("A session without weighbridge view permission opened the source-register editor.");
            }
            finally
            {
                if (original != null) UserSecurityService.ActivateSession(original);
                else UserSecurityService.ClearSession();
            }
        }

        private void SaveWorkspaceImage(string name)
        {var bitmap=new RenderTargetBitmap((int)ActualWidth,(int)ActualHeight,96,96,PixelFormats.Pbgra32);bitmap.Render(this);using(var output=File.Create(Path.Combine(Database.DataDirectory,name))){var png=new PngBitmapEncoder();png.Frames.Add(BitmapFrame.Create(bitmap));png.Save(output);}}
    }
}
