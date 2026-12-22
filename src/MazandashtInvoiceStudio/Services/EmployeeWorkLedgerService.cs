using System;
using System.Collections.Generic;
using System.Data;
using System.Data.SQLite;
using System.Globalization;
using System.Linq;
using System.Text;
using MazandashtInvoiceStudio.Core;
using MazandashtInvoiceStudio.Models;

namespace MazandashtInvoiceStudio.Services
{
    internal static class EmployeeWorkLedgerService
    {
        internal static List<EmployeeWorkGroup> LoadGroups(bool includeInactive = false)
        {
            UserSecurityService.Demand(AppPermission.ViewEmployeeLedger);
            var result = new List<EmployeeWorkGroup>();
            using (var connection = Database.Open())
            using (var command = connection.CreateCommand())
            {
                command.CommandText = @"SELECT g.GroupId,g.Name,g.ForemanEmployeeId,e.EmployeeCode,
(e.FirstName||' '||e.LastName),g.MaleDayRateExact,g.FemaleDayRateExact,g.OvertimeHourlyRateExact,g.Currency,g.IsActive,g.UpdatedAt
FROM EmployeeWorkGroups g JOIN Employees e ON e.Id=g.ForemanEmployeeId" +
                    (includeInactive ? "" : " WHERE g.IsActive=1") + " ORDER BY g.IsActive DESC,g.Name,g.GroupId";
                using (var reader = command.ExecuteReader())
                    while (reader.Read()) result.Add(new EmployeeWorkGroup
                    {
                        Id = reader.GetInt32(0), Name = reader.GetString(1), ForemanEmployeeId = reader.GetInt32(2),
                        ForemanCode = reader.GetString(3), ForemanName = reader.GetString(4),
                        MaleDayRate = Parse(reader.GetString(5)), FemaleDayRate = Parse(reader.GetString(6)),
                        OvertimeHourlyRate = Parse(reader.GetString(7)), Currency = reader.GetString(8),
                        IsActive = reader.GetInt32(9) == 1, UpdatedAt = reader.GetString(10)
                    });
            }
            return result;
        }

        internal static string SaveGroup(EmployeeWorkGroup group)
        {
            UserSecurityService.Demand(AppPermission.ManageEmployees);
            if (group == null) throw new ArgumentNullException(nameof(group));
            group.Name = (group.Name ?? "").Trim();
            if (group.Name.Length == 0 || group.Name.Length > 120) throw new ArgumentException("نام گروه را تا ۱۲۰ نویسه وارد کنید.");
            if (group.ForemanEmployeeId <= 0) throw new ArgumentException("سرپرست گروه را از دفتر کارکنان انتخاب کنید.");
            if (group.MaleDayRate < 0m || group.FemaleDayRate < 0m || group.OvertimeHourlyRate < 0m)
                throw new ArgumentException("نرخ روز و اضافه‌کاری نمی‌تواند منفی باشد.");
            if (group.Currency != "تومان" && group.Currency != "ریال") throw new ArgumentException("واحد پول گروه معتبر نیست.");
            string backup = RequireBackup("ثبت نرخ‌های گروه کارگری");
            string now = DateTime.UtcNow.ToString("o", CultureInfo.InvariantCulture);
            using (var connection = Database.Open())
            using (var transaction = connection.BeginTransaction(IsolationLevel.Serializable))
            {
                string foremanCode, foremanName;
                using (var command = connection.CreateCommand())
                {
                    command.Transaction = transaction;
                    command.CommandText = "SELECT EmployeeCode,FirstName||' '||LastName FROM Employees WHERE Id=@id AND IsActive=1";
                    command.Parameters.AddWithValue("@id", group.ForemanEmployeeId);
                    using (var reader = command.ExecuteReader())
                    {
                        if (!reader.Read()) throw new InvalidOperationException("سرپرست انتخاب‌شده فعال نیست یا وجود ندارد.");
                        foremanCode = reader.GetString(0); foremanName = reader.GetString(1);
                    }
                }
                string before = group.Id == 0 ? "" : SnapshotGroup(connection, transaction, group.Id);
                if (group.Id == 0)
                {
                    using (var command = connection.CreateCommand())
                    {
                        command.Transaction = transaction;
                        command.CommandText = @"INSERT INTO EmployeeWorkGroups(Name,ForemanEmployeeId,MaleDayRateExact,FemaleDayRateExact,
OvertimeHourlyRateExact,Currency,IsActive,CreatedAt,UpdatedAt) VALUES(@name,@foreman,@male,@female,@overtime,@currency,@active,@now,@now);
SELECT last_insert_rowid();";
                        AddGroupParameters(command, group, now);
                        group.Id = Convert.ToInt32(command.ExecuteScalar(), CultureInfo.InvariantCulture);
                    }
                }
                else
                {
                    using (var command = connection.CreateCommand())
                    {
                        command.Transaction = transaction;
                        command.CommandText = @"UPDATE EmployeeWorkGroups SET Name=@name,ForemanEmployeeId=@foreman,
MaleDayRateExact=@male,FemaleDayRateExact=@female,OvertimeHourlyRateExact=@overtime,Currency=@currency,
IsActive=@active,UpdatedAt=@now WHERE GroupId=@id";
                        AddGroupParameters(command, group, now);
                        command.Parameters.AddWithValue("@id", group.Id);
                        if (command.ExecuteNonQuery() != 1) throw new InvalidOperationException("گروه کارکرد پیدا نشد.");
                    }
                }
                string after = SnapshotGroup(connection, transaction, group.Id);
                AddEvent(connection, transaction, "GROUP", group.Id.ToString(CultureInfo.InvariantCulture),
                    before.Length == 0 ? "CREATE" : "UPDATE", before, after,
                    "ثبت گروه «" + group.Name + "» با سرپرست " + foremanCode + "؛ Backup=" + backup, now);
                transaction.Commit();
                group.ForemanCode = foremanCode; group.ForemanName = foremanName; group.UpdatedAt = now;
            }
            return backup;
        }

