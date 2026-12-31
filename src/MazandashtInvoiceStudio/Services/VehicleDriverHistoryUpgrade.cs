using System;
using System.Collections.Generic;
using System.Data;
using System.Data.SQLite;
using System.Globalization;
using System.IO;
using System.Linq;

namespace MazandashtInvoiceStudio.Services
{
    /// <summary>v26 keeps prior plate/driver combinations and indexes the latest one for lookup.</summary>
    internal static class VehicleDriverHistoryUpgrade
    {
        internal const int Version = 26;

        private sealed class LegacyDriver
        {
            internal string Plate;
            internal string Name;
            internal string Phone;
        }

        private sealed class LegacyWeighbridgeRow
        {
            internal string RecordId;
            internal string EventDate;
            internal string EventTime;
            internal string PayloadHash;
            internal Dictionary<string, string> Payload;
        }

        internal static void Migrate()
        {
            int version = ReadVersion();
            if (version > Database.CurrentSchemaVersion)
                throw new InvalidOperationException("پایگاه داده متعلق به نسخهٔ جدیدتری است؛ این نسخه اجازهٔ تغییر آن را ندارد.");
            if (version < ContactBookUpgrade.Version)
                throw new InvalidOperationException("برای حفظ تاریخچهٔ راننده‌ها، مهاجرت دفتر مخاطبین نسخهٔ ۲۵ باید کامل باشد.");
            if (version >= Version)
            {
                ValidateObjects();
                return;
            }

            string backupPath = Path.Combine(DatabaseBackupService.BackupDirectory,
                "BeforeVehicleDriverHistory-v26-" + DateTime.UtcNow.ToString("yyyyMMdd-HHmmss-fffffff", CultureInfo.InvariantCulture) + ".db");
            try { DatabaseBackupService.CreateBackup(backupPath); }
            catch (Exception ex)
            {
                throw new InvalidOperationException("برای نگهداری ترکیب‌های قبلی پلاک و راننده، تهیهٔ پشتیبان الزامی است؛ مهاجرت متوقف شد.", ex);
            }

            using (var connection = Database.Open())
            using (var transaction = connection.BeginTransaction(IsolationLevel.Serializable))
            using (var command = connection.CreateCommand())
            {
                command.Transaction = transaction;
                command.CommandText = "SELECT COALESCE(MAX(Version),0) FROM SchemaMigrations";
                version = Convert.ToInt32(command.ExecuteScalar(), CultureInfo.InvariantCulture);
                if (version > Database.CurrentSchemaVersion)
                    throw new InvalidOperationException("پایگاه داده هنگام مهاجرت به نسخهٔ جدیدتری تغییر کرد؛ این نسخه اجازهٔ تغییر آن را ندارد.");
                if (version >= Version)
                {
                    transaction.Commit();
                    ValidateObjects();
                    return;
                }
                if (version != ContactBookUpgrade.Version)
                    throw new InvalidOperationException("برای نگهداری تاریخچهٔ راننده‌ها، پایگاه داده باید دقیقاً در نسخهٔ ۲۵ باشد.");

                command.CommandText = @"
CREATE TABLE VehicleDriverHistory(
    Id INTEGER PRIMARY KEY AUTOINCREMENT,
    VehiclePlate TEXT NOT NULL,
    DriverName TEXT NOT NULL DEFAULT '',
    DriverPhone TEXT NOT NULL DEFAULT '',
    FirstSeenAt TEXT NOT NULL,
    LastSeenAt TEXT NOT NULL,
    UNIQUE(VehiclePlate,DriverName COLLATE NOCASE,DriverPhone),
    CHECK(length(trim(VehiclePlate))>0)
);
CREATE INDEX IX_VehicleDriverHistory_Latest ON VehicleDriverHistory(VehiclePlate,LastSeenAt DESC,Id DESC);
";
                command.ExecuteNonQuery();

                var legacyDrivers = new List<LegacyDriver>();
                using (var read = connection.CreateCommand())
                {
                    read.Transaction = transaction;
                    read.CommandText = "SELECT VehiclePlate,COALESCE(DriverName,''),COALESCE(DriverPhone,'') FROM VehicleDrivers ORDER BY UpdatedAt,VehiclePlate";
                    using (var reader = read.ExecuteReader())
                        while (reader.Read())
                            legacyDrivers.Add(new LegacyDriver
                            {
                                Plate = reader.GetString(0),
                                Name = reader.GetString(1),
                                Phone = reader.GetString(2)
                            });
                }

                var legacyRows = new List<LegacyWeighbridgeRow>();
                using (var read = connection.CreateCommand())
                {
                    read.Transaction = transaction;
                    read.CommandText = @"SELECT RecordID,EventDateFA,EventTime,PayloadJson,PayloadHash
FROM WeighbridgeRows ORDER BY CreatedAt,RecordID";
                    using (var reader = read.ExecuteReader())
                        while (reader.Read())
                            legacyRows.Add(new LegacyWeighbridgeRow
                            {
                                RecordId = reader.GetString(0),
                                EventDate = reader.GetString(1),
                                EventTime = reader.GetString(2),
                                PayloadHash = reader.GetString(4),
                                Payload = WeighbridgeImportService.ReadStoredPayload(reader.GetString(3), reader.GetString(4))
                            });
                }

                foreach (LegacyWeighbridgeRow row in legacyRows)
                {
                    string beforeHash = row.PayloadHash;
                    if (CanonicalizeLegacyDriverFields(row.Payload))
                    {
                        string afterHash = WeighbridgeImportService.HashPayload(row.Payload);
                        string now = DateTime.UtcNow.ToString("o", CultureInfo.InvariantCulture);
                        using (var update = connection.CreateCommand())
                        {
                            update.Transaction = transaction;
                            update.CommandText = @"UPDATE WeighbridgeRows SET PayloadJson=@payload,PayloadHash=@hash,UpdatedAt=@now
WHERE RecordID=@id AND PayloadHash=@beforeHash";
                            update.Parameters.AddWithValue("@payload", WeighbridgeImportService.SerializePayload(row.Payload));
                            update.Parameters.AddWithValue("@hash", afterHash);
                            update.Parameters.AddWithValue("@now", now);
                            update.Parameters.AddWithValue("@id", row.RecordId);
                            update.Parameters.AddWithValue("@beforeHash", beforeHash);
                            if (update.ExecuteNonQuery() != 1)
                                throw new InvalidOperationException("ردیف باسکول هنگام انتقال فیلد قدیمی راننده تغییر کرد؛ مهاجرت انجام نشد.");
                        }
                        using (var updateSnapshot = connection.CreateCommand())
                        {
                            updateSnapshot.Transaction = transaction;
                            updateSnapshot.CommandText = "UPDATE InvoiceLines SET WeighbridgePayloadHashSnapshot=@hash WHERE WeighbridgeRecordId=@id";
                            updateSnapshot.Parameters.AddWithValue("@hash", afterHash);
                            updateSnapshot.Parameters.AddWithValue("@id", row.RecordId);
                            updateSnapshot.ExecuteNonQuery();
                        }
                        WeighbridgeImportService.InsertEvent(connection, transaction, new WeighbridgeImportOperation
                        {
                            RecordId = row.RecordId,
                            EventDate = row.EventDate,
                            EventTime = row.EventTime,
                            ExpectedPayloadHash = beforeHash,
                            EventDescription = "انتقال نام/موبایل قدیمی راننده از فیلد اضافی به payload استاندارد باسکول در مهاجرت v26",
                            SourceRows = "مهاجرت v26"
                        }, "WEIGH_DRIVER_FIELDS_CANONICALIZED", Environment.UserName ?? "", now,
                            beforeHash, afterHash, "فیلدهای منتقل‌شده از ستون اضافی حفظ و در قالب استاندارد ردیف ثبت شدند.");
                        row.PayloadHash = afterHash;
                    }

                    string normalizedPlate;
                    string normalizedName;
                    string normalizedPhone;
                    if (TryNormalizeDriverCombination(PayloadValue(row.Payload, "WEIGH.VEHICLE_PLATE"),
                        PayloadValue(row.Payload, "WEIGH.DRIVER_NAME"), PayloadValue(row.Payload, "WEIGH.DRIVER_PHONE"),
                        out normalizedPlate, out normalizedName, out normalizedPhone))
                        VehicleDriverService.Save(connection, transaction, normalizedPlate, normalizedName, normalizedPhone);
                }

                foreach (LegacyDriver legacy in legacyDrivers)
                {
                    string normalizedPlate;
                    string normalizedName;
                    string normalizedPhone;
                    if (!TryNormalizeDriverCombination(legacy.Plate, legacy.Name, legacy.Phone,
                        out normalizedPlate, out normalizedName, out normalizedPhone)) continue;
                    VehicleDriverService.Save(connection, transaction, normalizedPlate, normalizedName, normalizedPhone);

                    string oldContactKey = legacy.Plate ?? "";
                    string newContactKey = VehicleDriverService.BuildContactSourceKey(normalizedPlate, normalizedName, normalizedPhone);
                    if (!string.Equals(oldContactKey, newContactKey, StringComparison.Ordinal))
                    {
                        using (var removeOldContact = connection.CreateCommand())
                        {
                            removeOldContact.Transaction = transaction;
                            removeOldContact.CommandText = "DELETE FROM ContactDirectory WHERE SourceType='driver' AND SourceKey=@key";
                            removeOldContact.Parameters.AddWithValue("@key", oldContactKey);
                            removeOldContact.ExecuteNonQuery();
                        }
                    }
                }

                command.CommandText = @"
INSERT INTO SchemaMigrations(Version,AppliedAt,Description)
VALUES(26,@now,'Append-only distinct vehicle/driver combinations; most recent driver lookup preserved');";
                command.Parameters.Clear();
                command.Parameters.AddWithValue("@now", DateTime.UtcNow.ToString("o", CultureInfo.InvariantCulture));
                command.ExecuteNonQuery();
                ValidateObjects(connection, transaction);
                using (var check = connection.CreateCommand())
                {
                    check.Transaction = transaction;
                    check.CommandText = "PRAGMA foreign_key_check";
                    using (var reader = check.ExecuteReader())
                        if (reader.Read())
                            throw new InvalidOperationException("مهاجرت تاریخچهٔ رانندگان، پیوندهای پایگاه داده را حفظ نکرد؛ هیچ تغییری ثبت نشد.");
                }
                transaction.Commit();
            }
            ValidateObjects();
        }

