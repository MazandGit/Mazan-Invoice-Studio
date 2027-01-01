using System;
using System.Collections.Generic;
using System.Linq;
using System.Text.RegularExpressions;

namespace MazandashtInvoiceStudio.Services
{
    /// <summary>
    /// Expands text-only placeholders in a user-configured invoice footer.
    /// Unknown or misspelled placeholders are kept verbatim for safe, visible review.
    /// </summary>
    public static class InvoiceFooterTemplate
    {
        private static readonly Regex Placeholder = new Regex(@"\{(?<key>[^{}\r\n]+)\}",
            RegexOptions.Compiled | RegexOptions.CultureInvariant);

        public static string Expand(string template, IDictionary<string, string> values)
        {
            if (template == null) return "";
            if (values == null) throw new ArgumentNullException(nameof(values));

            var normalizedValues = new Dictionary<string, string>(StringComparer.Ordinal);
            foreach (KeyValuePair<string, string> value in values)
            {
                string key = NormalizeKey(value.Key);
                if (key.Length > 0) normalizedValues[key] = value.Value ?? "";
            }

            return Placeholder.Replace(template, match =>
            {
                string key = NormalizeKey(match.Groups["key"].Value);
                return normalizedValues.TryGetValue(key, out string replacement) ? replacement : match.Value;
            });
        }

        private static string NormalizeKey(string key)
        {
            return new string((key ?? "").Trim()
                .Where(character => !char.IsWhiteSpace(character) && character != '\u200c' &&
                    character != '_' && character != '-')
                .ToArray()).ToUpperInvariant();
        }
    }
}
