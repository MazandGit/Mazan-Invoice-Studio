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
    internal sealed class WorkbookRawValues
    {
        private readonly string[] columnNames;
        private readonly Dictionary<string, int> columnIndexes;
        private readonly Dictionary<string, List<string>> valuesByColumn = new Dictionary<string, List<string>>(StringComparer.Ordinal);
        private int rowCount;

        internal WorkbookRawValues(string[] columns)
        {
            columnNames = columns ?? Array.Empty<string>();
            columnIndexes = new Dictionary<string, int>(StringComparer.Ordinal);
            for (int index = 0; index < columnNames.Length; index++)
                columnIndexes[columnNames[index]] = index;
        }

        internal bool HasValues => valuesByColumn.Count > 0;

        internal void AddRow(string[] values)
        {
            if (values == null) throw new ArgumentNullException(nameof(values));
            for (int index = 0; index < values.Length && index < columnNames.Length; index++)
            {
                string column = columnNames[index];
                if (values[index] == null || valuesByColumn.ContainsKey(column)) continue;
                var columnValues = new List<string>(rowCount + 1);
                for (int previous = 0; previous < rowCount; previous++) columnValues.Add(null);
                valuesByColumn.Add(column, columnValues);
            }

            foreach (var column in valuesByColumn)
            {
                int index = columnIndexes[column.Key];
                column.Value.Add(index < values.Length ? values[index] : null);
            }
            rowCount++;
        }

        internal bool TryGetValue(int rowIndex, string columnName, out string value)
        {
            value = null;
            if (rowIndex < 0 || rowIndex >= rowCount || string.IsNullOrEmpty(columnName)) return false;
            return valuesByColumn.TryGetValue(columnName, out List<string> columnValues) &&
                rowIndex < columnValues.Count && (value = columnValues[rowIndex]) != null;
        }
    }

    public static class CatalogWorkbook
    {
        private const long MaximumWorkbookCells = 1000000L;
        private static CatalogSchema[] Schemas => CatalogDefinitions.Schemas;
        private static readonly HashSet<string> RawMappedTargets = new HashSet<string>(new[]
        {
            "TareExact", "LossExact", "PriceExact", "SortOrder", "GrossWeight", "BasketCount", "Price", "LossPercent",
            "LossWeight", "Discount", "TaxPercent", "Amount", "IssueDate", "PaymentDate", "DueDate", "WEIGH.EVENT_DATE",
            "WEIGH.EVENT_TIME", "WEIGH.ROW_NO", "WEIGH.BASKET_COUNT", "WEIGH.GROSS_WEIGHT_KG", "WEIGH.CUMULATIVE_WEIGHT_KG",
            "WEIGH.MANUAL_TARE_KG", "WEIGH.TARE_TOTAL_KG", "WEIGH.NET_AFTER_TARE_KG", "WEIGH.LOSS_PERCENT",
            "WEIGH.TRADE_WEIGHT_KG", "WEIGH.AMOUNT_IRR", "WEIGH.TRANSPORT_COST_IRR", "WEIGH.OTHER_COST_IRR",
            "BANK.DATE", "BANK.TIME", "BANK.DEPOSIT", "BANK.WITHDRAWAL", "BANK.BALANCE", "BANK.AMOUNT"
        }, StringComparer.Ordinal);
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
            if(Path.GetExtension(path).Equals(".xlsx",StringComparison.OrdinalIgnoreCase))
                return ReadExcel(path,sheet,header,skipRows,evaluateFormulas);

            Encoding enc=encoding=="windows-1256"?Encoding.GetEncoding(1256):new UTF8Encoding(false,true);
            string text;using(var reader=new StreamReader(path,enc,true))text=reader.ReadToEnd();
            var rows=new List<string[]>();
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

            var table=new DataTable();if(rows.Count==0)return table;
            int columns=rows.Max(r=>r.Length);
            if(columns==0 || columns>100 || rows.Count>(header?20001:20000))throw new FormatException("حداکثر ۲۰۰۰۰ ردیف و ۱۰۰ ستون مجاز است.");
            AddColumns(table,header?rows[0]:null,columns);
            var sourceRowNumbers=new List<int>();
            for(int r=header?1:0;r<rows.Count;r++)
            {
                var values=new object[columns];
                for(int c=0;c<columns;c++)values[c]=c<rows[r].Length?rows[r][c]:"";
                if(values.Any(v=>!string.IsNullOrWhiteSpace(Text(v))))
                {
                    table.Rows.Add(values);
                    sourceRowNumbers.Add(skipRows+r+1);
                }
            }
            table.ExtendedProperties["SourceRowNumbers"]=sourceRowNumbers.ToArray();
            return table;
        }

        private static DataTable ReadExcel(string path,string sheet,bool header,int skipRows,bool evaluateFormulas)
        {
            var table=new DataTable();
            using(var book=new XLWorkbook(path))
            {
                var worksheet=sheet==null?book.Worksheets.First():book.Worksheet(sheet);
                int lastRow=worksheet.LastRowUsed()?.RowNumber()??0;
                int columnCount=worksheet.LastColumnUsed()?.ColumnNumber()??0;
                if(lastRow>20001 || columnCount>100)throw new FormatException("حداکثر ۲۰۰۰۰ ردیف و ۱۰۰ ستون مجاز است.");

                int headerRow=skipRows+1;
                if(lastRow<headerRow)return table;
                int rowCount=lastRow-skipRows;
                if(rowCount>(header?20001:20000))throw new FormatException("حداکثر ۲۰۰۰۰ ردیف و ۱۰۰ ستون مجاز است.");
                if(columnCount==0)throw new FormatException("حداکثر ۲۰۰۰۰ ردیف و ۱۰۰ ستون مجاز است.");
                long dataRows=Math.Max(0,lastRow-skipRows-(header?1:0));
                if(dataRows*columnCount>MaximumWorkbookCells)
                    throw new FormatException("برای جلوگیری از مصرف بیش از حد حافظه، حداکثر یک میلیون خانهٔ داده در هر شیت مجاز است؛ فایل را به چند شیت تقسیم کنید.");

                string[] headerTitles=new string[columnCount];
                string[] headerValues=header?new string[columnCount]:Array.Empty<string>();
                if(header)
                {
                    for(int column=1;column<=columnCount;column++)
                    {
                        IXLCell cell=worksheet.Cell(headerRow,column);
                        EvaluateExcelFormula(cell,evaluateFormulas);
                        headerTitles[column-1]=cell.GetString();
                        headerValues[column-1]=cell.GetFormattedString();
                    }
                }
                ExcelColumnInfo[] columnInfo=BuildExcelColumnInfo(headerTitles,header);
                AddColumns(table,header?headerValues:null,columnCount);

                var rawNumbers=new WorkbookRawValues(table.Columns.Cast<DataColumn>().Select(column=>column.ColumnName).ToArray());
                var sourceRowNumbers=new List<int>();
                int firstDataRow=header?headerRow+1:headerRow;
                for(int rowNumber=firstDataRow;rowNumber<=lastRow;rowNumber++)
                {
                    var values=new object[columnCount];
                    var exactValues=new string[columnCount];
                    bool hasData=false;
                    for(int column=1;column<=columnCount;column++)
                    {
                        string exactValue;
                        string value=ReadExcelCell(worksheet,rowNumber,column,headerRow,header,evaluateFormulas,columnInfo[column-1],out exactValue);
                        values[column-1]=value;
                        exactValues[column-1]=exactValue;
                        if(!string.IsNullOrWhiteSpace(value))hasData=true;
                    }
                    if(!hasData)continue;
                    table.Rows.Add(values);
                    rawNumbers.AddRow(exactValues);
                    sourceRowNumbers.Add(rowNumber);
                }
                if(rawNumbers.HasValues)table.ExtendedProperties["RawNumbers"]=rawNumbers;
                table.ExtendedProperties["SourceRowNumbers"]=sourceRowNumbers.ToArray();
            }
            return table;
        }

        private static void AddColumns(DataTable table,string[] headerValues,int columns)
        {
            for(int column=0;column<columns;column++)
            {
                string name=headerValues!=null && column<headerValues.Length?(headerValues[column]??"").Trim():"ستون "+(column+1);
                if(name.Length==0)name="ستون "+(column+1);
                string unique=name;int suffix=2;
                while(table.Columns.Contains(unique))unique=name+" ("+(suffix++)+")";
                table.Columns.Add(unique);
            }
        }

        private sealed class ExcelColumnInfo
        {
            internal bool WeighTime;
            internal bool WeighDate;
            internal bool BankTime;
            internal bool BankDate;
            internal bool IsMappedNumeric;
        }

        private static readonly HashSet<string> BankTimeHeaders = new HashSet<string>(
            new[]{"ساعت","ساعتتراکنش","time","transactiontime","eventtime"},StringComparer.Ordinal);
        private static readonly HashSet<string> BankDateHeaders = new HashSet<string>(
            new[]{"تاریخ","تاریختراکنش","date","transactiondate","eventdate"},StringComparer.Ordinal);
        private static readonly HashSet<string> BankNumericHeaders = new HashSet<string>(
            new[]{"واریز","deposit","deposits","credit","credits","برداشت","withdrawal","withdrawals","debit","debits","مانده","ماندهحساب","balance","accountbalance","مبلغ","مبلغتراکنش","amount","transactionamount"},StringComparer.Ordinal);
        private static readonly HashSet<string> NumericWeighbridgeTypes = new HashSet<string>(
            new[]{"Decimal","Currency","Integer"},StringComparer.Ordinal);
        private static readonly HashSet<string> NumericCatalogFields = new HashSet<string>(
            new[]{"TareExact","LossExact","PriceExact","SortOrder"},StringComparer.Ordinal);
        private static readonly string[] NumericCatalogEntities={"Baskets","Cargo","CargoBaskets"};

        private static ExcelColumnInfo[] BuildExcelColumnInfo(string[] headerTitles,bool hasHeader)
        {
            var result=new ExcelColumnInfo[headerTitles.Length];
            for(int index=0;index<headerTitles.Length;index++)
            {
                var info=new ExcelColumnInfo();
                if(hasHeader)
                {
                    string title=headerTitles[index]??"";
                    string normalizedTitle=WeighbridgeColumnCatalog.NormalizeHeader(title);
                    WeighbridgeColumnDefinition weighField=WeighbridgeColumnCatalog.Match(title);
                    info.WeighTime=weighField?.Key=="WEIGH.EVENT_TIME";
                    info.WeighDate=weighField?.Key=="WEIGH.EVENT_DATE";
                    info.BankTime=BankTimeHeaders.Contains(normalizedTitle);
                    info.BankDate=BankDateHeaders.Contains(normalizedTitle);
                    bool bankNumeric=BankNumericHeaders.Contains(normalizedTitle);
                    bool weighNumeric=weighField!=null && NumericWeighbridgeTypes.Contains(weighField.DataType);
                    bool catalogNumeric=NumericCatalogEntities.Any(entity=>NumericCatalogFields.Contains(CatalogImportNames.Field(entity,title)));
                    info.IsMappedNumeric=bankNumeric||weighNumeric||catalogNumeric;
                }
                result[index]=info;
            }
            return result;
        }

        private static string ReadExcelCell(IXLWorksheet worksheet,int rowNumber,int columnNumber,int headerRow,bool hasHeader,
            bool evaluateFormulas,ExcelColumnInfo columnInfo,out string exactValue)
        {
            IXLCell cell=worksheet.Cell(rowNumber,columnNumber);
            if(cell.IsEmpty() && !cell.HasFormula)
            {
                exactValue=null;
                return "";
            }
            EvaluateExcelFormula(cell,evaluateFormulas);
            string numericValue=null;
            if(cell.DataType==XLDataType.Number && (columnInfo.WeighDate||columnInfo.BankDate))
            {
                try{numericValue=DateTime.FromOADate(cell.GetDouble()).ToString("yyyy-MM-dd",CultureInfo.InvariantCulture);}
                catch(ArgumentException){numericValue=cell.GetFormattedString();}
            }
            else if(cell.DataType==XLDataType.Number && (columnInfo.WeighTime||columnInfo.BankTime))
            {
                try{numericValue=DateTime.FromOADate(cell.GetDouble()).ToString("HH:mm:ss",CultureInfo.InvariantCulture);}
                catch(ArgumentException){numericValue=cell.GetFormattedString();}
            }
            else if(cell.DataType==XLDataType.Number)numericValue=cell.GetString();
            else if(cell.DataType==XLDataType.DateTime)
            {
                DateTime dateValue=cell.GetDateTime();
                numericValue=(columnInfo.WeighTime||columnInfo.BankTime)
                    ?dateValue.ToString("HH:mm:ss",CultureInfo.InvariantCulture)
                    :dateValue.ToString("yyyy-MM-dd",CultureInfo.InvariantCulture);
            }
            exactValue=numericValue;
            bool numeric=hasHeader && rowNumber>headerRow && columnInfo.IsMappedNumeric;
            return (numeric||columnInfo.WeighDate||columnInfo.WeighTime||columnInfo.BankDate||columnInfo.BankTime) && numericValue!=null
                ?numericValue:cell.GetFormattedString();
        }

        private static void EvaluateExcelFormula(IXLCell cell,bool evaluateFormulas)
        {
            if(!cell.HasFormula)return;
            if(!evaluateFormulas)throw new FormatException("فرمول ورودی را ابتدا در Excel به مقدار ثابت تبدیل کنید.");
            try{_ = cell.Value;}
            catch(Exception ex)
            {
                throw new FormatException("فرمول سلول "+cell.Address+" نتیجهٔ قابل‌استفاده ندارد؛ فایل را در Excel باز و ذخیره کنید یا نتیجهٔ همین فرمول را به‌صورت مقدار بچسبانید.",ex);
            }
            if(cell.DataType==XLDataType.Error)
                throw new FormatException("فرمول سلول "+cell.Address+" نتیجهٔ خطادار «"+cell.GetFormattedString()+"» دارد؛ فایل را در Excel باز و بررسی کنید یا نتیجهٔ معتبر را به‌صورت مقدار ثابت بچسبانید.");
        }

        // Formatting is retained for identifiers; mapped numeric columns use the unrounded cell value.
        public static DataTable MappedData(DataTable source,IDictionary<string,string> mapping)
        {
            var copy=source.Copy();
            object sourceRowNumbers=source.ExtendedProperties["SourceRowNumbers"];
            copy.ExtendedProperties.Clear();
            if(sourceRowNumbers!=null)copy.ExtendedProperties["SourceRowNumbers"]=sourceRowNumbers;
            var raw=source.ExtendedProperties["RawNumbers"] as WorkbookRawValues;
            if(raw!=null)copy.ExtendedProperties["RawNumbers"]=raw;
            if(raw==null)return copy;
            foreach(var pair in mapping.Where(p=>RawMappedTargets.Contains(p.Value)))
                for(int row=0;row<copy.Rows.Count;row++)
                    if(raw.TryGetValue(row,pair.Key,out string exactValue))copy.Rows[row][pair.Key]=exactValue;
            return copy;
        }

        internal static bool TryGetRawValue(DataTable source,int rowIndex,string sourceColumn,out string value)
        {
            value=null;
            if(source==null)return false;
            var raw=source.ExtendedProperties["RawNumbers"] as WorkbookRawValues;
            return raw!=null && raw.TryGetValue(rowIndex,sourceColumn,out value);
        }

        internal static string MappedText(DataTable source,int rowIndex,string sourceColumn,string target)
        {
            if(source==null)throw new ArgumentNullException(nameof(source));
            if(rowIndex<0 || rowIndex>=source.Rows.Count)throw new ArgumentOutOfRangeException(nameof(rowIndex));
            if(string.IsNullOrEmpty(sourceColumn) || !source.Columns.Contains(sourceColumn))return "";
            if(RawMappedTargets.Contains(target??"") && TryGetRawValue(source,rowIndex,sourceColumn,out string exactValue))return exactValue;
            return Text(source.Rows[rowIndex][sourceColumn]);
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
