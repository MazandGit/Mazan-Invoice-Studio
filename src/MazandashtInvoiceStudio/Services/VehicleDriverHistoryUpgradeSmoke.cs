using System;
using System.Data;
using System.Data.SQLite;
using System.Collections.Generic;
using System.Globalization;
using System.IO;

namespace MazandashtInvoiceStudio.Services
{
    internal static class VehicleDriverHistoryUpgradeSmoke
    {
        private const string LegacyPlate = "12 ب 345 67";
        private const string LegacyName = "رانندهٔ قدیمی مهاجرت";
        private const string LegacyPhone = "09121234567";
        private const string LegacyRowRecordId = "V26-LEGACY-DRIVER-ROW";
        private const string LegacyRowDriverName = "رانندهٔ ذخیره‌شده در ردیف قدیمی";
        private const string LegacyRowDriverPhone = "09129998877";

        internal static void Run()
        {
            string originalDirectory = Environment.GetEnvironmentVariable("MAZAN_INVOICE_DATA_DIR");
            string originalSkipCatalog = Environment.GetEnvironmentVariable("MAZAN_INVOICE_SKIP_DEFAULT_CATALOG");
            string fixture = Path.Combine(Path.GetTempPath(), "Mazan-Vehicle-Driver-History-v26-Smoke-" + Guid.NewGuid().ToString("N"));
            Directory.CreateDirectory(fixture);
            try
            {
                Environment.SetEnvironmentVariable("MAZAN_INVOICE_DATA_DIR", fixture);
                Environment.SetEnvironmentVariable("MAZAN_INVOICE_SKIP_DEFAULT_CATALOG", "1");
                Database.Initialize();
                ResetToV25WithLegacyDriver();

                using (var connection = Database.Open())
                using (var command = connection.CreateCommand())
                {
                    command.CommandText = @"CREATE TRIGGER FailVehicleDriverHistoryV26
BEFORE INSERT ON SchemaMigrations WHEN NEW.Version=26
BEGIN SELECT RAISE(ABORT,'synthetic vehicle-driver history migration rollback'); END";
                    command.ExecuteNonQuery();
                }

                int backupsBefore = HistoryBackupCount();
                bool rolledBack = false;
                try { VehicleDriverHistoryUpgrade.Migrate(); }
                catch (Exception) { rolledBack = true; }
                Assert(rolledBack, "The injected v26 migration failure unexpectedly succeeded.");
                Assert(SchemaVersion() == ContactBookUpgrade.Version,
                    "A failed v26 history migration advanced the schema marker.");
                using (var connection = Database.Open())
                using (var command = connection.CreateCommand())
                {
                    command.CommandText = "SELECT COUNT(*) FROM sqlite_master WHERE type='table' AND name='VehicleDriverHistory'";
                    Assert(Convert.ToInt32(command.ExecuteScalar(), CultureInfo.InvariantCulture) == 0,
                        "The failed v26 migration left a partial vehicle-driver history table.");
                    command.CommandText = "SELECT COUNT(*) FROM VehicleDrivers WHERE VehiclePlate=@plate AND DriverName=@name AND DriverPhone=@phone";
                    command.Parameters.AddWithValue("@plate", LegacyPlate);
                    command.Parameters.AddWithValue("@name", LegacyName);
                    command.Parameters.AddWithValue("@phone", LegacyPhone);
                    Assert(Convert.ToInt32(command.ExecuteScalar(), CultureInfo.InvariantCulture) == 1,
                        "The failed v26 migration changed the legacy plate/driver cache.");
                    command.Parameters.Clear();
                    command.CommandText = "SELECT PayloadJson,PayloadHash FROM WeighbridgeRows WHERE RecordID=@id";
                    command.Parameters.AddWithValue("@id", LegacyRowRecordId);
                    using (var reader = command.ExecuteReader())
                    {
                        Assert(reader.Read(), "The failed v26 migration removed a legacy weighbridge row.");
                        IDictionary<string, string> payload = WeighbridgeImportService.ReadStoredPayload(reader.GetString(0), reader.GetString(1));
                        Assert(payload.ContainsKey("EXTRA:Driver") && !payload.ContainsKey("WEIGH.DRIVER_NAME"),
                            "The failed v26 migration partially changed the legacy row payload.");
                    }
                    command.Parameters.Clear();
                    command.CommandText = "DROP TRIGGER FailVehicleDriverHistoryV26";
                    command.ExecuteNonQuery();
                }

                VehicleDriverHistoryUpgrade.Migrate();
                Assert(SchemaVersion() == VehicleDriverHistoryUpgrade.Version,
                    "The recovered v26 migration did not advance the schema marker.");
                VehicleDriverRecord migrated = VehicleDriverService.Find("۱۲ ب ۳۴۵ ۶۷");
                Assert(migrated != null && migrated.VehiclePlate == LegacyPlate && migrated.DriverName == LegacyName &&
                    migrated.DriverPhone == LegacyPhone,
                    "The v26 migration did not preserve and normalize the legacy plate/driver combination.");
                Assert(HistoryCount(LegacyPlate) == 2,
                    "The v26 migration did not preserve the legacy cache and the distinct driver combination stored in an older weighbridge row.");
                Assert(ContactCount(VehicleDriverService.BuildContactSourceKey(LegacyPlate, LegacyName, LegacyPhone)) == 1 &&
                    ContactCount(VehicleDriverService.BuildContactSourceKey(LegacyPlate, LegacyRowDriverName, LegacyRowDriverPhone)) == 1 &&
                    ContactCount(LegacyPlate) == 0,
                    "The v26 migration did not convert the legacy driver contact and old row-level driver fields to combination-specific keys.");
                using (var connection = Database.Open())
                using (var command = connection.CreateCommand())
                {
                    command.CommandText = "SELECT PayloadJson,PayloadHash FROM WeighbridgeRows WHERE RecordID=@id";
                    command.Parameters.AddWithValue("@id", LegacyRowRecordId);
                    using (var reader = command.ExecuteReader())
                    {
                        Assert(reader.Read(), "The v26 migration removed an existing weighbridge row.");
                        IDictionary<string, string> payload = WeighbridgeImportService.ReadStoredPayload(reader.GetString(0), reader.GetString(1));
                        Assert(payload.ContainsKey("WEIGH.DRIVER_NAME") && payload["WEIGH.DRIVER_NAME"] == LegacyRowDriverName &&
                            payload.ContainsKey("WEIGH.DRIVER_PHONE") && payload["WEIGH.DRIVER_PHONE"] == LegacyRowDriverPhone &&
                            !payload.ContainsKey("EXTRA:Driver") && !payload.ContainsKey("EXTRA:Driver Mobile"),
                            "The v26 migration did not move legacy extra driver values into canonical fields on their original weighbridge row.");
                    }
                    command.Parameters.Clear();
                    command.CommandText = "SELECT COUNT(*) FROM OperationEvents WHERE ReferenceID=@id AND EventType='WEIGH_DRIVER_FIELDS_CANONICALIZED'";
                    command.Parameters.AddWithValue("@id", LegacyRowRecordId);
                    Assert(Convert.ToInt32(command.ExecuteScalar(), CultureInfo.InvariantCulture) == 1,
                        "The v26 legacy-row payload conversion did not add an audit event.");
                }

                const string latestName = "رانندهٔ جدید پس از مهاجرت";
                const string latestPhone = "09129876543";
                VehicleDriverService.Save(LegacyPlate, latestName, latestPhone);
                VehicleDriverRecord latest = VehicleDriverService.Find(LegacyPlate);
                Assert(latest != null && latest.DriverName == latestName && latest.DriverPhone == latestPhone &&
                    HistoryCount(LegacyPlate) == 3,
                    "The first post-migration driver edit did not become the latest while retaining every earlier combination.");
                Assert(ContactCount(VehicleDriverService.BuildContactSourceKey(LegacyPlate, LegacyName, LegacyPhone)) == 1 &&
                    ContactCount(VehicleDriverService.BuildContactSourceKey(LegacyPlate, LegacyRowDriverName, LegacyRowDriverPhone)) == 1 &&
                    ContactCount(VehicleDriverService.BuildContactSourceKey(LegacyPlate, latestName, latestPhone)) == 1,
                    "The unified contact directory did not preserve all pre- and post-migration driver combinations.");

                int backupsAfterMigration = HistoryBackupCount();
                VehicleDriverHistoryUpgrade.Migrate();
                Assert(HistoryBackupCount() == backupsAfterMigration && backupsAfterMigration == backupsBefore + 2,
                    "The v26 history migration was not retryable/idempotent or did not take a backup before each attempt.");
                File.WriteAllText(Path.Combine(Database.DataDirectory, "vehicle-driver-history-v26-smoke.log"),
                    "PASS v25-to-v26 driver history migration, rollback, backup, legacy contact conversion, append-only combinations and latest-driver lookup");
            }
            finally
            {
                Environment.SetEnvironmentVariable("MAZAN_INVOICE_DATA_DIR", originalDirectory);
                Environment.SetEnvironmentVariable("MAZAN_INVOICE_SKIP_DEFAULT_CATALOG", originalSkipCatalog);
                try { if (Directory.Exists(fixture)) Directory.Delete(fixture, true); }
                catch { }
            }
        }

