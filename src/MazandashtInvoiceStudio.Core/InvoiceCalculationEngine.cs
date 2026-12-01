using System;
using System.Collections.Generic;
using System.Linq;

namespace MazandashtInvoiceStudio.Core
{
    public enum WeightRoundingDirection
    {
        Nearest = 0,
        Up = 1,
        Down = 2
    }

    public sealed class InvoiceLineCalculationInput
    {
        public bool IncludeDecimals {get;set;}=true;
        public decimal GrossWeightKg { get; set; }
        public int BasketCount { get; set; }
        public decimal TarePerBasketKg { get; set; }
        public decimal LossPercent { get; set; }
        public decimal? AbsoluteLossKg { get; set; }
        public decimal UnitPrice { get; set; }
    }

    public sealed class InvoiceLineCalculationResult
    {
        public decimal GrossWeightKg { get; internal set; }
        public decimal BasketTareTotalKg { get; internal set; }
        public decimal WeightBeforeLossKg { get; internal set; }
        public decimal LossWeightKg { get; internal set; }
        public decimal RawNetWeightKg { get; internal set; }
        public decimal BillableNetWeightKg { get; internal set; }
        public decimal UnitPrice { get; internal set; }
        public decimal Amount { get; internal set; }
    }

    public sealed class InvoiceTotals
    {
        public decimal Subtotal { get; internal set; }
        public decimal DiscountAmount { get; internal set; }
        public decimal ExtraCost { get; internal set; }
        public decimal Total { get; internal set; }
        public decimal Paid { get; internal set; }
        public decimal Balance { get; internal set; }
        public decimal NetWeightKg { get; internal set; }
    }

    public static class InvoiceCalculationEngine
    {
        public static IReadOnlyList<string> ValidateLine(InvoiceLineCalculationInput input, decimal roundingStepKg)
        {
            var errors = new List<string>();
            if (input == null)
            {
                errors.Add("اطلاعات ردیف وارد نشده است.");
                return errors;
            }

            if (input.GrossWeightKg < 0m) errors.Add("وزن باسکول نمی‌تواند منفی باشد.");
            if (input.BasketCount < 0) errors.Add("تعداد سبد نمی‌تواند منفی باشد.");
            if (input.TarePerBasketKg < 0m) errors.Add("وزن هر سبد نمی‌تواند منفی باشد.");
            if (input.LossPercent < 0m || input.LossPercent > 100m) errors.Add("درصد افت باید بین صفر تا صد باشد.");
            if (input.UnitPrice < 0m) errors.Add("فی نمی‌تواند منفی باشد.");
            if (roundingStepKg < 0m) errors.Add("گام گرد کردن نمی‌تواند منفی باشد.");
            try {if(input.AbsoluteLossKg.HasValue && (input.AbsoluteLossKg.Value<0 || input.AbsoluteLossKg.Value>Math.Max(0m,input.GrossWeightKg-input.BasketCount*input.TarePerBasketKg)))errors.Add("وزن افت باید بین صفر و وزن پس از کسر سبد باشد.");}
            catch(OverflowException){errors.Add("وزن یا تعداد از محدوده محاسباتی مجاز بیشتر است.");}
            return errors;
        }

        public static InvoiceLineCalculationResult Calculate(
            InvoiceLineCalculationInput input,
            decimal roundingStepKg,
            WeightRoundingDirection roundingDirection)
        {
            var errors = ValidateLine(input, roundingStepKg);
            if (errors.Count > 0)
                throw new ArgumentException(string.Join(" ", errors), nameof(input));

            decimal basketTare = checked(input.BasketCount * input.TarePerBasketKg);
            decimal beforeLoss = Math.Max(0m, input.GrossWeightKg - basketTare);
            decimal lossWeight = input.AbsoluteLossKg ?? checked(beforeLoss * input.LossPercent / 100m);
            decimal rawNet = Math.Max(0m, beforeLoss - lossWeight);
            decimal billableNet = ApplyRounding(rawNet, roundingStepKg, roundingDirection);
            if(!input.IncludeDecimals)billableNet=decimal.Truncate(billableNet);
            decimal effectivePrice=input.IncludeDecimals?input.UnitPrice:decimal.Truncate(input.UnitPrice);
            decimal amount = checked(billableNet * effectivePrice);

            return new InvoiceLineCalculationResult
            {
                GrossWeightKg = input.GrossWeightKg,
                BasketTareTotalKg = basketTare,
                WeightBeforeLossKg = beforeLoss,
                LossWeightKg = lossWeight,
                RawNetWeightKg = rawNet,
                BillableNetWeightKg = billableNet,
                UnitPrice = effectivePrice,
                Amount = amount
            };
        }

