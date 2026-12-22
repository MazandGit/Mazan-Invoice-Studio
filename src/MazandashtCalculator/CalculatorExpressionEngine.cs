using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Text;

namespace MazandashtCalculator
{
    internal enum CalculatorMode
    {
        Standard,
        Scientific,
        Financial
    }

    internal enum CalculatorAngleUnit
    {
        Degrees,
        Radians
    }

    internal sealed class CalculationStep
    {
        internal CalculationStep(string expression, decimal value)
        {
            Expression = expression ?? "";
            Value = value;
        }
        internal string Expression { get; private set; }
        internal decimal Value { get; private set; }
        public override string ToString() => Expression + " = " + PersianDigits(CalculatorExpressionEngine.Format(Value));

        private static string PersianDigits(string value)
        {
            var builder = new StringBuilder(value == null ? 0 : value.Length);
            foreach (char character in value ?? "") builder.Append(character >= '0' && character <= '9' ? (char)('۰' + character - '0') : character);
            return builder.ToString();
        }
    }

    internal sealed class CalculationResult
    {
        internal CalculationResult(decimal value, IReadOnlyList<CalculationStep> steps)
        {
            Value = value;
            Steps = steps ?? new List<CalculationStep>();
        }
        internal decimal Value { get; private set; }
        internal IReadOnlyList<CalculationStep> Steps { get; private set; }
    }

    /// <summary>
    /// Bounded local expression parser and evaluator. It tokenizes an allow-listed grammar into an AST;
    /// no dynamic code execution, reflection invocation, or eval-like operation is used.
    /// </summary>
    internal sealed class CalculatorExpressionEngine
    {
        internal const int MaximumExpressionLength = 512;
        private const int MaximumTokenCount = 256;
        private const int MaximumNesting = 64;
        private const int MaximumMantissaDigits = 28;

        internal CalculationResult Calculate(string expression, CalculatorMode mode,
            IDictionary<string, decimal> variables = null, CalculatorAngleUnit? angleUnit = null)
        {
            string source = expression ?? "";
            if (source.Length == 0) throw new InvalidOperationException("فرمولی برای محاسبه وارد نشده است.");
            if (source.Length > MaximumExpressionLength) throw new InvalidOperationException("طول فرمول از سقف ۵۱۲ نویسه بیشتر است.");
            var parser = new Parser(source);
            Node root = parser.Parse();
            var steps = new List<CalculationStep>();
            decimal result = root.Evaluate(new EvaluationContext(source, mode, variables, angleUnit, steps));
            return new CalculationResult(result, steps);
        }

        internal static string Format(decimal value)
        {
            return value == 0m ? "0" : value.ToString("G29", CultureInfo.InvariantCulture);
        }

        internal static bool TryParseLocalizedDecimal(string text, out decimal value)
        {
            value = 0m;
            if (string.IsNullOrWhiteSpace(text)) return false;
            try
            {
                List<Token> tokens = Tokenize(text);
                if (tokens.Count == 2 && tokens[0].Kind == TokenKind.Number && tokens[1].Kind == TokenKind.End)
                {
                    value = tokens[0].Number;
                    return true;
                }
                if (tokens.Count == 3 && tokens[1].Kind == TokenKind.Number && tokens[2].Kind == TokenKind.End &&
                    (tokens[0].Kind == TokenKind.Plus || tokens[0].Kind == TokenKind.Minus))
                {
                    value = tokens[0].Kind == TokenKind.Minus ? -tokens[1].Number : tokens[1].Number;
                    return true;
                }
                return false;
            }
            catch { return false; }
        }

        internal static IReadOnlyList<string> FindVariables(string expression)
        {
            if (string.IsNullOrWhiteSpace(expression)) return new List<string>();
            var parser = new Parser(expression);
            Node root = parser.Parse();
            var names = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            root.CollectVariables(names);
            return names.OrderBy(x => x, StringComparer.OrdinalIgnoreCase).ToList();
        }

        internal static bool IsValidVariableName(string name)
        {
            if (string.IsNullOrWhiteSpace(name)) return false;
            string value = name.Trim();
            int start = value[0] == '@' ? 1 : 0;
            if (start >= value.Length) return false;
            if (!(char.IsLetter(value[start]) || value[start] == '_')) return false;
            for (int index = start + 1; index < value.Length; index++)
                if (!(char.IsLetterOrDigit(value[index]) || value[index] == '_')) return false;
            string normalized = value.Substring(start);
            return !IsConstant(normalized) && !IsKnownFunction(normalized) &&
                !string.Equals(normalized, "Ans", StringComparison.OrdinalIgnoreCase);
        }

