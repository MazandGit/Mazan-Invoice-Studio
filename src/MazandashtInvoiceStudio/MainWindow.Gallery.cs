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
using MazandashtInvoiceStudio.Core;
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
        private string galleryDirectory;
        private GalleryManifest gallery;
        private void GalleryImage(string filename,string title,string kind="screen")
        {
            string path=Path.Combine(galleryDirectory,filename);int width,height;
            using(var input=File.OpenRead(path)){var frame=BitmapFrame.Create(input,BitmapCreateOptions.None,BitmapCacheOption.OnLoad);width=frame.PixelWidth;height=frame.PixelHeight;}
            string hash;using(var sha=SHA256.Create())using(var input=File.OpenRead(path))hash=BitConverter.ToString(sha.ComputeHash(input)).Replace("-","").ToLowerInvariant();
            gallery.Images.Add(new GalleryItem {File=filename,Title=title,Kind=kind,Width=width,Height=height,Sha256=hash});
        }
        private static IEnumerable<T> GalleryVisualChildren<T>(DependencyObject root) where T:DependencyObject
        {
            if(root==null)yield break;
            if(root is T match)yield return match;
            for(int index=0;index<VisualTreeHelper.GetChildrenCount(root);index++)
                foreach(T child in GalleryVisualChildren<T>(VisualTreeHelper.GetChild(root,index)))yield return child;
        }
        private static T GalleryNamedControl<T>(DependencyObject root,string name) where T:FrameworkElement
        {
            return GalleryVisualChildren<T>(root).FirstOrDefault(control=>string.Equals(control.Name,name,StringComparison.Ordinal));
        }
        private void CaptureGallery(string key,string title,ScrollViewer scroll=null)
        {
            StopInlineAnimation();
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
            string[] printPapers={"A4","A5","A3","Letter","Custom"};
            string[] paperProfileSettings={"PrintOrientation","PrintFontSize","PrintTitleFontSize","PrintRowPadding","PrintMarginMm","PrintSectionGapMm","PrintSignatureGapMm","PrintFitOnePage"};
            var printKeys=new[]{"PrintPaper","PrintOrientation","PrintWidthMm","PrintHeightMm","PrintMonochrome","PrintFitOnePage","PrintFontSize","PrintTitleFontSize","PrintRowPadding","PrintMarginMm","PrintSectionGapMm","PrintSignatureGapMm","PrintShowPayments","PrintShowNotes","PrintShowSignatures","PrintShowBasketCount","PrintShowGrossWeight","PrintShowUnitPrice","PrintShowAmount"}
                .Concat(paperProfileSettings.SelectMany(setting=>printPapers.Select(paper=>PrintColumnLayout.PaperProfileSettingKey(setting,paper))))
                .Concat(printPapers.Select(PrintColumnLayout.SettingKey)).Distinct(StringComparer.OrdinalIgnoreCase).ToArray();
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
                    NewInvoice(kind);ShowInvoiceEditor();var product=ProductCombo.Items.Cast<object>().OfType<CatalogProduct>().First();SetProductComboSelection(product);AddSelectedProduct_Click(this,new RoutedEventArgs());CommitGrid(LinesGrid);
                    var line=invoice.Lines.First();if(string.IsNullOrWhiteSpace(line.ProductName)||!line.BasketId.HasValue)throw new InvalidOperationException("Gallery entry sample did not select a registered product and basket.");line.GrossWeight=105.25m;line.BasketCount=10;line.LossPercent=2.75m;line.Price=24500.5m;var account=customers.FirstOrDefault(c=>c.PartyRole=="هر دو")??customers.First();CustomerCombo.SelectedItem=account;invoice.Options.PartyDetails=ContactDetailsFormatter.ForParty(account);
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
                hub.SelectedIndex=5;Pump();
                var communicationPanel=(FrameworkElement)((TabItem)hub.Items[5]).Content;
                var communicationChannel=GalleryNamedControl<ComboBox>(communicationPanel,"CommunicationChannelSelector");
                var communicationMode=GalleryNamedControl<ComboBox>(communicationPanel,"CommunicationModeSelector");
                var communicationMethod=GalleryNamedControl<ComboBox>(communicationPanel,"CommunicationHttpMethodSelector");
                var communicationEndpoint=GalleryNamedControl<TextBox>(communicationPanel,"CommunicationEndpointField");
                var communicationContentType=GalleryNamedControl<TextBox>(communicationPanel,"CommunicationContentTypeField");
                var communicationAuthHeaderName=GalleryNamedControl<TextBox>(communicationPanel,"CommunicationAuthHeaderNameField");
                var communicationAuthHeaderPrefix=GalleryNamedControl<TextBox>(communicationPanel,"CommunicationAuthHeaderPrefixField");
                var communicationRequest=GalleryNamedControl<TextBox>(communicationPanel,"CommunicationRequestTemplateField");
                var communicationSecret=GalleryNamedControl<PasswordBox>(communicationPanel,"CommunicationApiSecretField");
                var communicationSecretStatus=GalleryNamedControl<TextBlock>(communicationPanel,"CommunicationApiSecretStatus");
                if(communicationChannel==null||communicationMode==null||communicationMethod==null||communicationEndpoint==null||communicationContentType==null||communicationAuthHeaderName==null||communicationAuthHeaderPrefix==null||communicationRequest==null||communicationSecret==null||communicationSecretStatus==null)
                    throw new InvalidOperationException("Communication settings controls needed for the illustrated SMS guide are missing.");
                communicationChannel.SelectedValue="sms";communicationMode.SelectedValue="http";communicationMethod.SelectedItem="POST";
                communicationEndpoint.Text="https://gateway.seven.io/api/sms";communicationContentType.Text="application/x-www-form-urlencoded";
                communicationAuthHeaderName.Text="X-Api-Key";communicationAuthHeaderPrefix.Text="";
                communicationRequest.Text="to={{recipient}}&text={{message}}";communicationSecret.Password="";
                communicationSecretStatus.Text="برای تصویر، کلید محرمانه عمداً وارد نشده است.";Pump();
                CaptureGallery("13-communication-sms-seven","تنظیم پیامک seven.io · نمونه بدون کلید محرمانه",InlineScroll);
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
                string weighbridgePreview=Path.Combine(Database.DataDirectory,"v140-weighbridge-import-preview.png");if(File.Exists(weighbridgePreview)){File.Copy(weighbridgePreview,Path.Combine(galleryDirectory,"14-weighbridge-import-preview.png"),true);GalleryImage("14-weighbridge-import-preview.png","پیشنمایش و رفع تکرار ورود باسکول — داده آزمایشی");}
                string mapping=Path.Combine(Database.DataDirectory,"v110-financial-import.png");if(File.Exists(mapping)){File.Copy(mapping,Path.Combine(galleryDirectory,"13-mapped-import-preview.png"),true);GalleryImage("13-mapped-import-preview.png","نگاشت و صف واقعی ورود فاکتور و پرداخت");}
                CapturePrintGallery();
                using(var output=File.Create(Path.Combine(galleryDirectory,"manifest.json")))new DataContractJsonSerializer(typeof(GalleryManifest)).WriteObject(output,gallery);
                var html=new StringBuilder("<!doctype html><html lang='fa' dir='rtl'><meta charset='utf-8'><meta name='viewport' content='width=device-width'><title>گالری مازندشت</title><style>body{font-family:Tahoma,sans-serif;background:#f1f5f2;color:#193e2c;margin:24px}header{background:white;padding:24px;border-radius:20px}main{display:grid;grid-template-columns:repeat(auto-fit,minmax(340px,1fr));gap:18px}article{background:white;border:1px solid #d5e4d9;border-radius:16px;padding:12px;margin-top:18px}img{width:100%;height:auto}a{color:#176b55}small{direction:ltr;display:block}</style><header><h1>تصاویر تمام بخش‌ها و نسخه‌های چاپ</h1><p>تمام اطلاعات داخل تصاویر، دادهٔ آزمایشی آزمون خودکار است و اعتبار مالی ندارد. برای دیدن تصویر کامل روی آن کلیک کنید. بخش‌های بلند با هم‌پوشانی در چند تصویر ثبت شده‌اند.</p><p><a href='guide.html'>رفتن به راهنمای تصویری فارسی گام‌به‌گام</a></p><small>Commit: ");
                html.Append(System.Net.WebUtility.HtmlEncode(gallery.Commit)).Append("</small></header><main>");
                foreach(var item in gallery.Images)html.Append("<article><h3>").Append(System.Net.WebUtility.HtmlEncode(item.Title)).Append("</h3><a href='").Append(System.Net.WebUtility.HtmlEncode(item.File)).Append("'><img loading='lazy' src='").Append(System.Net.WebUtility.HtmlEncode(item.File)).Append("' alt='").Append(System.Net.WebUtility.HtmlEncode(item.Title)).Append("'></a><small>").Append(item.Width).Append(" × ").Append(item.Height).Append("</small></article>");
                File.WriteAllText(Path.Combine(galleryDirectory,"index.html"),html.Append("</main></html>").ToString(),new UTF8Encoding(false));

                var steps=new[]
                {
                    new {File="01-dashboard-01.png",Title="۱. مرور میزکار",Text="بازهٔ تاریخ و واحد پول را انتخاب کنید. کارت‌ها و فهرست‌ها از اسناد آزمایشی SQLite ساخته شده‌اند؛ پیش‌نویس‌ها از جمع اسناد صادرشده جدا هستند."},
                    new {File="04-entry-purchase-01.png",Title="۲. ثبت فاکتور خرید",Text="طرف حساب و اقلام را بررسی کنید. وزن باسکول، تعداد و وزن سبد، افت، وزن خالص و فی را پیش از ذخیره کنترل کنید؛ مقدار نامعتبر برای اصلاح می‌ماند و ثبت نمی‌شود."},
                    new {File="03-settlement-01.png",Title="۳. پیگیری تسویه",Text="پرداخت و وصول را با مدرک مربوط تطبیق دهید. چک تا زمان تأیید وصول، پرداخت قطعی نیست؛ تحویل کالا به‌تنهایی رسید پرداخت محسوب نمی‌شود."},
                    new {File="04-payments-purchase-01.png",Title="۴. دیدن ریز پرداخت",Text="مبلغ نقدی و چک در ردیف‌های جدا دیده می‌شوند. شماره پیگیری، سررسید و وضعیت را با اصل مدرک تطبیق دهید."},
                    new {File="07-journal-01.png",Title="۵. مرور دفتر روزنامه",Text="رویدادهای فاکتور و پرداخت را جداگانه مرور کنید. واحدهای ریال و تومان با هم جمع نمی‌شوند؛ برای تصمیم مالی، سند مبنا را باز کنید."},
                    new {File="14-weighbridge-import-preview.png",Title="۶. پیش‌نمایش ورود باسکول",Text="فایل ساختگی را نگاشت و اصلاح کنید؛ تکرار تاریخ + ساعت با رکورد ذخیره‌شده را صریحاً ادغام، جایگزین یا رد کنید. ثبت واقعیِ این مرحله پشتیبان‌گیری و رویداد اتمی دارد و فقط جدول باسکول را تغییر می‌دهد؛ فاکتور یا پرداخت ایجاد نمی‌کند."},
                    new {File="13-mapped-import-preview.png",Title="۷. نگاشت فاکتور و پرداخت",Text="فایل آزمایشی را به ستون‌های مقصد نگاشت کنید و پیش‌نمایش و ردیف‌های صف را بررسی کنید؛ برای هر نوع ورود، پیام تأیید و ثبت متناظر همان مسیر را دنبال کنید."},
                    new {File="12-about-01.png",Title="۸. آشنایی با راهکار MindMazan",Text="صفحهٔ معرفی، مسیر کالا و وزن تا محاسبه و فاکتور، پرداخت و تسویه، و سپس گزارش و تصمیم مدیریتی را توضیح می‌دهد."},
                    new {File="print-purchase-A4-Portrait-01.png",Title="۹. بازبینی نمونهٔ چاپ",Text="پیش‌نمایش چاپ روی کاغذ و جهت نمونه را بررسی کنید. این تصویر، آزمون چاپ فیزیکی با چاپگر واقعی نیست."},
                    new {File="13-communication-sms-seven-01.png",Title="۱۰. نمونهٔ تصویری تنظیم API پیامک · seven.io",Text="این تصویر صفحهٔ واقعی تنظیم ارتباطات برنامه را با مقادیر نمونهٔ seven.io نشان می‌دهد؛ کلید API عمداً خالی است و هیچ پیام یا اعتباری ارسال نشده است. پس از ساخت حساب و کلید در پنل رسمی، مقدار کلید را فقط در کادر رمزدار محلی وارد کنید. این نمونه انتخاب درگاه برای کاربر نیست؛ نمونهٔ ایران با کاوه‌نگار و لینک‌های رسمی سایر پیام‌رسان‌ها در راهنمای کاربر همراه بسته آمده‌اند."}
                };
                var guide=new StringBuilder("<!doctype html><html lang='fa' dir='rtl'><meta charset='utf-8'><meta name='viewport' content='width=device-width'><title>راهنمای تصویری مازندشت</title><style>body{font-family:Tahoma,sans-serif;background:#f1f5f2;color:#193e2c;line-height:1.9;margin:0;padding:20px}main{max-width:1000px;margin:auto}header,article,footer{background:#fff;border:1px solid #d5e4d9;border-radius:18px;padding:20px;margin:0 0 16px}h1,h2{color:#174b38}article img{display:block;width:100%;height:auto;border:1px solid #e0e9e3;border-radius:12px;margin-top:12px}a{color:#176b55;font-weight:bold}.badge{color:#805b20;font-size:13px}small{direction:ltr;display:block;color:#64776d}</style><main><header><p class='badge'>راهنمای تصویری گام‌به‌گام · نسخه ");
                guide.Append(System.Net.WebUtility.HtmlEncode(gallery.Version)).Append("</p><h1>از ثبت کالا تا گزارش و نمونهٔ تنظیم پیامک</h1><p>این راهنما با تصویرهای واقعیِ صفحه‌های برنامه در آزمون خودکار ساخته شده است. همهٔ شماره‌ها، نام‌ها، وزن‌ها و پرداخت‌های داخل تصویر <strong>دادهٔ آزمایشی</strong> هستند و هیچ اعتبار مالی ندارند. تصویر تنظیم SMS نیز صرفاً یک نمونهٔ محلی است؛ کلید API در آن وارد نشده است. برای مشاهدهٔ همهٔ صفحه‌ها و اندازه‌های چاپ، <a href='index.html'>گالری کامل</a> را باز کنید.</p><small>Commit: ").Append(System.Net.WebUtility.HtmlEncode(gallery.Commit)).Append("</small></header>");
                foreach(var step in steps)
                {
                    var image=gallery.Images.FirstOrDefault(item=>item.File==step.File);
                    if(image==null)throw new InvalidOperationException("Required illustrated guide screenshot is missing: "+step.File);
                    guide.Append("<article><h2>").Append(System.Net.WebUtility.HtmlEncode(step.Title)).Append("</h2><p>").Append(System.Net.WebUtility.HtmlEncode(step.Text)).Append("</p><a href='").Append(System.Net.WebUtility.HtmlEncode(image.File)).Append("'><img loading='lazy' src='").Append(System.Net.WebUtility.HtmlEncode(image.File)).Append("' alt='").Append(System.Net.WebUtility.HtmlEncode(step.Title)).Append(" — دادهٔ آزمایشی'></a>");
                    if(step.File=="13-communication-sms-seven-01.png")
                    {
                        foreach(var extraImage in gallery.Images.Where(item=>item.File.StartsWith("13-communication-sms-seven-",StringComparison.Ordinal)&&!string.Equals(item.File,step.File,StringComparison.Ordinal)).OrderBy(item=>item.File,StringComparer.Ordinal))
                            guide.Append("<figure><figcaption>").Append(System.Net.WebUtility.HtmlEncode(extraImage.Title)).Append("</figcaption><a href='").Append(System.Net.WebUtility.HtmlEncode(extraImage.File)).Append("'><img loading='lazy' src='").Append(System.Net.WebUtility.HtmlEncode(extraImage.File)).Append("' alt='").Append(System.Net.WebUtility.HtmlEncode(extraImage.Title)).Append("'></a></figure>");
                        guide.Append("<div style='margin-top:18px;padding:18px;background:#edf6f0;border:1px solid #c9dfd0;border-radius:14px'><h3>نمونه‌های پیکربندی پیامک بر اساس کشور مقصد</h3><p>این کارت‌ها فقط نمونه‌اند و برای شما درگاه نهایی انتخاب نمی‌کنند؛ ابتدا کشور گیرنده، پوشش، نوع مسیر و تعرفهٔ حساب را در پنل رسمی بررسی کنید.</p><div style='display:grid;grid-template-columns:repeat(auto-fit,minmax(260px,1fr));gap:12px'><section style='background:#fff;border:1px solid #d5e4d9;border-radius:10px;padding:14px'><h4>بریتانیا / مقصدهای پشتیبانی‌شده · seven.io</h4><p>۱) <a href='https://dashboard.seven.io/signup' target='_blank' rel='noopener'>ساخت حساب رسمی</a> ← ۲) در Developer یک API key بسازید ← ۳) این تصویر را عیناً در برنامه وارد کنید؛ API key فقط در کادر رمزدار.</p><p><code>POST · https://gateway.seven.io/api/sms</code><br><code>application/x-www-form-urlencoded</code><br><code>X-Api-Key</code> · پیشوند خالی<br><code>to={{recipient}}&amp;text={{message}}</code></p><p>اگر خط فرستنده در حساب مجاز است، فیلد <code>&amp;from=Sender</code> را با مقدار واقعیِ تأییدشده جایگزین کنید؛ در غیر این صورت فیلد را اضافه نکنید. گیرنده را با قالب بین‌المللی مورد قبول پنل وارد کنید. <a href='https://docs.seven.io/en/rest-api/endpoints/sms' target='_blank' rel='noopener'>مستند رسمی ارسال</a> · <a href='https://docs.seven.io/en/rest-api/authentication' target='_blank' rel='noopener'>احراز هویت</a> · <a href='https://www.seven.io/en/prices/' target='_blank' rel='noopener'>قیمت روز</a> · <a href='https://www.seven.io/en/full-sms-pricelist/' target='_blank' rel='noopener'>فهرست قیمت کشورها</a>. در فهرست رسمی کشورها در ۱۳ دسامبر ۲۰۲۶، نرخ seven.io برای بریتانیا (GB) €0.075 و ایران (IR) €0.30636 به‌ازای هر SMS بود؛ صفحهٔ رسمی قیمت €0.075 را برای SMS استاندارد ۱۶۰ نویسه اعلام می‌کند. قیمت‌ها پیش از مالیات قانونی‌اند و مقصدهای خارج اتحادیهٔ اروپا ممکن است متفاوت باشند. طبق <a href='https://help.seven.io/en/sms/sms-pricing' target='_blank' rel='noopener'>راهنمای رسمی بخش‌بندی</a>، GSM-7 در بخش تکی ۱۶۰ و چندبخشی ۱۵۳ نویسه، و متن فارسی/UCS-2 به‌ترتیب ۷۰ و ۶۷ نویسه جا می‌گیرد؛ هر بخش جداگانه هزینه دارد. این رقم فهرست عمومی است و نرخ تضمینی حساب/اپراتور نیست؛ برای قیمت زندهٔ حساب/شبکه، <code>GET /api/pricing?country=GB</code> را با API key همان حساب از <a href='https://docs.seven.io/en/rest-api/endpoints/account#prices' target='_blank' rel='noopener'>مستند رسمی استعلام قیمت</a> بررسی کنید. برنامه این استعلام را انجام نمی‌دهد؛ نرخ بریتانیا و مسیر مجاز را پیش از خرید اعتبار دوباره در پنل رسمی تأیید کنید.</p></section><section style='background:#fff;border:1px solid #d5e4d9;border-radius:10px;padding:14px'><h4>ایران · کاوه‌نگار</h4><p>۱) <a href='https://console.kavenegar.com/membership/signup' target='_blank' rel='noopener'>ثبت‌نام رسمی</a> و دریافت API key ← ۲) کلید را فقط در کادر رمزدار وارد کنید ← ۳) شمارهٔ خط فرستنده را فقط اگر در پنل فعال است اضافه کنید.</p><p><code>POST · https://api.kavenegar.com/v1/{{token}}/sms/send.json</code><br><code>application/x-www-form-urlencoded</code><br>هدر احراز هویت خالی؛ کلید در مسیر با <code>{{token}}</code><br><code>receptor={{recipient}}&amp;message={{message}}</code></p><p><a href='https://kavenegar.com/rest.html' target='_blank' rel='noopener'>مستند رسمی و پارامترهای ارسال</a>. پاسخ API فیلد `entries[].cost` را به ریال برمی‌گرداند؛ برنامه بدنه را نمی‌خواند و نرخ ثابت اینجا درج نشده است. پوشش کشور، خط، تعرفه و هزینهٔ چندبخشی را پیش از ارسال از پنل بررسی کنید.</p></section></div><p><strong>آزمایش:</strong> شمارهٔ خودتان را وارد کنید، گیرنده و متن را بازبینی کنید، سپس در پنل سرویس کد پاسخ/هزینه و وضعیت تحویل را ببینید. برنامه فقط وضعیت HTTP را می‌سنجد و بدنهٔ پاسخ API را نمی‌خواند؛ پاسخ/کد واقعی و گزارش تحویل را در پنل ارائه‌دهنده کنترل کنید.</p></div>");
                    }
                    guide.Append("</article>");
                }
                guide.Append("<footer><h2>پیش از استفادهٔ عملیاتی</h2><p>تاریخ، عدد، مبالغ، چک‌ها و سند را با مدرک اصلی تطبیق دهید و نسخهٔ پشتیبان مستقل نگه دارید. خروجی Windows CI و تصویر چاپ، جای نصب روی رایانهٔ محل کار، کنترل حسابداری یا آزمون چاپگر واقعی را نمی‌گیرد.</p></footer></main></html>");
                string guidePath=Path.Combine(galleryDirectory,"guide.html");
                File.WriteAllText(guidePath,guide.ToString(),new UTF8Encoding(false));
                string guideMarkup=File.ReadAllText(guidePath,new UTF8Encoding(false));
                if(!guideMarkup.Contains(gallery.Commit)||!guideMarkup.Contains("دادهٔ آزمایشی")||steps.Any(step=>!guideMarkup.Contains(step.File))||!File.ReadAllText(Path.Combine(galleryDirectory,"index.html")).Contains("guide.html"))
                    throw new InvalidOperationException("Illustrated guide is missing provenance, sample-data disclosure or required screenshots.");
                if(gallery.Images.Count<25||!gallery.Images.Any(i=>i.Kind=="print"))throw new InvalidOperationException("Screenshot gallery is incomplete.");
            }
            finally{foreach(var pair in oldPrint)Database.SetSetting(pair.Key,pair.Value);Database.SetSetting("UiScale",oldScale);Database.SetSetting("AnimationLevel",oldLevel);ApplyAppearance();}
        }
        private void CapturePrintGallery()
        {
            Database.SetSetting("PrintMonochrome","False");Database.SetSetting("PrintFitOnePage","False");Database.SetSetting("PrintFontSize","11");Database.SetSetting("PrintTitleFontSize","19");Database.SetSetting("PrintRowPadding","2");Database.SetSetting("PrintMarginMm","12");Database.SetSetting("PrintSectionGapMm","2");Database.SetSetting("PrintSignatureGapMm","9");
            foreach(string paper in new[]{"A4","A5","A3","Letter","Custom"})
            {
                Database.SetSetting(PrintColumnLayout.PaperProfileSettingKey("PrintOrientation",paper),"Portrait");
                Database.SetSetting(PrintColumnLayout.PaperProfileSettingKey("PrintFontSize",paper),"11");
                Database.SetSetting(PrintColumnLayout.PaperProfileSettingKey("PrintTitleFontSize",paper),"19");
                Database.SetSetting(PrintColumnLayout.PaperProfileSettingKey("PrintRowPadding",paper),"2");
                Database.SetSetting(PrintColumnLayout.PaperProfileSettingKey("PrintMarginMm",paper),"12");
                Database.SetSetting(PrintColumnLayout.PaperProfileSettingKey("PrintSectionGapMm",paper),"2");
                Database.SetSetting(PrintColumnLayout.PaperProfileSettingKey("PrintSignatureGapMm",paper),"9");
                Database.SetSetting(PrintColumnLayout.PaperProfileSettingKey("PrintFitOnePage",paper),"False");
                Database.SetSetting(PrintColumnLayout.SettingKey(paper),PrintColumnLayout.DefaultWidthsText(paper));
            }
            foreach(string key in new[]{"PrintShowPayments","PrintShowNotes","PrintShowSignatures","PrintShowBasketCount","PrintShowGrossWeight","PrintShowUnitPrice","PrintShowAmount"})Database.SetSetting(key,"True");
            foreach(string kind in new[]{"purchase","sale"})foreach(string paper in new[]{"A4","A5"})foreach(string direction in new[]{"Portrait","Landscape"})
                GalleryPrint(kind,paper,direction,6,false);
            GalleryPrint("purchase","Custom","Portrait",5,false);GalleryPrint("sale","A3","Landscape",8,false);GalleryPrint("sale","Letter","Portrait",8,false);
            GalleryPrint("purchase","A4","Portrait",3,true);
        }
        private void GalleryPrint(string kind,string paper,string direction,int rows,bool fit)
        {
            Database.SetSetting("PrintPaper",paper);Database.SetSetting("PrintOrientation",direction);Database.SetSetting("PrintWidthMm","210");Database.SetSetting("PrintHeightMm","330");Database.SetSetting("PrintFitOnePage",fit.ToString());
            Database.SetSetting(PrintColumnLayout.PaperProfileSettingKey("PrintOrientation",paper),direction);
            Database.SetSetting(PrintColumnLayout.PaperProfileSettingKey("PrintFitOnePage",paper),fit.ToString());
            var sample=new Invoice {InvoiceNumber="1405-130",CustomerName="طرف حساب آزمایشی",CustomerCode="P-00130",CustomerPhone="09110000130",DiscountAmount=1250m,Notes="تحویل کالا و تأیید مالی مطابق متن و امضای همین سند انجام می‌شود."};
            sample.Options.Kind=kind;sample.Options.IssuerName=Database.GetSetting("IssuerName","مازندشت");sample.Options.TaxEnabled=true;sample.Options.TaxPercent=0;
            for(int index=0;index<rows;index++)sample.Lines.Add(new InvoiceLine {ProductName="تامسون ممتاز · "+(index+1),BasketName="سبد آزمایشی",BasketCount=10,GrossWeight=105.25m,TarePerBasket=.5m,LossPercent=2.75m,Price=24500.5m});
            sample.ApplyRounding();sample.Payments.Add(new Payment {Amount=100000m,PaymentDate=DateTime.Today,TrackingCode="00130"});sample.Payments.Add(new Payment {Method="چک",Amount=50000m,ChequeNumber="00131",DueDate=DateTime.Today.AddDays(30)});
            var document=InvoiceDocument.Printable(sample);string text=new TextRange(document.ContentStart,document.ContentEnd).Text;
            string taxDetailLabel=kind=="sale"?"ارزش افزودهٔ محاسباتی":"مالیات بر ارزش افزوده";
            if(text.Contains("وزن افت")||!text.Contains("اینجانب طرف حساب آزمایشی")||!text.Contains("تخفیف")||!text.Contains(taxDetailLabel))throw new InvalidOperationException("Print gallery lost required customer disclosures.");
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
