namespace MazandashtInvoiceStudio.Core
{
    public static class ReceiptWording
    {
        public static string Goods(string kind,string name="امضاکننده",string issuer="مجموعه") => kind == "purchase"
            ? "اینجانب "+name+"، کلیه ردیف‌ها و ملاحظات این فاکتور را بررسی کرده‌ام؛ مشخصات کالا، مقادیر و محاسبات مندرج را قبول دارم و تحویل اقلام به "+issuer+" را مطابق این سند تأیید می‌نمایم."
            : "اینجانب "+name+"، بار موضوع این فاکتور را مطابق اقلام مندرج، صحیح و سالم تحویل گرفتم و پس از بررسی مشخصات، تعداد، وزن خالص، فی و مبلغ ردیف‌ها، محاسبات و ملاحظات آن را تأیید می‌نمایم.";
        public static string Payments => "ریز پرداخت‌ها، دریافت‌ها و وضعیت اسناد مندرج را بررسی و مبالغ ثبت‌شده و نتیجهٔ مانده حساب را تأیید می‌نمایم. صدور یا تحویل چک به‌تنهایی به معنای وصول یا تسویه نیست؛ اسناد وصول‌نشده باید جداگانه تعیین تکلیف شوند.";
        public static string PaymentsFor(string name)=>"اینجانب "+name+"، "+Payments;
        public static string GoodsCaveat => "امضای تحویل کالا به‌تنهایی تأیید دریافت وجه یا تسویه نیست؛ موارد مغایرت باید پیش از امضا در سند تصریح گردد.";
        public static string BalanceState(string kind,decimal balance)=>balance==0?"تسویه":(kind=="purchase"?balance<0:balance>0)?"بدهکار":"بستانکار";
    }
}
