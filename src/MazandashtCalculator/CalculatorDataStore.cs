using System;
using System.Collections.Generic;
using System.Data;
using System.Data.SQLite;
using System.Globalization;
using System.IO;
using System.Linq;

namespace MazandashtCalculator
{
    internal sealed class CalculatorHistoryItem
    {
        public long Id { get; set; }
        public string Expression { get; set; } = "";
        public string DisplayExpression { get; set; } = "";
        public string ResultText { get; set; } = "";
        public string Mode { get; set; } = "Standard";
        public bool Succeeded { get; set; }
        public string Error { get; set; } = "";
        public string StepsText { get; set; } = "";
        public DateTime CreatedAtUtc { get; set; }
        public string DisplayResultText => Succeeded ? PersianDigits(ResultText) : "خطا";
        public string DisplayExpressionText => string.IsNullOrWhiteSpace(DisplayExpression) ? Expression : DisplayExpression;
        public string CreatedAtLabel => CreatedAtUtc == DateTime.MinValue ? "" : PersianDigits(CreatedAtUtc.ToLocalTime().ToString("yyyy/MM/dd HH:mm", CultureInfo.InvariantCulture));
        public override string ToString() => DisplayResultText + "  ·  " + Expression;

        private static string PersianDigits(string value)
        {
            var builder = new System.Text.StringBuilder(value == null ? 0 : value.Length);
            foreach (char character in value ?? "") builder.Append(character >= '0' && character <= '9' ? (char)('۰' + character - '0') : character);
            return builder.ToString();
        }
    }

    internal sealed class SavedFormula
    {
        public string Id { get; set; } = Guid.NewGuid().ToString("N");
        public string Name { get; set; } = "";
        public string Category { get; set; } = "";
        public string Expression { get; set; } = "";
        public bool IsFavorite { get; set; }
        public IList<string> Parameters { get; set; } = new List<string>();
        public DateTime UpdatedAtUtc { get; set; }
        public string DisplayName => (IsFavorite ? "★ " : "") + Name + "  ·  " + Category;
        public override string ToString() => DisplayName;
    }

    internal sealed class SessionVariable
    {
        public string Name { get; set; } = "";
        public decimal Value { get; set; }
        public string DisplayName => Name + " = " + PersianDigits(CalculatorExpressionEngine.Format(Value)) + "  · نشست جاری";
        public override string ToString() => DisplayName;

        private static string PersianDigits(string value)
        {
            var builder = new System.Text.StringBuilder(value == null ? 0 : value.Length);
            foreach (char character in value ?? "") builder.Append(character >= '0' && character <= '9' ? (char)('۰' + character - '0') : character);
            return builder.ToString();
        }
    }

    /// <summary>
    /// Calculator-only SQLite sidecar. It is deliberately separate from invoice/ledger rows and scopes every
    /// record by the authenticated MindMazan user ID supplied by the host process.
    /// </summary>
    internal sealed class CalculatorDataStore
    {
        internal const int CurrentSchemaVersion = 3;
        private readonly string databasePath;
        private readonly string connectionString;
        private readonly object gate = new object();

        internal CalculatorDataStore(string dataDirectory)
        {
            if (string.IsNullOrWhiteSpace(dataDirectory)) throw new ArgumentException("مسیر دادهٔ ماشین‌حساب معتبر نیست.", nameof(dataDirectory));
            string directory = Path.GetFullPath(dataDirectory);
            Directory.CreateDirectory(directory);
            databasePath = Path.Combine(directory, "CalculatorData.db");
            connectionString = "Data Source=" + databasePath + ";Version=3;Pooling=False;Default Timeout=5;";
            EnsureSchema();
        }

        internal string DatabasePath => databasePath;
        internal string BackupDirectory => Path.Combine(Path.GetDirectoryName(databasePath), "CalculatorBackups");

