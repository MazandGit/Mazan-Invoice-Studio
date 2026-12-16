using System;
using System.Data;
using System.Data.SQLite;
using System.Globalization;
using System.Security.Cryptography;
using System.Text;
using MazandashtInvoiceStudio.Core;

namespace MazandashtInvoiceStudio.Services
{
    public sealed class WorkLogRate
    {
        public string AccountCode { get; internal set; } = "";
        public decimal MaleDailyRate { get; internal set; }
        public decimal FemaleDailyRate { get; internal set; }
        public decimal OvertimeHourlyRate { get; internal set; }
        public bool IsConfigured { get; internal set; }
    }

    public sealed class WorkLogEntry
    {
        public long Id { get; set; }
        public DateTime WorkDate { get; set; }
        public string AccountCode { get; set; } = "";
        public int MenCount { get; set; }
        public int WomenCount { get; set; }
        public decimal OvertimeHours { get; set; }
        public string Notes { get; set; } = "";
    }

    /// <summary>Exact-decimal daily work records with immutable rate snapshots and transactional audit.</summary>
    public static class WorkLogService
    {
        private static string Exact(decimal value) => value.ToString("0.############################", CultureInfo.InvariantCulture);
        private static string DateKey(DateTime value) => value.Date.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture);
        private static string Text(object value) => value == null || value == DBNull.Value ? "" : Convert.ToString(value, CultureInfo.InvariantCulture);

        public static DateTime ParseDate(string input)
        {
            string value = AsciiDigits((input ?? "").Trim()).Replace('-', '/').Replace('.', '/');
            string[] parts = value.Split('/');
            if (parts.Length != 3 || !int.TryParse(parts[0], NumberStyles.None, CultureInfo.InvariantCulture, out int year) ||
                !int.TryParse(parts[1], NumberStyles.None, CultureInfo.InvariantCulture, out int month) ||
                !int.TryParse(parts[2], NumberStyles.None, CultureInfo.InvariantCulture, out int day))
                throw new FormatException("تاریخ کامل شمسی مانند ۱۴۰۵/۰۱/۰۱ یا میلادی مانند 2026-03-21 وارد کنید.");
            try
            {
                if (year >= 1200 && year <= 1600)
                {
                    if (!JalaliDate.TryParse(value, DateTime.Today, out DateTime jalali))
                        throw new FormatException("تاریخ شمسی معتبر نیست.");
                    if (jalali.Year < 1900 || jalali.Year > 2200)
                        throw new FormatException("تاریخ کارکرد باید در بازهٔ ۱۹۰۰ تا ۲۲۰۰ میلادی باشد.");
                    return jalali.Date;
                }
                if (year >= 1900 && year <= 2200)
                    return new DateTime(year, month, day);
            }
            catch (ArgumentOutOfRangeException)
            {
                throw new FormatException("تاریخ واردشده معتبر نیست.");
            }
            throw new FormatException("سال باید چهاررقمی شمسی یا میلادی باشد.");
        }

        public static decimal CalculateTotal(int menCount, int womenCount, decimal overtimeHours,
            decimal maleDailyRate, decimal femaleDailyRate, decimal overtimeHourlyRate)
        {
            ValidateValues(menCount, womenCount, overtimeHours, maleDailyRate, femaleDailyRate, overtimeHourlyRate);
            checked
            {
                return menCount * maleDailyRate + womenCount * femaleDailyRate + overtimeHours * overtimeHourlyRate;
            }
        }

