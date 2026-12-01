using System;
using System.Windows.Media;

namespace MazandashtInvoiceStudio
{
    internal static class AppTypography
    {
        internal static FontFamily Resolve(string name = "Vazirmatn") =>
            string.IsNullOrWhiteSpace(name) || name == "Vazirmatn"
                ? new FontFamily(new Uri("pack://application:,,,/MazandashtInvoiceStudio;component/"), "./Assets/Fonts/#Vazirmatn")
                : new FontFamily(name);
    }
}
