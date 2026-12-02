using System;
using System.Collections.Concurrent;
using System.Windows.Media;

namespace MazandashtInvoiceStudio
{
    internal static class AppTypography
    {
        private const string EmbeddedFontName = "Vazirmatn";
        private static readonly ConcurrentDictionary<string, FontFamily> Families =
            new ConcurrentDictionary<string, FontFamily>(StringComparer.OrdinalIgnoreCase);

        internal static FontFamily Resolve(string name = EmbeddedFontName)
        {
            string key = string.IsNullOrWhiteSpace(name) ? EmbeddedFontName : name.Trim();
            if (string.Equals(key, EmbeddedFontName, StringComparison.OrdinalIgnoreCase))
                key = EmbeddedFontName;

            return Families.GetOrAdd(key, CreateFamily);
        }

        private static FontFamily CreateFamily(string name)
        {
            return string.Equals(name, EmbeddedFontName, StringComparison.OrdinalIgnoreCase)
                ? new FontFamily(new Uri("pack://application:,,,/MazandashtInvoiceStudio;component/"), "./Assets/Fonts/#Vazirmatn")
                : new FontFamily(name);
        }
    }
}
