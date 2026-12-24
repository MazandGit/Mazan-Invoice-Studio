using System;
using System.Collections.Generic;
using System.Data;
using System.Data.SQLite;
using System.Globalization;
using System.IO;
using System.Linq;
using MazandashtInvoiceStudio.Core;
using MazandashtInvoiceStudio.Models;

namespace MazandashtInvoiceStudio.Services
{
    internal static class EmployeeService
    {
        internal static List<EmployeeRecord> Load()
        {
            UserSecurityService.Demand(AppPermission.ViewEmployees);
            var result = new List<EmployeeRecord>();
            using (var connection = Database.Open())
            using (var command = connection.CreateCommand())
            {
                command.CommandText = @"SELECT Id,EmployeeCode,FirstName,LastName,Mobile,Position,HireDate,
BaseSalaryExact,IsActive,Notes FROM Employees ORDER BY IsActive DESC,LastName,FirstName,EmployeeCode";
                using (var reader = command.ExecuteReader())
                {
                    while (reader.Read())
                    {
                        result.Add(new EmployeeRecord
                        {
                            Id = reader.GetInt32(0),
                            EmployeeCode = reader.GetString(1),
                            FirstName = reader.GetString(2),
                            LastName = reader.GetString(3),
                            Mobile = reader.GetString(4),
                            Position = reader.GetString(5),
                            HireDate = DateTime.ParseExact(reader.GetString(6), "yyyy-MM-dd", CultureInfo.InvariantCulture),
                            BaseSalary = decimal.Parse(reader.GetString(7), NumberStyles.Number, CultureInfo.InvariantCulture),
                            IsActive = reader.GetInt32(8) == 1,
                            Notes = reader.IsDBNull(9) ? "" : reader.GetString(9)
                        });
                    }
                }
            }
            return result;
        }

        internal static string Save(EmployeeRecord employee)
        {
            UserSecurityService.Demand(AppPermission.ManageEmployees);
            Validate(employee);
            string backup = RequireBackup("ذخیره مشخصات کارمند");
            string now = DateTime.UtcNow.ToString("o", CultureInfo.InvariantCulture);
            using (var connection = Database.Open())
            using (var transaction = connection.BeginTransaction(IsolationLevel.Serializable))
            {
                string code;
                if (employee.Id > 0)
                {
                    using (var lookup = connection.CreateCommand())
                    {
                        lookup.Transaction = transaction;
                        lookup.CommandText = "SELECT EmployeeCode FROM Employees WHERE Id=@id";
                        lookup.Parameters.AddWithValue("@id", employee.Id);
                        code = Convert.ToString(lookup.ExecuteScalar(), CultureInfo.InvariantCulture);
                    }
                    if (string.IsNullOrWhiteSpace(code))
                        throw new InvalidOperationException("کارمند انتخاب‌شده دیگر وجود ندارد؛ فهرست را تازه کنید.");
                    using (var update = connection.CreateCommand())
                    {
                        update.Transaction = transaction;
                        update.CommandText = @"UPDATE Employees SET FirstName=@first,LastName=@last,Mobile=@mobile,Position=@position,
HireDate=@hire,BaseSalaryExact=@salary,IsActive=@active,Notes=@notes,UpdatedAt=@updated WHERE Id=@id";
                        AddEmployeeParameters(update, employee, now);
                        update.Parameters.AddWithValue("@id", employee.Id);
                        if (update.ExecuteNonQuery() != 1)
                            throw new InvalidOperationException("ذخیره تغییرات کارمند انجام نشد.");
                    }
                    AddEvent(connection, transaction, employee.Id, code, "UPDATED", "ویرایش مشخصات کارمند؛ Backup=" + backup, now);
                }
                else
                {
                    code = NextCode(connection, transaction);
                    using (var updateSequence = connection.CreateCommand())
                    {
                        updateSequence.Transaction = transaction;
                        updateSequence.CommandText = "UPDATE EmployeeSequence SET NextValue=@next WHERE Id=1";
                        updateSequence.Parameters.AddWithValue("@next", NextSequenceValue(code));
                        if (updateSequence.ExecuteNonQuery() != 1)
                            throw new InvalidOperationException("شمارنده شناسه کارمند پیدا نشد.");
                    }
                    using (var insert = connection.CreateCommand())
                    {
                        insert.Transaction = transaction;
                        insert.CommandText = @"INSERT INTO Employees(EmployeeCode,FirstName,LastName,Mobile,Position,HireDate,
BaseSalaryExact,IsActive,Notes,CreatedAt,UpdatedAt)
VALUES(@code,@first,@last,@mobile,@position,@hire,@salary,@active,@notes,@created,@updated);
SELECT last_insert_rowid();";
                        AddEmployeeParameters(insert, employee, now);
                        insert.Parameters.AddWithValue("@code", code);
                        insert.Parameters.AddWithValue("@created", now);
                        employee.Id = Convert.ToInt32(insert.ExecuteScalar(), CultureInfo.InvariantCulture);
                    }
                    AddEvent(connection, transaction, employee.Id, code, "CREATED", "ثبت کارمند؛ Backup=" + backup, now);
                }
                string contactDetails = "سمت: " + employee.Position +
                    (string.IsNullOrWhiteSpace(employee.Notes) ? "" : "\n" + employee.Notes);
                ContactDirectoryService.Upsert(connection, transaction, "employee", code, employee.FullName,
                    employee.Mobile, null, null, contactDetails, null, "کارمند");
                transaction.Commit();
                employee.EmployeeCode = code;
                return code;
            }
        }

