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
        public static string[] Worksheets(string path){ValidateFile(path);using(var book=new XLWorkbook(path))return book.Worksheets.Select(s=>s.Name).ToArray();}
        public static DataTable Read(string path,string sheet=null,char delimiter=',',string encoding="utf-8",bool header=true)
        {
            var culture=System.Threading.Thread.CurrentThread.CurrentCulture;try{System.Threading.Thread.CurrentThread.CurrentCulture=CultureInfo.InvariantCulture;return ReadInvariant(path,sheet,delimiter,encoding,header);}finally{System.Threading.Thread.CurrentThread.CurrentCulture=culture;}
        }
        private static DataTable ReadInvariant(string path,string sheet,char delimiter,string encoding,bool header)
        {
            ValidateFile(path);List<string[]> rows;
            if(Path.GetExtension(path).Equals(".xlsx",StringComparison.OrdinalIgnoreCase))
            {
                rows=new List<string[]>();using(var book=new XLWorkbook(path)){var ws=sheet==null?book.Worksheets.First():book.Worksheet(sheet);int last=ws.LastRowUsed()?.RowNumber()??0,count=ws.LastColumnUsed()?.ColumnNumber()??0;if(last>20001 || count>100)throw new FormatException("حداکثر ۲۰۰۰۰ ردیف و ۱۰۰ ستون مجاز است.");for(int r=1;r<=last;r++){var values=new string[count];for(int col=1;col<=count;col++){var cell=ws.Cell(r,col);if(cell.HasFormula)throw new FormatException("فرمول ورودی را ابتدا در Excel به مقدار ثابت تبدیل کنید.");string field=header && r>1?CatalogImportNames.Field(CatalogImportNames.Entity(ws.Name),ws.Cell(1,col).GetString()):null;
                            bool numeric=field=="TareExact" || field=="LossExact" || field=="PriceExact" || field=="SortOrder";
                            // Also cover a manually selected sheet with standard numeric headers.
                            if(field==null && header && r>1)numeric=new[]{"Baskets","Cargo","CargoBaskets"}.Any(entity=>new[]{"TareExact","LossExact","PriceExact","SortOrder"}.Contains(CatalogImportNames.Field(entity,ws.Cell(1,col).GetString())));
                            values[col-1]=numeric && cell.DataType==XLDataType.Number?cell.GetString():cell.GetFormattedString();}rows.Add(values);}}
            }
            else
            {Encoding enc=encoding=="windows-1256"?Encoding.GetEncoding(1256):new UTF8Encoding(false,true);string text;using(var reader=new StreamReader(path,enc,true))text=reader.ReadToEnd();rows=Path.GetExtension(path).Equals(".csv",StringComparison.OrdinalIgnoreCase)?TabularText.Csv(text,delimiter):TabularText.Html(text);}
            var table=new DataTable();if(rows.Count==0)return table;int columns=rows.Max(r=>r.Length);if(columns==0 || columns>100)throw new FormatException("تعداد ستون نامعتبر است.");
            for(int col=0;col<columns;col++){string name=header && col<rows[0].Length?rows[0][col].Trim():"ستون "+(col+1);if(name.Length==0)name="ستون "+(col+1);string unique=name;int n=2;while(table.Columns.Contains(unique))unique=name+" ("+(n++)+")";table.Columns.Add(unique);}
            foreach(var row in rows.Skip(header?1:0)){if(row.Length>columns)throw new FormatException("تعداد ستون‌ها ناسازگار است.");var values=new object[columns];for(int c=0;c<columns;c++)values[c]=c<row.Length?row[c]:"";if(values.Any(v=>!string.IsNullOrWhiteSpace(Text(v))))table.Rows.Add(values);}return table;
        }
        public static ImportRequest Automatic(string entity,DataTable table,string policy="merge")
        {var r=new ImportRequest {Entity=entity,Data=table,Policy=policy};foreach(DataColumn col in table.Columns){var fields=Schema(entity).Fields;var f=fields.FirstOrDefault(x=>CatalogImportNames.Matches(col.ColumnName,x.Key,x.Title)) ?? fields.FirstOrDefault(x=>x.Key==CatalogImportNames.Field(entity,col.ColumnName));if(f!=null)r.Mapping[col.ColumnName]=f.Key;}return r;}
        public static List<ImportRequest> ReadPackage(string path,string policy)
        {
            var result=new List<ImportRequest>();var entities=new HashSet<string>();
            foreach(string name in Worksheets(path))
            {
                if(CatalogImportNames.Matches(name,"راهنما","Guide"))continue;
                string entity=CatalogImportNames.Entity(name);
                if(entity==null)throw new FormatException("شیت ناشناخته «"+name+"»؛ برای فایل قدیمی از انتخاب فایل ورودی و نگاشت ستون‌ها استفاده کنید، یا نام شیت را مطابق قالب تغییر دهید. هیچ داده‌ای ثبت نشد.");
                if(!entities.Add(entity))throw new FormatException("برای یک گروه بیش از یک شیت وجود دارد: "+Schema(entity).Title);
                var table=Read(path,name);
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
                    "Accounts: کد حساب را به صورت متن نگه دارید؛ نوع حساب: خریدار، فروشنده یا هر دو.",
                    "Cargo: ابتدا انواع مرکبات را تعریف کنید. افت و فی خالی برای رکورد جدید صفر در نظر گرفته می‌شوند.",
                    "Baskets: نام سبد، وزن خالی دقیق کیلوگرم، رنگ #RRGGBB و وضعیت فعال/غیرفعال.",
                    "CargoBaskets: نام مرکبات و سبد دقیقاً مطابق شیت‌های مرجع؛ وزن خالی باید همان وزن سبد باشد. فقط نام محصول را دلخواه بنویسید.",
                    "همه شیت‌ها یکجا اعتبارسنجی و پس از پیش‌نمایش، با پشتیبان و در یک تراکنش ثبت می‌شوند.",
                    "کدهای دارای صفر ابتدایی و شماره تلفن را متن وارد کنید. فرمول‌ها را قبل از ورود به مقدار ثابت تبدیل کنید.",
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
