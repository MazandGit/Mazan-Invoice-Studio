using System;
using System.Data.SQLite;
using System.Globalization;
using System.IO;

namespace MazandashtInvoiceStudio.Services
{
    internal static class WeighbridgeInvoiceLinkUpgradeSmoke
    {
        private const string InvoiceUid = "WB-LINK-V24-SMOKE-INVOICE";
        private const string FirstRecordId = "WB-LINK-V24-SMOKE-ROW-1";

        internal static void Run()
        {
            string originalDirectory = Environment.GetEnvironmentVariable("MAZAN_INVOICE_DATA_DIR");
            string root = Path.Combine(Path.GetTempPath(), "Mazan-Weighbridge-Link-v24-Smoke-" + Guid.NewGuid().ToString("N"));
            Directory.CreateDirectory(root);
            try
            {
                string successDirectory = Path.Combine(root, "success");
                Environment.SetEnvironmentVariable("MAZAN_INVOICE_DATA_DIR", successDirectory);
                CreateV23Fixture();
                WeighbridgeInvoiceLinkUpgrade.Migrate();
                AssertVersion(24, "The v24 migration did not advance the synthetic v23 database.");
                AssertRow(FirstRecordId, InvoiceUid, "The existing invoice/weighbridge row link was not preserved.");
                using (var connection = Database.Open())
                using (var command = connection.CreateCommand())
                {
                    command.CommandText = "SELECT COUNT(*) FROM sqlite_master WHERE type='index' AND name='UX_InvoiceLines_WeighbridgeInvoiceUid'";
                    Assert(Convert.ToInt32(command.ExecuteScalar(), CultureInfo.InvariantCulture) == 0,
                        "The old one-row-per-invoice unique index survived v24.");
                    command.CommandText = @"INSERT INTO WeighbridgeRows
(RecordID,EventDateFA,EventTime,OperationDisplay,AccountCode,AccountDisplay,ProductDisplay,BasketCountExact,GrossWeightExact,
 PayloadJson,PayloadHash,WorkflowStatus,InvoiceUid,CreatedAt,UpdatedAt)
VALUES('WB-LINK-V24-SMOKE-ROW-2','1405/01/01','08:00:01','خرید','A-1','حساب آزمایشی','نارنگی','2','20','[]','hash-2','محاسبه نشده',@uid,'now','now')";
                    command.Parameters.AddWithValue("@uid", InvoiceUid);
                    command.ExecuteNonQuery();
                    command.CommandText = "INSERT INTO InvoiceLines(InvoiceUid,WeighbridgeRecordId) VALUES(@uid,'WB-LINK-V24-SMOKE-ROW-2')";
                    command.Parameters.Clear();
                    command.Parameters.AddWithValue("@uid", InvoiceUid);
                    command.ExecuteNonQuery();
                    command.CommandText = "SELECT COUNT(*) FROM WeighbridgeRows WHERE InvoiceUid=@uid";
                    command.Parameters.Clear();
                    command.Parameters.AddWithValue("@uid", InvoiceUid);
                    Assert(Convert.ToInt32(command.ExecuteScalar(), CultureInfo.InvariantCulture) == 2,
                        "The migrated schema refused two purchase weighbridge rows for one invoice.");
                    command.CommandText = "PRAGMA foreign_key_check";
                    command.Parameters.Clear();
                    using (var reader = command.ExecuteReader())
                        Assert(!reader.Read(), "The v24 table rebuild left a broken foreign-key reference.");
                }

                string rollbackDirectory = Path.Combine(root, "rollback");
                Environment.SetEnvironmentVariable("MAZAN_INVOICE_DATA_DIR", rollbackDirectory);
                CreateV23Fixture();
                using (var connection = Database.Open())
                using (var command = connection.CreateCommand())
                {
                    command.CommandText = @"CREATE TRIGGER FailWeighbridgeInvoiceLinkMigration
BEFORE INSERT ON SchemaMigrations WHEN NEW.Version=24
BEGIN SELECT RAISE(ABORT,'synthetic v24 migration failure'); END";
                    command.ExecuteNonQuery();
                }
                bool failedAsExpected = false;
                try { WeighbridgeInvoiceLinkUpgrade.Migrate(); }
                catch (SQLiteException ex)
                {
                    failedAsExpected = ex.Message.IndexOf("synthetic v24 migration failure", StringComparison.OrdinalIgnoreCase) >= 0;
                }
                Assert(failedAsExpected, "The synthetic v24 migration failure did not come from the injected post-DDL rollback guard.");
                AssertVersion(23, "The failed v24 migration advanced the schema version.");
                using (var connection = Database.Open())
                using (var command = connection.CreateCommand())
                {
                    command.CommandText = "SELECT COUNT(*) FROM sqlite_master WHERE type='table' AND name='WeighbridgeRows_v24'";
                    Assert(Convert.ToInt32(command.ExecuteScalar(), CultureInfo.InvariantCulture) == 0,
                        "The failed v24 migration left its temporary weighbridge table behind.");
                    command.CommandText = "SELECT sql FROM sqlite_master WHERE type='table' AND name='WeighbridgeRows'";
                    string originalDefinition = Convert.ToString(command.ExecuteScalar(), CultureInfo.InvariantCulture);
                    Assert((originalDefinition ?? "").IndexOf("InvoiceUid TEXT UNIQUE", StringComparison.OrdinalIgnoreCase) >= 0,
                        "The failed v24 migration changed the original UNIQUE invoice-UID constraint.");
                }
            }
            finally
            {
                Environment.SetEnvironmentVariable("MAZAN_INVOICE_DATA_DIR", originalDirectory);
                try { if (Directory.Exists(root)) Directory.Delete(root, true); }
                catch { }
            }
        }