        internal void SaveHistory(string userId, string expression, CalculatorMode mode,
            CalculationResult result, Exception error, string displayExpression = null)
        {
            DemandUser(userId);
            if (string.IsNullOrWhiteSpace(expression)) return;
            string steps = result == null ? "" : string.Join(Environment.NewLine, result.Steps.Select(step => step.ToString()));
            lock (gate)
            using (var connection = Open())
            using (var command = connection.CreateCommand())
            {
                command.CommandText = @"INSERT INTO CalculatorHistory
(UserId,Expression,DisplayExpression,ResultExact,Mode,Succeeded,ErrorText,StepsText,CreatedAtUtc)
VALUES(@user,@expression,@displayExpression,@result,@mode,@succeeded,@error,@steps,@created)";
                command.Parameters.AddWithValue("@user", userId);
                command.Parameters.AddWithValue("@expression", expression);
                command.Parameters.AddWithValue("@displayExpression", displayExpression ?? expression);
                command.Parameters.AddWithValue("@result", result == null ? (object)DBNull.Value : CalculatorExpressionEngine.Format(result.Value));
                command.Parameters.AddWithValue("@mode", mode.ToString());
                command.Parameters.AddWithValue("@succeeded", result == null ? 0 : 1);
                command.Parameters.AddWithValue("@error", error == null ? "" : Limit(error.Message, 1000));
                command.Parameters.AddWithValue("@steps", Limit(steps, 12000));
                command.Parameters.AddWithValue("@created", DateTime.UtcNow.ToString("o", CultureInfo.InvariantCulture));
                command.ExecuteNonQuery();
            }
        }

        internal IList<CalculatorHistoryItem> ListHistory(string userId, string search = null)
        {
            DemandUser(userId);
            var items = new List<CalculatorHistoryItem>();
            lock (gate)
            using (var connection = Open())
            using (var command = connection.CreateCommand())
            {
                command.CommandText = @"SELECT HistoryId,Expression,DisplayExpression,COALESCE(ResultExact,''),Mode,Succeeded,ErrorText,StepsText,CreatedAtUtc
FROM CalculatorHistory WHERE UserId=@user AND (@search='' OR Expression LIKE @like OR DisplayExpression LIKE @like OR COALESCE(ResultExact,'') LIKE @like OR ErrorText LIKE @like)
ORDER BY HistoryId DESC";
                command.Parameters.AddWithValue("@user", userId);
                command.Parameters.AddWithValue("@search", search ?? "");
                command.Parameters.AddWithValue("@like", "%" + (search ?? "") + "%");
                using (var reader = command.ExecuteReader())
                    while (reader.Read())
                        items.Add(new CalculatorHistoryItem
                        {
                            Id = reader.GetInt64(0), Expression = reader.GetString(1), DisplayExpression = reader.GetString(2),
                            ResultText = reader.GetString(3), Mode = reader.GetString(4), Succeeded = reader.GetInt32(5) == 1,
                            Error = reader.GetString(6), StepsText = reader.GetString(7), CreatedAtUtc = ParseUtc(reader.GetString(8))
                        });
            }
            return items;
        }

        internal void DeleteHistory(string userId, long historyId)
        {
            DemandUser(userId);
            lock (gate)
            using (var connection = Open())
            using (var command = connection.CreateCommand())
            {
                command.CommandText = "DELETE FROM CalculatorHistory WHERE UserId=@user AND HistoryId=@id";
                command.Parameters.AddWithValue("@user", userId); command.Parameters.AddWithValue("@id", historyId);
                command.ExecuteNonQuery();
            }
        }

        internal IList<SavedFormula> ListFormulas(string userId, string search = null)
        {
            DemandUser(userId);
            var formulas = new List<SavedFormula>();
            lock (gate)
            using (var connection = Open())
            using (var command = connection.CreateCommand())
            {
                command.CommandText = @"SELECT FormulaId,Name,Category,Expression,IsFavorite,UpdatedAtUtc
FROM SavedFormula WHERE UserId=@user AND (@search='' OR Name LIKE @like OR Category LIKE @like OR Expression LIKE @like)
ORDER BY IsFavorite DESC,Category COLLATE NOCASE,Name COLLATE NOCASE";
                command.Parameters.AddWithValue("@user", userId); command.Parameters.AddWithValue("@search", search ?? "");
                command.Parameters.AddWithValue("@like", "%" + (search ?? "") + "%");
                using (var reader = command.ExecuteReader())
                    while (reader.Read())
                        formulas.Add(new SavedFormula
                        {
                            Id = reader.GetString(0), Name = reader.GetString(1), Category = reader.GetString(2),
                            Expression = reader.GetString(3), IsFavorite = reader.GetInt32(4) == 1,
                            UpdatedAtUtc = ParseUtc(reader.GetString(5))
                        });
            }
            foreach (SavedFormula formula in formulas) formula.Parameters = LoadParameters(userId, formula.Id);
            return formulas;
        }

