using System;
using System.Data;
using System.Data.SQLite;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Windows.Documents;
using MazandashtInvoiceStudio.Core;
using MazandashtInvoiceStudio.Models;
using MazandashtInvoiceStudio.Views;

namespace MazandashtInvoiceStudio.Services
{
    internal static class MiscellaneousPurchaseSmoke
    {
        private static void Assert(bool value, string message)
        {
            if (!value) throw new InvalidOperationException(message);
        }

        internal static void Run()
        {
            string originalDirectory = Environment.GetEnvironmentVariable("MAZAN_INVOICE_DATA_DIR");
            string originalSkipCatalog = Environment.GetEnvironmentVariable("MAZAN_INVOICE_SKIP_DEFAULT_CATALOG");
            AuthenticatedUserSession originalSession = UserSecurityService.CurrentSession;
            string fixture = Path.Combine(Path.GetTempPath(), "Mazan-Misc-Purchase-Smoke-" + Guid.NewGuid().ToString("N"));
            Directory.CreateDirectory(fixture);
            try
            {
                Environment.SetEnvironmentVariable("MAZAN_INVOICE_DATA_DIR", fixture);
                Environment.SetEnvironmentVariable("MAZAN_INVOICE_SKIP_DEFAULT_CATALOG", "1");
                Database.Initialize();
                UserSecurityService.ActivateSession(new AuthenticatedUserSession
                {
                    UserId = "misc-purchase-smoke-admin", Username = "misc-smoke", DisplayName = "آزمون خرید متفرقه",
                    Role = "administrator", IsTestSession = true
                });
                Assert(SchemaVersion() == Database.CurrentSchemaVersion, "The isolated miscellaneous-purchase database did not reach the current schema.");
                AddSupplier("MISC-SMOKE-SUP", "فروشندهٔ هزینه‌های متفرقه");

                var invoice = new Invoice
                {
                    InvoiceNumber = "MISC-PRESERVED-INVOICE", CustomerCode = "MISC-SMOKE-SUP",
                    CustomerName = "فروشندهٔ هزینه‌های متفرقه", Status = "پیش‌نویس",
                    Options = new InvoiceOptions { Kind = "purchase", Currency = "تومان" }
                };
                invoice.Lines.Add(new InvoiceLine { ProductName = "قلم آزمون تفکیک", GrossWeight = 1m, Price = 100m });
                Database.SaveInvoice(invoice);
                var bank = new BankTransaction
                {
                    CustomerCode = "MISC-SMOKE-SUP", TransactionDate = DateTime.Today,
                    Direction = "debit", Amount = 900m, Currency = "تومان", Bank = "بانک آزمون",
                    Reference = "MISC-EXT-001", Description = "برداشت آزمایشی", ConfirmationState = "pending"
                };
                BankTransactionLedgerService.Save(bank);

                VerifyV17MigrationRollbackAndPreservation(invoice.Uid, bank.TransactionId);
                var migratedInvoice = Database.LoadInvoiceByUid(invoice.Uid);
                Assert(migratedInvoice != null && migratedInvoice.Lines.Single().Amount == 100m,
                    "The v17 migration changed a pre-existing invoice.");
                Assert(BankTransactionLedgerService.LoadAll().Single(row => row.TransactionId == bank.TransactionId).Amount == 900m,
                    "The v17 migration changed a pre-existing bank transaction.");

                var draft = new MiscellaneousPurchaseDocument
                {
                    IssueDate = DateTime.Today, Description = "هزینهٔ حمل بار", Total = 1000m, Currency = "تومان",
                    CustomerCode = "MISC-SMOKE-SUP", Notes = "سند تک‌شرح آزمون"
                };
                draft = MiscellaneousPurchaseService.SaveDocument(draft, false);
                Assert(!draft.IsIssued && draft.DocumentNumber.StartsWith("MP-", StringComparison.Ordinal),
                    "A new miscellaneous purchase was not saved as a separately numbered draft.");
                Assert(MiscellaneousPurchaseService.LoadEligibleBankTransactions(draft.Uid).Count == 0,
                    "A draft miscellaneous purchase offered a bank transaction before explicit issue.");
                Assert(!PaymentJournal.Load().Rows.Cast<DataRow>().Any(row => Convert.ToString(row["شناسه سند"]) == MiscellaneousPurchaseService.BankDocumentPrefix + draft.Uid),
                    "An unissued miscellaneous-purchase draft entered the financial journal.");
                Assert(PaymentJournal.Load(true).Rows.Cast<DataRow>().Any(row => Convert.ToString(row["شناسه سند"]) == MiscellaneousPurchaseService.BankDocumentPrefix + draft.Uid),
                    "The journal's explicit draft view omitted the miscellaneous purchase.");

                MiscellaneousPurchaseDocument issued = MiscellaneousPurchaseService.SaveDocument(draft, true);
                Assert(issued.IsIssued, "The miscellaneous purchase did not transition from draft to issued.");
                issued = MiscellaneousPurchaseService.LoadByUid(issued.Uid);
                Assert(issued.BankAllocations.Count == 0, "Issuing a miscellaneous purchase automatically linked a bank transaction.");

                bool pendingChequeWithoutNumberRejected = false;
                try
                {
                    MiscellaneousPurchaseService.SavePayments(issued.Uid, new[]
                    {
                        new MiscellaneousPurchasePayment
                        {
                            Method = "چک", Amount = 200m, DueDate = DateTime.Today.AddDays(10),
                            ConfirmationState = "pending"
                        }
                    }, issued.UpdatedAt);
                }
                catch (ArgumentException) { pendingChequeWithoutNumberRejected = true; }
                Assert(pendingChequeWithoutNumberRejected,
                    "A pending miscellaneous-purchase cheque without a cheque number was accepted.");

                var payments = new[]
                {
                    new MiscellaneousPurchasePayment { Method = "نقدی", Amount = 100m, PaymentDate = DateTime.Today, ConfirmationState = "confirmed", Notes = "پرداخت قطعی" },
                    new MiscellaneousPurchasePayment { Method = "چک", Amount = 200m, DueDate = DateTime.Today.AddDays(10), ConfirmationState = "pending", ChequeNumber = "PENDING-001" }
                };
                MiscellaneousPurchaseService.SavePayments(issued.Uid, payments, issued.UpdatedAt);
                issued = MiscellaneousPurchaseService.LoadByUid(issued.Uid);
                Assert(issued.Paid == 100m && issued.Balance == 900m && issued.PendingAmount == 200m &&
                    !issued.Payments.Single(payment => !payment.IsConfirmed).PaymentDate.HasValue,
                    "Confirmed and pending miscellaneous-purchase settlements were mixed or a pending payment was given a false paid date.");

                byte[] receiptPng = Convert.FromBase64String("iVBORw0KGgoAAAANSUhEUgAAAAEAAAABCAYAAAAfFcSJAAAAC0lEQVR4nGP4DwQACfsD/fteaysAAAAASUVORK5CYII=");
                foreach (MiscellaneousPurchasePayment payment in issued.Payments)
                    EvidenceAttachmentService.SaveReceiptImage(EvidenceOwnerType.MiscPurchasePayment, payment.EvidenceKey,
                        "receipt-row-" + payment.Id.ToString(CultureInfo.InvariantCulture) + ".png", receiptPng);
                issued = MiscellaneousPurchaseService.LoadByUid(issued.Uid);
                Assert(issued.Payments.Count == 2 && issued.Payments.All(payment => payment.HasReceiptEvidence && !string.IsNullOrWhiteSpace(payment.EvidenceKey)) &&
                    issued.Payments.Select(payment => payment.EvidenceKey).Distinct(StringComparer.Ordinal).Count() == 2,
                    "Local receipt images were not uniquely attached and displayed per miscellaneous-purchase payment row.");
                foreach (MiscellaneousPurchasePayment payment in issued.Payments)
                {
                    EvidenceAttachment receipt = EvidenceAttachmentService.GetAttachment(
                        EvidenceOwnerType.MiscPurchasePayment, payment.EvidenceKey, EvidenceAttachmentKind.Receipt);
                    Assert(receipt != null && receipt.OwnerType == EvidenceOwnerType.MiscPurchasePayment &&
                        receipt.OwnerId == payment.EvidenceKey && receipt.Kind == EvidenceAttachmentKind.Receipt &&
                        receipt.ImageData.SequenceEqual(receiptPng),
                        "A miscellaneous-purchase payment receipt lost its explicit local owner/category or image bytes.");
                }
                string[] receiptKeys = issued.Payments.Select(payment => payment.EvidenceKey).ToArray();
                issued.Payments[0].Notes += " · بازثبت با پیوست";
                MiscellaneousPurchaseService.SavePayments(issued.Uid, issued.Payments, issued.UpdatedAt);
                issued = MiscellaneousPurchaseService.LoadByUid(issued.Uid);
                Assert(issued.Payments.Select(payment => payment.EvidenceKey).SequenceEqual(receiptKeys) && issued.Payments.All(payment => payment.HasReceiptEvidence),
                    "Saving payment rows again orphaned or replaced an attached local receipt.");

                var eligible = MiscellaneousPurchaseService.LoadEligibleBankTransactions(issued.Uid);
                Assert(eligible.Count == 1 && eligible[0].AvailableAmount == 900m && eligible[0].AllocatedAmount == 0m,
                    "A matching bank debit was not offered with its full free amount before explicit allocation.");
                MiscellaneousPurchaseService.AllocateBankTransaction(issued.Uid, bank.TransactionId, 400m, issued.UpdatedAt);
                issued = MiscellaneousPurchaseService.LoadByUid(issued.Uid);
                Assert(issued.BankAllocations.Count == 1 && issued.BankAllocations[0].Amount == 400m && issued.Paid == 100m,
                    "The explicit pending bank allocation was not stored separately from Payments or counted as paid prematurely.");
                var afterMiscAllocation = MiscellaneousPurchaseService.LoadEligibleBankTransactions(issued.Uid).Single();
                Assert(afterMiscAllocation.AvailableAmount == 500m && afterMiscAllocation.AllocatedToCurrentMiscPurchaseAmount == 400m,
                    "A miscellaneous allocation did not reserve capacity in the independent bank ledger.");

                BankTransactionLedgerService.Allocate(bank.TransactionId, invoice.Uid, 300m);
                var afterSharedAllocation = MiscellaneousPurchaseService.LoadEligibleBankTransactions(issued.Uid).Single();
                Assert(afterSharedAllocation.AvailableAmount == 200m && afterSharedAllocation.AllocatedAmount == 700m,
                    "Invoice and miscellaneous-purchase bank allocations did not share the same finite transaction amount.");
                bool overspendRejected = false;
                try { MiscellaneousPurchaseService.AllocateBankTransaction(issued.Uid, bank.TransactionId, 200.01m, issued.UpdatedAt); }
                catch (InvalidOperationException) { overspendRejected = true; }
                Assert(overspendRejected, "A bank transaction was over-allocated across invoice and miscellaneous ledgers.");

                bool invoiceDatabaseGuardRejected = false;
                using (var connection = Database.Open())
                using (var command = connection.CreateCommand())
                {
                    command.CommandText = @"INSERT INTO BankTransactionAllocations
(TransactionId,InvoiceUid,Amount,AmountExact,IsLinked,CreatedAt,UpdatedAt)
VALUES(@transaction,@invoice,200.01,'200.01',1,@now,@now)";
                    command.Parameters.AddWithValue("@transaction", bank.TransactionId);
                    command.Parameters.AddWithValue("@invoice", invoice.Uid);
                    command.Parameters.AddWithValue("@now", DateTime.UtcNow.ToString("o", CultureInfo.InvariantCulture));
                    try { command.ExecuteNonQuery(); }
                    catch (SQLiteException) { invoiceDatabaseGuardRejected = true; }
                }
                bool miscDatabaseGuardRejected = false;
                using (var connection = Database.Open())
                using (var command = connection.CreateCommand())
                {
                    command.CommandText = @"INSERT INTO MiscPurchaseBankAllocations
(TransactionId,DocumentUid,Amount,AmountExact,IsLinked,CreatedAt,UpdatedAt)
VALUES(@transaction,@document,200.01,'200.01',1,@now,@now)";
                    command.Parameters.AddWithValue("@transaction", bank.TransactionId);
                    command.Parameters.AddWithValue("@document", issued.Uid);
                    command.Parameters.AddWithValue("@now", DateTime.UtcNow.ToString("o", CultureInfo.InvariantCulture));
                    try { command.ExecuteNonQuery(); }
                    catch (SQLiteException) { miscDatabaseGuardRejected = true; }
                }
                Assert(invoiceDatabaseGuardRejected && miscDatabaseGuardRejected,
                    "A direct database write bypassed shared bank-allocation capacity in one ledger.");

                BankTransaction pendingBank = BankTransactionLedgerService.LoadAll().Single(row => row.TransactionId == bank.TransactionId);
                BankTransactionLedgerService.SetConfirmationState(bank.TransactionId, "confirmed", pendingBank.UpdatedAt);
                issued = MiscellaneousPurchaseService.LoadByUid(issued.Uid);
                Assert(issued.Paid == 500m && issued.Balance == 500m && issued.PendingAmount == 200m,
                    "Confirmation of an explicitly allocated bank row did not update the miscellaneous document balance.");
                string previousPaper = Database.GetSetting("PrintPaper", "A4");
                string previousOrientation = Database.GetSetting("PrintOrientation", "Portrait");
                string previousWidth = Database.GetSetting("PrintWidthMm", "210");
                string previousHeight = Database.GetSetting("PrintHeightMm", "297");
                var previousProfileOrientations = new[] { "A4", "A5", "A3", "Letter", "Custom" }
                    .ToDictionary(paper => PrintColumnLayout.PaperProfileSettingKey("PrintOrientation", paper),
                        key => Database.GetSetting(key, ""), StringComparer.OrdinalIgnoreCase);
                FlowDocument purchasePrint;
                try
                {
                    var papers = new[]
                    {
                        Tuple.Create("A4", 210d, 297d), Tuple.Create("A5", 148d, 210d),
                        Tuple.Create("A3", 297d, 420d), Tuple.Create("Letter", 215.9d, 279.4d),
                        Tuple.Create("Custom", 250d, 350d)
                    };
                    foreach (var paper in papers)
                    {
                        Database.SetSetting("PrintPaper", paper.Item1);
                        if (paper.Item1 == "Custom")
                        {
                            Database.SetSetting("PrintWidthMm", paper.Item2.ToString(CultureInfo.InvariantCulture));
                            Database.SetSetting("PrintHeightMm", paper.Item3.ToString(CultureInfo.InvariantCulture));
                        }
                        foreach (string orientation in new[] { "Portrait", "Landscape" })
                        {
                            Database.SetSetting(PrintColumnLayout.PaperProfileSettingKey("PrintOrientation", paper.Item1), orientation);
                            Database.SetSetting("PrintOrientation", orientation == "Landscape" ? "Portrait" : "Landscape");
                            FlowDocument configuredPreview = MiscellaneousPurchasePrintDocument.Printable(issued);
                            var configuredPaper = PrintLayout.Paper();
                            Assert(Math.Abs(configuredPreview.PageWidth - configuredPaper.Width) < .1 &&
                                Math.Abs(configuredPreview.PageHeight - configuredPaper.Height) < .1,
                                "The miscellaneous-purchase preview does not follow " + paper.Item1 + " / " + orientation + " paper settings.");
                        }
                    }
                }
                finally
                {
                    Database.SetSetting("PrintPaper", previousPaper);
                    Database.SetSetting("PrintOrientation", previousOrientation);
                    Database.SetSetting("PrintWidthMm", previousWidth);
                    Database.SetSetting("PrintHeightMm", previousHeight);
                    foreach (var profile in previousProfileOrientations) Database.SetSetting(profile.Key, profile.Value);
                }
                purchasePrint = MiscellaneousPurchasePrintDocument.Printable(issued);
                string purchasePrintText = new TextRange(purchasePrint.ContentStart, purchasePrint.ContentEnd).Text;
                Assert(purchasePrintText.Contains(issued.Description) && purchasePrintText.Contains("پرداخت تأییدشده") &&
                    purchasePrintText.Contains("مانده") && purchasePrintText.Contains("مبلغ در انتظار تأیید"),
                    "The miscellaneous-purchase printout omitted the document description, confirmed settlement, balance or pending amount.");

                DataTable journal = PaymentJournal.Load();
                DataRow purchaseRow = journal.Rows.Cast<DataRow>().Single(row =>
                    Convert.ToString(row["شناسه سند"]) == MiscellaneousPurchaseService.BankDocumentPrefix + issued.Uid &&
                    Convert.ToString(row["رویداد"]) == "خرید متفرقه");
                Assert((decimal)purchaseRow["بستانکار"] == 1000m &&
                    journal.Rows.Cast<DataRow>().Sum(row => (decimal)row["بدهکار"]) == 500m &&
                    journal.Rows.Cast<DataRow>().Sum(row => (decimal)row["مبلغ در انتظار"]) == 200m,
                    "The journal omitted a miscellaneous purchase, confirmed payments, pending payments or explicit bank allocation.");

                DashboardData dashboard = DashboardData.Build(OperationalLedger.Read(true, true), "تومان", null, null);
                Assert(dashboard.Purchases == 1000m && dashboard.MiscPurchases == 1000m && dashboard.Paid == 500m && dashboard.Payables == 500m &&
                    dashboard.Pending.Rows.Count == 1 && dashboard.DraftCount == 1 &&
                    dashboard.Recent.Rows.Cast<DataRow>().Any(row => Convert.ToString(row["شناسه"]) == MiscellaneousPurchaseService.BankDocumentPrefix + issued.Uid),
                    "The financial dashboard omitted or double-counted miscellaneous purchases, payments, balance or pending settlements.");

                MiscellaneousPurchaseService.UnlinkBankAllocation(issued.BankAllocations.Single().AllocationId, issued.Uid);
                issued = MiscellaneousPurchaseService.LoadByUid(issued.Uid);
                BankTransaction released = BankTransactionLedgerService.LoadAll().Single(row => row.TransactionId == bank.TransactionId);
                Assert(issued.Paid == 100m && issued.Balance == 900m && issued.BankAllocations.Count == 0 &&
                    released.AllocatedAmount == 300m && released.AvailableAmount == 600m,
                    "Unlinking the explicit miscellaneous allocation did not restore the document balance and bank availability.");

                var withTemporaryPayment = issued.Payments.ToList();
                withTemporaryPayment.Add(new MiscellaneousPurchasePayment
                {
                    Method = "نقدی", Amount = 1m, ConfirmationState = "pending", PaymentDate = null, Notes = "ردیف حذف آزمایشی"
                });
                MiscellaneousPurchaseService.SavePayments(issued.Uid, withTemporaryPayment, issued.UpdatedAt);
                issued = MiscellaneousPurchaseService.LoadByUid(issued.Uid);
                MiscellaneousPurchasePayment temporaryPayment = issued.Payments.Single(payment => payment.Notes == "ردیف حذف آزمایشی");
                EvidenceAttachmentService.SaveReceiptImage(EvidenceOwnerType.MiscPurchasePayment, temporaryPayment.EvidenceKey,
                    "receipt-to-delete.png", receiptPng);
                string temporaryEvidenceKey = temporaryPayment.EvidenceKey;
                MiscellaneousPurchaseService.SavePayments(issued.Uid,
                    issued.Payments.Where(payment => payment.EvidenceKey != temporaryEvidenceKey).ToList(), issued.UpdatedAt);
                Assert(EvidenceAttachmentService.GetAttachment(EvidenceOwnerType.MiscPurchasePayment,
                    temporaryEvidenceKey, EvidenceAttachmentKind.Receipt) == null,
                    "Removing a miscellaneous-purchase payment row left its local receipt orphaned.");
                issued = MiscellaneousPurchaseService.LoadByUid(issued.Uid);

                AddSupplier("MISC-REPORT-OTHER", "طرف‌حساب دیگرِ آزمون گزارش");
                MiscellaneousPurchaseService.SaveDocument(new MiscellaneousPurchaseDocument
                {
                    IssueDate = DateTime.Today, Description = "سند واحد پول دیگر", Total = 5000m, Currency = "ریال",
                    CustomerCode = "MISC-SMOKE-SUP"
                }, true);
                MiscellaneousPurchaseService.SaveDocument(new MiscellaneousPurchaseDocument
                {
                    IssueDate = DateTime.Today, Description = "سند طرف‌حساب دیگر", Total = 7000m, Currency = "تومان",
                    CustomerCode = "MISC-REPORT-OTHER"
                }, true);

                var reportInvoice = new Invoice
                {
                    InvoiceNumber = "MISC-REPORT-SMOKE", CustomerCode = "MISC-SMOKE-SUP",
                    CustomerName = "فروشندهٔ هزینه‌های متفرقه", Status = "صادرشده",
                    Options = new InvoiceOptions { Kind = "purchase", Currency = "تومان" }
                };
                reportInvoice.Lines.Add(new InvoiceLine { ProductName = "قلم فاکتور جدا", GrossWeight = 1m, Price = 50m });
                Database.SaveInvoice(reportInvoice);
                string counterpartyReport = CounterpartyPrintAnalysis.Build(reportInvoice);
                Assert(counterpartyReport.Contains("دفتر مستقل خرید متفرقه") && counterpartyReport.Contains("۱ سند صادرشده") &&
                    counterpartyReport.Contains("پرداخت/تخصیص تأییدشده") && counterpartyReport.Contains("مبلغ در انتظار تأیید") &&
                    counterpartyReport.Contains("از فاکتورهای خرید و جمع وزن/سبد جدا هستند"),
                    "The management financial report did not show miscellaneous purchase payment and balance as a separate account activity.");

                using (var connection = Database.Open())
                using (var command = connection.CreateCommand())
                {
                    command.CommandText = "SELECT COUNT(*) FROM MiscellaneousPurchaseDocuments WHERE Uid=@uid";
                    command.Parameters.AddWithValue("@uid", issued.Uid);
                    Assert(Convert.ToInt32(command.ExecuteScalar(), CultureInfo.InvariantCulture) == 1,
                        "The miscellaneous purchase was not stored in its independent document table.");
                    command.CommandText = "PRAGMA foreign_key_check";
                    using (var reader = command.ExecuteReader()) Assert(!reader.Read(), "Miscellaneous-purchase ledger operations left a broken foreign key.");
                    command.CommandText = "SELECT COUNT(*) FROM OperationEvents WHERE Module='misc-purchase-ledger'";
                    Assert(Convert.ToInt32(command.ExecuteScalar(), CultureInfo.InvariantCulture) >= 5,
                        "Miscellaneous purchase, settlement and allocation operations were not audited.");
                }
                VerifyPermissions(issued.Uid, issued.Payments.First().EvidenceKey);
            }
            finally
            {
                Environment.SetEnvironmentVariable("MAZAN_INVOICE_DATA_DIR", originalDirectory);
                Environment.SetEnvironmentVariable("MAZAN_INVOICE_SKIP_DEFAULT_CATALOG", originalSkipCatalog);
                try { Database.Initialize(); UserSecurityService.Initialize(); } catch { }
                if (originalSession != null) UserSecurityService.ActivateSession(originalSession);
                else UserSecurityService.ClearSession();
                try { if (Directory.Exists(fixture)) Directory.Delete(fixture, true); } catch { }
            }
        }

