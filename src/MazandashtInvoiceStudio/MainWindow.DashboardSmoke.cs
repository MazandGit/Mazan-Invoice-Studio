using System;
using System.Data;
using System.Linq;
using System.Windows;
using MazandashtInvoiceStudio.Models;
using MazandashtInvoiceStudio.Services;
namespace MazandashtInvoiceStudio
{
    public partial class MainWindow
    {
        internal void RunDashboardSmoke()
        {
            WaitForImport(()=>dashboardLoading.IsCompleted&&dashboardFeedsLoading.IsCompleted);Pump();
            var controlSections=ControlFields.Children.OfType<System.Windows.Controls.Border>().ToArray();
            var controlHeader=controlSections.FirstOrDefault()?.Child as System.Windows.Controls.DockPanel;
            bool controlIconPresent=controlHeader!=null&&controlHeader.Children.OfType<System.Windows.Controls.Border>()
                .Any(plate=>plate.Child is System.Windows.Controls.Image image&&image.Source!=null);
            if(!ReferenceEquals(InvoiceControls.Child,ControlFields)||InvoiceControls.Child is System.Windows.Controls.ScrollViewer||
                controlSections.Length!=4||!controlIconPresent||CargoFilterChoice==null||BasketFilterChoice==null||PanelLossBox==null||PanelPriceBox==null||
                PanelTareText==null||FinanceInvoiceButton==null||RoundingCombo==null||RoundingDirectionCombo==null||
                ExtraCostBox==null||SaleModeChoice==null)
                throw new InvalidOperationException("The right invoice-controls panel must remain non-scrollable with its header icon and all existing control sections.");
            if(!dashboardActive||DashboardScroll.Visibility!=Visibility.Visible||InvoiceScroll.Visibility!=Visibility.Collapsed||InvoiceControls.Visibility!=Visibility.Collapsed)throw new InvalidOperationException("Startup is not the independent dashboard.");
            if(dashboardCharts==null||dashboardCharts.Children.Count!=4||dashboardSlides.Count<2||dashboardSlideTimer==null||dashboardWeatherStatus==null||dashboardNewsStatus==null||dashboardPending.RowStyle!=(Style)FindResource("PendingListRowStyle")||dashboardAlertBanner==null||dashboardAlertText==null||dashboardManagementSummaryButton==null||dashboardSettingsButton==null)throw new InvalidOperationException("Dashboard analytics, alerts, settings actions, rotating slides, feed widgets, or pending-row contrast are missing.");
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
            var commandOrigin=WindowCommands.PointToScreen(new Point(0,0));var commandFar=WindowCommands.PointToScreen(new Point(WindowCommands.ActualWidth,0));var frameRight=PointToScreen(new Point(ActualWidth,0)).X;
            double railLeft=Math.Min(railPoint.X,railOther.X);double railRight=Math.Max(railPoint.X,railOther.X);
            bool overlapsNavigationRail=commandOrigin.X<railRight-3&&commandFar.X>railLeft+3;
            if(NavigationRail.ActualWidth<68||NavigationRail.ActualWidth>76||BrandBadge.ActualWidth!=96||BrandBadge.ActualHeight!=96||Math.Abs(badge.X-Math.Max(railPoint.X,railOther.X))>3)throw new InvalidOperationException("The left navigation rail is not compact or the brand badge is not centered across its workspace boundary.");
            if(WindowCommands.HorizontalAlignment!=HorizontalAlignment.Right||commandOrigin.X<frameRight-460||commandFar.X>frameRight-55||WindowCommands.Margin.Right<NavigationRail.ActualWidth||overlapsNavigationRail||WindowCommands.ActualHeight>60||SecondMonitorDashboardButton.ToolTip==null||MinimizeWindowButton.ToolTip==null||CloseWindowButton.ToolTip==null)throw new InvalidOperationException("Window and second-display controls are not visible at the upper-right frame or overlap the navigation rail.");
            if(!(SaveDraftButton.Content is System.Windows.Controls.Image)||!(PrintButton.Content is System.Windows.Controls.Image)||!(PrintManagementButton.Content is System.Windows.Controls.Image)||!(RefreshInvoiceButton.Content is System.Windows.Controls.Image)||!(DeleteInvoiceButton.Content is System.Windows.Controls.Image))throw new InvalidOperationException("Primary invoice actions are not icon buttons with accessible tooltip labels.");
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
            var sell=new Invoice {InvoiceNumber="DASH-SALE",CustomerName="خریدار آزمایشی",Status="صادرشده"};sell.Lines.Add(new InvoiceLine {ProductName="پرتقال ممتاز",BasketName="سبد فروش آزمایشی",BasketCount=2,TarePerBasket=.5m,GrossWeight=10m,Price=2000m});sell.Payments.Add(new Payment {Amount=25000m});Database.SaveInvoice(sell);
            var draft=new Invoice {InvoiceNumber="DASH-DRAFT",CustomerName="پیش‌نویس آزمایشی"};draft.Options.Kind="purchase";draft.Lines.Add(new InvoiceLine {ProductName="پیش‌نویس",GrossWeight=500m,Price=500m});Database.SaveInvoice(draft);
            var rial=new Invoice {InvoiceNumber="DASH-RIAL",CustomerName="واحد پول آزمایشی",Status="صادرشده"};rial.Options.Kind="purchase";rial.Options.Currency="ریال";rial.Lines.Add(new InvoiceLine {ProductName="ریال",GrossWeight=200m,Price=10000m});Database.SaveInvoice(rial);
            var snapshot=OperationalLedger.Read(true,true);var subset=new OperationalSnapshot();subset.Invoices.AddRange(snapshot.Invoices.Where(i=>new[]{buy.Uid,sell.Uid,draft.Uid,rial.Uid}.Contains(i.Uid)));foreach(var volume in snapshot.Volumes)if(subset.Invoices.Any(i=>i.Uid==volume.Value.InvoiceUid))subset.Volumes.Add(volume.Key,volume.Value);
            var metrics=DashboardData.Build(subset,"تومان",null,null);
            if(metrics.Purchases!=100250m||metrics.Paid!=20000m||metrics.Sales!=18000m||metrics.Received!=25000m||metrics.NetPurchased!=100.25m||metrics.GrossPurchased!=105.25m||metrics.Baskets!=10||metrics.NetSold!=9m||metrics.GrossSold!=10m||metrics.BasketsSold!=2||metrics.Products.Rows.Cast<DataRow>().Count()!=2||metrics.Products.Rows.Cast<DataRow>().Any(row=>Convert.ToString(row["جهت"])=="ورودی" && Convert.ToString(row["محصول"])=="تامسون ممتاز")==false||metrics.Products.Rows.Cast<DataRow>().Any(row=>Convert.ToString(row["جهت"])=="خروجی" && Convert.ToString(row["محصول"])=="پرتقال ممتاز")==false||metrics.Payables!=87250m||metrics.Receivables!=0||metrics.DraftCount!=1||metrics.Pending.Rows.Count!=1||metrics.PendingAmount!=40000m)throw new InvalidOperationException("Dashboard mixed billed inbound/outbound weight, pending payments, drafts, currencies or counterparty balances.");
            var alertMetrics=DashboardData.Build(subset,"تومان",null,null,10,30000m);
            if(alertMetrics.UpcomingDueCount!=1||alertMetrics.OverduePendingCount!=0||alertMetrics.HighValuePendingCount!=1)
                throw new InvalidOperationException("Dashboard alert thresholds did not identify a near-term due date and a high-value pending payment.");
            var archive=Database.LoadInvoices().Rows.Cast<DataRow>().Single(r=>Convert.ToString(r["شناسه یکتا"])==buy.Uid);if((decimal)archive["پرداخت"]!=20000m)throw new InvalidOperationException("Archive still counts unconfirmed cheque as paid.");
            dashboardPeriod.SelectedIndex=2;dashboardLoading=RefreshDashboard();WaitForImport(()=>dashboardLoading.IsCompleted);if(dashboardData==null)throw new InvalidOperationException("Dashboard refresh failed.");
            string[] dashboardMetricLabels=dashboardCards.Children.OfType<System.Windows.Controls.Border>()
                .Select(card=>(card.Child as System.Windows.Controls.StackPanel)?.Children.OfType<System.Windows.Controls.TextBlock>().FirstOrDefault()?.Text??"").ToArray();
            if(!dashboardMetricLabels.Contains("وزن خالص فاکتورشده · ورودی")||!dashboardMetricLabels.Contains("وزن خالص فاکتورشده · خروجی")||dashboardData.NetPurchased!=100.25m||dashboardData.NetSold!=9m)
                throw new InvalidOperationException("Dashboard did not expose both invoiced inbound and outbound net weights.");
            OpenDashboardManagementSummary();Pump();
            if(dashboardManagementChannelBox==null||dashboardManagementChannelBox.SelectedIndex!=-1||dashboardManagementRecipientBox==null||dashboardManagementSendButton==null||dashboardManagementSendButton.IsEnabled||dashboardManagementMessageBox==null||!dashboardManagementMessageBox.Text.Contains("خلاصهٔ مدیریتی"))
                throw new InvalidOperationException("Management summary did not require an explicit channel, recipient and send action.");
            var summaryMailSettings=new InvoiceCommunicationSettings {ChannelKey="email",LaunchUri="mailto:{{recipient_url}}?subject={{subject_url}}&body={{message_url}}"};
            string summaryMailUri=InvoiceCommunicationService.BuildLaunchUri(summaryMailSettings,"manager@example.com","خلاصهٔ داخلی",null,"گزارش مدیریتی");
            string decodedSummaryMailUri=Uri.UnescapeDataString(summaryMailUri);
            if(!InvoiceCommunicationService.IsAllowedLaunchUri(summaryMailUri)||!summaryMailUri.StartsWith("mailto:manager@example.com?subject=",StringComparison.OrdinalIgnoreCase)||!decodedSummaryMailUri.Contains("گزارش مدیریتی")||!decodedSummaryMailUri.Contains("خلاصهٔ داخلی"))
                throw new InvalidOperationException("Management summary did not preserve its explicit email subject, recipient and message in the launch URI.");
            dashboardManagementChannelBox.SelectedValue="telegram";Pump();
            if(dashboardManagementSendButton.IsEnabled)throw new InvalidOperationException("Management summary enabled Telegram before an explicit recipient was entered.");
            dashboardManagementRecipientBox.Text="SMOKE-RECIPIENT";Pump();
            if(!dashboardManagementSendButton.IsEnabled)throw new InvalidOperationException("Management summary did not enable its explicit send action after a channel and recipient were selected.");
            dashboardManagementRecipientBox.Clear();
            InlineClose_Click(this,new RoutedEventArgs());
            OpenDashboardSettings();Pump();
            if(!(InlineContent.Content is System.Windows.Controls.ScrollViewer settingsScroll)||!(settingsScroll.Content is System.Windows.Controls.StackPanel settingsContent)||settingsContent.Children.OfType<System.Windows.Controls.Border>().Count()!=3)
                throw new InvalidOperationException("Dashboard layout, defaults and alerts are not grouped as three settings sections.");
            InlineClose_Click(this,new RoutedEventArgs());
            ShowSettingsHub(3);InlineClose_Click(this,new RoutedEventArgs());if(!dashboardActive)throw new InvalidOperationException("Closing a dashboard tool did not return to the dashboard.");
            RunPaymentTemplateSmoke();
            invoice=null;if(!TryNewInvoice("purchase"))throw new InvalidOperationException("New purchase route was cancelled.");ShowInvoiceEditor();Pump();if(dashboardActive||InvoiceScroll.Visibility!=Visibility.Visible||invoice.Options.Kind!="purchase")throw new InvalidOperationException("Invoice registration route failed.");if(InvoiceActionBar.Visibility!=Visibility.Visible)throw new InvalidOperationException("The pinned invoice actions did not follow the active invoice workspace.");
            PaymentsExpander.IsExpanded=true;Pump();if(InvoiceRowsCard.Visibility!=Visibility.Visible)throw new InvalidOperationException("Opening payments hid invoice lines.");PaymentsExpander.IsExpanded=false;
            OpenQuick("basket");ShowDashboard();if(QuickPanel.Visibility!=Visibility.Collapsed)throw new InvalidOperationException("Quick editor remained over the dashboard.");ShowInvoiceEditor();
            RunInvoiceActionsSmoke();
        }

        private void RunInvoiceActionsSmoke()
        {
            var saved = new Invoice { InvoiceNumber = "ACTION-REFRESH-DELETE", CustomerName = "حساب آزمون عملیات", Status = "پیش‌نویس" };
            saved.Options.Kind = "purchase";
            saved.Lines.Add(new InvoiceLine { ProductName = "قلم آزمون", GrossWeight = 2m, Price = 10m });
            Database.SaveInvoice(saved);
            LoadDraft(saved);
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
