namespace MazandashtInvoiceStudio.Core
{
    public static class ReceiptWording
    {
        public static string Goods(string kind,string name="امضاکننده",string issuer="مجموعه") => kind == "purchase"
            ? "اینجانب "+name+"، کلیه ردیف‌ها و ملاحظات این فاکتور، مشخصات کالا، تعداد، وزن و محاسبات را بررسی و تأیید کردم؛ تحویل کالا به "+issuer+" را مطابق این سند می‌پذیرم."
            : "اینجانب "+name+"، بار این فاکتور را صحیح و سالم تحویل گرفتم؛ تعداد، وزن خالص، فی، مبلغ و ملاحظات را بررسی و تأیید کردم.";
        public static string Payments => "ریز پرداخت‌ها، دریافت‌ها و وضعیت اسناد را بررسی و مبالغ ثبت‌شده و ماندهٔ حساب را تأیید می‌نمایم. تحویل چک به‌تنهایی به معنای وصول یا تسویه نیست؛ اسناد وصول‌نشده باید جداگانه تعیین تکلیف شوند.";
        public static string PaymentsFor(string name)=>"اینجانب "+name+"، "+Payments;
        public static string GoodsCaveat => "امضای تحویل کالا به‌تنهایی تأیید دریافت وجه یا تسویه نیست؛ موارد مغایرت باید پیش از امضا در سند تصریح گردد.";
        public static string BalanceState(string kind,decimal balance)=>balance==0?"تسویه":(kind=="purchase"?balance<0:balance>0)?"بدهکار":"بستانکار";
    }
}