        private static void VerifyV17MigrationRollbackAndPreservation(string invoiceUid, string bankTransactionId)
        {
            int before = Directory.GetFiles(DatabaseBackupService.BackupDirectory, "BeforeMiscPurchaseLedger-v17-*.db").Length;
            DropV17ObjectsAndMarker();
            Assert(SchemaVersion() == 16 && InvoiceExists(invoiceUid),
                "The v17 rollback fixture did not reproduce a v16 database with preserved invoices.");

            using (var connection = Database.Open())
            using (var command = connection.CreateCommand())
            {
                command.CommandText = @"CREATE TRIGGER FailMiscPurchaseV17
BEFORE INSERT ON SchemaMigrations WHEN NEW.Version=17
BEGIN SELECT RAISE(ABORT,'synthetic miscellaneous-purchase migration rollback'); END";
                command.ExecuteNonQuery();
            }
            bool failed = false;
            try { MiscellaneousPurchaseUpgrade.Migrate(); }
            catch (Exception) { failed = true; }
            Assert(failed && SchemaVersion() == 16, "A failed v17 migration advanced the schema marker.");
            using (var connection = Database.Open())
            using (var command = connection.CreateCommand())
            {
                command.CommandText = "SELECT COUNT(*) FROM sqlite_master WHERE type='table' AND name IN ('MiscellaneousPurchaseDocuments','MiscellaneousPurchasePayments','MiscPurchaseBankAllocations')";
                Assert(Convert.ToInt32(command.ExecuteScalar(), CultureInfo.InvariantCulture) == 0,
                    "A failed v17 migration left partial miscellaneous-purchase tables.");
                command.CommandText = "DROP TRIGGER FailMiscPurchaseV17";
                command.ExecuteNonQuery();
            }

            MiscellaneousPurchaseUpgrade.Migrate();
            EmployeeDirectoryUpgrade.Migrate();
            SalesProductReportUpgrade.Migrate();
            BusinessOperationsUpgrade.Migrate();
            OperationalRegisterUpgrade.Migrate();
            MiscellaneousPurchaseEvidenceUpgrade.Migrate();
            SalesInvoiceNetAmountUpgrade.Migrate();
            OperationalRegisterUpgrade.Migrate();
            WeighbridgeInvoiceLinkUpgrade.Migrate();
            ContactBookUpgrade.Migrate();
            VehicleDriverHistoryUpgrade.Migrate();
            InvoiceLineEventDateUpgrade.Migrate();
            Assert(SchemaVersion() == Database.CurrentSchemaVersion &&
                Directory.GetFiles(DatabaseBackupService.BackupDirectory, "BeforeMiscPurchaseLedger-v17-*.db").Length == before + 2,
                "The v17 migration did not recover with a pre-migration backup after the injected rollback.");
            Assert(Database.LoadInvoiceByUid(invoiceUid) != null &&
                BankTransactionLedgerService.LoadAll().Any(row => row.TransactionId == bankTransactionId),
                "The recovered v17 migration changed existing invoice or bank-ledger rows.");
            int afterSuccessfulMigration = Directory.GetFiles(DatabaseBackupService.BackupDirectory, "BeforeMiscPurchaseLedger-v17-*.db").Length;
            MiscellaneousPurchaseUpgrade.Migrate();
            Assert(Directory.GetFiles(DatabaseBackupService.BackupDirectory, "BeforeMiscPurchaseLedger-v17-*.db").Length == afterSuccessfulMigration,
                "An idempotent v17 migration created an unnecessary backup.");
        }

