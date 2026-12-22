using System;
using System.Collections.Generic;
using System.Linq;

namespace MazandashtCalculator
{
    internal sealed class CalculatorUnit
    {
        internal CalculatorUnit(string dimension, string code, string label, decimal factorToBase)
        { Dimension = dimension; Code = code; Label = label; FactorToBase = factorToBase; }
        internal string Dimension { get; private set; }
        internal string Code { get; private set; }
        internal string Label { get; private set; }
        internal decimal FactorToBase { get; private set; }
        public override string ToString() => Label;
    }

    /// <summary>Small, explicit SI-based unit catalog. It contains no currency or changing business rates.</summary>
    internal static class CalculatorUnitConversion
    {
        private static readonly IReadOnlyList<CalculatorUnit> Catalog = new List<CalculatorUnit>
        {
            new CalculatorUnit("weight", "mg", "میلی‌گرم (mg)", 0.001m),
            new CalculatorUnit("weight", "g", "گرم (g)", 1m),
            new CalculatorUnit("weight", "kg", "کیلوگرم (kg)", 1000m),
            new CalculatorUnit("weight", "t", "تن متریک (t)", 1000000m),
            new CalculatorUnit("length", "mm", "میلی‌متر (mm)", 0.001m),
            new CalculatorUnit("length", "cm", "سانتی‌متر (cm)", 0.01m),
            new CalculatorUnit("length", "m", "متر (m)", 1m),
            new CalculatorUnit("length", "km", "کیلومتر (km)", 1000m),
            new CalculatorUnit("area", "m2", "متر مربع (m²)", 1m),
            new CalculatorUnit("area", "ha", "هکتار (ha)", 10000m),
            new CalculatorUnit("area", "km2", "کیلومتر مربع (km²)", 1000000m),
            new CalculatorUnit("volume", "ml", "میلی‌لیتر (ml)", 0.001m),
            new CalculatorUnit("volume", "l", "لیتر (l)", 1m),
            new CalculatorUnit("volume", "m3", "متر مکعب (m³)", 1000m)
        };

        internal static IReadOnlyList<string> Dimensions => Catalog.Select(unit => unit.Dimension).Distinct().ToList();
        internal static IReadOnlyList<CalculatorUnit> ForDimension(string dimension) =>
            Catalog.Where(unit => string.Equals(unit.Dimension, dimension, StringComparison.Ordinal)).ToList();
        internal static IReadOnlyList<CalculatorUnit> All => Catalog;

        internal static decimal Convert(decimal value, CalculatorUnit from, CalculatorUnit to)
        {
            if (from == null || to == null) throw new ArgumentNullException("واحد مبدأ و مقصد باید انتخاب شوند.");
            if (!string.Equals(from.Dimension, to.Dimension, StringComparison.Ordinal))
                throw new InvalidOperationException("تبدیل بین ابعاد ناسازگار مجاز نیست.");
            return checked(value * from.FactorToBase) / to.FactorToBase;
        }
    }
}