        private static bool IsConstant(string name)
        {
            return string.Equals(name, "pi", StringComparison.OrdinalIgnoreCase) ||
                string.Equals(name, "π", StringComparison.Ordinal) ||
                string.Equals(name, "tau", StringComparison.OrdinalIgnoreCase) ||
                string.Equals(name, "τ", StringComparison.Ordinal) ||
                string.Equals(name, "e", StringComparison.OrdinalIgnoreCase);
        }

        private static bool IsKnownFunction(string name)
        {
            switch (name.ToLowerInvariant())
            {
                case "sin": case "cos": case "tan": case "asin": case "acos": case "atan":
                case "ln": case "log": case "exp": case "sqrt": case "abs": case "fact":
                case "pow": case "root": case "min": case "max":
                case "profit": case "profitpct": case "margin": case "discount": case "increase":
                case "weighted": case "split":
                    return true;
                default: return false;
            }
        }

        private static List<Token> Tokenize(string source)
        {
            var tokens = new List<Token>();
            int position = 0;
            while (position < source.Length)
            {
                char current = source[position];
                if (char.IsWhiteSpace(current)) { position++; continue; }
                int start = position;
                switch (current)
                {
                    case '+': tokens.Add(new Token(TokenKind.Plus, "+", start, ++position)); break;
                    case '-': case '−': case '–': tokens.Add(new Token(TokenKind.Minus, "-", start, ++position)); break;
                    case '*': case '×': case '·': tokens.Add(new Token(TokenKind.Multiply, "*", start, ++position)); break;
                    case '/': case '÷': tokens.Add(new Token(TokenKind.Divide, "/", start, ++position)); break;
                    case '^': tokens.Add(new Token(TokenKind.Power, "^", start, ++position)); break;
                    case '%': tokens.Add(new Token(TokenKind.Percent, "%", start, ++position)); break;
                    case '(': tokens.Add(new Token(TokenKind.LeftParen, "(", start, ++position)); break;
                    case ')': tokens.Add(new Token(TokenKind.RightParen, ")", start, ++position)); break;
                    case ';': tokens.Add(new Token(TokenKind.Separator, ";", start, ++position)); break;
                    case '√': tokens.Add(new Token(TokenKind.SquareRoot, "sqrt", start, ++position)); break;
                    case 'π': case 'τ':
                        tokens.Add(new Token(TokenKind.Identifier, current.ToString(), start, ++position)); break;
                    default:
                        if (IsDigit(current) || current == '.' || current == ',' || current == '٫')
                        {
                            position = ReadNumber(source, position, out decimal number);
                            tokens.Add(new Token(TokenKind.Number, source.Substring(start, position - start), start, position, number));
                        }
                        else if (current == '@' || char.IsLetter(current) || current == '_')
                        {
                            if (current == '@') position++;
                            if (position >= source.Length || !(char.IsLetter(source[position]) || source[position] == '_'))
                                throw new InvalidOperationException("پس از @ باید نام متغیر بیاید.");
                            position++;
                            while (position < source.Length && (char.IsLetterOrDigit(source[position]) || source[position] == '_')) position++;
                            string name = source.Substring(start, position - start);
                            if (name.StartsWith("@", StringComparison.Ordinal)) name = name.Substring(1);
                            tokens.Add(new Token(TokenKind.Identifier, name, start, position));
                        }
                        else throw new InvalidOperationException("نویسهٔ «" + current + "» در دستور زبان ماشین‌حساب مجاز نیست.");
                        break;
                }
                if (tokens.Count > MaximumTokenCount) throw new InvalidOperationException("تعداد اجزای فرمول از سقف مجاز بیشتر است.");
            }
            tokens.Add(new Token(TokenKind.End, "", source.Length, source.Length));
            return tokens;
        }

