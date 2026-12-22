using System;
using System.Globalization;
using System.Text;

namespace MazandashtCalculator
{
    /// <summary>
    /// Safe decimal expression calculator. Expressions are parsed locally; no dynamic code evaluation,
    /// database access, or spreadsheet access is involved.
    /// </summary>
    internal sealed class CalculatorEngine
    {
        private const int MaximumExpressionLength = 240;
        private const int MaximumEntryDigits = 29;

        private decimal memory;
        private decimal lastResult;
        private bool hasLastResult;
        private bool resultDisplayed;
        private bool mrcArmed;

        internal string Formula { get; private set; } = "";
        internal string Entry { get; private set; } = "0";
        internal string Expression => Formula;
        internal string Error { get; private set; } = "";
        internal bool HasMemory { get; private set; }
        internal decimal MemoryValue => memory;

        /// <summary>Current result preview when the formula is valid; otherwise the last entered operand.</summary>
        internal string Display
        {
            get
            {
                if (resultDisplayed) return Entry;
                if (Formula.Length == 0) return Entry;
                if (TryEvaluate(Formula, out decimal value)) return Format(value);
                return TryGetCurrentValue(Formula, out value) ? Format(value) : Entry;
            }
        }

        internal void SetFormula(string expression)
        {
            BeginAction();
            string normalized = NormalizeFormula(expression ?? "");
            EnsureLength(normalized);
            Formula = normalized;
            resultDisplayed = false;
            hasLastResult = false;
            UpdateEntryFromFormula();
        }

        internal void InputDigit(string value)
        {
            BeginAction();
            if (string.IsNullOrEmpty(value) || value.Length != 1)
                throw new ArgumentException("رقم ورودی معتبر نیست.");
            char digit = NormalizeDigit(value[0]);
            if (digit < '0' || digit > '9')
                throw new ArgumentException("فقط رقم‌های صفر تا نه پذیرفته می‌شوند.");

            StartFreshEntryAfterResult();
            if (Formula.Length > 0 && (Formula[Formula.Length - 1] == ')' || Formula[Formula.Length - 1] == '%'))
                Append("*");

            if (CurrentNumberDigitCount(Formula) >= MaximumEntryDigits)
                throw new InvalidOperationException("تعداد رقم‌های ورودی بیش از حد مجاز است.");
            Append(digit.ToString());
            Entry = CurrentNumberAtEnd(Formula) ?? digit.ToString();
        }

        internal void InputDecimalPoint()
        {
            BeginAction();
            StartFreshEntryAfterResult();
            if (Formula.Length == 0 || EndsWithBinaryOperator(Formula) || Formula.EndsWith("(", StringComparison.Ordinal) ||
                Formula.EndsWith("√", StringComparison.Ordinal))
            {
                Append("0.");
                Entry = "0.";
                return;
            }

            char last = Formula[Formula.Length - 1];
            if (last == ')' || last == '%')
            {
                Append("*0.");
                Entry = "0.";
                return;
            }

            string currentNumber = CurrentNumberAtEnd(Formula);
            if (currentNumber == null)
            {
                Append("0.");
                Entry = "0.";
                return;
            }
            if (currentNumber.IndexOf('.') < 0)
            {
                Append(".");
                Entry = currentNumber + ".";
            }
        }

        internal void InputOperator(string operation)
        {
            BeginAction();
            char symbol = NormalizeOperator(operation);
            StartFromResultForOperator();

            if (Formula.Length == 0)
            {
                if (symbol == '+' || symbol == '-') Append(symbol.ToString());
                return;
            }

            char last = Formula[Formula.Length - 1];
            if (IsOperator(last))
            {
                if (symbol == '-' && last != '-')
                {
                    // A minus after a binary operator starts a negative operand, e.g. 8×-2.
                    Append("-");
                }
                else if (IsUnarySignAtEnd(Formula))
                {
                    // Keep a single pending unary sign; other operator input cancels it first.
                    if (symbol == '-') return;
                    Formula = Formula.Substring(0, Formula.Length - 1);
                    if (Formula.Length > 0 && IsOperator(Formula[Formula.Length - 1]))
                        Formula = Formula.Substring(0, Formula.Length - 1);
                    if (Formula.Length == 0 || Formula.EndsWith("(", StringComparison.Ordinal))
                    {
                        if (symbol == '+' || symbol == '-') Append(symbol.ToString());
                        return;
                    }
                    Append(symbol.ToString());
                }
                else
                {
                    Formula = Formula.Substring(0, Formula.Length - 1) + symbol;
                }
                return;
            }

            if (last == '(')
            {
                if (symbol == '+' || symbol == '-') Append(symbol.ToString());
                return;
            }

            Append(symbol.ToString());
        }