        internal static void SetActive(int employeeId, bool isActive)
        {
            UserSecurityService.Demand(AppPermission.ManageEmployees);
            if (employeeId <= 0) throw new ArgumentOutOfRangeException(nameof(employeeId));
            string backup = RequireBackup(isActive ? "فعال‌سازی کارمند" : "غیرفعال‌سازی کارمند");
            using (var connection = Database.Open())
            using (var transaction = connection.BeginTransaction(IsolationLevel.Serializable))
            {
                string code;
                int oldState;
                using (var lookup = connection.CreateCommand())
                {
                    lookup.Transaction = transaction;
                    lookup.CommandText = "SELECT EmployeeCode,IsActive FROM Employees WHERE Id=@id";
                    lookup.Parameters.AddWithValue("@id", employeeId);
                    using (var reader = lookup.ExecuteReader())
                    {
                        if (!reader.Read()) throw new InvalidOperationException("کارمند انتخاب‌شده پیدا نشد.");
                        code = reader.GetString(0);
                        oldState = reader.GetInt32(1);
                    }
                }
                if ((oldState == 1) == isActive)
                {
                    transaction.Commit();
                    return;
                }
                string now = DateTime.UtcNow.ToString("o", CultureInfo.InvariantCulture);
                using (var update = connection.CreateCommand())
                {
                    update.Transaction = transaction;
                    update.CommandText = "UPDATE Employees SET IsActive=@active,UpdatedAt=@updated WHERE Id=@id";
                    update.Parameters.AddWithValue("@active", isActive ? 1 : 0);
                    update.Parameters.AddWithValue("@updated", now);
                    update.Parameters.AddWithValue("@id", employeeId);
                    if (update.ExecuteNonQuery() != 1)
                        throw new InvalidOperationException("تغییر وضعیت کارمند انجام نشد.");
                }
                AddEvent(connection, transaction, employeeId, code, isActive ? "ACTIVATED" : "DEACTIVATED",
                    (isActive ? "فعال‌سازی" : "غیرفعال‌سازی") + "؛ Backup=" + backup, now);
                transaction.Commit();
            }
        }

        private static void Validate(EmployeeRecord employee)
        {
            if (employee == null) throw new ArgumentNullException(nameof(employee));
            employee.FirstName = CleanRequired(employee.FirstName, "نام", 80);
            employee.LastName = CleanRequired(employee.LastName, "نام خانوادگی", 100);
            employee.Mobile = AccountService.Mobile(employee.Mobile);
            employee.Position = CleanRequired(employee.Position, "نقش / سمت", 100);
            if (employee.HireDate == DateTime.MinValue)
                throw new ArgumentException("تاریخ استخدام معتبر نیست.");
            if (employee.BaseSalary < 0m)
                throw new ArgumentException("حقوق پایه نمی‌تواند منفی باشد.");
            employee.Notes = (employee.Notes ?? "").Trim();
            if (employee.Notes.Length > 2000 || employee.Notes.Any(char.IsControl) && employee.Notes.Any(ch => char.IsControl(ch) && ch != '\r' && ch != '\n' && ch != '\t'))
                throw new ArgumentException("یادداشت حداکثر ۲۰۰۰ نویسه و بدون نویسه کنترلی باشد.");
        }

