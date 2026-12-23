using System;
using System.Collections.Generic;
using System.Linq;

namespace MazandashtCalculator
{
    internal static class CalculatorExpressionEngineSmoke
    {
        internal static void Run()
        {
            var engine = new CalculatorExpressionEngine();
            AssertValue(engine, "2+3×4", CalculatorMode.Standard, 14m, "precedence");
            AssertValue(engine, "۲×(۳+(۴−۱))", CalculatorMode.Standard, 12m, "Persian digits and nested parentheses");
            AssertValue(engine, "١٫٥+0,25", CalculatorMode.Standard, 1.75m, "Arabic and Latin digits");
            AssertValue(engine, "1٬234٫5", CalculatorMode.Standard, 1234.5m, "explicit thousands separator");
            AssertValue(engine, "2(3+4)", CalculatorMode.Standard, 14m, "implicit multiplication");
            AssertValue(engine, "0.1+0.2", CalculatorMode.Financial, 0.3m, "decimal exactness in financial mode");
            AssertValue(engine, "2^3", CalculatorMode.Financial, 8m, "integer power stays decimal in financial mode");
            AssertValue(engine, "-2^2", CalculatorMode.Standard, -4m, "unary and power precedence");
            AssertValue(engine, "2^-3", CalculatorMode.Standard, 0.125m, "negative exponent");
            AssertValue(engine, "1e3+2", CalculatorMode.Scientific, 1002m, "scientific notation");
            AssertValue(engine, "2π", CalculatorMode.Standard, Convert.ToDecimal(Math.PI) * 2m, "pi constant and implicit multiplication");
            AssertValue(engine, "√(81)", CalculatorMode.Standard, 9m, "square root operator");
            AssertValue(engine, "50%", CalculatorMode.Standard, 0.5m, "postfix percent");

            var angle = new CalculatorExpressionEngine().Calculate("sin(30)", CalculatorMode.Scientific,
                null, CalculatorAngleUnit.Degrees);
            Assert(Math.Abs(angle.Value - 0.5m) < 0.000000000000001m, "DEG sine was not converted safely.");
            decimal radianSine = engine.Calculate("sin(π/2)", CalculatorMode.Scientific, null, CalculatorAngleUnit.Radians).Value;
            Assert(Math.Abs(radianSine - 1m) < 0.00000000000001m, "RAD sine was not computed within the controlled decimal conversion tolerance.");
            AssertValue(engine, "log(100)", CalculatorMode.Scientific, 2m, "base-10 logarithm");
            AssertValue(engine, "fact(5)", CalculatorMode.Scientific, 120m, "factorial");
            AssertValue(engine, "root(-8;3)", CalculatorMode.Scientific, -2m, "negative odd root");
            AssertValue(engine, "pow(3;2)", CalculatorMode.Scientific, 9m, "power function");

            AssertValue(engine, "profit(80;100)", CalculatorMode.Financial, 20m, "profit amount");
            AssertValue(engine, "profitpct(80;100)", CalculatorMode.Financial, 25m, "profit percent of cost");
            AssertValue(engine, "margin(80;100)", CalculatorMode.Financial, 20m, "margin of sale price");
            AssertValue(engine, "discount(1000;10)", CalculatorMode.Financial, 900m, "discount");
            AssertValue(engine, "increase(1000;10)", CalculatorMode.Financial, 1100m, "increase");
            AssertValue(engine, "weighted(10;2;14;3)", CalculatorMode.Financial, 12.4m, "weighted average");
            AssertValue(engine, "split(100;4)", CalculatorMode.Financial, 25m, "partner split");

            var variables = new Dictionary<string, decimal>(StringComparer.OrdinalIgnoreCase) { ["وزن"] = 12.5m, ["نرخ"] = 8m };
            AssertValue(engine, "وزن×نرخ", CalculatorMode.Standard, 100m, "Persian named variables", null, variables);
            Assert(CalculatorExpressionEngine.FindVariables("profit(@buy; sell)*qty").SequenceEqual(new[] { "buy", "qty", "sell" }),
                "Saved formula parameter discovery failed.");
            Assert(CalculatorExpressionEngine.TryParseLocalizedDecimal("−۱٬۲۳۴٫۵", out decimal localized) && localized == -1234.5m,
                "Localized signed decimal parsing failed.");

            CalculationResult trace = engine.Calculate("2+(3×4)", CalculatorMode.Standard);
            Assert(trace.Value == 14m && trace.Steps.Count == 2 && trace.Steps.Last().Value == trace.Value,
                "Calculation steps did not come from the evaluated AST.");
            Assert(CalculatorExpressionEngine.Format(1234.5m) == "1234.5" &&
                !trace.Steps.Last().ToString().Any(character => character >= '۰' && character <= '۹'),
                "Calculator result and calculation-step digits must remain English for display and copy.");
            CalculatorUnit kilogram = CalculatorUnitConversion.All.Single(unit => unit.Code == "kg");
            CalculatorUnit gram = CalculatorUnitConversion.All.Single(unit => unit.Code == "g");
            Assert(CalculatorUnitConversion.Convert(2m, kilogram, gram) == 2000m, "Metric weight conversion failed.");
            CalculatorUnit metre = CalculatorUnitConversion.All.Single(unit => unit.Code == "m");
            ExpectFailure(() => CalculatorUnitConversion.Convert(1m, kilogram, metre), "cross-dimension unit conversion");

            ExpectFailure(() => engine.Calculate("sin(30)", CalculatorMode.Scientific), "missing explicit angle choice");
            ExpectFailure(() => engine.Calculate("sin(30)", CalculatorMode.Standard, null, CalculatorAngleUnit.Degrees), "mode guard");
            ExpectFailure(() => engine.Calculate("4/0", CalculatorMode.Standard), "division by zero");
            ExpectFailure(() => engine.Calculate("(2+3", CalculatorMode.Standard), "unclosed parenthesis");
            ExpectFailure(() => engine.Calculate("2+3)", CalculatorMode.Standard), "extra parenthesis");
            ExpectFailure(() => engine.Calculate("mystery(2)", CalculatorMode.Standard), "unknown function");
            ExpectFailure(() => engine.Calculate("System.IO.File.Delete(1)", CalculatorMode.Standard), "arbitrary code-like input");
            ExpectFailure(() => engine.Calculate("profitpct(0;10)", CalculatorMode.Financial), "zero purchase price");
            ExpectFailure(() => engine.Calculate("discount(100;101)", CalculatorMode.Financial), "invalid discount range");
            ExpectFailure(() => engine.Calculate("2^0.5", CalculatorMode.Financial), "scientific conversion inside finance mode");
            ExpectFailure(() => engine.Calculate("ln(0)", CalculatorMode.Scientific), "logarithm domain");
            ExpectFailure(() => engine.Calculate("fact(28)", CalculatorMode.Scientific), "decimal factorial bound");
            ExpectFailure(() => engine.Calculate("1e28×10", CalculatorMode.Financial), "decimal overflow");
            ExpectFailure(() => engine.Calculate("sqrt(-1)", CalculatorMode.Scientific), "non-real scientific result");
            ExpectFailure(() => engine.Calculate(new string('(', 65) + "1" + new string(')', 65), CalculatorMode.Standard), "nesting bound");
            ExpectFailure(() => engine.Calculate(new string('1', 520), CalculatorMode.Standard), "expression length bound");
        }

        private static void AssertValue(CalculatorExpressionEngine engine, string expression, CalculatorMode mode,
            decimal expected, string name, CalculatorAngleUnit? angleUnit = null, IDictionary<string, decimal> variables = null)
        {
            decimal actual = engine.Calculate(expression, mode, variables, angleUnit).Value;
            if (actual != expected) throw new InvalidOperationException(name + " failed: expected " + expected + ", got " + actual + ".");
        }

        private static void ExpectFailure(Action action, string name)
        {
            try { action(); }
            catch { return; }
            throw new InvalidOperationException(name + " was incorrectly accepted.");
        }

        private static void Assert(bool condition, string message)
        {
            if (!condition) throw new InvalidOperationException(message);
        }
    }
}
