using System;
using System.IO;
using System.Linq;
using System.Windows;
using System.Windows.Documents;
using MazandashtInvoiceStudio.Models;
namespace MazandashtInvoiceStudio.Services
{
    internal static class LossSmoke
    {
        private static void Assert(bool value,string message){if(!value)throw new InvalidOperationException(message);}
        internal static void Run()
        {
            string original=Environment.GetEnvironmentVariable("MAZAN_INVOICE_DATA_DIR"),skip=Environment.GetEnvironmentVariable("MAZAN_INVOICE_SKIP_DEFAULT_CATALOG"),parent=Database.DataDirectory;
            try
            {
                Environment.SetEnvironmentVariable("MAZAN_INVOICE_DATA_DIR",Path.Combine(parent,"loss-print-fixture"));Database.Initialize();
                var invoice=new Invoice {InvoiceNumber="LOSS-010",CustomerName="طرف حساب آزمون",CustomerCode="TEST"};
                var line=new InvoiceLine {ProductName="نام نمایشی اختصاصی",BasketName="نام داخلی سبد",GrossWeight=103m,BasketCount=6,TarePerBasket=.5m,Price=1000m};invoice.Lines.Add(line);
                line.LossPercent=2.75m;Assert(line.LossWeight==2.75m && line.NetWeight==97.25m,"Percentage did not calculate exact loss weight.");
                line.LossWeight=1.234m;Assert(line.LossPercent==1.2m && line.NetWeight==98.766m && line.Amount==98766m,"Manual weight was rounded back through its displayed percentage.");
                Database.SaveInvoice(invoice);var loaded=Database.LoadInvoiceByUid(invoice.Uid);Assert(loaded.Lines[0].LossWeight==1.234m && loaded.Lines[0].Amount==98766m,"Manual loss snapshot did not persist.");
                loaded.Lines[0].LossPercent=3m;Assert(loaded.Lines[0].AbsoluteLossKg==null && loaded.Lines[0].LossWeight==3m,"Percentage editing did not reset manual weight mode.");
                bool rejected=false;try{line.LossWeight=101m;}catch(ArgumentException){rejected=true;}Assert(rejected && line.LossWeight==1.234m,"Invalid loss weight mutated the line.");
                invoice.Payments.Add(new Payment {Method="نقدی",Amount=invoice.Total,ConfirmationState="legacy"});
                var legacyDoc=InvoiceDocument.Build(invoice);string legacyText=new TextRange(legacyDoc.ContentStart,legacyDoc.ContentEnd).Text;
                Assert(legacyText.Contains("تأیید تسویه قطعی منوط به تطبیق") && !InvoiceDocument.BalanceLabel(invoice).Contains("تسویه —"),"Legacy zero balance was falsely certified as final settlement.");
                invoice.Payments.Clear();invoice.Payments.Add(new Payment {Method="نقدی",Amount=invoice.Total,PaymentDate=DateTime.Today,IsConfirmed=true});invoice.Payments.Add(new Payment {Method="چک",Amount=500m,DueDate=DateTime.Today.AddDays(10)});
                var pendingDoc=InvoiceDocument.Build(invoice);string pendingText=new TextRange(pendingDoc.ContentStart,pendingDoc.ContentEnd).Text;
                Assert(pendingText.Contains("تعیین تکلیف این اسناد مستقل از مانده") && !pendingText.Contains("این سند بر مبنای پرداخت‌ها و دریافت‌های قطعی ثبت‌شده تسویه شده است"),"Pending instrument received an unconditional settlement statement.");
                invoice.Payments.Clear();
                MigrationChecks();
                Assert(PrintLayout.Stamp(new DateTimeOffset(2026,12,1,0,0,0,TimeSpan.Zero)).EndsWith("۰۳:۳۰:۰۰"),"Print timestamp is not Tehran time.");
                Database.SetSetting("PrintShowLossPercent","True"); // Old saved preferences must not expose internal loss details.
                foreach(var orientation in new[]{"Portrait","Landscape"})foreach(var paper in new[]{"A4","A5","A3","Letter","Custom"})
                {
                    Database.SetSetting("PrintOrientation",orientation);Database.SetSetting("PrintPaper",paper);Database.SetSetting("PrintWidthMm","180");Database.SetSetting("PrintHeightMm","250");
                    var doc=InvoiceDocument.Printable(invoice);Assert((orientation=="Landscape")== (doc.PageWidth>doc.PageHeight),"Incorrect paper orientation.");
                    string text=new TextRange(doc.ContentStart,doc.ContentEnd).Text;Assert(text.Contains("نام نمایشی اختصاصی") && !text.Contains("نام داخلی سبد") && !text.Contains("وزن افت") && !text.Contains("افت ٪") && !text.Contains("درصد افت") && !text.Contains("وزن سبد") && text.Contains("زمان چاپ (تهران)"),"Print identity or loss columns are incorrect.");
                    if(paper=="A4"){var smallPages=((IDocumentPaginatorSource)doc).DocumentPaginator;smallPages.ComputePageCount();Assert(smallPages.PageCount==1,"Standard one-row A4 invoice should fit in either orientation.");}
                    if(paper=="A4")Save(doc,"v010-"+orientation+".png");
                }
                Database.SetSetting("PrintPaper","A4");Database.SetSetting("PrintOrientation","Portrait");Database.SetSetting("PrintFitOnePage","True");
                bool overflow=false;
                for(int index=0;index<50;index++)
                {
                    var regular=InvoiceDocument.Build(invoice);var count=((IDocumentPaginatorSource)regular).DocumentPaginator;count.ComputePageCount();
                    if(count.PageCount>1){overflow=true;break;}
                    invoice.Lines.Add(new InvoiceLine {ProductName="ردیف فشرده "+index,GrossWeight=10m,Price=1000m});
                }
                Assert(overflow,"Compression fixture did not overflow a normal page.");
                var fitted=InvoiceDocument.Printable(invoice);var pages=((IDocumentPaginatorSource)fitted).DocumentPaginator;pages.ComputePageCount();Assert(pages.PageCount==1,"Single-page layout failed.");
                string content=new TextRange(fitted.ContentStart,fitted.ContentEnd).Text;foreach(var row in invoice.Lines)Assert(content.Contains(Core.PersianText.Digits(row.ProductName)),"Compression omitted an invoice row.");
                Save(fitted,"v010-fit-one-page.png");
                Environment.SetEnvironmentVariable("MAZAN_INVOICE_DATA_DIR",Path.Combine(parent,"default-catalog-fixture"));Environment.SetEnvironmentVariable("MAZAN_INVOICE_SKIP_DEFAULT_CATALOG",null);Database.Initialize();
                Assert(Catalog.Loads().Count>=10 && Catalog.Baskets().Count>=4 && Catalog.Products().Count>=2,"Fresh installation lacks editable default definitions.");
                var basket=Catalog.Baskets().First();Catalog.SaveBasket(basket.Name,.625m,basket.Id);Database.Initialize();Assert(Catalog.Baskets().First(b=>b.Id==basket.Id).TareKg==.625m,"Defaults overwrote an edited basket on restart.");
                foreach(var product in Catalog.Products())Assert(product.DisplayLabel==product.Name,"Product selector appends internal catalog details.");
                foreach(var image in Directory.GetFiles(Path.Combine(parent,"loss-print-fixture"),"v010-*.png"))File.Copy(image,Path.Combine(parent,Path.GetFileName(image)));
                File.WriteAllText(Path.Combine(parent,"loss-print-test.log"),"PASS exact bidirectional loss, manual weight persistence, invalid input, Tehran timestamp, paper orientation and dimensions, display names, one-page layout and editable defaults");
            }
            finally{Environment.SetEnvironmentVariable("MAZAN_INVOICE_DATA_DIR",original);Environment.SetEnvironmentVariable("MAZAN_INVOICE_SKIP_DEFAULT_CATALOG",skip);}
        }
        private static void MigrationChecks()
        {
            string previous=Environment.GetEnvironmentVariable("MAZAN_INVOICE_DATA_DIR"),parent=Database.DataDirectory;
            string backup=Directory.GetFiles(DatabaseBackupService.BackupDirectory,"BeforeLoss-v9-*.db").First();
            try
            {
                foreach(string mode in new[]{"rollback","backup-failure"})
                {
                    string dir=Path.Combine(parent,"migration-"+mode);Directory.CreateDirectory(dir);File.Copy(backup,Path.Combine(dir,"invoices.db"));Environment.SetEnvironmentVariable("MAZAN_INVOICE_DATA_DIR",dir);
                    if(mode=="rollback")using(var c=Database.Open())using(var q=c.CreateCommand()){q.CommandText="CREATE TRIGGER FailLossMigration BEFORE INSERT ON SchemaMigrations WHEN NEW.Version=9 BEGIN SELECT RAISE(ABORT,'rollback fixture'); END";q.ExecuteNonQuery();}
                    else File.WriteAllText(DatabaseBackupService.BackupDirectory,"block backup");
                    bool rejected=false;try{LossUpgrade.Migrate();}catch(Exception){rejected=true;}Assert(rejected,"Loss migration failure was ignored.");
                    using(var c=Database.Open())using(var q=c.CreateCommand())
                    {
                        q.CommandText="SELECT MAX(Version) FROM SchemaMigrations";Assert(Convert.ToInt32(q.ExecuteScalar())==8,"Failed loss migration advanced schema.");
                        q.CommandText="PRAGMA table_info(InvoiceLines)";using(var rd=q.ExecuteReader())while(rd.Read())Assert(Convert.ToString(rd["name"])!="AbsoluteLossExact","Loss migration DDL survived rollback.");
                    }
                }
            }
            finally{Environment.SetEnvironmentVariable("MAZAN_INVOICE_DATA_DIR",previous);}
        }
        private static void Save(System.Windows.Documents.FlowDocument doc,string name)
        {
            var pages=((IDocumentPaginatorSource)doc).DocumentPaginator;pages.ComputePageCount();var visual=pages.GetPage(0).Visual;
            var image=new System.Windows.Media.Imaging.RenderTargetBitmap((int)doc.PageWidth,(int)doc.PageHeight,96,96,System.Windows.Media.PixelFormats.Pbgra32);image.Render(visual);
            using(var output=File.Create(Path.Combine(Database.DataDirectory,name))){var png=new System.Windows.Media.Imaging.PngBitmapEncoder();png.Frames.Add(System.Windows.Media.Imaging.BitmapFrame.Create(image));png.Save(output);}
        }
    }
}