        public static WorkLogRate ReadRates(string accountCode)
        {
            if (string.IsNullOrWhiteSpace(accountCode)) return new WorkLogRate();
            using (var connection = Database.Open())
            using (var command = connection.CreateCommand())
            {
                command.CommandText = @"SELECT MaleDailyRateExact,FemaleDailyRateExact,OvertimeHourlyRateExact
FROM WorkLogRates WHERE AccountCode=@code";
                command.Parameters.AddWithValue("@code", accountCode.Trim());
                using (var reader = command.ExecuteReader())
                {
                    if (!reader.Read()) return new WorkLogRate { AccountCode = accountCode.Trim() };
                    return new WorkLogRate
                    {
                        AccountCode = accountCode.Trim(),
                        MaleDailyRate = ParseExact(reader.GetString(0)),
                        FemaleDailyRate = ParseExact(reader.GetString(1)),
                        OvertimeHourlyRate = ParseExact(reader.GetString(2)),
                        IsConfigured = true
                    };
                }
            }
        }

        public static string SaveRates(string accountCode, decimal maleDailyRate, decimal femaleDailyRate, decimal overtimeHourlyRate)
        {
            accountCode = (accountCode ?? "").Trim();
            if (accountCode.Length == 0) throw new ArgumentException("طرف حساب یا کارگاه را انتخاب کنید.", nameof(accountCode));
            ValidateRates(maleDailyRate, femaleDailyRate, overtimeHourlyRate);
            string backup = DatabaseBackupService.CreateBackup();
            using (var connection = Database.Open())
            using (var transaction = connection.BeginTransaction(IsolationLevel.Serializable))
            {
                EnsureAccount(connection, transaction, accountCode);
                WorkLogRate previous = ReadRates(connection, transaction, accountCode);
                string beforeHash = previous.IsConfigured ? Hash(RatePayload(accountCode, previous.MaleDailyRate, previous.FemaleDailyRate, previous.OvertimeHourlyRate)) : "";
                using (var update = connection.CreateCommand())
                {
                    update.Transaction = transaction;
                    update.CommandText = @"UPDATE WorkLogRates SET MaleDailyRateExact=@male,FemaleDailyRateExact=@female,
OvertimeHourlyRateExact=@overtime,UpdatedAt=@now WHERE AccountCode=@code";
                    update.Parameters.AddWithValue("@male", Exact(maleDailyRate));
                    update.Parameters.AddWithValue("@female", Exact(femaleDailyRate));
                    update.Parameters.AddWithValue("@overtime", Exact(overtimeHourlyRate));
                    update.Parameters.AddWithValue("@now", Now());
                    update.Parameters.AddWithValue("@code", accountCode);
                    if (update.ExecuteNonQuery() == 0)
                    {
                        using (var insert = connection.CreateCommand())
                        {
                            insert.Transaction = transaction;
                            insert.CommandText = @"INSERT INTO WorkLogRates
(AccountCode,MaleDailyRateExact,FemaleDailyRateExact,OvertimeHourlyRateExact,UpdatedAt)
VALUES(@code,@male,@female,@overtime,@now)";
                            insert.Parameters.AddWithValue("@code", accountCode);
                            insert.Parameters.AddWithValue("@male", Exact(maleDailyRate));
                            insert.Parameters.AddWithValue("@female", Exact(femaleDailyRate));
                            insert.Parameters.AddWithValue("@overtime", Exact(overtimeHourlyRate));
                            insert.Parameters.AddWithValue("@now", Now());
                            insert.ExecuteNonQuery();
                        }
                    }
                }
                string afterHash = Hash(RatePayload(accountCode, maleDailyRate, femaleDailyRate, overtimeHourlyRate));
                WriteEvent(connection, transaction, previous.IsConfigured ? "UPDATE" : "CREATE", "WorkLogRate", accountCode,
                    "نرخ روزانه مرد، زن و اضافه‌کاری ساعتی به‌روزرسانی شد.", beforeHash, afterHash);
                transaction.Commit();
            }
            return backup;
        }