        internal static List<EmployeeWorkEntry> LoadEntries(string periodKey, int? groupId = null)
        {
            UserSecurityService.Demand(AppPermission.ViewEmployeeLedger);
            ValidatePeriod(periodKey);
            var result = new List<EmployeeWorkEntry>();
            using (var connection = Database.Open())
            using (var command = connection.CreateCommand())
            {
                command.CommandText = @"SELECT EntryId,GroupId,ForemanEmployeeId,GroupNameSnapshot,ForemanCodeSnapshot,ForemanNameSnapshot,
WorkDate,PeriodKey,MalePersonDaysExact,FemalePersonDaysExact,OvertimeHoursExact,MaleDayRateExact,FemaleDayRateExact,
OvertimeHourlyRateExact,GrossAmountExact,GuaranteeAmountExact,PayCapExact,Currency,Notes,UpdatedAt
FROM EmployeeWorkEntries WHERE PeriodKey=@period" + (groupId.HasValue ? " AND GroupId=@group" : "") + " ORDER BY WorkDate,EntryId";
                command.Parameters.AddWithValue("@period", periodKey);
                if (groupId.HasValue) command.Parameters.AddWithValue("@group", groupId.Value);
                using (var reader = command.ExecuteReader())
                    while (reader.Read()) result.Add(new EmployeeWorkEntry
                    {
                        EntryId = reader.GetString(0), GroupId = reader.GetInt32(1), ForemanEmployeeId = reader.GetInt32(2),
                        GroupNameSnapshot = reader.GetString(3), ForemanCodeSnapshot = reader.GetString(4), ForemanNameSnapshot = reader.GetString(5),
                        WorkDate = DateTime.ParseExact(reader.GetString(6), "yyyy-MM-dd", CultureInfo.InvariantCulture), PeriodKey = reader.GetString(7),
                        MalePersonDays = Parse(reader.GetString(8)), FemalePersonDays = Parse(reader.GetString(9)), OvertimeHours = Parse(reader.GetString(10)),
                        MaleDayRate = Parse(reader.GetString(11)), FemaleDayRate = Parse(reader.GetString(12)), OvertimeHourlyRate = Parse(reader.GetString(13)),
                        GrossAmount = Parse(reader.GetString(14)), GuaranteeAmount = Parse(reader.GetString(15)), PayCapAmount = Parse(reader.GetString(16)),
                        Currency = reader.GetString(17), Notes = reader.GetString(18), UpdatedAt = reader.GetString(19)
                    });
            }
            return result;
        }