        internal void OpenParenthesis()
        {
            BeginAction();
            StartFreshEntryAfterResult();
            if (Formula.Length > 0)
            {
                char last = Formula[Formula.Length - 1];
                if (char.IsDigit(last) || last == ')' || last == '%') Append("*");
            }
            Append("(");
        }

        internal void CloseParenthesis()
        {
            BeginAction();
            if (CountOpenParentheses(Formula) <= 0)
                throw new InvalidOperationException("پرانتز بازی برای بستن وجود ندارد.");
            if (Formula.Length == 0 || EndsWithBinaryOperator(Formula) || Formula.EndsWith("(", StringComparison.Ordinal) ||
                Formula.EndsWith("√", StringComparison.Ordinal))
                throw new InvalidOperationException("برای بستن پرانتز، ابتدا یک مقدار کامل وارد کنید.");

            char last = Formula[Formula.Length - 1];
            bool completedDecimal = last == '.' && Formula.Length > 1 && char.IsDigit(Formula[Formula.Length - 2]);
            if (!char.IsDigit(last) && last != ')' && last != '%' && !completedDecimal)
                throw new InvalidOperationException("فرمول داخل پرانتز هنوز کامل نیست.");
            Append(")");
            UpdateEntryFromFormula();
        }

        internal void Equals()
        {
            BeginAction();
            if (Formula.Length == 0)
            {
                if (decimal.TryParse(Entry, NumberStyles.AllowLeadingSign | NumberStyles.AllowDecimalPoint,
                    CultureInfo.InvariantCulture, out decimal entryValue))
                {
                    lastResult = entryValue;
                    hasLastResult = true;
                    resultDisplayed = true;
                }
                return;
            }

            decimal result = Evaluate(Formula);
            lastResult = result;
            hasLastResult = true;
            Entry = Format(result);
            resultDisplayed = true;
        }

        internal void Percent()
        {
            BeginAction();
            if (resultDisplayed && hasLastResult)
            {
                Formula = Format(lastResult);
                Entry = Formula;
                resultDisplayed = false;
                hasLastResult = false;
            }
            if (Formula.Length == 0)
            {
                decimal current = ReadEntry();
                Formula = Format(current / 100m);
                Entry = Formula;
                return;
            }
            if (Formula.EndsWith("%", StringComparison.Ordinal))
                throw new InvalidOperationException("درصد برای این مقدار قبلاً وارد شده است.");
            if (Formula.EndsWith("(", StringComparison.Ordinal) || EndsWithBinaryOperator(Formula) || IsUnarySignAtEnd(Formula))
                throw new InvalidOperationException("ابتدا مقدار درصد را وارد کنید.");

            // Preserve familiar calculator behavior: pressing % after an addition/subtraction
            // turns the right side into that percentage of the left side (25 + 10% = 27.5).
            int additive = FindLastTopLevelAdditiveOperator(Formula);
            if (additive >= 0)
            {
                string leftText = Formula.Substring(0, additive);
                string rightText = Formula.Substring(additive + 1);
                if (TryEvaluate(leftText, out decimal baseValue) && TryEvaluate(rightText, out decimal enteredPercent))
                {
                    decimal percentage = checked(baseValue * enteredPercent) / 100m;
                    Formula = leftText + Formula[additive] + Format(percentage);
                    UpdateEntryFromFormula();
                    return;
                }
            }

            Append("%");
            UpdateEntryFromFormula();
        }