        private static bool CanonicalizeLegacyDriverFields(Dictionary<string, string> payload)
        {
            if (payload == null) return false;
            bool changed = false;
            if (string.IsNullOrWhiteSpace(PayloadValue(payload, "WEIGH.DRIVER_NAME")))
                changed |= MoveLegacyExtraField(payload, "WEIGH.DRIVER_NAME");
            if (string.IsNullOrWhiteSpace(PayloadValue(payload, "WEIGH.DRIVER_PHONE")))
                changed |= MoveLegacyExtraField(payload, "WEIGH.DRIVER_PHONE");
            return changed;
        }

        private static bool MoveLegacyExtraField(Dictionary<string, string> payload, string canonicalKey)
        {
            foreach (string extraKey in payload.Keys
                .Where(key => key.StartsWith(WeighbridgeImportService.ExtraFieldPrefix, StringComparison.Ordinal))
                .ToList())
            {
                string sourceHeader = extraKey.Substring(WeighbridgeImportService.ExtraFieldPrefix.Length);
                WeighbridgeColumnDefinition definition = WeighbridgeColumnCatalog.Match(sourceHeader);
                if (definition == null || !string.Equals(definition.Key, canonicalKey, StringComparison.Ordinal)) continue;

                string value = payload[extraKey] ?? "";
                if (canonicalKey == "WEIGH.DRIVER_NAME")
                {
                    value = value.Trim();
                    if (value.Length == 0 || value.Length > 200 || value.Any(char.IsControl)) continue;
                }
                else if (canonicalKey == "WEIGH.DRIVER_PHONE")
                {
                    try { value = WeighbridgeImportWizard.NormalizeDriverPhone(value); }
                    catch (FormatException) { continue; }
                    if (value.Length == 0) continue;
                }
                else continue;

                payload[canonicalKey] = value;
                payload.Remove(extraKey);
                return true;
            }
            return false;
        }

