namespace MazandashtInvoiceStudio.Core
{
    public static class ReceiptWording
    {
        public static string Goods(string kind,string name="امضاکننده") => kind == "purchase"
            ? "اینجانب "+name+"، کلیه ردیف‌ها و ملاحظات این فاکتور را مشاهده نموده، مقادیر و محاسبات مندرج را قبول دارم و تحویل اقلام موضوع سند را تأیید می‌نمایم."
            : "اینجانب "+name+"، بار موضوع این فاکتور را مطابق اقلام مندرج، صحیح و سالم تحویل گرفتم و ردیف‌ها، مبالغ و ملاحظات آن را قبول دارم.";
        public static string Payments => "ریز پرداخت‌ها و دریافت‌ها و وضعیت اسناد ثبت‌شده را بررسی و مبالغ دارای تأیید قطعی را قبول دارم. صدور یا تحویل چک به‌تنهایی به معنای وصول یا تسویه نیست؛ اسناد وصول‌نشده باید جداگانه تعیین تکلیف شوند.";
        public static string PaymentsFor(string name)=>"اینجانب "+name+"، "+Payments;
        public static string GoodsCaveat => "امضای تحویل کالا به‌تنهایی تأیید دریافت وجه یا تسویه نیست؛ موارد مغایرت باید پیش از امضا در سند تصریح گردد.";
        public static string BalanceState(string kind,decimal balance)=>balance==0?"تسویه":(kind=="purchase"?balance<0:balance>0)?"بدهکار":"بستانکار";
    }
}
