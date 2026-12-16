using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Reflection;
using System.Runtime.Serialization;
using System.Runtime.Serialization.Json;
using System.Security.Cryptography;
using System.Text;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Documents;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using MazandashtInvoiceStudio.Models;
using MazandashtInvoiceStudio.Services;
namespace MazandashtInvoiceStudio
{
    public partial class MainWindow
    {
        [DataContract] private sealed class GalleryItem
        {
            [DataMember] public string File,Title,Sha256,Kind;
            [DataMember] public int Width,Height;
        }
        [DataContract] private sealed class GalleryManifest
        {
            [DataMember] public string Commit,Version;
            [DataMember] public bool SyntheticData=true;
            [DataMember] public List<GalleryItem> Images=new List<GalleryItem>();
        }
        private const string GalleryStyle = @"
:root{--forest:#103f35;--deep:#173d34;--leaf:#176b55;--gold:#c49b53;--ink:#24362e;--muted:#66776e;--line:#dce7e0;--paper:#ffffff;--canvas:#eff4f0}
*{box-sizing:border-box}
html{scroll-behavior:smooth}
body{margin:0;background:radial-gradient(circle at 10% 0%,#e0ece4 0,transparent 28rem),var(--canvas);color:var(--ink);font:15px/1.8 'Segoe UI',Tahoma,sans-serif}
.wrap{max-width:1440px;margin:auto;padding:26px}
.masthead{display:flex;justify-content:space-between;align-items:center;gap:18px;padding:7px 3px 20px}
.brand{display:flex;align-items:center;gap:12px;color:var(--deep);text-decoration:none}
.brand-mark{display:grid;place-items:center;width:46px;height:46px;border-radius:15px;background:linear-gradient(145deg,#1c725a,#103f35);color:#fff;font-size:21px;font-weight:800;box-shadow:0 8px 22px #103f3525}
.brand-copy b{display:block;font-size:18px}.brand-copy small{color:var(--muted);font-size:11px}
.pill{border:1px solid #cddfd1;background:#ffffffb8;color:#315c48;border-radius:999px;padding:7px 12px;font-size:12px;font-weight:700}
.hero{position:relative;overflow:hidden;border-radius:28px;background:linear-gradient(118deg,#103f35 0%,#1d604d 72%,#34745a 100%);color:#fff;padding:30px 34px;box-shadow:0 18px 48px #173d3420}
.hero:after{content:'';position:absolute;width:320px;height:320px;border:1px solid #ffffff20;border-radius:50%;left:-105px;top:-155px;box-shadow:0 0 0 35px #ffffff08,0 0 0 70px #ffffff06}
.hero h1{margin:8px 0 5px;font-size:clamp(28px,4vw,46px);line-height:1.3;color:#fff}.hero p{max-width:820px;margin:5px 0;color:#e3f0e8}
.hero-meta{display:flex;flex-wrap:wrap;gap:8px;margin-top:15px}.hero-meta span{border:1px solid #ffffff45;background:#ffffff12;border-radius:999px;padding:5px 10px;font-size:11px}
.hero-actions{display:flex;flex-wrap:wrap;gap:9px;margin-top:18px}.hero-actions a{border-radius:11px;padding:8px 14px;text-decoration:none;font-weight:700;background:#d5b271;color:#25392f}.hero-actions a.secondary{background:#ffffff15;color:white;border:1px solid #ffffff50}
.summary{display:grid;grid-template-columns:repeat(3,minmax(0,1fr));gap:12px;margin:14px 0 24px}.summary article{background:var(--paper);border:1px solid var(--line);border-radius:16px;padding:13px 16px;box-shadow:0 5px 20px #173d3407}.summary b{display:block;color:var(--deep);font-size:14px}.summary span{color:var(--muted);font-size:12px}
.section-title{display:flex;align-items:center;gap:12px;margin:24px 2px 12px}.section-number{display:grid;place-items:center;width:38px;height:38px;border-radius:13px;background:#e1eee5;color:var(--leaf);font-weight:800}.section-title h2{margin:0;color:var(--deep);font-size:22px}.section-title p{margin:0;color:var(--muted);font-size:12px}
.gallery-grid{display:grid;grid-template-columns:repeat(auto-fit,minmax(min(100%,340px),1fr));gap:16px}
.card{background:var(--paper);border:1px solid var(--line);border-radius:18px;padding:13px;box-shadow:0 8px 24px #173d3409;transition:transform .18s ease,box-shadow .18s ease}.card:hover{transform:translateY(-3px);box-shadow:0 16px 32px #173d3418}.card h3{font-size:15px;margin:2px 3px 9px;color:var(--deep)}.card figure{margin:0}.card img{display:block;width:100%;height:auto;border:1px solid #e3ebe5;border-radius:12px;background:#fff}.card a{color:var(--leaf);text-decoration:none}.meta{display:flex;justify-content:space-between;gap:10px;margin:8px 3px 0;color:var(--muted);font-size:11px}.meta .kind{color:#89682f;font-weight:700}
.notice{margin:20px 0;background:#fbf8ed;border:1px solid #ead8a9;border-right:5px solid var(--gold);border-radius:15px;padding:14px 17px;color:#584c31}.notice strong{color:#6f5421}
.footer{margin:20px 0 0;padding:18px 20px;background:#173d34;color:#eaf3ed;border-radius:18px}.footer a{color:#f2d596}.ltr{direction:ltr;text-align:left;overflow-wrap:anywhere}
@media(max-width:700px){.wrap{padding:13px}.masthead{align-items:flex-start;flex-direction:column}.hero{padding:23px 20px;border-radius:22px}.summary{grid-template-columns:1fr}.section-title h2{font-size:19px}.gallery-grid{grid-template-columns:1fr}}
@media(prefers-reduced-motion:reduce){html{scroll-behavior:auto}.card{transition:none}}
@media print{body{background:#fff}.wrap{max-width:none;padding:0}.card,.hero,.footer{box-shadow:none;break-inside:avoid}.card:hover{transform:none}.masthead .pill{border-color:#777}}
";

        private const string GuideStyle = @"
:root{--forest:#103f35;--deep:#173d34;--leaf:#176b55;--gold:#d1ad6c;--ink:#26372f;--muted:#66766d;--line:#dce7e0;--paper:#fff;--canvas:#eff4f0}
*{box-sizing:border-box}
html{scroll-behavior:smooth;scroll-padding-top:20px}
body{margin:0;background:radial-gradient(circle at 92% 0%,#e1ede4 0,transparent 27rem),var(--canvas);color:var(--ink);font:15px/1.9 'Segoe UI',Tahoma,sans-serif}
a{color:var(--leaf);font-weight:700}
.shell{max-width:1480px;margin:auto;padding:24px;display:grid;grid-template-columns:270px minmax(0,1fr);gap:20px;align-items:start}
.masthead{grid-column:1/-1;display:flex;justify-content:space-between;align-items:center;gap:16px;padding:1px 3px 4px}.brand{display:flex;align-items:center;gap:11px;color:var(--deep);text-decoration:none}.brand-mark{display:grid;place-items:center;width:44px;height:44px;border-radius:14px;background:linear-gradient(145deg,#24765d,#103f35);color:white;font-size:21px;font-weight:800}.brand b{display:block;font-size:17px}.brand small{display:block;color:var(--muted);font-size:11px}.offline{border:1px solid #cadccf;background:#ffffffb8;color:#315c48;border-radius:999px;padding:6px 11px;font-size:11px;font-weight:700}
.hero{grid-column:1/-1;display:grid;grid-template-columns:minmax(0,1fr) 260px;gap:18px;align-items:center;position:relative;overflow:hidden;padding:30px;border-radius:28px;background:linear-gradient(118deg,#103f35,#1d604d 72%,#35745c);color:white;box-shadow:0 18px 48px #173d3420}.hero:after{content:'';position:absolute;width:300px;height:300px;border:1px solid #ffffff20;border-radius:50%;left:-100px;top:-155px;box-shadow:0 0 0 34px #ffffff08,0 0 0 68px #ffffff06}.eyebrow{color:#e7cc92;font-size:12px;font-weight:800;letter-spacing:.02em}.hero h1{margin:6px 0 8px;font-size:clamp(27px,4vw,43px);line-height:1.35;color:white}.hero p{max-width:800px;margin:5px 0;color:#e4f0e8}.hero-actions{display:flex;flex-wrap:wrap;gap:9px;margin-top:15px}.hero-actions a{border-radius:10px;padding:7px 13px;text-decoration:none;background:#d5b271;color:#24392f}.hero-actions a.secondary{background:#ffffff15;border:1px solid #ffffff55;color:white}.hero-art{position:relative;z-index:1;border:1px solid #ffffff35;background:#ffffff12;border-radius:20px;padding:16px}.hero-art strong{display:block;color:#f4d898;font-size:12px;margin-bottom:7px}.hero-art span{display:block;padding:5px 9px;margin:6px 0;border-radius:9px;background:#ffffff13;font-size:12px}.hero-art span:last-child{background:#d5b271;color:#26392f;font-weight:800}
.toc{position:sticky;top:18px;border:1px solid var(--line);background:#ffffffeb;border-radius:18px;padding:16px;box-shadow:0 8px 28px #173d3409}.toc h2{margin:0 0 9px;font-size:14px;color:var(--deep)}.toc nav{display:grid;gap:3px}.toc nav a{padding:6px 8px;border-radius:8px;text-decoration:none;font-size:12px;color:#486255}.toc nav a:hover{background:#e9f1eb;color:var(--deep)}.toc-note{margin-top:12px;padding:11px;border-radius:12px;background:#f8f4e8;border:1px solid #e8d7aa;color:#5d502f;font-size:11px}.toc-note b{display:block;color:#795e28}
.content{min-width:0}.intro-card{padding:18px 20px;margin:0 0 14px;border:1px solid var(--line);border-radius:17px;background:white}.intro-card strong{color:var(--deep)}.intro-card p{margin:4px 0;color:var(--muted);font-size:13px}.section-title{display:flex;align-items:center;gap:11px;margin:20px 2px 10px}.section-number{display:grid;place-items:center;flex:0 0 36px;height:36px;border-radius:12px;background:#e2eee5;color:var(--leaf);font-weight:800}.section-title h2{margin:0;color:var(--deep);font-size:19px}.section-title p{margin:0;color:var(--muted);font-size:12px}
.step-card{display:grid;grid-template-columns:48px minmax(0,1fr);gap:12px;margin:0 0 14px;padding:16px;background:white;border:1px solid var(--line);border-radius:18px;box-shadow:0 7px 24px #173d3408;scroll-margin-top:14px}.step-no{display:grid;place-items:center;width:38px;height:38px;border-radius:13px;background:#e7f0e9;color:var(--leaf);font-weight:800}.step-copy h2{margin:2px 0 3px;color:var(--deep);font-size:17px}.step-copy p{margin:0;color:#53665b;font-size:13px}.step-copy figure{margin:12px 0 0}.step-copy figure a{display:block}.step-copy img{display:block;width:100%;height:auto;border-radius:13px;border:1px solid #e1eae3;background:#fff}.step-copy figcaption{display:flex;justify-content:space-between;gap:12px;margin-top:6px;color:var(--muted);font-size:11px}.step-copy figcaption a{text-decoration:none}.sample-note{margin-top:10px;padding:9px 11px;border-right:3px solid var(--gold);border-radius:9px;background:#fbf8ed;color:#665633;font-size:11px}
.policy{margin:17px 0;padding:20px;border:1px solid #e8d7aa;border-right:5px solid var(--gold);border-radius:18px;background:linear-gradient(120deg,#fffdf6,#f8f3e4);scroll-margin-top:14px}.policy h2{margin:0 0 6px;color:#644d1d;font-size:18px}.policy p{margin:4px 0;color:#564d38;font-size:13px}.policy .policy-grid{display:grid;grid-template-columns:repeat(3,minmax(0,1fr));gap:8px;margin-top:12px}.policy .policy-grid span{display:block;padding:8px 10px;border:1px solid #e7dcb9;border-radius:10px;background:#fffaf0;color:#6a572e;font-size:11px;font-weight:700}
.footer{margin-top:15px;padding:18px;border-radius:17px;background:#173d34;color:#e9f2ec}.footer h2{margin:0 0 5px;color:#f3d89e;font-size:16px}.footer p{margin:4px 0;font-size:12px}.footer a{color:#f3d89e}.provenance{direction:ltr;display:block;margin-top:10px;overflow-wrap:anywhere;color:#cfe0d5;font-size:10px}
@media(max-width:980px){.shell{grid-template-columns:1fr;padding:16px}.toc{position:static}.toc nav{grid-template-columns:repeat(2,minmax(0,1fr))}.hero{grid-template-columns:1fr 220px}}
@media(max-width:680px){.shell{padding:10px;gap:12px}.masthead{align-items:flex-start;flex-direction:column}.hero{grid-template-columns:1fr;padding:22px;border-radius:22px}.hero-art{display:none}.toc nav{grid-template-columns:1fr}.step-card{grid-template-columns:1fr;padding:12px}.step-no{width:34px;height:34px}.policy .policy-grid{grid-template-columns:1fr}.step-copy figcaption{flex-direction:column;gap:2px}}
@media(prefers-reduced-motion:reduce){html{scroll-behavior:auto}}
@media print{body{background:white}.shell{display:block;max-width:none;padding:0}.masthead,.toc,.hero-actions{display:none}.hero,.step-card,.policy,.footer{box-shadow:none;break-inside:avoid}.step-card{page-break-inside:avoid}}
";

        private string galleryDirectory;
        private GalleryManifest gallery;
        private void GalleryImage(string filename,string title,string kind="screen")
        {
            string path=Path.Combine(galleryDirectory,filename);int width,height;
            using(var input=File.OpenRead(path)){var frame=BitmapFrame.Create(input,BitmapCreateOptions.None,BitmapCacheOption.OnLoad);width=frame.PixelWidth;height=frame.PixelHeight;}
            string hash;using(var sha=SHA256.Create())using(var input=File.OpenRead(path))hash=BitConverter.ToString(sha.ComputeHash(input)).Replace("-","").ToLowerInvariant();
            gallery.Images.Add(new GalleryItem {File=filename,Title=title,Kind=kind,Width=width,Height=height,Sha256=hash});
        }
        private void CaptureGallery(string key,string title,ScrollViewer scroll=null)
        {
            StopInlineAnimation();CloseNavigation();
            if(scroll!=null)scroll.ScrollToTop();Pump();UpdateLayout();
            int page=0;double offset=0;
            while(true)
            {
                if(scroll!=null)scroll.ScrollToVerticalOffset(offset);Pump();UpdateLayout();
                string filename=key+"-"+(++page).ToString("00",CultureInfo.InvariantCulture)+".png";
                // Render the owning Window so its RTL transform and background are included.
                // Rendering the RTL child alone reverses the inherited coordinate transform.
                var rendered=new RenderTargetBitmap((int)Math.Ceiling(ActualWidth),(int)Math.Ceiling(ActualHeight),96,96,PixelFormats.Pbgra32);rendered.Render(this);
                var image=new CroppedBitmap(rendered,new Int32Rect(0,0,Math.Min(rendered.PixelWidth,(int)Math.Ceiling(WorkspaceScroll.ActualWidth)),Math.Min(rendered.PixelHeight,(int)Math.Ceiling(WorkspaceScroll.ActualHeight))));
                if(key=="01-dashboard"&&page==1)
                {
                    var pixel=new byte[4];image.CopyPixels(new Int32Rect(image.PixelWidth-64,16,1,1),pixel,4,0);
                    if(pixel[0]<230||pixel[1]<230||pixel[2]<230||pixel[3]<250)throw new InvalidOperationException("Gallery lost the physical right-hand brand badge or opaque page background.");
                }
                using(var output=File.Create(Path.Combine(galleryDirectory,filename))){var encoder=new PngBitmapEncoder();encoder.Frames.Add(BitmapFrame.Create(image));encoder.Save(output);}
                GalleryImage(filename,title+" · بخش "+Core.PersianText.Digits(page.ToString()));
                if(scroll==null||offset>=scroll.ScrollableHeight-1)break;
                if(page>=40||scroll.ViewportHeight<=0)throw new InvalidOperationException("Gallery cannot capture the full scrollable page: "+key);
                offset=Math.Min(scroll.ScrollableHeight,offset+scroll.ViewportHeight*.85);
            }
            if(scroll!=null)scroll.ScrollToTop();Pump();
        }
        internal void RunGallery()
        {
            galleryDirectory=Path.Combine(Database.DataDirectory,"Screenshots");Directory.CreateDirectory(galleryDirectory);
            string informational=typeof(MainWindow).Assembly.GetCustomAttribute<AssemblyInformationalVersionAttribute>()?.InformationalVersion??"";
            gallery=new GalleryManifest {Commit=informational.Contains("+")?informational.Substring(informational.IndexOf('+')+1):"local",Version=typeof(MainWindow).Assembly.GetName().Version.ToString(3)};
            string oldScale=Database.GetSetting("UiScale","100"),oldLevel=Database.GetSetting("AnimationLevel","1");
            var printKeys=new[]{"PrintPaper","PrintOrientation","PrintWidthMm","PrintHeightMm","PrintMonochrome","PrintFitOnePage","PrintFontSize","PrintTitleFontSize","PrintRowPadding","PrintSectionGapMm","PrintSignatureGapMm","PrintShowPayments","PrintShowNotes","PrintShowSignatures","PrintShowBasketCount","PrintShowGrossWeight","PrintShowUnitPrice","PrintShowAmount"};
            var oldPrint=printKeys.ToDictionary(k=>k,k=>Database.GetSetting(k,""));
            try
            {
                Width=1440;Height=950;NavigationScroll.ScrollToTop();Database.SetSetting("UiScale","100");Database.SetSetting("AnimationLevel","1");ApplyAppearance();Pump();
                ShowDashboard();dashboardPeriod.SelectedIndex=2;dashboardLoading=RefreshDashboard();WaitForImport(()=>dashboardLoading.IsCompleted);CaptureGallery("01-dashboard","میزکار و آمار واقعی اسناد آزمایشی",DashboardScroll);
                var purchase=Database.LoadInvoices().Rows.Cast<System.Data.DataRow>().Single(r=>Convert.ToString(r["شماره"])=="DASH-PURCHASE");
                LoadDraft(Database.LoadInvoiceByUid(Convert.ToString(purchase["شناسه یکتا"])));CaptureGallery("02-purchase-issued","مشاهدهٔ فاکتور خرید صادرشده",InvoiceScroll);
                Settlement_Click(this,new RoutedEventArgs());CaptureGallery("03-settlement","تسویه و تأیید پرداخت / وصول چک",InlineScroll);InlineClose_Click(this,new RoutedEventArgs());
                foreach(string kind in new[]{"purchase","sale"})
                {
                    NewInvoice(kind);ShowInvoiceEditor();var product=ProductCombo.Items.Cast<CatalogProduct>().First();SetProductComboSelection(product);AddSelectedProduct_Click(this,new RoutedEventArgs());CommitGrid(LinesGrid);
                    var line=invoice.Lines.First();if(string.IsNullOrWhiteSpace(line.ProductName)||!line.BasketId.HasValue)throw new InvalidOperationException("Gallery entry sample did not select a registered product and basket.");line.GrossWeight=105.25m;line.BasketCount=10;line.LossPercent=2.75m;line.Price=24500.5m;var account=customers.FirstOrDefault(c=>c.PartyRole=="هر دو")??customers.First();CustomerCombo.SelectedItem=account;invoice.Options.PartyDetails=account.Details;
                    DiscountBox.Text="1000";TaxRateBox.Text="0";ApplyInvoiceTax_Click(this,new RoutedEventArgs());RefreshTotals();PaymentsExpander.IsExpanded=false;CommitGrid(LinesGrid);
                    CaptureGallery("04-entry-"+kind,kind=="purchase"?"ثبت فاکتور خرید با جزئیات وزن":"ثبت فاکتور فروش با جزئیات وزن",InvoiceScroll);
                    LinesGrid.ScrollIntoView(line,LinesGrid.Columns[9]);Pump();CaptureGallery("04-weight-columns-"+kind,"ستون‌های افت، خالص و فی در ثبت "+(kind=="purchase"?"خرید":"فروش"),InvoiceScroll);
                    invoice.Payments.Add(new Payment {Amount=50000m,TrackingCode="00130"});invoice.Payments.Add(new Payment {Method="چک",Amount=25000m,ChequeNumber="00131",DueDate=DateTime.Today.AddDays(30)});
                    RefreshTotals();PaymentsExpander.IsExpanded=true;CaptureGallery("04-payments-"+kind,"جزئیات پرداخت در کنار اقلام "+(kind=="purchase"?"خرید":"فروش"),InvoiceScroll);
                }
                foreach(string mode in new[]{"customer","basket","cargo"}){OpenQuick(mode);CaptureGallery("05-quick-"+mode,QuickTitle.Text,QuickPanel.Child as ScrollViewer);QuickClose_Click(this,new RoutedEventArgs());}
                ShowDashboard();Archive_Click(this,new RoutedEventArgs());CaptureGallery("06-archive","آرشیو فاکتورها",InlineScroll);InlineClose_Click(this,new RoutedEventArgs());
                Journal_Click(this,new RoutedEventArgs());WaitForImport(()=>journalLoading.IsCompleted);CaptureGallery("07-journal","دفتر روزنامه و گردش پرداخت‌ها",InlineScroll);InlineClose_Click(this,new RoutedEventArgs());
                ShowSettingsHub(0);var hub=(TabControl)InlineContent.Content;var definitions=(TabControl)((TabItem)hub.Items[0]).Content;
                for(int index=0;index<definitions.Items.Count;index++){definitions.SelectedIndex=index;Pump();CaptureGallery("08-definitions-"+index,Convert.ToString(((TabItem)definitions.Items[index]).Header),InlineScroll);}
                for(int index=1;index<=3;index++){hub.SelectedIndex=index;Pump();CaptureGallery("09-settings-"+index,Convert.ToString(((TabItem)hub.Items[index]).Header),InlineScroll);}
                hub.SelectedIndex=4;var transfer=(TabControl)((TabItem)hub.Items[4]).Content;
                for(int mode=0;mode<transfer.Items.Count;mode++)
                {
                    transfer.SelectedIndex=mode;Pump();object content=((TabItem)transfer.Items[mode]).Content;
                    if(mode==2)
                    {
                        var multiLedger=content as DockPanel;
                        var ledgerContent=multiLedger?.Children.OfType<ContentControl>().SingleOrDefault();
                        if(ledgerContent==null||!(ledgerContent.Content is DockPanel))throw new InvalidOperationException("Multi-ledger import workspace is missing its default weighbridge importer.");
                        CaptureGallery("10-import-2-0","واردسازی چندشیتی دفاتر · جادوگر ورود باسکول",InlineScroll);
                        continue;
                    }
                    if(mode==3)
                    {
                        var weighbridgeTabs=content as TabControl;
                        if(weighbridgeTabs==null||weighbridgeTabs.Items.Count!=2)throw new InvalidOperationException("Weighbridge contract and operational ledger tabs are missing.");
                        weighbridgeTabs.SelectedIndex=0;Pump();CaptureGallery("10-import-3-0","باسکول و رویدادها · قرارداد ستونها و قالب نمونه",InlineScroll);
                        weighbridgeTabs.SelectedIndex=1;Pump();CaptureGallery("10-weighbridge-ledger","دفتر عملیاتی باسکول با دادهٔ ساختگی",InlineScroll);
                        weighbridgeTabs.SelectedIndex=0;Pump();continue;
                    }
                    var panel=content as StackPanel;if(panel==null)throw new InvalidOperationException("Import gallery panel is missing.");
                    var group=panel.Children.OfType<ComboBox>().First();
                    for(int index=0;index<group.Items.Count;index++){group.SelectedIndex=index;Pump();CaptureGallery("10-import-"+mode+"-"+index,((CatalogSchema)group.SelectedItem).Title+" · ورود نگاشت‌شده",InlineScroll);}
                }
                InlineClose_Click(this,new RoutedEventArgs());
                for(int level=0;level<3;level++){Database.SetSetting("AnimationLevel",level.ToString());ApplyVisualProfile();Appearance_Click(this,new RoutedEventArgs());Pump();CaptureGallery("11-profile-"+level,"حالت ظاهر "+Core.VisualProfilePolicy.Name(level),InlineScroll);InlineClose_Click(this,new RoutedEventArgs());}
                About_Click(this,new RoutedEventArgs());CaptureGallery("12-about","صفحهٔ معرفی MindMazan و راهکارهای مازندشت",InlineScroll);InlineClose_Click(this,new RoutedEventArgs());
                Help_Click(this,new RoutedEventArgs());CaptureGallery("15-user-guide","راهنمای تعاملی شروع سریع و نگهداری امن اطلاعات",InlineScroll);InlineClose_Click(this,new RoutedEventArgs());
                string weighbridgePreview=Path.Combine(Database.DataDirectory,"v140-weighbridge-import-preview.png");if(File.Exists(weighbridgePreview)){File.Copy(weighbridgePreview,Path.Combine(galleryDirectory,"14-weighbridge-import-preview.png"),true);GalleryImage("14-weighbridge-import-preview.png","پیشنمایش و رفع تکرار ورود باسکول — داده آزمایشی");}
                string mapping=Path.Combine(Database.DataDirectory,"v110-financial-import.png");if(File.Exists(mapping)){File.Copy(mapping,Path.Combine(galleryDirectory,"13-mapped-import-preview.png"),true);GalleryImage("13-mapped-import-preview.png","نگاشت و صف واقعی ورود فاکتور و پرداخت");}
                CapturePrintGallery();
                using(var output=File.Create(Path.Combine(galleryDirectory,"manifest.json")))new DataContractJsonSerializer(typeof(GalleryManifest)).WriteObject(output,gallery);
                var html = new StringBuilder("<!doctype html><html lang='fa' dir='rtl'><head><meta charset='utf-8'><meta name='viewport' content='width=device-width,initial-scale=1'><meta name='color-scheme' content='light'><title>گالری تصویری مازندشت</title><style>");
                html.Append(GalleryStyle).Append("</style></head><body><div class='wrap'>");
                html.Append("<header class='masthead'><a class='brand' href='guide.html'><span class='brand-mark'>م</span><span class='brand-copy'><b>مازندشت</b><small>MindMazan · راهنمای تصویری محصول</small></span></a><span class='pill'>گالری آفلاین · نسخه ")
                    .Append(System.Net.WebUtility.HtmlEncode(gallery.Version)).Append("</span></header>");
                html.Append("<section class='hero'><div class='eyebrow'>گالری همان build · داده‌های ساختگی و بدون اعتبار مالی</div><h1>همهٔ نماها، یک‌جا و با جزئیات</h1><p>از میزکار و مسیر ثبت تا مدیریت پرداخت و نمونه‌های چاپ. تصویر را باز کنید تا اندازهٔ اصلی آن را ببینید؛ بخش‌های بلند در چند قاب هم‌پوشان ثبت شده‌اند.</p><div class='hero-actions'><a href='guide.html'>رفتن به راهنمای شروع سریع</a><a class='secondary' href='#gallery'>مرور تصویرها</a></div><div class='hero-meta'><span>مجموعهٔ تصویری محلی</span><span>بدون اتصال اینترنت</span><span>SHA-256 در manifest</span></div></section>");
                html.Append("<section class='summary'><article><b>پوشش کامل</b><span>صفحه‌های برنامه، گام‌های ورود و نماهای چاپ</span></article><article><b>دادهٔ آزمایشی</b><span>همهٔ نام‌ها، شماره‌ها، وزن‌ها و پرداخت‌ها ساختگی‌اند</span></article><article><b>قابل راستی‌آزمایی</b><span>Commit: <span class='ltr'>").Append(System.Net.WebUtility.HtmlEncode(gallery.Commit)).Append("</span></span></article></section>");
                html.Append("<div class='notice'><strong>توجه:</strong> تصاویر برای آشنایی با رابط ساخته شده‌اند؛ آن‌ها سند مالی واقعی یا گواهی چاپگر مقصد نیستند. برای راهنمای مرحله‌ای از <a href='guide.html'>صفحهٔ راهنما</a> شروع کنید.</div>");
                html.Append("<div class='section-title' id='gallery'><span class='section-number'>").Append(Core.PersianText.Digits(gallery.Images.Count.ToString(CultureInfo.InvariantCulture))).Append("</span><div><h2>تصویرهای بسته</h2><p>روی هر کارت یا تصویر بزنید تا فایل اصلی باز شود.</p></div></div><main class='gallery-grid'>");
                foreach (var item in gallery.Images)
                {
                    string kindLabel = item.Kind == "print" ? "نمونهٔ چاپ" : "نمای برنامه";
                    html.Append("<article class='card'><h3>").Append(System.Net.WebUtility.HtmlEncode(item.Title))
                        .Append("</h3><figure><a href='").Append(System.Net.WebUtility.HtmlEncode(item.File))
                        .Append("'><img loading='lazy' decoding='async' src='").Append(System.Net.WebUtility.HtmlEncode(item.File))
                        .Append("' alt='").Append(System.Net.WebUtility.HtmlEncode(item.Title)).Append("'></a></figure><div class='meta'><span class='kind'>")
                        .Append(kindLabel).Append("</span><span class='ltr'>").Append(item.Width.ToString(CultureInfo.InvariantCulture)).Append(" × ")
                        .Append(item.Height.ToString(CultureInfo.InvariantCulture)).Append(" px</span></div></article>");
                }
                html.Append("</main><footer class='footer'><strong>MindMazan · مازندشت</strong><p>این بسته برای مشاهدهٔ آفلاین طراحی شده است. راهنمای فارسی، گالری کامل و فایل manifest کنار هم نگهداری می‌شوند.</p><a href='guide.html'>بازگشت به راهنمای گام‌به‌گام ↑</a><small class='ltr'>Commit: ")
                    .Append(System.Net.WebUtility.HtmlEncode(gallery.Commit)).Append("</small></footer></div></body></html>");
                File.WriteAllText(Path.Combine(galleryDirectory, "index.html"), html.ToString(), new UTF8Encoding(false));

                var steps = new[]
                {
                    new { File="01-dashboard-01.png", Title="۱. مرور میزکار", Text="بازهٔ تاریخ و واحد پول را انتخاب کنید. کارت‌ها و فهرست‌ها از اسناد آزمایشی SQLite ساخته شده‌اند؛ پیش‌نویس‌ها از جمع اسناد صادرشده جدا هستند." },
                    new { File="04-entry-purchase-01.png", Title="۲. ثبت فاکتور خرید", Text="طرف حساب و اقلام را بررسی کنید. وزن باسکول، تعداد و وزن سبد، افت، وزن خالص و فی را پیش از ذخیره کنترل کنید؛ مقدار نامعتبر برای اصلاح می‌ماند و ثبت نمی‌شود." },
                    new { File="03-settlement-01.png", Title="۳. پیگیری تسویه", Text="پرداخت و وصول را با مدرک مربوط تطبیق دهید. چک تا زمان تأیید وصول، پرداخت قطعی نیست؛ تحویل کالا به‌تنهایی رسید پرداخت محسوب نمی‌شود." },
                    new { File="04-payments-purchase-01.png", Title="۴. دیدن ریز پرداخت", Text="مبلغ نقدی و چک در ردیف‌های جدا دیده می‌شوند. شماره پیگیری، سررسید و وضعیت را با اصل مدرک تطبیق دهید." },
                    new { File="07-journal-01.png", Title="۵. مرور دفتر روزنامه", Text="رویدادهای فاکتور و پرداخت را جداگانه مرور کنید. واحدهای ریال و تومان با هم جمع نمی‌شوند؛ برای تصمیم مالی، سند مبنا را باز کنید." },
                    new { File="14-weighbridge-import-preview.png", Title="۶. پیش‌نمایش ورود باسکول", Text="فایل ساختگی را نگاشت و اصلاح کنید؛ تکرار تاریخ + ساعت با رکورد ذخیره‌شده را صریحاً ادغام، جایگزین یا رد کنید. ثبت واقعیِ این مرحله پشتیبان‌گیری و رویداد اتمی دارد و فقط جدول باسکول را تغییر می‌دهد؛ فاکتور یا پرداخت ایجاد نمی‌کند." },
                    new { File="13-mapped-import-preview.png", Title="۷. نگاشت فاکتور و پرداخت", Text="فایل آزمایشی را به ستون‌های مقصد نگاشت کنید و پیش‌نمایش و ردیف‌های صف را بررسی کنید؛ برای هر نوع ورود، پیام تأیید و ثبت متناظر همان مسیر را دنبال کنید." },
                    new { File="12-about-01.png", Title="۸. آشنایی با راهکار MindMazan", Text="صفحهٔ معرفی، مسیر کالا و وزن تا محاسبه و فاکتور، پرداخت و تسویه، و سپس گزارش و تصمیم مدیریتی را توضیح می‌دهد." },
                    new { File="15-user-guide-01.png", Title="۹. استفاده از راهنمای درون‌برنامه", Text="راهنمای تعاملی چهار گام شروع، دسترسی به بخش‌های پرکاربرد و نکته‌های پشتیبان‌گیری را یک‌جا در اختیارتان می‌گذارد. سیاست استفاده و ظرفیت را نیز شفاف توضیح می‌دهد." },
                    new { File="print-purchase-A4-Portrait-01.png", Title="۱۰. بازبینی نمونهٔ چاپ", Text="پیش‌نمایش چاپ روی کاغذ و جهت نمونه را بررسی کنید. این تصویر، آزمون چاپ فیزیکی با چاپگر واقعی نیست." }
                };
                var guide = new StringBuilder("<!doctype html><html lang='fa' dir='rtl'><head><meta charset='utf-8'><meta name='viewport' content='width=device-width,initial-scale=1'><meta name='color-scheme' content='light'><title>راهنمای تصویری مازندشت</title><style>");
                guide.Append(GuideStyle).Append("</style></head><body><div class='shell'>");
                guide.Append("<div class='masthead'><a class='brand' href='index.html'><span class='brand-mark'>م</span><span><b>مازندشت</b><small>MindMazan · راهنمای فارسی آفلاین</small></span></a><span class='offline'>نسخه ")
                    .Append(System.Net.WebUtility.HtmlEncode(gallery.Version)).Append(" · بدون اینترنت</span></div>");
                guide.Append("<header class='hero'><div><span class='eyebrow'>راهنمای تصویری گام‌به‌گام · برای شروع مطمئن</span><h1>از ثبت کالا تا مرور گزارش</h1><p>مسیرهای کلیدی برنامه را در چند گام کوتاه مرور کنید؛ هر تصویر به همان صفحهٔ واقعی برنامه در آزمون همین build پیوند دارد.</p><div class='hero-actions'><a href='#step-1'>شروع سریع ↓</a><a class='secondary' href='index.html'>بازکردن گالری کامل</a></div></div><div class='hero-art'><strong>مسیر کار مازندشت</strong><span>۰۱ · کالا و وزن</span><span>۰۲ · محاسبه و فاکتور</span><span>۰۳ · پرداخت و تسویه</span><span>۰۴ · گزارش و تصمیم</span></div></header>");
                guide.Append("<aside class='toc'><h2>فهرست راهنما</h2><nav>");
                for (int index = 0; index < steps.Length; index++)
                    guide.Append("<a href='#step-").Append((index + 1).ToString(CultureInfo.InvariantCulture)).Append("'>")
                        .Append(Core.PersianText.Digits((index + 1).ToString(CultureInfo.InvariantCulture))).Append(" · ")
                        .Append(System.Net.WebUtility.HtmlEncode(steps[index].Title.Substring(3))).Append("</a>");
                guide.Append("<a href='#usage-policy'>سیاست استفاده و ظرفیت</a></nav><div class='toc-note'><b>بدون مهلت استفاده</b>برای این نسخه تاریخ انقضا یا سهمیهٔ تعداد فاکتور تعریف نشده است.</div></aside>");
                guide.Append("<main class='content'><section class='intro-card'><strong>قبل از شروع</strong><p>این راهنمای آفلاین همراه برنامه است. همهٔ نام‌ها، شماره‌ها، وزن‌ها و پرداخت‌های تصویرها دادهٔ ساختگی آزمون‌اند و هیچ اعتبار مالی ندارند. برای دیدن تصویر اصلی روی آن کلیک کنید. <a href='index.html'>گالری کامل و نمونه‌های چاپ</a></p></section>");
                for (int index = 0; index < steps.Length; index++)
                {
                    var step = steps[index];
                    var image = gallery.Images.FirstOrDefault(item => item.File == step.File);
                    if (image == null) throw new InvalidOperationException("Required illustrated guide screenshot is missing: " + step.File);
                    string stepId = "step-" + (index + 1).ToString(CultureInfo.InvariantCulture);
                    guide.Append("<article class='step-card' id='").Append(stepId).Append("'><span class='step-no'>")
                        .Append(Core.PersianText.Digits((index + 1).ToString(CultureInfo.InvariantCulture)))
                        .Append("</span><div class='step-copy'><h2>").Append(System.Net.WebUtility.HtmlEncode(step.Title))
                        .Append("</h2><p>").Append(System.Net.WebUtility.HtmlEncode(step.Text))
                        .Append("</p><figure><a href='").Append(System.Net.WebUtility.HtmlEncode(image.File))
                        .Append("'><img loading='lazy' decoding='async' src='").Append(System.Net.WebUtility.HtmlEncode(image.File))
                        .Append("' alt='").Append(System.Net.WebUtility.HtmlEncode(step.Title)).Append(" — دادهٔ آزمایشی'></a><figcaption><span>")
                        .Append(System.Net.WebUtility.HtmlEncode(step.Title)).Append(" · ")
                        .Append(image.Width.ToString(CultureInfo.InvariantCulture)).Append(" × ")
                        .Append(image.Height.ToString(CultureInfo.InvariantCulture)).Append(" px</span><a href='")
                        .Append(System.Net.WebUtility.HtmlEncode(image.File)).Append("'>مشاهدهٔ اندازهٔ اصلی ↗</a></figcaption></figure></div></article>");
                }
                guide.Append("<section class='policy' id='usage-policy'><h2>مدت استفاده و تعداد فاکتورها</h2><p>این برنامه تاریخ انقضا، نسخهٔ آزمایشی زمان‌دار، اشتراک اجباری، فعال‌سازی اینترنتی یا سهمیهٔ مجوزی برای تعداد فاکتور ندارد. شماره‌گذاری فاکتور با شمارندهٔ بزرگ‌دقت ادامه پیدا می‌کند؛ کار روزمره و ذخیرهٔ اطلاعات محلی به اینترنت وابسته نیست.</p><p>این به معنی ظرفیت فیزیکی بی‌نهایت نیست: ادامهٔ کار به پشتیبانی Windows و .NET، فضای دیسک، سلامت فایل پایگاه داده و نگهداری نسخهٔ پشتیبان بستگی دارد. برای محافظت از رایانه، پردازش یک فایل ورودی بسیار بزرگ ممکن است guardrail ایمنی داشته باشد؛ این محدودیت واردسازی، سقف تعداد اسناد ذخیره‌شده یا تاریخ انقضای برنامه نیست.</p><div class='policy-grid'><span>بدون تاریخ انقضا</span><span>بدون سقف سهمیهٔ فاکتور</span><span>بدون فعال‌سازی اینترنتی</span></div></section>");
                guide.Append("<footer class='footer'><h2>پیش از استفادهٔ عملیاتی</h2><p>تاریخ، عدد، مبالغ، چک‌ها و سند را با مدرک اصلی تطبیق دهید و نسخهٔ پشتیبان مستقل نگه دارید. Windows CI جای نصب روی رایانهٔ محل کار، کنترل حسابداری یا آزمون چاپگر واقعی را نمی‌گیرد.</p><a href='index.html'>بازگشت به گالری کامل ↑</a><small class='provenance'>Commit: ")
                    .Append(System.Net.WebUtility.HtmlEncode(gallery.Commit)).Append("</small></footer></main></div></body></html>");
                string guidePath = Path.Combine(galleryDirectory, "guide.html");
                File.WriteAllText(guidePath, guide.ToString(), new UTF8Encoding(false));
                string guideMarkup = File.ReadAllText(guidePath, new UTF8Encoding(false));
                if (!guideMarkup.Contains(gallery.Commit) || !guideMarkup.Contains("دادهٔ آزمایشی") ||
                    !guideMarkup.Contains("تاریخ انقضا") || !guideMarkup.Contains("سهمیهٔ مجوزی") ||
                    steps.Any(step => !guideMarkup.Contains(step.File)) ||
                    !File.ReadAllText(Path.Combine(galleryDirectory, "index.html")).Contains("guide.html"))
                    throw new InvalidOperationException("Illustrated guide is missing provenance, continuity policy, sample-data disclosure, or required screenshots.");
                if (gallery.Images.Count < 25 || !gallery.Images.Any(i => i.Kind == "print"))
                    throw new InvalidOperationException("Screenshot gallery is incomplete.");
            }
            finally{foreach(var pair in oldPrint)Database.SetSetting(pair.Key,pair.Value);Database.SetSetting("UiScale",oldScale);Database.SetSetting("AnimationLevel",oldLevel);ApplyAppearance();CloseNavigation();}
        }
        private void CapturePrintGallery()
        {
            Database.SetSetting("PrintMonochrome","False");Database.SetSetting("PrintFitOnePage","False");Database.SetSetting("PrintFontSize","11");Database.SetSetting("PrintTitleFontSize","19");Database.SetSetting("PrintRowPadding","2");Database.SetSetting("PrintSectionGapMm","2");Database.SetSetting("PrintSignatureGapMm","9");
            foreach(string key in new[]{"PrintShowPayments","PrintShowNotes","PrintShowSignatures","PrintShowBasketCount","PrintShowGrossWeight","PrintShowUnitPrice","PrintShowAmount"})Database.SetSetting(key,"True");
            foreach(string kind in new[]{"purchase","sale"})foreach(string paper in new[]{"A4","A5"})foreach(string direction in new[]{"Portrait","Landscape"})
                GalleryPrint(kind,paper,direction,6,false);
            GalleryPrint("purchase","Custom","Portrait",5,false);GalleryPrint("sale","A3","Landscape",8,false);GalleryPrint("sale","Letter","Portrait",8,false);
            GalleryPrint("purchase","A4","Portrait",3,true);
        }
        private void GalleryPrint(string kind,string paper,string direction,int rows,bool fit)
        {
            Database.SetSetting("PrintPaper",paper);Database.SetSetting("PrintOrientation",direction);Database.SetSetting("PrintWidthMm","210");Database.SetSetting("PrintHeightMm","330");Database.SetSetting("PrintFitOnePage",fit.ToString());
            var sample=new Invoice {InvoiceNumber="1405-130",CustomerName="طرف حساب آزمایشی",CustomerCode="P-00130",CustomerPhone="09110000130",DiscountAmount=1250m,Notes="تحویل کالا و تأیید مالی مطابق متن و امضای همین سند انجام می‌شود."};
            sample.Options.Kind=kind;sample.Options.IssuerName=Database.GetSetting("IssuerName","مازندشت");sample.Options.TaxEnabled=true;sample.Options.TaxPercent=0;
            for(int index=0;index<rows;index++)sample.Lines.Add(new InvoiceLine {ProductName="تامسون ممتاز · "+(index+1),BasketName="سبد آزمایشی",BasketCount=10,GrossWeight=105.25m,TarePerBasket=.5m,LossPercent=2.75m,Price=24500.5m});
            sample.ApplyRounding();sample.Payments.Add(new Payment {Amount=100000m,PaymentDate=DateTime.Today,TrackingCode="00130"});sample.Payments.Add(new Payment {Method="چک",Amount=50000m,ChequeNumber="00131",DueDate=DateTime.Today.AddDays(30)});
            var document=InvoiceDocument.Printable(sample);string text=new TextRange(document.ContentStart,document.ContentEnd).Text;
            if(text.Contains("وزن افت")||!text.Contains("اینجانب طرف حساب آزمایشی")||!text.Contains("تخفیف")||!text.Contains("مالیات بر ارزش افزوده"))throw new InvalidOperationException("Print gallery lost required customer disclosures.");
            var paginator=((IDocumentPaginatorSource)document).DocumentPaginator;paginator.ComputePageCount();var expected=PrintLayout.Paper();if(Math.Abs(document.PageWidth-expected.Width)>.1||Math.Abs(document.PageHeight-expected.Height)>.1||fit&&paginator.PageCount!=1)throw new InvalidOperationException("Print gallery paper geometry or one-page fitting is incorrect.");
            string key="print-"+kind+"-"+paper+"-"+direction+(fit?"-fit":"");
            for(int page=0;page<paginator.PageCount;page++)
            {
                string filename=key+"-"+(page+1).ToString("00")+".png";
                PrintEvidence.Save(document,Path.Combine("Screenshots",filename),page);if(page>0)File.Delete(Path.Combine(galleryDirectory,Path.ChangeExtension(filename,".xps")));
                GalleryImage(filename,(kind=="purchase"?"چاپ خرید":"چاپ فروش")+" · "+paper+" · "+(direction=="Portrait"?"عمودی":"افقی")+(fit?" · تک‌صفحه":"")+" · صفحه "+Core.PersianText.Digits((page+1).ToString()),"print");
            }
        }
    }
}