        internal void SaveFormula(string userId, string name, string category, string expression,
            IEnumerable<string> parameters, string formulaId = null)
        {
            DemandUser(userId);
            string cleanName = (name ?? "").Trim();
            string cleanCategory = (category ?? "").Trim();
            string cleanExpression = (expression ?? "").Trim();
            if (cleanName.Length == 0 || cleanName.Length > 100) throw new InvalidOperationException("نام فرمول باید ۱ تا ۱۰۰ نویسه باشد.");
            if (cleanCategory.Length > 80) throw new InvalidOperationException("نام دسته‌بندی بیش از حد بلند است.");
            if (cleanExpression.Length == 0 || cleanExpression.Length > CalculatorExpressionEngine.MaximumExpressionLength)
                throw new InvalidOperationException("عبارت فرمول خالی یا بیش از حد بلند است.");
            string id = string.IsNullOrWhiteSpace(formulaId) ? Guid.NewGuid().ToString("N") : formulaId;
            List<string> parameterNames = (parameters ?? Enumerable.Empty<string>()).Select(x => (x ?? "").Trim().TrimStart('@'))
                .Distinct(StringComparer.OrdinalIgnoreCase).ToList();
            foreach (string parameter in parameterNames)
                if (!CalculatorExpressionEngine.IsValidVariableName(parameter)) throw new InvalidOperationException("پارامتر فرمول معتبر نیست: " + parameter);

            lock (gate)
            using (var connection = Open())
            using (var transaction = connection.BeginTransaction(IsolationLevel.Serializable))
            using (var command = connection.CreateCommand())
            {
                command.Transaction = transaction;
                command.CommandText = "SELECT UserId FROM SavedFormula WHERE FormulaId=@id LIMIT 1";
                command.Parameters.AddWithValue("@id", id);
                object existingOwner = command.ExecuteScalar();
                if (existingOwner != null && !string.Equals(Convert.ToString(existingOwner, CultureInfo.InvariantCulture), userId, StringComparison.Ordinal))
                    throw new InvalidOperationException("شناسهٔ فرمول متعلق به کاربر دیگری است و قابل بازنویسی نیست.");
                command.Parameters.Clear();
                command.CommandText = "SELECT FormulaId FROM SavedFormula WHERE UserId=@user AND Name=@name COLLATE NOCASE AND FormulaId<>@id LIMIT 1";
                command.Parameters.AddWithValue("@user", userId);
                command.Parameters.AddWithValue("@name", cleanName);
                command.Parameters.AddWithValue("@id", id);
                if (command.ExecuteScalar() != null) throw new InvalidOperationException("این نام در کتابخانهٔ همین کاربر استفاده شده است؛ نام یکتا انتخاب کنید.");
                command.Parameters.Clear();
                string updatedAt = DateTime.UtcNow.ToString("o", CultureInfo.InvariantCulture);
                command.CommandText = @"UPDATE SavedFormula SET Name=@name,Category=@category,Expression=@expression,UpdatedAtUtc=@now
WHERE FormulaId=@id AND UserId=@user";
                command.Parameters.AddWithValue("@id", id); command.Parameters.AddWithValue("@user", userId);
                command.Parameters.AddWithValue("@name", cleanName); command.Parameters.AddWithValue("@category", cleanCategory);
                command.Parameters.AddWithValue("@expression", cleanExpression); command.Parameters.AddWithValue("@now", updatedAt);
                int updatedRows = command.ExecuteNonQuery();
                if (updatedRows == 0)
                {
                    command.Parameters.Clear();
                    command.CommandText = @"INSERT INTO SavedFormula
(FormulaId,UserId,Name,Category,Expression,IsFavorite,CreatedAtUtc,UpdatedAtUtc)
VALUES(@id,@user,@name,@category,@expression,0,@now,@now)";
                    command.Parameters.AddWithValue("@id", id); command.Parameters.AddWithValue("@user", userId);
                    command.Parameters.AddWithValue("@name", cleanName); command.Parameters.AddWithValue("@category", cleanCategory);
                    command.Parameters.AddWithValue("@expression", cleanExpression); command.Parameters.AddWithValue("@now", updatedAt);
                    command.ExecuteNonQuery();
                }
                command.Parameters.Clear();
                command.CommandText = "DELETE FROM FormulaParameter WHERE UserId=@user AND FormulaId=@id";
                command.Parameters.AddWithValue("@user", userId); command.Parameters.AddWithValue("@id", id);
                command.ExecuteNonQuery();
                command.Parameters.Clear();
                command.CommandText = @"INSERT INTO FormulaParameter(UserId,FormulaId,Name,Ordinal,DataType,IsRequired,MinValueExact,MaxValueExact)
VALUES(@user,@id,@parameter,@ordinal,'decimal',1,NULL,NULL)";
                command.Parameters.AddWithValue("@user", userId); command.Parameters.AddWithValue("@id", id);
                command.Parameters.Add("@parameter", System.Data.DbType.String);
                command.Parameters.Add("@ordinal", System.Data.DbType.Int32);
                for (int index = 0; index < parameterNames.Count; index++)
                {
                    command.Parameters["@parameter"].Value = parameterNames[index];
                    command.Parameters["@ordinal"].Value = index;
                    command.ExecuteNonQuery();
                }
                transaction.Commit();
            }
        }

