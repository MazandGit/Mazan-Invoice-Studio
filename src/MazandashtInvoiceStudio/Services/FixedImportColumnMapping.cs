using System;
using System.Collections.Generic;
using System.Data;
using System.Linq;

namespace MazandashtInvoiceStudio.Services
{
    /// <summary>Builds stable destination-first mappings while keeping unselected source columns explicit.</summary>
    public static class FixedImportColumnMapping
    {
        public static Dictionary<string, string> SuggestDestinations(
            IEnumerable<KeyValuePair<string, string>> destinations,
            IDictionary<string, string> sourceToDestination,
            string extraDestinationKey)
        {
            if (destinations == null) throw new ArgumentNullException(nameof(destinations));
            if (sourceToDestination == null) throw new ArgumentNullException(nameof(sourceToDestination));

            var result = new Dictionary<string, string>(StringComparer.Ordinal);
            foreach (KeyValuePair<string, string> destination in destinations)
            {
                if (string.IsNullOrWhiteSpace(destination.Key) || destination.Key == extraDestinationKey) continue;
                if (!result.ContainsKey(destination.Key)) result.Add(destination.Key, "");
            }

            foreach (KeyValuePair<string, string> suggestion in sourceToDestination)
            {
                if (string.IsNullOrWhiteSpace(suggestion.Value) || suggestion.Value == extraDestinationKey || !result.ContainsKey(suggestion.Value)) continue;
                if (string.IsNullOrWhiteSpace(result[suggestion.Value])) result[suggestion.Value] = suggestion.Key;
            }
            return result;
        }

        /// <summary>
        /// Converts one source choice per fixed destination back to the source-oriented dictionary
        /// consumed by the ledger importers. Every unselected source column is either preserved or ignored.
        /// </summary>
        public static Dictionary<string, string> ToSourceDestinations(
            DataTable source,
            IDictionary<string, string> destinationToSource,
            string unselectedDestinationKey)
        {
            if (source == null) throw new ArgumentNullException(nameof(source));
            if (destinationToSource == null) throw new ArgumentNullException(nameof(destinationToSource));

            var sourceHeaders = new HashSet<string>(source.Columns.Cast<DataColumn>().Select(column => column.ColumnName), StringComparer.Ordinal);
            var result = sourceHeaders.ToDictionary(header => header, _ => unselectedDestinationKey ?? "", StringComparer.Ordinal);
            var usedSources = new HashSet<string>(StringComparer.Ordinal);

            foreach (KeyValuePair<string, string> selection in destinationToSource)
            {
                string sourceHeader = selection.Value;
                if (string.IsNullOrWhiteSpace(sourceHeader)) continue;
                if (string.IsNullOrWhiteSpace(selection.Key))
                    throw new FormatException("فیلد مقصد ثابت معتبر نیست.");
                if (!sourceHeaders.Contains(sourceHeader))
                    throw new FormatException("ستون مبدأ انتخاب‌شده در فایل وجود ندارد: " + sourceHeader);
                if (!usedSources.Add(sourceHeader))
                    throw new FormatException("ستون مبدأ «" + sourceHeader + "» هم‌زمان برای چند فیلد مقصد انتخاب شده است.");
                result[sourceHeader] = selection.Key;
            }
            return result;
        }
    }
}
