using System;
using System.Data;
using System.Data.SQLite;
using System.Globalization;
using System.IO;

namespace MazandashtInvoiceStudio.Services
{
    /// <summary>v18 adds account email addresses and the employee registry.</summary>
    internal static class EmployeeDirectoryUpgrade
    {
        internal const int Version = 18;

        internal static void Migrate()
        {
            int version = ReadVersion();
            if (version > Database.CurrentSchemaVersion)
                throw new InvalidOperationException("پایگاه داده متعلق به نسخهٔ جدیدتری است؛ این نسخه اجازهٔ تغییر آن را ندارد.");
            if (version < 17)
                throw new InvalidOperationException("برای ایجاد دفتر کارکنان، مهاجرت‌های نسخهٔ ۱ تا ۱۷ باید کامل باشند.");
            if (version >= Version)
            {
                ValidateObjects();
                return;
            }

            string backupPath = Path.Combine(DatabaseBackupService.BackupDirectory,
                "BeforeEmployeeDirectory-v18-" + DateTime.UtcNow.ToString("yyyyMMdd-HHmmss-fffffff", CultureInfo.InvariantCulture) + ".db");
            try
            {
                DatabaseBackupService.CreateBackup(backupPath);
            }
            catch (Exception ex)
            {
                throw new InvalidOperationException("برای افزودن دفتر کارکنان و ایمیل حساب‌ها، تهیهٔ نسخهٔ پشتیبان الزامی است؛ مهاجرت متوقف شد.", ex);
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
                if (version < 17)
                    throw new InvalidOperationException("برای ایجاد دفتر کارکنان، مهاجرت نسخهٔ ۱۷ باید کامل باشد.");

                EnsureColumn(connection, transaction, "Customers", "Email", "TEXT NOT NULL DEFAULT ''");
                command.CommandText = @"
CREATE TABLE IF NOT EXISTS Employees(
    Id INTEGER PRIMARY KEY AUTOINCREMENT,
    EmployeeCode TEXT NOT NULL UNIQUE,
    FirstName TEXT NOT NULL,
    LastName TEXT NOT NULL,
    Mobile TEXT NOT NULL,
    Position TEXT NOT NULL,
    HireDate TEXT NOT NULL,
    BaseSalaryExact TEXT NOT NULL DEFAULT '0',
    IsActive INTEGER NOT NULL DEFAULT 1 CHECK(IsActive IN (0,1)),
    Notes TEXT NOT NULL DEFAULT '',
    CreatedAt TEXT NOT NULL,
    UpdatedAt TEXT NOT NULL,
    CHECK(length(trim(EmployeeCode))>0),
    CHECK(length(trim(FirstName))>0),
    CHECK(length(trim(LastName))>0),
    CHECK(length(trim(Mobile))>0),
    CHECK(length(trim(Position))>0),
    CHECK(length(HireDate)=10)
);
CREATE INDEX IF NOT EXISTS IX_Employees_ActiveName ON Employees(IsActive,LastName,FirstName,EmployeeCode);
CREATE TABLE IF NOT EXISTS EmployeeSequence(
    Id INTEGER PRIMARY KEY CHECK(Id=1),
    NextValue INTEGER NOT NULL CHECK(NextValue>0)
);
INSERT OR IGNORE INTO EmployeeSequence(Id,NextValue) VALUES(1,1);
CREATE TABLE IF NOT EXISTS EmployeeEvents(
    Id INTEGER PRIMARY KEY AUTOINCREMENT,
    EmployeeId INTEGER NOT NULL REFERENCES Employees(Id) ON DELETE RESTRICT,
    EmployeeCode TEXT NOT NULL,
    EventType TEXT NOT NULL,
    ChangedBy TEXT NOT NULL DEFAULT '',
    Details TEXT NOT NULL DEFAULT '',
    CreatedAt TEXT NOT NULL
);
CREATE INDEX IF NOT EXISTS IX_EmployeeEvents_EmployeeDate ON EmployeeEvents(EmployeeId,CreatedAt DESC,Id DESC);
INSERT INTO SchemaMigrations(Version,AppliedAt,Description)
VALUES(18,@date,'Account email contacts and protected employee registry with automatic codes and audit events');";
                command.Parameters.AddWithValue("@date", DateTime.UtcNow.ToString("o", CultureInfo.InvariantCulture));
                command.ExecuteNonQuery();
                ValidateObjects(connection, transaction);
                command.CommandText = "PRAGMA foreign_key_check";
                using (var reader = command.ExecuteReader())
                    if (reader.Read())
                        throw new InvalidOperationException("مهاجرت دفتر کارکنان پیوندهای پایگاه داده را حفظ نکرد؛ هیچ تغییری ثبت نشد.");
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

        private static void EnsureColumn(SQLiteConnection connection, SQLiteTransaction transaction, string table, string column, string definition)
        {
            bool found = false;
            using (var command = connection.CreateCommand())
            {
                command.Transaction = transaction;
                command.CommandText = "PRAGMA table_info(" + table + ")";
                using (var reader = command.ExecuteReader())
                    while (reader.Read())
                        if (string.Equals(Convert.ToString(reader["name"], CultureInfo.InvariantCulture), column, StringComparison.OrdinalIgnoreCase))
                            found = true;
            }
            if (!found)
            {
                using (var command = connection.CreateCommand())
                {
                    command.Transaction = transaction;
                    command.CommandText = "ALTER TABLE " + table + " ADD COLUMN " + column + " " + definition;
                    command.ExecuteNonQuery();
                }
            }
        }

        private static void ValidateObjects(SQLiteConnection connection = null, SQLiteTransaction transaction = null)
        {
            bool ownsConnection = connection == null;
            if (ownsConnection)
            {
                connection = Database.Open();
            }
            try
            {
                using (var command = connection.CreateCommand())
                {
                    command.Transaction = transaction;
                    command.CommandText = "PRAGMA table_info(Customers)";
                    bool email = false;
                    using (var reader = command.ExecuteReader())
                        while (reader.Read())
                            if (string.Equals(Convert.ToString(reader["name"], CultureInfo.InvariantCulture), "Email", StringComparison.OrdinalIgnoreCase))
                                email = true;
                    if (!email)
                        throw new InvalidOperationException("ستون ایمیل حساب‌ها پس از مهاجرت دفتر کارکنان پیدا نشد.");

                    command.CommandText = "SELECT COUNT(*) FROM sqlite_master WHERE type='table' AND name IN ('Employees','EmployeeSequence','EmployeeEvents')";
                    if (Convert.ToInt32(command.ExecuteScalar(), CultureInfo.InvariantCulture) != 3)
                        throw new InvalidOperationException("جداول دفتر کارکنان ناقص هستند.");
                    command.CommandText = "SELECT COUNT(*) FROM sqlite_master WHERE type='index' AND name IN ('IX_Employees_ActiveName','IX_EmployeeEvents_EmployeeDate')";
                    if (Convert.ToInt32(command.ExecuteScalar(), CultureInfo.InvariantCulture) != 2)
                        throw new InvalidOperationException("نمایه‌های دفتر کارکنان ناقص هستند.");
                }
            }
            finally
            {
                if (ownsConnection) connection.Dispose();
            }
        }
    }
}
