using System;
using System.Data;
using System.Globalization;
using System.Linq;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Media;
using MazandashtInvoiceStudio.Services;
namespace MazandashtInvoiceStudio
{
    public partial class MainWindow
    {
        private bool dashboardActive,returnToDashboard,dashboardClosed;
        private int dashboardGeneration;
        private Task dashboardLoading=Task.CompletedTask;
        private readonly System.Threading.SemaphoreSlim dashboardReadGate=new System.Threading.SemaphoreSlim(1,1);
        private ComboBox dashboardCurrency,dashboardPeriod;
        private TextBlock dashboardMessage;
        private UniformGrid dashboardCards;
        private readonly ContentControl overview=new ContentControl {HorizontalContentAlignment=HorizontalAlignment.Stretch};
        private string reportNote;
        private Border FlowOverview(DashboardData data)
        {
            var amounts=new decimal[]{data.Purchases,data.Sales,data.Paid,data.Received};
            var labels=new[]{"خرید ثبت‌شده","فروش ثبت‌شده","پرداخت ثبت‌شده","دریافت ثبت‌شده"};
            var palette=new[]{"#66DCC1","#91BFFF","#FFD086","#C6BCFF"};
            decimal peak=amounts.Max(v=>Math.Abs(v));
            var body=new StackPanel();
            body.Children.Add(new TextBlock {Text="گردش مالی   ·   "+reportPeriod+"   /   "+reportUnit,
                FontSize=16,FontWeight=FontWeights.Bold,Foreground=Brushes.White,Margin=new Thickness(0,0,0,6)});
            var rows=new Grid();
            rows.ColumnDefinitions.Add(new ColumnDefinition {Width=GridLength.Auto});
            rows.ColumnDefinitions.Add(new ColumnDefinition());
            rows.ColumnDefinitions.Add(new ColumnDefinition {Width=GridLength.Auto});
            for(int i=0;i<4;i++)
            {
                rows.RowDefinitions.Add(new RowDefinition {Height=GridLength.Auto});
                double fraction=peak==0?0:(double)(Math.Abs(amounts[i])/peak);
                var track=new Grid {Height=8,Margin=new Thickness(20,0,20,0),VerticalAlignment=VerticalAlignment.Center};
                track.ColumnDefinitions.Add(new ColumnDefinition {Width=new GridLength(fraction,GridUnitType.Star)});
                track.ColumnDefinitions.Add(new ColumnDefinition {Width=new GridLength(1-fraction,GridUnitType.Star)});
                var bg=new Border {Background=Brush("#355665"),CornerRadius=new CornerRadius(4)};
                Grid.SetColumnSpan(bg,2);track.Children.Add(bg);
                track.Children.Add(new Border {Background=Brush(palette[i]),CornerRadius=new CornerRadius(4)});
                var name=new TextBlock {Text=labels[i],Foreground=Brush("#E0F5F5"),VerticalAlignment=VerticalAlignment.Center};
                var amount=new TextBlock {Text=JournalMoney(amounts[i]),FlowDirection=FlowDirection.LeftToRight,
                    FontWeight=FontWeights.SemiBold,FontSize=16,Foreground=Brushes.White,Margin=new Thickness(0,1,0,1)};
                Grid.SetColumn(track,1);Grid.SetColumn(amount,2);
                foreach(var element in new FrameworkElement[]{name,track,amount}){Grid.SetRow(element,i);rows.Children.Add(element);}
            }
            body.Children.Add(rows);
            return new Border {Child=body,CornerRadius=new CornerRadius(16),Padding=new Thickness(20,12,20,12),Margin=new Thickness(4,12,4,0),
                Background=new LinearGradientBrush(Color.FromRgb(14,42,58),Color.FromRgb(10,83,84),12)};
        }
        private DataGrid dashboardRecent,dashboardDrafts,dashboardPending,dashboardProducts;
        private DashboardData dashboardData;
        private void RevealPanel(FrameworkElement panel)
        {
            if(!IsLoaded || !SystemParameters.ClientAreaAnimation)return;
            int level=appliedVisualLevel;
            if(level<=0)return;
            StartVisualAnimation(panel,UIElement.OpacityProperty,0.65,1,level);
            if(level==2)
            {
                var slide=new TranslateTransform();
                panel.RenderTransform=slide;
                StartVisualAnimation(slide,TranslateTransform.YProperty,8,0,level);
            }
        }
        private void ShowDashboard()
        {
            CloseNavigation();if(InlinePanel.Visibility==Visibility.Visible)InlineClose_Click(this,new RoutedEventArgs());
            ShowDashboardCore();
        }
        private void ShowDashboardCore()
        {
            QuickPanel.Visibility=Visibility.Collapsed;
            RevealPanel(DashboardHost);
            EnsureDashboard();dashboardActive=true;returnToDashboard=true;
            InvoiceScroll.Visibility=Visibility.Collapsed;InvoiceControls.Visibility=Visibility.Collapsed;InvoiceWorkspace.Visibility=Visibility.Collapsed;InlinePanel.Visibility=Visibility.Collapsed;
            DashboardScroll.Visibility=Visibility.Visible;DashboardHost.Visibility=Visibility.Visible;PageCaption.Text="میزکار";RefreshBrand();
            if(IsLoaded)dashboardLoading=RefreshDashboard();
        }
        private void ResumeInvoice_Click(object sender, RoutedEventArgs e)
        {
            CloseNavigation();
            ShowInvoiceEditor();
        }