        public static string SaveEntry(WorkLogEntry entry)
        {
            if (entry == null) throw new ArgumentNullException(nameof(entry));
            entry.AccountCode = (entry.AccountCode ?? "").Trim();
            entry.Notes = (entry.Notes ?? "").Trim();
            if (entry.AccountCode.Length == 0) throw new ArgumentException("طرف حساب یا کارگاه را انتخاب کنید.", nameof(entry));
            if (entry.WorkDate.Year < 1900 || entry.WorkDate.Year > 2200)
                throw new ArgumentOutOfRangeException(nameof(entry.WorkDate), "تاریخ کارکرد باید معتبر و در بازهٔ ۱۹۰۰ تا ۲۲۰۰ میلادی باشد.");
            ValidateCounts(entry.MenCount, entry.WomenCount, entry.OvertimeHours);
            string workDate = DateKey(entry.WorkDate);
            if (entry.Notes.Length > 2000) throw new ArgumentException("شرح ردیف حداکثر ۲۰۰۰ نویسه باشد.", nameof(entry));

            string backup = DatabaseBackupService.CreateBackup();
            using (var connection = Database.Open())
            using (var transaction = connection.BeginTransaction(IsolationLevel.Serializable))
            {
                string accountName = EnsureAccount(connection, transaction, entry.AccountCode);
                WorkLogRate rates = ReadRates(connection, transaction, entry.AccountCode);
                if (!rates.IsConfigured)
                    throw new InvalidOperationException("برای این طرف حساب، ابتدا نرخ روزانهٔ مرد/زن و نرخ ساعتی اضافه‌کاری را ذخیره کنید.");
                decimal total = CalculateTotal(entry.MenCount, entry.WomenCount, entry.OvertimeHours,
                    rates.MaleDailyRate, rates.FemaleDailyRate, rates.OvertimeHourlyRate);
                using (var duplicate = connection.CreateCommand())
                {
                    duplicate.Transaction = transaction;
                    duplicate.CommandText = "SELECT Id FROM WorkLogEntries WHERE WorkDate=@date AND AccountCode=@code AND Id<>@id LIMIT 1";
                    duplicate.Parameters.AddWithValue("@date", workDate);
                    duplicate.Parameters.AddWithValue("@code", entry.AccountCode);
                    duplicate.Parameters.AddWithValue("@id", entry.Id);
                    if (duplicate.ExecuteScalar() != null)
                        throw new InvalidOperationException("برای همین تاریخ و طرف حساب یک ردیف وجود دارد؛ ردیف موجود را از جدول انتخاب و ویرایش کنید.");
                }

                string beforeHash = entry.Id > 0 ? ReadEntryHash(connection, transaction, entry.Id) : "";
                if (entry.Id > 0 && beforeHash.Length == 0)
                    throw new InvalidOperationException("ردیف کارکرد دیگر وجود ندارد؛ جدول را بازخوانی کنید.");
                string now = Now();
                if (entry.Id == 0)
                {
                    using (var insert = connection.CreateCommand())
                    {
                        insert.Transaction = transaction;
                        insert.CommandText = @"INSERT INTO WorkLogEntries
(WorkDate,AccountCode,AccountNameSnapshot,MenCount,WomenCount,OvertimeHoursExact,
MaleDailyRateExact,FemaleDailyRateExact,OvertimeHourlyRateExact,TotalExact,Notes,CreatedAt,UpdatedAt)
VALUES(@date,@code,@name,@men,@women,@hours,@male,@female,@overtime,@total,@notes,@now,@now)";
                        AddEntryParameters(insert, entry, workDate, accountName, rates, total, now);
                        insert.ExecuteNonQuery();
                    }
                    using (var id = connection.CreateCommand())
                    {
                        id.Transaction = transaction; id.CommandText = "SELECT last_insert_rowid()";
                        entry.Id = Convert.ToInt64(id.ExecuteScalar(), CultureInfo.InvariantCulture);
                    }
                }
                else
                {
                    using (var update = connection.CreateCommand())
                    {
                        update.Transaction = transaction;
                        update.CommandText = @"UPDATE WorkLogEntries SET WorkDate=@date,AccountCode=@code,AccountNameSnapshot=@name,
MenCount=@men,WomenCount=@women,OvertimeHoursExact=@hours,MaleDailyRateExact=@male,
FemaleDailyRateExact=@female,OvertimeHourlyRateExact=@overtime,TotalExact=@total,Notes=@notes,UpdatedAt=@now WHERE Id=@id";
                        AddEntryParameters(update, entry, workDate, accountName, rates, total, now);
                        update.Parameters.AddWithValue("@id", entry.Id);
                        if (update.ExecuteNonQuery() != 1) throw new InvalidOperationException("ویرایش ردیف کارکرد انجام نشد؛ جدول را بازخوانی کنید.");
                    }
                }
                string action = entry.Id > 0 && beforeHash.Length > 0 ? "UPDATE" : "CREATE";
                string afterHash = Hash(EntryPayload(workDate, entry.AccountCode, entry.MenCount, entry.WomenCount,
                    entry.OvertimeHours, rates.MaleDailyRate, rates.FemaleDailyRate, rates.OvertimeHourlyRate, total, entry.Notes));
                WriteEvent(connection, transaction, action, "WorkLogEntry", entry.Id.ToString(CultureInfo.InvariantCulture),
                    "ردیف دفتر روزانهٔ کارکرد ثبت یا ویرایش شد؛ جمع ردیف: " + Exact(total), beforeHash, afterHash);
                transaction.Commit();
            }
            return backup;
        }