        private static string CleanRequired(string value, string title, int maxLength)
        {
            value = (value ?? "").Trim();
            if (value.Length == 0 || value.Length > maxLength || value.Any(char.IsControl))
                throw new ArgumentException(title + " را به‌درستی وارد کنید.");
            return value;
        }

        private static void AddEmployeeParameters(SQLiteCommand command, EmployeeRecord employee, string now)
        {
            command.Parameters.AddWithValue("@first", employee.FirstName);
            command.Parameters.AddWithValue("@last", employee.LastName);
            command.Parameters.AddWithValue("@mobile", employee.Mobile);
            command.Parameters.AddWithValue("@position", employee.Position);
            command.Parameters.AddWithValue("@hire", employee.HireDate.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture));
            command.Parameters.AddWithValue("@salary", employee.BaseSalary.ToString("0.############################", CultureInfo.InvariantCulture));
            command.Parameters.AddWithValue("@active", employee.IsActive ? 1 : 0);
            command.Parameters.AddWithValue("@notes", employee.Notes ?? "");
            command.Parameters.AddWithValue("@updated", now);
        }

        private static string NextCode(SQLiteConnection connection, SQLiteTransaction transaction)
        {
            long next;
            using (var command = connection.CreateCommand())
            {
                command.Transaction = transaction;
                command.CommandText = "SELECT NextValue FROM EmployeeSequence WHERE Id=1";
                next = Convert.ToInt64(command.ExecuteScalar(), CultureInfo.InvariantCulture);
            }
            while (true)
            {
                string candidate = "EMP-" + next.ToString("D6", CultureInfo.InvariantCulture);
                using (var command = connection.CreateCommand())
                {
                    command.Transaction = transaction;
                    command.CommandText = "SELECT COUNT(*) FROM Employees WHERE EmployeeCode=@code";
                    command.Parameters.AddWithValue("@code", candidate);
                    if (Convert.ToInt32(command.ExecuteScalar(), CultureInfo.InvariantCulture) == 0)
                        return candidate;
                }
                next++;
                if (next == long.MaxValue) throw new InvalidOperationException("شمارنده شناسه کارکنان به انتها رسیده است.");
            }
        }

        private static long NextSequenceValue(string code)
        {
            long value;
            if (!long.TryParse(code.Substring("EMP-".Length), NumberStyles.None, CultureInfo.InvariantCulture, out value) || value == long.MaxValue)
                throw new InvalidOperationException("شناسه خودکار کارمند معتبر نیست.");
            return value + 1;
        }

        private static void AddEvent(SQLiteConnection connection, SQLiteTransaction transaction, int employeeId,
            string code, string type, string details, string now)
        {
            using (var command = connection.CreateCommand())
            {
                command.Transaction = transaction;
                command.CommandText = @"INSERT INTO EmployeeEvents(EmployeeId,EmployeeCode,EventType,ChangedBy,Details,CreatedAt)
VALUES(@id,@code,@event,@user,@details,@created)";
                command.Parameters.AddWithValue("@id", employeeId);
                command.Parameters.AddWithValue("@code", code);
                command.Parameters.AddWithValue("@event", type);
                command.Parameters.AddWithValue("@user", UserSecurityService.CurrentDisplayName ?? "");
                command.Parameters.AddWithValue("@details", details);
                command.Parameters.AddWithValue("@created", now);
                command.ExecuteNonQuery();
            }
        }

        private static string RequireBackup(string action)
        {
            try { return DatabaseBackupService.CreateBackup(); }
            catch (Exception ex) { throw new InvalidOperationException("برای " + action + " پشتیبان‌گیری الزامی است؛ تغییری ثبت نشد.", ex); }
        }
    }
}