        private static int ReadNumber(string source, int start, out decimal value)
        {
            int position = start;
            while (position < source.Length && (IsDigit(source[position]) || source[position] == '.' || source[position] == ',' ||
                source[position] == '٫' || source[position] == '٬')) position++;
            int mantissaEnd = position;
            if (position < source.Length && (source[position] == 'e' || source[position] == 'E'))
            {
                int exponentStart = position + 1;
                int cursor = exponentStart;
                if (cursor < source.Length && (source[cursor] == '+' || source[cursor] == '-')) cursor++;
                int digitsStart = cursor;
                while (cursor < source.Length && IsDigit(source[cursor])) cursor++;
                if (cursor > digitsStart) position = cursor;
            }
            string literal = source.Substring(start, position - start);
            string normalized = NormalizeNumber(literal.Substring(0, mantissaEnd - start),
                position > mantissaEnd - start + start ? literal.Substring(mantissaEnd - start) : "");
            if (!decimal.TryParse(normalized, NumberStyles.Float, CultureInfo.InvariantCulture, out value))
                throw new InvalidOperationException("عدد «" + literal + "» معتبر یا در محدودهٔ decimal نیست.");
            return position;
        }

        private static string NormalizeNumber(string mantissa, string exponent)
        {
            var normalizedChars = new StringBuilder(mantissa.Length);
            foreach (char c in mantissa)
                normalizedChars.Append(NormalizeDigit(c));
            string normalized = normalizedChars.ToString();
            int decimalIndex = normalized.IndexOfAny(new[] { '.', ',', '٫' });
            if (decimalIndex >= 0 && normalized.IndexOfAny(new[] { '.', ',', '٫' }, decimalIndex + 1) >= 0)
                throw new InvalidOperationException("عدد دارای بیش از یک جداکنندهٔ اعشار است.");
            string integerPart = decimalIndex < 0 ? normalized : normalized.Substring(0, decimalIndex);
            string fractionPart = decimalIndex < 0 ? "" : normalized.Substring(decimalIndex + 1);
            if (integerPart.Contains("٬"))
            {
                string[] groups = integerPart.Split('٬');
                if (groups.Length < 2 || groups[0].Length < 1 || groups[0].Length > 3 ||
                    groups.Skip(1).Any(group => group.Length != 3 || group.Any(c => c < '0' || c > '9')) ||
                    groups[0].Any(c => c < '0' || c > '9'))
                    throw new InvalidOperationException("جداکنندهٔ هزارگان باید گروه‌های سه‌رقمی معتبر بسازد.");
                integerPart = string.Concat(groups);
            }
            if (fractionPart.Contains("٬") || integerPart.Contains("٬") ||
                integerPart.Any(c => c < '0' || c > '9') || fractionPart.Any(c => c < '0' || c > '9'))
                throw new InvalidOperationException("نگارش عدد معتبر نیست.");
            if (integerPart.Length == 0 && fractionPart.Length == 0)
                throw new InvalidOperationException("عدد ناقص است.");
            int digitCount = integerPart.Count(char.IsDigit) + fractionPart.Count(char.IsDigit);
            if (digitCount > MaximumMantissaDigits)
                throw new InvalidOperationException("دقت ورودی از حد مجاز ۲۸ رقم معنادار بیشتر است.");
            string result = (integerPart.Length == 0 ? "0" : integerPart);
            if (decimalIndex >= 0) result += "." + fractionPart;
            var normalizedExponent = new StringBuilder(exponent.Length);
            foreach (char character in exponent) normalizedExponent.Append(NormalizeDigit(character));
            return result + normalizedExponent;
        }

        private static char NormalizeDigit(char value)
        {
            if (value >= '۰' && value <= '۹') return (char)('0' + value - '۰');
            if (value >= '٠' && value <= '٩') return (char)('0' + value - '٠');
            return value;
        }

        private static bool IsDigit(char value)
        {
            return (value >= '0' && value <= '9') || (value >= '۰' && value <= '۹') || (value >= '٠' && value <= '٩');
        }

        private enum TokenKind { Number, Identifier, Plus, Minus, Multiply, Divide, Power, Percent, LeftParen, RightParen, Separator, SquareRoot, End }

        private sealed class Token
        {
            internal Token(TokenKind kind, string text, int start, int end, decimal number = 0m)
            { Kind = kind; Text = text; Start = start; End = end; Number = number; }
            internal TokenKind Kind { get; private set; }
            internal string Text { get; private set; }
            internal int Start { get; private set; }
            internal int End { get; private set; }
            internal decimal Number { get; private set; }
        }