        private static bool TryNormalizeDriverCombination(string plate, string name, string phone,
            out string normalizedPlate, out string normalizedName, out string normalizedPhone)
        {
            normalizedPlate = "";
            normalizedName = (name ?? "").Trim();
            normalizedPhone = "";
            if (normalizedName.Length > 200 || normalizedName.Any(char.IsControl)) return false;
            try { normalizedPlate = WeighbridgeColumnCatalog.NormalizeIranianVehiclePlate(plate); }
            catch (FormatException) { return false; }
            if (normalizedPlate.Length == 0) return false;
            if (!string.IsNullOrWhiteSpace(phone))
            {
                try { normalizedPhone = WeighbridgeImportWizard.NormalizeDriverPhone(phone); }
                catch (FormatException) { return false; }
            }
            return normalizedName.Length > 0 || normalizedPhone.Length > 0;
        }

        private static string PayloadValue(IDictionary<string, string> payload, string key)
        {
            string value;
            return payload != null && payload.TryGetValue(key, out value) ? value ?? "" : "";
        }

        private static int ReadVersion()
        {
            using (var connection = Database.Open())
            using (var command = connection.CreateCommand())
            {
                command.CommandText = "SELECT COALESCE(MAX(Version),0) FROM SchemaMigrations";
                return Convert.ToInt32(command.ExecuteScalar(), CultureInfo.InvariantCulture);
            }
        }