        public static DataTable LoadEntries(int limit = 2000)
        {
            if (limit < 1 || limit > 20000) throw new ArgumentOutOfRangeException(nameof(limit));
            var table = new DataTable("WorkLogEntries") { Locale = CultureInfo.InvariantCulture };
            table.Columns.Add("شناسه", typeof(long));
            table.Columns.Add("تاریخ", typeof(string));
            table.Columns.Add("کد حساب", typeof(string));
            table.Columns.Add("طرف حساب / کارگاه", typeof(string));
            table.Columns.Add("تعداد مرد", typeof(decimal));
            table.Columns.Add("تعداد زن", typeof(decimal));
            table.Columns.Add("ساعات اضافه‌کاری", typeof(decimal));
            table.Columns.Add("نرخ روزانهٔ مرد", typeof(decimal));
            table.Columns.Add("نرخ روزانهٔ زن", typeof(decimal));
            table.Columns.Add("نرخ ساعتی اضافه‌کاری", typeof(decimal));
            table.Columns.Add("جمع ردیف", typeof(decimal));
            table.Columns.Add("شرح", typeof(string));
            using (var connection = Database.Open())
            using (var command = connection.CreateCommand())
            {
                command.CommandText = @"SELECT Id,WorkDate,AccountCode,AccountNameSnapshot,MenCount,WomenCount,
OvertimeHoursExact,MaleDailyRateExact,FemaleDailyRateExact,OvertimeHourlyRateExact,TotalExact,Notes
FROM WorkLogEntries ORDER BY WorkDate DESC,Id DESC LIMIT @limit";
                command.Parameters.AddWithValue("@limit", limit);
                using (var reader = command.ExecuteReader())
                {
                    while (reader.Read())
                    {
                        DateTime date = DateTime.ParseExact(reader.GetString(1), "yyyy-MM-dd", CultureInfo.InvariantCulture);
                        table.Rows.Add(reader.GetInt64(0), PersianText.Digits(JalaliDate.Format(date)), reader.GetString(2), reader.GetString(3),
                            Convert.ToDecimal(reader.GetInt32(4), CultureInfo.InvariantCulture),
                            Convert.ToDecimal(reader.GetInt32(5), CultureInfo.InvariantCulture), ParseExact(reader.GetString(6)),
                            ParseExact(reader.GetString(7)), ParseExact(reader.GetString(8)), ParseExact(reader.GetString(9)),
                            ParseExact(reader.GetString(10)), reader.IsDBNull(11) ? "" : reader.GetString(11));
                    }
                }
            }
            return table;
        }

