using System;
using System.Globalization;
using System.Windows;
using System.Printing;
namespace MazandashtInvoiceStudio.Services
{
    internal static class PrintLayout
    {
        private static double Number(string key,double fallback)=>Core.LocalizedNumberParser.TryParseDecimal(Database.GetSetting(key,""),out decimal x)?(double)x:fallback;
        internal static string ProfileSetting(string key,string fallback)
        {
            string paper=Database.GetSetting("PrintPaper","A4");
            string value=Database.GetSetting(Core.PrintColumnLayout.PaperProfileSettingKey(key,paper),"");
            return string.IsNullOrWhiteSpace(value)?Database.GetSetting(key,fallback):value;
        }
        internal static double ProfileNumber(string key,double fallback)=>Core.LocalizedNumberParser.TryParseDecimal(ProfileSetting(key,""),out decimal value)?(double)value:fallback;
        internal static bool ProfileFlag(string key,bool fallback)
        {
            return bool.TryParse(ProfileSetting(key,fallback.ToString(CultureInfo.InvariantCulture)),out bool value)?value:fallback;
        }
        internal static Size Paper(bool? landscapeOverride = null)
        {
            string paper=Database.GetSetting("PrintPaper","A4");double w=210,h=297;
            if(paper=="A5"){w=148;h=210;}else if(paper=="A3"){w=297;h=420;}else if(paper=="Letter"){w=215.9;h=279.4;}else if(paper=="Custom"){w=Number("PrintWidthMm",210);h=Number("PrintHeightMm",297);}
            if(w<80 || w>500 || h<80 || h>700)throw new ArgumentException("عرض کاغذ باید ۸۰ تا ۵۰۰ و ارتفاع ۸۰ تا ۷۰۰ میلی‌متر باشد.");
            bool landscape=landscapeOverride ?? ProfileSetting("PrintOrientation","Portrait")=="Landscape";
            if(landscape){double swap=w;w=h;h=swap;}
            return new Size(w*96/25.4,h*96/25.4);
        }

        internal static string PaperDescription(bool? landscapeOverride = null)
        {
            string paper=Database.GetSetting("PrintPaper","A4");
            string name=paper=="Custom"?"سفارشی":paper;
            bool landscape=landscapeOverride ?? ProfileSetting("PrintOrientation","Portrait")=="Landscape";
            string orientation=landscape?"افقی":"عمودی";
            Size size=Paper(landscape);
            double widthMm=size.Width*25.4/96;
            double heightMm=size.Height*25.4/96;
            string dimensions=widthMm.ToString("0.##",CultureInfo.InvariantCulture)+" × "+heightMm.ToString("0.##",CultureInfo.InvariantCulture)+" mm";
            return "کاغذ: "+name+" · "+orientation+" · "+Core.PersianText.Digits(dimensions);
        }
        internal static void Configure(System.Windows.Controls.PrintDialog dialog, bool? landscapeOverride = null)
        {
            bool landscape=landscapeOverride ?? ProfileSetting("PrintOrientation","Portrait")=="Landscape";
            var size=Paper(landscape);
            dialog.PrintTicket.PageMediaSize=new PageMediaSize(landscape?size.Height:size.Width,landscape?size.Width:size.Height);
            dialog.PrintTicket.PageOrientation=landscape?PageOrientation.Landscape:PageOrientation.Portrait;
        }
        internal static void Validate(System.Windows.Controls.PrintDialog dialog,System.Windows.Documents.FlowDocument document)
        {
            var media=dialog.PrintTicket.PageMediaSize;
            if(media?.Width==null || media.Height==null)throw new ArgumentException("اندازه کاغذ انتخاب‌شده توسط چاپگر اعلام نشده است.");
            double w=media.Width.Value,h=media.Height.Value;
            if(dialog.PrintTicket.PageOrientation==PageOrientation.Landscape || dialog.PrintTicket.PageOrientation==PageOrientation.ReverseLandscape){double swap=w;w=h;h=swap;}
            if(Math.Abs(w-document.PageWidth)>3 || Math.Abs(h-document.PageHeight)>3)throw new ArgumentException("کاغذ یا جهت انتخابی چاپگر با پیش‌نمایش یکسان نیست؛ آن را مطابق تنظیمات چاپ برنامه انتخاب کنید.");
        }
        internal static string Stamp(DateTimeOffset utc)
        {
            TimeZoneInfo zone;try{zone=TimeZoneInfo.FindSystemTimeZoneById("Iran Standard Time");}catch(TimeZoneNotFoundException){zone=TimeZoneInfo.FindSystemTimeZoneById("Asia/Tehran");}
            var time=TimeZoneInfo.ConvertTime(utc,zone);var p=new PersianCalendar();
            return Core.PersianText.Digits(string.Format(CultureInfo.InvariantCulture,"{0:0000}/{1:00}/{2:00} ـ {3:00}:{4:00}:{5:00}",p.GetYear(time.DateTime),p.GetMonth(time.DateTime),p.GetDayOfMonth(time.DateTime),time.Hour,time.Minute,time.Second));
        }
    }
}
