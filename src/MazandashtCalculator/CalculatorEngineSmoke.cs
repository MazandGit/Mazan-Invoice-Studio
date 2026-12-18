using System;

namespace MazandashtCalculator
{
    internal static class CalculatorEngineSmoke
    {
        internal static void Run()
        {
            var engine = new CalculatorEngine();
            engine.InputDigit("1"); engine.InputDigit("5"); engine.InputOperator("+");
            engine.InputDigit("2"); engine.Equals();
            Assert(engine.Entry == "17", "Addition failed.");

            engine.ClearAll();
            engine.InputDigit("5"); engine.InputOperator("÷"); engine.InputDigit("2"); engine.Equals();
            Assert(engine.Entry == "2.5", "Decimal division failed.");

            engine.ClearAll();
            engine.InputDigit("8"); engine.InputOperator("+"); engine.InputOperator("×");
            engine.InputDigit("2"); engine.Equals();
            Assert(engine.Entry == "16", "Changing an operator before entering the next operand failed.");

            engine.ClearAll();
            engine.InputDigit("9"); engine.InputOperator("-"); engine.InputDigit("4"); engine.Equals();
            Assert(engine.Entry == "5", "Subtraction failed.");

            engine.ClearAll();
            engine.InputDigit("١"); engine.InputDecimalPoint(); engine.InputDigit("٥");
            engine.InputOperator("+"); engine.InputDigit("2"); engine.Equals();
            Assert(engine.Entry == "3.5", "Arabic-Indic digit and decimal-point input failed.");

            engine.ClearAll();
            engine.InputDigit("3"); engine.ToggleSign(); engine.InputOperator("+");
            engine.InputDigit("5"); engine.Equals();
            Assert(engine.Entry == "2", "Sign toggle failed.");

            engine.ClearAll();
            engine.InputDigit("۱"); engine.InputOperator("×"); engine.InputDigit("۳"); engine.Equals();
            Assert(engine.Entry == "3", "Persian digit normalization failed.");

            engine.ClearAll();
            engine.InputDigit("4"); engine.InputOperator("÷"); engine.InputDigit("0");
            bool dividedByZero = false;
            try { engine.Equals(); }
            catch (DivideByZeroException) { dividedByZero = true; }
            Assert(dividedByZero, "Division by zero was not rejected.");

            engine.ClearAll();
            engine.InputDigit("9"); engine.SquareRoot();
            Assert(engine.Entry == "3", "Square root failed.");

            engine.ClearAll();
            engine.InputDigit("2"); engine.InputDigit("5"); engine.InputOperator("+");
            engine.InputDigit("1"); engine.InputDigit("0"); engine.Percent(); engine.Equals();
            Assert(engine.Entry == "27.5", "Percentage calculation failed.");

            engine.InputDigit("4"); engine.MemoryAdd(); engine.ClearAll(); engine.MemoryRecall();
            Assert(engine.Entry == "4" && engine.HasMemory, "Memory add/recall failed.");
        }

        private static void Assert(bool value, string message)
        {
            if (!value) throw new InvalidOperationException(message);
        }
    }
}