        private sealed class Parser
        {
            private readonly string source;
            private readonly List<Token> tokens;
            private int position;
            private int nesting;

            internal Parser(string source) { this.source = source; tokens = Tokenize(source); }

            internal Node Parse()
            {
                Node node = ParseAdditive();
                if (Current.Kind != TokenKind.End)
                {
                    if (Current.Kind == TokenKind.RightParen) throw new InvalidOperationException("یک پرانتز بستهٔ اضافی در فرمول وجود دارد.");
                    if (Current.Kind == TokenKind.Separator) throw new InvalidOperationException("جداکنندهٔ پارامتر فقط داخل تابع مجاز است.");
                    throw new InvalidOperationException("بخشی از فرمول قابل محاسبه نیست.");
                }
                return node;
            }

            private Token Current => tokens[position];
            private Token Next => tokens[Math.Min(position + 1, tokens.Count - 1)];

            private Node ParseAdditive()
            {
                Node node = ParseMultiplicative();
                while (Current.Kind == TokenKind.Plus || Current.Kind == TokenKind.Minus)
                {
                    Token operation = Current; position++;
                    Node right = ParseMultiplicative();
                    node = new BinaryNode(operation.Kind, node, right, node.Start, right.End, Source(node.Start, right.End));
                }
                return node;
            }

            private Node ParseMultiplicative()
            {
                Node node = ParseUnary();
                while (true)
                {
                    if (Current.Kind == TokenKind.Multiply || Current.Kind == TokenKind.Divide)
                    {
                        Token operation = Current; position++;
                        Node right = ParseUnary();
                        node = new BinaryNode(operation.Kind, node, right, node.Start, right.End, Source(node.Start, right.End));
                        continue;
                    }
                    if (StartsImplicitFactor(Current.Kind))
                    {
                        Node right = ParseUnary();
                        node = new BinaryNode(TokenKind.Multiply, node, right, node.Start, right.End, Source(node.Start, right.End));
                        continue;
                    }
                    break;
                }
                return node;
            }

            private static bool StartsImplicitFactor(TokenKind kind)
            {
                return kind == TokenKind.LeftParen || kind == TokenKind.SquareRoot || kind == TokenKind.Identifier;
            }

            private Node ParseUnary()
            {
                if (Current.Kind == TokenKind.Plus || Current.Kind == TokenKind.Minus || Current.Kind == TokenKind.SquareRoot)
                {
                    Token operation = Current; position++;
                    Node operand = ParseUnary();
                    return new UnaryNode(operation.Kind, operand, operation.Start, operand.End, Source(operation.Start, operand.End));
                }
                return ParsePower();
            }

            private Node ParsePower()
            {
                Node left = ParsePostfix();
                if (Current.Kind == TokenKind.Power)
                {
                    position++;
                    Node right = ParseUnary();
                    return new BinaryNode(TokenKind.Power, left, right, left.Start, right.End, Source(left.Start, right.End));
                }
                return left;
            }

            private Node ParsePostfix()
            {
                Node node = ParsePrimary();
                while (Current.Kind == TokenKind.Percent)
                {
                    Token operation = Current; position++;
                    node = new UnaryNode(operation.Kind, node, node.Start, operation.End, Source(node.Start, operation.End));
                }
                return node;
            }

            private Node ParsePrimary()
            {
                if (Current.Kind == TokenKind.Number)
                {
                    Token number = Current; position++;
                    return new NumberNode(number.Number, number.Start, number.End, Source(number.Start, number.End));
                }
                if (Current.Kind == TokenKind.LeftParen)
                {
                    Token open = Current; position++;
                    EnterNested();
                    Node node;
                    try { node = ParseAdditive(); }
                    finally { nesting--; }
                    if (Current.Kind != TokenKind.RightParen) throw new InvalidOperationException("یک پرانتز باز در فرمول بسته نشده است.");
                    Token close = Current; position++;
                    return new GroupNode(node, open.Start, close.End, Source(open.Start, close.End));
                }
                if (Current.Kind == TokenKind.Identifier)
                {
                    Token identifier = Current; position++;
                    if (Current.Kind == TokenKind.LeftParen) return ParseCall(identifier);
                    string normalized = identifier.Text.TrimStart('@');
                    if (IsConstant(normalized)) return new ConstantNode(normalized, identifier.Start, identifier.End, Source(identifier.Start, identifier.End));
                    return new VariableNode(normalized, identifier.Start, identifier.End, Source(identifier.Start, identifier.End));
                }
                throw new InvalidOperationException("در این بخش از فرمول عدد، متغیر یا پرانتز آغازین لازم است.");
            }

