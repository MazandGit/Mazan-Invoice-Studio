using System;
using System.Collections.Generic;
using System.Data;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Text;
using ClosedXML.Excel;
using MazandashtInvoiceStudio.Core;
namespace MazandashtInvoiceStudio.Services
{
    public static class CatalogWorkbook
    {
        private static CatalogSchema[] Schemas => CatalogDefinitions.Schemas;
        private static CatalogSchema Schema(string key) => CatalogDefinitions.Schema(key);
        private static string Text(object value) => value == null || value == DBNull.Value ? "" : Convert.ToString(value, CultureInfo.InvariantCulture).Trim();
        private static void ValidateFile(string path){if(new FileInfo(path).Length>20*1024*1024)throw new FormatException("حداکثر حجم فایل ۲۰ مگابایت است.");if(Path.GetExtension(path).Equals(".xlsx",StringComparison.OrdinalIgnoreCase))using(var zip=System.IO.Compression.ZipFile.OpenRead(path)){if(zip.Entries.Count>10000 || zip.Entries.Sum(e=>e.Length)>100L*1024*1024)throw new FormatException("محتوای بازشده Excel بیش از حد بزرگ است.");}}
        public static string[] Worksheets(string path)
        {
            ValidateFile(path);
            if(Path.GetExtension(path).Equals(".xlsx",StringComparison.OrdinalIgnoreCase))
                using(var book=new XLWorkbook(path))return book.Worksheets.Select(s=>s.Name).ToArray();
            if(Path.GetExtension(path).Equals(".html",StringComparison.OrdinalIgnoreCase) || Path.GetExtension(path).Equals(".htm",StringComparison.OrdinalIgnoreCase))
                return Enumerable.Range(1,HtmlTables(File.ReadAllText(path)).Length).Select(n=>"جدول "+n).ToArray();
            return new string[0];
        }
        private static string[] HtmlTables(string text)
        {
            var matches=System.Text.RegularExpressions.Regex.Matches(text,@"<table\b[^>]*>.*?</table\s*>",System.Text.RegularExpressions.RegexOptions.IgnoreCase|System.Text.RegularExpressions.RegexOptions.Singleline);
            if(System.Text.RegularExpressions.Regex.Matches(text,@"<table\b",System.Text.RegularExpressions.RegexOptions.IgnoreCase).Count>matches.Count)throw new FormatException("جدول‌های HTML تو در تو باید ابتدا به جدول‌های مستقل یا CSV تبدیل شوند.");
            return matches.Count==0?new[]{text}:matches.Cast<System.Text.RegularExpressions.Match>().Select(m=>m.Value).ToArray();
        }
        public static DataTable Read(string path,string sheet=null,char delimiter=',',string encoding="utf-8",bool header=true,int skipRows=0,bool evaluateFormulas=false)
        {
            var culture=System.Threading.Thread.CurrentThread.CurrentCulture;
            try{System.Threading.Thread.CurrentThread.CurrentCulture=CultureInfo.InvariantCulture;return ReadInvariant(path,sheet,delimiter,encoding,header,skipRows,evaluateFormulas);}
            finally{System.Threading.Thread.CurrentThread.CurrentCulture=culture;}
        }
        private static DataTable ReadInvariant(string path,string sheet,char delimiter,string encoding,bool header,int skipRows,bool evaluateFormulas)
        {
            ValidateFile(path);
            if(skipRows<0 || skipRows>20000)throw new FormatException("تعداد ردیف‌های ابتدایی باید بین صفر و ۲۰۰۰۰ باشد.");
            var rows=new List<string[]>();var numericRows=new List<string[]>();
            if(Path.GetExtension(path).Equals(".xlsx",StringComparison.OrdinalIgnoreCase))
            {
                using(var book=new XLWorkbook(path))
                {
                    var ws=sheet==null?book.Worksheets.First():book.Worksheet(sheet);
                    int last=ws.LastRowUsed()?.RowNumber()??0,count=ws.LastColumnUsed()?.ColumnNumber()??0;
                    if(last>20001 || count>100)throw new FormatException("حداکثر ۲۰۰۰۰ ردیف و ۱۰۰ ستون مجاز است.");
                    for(int r=skipRows+1;r<=last;r++)
                    {
                        var values=new string[count];var numbers=new string[count];
                        for(int col=1;col<=count;col++)
                        {
                            var cell=ws.Cell(r,col);
                            if(cell.HasFormula)
                            {
                                if(!evaluateFormulas)throw new FormatException("فرمول ورودی را ابتدا در Excel به مقدار ثابت تبدیل کنید.");
                                try { _ = cell.Value; }
                                catch(Exception ex)
                                {
                                    throw new FormatException("فرمول سلول "+cell.Address+" نتیجهٔ قابل‌استفاده ندارد؛ فایل را در Excel باز و ذخیره کنید یا نتیجهٔ همین فرمول را به‌صورت مقدار بچسبانید.",ex);
                                }
                                if(cell.DataType==XLDataType.Error)
                                    throw new FormatException("فرمول سلول "+cell.Address+" نتیجهٔ خطادار «"+cell.GetFormattedString()+"» دارد؛ فایل را در Excel باز و بررسی کنید یا نتیجهٔ معتبر را به‌صورت مقدار ثابت بچسبانید.");
                            }
                            string title=ws.Cell(skipRows+1,col).GetString();
                            string normalizedTitle=WeighbridgeColumnCatalog.NormalizeHeader(title);
                            WeighbridgeColumnDefinition weighField=header?WeighbridgeColumnCatalog.Match(title):null;
                            bool weighTime=weighField?.Key=="WEIGH.EVENT_TIME";
                            bool weighDate=weighField?.Key=="WEIGH.EVENT_DATE";
                            bool bankTime=header && new[]{"ساعت","ساعتتراکنش","time","transactiontime","eventtime"}.Contains(normalizedTitle);
                            bool bankDate=header && new[]{"تاریخ","تاریختراکنش","date","transactiondate","eventdate"}.Contains(normalizedTitle);
                            bool bankNumeric=header && new[]{"واریز","deposit","deposits","credit","credits","برداشت","withdrawal","withdrawals","debit","debits","مانده","ماندهحساب","balance","accountbalance","مبلغ","مبلغتراکنش","amount","transactionamount"}.Contains(normalizedTitle);
                            bool weighNumeric=weighField!=null && new[]{"Decimal","Currency","Integer"}.Contains(weighField.DataType);
                            bool numeric=header && r>skipRows+1 && (weighNumeric || bankNumeric || new[]{"Baskets","Cargo","CargoBaskets"}.Any(entity=>new[]{"TareExact","LossExact","PriceExact","SortOrder"}.Contains(CatalogImportNames.Field(entity,title))));
                            if(cell.DataType==XLDataType.Number && (weighDate || bankDate))
                            {
                                try{numbers[col-1]=DateTime.FromOADate(cell.GetDouble()).ToString("yyyy-MM-dd",CultureInfo.InvariantCulture);}
                                catch(ArgumentException){numbers[col-1]=cell.GetFormattedString();}
                            }
                            else if(cell.DataType==XLDataType.Number && (weighTime || bankTime))
                            {
                                try{numbers[col-1]=DateTime.FromOADate(cell.GetDouble()).ToString("HH:mm:ss",CultureInfo.InvariantCulture);}
                                catch(ArgumentException){numbers[col-1]=cell.GetFormattedString();}
                            }
                            else if(cell.DataType==XLDataType.Number)numbers[col-1]=cell.GetString();
                            else if(cell.DataType==XLDataType.DateTime)
                            {
                                DateTime dateValue=cell.GetDateTime();
                                numbers[col-1]=(weighTime||bankTime)?dateValue.ToString("HH:mm:ss",CultureInfo.InvariantCulture):dateValue.ToString("yyyy-MM-dd",CultureInfo.InvariantCulture);
                            }
                            else numbers[col-1]=null;
                            values[col-1]=(numeric||weighDate||weighTime||bankDate||bankTime) && numbers[col-1]!=null?numbers[col-1]:cell.GetFormattedString();
                        }
                        rows.Add(values);numericRows.Add(numbers);
                    }
                }
            }
            else
            {
                Encoding enc=encoding=="windows-1256"?Encoding.GetEncoding(1256):new UTF8Encoding(false,true);
                string text;using(var reader=new StreamReader(path,enc,true))text=reader.ReadToEnd();
                string extension=Path.GetExtension(path);
                if(extension.Equals(".csv",StringComparison.OrdinalIgnoreCase) || extension.Equals(".tsv",StringComparison.OrdinalIgnoreCase) || extension.Equals(".txt",StringComparison.OrdinalIgnoreCase))
                    rows=TabularText.Csv(text,delimiter,preserveEmptyRows:true);
                else if(extension.Equals(".html",StringComparison.OrdinalIgnoreCase) || extension.Equals(".htm",StringComparison.OrdinalIgnoreCase))
                {
                    var tables=HtmlTables(text);int index=0;
                    if(sheet!=null && (!int.TryParse(sheet.Replace("جدول ",""),out index) || --index<0 || index>=tables.Length))throw new FormatException("جدول انتخابی در فایل وجود ندارد.");
                    rows=TabularText.Html(tables[index]);
                }
                else throw new FormatException("قالب فایل پشتیبانی نمی‌شود؛ از XLSX، CSV، TSV، TXT یا HTML استفاده کنید.");
                rows=rows.Skip(skipRows).ToList();
                numericRows=rows.Select(r=>new string[r.Length]).ToList();
            }
            var table=new DataTable();if(rows.Count==0)return table;
            int columns=rows.Max(r=>r.Length);
            if(columns==0 || columns>100 || rows.Count>(header?20001:20000))throw new FormatException("حداکثر ۲۰۰۰۰ ردیف و ۱۰۰ ستون مجاز است.");
            for(int col=0;col<columns;col++)
            {
                string name=header && col<rows[0].Length?rows[0][col].Trim():"ستون "+(col+1);
                if(name.Length==0)name="ستون "+(col+1);string unique=name;int n=2;
                while(table.Columns.Contains(unique))unique=name+" ("+(n++)+")";table.Columns.Add(unique);
            }
            var raw=table.Clone();var sourceRowNumbers=new List<int>();
            for(int r=header?1:0;r<rows.Count;r++)
            {
                var values=new object[columns];var exact=new object[columns];
                for(int c=0;c<columns;c++){values[c]=c<rows[r].Length?rows[r][c]:"";exact[c]=c<numericRows[r].Length?(object)numericRows[r][c]??DBNull.Value:DBNull.Value;}
                if(values.Any(v=>!string.IsNullOrWhiteSpace(Text(v)))){table.Rows.Add(values);raw.Rows.Add(exact);sourceRowNumbers.Add(skipRows+r+1);}
            }
            table.ExtendedProperties["RawNumbers"]=raw;
            table.ExtendedProperties["SourceRowNumbers"]=sourceRowNumbers.ToArray();
            return table;
        }
        // Formatting is retained for identifiers; mapped numeric columns use the unrounded cell value.
        public static DataTable MappedData(DataTable source,IDictionary<string,string> mapping)
        {
            var copy=source.Copy();object sourceRowNumbers=source.ExtendedProperties["SourceRowNumbers"];copy.ExtendedProperties.Clear();if(sourceRowNumbers!=null)copy.ExtendedProperties["SourceRowNumbers"]=sourceRowNumbers;var raw=source.ExtendedProperties["RawNumbers"] as DataTable;
            if(raw!=null)copy.ExtendedProperties["RawNumbers"]=raw;
            if(raw==null)return copy;
            var numeric=new HashSet<string>{"TareExact","LossExact","PriceExact","SortOrder","GrossWeight","BasketCount","Price","LossPercent","LossWeight","Discount","TaxPercent","Amount","IssueDate","PaymentDate","DueDate","WEIGH.EVENT_DATE","WEIGH.EVENT_TIME","WEIGH.ROW_NO","WEIGH.BASKET_COUNT","WEIGH.GROSS_WEIGHT_KG","WEIGH.CUMULATIVE_WEIGHT_KG","WEIGH.MANUAL_TARE_KG","WEIGH.TARE_TOTAL_KG","WEIGH.NET_AFTER_TARE_KG","WEIGH.LOSS_PERCENT","WEIGH.TRADE_WEIGHT_KG","WEIGH.AMOUNT_IRR","WEIGH.TRANSPORT_COST_IRR","WEIGH.OTHER_COST_IRR","BANK.DATE","BANK.TIME","BANK.DEPOSIT","BANK.WITHDRAWAL","BANK.BALANCE","BANK.AMOUNT"};
            foreach(var pair in mapping.Where(p=>numeric.Contains(p.Value)))
                for(int r=0;r<copy.Rows.Count;r++)if(!raw.Rows[r].IsNull(pair.Key))copy.Rows[r][pair.Key]=raw.Rows[r][pair.Key];
            return copy;
        }
        public static ImportRequest Automatic(string entity,DataTable table,string policy="merge")
        {var r=new ImportRequest {Entity=entity,Data=table,Policy=policy};foreach(DataColumn col in table.Columns){var fields=Schema(entity).Fields;var f=fields.FirstOrDefault(x=>CatalogImportNames.Matches(col.ColumnName,x.Key,x.Title)) ?? fields.FirstOrDefault(x=>x.Key==CatalogImportNames.Field(entity,col.ColumnName));if(f!=null)r.Mapping[col.ColumnName]=f.Key;}return r;}
        public static List<ImportRequest> ReadPackage(string path,string policy,bool evaluateFormulas=false)
        {
            var result=new List<ImportRequest>();var entities=new HashSet<string>();
            foreach(string name in Worksheets(path))
            {
                if(CatalogImportNames.Matches(name,"راهنما","Guide"))continue;
                string entity=CatalogImportNames.Entity(name);
                if(entity==null)throw new FormatException("شیت ناشناخته «"+name+"»؛ برای فایل قدیمی از انتخاب فایل ورودی و نگاشت ستون‌ها استفاده کنید، یا نام شیت را مطابق قالب تغییر دهید. هیچ داده‌ای ثبت نشد.");
                if(!entities.Add(entity))throw new FormatException("برای یک گروه بیش از یک شیت وجود دارد: "+Schema(entity).Title);
                var table=Read(path,name,evaluateFormulas:evaluateFormulas);
                if(table.Rows.Count==0)continue;
                var request=Automatic(entity,table,policy);
                var unknown=table.Columns.Cast<DataColumn>().Where(col=>!request.Mapping.ContainsKey(col.ColumnName)).Select(col=>col.ColumnName).ToArray();
                if(unknown.Length>0)throw new FormatException("ستون ناشناخته در شیت «"+name+"»: "+string.Join("، ",unknown)+"؛ از ورود تک‌شیت و نگاشت دستی استفاده کنید.");
                result.Add(request);
            }
            if(result.Count==0)throw new FormatException("بسته هیچ ردیف داده‌ای ندارد؛ قالب را تکمیل و دوباره انتخاب کنید.");
            return result;
        }

