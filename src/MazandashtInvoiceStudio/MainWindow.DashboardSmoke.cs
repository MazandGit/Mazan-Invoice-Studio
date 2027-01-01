using System;
using System.Data;
using System.Linq;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using MazandashtInvoiceStudio.Models;
using MazandashtInvoiceStudio.Services;
namespace MazandashtInvoiceStudio
{
    public partial class MainWindow
    {
        internal void RunDashboardSmoke()
        {
            ChequeRegisterSmoke.Run();
            RunIranianPlateControlSmoke();
            WaitForImport(()=>dashboardLoading.IsCompleted&&dashboardFeedsLoading.IsCompleted);Pump();
            if(!dashboardActive||DashboardScroll.Visibility!=Visibility.Visible||InvoiceScroll.Visibility!=Visibility.Collapsed||InvoiceControls.Visibility!=Visibility.Collapsed||!ClockWidget.IsVisible||InvoiceToolsToggleButton.Visibility!=Visibility.Collapsed||CurrentInvoiceMenuItem.Visibility!=Visibility.Collapsed||InvoiceToolsMenuItem.Visibility!=Visibility.Collapsed)throw new InvalidOperationException("Startup is not the independent dashboard with its persistent clock and collapsed invoice tools.");
            if(dashboardCharts==null||dashboardCharts.Children.Count!=3||dashboardSlides.Count<2||dashboardSlideTimer==null||dashboardWeatherStatus==null||dashboardNewsStatus==null||dashboardPending.RowStyle!=(Style)FindResource("PendingListRowStyle")||dashboardCards==null||dashboardCards.Columns!=3||dashboardSlideTitle.FontSize<22||dashboardSlideBody.FontSize<15||dashboardRecent.FontSize<13)throw new InvalidOperationException("Dashboard analytics, readable rotating slides, metric cards, feed widgets, or pending-row contrast are missing.");
            if(dashboardChequeGrid==null||dashboardChequeSearch==null||dashboardChequeDirection==null||dashboardChequeState==null||dashboardChequeDueRange==null||dashboardChequeBank==null||dashboardChequeResetButton==null||dashboardChequeAmounts==null)throw new InvalidOperationException("The dashboard cheque register is missing its search, filters, reset action or transparent pending-amount summary.");
            if(!DashboardFeedService.IsValidEndpoint("https://example.com/feed.json")||DashboardFeedService.IsValidEndpoint("http://example.com/feed.json")||DashboardFeedService.IsValidEndpoint("https://localhost/feed.json")||DashboardFeedService.IsValidEndpoint("https://example.com/feed.json?api_key=secret"))throw new InvalidOperationException("Dashboard feed validation accepted an insecure or credential-bearing endpoint.");
            string weather=DashboardFeedService.FormatWeather("{\"current\":{\"temperature_2m\":18.5,\"weather_code\":0},\"current_units\":{\"temperature_2m\":\"°C\"}}","ساری");
            if(!weather.Contains("ساری")||!weather.Contains("۱۸.۵")||!weather.Contains("آسمان صاف")||!DashboardFeedService.FormatNews("{\"articles\":[{\"title\":\"خبر آزمایشی\",\"summary\":\"شرح کوتاه\"}]}").Contains("خبر آزمایشی"))throw new InvalidOperationException("Configured dashboard JSON feeds did not parse the supported weather/news fields.");
            dashboardSlideTimer.Stop();
            int slideBefore=dashboardSlideIndex;
            dashboardSecondsToNextSlide=12;
            for(int second=0;second<12;second++)DashboardSlideTimer_Tick(this,EventArgs.Empty);
            if(dashboardSlideIndex!=(slideBefore+1)%dashboardSlides.Count||dashboardSecondsToNextSlide!=12)
                throw new InvalidOperationException("Dashboard live countdown did not advance the next slide.");
            dashboardSlideTimer.Start();
            var railPoint=NavigationRail.PointToScreen(new Point(0,0));var railOther=NavigationRail.PointToScreen(new Point(NavigationRail.ActualWidth,0));var badge=BrandBadge.PointToScreen(new Point(BrandBadge.ActualWidth/2,BrandBadge.ActualHeight/2));
            var commandStart=WindowCommands.PointToScreen(new Point(0,0));var commandEnd=WindowCommands.PointToScreen(new Point(WindowCommands.ActualWidth,0));
            var badgeStart=BrandBadge.PointToScreen(new Point(0,0));var badgeEnd=BrandBadge.PointToScreen(new Point(BrandBadge.ActualWidth,0));
            var menuStart=MainMenuBar.PointToScreen(new Point(0,0));var menuEnd=MainMenuBar.PointToScreen(new Point(MainMenuBar.ActualWidth,0));
            var brandStart=BrandHeader.PointToScreen(new Point(0,0));var brandEnd=BrandHeader.PointToScreen(new Point(BrandHeader.ActualWidth,0));
            double commandsRight=Math.Max(commandStart.X,commandEnd.X);double badgeLeft=Math.Min(badgeStart.X,badgeEnd.X);
            double menuLeft=Math.Min(menuStart.X,menuEnd.X);double menuRight=Math.Max(menuStart.X,menuEnd.X);
            double brandRight=Math.Max(brandStart.X,brandEnd.X);
            double railInnerBoundary=Math.Min(railPoint.X,railOther.X);
            var windowPoint=PointToScreen(new Point(0,0));var windowOther=PointToScreen(new Point(ActualWidth,0));
            double windowCenter=(Math.Min(windowPoint.X,windowOther.X)+Math.Max(windowPoint.X,windowOther.X))/2;
            double railCenter=(railPoint.X+railOther.X)/2;
            if(System.Windows.Controls.Grid.GetColumn(NavigationRail)!=0||railCenter<=windowCenter||NavigationRail.ActualWidth<68||NavigationRail.ActualWidth>76||BrandBadge.ActualWidth!=96||BrandBadge.ActualHeight!=96||Math.Abs(badge.X-railInnerBoundary)>3)throw new InvalidOperationException("The compact right navigation rail or its centered brand badge is misplaced.");
            if(WindowCommands.ActualWidth<=0||WindowCommands.ActualHeight>60||commandsRight>=badgeLeft-3||StatisticsDashboardButton.ToolTip==null||MinimizeWindowButton.ToolTip==null||CloseWindowButton.ToolTip==null)throw new InvalidOperationException("Window controls and the statistics-dashboard shortcut are not visible and separated from the brand badge at the upper-left frame.");
            if(menuLeft<commandsRight+4||menuRight>=badgeLeft-4||brandRight>=badgeLeft-4)throw new InvalidOperationException("The branded header lanes overlap: menuLeft="+menuLeft+", commandsRight="+commandsRight+", menuRight="+menuRight+", badgeLeft="+badgeLeft+", brandRight="+brandRight+".");
            if(MainMenuBar.FlowDirection!=FlowDirection.RightToLeft||MainMenuBar.ActualHeight>36||
                System.Windows.Controls.Panel.GetZIndex(WindowCommands.Parent as UIElement)<=System.Windows.Controls.Panel.GetZIndex(MainMenuBar.Parent as UIElement)||
                System.Windows.Controls.Panel.GetZIndex(BrandBadge.Parent as UIElement)<=System.Windows.Controls.Panel.GetZIndex(MainMenuBar.Parent as UIElement))
                throw new InvalidOperationException("The top menu must stay right-to-left in its compact branded lane below the window controls and logo.");
            if(HeaderLayout.FlowDirection!=FlowDirection.LeftToRight||HeaderLayout.ColumnDefinitions.Count!=3||
                HeaderLayout.ColumnDefinitions[0].Width.GridUnitType!=GridUnitType.Auto||HeaderLayout.ColumnDefinitions[1].Width.GridUnitType!=GridUnitType.Star||HeaderLayout.ColumnDefinitions[2].Width.GridUnitType!=GridUnitType.Auto||
                System.Windows.Controls.Grid.GetColumn(WindowCommands)!=0||System.Windows.Controls.Grid.GetColumn(MainMenuBar.Parent as UIElement)!=1||System.Windows.Controls.Grid.GetColumn(BrandBadge)!=2)
                throw new InvalidOperationException("The branded header must reserve separate control and logo columns around a responsive menu lane.");
            if(!(SaveDraftButton.Content is System.Windows.Controls.Image)||!(PrintButton.Content is System.Windows.Controls.Image)||!(PrintManagementButton.Content is System.Windows.Controls.Image)||!(RefreshInvoiceButton.Content is System.Windows.Controls.Image)||!(ReturnInvoiceToDraftButton.Content is System.Windows.Controls.Image)||!(DeleteInvoiceButton.Content is System.Windows.Controls.Image))throw new InvalidOperationException("Primary invoice actions are not icon buttons with accessible tooltip labels.");
            var invoiceActionBarPanel=InvoiceActionBar.Child as System.Windows.Controls.DockPanel;
            var invoiceActionButtons=invoiceActionBarPanel?.Children.OfType<System.Windows.Controls.WrapPanel>().SingleOrDefault();
            var invoiceMessageButtonContent=InvoiceMessageButton.Content as System.Windows.Controls.StackPanel;
            var invoiceMessageLabel=invoiceMessageButtonContent?.Children.OfType<System.Windows.Controls.TextBlock>().SingleOrDefault();
            if(invoiceActionButtons?.FlowDirection!=FlowDirection.RightToLeft || InvoiceMessageButton.FlowDirection!=FlowDirection.RightToLeft ||
                invoiceMessageButtonContent?.FlowDirection!=FlowDirection.RightToLeft || invoiceMessageButtonContent?.Children.OfType<System.Windows.Controls.Image>().Count()!=1 ||
                invoiceMessageLabel?.TextAlignment!=TextAlignment.Right || InvoiceMessageButton.HorizontalContentAlignment!=HorizontalAlignment.Center)
                throw new InvalidOperationException("The pinned invoice-action strip or its icon-and-text message button does not lay out in the correct RTL order.");
            if(InvoiceActionBar.Visibility!=Visibility.Collapsed || !ReferenceEquals(InvoiceScroll.Parent,InvoiceActionBar.Parent) ||
                System.Windows.Controls.Grid.GetRow(InvoiceScroll)!=0 || System.Windows.Controls.Grid.GetRow(InvoiceActionBar)!=1)
                throw new InvalidOperationException("The pinned invoice action bar is not hidden on the dashboard or placed outside the invoice scroll area.");
            var currencyHeader=System.Windows.Media.VisualTreeHelper.GetParent(CurrencyButton) as System.Windows.Controls.Grid;
            if(currencyHeader==null || System.Windows.Controls.Grid.GetColumn(CurrencyButton)!=1 || currencyHeader.ColumnDefinitions.Count!=3 ||
                currencyHeader.ColumnDefinitions[0].Width.GridUnitType!=GridUnitType.Star || currencyHeader.ColumnDefinitions[2].Width.GridUnitType!=GridUnitType.Star ||
                Math.Abs(currencyHeader.ColumnDefinitions[0].Width.Value-currencyHeader.ColumnDefinitions[2].Width.Value)>0.001 ||
                currencyHeader.ColumnDefinitions[1].Width.GridUnitType!=GridUnitType.Auto || CurrencyButton.HorizontalAlignment!=HorizontalAlignment.Center ||
                string.IsNullOrWhiteSpace(System.Windows.Automation.AutomationProperties.GetName(CurrencyButton)))
                throw new InvalidOperationException("The single accessible currency control is not centered in the invoice header.");
            DependencyObject currencyAncestor=CurrencyButton;
            while(currencyAncestor!=null && !ReferenceEquals(currencyAncestor,InvoiceActionBar))currencyAncestor=System.Windows.Media.VisualTreeHelper.GetParent(currencyAncestor);
            if(ReferenceEquals(currencyAncestor,InvoiceActionBar))throw new InvalidOperationException("The invoice currency control is still inside the bottom action bar.");
            NavigationScroll.ScrollToBottom();Pump();
            var menuTop=NavigationScroll.PointToScreen(new Point(0,0));var logoBottom=BrandBadge.PointToScreen(new Point(0,BrandBadge.ActualHeight));
            if(menuTop.Y<logoBottom.Y+3)throw new InvalidOperationException("Scrolling navigation can move controls under the brand badge.");NavigationScroll.ScrollToTop();Pump();
            var buy=new Invoice {InvoiceNumber="DASH-PURCHASE",CustomerName="فروشندهٔ آزمایشی",Status="صادرشده"};buy.Options.Kind="purchase";
            buy.Lines.Add(new InvoiceLine {ProductName="تامسون ممتاز",BasketName="سبد آزمایشی",BasketCount=10,TarePerBasket=.5m,GrossWeight=105.25m,Price=1000m});buy.Payments.Add(new Payment {Amount=20000m});buy.Payments.Add(new Payment {Method="چک",Amount=40000m,ChequeNumber="DASH-001",DueDate=DateTime.Today.AddDays(10)});Database.SaveInvoice(buy);
            var sell=new Invoice {InvoiceNumber="DASH-SALE",CustomerName="خریدار آزمایشی",Status="صادرشده",ManualNetAmount=20000m};sell.Options.Kind="sale";sell.Lines.Add(new InvoiceLine {ProductName="پرتقال ممتاز",GrossWeight=10m,Price=2000m});sell.Payments.Add(new Payment {Amount=25000m});Database.SaveInvoice(sell);
            var draft=new Invoice {InvoiceNumber="DASH-DRAFT",CustomerName="پیش‌نویس آزمایشی"};draft.Options.Kind="purchase";draft.Lines.Add(new InvoiceLine {ProductName="پیش‌نویس",GrossWeight=500m,Price=500m});Database.SaveInvoice(draft);
            var rial=new Invoice {InvoiceNumber="DASH-RIAL",CustomerName="واحد پول آزمایشی",Status="صادرشده"};rial.Options.Kind="purchase";rial.Options.Currency="ریال";rial.Lines.Add(new InvoiceLine {ProductName="ریال",GrossWeight=200m,Price=10000m});rial.Payments.Add(new Payment {Method="چک",Amount=40000m,ChequeNumber="DASH-002",DueDate=DateTime.Today.AddDays(10),ConfirmationState="pending"});Database.SaveInvoice(rial);
            var snapshot=OperationalLedger.Read(true,true);var subset=new OperationalSnapshot();subset.Invoices.AddRange(snapshot.Invoices.Where(i=>new[]{buy.Uid,sell.Uid,draft.Uid,rial.Uid}.Contains(i.Uid)));subset.ProductLines.AddRange(snapshot.ProductLines.Where(line=>new[]{buy.Uid,sell.Uid,draft.Uid,rial.Uid}.Contains(line.InvoiceUid)));foreach(var volume in snapshot.Volumes)if(subset.Invoices.Any(i=>i.Uid==volume.Value.InvoiceUid))subset.Volumes.Add(volume.Key,volume.Value);
            var metrics=DashboardData.Build(subset,"تومان",null,null);
            if(metrics.Purchases!=2100250m||metrics.Paid!=20000m||metrics.Sales!=20000m||metrics.Received!=25000m||metrics.NetPurchased!=300.25m||metrics.GrossPurchased!=305.25m||metrics.Baskets!=10||metrics.Payables!=2085250m||metrics.Receivables!=0||metrics.DraftCount!=1||metrics.Pending.Rows.Count!=2||metrics.Trend.Rows.Count!=12)throw new InvalidOperationException("Dashboard split base-Rial amounts by display label, counted pending amounts as paid, misclassified an overpaid sale as a receivable, or mixed drafts and periods.");
            if(metrics.ChequeEntries.Count!=2||metrics.ChequeEntries.Any(entry=>entry.Amount!=40000m||entry.Currency!="ریال")||metrics.ChequeEntries.Select(entry=>entry.DocumentNumber).Distinct().Count()!=2)throw new InvalidOperationException("Dashboard cheque register split source documents by their display labels or treated a pending amount as a confirmed settlement.");
            var product=metrics.ProductChoices.Single(choice=>choice.ProductName=="تامسون ممتاز");metrics.SelectProduct(product.Key);
            if(metrics.SelectedGrossPurchased!=105.25m||metrics.SelectedWeightBeforeLossPurchased!=100.25m||metrics.SelectedPurchasedLoss!=0m||
                metrics.SelectedNetPurchased!=100.25m||metrics.SelectedGrossSold!=0m||metrics.Products.Rows.Count==0||
                (decimal)metrics.Products.Rows[0]["وزن ناخالص خرید (کیلوگرم)"]!=105.25m||
                (decimal)metrics.Products.Rows[0]["وزن پیش از افت خرید (کیلوگرم)"]!=100.25m)
                throw new InvalidOperationException("Dashboard product selection did not report gross, pre-loss, loss and net weights separately for purchase rows.");
            DataTable purchaseVolumes=BuildProductVolumeTable(subset);
            DataRow purchaseVolume=purchaseVolumes.Rows.Cast<DataRow>().Single(row=>
                Convert.ToString(row["محصول"])=="تامسون ممتاز" && Convert.ToString(row["سبد"])=="سبد آزمایشی");
            if((decimal)purchaseVolume["وزن پیش از افت (کیلوگرم)"]!=100.25m ||
                (decimal)purchaseVolume["وزن ناخالص ثبت‌شده (کیلوگرم)"]!=105.25m ||
                (decimal)purchaseVolume["افت محاسبه‌شده (کیلوگرم)"]!=0m ||
                (decimal)purchaseVolume["وزن خالص (کیلوگرم)"]!=100.25m)
                throw new InvalidOperationException("The purchase product-volume ledger did not keep gross, pre-loss, computed loss and net weights separate.");
            var saleProduct=metrics.ProductChoices.Single(choice=>choice.ProductName=="پرتقال ممتاز");metrics.SelectProduct(saleProduct.Key);
            if(metrics.SelectedGrossSold!=10m||metrics.SelectedWeightBeforeLossSold!=10m||metrics.SelectedSoldLoss!=0m||
                metrics.SelectedNetSold!=10m||metrics.SelectedGrossPurchased!=0m||metrics.SelectedAverageSalePrice!=2000m)
                throw new InvalidOperationException("Dashboard product selection did not keep gross, pre-loss, loss and net sale weights separate or miscalculated its weighted price.");
            var archive=Database.LoadInvoices().Rows.Cast<DataRow>().Single(r=>Convert.ToString(r["شناسه یکتا"])==buy.Uid);if((decimal)archive["پرداخت"]!=20000m)throw new InvalidOperationException("Archive still counts unconfirmed cheque as paid.");
            dashboardPeriod.SelectedIndex=2;dashboardLoading=RefreshDashboard();WaitForImport(()=>dashboardLoading.IsCompleted);if(dashboardData==null)throw new InvalidOperationException("Dashboard refresh failed.");
            string displayUnit=Convert.ToString(dashboardCurrency.SelectedItem);
            decimal rialPerDisplayUnit=CurrencyDisplayService.RialPerUnit(CurrencyDisplayService.LoadRates(),displayUnit);
            if(dashboardChequeEntries.Count!=2||dashboardChequeEntries.Any(entry=>entry.Currency!=displayUnit||entry.DisplayAmount!=CurrencyDisplayService.FromRial(entry.Amount,rialPerDisplayUnit)))throw new InvalidOperationException("Cheque rows with different legacy document labels were not converted to the same selected display unit without changing their stored Rial amounts.");
            dashboardChequeSearch.Text="DASH-001";if(dashboardChequeGrid.Items.Count!=1||!((dashboardChequeGrid.Items[0] as ChequeRegisterEntry)?.ChequeNumber=="DASH-001"))throw new InvalidOperationException("Cheque-register search did not find the cheque number.");
            dashboardChequeState.SelectedItem="در انتظار";if(dashboardChequeGrid.Items.Count!=1)throw new InvalidOperationException("Cheque-register confirmation-state filter hid a pending cheque.");
            dashboardChequeBank.SelectedItem="بدون نام بانک";if(dashboardChequeGrid.Items.Count!=1)throw new InvalidOperationException("Cheque-register bank filter did not include the cheque with an unrecorded bank.");
            dashboardChequeDirection.SelectedItem="دریافتی";if(dashboardChequeGrid.Items.Count!=0)throw new InvalidOperationException("Cheque-register direction filter included an outgoing purchase cheque.");
            dashboardChequeDirection.SelectedItem="پرداختی";dashboardChequeDueRange.SelectedItem="۷ روز آینده · در انتظار";if(dashboardChequeGrid.Items.Count!=0)throw new InvalidOperationException("Cheque-register due-window filter ignored the recorded cheque due date.");
            dashboardChequeResetButton.RaiseEvent(new RoutedEventArgs(System.Windows.Controls.Primitives.ButtonBase.ClickEvent));if(dashboardChequeGrid.Items.Count==0||dashboardChequeSearch.Text!="")throw new InvalidOperationException("Cheque-register reset did not restore the complete filtered list.");
            ShowSettingsHub(3);InlineClose_Click(this,new RoutedEventArgs());if(!dashboardActive)throw new InvalidOperationException("Closing a dashboard tool did not return to the dashboard.");
            bool hasSecondDisplay=FindSecondaryDisplay()!=null;
            StatisticsDashboardButton.RaiseEvent(new RoutedEventArgs(System.Windows.Controls.Primitives.ButtonBase.ClickEvent));Pump();
            if(hasSecondDisplay)
            {
                if(statisticsDashboardWindow==null||!statisticsDashboardWindow.IsVisible||statisticsDashboardView==null||statisticsDashboardView.IsDevelopmentFallback||!statisticsDashboardView.HasReadableTypography||
                    !statisticsDashboardView.DisplayNoticeText.Contains("روی نمایشگر دوم باز شد")||InlinePanel.Visibility==Visibility.Visible||
                    Application.Current.Windows.Cast<Window>().Count(window=>window.IsVisible)!=2)
                    throw new InvalidOperationException("The statistics dashboard did not open on the connected second display.");
                statisticsDashboardWindow.Close();Pump();
            }
            else
            {
                if(InlinePanel.Visibility!=Visibility.Visible||InlineTitle.Text!="میزکار آماری"||InlineContent.Content==null||
                    Application.Current.Windows.Cast<Window>().Count(window=>window.IsVisible)!=1||
                    statisticsDashboardView==null||!statisticsDashboardView.IsDevelopmentFallback||!statisticsDashboardView.HasReadableTypography||
                    !statisticsDashboardView.DisplayNoticeText.Contains("نمایشگر دوم متصل نیست"))
                    throw new InvalidOperationException("Without a second display, the development dashboard preview and notice did not open in the main window.");
                InlineClose_Click(this,new RoutedEventArgs());Pump();
            }
            if(!dashboardActive||statisticsDashboardView!=null)throw new InvalidOperationException("Closing the statistics dashboard did not restore the main dashboard.");
            RunPaymentTemplateSmoke();
            invoice=null;if(!TryNewInvoice("purchase"))throw new InvalidOperationException("New purchase route was cancelled.");ShowInvoiceEditor();Pump();if(dashboardActive||InvoiceScroll.Visibility!=Visibility.Visible||invoice.Options.Kind!="purchase")throw new InvalidOperationException("Invoice registration route failed.");if(InvoiceActionBar.Visibility!=Visibility.Visible)throw new InvalidOperationException("The pinned invoice actions did not follow the active invoice workspace.");
            PaymentsExpander.IsExpanded=true;Pump();if(InvoiceRowsCard.Visibility!=Visibility.Visible)throw new InvalidOperationException("Opening payments hid invoice lines.");PaymentsExpander.IsExpanded=false;
            OpenQuick("basket");ShowDashboard();if(QuickPanel.Visibility!=Visibility.Collapsed)throw new InvalidOperationException("Quick editor remained over the dashboard.");ShowInvoiceEditor();
            RunInvoiceActionsSmoke();
        }