        private static void ResetToV25WithLegacyDriver()
        {
            using (var connection = Database.Open())
            using (var transaction = connection.BeginTransaction(IsolationLevel.Serializable))
            {
                using (var command = connection.CreateCommand())
                {
                    command.Transaction = transaction;
                    command.CommandText = "DROP TABLE IF EXISTS VehicleDriverHistory; DELETE FROM SchemaMigrations WHERE Version>=@historyVersion";
                    command.Parameters.AddWithValue("@historyVersion", VehicleDriverHistoryUpgrade.Version);
                    command.ExecuteNonQuery();
                }
                using (var command = connection.CreateCommand())
                {
                    command.Transaction = transaction;
                    command.CommandText = "INSERT OR REPLACE INTO VehicleDrivers(VehiclePlate,DriverName,DriverPhone,UpdatedAt) VALUES(@plate,@name,@phone,@updated)";
                    command.Parameters.AddWithValue("@plate", LegacyPlate);
                    command.Parameters.AddWithValue("@name", LegacyName);
                    command.Parameters.AddWithValue("@phone", LegacyPhone);
                    command.Parameters.AddWithValue("@updated", DateTime.UtcNow.ToString("o", CultureInfo.InvariantCulture));
                    command.ExecuteNonQuery();
                }
                ContactDirectoryService.Upsert(connection, transaction, "driver", LegacyPlate, LegacyName,
                    LegacyPhone, null, null, "پلاک خودرو: " + LegacyPlate, null, "راننده");
                var legacyPayload = new Dictionary<string, string>(StringComparer.Ordinal)
                {
                    ["WEIGH.EVENT_DATE"] = "1405/01/01",
                    ["WEIGH.EVENT_TIME"] = "07:30:00",
                    ["WEIGH.OPERATION_DISPLAY"] = "خرید",
                    ["WEIGH.ACCOUNT_CODE"] = "V26-LEGACY-ACCOUNT",
                    ["WEIGH.ACCOUNT_DISPLAY"] = "طرف حساب ردیف قدیمی",
                    ["WEIGH.PRODUCT_DISPLAY"] = "محصول ردیف قدیمی",
                    ["WEIGH.BASKET_COUNT"] = "1",
                    ["WEIGH.GROSS_WEIGHT_KG"] = "10",
                    ["WEIGH.VEHICLE_PLATE"] = LegacyPlate,
                    ["EXTRA:Driver"] = LegacyRowDriverName,
                    ["EXTRA:Driver Mobile"] = "+98 912 999 8877"
                };
                string legacyPayloadJson = WeighbridgeImportService.SerializePayload(legacyPayload);
                string legacyPayloadHash = WeighbridgeImportService.HashPayload(legacyPayload);
                using (var command = connection.CreateCommand())
                {
                    command.Transaction = transaction;
                    command.CommandText = @"INSERT INTO WeighbridgeRows
(RecordID,EventDateFA,EventTime,OperationDisplay,AccountCode,AccountDisplay,ProductDisplay,
BasketCountExact,GrossWeightExact,PayloadJson,PayloadHash,WorkflowStatus,InvoiceUid,CreatedAt,UpdatedAt)
VALUES(@id,'1405/01/01','07:30:00','خرید','V26-LEGACY-ACCOUNT','طرف حساب ردیف قدیمی','محصول ردیف قدیمی',
'1','10',@payload,@hash,'محاسبه نشده',NULL,@now,@now)";
                    command.Parameters.AddWithValue("@id", LegacyRowRecordId);
                    command.Parameters.AddWithValue("@payload", legacyPayloadJson);
                    command.Parameters.AddWithValue("@hash", legacyPayloadHash);
                    command.Parameters.AddWithValue("@now", DateTime.UtcNow.ToString("o", CultureInfo.InvariantCulture));
                    command.ExecuteNonQuery();
                }
                transaction.Commit();
            }
            Assert(SchemaVersion() == ContactBookUpgrade.Version,
                "The isolated driver-history fixture could not reproduce a v25 database.");
        }

