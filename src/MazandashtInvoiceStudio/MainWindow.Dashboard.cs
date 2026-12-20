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
        private TextBlock dashboardMessage;
        private UniformGrid dashboardCards;
        private DataGrid dashboardRecent,dashboardDrafts,dashboardPending,dashboardProducts;
        private DashboardData dashboardData;
        private UniformGrid dashboardCharts;
        private TextBlock dashboardSlideTitle,dashboardSlideBody,dashboardSlideCountdown,dashboardWeatherSummary,dashboardWeatherStatus,dashboardNewsSummary,dashboardNewsStatus;
        private DispatcherTimer dashboardSlideTimer;
        private List<Tuple<string,string>> dashboardSlides=new List<Tuple<string,string>>();
        private int dashboardSlideIndex,dashboardSecondsToNextSlide=12;
        private void ShowDashboard()
        {
            if(InlinePanel.Visibility==Visibility.Visible && !TryCloseInline())return;
            ShowDashboardCore();
        }
        private void ShowDashboardCore()
        {
            QuickPanel.Visibility=Visibility.Collapsed;
            EnsureDashboard();dashboardActive=true;returnToDashboard=true;dashboardSlideTimer?.Start();
            InvoiceScroll.Visibility=Visibility.Collapsed;SetInvoiceToolsAvailable(false);InvoiceWorkspace.Visibility=Visibility.Collapsed;InlinePanel.Visibility=Visibility.Collapsed;
            DashboardScroll.Visibility=Visibility.Visible;DashboardHost.Visibility=Visibility.Visible;PageCaption.Text="میزکار";RefreshBrand();
            if(IsLoaded){dashboardLoading=RefreshDashboard();dashboardFeedsLoading=RefreshDashboardFeedsAsync();}
        }
        private void ShowInvoiceEditor()
        {
            if(InlinePanel.Visibility==Visibility.Visible && !TryCloseInline())return;
            returnToDashboard=false;dashboardActive=false;dashboardSlideTimer?.Stop();CancelDashboardFeedRefresh();
            RestoreWorkspaceRoute();
        }
        private void RestoreWorkspaceRoute()
        {
            if(returnToDashboard){ShowDashboardCore();return;}
            dashboardActive=false;DashboardScroll.Visibility=Visibility.Collapsed;DashboardHost.Visibility=Visibility.Collapsed;InlinePanel.Visibility=Visibility.Collapsed;
            InvoiceScroll.Visibility=Visibility.Visible;InvoiceWorkspace.Visibility=Visibility.Visible;SetInvoiceToolsAvailable(true);
            PageCaption.Text=invoice?.Options.Kind=="sale"?"فروش":"خرید";RefreshBrand();
        }
        private void RefreshBrand()
        {
            BrandTitle.Text = "MindMazan";
            string issuer = Database.GetSetting("IssuerName", "مازندشت");
            string slogan = Database.GetSetting("IssuerSlogan", "دقت در وزن، شفافیت در حساب");
            BrandSlogan.Text = string.IsNullOrWhiteSpace(issuer) ? slogan : issuer + " · " + slogan;
        }
        private void EnsureDashboard()
        {
            if(DashboardHost.Content!=null)return;
            var root=new StackPanel {Margin=new Thickness(20,14,20,28)};
            System.Windows.Documents.TextElement.SetFontSize(root,14);

            var hero=new Grid {MinHeight=112,FlowDirection=FlowDirection.RightToLeft};
            hero.ColumnDefinitions.Add(new ColumnDefinition {Width=new GridLength(1,GridUnitType.Star)});
            hero.ColumnDefinitions.Add(new ColumnDefinition {Width=GridLength.Auto});
            var heroTitle=new StackPanel {VerticalAlignment=VerticalAlignment.Center,Margin=new Thickness(2,0,4,0)};
            heroTitle.Children.Add(new TextBlock {Text="نمای کلی کسب‌وکار",FontSize=11,FontWeight=FontWeights.Bold,Foreground=Brush("#A9D7BC"),Margin=new Thickness(0,0,0,3)});
            heroTitle.Children.Add(new TextBlock {Text="میزکار",FontSize=30,FontWeight=FontWeights.Bold,Foreground=Brushes.White});
            heroTitle.Children.Add(new TextBlock {Text="فعالیت روزانه، پیگیری مانده‌ها و ادامهٔ اسناد در یک نگاه",FontSize=14,Foreground=Brush("#E0F0E5"),Margin=new Thickness(0,5,0,0),TextWrapping=TextWrapping.Wrap});
            hero.Children.Add(heroTitle);
            var heroTag=new Border {Background=Brush("#255B45"),BorderBrush=Brush("#73A88A"),BorderThickness=new Thickness(1),CornerRadius=new CornerRadius(15),Padding=new Thickness(15,11,15,11),VerticalAlignment=VerticalAlignment.Center,Margin=new Thickness(12,0,0,0)};
            var heroTagText=new StackPanel();
            heroTagText.Children.Add(new TextBlock {Text="میزکار مازندشت",FontSize=13,FontWeight=FontWeights.Bold,Foreground=Brushes.White});
            heroTagText.Children.Add(new TextBlock {Text="آمار اسناد قطعی · دادهٔ محلی",FontSize=11,Foreground=Brush("#D3EADB"),Margin=new Thickness(0,4,0,0)});
            heroTag.Child=heroTagText;
            Grid.SetColumn(heroTag,1);hero.Children.Add(heroTag);
            var heroBackground=new LinearGradientBrush((Color)ColorConverter.ConvertFromString("#153F32"),(Color)ColorConverter.ConvertFromString("#24654C"),32);
            root.Children.Add(new Border {Child=hero,Padding=new Thickness(22,16,22,16),Margin=new Thickness(0,0,0,12),Background=heroBackground,BorderBrush=Brush("#3C775C"),BorderThickness=new Thickness(1),CornerRadius=new CornerRadius(20),Effect=new System.Windows.Media.Effects.DropShadowEffect {Color=Colors.Black,BlurRadius=18,ShadowDepth=3,Opacity=0.12}});

            var tools=new WrapPanel {VerticalAlignment=VerticalAlignment.Center};
            dashboardCurrency=Choice(new[]{"تومان","ریال"});dashboardPeriod=Choice(new[]{"امروز","ماه جاری","همهٔ تاریخ‌ها"},1);
            var refresh=new Button {Content="بازخوانی",MinHeight=42,Padding=new Thickness(13,7,13,7),Background=Brush("#F1F7F3"),Foreground=Brush("#315A46"),BorderBrush=Brush("#D0E1D7"),ToolTip="به‌روزرسانی آمار و فیدهای میزکار"};
            var purchase=new Button {Content="＋ ثبت فاکتور خرید",MinHeight=42,Padding=new Thickness(14,7,14,7),Background=Brush("#176B55"),BorderBrush=Brush("#176B55"),Foreground=Brushes.White,FontWeight=FontWeights.Bold};
            var miscellaneous=new Button {Content="＋ خرید متفرقه",MinHeight=42,Padding=new Thickness(13,7,13,7),Background=Brush("#FBF2DF"),BorderBrush=Brush("#E6D3A9"),Foreground=Brush("#765117")};
            var sale=new Button {Content="＋ ثبت فاکتور فروش",MinHeight=42,Padding=new Thickness(13,7,13,7),Background=Brush("#E8F2F8"),BorderBrush=Brush("#C9DFE9"),Foreground=Brush("#28556C")};
            var resume=new Button {Content="ادامهٔ فاکتور باز",MinHeight=42,Padding=new Thickness(13,7,13,7),Background=Brush("#F0EDF7"),BorderBrush=Brush("#D8D0E7"),Foreground=Brush("#554A73")};
            foreach(var item in new FrameworkElement[]{dashboardCurrency,dashboardPeriod,refresh,purchase,miscellaneous,sale,resume})tools.Children.Add(item);
            root.Children.Add(new Border {Child=tools,Padding=new Thickness(10,8,10,8),Margin=new Thickness(0,0,0,5),Background=Brushes.White,BorderBrush=Brush("#D9E5DE"),BorderThickness=new Thickness(1),CornerRadius=new CornerRadius(16)});
            purchase.Click+=(s,e)=>{if(TryNewInvoice("purchase")){ShowInvoiceEditor();CustomerCombo.Focus();}};
            miscellaneous.Click+=(s,e)=>OpenMiscPurchaseWindow(null);
            sale.Click+=(s,e)=>{if(TryNewInvoice("sale")){ShowInvoiceEditor();CustomerCombo.Focus();}};resume.Click+=(s,e)=>ShowInvoiceEditor();

            dashboardCards=new UniformGrid {Columns=3,Margin=new Thickness(0,12,0,10)};root.Children.Add(dashboardCards);
            var analytics=new Grid {Margin=new Thickness(0,3,0,8)};
            analytics.ColumnDefinitions.Add(new ColumnDefinition {Width=new GridLength(2,GridUnitType.Star)});
            analytics.ColumnDefinitions.Add(new ColumnDefinition {Width=new GridLength(1,GridUnitType.Star)});
            dashboardCharts=new UniformGrid {Columns=2,Margin=new Thickness(0,0,8,0)};
            Grid.SetColumn(dashboardCharts,0);analytics.Children.Add(dashboardCharts);
            var slides=DashboardSlideCard();Grid.SetColumn(slides,1);analytics.Children.Add(slides);root.Children.Add(analytics);
            var feeds=new UniformGrid {Columns=2,Margin=new Thickness(0,0,0,8)};
            feeds.Children.Add(DashboardFeedCard("IconWeather","آب‌وهوا","دادهٔ زنده در این نسخه وصل نیست.","برای نمایش واقعی، شهر و منبع هواشناسی باید انتخاب شود.",out dashboardWeatherSummary,out dashboardWeatherStatus));
            feeds.Children.Add(DashboardFeedCard("IconNews","اخبار","فید زنده تنظیم نشده است.","منبع خبر هنوز انتخاب نشده؛ خبری بدون منبع نمایش داده نمی‌شود.",out dashboardNewsSummary,out dashboardNewsStatus));
            root.Children.Add(feeds);
            dashboardMessage=Label("در حال خواندن اطلاعات…");dashboardMessage.FontSize=13;dashboardMessage.TextWrapping=TextWrapping.Wrap;
            root.Children.Add(new Border {Child=dashboardMessage,Padding=new Thickness(14,10,14,10),Margin=new Thickness(0,0,0,7),Background=Brush("#EDF4EF"),BorderBrush=Brush("#D9E6DD"),BorderThickness=new Thickness(1),CornerRadius=new CornerRadius(12)});
            dashboardRecent=DashboardTable();dashboardDrafts=DashboardTable();dashboardPending=DashboardTable();dashboardProducts=DashboardTable();
            dashboardPending.RowStyle=(Style)FindResource("PendingListRowStyle");dashboardPending.CellStyle=(Style)FindResource("PendingListCellStyle");
            root.Children.Add(DashboardSection("پیش‌نویس‌های قابل ادامه",dashboardDrafts,true));
            root.Children.Add(DashboardSection("اسناد خرید و فروش اخیر",dashboardRecent,true));
            root.Children.Add(DashboardSection("حجم خرید به تفکیک محصول",dashboardProducts,false));
            root.Children.Add(DashboardSection("اسناد در انتظار پرداخت / وصول",dashboardPending,true));
            DashboardHost.Content=root;
            refresh.Click+=(s,e)=>{dashboardLoading=RefreshDashboard();dashboardFeedsLoading=RefreshDashboardFeedsAsync();};dashboardCurrency.SelectionChanged+=(s,e)=>{if(dashboardActive)dashboardLoading=RefreshDashboard();};dashboardPeriod.SelectionChanged+=(s,e)=>{if(dashboardActive)dashboardLoading=RefreshDashboard();};
        }
        private static Brush Brush(string hex)=>new SolidColorBrush((Color)ColorConverter.ConvertFromString(hex));
        private DataGrid DashboardTable()
        {
            var grid=new DataGrid
            {
                AutoGenerateColumns=true,IsReadOnly=true,CanUserAddRows=false,CanUserDeleteRows=false,CanUserReorderColumns=false,
                SelectionMode=DataGridSelectionMode.Single,MinHeight=120,MaxHeight=320,RowHeight=42,
                HeadersVisibility=DataGridHeadersVisibility.Column,BorderThickness=new Thickness(0),
                FontSize=13,Background=Brushes.White,Foreground=Brush("#263D32")
            };
            grid.AutoGeneratingColumn+=ReadableTableColumn;grid.AutoGeneratingColumn+=(s,e)=>{if(e.PropertyName=="شناسه"||e.PropertyName=="تاریخ مرتب‌سازی")e.Cancel=true;};
            grid.MouseDoubleClick+=(s,e)=>OpenDashboardInvoice(grid);return grid;
        }
        private Border DashboardSection(string title,DataGrid grid,bool canOpen)
        {
            var panel=new DockPanel {FlowDirection=FlowDirection.RightToLeft};
            var heading=new Grid {FlowDirection=FlowDirection.RightToLeft};
            heading.ColumnDefinitions.Add(new ColumnDefinition {Width=new GridLength(4)});
            heading.ColumnDefinitions.Add(new ColumnDefinition {Width=new GridLength(1,GridUnitType.Star)});
            heading.ColumnDefinitions.Add(new ColumnDefinition {Width=GridLength.Auto});
            var accent=new Border {Background=Brush("#2E8A63"),CornerRadius=new CornerRadius(2),Height=28,VerticalAlignment=VerticalAlignment.Center,Margin=new Thickness(0,0,11,0)};
            heading.Children.Add(accent);
            var titleStack=new StackPanel {VerticalAlignment=VerticalAlignment.Center};
            titleStack.Children.Add(new TextBlock {Text=title,FontSize=17,FontWeight=FontWeights.Bold,VerticalAlignment=VerticalAlignment.Center,Foreground=Brush("#1E4938"),TextWrapping=TextWrapping.Wrap});
            titleStack.Children.Add(new TextBlock {Text="فهرست زنده از دفترهای محلی",FontSize=10.5,Foreground=Brush("#77887D"),Margin=new Thickness(0,2,0,0)});
            Grid.SetColumn(titleStack,1);heading.Children.Add(titleStack);
            if(canOpen)
            {
                var open=new Button {Content="بازکردن سند",MinHeight=36,Padding=new Thickness(12,5,12,5),Background=Brush("#E4F2E9"),Foreground=Brush("#205C42"),BorderBrush=Brush("#B7D6C1"),ToolTip="پس از انتخاب یک ردیف، سند را در میزکار باز می‌کند"};
                Grid.SetColumn(open,2);heading.Children.Add(open);open.Click+=(s,e)=>OpenDashboardInvoice(grid);
            }
            var headerSurface=new Border {Child=heading,Padding=new Thickness(12,9,12,9),Margin=new Thickness(0,0,0,11),Background=Brush("#F3F8F4"),BorderBrush=Brush("#E1EBE4"),BorderThickness=new Thickness(1),CornerRadius=new CornerRadius(12)};
            DockPanel.SetDock(headerSurface,Dock.Top);panel.Children.Add(headerSurface);panel.Children.Add(grid);
            return new Border {Child=panel,Padding=new Thickness(15),Margin=new Thickness(0,7,0,7),Background=Brushes.White,BorderBrush=Brush("#D3E2D8"),BorderThickness=new Thickness(1),CornerRadius=new CornerRadius(18),Effect=new System.Windows.Media.Effects.DropShadowEffect {Color=Colors.Black,BlurRadius=15,ShadowDepth=2,Opacity=0.06}};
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
                string uid=Convert.ToString(selected["شناسه"]);
                if(uid.StartsWith(MiscellaneousPurchaseService.BankDocumentPrefix,StringComparison.Ordinal))
                    OpenMiscPurchaseWindow(uid.Substring(MiscellaneousPurchaseService.BankDocumentPrefix.Length));
                else OpenStoredInvoice(uid);
            }
            catch(Exception ex){dashboardMessage.Text=ex.Message;}
        }
        private async Task RefreshDashboard()
        {
            int version=++dashboardGeneration;string currency=Convert.ToString(dashboardCurrency.SelectedItem);int range=dashboardPeriod.SelectedIndex;
            var today=DateTime.Today;var calendar=new PersianCalendar();DateTime? start=range==0?today:range==1?calendar.ToDateTime(calendar.GetYear(today),calendar.GetMonth(today),1,0,0,0,0):(DateTime?)null;
            DateTime? end=range<2?today:(DateTime?)null;dashboardMessage.Text="در حال بازخوانی…";
            try
            {
                DashboardData result;
                await dashboardReadGate.WaitAsync();
                try
                {
                    if(dashboardClosed||version!=dashboardGeneration)return;
                    result=await Task.Run(()=>DashboardData.Build(OperationalLedger.Read(true,true),currency,start,end));
                }
                finally{dashboardReadGate.Release();}
                if(dashboardClosed||version!=dashboardGeneration)return;
                dashboardData=result;RenderDashboardAnalytics(result,currency);dashboardCards.Children.Clear();
                var metricCards=new[]{
                    new {Title="خرید کل ثبت‌شده",Value=JournalMoney(result.Purchases)+" "+currency,Accent="#24775B",IconKey="IconBasket",Detail="فاکتور خرید و خرید متفرقه"},
                    new {Title="خرید متفرقه",Value=JournalMoney(result.MiscPurchases)+" "+currency,Accent="#B17A28",IconKey="IconArchive",Detail="ثبت جداگانه در دفاتر"},
                    new {Title="فروش ثبت‌شده",Value=JournalMoney(result.Sales)+" "+currency,Accent="#4B83B4",IconKey="IconInvoice",Detail="فاکتورهای صادرشده"},
                    new {Title="وزن خالص خرید",Value=JournalMoney(result.NetPurchased)+" کیلوگرم",Accent="#327B70",IconKey="IconProduct",Detail="پس از کسر افت"},
                    new {Title="سبد خرید",Value=JournalMoney(result.Baskets)+" عدد",Accent="#6674A2",IconKey="IconBasket",Detail="سبدهای ثبت‌شده"},
                    new {Title="پرداخت ثبت‌شده",Value=JournalMoney(result.Paid)+" "+currency,Accent="#387C66",IconKey="IconMoney",Detail="پرداخت‌های منظورشده"},
                    new {Title="دریافت ثبت‌شده",Value=JournalMoney(result.Received)+" "+currency,Accent="#3D82A0",IconKey="IconMoney",Detail="وجه دریافت‌شده"},
                    new {Title="مطالبات این اسناد",Value=JournalMoney(result.Receivables)+" "+currency,Accent="#C18423",IconKey="IconReport",Detail="ماندهٔ دریافتنی"},
                    new {Title="بدهی این اسناد",Value=JournalMoney(result.Payables)+" "+currency,Accent="#A9535C",IconKey="IconBank",Detail="ماندهٔ پرداختنی"}};
                foreach(var card in metricCards)
                {
                    var cardGrid=new Grid {FlowDirection=FlowDirection.RightToLeft};
                    cardGrid.ColumnDefinitions.Add(new ColumnDefinition {Width=GridLength.Auto});
                    cardGrid.ColumnDefinitions.Add(new ColumnDefinition {Width=new GridLength(1,GridUnitType.Star)});
                    var iconBadge=new Border {Width=44,Height=44,CornerRadius=new CornerRadius(15),Background=Brush(card.Accent),VerticalAlignment=VerticalAlignment.Top,Margin=new Thickness(0,0,12,0)};
                    iconBadge.Child=new Image {Source=TryFindResource(card.IconKey) as ImageSource,Width=25,Height=25,Stretch=Stretch.Uniform};
                    cardGrid.Children.Add(iconBadge);
                    var text=new StackPanel {VerticalAlignment=VerticalAlignment.Center};
                    text.Children.Add(new TextBlock {Text=card.Title,Foreground=Brush("#536B5E"),FontSize=12,FontWeight=FontWeights.SemiBold,TextWrapping=TextWrapping.Wrap});
                    text.Children.Add(new TextBlock {Text=card.Value,Foreground=Brush("#183F32"),FontSize=21,FontWeight=FontWeights.Bold,Margin=new Thickness(0,6,0,0),TextWrapping=TextWrapping.Wrap});
                    text.Children.Add(new TextBlock {Text=card.Detail,Foreground=Brush("#75867B"),FontSize=10.5,Margin=new Thickness(0,4,0,0),TextWrapping=TextWrapping.Wrap});
                    Grid.SetColumn(text,1);cardGrid.Children.Add(text);
                    dashboardCards.Children.Add(new Border {Child=cardGrid,MinHeight=102,Padding=new Thickness(14,13,14,13),Margin=new Thickness(0,0,9,9),Background=Brushes.White,BorderBrush=Brush("#D5E4DA"),BorderThickness=new Thickness(1),CornerRadius=new CornerRadius(17),Effect=new System.Windows.Media.Effects.DropShadowEffect {Color=Colors.Black,BlurRadius=12,ShadowDepth=2,Opacity=0.08},ToolTip=card.Title+" · "+card.Detail});
                }
                dashboardRecent.ItemsSource=result.Recent.DefaultView;dashboardDrafts.ItemsSource=result.Drafts.DefaultView;dashboardPending.ItemsSource=result.Pending.DefaultView;dashboardProducts.ItemsSource=result.Products.DefaultView;
                dashboardMessage.Text=(result.Recent.Rows.Count==0?"در این بازه سندی ثبت نشده است. ":"")+"خرید کل شامل فاکتور خرید و سند خرید متفرقه است؛ مبلغ خرید متفرقه جداگانه نیز نمایش داده می‌شود. آمار فقط اسناد صادرشدهٔ بازه و واحد پول انتخابی را شامل می‌شود؛ پیش‌نویس‌ها جدا هستند."+(result.UnknownCount>0?" نوع "+result.UnknownCount+" سند قدیمی مشخص نیست و از آمار خارج است.":"")+(result.LegacyCount>0?" پرداخت‌های ثبت قدیمی مطابق سوابق محاسبه شده‌اند و نیازمند تطبیق‌اند.":"");
            }
            catch(Exception ex){if(!dashboardClosed&&version==dashboardGeneration){dashboardData=null;dashboardCards.Children.Clear();foreach(var grid in new[]{dashboardRecent,dashboardDrafts,dashboardPending,dashboardProducts})grid.ItemsSource=null;dashboardMessage.Text="بازخوانی میزکار انجام نشد: "+ex.Message;}}
        }
    }
}
