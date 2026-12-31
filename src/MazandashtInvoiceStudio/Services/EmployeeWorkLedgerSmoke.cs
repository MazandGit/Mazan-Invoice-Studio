using System;
using System.Data.SQLite;
using System.Globalization;
using System.IO;
using System.Linq;
using MazandashtInvoiceStudio.Models;

namespace MazandashtInvoiceStudio.Services
{
    internal static class EmployeeWorkLedgerSmoke
    {
        internal static void Run()
        {
            string originalDirectory = Environment.GetEnvironmentVariable("MAZAN_INVOICE_DATA_DIR");
            string originalSkipCatalog = Environment.GetEnvironmentVariable("MAZAN_INVOICE_SKIP_DEFAULT_CATALOG");
            AuthenticatedUserSession originalSession = UserSecurityService.CurrentSession;
            string fixture = Path.Combine(Path.GetTempPath(), "Mazan-Employee-Work-Ledger-Smoke-" + Guid.NewGuid().ToString("N"));
            Directory.CreateDirectory(fixture);
            try
            {
                Environment.SetEnvironmentVariable("MAZAN_INVOICE_DATA_DIR", fixture);
                Environment.SetEnvironmentVariable("MAZAN_INVOICE_SKIP_DEFAULT_CATALOG", "1");
                Database.Initialize();
                Assert(Database.CurrentSchemaVersion == InvoiceLineEventDateUpgrade.Version,
                    "The isolated employee work-ledger database did not migrate through v25 contact, v26 driver-history and v27 event-date snapshots.");
                var identityInvoice = new Invoice
                {
                    InvoiceNumber = Database.ReserveNextInvoiceNumber(DateTime.Today),
                    CustomerName = "آزمون شناسهٔ خطوط نسخهٔ ۲۰", Status = "پیش‌نویس"
                };
                identityInvoice.Lines.Add(new InvoiceLine { ProductName = "قلم یک", GrossWeight = 1m, Price = 10m });
                identityInvoice.Lines.Add(new InvoiceLine { ProductName = "قلم دو", GrossWeight = 2m, Price = 20m });
                Database.SaveInvoice(identityInvoice);
                string[] stableLineIds = identityInvoice.Lines.Select(item => item.LineUid).ToArray();
                var loadedIdentityInvoice = Database.LoadInvoiceByUid(identityInvoice.Uid);
                Assert(stableLineIds.Length == 2 && stableLineIds.All(item => !string.IsNullOrWhiteSpace(item)) &&
                    stableLineIds.Distinct(StringComparer.OrdinalIgnoreCase).Count() == 2 && loadedIdentityInvoice.Lines.Count == 2 &&
                    stableLineIds.SequenceEqual(loadedIdentityInvoice.Lines.Select(item => item.LineUid)),
                    "New invoice lines did not persist distinct stable v20 identities.");
                Database.SaveInvoice(loadedIdentityInvoice);
                Assert(stableLineIds.SequenceEqual(Database.LoadInvoiceByUid(identityInvoice.Uid).Lines.Select(item => item.LineUid)),
                    "Saving a loaded invoice changed its stable line identities.");

                var administrator = new AuthenticatedUserSession
                {
                    UserId = "employee-work-smoke-admin", Username = "employee-work-smoke-admin",
                    DisplayName = "مدیر آزمون دفتر کارکرد", Role = "administrator", IsTestSession = true
                };
                UserSecurityService.ActivateSession(administrator);
                Assert(UserSecurityService.HasPermission(AppPermission.ViewEmployeeLedger) &&
                    UserSecurityService.HasPermission(AppPermission.EditEmployeeLedger),
                    "An administrator does not have employee work-ledger permissions.");

                var employee = new EmployeeRecord
                {
                    FirstName = "سرپرست", LastName = "دفتر کارکرد", Mobile = "09121234567",
                    Position = "سرپرست گروه", HireDate = new DateTime(2024, 1, 1), BaseSalary = 0m, IsActive = true
                };
                EmployeeService.Save(employee);
                var group = new EmployeeWorkGroup
                {
                    Name = "گروه کارکرد آزمون", ForemanEmployeeId = employee.Id,
                    MaleDayRate = 1000m, FemaleDayRate = 800m, OvertimeHourlyRate = 200m,
                    Currency = "تومان", IsActive = true
                };
                string groupBackup = EmployeeWorkLedgerService.SaveGroup(group);
                Assert(group.Id > 0 && File.Exists(groupBackup) &&
                    EmployeeWorkLedgerService.LoadGroups().Any(item => item.Id == group.Id),
                    "A work group was not saved, backed up, or returned by the service.");

                DateTime workDate = new DateTime(2025, 4, 12);
                string period = EmployeeWorkLedgerService.PeriodKey(workDate);
                var entry = new EmployeeWorkEntry
                {
                    GroupId = group.Id, WorkDate = workDate, PeriodKey = period,
                    MalePersonDays = 2m, FemalePersonDays = 1m, OvertimeHours = 3m,
                    Notes = "ثبت کارکرد آزمون"
                };
                EmployeeWorkLedgerService.SaveEntry(entry);
                Assert(entry.GrossAmount == 3400m && entry.GuaranteeAmount == 680m && entry.PayCapAmount == 2720m,
                    "Work-entry wage, 20-percent guarantee or 80-percent payment cap calculation is incorrect.");
                EmployeeWorkEntry loadedEntry = EmployeeWorkLedgerService.LoadEntries(period).Single(item => item.EntryId == entry.EntryId);
                Assert(loadedEntry.GroupNameSnapshot == group.Name && loadedEntry.ForemanCodeSnapshot == employee.EmployeeCode &&
                    loadedEntry.ForemanNameSnapshot == employee.FullName && loadedEntry.MaleDayRate == 1000m && loadedEntry.Notes == entry.Notes,
                    "The work entry did not preserve its group, foreman, rate and note snapshots.");

                loadedEntry.MalePersonDays = 3m;
                EmployeeWorkLedgerService.SaveEntry(loadedEntry);
                loadedEntry = EmployeeWorkLedgerService.LoadEntries(period).Single(item => item.EntryId == entry.EntryId);
                Assert(loadedEntry.GrossAmount == 4400m && loadedEntry.GuaranteeAmount == 880m && loadedEntry.PayCapAmount == 3520m,
                    "Optimistic-concurrency editing did not recalculate the stored work entry.");

                var confirmed = new EmployeeLedgerPayment
                {
                    ForemanEmployeeId = employee.Id, PeriodKey = period, PaymentDate = workDate,
                    Amount = 3600m, Currency = "تومان", Method = "نقدی", ConfirmationState = "confirmed",
                    Notes = "پرداخت قطعی آزمون"
                };
                EmployeeWorkLedgerService.SavePayment(confirmed);
                var pending = new EmployeeLedgerPayment
                {
                    ForemanEmployeeId = employee.Id, PeriodKey = period, PaymentDate = workDate,
                    Amount = 125m, Currency = "تومان", Method = "انتقال بانکی", ConfirmationState = "pending",
                    Notes = "در انتظار تأیید آزمون"
                };
                EmployeeWorkLedgerService.SavePayment(pending);
                var savedPayments = EmployeeWorkLedgerService.LoadPayments(period, employee.Id);
                Assert(savedPayments.Count == 2 && savedPayments.Count(item => item.IsConfirmed) == 1 &&
                    savedPayments.Count(item => !item.IsConfirmed) == 1 && savedPayments.All(item => item.ForemanEmployeeId == employee.Id),
                    "Confirmed and pending foreman payments did not round-trip separately.");

                EmployeeWorkPeriodSummary summary = EmployeeWorkLedgerService.Summarize(period).Single();
                Assert(summary.GrossAccrued == 4400m && summary.GuaranteeHeld == 880m && summary.PaymentCap == 3520m &&
                    summary.ConfirmedPayments == 3600m && summary.PendingPayments == 125m && summary.Balance == 800m &&
                    summary.OverLimit && summary.OverLimitAmount == 80m,
                    "The monthly summary mixed currencies/states or failed to flag confirmed payment above the 80-percent cap.");
                Assert(EmployeeWorkLedgerService.SummarizeAllPeriods().Any(item => item.PeriodKey == period && item.EmployeeId == employee.Id),
                    "The all-period employee work summary omitted the saved period.");

                UserSecurityService.ActivateSession(new AuthenticatedUserSession
                {
                    UserId = "employee-work-smoke-accountant", Username = "employee-work-smoke-accountant",
                    DisplayName = "حسابدار آزمون کارکرد", Role = "accountant", IsTestSession = true
                });
                Assert(UserSecurityService.HasPermission(AppPermission.ViewEmployeeLedger) &&
                    UserSecurityService.HasPermission(AppPermission.EditEmployeeLedger) &&
                    !UserSecurityService.HasPermission(AppPermission.ManageEmployees) &&
                    EmployeeWorkLedgerService.LoadGroups().Any(item => item.Id == group.Id),
                    "An accountant does not have the intended work-ledger access or was granted employee-profile management.");
                var accountantGroup = new EmployeeWorkGroup
                {
                    Name = "گروه حسابداری آزمون", ForemanEmployeeId = employee.Id,
                    MaleDayRate = 1050m, FemaleDayRate = 850m, OvertimeHourlyRate = 210m,
                    Currency = "تومان", IsActive = true
                };
                AssertDenied(() => EmployeeWorkLedgerService.SaveGroup(accountantGroup),
                    "An accountant changed work-group rates without ManageEmployees permission.");
                loadedEntry.MalePersonDays = 4m;
                EmployeeWorkLedgerService.SaveEntry(loadedEntry);
                EmployeeWorkEntry accountantSavedEntry = EmployeeWorkLedgerService.LoadEntries(period).Single(item => item.EntryId == entry.EntryId);
                Assert(accountantSavedEntry.GrossAmount == 5400m && accountantSavedEntry.GuaranteeAmount == 1080m &&
                    accountantSavedEntry.PayCapAmount == 4320m,
                    "An authorized accountant could not record employee work under EditEmployeeLedger permission.");
                var accountantPayment = new EmployeeLedgerPayment
                {
                    ForemanEmployeeId = employee.Id, PeriodKey = period, PaymentDate = workDate,
                    Amount = 250m, Currency = "تومان", Method = "انتقال بانکی", ConfirmationState = "pending",
                    Notes = "پرداخت حسابدار آزمون"
                };
                EmployeeWorkLedgerService.SavePayment(accountantPayment);
                Assert(EmployeeWorkLedgerService.LoadPayments(period, employee.Id).Any(item =>
                    item.PaymentKey == accountantPayment.PaymentKey && item.Amount == 250m && !item.IsConfirmed),
                    "An authorized accountant could not record an employee payment under EditEmployeeLedger permission.");
                AssertDenied(() => EmployeeService.Save(new EmployeeRecord
                {
                    FirstName = "نباید", LastName = "ویرایش شود", Mobile = "09121234567", Position = "سمت",
                    HireDate = workDate, BaseSalary = 1m
                }), "An accountant edited the protected employee directory through the ledger route.");

                UserSecurityService.ActivateSession(new AuthenticatedUserSession
                {
                    UserId = "employee-work-smoke-operator", Username = "employee-work-smoke-operator",
                    DisplayName = "اپراتور آزمون کارکرد", Role = "operator", IsTestSession = true
                });
                Assert(!UserSecurityService.HasPermission(AppPermission.ViewEmployeeLedger) &&
                    !UserSecurityService.HasPermission(AppPermission.EditEmployeeLedger),
                    "An operator was granted access to sensitive employee work and payout records.");
                AssertDenied(() => EmployeeWorkLedgerService.LoadGroups(), "An operator read employee work-group rates.");
                AssertDenied(() => EmployeeWorkLedgerService.LoadEntries(period), "An operator read employee work entries.");
                AssertDenied(() => EmployeeWorkLedgerService.SaveGroup(new EmployeeWorkGroup()), "An operator changed employee work-group rates.");
                AssertDenied(() => EmployeeWorkLedgerService.SaveEntry(new EmployeeWorkEntry()), "An operator created a work entry.");
                AssertDenied(() => EmployeeWorkLedgerService.SavePayment(new EmployeeLedgerPayment()), "An operator created a foreman payment.");

                UserSecurityService.ActivateSession(new AuthenticatedUserSession
                {
                    UserId = "employee-work-smoke-viewer", Username = "employee-work-smoke-viewer",
                    DisplayName = "مشاهده‌گر آزمون کارکرد", Role = "viewer", IsTestSession = true
                });
                Assert(!UserSecurityService.HasPermission(AppPermission.ViewEmployeeLedger),
                    "A view-only account was granted sensitive employee work-ledger access.");
                AssertDenied(() => EmployeeWorkLedgerService.Summarize(period), "A view-only account read employee payout summaries.");

                UserSecurityService.ActivateSession(administrator);
                using (var connection = Database.Open())
                using (var command = connection.CreateCommand())
                {
                    command.CommandText = "SELECT COUNT(*) FROM EmployeeWorkEvents WHERE EntityType IN ('GROUP','WORK_ENTRY','PAYMENT') AND length(trim(Actor))>0";
                    Assert(Convert.ToInt32(command.ExecuteScalar(), CultureInfo.InvariantCulture) >= 7,
                        "Employee group, administrator/accountant work-entry and payment saves were not recorded in the work-ledger event log.");
                    command.CommandText = "SELECT COUNT(*) FROM EmployeeWorkEvents WHERE EntityType='WORK_ENTRY' AND EventType='UPDATE' AND length(BeforeSnapshot)>0 AND length(AfterSnapshot)>0";
                    Assert(Convert.ToInt32(command.ExecuteScalar(), CultureInfo.InvariantCulture) == 2,
                        "Administrator/accountant work-entry edits did not retain before/after audit snapshots.");
                }
                Assert(Directory.GetFiles(DatabaseBackupService.BackupDirectory, "*.db").Length >= 5,
                    "Employee-directory and work-ledger mutations did not retain their backup copies.");
            }
            finally
            {
                Environment.SetEnvironmentVariable("MAZAN_INVOICE_DATA_DIR", originalDirectory);
                Environment.SetEnvironmentVariable("MAZAN_INVOICE_SKIP_DEFAULT_CATALOG", originalSkipCatalog);
                UserSecurityService.ClearSession();
                try { Database.Initialize(); }
                catch { }
                if (originalSession != null) UserSecurityService.ActivateSession(originalSession);
                else UserSecurityService.ClearSession();
                try { if (Directory.Exists(fixture)) Directory.Delete(fixture, true); }
                catch { }
            }
        }

        private static void AssertDenied(Action action, string message)
        {
            bool denied = false;
            try { action(); }
            catch (UnauthorizedAccessException) { denied = true; }
            Assert(denied, message);
        }

        private static void Assert(bool condition, string message)
        {
            if (!condition) throw new InvalidOperationException(message);
        }
    }
}
