using System;
using System.Data;
using System.Data.SQLite;
using System.Globalization;
using System.IO;
using System.Linq;
using MazandashtInvoiceStudio.Models;

namespace MazandashtInvoiceStudio.Services
{
    internal static class OperationalRegisterUpgradeSmoke
    {
        internal static void Run()
        {
            string originalDirectory = Environment.GetEnvironmentVariable("MAZAN_INVOICE_DATA_DIR");
            string originalSkipCatalog = Environment.GetEnvironmentVariable("MAZAN_INVOICE_SKIP_DEFAULT_CATALOG");
            string fixture = Path.Combine(Path.GetTempPath(), "Mazan-Operational-Register-v21-Smoke-" + Guid.NewGuid().ToString("N"));
            Directory.CreateDirectory(fixture);
            try
            {
                Environment.SetEnvironmentVariable("MAZAN_INVOICE_DATA_DIR", fixture);
                Environment.SetEnvironmentVariable("MAZAN_INVOICE_SKIP_DEFAULT_CATALOG", "1");
                Database.Initialize();
                Assert(Database.CurrentSchemaVersion == InvoiceLineEventDateUpgrade.Version,
                    "The isolated database did not reach v27 after the v25 contact-directory, v26 driver-history and v27 event-date snapshot upgrades.");

                using (var connection = Database.Open())
                using (var command = connection.CreateCommand())
                {
                    command.CommandText = "SELECT COUNT(*) FROM RegisterColumns";
                    Assert(Convert.ToInt32(command.ExecuteScalar(), CultureInfo.InvariantCulture) >= 150,
                        "The register catalog did not enumerate database and logical import/journal columns.");
                    command.CommandText = @"SELECT COUNT(*) FROM RegisterColumns
WHERE (RegisterId='WEIGH.EVENT_DATE' AND CommonFieldId=@date)
   OR (RegisterId='BANK.DATE' AND CommonFieldId=@date)
   OR (RegisterId='BASKET.DATE' AND CommonFieldId=@date)
   OR (RegisterId='INVOICE.DATE' AND CommonFieldId=@date)
   OR (RegisterId='WEIGH.EVENT_TIME' AND CommonFieldId=@time)
   OR (RegisterId='BANK.TIME' AND CommonFieldId=@time)
   OR (RegisterId='BASKET.TIME' AND CommonFieldId=@time)";
                    command.Parameters.AddWithValue("@date", CommonRegisterFieldIds.EventDate);
                    command.Parameters.AddWithValue("@time", CommonRegisterFieldIds.EventTime);
                    Assert(Convert.ToInt32(command.ExecuteScalar(), CultureInfo.InvariantCulture) == 7,
                        "Common date/time fields do not share the canonical meaning across their source registers.");
                    command.Parameters.Clear();
                    command.CommandText = "SELECT COUNT(*) FROM RegisterColumnAliases WHERE RegisterId='WEIGH.EVENT_DATE' AND NormalizedAlias=@alias";
                    command.Parameters.Clear();
                    command.Parameters.AddWithValue("@alias", WeighbridgeColumnCatalog.NormalizeHeader("تاریخ"));
                    Assert(Convert.ToInt32(command.ExecuteScalar(), CultureInfo.InvariantCulture) == 1,
                        "Weighbridge import aliases were not connected to their stable Register ID.");
                    command.Parameters.Clear();
                    command.CommandText = @"SELECT COUNT(*) FROM RegisterColumns WHERE
       (RegisterId='BANK.GROUP' AND SourceTable='BankTransactions' AND SourceColumn='GroupName')
    OR (RegisterId='BANK.SUBGROUP' AND SourceTable='BankTransactions' AND SourceColumn='SubgroupName')
    OR (RegisterId='BANK.EXTERNAL_ID' AND SourceTable='BankTransactions' AND SourceColumn='ExternalTransactionId')
    OR (RegisterId='BASKET.SOURCE_ROW' AND SourceTable='BasketTransactions' AND SourceColumn='SourceRowNumber')
    OR (RegisterId='BASKET.EXTERNAL_ID' AND SourceTable='BasketTransactions' AND SourceColumn='ExternalTransactionId')";
                    Assert(Convert.ToInt32(command.ExecuteScalar(), CultureInfo.InvariantCulture) == 5,
                        "Import-only bank/basket fields were not mapped to their physical source columns.");
                    command.CommandText = @"SELECT COUNT(*) FROM RegisterColumns
WHERE (RegisterId='BANK.AMOUNT' AND SourceTable='BankTransactions' AND SourceColumn='AmountExact')
   OR (RegisterId='BANK.PHYSICAL_AMOUNT' AND SourceTable='BankTransactions' AND SourceColumn='Amount')";
                    Assert(Convert.ToInt32(command.ExecuteScalar(), CultureInfo.InvariantCulture) == 2,
                        "The exact bank amount and legacy REAL storage column did not receive distinct register identities.");

                    var tables = new System.Collections.Generic.List<string>();
                    command.CommandText = "SELECT name FROM sqlite_master WHERE type='table' AND name NOT LIKE 'sqlite_%' ORDER BY name";
                    using (var reader = command.ExecuteReader()) while (reader.Read()) tables.Add(reader.GetString(0));
                    foreach (string table in tables)
                    {
                        var columns = new System.Collections.Generic.List<string>();
                        using (var schema = connection.CreateCommand())
                        {
                            schema.CommandText = "PRAGMA table_info(\"" + table.Replace("\"", "\"\"") + "\")";
                            using (var reader = schema.ExecuteReader())
                                while (reader.Read()) columns.Add(Convert.ToString(reader["name"], CultureInfo.InvariantCulture));
                        }
                        foreach (string column in columns)
                        {
                            using (var lookup = connection.CreateCommand())
                            {
                                lookup.CommandText = "SELECT COUNT(*) FROM RegisterColumns WHERE SourceTable=@table AND SourceColumn=@column";
                                lookup.Parameters.AddWithValue("@table", table);
                                lookup.Parameters.AddWithValue("@column", column);
                                Assert(Convert.ToInt32(lookup.ExecuteScalar(), CultureInfo.InvariantCulture) > 0,
                                    "A physical database column has no Register ID: " + table + "." + column);
                            }
                        }
                    }

                    command.Parameters.Clear();
                    command.CommandText = "UPDATE RegisterColumns SET JournalOrder=5 WHERE RegisterId='JOURNAL.DOCUMENT_NUMBER'";
                    command.ExecuteNonQuery();
                    command.CommandText = "UPDATE RegisterColumns SET JournalOrder=6 WHERE RegisterId='JOURNAL.DATE'";
                    command.ExecuteNonQuery();
                }

                string paymentKey = Guid.NewGuid().ToString("N");
                var invoice = new Invoice
                {
                    InvoiceNumber = "REG-CATALOG-SMOKE",
                    IssueDate = DateTime.Today,
                    CustomerName = "طرف حساب آزمون رجیستر",
                    CustomerCode = "REG-CATALOG-PARTY",
                    Status = "صادرشده",
                    ManualNetAmount = 1000m,
                    Options = new InvoiceOptions { Kind = "sale", Currency = "تومان" }
                };
                invoice.Lines.Add(new InvoiceLine { ProductName = "محصول آزمون رجیستر", GrossWeight = 10m, Price = 100m });
                invoice.Payments.Add(new Payment
                {
                    EvidenceKey = paymentKey, Method = "نقدی", Amount = 100m,
                    PaymentDate = DateTime.Today, ConfirmationState = "confirmed"
                });
                Database.SaveInvoice(invoice);

                DataTable journal = PaymentJournal.Load();
                Assert(journal.Columns[0].ColumnName == "شماره سند" && journal.Columns[1].ColumnName == "تاریخ" &&
                    Convert.ToString(journal.Columns[0].ExtendedProperties["RegisterId"], CultureInfo.InvariantCulture) == "JOURNAL.DOCUMENT_NUMBER" &&
                    Convert.ToBoolean(journal.Columns["شناسه رجیستر مبدأ"].ExtendedProperties["JournalVisible"], CultureInfo.InvariantCulture) == false &&
                    Convert.ToBoolean(journal.Columns["تاریخ"].ExtendedProperties["JournalVisible"], CultureInfo.InvariantCulture),
                    "The journal did not apply persisted Register ID order and visibility metadata.");
                DataRow invoiceRow = journal.Rows.Cast<DataRow>().Single(row =>
                    Convert.ToString(row["شناسه نوع رویداد روزنامه"], CultureInfo.InvariantCulture) == "JOURNAL.INVOICE.SALE");
                DataRow paymentRow = journal.Rows.Cast<DataRow>().Single(row =>
                    Convert.ToString(row["شناسه رجیستر مبدأ"], CultureInfo.InvariantCulture) == "INVOICE_PAYMENT");
                Assert(Convert.ToString(invoiceRow["شناسه رکورد مبدأ"], CultureInfo.InvariantCulture) == invoice.Uid &&
                    Convert.ToString(invoiceRow["شناسه رجیستر مبدأ"], CultureInfo.InvariantCulture) == "INVOICE" &&
                    Convert.ToString(paymentRow["شناسه رکورد مبدأ"], CultureInfo.InvariantCulture) == paymentKey &&
                    Convert.ToString(paymentRow["شناسه رجیستر والد"], CultureInfo.InvariantCulture) == "INVOICE" &&
                    Convert.ToString(paymentRow["شناسه رکورد والد"], CultureInfo.InvariantCulture) == invoice.Uid,
                    "Journal rows lost the stable source-record link for the invoice or its payment.");
                Assert(journal.Rows.Count == 2,
                    "The journal introduced a duplicate source row while projecting invoice and payment records.");

                using (var connection = Database.Open())
                using (var command = connection.CreateCommand())
                {
                    command.CommandText = "CREATE TABLE RegisterRefreshSmoke(StableKey TEXT NOT NULL,FutureColumn INTEGER NOT NULL DEFAULT 0)";
                    command.ExecuteNonQuery();
                }
                OperationalRegisterUpgrade.Migrate();
                using (var connection = Database.Open())
                using (var command = connection.CreateCommand())
                {
                    command.CommandText = "SELECT COUNT(*) FROM RegisterColumns WHERE RegisterId IN ('REGISTER_REFRESH_SMOKE.STABLE_KEY','REGISTER_REFRESH_SMOKE.FUTURE_COLUMN')";
                    Assert(Convert.ToInt32(command.ExecuteScalar(), CultureInfo.InvariantCulture) == 2,
                        "A future schema column was not assigned a stable Register ID during catalog refresh.");
                    command.CommandText = "SELECT COUNT(*) FROM SchemaMigrations WHERE Version=21";
                    Assert(Convert.ToInt32(command.ExecuteScalar(), CultureInfo.InvariantCulture) == 1,
                        "Refreshing physical columns changed or duplicated the schema version marker.");
                }

                int backupCount = Directory.GetFiles(DatabaseBackupService.BackupDirectory,
                    "BeforeOperationalRegisterCatalog-v21-*.db").Length;
                using (var connection = Database.Open())
                using (var command = connection.CreateCommand())
                {
                    command.CommandText = "DROP TABLE RegisterColumnAliases; DROP TABLE RegisterColumns; DELETE FROM SchemaMigrations WHERE Version>=21";
                    command.ExecuteNonQuery();
                    command.CommandText = @"CREATE TRIGGER FailOperationalRegisterV21
BEFORE INSERT ON SchemaMigrations WHEN NEW.Version=21
BEGIN SELECT RAISE(ABORT,'synthetic operational-register migration rollback'); END";
                    command.ExecuteNonQuery();
                }
                bool rolledBack = false;
                try { OperationalRegisterUpgrade.Migrate(); }
                catch (Exception) { rolledBack = true; }
                Assert(rolledBack, "The synthetic v21 migration rollback fixture unexpectedly succeeded.");
                using (var connection = Database.Open())
                using (var command = connection.CreateCommand())
                {
                    command.CommandText = "SELECT COALESCE(MAX(Version),0) FROM SchemaMigrations";
                    Assert(Convert.ToInt32(command.ExecuteScalar(), CultureInfo.InvariantCulture) == BusinessOperationsUpgrade.Version,
                        "The failed v21 migration advanced its schema marker.");
                    command.CommandText = "SELECT COUNT(*) FROM sqlite_master WHERE type='table' AND name IN ('RegisterColumns','RegisterColumnAliases')";
                    Assert(Convert.ToInt32(command.ExecuteScalar(), CultureInfo.InvariantCulture) == 0,
                        "The failed v21 migration left partial catalog tables behind.");
                    command.CommandText = "DROP TRIGGER FailOperationalRegisterV21";
                    command.ExecuteNonQuery();
                }
                OperationalRegisterUpgrade.Migrate();
                using (var connection = Database.Open())
                using (var command = connection.CreateCommand())
                {
                    command.CommandText = "SELECT COUNT(*) FROM SchemaMigrations WHERE Version=21";
                    Assert(Convert.ToInt32(command.ExecuteScalar(), CultureInfo.InvariantCulture) == 1,
                        "The v21 migration did not recover cleanly after its rollback test.");
                }
                Assert(Directory.GetFiles(DatabaseBackupService.BackupDirectory,
                    "BeforeOperationalRegisterCatalog-v21-*.db").Length >= backupCount + 2,
                    "The failed and recovered v21 migration attempts did not both create backups.");
            }
            finally
            {
                Environment.SetEnvironmentVariable("MAZAN_INVOICE_DATA_DIR", originalDirectory);
                Environment.SetEnvironmentVariable("MAZAN_INVOICE_SKIP_DEFAULT_CATALOG", originalSkipCatalog);
                try { if (Directory.Exists(fixture)) Directory.Delete(fixture, true); }
                catch { }
            }
        }

        private static void Assert(bool condition, string message)
        {
            if (!condition) throw new InvalidOperationException(message);
        }
    }
}
