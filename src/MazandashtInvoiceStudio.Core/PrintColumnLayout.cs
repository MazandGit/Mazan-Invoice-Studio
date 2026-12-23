using System;
using System.Globalization;

namespace MazandashtInvoiceStudio.Core
{
    public static class PrintColumnLayout
    {
        private static readonly double[] A4Widths = {34,180,58,70,75,72,88};
        private static readonly double[] A5Widths = {18,82,32,42,42,38,48};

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

        // Paper settings always describe all seven logical columns, including hidden ones.
        public static double[] Parse(string setting, double[] fallback)
        {
            if (fallback == null || fallback.Length != 7) throw new ArgumentException("Seven fallback widths are required.", nameof(fallback));
            var parts = (setting ?? "").Split(',');
            var result = new double[7];
            if (parts.Length != 7) return (double[])fallback.Clone();
            for (int i = 0; i < result.Length; i++)
            {
                if (!double.TryParse(parts[i], NumberStyles.Number, CultureInfo.InvariantCulture, out result[i]) ||
                    double.IsNaN(result[i]) || double.IsInfinity(result[i]) || result[i] < 12 || result[i] > 400)
                    return (double[])fallback.Clone();
            }
            return result;
        }

        public static int PaperIndex(int style)
        {
            switch (style)
            {
                case -1: return 0;
                case 0: return 1;
                case 2: return 2;
                case 3: return 3;
                case 6: return 4;
                case 7: return 5;
                case 8: return 6;
                default: throw new ArgumentOutOfRangeException(nameof(style));
            }
        }
    }
}
