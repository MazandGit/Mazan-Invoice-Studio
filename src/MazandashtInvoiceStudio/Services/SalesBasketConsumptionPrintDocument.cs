using System;
using System.Data;
using System.Globalization;
using System.Windows;
using System.Windows.Documents;
using System.Windows.Media;
using MazandashtInvoiceStudio.Core;

namespace MazandashtInvoiceStudio.Services
{
    /// <summary>Printable, sales-only basket-type consumption summary.</summary>
    internal static class SalesBasketConsumptionPrintDocument
    {
        internal static FlowDocument Printable(DataTable table, DateTime? fromDate, DateTime? toDate,
            string currency, string productType, string grade, string packaging)
        {
            if (table == null) throw new ArgumentNullException(nameof(table));
            var document = InternalPrintLayout.Create();
            double width = InternalPrintLayout.UsableWidth(document);
            double fontSize = document.FontSize;
            document.Blocks.Add(InternalPrintLayout.Paragraph("گزارش مصرف سبد در فروش قطعی · به تفکیک نوع سبد",
                fontSize + 6, true, TextAlignment.Center));
            document.Blocks.Add(InternalPrintLayout.Paragraph("فقط ردیف‌های فاکتور فروش صادرشده یا ارسال‌شده برای چاپ؛ خرید میوه و سبد حمل باسکول در دفتر گردش سبد منظور نشده است.",
                fontSize - 1, false, TextAlignment.Center, new SolidColorBrush(Color.FromRgb(75, 91, 98))));

            string period = (fromDate.HasValue ? JalaliDate.Format(fromDate.Value) : "ابتدای دوره") + " تا " +
                (toDate.HasValue ? JalaliDate.Format(toDate.Value) : "انتهای دوره");
            document.Blocks.Add(InternalPrintLayout.Paragraph("دورهٔ تاریخ صدور: " + PersianText.Digits(period) +
                " · واحد پول انتخاب‌شده: " + (string.IsNullOrWhiteSpace(currency) ? "همهٔ واحدها" : currency), fontSize - 1));
            document.Blocks.Add(InternalPrintLayout.Paragraph("فیلتر نوع محصول: " + ValueOrAll(productType) +
                " · گرید: " + ValueOrAll(grade) + " · نوع سبد: " + ValueOrAll(packaging), fontSize - 1));

            var summary = InternalPrintLayout.Table(width, .32, .16, .16, .18, .18);
            var header = new TableRow();
            summary.RowGroups[0].Rows.Add(header);
            foreach (string title in new[] { "نوع سبد ثبت‌شده", "فاکتورهای یکتا", "ردیف‌های فروش", "تعداد سبد فروخته‌شده", "وزن خالص محصول (kg)" })
                InternalPrintLayout.Cell(header, title, true, Math.Max(8, fontSize - 1));

            long totalBaskets = 0;
            decimal totalNetWeight = 0m;
            int totalLines = 0;
            foreach (DataRow dataRow in table.Rows)
            {
                var row = new TableRow();
                summary.RowGroups[0].Rows.Add(row);
                string type = Convert.ToString(dataRow["نوع سبد"], CultureInfo.InvariantCulture);
                int invoices = Convert.ToInt32(dataRow["فاکتورهای یکتا"], CultureInfo.InvariantCulture);
                int lines = Convert.ToInt32(dataRow["ردیف‌های فروش"], CultureInfo.InvariantCulture);
                long baskets = Convert.ToInt64(dataRow["تعداد سبد فروخته‌شده"], CultureInfo.InvariantCulture);
                decimal netWeight = Convert.ToDecimal(dataRow["وزن خالص محصول (کیلوگرم)"], CultureInfo.InvariantCulture);
                InternalPrintLayout.Cell(row, type);
                InternalPrintLayout.Cell(row, PersianText.Digits(invoices.ToString(CultureInfo.InvariantCulture)));
                InternalPrintLayout.Cell(row, PersianText.Digits(lines.ToString(CultureInfo.InvariantCulture)));
                InternalPrintLayout.Cell(row, PersianText.Digits(baskets.ToString(CultureInfo.InvariantCulture)));
                InternalPrintLayout.Cell(row, InternalPrintLayout.Weight(netWeight));
                totalBaskets = checked(totalBaskets + baskets);
                totalLines = checked(totalLines + lines);
                totalNetWeight += netWeight;
            }
            if (table.Rows.Count == 0)
            {
                var empty = new TableRow();
                summary.RowGroups[0].Rows.Add(empty);
                InternalPrintLayout.Cell(empty, "در محدوده و فیلتر انتخاب‌شده فروش قطعی ثبت نشده است.", false, fontSize - 1, 5);
            }
            else
            {
                var totals = new TableRow();
                summary.RowGroups[0].Rows.Add(totals);
                InternalPrintLayout.Cell(totals, "مجموع انواع سبد", true);
                InternalPrintLayout.Cell(totals, "—", true);
                InternalPrintLayout.Cell(totals, PersianText.Digits(totalLines.ToString(CultureInfo.InvariantCulture)), true);
                InternalPrintLayout.Cell(totals, PersianText.Digits(totalBaskets.ToString(CultureInfo.InvariantCulture)), true);
                InternalPrintLayout.Cell(totals, InternalPrintLayout.Weight(totalNetWeight), true);
            }
            summary.Margin = new Thickness(0, 8, 0, 6);
            document.Blocks.Add(summary);
            document.Blocks.Add(InternalPrintLayout.Paragraph(
                "نوع سبد از نام بسته‌بندی ثبت‌شده در ردیف فاکتور خوانده می‌شود؛ نوع خالی با عنوان «ثبت‌نشده» می‌آید و از نام میوه حدس زده نمی‌شود. تعداد سبد، تعداد ثبت‌شده در ردیف‌های فروش است و واحدهای پول در این خلاصه با یکدیگر جمع نشده‌اند.",
                fontSize - 1, false, TextAlignment.Justify, new SolidColorBrush(Color.FromRgb(75, 91, 98))));
            document.Blocks.Add(InternalPrintLayout.Paragraph("زمان چاپ (تهران): " + PrintLayout.Stamp(DateTimeOffset.UtcNow), fontSize - 2, false, TextAlignment.Center));
            return document;
        }

        private static string ValueOrAll(string value) => string.IsNullOrWhiteSpace(value) || value.StartsWith("همهٔ ", StringComparison.Ordinal)
            ? "همه" : value;
    }
}
