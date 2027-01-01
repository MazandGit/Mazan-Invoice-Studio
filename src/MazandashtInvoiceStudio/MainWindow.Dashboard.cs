using System;
using System.Collections.Generic;
using System.Data;
using System.Globalization;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using System.Text;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Data;
using System.Windows.Media;
using System.Windows.Threading;
using MazandashtInvoiceStudio.Core;
using MazandashtInvoiceStudio.Models;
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
        private decimal dashboardRialPerDisplayUnit=1m;
        private bool dashboardBindingCurrency;
        private TextBlock dashboardMessage;
        private UniformGrid dashboardCards;
        private DataGrid dashboardRecent,dashboardDrafts,dashboardPending,dashboardProducts;
        private DataGrid dashboardChequeGrid;
        private TextBox dashboardChequeSearch;
        private ComboBox dashboardChequeDirection,dashboardChequeState,dashboardChequeDueRange,dashboardChequeBank;
        private TextBlock dashboardChequeTotalCount,dashboardChequePendingCount,dashboardChequeConfirmedCount,dashboardChequeDueCount,dashboardChequeReviewCount;
        private TextBlock dashboardChequeSummary,dashboardChequeAmounts;
        private Button dashboardChequeResetButton;
        private List<ChequeRegisterEntry> dashboardChequeEntries=new List<ChequeRegisterEntry>();
        private bool dashboardBindingChequeFilters;
        private ComboBox dashboardProductChoice;
        private TabControl dashboardActivityTabs;
        private TextBlock dashboardProductSummary,dashboardProductMessage,dashboardDateInfo,dashboardOperationsStatus;
        private UniformGrid dashboardAlertsPanel;
        private Button dashboardActivityOpenButton;
        private sealed class DashboardAlertCard
        {
            internal string Title,Description,Accent;
            internal Button Button;
            internal TextBlock CountText,DetailText;
        }
        private readonly Dictionary<string,DashboardAlertCard> dashboardAlertCards=new Dictionary<string,DashboardAlertCard>(StringComparer.Ordinal);
        private DashboardData dashboardData;
        private bool dashboardBindingProduct;
        private string savedDraftFingerprint = "";
        private bool currentInvoicePersisted;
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
            dashboardDateInfo=new TextBlock {FontSize=11.5,Foreground=Brush("#D2E8DA"),Margin=new Thickness(1,5,1,0),TextWrapping=TextWrapping.Wrap};
            heroTitle.Children.Add(dashboardDateInfo);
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
            dashboardCurrency=Choice(new[]{"تومان","ریال"});dashboardCurrency.ToolTip="واحد نمایشی؛ همهٔ مبالغ مالی در مبنا ریال هستند و با نرخ تنظیم‌شده نمایش داده می‌شوند.";dashboardPeriod=Choice(new[]{"امروز","ماه جاری","همهٔ تاریخ‌ها"},1);
            var refresh=new Button {Content="بازخوانی",MinHeight=42,Padding=new Thickness(13,7,13,7),Background=Brush("#F1F7F3"),Foreground=Brush("#315A46"),BorderBrush=Brush("#D0E1D7"),ToolTip="به‌روزرسانی آمار و فیدهای میزکار"};
            var purchase=new Button {Content="＋ ثبت فاکتور خرید",MinHeight=42,Padding=new Thickness(14,7,14,7),Background=Brush("#176B55"),BorderBrush=Brush("#176B55"),Foreground=Brushes.White,FontWeight=FontWeights.Bold};
            var miscellaneous=new Button {Content="＋ خرید متفرقه",MinHeight=42,Padding=new Thickness(13,7,13,7),Background=Brush("#FBF2DF"),BorderBrush=Brush("#E6D3A9"),Foreground=Brush("#765117")};
            var sale=new Button {Content="＋ ثبت فاکتور فروش",MinHeight=42,Padding=new Thickness(13,7,13,7),Background=Brush("#E8F2F8"),BorderBrush=Brush("#C9DFE9"),Foreground=Brush("#28556C")};
            var resume=new Button {Content="ادامهٔ فاکتور باز",MinHeight=42,Padding=new Thickness(13,7,13,7),Background=Brush("#F0EDF7"),BorderBrush=Brush("#D8D0E7"),Foreground=Brush("#554A73")};
            var remoteDashboard=new Button {Content="نمایش امن در دستگاه دیگر",MinHeight=42,Padding=new Thickness(13,7,13,7),Background=Brush("#E8F3EF"),BorderBrush=Brush("#BFD9CB"),Foreground=Brush("#24583F"),ToolTip="راه‌اندازی داشبورد HTTPS فقط‌خواندنی روی شبکهٔ خصوصی/VPN"};
            tools.Children.Add(new TextBlock {Text="واحد نمایش:",VerticalAlignment=VerticalAlignment.Center,Margin=new Thickness(5,2,2,2),Foreground=Brush("#385845"),FontWeight=FontWeights.SemiBold});
            foreach(var item in new FrameworkElement[]{dashboardCurrency,dashboardPeriod,refresh,purchase,miscellaneous,sale,resume,remoteDashboard})tools.Children.Add(item);
            root.Children.Add(new Border {Child=tools,Padding=new Thickness(10,8,10,8),Margin=new Thickness(0,0,0,5),Background=Brushes.White,BorderBrush=Brush("#D9E5DE"),BorderThickness=new Thickness(1),CornerRadius=new CornerRadius(16)});
            purchase.Click+=(s,e)=>{if(TryNewInvoice("purchase")){ShowInvoiceEditor();CustomerCombo.Focus();}};
            miscellaneous.Click+=(s,e)=>OpenMiscPurchaseWindow(null);
            sale.Click+=(s,e)=>{if(TryNewInvoice("sale")){ShowInvoiceEditor();CustomerCombo.Focus();}};resume.Click+=(s,e)=>ShowInvoiceEditor();
            remoteDashboard.Click+=(s,e)=>OpenRemoteDashboardSettings();

            dashboardCards=new UniformGrid {Columns=3,Margin=new Thickness(0,12,0,8)};root.Children.Add(dashboardCards);
            dashboardCharts=new UniformGrid {Columns=2,Margin=new Thickness(0,2,0,4)};
            root.Children.Add(dashboardCharts);
            dashboardMessage=Label("در حال خواندن اطلاعات…");dashboardMessage.FontSize=12.5;dashboardMessage.TextWrapping=TextWrapping.Wrap;
            root.Children.Add(new Border {Child=dashboardMessage,Padding=new Thickness(12,8,12,8),Margin=new Thickness(0,0,0,6),Background=Brush("#EDF4EF"),BorderBrush=Brush("#D9E6DD"),BorderThickness=new Thickness(1),CornerRadius=new CornerRadius(12)});

            var optional = new Expander {Header="خلاصه‌های تکمیلی و فیدهای اختیاری آنلاین",IsExpanded=false,Margin=new Thickness(0,0,0,7),Background=Brushes.White,BorderBrush=Brush("#D9E5DE"),BorderThickness=new Thickness(1),Padding=new Thickness(9)};
            var optionalContent = new StackPanel();
            optionalContent.Children.Add(DashboardSlideCard());
            var feeds=new UniformGrid {Columns=2,Margin=new Thickness(0,5,0,0)};
            feeds.Children.Add(DashboardFeedCard("IconWeather","آب‌وهوا","دادهٔ زنده در این نسخه وصل نیست.","برای نمایش واقعی، شهر و منبع هواشناسی باید انتخاب شود.",out dashboardWeatherSummary,out dashboardWeatherStatus));
            feeds.Children.Add(DashboardFeedCard("IconNews","اخبار","فید زنده تنظیم نشده است.","منبع خبر هنوز انتخاب نشده؛ خبری بدون منبع نمایش داده نمی‌شود.",out dashboardNewsSummary,out dashboardNewsStatus));
            optionalContent.Children.Add(feeds);optional.Content=optionalContent;root.Children.Add(optional);

            dashboardProductChoice=new ComboBox {DisplayMemberPath="Label",MinWidth=250,MaxWidth=480,ToolTip="محصول دارای ردیف فاکتور قطعی را انتخاب کنید"};
            dashboardProductSummary=new TextBlock {TextWrapping=TextWrapping.Wrap,Foreground=Brush("#294B3C"),FontSize=12.5,Margin=new Thickness(2,8,2,5)};
            dashboardProductMessage=new TextBlock {TextWrapping=TextWrapping.Wrap,Foreground=Brush("#725B2B"),FontSize=11.5,Margin=new Thickness(2,2,2,6)};
            dashboardProducts=DashboardTable();dashboardProducts.MaxHeight=250;dashboardProducts.MinHeight=100;
            var productContent=new StackPanel();
            var productSelector=new WrapPanel {VerticalAlignment=VerticalAlignment.Center};
            productSelector.Children.Add(new TextBlock {Text="محصول:",VerticalAlignment=VerticalAlignment.Center,Margin=new Thickness(4,2,6,2),FontWeight=FontWeights.SemiBold,Foreground=Brush("#345B49")});
            productSelector.Children.Add(dashboardProductChoice);
            productContent.Children.Add(productSelector);productContent.Children.Add(dashboardProductSummary);productContent.Children.Add(dashboardProductMessage);productContent.Children.Add(dashboardProducts);
            root.Children.Add(DashboardSectionPanel("تحلیل محصول، گرید و وزن خالص",productContent));

            dashboardAlertsPanel=new UniformGrid {Columns=3,Margin=new Thickness(0,0,0,5)};
            dashboardAlertCards.Clear();
            AddDashboardAlertCard("confirmed","اسناد صادرشده","در دورهٔ انتخابی","#24775B");
            AddDashboardAlertCard("review","نیازمند بررسی","نوع سند یا مدرک قدیمی","#B17A28");
            AddDashboardAlertCard("weight-difference","اختلاف خام وزن/سبد","تطبیق دقیق وزن ناخالص فروش پیش از صدور لازم است","#A9535C");
            AddDashboardAlertCard("weighbridge-open","باسکول تأییدنشده","ردیف‌های بدون وضعیت فاکتورشده","#4B83B4");
            AddDashboardAlertCard("overdue","پرداخت سررسیدشده","پرداخت تأییدنشده تا امروز","#C18423");
            var operationsContent=new StackPanel();operationsContent.Children.Add(dashboardAlertsPanel);
            dashboardOperationsStatus=new TextBlock {TextWrapping=TextWrapping.Wrap,Foreground=Brush("#52665A"),FontSize=11.5,Margin=new Thickness(3,4,3,0)};
            operationsContent.Children.Add(dashboardOperationsStatus);
            operationsContent.Children.Add(new Border {Background=Brush("#F6F7F5"),BorderBrush=Brush("#E1E6E1"),BorderThickness=new Thickness(1),CornerRadius=new CornerRadius(9),Padding=new Thickness(9,6,9,6),Margin=new Thickness(2,7,2,0),Child=new TextBlock {Text="حد اعتبار اشخاص: — · در ساختار حساب‌ها سقف اعتبار ثبت نشده است؛ هشدار عبور از اعتبار قابل محاسبه نیست.",TextWrapping=TextWrapping.Wrap,Foreground=Brush("#5D6A60"),FontSize=11.5}});
            root.Children.Add(DashboardSectionPanel("وضعیت عملیات و هشدارهای قابل پیگیری",operationsContent));

            var chequeContent=new StackPanel();
            var chequeMetrics=new UniformGrid {Columns=5,Margin=new Thickness(0,0,0,8)};
            chequeMetrics.Children.Add(DashboardChequeMetric("کل ردیف‌ها","#3D82A0",out dashboardChequeTotalCount));
            chequeMetrics.Children.Add(DashboardChequeMetric("در انتظار","#C18423",out dashboardChequePendingCount));
            chequeMetrics.Children.Add(DashboardChequeMetric("تأییدشده","#24775B",out dashboardChequeConfirmedCount));
            chequeMetrics.Children.Add(DashboardChequeMetric("سررسید تا امروز","#A9535C",out dashboardChequeDueCount));
            chequeMetrics.Children.Add(DashboardChequeMetric("نیازمند تطبیق","#806A91",out dashboardChequeReviewCount));
            chequeContent.Children.Add(chequeMetrics);

            dashboardChequeSummary=new TextBlock {Text="فهرست چک‌های اسناد صادرشده پس از بازخوانی نمایش داده می‌شود.",Foreground=Brush("#294B3C"),FontSize=12,FontWeight=FontWeights.SemiBold,Margin=new Thickness(4,2,4,3),TextWrapping=TextWrapping.Wrap};
            dashboardChequeAmounts=new TextBlock {Text="",Foreground=Brush("#725B2B"),FontSize=11.5,Margin=new Thickness(4,1,4,8),TextWrapping=TextWrapping.Wrap};
            chequeContent.Children.Add(dashboardChequeSummary);chequeContent.Children.Add(dashboardChequeAmounts);

            dashboardChequeSearch=new TextBox {MinWidth=230,MaxWidth=340,MinHeight=35,VerticalContentAlignment=VerticalAlignment.Center,ToolTip="جست‌وجو در شماره چک، شماره سند، طرف حساب، بانک، کد پیگیری و شرح"};
            dashboardChequeDirection=Choice(new[]{"همه جهت‌ها","پرداختی","دریافتی","نامشخص"});
            dashboardChequeDirection.MinWidth=145;
            dashboardChequeState=Choice(new[]{"همه وضعیت‌ها","در انتظار","تأییدشده","نیازمند تطبیق","نامشخص"});
            dashboardChequeState.MinWidth=145;
            dashboardChequeDueRange=Choice(new[]{"همه سررسیدها","سررسید تا امروز · در انتظار","امروز · در انتظار","۷ روز آینده · در انتظار","باقی‌ماندهٔ ماه جاری شمسی · در انتظار","بدون سررسید"});
            dashboardChequeDueRange.MinWidth=190;
            dashboardChequeBank=Choice(new[]{"همه بانک‌ها","بدون نام بانک"});
            dashboardChequeBank.MinWidth=150;
            dashboardChequeResetButton=new Button {Content="پاک‌کردن فیلترها",MinHeight=35,Padding=new Thickness(11,4,11,4),Background=Brush("#F1F7F3"),Foreground=Brush("#315A46"),BorderBrush=Brush("#D0E1D7"),ToolTip="بازگرداندن همهٔ فیلترهای دفتر چک به حالت پیش‌فرض"};
            var chequeFilters=new WrapPanel {FlowDirection=FlowDirection.RightToLeft,VerticalAlignment=VerticalAlignment.Center};
            chequeFilters.Children.Add(DashboardChequeFilter("جست‌وجو",dashboardChequeSearch));
            chequeFilters.Children.Add(DashboardChequeFilter("جهت",dashboardChequeDirection));
            chequeFilters.Children.Add(DashboardChequeFilter("وضعیت ثبت",dashboardChequeState));
            chequeFilters.Children.Add(DashboardChequeFilter("بازهٔ سررسید",dashboardChequeDueRange));
            chequeFilters.Children.Add(DashboardChequeFilter("بانک",dashboardChequeBank));
            chequeFilters.Children.Add(new Border {Child=dashboardChequeResetButton,Padding=new Thickness(3,16,3,2),VerticalAlignment=VerticalAlignment.Bottom});
            chequeContent.Children.Add(new Border {Child=chequeFilters,Padding=new Thickness(7,5,7,5),Margin=new Thickness(0,0,0,7),Background=Brush("#F6FAF7"),BorderBrush=Brush("#E0EAE3"),BorderThickness=new Thickness(1),CornerRadius=new CornerRadius(11)});

            var chequePolicyNote=new TextBlock {Text="دفتر یکپارچهٔ همهٔ تاریخ‌ها از چک‌های اسناد صادرشدهٔ خرید، فروش و خرید متفرقه ساخته می‌شود؛ این فهرست مستقل از بازهٔ آمار بالای میزکار است. مبنای مبلغ‌های ذخیره‌شده ریال است و همهٔ ردیف‌ها با واحد نمایشی انتخاب‌شده در بالای میزکار و نرخ تنظیم‌شده نمایش داده می‌شوند؛ برچسب ارز سند مبنای تفکیک یا فیلتر نیست. «در انتظار» و «نیازمند تطبیق» پرداخت قطعی نیستند؛ سررسید از تاریخ واقعی پرداخت/وصول جدا نمایش داده می‌شود. برای بازبینی یا ویرایش، ردیف را باز کنید.",Foreground=Brush("#53665A"),FontSize=11.5,TextWrapping=TextWrapping.Wrap,Margin=new Thickness(4,2,4,7)};
            chequeContent.Children.Add(new Border {Child=chequePolicyNote,Padding=new Thickness(9,7,9,7),Margin=new Thickness(0,0,0,6),Background=Brush("#FAF5E9"),BorderBrush=Brush("#EDE2C9"),BorderThickness=new Thickness(1),CornerRadius=new CornerRadius(9)});
            dashboardChequeGrid=DashboardTable();dashboardChequeGrid.AutoGenerateColumns=false;dashboardChequeGrid.Columns.Clear();
            dashboardChequeGrid.MinHeight=160;dashboardChequeGrid.MaxHeight=420;dashboardChequeGrid.RowHeight=38;dashboardChequeGrid.EnableRowVirtualization=true;ScrollViewer.SetHorizontalScrollBarVisibility(dashboardChequeGrid,ScrollBarVisibility.Auto);
            dashboardChequeGrid.Columns.Add(DashboardChequeColumn("جهت",nameof(ChequeRegisterEntry.Direction),175));
            dashboardChequeGrid.Columns.Add(DashboardChequeColumn("شماره سند",nameof(ChequeRegisterEntry.DocumentNumber),145));
            dashboardChequeGrid.Columns.Add(DashboardChequeColumn("نوع سند",nameof(ChequeRegisterEntry.DocumentType),105));
            dashboardChequeGrid.Columns.Add(DashboardChequeColumn("طرف حساب",nameof(ChequeRegisterEntry.Counterparty),165));
            dashboardChequeGrid.Columns.Add(DashboardChequeColumn("شماره چک",nameof(ChequeRegisterEntry.ChequeNumber),135));
            dashboardChequeGrid.Columns.Add(DashboardChequeColumn("روش",nameof(ChequeRegisterEntry.PaymentMethod),90));
            dashboardChequeGrid.Columns.Add(DashboardChequeColumn("بانک",nameof(ChequeRegisterEntry.Bank),115));
            dashboardChequeGrid.Columns.Add(DashboardChequeColumn("مبلغ نمایشی",nameof(ChequeRegisterEntry.DisplayAmount),125,true));
            dashboardChequeGrid.Columns.Add(DashboardChequeColumn("واحد نمایش",nameof(ChequeRegisterEntry.Currency),90));
            dashboardChequeGrid.Columns.Add(DashboardChequeColumn("سررسید",nameof(ChequeRegisterEntry.DueDate),105));
            dashboardChequeGrid.Columns.Add(DashboardChequeColumn("تاریخ پرداخت / وصول",nameof(ChequeRegisterEntry.RecordedDate),135));
            dashboardChequeGrid.Columns.Add(DashboardChequeColumn("وضعیت ثبت",nameof(ChequeRegisterEntry.State),115));
            dashboardChequeGrid.Columns.Add(DashboardChequeColumn("کد پیگیری",nameof(ChequeRegisterEntry.TrackingCode),135));
            dashboardChequeGrid.Columns.Add(DashboardChequeColumn("شرح",nameof(ChequeRegisterEntry.Notes),190));
            dashboardChequeGrid.MouseDoubleClick+=(s,e)=>OpenDashboardChequeSelection();
            var chequeActions=new WrapPanel {FlowDirection=FlowDirection.RightToLeft,Margin=new Thickness(0,0,0,5)};
            var openCheque=new Button {Content="بازکردن چک و مدیریت سند",MinHeight=36,Padding=new Thickness(12,5,12,5),Background=Brush("#E4F2E9"),Foreground=Brush("#205C42"),BorderBrush=Brush("#B7D6C1"),ToolTip="سند منتخب را برای بررسی جزئیات و وضعیت پرداخت/وصول باز می‌کند"};
            openCheque.Click+=(s,e)=>OpenDashboardChequeSelection();chequeActions.Children.Add(openCheque);
            chequeContent.Children.Add(chequeActions);chequeContent.Children.Add(dashboardChequeGrid);
            root.Children.Add(DashboardSectionPanel("دفتر یکپارچهٔ چک‌های دریافتی و پرداختی",chequeContent));

            dashboardRecent=DashboardTable();dashboardDrafts=DashboardTable();dashboardPending=DashboardTable();
            dashboardRecent.MaxHeight=300;dashboardDrafts.MaxHeight=300;dashboardPending.MaxHeight=300;
            dashboardPending.RowStyle=(Style)FindResource("PendingListRowStyle");dashboardPending.CellStyle=(Style)FindResource("PendingListCellStyle");
            dashboardActivityTabs=new TabControl {MinHeight=240,MaxHeight=350,Margin=new Thickness(0,4,0,0)};
            dashboardActivityTabs.Items.Add(new TabItem {Header="فاکتور، دریافت و پرداخت",Content=dashboardRecent});
            dashboardActivityTabs.Items.Add(new TabItem {Header="پیش‌نویس‌ها",Content=dashboardDrafts});
            dashboardActivityTabs.Items.Add(new TabItem {Header="در انتظار / سررسید",Content=dashboardPending});
            dashboardActivityOpenButton=new Button {Content="بازکردن مورد منتخب",MinHeight=36,Padding=new Thickness(12,5,12,5),Background=Brush("#E4F2E9"),Foreground=Brush("#205C42"),BorderBrush=Brush("#B7D6C1"),HorizontalAlignment=HorizontalAlignment.Left};
            dashboardActivityOpenButton.Click+=(s,e)=>OpenDashboardActivitySelection();
            var activityContent=new StackPanel();activityContent.Children.Add(dashboardActivityOpenButton);activityContent.Children.Add(dashboardActivityTabs);
            root.Children.Add(DashboardSectionPanel("فعالیت‌های اخیر و پیگیری‌های باز",activityContent));

            DashboardHost.Content=root;
            dashboardProductChoice.SelectionChanged+=(s,e)=>
            {
                if(!dashboardBindingProduct&&dashboardData!=null&&dashboardActive)
                    RenderDashboardProduct(dashboardData,(dashboardProductChoice.SelectedItem as DashboardProductChoice)?.Key);
            };
            refresh.Click+=(s,e)=>{dashboardLoading=RefreshDashboard();dashboardFeedsLoading=RefreshDashboardFeedsAsync();};dashboardCurrency.SelectionChanged+=(s,e)=>{if(dashboardActive&&!dashboardBindingCurrency&&!string.IsNullOrWhiteSpace(Convert.ToString(dashboardCurrency.SelectedItem))){Database.SetSetting("CurrencyUnit",Convert.ToString(dashboardCurrency.SelectedItem));dashboardLoading=RefreshDashboard();}};dashboardPeriod.SelectionChanged+=(s,e)=>{if(dashboardActive)dashboardLoading=RefreshDashboard();};
            dashboardChequeSearch.TextChanged+=(s,e)=>DashboardChequeFiltersChanged();
            foreach(ComboBox filter in new[]{dashboardChequeDirection,dashboardChequeState,dashboardChequeDueRange,dashboardChequeBank})
                filter.SelectionChanged+=(s,e)=>DashboardChequeFiltersChanged();
            dashboardChequeResetButton.Click+=(s,e)=>ResetDashboardChequeFilters();
        }
        private static Brush Brush(string hex)=>new SolidColorBrush((Color)ColorConverter.ConvertFromString(hex));
        private DataGrid DashboardTable()
        {
            var grid=new DataGrid
            {
                AutoGenerateColumns=true,IsReadOnly=true,CanUserAddRows=false,CanUserDeleteRows=false,CanUserReorderColumns=false,
                SelectionMode=DataGridSelectionMode.Single,MinHeight=100,MaxHeight=280,RowHeight=36,
                HeadersVisibility=DataGridHeadersVisibility.Column,BorderThickness=new Thickness(0),
                FontSize=13,Background=Brushes.White,Foreground=Brush("#263D32")
            };
            grid.AutoGeneratingColumn+=ReadableTableColumn;grid.AutoGeneratingColumn+=(s,e)=>{if(e.PropertyName=="شناسه"||e.PropertyName=="شناسه باسکول"||e.PropertyName=="نوع هشدار"||e.PropertyName=="تاریخ مرتب‌سازی")e.Cancel=true;};
            grid.MouseDoubleClick+=(s,e)=>OpenDashboardAlertSelection(grid);return grid;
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
            titleStack.Children.Add(new TextBlock {Text="فهرست زنده از دفترهای محلی",FontSize=10.5,Foreground=Brush("#52665A"),Margin=new Thickness(0,2,0,0)});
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
        private Border DashboardChequeMetric(string title,string accent,out TextBlock value)
        {
            var content=new StackPanel {VerticalAlignment=VerticalAlignment.Center};
            content.Children.Add(new TextBlock {Text=title,FontSize=10.5,FontWeight=FontWeights.SemiBold,Foreground=Brush("#536B5E"),TextWrapping=TextWrapping.Wrap});
            value=new TextBlock {Text="—",FontSize=21,FontWeight=FontWeights.Bold,Foreground=Brush(accent),Margin=new Thickness(0,3,0,0)};
            content.Children.Add(value);
            return new Border {Child=content,MinHeight=64,Padding=new Thickness(10,7,10,7),Margin=new Thickness(0,0,6,5),Background=Brushes.White,BorderBrush=Brush("#D5E4DA"),BorderThickness=new Thickness(1),CornerRadius=new CornerRadius(12)};
        }
        private static Border DashboardChequeFilter(string label,FrameworkElement control)
        {
            var content=new StackPanel {MinWidth=110};
            content.Children.Add(new TextBlock {Text=label,FontSize=10.5,FontWeight=FontWeights.SemiBold,Foreground=Brush("#536B5E"),Margin=new Thickness(1,0,1,3)});
            content.Children.Add(control);
            return new Border {Child=content,Margin=new Thickness(3,2,3,2),Padding=new Thickness(2),Background=Brushes.Transparent};
        }
        private static DataGridTextColumn DashboardChequeColumn(string header,string property,double width,bool localizedNumber=false)
        {
            var binding=new Binding(property);
            if(localizedNumber)binding.Converter=new LocalizedNumberConverter();
            var style=new Style(typeof(TextBlock));
            style.Setters.Add(new Setter(FrameworkElement.FlowDirectionProperty,new Binding("Text")
                {RelativeSource=new RelativeSource(RelativeSourceMode.Self),Converter=new TableDirectionConverter()}));
            style.Setters.Add(new Setter(TextBlock.TextAlignmentProperty,TextAlignment.Right));
            style.Setters.Add(new Setter(FrameworkElement.MarginProperty,new Thickness(5,2,5,2)));
            return new DataGridTextColumn {Header=header,Binding=binding,Width=new DataGridLength(width),
                MinWidth=Math.Min(width,85d),ElementStyle=style};
        }
        private Border DashboardSectionPanel(string title,FrameworkElement content)
        {
            var panel=new DockPanel {FlowDirection=FlowDirection.RightToLeft};
            var heading=new Grid {FlowDirection=FlowDirection.RightToLeft};
            heading.ColumnDefinitions.Add(new ColumnDefinition {Width=new GridLength(4)});
            heading.ColumnDefinitions.Add(new ColumnDefinition {Width=new GridLength(1,GridUnitType.Star)});
            heading.Children.Add(new Border {Background=Brush("#2E8A63"),CornerRadius=new CornerRadius(2),Height=28,VerticalAlignment=VerticalAlignment.Center,Margin=new Thickness(0,0,11,0)});
            var titleBlock=new StackPanel {VerticalAlignment=VerticalAlignment.Center};
            titleBlock.Children.Add(new TextBlock {Text=title,FontSize=17,FontWeight=FontWeights.Bold,Foreground=Brush("#1E4938"),TextWrapping=TextWrapping.Wrap});
            titleBlock.Children.Add(new TextBlock {Text="اطلاعات واقعی از دفترهای محلی؛ مقدار ثبت‌نشده با خط تیره مشخص می‌شود.",FontSize=10.5,Foreground=Brush("#52665A"),Margin=new Thickness(0,2,0,0),TextWrapping=TextWrapping.Wrap});
            Grid.SetColumn(titleBlock,1);heading.Children.Add(titleBlock);
            var header=new Border {Child=heading,Padding=new Thickness(12,8,12,8),Margin=new Thickness(0,0,0,8),Background=Brush("#F3F8F4"),BorderBrush=Brush("#E1EBE4"),BorderThickness=new Thickness(1),CornerRadius=new CornerRadius(12)};
            DockPanel.SetDock(header,Dock.Top);panel.Children.Add(header);panel.Children.Add(content);
            return new Border {Child=panel,Padding=new Thickness(13),Margin=new Thickness(0,6,0,6),Background=Brushes.White,BorderBrush=Brush("#D3E2D8"),BorderThickness=new Thickness(1),CornerRadius=new CornerRadius(17)};
        }
        private void AddDashboardAlertCard(string key,string title,string description,string accent)
        {
            var card=new DashboardAlertCard {Title=title,Description=description,Accent=accent};
            card.CountText=new TextBlock {Text="—",FontSize=22,FontWeight=FontWeights.Bold,Foreground=Brush(accent),VerticalAlignment=VerticalAlignment.Center,Margin=new Thickness(0,0,10,0)};
            card.DetailText=new TextBlock {Text=description,FontSize=10.5,Foreground=Brush("#52665A"),TextWrapping=TextWrapping.Wrap,Margin=new Thickness(0,3,0,0)};
            var copy=new StackPanel();
            copy.Children.Add(new TextBlock {Text=title,FontSize=13,FontWeight=FontWeights.Bold,Foreground=Brush("#214638"),TextWrapping=TextWrapping.Wrap});
            copy.Children.Add(card.DetailText);
            var layout=new Grid {FlowDirection=FlowDirection.RightToLeft};
            layout.ColumnDefinitions.Add(new ColumnDefinition {Width=new GridLength(1,GridUnitType.Star)});
            layout.ColumnDefinitions.Add(new ColumnDefinition {Width=GridLength.Auto});
            layout.Children.Add(copy);Grid.SetColumn(card.CountText,1);layout.Children.Add(card.CountText);
            card.Button=new Button {Content=new Border {Child=layout,Padding=new Thickness(9,7,9,7),Background=Brush("#FBFDFC"),BorderBrush=Brush("#D7E5DC"),BorderThickness=new Thickness(1),CornerRadius=new CornerRadius(11)},
                Background=Brushes.Transparent,BorderThickness=new Thickness(0),Padding=new Thickness(0),Margin=new Thickness(3),MinHeight=66,HorizontalContentAlignment=HorizontalAlignment.Stretch,Cursor=System.Windows.Input.Cursors.Hand,Tag=key};
            card.Button.Click+=(sender,args)=>OpenDashboardAlert(key);
            dashboardAlertCards.Add(key,card);dashboardAlertsPanel.Children.Add(card.Button);
        }
        private void RenderDashboardProduct(DashboardData data,string key)
        {
            if(data==null||dashboardProductSummary==null||dashboardProductMessage==null||dashboardProducts==null)return;
            data.SelectProduct(key);
            dashboardProducts.ItemsSource=DashboardDisplayTable(data.Products,"میانگین فی خرید (وزنی)","میانگین فی فروش (وزنی)");
            if(!data.SelectedProductAvailable)
            {
                dashboardProductSummary.Text="در این بازه محصولی با ردیف فاکتور قطعی ثبت نشده است؛ نمونه یا مقدار نمایشی ساخته نمی‌شود.";
                dashboardProductMessage.Text="موجودی پایان دوره، سود ناخالص و بهای تمام‌شده فقط پس از ثبت دفتر موجودی و تخصیص هزینه قابل محاسبه است: —";
                return;
            }
            string currency=Convert.ToString(dashboardCurrency.SelectedItem);
            dashboardProductSummary.Text="محصول: "+data.SelectedProductLabel+
                "  |  خرید: ناخالص "+JournalMoney(data.SelectedGrossPurchased)+" kg · پیش از افت "+JournalMoney(data.SelectedWeightBeforeLossPurchased)+" kg · افت "+JournalMoney(data.SelectedPurchasedLoss)+" kg · خالص "+JournalMoney(data.SelectedNetPurchased)+" kg"+
                "  |  فروش: ناخالص "+JournalMoney(data.SelectedGrossSold)+" kg · پیش از افت "+JournalMoney(data.SelectedWeightBeforeLossSold)+" kg · افت "+JournalMoney(data.SelectedSoldLoss)+" kg · خالص "+JournalMoney(data.SelectedNetSold)+" kg"+
                "  |  تغییر وزن خالص خرید − فروش: "+JournalMoney(data.SelectedNetMovement)+" kg (بدون موجودی اول دوره)";
            dashboardProductMessage.Text="میانگین وزنی فی خرید "+
                (data.SelectedAveragePurchasePrice.HasValue?JournalMoney(DashboardDisplayAmount(data.SelectedAveragePurchasePrice.Value)):"—")+" و فروش "+
                (data.SelectedAverageSalePrice.HasValue?JournalMoney(DashboardDisplayAmount(data.SelectedAverageSalePrice.Value)):"—")+" "+currency+
                " · میانگین فی و سهم هر گرید بر پایهٔ وزن خالص ردیف‌هاست. سود ناخالص تخمینی/قطعی: —؛ بهای تمام‌شدهٔ فروش در داده‌های فعلی ثبت نشده است.";
        }
        private void RenderDashboardAlerts(DashboardData data)
        {
            if(data==null)return;
            UpdateDashboardAlertCard("confirmed",PersianText.Digits(data.IssuedDocumentCount.ToString(CultureInfo.InvariantCulture)),"سند صادرشده در دورهٔ انتخابی.",true);
            UpdateDashboardAlertCard("review",PersianText.Digits(data.ReviewCount.ToString(CultureInfo.InvariantCulture)),"سند دارای نوع نامشخص، وضعیت غیرقطعی یا پرداخت قدیمی.",true);
            UpdateDashboardAlertCard("weight-difference",PersianText.Digits(data.WeighbridgeDifferenceCount.ToString(CultureInfo.InvariantCulture)),"اختلاف خام وزن/سبد؛ فروشِ پیوندخورده با اختلاف وزن ناخالص تا تطبیق دقیق صادر نمی‌شود؛ سایر اختلاف‌ها برای بازبینی‌اند.",data.WeighbridgeAvailable);
            UpdateDashboardAlertCard("weighbridge-open",data.WeighbridgeAvailable?PersianText.Digits(data.UnconfirmedWeighbridgeCount.ToString(CultureInfo.InvariantCulture)):"—",
                data.WeighbridgeAvailable?"ردیف باسکول بدون وضعیت فاکتورشدهٔ تأییدشده.":"دفتر باسکول خوانده نشد؛ تعداد قابل اعلام نیست.",data.WeighbridgeAvailable);
            UpdateDashboardAlertCard("overdue",PersianText.Digits(data.OverduePaymentCount.ToString(CultureInfo.InvariantCulture)),"پرداخت/وصول تأییدنشده با سررسید تا امروز؛ همهٔ تاریخ‌ها.",true);
            dashboardOperationsStatus.Text="هشدارهای سررسید و باسکول از کل سوابق محلی هستند و از دورهٔ انتخابی جدا می‌مانند. تلورانس اختلاف وزن/تعداد تعریف نشده است؛ اختلاف خام به‌تنهایی مغایرت قطعی نیست و فقط برای بازبینی نمایش داده می‌شود. "+
                (data.WeighbridgeAvailable?"دفتر باسکول خوانده شد.":"خطای دفتر باسکول: "+data.WeighbridgeUnavailableMessage);
        }
        private void UpdateDashboardAlertCard(string key,string count,string detail,bool enabled)
        {
            if(!dashboardAlertCards.TryGetValue(key,out DashboardAlertCard card))return;
            card.CountText.Text=count;card.DetailText.Text=detail;card.Button.IsEnabled=enabled;
            card.Button.ToolTip=enabled?"بازکردن گزارش فیلترشده: "+card.Title:"گزارش در دسترس نیست؛ ابتدا دفتر را بازبینی کنید.";
        }
        private void OpenDashboardActivitySelection()
        {
            if(dashboardActivityTabs==null)return;
            DataGrid grid=dashboardActivityTabs.SelectedIndex==1?dashboardDrafts:
                dashboardActivityTabs.SelectedIndex==2?dashboardPending:dashboardRecent;
            OpenDashboardInvoice(grid);
        }
        private string SynchronizeDashboardDisplayUnit(List<CurrencyDisplayRate> configuredRates)
        {
            string savedUnit=Database.GetSetting("CurrencyUnit","تومان");
            string selectedUnit=CurrencyDisplayService.ResolveDisplayUnit(configuredRates,savedUnit);
            string[] choices=configuredRates.Select(rate=>rate.Name).ToArray();
            dashboardBindingCurrency=true;
            try
            {
                dashboardCurrency.ItemsSource=null;
                dashboardCurrency.Items.Clear();
                dashboardCurrency.ItemsSource=choices;
                dashboardCurrency.SelectedItem=selectedUnit;
            }
            finally{dashboardBindingCurrency=false;}
            return selectedUnit;
        }
        private decimal DashboardDisplayAmount(decimal amountInRial)
        {
            return CurrencyDisplayService.FromRial(amountInRial,dashboardRialPerDisplayUnit);
        }
        private DataView DashboardDisplayTable(DataTable source,params string[] moneyColumns)
        {
            if(source==null)return null;
            DataTable display=source.Copy();
            foreach(string columnName in moneyColumns)
            {
                if(!display.Columns.Contains(columnName))continue;
                foreach(DataRow row in display.Rows)
                    if(row[columnName]!=DBNull.Value)
                        row[columnName]=DashboardDisplayAmount(Convert.ToDecimal(row[columnName],CultureInfo.InvariantCulture));
            }
            return display.DefaultView;
        }
        private void RefreshDashboardChequeRegister(DashboardData data,string displayUnit,decimal rialPerUnit)
        {
            if(dashboardChequeGrid==null)return;
            dashboardChequeEntries=data?.ChequeEntries?.ToList()??new List<ChequeRegisterEntry>();
            foreach(ChequeRegisterEntry entry in dashboardChequeEntries)
            {
                entry.DisplayAmount=CurrencyDisplayService.FromRial(entry.Amount,rialPerUnit);
                entry.Currency=displayUnit;
            }
            string selectedBank=Convert.ToString(dashboardChequeBank?.SelectedItem);
            var banks=dashboardChequeEntries.Where(entry=>!string.IsNullOrWhiteSpace(entry.BankKey))
                .Select(entry=>entry.BankKey).Distinct(StringComparer.CurrentCulture)
                .OrderBy(bank=>bank,StringComparer.CurrentCulture).ToList();
            var bankChoices=new List<string> {"همه بانک‌ها","بدون نام بانک"};bankChoices.AddRange(banks);
            dashboardBindingChequeFilters=true;
            try
            {
                dashboardChequeBank.ItemsSource=bankChoices;
                dashboardChequeBank.SelectedItem=bankChoices.Contains(selectedBank,StringComparer.Ordinal)?selectedBank:bankChoices[0];
            }
            finally{dashboardBindingChequeFilters=false;}
            ApplyDashboardChequeFilters();
        }
        private void DashboardChequeFiltersChanged()
        {
            if(!dashboardBindingChequeFilters)ApplyDashboardChequeFilters();
        }
        private void ResetDashboardChequeFilters()
        {
            dashboardBindingChequeFilters=true;
            try
            {
                dashboardChequeSearch.Text="";
                dashboardChequeDirection.SelectedIndex=0;dashboardChequeState.SelectedIndex=0;
                dashboardChequeDueRange.SelectedIndex=0;dashboardChequeBank.SelectedIndex=0;
            }
            finally{dashboardBindingChequeFilters=false;}
            ApplyDashboardChequeFilters();
        }
        private void ApplyDashboardChequeFilters()
        {
            if(dashboardChequeGrid==null||dashboardChequeSearch==null)return;
            string query=(dashboardChequeSearch.Text??"").Trim();
            string directionSelection=Convert.ToString(dashboardChequeDirection.SelectedItem);
            string stateSelection=Convert.ToString(dashboardChequeState.SelectedItem);
            string bankSelection=Convert.ToString(dashboardChequeBank.SelectedItem);
            string directionKey=directionSelection=="پرداختی"?"outgoing":directionSelection=="دریافتی"?"incoming":directionSelection=="نامشخص"?"unknown":"";
            string stateKey=stateSelection=="در انتظار"?"pending":stateSelection=="تأییدشده"?"confirmed":stateSelection=="نیازمند تطبیق"?"legacy":stateSelection=="نامشخص"?"unknown":"";
            DateTime today=DateTime.Today;
            List<ChequeRegisterEntry> visible=dashboardChequeEntries.Where(entry=>
                (string.IsNullOrEmpty(directionKey)||entry.DirectionKey==directionKey)&&
                (string.IsNullOrEmpty(stateKey)||entry.StateKey==stateKey)&&
                (bankSelection=="همه بانک‌ها"||(bankSelection=="بدون نام بانک"&&string.IsNullOrWhiteSpace(entry.BankKey))||entry.BankKey==bankSelection)&&
                (string.IsNullOrEmpty(query)||entry.SearchText.IndexOf(query,StringComparison.CurrentCultureIgnoreCase)>=0)&&
                MatchesDashboardChequeDueRange(entry,Convert.ToString(dashboardChequeDueRange.SelectedItem),today))
                .OrderBy(entry=>entry.StateKey=="pending"?0:entry.StateKey=="legacy"?1:entry.StateKey=="unknown"?2:3)
                .ThenBy(entry=>entry.DueDateValue.HasValue?0:1)
                .ThenBy(entry=>entry.DueDateValue??DateTime.MaxValue)
                .ThenBy(entry=>entry.DocumentNumber,StringComparer.CurrentCulture).ToList();
            dashboardChequeGrid.ItemsSource=visible;
            int pending=visible.Count(entry=>entry.StateKey=="pending");
            int confirmed=visible.Count(entry=>entry.StateKey=="confirmed");
            int due=pending==0?0:visible.Count(entry=>entry.StateKey=="pending"&&entry.DueDateValue.HasValue&&entry.DueDateValue.Value.Date<=today);
            int review=visible.Count(entry=>entry.StateKey=="legacy"||entry.StateKey=="unknown");
            dashboardChequeTotalCount.Text=PersianText.Digits(visible.Count.ToString(CultureInfo.InvariantCulture));
            dashboardChequePendingCount.Text=PersianText.Digits(pending.ToString(CultureInfo.InvariantCulture));
            dashboardChequeConfirmedCount.Text=PersianText.Digits(confirmed.ToString(CultureInfo.InvariantCulture));
            dashboardChequeDueCount.Text=PersianText.Digits(due.ToString(CultureInfo.InvariantCulture));
            dashboardChequeReviewCount.Text=PersianText.Digits(review.ToString(CultureInfo.InvariantCulture));
            dashboardChequeSummary.Text=visible.Count==0
                ?"با فیلترهای فعلی چکی پیدا نشد؛ در صورت نیاز فیلترها را پاک کنید."
                :"نتایج فعلی: "+PersianText.Digits(visible.Count.ToString(CultureInfo.InvariantCulture))+" ردیف · "+
                    "در انتظار: "+PersianText.Digits(pending.ToString(CultureInfo.InvariantCulture))+" · تأییدشده: "+
                    PersianText.Digits(confirmed.ToString(CultureInfo.InvariantCulture))+" · نیازمند تطبیق/نامشخص: "+
                    PersianText.Digits(review.ToString(CultureInfo.InvariantCulture))+" · سررسید تا امروزِ موارد در انتظار: "+
                    PersianText.Digits(due.ToString(CultureInfo.InvariantCulture));
            List<ChequeRegisterEntry> pendingEntries=visible.Where(entry=>entry.StateKey=="pending").ToList();
            decimal pendingDisplayTotal=pendingEntries.Sum(entry=>entry.DisplayAmount);
            string displayUnit=pendingEntries.FirstOrDefault()?.Currency ?? Convert.ToString(dashboardCurrency?.SelectedItem) ?? "";
            dashboardChequeAmounts.Text=pendingEntries.Count==0
                ?"مبلغ چک‌های در انتظار در این فیلتر: —"
                :"جمع مبلغ نمایشی چک‌های در انتظار (نمایشی؛ نه پرداخت قطعی): "+JournalMoney(pendingDisplayTotal)+" "+displayUnit;
        }
        private static bool MatchesDashboardChequeDueRange(ChequeRegisterEntry entry,string selection,DateTime today)
        {
            if(string.IsNullOrWhiteSpace(selection)||selection=="همه سررسیدها")return true;
            if(selection=="بدون سررسید")return !entry.DueDateValue.HasValue;
            if(entry.StateKey!="pending"||!entry.DueDateValue.HasValue)return false;
            DateTime due=entry.DueDateValue.Value.Date;
            if(selection=="سررسید تا امروز · در انتظار")return due<=today.Date;
            if(selection=="امروز · در انتظار")return due==today.Date;
            if(selection=="۷ روز آینده · در انتظار")return due>today.Date&&due<=today.Date.AddDays(7);
            if(selection=="باقی‌ماندهٔ ماه جاری شمسی · در انتظار")
            {
                var calendar=new PersianCalendar();
                DateTime monthStart=calendar.ToDateTime(calendar.GetYear(today),calendar.GetMonth(today),1,0,0,0,0).Date;
                DateTime monthEnd=calendar.AddMonths(monthStart,1).Date.AddDays(-1);
                return due>=today.Date&&due>=monthStart&&due<=monthEnd;
            }
            return true;
        }
        private void OpenDashboardChequeSelection()
        {
            if(!(dashboardChequeGrid?.SelectedItem is ChequeRegisterEntry selected))
            {
                if(dashboardChequeSummary!=null)dashboardChequeSummary.Text="ابتدا یک چک را از فهرست انتخاب کنید.";
                return;
            }
            if(string.IsNullOrWhiteSpace(selected.OwnerUid))
            {
                dashboardChequeSummary.Text="پیوند سند برای این ردیف در دسترس نیست.";return;
            }
            try
            {
                if(selected.OwnerType=="misc-purchase")OpenMiscPurchaseWindow(selected.OwnerUid);
                else if(selected.OwnerType=="invoice")
                {
                    bool returnToDashboardAfterSettlement=dashboardActive||returnToDashboard;
                    if(OpenStoredInvoice(selected.OwnerUid))
                    {
                        Settlement_Click(this,new RoutedEventArgs());
                        returnToDashboard=returnToDashboardAfterSettlement;
                    }
                }
                else dashboardChequeSummary.Text="نوع سند پیوندشده برای بازکردن شناخته‌شده نیست.";
            }
            catch(Exception ex){dashboardChequeSummary.Text="بازکردن سند انجام نشد: "+ex.Message;}
        }
        private void OpenDashboardAlert(string key)
        {
            if(dashboardData==null)return;
            var filtered=dashboardData.AlertRows.Clone();
            foreach(DataRow row in dashboardData.AlertRows.Rows)
                if(string.Equals(Convert.ToString(row["نوع هشدار"]),key,StringComparison.Ordinal))filtered.ImportRow(row);
            foreach(DataRow row in filtered.Rows)
                foreach(string column in new[]{"مبلغ","مانده"})
                    if(filtered.Columns.Contains(column)&&row[column]!=DBNull.Value)
                        row[column]=DashboardDisplayAmount(Convert.ToDecimal(row[column],CultureInfo.InvariantCulture));
            filtered.DefaultView.Sort="[تاریخ مرتب‌سازی] DESC, [شماره] DESC";
            string title=key=="confirmed"?"اسناد صادرشده":key=="review"?"اسناد نیازمند بررسی":key=="weight-difference"?"اختلاف خام باسکول و فاکتور · بازبینی دستی":key=="weighbridge-open"?"ردیف‌های باسکول تأییدنشده":"پرداخت‌های سررسیدشده";
            string explanation=filtered.Rows.Count==0?"در این فیلتر موردی ثبت نشده است؛ مقدار نمونه نمایش داده نمی‌شود.":
                "این گزارش فقط موارد همین هشدار را نشان می‌دهد. برای بازکردن سند یا ردیف، آن را انتخاب کنید. "+
                (key=="weight-difference"?"در فاکتور فروشِ پیوندخورده، وزن ناخالص هر قلم باید دقیقاً با خروج باسکول برابر باشد و اختلاف مانع صدور است؛ اختلاف تعداد سبد و سایر موارد در گزارش برای بازبینی می‌ماند.":"");
            ShowInline(BuildDashboardAlertReport(title,explanation,filtered),"گزارش هشدار · "+title);
        }
        private FrameworkElement BuildDashboardAlertReport(string title,string explanation,DataTable data)
        {
            var root=new DockPanel {Margin=new Thickness(12),FlowDirection=FlowDirection.RightToLeft};
            var heading=new StackPanel {Margin=new Thickness(3,0,3,8)};
            heading.Children.Add(new TextBlock {Text=title,FontSize=21,FontWeight=FontWeights.Bold,Foreground=Brush("#174B3D"),TextWrapping=TextWrapping.Wrap});
            heading.Children.Add(new TextBlock {Text=explanation,FontSize=12,Foreground=Brush("#52665A"),Margin=new Thickness(1,4,1,4),TextWrapping=TextWrapping.Wrap});
            var open=new Button {Content="بازکردن سند یا ردیف منتخب",MinHeight=36,HorizontalAlignment=HorizontalAlignment.Left};
            var grid=DashboardTable();grid.ItemsSource=data.DefaultView;
            open.Click+=(sender,args)=>OpenDashboardAlertSelection(grid);
            heading.Children.Add(open);DockPanel.SetDock(heading,Dock.Top);root.Children.Add(heading);root.Children.Add(grid);
            return root;
        }
        private void OpenDashboardAlertSelection(DataGrid grid)
        {
            if(!(grid?.SelectedItem is DataRowView selected))return;
            string record=selected.Row.Table.Columns.Contains("شناسه باسکول")?Convert.ToString(selected["شناسه باسکول"]):"";
            if(!string.IsNullOrWhiteSpace(record))
            {
                ShowInline(WeighbridgeTemplateEditor(record),"دفتر باسکول · بازبینی ردیف منتخب هشدار");
                return;
            }
            string uid=selected.Row.Table.Columns.Contains("شناسه")?Convert.ToString(selected["شناسه"]):"";
            if(!string.IsNullOrWhiteSpace(uid)){OpenDashboardInvoice(grid);return;}
            dashboardMessage.Text="ردیف یا سند پیوندشده برای بازکردن موجود نیست.";
        }
        private bool HasPendingInvoiceContent()
        {
            if(invoice==null || invoice.Status!="پیش‌نویس")return false;
            bool linesCommitted=LinesGrid==null || CommitGrid(LinesGrid);
            bool paymentsCommitted=PaymentsGrid==null || CommitGrid(PaymentsGrid);
            if(!linesCommitted || !paymentsCommitted)return true;
            return !string.Equals(CaptureDraftFingerprint(),savedDraftFingerprint,StringComparison.Ordinal) ||
                (!currentInvoicePersisted && HasMeaningfulInvoiceContent());
        }

        private void MarkInvoiceDraftBaseline(bool persisted)
        {
            currentInvoicePersisted=persisted;
            savedDraftFingerprint=CaptureDraftFingerprint();
        }

        private bool HasMeaningfulInvoiceContent()
        {
            if(invoice==null)return false;
            bool hasLineContent=invoice.Lines?.Any(line=>line!=null &&
                 (!string.IsNullOrWhiteSpace(line.ProductName) || !string.IsNullOrWhiteSpace(line.CargoNameSnapshot) ||
                  !string.IsNullOrWhiteSpace(line.GradeSnapshot) || !string.IsNullOrWhiteSpace(line.BasketName) ||
                 line.CargoId.HasValue || line.BasketId.HasValue || line.BasketCount!=0 || line.GrossWeight!=0m ||
                 line.TarePerBasket!=0m || line.LossPercent!=0m || line.Price!=0m || line.AbsoluteLossKg.HasValue ||
                 !string.IsNullOrWhiteSpace(line.WeighbridgeRecordId)))==true;
            return hasLineContent || (invoice.Payments?.Count??0)>0 || invoice.CustomerId!=0 ||
                !string.IsNullOrWhiteSpace(invoice.CustomerName) || !string.IsNullOrWhiteSpace(invoice.CustomerCode) ||
                !string.IsNullOrWhiteSpace(invoice.CustomerPhone) || !string.IsNullOrWhiteSpace(invoice.Notes) ||
                !string.IsNullOrWhiteSpace(invoice.Options?.VehiclePlate) || !string.IsNullOrWhiteSpace(invoice.Options?.DestinationCity) ||
                !string.IsNullOrWhiteSpace(CustomerCombo?.Text) || !string.IsNullOrWhiteSpace(NotesBox?.Text) ||
                !string.IsNullOrWhiteSpace(InvoiceVehiclePlateControl?.Plate) || !string.IsNullOrWhiteSpace(InvoiceDestinationCityBox?.Text);
        }

        private string CaptureDraftFingerprint()
        {
            var value=new StringBuilder();
            if(invoice==null)return value.ToString();
            AppendDraftFingerprintPart(value,invoice.Uid);
            AppendDraftFingerprintPart(value,invoice.InvoiceNumber);
            AppendDraftFingerprintPart(value,invoice.IssueDate);
            AppendDraftFingerprintPart(value,invoice.CustomerId);
            AppendDraftFingerprintPart(value,invoice.CustomerName);
            AppendDraftFingerprintPart(value,invoice.CustomerCode);
            AppendDraftFingerprintPart(value,invoice.CustomerPhone);
            AppendDraftFingerprintPart(value,invoice.DiscountAmount);
            AppendDraftFingerprintPart(value,invoice.ExtraCost);
            AppendDraftFingerprintPart(value,invoice.RoundingUnit);
            AppendDraftFingerprintPart(value,invoice.RoundingDirection);
            AppendDraftFingerprintPart(value,invoice.Notes);
            AppendDraftFingerprintPart(value,invoice.Status);
            AppendDraftFingerprintPart(value,invoice.SettlementRevision);
            AppendDraftFingerprintPart(value,invoice.Options?.ToJson());
            AppendDraftFingerprintPart(value,invoice.Lines?.Count??0);
            if(invoice.Lines!=null)
                foreach(InvoiceLine line in invoice.Lines)
                {
                    AppendDraftFingerprintPart(value,line==null?null:line.ProductName);
                    if(line==null)continue;
                    AppendDraftFingerprintPart(value,line.CargoNameSnapshot);
                    AppendDraftFingerprintPart(value,line.GradeSnapshot);
                    AppendDraftFingerprintPart(value,line.BasketName);
                    AppendDraftFingerprintPart(value,line.CargoId);
                    AppendDraftFingerprintPart(value,line.BasketId);
                    AppendDraftFingerprintPart(value,line.BasketCount);
                    AppendDraftFingerprintPart(value,line.GrossWeight);
                    AppendDraftFingerprintPart(value,line.TarePerBasket);
                    AppendDraftFingerprintPart(value,line.LossPercent);
                    AppendDraftFingerprintPart(value,line.Price);
                    AppendDraftFingerprintPart(value,line.AbsoluteLossKg);
                    AppendDraftFingerprintPart(value,line.NetWeight);
                    AppendDraftFingerprintPart(value,line.BillableNetWeight);
                    AppendDraftFingerprintPart(value,line.Amount);
                    AppendDraftFingerprintPart(value,line.RoundingStep);
                    AppendDraftFingerprintPart(value,line.RoundingDirectionSnapshot);
                    AppendDraftFingerprintPart(value,line.WeighbridgeRecordId);
                    AppendDraftFingerprintPart(value,line.WeighbridgePayloadHashSnapshot);
                    AppendDraftFingerprintPart(value,line.WeighbridgeInvoiceUidSnapshot);
                    AppendDraftFingerprintPart(value,line.WeighbridgeEventDateFA);
                }
            AppendDraftFingerprintPart(value,invoice.Payments?.Count??0);
            if(invoice.Payments!=null)
                foreach(Payment payment in invoice.Payments)
                {
                    AppendDraftFingerprintPart(value,payment?.Method);
                    if(payment==null)continue;
                    AppendDraftFingerprintPart(value,payment.Amount);
                    AppendDraftFingerprintPart(value,payment.PaymentDate);
                    AppendDraftFingerprintPart(value,payment.Bank);
                    AppendDraftFingerprintPart(value,payment.TrackingCode);
                    AppendDraftFingerprintPart(value,payment.ChequeNumber);
                    AppendDraftFingerprintPart(value,payment.DueDate);
                    AppendDraftFingerprintPart(value,payment.Notes);
                    AppendDraftFingerprintPart(value,payment.ConfirmationState);
                    AppendDraftFingerprintPart(value,payment.EvidenceKey);
                    AppendDraftFingerprintPart(value,payment.HasReceiptEvidence);
                }
            AppendDraftFingerprintPart(value,invoice.BankTransactionAllocations?.Count??0);
            if(invoice.BankTransactionAllocations!=null)
                foreach(BankTransactionAllocation allocation in invoice.BankTransactionAllocations)
                {
                    AppendDraftFingerprintPart(value,allocation?.TransactionId);
                    if(allocation==null)continue;
                    AppendDraftFingerprintPart(value,allocation.AllocationId);
                    AppendDraftFingerprintPart(value,allocation.InvoiceUid);
                    AppendDraftFingerprintPart(value,allocation.InvoiceNumber);
                    AppendDraftFingerprintPart(value,allocation.CustomerCode);
                    AppendDraftFingerprintPart(value,allocation.TransactionDate);
                    AppendDraftFingerprintPart(value,allocation.Direction);
                    AppendDraftFingerprintPart(value,allocation.Amount);
                    AppendDraftFingerprintPart(value,allocation.Currency);
                    AppendDraftFingerprintPart(value,allocation.Bank);
                    AppendDraftFingerprintPart(value,allocation.Reference);
                    AppendDraftFingerprintPart(value,allocation.Description);
                    AppendDraftFingerprintPart(value,allocation.ConfirmationState);
                    AppendDraftFingerprintPart(value,allocation.IsLinked);
                }
            AppendDraftFingerprintPart(value,InvoiceNumberBox?.Text);
            AppendDraftFingerprintPart(value,IssueDateBox?.Text);
            AppendDraftFingerprintPart(value,CustomerCombo?.Text);
            AppendDraftFingerprintPart(value,(CustomerCombo?.SelectedItem as Customer)?.Id);
            AppendDraftFingerprintPart(value,DiscountBox?.Text);
            AppendDraftFingerprintPart(value,TaxRateBox?.Text);
            AppendDraftFingerprintPart(value,ExtraCostBox?.Text);
            AppendDraftFingerprintPart(value,NotesBox?.Text);
            AppendDraftFingerprintPart(value,InvoiceVehiclePlateControl?.Plate);
            AppendDraftFingerprintPart(value,InvoiceDestinationCityBox?.Text);
            AppendDraftFingerprintPart(value,RoundingCombo?.SelectedIndex);
            AppendDraftFingerprintPart(value,(RoundingCombo?.SelectedItem as ComboBoxItem)?.Tag);
            AppendDraftFingerprintPart(value,RoundingDirectionCombo?.SelectedIndex);
            AppendDraftFingerprintPart(value,(RoundingDirectionCombo?.SelectedItem as ComboBoxItem)?.Tag);
            AppendDraftFingerprintPart(value,KindCombo?.SelectedIndex);
            AppendDraftFingerprintPart(value,KindCombo?.Text);
            AppendDraftFingerprintPart(value,SaleModeChoice?.SelectedIndex);
            AppendDraftFingerprintPart(value,SaleModeChoice?.Text);
            return value.ToString();
        }

        private static void AppendDraftFingerprintPart(StringBuilder target,object part)
        {
            if(part==null){target.Append("N;");return;}
            string text;
            if(part is decimal decimalValue)text=decimalValue.ToString("G29",CultureInfo.InvariantCulture);
            else if(part is DateTime dateValue)text=dateValue.ToString("o",CultureInfo.InvariantCulture);
            else if(part is bool boolValue)text=boolValue?"1":"0";
            else text=Convert.ToString(part,CultureInfo.InvariantCulture)??"";
            target.Append('V').Append(text.Length.ToString(CultureInfo.InvariantCulture)).Append(':').Append(text).Append(';');
        }
        private bool OpenStoredInvoice(string uid)
        {
            if (!UserSecurityService.HasPermission(AppPermission.ViewInvoices))
            {
                UiNotice.Show("این حساب اجازهٔ مشاهدهٔ فاکتور را ندارد.", "دسترسی محدود");
                return false;
            }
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
            int version=++dashboardGeneration;int range=Math.Max(0,dashboardPeriod.SelectedIndex);string currency=null;decimal rialPerDisplayUnit=1m;
            var today=DateTime.Today;var calendar=new PersianCalendar();
            DateTime? start=range==0?today.Date:range==1?calendar.ToDateTime(calendar.GetYear(today),calendar.GetMonth(today),1,0,0,0,0):(DateTime?)null;
            DateTime? end=range<2?today.Date:(DateTime?)null;
            string[] rangeLabels={"امروز","ماه شمسی جاری","همهٔ تاریخ‌ها"};
            dashboardDateInfo.Text="امروز: "+PersianText.Digits(Core.JalaliDate.Format(today))+" · بازهٔ نمایش: "+rangeLabels[Math.Min(range,rangeLabels.Length-1)];
            dashboardMessage.Text="در حال بازخوانی…";
            try
            {
                List<CurrencyDisplayRate> displayRates=CurrencyDisplayService.LoadRates();
                currency=SynchronizeDashboardDisplayUnit(displayRates);
                rialPerDisplayUnit=CurrencyDisplayService.RialPerUnit(displayRates,currency);
                dashboardRialPerDisplayUnit=rialPerDisplayUnit;
                DashboardData result;
                await dashboardReadGate.WaitAsync();
                try
                {
                    if(dashboardClosed||version!=dashboardGeneration)return;
                    result=await Task.Run(()=>DashboardData.Build(OperationalLedger.Read(true,true),currency,start,end,range,today));
                }
                finally{dashboardReadGate.Release();}
                if(dashboardClosed||version!=dashboardGeneration)return;
                dashboardData=result;RenderDashboardAnalytics(result,currency,rialPerDisplayUnit);RefreshDashboardChequeRegister(result,currency,rialPerDisplayUnit);dashboardCards.Children.Clear();
                var metricCards=new[]{
                    new {Title="خرید کل صادرشده",Value=JournalMoney(DashboardDisplayAmount(result.Purchases))+" "+currency,Accent="#24775B",IconKey="IconBasket",Detail="فاکتور خرید + خرید متفرقه"},
                    new {Title="فروش صادرشده",Value=JournalMoney(DashboardDisplayAmount(result.Sales))+" "+currency,Accent="#4B83B4",IconKey="IconInvoice",Detail="فقط فاکتورهای صادرشده"},
                    new {Title="مطالبات",Value=JournalMoney(DashboardDisplayAmount(result.Receivables))+" "+currency,Accent="#C18423",IconKey="IconReport",Detail="ماندهٔ دریافتنی اسناد قطعی"},
                    new {Title="بدهی",Value=JournalMoney(DashboardDisplayAmount(result.Payables))+" "+currency,Accent="#A9535C",IconKey="IconBank",Detail="ماندهٔ پرداختنی اسناد قطعی"},
                    new {Title="وزن خالص خرید",Value=JournalMoney(result.NetPurchased)+" کیلوگرم",Accent="#327B70",IconKey="IconProduct",Detail="وزن قابل فروش پس از افت و گردکردن"},
                    new {Title="وزن خالص فروش",Value=JournalMoney(result.NetSold)+" کیلوگرم",Accent="#3D82A0",IconKey="IconProduct",Detail="وزن خالص ردیف‌های فروش قطعی"},
                    new {Title="پرداخت منظورشده در مانده",Value=JournalMoney(DashboardDisplayAmount(result.Paid))+" "+currency,Accent="#387C66",IconKey="IconMoney",Detail="برای اسناد همین بازه؛ بر پایهٔ ماندهٔ فعلی"},
                    new {Title="دریافت منظورشده در مانده",Value=JournalMoney(DashboardDisplayAmount(result.Received))+" "+currency,Accent="#3D82A0",IconKey="IconMoney",Detail="برای اسناد همین بازه؛ بر پایهٔ ماندهٔ فعلی"},
                    new {Title="خرید متفرقه",Value=JournalMoney(DashboardDisplayAmount(result.MiscPurchases))+" "+currency,Accent="#B17A28",IconKey="IconArchive",Detail="داخل خرید کل؛ جدا از فاکتور کالا"},
                    new {Title="سبد خرید ثبت‌شده",Value=JournalMoney(result.Baskets)+" عدد",Accent="#6674A2",IconKey="IconBasket",Detail="جمع تعداد سبد در فاکتورهای خرید قطعی"},
                    new {Title="موجودی پایان دوره",Value="—",Accent="#6674A2",IconKey="IconBasket",Detail="دفتر موجودی و موجودی اول دوره ثبت نشده"},
                    new {Title="افت وزن خرید / فروش",Value=JournalMoney(result.PurchasedLoss)+" / "+JournalMoney(result.SoldLoss)+" کیلوگرم",Accent="#806A91",IconKey="IconReport",Detail="به‌ترتیب خرید و سپس فروش"}};
                foreach(var card in metricCards)
                {
                    var cardGrid=new Grid {FlowDirection=FlowDirection.RightToLeft};
                    cardGrid.ColumnDefinitions.Add(new ColumnDefinition {Width=GridLength.Auto});
                    cardGrid.ColumnDefinitions.Add(new ColumnDefinition {Width=new GridLength(1,GridUnitType.Star)});
                    var iconBadge=new Border {Width=38,Height=38,CornerRadius=new CornerRadius(13),Background=Brush(card.Accent),VerticalAlignment=VerticalAlignment.Top,Margin=new Thickness(0,0,10,0)};
                    iconBadge.Child=new Image {Source=TryFindResource(card.IconKey) as ImageSource,Width=22,Height=22,Stretch=Stretch.Uniform};
                    cardGrid.Children.Add(iconBadge);
                    var text=new StackPanel {VerticalAlignment=VerticalAlignment.Center};
                    text.Children.Add(new TextBlock {Text=card.Title,Foreground=Brush("#536B5E"),FontSize=12,FontWeight=FontWeights.SemiBold,TextWrapping=TextWrapping.Wrap});
                    text.Children.Add(new TextBlock {Text=card.Value,Foreground=Brush("#183F32"),FontSize=19,FontWeight=FontWeights.Bold,Margin=new Thickness(0,4,0,0),TextWrapping=TextWrapping.Wrap});
                    text.Children.Add(new TextBlock {Text=card.Detail,Foreground=Brush("#52665A"),FontSize=10.5,Margin=new Thickness(0,4,0,0),TextWrapping=TextWrapping.Wrap});
                    Grid.SetColumn(text,1);cardGrid.Children.Add(text);
                    dashboardCards.Children.Add(new Border {Child=cardGrid,MinHeight=88,Padding=new Thickness(11,10,11,10),Margin=new Thickness(0,0,7,7),Background=Brushes.White,BorderBrush=Brush("#D5E4DA"),BorderThickness=new Thickness(1),CornerRadius=new CornerRadius(15),Effect=new System.Windows.Media.Effects.DropShadowEffect {Color=Colors.Black,BlurRadius=10,ShadowDepth=1,Opacity=0.07},ToolTip=card.Title+" · "+card.Detail});
                }
                dashboardRecent.ItemsSource=DashboardDisplayTable(result.Recent,"مبلغ","مانده");dashboardDrafts.ItemsSource=DashboardDisplayTable(result.Drafts,"مبلغ","مانده");dashboardPending.ItemsSource=DashboardDisplayTable(result.Pending,"مبلغ");
                dashboardBindingProduct=true;dashboardProductChoice.ItemsSource=result.ProductChoices;dashboardProductChoice.SelectedIndex=result.ProductChoices.Count>0?0:-1;dashboardProductChoice.IsEnabled=result.ProductChoices.Count>0;dashboardBindingProduct=false;
                RenderDashboardProduct(result,(dashboardProductChoice.SelectedItem as DashboardProductChoice)?.Key);RenderDashboardAlerts(result);
                dashboardMessage.Text=(result.Recent.Rows.Count==0?"در این بازه فعالیت ثبت‌شده‌ای وجود ندارد. ":"")+"مبالغ خرید و فروش از اسناد صادرشدهٔ بازه و با مبنای ریالی‌اند؛ برچسب ارز سند آن‌ها را تفکیک نمی‌کند و همه به واحد نمایش انتخابی تبدیل می‌شوند؛ پیش‌نویس‌ها جدا هستند. وزن‌ها از ردیف‌های واقعی فاکتور و پس از محاسبهٔ افت خوانده می‌شوند. خرید متفرقه در خرید کل منظور شده است. پرداخت/دریافت مربوط به همین اسناد و بر پایهٔ ماندهٔ فعلی است، نه لزوماً جمع پرداخت‌های انجام‌شده در همین بازه. دریافت قطعی فروش فقط پرداخت تأییدشده با تاریخ واقعی تا امروز است؛ Legacy، بی‌تاریخ و آینده در ماندهٔ قطعی فروش نمی‌آیند."+(result.UnknownCount>0?" "+PersianText.Digits(result.UnknownCount.ToString(CultureInfo.InvariantCulture))+" سند با نوع نامشخص از جمع مالی خارج و برای بررسی علامت‌گذاری شد.":"")+(result.LegacyCount>0?" پرداخت‌های Legacy در فهرست پیگیری با برچسب نیازمند تطبیق می‌آیند؛ اثر تاریخی آن‌ها در ماندهٔ خرید حفظ می‌شود، اما در دریافت قطعی فروش منظور نمی‌شوند.":"")+" موجودی پایان دوره در دفتر جاری ثبت نمی‌شود و با خط تیره نمایش داده شده است.";
            }
            catch(Exception ex){if(!dashboardClosed&&version==dashboardGeneration){dashboardData=null;dashboardCards.Children.Clear();foreach(var grid in new[]{dashboardRecent,dashboardDrafts,dashboardPending,dashboardProducts})grid.ItemsSource=null;dashboardChequeEntries=new List<ChequeRegisterEntry>();if(dashboardChequeGrid!=null)dashboardChequeGrid.ItemsSource=null;foreach(TextBlock count in new[]{dashboardChequeTotalCount,dashboardChequePendingCount,dashboardChequeConfirmedCount,dashboardChequeDueCount,dashboardChequeReviewCount})if(count!=null)count.Text="—";if(dashboardChequeSummary!=null)dashboardChequeSummary.Text="دفتر چک بازخوانی نشد.";if(dashboardChequeAmounts!=null)dashboardChequeAmounts.Text="";dashboardMessage.Text="بازخوانی میزکار انجام نشد: "+ex.Message;}}
        }
    }
}
