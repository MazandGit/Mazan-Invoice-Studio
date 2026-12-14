using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Text;
using System.Text.RegularExpressions;

namespace MazandashtInvoiceStudio.Core
{
    /// <summary>A comparable invoice or settlement category: grade, packaging and unit price.</summary>
    public sealed class SettlementWeightLine
    {
        public string Grade { get; set; }
        public string Packaging { get; set; }
        public decimal Price { get; set; }
        public decimal Quantity { get; set; }
        public decimal WeightKg { get; set; }
    }

    public sealed class SettlementComparisonLine
    {
        public string Grade { get; internal set; }
        public string Packaging { get; internal set; }
        public decimal Price { get; internal set; }
        public decimal InvoiceQuantity { get; internal set; }
        public decimal InvoiceWeightKg { get; internal set; }
        public decimal SettlementQuantity { get; internal set; }
        public decimal SettlementWeightKg { get; internal set; }
        public decimal QuantityDifference => SettlementQuantity - InvoiceQuantity;
        public decimal WeightDifferenceKg => SettlementWeightKg - InvoiceWeightKg;
        public string Caption => (Grade ?? "") + " · " + (Packaging ?? "") + " · " + Price.ToString("0.############################", CultureInfo.InvariantCulture);
    }

    public sealed class SettlementPriceBoundary
    {
        public decimal Price { get; internal set; }
        public decimal AssignedAtOrBelowKg { get; internal set; }
        public decimal CheaperGradeCapacityKg { get; internal set; }
        public decimal ExcessKg => Math.Max(0m, AssignedAtOrBelowKg - CheaperGradeCapacityKg);
        public bool IsOverCapacity => AssignedAtOrBelowKg > CheaperGradeCapacityKg;
    }

    public sealed class SettlementReconciliationResult
    {
        public IReadOnlyList<SettlementComparisonLine> Lines { get; internal set; }
        public IReadOnlyList<SettlementPriceBoundary> PriceBoundaries { get; internal set; }
        public bool HasInvoicePriceCapacity { get; internal set; }
        public decimal InvoiceWeightKg { get; internal set; }
        public decimal SettlementWeightKg { get; internal set; }
        public decimal TotalWeightDifferenceKg => SettlementWeightKg - InvoiceWeightKg;
        public decimal? FallbackCapacityKg { get; internal set; }
        public decimal FallbackExcessKg => FallbackCapacityKg.HasValue
            ? Math.Max(0m, SettlementWeightKg - FallbackCapacityKg.Value)
            : 0m;
        public bool ExceedsFallbackCapacity => FallbackCapacityKg.HasValue && SettlementWeightKg > FallbackCapacityKg.Value;
        public bool HasPriceBoundaryExcess => PriceBoundaries.Any(boundary => boundary.IsOverCapacity);
    }

    /// <summary>
    /// Compares invoice and settlement rows by category and applies the cumulative cheap-grade
    /// capacity rule. Under-classification is flagged; moving goods into higher-priced categories
    /// is permitted as long as cumulative weight never exceeds the corresponding capacity.
    /// </summary>
    public static class SettlementReconciliation
    {
        private sealed class Totals
        {
            internal decimal Quantity;
            internal decimal Weight;
        }

        private sealed class CategoryKey : IEquatable<CategoryKey>
        {
            internal string Grade;
            internal string Packaging;
            internal decimal Price;

            public bool Equals(CategoryKey other) => other != null &&
                string.Equals(Grade, other.Grade, StringComparison.Ordinal) &&
                string.Equals(Packaging, other.Packaging, StringComparison.Ordinal) && Price == other.Price;
            public override bool Equals(object obj) => Equals(obj as CategoryKey);
            public override int GetHashCode()
            {
                unchecked
                {
                    int hash = StringComparer.Ordinal.GetHashCode(Grade ?? "");
                    hash = hash * 397 ^ StringComparer.Ordinal.GetHashCode(Packaging ?? "");
                    return hash * 397 ^ Price.GetHashCode();
                }
            }
        }

        public static SettlementReconciliationResult Analyze(IEnumerable<SettlementWeightLine> invoiceLines,
            IEnumerable<SettlementWeightLine> settlementLines, decimal? fallbackCapacityKg = null)
        {
            List<SettlementWeightLine> invoice = Normalize(invoiceLines, "invoiceLines");
            List<SettlementWeightLine> settlement = Normalize(settlementLines, "settlementLines");
            if (fallbackCapacityKg.HasValue && fallbackCapacityKg.Value < 0m)
                throw new ArgumentOutOfRangeException(nameof(fallbackCapacityKg));

            var invoiceTotals = Group(invoice);
            var settlementTotals = Group(settlement);
            var keys = invoiceTotals.Keys.Concat(settlementTotals.Keys).Distinct()
                .OrderBy(key => key.Price).ThenBy(key => key.Grade, StringComparer.Ordinal)
                .ThenBy(key => key.Packaging, StringComparer.Ordinal).ToList();
            var comparison = new List<SettlementComparisonLine>();
            foreach (CategoryKey key in keys)
            {
                Totals sold, reported;
                invoiceTotals.TryGetValue(key, out sold);
                settlementTotals.TryGetValue(key, out reported);
                comparison.Add(new SettlementComparisonLine
                {
                    Grade = key.Grade,
                    Packaging = key.Packaging,
                    Price = key.Price,
                    InvoiceQuantity = sold == null ? 0m : sold.Quantity,
                    InvoiceWeightKg = sold == null ? 0m : sold.Weight,
                    SettlementQuantity = reported == null ? 0m : reported.Quantity,
                    SettlementWeightKg = reported == null ? 0m : reported.Weight
                });
            }

            var boundaries = new List<SettlementPriceBoundary>();
            bool hasInvoiceCapacity = invoice.Count > 0;
            if (hasInvoiceCapacity)
            {
                foreach (decimal price in invoice.Select(line => line.Price).Concat(settlement.Select(line => line.Price)).Distinct().OrderBy(value => value))
                {
                    decimal capacity = invoice.Where(line => line.Price <= price).Sum(line => line.WeightKg);
                    decimal assigned = settlement.Where(line => line.Price <= price).Sum(line => line.WeightKg);
                    boundaries.Add(new SettlementPriceBoundary
                    {
                        Price = price,
                        AssignedAtOrBelowKg = assigned,
                        CheaperGradeCapacityKg = capacity
                    });
                }
            }

            return new SettlementReconciliationResult
            {
                Lines = comparison,
                PriceBoundaries = boundaries,
                HasInvoicePriceCapacity = hasInvoiceCapacity,
                InvoiceWeightKg = invoice.Sum(line => line.WeightKg),
                SettlementWeightKg = settlement.Sum(line => line.WeightKg),
                FallbackCapacityKg = hasInvoiceCapacity ? null : fallbackCapacityKg
            };
        }