            private Node ParseCall(Token identifier)
            {
                position++; // opening parenthesis
                EnterNested();
                var arguments = new List<Node>();
                try
                {
                    if (Current.Kind != TokenKind.RightParen)
                    {
                        while (true)
                        {
                            arguments.Add(ParseAdditive());
                            if (Current.Kind != TokenKind.Separator) break;
                            position++;
                        }
                    }
                }
                finally { nesting--; }
                if (Current.Kind != TokenKind.RightParen) throw new InvalidOperationException("پرانتز یا پارامتر تابع کامل نیست.");
                Token close = Current; position++;
                return new CallNode(identifier.Text, arguments, identifier.Start, close.End, Source(identifier.Start, close.End));
            }

            private void EnterNested()
            {
                nesting++;
                if (nesting > MaximumNesting) throw new InvalidOperationException("تعداد پرانتزها/توابع از سقف ۶۴ سطح بیشتر است.");
            }

            private string Source(int start, int end)
            {
                start = Math.Max(0, Math.Min(start, source.Length));
                end = Math.Max(start, Math.Min(end, source.Length));
                return source.Substring(start, end - start).Trim();
            }
        }

        private abstract class Node
        {
            protected Node(int start, int end, string text) { Start = start; End = end; Text = text; }
            internal int Start { get; private set; }
            internal int End { get; private set; }
            internal string Text { get; private set; }
            internal abstract decimal Evaluate(EvaluationContext context);
            internal virtual void CollectVariables(HashSet<string> names) { }
            protected decimal Record(EvaluationContext context, decimal result)
            {
                context.Steps.Add(new CalculationStep(Text, result));
                return result;
            }
        }

        private sealed class NumberNode : Node
        {
            private readonly decimal value;
            internal NumberNode(decimal value, int start, int end, string text) : base(start, end, text) { this.value = value; }
            internal override decimal Evaluate(EvaluationContext context) => value;
        }

        private sealed class ConstantNode : Node
        {
            private readonly string name;
            internal ConstantNode(string name, int start, int end, string text) : base(start, end, text) { this.name = name; }
            internal override decimal Evaluate(EvaluationContext context)
            {
                switch (name.ToLowerInvariant())
                {
                    case "pi": case "π": return Convert.ToDecimal(Math.PI, CultureInfo.InvariantCulture);
                    case "tau": case "τ": return Convert.ToDecimal(Math.PI * 2d, CultureInfo.InvariantCulture);
                    case "e": return Convert.ToDecimal(Math.E, CultureInfo.InvariantCulture);
                    default: throw new InvalidOperationException("ثابت ناشناخته است.");
                }
            }
        }

        private sealed class VariableNode : Node
        {
            private readonly string name;
            internal VariableNode(string name, int start, int end, string text) : base(start, end, text) { this.name = name; }
            internal override decimal Evaluate(EvaluationContext context)
            {
                if (context.Variables == null || !context.Variables.TryGetValue(name, out decimal value))
                    throw new InvalidOperationException("متغیر «" + name + "» تعریف نشده است.");
                return value;
            }
            internal override void CollectVariables(HashSet<string> names)
            {
                if (!string.Equals(name, "Ans", StringComparison.OrdinalIgnoreCase)) names.Add(name);
            }
        }

        private sealed class GroupNode : Node
        {
            private readonly Node value;
            internal GroupNode(Node value, int start, int end, string text) : base(start, end, text) { this.value = value; }
            internal override decimal Evaluate(EvaluationContext context) => value.Evaluate(context);
            internal override void CollectVariables(HashSet<string> names) => value.CollectVariables(names);
        }