        internal void ToggleFavorite(string userId, string formulaId)
        {
            DemandUser(userId);
            lock (gate)
            using (var connection = Open())
            using (var command = connection.CreateCommand())
            {
                command.CommandText = "UPDATE SavedFormula SET IsFavorite=CASE WHEN IsFavorite=1 THEN 0 ELSE 1 END,UpdatedAtUtc=@now WHERE UserId=@user AND FormulaId=@id";
                command.Parameters.AddWithValue("@now", DateTime.UtcNow.ToString("o", CultureInfo.InvariantCulture));
                command.Parameters.AddWithValue("@user", userId); command.Parameters.AddWithValue("@id", formulaId);
                command.ExecuteNonQuery();
            }
        }

        internal void DeleteFormula(string userId, string formulaId)
        {
            DemandUser(userId);
            lock (gate)
            using (var connection = Open())
            using (var command = connection.CreateCommand())
            {
                command.CommandText = "DELETE FROM SavedFormula WHERE UserId=@user AND FormulaId=@id";
                command.Parameters.AddWithValue("@user", userId); command.Parameters.AddWithValue("@id", formulaId);
                command.ExecuteNonQuery();
            }
        }

        internal string GetPreference(string userId, string key, string fallback = "")
        {
            DemandUser(userId);
            lock (gate)
            using (var connection = Open())
            using (var command = connection.CreateCommand())
            {
                command.CommandText = "SELECT Value FROM CalculatorPreference WHERE UserId=@user AND Key=@key";
                command.Parameters.AddWithValue("@user", userId); command.Parameters.AddWithValue("@key", key);
                object result = command.ExecuteScalar();
                return result == null || result == DBNull.Value ? fallback : Convert.ToString(result, CultureInfo.InvariantCulture);
            }
        }

        internal void SetPreference(string userId, string key, string value)
        {
            DemandUser(userId);
            lock (gate)
            using (var connection = Open())
            using (var command = connection.CreateCommand())
            {
                command.CommandText = "INSERT OR REPLACE INTO CalculatorPreference(UserId,Key,Value,UpdatedAtUtc) VALUES(@user,@key,@value,@updated)";
                command.Parameters.AddWithValue("@user", userId); command.Parameters.AddWithValue("@key", key);
                command.Parameters.AddWithValue("@value", value ?? ""); command.Parameters.AddWithValue("@updated", DateTime.UtcNow.ToString("o", CultureInfo.InvariantCulture));
                command.ExecuteNonQuery();
            }
        }

