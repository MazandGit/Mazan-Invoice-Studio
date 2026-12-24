using System;
using System.Data;
using System.Data.SQLite;
using System.Globalization;
using System.IO;

namespace MazandashtInvoiceStudio.Services
{
    /// <summary>v25 adds a unified contact directory and plate-to-driver memory.</summary>
    internal static class ContactBookUpgrade
    {
        internal const int Version = 25;

        internal static void Migrate()
        {
            int version = ReadVersion();
            if (version > Database.CurrentSchemaVersion)
                throw new InvalidOperationException("پایگاه داده متعلق به نسخهٔ جدیدتری است؛ این نسخه اجازهٔ تغییر آن را ندارد.");
            if (version < WeighbridgeInvoiceLinkUpgrade.Version)
                throw new InvalidOperationException("برای ساخت دفتر مخاطبین، مهاجرت نسخهٔ ۲۴ باید کامل باشد.");
            if (version >= Version)
            {
                ValidateObjects();
                return;
            }

            string backupPath = Path.Combine(DatabaseBackupService.BackupDirectory,
                "BeforeContactDirectory-v25-" + DateTime.UtcNow.ToString("yyyyMMdd-HHmmss-fffffff", CultureInfo.InvariantCulture) + ".db");
            try { DatabaseBackupService.CreateBackup(backupPath); }
            catch (Exception ex)
            {
                throw new InvalidOperationException("برای ساخت دفتر مخاطبین و یادآوری راننده بر اساس پلاک، تهیهٔ پشتیبان الزامی است؛ مهاجرت متوقف شد.", ex);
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
                if (version != WeighbridgeInvoiceLinkUpgrade.Version)
                    throw new InvalidOperationException("برای ساخت دفتر مخاطبین، پایگاه داده باید دقیقاً در نسخهٔ ۲۴ باشد.");

                command.CommandText = @"
CREATE TABLE ContactDirectory(
    Id INTEGER PRIMARY KEY AUTOINCREMENT,
    SourceType TEXT NOT NULL,
    SourceKey TEXT NOT NULL,
    DisplayName TEXT NOT NULL DEFAULT '',
    Phone TEXT NOT NULL DEFAULT '',
    Email TEXT NOT NULL DEFAULT '',
    Address TEXT NOT NULL DEFAULT '',
    Details TEXT NOT NULL DEFAULT '',
    NationalId TEXT NOT NULL DEFAULT '',
    PartyRole TEXT NOT NULL DEFAULT '',
    UpdatedAt TEXT NOT NULL,
    UNIQUE(SourceType,SourceKey),
    CHECK(length(trim(SourceType))>0),
    CHECK(length(trim(SourceKey))>0)
);
CREATE INDEX IX_ContactDirectory_Name ON ContactDirectory(DisplayName COLLATE NOCASE,SourceType,SourceKey);
CREATE INDEX IX_ContactDirectory_Phone ON ContactDirectory(Phone,SourceType,SourceKey);
CREATE TABLE VehicleDrivers(
    VehiclePlate TEXT PRIMARY KEY NOT NULL,
    DriverName TEXT NOT NULL DEFAULT '',
    DriverPhone TEXT NOT NULL DEFAULT '',
    UpdatedAt TEXT NOT NULL,
    CHECK(length(trim(VehiclePlate))>0)
);
INSERT INTO ContactDirectory(SourceType,SourceKey,DisplayName,Phone,Email,Address,Details,NationalId,PartyRole,UpdatedAt)
SELECT 'account',Code,Name,COALESCE(Phone,''),COALESCE(Email,''),COALESCE(Address,''),COALESCE(Details,''),COALESCE(NationalId,''),COALESCE(PartyRole,''),@now
FROM Customers;
INSERT INTO ContactDirectory(SourceType,SourceKey,DisplayName,Phone,Details,PartyRole,UpdatedAt)
SELECT 'employee',EmployeeCode,trim(FirstName||' '||LastName),COALESCE(Mobile,''),
       trim(CASE WHEN COALESCE(Position,'')='' THEN '' ELSE 'سمت: '||Position END||CASE WHEN COALESCE(Notes,'')='' THEN '' ELSE char(10)||Notes END),
       'کارمند',@now
FROM Employees;
INSERT INTO SchemaMigrations(Version,AppliedAt,Description)
VALUES(25,@now,'Unified contacts for accounts and employees; driver lookup by normalized Iranian vehicle plate');";
                command.Parameters.AddWithValue("@now", DateTime.UtcNow.ToString("o", CultureInfo.InvariantCulture));
                command.ExecuteNonQuery();
                ValidateObjects(connection, transaction);
                command.CommandText = "PRAGMA foreign_key_check";
                using (var reader = command.ExecuteReader())
                    if (reader.Read())
                        throw new InvalidOperationException("مهاجرت دفتر مخاطبین پیوندهای پایگاه داده را حفظ نکرد؛ هیچ تغییری ثبت نشد.");
                transaction.Commit();
            }
            ValidateObjects();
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
                    command.CommandText = "SELECT COUNT(*) FROM sqlite_master WHERE type='table' AND name IN ('ContactDirectory','VehicleDrivers')";
                    if (Convert.ToInt32(command.ExecuteScalar(), CultureInfo.InvariantCulture) != 2)
                        throw new InvalidOperationException("جداول دفتر مخاطبین و یادآوری راننده کامل نیستند.");
                    command.CommandText = "SELECT COUNT(*) FROM sqlite_master WHERE type='index' AND name IN ('IX_ContactDirectory_Name','IX_ContactDirectory_Phone')";
                    if (Convert.ToInt32(command.ExecuteScalar(), CultureInfo.InvariantCulture) != 2)
                        throw new InvalidOperationException("نمایه‌های دفتر مخاطبین کامل نیستند.");
                    command.CommandText = "PRAGMA table_info(ContactDirectory)";
                    var columns = new System.Collections.Generic.HashSet<string>(StringComparer.OrdinalIgnoreCase);
                    using (var reader = command.ExecuteReader())
                        while (reader.Read()) columns.Add(Convert.ToString(reader["name"], CultureInfo.InvariantCulture));
                    foreach (string required in new[] { "SourceType", "SourceKey", "DisplayName", "Phone", "Email", "Address", "Details", "NationalId", "PartyRole", "UpdatedAt" })
                        if (!columns.Contains(required)) throw new InvalidOperationException("ستون دفتر مخاطبین پیدا نشد: " + required);
                }
            }
            finally
            {
                if (ownsConnection) connection.Dispose();
            }
        }
    }
}
