using System;
using System.Globalization;

namespace MazandashtInvoiceStudio.Core
{
    public static class PrintColumnLayout
    {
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
