using System;
using System.Globalization;
using System.Windows;
using System.Printing;
namespace MazandashtInvoiceStudio.Services
{
    internal static class PrintLayout
    {
        private static double Number(string key,double fallback)=>Core.LocalizedNumberParser.TryParseDecimal(Database.GetSetting(key,""),out decimal x)?(double)x:fallback;
        internal static Size Paper()
        {
            string paper=Database.GetSetting("PrintPaper","A4");double w=210,h=297;
            if(paper=="A5"){w=148;h=210;}else if(paper=="A3"){w=297;h=420;}else if(paper=="Letter"){w=215.9;h=279.4;}else if(paper=="Custom"){w=Number("PrintWidthMm",210);h=Number("PrintHeightMm",297);}
            if(w<80 || w>500 || h<80 || h>700)throw new ArgumentException("عرض کاغذ باید ۸۰ تا ۵۰۰ و ارتفاع ۸۰ تا ۷۰۰ میلی‌متر باشد.");
            if(Database.GetSetting("PrintOrientation","Portrait")=="Landscape"){double swap=w;w=h;h=swap;}
            return new Size(w*96/25.4,h*96/25.4);
        }
        internal static void Configure(System.Windows.Controls.PrintDialog dialog)
        {
            var size=Paper();bool landscape=Database.GetSetting("PrintOrientation","Portrait")=="Landscape";
            dialog.PrintTicket.PageMediaSize=new PageMediaSize(landscape?size.Height:size.Width,landscape?size.Width:size.Height);
            dialog.PrintTicket.PageOrientation=landscape?PageOrientation.Landscape:PageOrientation.Portrait;
        }
        internal static string Stamp(DateTimeOffset utc)
        {
            TimeZoneInfo zone;try{zone=TimeZoneInfo.FindSystemTimeZoneById("Iran Standard Time");}catch(TimeZoneNotFoundException){zone=TimeZoneInfo.FindSystemTimeZoneById("Asia/Tehran");}
            var time=TimeZoneInfo.ConvertTime(utc,zone);var p=new PersianCalendar();
            return Core.PersianText.Digits(string.Format(CultureInfo.InvariantCulture,"{0:0000}/{1:00}/{2:00} ـ {3:00}:{4:00}:{5:00}",p.GetYear(time.DateTime),p.GetMonth(time.DateTime),p.GetDayOfMonth(time.DateTime),time.Hour,time.Minute,time.Second));
        }
    }
}
