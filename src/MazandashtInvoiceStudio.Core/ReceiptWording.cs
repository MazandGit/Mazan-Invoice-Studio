namespace MazandashtInvoiceStudio.Core
{
    public static class ReceiptWording
    {
        public static string Goods(string kind, string name = "امضاکننده", string issuer = "مجموعه") => kind == "purchase"
            ? "اینجانب " + name + "، کلیهٔ ردیف‌ها و ملاحظات این فاکتور، مشخصات کالا، تعداد، وزن و محاسبات را بررسی کردم و تحویل کالا به «" + issuer + "» را تأیید می‌کنم."
            : "اینجانب " + name + "، کالا را مطابق تعداد، وزن خالص، مبلغ و ملاحظات ثبت‌شده در این فاکتور صحیح و سالم تحویل گرفتم و بررسی کردم.";

        public static string Payments => "ریز مبالغ و وضعیت اسناد را با مدارک مربوط تطبیق دادم. تحویل چک به‌تنهایی به معنای وصول یا تسویه نیست و تا ثبت وصول، پرداخت قطعی محسوب نمی‌شود؛ هر سند باید جداگانه تعیین تکلیف شود.";
        public static string PaymentsFor(string name) => "اینجانب " + name + "، " + Payments;
        public static string GoodsCaveat => "این امضا فقط تحویل کالا را تأیید می‌کند؛ امضای تحویل کالا به‌تنهایی تأیید دریافت وجه یا تسویه نیست.";
        public static string BalanceState(string kind, decimal balance) => balance == 0 ? "تسویه" : (kind == "purchase" ? balance < 0 : balance > 0) ? "بدهکار" : "بستانکار";
    }
}
