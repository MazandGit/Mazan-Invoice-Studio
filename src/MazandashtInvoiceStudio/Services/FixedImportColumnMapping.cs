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
        /// Validates a destination-first many-to-many selection. Any number of source headers may feed
        /// one destination, and a source header may be reused for more than one destination.
        /// Unselected columns are intentionally omitted so the importer can preserve them as extras.
        /// </summary>
        public static Dictionary<string, List<string>> ToMultipleSourceDestinations(
            DataTable source,
            IDictionary<string, IEnumerable<string>> destinationToSources)
        {
            if (source == null) throw new ArgumentNullException(nameof(source));
            if (destinationToSources == null) throw new ArgumentNullException(nameof(destinationToSources));

            var sourceHeaders = new HashSet<string>(source.Columns.Cast<DataColumn>().Select(column => column.ColumnName), StringComparer.Ordinal);
            var result = new Dictionary<string, List<string>>(StringComparer.Ordinal);
            foreach (KeyValuePair<string, IEnumerable<string>> selection in destinationToSources)
            {
                if (string.IsNullOrWhiteSpace(selection.Key))
                    throw new FormatException("فیلد مقصد ثابت معتبر نیست.");
                var selectedHeaders = new List<string>();
                var seen = new HashSet<string>(StringComparer.Ordinal);
                foreach (string sourceHeader in selection.Value ?? Enumerable.Empty<string>())
                {
                    if (string.IsNullOrWhiteSpace(sourceHeader)) continue;
                    if (!sourceHeaders.Contains(sourceHeader))
                        throw new FormatException("ستون مبدأ انتخاب‌شده در فایل وجود ندارد: " + sourceHeader);
                    if (seen.Add(sourceHeader)) selectedHeaders.Add(sourceHeader);
                }
                result[selection.Key] = selectedHeaders;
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
