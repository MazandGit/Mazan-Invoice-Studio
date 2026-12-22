using System;
using System.Data.SQLite;
using System.IO;
using System.Linq;

namespace MazandashtCalculator
{
    internal static class CalculatorDataStoreMigrationSmoke
    {
        internal static void Run()
        {
            string directory = Path.Combine(Path.GetTempPath(), "MindMazan-Calculator-Migration-Smoke-" + Guid.NewGuid().ToString("N"));
            Directory.CreateDirectory(directory);
            try
            {
                CreateVersionOneDatabase(Path.Combine(directory, "CalculatorData.db"), false);
                var store = new CalculatorDataStore(directory);
                CalculatorHistoryItem migrated = store.ListHistory("legacy-user").Single();
                Assert(migrated.Expression == "7+5" && migrated.DisplayExpressionText == "7+5",
                    "The v1-to-v3 migration did not preserve history or seed its display expression.");
                Assert(ReadVersion(store.DatabasePath) == 3 && !HasTable(store.DatabasePath, "CalculatorVariable"),
                    "The calculator sidecar did not migrate to v3 and remove persistent variable storage.");
                string[] safetyBackups = Directory.GetFiles(store.BackupDirectory, "BeforeUpgrade-v3-*.db");
                Assert(safetyBackups.Length == 1 && ReadVersion(safetyBackups[0]) == 1 && HasTable(safetyBackups[0], "CalculatorVariable"),
                    "The migration did not retain the verified pre-upgrade database and its legacy variable data.");

                string duplicateDirectory = Path.Combine(directory, "duplicate");
                Directory.CreateDirectory(duplicateDirectory);
                string duplicatePath = Path.Combine(duplicateDirectory, "CalculatorData.db");
                CreateVersionOneDatabase(duplicatePath, true);
                bool rejected = false;
                string rejectionMessage = "";
                try { new CalculatorDataStore(duplicateDirectory); }
                catch (Exception ex) { rejected = true; rejectionMessage = ex.ToString(); }
                Assert(rejected && rejectionMessage.Contains("BeforeUpgrade-v3-") &&
                    ReadVersion(duplicatePath) == 1 && !HasColumn(duplicatePath, "DisplayExpression"),
                    "A conflicting legacy formula name was destructively migrated instead of rolling back.");
                Assert(Directory.GetFiles(Path.Combine(duplicateDirectory, "CalculatorBackups"), "BeforeUpgrade-v3-*.db").Length == 1,
                    "A rejected migration did not preserve its verified rollback backup.");
            }
            finally
            {
                try { if (Directory.Exists(directory)) Directory.Delete(directory, true); }
                catch { }
            }
        }

