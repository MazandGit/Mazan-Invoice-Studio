using System;
using System.Collections.Generic;
using System.Data;
using System.Data.SQLite;
using System.Globalization;
using System.IO;

namespace MazandashtInvoiceStudio.Services
{
    /// <summary>v16 adds an exact-decimal, account-rated daily work ledger.</summary>
    internal static class WorkLogUpgrade
    {
        internal const int CurrentVersion = 16;

        internal static void Migrate()
        {
            int version = ReadVersion();
            if (version > CurrentVersion)
                throw new InvalidOperationException("پایگاه داده متعلق به نسخه جدیدتری است؛ این نسخه اجازه تغییر آن را ندارد.");
            if (version < 15)
                throw new InvalidOperationException("برای دفتر کارکرد، مهاجرت نسخه ۱۵ باید کامل باشد.");
            if (version == 15) MigrateV16();
            else ValidateV16Objects();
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

        private static void MigrateV16()
        {
            string backupPath = Path.Combine(DatabaseBackupService.BackupDirectory,
                "BeforeWorkLog-v16-" + DateTime.UtcNow.ToString("yyyyMMdd-HHmmss-fffffff", CultureInfo.InvariantCulture) + ".db");
            try
            {
                DatabaseBackupService.CreateBackup(backupPath);
            }
            catch (Exception ex)
            {
                throw new InvalidOperationException("برای افزودن دفتر روزانهٔ کارکرد، تهیهٔ نسخهٔ پشتیبان الزامی است؛ مهاجرت متوقف شد.", ex);
            }

            using (var connection = Database.Open())
            using (var transaction = connection.BeginTransaction(IsolationLevel.Serializable))
            {
                int version;
                using (var command = connection.CreateCommand())
                {
                    command.Transaction = transaction;
                    command.CommandText = "SELECT COALESCE(MAX(Version),0) FROM SchemaMigrations";
                    version = Convert.ToInt32(command.ExecuteScalar(), CultureInfo.InvariantCulture);
                }
                if (version > CurrentVersion)
                    throw new InvalidOperationException("پایگاه داده هنگام مهاجرت به نسخه جدیدتری تغییر کرد؛ این نسخه اجازه تغییر آن را ندارد.");
                if (version >= CurrentVersion)
                {
                    transaction.Commit();
                    ValidateV16Objects();
                    return;
                }
                if (version != 15)
                    throw new InvalidOperationException("برای افزودن دفتر کارکرد، مهاجرت نسخه ۱۵ باید کامل باشد.");

                using (var command = connection.CreateCommand())
                {
                    command.Transaction = transaction;
                    command.CommandText = @"
CREATE TABLE WorkLogRates(
    AccountCode TEXT PRIMARY KEY NOT NULL REFERENCES Customers(Code) ON UPDATE CASCADE ON DELETE RESTRICT,
    MaleDailyRateExact TEXT NOT NULL DEFAULT '0' CHECK(CAST(MaleDailyRateExact AS REAL)>=0),
    FemaleDailyRateExact TEXT NOT NULL DEFAULT '0' CHECK(CAST(FemaleDailyRateExact AS REAL)>=0),
    OvertimeHourlyRateExact TEXT NOT NULL DEFAULT '0' CHECK(CAST(OvertimeHourlyRateExact AS REAL)>=0),
    UpdatedAt TEXT NOT NULL
);
CREATE TABLE WorkLogEntries(
    Id INTEGER PRIMARY KEY AUTOINCREMENT,
    WorkDate TEXT NOT NULL CHECK(WorkDate GLOB '[0-9][0-9][0-9][0-9]-[0-9][0-9]-[0-9][0-9]'),
    AccountCode TEXT NOT NULL REFERENCES Customers(Code) ON UPDATE CASCADE ON DELETE RESTRICT,
    AccountNameSnapshot TEXT NOT NULL,
    MenCount INTEGER NOT NULL CHECK(MenCount>=0),
    WomenCount INTEGER NOT NULL CHECK(WomenCount>=0),
    OvertimeHoursExact TEXT NOT NULL CHECK(CAST(OvertimeHoursExact AS REAL)>=0 AND abs(CAST(OvertimeHoursExact AS REAL)*4-round(CAST(OvertimeHoursExact AS REAL)*4))<0.000001),
    MaleDailyRateExact TEXT NOT NULL CHECK(CAST(MaleDailyRateExact AS REAL)>=0),
    FemaleDailyRateExact TEXT NOT NULL CHECK(CAST(FemaleDailyRateExact AS REAL)>=0),
    OvertimeHourlyRateExact TEXT NOT NULL CHECK(CAST(OvertimeHourlyRateExact AS REAL)>=0),
    TotalExact TEXT NOT NULL CHECK(CAST(TotalExact AS REAL)>=0),
    Notes TEXT NOT NULL DEFAULT '',
    CreatedAt TEXT NOT NULL,
    UpdatedAt TEXT NOT NULL,
    UNIQUE(WorkDate,AccountCode)
);
CREATE INDEX IX_WorkLogEntries_WorkDate ON WorkLogEntries(WorkDate DESC,Id DESC);
CREATE INDEX IX_WorkLogEntries_AccountDate ON WorkLogEntries(AccountCode,WorkDate DESC);
INSERT INTO SchemaMigrations(Version,AppliedAt,Description)
VALUES(16,@date,'Account-rated daily male/female work and quarter-hour overtime ledger; exact decimal snapshots');";
                    command.Parameters.AddWithValue("@date", DateTime.UtcNow.ToString("o", CultureInfo.InvariantCulture));
                    command.ExecuteNonQuery();
                }
                transaction.Commit();
            }
            ValidateV16Objects();
        }

        private static void ValidateV16Objects()
        {
            ValidateColumns("WorkLogRates", new[]
            {
                "AccountCode", "MaleDailyRateExact", "FemaleDailyRateExact", "OvertimeHourlyRateExact", "UpdatedAt"
            });
            ValidateColumns("WorkLogEntries", new[]
            {
                "Id", "WorkDate", "AccountCode", "AccountNameSnapshot", "MenCount", "WomenCount",
                "OvertimeHoursExact", "MaleDailyRateExact", "FemaleDailyRateExact", "OvertimeHourlyRateExact",
                "TotalExact", "Notes", "CreatedAt", "UpdatedAt"
            });
            using (var connection = Database.Open())
            using (var command = connection.CreateCommand())
            {
                command.CommandText = "SELECT COUNT(*) FROM sqlite_master WHERE (type='index' AND name IN ('IX_WorkLogEntries_WorkDate','IX_WorkLogEntries_AccountDate')) OR (type='table' AND name='OperationEvents')";
                if (Convert.ToInt32(command.ExecuteScalar(), CultureInfo.InvariantCulture) != 3)
                    throw new InvalidOperationException("جدول رویدادها یا نمایه‌های دفتر کارکرد کامل نیستند؛ پایگاه داده تغییر داده نشد.");
            }
        }

        private static void ValidateColumns(string table, IEnumerable<string> required)
        {
            var found = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            using (var connection = Database.Open())
            using (var command = connection.CreateCommand())
            {
                command.CommandText = "PRAGMA table_info(" + table + ")";
                using (var reader = command.ExecuteReader())
                    while (reader.Read()) found.Add(Convert.ToString(reader["name"], CultureInfo.InvariantCulture));
            }
            var missing = new List<string>();
            foreach (string name in required) if (!found.Contains(name)) missing.Add(name);
            if (missing.Count > 0)
                throw new InvalidOperationException("ساختار دفتر کارکرد کامل نیست: " + table + " · " + string.Join("، ", missing));
        }
    }
}
