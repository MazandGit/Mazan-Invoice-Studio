using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Net.Http;
using System.Runtime.Serialization;
using System.Runtime.Serialization.Json;
using System.Text;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Shapes;
using System.Windows.Threading;
using MazandashtInvoiceStudio.Services;
using Screen=System.Windows.Forms.Screen;
using IOPath=System.IO.Path;

namespace MazandashtInvoiceStudio
{
    public partial class MainWindow
    {
        private WallPanel wall;
        private void OpenWall()
        {
            if(wall==null)
            {
                wall=new WallPanel(this);
                Closed+=(s,e)=>wall.Stop();
            }
            ShowInline(wall,"نمایشگر دوم");
        }

        private sealed class WallPanel : StackPanel
        {
            [DataContract] public class Rate
            {
                [DataMember] public string date;
                [DataMember] public decimal rate;
            }
            [DataContract] public class Weather
            {
                [DataMember] public Hours hourly;
            }
            [DataContract] public class Hours
            {
                [DataMember] public decimal[] temperature_2m;
                [DataMember] public decimal[] relative_humidity_2m;
                [DataMember] public long[] time;
            }
            [DataContract] public class Series
            {
                [DataMember] public decimal[] values;
                [DataMember] public string stamp;
            }
            private static readonly string[] Names={"دمای هوا  °C","رطوبت نسبی  ٪","دلار آمریکا / ریال مرجع","یورو / ریال مرجع","پوند / ریال مرجع","دلار آزاد / تومان • فایل","طلا • فایل","شاخص بازار • فایل","ساعت محلی"};
            private static readonly string[] Views={"خطی","ستونی","عدد بزرگ"};
            private static readonly string[] Indicators={"تغییر","میانگین ۷ دوره","RSI 14","کمینه و بیشینه"};
            private static readonly string[] Cities={"ساری","بابل","آمل","قائم‌شهر","تهران","رشت","گرگان"};
            private static readonly string[] Coords={"36.56,53.06","36.55,52.68","36.47,52.35","36.46,52.86","35.69,51.39","37.28,49.58","36.84,54.44"};
            private readonly MainWindow host;
            private readonly ComboBox page=Choice(new[]{"اسلاید ۱","اسلاید ۲","اسلاید ۳"});
            private readonly ComboBox slot=Choice(new[]{"بالا راست","بالا چپ","پایین راست","پایین چپ"});
            private readonly ComboBox source=Choice(Names),view=Choice(Views),indicator=Choice(Indicators),city=Choice(Cities);
            private readonly ComboBox interval=Choice(new[]{"۱۰ ثانیه","۲۰ ثانیه","۳۰ ثانیه","۶۰ ثانیه"});
            private readonly ComboBox monitor=new ComboBox {MinWidth=170};
            private readonly Slider width=new Slider {Minimum=32,Maximum=68,Width=126,TickFrequency=1,IsSnapToTickEnabled=true};
            private readonly Slider height=new Slider {Minimum=32,Maximum=68,Width=126,TickFrequency=1,IsSnapToTickEnabled=true};
            private readonly TextBlock status=Label(""),sizeText=Label("");
            private readonly Border preview=new Border {MaxHeight=460,Background=Brush("#0C2232")};
            private readonly DispatcherTimer timer=new DispatcherTimer {Interval=TimeSpan.FromSeconds(1)};
            private readonly int[][] layout=new int[3][];
            private readonly Dictionary<int,Series> data=new Dictionary<int,Series>();
            private readonly HttpClient http=new HttpClient {Timeout=TimeSpan.FromSeconds(15),MaxResponseContentBufferSize=1024*1024};
            private bool loading,busy,playing,stopped;
            private int ticks,refreshTick;
            private Window screen;
            private Button play;
            private readonly CheckBox automatic=Check("به‌روزرسانی آنلاین هر ۳۰ دقیقه",false);
            private static readonly CultureInfo Inv=CultureInfo.InvariantCulture;
            private int Page=>page.SelectedIndex;
            private int Offset=>slot.SelectedIndex*3;
            private int Seconds=>new[]{10,20,30,60}[interval.SelectedIndex];
            private string SeriesKey(int id)=>"WallSeries2_"+id+(id<2?"_"+city.SelectedIndex:"");
            private static T Parse<T>(string text)
            {
                using(var stream=new MemoryStream(Encoding.UTF8.GetBytes(text)))
                    return (T)new DataContractJsonSerializer(typeof(T)).ReadObject(stream);
            }
            private void SaveSeries(int id,Series series)
            {
                if(series.values==null||series.values.Length==0)throw new FormatException("داده‌ای دریافت نشد.");
                using(var stream=new MemoryStream())
                {
                    new DataContractJsonSerializer(typeof(Series)).WriteObject(stream,series);
                    Database.SetSetting(SeriesKey(id),Encoding.UTF8.GetString(stream.ToArray()));
                }
                data[id]=series;
            }
            private void LoadData()
            {
                data.Clear();
                for(int i=0;i<8;i++)
                {
                    var value=Database.GetSetting(SeriesKey(i),"");
                    if(value=="")continue;
                    try{var series=Parse<Series>(value);if(series.values?.Length>0)data[i]=series;}
                    catch(Exception){status.Text="بخشی از دادهٔ محلی خوانده نشد. دوباره دریافت کنید.";}
                }
            }
            private Button ActionButton(string caption,Action action)
            {
                var b=new Button {Content=caption,Style=(Style)host.FindResource("SoftAction")};
                b.Click+=(s,e)=>action();return b;
            }
            private static void Field(Panel bar,string label,FrameworkElement box)
            {
                var p=new StackPanel {Margin=new Thickness(4)};
                p.Children.Add(Label(label));p.Children.Add(box);bar.Children.Add(p);
            }
            private static int Option(string name,int max)
            {
                int n;
                return int.TryParse(Database.GetSetting(name,"0"),out n)&&n>=0&&n<max?n:0;
            }
            public WallPanel(MainWindow owner)
            {
                host=owner;
                city.SelectedIndex=Option("WallCity2",Cities.Length);
                interval.SelectedIndex=Option("WallDelay2",4);
                for(int i=0;i<3;i++)
                {
                    int[] defaults={i==0?0:i==1?2:5,0,0,i==0?2:i==1?3:6,0,1,i==0?1:i==1?4:7,1,3,8,2,0,55,54};
                    var parts=Database.GetSetting("WallLayout2_"+i,"").Split(',');
                    for(int j=0;j<14 && parts.Length==14;j++)
                    {
                        int n;
                        if(int.TryParse(parts[j],out n) && (j>=12?n>=32&&n<=68:n>=0&&n<new[]{9,3,4}[j%3]))defaults[j]=n;
                    }
                    layout[i]=defaults;
                }
                var top=new WrapPanel();Children.Add(top);
                Field(top,"صفحه",page);Field(top,"زمان نمایش",interval);
                var screens=Screen.AllScreens.OrderBy(x=>x.Primary).ToArray();
                monitor.ItemsSource=screens.Select(x=>x.DeviceName+(x.Primary?" • اصلی":" • دوم")).ToArray();monitor.SelectedIndex=0;
                Field(top,"مقصد",monitor);
                play=ActionButton("پخش",()=>{playing=!playing;ticks=0;play.Content=playing?"توقف":"پخش";});
                top.Children.Add(play);
                top.Children.Add(ActionButton("نمایش تمام‌صفحه",()=>Present(screens[monitor.SelectedIndex])));
                top.Children.Add(ActionButton("بستن نمایش",()=>screen?.Close()));
                Children.Add(preview);
                var controls=new WrapPanel();Children.Add(controls);
                Field(controls,"جایگاه ویجت",slot);Field(controls,"محتوا",source);
                Field(controls,"نمودار",view);Field(controls,"اندیکاتور",indicator);
                Field(controls,"عرض ستون راست",width);Field(controls,"ارتفاع ردیف بالا",height);
                Children.Add(sizeText);
                var feeds=new WrapPanel();Children.Add(feeds);
                Field(feeds,"شهر",city);
                feeds.Children.Add(ActionButton("دریافت آنلاین",()=>{_ = RefreshFeeds();}));
                feeds.Children.Add(automatic);
                feeds.Children.Add(ActionButton("خواندن CSV برای ویجت انتخابی",ReadMarket));
                Children.Add(status);
                Children.Add(Label("با تغییر تنظیمات، چیدمان خودکار ذخیره می‌شود. در پخش تمام‌صفحه، جهت‌ها برای تغییر اسلاید، فاصله برای مکث و Esc برای خروج است."));
                Children.Add(Label("دریافت اختیاری از Open-Meteo و Frankfurter است. برای هوا فقط مختصات شهر ارسال می‌شود. نرخ ارز مرجع است. برای سه ویجت فایل، تاریخ و مقدار را بدون سربرگ به شکل 2026-01-15,124500 وارد کنید. واحد طلا و شاخص مطابق فایل است."));
                LoadData();SelectTile();
                page.SelectionChanged+=(s,e)=>{ticks=0;SelectTile();};
                slot.SelectionChanged+=(s,e)=>SelectTile();
                foreach(var c in new[]{source,view,indicator})c.SelectionChanged+=(s,e)=>Change();
                width.ValueChanged+=(s,e)=>Change();height.ValueChanged+=(s,e)=>Change();
                interval.SelectionChanged+=(s,e)=>{ticks=0;Database.SetSetting("WallDelay2",interval.SelectedIndex.ToString(Inv));};
                city.SelectionChanged+=(s,e)=>{Database.SetSetting("WallCity2",city.SelectedIndex.ToString(Inv));LoadData();Draw();};
                automatic.Checked+=(s,e)=>{refreshTick=0;_ = RefreshFeeds();};
                timer.Tick+=(s,e)=>{
                    if(playing && ++ticks>=Seconds)Next(1);
                    if(automatic.IsChecked==true && ++refreshTick>=1800){refreshTick=0;_ = RefreshFeeds();}
                    if(IsVisible||screen!=null)
                        foreach(var clock in clocks)clock.Text=DateTime.Now.ToString("HH:mm:ss",Inv);
                };
                timer.Start();
            }
            private void Next(int delta){page.SelectedIndex=(Page+delta+3)%3;ticks=0;}
            private void SelectTile()
            {
                loading=true;var a=layout[Page];
                source.SelectedIndex=a[Offset];view.SelectedIndex=a[Offset+1];indicator.SelectedIndex=a[Offset+2];
                width.Value=a[12];height.Value=a[13];loading=false;Draw();
            }
            private void Change()
            {
                if(loading)return;
                var a=layout[Page];a[Offset]=source.SelectedIndex;a[Offset+1]=view.SelectedIndex;a[Offset+2]=indicator.SelectedIndex;
                a[12]=(int)width.Value;a[13]=(int)height.Value;
                try{Database.SetSetting("WallLayout2_"+Page,string.Join(",",a));}
                catch(Exception ex){status.Text="ذخیرهٔ چیدمان انجام نشد. "+ex.Message;}
                Draw();
            }
            private void Present(Screen destination)
            {
                screen?.Close();
                var rect=destination.Bounds;
                screen=new Window {Owner=host,Title="نمایشگر مازندشت",WindowStyle=WindowStyle.None,ResizeMode=ResizeMode.NoResize,
                    Background=Brush("#0C2232"),WindowStartupLocation=WindowStartupLocation.Manual,FlowDirection=FlowDirection.RightToLeft,Width=640,Height=360};
                screen.Closed+=(s,e)=>screen=null;
                screen.PreviewKeyDown+=(s,e)=>{
                    if(e.Key==Key.Escape)screen.Close();
                    else if(e.Key==Key.Left)Next(1);
                    else if(e.Key==Key.Right)Next(-1);
                    else if(e.Key==Key.Space)play.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
                    else return;
                    e.Handled=true;
                };
                screen.SourceInitialized+=(s,e)=>{
                    var handle=new System.Windows.Interop.WindowInteropHelper(screen).Handle;
                    SetWindowPos(handle,IntPtr.Zero,rect.X,rect.Y,rect.Width,rect.Height,0x0004);
                };
                Draw();screen.Show();
            }
            [System.Runtime.InteropServices.DllImport("user32.dll")]
            private static extern bool SetWindowPos(IntPtr hwnd,IntPtr after,int x,int y,int w,int h,uint flags);
            public void Stop(){stopped=true;timer.Stop();http.Dispose();screen?.Close();}
            private async Task RefreshFeeds()
            {
                if(busy||stopped)return;
                busy=true;city.IsEnabled=false;status.Text="در حال دریافت داده‌ها…";
                var missing=new List<string>();
                try
                {
                    var coords=Coords[city.SelectedIndex].Split(',');
                    try
                    {
                        string url="https://api.open-meteo.com/v1/forecast?latitude="+coords[0]+"&longitude="+coords[1]+"&hourly=temperature_2m,relative_humidity_2m&past_days=1&forecast_days=1&timeformat=unixtime";
                        var payload=await http.GetStringAsync(url);
                        if(stopped)return;
                        var h=Parse<Weather>(payload).hourly;
                        int n=h.time.TakeWhile(t=>t<=DateTimeOffset.UtcNow.ToUnixTimeSeconds()).Count();
                        int first=Math.Max(0,n-24);
                        string stamp=DateTimeOffset.FromUnixTimeSeconds(h.time[n-1]).LocalDateTime.ToString("yyyy-MM-dd HH:mm",Inv);
                        for(int i=0;i<2;i++)SaveSeries(i,new Series {stamp=stamp,values=(i==0?h.temperature_2m:h.relative_humidity_2m).Skip(first).Take(n-first).ToArray()});
                    }
                    catch(Exception){missing.Add("هوا");}
                    foreach(int i in new[]{2,3,4})
                    {
                        if(stopped)return;
                        try
                        {
                            var symbol=new[]{"USD","EUR","GBP"}[i-2];
                            var url="https://api.frankfurter.dev/v2/rates?base="+symbol+"&quotes=IRR&from="+DateTime.UtcNow.AddDays(-50).ToString("yyyy-MM-dd",Inv);
                            var payload=await http.GetStringAsync(url);
                            if(stopped)return;
                            var rows=Parse<Rate[]>(payload).Where(x=>x.rate>0).OrderBy(x=>x.date,StringComparer.Ordinal).ToArray();
                            SaveSeries(i,new Series {values=rows.Select(x=>x.rate).ToArray(),stamp=rows.Last().date});
                        }
                        catch(Exception){missing.Add(Names[i]);}
                    }
                    status.Text=missing.Count==0?"داده‌ها به‌روز شدند.":"دریافت ناموفق برای "+string.Join("، ",missing)+"؛ آخرین دادهٔ موجود با تاریخ خودش نمایش داده می‌شود.";
                    Draw();
                }
                finally{busy=false;city.IsEnabled=true;}
            }
            private void ReadMarket()
            {
                var id=source.SelectedIndex;
                if(id<5||id>7){status.Text="ابتدا دلار آزاد، طلا یا شاخص بازار را انتخاب کنید.";return;}
                var dialog=new Microsoft.Win32.OpenFileDialog {Filter="CSV|*.csv"};
                if(dialog.ShowDialog(host)!=true)return;
                try
                {
                    var rows=new SortedDictionary<DateTime,decimal>();
                    if(new FileInfo(dialog.FileName).Length>256000)throw new FormatException("حجم فایل بیش از ۲۵۶ کیلوبایت است.");
                    int line=0;
                    foreach(var raw in File.ReadLines(dialog.FileName))
                    {
                        line++;
                        var parts=raw.Trim().Split(',');
                        if(parts.Length!=2||!DateTime.TryParseExact(parts[0],"yyyy-MM-dd",Inv,DateTimeStyles.None,out var date)||
                           !decimal.TryParse(parts[1],NumberStyles.AllowDecimalPoint,Inv,out var value)||value<=0||value>1000000000000000m||rows.ContainsKey(date))
                            throw new FormatException("تاریخ تکراری یا مقدار نامعتبر در ردیف "+line);
                        rows.Add(date,value);
                    }
                    if(rows.Count==0)throw new FormatException("فایل خالی است.");
                    SaveSeries(id,new Series {stamp=rows.Last().Key.ToString("yyyy-MM-dd",Inv),values=rows.Values.Skip(Math.Max(0,rows.Count-120)).ToArray()});
                    status.Text="تاریخچهٔ نمایش به‌روز شد. این داده‌ها وارد فاکتورها نمی‌شوند.";Draw();
                }
                catch(Exception ex){status.Text=ex.Message;}
            }
            internal static string Metric(decimal[] v,int mode)
            {
                if(mode==3)return "کمینه "+v.Min().ToString("N2",Inv)+"   بیشینه "+v.Max().ToString("N2",Inv);
                if(mode==1)return v.Length<7?"نیاز به ۷ نمونه":"MA 7   "+v.Skip(v.Length-7).Average().ToString("N2",Inv);
                if(mode==2)
                {
                    if(v.Length<15)return "نیاز به ۱۵ نمونه";
                    decimal up=0,down=0;
                    for(int i=1;i<v.Length;i++)
                    {
                        decimal d=v[i]-v[i-1];
                        up=(i<=14?up:up*13/14)+Math.Max(0m,d);
                        down=(i<=14?down:down*13/14)+Math.Max(0m,-d);
                    }
                    return "RSI 14   "+(up+down==0?50m:100m*up/(up+down)).ToString("F1",Inv);
                }
                if(v.Length<2)return "یک نمونه";
                var diff=v.Last()-v[v.Length-2];
                return "تغییر دوره   "+(diff>0?"+":"")+diff.ToString("N2",Inv);
            }
            private readonly List<TextBlock> clocks=new List<TextBlock>();
            private static TextBlock Line(string value,int size,string color)
            {
                return new TextBlock {Text=value,FontSize=size,Foreground=Brush(color),Margin=new Thickness(0,3,0,3),
                    FontFamily=new FontFamily("Tahoma"),TextTrimming=TextTrimming.CharacterEllipsis};
            }
            private FrameworkElement Tile(int id,int mode,int metric)
            {
                var p=new DockPanel {LastChildFill=true};
                Action<TextBlock> top=t=>{DockPanel.SetDock(t,Dock.Top);p.Children.Add(t);};
                top(Line(Names[id]+(id<2?" • "+Cities[city.SelectedIndex]:""),22,"#ACE3DF"));
                if(id==8)
                {
                    var clock=Line(DateTime.Now.ToString("HH:mm:ss",Inv),56,"#FFFFFF");
                    clock.FlowDirection=FlowDirection.LeftToRight;clock.HorizontalAlignment=HorizontalAlignment.Center;clock.VerticalAlignment=VerticalAlignment.Center;
                    clocks.Add(clock);p.Children.Add(clock);
                }
                else if(data.TryGetValue(id,out var series))
                {
                    var v=series.values;
                    var value=Line(v.Last().ToString(id<2?"N1":"N2",Inv),mode==2?40:32,"#FFFFFF");
                    top(value);
                    top(Line(Metric(v,metric),17,"#FFDA95"));
                    var footer=Line((id<2?"Open-Meteo":id<5?"Frankfurter":"CSV")+"    "+series.stamp,15,"#B9D0DA");
                    footer.FlowDirection=FlowDirection.LeftToRight;
                    DockPanel.SetDock(footer,Dock.Bottom);p.Children.Add(footer);
                    if(mode!=2 && v.Length>1)
                    {
                        var canvas=new Canvas {Width=480,Height=120,FlowDirection=FlowDirection.LeftToRight};
                        var graph=new System.Windows.Shapes.Polyline {Stroke=Brush("#5CE2BC"),StrokeThickness=4};
                        decimal min=v.Min(),span=v.Max()-min;
                        for(int i=0;i<v.Length;i++)
                        {
                            double y=span==0?60:108-(double)((v[i]-min)/span)*96;
                            if(mode==0)graph.Points.Add(new Point(4+i*472.0/(v.Length-1),y));
                            else
                            {
                                var bar=new Rectangle {Width=360.0/v.Length,Height=116-y,Fill=Brush("#65CDEA")};
                                Canvas.SetLeft(bar,(i+.1)*480/v.Length);Canvas.SetTop(bar,y);canvas.Children.Add(bar);
                            }
                        }
                        if(mode==0)canvas.Children.Add(graph);
                        p.Children.Add(new Viewbox {Child=canvas,Stretch=Stretch.Fill,Margin=new Thickness(0,5,0,0)});
                    }
                    else p.Children.Add(new Border());
                }
                else p.Children.Add(Line(id<5?"در انتظار دریافت آنلاین":"در انتظار فایل تاریخچه",20,"#A6BFCB"));
                return p;
            }
            private Viewbox RenderBoard(bool editing)
            {
                var a=layout[Page];
                var board=new DockPanel {Width=1280,Height=720,Background=Brush("#0C2232"),FlowDirection=FlowDirection.RightToLeft};
                var title=new DockPanel {Margin=new Thickness(24,7,24,2)};
                var counter=new TextBlock {Text="صفحهٔ "+(Page+1)+"  /  "+layout.Length,FontSize=20,Foreground=Brush("#65DFC3"),FontFamily=host.FontFamily};
                DockPanel.SetDock(counter,Dock.Left);title.Children.Add(counter);
                title.Children.Add(new TextBlock {Text=host.BrandTitle.Text,FontFamily=host.FontFamily,FontSize=23,FontWeight=FontWeights.Bold,
                    Foreground=Brushes.White,TextTrimming=TextTrimming.CharacterEllipsis});
                DockPanel.SetDock(title,Dock.Top);board.Children.Add(title);
                var grid=new Grid {Width=1280,FlowDirection=FlowDirection.RightToLeft,Background=Brush("#0C2232")};
                foreach(var n in new[]{a[12],100-a[12]})grid.ColumnDefinitions.Add(new ColumnDefinition {Width=new GridLength(n,GridUnitType.Star)});
                foreach(var n in new[]{a[13],100-a[13]})grid.RowDefinitions.Add(new RowDefinition {Height=new GridLength(n,GridUnitType.Star)});
                for(int i=0;i<4;i++)
                {
                    int n=i;
                    var tile=new Border {Margin=new Thickness(9),Padding=new Thickness(18,10,18,10),CornerRadius=new CornerRadius(18),
                        BorderThickness=new Thickness(3),BorderBrush=Brush(editing&&slot.SelectedIndex==i?"#5AE5C2":"#214459"),
                        Background=Brush("#13344A"),Child=Tile(a[3*i],a[3*i+1],a[3*i+2])};
                    if(editing)tile.MouseLeftButtonDown+=(s,e)=>slot.SelectedIndex=n;
                    Grid.SetRow(tile,i/2);Grid.SetColumn(tile,i%2);grid.Children.Add(tile);
                }
                board.Children.Add(grid);
                return new Viewbox {Child=board,Stretch=Stretch.Uniform};
            }
            private void Draw()
            {
                clocks.Clear();preview.Child=RenderBoard(true);
                if(screen!=null)screen.Content=RenderBoard(false);
                var a=layout[Page];sizeText.Text="سهم ستون راست "+a[12]+"٪     •     سهم ردیف بالا "+a[13]+"٪";
            }
        }
    }
}