        public static void ExportTemplate(string path)
        {
            using(var book=new XLWorkbook())
            {
                var guide=book.Worksheets.Add("راهنما");guide.RightToLeft=true;
                string[] instructions={"قالب ورود یکجای اطلاعات پایه مازندشت",
                    "این فایل خالی است؛ نام‌ها، کدها و وزن‌ها را از اطلاعات تأییدشده خودتان وارد کنید.",
                    "Accounts: کد حساب را به صورت متن نگه دارید؛ نوع حساب، نام، شماره تلفن و ایمیل را مطابق حساب اشخاص وارد کنید.",
                    "Cargo: ابتدا انواع مرکبات را تعریف کنید. افت و فی خالی برای رکورد جدید صفر در نظر گرفته می‌شوند.",
                    "Baskets: نام سبد، وزن خالی دقیق کیلوگرم، رنگ #RRGGBB و وضعیت فعال/غیرفعال.",
                    "CargoBaskets: نام مرکبات و سبد دقیقاً مطابق شیت‌های مرجع؛ وزن خالی باید همان وزن سبد باشد. فقط نام محصول را دلخواه بنویسید.",
                    "همه شیت‌ها یکجا اعتبارسنجی و پس از پیش‌نمایش، با پشتیبان و در یک تراکنش ثبت می‌شوند.",
                    "کدهای دارای صفر ابتدایی و شماره تلفن را متن وارد کنید. نتیجهٔ فرمول فقط با فعال‌بودن گزینهٔ محاسبهٔ Excel و برای فرمول‌های پشتیبانی‌شده خوانده می‌شود؛ در غیر این صورت نتیجه را به مقدار ثابت تبدیل کنید.",
                    "شیت خالی نادیده گرفته می‌شود؛ شیت یا ستون ناشناخته، ثبت گروهی را متوقف می‌کند.",
                    "این قالب برای اطلاعات پایه است؛ اسناد مالی، فاکتورها و مانده‌ها به نگاشت و تطبیق جداگانه نیاز دارند."};
                for(int r=0;r<instructions.Length;r++)guide.Cell(r+1,1).Value=instructions[r];
                guide.Column(1).Width=100;guide.Column(1).Style.Alignment.WrapText=true;guide.Row(1).Style.Font.Bold=true;
                foreach(var schema in Schemas)
                {
                    var ws=book.Worksheets.Add(schema.Key);ws.RightToLeft=true;
                    for(int col=0;col<schema.Fields.Length;col++)
                    {
                        ws.Cell(1,col+1).Value=schema.Fields[col].Title;
                        ws.Cell(1,col+1).GetComment().AddText(schema.Fields[col].Required?"مقدار الزامی":"اختیاری؛ راهنما را بخوانید");
                        ws.Column(col+1).Width=26;
                        ws.Column(col+1).Style.NumberFormat.Format="@";
                    }
                    ws.Row(1).Style.Font.Bold=true;ws.Row(1).Style.Font.FontColor=XLColor.White;
                    ws.Row(1).Style.Fill.BackgroundColor=XLColor.FromHtml("#176B5B");
                    ws.Row(1).Height=30;ws.SheetView.FreezeRows(1);
                }
                book.SaveAs(path);
            }
        }
    }
}