        private static void AddEntryParameters(SQLiteCommand command, WorkLogEntry entry, string workDate, string accountName,
            WorkLogRate rates, decimal total, string now)
        {
            command.Parameters.AddWithValue("@date", workDate);
            command.Parameters.AddWithValue("@code", entry.AccountCode);
            command.Parameters.AddWithValue("@name", accountName);
            command.Parameters.AddWithValue("@men", entry.MenCount);
            command.Parameters.AddWithValue("@women", entry.WomenCount);
            command.Parameters.AddWithValue("@hours", Exact(entry.OvertimeHours));
            command.Parameters.AddWithValue("@male", Exact(rates.MaleDailyRate));
            command.Parameters.AddWithValue("@female", Exact(rates.FemaleDailyRate));
            command.Parameters.AddWithValue("@overtime", Exact(rates.OvertimeHourlyRate));
            command.Parameters.AddWithValue("@total", Exact(total));
            command.Parameters.AddWithValue("@notes", entry.Notes);
            command.Parameters.AddWithValue("@now", now);
        }

        private static string EnsureAccount(SQLiteConnection connection, SQLiteTransaction transaction, string accountCode)
        {
            using (var command = connection.CreateCommand())
            {
                command.Transaction = transaction;
                command.CommandText = "SELECT Name FROM Customers WHERE Code=@code";
                command.Parameters.AddWithValue("@code", accountCode);
                object result = command.ExecuteScalar();
                if (result == null || result == DBNull.Value)
                    throw new InvalidOperationException("طرف حساب انتخاب‌شده در اطلاعات پایه پیدا نشد؛ ابتدا آن را ثبت کنید.");
                return Convert.ToString(result, CultureInfo.InvariantCulture);
            }
        }

        private static WorkLogRate ReadRates(SQLiteConnection connection, SQLiteTransaction transaction, string accountCode)
        {
            using (var command = connection.CreateCommand())
            {
                command.Transaction = transaction;
                command.CommandText = @"SELECT MaleDailyRateExact,FemaleDailyRateExact,OvertimeHourlyRateExact
FROM WorkLogRates WHERE AccountCode=@code";
                command.Parameters.AddWithValue("@code", accountCode);
                using (var reader = command.ExecuteReader())
                {
                    if (!reader.Read()) return new WorkLogRate { AccountCode = accountCode };
                    return new WorkLogRate
                    {
                        AccountCode = accountCode,
                        MaleDailyRate = ParseExact(reader.GetString(0)),
                        FemaleDailyRate = ParseExact(reader.GetString(1)),
                        OvertimeHourlyRate = ParseExact(reader.GetString(2)),
                        IsConfigured = true
                    };
                }
            }
        }

        private static string ReadEntryHash(SQLiteConnection connection, SQLiteTransaction transaction, long id)
        {
            using (var command = connection.CreateCommand())
            {
                command.Transaction = transaction;
                command.CommandText = @"SELECT WorkDate,AccountCode,MenCount,WomenCount,OvertimeHoursExact,
MaleDailyRateExact,FemaleDailyRateExact,OvertimeHourlyRateExact,TotalExact,Notes FROM WorkLogEntries WHERE Id=@id";
                command.Parameters.AddWithValue("@id", id);
                using (var reader = command.ExecuteReader())
                {
                    if (!reader.Read()) return "";
                    return Hash(string.Join("|", new[]
                    {
                        reader.GetString(0), reader.GetString(1), reader.GetInt32(2).ToString(CultureInfo.InvariantCulture),
                        reader.GetInt32(3).ToString(CultureInfo.InvariantCulture), reader.GetString(4), reader.GetString(5),
                        reader.GetString(6), reader.GetString(7), reader.GetString(8), reader.IsDBNull(9) ? "" : reader.GetString(9)
                    }));
                }
            }
        }

