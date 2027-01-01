using System;
using System.Collections.Generic;
using System.Data;
using System.Data.SQLite;
using System.Globalization;
using System.Linq;
using System.Security.Cryptography;
using System.Text;
using MazandashtInvoiceStudio.Models;

namespace MazandashtInvoiceStudio.Services
{
    internal sealed class FinancialImportPlan
    {
        internal string Revision;
        internal readonly List<Invoice> Invoices = new List<Invoice>();
        internal readonly List<Tuple<string,Payment>> Payments = new List<Tuple<string,Payment>>();
        internal readonly List<Tuple<string,string,string,string>> Keys = new List<Tuple<string,string,string,string>>();
        internal readonly DataTable Preview = new DataTable();
        internal int PreviewRowCount { get; private set; }
        internal int ErrorRows { get; private set; }
        internal readonly List<string> ErrorExamples = new List<string>();
        internal readonly List<string> ErrorExamplesBeyondPreview = new List<string>();
        internal bool HasErrors;
        internal FinancialImportPlan(){foreach(var name in new[]{"گروه","ردیف","شماره سند","نتیجه","شرح","گرید / درجه","وزن باسکول","تعداد سبد","وزن خالی سبد","وزن افت","وزن خالص","فی","مبلغ","واحد پول"})Preview.Columns.Add(name);}
        internal DataRow Row(string group,int row,string number,string result,string details)
        {
            bool beyondPreview=PreviewRowCount>=ImportPreviewRows.MaximumDisplayedRows;
            PreviewRowCount++;
            if(result=="خطا")
            {
                HasErrors=true;ErrorRows++;
                string example=(group??"")+" · ردیف "+row.ToString(CultureInfo.InvariantCulture)+
                    (string.IsNullOrWhiteSpace(number)?"":" · سند "+number)+" · "+(details??"");
                if(example.Length>240)example=example.Substring(0,237)+"…";
                if(ErrorExamples.Count<5)ErrorExamples.Add(example);
                if(beyondPreview&&ErrorExamplesBeyondPreview.Count<5)ErrorExamplesBeyondPreview.Add(example);
            }
            return Preview.Rows.Count<ImportPreviewRows.MaximumDisplayedRows
                ?Preview.Rows.Add(group,row,number,result,details):null;
        }
        internal void Details(Invoice invoice)
        {
            foreach(var line in invoice.Lines)
            {
                var row=Row(invoice.Options.Kind=="purchase"?"خرید":"فروش",line.RowNumber,invoice.InvoiceNumber,"قلم فاکتور",line.ProductName);
                if(row==null)continue;
                row["گرید / درجه"]=line.GradeSnapshot;
                row["وزن باسکول"]=line.GrossWeight.ToString(CultureInfo.InvariantCulture);
                row["تعداد سبد"]=line.BasketCount.ToString(CultureInfo.InvariantCulture);
                row["وزن خالی سبد"]=line.TarePerBasket.ToString(CultureInfo.InvariantCulture);
                row["وزن افت"]=line.LossWeight.ToString(CultureInfo.InvariantCulture);
                row["وزن خالص"]=line.BillableNetWeight.ToString(CultureInfo.InvariantCulture);
                row["فی"]=line.Price.ToString(CultureInfo.InvariantCulture);
                row["مبلغ"]=line.Amount.ToString(CultureInfo.InvariantCulture);
                row["واحد پول"]=invoice.Options.Currency;
            }
        }
    }
    internal static class FinancialImport
    {
        internal static readonly CatalogSchema[] Schemas = {
            new CatalogSchema("PurchaseInvoices","فاکتور خرید","",new[]{new CatalogField("InvoiceNumber","شماره فاکتور",true),new CatalogField("IssueDate","تاریخ فاکتور",true),new CatalogField("CustomerCode","کد حساب",true),new CatalogField("ProductName","نام نمایشی محصول",true),new CatalogField("GradeSnapshot","گرید / درجه"),new CatalogField("GrossWeight","وزن باسکول",true),new CatalogField("BasketCount","تعداد سبد",true),new CatalogField("Price","فی",true),new CatalogField("LossPercent","درصد افت"),new CatalogField("LossWeight","وزن افت"),new CatalogField("Discount","تخفیف کل فاکتور"),new CatalogField("TaxPercent","درصد ارزش افزوده"),new CatalogField("Notes","ملاحظات")},new[]{"InvoiceNumber"}),
            new CatalogSchema("SaleInvoices","فاکتور فروش","",new[]{new CatalogField("InvoiceNumber","شماره فاکتور",true),new CatalogField("IssueDate","تاریخ فاکتور",true),new CatalogField("CustomerCode","کد حساب",true),new CatalogField("ProductName","نام نمایشی محصول",true),new CatalogField("GradeSnapshot","گرید / درجه"),new CatalogField("GrossWeight","وزن باسکول",true),new CatalogField("BasketCount","تعداد سبد",true),new CatalogField("Price","فی",true),new CatalogField("LossPercent","درصد افت"),new CatalogField("LossWeight","وزن افت"),new CatalogField("Discount","تخفیف کل فاکتور"),new CatalogField("TaxPercent","درصد ارزش افزوده"),new CatalogField("Notes","ملاحظات")},new[]{"InvoiceNumber"}),
            new CatalogSchema("Payments","پرداخت و دریافت","",new[]{new CatalogField("ExternalKey","شناسه یکتای پرداخت در مبدأ",true),new CatalogField("InvoiceNumber","شماره فاکتور",true),new CatalogField("Method","روش پرداخت",true),new CatalogField("Amount","مبلغ",true),new CatalogField("ConfirmationState","وضعیت: confirmed / pending",true),new CatalogField("PaymentDate","تاریخ پرداخت / وصول"),new CatalogField("DueDate","سررسید چک"),new CatalogField("ChequeNumber","شماره چک"),new CatalogField("Bank","بانک"),new CatalogField("TrackingCode","کد پیگیری"),new CatalogField("Notes","شرح پرداخت")},new[]{"ExternalKey"})
        };
        internal static void Migrate()
        {
            using(var c=Database.Open())using(var q=c.CreateCommand()){q.CommandText="SELECT MAX(Version) FROM SchemaMigrations";if(Convert.ToInt32(q.ExecuteScalar())>=10)return;}
            DatabaseBackupService.CreateBackup();
            using(var c=Database.Open())using(var tx=c.BeginTransaction(IsolationLevel.Serializable))
            {
                Exec(c,tx,"CREATE TABLE FinancialImportKeys(ExternalKey TEXT PRIMARY KEY,PayloadHash TEXT NOT NULL,InvoiceUid TEXT NOT NULL,Kind TEXT NOT NULL,CreatedAt TEXT NOT NULL); INSERT INTO SchemaMigrations VALUES(10,@date,'Financial import idempotency and audit; existing snapshots unchanged');",("@date",DateTime.UtcNow.ToString("o")));tx.Commit();
            }
        }
        internal static void ExportTemplate(string path)
        {
            using(var book=new ClosedXML.Excel.XLWorkbook())
            {
                var guide=book.Worksheets.Add("راهنما");guide.RightToLeft=true;
                string[] lines={"وقتی مقصد را صریحاً «فاکتور خرید» یا «فاکتور فروش» انتخاب و ستون شماره فاکتور را نگاشت کنید، هر ردیف ورودی یک پیش‌نویس مستقل و تک‌قلم می‌سازد.","ردیف‌های دارای شماره فاکتور تکراری هرگز خودکار گروه‌بندی نمی‌شوند و برای جلوگیری از ابهام خطا می‌گیرند. برای ثبت مستقل در دفتر، از برگهٔ «واردسازی چندشیتی دفاتر» استفاده کنید.","نام نمایشی محصول باید دقیقاً با یک محصول فعال منطبق باشد؛ طرف حساب و محصول را ابتدا از اطلاعات پایه وارد کنید. ستون اختیاری «گرید / درجه» فقط با مقدار واقعی پر شود و از نام محصول حدس زده نشود.","تخفیف مبلغ کل همان ردیف فاکتور است، نه تخفیف چند قلم. درصد ارزش افزوده می‌تواند صفر باشد. واحد پول هنگام ورود انتخاب می‌شود.","تاریخ کامل شمسی ۱۴۰۵/۰۱/۰۱ یا میلادی 2026-03-21 وارد شود. اعداد بدون جداکننده هزارگان وارد شوند؛ فرمول فقط با گزینهٔ محاسبهٔ Excel و برای فرمول‌های پشتیبانی‌شده ارزیابی می‌شود.","پرداخت: شناسه یکتای مبدأ ثابت و شماره فاکتور الزامی است. وضعیت فقط confirmed یا pending؛ برای confirmed تاریخ پرداخت لازم است.","چک: شماره چک و سررسید لازم است. پرداخت در انتظار بر مانده اثر ندارد. واردکردن مجدد شناسه با محتوای متفاوت رد می‌شود.","همه فاکتورهای ساخته‌شده پیش‌نویس می‌مانند؛ پس از بازبینی در آرشیو صادر کنید. پرداخت به فاکتور موجود یا فاکتورِ صریحاً ساخته‌شده در همین صف متصل می‌شود."};
                for(int r=0;r<lines.Length;r++)guide.Cell(r+1,1).Value=lines[r];guide.Column(1).Width=100;guide.Column(1).Style.Alignment.WrapText=true;
                foreach(var schema in Schemas)
                {
                    var ws=book.Worksheets.Add(schema.Key);ws.RightToLeft=true;
                    for(int i=0;i<schema.Fields.Length;i++){ws.Cell(1,i+1).Value=schema.Fields[i].Title;ws.Column(i+1).Width=26;ws.Column(i+1).Style.NumberFormat.Format="@";}
                    ws.Row(1).Style.Font.Bold=true;ws.SheetView.FreezeRows(1);
                }
                book.SaveAs(path);
            }
        }
        internal static DateTime ParseDate(string text)
        {
            text=Digits(text).Replace('-','/');var parts=text.Split('/');
            if(parts.Length!=3 || !int.TryParse(parts[0],out int y) || !int.TryParse(parts[1],out int m) || !int.TryParse(parts[2],out int d))throw new FormatException("تاریخ کامل با قالب ۱۴۰۵/۰۱/۰۱ یا 2026-03-21 وارد شود.");
            try{return y>=1300 && y<=1600?new PersianCalendar().ToDateTime(y,m,d,0,0,0,0):y>=1900 && y<=2200?new DateTime(y,m,d):throw new FormatException();}
            catch{throw new FormatException("تاریخ نامعتبر است؛ سال چهاررقمی شمسی یا میلادی لازم است.");}
        }
        private static string Digits(string text)
        {
            var b=new StringBuilder();foreach(char c in (text??"").Trim())b.Append(c>='۰'&&c<='۹'?(char)('0'+c-'۰'):c>='٠'&&c<='٩'?(char)('0'+c-'٠'):c=='٫'?'.':c);return b.ToString();
        }
        private static decimal Number(string text,bool required=false)
        {
            text=Digits(text);if(text.Length==0&&!required)return 0m;
            if(!decimal.TryParse(text,NumberStyles.AllowDecimalPoint|NumberStyles.AllowLeadingSign,CultureInfo.InvariantCulture,out decimal value)||value<0)throw new FormatException("عدد نامنفی بدون جداکننده هزارگان لازم است: "+text);return value;
        }
        private static string Hash(string text){using(var sha=SHA256.Create())return BitConverter.ToString(sha.ComputeHash(Encoding.UTF8.GetBytes(text))).Replace("-","");}
        private static string Pack(IEnumerable<string> fields)=>string.Concat(fields.Select(v=>(v??"").Length+":"+(v??"")));
        internal static string Revision(SQLiteConnection c,SQLiteTransaction tx)
        {
            var b=new StringBuilder();
            foreach(string table in new[]{"Invoices","InvoiceLines","Payments","Customers","CargoTypes","Baskets","CargoBaskets","FinancialImportKeys","Settings"})
            using(var q=c.CreateCommand())
            {
                q.Transaction=tx;q.CommandText="SELECT * FROM "+table+" ORDER BY "+(table=="Settings"?"Key":table=="FinancialImportKeys"?"ExternalKey":table=="CargoBaskets"?"CargoId,BasketId":table=="Invoices"?"Uid":"Id");
                b.Append(table);using(var r=q.ExecuteReader())while(r.Read())for(int i=0;i<r.FieldCount;i++){string value=r.IsDBNull(i)?"<NULL>":Convert.ToString(r.GetValue(i),CultureInfo.InvariantCulture);b.Append(value.Length).Append(':').Append(value);}
            }
            return Hash(b.ToString());
        }
        internal static FinancialImportPlan Prepare(IEnumerable<ImportRequest> requests,string currency)
        {
            if(currency!="تومان"&&currency!="ریال")throw new ArgumentException("واحد پول را انتخاب کنید.");
            var plan=new FinancialImportPlan();string before;using(var c=Database.Open())before=Revision(c,null);
            var products=Catalog.Products();var existing=new Dictionary<string,string>(StringComparer.Ordinal);var accounts=new Dictionary<string,Customer>(StringComparer.Ordinal);var keys=new Dictionary<string,Tuple<string,string>>();
            using(var c=Database.Open())
            {
                using(var q=c.CreateCommand()){q.CommandText="SELECT InvoiceNumber,Uid FROM Invoices";using(var r=q.ExecuteReader())while(r.Read())existing.Add(r.GetString(0),r.GetString(1));}
                using(var q=c.CreateCommand()){q.CommandText="SELECT Code,Id,Name,Phone,Details,Address,Email,NationalId FROM Customers";using(var r=q.ExecuteReader())while(r.Read())accounts.Add(r.GetString(0),new Customer{Code=r.GetString(0),Id=r.GetInt32(1),Name=r.GetString(2),Phone=r.IsDBNull(3)?"":r.GetString(3),Details=r.IsDBNull(4)?"":r.GetString(4),Address=r.IsDBNull(5)?"":r.GetString(5),Email=r.IsDBNull(6)?"":r.GetString(6),NationalId=r.IsDBNull(7)?"":r.GetString(7)});}
                using(var q=c.CreateCommand()){q.CommandText="SELECT ExternalKey,PayloadHash,InvoiceUid FROM FinancialImportKeys";using(var r=q.ExecuteReader())while(r.Read())keys.Add(r.GetString(0),Tuple.Create(r.GetString(1),r.GetString(2)));}
            }
            var rows=new List<Tuple<string,int,Dictionary<string,string>>>();
            foreach(var request in requests)
            {
                var schema=Schemas.Single(s=>s.Key==request.Entity);
                if(request.Mapping.Values.Distinct().Count()!=request.Mapping.Count)throw new FormatException("هر ستون مقصد فقط یک‌بار نگاشت شود.");
                foreach(var f in schema.Fields.Where(f=>f.Required))if(!request.Mapping.Values.Contains(f.Key))throw new FormatException("ستون الزامی نگاشت نشده: "+f.Title);
                DataTable data=request.Data;int row=1;
                int[] sourceRowNumbers=data.ExtendedProperties["SourceRowNumbers"] as int[];
                for(int sourceIndex=0;sourceIndex<data.Rows.Count;sourceIndex++)
                {
                    DataRow r=data.Rows[sourceIndex];
                    if(r.RowState==DataRowState.Deleted)continue;
                    var values=new Dictionary<string,string>();foreach(var field in schema.Fields)values[field.Key]="";
                    foreach(var map in request.Mapping)values[map.Value]=CatalogWorkbook.MappedText(data,sourceIndex,map.Key,map.Value).Trim();
                    int sourceRowNumber=sourceRowNumbers!=null&&sourceIndex<sourceRowNumbers.Length?sourceRowNumbers[sourceIndex]:++row;
                    rows.Add(Tuple.Create(request.Entity,sourceRowNumber,values));
                }
            }
            var staged=new Dictionary<string,Invoice>(StringComparer.Ordinal);
            var seenInvoiceNumbers=new HashSet<string>(StringComparer.Ordinal);
            foreach(var r in rows.Where(r=>r.Item1!="Payments"))
            {
                string number=r.Item3["InvoiceNumber"];int row=r.Item2;string entity=r.Item1;var values=r.Item3;
                try
                {
                    if(string.IsNullOrWhiteSpace(number))throw new FormatException("شماره فاکتور خالی است.");
                    if(!seenInvoiceNumbers.Add(number))throw new FormatException("شماره فاکتور در چند ردیف/شیت تکرار شده است؛ ردیف‌ها خودکار در یک فاکتور گروه‌بندی نمی‌شوند. برای ورود مستقل، شماره‌ها را یکتا کنید یا مقصد دفتر جداگانه را انتخاب کنید.");
                    if(!accounts.TryGetValue(values["CustomerCode"],out var account))throw new FormatException("کد حساب در اطلاعات پایه وجود ندارد.");
                    decimal taxPercent=Number(values["TaxPercent"]);
                    var invoice=new Invoice {InvoiceNumber=number,IssueDate=ParseDate(values["IssueDate"]),CustomerId=account.Id,CustomerCode=account.Code,CustomerName=account.Name,CustomerPhone=account.Phone,Notes=values["Notes"],DiscountAmount=Number(values["Discount"])};
                    invoice.Options=new InvoiceOptions{Kind=entity=="PurchaseInvoices"?"purchase":"sale",Currency=currency,PartyDetails=ContactDetailsFormatter.ForParty(account),TaxPercent=taxPercent,TaxEnabled=taxPercent>0};
                    invoice.Options.IssuerName=Database.GetSetting("IssuerName","مازندشت");
                    invoice.Options.IssuerDetails=string.Join("\n",new[]{Database.GetSetting("IssuerAddress",""),Database.GetSetting("IssuerPhone",""),Database.GetSetting("IssuerDetails","")}.Where(x=>!string.IsNullOrWhiteSpace(x)));
                    var candidates=products.Where(p=>p.Name==values["ProductName"]).ToArray();
                    if(candidates.Length!=1)throw new FormatException("نام نمایشی محصول باید دقیقاً با یک محصول فعال منطبق باشد: "+values["ProductName"]);
                    var product=candidates[0];decimal count=Number(values["BasketCount"],true);
                    if(count!=decimal.Truncate(count)||count>int.MaxValue)throw new FormatException("تعداد سبد باید عدد صحیح باشد.");
                    string grade = (values["GradeSnapshot"] ?? "").Trim();
                    if (grade.Length > 120 || grade.Any(char.IsControl))
                        throw new FormatException("گرید / درجه حداکثر ۱۲۰ نویسه و بدون نویسهٔ کنترلی باشد.");
                    var line=new InvoiceLine
                    {
                        ProductName=product.Name,CargoNameSnapshot=product.CargoName,GradeSnapshot=grade,
                        CargoId=product.CargoId,BasketId=product.BasketId,BasketName=product.BasketName,
                        TarePerBasket=product.TareKg,GrossWeight=Number(values["GrossWeight"],true),
                        BasketCount=(int)count,Price=Number(values["Price"],true),LossPercent=Number(values["LossPercent"])
                    };
                    if(values["LossWeight"].Length>0){if(values["LossPercent"].Length>0)throw new FormatException("فقط یکی از وزن افت یا درصد افت را نگاشت کنید.");line.LossWeight=Number(values["LossWeight"]);}
                    if(!string.IsNullOrWhiteSpace(line.CalculationError))throw new FormatException(line.CalculationError);
                    invoice.Lines.Add(line);invoice.ApplyRounding();decimal total=invoice.Total;
                    string key="invoice:"+number;
                    IEnumerable<string> importIdentity=Schemas.Single(s=>s.Key==entity).Fields
                        .Where(field=>field.Key!="GradeSnapshot" || !string.IsNullOrWhiteSpace(values[field.Key]))
                        .Select(field=>values[field.Key]);
                    string hash=Hash(Pack(new[]{entity,currency}.Concat(importIdentity)));
                    if(keys.TryGetValue(key,out var old))
                    {
                        if(old.Item1!=hash || !existing.TryGetValue(number,out var uid)||uid!=old.Item2)throw new FormatException("این شناسه قبلاً با محتوای دیگری وارد شده یا سند آن حذف شده است؛ بازنویسی مجاز نیست.");
                        plan.Row(entity,row,number,"تکراری؛ بدون تغییر","قبلاً همین ردیف مستقل با همین محتوا وارد شده است.");continue;
                    }
                    if(existing.ContainsKey(number))throw new FormatException("شماره فاکتور از قبل وجود دارد؛ اسناد قبلی بازنویسی نمی‌شوند.");
                    staged.Add(number,invoice);plan.Invoices.Add(invoice);plan.Keys.Add(Tuple.Create(key,hash,invoice.Uid,"invoice"));
                    plan.Row(entity,row,number,"پیش‌نویس مستقل", "یک ردیف مستقل | جمع: "+total.ToString(CultureInfo.InvariantCulture)+" | تخفیف: "+invoice.Financial.Discount.ToString(CultureInfo.InvariantCulture)+" | ارزش افزوده: "+invoice.Financial.Tax.ToString(CultureInfo.InvariantCulture)+" "+currency);plan.Details(invoice);
                }
                catch(Exception ex){plan.Row(entity,row,number,"خطا",ex.Message);}
            }
            var seen=new HashSet<string>(StringComparer.Ordinal);
            foreach(var r in rows.Where(r=>r.Item1=="Payments"))
            {
                var v=r.Item3;string number=v["InvoiceNumber"];
                try
                {
                    if(v["ExternalKey"].Length==0)throw new FormatException("شناسه یکتای پرداخت مبدأ الزامی است؛ برای دو پرداخت مستقل یک شناسه تکراری ننویسید.");
                    string key="payment:"+v["ExternalKey"];
                    if(!seen.Add(key))throw new FormatException("شناسه پرداخت در صف ورودی تکراری است.");
                    if(!existing.TryGetValue(number,out string uid)){if(staged.TryGetValue(number,out var invoice))uid=invoice.Uid;else throw new FormatException("شماره فاکتور مقصد موجود نیست یا در این صف معتبر نیست.");}
                    var target=staged.ContainsKey(number)?staged[number]:Database.LoadInvoiceByUid(uid);
                    if(target.Options.Currency!=currency)throw new FormatException("واحد پول پرداخت با واحد پول فاکتور یکسان نیست.");
                    string state=v["ConfirmationState"];
                    if(state=="تأییدشده"||state=="تاییدشده")state="confirmed";if(state=="در انتظار")state="pending";
                    if(state!="confirmed"&&state!="pending")throw new FormatException("وضعیت فقط confirmed (تأییدشده) یا pending (در انتظار) مجاز است.");
                    var payment=new Payment{Method=v["Method"],Amount=Number(v["Amount"],true),PaymentDate=v["PaymentDate"].Length==0?(DateTime?)null:ParseDate(v["PaymentDate"]),DueDate=v["DueDate"].Length==0?(DateTime?)null:ParseDate(v["DueDate"]),ChequeNumber=v["ChequeNumber"],Bank=v["Bank"],TrackingCode=v["TrackingCode"],Notes=v["Notes"],ConfirmationState=state};payment.Validate();
                    string hash=Hash(Pack(new[]{currency}.Concat(Schemas.Last().Fields.Select(f=>v[f.Key]))));
                    if(keys.TryGetValue(key,out var old)){if(old.Item1!=hash || old.Item2!=uid)throw new FormatException("این شناسه پرداخت قبلاً با محتوای دیگری وارد شده است.");plan.Row("Payments",r.Item2,number,"تکراری؛ بدون تغییر",v["ExternalKey"]);continue;}
                    plan.Payments.Add(Tuple.Create(uid,payment));plan.Keys.Add(Tuple.Create(key,hash,uid,"payment"));
                    plan.Row("Payments",r.Item2,number,"افزودن پرداخت",payment.Amount.ToString(CultureInfo.InvariantCulture)+" "+currency+" | "+payment.StateLabel);
                }
                catch(Exception ex){plan.Row("Payments",r.Item2,number,"خطا",ex.Message);}
            }
            using(var c=Database.Open())if(before!=Revision(c,null))throw new InvalidOperationException("اطلاعات هنگام بررسی تغییر کرد؛ پیش‌نمایش را دوباره بسازید.");
            plan.Revision=before;return plan;
        }
        internal static string Commit(FinancialImportPlan plan)
        {
            if(plan==null||plan.HasErrors||plan.Keys.Count==0)throw new InvalidOperationException("پیش‌نمایش معتبر و دارای ردیف جدید لازم است.");
            UserSecurityService.Demand(AppPermission.ImportData);
            if (plan.Payments.Count > 0) UserSecurityService.Demand(AppPermission.ManagePayments);
            string backup=DatabaseBackupService.CreateBackup();
            using(var c=Database.Open())using(var tx=c.BeginTransaction(IsolationLevel.Serializable))
            {
                if(plan.Revision!=Revision(c,tx))throw new InvalidOperationException("داده‌ها پس از پیش‌نمایش تغییر کرده‌اند؛ دوباره بررسی کنید. هیچ ردیفی ثبت نشد.");
                foreach(var invoice in plan.Invoices)Database.SaveInvoice(invoice,c,tx);
                foreach(var entry in plan.Payments)
                {
                    var p=entry.Item2;
                    Exec(c,tx,@"INSERT INTO Payments(InvoiceUid,Method,Amount,AmountExact,PaymentDate,DueDate,ChequeNumber,Bank,TrackingCode,Notes,ConfirmationState,EvidenceKey) VALUES(@uid,@method,@amount,@exact,@paid,@due,@cheque,@bank,@tracking,@notes,@state,@evidenceKey)",("@uid",entry.Item1),("@method",p.Method),("@amount",p.Amount),("@exact",p.Amount.ToString(CultureInfo.InvariantCulture)),("@paid",p.PaymentDate?.ToString("s",CultureInfo.InvariantCulture)),("@due",p.DueDate?.ToString("yyyy-MM-dd",CultureInfo.InvariantCulture)),("@cheque",p.ChequeNumber),("@bank",p.Bank),("@tracking",p.TrackingCode),("@notes",p.Notes),("@state",p.ConfirmationState),("@evidenceKey",p.EvidenceKey));
                }
                foreach(var uid in plan.Payments.Select(p=>p.Item1).Distinct())
                {
                    Exec(c,tx,"UPDATE Invoices SET UpdatedAt=@now WHERE Uid=@uid; INSERT INTO InvoiceHistory(InvoiceUid,Event,Details,CreatedAt) VALUES(@uid,'SETTLEMENT_UPDATE',@details,@now)",("@uid",uid),("@now",DateTime.UtcNow.ToString("o")),("@details","Financial import: "+string.Join(", ",plan.Keys.Where(k=>k.Item3==uid&&k.Item4=="payment").Select(k=>k.Item1+" SHA256="+k.Item2))));
                }
                foreach(var key in plan.Keys)Exec(c,tx,"INSERT INTO FinancialImportKeys VALUES(@key,@hash,@uid,@kind,@now)",("@key",key.Item1),("@hash",key.Item2),("@uid",key.Item3),("@kind",key.Item4),("@now",DateTime.UtcNow.ToString("o")));
                tx.Commit();
            }
            return backup;
        }
        private static void Exec(SQLiteConnection c,SQLiteTransaction tx,string sql,params (string,object)[] values)
        {using(var q=c.CreateCommand()){q.Transaction=tx;q.CommandText=sql;foreach(var v in values)q.Parameters.AddWithValue(v.Item1,v.Item2??DBNull.Value);q.ExecuteNonQuery();}}
    }
}
