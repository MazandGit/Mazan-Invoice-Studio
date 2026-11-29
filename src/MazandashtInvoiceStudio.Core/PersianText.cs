using System;
using System.Globalization;
namespace MazandashtInvoiceStudio.Core
{
    public static class PersianText
    {
        public static string Digits(string text)
        {
            if(text==null)return "";
            var chars=text.ToCharArray();
            for(int i=0;i<chars.Length;i++)
            {
                if(chars[i]>='0' && chars[i]<='9')chars[i]=(char)('\u06f0'+chars[i]-'0');
                else if(chars[i]>='\u0660' && chars[i]<='\u0669')chars[i]=(char)('\u06f0'+chars[i]-'\u0660');
            }
            return new string(chars);
        }
        public static string Balance(decimal balance)
        {
            return balance==0 ? "تسویه‌شده — مانده صفر" : (balance>0 ? "مانده بدهکار: " : "بستانکاری طرف حساب: ") + Digits(Math.Abs(balance).ToString("#,0.############################",CultureInfo.InvariantCulture));
        }
    }
}