        private static void WriteEvent(SQLiteConnection connection, SQLiteTransaction transaction, string type,
            string referenceType, string referenceId, string description, string beforeHash, string afterHash)
        {
            using (var command = connection.CreateCommand())
            {
                command.Transaction = transaction;
                command.CommandText = @"INSERT INTO OperationEvents
(CreatedAt,EventType,Module,ReferenceType,ReferenceID,Actor,Description,BeforeHash,AfterHash,Warning)
VALUES(@now,@type,'WorkLog',@referenceType,@referenceId,@actor,@description,@before,@after,'')";
                command.Parameters.AddWithValue("@now", Now());
                command.Parameters.AddWithValue("@type", type);
                command.Parameters.AddWithValue("@referenceType", referenceType);
                command.Parameters.AddWithValue("@referenceId", referenceId);
                command.Parameters.AddWithValue("@actor", Environment.UserName ?? "");
                command.Parameters.AddWithValue("@description", description);
                command.Parameters.AddWithValue("@before", string.IsNullOrWhiteSpace(beforeHash) ? (object)DBNull.Value : beforeHash);
                command.Parameters.AddWithValue("@after", afterHash);
                command.ExecuteNonQuery();
            }
        }

        private static void ValidateValues(int menCount, int womenCount, decimal overtimeHours,
            decimal maleDailyRate, decimal femaleDailyRate, decimal overtimeHourlyRate)
        {
            ValidateCounts(menCount, womenCount, overtimeHours);
            ValidateRates(maleDailyRate, femaleDailyRate, overtimeHourlyRate);
        }

        private static void ValidateCounts(int menCount, int womenCount, decimal overtimeHours)
        {
            if (menCount < 0 || womenCount < 0) throw new ArgumentOutOfRangeException(nameof(menCount), "تعداد مرد و زن نمی‌تواند منفی باشد.");
            if (overtimeHours < 0 || overtimeHours > 100000m || overtimeHours * 4m != decimal.Truncate(overtimeHours * 4m))
                throw new ArgumentOutOfRangeException(nameof(overtimeHours), "ساعات اضافه‌کاری باید نامنفی و با گام ۰٫۲۵ ساعت باشد.");
        }

        private static void ValidateRates(decimal maleDailyRate, decimal femaleDailyRate, decimal overtimeHourlyRate)
        {
            if (maleDailyRate < 0 || femaleDailyRate < 0 || overtimeHourlyRate < 0)
                throw new ArgumentOutOfRangeException("نرخ روزانه و نرخ اضافه‌کاری نمی‌تواند منفی باشد.");
        }

        private static string RatePayload(string code, decimal male, decimal female, decimal overtime) =>
            string.Join("|", code, Exact(male), Exact(female), Exact(overtime));

        private static string EntryPayload(string date, string code, int men, int women, decimal hours,
            decimal male, decimal female, decimal overtime, decimal total, string notes) =>
            string.Join("|", date, code, men.ToString(CultureInfo.InvariantCulture), women.ToString(CultureInfo.InvariantCulture),
                Exact(hours), Exact(male), Exact(female), Exact(overtime), Exact(total), notes ?? "");

        private static string Hash(string value)
        {
            using (SHA256 algorithm = SHA256.Create())
                return BitConverter.ToString(algorithm.ComputeHash(Encoding.UTF8.GetBytes(value ?? ""))).Replace("-", "");
        }

        private static decimal ParseExact(string value)
        {
            if (!decimal.TryParse(value, NumberStyles.Float, CultureInfo.InvariantCulture, out decimal parsed))
                throw new InvalidOperationException("مقدار اعشاری دفتر کارکرد در پایگاه داده معتبر نیست.");
            return parsed;
        }

        private static string Now() => DateTime.UtcNow.ToString("o", CultureInfo.InvariantCulture);

        private static string AsciiDigits(string value)
        {
            var result = new StringBuilder(value.Length);
            foreach (char character in value)
                result.Append(character >= '۰' && character <= '۹' ? (char)('0' + character - '۰') :
                    character >= '٠' && character <= '٩' ? (char)('0' + character - '٠') : character);
            return result.ToString();
        }
    }
}