        internal void SquareRoot()
        {
            BeginAction();
            if (resultDisplayed && hasLastResult)
            {
                Formula = "√(" + Format(lastResult) + ")";
                decimal rootedResult = Evaluate(Formula);
                Entry = Format(rootedResult);
                lastResult = rootedResult;
                hasLastResult = true;
                resultDisplayed = true;
                return;
            }
            if (Formula.Length == 0)
            {
                Formula = "√(0)";
                Entry = "0";
                lastResult = 0m;
                hasLastResult = true;
                resultDisplayed = true;
                return;
            }

            if (EndsWithBinaryOperator(Formula) || IsUnarySignAtEnd(Formula) || Formula.EndsWith("(", StringComparison.Ordinal) ||
                Formula.EndsWith("√", StringComparison.Ordinal))
            {
                Append("√(");
                return;
            }

            Formula = "√(" + Formula + ")";
            decimal result = Evaluate(Formula);
            Entry = Format(result);
            lastResult = result;
            hasLastResult = true;
            resultDisplayed = true;
        }

        internal void ToggleSign()
        {
            BeginAction();
            if (resultDisplayed && hasLastResult)
            {
                lastResult = -lastResult;
                Entry = Format(lastResult);
                Formula = Entry;
                resultDisplayed = true;
                return;
            }
            if (Formula.Length == 0)
            {
                Formula = "-";
                Entry = "0";
                return;
            }

            if (IsUnarySignAtEnd(Formula))
            {
                Formula = Formula.Substring(0, Formula.Length - 1);
                UpdateEntryFromFormula();
                return;
            }

            if (EndsWithBinaryOperator(Formula) || Formula.EndsWith("(", StringComparison.Ordinal) ||
                Formula.EndsWith("√", StringComparison.Ordinal))
            {
                Append("-");
                return;
            }

            if (Formula[0] == '-' && Formula.Length >= 3 && Formula[1] == '(' && Formula[Formula.Length - 1] == ')')
                Formula = Formula.Substring(2, Formula.Length - 3);
            else
                Formula = "-(" + Formula + ")";
            UpdateEntryFromFormula();
        }

        internal void ClearEntry()
        {
            BeginAction();
            if (resultDisplayed)
            {
                Formula = "";
                Entry = "0";
                resultDisplayed = false;
                hasLastResult = false;
                return;
            }

            if (Formula.Length == 0)
            {
                Entry = "0";
                return;
            }

            if (EndsWithBinaryOperator(Formula) || IsUnarySignAtEnd(Formula))
            {
                Formula = Formula.Substring(0, Formula.Length - 1);
                Entry = "0";
                return;
            }

            int start = FindTrailingAtomStart(Formula);
            Formula = start <= 0 ? "" : Formula.Substring(0, start);
            Entry = "0";
            UpdateEntryFromFormula();
        }

        internal void ClearAll()
        {
            BeginAction();
            Formula = "";
            Entry = "0";
            hasLastResult = false;
            resultDisplayed = false;
        }

        internal void Backspace()
        {
            BeginAction();
            if (resultDisplayed)
            {
                Formula = Entry;
                resultDisplayed = false;
                hasLastResult = false;
            }
            if (Formula.Length == 0)
            {
                Entry = "0";
                return;
            }

            Formula = Formula.Substring(0, Formula.Length - 1);
            Entry = CurrentNumberAtEnd(Formula) ?? "0";
        }

        /// <summary>One press recalls the memory; a second consecutive press clears it.</summary>
        internal void MemoryRecallClear()
        {
            Error = "";
            if (mrcArmed)
            {
                memory = 0m;
                HasMemory = false;
                mrcArmed = false;
                return;
            }

            mrcArmed = true;
            InsertMemoryValue(memory);
        }

        internal void MemoryClear()
        {
            BeginAction();
            memory = 0m;
            HasMemory = false;
        }

        internal void MemoryRecall()
        {
            BeginAction();
            InsertMemoryValue(memory);
        }

        internal void MemoryAdd()
        {
            BeginAction();
            memory = checked(memory + CurrentValue());
            HasMemory = true;
        }

        internal void MemorySubtract()
        {
            BeginAction();
            memory = checked(memory - CurrentValue());
            HasMemory = true;
        }

