using System;
using System.Collections.Generic;
using System.Data;
using System.Data.SQLite;
using System.Globalization;
using System.IO;
using System.Linq;

namespace MazandashtInvoiceStudio.Services
{
    internal static class WorkLogSmoke
    {
        private static void Assert(bool condition, string message)
        {
            if (!condition) throw new InvalidOperationException(message);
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

        private static void AddAccount(string code)
        {
            using (var connection = Database.Open())
            using (var command = connection.CreateCommand())
            {
                command.CommandText = "INSERT INTO Customers(Code,Name,Phone,PartyRole) VALUES(@code,'کارگاه آزمون','','فروشنده')";
                command.Parameters.AddWithValue("@code", code);
                command.ExecuteNonQuery();
            }
        }

        private static void VerifySettingsBatchAtomicity()
        {
            const string firstKey = "WorkLogSmoke.Settings.Atomic.First";
            const string secondKey = "WorkLogSmoke.Settings.Atomic.Second";
            const string triggerName = "TR_WorkLogSmoke_RejectSecondSetting";
            using (var connection = Database.Open())
            using (var command = connection.CreateCommand())
            {
                command.CommandText = @"DELETE FROM Settings WHERE Key IN ('WorkLogSmoke.Settings.Atomic.First','WorkLogSmoke.Settings.Atomic.Second');
DROP TRIGGER IF EXISTS TR_WorkLogSmoke_RejectSecondSetting;
CREATE TRIGGER TR_WorkLogSmoke_RejectSecondSetting BEFORE INSERT ON Settings
WHEN NEW.Key='WorkLogSmoke.Settings.Atomic.Second'
BEGIN SELECT RAISE(ABORT,'synthetic settings batch failure'); END;";
                command.ExecuteNonQuery();
            }

            try
            {
                var values = new SortedDictionary<string, string>(StringComparer.Ordinal)
                {
                    [firstKey] = "first",
                    [secondKey] = "second"
                };
                bool rejected = false;
                try { Database.SetSettings(values); }
                catch (Exception) { rejected = true; }
                Assert(rejected, "A failed setting in the batch was not reported.");
                Assert(Database.GetSetting(firstKey, null) == null && Database.GetSetting(secondKey, null) == null,
                    "The settings batch persisted an earlier value after a later value failed.");

                using (var connection = Database.Open())
                using (var command = connection.CreateCommand())
                {
                    command.CommandText = "DROP TRIGGER " + triggerName;
                    command.ExecuteNonQuery();
                }
                Database.SetSettings(values);
                Assert(Database.GetSetting(firstKey, null) == "first" && Database.GetSetting(secondKey, null) == "second",
                    "A valid settings batch did not persist every value.");
            }
            finally
            {
                using (var connection = Database.Open())
                using (var command = connection.CreateCommand())
                {
                    command.CommandText = @"DROP TRIGGER IF EXISTS TR_WorkLogSmoke_RejectSecondSetting;
DELETE FROM Settings WHERE Key IN ('WorkLogSmoke.Settings.Atomic.First','WorkLogSmoke.Settings.Atomic.Second');";
                    command.ExecuteNonQuery();
                }
            }
        }

        private static void VerifyV16RollbackAndRetry(string testDirectory)
        {
            string copy = DatabaseBackupService.CreateBackup();
            string fixture = Path.Combine(testDirectory, "v15-worklog-migration");
            Directory.CreateDirectory(fixture);
            File.Copy(copy, Path.Combine(fixture, "invoices.db"));
            string original = Environment.GetEnvironmentVariable("MAZAN_INVOICE_DATA_DIR");
            try
            {
                Environment.SetEnvironmentVariable("MAZAN_INVOICE_DATA_DIR", fixture);
                using (var connection = Database.Open())
                using (var command = connection.CreateCommand())
                {
                    command.CommandText = @"DROP TABLE WorkLogEntries;
DROP TABLE WorkLogRates;
DELETE FROM SchemaMigrations WHERE Version=16;
CREATE TRIGGER FailWorkLogV16 BEFORE INSERT ON SchemaMigrations WHEN NEW.Version=16
BEGIN SELECT RAISE(ABORT,'synthetic work log migration rollback'); END;";
                    command.ExecuteNonQuery();
                }
                bool rolledBack = false;
                try { WorkLogUpgrade.Migrate(); }
                catch (Exception) { rolledBack = true; }
                Assert(rolledBack && SchemaVersion() == 15, "A failed v16 migration advanced the marker or escaped its transaction.");
                using (var connection = Database.Open())
                using (var command = connection.CreateCommand())
                {
                    command.CommandText = "SELECT COUNT(*) FROM sqlite_master WHERE type='table' AND name IN ('WorkLogRates','WorkLogEntries')";
                    Assert(Convert.ToInt32(command.ExecuteScalar(), CultureInfo.InvariantCulture) == 0,
                        "A failed v16 migration left partial work-log tables.");
                    command.CommandText = "DROP TRIGGER FailWorkLogV16";
                    command.ExecuteNonQuery();
                }
                WorkLogUpgrade.Migrate();
                WorkLogUpgrade.Migrate();
                Assert(SchemaVersion() == 16, "The v16 work-log migration did not recover and remain idempotent.");
                using (var connection = Database.Open())
                using (var command = connection.CreateCommand())
                {
                    command.CommandText = "PRAGMA foreign_key_check";
                    using (var reader = command.ExecuteReader())
                        Assert(!reader.Read(), "The v16 migration left a broken account foreign key.");
                }
            }
            finally
            {
                Environment.SetEnvironmentVariable("MAZAN_INVOICE_DATA_DIR", original);
            }
        }

        internal static void Run()
        {
            string originalDirectory = Environment.GetEnvironmentVariable("MAZAN_INVOICE_DATA_DIR");
            string originalSkipCatalog = Environment.GetEnvironmentVariable("MAZAN_INVOICE_SKIP_DEFAULT_CATALOG");
            string testDirectory = Path.Combine(Path.GetTempPath(), "Mazan-Work-Log-Smoke-" + Guid.NewGuid().ToString("N"));
            Directory.CreateDirectory(testDirectory);
            try
            {
                Environment.SetEnvironmentVariable("MAZAN_INVOICE_DATA_DIR", testDirectory);
                Environment.SetEnvironmentVariable("MAZAN_INVOICE_SKIP_DEFAULT_CATALOG", "1");
                Database.Initialize();
                Assert(SchemaVersion() == 16, "The isolated work-log database did not reach schema v16.");
                VerifySettingsBatchAtomicity();
                AddAccount("WORKLOG-SMOKE");

                DateTime date = WorkLogService.ParseDate("۱۴۰۵/۰۱/۰۱");
                Assert(date.Year >= 1900 && WorkLogService.ParseDate("2026-03-21").Year == 2026,
                    "Persian and Gregorian full-date input was not normalized safely.");
                bool oldPersianDateRejected = false;
                try { WorkLogService.ParseDate("1200/01/01"); }
                catch (FormatException) { oldPersianDateRejected = true; }
                Assert(oldPersianDateRejected, "A Jalali date outside the supported 1900–2200 Gregorian range was accepted.");
                decimal calculated = WorkLogService.CalculateTotal(2, 3, 1.25m, 125.50m, 100.25m, 40.75m);
                Assert(calculated == 602.6875m, "The daily male/female and collective overtime formula lost exact decimal precision.");
                bool badStepRejected = false;
                try { WorkLogService.CalculateTotal(1, 1, 0.30m, 100m, 90m, 40m); }
                catch (ArgumentOutOfRangeException) { badStepRejected = true; }
                Assert(badStepRejected, "Collective overtime not divisible by 0.25 hour was accepted.");

                string rateBackup = WorkLogService.SaveRates("WORKLOG-SMOKE", 125.50m, 100.25m, 40.75m);
                Assert(File.Exists(rateBackup), "Saving work-log rates did not create its pre-change backup.");
                WorkLogRate rates = WorkLogService.ReadRates("WORKLOG-SMOKE");
                Assert(rates.IsConfigured && rates.MaleDailyRate == 125.50m && rates.FemaleDailyRate == 100.25m &&
                    rates.OvertimeHourlyRate == 40.75m, "Per-account exact rates did not round-trip.");

                var entry = new WorkLogEntry
                {
                    WorkDate = date,
                    AccountCode = "WORKLOG-SMOKE",
                    MenCount = 2,
                    WomenCount = 3,
                    OvertimeHours = 1.25m,
                    Notes = "کارکرد جمعی و محاسبهٔ دقیق"
                };
                string entryBackup = WorkLogService.SaveEntry(entry);
                Assert(entry.Id > 0 && File.Exists(entryBackup), "Saving a daily work row did not persist it with a backup.");
                DataTable rows = WorkLogService.LoadEntries();
                Assert(rows.Rows.Count == 1 && (long)rows.Rows[0]["شناسه"] == entry.Id &&
                    (decimal)rows.Rows[0]["جمع ردیف"] == 602.6875m && (decimal)rows.Rows[0]["ساعات اضافه‌کاری"] == 1.25m,
                    "The work-log ledger did not preserve its row total and quarter-hour input.");

                bool duplicateRejected = false;
                try
                {
                    WorkLogService.SaveEntry(new WorkLogEntry { WorkDate = date, AccountCode = "WORKLOG-SMOKE", MenCount = 1 });
                }
                catch (InvalidOperationException) { duplicateRejected = true; }
                Assert(duplicateRejected, "A second row for the same account and work date was silently added.");

                WorkLogService.SaveRates("WORKLOG-SMOKE", 200m, 150m, 50m);
                rows = WorkLogService.LoadEntries();
                Assert((decimal)rows.Rows[0]["نرخ روزانهٔ مرد"] == 125.50m &&
                    (decimal)rows.Rows[0]["نرخ روزانهٔ زن"] == 100.25m &&
                    (decimal)rows.Rows[0]["جمع ردیف"] == 602.6875m,
                    "Changing the current rate overwrote the immutable rates captured by an existing work row.");

                entry.Notes = "بازبینی و ویرایش‌شده";
                WorkLogService.SaveEntry(entry);
                using (var connection = Database.Open())
                using (var command = connection.CreateCommand())
                {
                    command.CommandText = "SELECT COUNT(*) FROM OperationEvents WHERE Module='WorkLog' AND ReferenceType='WorkLogEntry' AND BeforeHash IS NOT NULL AND length(AfterHash)=64";
                    Assert(Convert.ToInt32(command.ExecuteScalar(), CultureInfo.InvariantCulture) == 1,
                        "Editing a work row did not write before/after hashes to the operation audit.");
                }

                string backupDirectory = DatabaseBackupService.BackupDirectory;
                string movedDirectory = backupDirectory + "-worklog-fixture";
                Directory.Move(backupDirectory, movedDirectory);
                File.WriteAllText(backupDirectory, "block work log backup creation");
                bool backupFailureRejected = false;
                try
                {
                    try
                    {
                        WorkLogService.SaveEntry(new WorkLogEntry
                        {
                            WorkDate = date.AddDays(1), AccountCode = "WORKLOG-SMOKE", MenCount = 1, Notes = "نباید ثبت شود"
                        });
                    }
                    catch (Exception) { backupFailureRejected = true; }
                    Assert(backupFailureRejected && WorkLogService.LoadEntries().Rows.Count == 1,
                        "A backup failure allowed a work-log row to be committed.");
                }
                finally
                {
                    File.Delete(backupDirectory);
                    Directory.Move(movedDirectory, backupDirectory);
                }

                VerifyV16RollbackAndRetry(testDirectory);
            }
            finally
            {
                Environment.SetEnvironmentVariable("MAZAN_INVOICE_DATA_DIR", originalDirectory);
                Environment.SetEnvironmentVariable("MAZAN_INVOICE_SKIP_DEFAULT_CATALOG", originalSkipCatalog);
                try { if (Directory.Exists(testDirectory)) Directory.Delete(testDirectory, true); }
                catch { }
            }
        }
    }
}