        private sealed class UnaryNode : Node
        {
            private readonly TokenKind operation;
            private readonly Node operand;
            internal UnaryNode(TokenKind operation, Node operand, int start, int end, string text) : base(start, end, text)
            { this.operation = operation; this.operand = operand; }
            internal override decimal Evaluate(EvaluationContext context)
            {
                decimal value = operand.Evaluate(context);
                switch (operation)
                {
                    case TokenKind.Plus: return Record(context, value);
                    case TokenKind.Minus: return Record(context, checked(-value));
                    case TokenKind.Percent: return Record(context, value / 100m);
                    case TokenKind.SquareRoot:
                        if (context.Mode == CalculatorMode.Financial) throw new InvalidOperationException("جذر علمی در حالت مالی مجاز نیست؛ از حالت علمی استفاده کنید.");
                        return Record(context, FromDouble(Math.Sqrt(ToDouble(value))));
                    default: throw new InvalidOperationException("عملگر یکانی پشتیبانی نمی‌شود.");
                }
            }
            internal override void CollectVariables(HashSet<string> names) => operand.CollectVariables(names);
        }

        private sealed class BinaryNode : Node
        {
            private readonly TokenKind operation;
            private readonly Node left;
            private readonly Node right;
            internal BinaryNode(TokenKind operation, Node left, Node right, int start, int end, string text) : base(start, end, text)
            { this.operation = operation; this.left = left; this.right = right; }
            internal override decimal Evaluate(EvaluationContext context)
            {
                decimal a = left.Evaluate(context);
                decimal b = right.Evaluate(context);
                decimal result;
                switch (operation)
                {
                    case TokenKind.Plus: result = checked(a + b); break;
                    case TokenKind.Minus: result = checked(a - b); break;
                    case TokenKind.Multiply: result = checked(a * b); break;
                    case TokenKind.Divide:
                        if (b == 0m) throw new DivideByZeroException("تقسیم بر صفر ممکن نیست.");
                        result = a / b; break;
                    case TokenKind.Power: result = Power(a, b, context.Mode); break;
                    default: throw new InvalidOperationException("عملگر دودویی پشتیبانی نمی‌شود.");
                }
                return Record(context, result);
            }
            internal override void CollectVariables(HashSet<string> names) { left.CollectVariables(names); right.CollectVariables(names); }
        }