        internal void SetError(string message) => Error = message ?? "خطای محاسبه.";

        private void InsertMemoryValue(decimal value)
        {
            string formatted = Format(value);
            if (resultDisplayed || Formula.Length == 0)
            {
                Formula = formatted;
            }
            else if (EndsWithBinaryOperator(Formula) || Formula.EndsWith("(", StringComparison.Ordinal) ||
                Formula.EndsWith("√", StringComparison.Ordinal))
            {
                Append(formatted);
            }
            else
            {
                int start = FindTrailingAtomStart(Formula);
                Formula = start <= 0 ? formatted : Formula.Substring(0, start) + formatted;
            }

            Entry = formatted;
            resultDisplayed = false;
            hasLastResult = false;
        }

        private void StartFreshEntryAfterResult()
        {
            if (!resultDisplayed) return;
            Formula = "";
            Entry = "0";
            resultDisplayed = false;
            hasLastResult = false;
        }

        private void StartFromResultForOperator()
        {
            if (!resultDisplayed) return;
            Formula = Format(hasLastResult ? lastResult : ReadEntry());
            Entry = Formula;
            resultDisplayed = false;
            hasLastResult = false;
        }

        private decimal CurrentValue()
        {
            if (resultDisplayed && hasLastResult) return lastResult;
            if (Formula.Length == 0) return ReadEntry();
            if (TryEvaluate(Formula, out decimal value)) return value;
            if (TryGetCurrentValue(Formula, out value)) return value;
            return 0m;
        }

        private decimal ReadEntry()
        {
            if (!decimal.TryParse(Entry, NumberStyles.AllowLeadingSign | NumberStyles.AllowDecimalPoint,
                CultureInfo.InvariantCulture, out decimal value))
                throw new InvalidOperationException("عدد واردشده از محدودهٔ محاسبه خارج است.");
            return value;
        }

        private void UpdateEntryFromFormula()
        {
            if (Formula.Length == 0)
            {
                Entry = "0";
                return;
            }
            if (TryGetCurrentValue(Formula, out decimal value)) Entry = Format(value);
        }

        private static bool TryGetCurrentValue(string formula, out decimal value)
        {
            if (TryEvaluate(formula, out value)) return true;

            // An unfinished trailing operator should still show/use the last complete value.
            int end = formula.Length;
            while (end > 0 && IsOperator(formula[end - 1])) end--;
            if (end > 0 && TryEvaluate(formula.Substring(0, end), out value)) return true;

            string trailingNumber = CurrentNumberAtEnd(formula);
            if (trailingNumber != null && decimal.TryParse(trailingNumber,
                NumberStyles.AllowLeadingSign | NumberStyles.AllowDecimalPoint, CultureInfo.InvariantCulture, out value))
                return true;

            value = 0m;
            return false;
        }

        private static string CurrentNumberAtEnd(string formula)
        {
            if (string.IsNullOrEmpty(formula)) return null;
            int end = formula.Length;
            int start = end;
            while (start > 0 && (char.IsDigit(formula[start - 1]) || formula[start - 1] == '.')) start--;
            if (start == end) return null;
            if (start > 0 && formula[start - 1] == '-' && IsUnarySignPosition(formula, start - 1)) start--;
            return formula.Substring(start, end - start);
        }

        private static int CurrentNumberDigitCount(string formula)
        {
            string current = CurrentNumberAtEnd(formula);
            if (current == null) return 0;
            int count = 0;
            foreach (char c in current) if (c >= '0' && c <= '9') count++;
            return count;
        }

        private static int FindTrailingAtomStart(string formula)
        {
            if (string.IsNullOrEmpty(formula)) return 0;
            int end = formula.Length;
            while (end > 0 && formula[end - 1] == '%') end--;
            if (end == 0) return 0;

            int start;
            if (formula[end - 1] == ')')
            {
                int depth = 0;
                start = -1;
                for (int i = end - 1; i >= 0; i--)
                {
                    if (formula[i] == ')') depth++;
                    else if (formula[i] == '(')
                    {
                        depth--;
                        if (depth == 0) { start = i; break; }
                    }
                }
                if (start < 0) return 0;
                if (start > 0 && formula[start - 1] == '√') start--;
            }
            else
            {
                start = end;
                while (start > 0 && (char.IsDigit(formula[start - 1]) || formula[start - 1] == '.')) start--;
                if (start == end) return 0;
            }

            if (start > 0 && formula[start - 1] == '-' && IsUnarySignPosition(formula, start - 1)) start--;
            return start;
        }

