using System;
using System.Data.SQLite;
using System.Globalization;
using System.IO;
using System.Linq;
using MazandashtInvoiceStudio.Models;

namespace MazandashtInvoiceStudio.Services
{
    internal static class EmployeeDirectorySmoke
    {
        internal static void Run()
        {
            AuthenticatedUserSession originalSession = UserSecurityService.CurrentSession;
            var administrator = new AuthenticatedUserSession
            {
                UserId = "employee-smoke-admin", Username = "employee-smoke", DisplayName = "مدیر آزمون", Role = "administrator", IsTestSession = true
            };
            try
            {
                EmployeeDirectoryUpgrade.Migrate();
                EmployeeDirectoryUpgrade.Migrate();
                UserSecurityService.ActivateSession(administrator);
                Assert(UserSecurityService.HasPermission(AppPermission.ViewEmployees) && UserSecurityService.HasPermission(AppPermission.ManageEmployees),
                    "An administrator does not have employee-directory view and management permission.");

                var employee = new EmployeeRecord
                {
                    FirstName = "کارمند",
                    LastName = "آزمون دفتر",
                    Mobile = "۰۹۱۲۱۲۳۴۵۶۷",
                    Position = "مسئول انبار",
                    HireDate = new DateTime(2025, 4, 12),
                    BaseSalary = 12500000.75m,
                    IsActive = true,
                    Notes = "یادداشت آزمایشی"
                };
                string code = EmployeeService.Save(employee);
                Assert(code.StartsWith("EMP-", StringComparison.Ordinal) && employee.EmployeeCode == code && employee.Id > 0,
                    "The employee registry did not assign a stable automatic employee code.");
                EmployeeRecord loaded = EmployeeService.Load().Single(item => item.EmployeeCode == code);
                Assert(loaded.FirstName == "کارمند" && loaded.LastName == "آزمون دفتر" && loaded.Mobile == "09121234567" &&
                    loaded.Position == "مسئول انبار" && loaded.HireDate == new DateTime(2025, 4, 12) && loaded.BaseSalary == 12500000.75m && loaded.IsActive &&
                    loaded.Notes == "یادداشت آزمایشی",
                    "The employee profile did not round-trip all employment, salary, status and note fields.");

                loaded.Position = "سرپرست انبار";
                loaded.BaseSalary = 13000000m;
                string updatedCode = EmployeeService.Save(loaded);
                Assert(updatedCode == code && EmployeeService.Load().Single(item => item.EmployeeCode == code).Position == "سرپرست انبار",
                    "Editing an employee changed its automatic code or failed to persist updates.");
                using (var connection = Database.Open())
                using (var command = connection.CreateCommand())
                {
                    command.CommandText = "SELECT DisplayName,Phone,Details FROM ContactDirectory WHERE SourceType='employee' AND SourceKey=@code";
                    command.Parameters.AddWithValue("@code", code);
                    using (var reader = command.ExecuteReader())
                        Assert(reader.Read() && reader.GetString(0) == loaded.FullName && reader.GetString(1) == loaded.Mobile &&
                            reader.GetString(2).Contains("سرپرست انبار"),
                            "Saving an employee did not synchronize the current name, mobile and position with the contact book.");
                }

                UserSecurityService.ActivateSession(new AuthenticatedUserSession
                {
                    UserId = "employee-smoke-accountant", Username = "employee-accountant", DisplayName = "حسابدار", Role = "accountant", IsTestSession = true
                });
                Assert(UserSecurityService.HasPermission(AppPermission.ViewEmployees) && !UserSecurityService.HasPermission(AppPermission.ManageEmployees) &&
                    EmployeeService.Load().Any(item => item.EmployeeCode == code),
                    "An accountant could not read the employee register or received edit permission.");
                AssertDenied(() => EmployeeService.Save(loaded), "An accountant changed an employee record.");

                UserSecurityService.ActivateSession(new AuthenticatedUserSession
                {
                    UserId = "employee-smoke-operator", Username = "employee-operator", DisplayName = "اپراتور", Role = "operator", IsTestSession = true
                });
                Assert(UserSecurityService.HasPermission(AppPermission.ViewEmployees) && !UserSecurityService.HasPermission(AppPermission.ManageEmployees) &&
                    EmployeeService.Load().Any(item => item.EmployeeCode == code),
                    "An operator could not read the employee register or received edit permission.");
                AssertDenied(() => EmployeeService.SetActive(employee.Id, false), "An operator changed an employee status.");

                UserSecurityService.ActivateSession(new AuthenticatedUserSession
                {
                    UserId = "employee-smoke-viewer", Username = "employee-viewer", DisplayName = "مشاهده‌گر", Role = "viewer", IsTestSession = true
                });
                Assert(!UserSecurityService.HasPermission(AppPermission.ViewEmployees), "A viewer received access to the employee register.");
                AssertDenied(() => EmployeeService.Load(), "A viewer read employee records.");

                UserSecurityService.ActivateSession(administrator);
                EmployeeService.SetActive(employee.Id, false);
                Assert(!EmployeeService.Load().Single(item => item.EmployeeCode == code).IsActive,
                    "A manager could not deactivate an employee.");
                EmployeeService.SetActive(employee.Id, true);
                Assert(EmployeeService.Load().Single(item => item.EmployeeCode == code).IsActive,
                    "A manager could not reactivate an employee.");
                using (var connection = Database.Open())
                using (var command = connection.CreateCommand())
                {
                    command.CommandText = "SELECT COUNT(*) FROM EmployeeEvents WHERE EmployeeCode=@code AND EventType IN ('CREATED','UPDATED','DEACTIVATED','ACTIVATED')";
                    command.Parameters.AddWithValue("@code", code);
                    Assert(Convert.ToInt32(command.ExecuteScalar(), CultureInfo.InvariantCulture) >= 4,
                        "Employee create, update and status changes were not audited.");
                }
                AssertDenied(() => EmployeeService.Save(new EmployeeRecord
                {
                    FirstName = "نام", LastName = "نام‌خانوادگی", Mobile = "۱۲۳", Position = "سمت",
                    HireDate = DateTime.Today, BaseSalary = 0m
                }), "An invalid employee mobile number was accepted.");
                AssertDenied(() => EmployeeService.Save(new EmployeeRecord
                {
                    FirstName = "نام", LastName = "نام‌خانوادگی", Mobile = "09121234567", Position = "سمت",
                    HireDate = DateTime.MinValue, BaseSalary = 0m
                }), "An invalid employee hire date was accepted.");
                AssertDenied(() => EmployeeService.Save(new EmployeeRecord
                {
                    FirstName = "نام", LastName = "نام‌خانوادگی", Mobile = "09121234567", Position = "سمت",
                    HireDate = DateTime.Today, BaseSalary = -1m
                }), "A negative employee salary was accepted.");
                VerifyMigrationRollback();
                File.WriteAllText(Path.Combine(Database.DataDirectory, "employee-directory-test.log"),
                    "PASS automatic employee codes, form roundtrip, permissions, mobile/date/salary validation, status audit and v18 migration rollback/idempotence");
            }
            finally
            {
                UserSecurityService.ClearSession();
                try { Database.Initialize(); } catch { }
                if (originalSession != null) UserSecurityService.ActivateSession(originalSession);
                else UserSecurityService.ClearSession();
            }
        }

