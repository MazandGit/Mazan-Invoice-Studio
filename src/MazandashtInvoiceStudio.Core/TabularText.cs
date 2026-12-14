using System;
using System.Collections.Generic;
using System.Net;
using System.Text;
using System.Text.RegularExpressions;
namespace MazandashtInvoiceStudio.Core
{
    public static class TabularText
    {
        public static List<string[]> Csv(string text,char delimiter=',',bool preserveEmptyRows=false)
        {
            var rows=new List<string[]>();var row=new List<string>();var cell=new StringBuilder();bool quoted=false,ended=false;
            for(int i=0;i<text.Length;i++)
            {
                char c=text[i];if(quoted){if(c=='"'){if(i+1<text.Length && text[i+1]=='"'){cell.Append('"');i++;}else{quoted=false;ended=true;}}else cell.Append(c);continue;}
                if(c=='"' && cell.Length==0 && !ended){quoted=true;continue;}
                if(c==delimiter){row.Add(cell.ToString());cell.Clear();ended=false;}
                else if(c=='\r' || c=='\n'){if(c=='\r' && i+1<text.Length && text[i+1]=='\n')i++;row.Add(cell.ToString());if(preserveEmptyRows||row.Exists(v=>!string.IsNullOrWhiteSpace(v)))rows.Add(row.ToArray());row.Clear();cell.Clear();ended=false;}
                else {if(ended && !char.IsWhiteSpace(c))throw new FormatException("پس از پایان نقل‌قول، جداکننده ستون لازم است.");if(!ended)cell.Append(c);}
                if(rows.Count>20000 || row.Count>100 || cell.Length>20000)throw new FormatException("حد ورودی: ۲۰۰۰۰ ردیف، ۱۰۰ ستون و ۲۰۰۰۰ نویسه در سلول.");
            }
            if(quoted)throw new FormatException("نقل‌قول CSV بسته نشده است.");if(cell.Length>0 || row.Count>0 || ended){row.Add(cell.ToString());if(preserveEmptyRows||row.Exists(v=>!string.IsNullOrWhiteSpace(v)))rows.Add(row.ToArray());}if(rows.Count>20000 || rows.Exists(r=>r.Length>100))throw new FormatException("جدول بیش از حد بزرگ است.");return rows;
        }
        public static List<string[]> Html(string text)
        {
            var timeout=TimeSpan.FromSeconds(2);var options=RegexOptions.IgnoreCase|RegexOptions.Singleline;
            text=Regex.Replace(text,@"<(script|style)\b[^>]*>.*?</\1\s*>","",options,timeout);
            if(Regex.Matches(text,@"<table\b",options,timeout).Count!=1)throw new FormatException("فایل HTML باید یک جدول مستقل داشته باشد؛ جدول تو‌در‌تو یا چند جدول پذیرفته نمی‌شود.");
            foreach(Match m in Regex.Matches(text,@"(?:rowspan|colspan)\s*=\s*['"" ]?(\d+)",options,timeout))if(int.Parse(m.Groups[1].Value)>1)throw new FormatException("ابتدا سلول‌های ادغام‌شده HTML را جدا کنید.");
            var table=Regex.Match(text,@"<table\b[^>]*>(.*?)</table\s*>",options,timeout);if(!table.Success)throw new FormatException("جدول HTML بسته نشده است.");
            var result=new List<string[]>();DateTime start=DateTime.UtcNow;
            foreach(Match row in Regex.Matches(table.Groups[1].Value,@"<tr\b[^>]*>(.*?)</tr\s*>",options,timeout))
            {
                var cells=new List<string>();foreach(Match c in Regex.Matches(row.Groups[1].Value,@"<t[dh]\b[^>]*>(.*?)</t[dh]\s*>",options,timeout)){string v=Regex.Replace(c.Groups[1].Value,@"<br\s*/?>|</(?:p|div)\s*>","\n",options,timeout);v=Regex.Replace(v,@"<[^>]*>","",options,timeout);cells.Add(WebUtility.HtmlDecode(v).Trim());}
                if(cells.Count>0)result.Add(cells.ToArray());if(result.Count>20000 || cells.Count>100 || DateTime.UtcNow-start>TimeSpan.FromSeconds(6))throw new FormatException("جدول بیش از حد بزرگ است؛ CSV یا Excel کوچک‌تر وارد کنید.");
            }
            return result;
        }
        public static string WriteCsv(IEnumerable<string[]> rows)
        {var s=new StringBuilder();foreach(var row in rows){var values=new List<string>();foreach(string value in row)values.Add("\""+(value??"").Replace("\"","\"\"")+"\"");s.AppendLine(string.Join(",",values));}return s.ToString();}
    }
}
