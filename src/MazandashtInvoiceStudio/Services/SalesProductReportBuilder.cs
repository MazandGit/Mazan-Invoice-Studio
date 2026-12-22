using System;
using System.Data;
using System.Globalization;
using System.Linq;

namespace MazandashtInvoiceStudio.Services
{
    internal sealed class OperationalProductLine
    {
        internal string InvoiceUid;
        internal string WeighbridgeRecordId;
        internal string ProductName;
        internal string ProductTypeName;
        internal string GradeSnapshot;
        internal string PackagingName;
        internal int BasketCount;
        internal decimal GrossWeightKg;
        internal decimal BasketTareTotalKg;
        internal decimal WeightBeforeLossKg;
        internal decimal LossWeightKg;
        internal decimal LossPercent;
        internal decimal RawNetWeightKg;
        internal decimal NetWeightKg;
        internal decimal UnitPrice;
        internal decimal Amount;
    }

    /// <summary>Builds sales-only product aggregates from immutable invoice-line snapshots.</summary>
    internal static class SalesProductReportBuilder
    {
        internal const string Unrecorded = "ثبت‌نشده";

        internal static DataTable BuildTable(OperationalSnapshot snapshot, DateTime? fromDate = null,
            DateTime? toDate = null, string currency = "همهٔ واحدها")
        {
            if (snapshot == null) throw new ArgumentNullException(nameof(snapshot));
            if (fromDate.HasValue && toDate.HasValue && fromDate.Value.Date > toDate.Value.Date)
                throw new ArgumentException("تاریخ آغاز بعد از پایان است.");

            var invoices = snapshot.Invoices
                .Where(invoice => !string.IsNullOrWhiteSpace(invoice.Uid))
                .GroupBy(invoice => invoice.Uid, StringComparer.Ordinal)
                .ToDictionary(group => group.Key, group => group.First(), StringComparer.Ordinal);

            var selectedLines = snapshot.ProductLines
                .Where(line => line != null && invoices.ContainsKey(line.InvoiceUid))
                .Select(line => new { Line = line, Invoice = invoices[line.InvoiceUid] })
                .Where(item => IsIssued(item.Invoice.Status) && item.Invoice.Options != null &&
                    !item.Invoice.Options.KindUnconfirmed && item.Invoice.Options.Kind == "sale")
                .Where(item => !fromDate.HasValue || item.Invoice.IssueDate.Date >= fromDate.Value.Date)
                .Where(item => !toDate.HasValue || item.Invoice.IssueDate.Date <= toDate.Value.Date)
                .Where(item => string.IsNullOrWhiteSpace(currency) || currency == "همهٔ واحدها" ||
                    string.Equals(string.IsNullOrWhiteSpace(item.Invoice.Options.Currency) ? "نامشخص" : item.Invoice.Options.Currency.Trim(),
                        currency, StringComparison.Ordinal))
                .Select(item => new
                {
                    item.Line,
                    Currency = string.IsNullOrWhiteSpace(item.Invoice.Options.Currency) ? "نامشخص" : item.Invoice.Options.Currency.Trim(),
                    ProductType = DisplayValue(item.Line.ProductTypeName),
                    Grade = DisplayValue(item.Line.GradeSnapshot),
                    Packaging = DisplayValue(item.Line.PackagingName),
                    ProductName = DisplayValue(item.Line.ProductName)
                })
                .ToList();

            var groups = selectedLines.GroupBy(item => new
            {
                item.ProductType,
                item.Grade,
                item.Packaging,
                item.Currency
            }).Select(group => new
            {
                group.Key.ProductType,
                group.Key.Grade,
                group.Key.Packaging,
                group.Key.Currency,
                ProductNames = group.Select(item => item.ProductName).Distinct(StringComparer.Ordinal)
                    .OrderBy(name => name, StringComparer.CurrentCulture).ToArray(),
                InvoiceCount = group.Select(item => item.Line.InvoiceUid).Distinct(StringComparer.Ordinal).Count(),
                LineCount = group.Count(),
                BasketCount = group.Sum(item => (long)item.Line.BasketCount),
                GrossWeight = group.Sum(item => item.Line.GrossWeightKg),
                WeightBeforeLoss = group.Sum(item => item.Line.WeightBeforeLossKg),
                LossWeight = group.Sum(item => item.Line.LossWeightKg),
                NetWeight = group.Sum(item => item.Line.NetWeightKg),
                WeightedPrice = group.Sum(item => item.Line.UnitPrice * item.Line.NetWeightKg),
                Amount = group.Sum(item => item.Line.Amount)
            }).OrderByDescending(group => group.Amount)
              .ThenBy(group => group.ProductType, StringComparer.CurrentCulture)
              .ThenBy(group => group.Grade, StringComparer.CurrentCulture)
              .ThenBy(group => group.Packaging, StringComparer.CurrentCulture)
              .ThenBy(group => group.Currency, StringComparer.CurrentCulture)
              .ToArray();

            var table = new DataTable();
            table.Columns.Add("نوع محصول / بار");
            table.Columns.Add("نام‌های ثبت‌شده");
            table.Columns.Add("گرید / درجه");
            table.Columns.Add("بسته‌بندی");
            table.Columns.Add("واحد پول");
            table.Columns.Add("فاکتورهای یکتا", typeof(int));
            table.Columns.Add("ردیف‌های فروش", typeof(int));
            table.Columns.Add("تعداد سبد", typeof(long));
            table.Columns.Add("وزن ناخالص ثبت‌شده (کیلوگرم)", typeof(decimal));
            table.Columns.Add("وزن پیش از افت (کیلوگرم)", typeof(decimal));
            table.Columns.Add("افت ثبت‌شده (کیلوگرم)", typeof(decimal));
            table.Columns.Add("وزن خالص قابل فروش (کیلوگرم)", typeof(decimal));
            table.Columns.Add("میانگین فی ثبت‌شده (وزنی)", typeof(decimal));
            table.Columns.Add("مبلغ فروش اقلام (بدون تخصیص تخفیف/هزینهٔ فاکتور)", typeof(decimal));

            foreach (var group in groups)
            {
                object averagePrice = group.NetWeight == 0m
                    ? (object)DBNull.Value
                    : group.WeightedPrice / group.NetWeight;
                table.Rows.Add(group.ProductType, ProductNamesLabel(group.ProductNames), group.Grade, group.Packaging,
                    group.Currency, group.InvoiceCount, group.LineCount, group.BasketCount, group.GrossWeight,
                    group.WeightBeforeLoss, group.LossWeight, group.NetWeight, averagePrice, group.Amount);
            }
            return table;
        }