        internal string CreateBackup()
        {
            Directory.CreateDirectory(BackupDirectory);
            string target = Path.Combine(BackupDirectory, "Calculator-" + DateTime.UtcNow.ToString("yyyyMMdd-HHmmss-fffffff", CultureInfo.InvariantCulture) + "-" + Guid.NewGuid().ToString("N") + ".db");
            lock (gate) BackupDatabase(databasePath, target);
            ValidateDatabase(target);
            return target;
        }

        internal void RestoreBackup(string backupPath, bool confirmed)
        {
            if (!confirmed) throw new InvalidOperationException("بازیابی بدون تأیید صریح کاربر مجاز نیست.");
            string source = Path.GetFullPath(backupPath ?? "");
            if (!File.Exists(source)) throw new FileNotFoundException("فایل پشتیبان ماشین‌حساب پیدا نشد.", source);
            if (string.Equals(source, databasePath, StringComparison.OrdinalIgnoreCase)) throw new InvalidOperationException("فایل فعال را نمی‌توان به‌عنوان پشتیبان بازیابی کرد.");
            ValidateDatabase(source);
            string safety = CreateBackup();
            string temporary = databasePath + ".restore-" + Guid.NewGuid().ToString("N");
            string previous = databasePath + ".previous-" + Guid.NewGuid().ToString("N");
            try
            {
                BackupDatabase(source, temporary);
                ValidateDatabase(temporary);
                SQLiteConnection.ClearAllPools();
                if (File.Exists(databasePath)) File.Replace(temporary, databasePath, previous, true);
                else File.Move(temporary, databasePath);
                EnsureSchema();
                if (File.Exists(previous)) File.Delete(previous);
            }
            catch (Exception ex)
            {
                if (File.Exists(temporary)) File.Delete(temporary);
                if (File.Exists(previous))
                {
                    try
                    {
                        SQLiteConnection.ClearAllPools();
                        string failed = databasePath + ".failed-" + Guid.NewGuid().ToString("N");
                        File.Replace(previous, databasePath, failed, true);
                        if (File.Exists(failed)) File.Delete(failed);
                    }
                    catch { /* The verified safety backup remains available in CalculatorBackups. */ }
                }
                throw new InvalidOperationException("بازیابی کامل نشد؛ پایگاه قبلی حفظ شد یا نسخهٔ ایمنی آن در «" + safety + "» قرار دارد.", ex);
            }
        }

        private IList<string> LoadParameters(string userId, string formulaId)
        {
            var values = new List<string>();
            using (var connection = Open())
            using (var command = connection.CreateCommand())
            {
                command.CommandText = "SELECT Name FROM FormulaParameter WHERE UserId=@user AND FormulaId=@id ORDER BY Ordinal";
                command.Parameters.AddWithValue("@user", userId); command.Parameters.AddWithValue("@id", formulaId);
                using (var reader = command.ExecuteReader()) while (reader.Read()) values.Add(reader.GetString(0));
            }
            return values;
        }

        private void EnsureSchema()
        {
            lock (gate)
            {
                int objectCount = 0, version = 0;
                if (File.Exists(databasePath) && new FileInfo(databasePath).Length > 0)
                {
                    using (var connection = Open())
                    using (var command = connection.CreateCommand())
                    {
                        command.CommandText = "SELECT COUNT(*) FROM sqlite_master WHERE type IN ('table','index') AND name NOT LIKE 'sqlite_%'";
                        objectCount = Convert.ToInt32(command.ExecuteScalar(), CultureInfo.InvariantCulture);
                        command.CommandText = "SELECT COUNT(*) FROM sqlite_master WHERE type='table' AND name='CalculatorSchemaMigrations'";
                        bool hasVersionTable = Convert.ToInt32(command.ExecuteScalar(), CultureInfo.InvariantCulture) > 0;
                        if (hasVersionTable)
                        {
                            command.CommandText = "SELECT COALESCE(MAX(Version),0) FROM CalculatorSchemaMigrations";
                            version = Convert.ToInt32(command.ExecuteScalar(), CultureInfo.InvariantCulture);
                        }
                        else if (objectCount > 0)
                            throw new InvalidDataException("فایل CalculatorData.db ساختار شناخته‌شدهٔ ماشین‌حساب ندارد؛ برای جلوگیری از بازنویسی، مهاجرت متوقف شد.");
                    }
                }
                if (version > CurrentSchemaVersion) throw new InvalidOperationException("پایگاه دادهٔ ماشین‌حساب از نسخهٔ جدیدتری است و تغییر داده نشد.");
                if (version == 0 && objectCount == 0)
                {
                    using (var connection = Open())
                    using (var transaction = connection.BeginTransaction(IsolationLevel.Serializable))
                    using (var command = connection.CreateCommand())
                    {
                        command.Transaction = transaction;
                        command.CommandText = SchemaSql;
                        command.Parameters.AddWithValue("@applied", DateTime.UtcNow.ToString("o", CultureInfo.InvariantCulture));
                        command.ExecuteNonQuery();
                        transaction.Commit();
                    }
                }
                else if (version < CurrentSchemaVersion)
                {
                    // Keep a verified rollback copy before any migration changes an existing sidecar.
                    string safetyBackup = CreateBackupForUpgrade();
                    try { ApplyMigrations(version); }
                    catch (Exception migrationError)
                    {
                        throw new InvalidOperationException("مهاجرت ماشین‌حساب کامل نشد؛ نسخهٔ قبلی/میانی حفظ شده و پشتیبان ایمنی در «" + safetyBackup + "» قرار دارد.", migrationError);
                    }
                }
                ValidateDatabase(databasePath);
            }
        }

