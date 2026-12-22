using System;
using System.Data;
using System.Linq;
using MazandashtInvoiceStudio.Models;

namespace MazandashtInvoiceStudio.Services
{
    internal static class SalesProductReportSmoke
    {
        internal static void Run()
        {
            var snapshot = new OperationalSnapshot();
            AddInvoice(snapshot, "SALE-1", "صادرشده", "sale", false, "تومان", new DateTime(2026, 4, 12));
            AddLine(snapshot, "SALE-1", "پرتقال تامسون ممتاز", "پرتقال", "درجه یک", "سبد آبی", 2, 12m, 10m, 100m, 1000m);
            AddInvoice(snapshot, "SALE-2", "ارسال‌شده برای چاپ", "sale", false, "تومان", new DateTime(2026, 4, 12));
            AddLine(snapshot, "SALE-2", "تامسون دست‌چین", "پرتقال", "درجه یک", "سبد آبی", 3, 23m, 20m, 200m, 4000m);
            AddInvoice(snapshot, "SALE-3", "صادرشده", "sale", false, "ریال", new DateTime(2026, 4, 13));
            AddLine(snapshot, "SALE-3", "نام دلخواه", "", "", "", 1, 5m, 4m, 50m, 200m);
            AddInvoice(snapshot, "SALE-4", "صادرشده", "sale", false, "تومان", new DateTime(2026, 4, 12));
            AddLine(snapshot, "SALE-4", "تامسون با درجهٔ دیگر", "پرتقال", "درجه دو", "سبد سبز", 1, 8m, 6m, 300m, 1800m);
            AddInvoice(snapshot, "DRAFT-1", "پیش‌نویس", "sale", false, "تومان", new DateTime(2026, 4, 12));
            AddLine(snapshot, "DRAFT-1", "پرتقال تامسون ممتاز", "پرتقال", "درجه یک", "سبد آبی", 99, 99m, 90m, 999m, 89910m);
            AddInvoice(snapshot, "PURCHASE-1", "صادرشده", "purchase", false, "تومان", new DateTime(2026, 4, 12));
            AddLine(snapshot, "PURCHASE-1", "پرتقال تامسون ممتاز", "پرتقال", "درجه یک", "سبد آبی", 50, 500m, 450m, 100m, 45000m);
            AddInvoice(snapshot, "UNKNOWN-1", "صادرشده", "sale", true, "تومان", new DateTime(2026, 4, 12));
            AddLine(snapshot, "UNKNOWN-1", "نامشخص", "پرتقال", "درجه یک", "سبد آبی", 10, 100m, 90m, 100m, 9000m);

            DataTable all = SalesProductReportBuilder.BuildTable(snapshot);
            Assert(all.Rows.Count == 3, "Only issued sales should produce combinations; different grades and packaging must remain distinct, while purchase/draft/unknown-kind rows are excluded.");
            DataRow otherGrade = all.Rows.Cast<DataRow>().Single(row => Convert.ToString(row["گرید / درجه"]) == "درجه دو");
            Assert(Convert.ToString(otherGrade["نوع محصول / بار"]) == "پرتقال" && Convert.ToString(otherGrade["بسته‌بندی"]) == "سبد سبز",
                "A second grade or package was merged into another product combination.");
            DataRow graded = all.Rows.Cast<DataRow>().Single(row => Convert.ToString(row["گرید / درجه"]) == "درجه یک");
            Assert(Convert.ToString(graded["نوع محصول / بار"]) == "پرتقال" && Convert.ToString(graded["بسته‌بندی"]) == "سبد آبی",
                "Product type, explicit grade and packaging snapshots were not grouped independently.");
            Assert((int)graded["فاکتورهای یکتا"] == 2 && (int)graded["ردیف‌های فروش"] == 2 && (long)graded["تعداد سبد"] == 5,
                "Invoice, line or basket counts were aggregated incorrectly.");
            Assert((decimal)graded["وزن ناخالص ثبت‌شده (کیلوگرم)"] == 35m && (decimal)graded["وزن پیش از افت (کیلوگرم)"] == 35m &&
                (decimal)graded["افت ثبت‌شده (کیلوگرم)"] == 5m && (decimal)graded["وزن خالص قابل فروش (کیلوگرم)"] == 30m,
                "Gross, pre-loss, loss or billable net weight was aggregated incorrectly.");
            Assert((decimal)graded["مبلغ فروش اقلام (بدون تخصیص تخفیف/هزینهٔ فاکتور)"] == 5000m,
                "Line-item sales amount was incorrect or mixed with invoice-level adjustments.");
            decimal averagePrice = (decimal)graded["میانگین فی ثبت‌شده (وزنی)"];
            Assert(Math.Abs(averagePrice - (5000m / 30m)) < 0.000001m,
                "The recorded per-unit selling price was not weighted by billable net weight.");
            Assert(Convert.ToString(graded["نام‌های ثبت‌شده"]).Contains("پرتقال تامسون ممتاز") &&
                Convert.ToString(graded["نام‌های ثبت‌شده"]).Contains("تامسون دست‌چین"),
                "Distinct display names should be retained as a readable group detail.");

            DataTable basketConsumption = SalesProductReportBuilder.BuildBasketConsumptionTable(snapshot);
            DataRow blueBasket = basketConsumption.Rows.Cast<DataRow>().Single(row => Convert.ToString(row["نوع سبد"]) == "سبد آبی");
            Assert((int)blueBasket["فاکتورهای یکتا"] == 2 && (int)blueBasket["ردیف‌های فروش"] == 2 &&
                (long)blueBasket["تعداد سبد فروخته‌شده"] == 5 && (decimal)blueBasket["وزن خالص محصول (کیلوگرم)"] == 30m,
                "Sales basket consumption was not grouped by the saved basket type or included non-issued/non-sale records.");
            DataTable filteredBaskets = SalesProductReportBuilder.BuildBasketConsumptionTable(snapshot,
                new DateTime(2026, 4, 12), new DateTime(2026, 4, 12), "تومان", "پرتقال", "درجه یک", "سبد آبی");
            Assert(filteredBaskets.Rows.Count == 1 && (long)filteredBaskets.Rows[0]["تعداد سبد فروخته‌شده"] == 5,
                "Date, currency, product-type, grade and basket-type filters did not match the detailed sales report.");
            DataRow unrecordedBaskets = basketConsumption.Rows.Cast<DataRow>().Single(row => Convert.ToString(row["نوع سبد"]) == SalesProductReportBuilder.Unrecorded);
            Assert((long)unrecordedBaskets["تعداد سبد فروخته‌شده"] == 1,
                "Blank basket type must remain visible as unrecorded rather than be inferred.");

            DataRow unrecorded = all.Rows.Cast<DataRow>().Single(row => Convert.ToString(row["واحد پول"]) == "ریال");
            Assert(Convert.ToString(unrecorded["نوع محصول / بار"]) == SalesProductReportBuilder.Unrecorded &&
                Convert.ToString(unrecorded["گرید / درجه"]) == SalesProductReportBuilder.Unrecorded &&
                Convert.ToString(unrecorded["بسته‌بندی"]) == SalesProductReportBuilder.Unrecorded,
                "Blank classification must be reported as unrecorded rather than inferred from the product name.");

            DataTable dateCurrency = SalesProductReportBuilder.BuildTable(snapshot, new DateTime(2026, 4, 12),
                new DateTime(2026, 4, 12), "تومان");
            Assert(dateCurrency.Rows.Count == 2 && new System.Collections.Generic.HashSet<string>(
                    dateCurrency.Rows.Cast<DataRow>().Select(row => Convert.ToString(row["گرید / درجه"])), StringComparer.Ordinal)
                    .SetEquals(new[] { "درجه یک", "درجه دو" }),
                "Date and currency filters did not select only matching confirmed sales while preserving grade combinations.");
            bool reversedRangeRejected = false;
            try { SalesProductReportBuilder.BuildTable(snapshot, new DateTime(2026, 4, 14), new DateTime(2026, 4, 12)); }
            catch (ArgumentException) { reversedRangeRejected = true; }
            Assert(reversedRangeRejected, "A reversed reporting date range should be rejected.");
        }

