using System;
using System.Linq;
using System.Text;

namespace MazandashtInvoiceStudio.Core
{
    // Only header/sheet names are normalized; never rewrite imported account codes or names.
    public static class CatalogImportNames
    {
        public static string Normalize(string value)
        {
            var result = new StringBuilder();
            foreach (char character in (value ?? "").Trim().ToLowerInvariant())
            {
                char c = character == 'ي' || character == 'ى' ? 'ی' : character == 'ك' ? 'ک' : character;
                if (char.IsLetterOrDigit(c)) result.Append(c);
            }
            return result.ToString();
        }

        public static bool Matches(string value, params string[] aliases) =>
            aliases.Any(alias => Normalize(value) == Normalize(alias));

        public static string Entity(string sheet)
        {
            if (Matches(sheet, "Accounts", "Customers", "طرف حساب", "طرف حساب‌ها", "حساب اشخاص", "اشخاص")) return "Accounts";
            if (Matches(sheet, "Baskets", "سبدها", "سبد", "انواع سبد")) return "Baskets";
            if (Matches(sheet, "Cargo", "CargoTypes", "مرکبات", "انواع مرکبات", "نوع بار", "انواع مرکبات / نوع بار")) return "Cargo";
            if (Matches(sheet, "CargoBaskets", "Products", "محصولات", "محصولات (ترکیب مرکبات و سبد)")) return "CargoBaskets";
            if (Matches(sheet, "Banks", "بانک‌ها")) return "Banks";
            if (Matches(sheet, "PaymentMethods", "روش‌های پرداخت")) return "PaymentMethods";
            return null;
        }

        public static string Field(string entity, string header)
        {
            if (Matches(header, "فعال", "وضعیت", "IsActive")) return "IsActive";
            if (Matches(header, "SortOrder", "ترتیب")) return "SortOrder";
            if (entity == "Accounts")
            {
                if (Matches(header, "Code", "کد حساب", "کد طرف حساب", "کد")) return "Code";
                if (Matches(header, "PartyRole", "نوع حساب", "نقش")) return "PartyRole";
                if (Matches(header, "Name", "نام صاحب حساب", "نام طرف حساب", "نام")) return "Name";
                if (Matches(header, "Phone", "تلفن", "شماره تماس", "موبایل")) return "Phone";
                if (Matches(header, "Details", "مشخصات تکمیلی")) return "Details";
            }
            if (entity == "Cargo" || entity == "Baskets" || entity == "CargoBaskets")
            {
                if (Matches(header, "TareExact", "وزن خالی (کیلوگرم)", "وزن خالی سبد", "وزن خالی", "وزن سبد")) return "TareExact";
                if (Matches(header, "LossExact", "افت درصد", "افت (%)", "افت")) return "LossExact";
                if (Matches(header, "PriceExact", "فی پیش‌فرض", "فی")) return "PriceExact";
                if (Matches(header, "ColorHex", "رنگ سبد", "رنگ")) return "ColorHex";
                if (entity == "CargoBaskets")
                {
                    if (Matches(header, "CargoName", "نوع مرکبات", "نام مرکبات")) return "CargoName";
                    if (Matches(header, "BasketName", "سبد انتخابی", "نوع سبد", "نام سبد")) return "BasketName";
                    if (Matches(header, "ProductName", "نام محصول")) return "ProductName";
                }
                else if (Matches(header, "Name", entity == "Cargo" ? "نام مرکبات" : "نام سبد", "نام")) return "Name";
            }
            return null;
        }
    }
}