        private void ApplyMigrations(int version)
        {
            while (version < CurrentSchemaVersion)
            {
                using (var connection = Open())
                using (var transaction = connection.BeginTransaction(IsolationLevel.Serializable))
                using (var command = connection.CreateCommand())
                {
                    command.Transaction = transaction;
                    if (version == 1)
                    {
                        if (!HasColumn(connection, transaction, "CalculatorHistory", "DisplayExpression"))
                        {
                            command.CommandText = "ALTER TABLE CalculatorHistory ADD COLUMN DisplayExpression TEXT NOT NULL DEFAULT ''";
                            command.ExecuteNonQuery();
                        }
                        command.CommandText = "UPDATE CalculatorHistory SET DisplayExpression=Expression WHERE DisplayExpression IS NULL OR DisplayExpression=''";
                        command.ExecuteNonQuery();
                        command.CommandText = "CREATE UNIQUE INDEX IF NOT EXISTS IX_SavedFormula_UserNameNoCase ON SavedFormula(UserId,Name COLLATE NOCASE)";
                        command.ExecuteNonQuery();
                        command.CommandText = "INSERT INTO CalculatorSchemaMigrations(Version,AppliedAtUtc,Description) VALUES(2,@applied,'Store display labels separately from executable history expressions')";
                        command.Parameters.AddWithValue("@applied", DateTime.UtcNow.ToString("o", CultureInfo.InvariantCulture));
                        command.ExecuteNonQuery();
                    }
                    else if (version == 2)
                    {
                        command.CommandText = "DROP INDEX IF EXISTS IX_CalculatorVariable_UserNameNoCase";
                        command.ExecuteNonQuery();
                        command.CommandText = "DROP TABLE IF EXISTS CalculatorVariable";
                        command.ExecuteNonQuery();
                        command.CommandText = "INSERT INTO CalculatorSchemaMigrations(Version,AppliedAtUtc,Description) VALUES(3,@applied,'Keep calculator variables in the active session only')";
                        command.Parameters.AddWithValue("@applied", DateTime.UtcNow.ToString("o", CultureInfo.InvariantCulture));
                        command.ExecuteNonQuery();
                    }
                    else throw new InvalidOperationException("مهاجرت پایگاه دادهٔ ماشین‌حساب برای نسخهٔ " + version + " تعریف نشده است.");
                    transaction.Commit();
                }
                version++;
            }
        }

        private static bool HasColumn(SQLiteConnection connection, SQLiteTransaction transaction, string tableName, string columnName)
        {
            using (var command = connection.CreateCommand())
            {
                if (transaction != null) command.Transaction = transaction;
                command.CommandText = "PRAGMA table_info(" + tableName + ")";
                using (var reader = command.ExecuteReader())
                    while (reader.Read())
                        if (string.Equals(reader.GetString(1), columnName, StringComparison.OrdinalIgnoreCase)) return true;
            }
            return false;
        }

