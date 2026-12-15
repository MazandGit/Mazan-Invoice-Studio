using System;
using System.IO;
using System.Linq;
namespace MazandashtInvoiceStudio.Services
{
    internal static class UpgradeCheck
    {
        internal static void Run(bool fromV08=false)
        {
            var table = Database.LoadInvoices();
            if (table.Rows.Count != 3)
                throw new InvalidOperationException("Expected the three original v0.6 smoke invoices after upgrade.");

            bool exact = false;
            bool normal = false;
            foreach (System.Data.DataRow row in table.Rows)
            {
                var invoice = Database.LoadInvoiceByUid(Convert.ToString(row["شناسه یکتا"]));
                if (invoice.Lines.Count == 2)
                {
                    if (invoice.Lines[0].TarePerBasket != 0.5m ||
                        !invoice.Lines[0].BasketId.HasValue ||
                        invoice.Options.TaxPercent != 7 ||
                        invoice.Options.Currency != "ریال" ||
                        invoice.Options.Freight != 1230)
                        throw new InvalidOperationException("v0.6 invoice snapshot after rial normalization mismatch: number=" + invoice.InvoiceNumber +
                            "; tare=" + invoice.Lines[0].TarePerBasket.ToString(System.Globalization.CultureInfo.InvariantCulture) +
                            "; basketId=" + (invoice.Lines[0].BasketId.HasValue ? invoice.Lines[0].BasketId.Value.ToString() : "null") +
                            "; tax=" + invoice.Options.TaxPercent.ToString(System.Globalization.CultureInfo.InvariantCulture) +
                            "; freight=" + invoice.Options.Freight.ToString(System.Globalization.CultureInfo.InvariantCulture) +
                            "; lines=" + invoice.Lines.Count);
                    continue;
                }
                if (invoice.Lines.Count != 1)
                    throw new InvalidOperationException("Upgrade changed original invoice line counts.");

                var line = invoice.Lines[0];
                if (line.Amount == 0.2m && line.TarePerBasket == 0.1m && line.GrossWeight == 0.3m && line.Price == 1m) exact = true;
                if (line.Amount == 930000m && invoice.Balance == 825000m && line.TarePerBasket == 0.5m &&
                    line.Price == 10000m && invoice.DiscountAmount == 10000m && invoice.ExtraCost == 5000m &&
                    invoice.Paid == 100000m && invoice.Options.Currency == "ریال") normal = true;
                if (line.BasketId.HasValue || line.CargoId.HasValue)
                    throw new InvalidOperationException("Upgrade guessed historical catalog references.");
            }

            foreach(System.Data.DataRow row in table.Rows)
            {
                var old=Database.LoadInvoiceByUid(Convert.ToString(row["شناسه یکتا"]));
                if(old.Payments.Any(payment=>payment.ConfirmationState!=(fromV08?"confirmed":"legacy")))throw new InvalidOperationException("Upgrade invented confirmation for an old payment.");
            }
            if(!Directory.GetFiles(DatabaseBackupService.BackupDirectory,"BeforeSettlement-v7-*.db").Any())throw new InvalidOperationException("Settlement migration backup is missing.");
            var smokeCargo = Catalog.Loads().FirstOrDefault(item => item.Name == "UI smoke cargo");
            var product = smokeCargo == null ? null : Catalog.Baskets(smokeCargo.Id).FirstOrDefault();
            bool v6Backup = Directory.GetFiles(DatabaseBackupService.BackupDirectory, "BeforeCatalogProducts-v6-*.db").Length > 0;
            if (!exact || !normal || !v6Backup || product == null ||
                string.IsNullOrWhiteSpace(product.ProductName) || product.ColorHex != "#D8E1E8")
                throw new InvalidOperationException("Upgrade did not preserve v0.6 invoices and migrate basket color/product definitions.");

            File.WriteAllText(Path.Combine(Database.DataDirectory, "upgrade-test.log"),
                "PASS previous installation to v0.8; legacy Toman money converted to rial, exact decimals, catalog products, basket color, snapshots and v6/v7 backups and legacy settlement preserved");
        }
    }
}