        private static void DropV17ObjectsAndMarker()
        {
            using (var connection = Database.Open())
            using (var command = connection.CreateCommand())
            {
                command.CommandText = @"DROP TRIGGER IF EXISTS TR_MiscPurchaseBankAllocations_InsertGuard;
DROP TRIGGER IF EXISTS TR_MiscPurchaseBankAllocations_RelinkGuard;
DROP TRIGGER IF EXISTS TR_BankTransactions_AllocatedIdentityGuard;
DROP TRIGGER IF EXISTS TR_BankTransactionAllocations_InsertGuard;
DROP TRIGGER IF EXISTS TR_BankTransactionAllocations_RelinkGuard;
DROP TRIGGER IF EXISTS TR_Invoices_SaleAllocationGuard;
DROP INDEX IF EXISTS IX_Invoices_SalesBalance_Date;
DROP INDEX IF EXISTS IX_Payments_SalesBalance;
DROP INDEX IF EXISTS IX_BankTransactions_SalesBalance;
DROP INDEX IF EXISTS UX_InvoiceLines_LineUid;
DROP TABLE IF EXISTS InvoiceWeighbridgeSources;
DROP TABLE IF EXISTS MiscellaneousPurchaseLines;
DROP TABLE IF EXISTS EmployeeLedgerPayments;
DROP TABLE IF EXISTS EmployeeWorkEntries;
DROP TABLE IF EXISTS EmployeeWorkGroups;
DROP TABLE IF EXISTS EmployeeWorkEvents;
DROP TABLE IF EXISTS EmployeeEvents;
DROP TABLE IF EXISTS EmployeeSequence;
DROP TABLE IF EXISTS Employees;
DROP TABLE IF EXISTS MiscPurchaseBankAllocations;
DROP TABLE IF EXISTS MiscellaneousPurchasePayments;
DROP TABLE IF EXISTS MiscellaneousPurchaseDocuments;
DROP TABLE IF EXISTS RegisterColumnAliases;
DROP TABLE IF EXISTS RegisterColumns;
DROP INDEX IF EXISTS IX_ContactDirectory_Name;
DROP INDEX IF EXISTS IX_ContactDirectory_Phone;
DROP TABLE IF EXISTS ContactDirectory;
DROP TABLE IF EXISTS VehicleDriverHistory;
DROP TABLE IF EXISTS VehicleDrivers;
DELETE FROM SchemaMigrations WHERE Version>=17";
                command.ExecuteNonQuery();
            }
            DropColumnIfExists("Customers", "Email");
            DropColumnIfExists("InvoiceLines", "LineUid");
            DropColumnIfExists("Invoices", "InvoiceAmountSnapshotExact");
            DropColumnIfExists("Invoices", "ManualNetAmountExact");
            DropColumnIfExists("Invoices", "InvoiceKind");
        }