        private static void RunIranianPlateControlSmoke()
        {
            var plate = new IranianPlateControl { Plate = "12 ب 345 67" };
            var shell = plate.Content as Border;
            var row = shell?.Child as StackPanel;
            var firstSection = row?.Children.Count == 4 ? row.Children[0] as Border : null;
            var middleSection = row?.Children.Count == 4 ? row.Children[2] as Border : null;
            var iranSection = row?.Children.Count == 4 ? row.Children[3] as Border : null;
            var iranContent = iranSection?.Child as StackPanel;
            var iranLabel = iranContent?.Children.OfType<TextBlock>().SingleOrDefault();
            var lastSection = iranContent?.Children.OfType<Border>().SingleOrDefault();
            if (row == null || row.FlowDirection != FlowDirection.LeftToRight || row.Children.Count != 4 ||
                !ReferenceEquals(firstSection?.Child, plate.FirstDigitsBox) ||
                !ReferenceEquals(row.Children[1], plate.LetterPicker) ||
                !ReferenceEquals(middleSection?.Child, plate.MiddleDigitsBox) ||
                !ReferenceEquals(lastSection?.Child, plate.LastDigitsBox) ||
                !string.Equals(iranLabel?.Text, "ایران", StringComparison.Ordinal) ||
                !string.Equals(plate.FirstDigitsBox.Text, "۱۲", StringComparison.Ordinal) ||
                !string.Equals(Convert.ToString(plate.LetterPicker.SelectedItem), "ب", StringComparison.Ordinal) ||
                !string.Equals(plate.MiddleDigitsBox.Text, "۳۴۵", StringComparison.Ordinal) ||
                !string.Equals(plate.LastDigitsBox.Text, "۶۷", StringComparison.Ordinal) ||
                !plate.LetterPicker.Items.Cast<object>().OfType<string>().Contains("ب") ||
                !NumericSpinner.GetIsEnabled(plate.FirstDigitsBox) || !NumericSpinner.GetIsEnabled(plate.MiddleDigitsBox) ||
                !NumericSpinner.GetIsEnabled(plate.LastDigitsBox) ||
                NumericSpinner.GetMinimumIntegerDigits(plate.FirstDigitsBox) != 2 ||
                NumericSpinner.GetMinimumIntegerDigits(plate.MiddleDigitsBox) != 3 ||
                NumericSpinner.GetMinimumIntegerDigits(plate.LastDigitsBox) != 2)
                throw new InvalidOperationException("Iranian plate editor must show, from left to right, two digits, a Persian-letter list, three digits, and Iran above the final two-digit field.");

            NumericSpinner.StepBy(plate.FirstDigitsBox, 1);
            if (!string.Equals(plate.FirstDigitsBox.Text, "۱۳", StringComparison.Ordinal) ||
                !string.Equals(plate.Plate, "13 ب 345 67", StringComparison.Ordinal))
                throw new InvalidOperationException("Plate digit steppers must increment the fixed-width two-digit segment and keep the canonical plate binding in sync.");
        }