        private static List<SettlementWeightLine> Normalize(IEnumerable<SettlementWeightLine> source, string parameterName)
        {
            var result = (source ?? Enumerable.Empty<SettlementWeightLine>()).Select(line =>
            {
                if (line == null) throw new ArgumentException("Settlement rows cannot contain null items.", parameterName);
                if (line.Price < 0m || line.Quantity < 0m || line.WeightKg < 0m)
                    throw new ArgumentOutOfRangeException(parameterName, "Prices, quantities and weights must not be negative.");
                return new SettlementWeightLine
                {
                    Grade = string.IsNullOrWhiteSpace(line.Grade) ? "نامشخص" : line.Grade.Trim(),
                    Packaging = string.IsNullOrWhiteSpace(line.Packaging) ? "نامشخص" : line.Packaging.Trim(),
                    Price = line.Price,
                    Quantity = line.Quantity,
                    WeightKg = line.WeightKg
                };
            }).ToList();
            return result;
        }

        private static Dictionary<CategoryKey, Totals> Group(IEnumerable<SettlementWeightLine> lines)
        {
            var result = new Dictionary<CategoryKey, Totals>();
            foreach (SettlementWeightLine line in lines)
            {
                var key = new CategoryKey { Grade = line.Grade, Packaging = line.Packaging, Price = line.Price };
                Totals totals;
                if (!result.TryGetValue(key, out totals)) result.Add(key, totals = new Totals());
                totals.Quantity += line.Quantity;
                totals.Weight += line.WeightKg;
            }
            return result;
        }
    }

    public sealed class SettlementOcrProposal
    {
        public string Grade { get; set; }
        public string Packaging { get; set; }
        public decimal Quantity { get; set; }
        public decimal WeightKg { get; set; }
        public decimal Price { get; set; }
        public string RawText { get; set; }
    }

    /// <summary>Conservative, editable proposals from OCR text; it never commits data.</summary>
    public static class SettlementOcrTextParser
    {
        private static readonly Regex NumberToken = new Regex(
            @"(?<![A-Za-z])[-+]?[0-9۰-۹٠-٩]+(?:[,.٫٬][0-9۰-۹٠-٩]+)*(?![A-Za-z])",
            RegexOptions.Compiled | RegexOptions.CultureInvariant);

        public static IReadOnlyList<SettlementOcrProposal> Parse(string ocrText)
        {
            var proposals = new List<SettlementOcrProposal>();
            foreach (string sourceLine in (ocrText ?? "").Split(new[] { '\r', '\n' }, StringSplitOptions.RemoveEmptyEntries))
            {
                string line = NormalizeDigits(sourceLine).Trim();
                MatchCollection matches = NumberToken.Matches(line);
                if (matches.Count < 2) continue;
                string grade = line.Substring(0, matches[0].Index).Trim(' ', '\t', ':', ';', '|', '-', '_', '.', '،');
                if (grade.Length == 0) continue;

                var values = new List<decimal>();
                bool valid = true;
                foreach (Match match in matches)
                {
                    decimal value;
                    if (!LocalizedNumberParser.TryParseDecimal(match.Value, out value) || value < 0m)
                    {
                        valid = false;
                        break;
                    }
                    values.Add(value);
                }
                if (!valid) continue;

                decimal quantity = 0m;
                decimal weight;
                decimal price;
                if (values.Count >= 3)
                {
                    quantity = values[values.Count - 3];
                    weight = values[values.Count - 2];
                    price = values[values.Count - 1];
                }
                else
                {
                    weight = values[0];
                    price = values[1];
                }

                proposals.Add(new SettlementOcrProposal
                {
                    Grade = NormalizePersianLetters(grade),
                    Packaging = "نامشخص",
                    Quantity = quantity,
                    WeightKg = weight,
                    Price = price,
                    RawText = sourceLine.Trim()
                });
            }
            return proposals;
        }

        private static string NormalizeDigits(string text)
        {
            var chars = (text ?? "").ToCharArray();
            for (int i = 0; i < chars.Length; i++)
            {
                if (chars[i] >= '\u06F0' && chars[i] <= '\u06F9') chars[i] = (char)('0' + chars[i] - '\u06F0');
                else if (chars[i] >= '\u0660' && chars[i] <= '\u0669') chars[i] = (char)('0' + chars[i] - '\u0660');
            }
            return new string(chars);
        }

        private static string NormalizePersianLetters(string text)
        {
            return (text ?? "").Replace('\u064A', '\u06CC').Replace('\u0643', '\u06A9').Trim();
        }
    }
}