        internal static EmployeeWorkEntry SaveEntry(EmployeeWorkEntry entry)
        {
            UserSecurityService.Demand(AppPermission.EditEmployeeLedger);
            if (entry == null) throw new ArgumentNullException(nameof(entry));
            if (entry.WorkDate == DateTime.MinValue) throw new ArgumentException("تاریخ کارکرد معتبر نیست.");
            string period = PeriodKey(entry.WorkDate);
            if (!string.IsNullOrWhiteSpace(entry.PeriodKey) && entry.PeriodKey != period)
                throw new ArgumentException("ماه انتخاب‌شده با تاریخ ردیف هم‌خوان نیست.");
            if (entry.MalePersonDays < 0m || entry.FemalePersonDays < 0m || entry.OvertimeHours < 0m ||
                entry.MalePersonDays + entry.FemalePersonDays + entry.OvertimeHours <= 0m)
                throw new ArgumentException("تعداد نفرروز مرد/زن یا ساعات اضافه‌کاری را وارد کنید.");
            if (entry.Notes != null && entry.Notes.Trim().Length > 1000) throw new ArgumentException("شرح کارکرد حداکثر ۱۰۰۰ نویسه است.");

            string backup = RequireBackup("ثبت کارکرد کارکنان");
            string now = DateTime.UtcNow.ToString("o", CultureInfo.InvariantCulture);
            using (var connection = Database.Open())
            using (var transaction = connection.BeginTransaction(IsolationLevel.Serializable))
            {
                EmployeeWorkGroup group;
                using (var command = connection.CreateCommand())
                {
                    command.Transaction = transaction;
                    command.CommandText = @"SELECT g.GroupId,g.Name,g.ForemanEmployeeId,e.EmployeeCode,e.FirstName||' '||e.LastName,
 g.MaleDayRateExact,g.FemaleDayRateExact,g.OvertimeHourlyRateExact,g.Currency,g.UpdatedAt
FROM EmployeeWorkGroups g JOIN Employees e ON e.Id=g.ForemanEmployeeId
WHERE g.GroupId=@id AND g.IsActive=1 AND e.IsActive=1";
                    command.Parameters.AddWithValue("@id", entry.GroupId);
                    using (var reader = command.ExecuteReader())
                    {
                        if (!reader.Read()) throw new InvalidOperationException("گروه فعال و سرپرست آن را انتخاب کنید.");
                        group = new EmployeeWorkGroup
                        {
                            Id = reader.GetInt32(0), Name = reader.GetString(1), ForemanEmployeeId = reader.GetInt32(2),
                            ForemanCode = reader.GetString(3), ForemanName = reader.GetString(4),
                            MaleDayRate = Parse(reader.GetString(5)), FemaleDayRate = Parse(reader.GetString(6)),
                            OvertimeHourlyRate = Parse(reader.GetString(7)), Currency = reader.GetString(8), UpdatedAt = reader.GetString(9)
                        };
                    }
                }
                entry.PeriodKey = period;
                entry.ForemanEmployeeId = group.ForemanEmployeeId;
                entry.GroupNameSnapshot = group.Name;
                entry.ForemanCodeSnapshot = group.ForemanCode;
                entry.ForemanNameSnapshot = group.ForemanName;
                entry.MaleDayRate = group.MaleDayRate; entry.FemaleDayRate = group.FemaleDayRate;
                entry.OvertimeHourlyRate = group.OvertimeHourlyRate; entry.Currency = group.Currency;
                entry.GrossAmount = checked(entry.MalePersonDays * entry.MaleDayRate + entry.FemalePersonDays * entry.FemaleDayRate + entry.OvertimeHours * entry.OvertimeHourlyRate);
                entry.GuaranteeAmount = checked(entry.GrossAmount * 0.20m);
                entry.PayCapAmount = entry.GrossAmount - entry.GuaranteeAmount;
                if (string.IsNullOrWhiteSpace(entry.EntryId)) entry.EntryId = Guid.NewGuid().ToString("N");
                string before = SnapshotEntry(connection, transaction, entry.EntryId);
                if (before.Length == 0)
                {
                    entry.UpdatedAt = now;
                    using (var command = connection.CreateCommand())
                    {
                        command.Transaction = transaction;
                        command.CommandText = @"INSERT INTO EmployeeWorkEntries(EntryId,GroupId,ForemanEmployeeId,GroupNameSnapshot,ForemanCodeSnapshot,
ForemanNameSnapshot,WorkDate,PeriodKey,MalePersonDaysExact,FemalePersonDaysExact,OvertimeHoursExact,MaleDayRateExact,FemaleDayRateExact,
OvertimeHourlyRateExact,GrossAmountExact,GuaranteeAmountExact,PayCapExact,Currency,Notes,CreatedAt,UpdatedAt,CreatedBy,UpdatedBy)
VALUES(@id,@group,@employee,@groupName,@code,@name,@date,@period,@maleDays,@femaleDays,@overtime,@maleRate,@femaleRate,@otRate,
@gross,@guarantee,@cap,@currency,@notes,@now,@now,@actor,@actor)";
                        AddEntryParameters(command, entry, now);
                        command.ExecuteNonQuery();
                    }
                }
                else
                {
                    if (string.IsNullOrWhiteSpace(entry.UpdatedAt)) throw new InvalidOperationException("برای ویرایش، ردیف کارکرد را دوباره بارگذاری کنید.");
                    int changed;
                    using (var command = connection.CreateCommand())
                    {
                        command.Transaction = transaction;
                        command.CommandText = @"UPDATE EmployeeWorkEntries SET GroupId=@group,ForemanEmployeeId=@employee,GroupNameSnapshot=@groupName,
ForemanCodeSnapshot=@code,ForemanNameSnapshot=@name,WorkDate=@date,PeriodKey=@period,MalePersonDaysExact=@maleDays,
FemalePersonDaysExact=@femaleDays,OvertimeHoursExact=@overtime,MaleDayRateExact=@maleRate,FemaleDayRateExact=@femaleRate,
OvertimeHourlyRateExact=@otRate,GrossAmountExact=@gross,GuaranteeAmountExact=@guarantee,PayCapExact=@cap,Currency=@currency,
Notes=@notes,UpdatedAt=@now,UpdatedBy=@actor WHERE EntryId=@id AND UpdatedAt=@expected";
                        AddEntryParameters(command, entry, now);
                        command.Parameters.AddWithValue("@id", entry.EntryId); command.Parameters.AddWithValue("@expected", entry.UpdatedAt);
                        changed = command.ExecuteNonQuery();
                    }
                    if (changed != 1) throw new InvalidOperationException("ردیف هم‌زمان تغییر کرده است؛ فهرست را بازخوانی کنید.");
                    entry.UpdatedAt = now;
                }
                string after = SnapshotEntry(connection, transaction, entry.EntryId);
                AddEvent(connection, transaction, "WORK_ENTRY", entry.EntryId, before.Length == 0 ? "CREATE" : "UPDATE",
                    before, after, "ثبت کارکرد گروه «" + group.Name + "»؛ ۲۰٪ ضمانت؛ Backup=" + backup, now);
                transaction.Commit();
            }
            return entry;
        }

        internal static List<EmployeeLedgerPayment> LoadPayments(string periodKey, int? foremanEmployeeId = null)
        {
            UserSecurityService.Demand(AppPermission.ViewEmployeeLedger);
            ValidatePeriod(periodKey);
            var result = new List<EmployeeLedgerPayment>();
            using (var connection = Database.Open())
            using (var command = connection.CreateCommand())
            {
                command.CommandText = @"SELECT p.Id,p.PaymentKey,p.ForemanEmployeeId,e.EmployeeCode,e.FirstName||' '||e.LastName,
p.PeriodKey,p.PaymentDate,p.AmountExact,p.Currency,p.Method,p.ConfirmationState,p.Notes,p.UpdatedAt
FROM EmployeeLedgerPayments p JOIN Employees e ON e.Id=p.ForemanEmployeeId WHERE p.PeriodKey=@period" +
                    (foremanEmployeeId.HasValue ? " AND p.ForemanEmployeeId=@employee" : "") + " ORDER BY p.PaymentDate,p.Id";
                command.Parameters.AddWithValue("@period", periodKey);
                if (foremanEmployeeId.HasValue) command.Parameters.AddWithValue("@employee", foremanEmployeeId.Value);
                using (var reader = command.ExecuteReader())
                    while (reader.Read()) result.Add(new EmployeeLedgerPayment
                    {
                        Id = reader.GetInt64(0), PaymentKey = reader.GetString(1), ForemanEmployeeId = reader.GetInt32(2),
                        EmployeeCode = reader.GetString(3), EmployeeName = reader.GetString(4), PeriodKey = reader.GetString(5),
                        PaymentDate = DateTime.ParseExact(reader.GetString(6), "yyyy-MM-dd", CultureInfo.InvariantCulture),
                        Amount = Parse(reader.GetString(7)), Currency = reader.GetString(8), Method = reader.GetString(9),
                        ConfirmationState = reader.GetString(10), Notes = reader.GetString(11), UpdatedAt = reader.GetString(12)
                    });
            }
            return result;
        }

        internal static EmployeeLedgerPayment SavePayment(EmployeeLedgerPayment payment)
        {
            UserSecurityService.Demand(AppPermission.EditEmployeeLedger);
            if (payment == null) throw new ArgumentNullException(nameof(payment));
            if (payment.ForemanEmployeeId <= 0) throw new ArgumentException("سرپرست کارکرد را انتخاب کنید.");
            if (payment.Amount <= 0m) throw new ArgumentException("مبلغ پرداخت باید بزرگ‌تر از صفر باشد.");
            if (payment.PaymentDate == DateTime.MinValue) throw new ArgumentException("تاریخ پرداخت معتبر نیست.");
            ValidatePeriod(payment.PeriodKey);
            if (PeriodKey(payment.PaymentDate) != payment.PeriodKey) throw new ArgumentException("تاریخ پرداخت با ماه انتخاب‌شده هم‌خوان نیست.");
            if (payment.Currency != "تومان" && payment.Currency != "ریال") throw new ArgumentException("واحد پول پرداخت معتبر نیست.");
            if (payment.ConfirmationState != "confirmed" && payment.ConfirmationState != "pending") throw new ArgumentException("وضعیت پرداخت معتبر نیست.");
            if (string.IsNullOrWhiteSpace(payment.Method)) throw new ArgumentException("روش پرداخت را انتخاب کنید.");
            string backup = RequireBackup("ثبت پرداخت/علی‌الحساب کارکنان");
            string now = DateTime.UtcNow.ToString("o", CultureInfo.InvariantCulture);
            if (string.IsNullOrWhiteSpace(payment.PaymentKey)) payment.PaymentKey = Guid.NewGuid().ToString("N");
            using (var connection = Database.Open())
            using (var transaction = connection.BeginTransaction(IsolationLevel.Serializable))
            {
                int active;
                using (var command = connection.CreateCommand())
                {
                    command.Transaction = transaction; command.CommandText = "SELECT COUNT(*) FROM Employees WHERE Id=@id";
                    command.Parameters.AddWithValue("@id", payment.ForemanEmployeeId); active = Convert.ToInt32(command.ExecuteScalar(), CultureInfo.InvariantCulture);
                }
                if (active != 1) throw new InvalidOperationException("کارمند/سرپرست انتخاب‌شده وجود ندارد.");
                string before = SnapshotPayment(connection, transaction, payment.PaymentKey);
                if (before.Length == 0)
                {
                    using (var command = connection.CreateCommand())
                    {
                        command.Transaction = transaction;
                        command.CommandText = @"INSERT INTO EmployeeLedgerPayments(PaymentKey,ForemanEmployeeId,PeriodKey,PaymentDate,Amount,AmountExact,
Currency,Method,ConfirmationState,Notes,CreatedAt,UpdatedAt,CreatedBy) VALUES(@key,@employee,@period,@date,@amount,@exact,@currency,@method,@state,@notes,@now,@now,@actor)";
                        AddPaymentParameters(command, payment, now);
                        command.ExecuteNonQuery();
                    }
                }
                else
                {
                    if (string.IsNullOrWhiteSpace(payment.UpdatedAt)) throw new InvalidOperationException("برای ویرایش، پرداخت را دوباره بارگذاری کنید.");
                    using (var command = connection.CreateCommand())
                    {
                        command.Transaction = transaction;
                        command.CommandText = @"UPDATE EmployeeLedgerPayments SET ForemanEmployeeId=@employee,PeriodKey=@period,PaymentDate=@date,
Amount=@amount,AmountExact=@exact,Currency=@currency,Method=@method,ConfirmationState=@state,Notes=@notes,UpdatedAt=@now
WHERE PaymentKey=@key AND UpdatedAt=@expected";
                        AddPaymentParameters(command, payment, now);
                        command.Parameters.AddWithValue("@expected", payment.UpdatedAt);
                        if (command.ExecuteNonQuery() != 1) throw new InvalidOperationException("پرداخت هم‌زمان تغییر کرده است؛ فهرست را تازه کنید.");
                    }
                }
                using (var read = connection.CreateCommand())
                {
                    read.Transaction = transaction; read.CommandText = "SELECT Id FROM EmployeeLedgerPayments WHERE PaymentKey=@key";
                    read.Parameters.AddWithValue("@key", payment.PaymentKey); payment.Id = Convert.ToInt64(read.ExecuteScalar(), CultureInfo.InvariantCulture);
                }
                payment.UpdatedAt = now;
                string after = SnapshotPayment(connection, transaction, payment.PaymentKey);
                AddEvent(connection, transaction, "PAYMENT", payment.PaymentKey, before.Length == 0 ? "CREATE" : "UPDATE",
                    before, after, "ثبت پرداخت/علی‌الحساب «" + payment.EmployeeCode + "»؛ Backup=" + backup, now);
                transaction.Commit();
            }
            return payment;
        }

        internal static List<EmployeeWorkPeriodSummary> Summarize(string periodKey)
        {
            UserSecurityService.Demand(AppPermission.ViewEmployeeLedger);
            ValidatePeriod(periodKey);
            List<EmployeeWorkEntry> entries = LoadEntries(periodKey);
            List<EmployeeLedgerPayment> payments = LoadPayments(periodKey);
            var result = new List<EmployeeWorkPeriodSummary>();
            foreach (var group in entries.GroupBy(item => new { item.ForemanEmployeeId, item.ForemanCodeSnapshot, item.ForemanNameSnapshot, item.Currency }))
            {
                var rows = group.ToList();
                decimal gross = rows.Sum(item => item.GrossAmount);
                decimal paid = payments.Where(item => item.ForemanEmployeeId == group.Key.ForemanEmployeeId && item.Currency == group.Key.Currency && item.IsConfirmed).Sum(item => item.Amount);
                decimal pending = payments.Where(item => item.ForemanEmployeeId == group.Key.ForemanEmployeeId && item.Currency == group.Key.Currency && !item.IsConfirmed).Sum(item => item.Amount);
                result.Add(new EmployeeWorkPeriodSummary
                {
                    PeriodKey = periodKey, EmployeeId = group.Key.ForemanEmployeeId, EmployeeCode = group.Key.ForemanCodeSnapshot,
                    EmployeeName = group.Key.ForemanNameSnapshot, Currency = group.Key.Currency,
                    MalePersonDays = rows.Sum(item => item.MalePersonDays), FemalePersonDays = rows.Sum(item => item.FemalePersonDays),
                    OvertimeHours = rows.Sum(item => item.OvertimeHours), GrossAccrued = gross,
                    GuaranteeHeld = gross * 0.20m, PaymentCap = gross * 0.80m,
                    ConfirmedPayments = paid, PendingPayments = pending, EntryCount = rows.Count
                });
            }
            return result.OrderBy(item => item.EmployeeName, StringComparer.Ordinal).ThenBy(item => item.Currency, StringComparer.Ordinal).ToList();
        }

        internal static List<EmployeeWorkPeriodSummary> SummarizeAllPeriods()
        {
            UserSecurityService.Demand(AppPermission.ViewEmployeeLedger);
            var keys = new List<string>();
            using (var connection = Database.Open())
            using (var command = connection.CreateCommand())
            {
                command.CommandText = "SELECT DISTINCT PeriodKey FROM EmployeeWorkEntries UNION SELECT DISTINCT PeriodKey FROM EmployeeLedgerPayments ORDER BY PeriodKey DESC";
                using (var reader = command.ExecuteReader()) while (reader.Read()) keys.Add(reader.GetString(0));
            }
            return keys.SelectMany(Summarize).ToList();
        }

        internal static string PeriodKey(DateTime date)
        {
            var calendar = new PersianCalendar();
            return calendar.GetYear(date).ToString("0000", CultureInfo.InvariantCulture) + "-" + calendar.GetMonth(date).ToString("00", CultureInfo.InvariantCulture);
        }

        internal static DateTime FirstDayOfJalaliMonth(string periodKey)
        {
            ValidatePeriod(periodKey);
            string[] pieces = periodKey.Split('-');
            int year = int.Parse(pieces[0], CultureInfo.InvariantCulture), month = int.Parse(pieces[1], CultureInfo.InvariantCulture);
            var calendar = new PersianCalendar();
            return calendar.ToDateTime(year, month, 1, 0, 0, 0, 0);
        }

        internal static string PeriodLabel(string periodKey)
        {
            ValidatePeriod(periodKey);
            string[] pieces = periodKey.Split('-');
            int month = int.Parse(pieces[1], CultureInfo.InvariantCulture);
            string[] names = { "فروردین", "اردیبهشت", "خرداد", "تیر", "مرداد", "شهریور", "مهر", "آبان", "آذر", "دی", "بهمن", "اسفند" };
            return PersianText.Digits(names[month - 1] + " " + pieces[0]);
        }

        private static void ValidatePeriod(string periodKey)
        {
            string[] pieces = (periodKey ?? "").Split('-');
            if (pieces.Length != 2 || pieces[0].Length != 4 || pieces[1].Length != 2 ||
                !int.TryParse(pieces[0], NumberStyles.None, CultureInfo.InvariantCulture, out int year) ||
                !int.TryParse(pieces[1], NumberStyles.None, CultureInfo.InvariantCulture, out int month) || year < 1 || month < 1 || month > 12)
                throw new ArgumentException("ماه باید به شکل سال-ماه شمسی مانند ۱۴۰۵-۰۸ باشد.", nameof(periodKey));
        }

        private static string SnapshotGroup(SQLiteConnection connection, SQLiteTransaction transaction, int id)
        {
            using (var command = connection.CreateCommand())
            {
                command.Transaction = transaction; command.CommandText = @"SELECT Name,ForemanEmployeeId,MaleDayRateExact,FemaleDayRateExact,OvertimeHourlyRateExact,Currency,IsActive,UpdatedAt FROM EmployeeWorkGroups WHERE GroupId=@id";
                command.Parameters.AddWithValue("@id", id);
                using (var reader = command.ExecuteReader())
                {
                    if (!reader.Read()) return "";
                    return Join(Enumerable.Range(0, reader.FieldCount).Select(index => reader.IsDBNull(index) ? "" : Convert.ToString(reader[index], CultureInfo.InvariantCulture)));
                }
            }
        }

        private static string SnapshotEntry(SQLiteConnection connection, SQLiteTransaction transaction, string id)
        {
            using (var command = connection.CreateCommand())
            {
                command.Transaction = transaction; command.CommandText = @"SELECT GroupId,ForemanEmployeeId,WorkDate,PeriodKey,MalePersonDaysExact,FemalePersonDaysExact,
OvertimeHoursExact,MaleDayRateExact,FemaleDayRateExact,OvertimeHourlyRateExact,GrossAmountExact,GuaranteeAmountExact,PayCapExact,Currency,Notes,UpdatedAt
FROM EmployeeWorkEntries WHERE EntryId=@id";
                command.Parameters.AddWithValue("@id", id);
                using (var reader = command.ExecuteReader())
                {
                    if (!reader.Read()) return "";
                    return Join(Enumerable.Range(0, reader.FieldCount).Select(index => reader.IsDBNull(index) ? "" : Convert.ToString(reader[index], CultureInfo.InvariantCulture)));
                }
            }
        }

        private static string SnapshotPayment(SQLiteConnection connection, SQLiteTransaction transaction, string key)
        {
            using (var command = connection.CreateCommand())
            {
                command.Transaction = transaction; command.CommandText = @"SELECT ForemanEmployeeId,PeriodKey,PaymentDate,AmountExact,Currency,Method,ConfirmationState,Notes,UpdatedAt
FROM EmployeeLedgerPayments WHERE PaymentKey=@key";
                command.Parameters.AddWithValue("@key", key);
                using (var reader = command.ExecuteReader())
                {
                    if (!reader.Read()) return "";
                    return Join(Enumerable.Range(0, reader.FieldCount).Select(index => reader.IsDBNull(index) ? "" : Convert.ToString(reader[index], CultureInfo.InvariantCulture)));
                }
            }
        }

        private static string Join(IEnumerable<string> values)
        {
            var output = new StringBuilder();
            foreach (string item in values)
            {
                string value = item ?? "";
                output.Append(value.Length.ToString(CultureInfo.InvariantCulture)).Append(':').Append(value).Append('|');
            }
            return output.ToString();
        }

        private static void AddEvent(SQLiteConnection connection, SQLiteTransaction transaction, string entityType,
            string entityId, string eventType, string before, string after, string details, string now)
        {
            using (var command = connection.CreateCommand())
            {
                command.Transaction = transaction;
                command.CommandText = @"INSERT INTO EmployeeWorkEvents(EntityType,EntityId,EventType,Actor,BeforeSnapshot,AfterSnapshot,Details,CreatedAt)
VALUES(@entity,@id,@event,@actor,@before,@after,@details,@now)";
                command.Parameters.AddWithValue("@entity", entityType); command.Parameters.AddWithValue("@id", entityId);
                command.Parameters.AddWithValue("@event", eventType); command.Parameters.AddWithValue("@actor", UserSecurityService.CurrentDisplayName ?? "");
                command.Parameters.AddWithValue("@before", before ?? ""); command.Parameters.AddWithValue("@after", after ?? "");
                command.Parameters.AddWithValue("@details", details ?? ""); command.Parameters.AddWithValue("@now", now);
                command.ExecuteNonQuery();
            }
        }

        private static void AddGroupParameters(SQLiteCommand command, EmployeeWorkGroup group, string now)
        {
            command.Parameters.AddWithValue("@name", group.Name); command.Parameters.AddWithValue("@foreman", group.ForemanEmployeeId);
            command.Parameters.AddWithValue("@male", Exact(group.MaleDayRate)); command.Parameters.AddWithValue("@female", Exact(group.FemaleDayRate));
            command.Parameters.AddWithValue("@overtime", Exact(group.OvertimeHourlyRate)); command.Parameters.AddWithValue("@currency", group.Currency);
            command.Parameters.AddWithValue("@active", group.IsActive ? 1 : 0); command.Parameters.AddWithValue("@now", now);
        }

        private static void AddEntryParameters(SQLiteCommand command, EmployeeWorkEntry entry, string now)
        {
            command.Parameters.AddWithValue("@id", entry.EntryId); command.Parameters.AddWithValue("@group", entry.GroupId);
            command.Parameters.AddWithValue("@employee", entry.ForemanEmployeeId); command.Parameters.AddWithValue("@groupName", entry.GroupNameSnapshot);
            command.Parameters.AddWithValue("@code", entry.ForemanCodeSnapshot); command.Parameters.AddWithValue("@name", entry.ForemanNameSnapshot);
            command.Parameters.AddWithValue("@date", entry.WorkDate.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture));
            command.Parameters.AddWithValue("@period", entry.PeriodKey); command.Parameters.AddWithValue("@maleDays", Exact(entry.MalePersonDays));
            command.Parameters.AddWithValue("@femaleDays", Exact(entry.FemalePersonDays)); command.Parameters.AddWithValue("@overtime", Exact(entry.OvertimeHours));
            command.Parameters.AddWithValue("@maleRate", Exact(entry.MaleDayRate)); command.Parameters.AddWithValue("@femaleRate", Exact(entry.FemaleDayRate));
            command.Parameters.AddWithValue("@otRate", Exact(entry.OvertimeHourlyRate)); command.Parameters.AddWithValue("@gross", Exact(entry.GrossAmount));
            command.Parameters.AddWithValue("@guarantee", Exact(entry.GuaranteeAmount)); command.Parameters.AddWithValue("@cap", Exact(entry.PayCapAmount));
            command.Parameters.AddWithValue("@currency", entry.Currency); command.Parameters.AddWithValue("@notes", entry.Notes ?? "");
            command.Parameters.AddWithValue("@now", now); command.Parameters.AddWithValue("@actor", UserSecurityService.CurrentDisplayName ?? "");
        }

        private static void AddPaymentParameters(SQLiteCommand command, EmployeeLedgerPayment payment, string now)
        {
            command.Parameters.AddWithValue("@key", payment.PaymentKey); command.Parameters.AddWithValue("@employee", payment.ForemanEmployeeId);
            command.Parameters.AddWithValue("@period", payment.PeriodKey); command.Parameters.AddWithValue("@date", payment.PaymentDate.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture));
            command.Parameters.AddWithValue("@amount", payment.Amount); command.Parameters.AddWithValue("@exact", Exact(payment.Amount));
            command.Parameters.AddWithValue("@currency", payment.Currency); command.Parameters.AddWithValue("@method", payment.Method.Trim());
            command.Parameters.AddWithValue("@state", payment.ConfirmationState); command.Parameters.AddWithValue("@notes", payment.Notes ?? "");
            command.Parameters.AddWithValue("@now", now); command.Parameters.AddWithValue("@actor", UserSecurityService.CurrentDisplayName ?? "");
        }

        private static string RequireBackup(string operation)
        {
            try { return DatabaseBackupService.CreateBackup(); }
            catch (Exception ex) { throw new InvalidOperationException("برای " + operation + " پشتیبان‌گیری الزامی است؛ تغییری ثبت نشد.", ex); }
        }
        private static string Exact(decimal value) => value.ToString("0.############################", CultureInfo.InvariantCulture);
        private static decimal Parse(string value) => decimal.Parse(value, NumberStyles.Float, CultureInfo.InvariantCulture);
    }
}