        private static void AddInvoice(OperationalSnapshot snapshot, string uid, string status, string kind,
            bool kindUnconfirmed, string currency, DateTime issueDate)
        {
            var invoice = new Invoice { Uid = uid, InvoiceNumber = uid, IssueDate = issueDate, Status = status };
            invoice.Options.Kind = kind;
            invoice.Options.KindUnconfirmed = kindUnconfirmed;
            invoice.Options.Currency = currency;
            snapshot.Invoices.Add(invoice);
        }

        private static void AddLine(OperationalSnapshot snapshot, string uid, string name, string productType,
            string grade, string packaging, int baskets, decimal gross, decimal net, decimal unitPrice, decimal amount)
        {
            snapshot.ProductLines.Add(new OperationalProductLine
            {
                InvoiceUid = uid,
                ProductName = name,
                ProductTypeName = productType,
                GradeSnapshot = grade,
                PackagingName = packaging,
                BasketCount = baskets,
                GrossWeightKg = gross,
                WeightBeforeLossKg = gross,
                LossWeightKg = gross - net,
                NetWeightKg = net,
                UnitPrice = unitPrice,
                Amount = amount
            });
        }

        private static void Assert(bool condition, string message)
        {
            if (!condition) throw new InvalidOperationException(message);
        }
    }
}
