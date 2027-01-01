using System;
using System.Globalization;

namespace MazandashtInvoiceStudio.Core
{
    public static class PrintColumnLayout
    {
        private static readonly double[] A4Widths = {34,180,58,58,70,75,72,88};
        private static readonly double[] A5Widths = {18,82,36,32,42,42,38,48};

        public static string SettingKey(string paper)
        {
            switch ((paper ?? "").Trim().ToUpperInvariant())
            {
                case "A5": return "PrintColumnWidthsA5";
                case "A3": return "PrintColumnWidthsA3";
                case "LETTER": return "PrintColumnWidthsLetter";
                case "CUSTOM": return "PrintColumnWidthsCustom";
                default: return "PrintColumnWidthsA4";
            }
        }

        public static string PaperProfileSettingKey(string setting, string paper)
        {
            if (string.IsNullOrWhiteSpace(setting)) throw new ArgumentException("A paper-profile setting name is required.", nameof(setting));
            string suffix;
            switch ((paper ?? "").Trim().ToUpperInvariant())
            {
                case "A5": suffix = "A5"; break;
                case "A3": suffix = "A3"; break;
                case "LETTER": suffix = "Letter"; break;
                case "CUSTOM": suffix = "Custom"; break;
                default: suffix = "A4"; break;
            }
            return setting.Trim() + suffix;
        }

        public static double[] DefaultWidths(string paper) =>
            (double[])(string.Equals((paper ?? "").Trim(), "A5", StringComparison.OrdinalIgnoreCase) ? A5Widths : A4Widths).Clone();

        public static string DefaultWidthsText(string paper) =>
            string.Join(",", Array.ConvertAll(DefaultWidths(paper), value => value.ToString("0.##", CultureInfo.InvariantCulture)));

        // Paper settings always describe all eight logical columns, including hidden ones.
        // Seven-value settings from previous releases describe row/product/count/gross/net/price/amount.
        // The event-date column was inserted before count, so shift those legacy widths right by one
        // after product and use the paper default for date until the user saves the profile again.
        public static double[] Parse(string setting, double[] fallback)
        {
            if (fallback == null || fallback.Length != 8) throw new ArgumentException("Eight fallback widths are required.", nameof(fallback));
            var parts = (setting ?? "").Split(',');
            if (parts.Length != 7 && parts.Length != 8) return (double[])fallback.Clone();
            var parsed = new double[parts.Length];
            for (int i = 0; i < parts.Length; i++)
            {
                if (!double.TryParse(parts[i], NumberStyles.Number, CultureInfo.InvariantCulture, out parsed[i]) ||
                    double.IsNaN(parsed[i]) || double.IsInfinity(parsed[i]) || parsed[i] < 12 || parsed[i] > 400)
                    return (double[])fallback.Clone();
            }
            var result = (double[])fallback.Clone();
            if (parts.Length == 8)
            {
                Array.Copy(parsed, result, parsed.Length);
                return result;
            }
            result[0] = parsed[0];
            result[1] = parsed[1];
            Array.Copy(parsed, 2, result, 3, parsed.Length - 2);
            return result;
        }

        public static int PaperIndex(int style)
        {
            switch (style)
            {
                case -1: return 0;
                case 0: return 1;
                case 11: return 2;
                case 2: return 3;
                case 3: return 4;
                case 6: return 5;
                case 7: return 6;
                case 8: return 7;
                default: throw new ArgumentOutOfRangeException(nameof(style));
            }
        }
    }
}