        private void RunInvoiceActionsSmoke()
        {
            var saved = new Invoice { InvoiceNumber = "ACTION-REFRESH-DELETE", CustomerName = "حساب آزمون عملیات", Status = "پیش‌نویس" };
            saved.Options.Kind = "purchase";
            saved.Lines.Add(new InvoiceLine { ProductName = "قلم آزمون", GrossWeight = 2m, Price = 10m });
            Database.SaveInvoice(saved);
            LoadDraft(saved);
            if (!InvoiceMessageButton.IsEnabled || !InvoiceMessageMenuItem.IsEnabled)
                throw new InvalidOperationException("Invoice messaging is not available while a draft is being registered.");
            AuthenticatedUserSession communicationAccessSession = UserSecurityService.CurrentSession;
            try
            {
                UserSecurityService.ClearSession();
                SetEditorState();
                if (InvoiceMessageButton.IsEnabled || InvoiceMessageMenuItem.IsEnabled)
                    throw new InvalidOperationException("Invoice messaging remained enabled without the invoice-view permission.");
            }
            finally
            {
                if (communicationAccessSession != null) UserSecurityService.ActivateSession(communicationAccessSession);
                else UserSecurityService.ClearSession();
            }
            SetEditorState();
            InvoiceMessageButton.RaiseEvent(new RoutedEventArgs(System.Windows.Controls.Primitives.ButtonBase.ClickEvent));
            Pump();
            var draftCommunicationPanel = InlineContent.Content as DockPanel;
            var draftCommunicationScroll = draftCommunicationPanel?.Children.OfType<ScrollViewer>().SingleOrDefault();
            var draftCommunicationFields = draftCommunicationScroll?.Content as StackPanel;
            var draftCommunicationCard = draftCommunicationFields?.Children.OfType<Border>().SingleOrDefault();
            var draftCommunicationText = draftCommunicationCard?.Child as TextBox;
            var draftCommunicationHeader = draftCommunicationPanel?.Children.OfType<Border>().FirstOrDefault();
            var draftCommunicationContext = (draftCommunicationHeader?.Child as StackPanel)?.Children.OfType<TextBlock>().ElementAtOrDefault(1);
            if (InlinePanel.Visibility != Visibility.Visible || draftCommunicationPanel == null || draftCommunicationText == null ||
                draftCommunicationText.FlowDirection != FlowDirection.RightToLeft ||
                !draftCommunicationText.Text.StartsWith("پیش‌نویس ·", StringComparison.Ordinal) ||
                draftCommunicationContext == null || !draftCommunicationContext.Text.Contains("پیش‌نویسِ در حال ثبت") ||
                !draftCommunicationContext.Text.Contains("خرید و پرداخت به فروشنده"))
                throw new InvalidOperationException("The draft-stage communication action did not open a right-to-left purchase composer with an explicit draft warning and tab context.");
            InlineClose_Click(this, new RoutedEventArgs());

            var originalCustomerItemsSource = CustomerCombo.ItemsSource;
            var dispatchCustomer = new Customer { Id = 0, Code = "COMMUNICATION-SMOKE", Name = "طرف حساب آزمون پیام", Phone = "09121234567" };
            var dispatchDraft = new Invoice
            {
                InvoiceNumber = "COMMUNICATION-DRAFT-DISPATCH",
                CustomerName = dispatchCustomer.Name,
                Status = "پیش‌نویس",
                ManualNetAmount = 150000m
            };
            dispatchDraft.Options.Kind = "sale";
            dispatchDraft.Options.SaleMode = "settlement";
            dispatchDraft.Options.VehiclePlate = "12 ب 345 67";
            dispatchDraft.Options.DriverPhone = "09129876543";
            dispatchDraft.Lines.Add(new InvoiceLine { ProductName = "بار آزمایشی", GrossWeight = 20m, BasketCount = 2, TarePerBasket = 0.5m, Price = 5000m });
            var dispatchWithoutPlate = new Invoice { InvoiceNumber = "COMMUNICATION-DRAFT-NO-PLATE", Status = "پیش‌نویس" };
            dispatchWithoutPlate.Options.Kind = "sale";
            string dispatchWithoutPlateSummary = InvoiceCommunicationService.BuildSaleDispatchSummary(dispatchWithoutPlate);
            if (!dispatchWithoutPlateSummary.Contains("پلاک خودرو: ثبت نشده"))
                throw new InvalidOperationException("Freight dispatch summary did not explicitly mark a missing vehicle plate.");
            var settlementMessagePanel = (DockPanel)BuildInvoiceCommunicationPanel(dispatchDraft);
            var settlementMessageHeader = settlementMessagePanel.Children.OfType<Border>().First();
            var settlementMessageHeaderContent = (StackPanel)settlementMessageHeader.Child;
            var settlementMessageTitle = settlementMessageHeaderContent.Children.OfType<TextBlock>().First();
            var settlementMessageContext = settlementMessageHeaderContent.Children.OfType<TextBlock>().ElementAt(1);
            var purchaseMessageSurface = (draftCommunicationHeader.Background as SolidColorBrush)?.Color;
            var settlementMessageSurface = (settlementMessageHeader.Background as SolidColorBrush)?.Color;
            if (!settlementMessageTitle.Text.Contains("فروش با صافی") || !settlementMessageContext.Text.Contains("حالت فروش با صافی") ||
                purchaseMessageSurface == settlementMessageSurface)
                throw new InvalidOperationException("Sale-with-settlement messaging did not receive a distinct tab context and layout from purchase messaging.");
            try
            {
                LoadDraft(dispatchDraft);
                CustomerCombo.ItemsSource = new[] { dispatchCustomer };
                CustomerCombo.SelectedItem = dispatchCustomer;
                SetEditorState();
                if (!InvoiceMessageButton.IsEnabled || !SendToFreightSellerButton.IsEnabled)
                    throw new InvalidOperationException("Sale communication actions were not available during draft registration.");
                AuthenticatedUserSession freightAccessSession = UserSecurityService.CurrentSession;
                try
                {
                    UserSecurityService.ClearSession();
                    SetEditorState();
                    if (InvoiceMessageButton.IsEnabled || SendToFreightSellerButton.IsEnabled)
                        throw new InvalidOperationException("Draft invoice messaging remained enabled without invoice-view permission.");
                }
                finally
                {
                    if (freightAccessSession != null) UserSecurityService.ActivateSession(freightAccessSession);
                    else UserSecurityService.ClearSession();
                }
                SetEditorState();
                SendToFreightSeller_Click(this, new RoutedEventArgs());
                Pump();
                var dispatchPanel = InlineContent.Content as DockPanel;
                var dispatchScroll = dispatchPanel?.Children.OfType<ScrollViewer>().SingleOrDefault();
                var dispatchFields = dispatchScroll?.Content as StackPanel;
                var dispatchCard = dispatchFields?.Children.OfType<Border>().SingleOrDefault();
                var dispatchText = dispatchCard?.Child as TextBox;
                var dispatchHeader = dispatchPanel?.Children.OfType<Border>().FirstOrDefault();
                var dispatchHeading = (dispatchHeader?.Child as StackPanel)?.Children.OfType<TextBlock>().FirstOrDefault();
                if (InlinePanel.Visibility != Visibility.Visible || dispatchText == null || !dispatchText.IsReadOnly ||
                    dispatchText.FlowDirection != FlowDirection.RightToLeft ||
                    !dispatchText.Text.Contains("COMMUNICATION-DRAFT-DISPATCH") ||
                    !dispatchText.Text.Contains("پلاک خودرو: ۱۲ ب ۳۴۵ ۶۷") ||
                    !dispatchText.Text.Contains("09129876543") || dispatchHeading == null ||
                    !dispatchHeading.Text.Contains("خلاصهٔ بار"))
                    throw new InvalidOperationException("Draft freight dispatch did not open its read-only, RTL, draft-specific preview.");
                InlineClose_Click(this, new RoutedEventArgs());
            }
            finally
            {
                if (InlinePanel.Visibility == Visibility.Visible) InlineClose_Click(this, new RoutedEventArgs());
                CustomerCombo.ItemsSource = originalCustomerItemsSource;
                LoadDraft(saved);
            }
            decimal savedPrice = invoice.Lines[0].Price;
            invoice.Lines[0].Price = 999m;

            Action chooseNotice = () => Dispatcher.BeginInvoke(new Action(() =>
            {
                if (NoticeLayer.Visibility != Visibility.Visible || NoticeButtons.Children.Count < 2)
                    throw new InvalidOperationException("Invoice-action confirmation did not appear.");
                ((System.Windows.Controls.Button)NoticeButtons.Children[0]).RaiseEvent(
                    new RoutedEventArgs(System.Windows.Controls.Primitives.ButtonBase.ClickEvent));
            }));
            chooseNotice();
            RefreshInvoice_Click(this, new RoutedEventArgs());
            if (invoice.Lines[0].Price != savedPrice)
                throw new InvalidOperationException("Confirmed invoice refresh did not discard unsaved edits and reload the stored draft.");

            invoice.Lines[0].Price = 777m;
            Dispatcher.BeginInvoke(new Action(() =>
            {
                if (NoticeLayer.Visibility != Visibility.Visible || NoticeButtons.Children.Count < 2)
                    throw new InvalidOperationException("Invoice refresh confirmation did not appear for the decline test.");
                ((System.Windows.Controls.Button)NoticeButtons.Children[1]).RaiseEvent(
                    new RoutedEventArgs(System.Windows.Controls.Primitives.ButtonBase.ClickEvent));
            }));
            RefreshInvoice_Click(this, new RoutedEventArgs());
            if (invoice.Lines[0].Price != 777m)
                throw new InvalidOperationException("Declining invoice refresh discarded the current edits.");

            string uid = invoice.Uid;
            chooseNotice();
            DeleteInvoice_Click(this, new RoutedEventArgs());
            if (Database.LoadInvoiceByUid(uid) != null || invoice.Uid == uid)
                throw new InvalidOperationException("Confirmed draft deletion did not remove the saved invoice and reset the editor.");
        }

