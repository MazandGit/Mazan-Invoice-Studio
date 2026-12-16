using System;
using System.Collections.Generic;
using System.Data;
using System.Globalization;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Media;
using System.Windows.Threading;
using MazandashtInvoiceStudio.Services;
namespace MazandashtInvoiceStudio
{
    public partial class MainWindow
    {
        private bool dashboardActive,returnToDashboard,dashboardClosed;
        private int dashboardGeneration,dashboardFeedGeneration;
        private Task dashboardLoading=Task.CompletedTask,dashboardFeedsLoading=Task.CompletedTask;
        private CancellationTokenSource dashboardFeedCancellation;
        private readonly System.Threading.SemaphoreSlim dashboardReadGate=new System.Threading.SemaphoreSlim(1,1);
        private ComboBox dashboardCurrency,dashboardPeriod;
        private Button dashboardManagementSummaryButton,dashboardSettingsButton,dashboardManagementSendButton;
        private ComboBox dashboardManagementChannelBox;
        private TextBox dashboardManagementRecipientBox,dashboardManagementMessageBox;
        private TextBlock dashboardMessage;
        private UniformGrid dashboardCards;
        private DataGrid dashboardRecent,dashboardDrafts,dashboardPending,dashboardProducts;
        private DashboardData dashboardData;
        private UniformGrid dashboardCharts,dashboardFeedsPanel;
        private Grid dashboardAnalyticsPanel;
        private Border dashboardAlertBanner,dashboardDraftsSection,dashboardRecentSection,dashboardProductsSection,dashboardPendingSection;
        private TextBlock dashboardAlertText;
        private TextBlock dashboardSlideTitle,dashboardSlideBody,dashboardSlideCountdown,dashboardWeatherSummary,dashboardWeatherStatus,dashboardNewsSummary,dashboardNewsStatus;
        private DispatcherTimer dashboardSlideTimer;
        private List<Tuple<string,string>> dashboardSlides=new List<Tuple<string,string>>();
        private int dashboardSlideIndex,dashboardSecondsToNextSlide=12;
        private void ShowDashboard()
        {
            CloseNavigation();if(InlinePanel.Visibility==Visibility.Visible)InlineClose_Click(this,new RoutedEventArgs());
            ShowDashboardCore();
        }
        private void ShowDashboardCore()
        {
            QuickPanel.Visibility=Visibility.Collapsed;
            EnsureDashboard();ApplyDashboardLayoutPreferences();dashboardActive=true;returnToDashboard=true;dashboardSlideTimer?.Start();
            InvoiceScroll.Visibility=Visibility.Collapsed;InvoiceControls.Visibility=Visibility.Collapsed;InvoiceWorkspace.Visibility=Visibility.Collapsed;InlinePanel.Visibility=Visibility.Collapsed;
            DashboardScroll.Visibility=Visibility.Visible;DashboardHost.Visibility=Visibility.Visible;PageCaption.Text="میزکار";RefreshBrand();
            if(IsLoaded){dashboardLoading=RefreshDashboard();dashboardFeedsLoading=RefreshDashboardFeedsAsync();}
        }
        private void ShowInvoiceEditor()
        {
            returnToDashboard=false;dashboardActive=false;dashboardSlideTimer?.Stop();CancelDashboardFeedRefresh();
            if(InlinePanel.Visibility==Visibility.Visible)InlineClose_Click(this,new RoutedEventArgs());
            RestoreWorkspaceRoute();
        }
        private void RestoreWorkspaceRoute()
        {
            if(returnToDashboard){ShowDashboardCore();return;}
            dashboardActive=false;DashboardScroll.Visibility=Visibility.Collapsed;DashboardHost.Visibility=Visibility.Collapsed;InlinePanel.Visibility=Visibility.Collapsed;
            InvoiceScroll.Visibility=Visibility.Visible;InvoiceWorkspace.Visibility=Visibility.Visible;InvoiceControls.Visibility=Visibility.Visible;
            PageCaption.Text=invoice?.Options.Kind=="sale"?"فروش":"خرید";RefreshBrand();
        }
        private void RefreshBrand()
        {BrandTitle.Text=Database.GetSetting("IssuerName","مازندشت");BrandSlogan.Text=Database.GetSetting("IssuerSlogan","دقت در وزن، شفافیت در حساب");}
        private void EnsureDashboard()
        {
            if(DashboardHost.Content!=null)return;
            var root=new StackPanel {Margin=new Thickness(18,10,18,24)};
            var title=new TextBlock {Text="میزکار",FontSize=27,FontWeight=FontWeights.Bold,Foreground=Brush("#173F33")};root.Children.Add(title);
            root.Children.Add(new TextBlock {Text="مرور فعالیت، پیگیری پرداخت و ادامهٔ اسناد",Foreground=Brush("#62766D"),Margin=new Thickness(0,4,0,14)});
            var tools=new WrapPanel();dashboardCurrency=Choice(new[]{"تومان","ریال"});dashboardPeriod=Choice(new[]{"امروز","ماه جاری","همهٔ تاریخ‌ها"},1);
            string defaultCurrency=Database.GetSetting("Dashboard.DefaultCurrency",Database.GetSetting("CurrencyUnit","تومان"));
            dashboardCurrency.SelectedItem=defaultCurrency=="ریال"?"ریال":"تومان";
            string defaultPeriod=Database.GetSetting("Dashboard.DefaultPeriod","month");
            dashboardPeriod.SelectedIndex=defaultPeriod=="today"?0:defaultPeriod=="all"?2:1;
            var refresh=new Button {Content="بازخوانی"};var purchase=new Button {Content="＋ ثبت فاکتور خرید",Background=Brush("#176B55"),Foreground=Brushes.White};var sale=new Button {Content="＋ ثبت فاکتور فروش"};var resume=new Button {Content="ادامهٔ فاکتور باز"};
            dashboardManagementSummaryButton=new Button {Name="DashboardManagementSummaryButton",Content="خلاصهٔ مدیر",ToolTip="پیش‌نمایش خلاصه، انتخاب کانال و گیرنده؛ ارسال فقط با کلیک صریح کاربر"};
            dashboardSettingsButton=new Button {Name="DashboardSettingsButton",Content="تنظیمات میزکار",ToolTip="تنظیم گروهی چیدمان، پیش‌فرض‌ها و هشدارهای میزکار"};
            foreach(var item in new FrameworkElement[]{dashboardCurrency,dashboardPeriod,refresh,purchase,sale,resume,dashboardManagementSummaryButton,dashboardSettingsButton})tools.Children.Add(item);root.Children.Add(tools);
            purchase.Click+=(s,e)=>{if(TryNewInvoice("purchase")){ShowInvoiceEditor();CustomerCombo.Focus();}};
            sale.Click+=(s,e)=>{if(TryNewInvoice("sale")){ShowInvoiceEditor();CustomerCombo.Focus();}};resume.Click+=(s,e)=>ShowInvoiceEditor();
            dashboardManagementSummaryButton.Click+=(s,e)=>OpenDashboardManagementSummary();dashboardSettingsButton.Click+=(s,e)=>OpenDashboardSettings();
            dashboardCards=new UniformGrid {Columns=3,Margin=new Thickness(0,14,0,8)};root.Children.Add(dashboardCards);
            dashboardAnalyticsPanel=new Grid {Margin=new Thickness(0,2,0,8)};
            dashboardAnalyticsPanel.ColumnDefinitions.Add(new ColumnDefinition {Width=new GridLength(2,GridUnitType.Star)});
            dashboardAnalyticsPanel.ColumnDefinitions.Add(new ColumnDefinition {Width=new GridLength(1,GridUnitType.Star)});
            dashboardCharts=new UniformGrid {Columns=2,Margin=new Thickness(0,0,6,0)};
            Grid.SetColumn(dashboardCharts,0);dashboardAnalyticsPanel.Children.Add(dashboardCharts);
            var slides=DashboardSlideCard();Grid.SetColumn(slides,1);dashboardAnalyticsPanel.Children.Add(slides);root.Children.Add(dashboardAnalyticsPanel);
            dashboardFeedsPanel=new UniformGrid {Columns=2,Margin=new Thickness(0,0,0,8)};
            dashboardFeedsPanel.Children.Add(DashboardFeedCard("☼","آب‌وهوا","دادهٔ زنده در این نسخه وصل نیست.","برای نمایش واقعی، شهر و منبع هواشناسی باید انتخاب شود.",out dashboardWeatherSummary,out dashboardWeatherStatus));
            dashboardFeedsPanel.Children.Add(DashboardFeedCard("▤","اخبار","فید زنده تنظیم نشده است.","منبع خبر هنوز انتخاب نشده؛ خبری بدون منبع نمایش داده نمی‌شود.",out dashboardNewsSummary,out dashboardNewsStatus));
            root.Children.Add(dashboardFeedsPanel);
            dashboardMessage=Label("در حال خواندن اطلاعات…");root.Children.Add(dashboardMessage);
            dashboardAlertText=new TextBlock {Text="در حال بررسی هشدارها…",TextWrapping=TextWrapping.Wrap,FontWeight=FontWeights.SemiBold,Foreground=Brush("#486354")};
            dashboardAlertBanner=new Border {Child=dashboardAlertText,Padding=new Thickness(12),Margin=new Thickness(0,3,0,8),Background=Brush("#E8F2EC"),BorderBrush=Brush("#C7DCCF"),BorderThickness=new Thickness(1),CornerRadius=new CornerRadius(10)};root.Children.Add(dashboardAlertBanner);
            dashboardRecent=DashboardTable();dashboardDrafts=DashboardTable();dashboardPending=DashboardTable();dashboardProducts=DashboardTable();
            dashboardPending.RowStyle=(Style)FindResource("PendingListRowStyle");dashboardPending.CellStyle=(Style)FindResource("PendingListCellStyle");
            dashboardDraftsSection=DashboardSection("پیش‌نویس‌های قابل ادامه",dashboardDrafts,true);root.Children.Add(dashboardDraftsSection);
            dashboardRecentSection=DashboardSection("فاکتورهای اخیر",dashboardRecent,true);root.Children.Add(dashboardRecentSection);
            dashboardProductsSection=DashboardSection("حجم فاکتورشده به تفکیک جهت و محصول",dashboardProducts,false);root.Children.Add(dashboardProductsSection);
            dashboardPendingSection=DashboardSection("اسناد در انتظار پرداخت / وصول",dashboardPending,true);root.Children.Add(dashboardPendingSection);
            DashboardHost.Content=root;ApplyDashboardLayoutPreferences();
            refresh.Click+=(s,e)=>{dashboardLoading=RefreshDashboard();dashboardFeedsLoading=RefreshDashboardFeedsAsync();};dashboardCurrency.SelectionChanged+=(s,e)=>{if(dashboardActive)dashboardLoading=RefreshDashboard();};dashboardPeriod.SelectionChanged+=(s,e)=>{if(dashboardActive)dashboardLoading=RefreshDashboard();};
        }
        private static Brush Brush(string hex)=>new SolidColorBrush((Color)ColorConverter.ConvertFromString(hex));
        private DataGrid DashboardTable()
        {
            var grid=new DataGrid {AutoGenerateColumns=true,IsReadOnly=true,CanUserAddRows=false,SelectionMode=DataGridSelectionMode.Single,MinHeight=95,MaxHeight=280,HeadersVisibility=DataGridHeadersVisibility.Column,BorderThickness=new Thickness(0)};
            grid.AutoGeneratingColumn+=ReadableTableColumn;grid.AutoGeneratingColumn+=(s,e)=>{if(e.PropertyName=="شناسه")e.Cancel=true;};
            grid.MouseDoubleClick+=(s,e)=>OpenDashboardInvoice(grid);return grid;
        }
        private Border DashboardSection(string title,DataGrid grid,bool canOpen)
        {
            var panel=new DockPanel();var head=new DockPanel {Margin=new Thickness(0,0,0,10)};
            if(canOpen){var open=new Button {Content="بازکردن سند"};DockPanel.SetDock(open,Dock.Left);head.Children.Add(open);open.Click+=(s,e)=>OpenDashboardInvoice(grid);}
            head.Children.Add(new TextBlock {Text=title,FontSize=17,FontWeight=FontWeights.SemiBold,VerticalAlignment=VerticalAlignment.Center,Foreground=Brush("#24483A")});DockPanel.SetDock(head,Dock.Top);panel.Children.Add(head);panel.Children.Add(grid);
            return new Border {Child=panel,Padding=new Thickness(15),Margin=new Thickness(0,6,0,6),Background=Brushes.White,BorderBrush=Brush("#DAE6DE"),BorderThickness=new Thickness(1),CornerRadius=new CornerRadius(14)};
        }
        private bool HasPendingInvoiceContent()=>invoice!=null&&invoice.Status=="پیش‌نویس"&&(invoice.Lines.Any(l=>!string.IsNullOrWhiteSpace(l.ProductName)||l.GrossWeight!=0||l.BasketCount!=0||l.Price!=0)||invoice.Payments.Count>0||!string.IsNullOrWhiteSpace(CustomerCombo.Text)||!string.IsNullOrWhiteSpace(NotesBox.Text));
        private bool OpenStoredInvoice(string uid)
        {
            if(invoice!=null&&invoice.Uid!=uid&&HasPendingInvoiceContent()&&UiNotice.Show("سند انتخابی باز شود؟ تغییرات ذخیره‌نشدهٔ فاکتور باز کنار گذاشته می‌شود.","بازکردن سند",MessageBoxButton.YesNo,MessageBoxImage.Question,MessageBoxResult.No)!=MessageBoxResult.Yes)return false;
            var saved=Database.LoadInvoiceByUid(uid);if(saved==null)throw new InvalidOperationException("سند موردنظر دیگر موجود نیست؛ فهرست را بازخوانی کنید.");ShowInvoiceEditor();LoadDraft(saved);return true;
        }
        private void OpenDashboardInvoice(DataGrid grid)
        {
            if(!(grid.SelectedItem is DataRowView selected)){dashboardMessage.Text="ابتدا یک سند را انتخاب کنید.";return;}
            try
            {
                OpenStoredInvoice(Convert.ToString(selected["شناسه"]));
            }
            catch(Exception ex){dashboardMessage.Text=ex.Message;}
        }
        private async Task RefreshDashboard()
        {
            int version=++dashboardGeneration;string currency=Convert.ToString(dashboardCurrency.SelectedItem);int range=dashboardPeriod.SelectedIndex;
            var today=DateTime.Today;var calendar=new PersianCalendar();DateTime? start=range==0?today:range==1?calendar.ToDateTime(calendar.GetYear(today),calendar.GetMonth(today),1,0,0,0,0):(DateTime?)null;
            DateTime? end=range<2?today:(DateTime?)null;dashboardMessage.Text="در حال بازخوانی…";
            int dueAlertDays=DashboardIntSetting("Dashboard.Alerts.DueDays",7,0,90);
            decimal highValueThreshold=DashboardDecimalSetting("Dashboard.Alerts.HighValueThreshold",0m);
            try
            {
                DashboardData result;
                await dashboardReadGate.WaitAsync();
                try
                {
                    if(dashboardClosed||version!=dashboardGeneration)return;
                    result=await Task.Run(()=>DashboardData.Build(OperationalLedger.Read(true,true),currency,start,end,dueAlertDays,highValueThreshold));
                }
                finally{dashboardReadGate.Release();}
                if(dashboardClosed||version!=dashboardGeneration)return;
                dashboardData=result;RenderDashboardAnalytics(result,currency);UpdateDashboardAlertDisplay(result,dueAlertDays,highValueThreshold);dashboardCards.Children.Clear();
                foreach(var card in new[]{new[]{"خرید ثبت‌شده",JournalMoney(result.Purchases)+" "+currency},new[]{"فروش ثبت‌شده",JournalMoney(result.Sales)+" "+currency},new[]{"وزن خالص فاکتورشده · ورودی",JournalMoney(result.NetPurchased)+" کیلوگرم"},new[]{"وزن خالص فاکتورشده · خروجی",JournalMoney(result.NetSold)+" کیلوگرم"},new[]{"سبد خرید",JournalMoney(result.Baskets)+" عدد"},new[]{"پرداخت ثبت‌شده",JournalMoney(result.Paid)+" "+currency},new[]{"دریافت ثبت‌شده",JournalMoney(result.Received)+" "+currency},new[]{"مطالبات این اسناد",JournalMoney(result.Receivables)+" "+currency},new[]{"بدهی این اسناد",JournalMoney(result.Payables)+" "+currency}})
                {
                    var text=new StackPanel();text.Children.Add(new TextBlock {Text=card[0],Foreground=Brush("#63776C"),FontSize=12});text.Children.Add(new TextBlock {Text=card[1],Foreground=Brush("#174B38"),FontSize=19,FontWeight=FontWeights.SemiBold,Margin=new Thickness(0,9,0,0),TextWrapping=TextWrapping.Wrap});
                    dashboardCards.Children.Add(new Border {Child=text,MinHeight=92,Padding=new Thickness(15),Margin=new Thickness(0,0,10,10),Background=Brushes.White,BorderBrush=Brush("#DCE7DF"),BorderThickness=new Thickness(1),CornerRadius=new CornerRadius(14)});
                }
                dashboardRecent.ItemsSource=result.Recent.DefaultView;dashboardDrafts.ItemsSource=result.Drafts.DefaultView;dashboardPending.ItemsSource=result.Pending.DefaultView;dashboardProducts.ItemsSource=result.Products.DefaultView;
                dashboardMessage.Text=(result.Recent.Rows.Count==0?"در این بازه سندی ثبت نشده است. ":"")+"آمار فقط اسناد صادرشدهٔ بازه و واحد پول انتخابی را شامل می‌شود؛ پیش‌نویس‌ها جدا هستند."+(result.UnknownCount>0?" نوع "+result.UnknownCount+" سند قدیمی مشخص نیست و از آمار خارج است.":"")+(result.LegacyCount>0?" پرداخت‌های ثبت قدیمی مطابق سوابق محاسبه شده‌اند و نیازمند تطبیق‌اند.":"");
            }
            catch(Exception ex){if(!dashboardClosed&&version==dashboardGeneration){dashboardData=null;dashboardCards.Children.Clear();foreach(var grid in new[]{dashboardRecent,dashboardDrafts,dashboardPending,dashboardProducts})grid.ItemsSource=null;dashboardMessage.Text="بازخوانی میزکار انجام نشد: "+ex.Message;}}
        }
    }
}