        private void ShowInvoiceEditor()
        {
            returnToDashboard=false;dashboardActive=false;
            if(InlinePanel.Visibility==Visibility.Visible)InlineClose_Click(this,new RoutedEventArgs());
            RestoreWorkspaceRoute();
        }
        private void RestoreWorkspaceRoute()
        {
            if(returnToDashboard){ShowDashboardCore();return;}
            dashboardActive=false;DashboardScroll.Visibility=Visibility.Collapsed;DashboardHost.Visibility=Visibility.Collapsed;InlinePanel.Visibility=Visibility.Collapsed;
            InvoiceScroll.Visibility=Visibility.Visible;InvoiceWorkspace.Visibility=Visibility.Visible;InvoiceControls.Visibility=Visibility.Visible;
            RevealPanel(InvoiceWorkspace);
            PageCaption.Text=invoice?.Options.Kind=="sale"?"فروش":"خرید";RefreshBrand();
        }
        private void RefreshBrand()
        {BrandTitle.Text=Database.GetSetting("IssuerName","مازندشت");BrandSlogan.Text=Database.GetSetting("IssuerSlogan","دقت در وزن، شفافیت در حساب");}
        private void EnsureDashboard()
        {
            if(DashboardHost.Content!=null)return;
            var root=new StackPanel {Margin=new Thickness(18,10,18,24)};

            var title=new TextBlock {Text="مرور عملیات",FontSize=22,FontWeight=FontWeights.Bold,Foreground=Brush("#102F40")};root.Children.Add(title);
            root.Children.Add(new TextBlock {Text="واحد نمایش و بازهٔ زمانی گزارش‌ها را انتخاب کنید.",Foreground=Brush("#506A7C"),Margin=new Thickness(0,4,0,14)});
            var tools=new WrapPanel();dashboardCurrency=Choice(new[]{"ریال","تومان","دلار","یورو"});string displayCode=Database.GetSetting("DisplayCurrencyCode","IRR");dashboardCurrency.SelectedItem=displayCode=="TOMAN"?"تومان":displayCode=="USD"?"دلار":displayCode=="EUR"?"یورو":"ریال";dashboardPeriod=Choice(new[]{"امروز","ماه جاری","همهٔ تاریخ‌ها"},1);
            var refresh=new Button {Style=(Style)FindResource("SoftAction"), ContentTemplate=(DataTemplate)FindResource("GlyphRefresh"), Content="بازخوانی"};var purchase=new Button {Style=(Style)FindResource("SoftAction"), ContentTemplate=(DataTemplate)FindResource("GlyphBuy"), Content="ثبت فاکتور خرید",Background=Brush("#096F63"),Foreground=Brushes.White};var sale=new Button {Style=(Style)FindResource("SoftAction"), ContentTemplate=(DataTemplate)FindResource("GlyphSell"), Content="ثبت فاکتور فروش"};var resume=new Button {Style=(Style)FindResource("SoftAction"), ContentTemplate=(DataTemplate)FindResource("GlyphEdit"), Content="ادامهٔ فاکتور باز"};
            webExport=new Button {Content="ذخیرهٔ گزارش وب",ToolTip="خروجی آفلاین از اطلاعات همین بازه، شامل نام طرف‌حساب‌ها",IsEnabled=false,
                Style=(Style)FindResource("SoftAction"),ContentTemplate=(DataTemplate)FindResource("GlyphSave")};
            webExport.Click+=SaveWebReport;
            webExport.Visibility=typeof(MainWindow).Assembly.GetManifestResourceInfo("Mazan.Report")==null?Visibility.Collapsed:Visibility.Visible;
            var display=new Button {Content="نمایشگر دوم و اسلایدها",Style=(Style)FindResource("SoftAction"),ContentTemplate=(DataTemplate)FindResource("GlyphEye")};
            display.Click+=(s,e)=>OpenWall();
            foreach(var item in new FrameworkElement[]{dashboardCurrency,dashboardPeriod,refresh,purchase,sale,resume,display,webExport})tools.Children.Add(item);root.Children.Add(tools);
            purchase.Click+=(s,e)=>{if(TryNewInvoice("purchase")){ShowInvoiceEditor();CustomerCombo.Focus();}};
            sale.Click+=(s,e)=>{if(TryNewInvoice("sale")){ShowInvoiceEditor();CustomerCombo.Focus();}};resume.Click+=(s,e)=>ShowInvoiceEditor();
            root.Children.Add(overview);dashboardCards=new UniformGrid {Columns=4,Margin=new Thickness(0,6,0,10)};root.Children.Add(dashboardCards);
            root.SizeChanged+=(s,e)=>{int cols=e.NewSize.Width<780?2:4;if(dashboardCards.Columns!=cols)dashboardCards.Columns=cols;};
            dashboardMessage=Label("در حال خواندن اطلاعات…");root.Children.Add(dashboardMessage);
            dashboardRecent=DashboardTable();dashboardDrafts=DashboardTable();dashboardPending=DashboardTable();dashboardProducts=DashboardTable(false);
            var reports = new TabControl
            {
                Background = Brushes.Transparent,
                BorderThickness = new Thickness(0),
                Padding = new Thickness(0),
                ItemContainerStyle = (Style)FindResource("ReportTabStyle")
            };
            reports.Items.Add(new TabItem { Header = "اسناد اخیر", Content = DashboardSection("فاکتورهای اخیر", dashboardRecent, true) });
            reports.Items.Add(new TabItem { Header = "پیش‌نویس‌ها", Content = DashboardSection("پیش‌نویس‌های قابل ادامه", dashboardDrafts, true) });
            reports.Items.Add(new TabItem { Header = "وصول و پرداخت", Content = DashboardSection("اسناد در انتظار پرداخت یا وصول", dashboardPending, true) });
            reports.Items.Add(new TabItem { Header = "محصولات", Content = DashboardSection("حجم خرید به تفکیک محصول", dashboardProducts, false) });
            root.Children.Add(reports);
            DashboardHost.Content=root;
            refresh.Click+=(s,e)=>dashboardLoading=RefreshDashboard();bool reverting=false;
            dashboardCurrency.SelectionChanged+=(s,e)=>{
                if(reverting||dashboardCurrency.SelectedItem==null)return;
                string label=Convert.ToString(dashboardCurrency.SelectedItem);
                string code=label=="تومان"?"TOMAN":label=="دلار"?"USD":label=="یورو"?"EUR":"IRR";
                try
                {
                    FinancialLedgerService.ConvertRialForDisplay(1m,code,DateTime.Today);
                    Database.SetSetting("DisplayCurrencyCode",code);
                    Database.SetSetting("DisplayCurrencySymbol",label);
                }
                catch(Exception ex)
                {
                    reverting=true;
                    try{dashboardCurrency.SelectedItem=e.RemovedItems.Count>0?e.RemovedItems[0]:"ریال";}
                    finally{reverting=false;}
                    dashboardMessage.Text="واحد نمایش تغییر نکرد. "+ex.Message;return;
                }
                if(dashboardActive)dashboardLoading=RefreshDashboard();
            };
            dashboardPeriod.SelectionChanged+=(s,e)=>{if(dashboardActive)dashboardLoading=RefreshDashboard();};
        }
        private static Brush Brush(string hex)=>new SolidColorBrush((Color)ColorConverter.ConvertFromString(hex));
        private DataGrid DashboardTable(bool canOpen = true)
        {
            var grid=new DataGrid {AutoGenerateColumns=true,IsReadOnly=true,CanUserAddRows=false,SelectionMode=DataGridSelectionMode.Single,MinHeight=95,MaxHeight=280,HeadersVisibility=DataGridHeadersVisibility.Column,BorderThickness=new Thickness(0)};
            grid.AutoGeneratingColumn+=ReadableTableColumn;grid.AutoGeneratingColumn+=(s,e)=>{if(e.PropertyName=="شناسه")e.Cancel=true;};
            if (canOpen)
            {
                grid.MouseDoubleClick += (s,e) => OpenDashboardInvoice(grid);
                grid.PreviewKeyDown += (s,e) =>
                {
                    if (e.Key != System.Windows.Input.Key.Enter || grid.SelectedItem == null) return;
                    e.Handled = true;
                    if (!e.IsRepeat) OpenDashboardInvoice(grid);
                };
            }
            return grid;
        }
        private Border DashboardSection(string title,DataGrid grid,bool canOpen)
        {
            var panel=new DockPanel();var head=new DockPanel {Margin=new Thickness(0,0,0,10)};
            if(canOpen){var open=new Button {Style=(Style)FindResource("SoftAction"), ContentTemplate=(DataTemplate)FindResource("GlyphEye"), Content="بازکردن سند"};DockPanel.SetDock(open,Dock.Left);head.Children.Add(open);open.Click+=(s,e)=>OpenDashboardInvoice(grid);}
            head.Children.Add(new TextBlock {Text=title,FontSize=17,FontWeight=FontWeights.SemiBold,VerticalAlignment=VerticalAlignment.Center,Foreground=Brush("#102F40")});DockPanel.SetDock(head,Dock.Top);panel.Children.Add(head);panel.Children.Add(grid);
            return new Border {Child=panel,Padding=new Thickness(15),Margin=new Thickness(0,6,0,6),Background=Brushes.White,BorderBrush=Brush("#D8E5EC"),BorderThickness=new Thickness(1),CornerRadius=new CornerRadius(14)};
        }
        private bool HasPendingInvoiceContent()=>invoice!=null&&invoice.Status=="پیش‌نویس"&&(invoice.Lines.Any(l=>!string.IsNullOrWhiteSpace(l.ProductName)||l.GrossWeight!=0||l.BasketCount!=0||l.Price!=0)||invoice.Payments.Count>0||!string.IsNullOrWhiteSpace(CustomerCombo.Text)||!string.IsNullOrWhiteSpace(NotesBox.Text));
        private bool OpenStoredInvoice(string uid)
        {
            if(invoice!=null&&invoice.Uid!=uid&&HasPendingInvoiceContent()&&UiNotice.Show("سند انتخابی باز شود؟ تغییرات ذخیره‌نشدهٔ فاکتور باز کنار گذاشته می‌شود.","بازکردن سند",MessageBoxButton.YesNo,MessageBoxImage.Question,MessageBoxResult.No)!=MessageBoxResult.Yes)return false;
            var saved=Database.LoadInvoiceByUid(uid);if(saved==null)throw new InvalidOperationException("سند موردنظر دیگر موجود نیست؛ فهرست را بازخوانی کنید.");LoadDraft(saved);return true;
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
            webExport.IsEnabled=false;dashboardData=null;
            overview.Content=null;dashboardCards.Children.Clear();
            foreach(var grid in new[]{dashboardRecent,dashboardDrafts,dashboardPending,dashboardProducts})grid.ItemsSource=null;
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
                dashboardData=result;dashboardCards.Children.Clear();
                reportUnit=currency;reportPeriod=Convert.ToString(dashboardPeriod.SelectedItem);
                reportTime=DateTime.Now.ToString("yyyy-MM-dd HH:mm",CultureInfo.InvariantCulture);
                int number=0;
                overview.Content=FlowOverview(result);
                var tones=new[]{"#3456A0","#9C4B50","#9D5E18","#08776B"};
                foreach(var card in new[]{new[]{"مطالبات این اسناد",JournalMoney(result.Receivables)+" "+currency},new[]{"بدهی این اسناد",JournalMoney(result.Payables)+" "+currency},new[]{"وزن خالص خرید",JournalMoney(result.NetPurchased)+" کیلوگرم"},new[]{"سبد خرید",JournalMoney(result.Baskets)+" عدد"}})
                {
                    var tone=Brush(tones[number]);
                    var text=new StackPanel();
                    var heading=new DockPanel();
                    var mark=new Border {Width=9,Height=9,Background=tone,CornerRadius=new CornerRadius(4.5),VerticalAlignment=VerticalAlignment.Center,Margin=new Thickness(0,0,8,0)};
                    DockPanel.SetDock(mark,Dock.Right);heading.Children.Add(mark);
                    heading.Children.Add(new TextBlock {Text=card[0],Foreground=Brush("#435E70"),FontSize=13,TextWrapping=TextWrapping.Wrap});
                    text.Children.Add(heading);
                    text.Children.Add(new TextBlock {Text=card[1],Foreground=Brush("#132F40"),FontSize=19,FontWeight=FontWeights.SemiBold,Margin=new Thickness(0,8,0,0),TextWrapping=TextWrapping.Wrap});
                    var tile=new Border {Child=text,MinHeight=84,Padding=new Thickness(14,11,14,10),Margin=new Thickness(4,4,4,6),
                        Background=Brushes.White,BorderBrush=tone,BorderThickness=new Thickness(0,0,0,3),CornerRadius=new CornerRadius(15)};
                    dashboardCards.Children.Add(tile);
                    number++;
                }
                RevealPanel(dashboardCards);
                webExport.IsEnabled=true;
                dashboardRecent.ItemsSource=result.Recent.DefaultView;dashboardDrafts.ItemsSource=result.Drafts.DefaultView;dashboardPending.ItemsSource=result.Pending.DefaultView;dashboardProducts.ItemsSource=result.Products.DefaultView;
                dashboardMessage.Text=reportNote=(result.Recent.Rows.Count==0?"در این بازه سندی ثبت نشده است. ":"")+"مبنای محاسبات تمام اسناد ریال است؛ مبالغ فقط برای نمایش به واحد انتخابی تبدیل می‌شوند و پیش‌نویس‌ها جدا هستند."+(result.UnknownCount>0?" نوع "+result.UnknownCount+" سند قدیمی مشخص نیست و از آمار خارج است.":"")+(result.LegacyCount>0?" پرداخت‌های ثبت قدیمی مطابق سوابق محاسبه شده‌اند و نیازمند تطبیق‌اند.":"");
            }
            catch(Exception ex){if(!dashboardClosed&&version==dashboardGeneration){webExport.IsEnabled=false;dashboardData=null;overview.Content=null;dashboardCards.Children.Clear();foreach(var grid in new[]{dashboardRecent,dashboardDrafts,dashboardPending,dashboardProducts})grid.ItemsSource=null;dashboardMessage.Text="بازخوانی میزکار انجام نشد: "+ex.Message;}}
        }
    }
}