        private sealed class CallNode : Node
        {
            private readonly string name;
            private readonly IList<Node> arguments;
            internal CallNode(string name, IList<Node> arguments, int start, int end, string text) : base(start, end, text)
            { this.name = name.ToLowerInvariant(); this.arguments = arguments; }
            internal override void CollectVariables(HashSet<string> names)
            { foreach (Node argument in arguments) argument.CollectVariables(names); }
            internal override decimal Evaluate(EvaluationContext context)
            {
                decimal[] values = arguments.Select(argument => argument.Evaluate(context)).ToArray();
                decimal result;
                switch (name)
                {
                    case "sqrt":
                        RequireCount(1);
                        if (context.Mode == CalculatorMode.Financial) throw new InvalidOperationException("جذر علمی در حالت مالی مجاز نیست؛ از حالت علمی استفاده کنید.");
                        result = FromDouble(Math.Sqrt(ToDouble(values[0]))); break;
                    case "abs": RequireCount(1); result = Math.Abs(values[0]); break;
                    case "sin": case "cos": case "tan":
                        RequireCount(1); DemandMode(context, CalculatorMode.Scientific, name);
                        result = Trig(name, values[0], context.AngleUnit); break;
                    case "asin": case "acos": case "atan":
                        RequireCount(1); DemandMode(context, CalculatorMode.Scientific, name);
                        result = InverseTrig(name, values[0], context.AngleUnit); break;
                    case "ln": case "log": case "exp":
                        RequireCount(1); DemandMode(context, CalculatorMode.Scientific, name);
                        result = LogExp(name, values[0]); break;
                    case "fact":
                        RequireCount(1); DemandMode(context, CalculatorMode.Scientific, name);
                        result = Factorial(values[0]); break;
                    case "pow":
                        RequireCount(2); DemandMode(context, CalculatorMode.Scientific, name);
                        result = FromDouble(Math.Pow(ToDouble(values[0]), ToDouble(values[1]))); break;
                    case "root":
                        RequireCount(2); DemandMode(context, CalculatorMode.Scientific, name);
                        result = Root(values[0], values[1]); break;
                    case "min": case "max":
                        if (values.Length < 2) throw new InvalidOperationException(name + " به دست‌کم دو پارامتر نیاز دارد.");
                        DemandMode(context, CalculatorMode.Scientific, name);
                        result = name == "min" ? values.Min() : values.Max(); break;
                    case "profit":
                        RequireCount(2); DemandMode(context, CalculatorMode.Financial, name);
                        result = checked(values[1] - values[0]); break;
                    case "profitpct":
                        RequireCount(2); DemandMode(context, CalculatorMode.Financial, name);
                        if (values[0] == 0m) throw new DivideByZeroException("برای درصد سود، بهای خرید نمی‌تواند صفر باشد.");
                        result = checked((values[1] - values[0]) / values[0] * 100m); break;
                    case "margin":
                        RequireCount(2); DemandMode(context, CalculatorMode.Financial, name);
                        if (values[1] == 0m) throw new DivideByZeroException("برای حاشیهٔ سود، مبلغ فروش نمی‌تواند صفر باشد.");
                        result = checked((values[1] - values[0]) / values[1] * 100m); break;
                    case "discount":
                        RequireCount(2); DemandMode(context, CalculatorMode.Financial, name);
                        if (values[1] < 0m || values[1] > 100m) throw new ArgumentOutOfRangeException("percent", "درصد تخفیف باید بین صفر تا صد باشد.");
                        result = checked(values[0] * (100m - values[1]) / 100m); break;
                    case "increase":
                        RequireCount(2); DemandMode(context, CalculatorMode.Financial, name);
                        if (values[1] < 0m) throw new ArgumentOutOfRangeException("percent", "درصد افزایش نمی‌تواند منفی باشد.");
                        result = checked(values[0] * (100m + values[1]) / 100m); break;
                    case "weighted":
                        DemandMode(context, CalculatorMode.Financial, name);
                        if (values.Length < 2 || values.Length % 2 != 0) throw new InvalidOperationException("weighted به جفت‌های مقدار و وزن نیاز دارد؛ نمونه: weighted(10;2;14;3).");
                        decimal weightedTotal = 0m, totalWeight = 0m;
                        for (int index = 0; index < values.Length; index += 2)
                        {
                            if (values[index + 1] < 0m) throw new ArgumentOutOfRangeException("weight", "وزن میانگین وزنی نمی‌تواند منفی باشد.");
                            weightedTotal = checked(weightedTotal + checked(values[index] * values[index + 1]));
                            totalWeight = checked(totalWeight + values[index + 1]);
                        }
                        if (totalWeight == 0m) throw new DivideByZeroException("مجموع وزن‌ها نمی‌تواند صفر باشد.");
                        result = weightedTotal / totalWeight; break;
                    case "split":
                        RequireCount(2); DemandMode(context, CalculatorMode.Financial, name);
                        if (values[1] <= 0m) throw new ArgumentOutOfRangeException("parts", "تعداد سهم‌ها باید بزرگ‌تر از صفر باشد.");
                        result = values[0] / values[1]; break;
                    default: throw new InvalidOperationException("تابع «" + name + "» شناخته‌شده یا مجاز نیست.");
                }
                return Record(context, result);
            }

            private void RequireCount(int count)
            {
                if (arguments.Count != count) throw new InvalidOperationException(name + " به " + count + " پارامتر نیاز دارد.");
            }

            private static void DemandMode(EvaluationContext context, CalculatorMode required, string function)
            {
                if (context.Mode != required)
                {
                    string mode = required == CalculatorMode.Scientific ? "علمی" : "مالی";
                    throw new InvalidOperationException("تابع «" + function + "» فقط در حالت " + mode + " در دسترس است.");
                }
            }
        }

        private sealed class EvaluationContext
        {
            internal EvaluationContext(string source, CalculatorMode mode, IDictionary<string, decimal> variables,
                CalculatorAngleUnit? angleUnit, IList<CalculationStep> steps)
            {
                Source = source; Mode = mode; Variables = variables; AngleUnit = angleUnit; Steps = steps;
            }
            internal string Source { get; private set; }
            internal CalculatorMode Mode { get; private set; }
            internal IDictionary<string, decimal> Variables { get; private set; }
            internal CalculatorAngleUnit? AngleUnit { get; private set; }
            internal IList<CalculationStep> Steps { get; private set; }
        }

