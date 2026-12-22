using System;
using System.Collections.Generic;
using System.Linq;
using MazandashtInvoiceStudio.Core;
using MazandashtInvoiceStudio.Models;

namespace MazandashtInvoiceStudio.Services
{
    /// <summary>
    /// Resolves the transport basket independently from the fruit/product name and applies
    /// its tare to the invoice line. No basket-ledger transaction is created here.
    /// </summary>
    internal static class WeighbridgeInvoiceProductResolver
    {
        internal static void ApplyToLine(InvoiceLine line, WeighbridgeLedgerRecord record,
            IEnumerable<CatalogProduct> catalogProducts, IEnumerable<Basket> catalogBaskets,
            decimal roundingUnit, string roundingDirection, bool calculateDecimals)
        {
            if (line == null) throw new ArgumentNullException(nameof(line));
            if (record == null) throw new ArgumentNullException(nameof(record));

            if (!LocalizedNumberParser.TryParseDecimal(record.BasketCount, out decimal count) || count < 0m ||
                count != decimal.Truncate(count) || count > int.MaxValue)
                throw new InvalidOperationException("تعداد سبد این ردیف عدد صحیح معتبر نیست؛ پیوند انجام نشد.");
            if (!LocalizedNumberParser.TryParseDecimal(record.GrossWeight, out decimal gross) || gross <= 0m)
                throw new InvalidOperationException("وزن دقیق این ردیف معتبر نیست؛ پیوند انجام نشد.");

            bool hasManualTare = !string.IsNullOrWhiteSpace(record.ManualTareKg);
            decimal manualTare = 0m;
            if (hasManualTare && (!LocalizedNumberParser.TryParseDecimal(record.ManualTareKg, out manualTare) || manualTare < 0m))
                throw new InvalidOperationException("تارهٔ دستی هر سبد باید صفر یا عددی مثبت باشد؛ پیوند انجام نشد.");

            string productName = (record.ProductDisplay ?? "").Trim();
            string basketType = (record.BasketTypeDisplay ?? "").Trim();
            string productGroup = (record.ProductGroupDisplay ?? "").Trim();
            List<CatalogProduct> candidates = (catalogProducts ?? Enumerable.Empty<CatalogProduct>())
                .Where(item => item != null && string.Equals(item.Name, productName, StringComparison.Ordinal))
                .ToList();
            if (productGroup.Length > 0)
            {
                List<CatalogProduct> groupMatches = candidates.Where(item =>
                    string.Equals(item.CargoName, productGroup, StringComparison.Ordinal)).ToList();
                if (groupMatches.Count > 0) candidates = groupMatches;
            }

            CatalogProduct product = null;
            if (basketType.Length > 0)
                product = candidates.FirstOrDefault(item => string.Equals(item.BasketName, basketType, StringComparison.Ordinal));
            if (product == null && candidates.Select(item => item.BasketId).Distinct().Count() == 1)
                product = candidates.FirstOrDefault();
            if (product == null && basketType.Length == 0 && candidates.Count == 1)
                product = candidates[0];

            List<Basket> baskets = (catalogBaskets ?? Enumerable.Empty<Basket>()).Where(item => item != null).ToList();
            Basket basket = basketType.Length > 0
                ? baskets.FirstOrDefault(item => string.Equals(item.Name, basketType, StringComparison.Ordinal))
                : product == null ? null : baskets.FirstOrDefault(item => item.Id == product.BasketId);

            bool productBasketMatches = product != null &&
                (basketType.Length == 0 || string.Equals(product.BasketName, basketType, StringComparison.Ordinal));
            bool hasCatalogTare = basket != null || productBasketMatches;
            if (count > 0m && !hasManualTare && !hasCatalogTare)
                throw new InvalidOperationException("برای کسر وزن سبد، نوع سبدِ شناخته‌شده یا تارهٔ دستی هر سبد را مشخص کنید؛ وزن بدون تاره پیوند نخورد.");

            if (line.CargoId.HasValue && (product == null || line.CargoId.Value != product.CargoId))
                line.GradeSnapshot = "";
            line.ProductName = productName;
            line.CargoId = product == null ? (int?)null : product.CargoId;
            line.CargoNameSnapshot = product == null ? "" : product.CargoName;
            line.BasketId = basket != null ? (int?)basket.Id : productBasketMatches ? (int?)product.BasketId : null;
            line.BasketName = basketType.Length > 0 ? basketType : basket?.Name ?? product?.BasketName ?? "";
            line.BasketCount = decimal.ToInt32(count);
            line.GrossWeight = gross;
            line.TarePerBasket = hasManualTare ? manualTare : basket?.TareKg ?? product?.TareKg ?? 0m;
            line.LossPercent = product == null ? 0m : product.LossPercent;
            line.Price = product == null ? 0m : product.Price;
            line.SetRounding(roundingUnit, roundingDirection, calculateDecimals);
        }
    }
}
