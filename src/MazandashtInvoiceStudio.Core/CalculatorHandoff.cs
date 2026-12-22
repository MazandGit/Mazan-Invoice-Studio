using System;
using System.Globalization;
using System.IO;
using System.Text;

namespace MazandashtInvoiceStudio.Core
{
    /// <summary>Small, local-only handoff contract between a form and the standalone calculator.</summary>
    public sealed class CalculatorHandoffRequest
    {
        public string Id { get; set; } = "";
        public string Token { get; set; } = "";
        public string InitialExpression { get; set; } = "";
        public string CallerLabel { get; set; } = "";
    }

    public sealed class CalculatorHandoffResponse
    {
        public string Id { get; set; } = "";
        public string Token { get; set; } = "";
        public string Expression { get; set; } = "";
        public decimal Value { get; set; }
    }

    public static class CalculatorHandoffCodec
    {
        private const string RequestHeader = "MINDMAZAN-CALC-REQUEST-1";
        private const string ResponseHeader = "MINDMAZAN-CALC-RESULT-1";
        private const int MaximumFileBytes = 32768;
        private const int MaximumExpressionLength = 512;

        public static CalculatorHandoffRequest CreateRequest(string expression, string callerLabel)
        {
            return new CalculatorHandoffRequest
            {
                Id = Guid.NewGuid().ToString("N"),
                Token = Guid.NewGuid().ToString("N") + Guid.NewGuid().ToString("N"),
                InitialExpression = expression ?? "",
                CallerLabel = callerLabel ?? ""
            };
        }

        public static void WriteRequest(string path, CalculatorHandoffRequest request)
        {
            if (request == null) throw new ArgumentNullException(nameof(request));
            ValidateIdentity(request.Id, request.Token);
            if ((request.InitialExpression ?? "").Length > MaximumExpressionLength)
                throw new InvalidOperationException("عبارت اولیه از حد مجاز انتقال بزرگ‌تر است.");
            WriteAtomic(path, RequestHeader, request.Id, request.Token, request.InitialExpression, request.CallerLabel);
        }

        public static CalculatorHandoffRequest ReadRequest(string path)
        {
            string[] fields = ReadFields(path, RequestHeader, 4);
            var request = new CalculatorHandoffRequest
            {
                Id = fields[0], Token = fields[1], InitialExpression = fields[2], CallerLabel = fields[3]
            };
            ValidateIdentity(request.Id, request.Token);
            if (request.InitialExpression.Length > MaximumExpressionLength)
                throw new InvalidDataException("عبارت اولیهٔ انتقال بیش از حد مجاز است.");
            return request;
        }

        public static string ResultPathFor(string requestPath)
        {
            if (string.IsNullOrWhiteSpace(requestPath)) throw new ArgumentException("مسیر درخواست معتبر نیست.", nameof(requestPath));
            return Path.GetFullPath(requestPath) + ".result";
        }

        public static void WriteResult(string resultPath, CalculatorHandoffResponse response)
        {
            if (response == null) throw new ArgumentNullException(nameof(response));
            ValidateIdentity(response.Id, response.Token);
            if (string.IsNullOrWhiteSpace(response.Expression) || response.Expression.Length > MaximumExpressionLength)
                throw new InvalidOperationException("عبارت محاسبه‌شده برای انتقال معتبر نیست.");
            WriteAtomic(resultPath, ResponseHeader, response.Id, response.Token,
                response.Expression, response.Value.ToString(CultureInfo.InvariantCulture));
        }

        public static bool TryReadResult(string resultPath, string expectedId, string expectedToken,
            out CalculatorHandoffResponse response)
        {
            response = null;
            if (string.IsNullOrWhiteSpace(resultPath) || !File.Exists(resultPath)) return false;
            try
            {
                string[] fields = ReadFields(resultPath, ResponseHeader, 4);
                if (!FixedTimeEquals(fields[0], expectedId) || !FixedTimeEquals(fields[1], expectedToken)) return false;
                if (fields[2].Length == 0 || fields[2].Length > MaximumExpressionLength ||
                    !decimal.TryParse(fields[3], NumberStyles.Float, CultureInfo.InvariantCulture, out decimal value))
                    return false;
                response = new CalculatorHandoffResponse
                {
                    Id = fields[0], Token = fields[1], Expression = fields[2], Value = value
                };
                return true;
            }
            catch { return false; }
        }

        private static void ValidateIdentity(string id, string token)
        {
            if (string.IsNullOrWhiteSpace(id) || id.Length > 64 || string.IsNullOrWhiteSpace(token) || token.Length > 128)
                throw new InvalidDataException("شناسهٔ انتقال ماشین‌حساب معتبر نیست.");
        }

        private static void WriteAtomic(string path, string header, params string[] values)
        {
            if (string.IsNullOrWhiteSpace(path)) throw new ArgumentException("مسیر فایل انتقال معتبر نیست.", nameof(path));
            string fullPath = Path.GetFullPath(path);
            string directory = Path.GetDirectoryName(fullPath);
            if (string.IsNullOrWhiteSpace(directory)) throw new InvalidOperationException("پوشهٔ انتقال معتبر نیست.");
            Directory.CreateDirectory(directory);
            var builder = new StringBuilder(header);
            foreach (string value in values)
            {
                builder.Append('\n');
                builder.Append(Convert.ToBase64String(Encoding.UTF8.GetBytes(value ?? "")));
            }
            string temporary = fullPath + ".tmp-" + Guid.NewGuid().ToString("N");
            try
            {
                File.WriteAllText(temporary, builder.ToString(), new UTF8Encoding(false));
                if (File.Exists(fullPath)) File.Delete(fullPath);
                File.Move(temporary, fullPath);
            }
            finally { if (File.Exists(temporary)) File.Delete(temporary); }
        }

        private static string[] ReadFields(string path, string expectedHeader, int fieldCount)
        {
            if (string.IsNullOrWhiteSpace(path) || !File.Exists(path)) throw new FileNotFoundException("فایل انتقال پیدا نشد.", path);
            var info = new FileInfo(path);
            if (info.Length > MaximumFileBytes) throw new InvalidDataException("فایل انتقال از حد مجاز بزرگ‌تر است.");
            string[] lines = File.ReadAllText(path, Encoding.UTF8).Split('\n');
            if (lines.Length != fieldCount + 1 || !string.Equals(lines[0].TrimEnd('\r'), expectedHeader, StringComparison.Ordinal))
                throw new InvalidDataException("نسخه یا ساختار قرارداد انتقال معتبر نیست.");
            var result = new string[fieldCount];
            for (int index = 0; index < fieldCount; index++)
            {
                try { result[index] = Encoding.UTF8.GetString(Convert.FromBase64String(lines[index + 1].TrimEnd('\r'))); }
                catch (FormatException ex) { throw new InvalidDataException("دادهٔ انتقال خراب یا ناقص است.", ex); }
            }
            return result;
        }

        private static bool FixedTimeEquals(string left, string right)
        {
            left = left ?? ""; right = right ?? "";
            int difference = left.Length ^ right.Length;
            int count = Math.Max(left.Length, right.Length);
            for (int index = 0; index < count; index++)
                difference |= (index < left.Length ? left[index] : '\0') ^ (index < right.Length ? right[index] : '\0');
            return difference == 0;
        }
    }
}