        private static void CreateV23Fixture()
        {
            Directory.CreateDirectory(Database.DataDirectory);
            using (var connection = Database.Open())
            using (var command = connection.CreateCommand())
            {
                command.CommandText = @"CREATE TABLE SchemaMigrations(Version INTEGER PRIMARY KEY,AppliedAt TEXT NOT NULL,Description TEXT NOT NULL);
INSERT INTO SchemaMigrations VALUES(23,'2026-01-01T00:00:00Z','synthetic v23 fixture');
CREATE TABLE Invoices(Uid TEXT PRIMARY KEY NOT NULL);
CREATE TABLE WeighbridgeRows(
    RecordID TEXT PRIMARY KEY NOT NULL,
    EventDateFA TEXT NOT NULL,
    EventTime TEXT NOT NULL,
    OperationDisplay TEXT NOT NULL,
    AccountCode TEXT NOT NULL DEFAULT '',
    AccountDisplay TEXT NOT NULL DEFAULT '',
    ProductDisplay TEXT NOT NULL,
    BasketCountExact TEXT NOT NULL,
    GrossWeightExact TEXT NOT NULL,
    PayloadJson TEXT NOT NULL,
    PayloadHash TEXT NOT NULL,
    WorkflowStatus TEXT NOT NULL DEFAULT 'محاسبه نشده',
    InvoiceUid TEXT UNIQUE REFERENCES Invoices(Uid) ON DELETE SET NULL,
    CreatedAt TEXT NOT NULL,
    UpdatedAt TEXT NOT NULL,
    CHECK(length(trim(EventDateFA)) > 0),
    CHECK(length(trim(EventTime)) > 0)
);
CREATE UNIQUE INDEX UX_WeighbridgeRows_EventDateTime ON WeighbridgeRows(EventDateFA,EventTime);
CREATE INDEX IX_WeighbridgeRows_AccountDateTime ON WeighbridgeRows(AccountCode,AccountDisplay,EventDateFA,EventTime);
CREATE INDEX IX_WeighbridgeRows_StatusDateTime ON WeighbridgeRows(WorkflowStatus,EventDateFA,EventTime);
CREATE TABLE InvoiceLines(
    Id INTEGER PRIMARY KEY AUTOINCREMENT,
    InvoiceUid TEXT NOT NULL REFERENCES Invoices(Uid) ON DELETE CASCADE,
    WeighbridgeRecordId TEXT REFERENCES WeighbridgeRows(RecordID) ON DELETE SET NULL
);
CREATE UNIQUE INDEX UX_InvoiceLines_WeighbridgeRecordId ON InvoiceLines(WeighbridgeRecordId) WHERE WeighbridgeRecordId IS NOT NULL;
CREATE UNIQUE INDEX UX_InvoiceLines_WeighbridgeInvoiceUid ON InvoiceLines(InvoiceUid) WHERE WeighbridgeRecordId IS NOT NULL;
INSERT INTO Invoices(Uid) VALUES('WB-LINK-V24-SMOKE-INVOICE');
INSERT INTO WeighbridgeRows(RecordID,EventDateFA,EventTime,OperationDisplay,AccountCode,AccountDisplay,ProductDisplay,
 BasketCountExact,GrossWeightExact,PayloadJson,PayloadHash,WorkflowStatus,InvoiceUid,CreatedAt,UpdatedAt)
VALUES('WB-LINK-V24-SMOKE-ROW-1','1405/01/01','08:00:00','خرید','A-1','حساب آزمایشی','پرتقال','1','10','[]','hash-1','محاسبه نشده','WB-LINK-V24-SMOKE-INVOICE','now','now');
INSERT INTO InvoiceLines(InvoiceUid,WeighbridgeRecordId) VALUES('WB-LINK-V24-SMOKE-INVOICE','WB-LINK-V24-SMOKE-ROW-1');";
                command.ExecuteNonQuery();
            }
        }

        private static void AssertVersion(int expected, string message)
        {
            using (var connection = Database.Open())
            using (var command = connection.CreateCommand())
            {
                command.CommandText = "SELECT COALESCE(MAX(Version),0) FROM SchemaMigrations";
                Assert(Convert.ToInt32(command.ExecuteScalar(), CultureInfo.InvariantCulture) == expected, message);
            }
        }

        private static void AssertRow(string recordId, string invoiceUid, string message)
        {
            using (var connection = Database.Open())
            using (var command = connection.CreateCommand())
            {
                command.CommandText = "SELECT InvoiceUid FROM WeighbridgeRows WHERE RecordID=@id";
                command.Parameters.AddWithValue("@id", recordId);
                object value = command.ExecuteScalar();
                Assert(value != null && value != DBNull.Value &&
                    string.Equals(Convert.ToString(value, CultureInfo.InvariantCulture), invoiceUid, StringComparison.Ordinal), message);
            }
        }

        private static void Assert(bool condition, string message)
        {
            if (!condition) throw new InvalidOperationException(message);
        }
    }
}
