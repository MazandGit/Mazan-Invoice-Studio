using System.Collections.ObjectModel;
using System.Data.SQLite;
using MazandashtInvoiceStudio.Services;

namespace MazandashtInvoiceStudio
{
    public static class PaymentMethods
    {
        public static ObservableCollection<string> Items { get; } = new ObservableCollection<string>();

        public static void Reload()
        {
            Items.Clear();
            using (var connection = Database.Open())
            using (var command = connection.CreateCommand())
            {
                command.CommandText = "SELECT Name FROM PaymentMethodCatalog WHERE IsActive=1 ORDER BY SortOrder,Name";
                using (var reader = command.ExecuteReader())
                    while (reader.Read()) Items.Add(reader.GetString(0));
            }
        }
    }
}