        private static void VerifyMigrationRollback()
        {
            string originalDirectory = Environment.GetEnvironmentVariable("MAZAN_INVOICE_DATA_DIR");
            string parent = Database.DataDirectory;
            string fixture = Path.Combine(parent, "employee-directory-migration-smoke");
            string source = Directory.GetFiles(DatabaseBackupService.BackupDirectory, "BeforeEmployeeDirectory-v18-*.db").FirstOrDefault();
            if (source == null) throw new InvalidOperationException("The v18 pre-migration backup is missing.");
            if (Directory.Exists(fixture)) Directory.Delete(fixture, true);
            Directory.CreateDirectory(fixture);
            File.Copy(source, Path.Combine(fixture, "invoices.db"));
            try
            {
                Environment.SetEnvironmentVariable("MAZAN_INVOICE_DATA_DIR", fixture);
                using (var connection = Database.Open())
                using (var command = connection.CreateCommand())
                {
                    command.CommandText = @"CREATE TRIGGER FailEmployeeDirectoryV18
BEFORE INSERT ON SchemaMigrations WHEN NEW.Version=18
BEGIN SELECT RAISE(ABORT,'synthetic employee directory migration rollback'); END";
                    command.ExecuteNonQuery();
                }
                bool failed = false;
                try { EmployeeDirectoryUpgrade.Migrate(); }
                catch (Exception) { failed = true; }
                Assert(failed, "The injected v18 employee-directory migration failure unexpectedly succeeded.");
                using (var connection = Database.Open())
                using (var command = connection.CreateCommand())
                {
                    command.CommandText = "SELECT COALESCE(MAX(Version),0) FROM SchemaMigrations";
                    Assert(Convert.ToInt32(command.ExecuteScalar(), CultureInfo.InvariantCulture) == 17,
                        "A failed v18 migration advanced the schema marker.");
                    command.CommandText = "PRAGMA table_info(Customers)";
                    bool hasEmail = false;
                    using (var reader = command.ExecuteReader())
                        while (reader.Read()) if (Convert.ToString(reader["name"]) == "Email") hasEmail = true;
                    Assert(!hasEmail, "A failed v18 migration left the Customers.Email column behind.");
                    command.CommandText = "SELECT COUNT(*) FROM sqlite_master WHERE type='table' AND name IN ('Employees','EmployeeSequence','EmployeeEvents')";
                    Assert(Convert.ToInt32(command.ExecuteScalar(), CultureInfo.InvariantCulture) == 0,
                        "A failed v18 migration left partial employee tables.");
                    command.CommandText = "DROP TRIGGER FailEmployeeDirectoryV18";
                    command.ExecuteNonQuery();
                }
                EmployeeDirectoryUpgrade.Migrate();
                int backupCount = Directory.GetFiles(DatabaseBackupService.BackupDirectory, "BeforeEmployeeDirectory-v18-*.db").Length;
                EmployeeDirectoryUpgrade.Migrate();
                Assert(backupCount == Directory.GetFiles(DatabaseBackupService.BackupDirectory, "BeforeEmployeeDirectory-v18-*.db").Length,
                    "An idempotent v18 migration created another backup.");
                using (var connection = Database.Open())
                using (var command = connection.CreateCommand())
                {
                    command.CommandText = "SELECT COALESCE(MAX(Version),0) FROM SchemaMigrations";
                    Assert(Convert.ToInt32(command.ExecuteScalar(), CultureInfo.InvariantCulture) == 18,
                        "The employee-directory migration did not recover after rollback.");
                    command.CommandText = "SELECT COUNT(*) FROM sqlite_master WHERE type='table' AND name IN ('Employees','EmployeeSequence','EmployeeEvents')";
                    Assert(Convert.ToInt32(command.ExecuteScalar(), CultureInfo.InvariantCulture) == 3,
                        "The recovered v18 migration did not create all employee tables.");
                }
            }
            finally
            {
                Environment.SetEnvironmentVariable("MAZAN_INVOICE_DATA_DIR", originalDirectory);
                try { if (Directory.Exists(fixture)) Directory.Delete(fixture, true); } catch { }
            }
        }

        private static void AssertDenied(Action action, string message)
        {
            bool denied = false;
            try { action(); }
            catch (UnauthorizedAccessException) { denied = true; }
            catch (ArgumentException) { denied = true; }
            Assert(denied, message);
        }

        private static void Assert(bool condition, string message)
        {
            if (!condition) throw new InvalidOperationException(message);
        }
    }
}