        private void RunPaymentTemplateSmoke()
        {
            string currency=NewPolicy("purchase").Currency;
            string templateKey=PaymentTemplateService.StorageSettingKey("purchase",currency);
            string autoKey=PaymentTemplateService.AutoApplySettingKey("purchase",currency);
            string oldTemplate=Database.GetSetting(templateKey,"");
            string oldAuto=Database.GetSetting(autoKey,"False");
            try
            {
                var planned=new Payment {Method="چک",Amount=1250m,Bank="ملت",Notes="قسط نخست",ChequeNumber="OLD-CHEQUE",TrackingCode="OLD-TRACK",DueDate=DateTime.Today.AddDays(7),PaymentDate=DateTime.Today,IsConfirmed=true};
                PaymentTemplateService.Save(new[]{planned},DateTime.Today,"purchase",currency);
                Database.SetSetting(autoKey,"True");
                invoice=null;NewInvoice("purchase");
                if(invoice.Payments.Count!=1)throw new InvalidOperationException("A matching auto-apply payment plan was not added to the new draft.");
                var created=invoice.Payments[0];
                if(created.ConfirmationState!="pending"||created.IsConfirmed||created.PaymentDate.HasValue||!string.IsNullOrWhiteSpace(created.ChequeNumber)||!string.IsNullOrWhiteSpace(created.TrackingCode)||created.HasReceiptEvidence||created.EvidenceKey==planned.EvidenceKey||created.Amount!=1250m||created.DueDate!=invoice.IssueDate.Date.AddDays(7)||invoice.Paid!=0m)
                    throw new InvalidOperationException("A payment plan copied real settlement evidence or affected the paid balance.");
                bool missingChequeNumberRejected=false;
                try{created.Validate();}catch(ArgumentException ex){missingChequeNumberRejected=ex.Message.Contains("شماره");}
                if(!missingChequeNumberRejected)throw new InvalidOperationException("A pending cheque copied from a payment template was allowed without a fresh cheque number.");
                created.ChequeNumber="AUTO-TEMPLATE-001";
                created.Validate();
            }
            finally
            {
                Database.SetSetting(templateKey,oldTemplate);
                Database.SetSetting(autoKey,oldAuto);
                invoice=null;
            }
        }
    }
}
