using System;
using System.Collections.Generic;
using System.Globalization;
namespace MazandashtInvoiceStudio.Core
{
    public static class PersianMoneyWords
    {
        private static readonly string[] Small={"صفر","یک","دو","سه","چهار","پنج","شش","هفت","هشت","نه","ده","یازده","دوازده","سیزده","چهارده","پانزده","شانزده","هفده","هجده","نوزده"};
        private static readonly string[] Tens={"","","بیست","سی","چهل","پنجاه","شصت","هفتاد","هشتاد","نود"};
        private static readonly string[] Hundreds={"","صد","دویست","سیصد","چهارصد","پانصد","ششصد","هفتصد","هشتصد","نهصد"};
        private static string Group(int n)
        {var p=new List<string>();if(n>=100){p.Add(Hundreds[n/100]);n%=100;}if(n>=20){p.Add(Tens[n/10]);n%=10;}if(n>0)p.Add(Small[n]);return string.Join(" و ",p);}
        private static string Integer(string number)
        {
            number=number.TrimStart('0');if(number.Length==0)return Small[0];var parts=new List<string>();int group=0;
            while(number.Length>0){int start=Math.Max(0,number.Length-3),n=int.Parse(number.Substring(start),CultureInfo.InvariantCulture);if(n>0){string word=Group(n);string suffix=group==0?"":group==1?"هزار":group==2?"میلیون":group==3?"میلیارد":group==4?"تریلیون":"ضرب در ده به توان "+Group(group*3);parts.Insert(0,(group==1 && n==1?"":word+" ")+suffix);}number=number.Substring(0,start);group++;}
            return string.Join(" و ",parts).Trim();
        }
        public static string Format(decimal value,string currency,bool showDecimals=true)
        {
            if(!showDecimals)value=Math.Round(value,0,MidpointRounding.AwayFromZero);
            bool negative=value<0;var p=Math.Abs(value).ToString("0.############################",CultureInfo.InvariantCulture).Split('.');string result=Integer(p[0]);
            if(p.Length>1){string[] denominators={"","دهم","صدم","هزارم","ده‌هزارم","صد‌هزارم","میلیونیم","ده‌میلیونیم","صد‌میلیونیم","میلیاردم","ده‌میلیاردم","صد‌میلیاردم","تریلیونیم"};string denominator=p[1].Length<denominators.Length?denominators[p[1].Length]:"بر ده به توان "+Integer(p[1].Length.ToString(CultureInfo.InvariantCulture));result+=" و "+Integer(p[1])+" "+denominator;}
            return (negative?"منفی ":"")+result+" "+currency;
        }
    }
}