        private static void VerifyPermissions(string documentUid, string paymentEvidenceKey)
        {
            UserSecurityService.ActivateSession(new AuthenticatedUserSession
            {
                UserId = "misc-purchase-smoke-operator", Username = "misc-operator", DisplayName = "اپراتور آزمون",
                Role = "operator", IsTestSession = true
            });
            Assert(UserSecurityService.HasPermission(AppPermission.ViewMiscPurchases) &&
                UserSecurityService.HasPermission(AppPermission.EditMiscPurchases),
                "Operators did not receive view/edit access to the separate miscellaneous-purchase ledger.");

            UserSecurityService.ActivateSession(new AuthenticatedUserSession
            {
                UserId = "misc-purchase-smoke-viewer", Username = "misc-viewer", DisplayName = "مشاهده‌گر آزمون",
                Role = "viewer", IsTestSession = true
            });
            Assert(UserSecurityService.HasPermission(AppPermission.ViewMiscPurchases) &&
                !UserSecurityService.HasPermission(AppPermission.EditMiscPurchases) &&
                MiscellaneousPurchaseService.LoadEligibleBankTransactions(documentUid).Count == 1 &&
                EvidenceAttachmentService.GetAttachment(EvidenceOwnerType.MiscPurchasePayment, paymentEvidenceKey,
                    EvidenceAttachmentKind.Receipt) != null,
                "View-only users could not read the miscellaneous-purchase ledger and its payment receipts or were given edit permission.");
            bool receiptEditRejected = false;
            try
            {
                EvidenceAttachmentService.RemoveReceiptImage(EvidenceOwnerType.MiscPurchasePayment, paymentEvidenceKey);
            }
            catch (UnauthorizedAccessException) { receiptEditRejected = true; }
            Assert(receiptEditRejected, "A view-only user removed a miscellaneous-purchase payment receipt.");
            bool editRejected = false;
            try { MiscellaneousPurchaseService.UnlinkBankAllocation(0, documentUid); }
            catch (UnauthorizedAccessException) { editRejected = true; }
            Assert(editRejected, "A view-only user edited the miscellaneous-purchase bank allocation.");
        }