        private static void ValidateObjects(SQLiteConnection connection = null, SQLiteTransaction transaction = null)
        {
            bool ownsConnection = connection == null;
            if (ownsConnection) connection = Database.Open();
            try
            {
                using (var command = connection.CreateCommand())
                {
                    command.Transaction = transaction;
                    command.CommandText = "SELECT COUNT(*) FROM sqlite_master WHERE type='table' AND name IN ('ContactDirectory','VehicleDrivers','VehicleDriverHistory')";
                    if (Convert.ToInt32(command.ExecuteScalar(), CultureInfo.InvariantCulture) != 3)
                        throw new InvalidOperationException("جداول دفتر مخاطبین یا تاریخچهٔ پلاک و راننده کامل نیستند.");
                    command.CommandText = "SELECT COUNT(*) FROM sqlite_master WHERE type='index' AND name='IX_VehicleDriverHistory_Latest'";
                    if (Convert.ToInt32(command.ExecuteScalar(), CultureInfo.InvariantCulture) != 1)
                        throw new InvalidOperationException("نمایهٔ آخرین ترکیب پلاک و راننده ایجاد نشده است.");
                    command.CommandText = "SELECT COUNT(*) FROM SchemaMigrations WHERE Version=26";
                    if (Convert.ToInt32(command.ExecuteScalar(), CultureInfo.InvariantCulture) != 1)
                        throw new InvalidOperationException("نشانگر مهاجرت تاریخچهٔ رانندگان ثبت نشده است.");
                    command.CommandText = "PRAGMA table_info(VehicleDriverHistory)";
                    var columns = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
                    using (var reader = command.ExecuteReader())
                        while (reader.Read()) columns.Add(Convert.ToString(reader["name"], CultureInfo.InvariantCulture));
                    foreach (string required in new[] { "Id", "VehiclePlate", "DriverName", "DriverPhone", "FirstSeenAt", "LastSeenAt" })
                        if (!columns.Contains(required))
                            throw new InvalidOperationException("ستون تاریخچهٔ پلاک و راننده پیدا نشد: " + required);
                }
            }
            finally
            {
                if (ownsConnection) connection.Dispose();
            }
        }
    }
}