        private string CreateBackupForUpgrade()
        {
            Directory.CreateDirectory(BackupDirectory);
            string backup = Path.Combine(BackupDirectory, "BeforeUpgrade-v" + CurrentSchemaVersion + "-" + DateTime.UtcNow.ToString("yyyyMMdd-HHmmss-fffffff", CultureInfo.InvariantCulture) + "-" + Guid.NewGuid().ToString("N") + ".db");
            BackupDatabase(databasePath, backup);
            ValidateDatabase(backup);
            return backup;
        }

        private SQLiteConnection Open()
        {
            var connection = new SQLiteConnection(connectionString);
            connection.Open();
            using (var command = connection.CreateCommand())
            {
                command.CommandText = "PRAGMA foreign_keys=ON; PRAGMA busy_timeout=5000;";
                command.ExecuteNonQuery();
            }
            return connection;
        }

        private static void BackupDatabase(string sourcePath, string targetPath)
        {
            string directory = Path.GetDirectoryName(Path.GetFullPath(targetPath));
            Directory.CreateDirectory(directory);
            string temporary = targetPath + ".tmp-" + Guid.NewGuid().ToString("N");
            try
            {
                using (var source = new SQLiteConnection("Data Source=" + sourcePath + ";Version=3;Pooling=False;Read Only=True;"))
                using (var destination = new SQLiteConnection("Data Source=" + temporary + ";Version=3;Pooling=False;"))
                {
                    source.Open(); destination.Open();
                    source.BackupDatabase(destination, "main", "main", -1, null, 0);
                }
                ValidateDatabase(temporary);
                if (File.Exists(targetPath)) File.Delete(targetPath);
                File.Move(temporary, targetPath);
            }
            finally { if (File.Exists(temporary)) File.Delete(temporary); }
        }

        private static void ValidateDatabase(string path)
        {
            using (var connection = new SQLiteConnection("Data Source=" + path + ";Version=3;Pooling=False;Read Only=True;"))
            {
                connection.Open();
                using (var command = connection.CreateCommand())
                {
                    command.CommandText = "PRAGMA integrity_check";
                    if (!string.Equals(Convert.ToString(command.ExecuteScalar(), CultureInfo.InvariantCulture), "ok", StringComparison.OrdinalIgnoreCase))
                        throw new InvalidDataException("بررسی تمامیت فایل SQLite ماشین‌حساب ناموفق بود.");
                    command.CommandText = "SELECT COALESCE(MAX(Version),0) FROM CalculatorSchemaMigrations";
                    int version = Convert.ToInt32(command.ExecuteScalar(), CultureInfo.InvariantCulture);
                    if (version < 1 || version > CurrentSchemaVersion) throw new InvalidDataException("نسخهٔ فایل پشتیبان ماشین‌حساب پشتیبانی نمی‌شود.");
                    command.CommandText = "SELECT COUNT(*) FROM sqlite_master WHERE type='table' AND name IN ('CalculatorSchemaMigrations','CalculatorHistory','SavedFormula','FormulaParameter','CalculatorPreference')";
                    if (Convert.ToInt32(command.ExecuteScalar(), CultureInfo.InvariantCulture) != 5)
                        throw new InvalidDataException("جداول اصلی فایل SQLite ماشین‌حساب کامل نیستند.");
                    command.CommandText = "SELECT COUNT(*) FROM sqlite_master WHERE type='table' AND name='CalculatorVariable'";
                    int hasVariableTable = Convert.ToInt32(command.ExecuteScalar(), CultureInfo.InvariantCulture);
                    if ((version < 3 && hasVariableTable != 1) || (version >= 3 && hasVariableTable != 0))
                        throw new InvalidDataException("ساختار ماندگاری متغیرها با نسخهٔ فایل ماشین‌حساب سازگار نیست.");
                    if (version >= 2 && !HasColumn(connection, null, "CalculatorHistory", "DisplayExpression"))
                        throw new InvalidDataException("ستون نمایش تاریخچه در نسخهٔ فعلی فایل SQLite ماشین‌حساب وجود ندارد.");
                    if (version >= 2)
                    {
                        command.CommandText = "SELECT COUNT(*) FROM sqlite_master WHERE type='index' AND name='IX_SavedFormula_UserNameNoCase'";
                        if (Convert.ToInt32(command.ExecuteScalar(), CultureInfo.InvariantCulture) != 1)
                            throw new InvalidDataException("قید یکتایی نام فرمول کاربرمحور در فایل SQLite ماشین‌حساب وجود ندارد.");
                    }
                }
            }
        }