        internal static DataTable BuildBasketConsumptionTable(OperationalSnapshot snapshot, DateTime? fromDate = null,
            DateTime? toDate = null, string currency = "همهٔ واحدها", string productType = "همهٔ انواع محصول",
            string grade = "همهٔ گریدها", string packaging = "همهٔ بسته‌بندی‌ها")
        {
            if (snapshot == null) throw new ArgumentNullException(nameof(snapshot));
            if (fromDate.HasValue && toDate.HasValue && fromDate.Value.Date > toDate.Value.Date)
                throw new ArgumentException("تاریخ آغاز بعد از پایان است.");

            var invoices = snapshot.Invoices
                .Where(invoice => !string.IsNullOrWhiteSpace(invoice.Uid))
                .GroupBy(invoice => invoice.Uid, StringComparer.Ordinal)
                .ToDictionary(group => group.Key, group => group.First(), StringComparer.Ordinal);
            var selectedLines = snapshot.ProductLines
                .Where(line => line != null && invoices.ContainsKey(line.InvoiceUid))
                .Select(line => new { Line = line, Invoice = invoices[line.InvoiceUid] })
                .Where(item => IsIssued(item.Invoice.Status) && item.Invoice.Options != null &&
                    !item.Invoice.Options.KindUnconfirmed && item.Invoice.Options.Kind == "sale")
                .Where(item => !fromDate.HasValue || item.Invoice.IssueDate.Date >= fromDate.Value.Date)
                .Where(item => !toDate.HasValue || item.Invoice.IssueDate.Date <= toDate.Value.Date)
                .Where(item => string.IsNullOrWhiteSpace(currency) || currency == "همهٔ واحدها" ||
                    string.Equals(string.IsNullOrWhiteSpace(item.Invoice.Options.Currency) ? "نامشخص" : item.Invoice.Options.Currency.Trim(),
                        currency, StringComparison.Ordinal))
                .Select(item => new
                {
                    item.Line,
                    ProductType = DisplayValue(item.Line.ProductTypeName),
                    Grade = DisplayValue(item.Line.GradeSnapshot),
                    BasketType = DisplayValue(item.Line.PackagingName)
                })
                .Where(item => string.IsNullOrWhiteSpace(productType) || productType == "همهٔ انواع محصول" || item.ProductType == productType)
                .Where(item => string.IsNullOrWhiteSpace(grade) || grade == "همهٔ گریدها" || item.Grade == grade)
                .Where(item => string.IsNullOrWhiteSpace(packaging) || packaging == "همهٔ بسته‌بندی‌ها" || item.BasketType == packaging)
                .ToList();

            var table = new DataTable();
            table.Columns.Add("نوع سبد");
            table.Columns.Add("فاکتورهای یکتا", typeof(int));
            table.Columns.Add("ردیف‌های فروش", typeof(int));
            table.Columns.Add("تعداد سبد فروخته‌شده", typeof(long));
            table.Columns.Add("وزن خالص محصول (کیلوگرم)", typeof(decimal));
            foreach (var group in selectedLines.GroupBy(item => item.BasketType, StringComparer.Ordinal)
                .OrderBy(group => group.Key, StringComparer.CurrentCulture))
            {
                table.Rows.Add(group.Key,
                    group.Select(item => item.Line.InvoiceUid).Distinct(StringComparer.Ordinal).Count(),
                    group.Count(), group.Sum(item => (long)item.Line.BasketCount),
                    group.Sum(item => item.Line.NetWeightKg));
            }
            return table;
        }

        private static bool IsIssued(string status) =>
            string.Equals(status, "صادرشده", StringComparison.Ordinal) ||
            string.Equals(status, "ارسال‌شده برای چاپ", StringComparison.Ordinal);

        private static string DisplayValue(string value) => string.IsNullOrWhiteSpace(value) ? Unrecorded : value.Trim();

        private static string ProductNamesLabel(string[] names)
        {
            if (names == null || names.Length == 0) return Unrecorded;
            const int maximumNames = 5;
            string label = string.Join("، ", names.Take(maximumNames));
            return names.Length > maximumNames
                ? label + "، … (" + names.Length.ToString(CultureInfo.InvariantCulture) + " نام)"
                : label;
        }
    }
}