        private static int SchemaVersion()
        {
            using (var connection = Database.Open())
            using (var command = connection.CreateCommand())
            {
                command.CommandText = "SELECT COALESCE(MAX(Version),0) FROM SchemaMigrations";
                return Convert.ToInt32(command.ExecuteScalar(), CultureInfo.InvariantCulture);
            }
        }

        private static int HistoryCount(string plate)
        {
            using (var connection = Database.Open())
            using (var command = connection.CreateCommand())
            {
                command.CommandText = "SELECT COUNT(*) FROM VehicleDriverHistory WHERE VehiclePlate=@plate";
                command.Parameters.AddWithValue("@plate", plate);
                return Convert.ToInt32(command.ExecuteScalar(), CultureInfo.InvariantCulture);
            }
        }

        private static int ContactCount(string sourceKey)
        {
            using (var connection = Database.Open())
            using (var command = connection.CreateCommand())
            {
                command.CommandText = "SELECT COUNT(*) FROM ContactDirectory WHERE SourceType='driver' AND SourceKey=@key";
                command.Parameters.AddWithValue("@key", sourceKey);
                return Convert.ToInt32(command.ExecuteScalar(), CultureInfo.InvariantCulture);
            }
        }

        private static int HistoryBackupCount()
        {
            return Directory.Exists(DatabaseBackupService.BackupDirectory)
                ? Directory.GetFiles(DatabaseBackupService.BackupDirectory, "BeforeVehicleDriverHistory-v26-*.db").Length
                : 0;
        }

        private static void Assert(bool condition, string message)
        {
            if (!condition) throw new InvalidOperationException(message);
        }
    }
}