        private static void CreateVersionOneDatabase(string path, bool duplicateFormulaNames)
        {
            using (var connection = new SQLiteConnection("Data Source=" + path + ";Version=3;Pooling=False;"))
            {
                connection.Open();
                using (var command = connection.CreateCommand())
                {
                    command.CommandText = @"
CREATE TABLE CalculatorSchemaMigrations(Version INTEGER PRIMARY KEY,AppliedAtUtc TEXT NOT NULL,Description TEXT NOT NULL);
INSERT INTO CalculatorSchemaMigrations(Version,AppliedAtUtc,Description) VALUES(1,'2026-01-01T00:00:00Z','v1 fixture');
CREATE TABLE CalculatorHistory(
    HistoryId INTEGER PRIMARY KEY AUTOINCREMENT, UserId TEXT NOT NULL, Expression TEXT NOT NULL,
    ResultExact TEXT NULL, Mode TEXT NOT NULL, Succeeded INTEGER NOT NULL,
    ErrorText TEXT NOT NULL DEFAULT '', StepsText TEXT NOT NULL DEFAULT '', CreatedAtUtc TEXT NOT NULL);
INSERT INTO CalculatorHistory(UserId,Expression,ResultExact,Mode,Succeeded,CreatedAtUtc)
VALUES('legacy-user','7+5','12','Standard',1,'2026-01-01T00:00:00Z');
CREATE TABLE SavedFormula(
    FormulaId TEXT PRIMARY KEY NOT NULL, UserId TEXT NOT NULL, Name TEXT NOT NULL,
    Category TEXT NOT NULL DEFAULT '', Expression TEXT NOT NULL, IsFavorite INTEGER NOT NULL DEFAULT 0,
    CreatedAtUtc TEXT NOT NULL, UpdatedAtUtc TEXT NOT NULL, UNIQUE(UserId,Name), UNIQUE(UserId,FormulaId));
CREATE TABLE FormulaParameter(
    UserId TEXT NOT NULL, FormulaId TEXT NOT NULL, Name TEXT NOT NULL, Ordinal INTEGER NOT NULL,
    DataType TEXT NOT NULL, IsRequired INTEGER NOT NULL, MinValueExact TEXT NULL, MaxValueExact TEXT NULL,
    PRIMARY KEY(UserId,FormulaId,Name), UNIQUE(UserId,FormulaId,Ordinal));
CREATE TABLE CalculatorVariable(
    UserId TEXT NOT NULL, Name TEXT NOT NULL, ValueExact TEXT NOT NULL, UpdatedAtUtc TEXT NOT NULL,
    PRIMARY KEY(UserId,Name));
CREATE TABLE CalculatorPreference(
    UserId TEXT NOT NULL, Key TEXT NOT NULL, Value TEXT NOT NULL, UpdatedAtUtc TEXT NOT NULL,
    PRIMARY KEY(UserId,Key));
INSERT INTO CalculatorVariable(UserId,Name,ValueExact,UpdatedAtUtc) VALUES('legacy-user','rate','2','2026-01-01T00:00:00Z');";
                    if (duplicateFormulaNames)
                        command.CommandText += @"
INSERT INTO SavedFormula(FormulaId,UserId,Name,Category,Expression,IsFavorite,CreatedAtUtc,UpdatedAtUtc)
VALUES('f1','legacy-user','sum','','a+b',0,'2026-01-01T00:00:00Z','2026-01-01T00:00:00Z');
INSERT INTO SavedFormula(FormulaId,UserId,Name,Category,Expression,IsFavorite,CreatedAtUtc,UpdatedAtUtc)
VALUES('f2','legacy-user','SUM','','a-b',0,'2026-01-01T00:00:00Z','2026-01-01T00:00:00Z');";
                    command.ExecuteNonQuery();
                }
            }
        }

        private static int ReadVersion(string path)
        {
            using (var connection = new SQLiteConnection("Data Source=" + path + ";Version=3;Pooling=False;Read Only=True;"))
            using (var command = connection.CreateCommand())
            {
                connection.Open();
                command.CommandText = "SELECT MAX(Version) FROM CalculatorSchemaMigrations";
                return Convert.ToInt32(command.ExecuteScalar());
            }
        }

        private static bool HasColumn(string path, string columnName)
        {
            using (var connection = new SQLiteConnection("Data Source=" + path + ";Version=3;Pooling=False;Read Only=True;"))
            using (var command = connection.CreateCommand())
            {
                connection.Open();
                command.CommandText = "PRAGMA table_info(CalculatorHistory)";
                using (var reader = command.ExecuteReader())
                    while (reader.Read())
                        if (string.Equals(reader.GetString(1), columnName, StringComparison.OrdinalIgnoreCase)) return true;
            }
            return false;
        }

        private static bool HasTable(string path, string tableName)
        {
            using (var connection = new SQLiteConnection("Data Source=" + path + ";Version=3;Pooling=False;Read Only=True;"))
            using (var command = connection.CreateCommand())
            {
                connection.Open();
                command.CommandText = "SELECT COUNT(*) FROM sqlite_master WHERE type='table' AND name=@name";
                command.Parameters.AddWithValue("@name", tableName);
                return Convert.ToInt32(command.ExecuteScalar()) == 1;
            }
        }

        private static void Assert(bool value, string message)
        {
            if (!value) throw new InvalidOperationException(message);
        }
    }
}