        private static bool IsUnarySignPosition(string formula, int index)
        {
            if (index < 0 || index >= formula.Length || formula[index] != '-') return false;
            if (index == 0) return true;
            char previous = formula[index - 1];
            return IsOperator(previous) || previous == '(' || previous == '√';
        }

        private static bool IsUnarySignAtEnd(string formula)
        {
            if (string.IsNullOrEmpty(formula)) return false;
            int index = formula.Length - 1;
            return formula[index] == '-' && IsUnarySignPosition(formula, index);
        }

        private static bool EndsWithBinaryOperator(string formula)
        {
            if (string.IsNullOrEmpty(formula)) return false;
            char last = formula[formula.Length - 1];
            return IsOperator(last) && !IsUnarySignAtEnd(formula);
        }

        private static bool IsOperator(char value) => value == '+' || value == '-' || value == '*' || value == '/';

        private static char NormalizeOperator(string operation)
        {
            if (string.IsNullOrEmpty(operation)) throw new ArgumentException("عملگر انتخاب‌شده معتبر نیست.");
            switch (operation)
            {
                case "+": return '+';
                case "-": case "−": return '-';
                case "×": case "*": return '*';
                case "÷": case "/": return '/';
                default: throw new ArgumentException("عملگر انتخاب‌شده معتبر نیست.");
            }
        }

        private static int CountOpenParentheses(string expression)
        {
            int depth = 0;
            foreach (char c in expression)
            {
                if (c == '(') depth++;
                else if (c == ')') depth--;
            }
            return depth;
        }

        private static int FindLastTopLevelAdditiveOperator(string expression)
        {
            int depth = 0;
            int result = -1;
            for (int i = 0; i < expression.Length; i++)
            {
                char c = expression[i];
                if (c == '(') { depth++; continue; }
                if (c == ')') { depth--; continue; }
                if ((c == '+' || c == '-') && depth == 0 && !IsUnarySignPosition(expression, i)) result = i;
            }
            return result;
        }

        private decimal Evaluate(string expression) => EvaluateStatic(expression);

        private static decimal EvaluateStatic(string expression)
        {
            string normalized = NormalizeFormula(expression ?? "");
            EnsureLength(normalized);
            if (normalized.Length == 0) throw new InvalidOperationException("فرمولی برای محاسبه وارد نشده است.");
            return new ExpressionParser(normalized).Parse();
        }

        private static bool TryEvaluate(string expression, out decimal value)
        {
            try
            {
                value = EvaluateStatic(expression);
                return true;
            }
            catch
            {
                value = 0m;
                return false;
            }
        }

        private static string NormalizeFormula(string expression)
        {
            var normalized = new StringBuilder(expression.Length);
            foreach (char original in expression)
            {
                if (char.IsWhiteSpace(original)) continue;
                char c = NormalizeDigit(original);
                switch (c)
                {
                    case '٫': case ',': normalized.Append('.'); break;
                    case '×': case 'x': case 'X': normalized.Append('*'); break;
                    case '÷': normalized.Append('/'); break;
                    case '−': case '–': normalized.Append('-'); break;
                    case '+': case '-': case '*': case '/': case '%': case '(': case ')': case '.': case '√':
                        normalized.Append(c); break;
                    default:
                        if (c >= '0' && c <= '9') normalized.Append(c);
                        else throw new InvalidOperationException("فرمول فقط می‌تواند شامل عدد، عملگر، پرانتز و جذر باشد.");
                        break;
                }
            }
            return normalized.ToString();
        }

        private static void EnsureLength(string expression)
        {
            if (expression.Length > MaximumExpressionLength)
                throw new InvalidOperationException("طول فرمول از سقف مجاز بیشتر است.");
        }