        private static decimal Trig(string name, decimal input, CalculatorAngleUnit? angleUnit)
        {
            if (!angleUnit.HasValue) throw new InvalidOperationException("پیش از تابع مثلثاتی، DEG یا RAD را صریحاً انتخاب کنید.");
            double value = ToDouble(input);
            double radians = angleUnit.Value == CalculatorAngleUnit.Degrees ? value * Math.PI / 180d : value;
            if (name == "sin") return FromDouble(Math.Sin(radians));
            if (name == "cos") return FromDouble(Math.Cos(radians));
            if (Math.Abs(Math.Cos(radians)) < 1e-14) throw new InvalidOperationException("تانژانت در این زاویه تعریف نشده است.");
            return FromDouble(Math.Tan(radians));
        }

        private static decimal InverseTrig(string name, decimal input, CalculatorAngleUnit? angleUnit)
        {
            double value = ToDouble(input), result;
            if (name == "asin")
            {
                if (value < -1d || value > 1d) throw new InvalidOperationException("دامنهٔ asin از منفی یک تا یک است.");
                result = Math.Asin(value);
            }
            else if (name == "acos")
            {
                if (value < -1d || value > 1d) throw new InvalidOperationException("دامنهٔ acos از منفی یک تا یک است.");
                result = Math.Acos(value);
            }
            else result = Math.Atan(value);
            if (!angleUnit.HasValue) throw new InvalidOperationException("پیش از تابع معکوس مثلثاتی، DEG یا RAD را صریحاً انتخاب کنید.");
            if (angleUnit.Value == CalculatorAngleUnit.Degrees) result = result * 180d / Math.PI;
            return FromDouble(result);
        }

        private static decimal LogExp(string name, decimal value)
        {
            double input = ToDouble(value);
            if ((name == "ln" || name == "log") && input <= 0d)
                throw new InvalidOperationException("ورودی لگاریتم باید بزرگ‌تر از صفر باشد.");
            double result = name == "ln" ? Math.Log(input) : name == "log" ? Math.Log10(input) : Math.Exp(input);
            return FromDouble(result);
        }

        private static decimal Factorial(decimal value)
        {
            if (value < 0m || value > 27m || decimal.Truncate(value) != value)
                throw new ArgumentOutOfRangeException("value", "فاکتوریل فقط برای عدد صحیح ۰ تا ۲۷ در محدودهٔ decimal محاسبه می‌شود.");
            decimal result = 1m;
            for (int number = 2; number <= (int)value; number++) result = checked(result * number);
            return result;
        }

        private static decimal Power(decimal value, decimal exponent, CalculatorMode mode)
        {
            if (decimal.Truncate(exponent) == exponent)
            {
                if (decimal.Abs(exponent) > 1000m) throw new InvalidOperationException("توان صحیح از سقف ۱۰۰۰ بیشتر است.");
                int power = (int)decimal.Abs(exponent);
                decimal result = 1m;
                for (int index = 0; index < power; index++) result = checked(result * value);
                if (exponent < 0m)
                {
                    if (result == 0m) throw new DivideByZeroException("توان منفیِ صفر تعریف نشده است.");
                    result = 1m / result;
                }
                return result;
            }
            if (mode != CalculatorMode.Scientific)
                throw new InvalidOperationException("توان غیرصحیح فقط در حالت علمی با تبدیل نوع کنترل‌شده محاسبه می‌شود.");
            return FromDouble(Math.Pow(ToDouble(value), ToDouble(exponent)));
        }

        private static decimal Root(decimal value, decimal index)
        {
            if (index == 0m) throw new DivideByZeroException("درجهٔ ریشه نمی‌تواند صفر باشد.");
            double degree = ToDouble(index);
            if (value < 0m)
            {
                if (decimal.Truncate(index) != index || decimal.Abs(index % 2m) != 1m)
                    throw new InvalidOperationException("ریشهٔ حقیقی عدد منفی فقط برای درجهٔ صحیح فرد تعریف شده است.");
                return -FromDouble(Math.Pow(ToDouble(decimal.Abs(value)), 1d / degree));
            }
            return FromDouble(Math.Pow(ToDouble(value), 1d / degree));
        }

        private static double ToDouble(decimal value) => (double)value;

        private static decimal FromDouble(double value)
        {
            if (double.IsNaN(value) || double.IsInfinity(value)) throw new OverflowException("نتیجهٔ علمی در محدودهٔ عددی قابل نمایش نیست.");
            try { return checked((decimal)value); }
            catch (OverflowException ex) { throw new OverflowException("نتیجهٔ علمی از محدودهٔ decimal فراتر رفت.", ex); }
        }
    }
}
