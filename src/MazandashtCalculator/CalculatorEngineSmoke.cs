using System;

namespace MazandashtCalculator
{
    internal static class CalculatorEngineSmoke
    {
        internal static void Run()
        {
            var engine = new CalculatorEngine();

            engine.SetFormula("15+2");
            engine.Equals();
            Assert(engine.Entry == "17" && engine.Display == "17", "Basic addition failed.");

            engine.SetFormula("2+3×4");
            engine.Equals();
            Assert(engine.Entry == "14", "Operator precedence failed.");

            engine.SetFormula("(2+3)×4");
            engine.Equals();
            Assert(engine.Entry == "20", "Parentheses did not override operator precedence.");

            engine.SetFormula("2×(3+(4−1))");
            engine.Equals();
            Assert(engine.Entry == "12", "Nested parentheses or localized minus failed.");

            engine.SetFormula("۲+(۳×۴)");
            engine.Equals();
            Assert(engine.Entry == "14", "Persian digits or multiplication symbol failed in a formula.");

            engine.SetFormula("١٫٥+0,25");
            engine.Equals();
            Assert(engine.Entry == "1.75", "Arabic-Indic digits and localized decimal separators failed.");

            engine.SetFormula("2(3+4)");
            engine.Equals();
            Assert(engine.Entry == "14", "Implicit multiplication before parentheses failed.");

            engine.SetFormula("−۳×(۲+۱)");
            engine.Equals();
            Assert(engine.Entry == "-9", "Unary minus or formula evaluation failed.");

            engine.ClearAll();
            engine.InputDigit("2");
            engine.InputOperator("+");
            engine.OpenParenthesis();
            engine.InputDigit("3");
            engine.InputOperator("*");
            engine.InputDigit("4");
            engine.CloseParenthesis();
            engine.Equals();
            Assert(engine.Entry == "14", "Keypad expression building or parentheses failed.");

            engine.ClearAll();
            engine.InputDigit("١");
            engine.InputDecimalPoint();
            engine.InputDigit("٥");
            engine.InputOperator("+");
            engine.InputDigit("2");
            engine.Equals();
            Assert(engine.Entry == "3.5", "Arabic-Indic keypad input or decimal entry failed.");

            engine.SetFormula("25+10");
            engine.Percent();
            Assert(engine.Formula == "25+2.5", "Percent did not calculate a percentage of the left operand for addition.");
            engine.Equals();
            Assert(engine.Entry == "27.5", "Percentage addition failed.");

            engine.SetFormula("200×10");
            engine.Percent();
            engine.Equals();
            Assert(engine.Entry == "20", "Percentage in a multiplication formula failed.");

            engine.SetFormula("9");
            engine.SquareRoot();
            Assert(engine.Display == "3", "Square root failed.");
            engine.Equals();
            Assert(engine.Entry == "3", "Square-root result was not committed.");

            engine.SetFormula("3+2");
            engine.Equals();
            engine.ToggleSign();
            Assert(engine.Display == "-5", "Sign toggle did not apply to the displayed result.");

            engine.SetFormula("2+3");
            engine.Equals();
            engine.InputOperator("+");
            engine.InputDigit("2");
            engine.Equals();
            Assert(engine.Entry == "7", "A new operation after equals did not continue from the result.");

            engine.MemoryClear();
            engine.SetFormula("10+5");
            engine.MemoryAdd();
            Assert(engine.MemoryValue == 15m && engine.HasMemory, "M+ did not add the displayed formula result.");
            engine.SetFormula("4");
            engine.MemorySubtract();
            Assert(engine.MemoryValue == 11m, "M− subtracted from the wrong memory value.");
            engine.SetFormula("100");
            engine.MemoryRecallClear();
            Assert(engine.Display == "11" && engine.HasMemory, "The first MRC press did not recall memory.");
            engine.MemoryRecallClear();
            Assert(!engine.HasMemory && engine.MemoryValue == 0m && engine.Display == "11",
                "A second consecutive MRC press did not clear memory without changing the display.");

            engine.SetFormula("8");
            engine.MemoryAdd();
            engine.MemoryRecallClear();
            engine.InputDigit("9"); // Any other action ends the consecutive MRC sequence.
            engine.MemoryRecallClear();
            Assert(engine.HasMemory && engine.Display == "8", "MRC cleared memory after an intervening action instead of recalling it.");
            engine.ClearAll();
            Assert(engine.HasMemory, "AC incorrectly cleared the independent memory register.");

            engine.SetFormula("4÷0");
            bool dividedByZero = false;
            try { engine.Equals(); }
            catch (DivideByZeroException) { dividedByZero = true; }
            Assert(dividedByZero, "Division by zero was not rejected.");

            engine.SetFormula("(2+3");
            bool unmatchedParenthesis = false;
            try { engine.Equals(); }
            catch (InvalidOperationException) { unmatchedParenthesis = true; }
            Assert(unmatchedParenthesis, "An unmatched opening parenthesis was accepted.");

            engine.SetFormula("2+3)");
            bool extraParenthesis = false;
            try { engine.Equals(); }
            catch (InvalidOperationException) { extraParenthesis = true; }
            Assert(extraParenthesis, "An unmatched closing parenthesis was accepted.");
        }

        private static void Assert(bool value, string message)
        {
            if (!value) throw new InvalidOperationException(message);
        }
    }
}