        public static decimal ApplyRounding(decimal value, decimal step, WeightRoundingDirection direction)
        {
            if (!Enum.IsDefined(typeof(WeightRoundingDirection),direction)) throw new ArgumentOutOfRangeException(nameof(direction));
            if (value < 0m) throw new ArgumentOutOfRangeException(nameof(value));
            if (step < 0m) throw new ArgumentOutOfRangeException(nameof(step));
            if (step == 0m || value == 0m) return value;

            decimal units = value / step;
            decimal roundedUnits;
            switch (direction)
            {
                case WeightRoundingDirection.Up:
                    roundedUnits = Math.Ceiling(units);
                    break;
                case WeightRoundingDirection.Down:
                    roundedUnits = Math.Floor(units);
                    break;
                case WeightRoundingDirection.Nearest:
                    roundedUnits = Math.Round(units, 0, MidpointRounding.AwayFromZero);
                    break;
                default:
                    throw new ArgumentOutOfRangeException(nameof(direction));
            }

            return checked(roundedUnits * step);
        }

        public static InvoiceTotals CalculateTotals(
            IEnumerable<InvoiceLineCalculationResult> lines,
            decimal discountAmount,
            decimal extraCost,
            IEnumerable<decimal> paymentAmounts)
        {
            var lineList = (lines ?? Enumerable.Empty<InvoiceLineCalculationResult>()).ToList();
            var payments = (paymentAmounts ?? Enumerable.Empty<decimal>()).ToList();

            if (discountAmount < 0m) throw new ArgumentOutOfRangeException(nameof(discountAmount));
            if (extraCost < 0m) throw new ArgumentOutOfRangeException(nameof(extraCost));
            if (payments.Any(x => x < 0m)) throw new ArgumentException("مبلغ پرداخت نمی‌تواند منفی باشد.", nameof(paymentAmounts));
            if (lineList.Any(x => x == null)) throw new ArgumentException("ردیف محاسباتی نامعتبر است.", nameof(lines));

            decimal subtotal = lineList.Sum(x => x.Amount);
            decimal netWeight = lineList.Sum(x => x.BillableNetWeightKg);
            if (discountAmount > subtotal + extraCost)
                throw new ArgumentOutOfRangeException(nameof(discountAmount), "تخفیف از مبلغ قابل پرداخت بیشتر است.");

            decimal total = Math.Max(0m, checked(subtotal - discountAmount + extraCost));
            decimal paid = payments.Sum();
            return new InvoiceTotals
            {
                Subtotal = subtotal,
                DiscountAmount = discountAmount,
                ExtraCost = extraCost,
                Total = total,
                Paid = paid,
                Balance = total - paid,
                NetWeightKg = netWeight
            };
        }
    }

    public static class LocalizedNumberParser
    {
        public static bool TryParseDecimal(string text, out decimal value)
        {
            value = 0m;
            if (string.IsNullOrWhiteSpace(text)) return false;

            var chars = text.Trim().ToCharArray();
            for (int i = 0; i < chars.Length; i++)
            {
                if (chars[i] >= '\u06F0' && chars[i] <= '\u06F9')
                    chars[i] = (char)('0' + chars[i] - '\u06F0');
                else if (chars[i] >= '\u0660' && chars[i] <= '\u0669')
                    chars[i] = (char)('0' + chars[i] - '\u0660');
            }

            var normalized = new string(chars)
                .Replace("٫", ".")
                .Replace("٬", "")
                .Replace(",", "")
                .Replace(" ", "")
                .Replace("\u00A0", "");

            return decimal.TryParse(
                normalized,
                System.Globalization.NumberStyles.AllowLeadingSign | System.Globalization.NumberStyles.AllowDecimalPoint,
                System.Globalization.CultureInfo.InvariantCulture,
                out value);
        }
    }
}

