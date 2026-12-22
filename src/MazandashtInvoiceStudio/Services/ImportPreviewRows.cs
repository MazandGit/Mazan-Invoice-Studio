using System;
using System.Data;

namespace MazandashtInvoiceStudio.Services
{
    /// <summary>Limits UI-bound previews while retaining full source and commit data in each plan.</summary>
    internal static class ImportPreviewRows
    {
        internal const int MaximumDisplayedRows = 300;

        internal static DataTable FirstRows(DataTable source)
        {
            if (source == null) throw new ArgumentNullException(nameof(source));
            if (source.Rows.Count <= MaximumDisplayedRows) return source;

            var display = source.Clone();
            for (int index = 0; index < MaximumDisplayedRows; index++)
                display.ImportRow(source.Rows[index]);
            return display;
        }

    }
}