        private static DateTime ParseUtc(string value)
        {
            return DateTime.TryParse(value, CultureInfo.InvariantCulture, DateTimeStyles.RoundtripKind, out DateTime result)
                ? result.ToUniversalTime() : DateTime.MinValue;
        }

        private static string Limit(string value, int maximum)
        {
            value = value ?? "";
            return value.Length <= maximum ? value : value.Substring(0, maximum);
        }

        private static void DemandUser(string userId)
        {
            if (string.IsNullOrWhiteSpace(userId) || userId.Length > 200)
                throw new InvalidOperationException("شناسهٔ کاربر ماشین‌حساب معتبر نیست.");
        }

        private const string SchemaSql = @"
PRAGMA foreign_keys=ON;
CREATE TABLE CalculatorSchemaMigrations(Version INTEGER PRIMARY KEY,AppliedAtUtc TEXT NOT NULL,Description TEXT NOT NULL);
CREATE TABLE CalculatorHistory(
    HistoryId INTEGER PRIMARY KEY AUTOINCREMENT,
    UserId TEXT NOT NULL,
    Expression TEXT NOT NULL,
    DisplayExpression TEXT NOT NULL DEFAULT '',
    ResultExact TEXT NULL,
    Mode TEXT NOT NULL,
    Succeeded INTEGER NOT NULL CHECK(Succeeded IN (0,1)),
    ErrorText TEXT NOT NULL DEFAULT '',
    StepsText TEXT NOT NULL DEFAULT '',
    CreatedAtUtc TEXT NOT NULL
);
CREATE INDEX IX_CalculatorHistory_UserDate ON CalculatorHistory(UserId,HistoryId DESC);
CREATE TABLE SavedFormula(
    FormulaId TEXT PRIMARY KEY NOT NULL,
    UserId TEXT NOT NULL,
    Name TEXT NOT NULL,
    Category TEXT NOT NULL DEFAULT '',
    Expression TEXT NOT NULL,
    IsFavorite INTEGER NOT NULL DEFAULT 0 CHECK(IsFavorite IN (0,1)),
    CreatedAtUtc TEXT NOT NULL,
    UpdatedAtUtc TEXT NOT NULL,
    UNIQUE(UserId,Name),
    UNIQUE(UserId,FormulaId)
);
CREATE INDEX IX_SavedFormula_UserCategory ON SavedFormula(UserId,Category,Name);
CREATE UNIQUE INDEX IX_SavedFormula_UserNameNoCase ON SavedFormula(UserId,Name COLLATE NOCASE);
CREATE TABLE FormulaParameter(
    UserId TEXT NOT NULL,
    FormulaId TEXT NOT NULL,
    Name TEXT NOT NULL,
    Ordinal INTEGER NOT NULL,
    DataType TEXT NOT NULL CHECK(DataType='decimal'),
    IsRequired INTEGER NOT NULL CHECK(IsRequired IN (0,1)),
    MinValueExact TEXT NULL,
    MaxValueExact TEXT NULL,
    PRIMARY KEY(UserId,FormulaId,Name),
    UNIQUE(UserId,FormulaId,Ordinal),
    FOREIGN KEY(UserId,FormulaId) REFERENCES SavedFormula(UserId,FormulaId) ON DELETE CASCADE
);
CREATE TABLE CalculatorPreference(
    UserId TEXT NOT NULL,
    Key TEXT NOT NULL,
    Value TEXT NOT NULL,
    UpdatedAtUtc TEXT NOT NULL,
    PRIMARY KEY(UserId,Key)
);
INSERT INTO CalculatorSchemaMigrations(Version,AppliedAtUtc,Description)
VALUES(3,@applied,'Calculator history, formulas and preferences; variables remain session-only in memory');";
    }
}
