using System;
using System.Collections.Generic;
using System.Data;
using System.Data.SQLite;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Net;
using System.Security.Cryptography;
using System.Text;
using ClosedXML.Excel;
using MazandashtInvoiceStudio.Core;
namespace MazandashtInvoiceStudio.Services
{
    public sealed class ImportPlan
    {
        internal const int MaximumErrorExamples = 5;
        public DataTable Preview {get;}=new DataTable();public bool HasErrors {get;internal set;}public int Added,Updated,Unchanged;internal int PreviewRowCount {get;private set;}internal int ErrorRows {get;private set;}internal readonly List<string> ErrorExamples=new List<string>();internal readonly List<string> ErrorExamplesBeyondPreview=new List<string>();internal string Revision;internal List<CatalogChange> Changes=new List<CatalogChange>();
        internal void AddPreviewRow(params object[] values){PreviewRowCount++;if(Preview.Rows.Count<ImportPreviewRows.MaximumDisplayedRows)Preview.Rows.Add(values);}
        internal void AddErrorPreviewRow(params object[] values)
        {
            ErrorRows++;
            if(ErrorExamples.Count<MaximumErrorExamples ||
                (PreviewRowCount>=ImportPreviewRows.MaximumDisplayedRows && ErrorExamplesBeyondPreview.Count<MaximumErrorExamples))
            {
                string group=values.Length>0?Convert.ToString(values[0],CultureInfo.InvariantCulture):"";
                string row=values.Length>1?Convert.ToString(values[1],CultureInfo.InvariantCulture):"";
                string detail=values.Length>0?Convert.ToString(values[values.Length-1],CultureInfo.InvariantCulture):"";
                string example=(group.Length==0?"خطا":group)+(row.Length>0&&row!="0"?" · ردیف "+row:"")+" · "+detail;
                if(example.Length>240)example=example.Substring(0,237)+"…";
                if(ErrorExamples.Count<MaximumErrorExamples)ErrorExamples.Add(example);
                if(PreviewRowCount>=ImportPreviewRows.MaximumDisplayedRows && ErrorExamplesBeyondPreview.Count<MaximumErrorExamples)
                    ErrorExamplesBeyondPreview.Add(example);
            }
            AddPreviewRow(values);
        }
    }
    internal sealed class CatalogChange {internal CatalogSchema Schema;internal Dictionary<string,string> Values;internal long Id;internal int SourceRowNumber;internal string Action;}
    public static class CatalogTransfer
    {
        public static CatalogSchema[] Schemas => CatalogDefinitions.Schemas;
        public static CatalogSchema Schema(string key) => CatalogDefinitions.Schema(key);
        public static DataTable Load(string entity)
        {using(var c=Database.Open())return Load(c,null,Schema(entity));}
        private static DataTable Load(SQLiteConnection c,SQLiteTransaction tx,CatalogSchema schema)
        {
            using(var q=c.CreateCommand())
            {
                q.Transaction=tx;q.CommandText=schema.Key=="CargoBaskets"
                    ? "SELECT cb.rowid AS Id,c.Name AS CargoName,b.Name AS BasketName,b.TareExact,cb.ProductName,cb.IsActive FROM CargoBaskets cb JOIN CargoTypes c ON c.Id=cb.CargoId JOIN Baskets b ON b.Id=cb.BasketId ORDER BY cb.rowid"
                    : "SELECT Id,"+string.Join(",",schema.Fields.Select(f=>f.Key))+" FROM "+schema.Table+" ORDER BY Id";
                var table=new DataTable();using(var r=q.ExecuteReader())table.Load(r);return table;
            }
        }
        private static string Text(object v)=>v==null || v==DBNull.Value?"":Convert.ToString(v,CultureInfo.InvariantCulture).Trim();
        private static string Digits(string s){var c=s.ToCharArray();for(int i=0;i<c.Length;i++){if(c[i]>='۰' && c[i]<='۹')c[i]=(char)('0'+c[i]-'۰');else if(c[i]>='٠' && c[i]<='٩')c[i]=(char)('0'+c[i]-'٠');}return new string(c);}
        private static string Key(CatalogSchema schema,Dictionary<string,string> values)=>string.Join("\u001f",schema.Identity.Select(f=>values.ContainsKey(f)?values[f]:""));
        private static string Normalize(CatalogField f,string value)
        {
            value=value.Trim();if(new[]{"Code","Name","CargoName","BasketName","ProductName"}.Contains(f.Key) && value.Any(char.IsControl))throw new FormatException("نویسه کنترلی در شناسه یا نام مجاز نیست.");if(value.Length>20000)throw new FormatException("سلول بیش از حد طولانی است.");
            if(f.Key=="Code")return value;
            if(f.Key=="ColorHex")
            {
                if(value.Length!=7 || value[0]!='#' || value.Skip(1).Any(ch=>!Uri.IsHexDigit(ch)))throw new FormatException("رنگ باید در قالب #RRGGBB انتخاب شود.");
                return value.ToUpperInvariant();
            }
            if(f.Key=="NationalId")return AccountService.National(value);
            if(f.Key=="Email")return AccountService.Email(value);
            if(f.Key=="AccountNumber" || f.Key=="Phone")return Digits(value);
            if(f.Key=="PartyRole")
            {string v=value.ToLowerInvariant().Replace('ي','ی').Replace('ك','ک');if(v=="buyer")v="خریدار";if(v=="seller")v="فروشنده";if(v=="both")v="هر دو";if(v=="هردو")v="هر دو";if(!new[]{"خریدار","فروشنده","هر دو","نامشخص"}.Contains(v))throw new FormatException("نوع حساب: خریدار، فروشنده یا هر دو.");return v;}
            if(f.Key=="TareExact" || f.Key=="LossExact" || f.Key=="PriceExact")
            {if(!LocalizedNumberParser.TryParseDecimal(value,out decimal x) || x<0 || (f.Key=="LossExact" && x>100))throw new FormatException("عدد نامعتبر برای "+f.Title);return x.ToString("0.############################",CultureInfo.InvariantCulture);}
            if(f.Key=="IsActive"){if(new[]{"1","۱","true","True","بله","فعال"}.Contains(value))return "1";if(new[]{"0","۰","false","False","خیر","غیرفعال"}.Contains(value))return "0";throw new FormatException("فعال باید صفر/یک یا بله/خیر باشد.");}
            if(f.Key=="SortOrder"){if(!int.TryParse(Digits(value),out int x) || x<0)throw new FormatException("ترتیب باید عدد صحیح نامنفی باشد.");return x.ToString(CultureInfo.InvariantCulture);}
            return value;
        }
        private static string Revision(SQLiteConnection c,SQLiteTransaction tx)
        {
            var b=new StringBuilder();foreach(var schema in Schemas){b.Append(schema.Key);var t=Load(c,tx,schema);foreach(DataRow row in t.Rows)foreach(DataColumn col in t.Columns){string v=Text(row[col]);b.Append(v.Length).Append(':').Append(v);}}
            using(var hash=SHA256.Create())return Convert.ToBase64String(hash.ComputeHash(Encoding.UTF8.GetBytes(b.ToString())));
        }
        public static ImportPlan Prepare(IEnumerable<ImportRequest> input)
        {
            var requests=input.ToList();var plan=new ImportPlan();foreach(string name in new[]{"گروه","ردیف","عملیات","کلید","جزئیات تغییر یا خطا"})plan.Preview.Columns.Add(name);
            using(var c=Database.Open())
            {
                plan.Revision=Revision(c,null);var seen=new HashSet<string>();
                foreach(var request in requests)
                {
                    var schema=Schema(request.Entity);if(!new[]{"merge","replace","new"}.Contains(request.Policy))throw new ArgumentException("سیاست ادغام نامعتبر است.");
                    var existing=new Dictionary<string,DataRow>();
                    var existingById=new Dictionary<int,DataRow>();
                    foreach(DataRow r in Load(c,null,schema).Rows)
                    {
                        var v=schema.Fields.ToDictionary(f=>f.Key,f=>Normalize(f,Text(r[f.Key])));
                        string key=Key(schema,v);
                        if(existing.ContainsKey(key))throw new InvalidOperationException("تعریف تکراری با کلید یکسان در "+schema.Title+" وجود دارد؛ پیش از ادغام آن را بازبینی کنید.");
                        existing[key]=r;
                        if(r.Table.Columns.Contains("Id") && r["Id"]!=DBNull.Value)
                        {
                            int recordId=Convert.ToInt32(r["Id"],CultureInfo.InvariantCulture);
                            if(!existingById.ContainsKey(recordId))existingById[recordId]=r;
                        }
                    }
                    if(request.Mapping.Values.Distinct().Count()!=request.Mapping.Count || request.Mapping.Values.Any(f=>!schema.Fields.Any(x=>x.Key==f)))throw new ArgumentException("هر ستون مقصد فقط یک‌بار انتخاب شود.");
                    int rowIndex=0;
                    int[] sourceRowNumbers=request.Data.ExtendedProperties["SourceRowNumbers"] as int[];
                    for(int sourceIndex=0;sourceIndex<request.Data.Rows.Count;sourceIndex++)
                    {
                        DataRow source=request.Data.Rows[sourceIndex];
                        if(source.RowState==DataRowState.Deleted)continue;
                        rowIndex++;if(source.ItemArray.All(v=>string.IsNullOrWhiteSpace(Text(v))))continue;
                        int sourceRowNumber=sourceRowNumbers!=null&&sourceIndex<sourceRowNumbers.Length?sourceRowNumbers[sourceIndex]:rowIndex;
                        try
                        {
                            var mapped=new Dictionary<string,string>();foreach(var map in request.Mapping){if(!request.Data.Columns.Contains(map.Key))throw new FormatException("ستون ورودی وجود ندارد.");var field=schema.Fields.First(f=>f.Key==map.Value);string value=CatalogWorkbook.MappedText(request.Data,sourceIndex,map.Key,map.Value);mapped[field.Key]=value.Length==0?"":Normalize(field,value);}
                            if(schema.Identity.Any(f=>!mapped.ContainsKey(f) || mapped[f].Length==0))throw new FormatException("ستون‌های کلید شناسایی را کامل نسبت دهید: "+string.Join("، ",schema.Identity.Select(k=>schema.Fields.First(f=>f.Key==k).Title)));
                            string key=Key(schema,mapped);if(!seen.Add(schema.Key+"|"+key))throw new FormatException("کلید تکراری در همین ورودی؛ ابتدا ردیف‌های تکراری را تعیین تکلیف کنید.");
                            DataRow old=null;
                            bool useStableIds=request.Data.ExtendedProperties.Contains("UseStableIds") && Convert.ToBoolean(request.Data.ExtendedProperties["UseStableIds"],CultureInfo.InvariantCulture);
                            bool hasStableId=useStableIds && schema.Key!="CargoBaskets" && source.Table.Columns.Contains("Id") && source["Id"]!=DBNull.Value && !string.IsNullOrWhiteSpace(Text(source["Id"]));
                            if(hasStableId)
                            {
                                int sourceId=Convert.ToInt32(source["Id"],CultureInfo.InvariantCulture);
                                existingById.TryGetValue(sourceId,out old);
                            }
                            if(old==null)existing.TryGetValue(key,out old);
                            if(old!=null && existing.TryGetValue(key,out DataRow keyOwner) && Convert.ToInt32(keyOwner["Id"],CultureInfo.InvariantCulture)!=Convert.ToInt32(old["Id"],CultureInfo.InvariantCulture))
                                throw new FormatException("این نام یا ترکیب به رکورد دیگری تعلق دارد؛ کلید تکراری است.");
                            var values=schema.Fields.ToDictionary(f=>f.Key,f=>old==null?(f.Key=="IsActive"?"1":f.Key=="ColorHex"?"#D8E1E8":f.Key=="LossExact" || f.Key=="PriceExact" || f.Key=="SortOrder"?"0":""):Normalize(f,Text(old[f.Key])));
                            if(old==null || request.Policy!="new")foreach(var v in mapped)if(old==null || request.Policy=="replace" || v.Value.Length>0){if(old==null && v.Value.Length==0 && !schema.Fields.First(f=>f.Key==v.Key).Required)continue;values[v.Key]=v.Value;}
                            if(schema.Key=="CargoBaskets" && string.IsNullOrWhiteSpace(values["ProductName"]))
                                values["ProductName"]=values["CargoName"].Trim()+" - "+values["BasketName"].Trim();
                            if(schema.Key=="CargoBaskets" && values["ProductName"].Length>200)
                                throw new FormatException("نام نمایشی محصول حداکثر ۲۰۰ نویسه باشد.");
                            if(schema.Key=="Accounts" && (values["FirstName"].Length>0 || values["LastName"].Length>0))
                            {
                                if(values["FirstName"].Length==0 || values["LastName"].Length==0)throw new FormatException("نام و نام خانوادگی را با هم تکمیل کنید.");
                                string full=values["FirstName"]+" "+values["LastName"];
                                if(mapped.ContainsKey("Name") && values["Name"]!=full)throw new FormatException("نام صاحب حساب باید با نام و نام خانوادگی مطابقت داشته باشد.");
                                values["Name"]=full;values["Phone"]=AccountService.Mobile(values["Phone"]);
                            }
                            foreach(var f in schema.Fields)if(f.Required && string.IsNullOrWhiteSpace(values[f.Key]))throw new FormatException("مقدار الزامی: "+f.Title);
                            if(schema.Key=="Accounts" && old==null && values["PartyRole"]=="نامشخص")throw new FormatException("برای حساب جدید، نوع خریدار/فروشنده را انتخاب کنید.");
                            foreach(var f in schema.Fields)if(new[]{"IsActive","SortOrder","LossExact","PriceExact","ColorHex"}.Contains(f.Key) && values[f.Key].Length==0)throw new FormatException("این مقدار نمی‌تواند خالی باشد: "+f.Title);
                            foreach(var f in schema.Fields)if(values[f.Key].Length>0)values[f.Key]=Normalize(f,values[f.Key]);
                            bool changed=old!=null && schema.Fields.Any(f=>values[f.Key]!=Normalize(f,Text(old[f.Key])));string action=old==null?"جدید":changed?"ادغام":"بدون تغییر";
                            plan.Changes.Add(new CatalogChange {Schema=schema,Values=values,Id=old==null?0:Convert.ToInt64(old["Id"]),SourceRowNumber=sourceRowNumber,Action=action});
                            string details=string.Join(" | ",schema.Fields.Where(f=>old==null || values[f.Key]!=Normalize(f,Text(old[f.Key]))).Select(f=>f.Title+": "+(old==null?"":Text(old[f.Key])+" ← ")+values[f.Key]));
                            plan.AddPreviewRow(schema.Title,sourceRowNumber,action,key.Replace('\u001f','/'),details);if(old==null)plan.Added++;else if(changed)plan.Updated++;else plan.Unchanged++;
                        }catch(Exception ex) when(ex is FormatException || ex is ArgumentException || ex is OverflowException){plan.HasErrors=true;plan.AddErrorPreviewRow(schema.Title,sourceRowNumber,"خطا","",ex.Message);}
                    }
                }
                var cargo=new HashSet<string>(Load(c,null,Schema("Cargo")).Rows.Cast<DataRow>().Select(r=>Text(r["Name"])));var baskets=new HashSet<string>(Load(c,null,Schema("Baskets")).Rows.Cast<DataRow>().Select(r=>Text(r["Name"])+"\u001f"+Normalize(Schema("Baskets").Fields[1],Text(r["TareExact"]))));
                foreach(var change in plan.Changes){if(change.Schema.Key=="Cargo")cargo.Add(change.Values["Name"]);if(change.Schema.Key=="Baskets")baskets.Add(change.Values["Name"]+"\u001f"+change.Values["TareExact"]);}
                foreach(var change in plan.Changes.Where(v=>v.Schema.Key=="CargoBaskets"))if(!cargo.Contains(change.Values["CargoName"]) || !baskets.Contains(change.Values["BasketName"]+"\u001f"+change.Values["TareExact"])) {plan.HasErrors=true;plan.AddErrorPreviewRow(change.Schema.Title,change.SourceRowNumber,"خطا","","بار یا سبد مرجع تعریف نشده است؛ نام و وزن خالی باید دقیقاً مطابقت داشته باشند.");}
            }
            return plan;
        }
        public static string Commit(ImportPlan plan)
        {
            if(plan==null || plan.HasErrors || plan.Changes.Count==0)throw new InvalidOperationException("پیش‌نمایش معتبر و بدون خطا لازم است.");
            string backup=DatabaseBackupService.CreateBackup();
            using(var c=Database.Open())using(var tx=c.BeginTransaction(IsolationLevel.Serializable))
            {
                if(Revision(c,tx)!=plan.Revision)throw new InvalidOperationException("اطلاعات از زمان پیش‌نمایش تغییر کرده‌اند؛ پیش‌نمایش را دوباره بسازید.");
                foreach(var change in plan.Changes.OrderBy(x=>x.Schema.Key=="CargoBaskets"?1:0))
                {
                    if(change.Action=="بدون تغییر")continue;
                    using(var q=c.CreateCommand())
                    {
                        q.Transaction=tx;
                        if(change.Schema.Key=="CargoBaskets")
                        {
                            int cargoId;
                            using(var lookup=c.CreateCommand())
                            {
                                lookup.Transaction=tx;lookup.CommandText="SELECT Id FROM CargoTypes WHERE Name=@name";lookup.Parameters.AddWithValue("@name",change.Values["CargoName"]);
                                cargoId=Convert.ToInt32(lookup.ExecuteScalar(),CultureInfo.InvariantCulture);
                            }
                            var basket=Load(c,tx,Schema("Baskets")).Rows.Cast<DataRow>().Single(r=>Text(r["Name"])==change.Values["BasketName"] && Normalize(Schema("Baskets").Fields[1],Text(r["TareExact"]))==change.Values["TareExact"]);
                            int basketId=Convert.ToInt32(basket["Id"],CultureInfo.InvariantCulture);
                            using(var insert=c.CreateCommand())
                            {
                                insert.Transaction=tx;insert.CommandText="INSERT OR IGNORE INTO CargoBaskets(CargoId,BasketId,ProductName,IsActive) VALUES(@cargo,@basket,@name,@active)";
                                insert.Parameters.AddWithValue("@cargo",cargoId);insert.Parameters.AddWithValue("@basket",basketId);insert.Parameters.AddWithValue("@name",change.Values["ProductName"]);insert.Parameters.AddWithValue("@active",change.Values["IsActive"]);insert.ExecuteNonQuery();
                            }
                            using(var update=c.CreateCommand())
                            {
                                update.Transaction=tx;update.CommandText="UPDATE CargoBaskets SET ProductName=@name,IsActive=@active WHERE CargoId=@cargo AND BasketId=@basket";
                                update.Parameters.AddWithValue("@cargo",cargoId);update.Parameters.AddWithValue("@basket",basketId);update.Parameters.AddWithValue("@name",change.Values["ProductName"]);update.Parameters.AddWithValue("@active",change.Values["IsActive"]);
                                if(update.ExecuteNonQuery()!=1)throw new InvalidOperationException("ثبت ترکیب محصول انجام نشد؛ نوع مرکبات یا سبد پیدا نشد.");
                            }
                        }
                        else
                        {var fields=change.Schema.Fields.Select(f=>f.Key).ToArray();q.CommandText=change.Id==0?"INSERT INTO "+change.Schema.Table+"("+string.Join(",",fields)+") VALUES("+string.Join(",",fields.Select(f=>"@"+f))+")":"UPDATE "+change.Schema.Table+" SET "+string.Join(",",fields.Select(f=>f+"=@"+f))+" WHERE Id=@id";foreach(string field in fields)q.Parameters.AddWithValue("@"+field,change.Values[field]);q.Parameters.AddWithValue("@id",change.Id);q.ExecuteNonQuery();}
                    }
                }
                using(var q=c.CreateCommand()){q.Transaction=tx;q.CommandText="INSERT INTO InvoiceHistory(InvoiceUid,Event,Details,CreatedAt) VALUES(NULL,'CATALOG_IMPORT',@d,@t)";q.Parameters.AddWithValue("@d","Added="+plan.Added+";Updated="+plan.Updated+";Backup="+backup);q.Parameters.AddWithValue("@t",DateTime.UtcNow.ToString("s"));q.ExecuteNonQuery();}tx.Commit();
            }
            return backup;
        }
        public static string[] Worksheets(string path) => CatalogWorkbook.Worksheets(path);
        public static DataTable Read(string path,string sheet=null,char delimiter=',',string encoding="utf-8",bool header=true,int skipRows=0,bool evaluateFormulas=false) => CatalogWorkbook.Read(path,sheet,delimiter,encoding,header,skipRows,evaluateFormulas);
        public static ImportRequest Automatic(string entity,DataTable table,string policy="merge") => CatalogWorkbook.Automatic(entity,table,policy);
        public static List<ImportRequest> ReadPackage(string path,string policy,bool evaluateFormulas=false) => CatalogWorkbook.ReadPackage(path,policy,evaluateFormulas);
        public static void ExportTemplate(string path) => CatalogWorkbook.ExportTemplate(path);
        public static void Export(string path,string entity=null)
        {
            var schemas=entity==null?Schemas:new[]{Schema(entity)};
            if(Path.GetExtension(path).Equals(".xlsx",StringComparison.OrdinalIgnoreCase))
            {using(var book=new XLWorkbook()){foreach(var s in schemas){var table=Load(s.Key);var ws=book.Worksheets.Add(s.Key);for(int col=0;col<s.Fields.Length;col++)ws.Cell(1,col+1).Value=s.Fields[col].Title;int row=2;foreach(DataRow r in table.Rows){for(int col=0;col<s.Fields.Length;col++)ws.Cell(row,col+1).Value=Text(r[s.Fields[col].Key]);row++;}ws.Row(1).Style.Font.Bold=true;ws.Row(1).Style.Fill.BackgroundColor=XLColor.FromHtml("#E7F0ED");ws.RightToLeft=true;ws.SheetView.FreezeRows(1);ws.Columns().AdjustToContents();}book.SaveAs(path);}return;}
            if(entity==null)throw new ArgumentException("خروجی همه گروه‌ها فقط در Excel است.");var schema=Schema(entity);var data=Load(entity);var rows=new List<string[]> {schema.Fields.Select(f=>f.Title).ToArray()};rows.AddRange(data.Rows.Cast<DataRow>().Select(r=>schema.Fields.Select(f=>Text(r[f.Key])).ToArray()));
            if(Path.GetExtension(path).Equals(".csv",StringComparison.OrdinalIgnoreCase))File.WriteAllText(path,TabularText.WriteCsv(rows.Select(r=>r.Select(v=>v.Length>0 && "=+-@".Contains(v[0])?"\t"+v:v).ToArray())),new UTF8Encoding(true));
            else{var b=new StringBuilder("<!doctype html><html lang='fa' dir='rtl'><meta charset='utf-8'><title>مازندشت — اطلاعات پایه</title><style>body{font:14px Tahoma}table{border-collapse:collapse;width:100%}td,th{border:1px solid #b9c9c2;padding:8px}th{background:#e7f0ed}</style><table>");for(int r=0;r<rows.Count;r++){b.Append("<tr>");foreach(string value in rows[r])b.Append(r==0?"<th>":"<td>").Append(WebUtility.HtmlEncode(value)).Append(r==0?"</th>":"</td>");b.Append("</tr>");}b.Append("</table></html>");File.WriteAllText(path,b.ToString(),new UTF8Encoding(false));}
        }
    }
}
