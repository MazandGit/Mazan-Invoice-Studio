using System;
using System.Globalization;

namespace MazandashtCalculator
{
    internal sealed class CalculatorEngine
    {
        private decimal accumulator;
        private decimal memory;
        private string pendingOperator = "";
        private bool replaceEntry = true;

        internal string Entry { get; private set; } = "0";
        internal string Expression { get; private set; } = "";
        internal string Error { get; private set; } = "";
        internal bool HasMemory { get; private set; }

        internal void InputDigit(string value)
        {
            ClearError();
            if (string.IsNullOrEmpty(value) || value.Length != 1) throw new ArgumentException("رقم ورودی معتبر نیست.");
            char digit = NormalizeDigit(value[0]);
            if (digit < '0' || digit > '9') throw new ArgumentException("فقط رقم‌های صفر تا نه پذیرفته می‌شوند.");

            if (replaceEntry)
            {
                Entry = digit.ToString();
                replaceEntry = false;
                return;
            }
            if (Entry.Length >= 30) throw new InvalidOperationException("تعداد رقم‌های ورودی بیش از حد مجاز است.");
            if (Entry == "0") Entry = digit.ToString();
            else if (Entry == "-0") Entry = digit == '0' ? "-0" : "-" + digit;
            else Entry += digit;
        }

        internal void InputDecimalPoint()
        {
            ClearError();
            if (replaceEntry) { Entry = "0"; replaceEntry = false; }
            if (Entry.IndexOf('.') < 0) Entry += ".";
        }

        internal void InputOperator(string operation)
        {
            ClearError();
            ValidateOperator(operation);
            decimal current = ReadEntry();
            if (pendingOperator.Length > 0)
            {
                if (!replaceEntry) accumulator = Calculate(accumulator, current, pendingOperator);
            }
            else
            {
                accumulator = current;
            }

            pendingOperator = operation;
            Entry = "0";
            replaceEntry = true;
            Expression = Format(accumulator) + " " + Symbol(operation);
        }

        internal void Equals()
        {
            ClearError();
            if (pendingOperator.Length == 0) return;
            decimal right = replaceEntry ? accumulator : ReadEntry();
            decimal left = accumulator;
            decimal result = Calculate(left, right, pendingOperator);
            Expression = Format(left) + " " + Symbol(pendingOperator) + " " + Format(right) + " =";
            Entry = Format(result);
            accumulator = result;
            pendingOperator = "";
            replaceEntry = true;
        }

        internal void Percent()
        {
            ClearError();
            decimal value = ReadEntry();
            decimal result = pendingOperator == "+" || pendingOperator == "-"
                ? accumulator * value / 100m
                : value / 100m;
            Expression = pendingOperator.Length == 0
                ? Format(value) + "%"
                : Format(accumulator) + " " + Symbol(pendingOperator) + " " + Format(result);
            Entry = Format(result);
            replaceEntry = pendingOperator.Length == 0;
        }

        internal void SquareRoot()
        {
            ClearError();
            decimal value = ReadEntry();
            if (value < 0m) throw new InvalidOperationException("جذر عدد منفی در اعداد حقیقی تعریف نشده است.");
            decimal result = Convert.ToDecimal(Math.Sqrt((double)value));
            Expression = (pendingOperator.Length == 0 ? "" : Format(accumulator) + " " + Symbol(pendingOperator) + " ") +
                "√(" + Format(value) + ")";
            Entry = Format(result);
            replaceEntry = pendingOperator.Length == 0;
        }

        internal void ToggleSign()
        {
            ClearError();
            if (ReadEntry() == 0m) return;
            Entry = Entry.StartsWith("-", StringComparison.Ordinal) ? Entry.Substring(1) : "-" + Entry;
            replaceEntry = false;
        }

        internal void ClearEntry()
        {
            ClearError();
            Entry = "0";
            replaceEntry = false;
        }

        internal void ClearAll()
        {
            accumulator = 0m;
            pendingOperator = "";
            Entry = "0";
            Expression = "";
            Error = "";
            replaceEntry = true;
        }

        internal void Backspace()
        {
            ClearError();
            if (replaceEntry) { Entry = "0"; replaceEntry = false; return; }
            if (Entry.Length <= 1 || (Entry.Length == 2 && Entry[0] == '-')) Entry = "0";
            else Entry = Entry.Substring(0, Entry.Length - 1);
        }

        internal void MemoryClear()
        {
            ClearError();
            memory = 0m;
            HasMemory = false;
        }

        internal void MemoryRecall()
        {
            ClearError();
            Entry = Format(memory);
            replaceEntry = false;
        }

        internal void MemoryAdd()
        {
            ClearError();
            memory = checked(memory + ReadEntry());
            HasMemory = true;
        }

        internal void MemorySubtract()
        {
            ClearError();
            memory = checked(memory - ReadEntry());
            HasMemory = true;
        }

        internal void SetError(string message) => Error = message ?? "خطای محاسبه.";

        private decimal ReadEntry()
        {
            if (!decimal.TryParse(Entry, NumberStyles.AllowLeadingSign | NumberStyles.AllowDecimalPoint,
                CultureInfo.InvariantCulture, out decimal value))
                throw new InvalidOperationException("عدد واردشده از محدودهٔ محاسبه خارج است.");
            return value;
        }

        private static decimal Calculate(decimal left, decimal right, string operation)
        {
            switch (operation)
            {
                case "+": return checked(left + right);
                case "-": return checked(left - right);
                case "×": return checked(left * right);
                case "÷":
                    if (right == 0m) throw new DivideByZeroException("تقسیم بر صفر ممکن نیست.");
                    return left / right;
                default: throw new InvalidOperationException("عملگر انتخاب‌شده معتبر نیست.");
            }
        }

        private static void ValidateOperator(string operation)
        {
            if (operation != "+" && operation != "-" && operation != "×" && operation != "÷")
                throw new ArgumentException("عملگر انتخاب‌شده معتبر نیست.");
        }

        private static string Symbol(string operation) => operation;
        private static string Format(decimal value) => value == 0m ? "0" : value.ToString("0.############################", CultureInfo.InvariantCulture);
        private static char NormalizeDigit(char value) => value >= '۰' && value <= '۹' ? (char)('0' + value - '۰')
            : value >= '٠' && value <= '٩' ? (char)('0' + value - '٠') : value;
        private void ClearError() => Error = "";
    }
}
