using System;
using System.Collections.Generic;
using System.Linq;

namespace MazandashtInvoiceStudio.Services
{
    /// <summary>Small, independent operation lists for registers that accept manual operations.</summary>
    public static class OperationalRegisterOperationSettings
    {
        public const string WeighbridgeRegister = "WEIGH";
        public const string BasketRegister = "BASKET";

        public static IReadOnlyList<string> Defaults(string registerCode)
        {
            if (string.Equals(registerCode, WeighbridgeRegister, StringComparison.OrdinalIgnoreCase))
                return new[] { "خرید", "فروش", "درآمد", "انعام" };
            if (string.Equals(registerCode, BasketRegister, StringComparison.OrdinalIgnoreCase))
                return BasketTransactionImportWizard.DefinedOperations.ToArray();
            throw new ArgumentException("دفتر عملیاتی برای فهرست نوع عملیات تعریف نشده است.", nameof(registerCode));
        }

        public static IReadOnlyList<string> Load(string registerCode)
        {
            string raw = Database.GetSetting(SettingKey(registerCode), "");
            if (string.IsNullOrWhiteSpace(raw)) return Defaults(registerCode);
            List<string> operations = Parse(raw);
            return operations.Count == 0 ? Defaults(registerCode) : operations;
        }

        public static string Validate(string registerCode, string text)
        {
            Defaults(registerCode);
            List<string> operations = Parse(text ?? "");
            if (operations.Count == 0)
                throw new FormatException("برای هر دفتر دست‌کم یک نوع عملیات تعریف کنید؛ هر عملیات را در یک سطر بنویسید.");
            if (operations.Count > 40)
                throw new FormatException("برای هر دفتر حداکثر ۴۰ نوع عملیات می‌توان تعریف کرد.");
            if (operations.Any(value => value.Length > 60 || value.Contains('|')))
                throw new FormatException("عنوان عملیات حداکثر ۶۰ نویسه است و نباید نویسهٔ | داشته باشد.");
            string duplicate = operations.GroupBy(value => value, StringComparer.OrdinalIgnoreCase)
                .FirstOrDefault(group => group.Count() > 1)?.Key;
            if (!string.IsNullOrEmpty(duplicate))
                throw new FormatException("نوع عملیات تکراری است: " + duplicate);
            return string.Join(Environment.NewLine, operations);
        }

        public static string SettingKey(string registerCode)
        {
            if (string.Equals(registerCode, WeighbridgeRegister, StringComparison.OrdinalIgnoreCase)) return "Operations_WEIGH";
            if (string.Equals(registerCode, BasketRegister, StringComparison.OrdinalIgnoreCase)) return "Operations_BASKET";
            throw new ArgumentException("دفتر عملیاتی برای فهرست نوع عملیات تعریف نشده است.", nameof(registerCode));
        }

        private static List<string> Parse(string text)
        {
            return (text ?? "").Split(new[] { '\r', '\n' }, StringSplitOptions.RemoveEmptyEntries)
                .Select(value => value.Trim())
                .Where(value => value.Length > 0)
                .ToList();
        }
    }
}