        private static char NormalizeDigit(char value)
        {
            if (value >= '۰' && value <= '۹') return (char)('0' + value - '۰');
            if (value >= '٠' && value <= '٩') return (char)('0' + value - '٠');
            return value;
        }

        private void Append(string value)
        {
            EnsureLength(Formula + value);
            Formula += value;
        }

        private void BeginAction()
        {
            Error = "";
            mrcArmed = false;
        }

        private static string Format(decimal value) => value == 0m
            ? "0"
            : value.ToString("0.############################", CultureInfo.InvariantCulture);

        private sealed class ExpressionParser
        {
            private readonly string text;
            private int position;

            internal ExpressionParser(string expression) { text = expression; }

            internal decimal Parse()
            {
                decimal value = ParseAdditive();
                if (position != text.Length)
                {
                    if (text[position] == ')') throw new InvalidOperationException("یک پرانتز بستهٔ اضافی در فرمول وجود دارد.");
                    throw new InvalidOperationException("بخشی از فرمول قابل محاسبه نیست.");
                }
                return value;
            }

            private decimal ParseAdditive()
            {
                decimal value = ParseMultiplicative();
                while (position < text.Length)
                {
                    if (Consume('+')) value = checked(value + ParseMultiplicative());
                    else if (Consume('-')) value = checked(value - ParseMultiplicative());
                    else break;
                }
                return value;
            }

            private decimal ParseMultiplicative()
            {
                decimal value = ParseUnary();
                while (position < text.Length)
                {
                    if (Consume('*')) value = checked(value * ParseUnary());
                    else if (Consume('/'))
                    {
                        decimal divisor = ParseUnary();
                        if (divisor == 0m) throw new DivideByZeroException("تقسیم بر صفر ممکن نیست.");
                        value /= divisor;
                    }
                    else if (StartsImplicitFactor()) value = checked(value * ParseUnary());
                    else break;
                }
                return value;
            }

            private decimal ParseUnary()
            {
                if (Consume('+')) return ParseUnary();
                if (Consume('-')) return checked(-ParseUnary());
                if (Consume('√'))
                {
                    decimal radicand = ParseUnary();
                    if (radicand < 0m) throw new InvalidOperationException("جذر عدد منفی در اعداد حقیقی تعریف نشده است.");
                    return Convert.ToDecimal(Math.Sqrt((double)radicand));
                }
                return ParsePostfix();
            }

            private decimal ParsePostfix()
            {
                decimal value = ParsePrimary();
                while (Consume('%')) value /= 100m;
                return value;
            }

            private decimal ParsePrimary()
            {
                if (Consume('('))
                {
                    decimal groupedValue = ParseAdditive();
                    if (!Consume(')')) throw new InvalidOperationException("یک پرانتز باز در فرمول بسته نشده است.");
                    return groupedValue;
                }

                if (position >= text.Length || (!(text[position] >= '0' && text[position] <= '9') && text[position] != '.'))
                    throw new InvalidOperationException("در این بخش از فرمول عددی وارد نشده است.");

                int start = position;
                bool decimalPoint = false;
                bool digit = false;
                while (position < text.Length)
                {
                    char c = text[position];
                    if (c >= '0' && c <= '9') { digit = true; position++; continue; }
                    if (c == '.')
                    {
                        if (decimalPoint) throw new InvalidOperationException("عدد دارای بیش از یک جداکنندهٔ اعشار است.");
                        decimalPoint = true;
                        position++;
                        continue;
                    }
                    break;
                }

                string number = text.Substring(start, position - start);
                if (!digit || !decimal.TryParse(number, NumberStyles.AllowDecimalPoint,
                    CultureInfo.InvariantCulture, out decimal value))
                    throw new InvalidOperationException("عدد واردشده معتبر یا در محدودهٔ محاسبه نیست.");
                return value;
            }

            private bool StartsImplicitFactor()
            {
                if (position >= text.Length) return false;
                return text[position] == '(' || text[position] == '√';
            }

            private bool Consume(char value)
            {
                if (position < text.Length && text[position] == value)
                {
                    position++;
                    return true;
                }
                return false;
            }
        }
    }
}