        private static void AddSupplier(string code, string name)
        {
            using (var connection = Database.Open())
            using (var command = connection.CreateCommand())
            {
                command.CommandText = "INSERT INTO Customers(Code,Name,Phone,PartyRole) VALUES(@code,@name,'','فروشنده')";
                command.Parameters.AddWithValue("@code", code); command.Parameters.AddWithValue("@name", name);
                command.ExecuteNonQuery();
            }
        }

        private static void DropColumnIfExists(string table, string column)
        {
            using (var connection = Database.Open())
            using (var command = connection.CreateCommand())
            {
                command.CommandText = "PRAGMA table_info(" + table + ")";
                bool exists = false;
                using (var reader = command.ExecuteReader())
                    while (reader.Read())
                        exists |= string.Equals(Convert.ToString(reader["name"], CultureInfo.InvariantCulture), column, StringComparison.OrdinalIgnoreCase);
                if (!exists) return;
                command.CommandText = "ALTER TABLE " + table + " DROP COLUMN " + column;
                command.ExecuteNonQuery();
            }
        }

        private static bool InvoiceExists(string invoiceUid)
        {
            using (var connection = Database.Open())
            using (var command = connection.CreateCommand())
            {
                command.CommandText = "SELECT COUNT(*) FROM Invoices WHERE Uid=@uid";
                command.Parameters.AddWithValue("@uid", invoiceUid);
                return Convert.ToInt32(command.ExecuteScalar(), CultureInfo.InvariantCulture) == 1;
            }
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
    }
}
