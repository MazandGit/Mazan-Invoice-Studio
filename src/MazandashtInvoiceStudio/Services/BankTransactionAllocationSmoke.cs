using System;
using System.Data;
using System.Globalization;
using System.IO;
using System.Linq;
using MazandashtInvoiceStudio.Models;

namespace MazandashtInvoiceStudio.Services
{
    internal static class BankTransactionAllocationSmoke
    {
        private static void Assert(bool value, string message)
        {
            if (!value) throw new InvalidOperationException(message);
        }

        private static void AddCustomer(string code, string name)
        {
            using (var connection = Database.Open())
            using (var command = connection.CreateCommand())
            {
                command.CommandText = "INSERT INTO Customers(Code,Name,Phone,PartyRole) VALUES(@code,@name,'','هر دو')";
                command.Parameters.AddWithValue("@code", code);
                command.Parameters.AddWithValue("@name", name);
                command.ExecuteNonQuery();
            }
        }

        private static Invoice NewInvoice(string number, string code, string name, string kind = "purchase", string currency = "تومان")
        {
            var invoice = new Invoice
            {
                InvoiceNumber = number,
                CustomerCode = code,
                CustomerName = name,
                Status = "پیش‌نویس",
                Options = new InvoiceOptions { Kind = kind, Currency = currency }
            };
            invoice.Lines.Add(new InvoiceLine { ProductName = "قلم آزمون دفتر بانکی", GrossWeight = 1m, Price = 100m });
            return invoice;
        }

        private static decimal ListPaid(string uid)
        {
            DataRow row = Database.LoadInvoices().Rows.Cast<DataRow>()
                .Single(item => string.Equals(Convert.ToString(item["شناسه یکتا"]), uid, StringComparison.Ordinal));
            return Convert.ToDecimal(row["پرداخت"], CultureInfo.InvariantCulture);
        }

        private static void VerifyMigrationSafeguards()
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
ALTER TABLE InvoiceLines DROP COLUMN LineUid;
ALTER TABLE Invoices DROP COLUMN InvoiceAmountSnapshotExact;
ALTER TABLE Invoices DROP COLUMN ManualNetAmountExact;
ALTER TABLE Invoices DROP COLUMN InvoiceKind;
DROP TABLE IF EXISTS MiscPurchaseBankAllocations;
DROP TABLE IF EXISTS MiscellaneousPurchasePayments;
DROP TABLE IF EXISTS MiscellaneousPurchaseDocuments;
DROP TABLE IF EXISTS LocalUserAudit;
DROP TABLE IF EXISTS LocalUsers;
DROP TABLE IF EXISTS BasketTransactions;
DROP TABLE WeighbridgeSettlementLines;
DROP TABLE EvidenceAttachments;
DROP INDEX UX_Payments_EvidenceKey;
ALTER TABLE Payments DROP COLUMN EvidenceKey;
DROP TABLE BankTransactionAllocations;
DROP TABLE BankTransactions;
DROP TABLE IF EXISTS RegisterColumnAliases;
DROP TABLE IF EXISTS RegisterColumns;
DROP INDEX IF EXISTS IX_ContactDirectory_Name;
DROP INDEX IF EXISTS IX_ContactDirectory_Phone;
DROP TABLE IF EXISTS ContactDirectory;
DROP TABLE IF EXISTS VehicleDriverHistory;
DROP TABLE IF EXISTS VehicleDrivers;
DELETE FROM SchemaMigrations WHERE Version>=13;";
                command.ExecuteNonQuery();
            }
            using (var connection = Database.Open())
            using (var command = connection.CreateCommand())
            {
                command.CommandText = @"CREATE TRIGGER FailBankLedgerMigration
BEFORE INSERT ON SchemaMigrations WHEN NEW.Version=13
BEGIN SELECT RAISE(ABORT,'synthetic bank-ledger rollback fixture'); END";
                command.ExecuteNonQuery();
            }

            bool rolledBack = false;
            try { BankLedgerUpgrade.Migrate(); }
            catch (Exception) { rolledBack = true; }
            Assert(rolledBack, "Synthetic v13 migration failure unexpectedly succeeded.");
            using (var connection = Database.Open())
            using (var command = connection.CreateCommand())
            {
                command.CommandText = "SELECT COALESCE(MAX(Version),0) FROM SchemaMigrations";
                Assert(Convert.ToInt32(command.ExecuteScalar(), CultureInfo.InvariantCulture) == 12,
                    "Failed v13 migration advanced the schema marker.");
                command.CommandText = "SELECT COUNT(*) FROM sqlite_master WHERE type='table' AND name IN ('BankTransactions','BankTransactionAllocations')";
                Assert(Convert.ToInt32(command.ExecuteScalar(), CultureInfo.InvariantCulture) == 0,
                    "Failed v13 migration left partial bank-ledger tables behind.");
                command.CommandText = "DROP TRIGGER FailBankLedgerMigration";
                command.ExecuteNonQuery();
            }

            string backupDirectory = DatabaseBackupService.BackupDirectory;
            string movedBackupDirectory = backupDirectory + "-blocked-fixture";
            Directory.Move(backupDirectory, movedBackupDirectory);
            File.WriteAllText(backupDirectory, "block backup directory creation");
            bool backupBlocked = false;
            try { BankLedgerUpgrade.Migrate(); }
            catch (InvalidOperationException) { backupBlocked = true; }
            finally
            {
                File.Delete(backupDirectory);
                Directory.Move(movedBackupDirectory, backupDirectory);
            }
            Assert(backupBlocked, "The v13 bank-ledger migration proceeded without its required backup.");
            Assert(SchemaVersion() == 12, "Backup failure changed the v13 schema marker.");

            BankLedgerUpgrade.Migrate();
            BankLedgerUpgrade.Migrate();
            Assert(SchemaVersion() == 13, "The v13 bank-ledger migration did not complete idempotently.");
            AttachmentUpgrade.Migrate();
            BankTransactionImportUpgrade.Migrate();
            BasketLedgerUpgrade.Migrate();
            MiscellaneousPurchaseUpgrade.Migrate();
            EmployeeDirectoryUpgrade.Migrate();
            SalesProductReportUpgrade.Migrate();
            BusinessOperationsUpgrade.Migrate();
            OperationalRegisterUpgrade.Migrate();
            MiscellaneousPurchaseEvidenceUpgrade.Migrate();
            SalesInvoiceNetAmountUpgrade.Migrate();
            WeighbridgeInvoiceLinkUpgrade.Migrate();
            ContactBookUpgrade.Migrate();
            VehicleDriverHistoryUpgrade.Migrate();
            InvoiceLineEventDateUpgrade.Migrate();
            Assert(SchemaVersion() == Database.CurrentSchemaVersion, "The isolated bank smoke database did not reach the current schema.");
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

        internal static void Run()
        {
            string originalDirectory = Environment.GetEnvironmentVariable("MAZAN_INVOICE_DATA_DIR");
            string originalSkipCatalog = Environment.GetEnvironmentVariable("MAZAN_INVOICE_SKIP_DEFAULT_CATALOG");
            string testDirectory = Path.Combine(Path.GetTempPath(), "Mazan-Bank-Allocation-Smoke-" + Guid.NewGuid().ToString("N"));
            Directory.CreateDirectory(testDirectory);
            try
            {
                Environment.SetEnvironmentVariable("MAZAN_INVOICE_DATA_DIR", testDirectory);
                Environment.SetEnvironmentVariable("MAZAN_INVOICE_SKIP_DEFAULT_CATALOG", "1");
                Database.Initialize();
                Assert(SchemaVersion() >= 13, "The isolated bank smoke database did not reach schema v13.");
                VerifyMigrationSafeguards();

                const string partyCode = "BANK-SMOKE-001";
                const string otherPartyCode = "BANK-SMOKE-002";
                const string partyName = "حساب آزمون دفتر بانکی";
                AddCustomer(partyCode, partyName);
                AddCustomer(otherPartyCode, "حساب دیگر دفتر بانکی");

                Invoice first = NewInvoice("BANK-SMOKE-I-001", partyCode, partyName);
                first.Payments.Add(new Payment { Method = "نقدی", Amount = 5m, PaymentDate = DateTime.Today, IsConfirmed = true });
                Database.SaveInvoice(first);
                Invoice second = NewInvoice("BANK-SMOKE-I-002", partyCode, partyName);
                Database.SaveInvoice(second);
                Invoice third = NewInvoice("BANK-SMOKE-I-003", partyCode, partyName);
                Database.SaveInvoice(third);
                Invoice fourth = NewInvoice("BANK-SMOKE-I-004", partyCode, partyName);
                Database.SaveInvoice(fourth);
                Invoice otherPartyInvoice = NewInvoice("BANK-SMOKE-I-005", otherPartyCode, "حساب دیگر دفتر بانکی");
                Database.SaveInvoice(otherPartyInvoice);
                Invoice purchase = NewInvoice("BANK-SMOKE-I-006", partyCode, partyName, "purchase");
                Database.SaveInvoice(purchase);
                Invoice rialInvoice = NewInvoice("BANK-SMOKE-I-007", partyCode, partyName, "purchase", "ریال");
                Database.SaveInvoice(rialInvoice);
                Invoice saleInvoice = NewInvoice("BANK-SMOKE-I-008", partyCode, partyName, "sale");
                Database.SaveInvoice(saleInvoice);

                var transaction = new BankTransaction
                {
                    CustomerCode = partyCode, CustomerName = partyName,
                    TransactionDate = DateTime.Today.AddDays(-1), Direction = "debit",
                    Amount = 100m, Currency = "تومان", Bank = "بانک آزمایش", Reference = "REF-BANK-100",
                    Description = "تراکنش قابل تقسیم", ConfirmationState = "confirmed"
                };
                string createBackup = BankTransactionLedgerService.Save(transaction);
                Assert(File.Exists(createBackup) && !string.IsNullOrWhiteSpace(transaction.TransactionId),
                    "Creating a bank transaction did not produce a backup or stable identity.");

                BankTransaction candidate = BankTransactionLedgerService.LoadEligible(partyCode, "تومان", "purchase", first.Uid)
                    .Single(row => row.TransactionId == transaction.TransactionId);
                Assert(candidate.AvailableAmount == 100m && !candidate.HasCurrentInvoiceAllocation,
                    "A new transaction did not expose its full free amount to the matching party.");
                Assert(BankTransactionLedgerService.LoadEligible(otherPartyCode, "تومان", "purchase", otherPartyInvoice.Uid).Count == 0,
                    "A transaction crossed CustomerCode boundaries.");
                Assert(BankTransactionLedgerService.LoadEligible(partyCode, "تومان", "sale", saleInvoice.Uid).Count == 0,
                    "A bank transaction was offered for direct allocation to a sales invoice.");
                bool salesAllocationRejected = false;
                try { BankTransactionLedgerService.Allocate(transaction.TransactionId, saleInvoice.Uid, 1m); }
                catch (InvalidOperationException) { salesAllocationRejected = true; }
                Assert(salesAllocationRejected, "Direct bank allocation to a sales invoice was not rejected.");
                Assert(BankTransactionLedgerService.LoadEligible(partyCode, "ریال", "purchase", rialInvoice.Uid).Count == 0,
                    "A transaction in a different currency was offered.");

                BankTransactionLedgerService.Allocate(transaction.TransactionId, first.Uid, 60m);
                BankTransactionLedgerService.Allocate(transaction.TransactionId, second.Uid, 30m);
                candidate = BankTransactionLedgerService.LoadEligible(partyCode, "تومان", "purchase", first.Uid)
                    .Single(row => row.TransactionId == transaction.TransactionId);
                Assert(candidate.AvailableAmount == 10m && candidate.AllocatedToCurrentInvoiceAmount == 60m && candidate.HasCurrentInvoiceAllocation,
                    "Split allocation did not reserve only the free remainder or mark the current invoice link.");
                BankTransaction changedIdentity = BankTransactionLedgerService.LoadAll()
                    .Single(row => row.TransactionId == transaction.TransactionId);
                changedIdentity.Amount = 101m;
                bool allocatedIdentityChangeRejected = false;
                try { BankTransactionLedgerService.Save(changedIdentity); }
                catch (InvalidOperationException) { allocatedIdentityChangeRejected = true; }
                Assert(allocatedIdentityChangeRejected && BankTransactionLedgerService.LoadAll()
                    .Single(row => row.TransactionId == transaction.TransactionId).Amount == 100m,
                    "A transaction with allocation history allowed its monetary identity to change.");
                Invoice draftFirst = Database.LoadInvoiceByUid(first.Uid);
                Invoice draftSecond = Database.LoadInvoiceByUid(second.Uid);
                Invoice changedParty = Database.LoadInvoiceByUid(second.Uid);
                changedParty.CustomerCode = otherPartyCode;
                bool linkedPartyChangeRejected = false;
                try { Database.SaveInvoice(changedParty); }
                catch (InvalidOperationException) { linkedPartyChangeRejected = true; }
                Assert(linkedPartyChangeRejected, "An invoice customer code changed while a bank allocation was linked.");
                Assert(draftFirst.Paid == 5m && draftFirst.BankAllocatedAmount == 60m && draftSecond.Paid == 0m,
                    "Draft bank allocations affected invoice balance or changed existing invoice-owned Payments.");
                Assert(draftFirst.Payments.Count == 1 && draftFirst.Payments[0].Amount == 5m,
                    "The separate ledger modified invoice-owned Payments.");
                Assert(ListPaid(first.Uid) == 5m && ListPaid(second.Uid) == 0m,
                    "Invoice-list balance included bank allocations before issuance.");

                bool overAllocationRejected = false;
                try { BankTransactionLedgerService.Allocate(transaction.TransactionId, third.Uid, 11m); }
                catch (InvalidOperationException) { overAllocationRejected = true; }
                Assert(overAllocationRejected && BankTransactionLedgerService.LoadEligible(partyCode, "تومان", "purchase", third.Uid)
                    .Single().AvailableAmount == 10m, "An allocation larger than the free remainder was accepted.");

                draftFirst.Status = "صادرشده";
                Database.SaveInvoice(draftFirst);
                Invoice issuedFirst = Database.LoadInvoiceByUid(first.Uid);
                Assert(issuedFirst.Paid == 65m && issuedFirst.Balance == 35m && ListPaid(first.Uid) == 65m,
                    "A confirmed linked amount was not included in the issued invoice balance alongside its existing Payment.");
                bool issuedUnlinkRejected = false;
                try { BankTransactionLedgerService.Unlink(issuedFirst.BankTransactionAllocations.Single().AllocationId, issuedFirst.Uid); }
                catch (InvalidOperationException) { issuedUnlinkRejected = true; }
                Assert(issuedUnlinkRejected, "An issued invoice bank allocation was not locked.");

                BankTransactionAllocation secondAllocation = BankTransactionLedgerService.LoadAllocations(second.Uid).Single();
                BankTransactionLedgerService.Unlink(secondAllocation.AllocationId, second.Uid);
                Assert(BankTransactionLedgerService.LoadAllocations(second.Uid).Count == 0 && ListPaid(second.Uid) == 0m,
                    "Unlinking did not exclude the amount from the draft invoice.");
                candidate = BankTransactionLedgerService.LoadEligible(partyCode, "تومان", "purchase", third.Uid)
                    .Single(row => row.TransactionId == transaction.TransactionId);
                Assert(candidate.AvailableAmount == 40m,
                    "Unlinking from one invoice did not release exactly that amount for another invoice.");
                BankTransactionLedgerService.Allocate(transaction.TransactionId, third.Uid, 40m);
                Assert(BankTransactionLedgerService.LoadEligible(partyCode, "تومان", "purchase", fourth.Uid).Count == 0,
                    "A fully allocated transaction was offered again.");
                Invoice draftThird = Database.LoadInvoiceByUid(third.Uid);
                Assert(draftThird.Paid == 0m && draftThird.BankAllocatedAmount == 40m,
                    "A draft invoice preview counted its linked bank allocation.");
                draftThird.Status = "صادرشده";
                Database.SaveInvoice(draftThird);
                Assert(Database.LoadInvoiceByUid(third.Uid).Paid == 40m && ListPaid(third.Uid) == 40m,
                    "A confirmed split remainder was not applied when the second invoice was issued.");
                second.Status = "صادرشده";
                Database.SaveInvoice(second);
                Assert(Database.LoadInvoiceByUid(second.Uid).Paid == 0m,
                    "An unlinked amount was counted after the invoice was issued.");

                var pending = new BankTransaction
                {
                    CustomerCode = partyCode, CustomerName = partyName, TransactionDate = DateTime.Today,
                    Direction = "debit", Amount = 20m, Currency = "تومان", Bank = "بانک آزمایش",
                    Reference = "REF-BANK-PENDING", ConfirmationState = "pending"
                };
                BankTransactionLedgerService.Save(pending);
                BankTransactionLedgerService.Allocate(pending.TransactionId, fourth.Uid, 20m);
                fourth = Database.LoadInvoiceByUid(fourth.Uid);
                Assert(fourth.Paid == 0m && fourth.BankAllocatedAmount == 20m,
                    "A pending bank transaction changed the draft balance.");
                fourth.Status = "صادرشده";
                Database.SaveInvoice(fourth);
                Assert(Database.LoadInvoiceByUid(fourth.Uid).Paid == 0m,
                    "A pending linked transaction was counted on issuance.");
                BankTransaction stalePendingSnapshot = BankTransactionLedgerService.LoadAll()
                    .Single(row => row.TransactionId == pending.TransactionId);
                BankTransactionLedgerService.SetConfirmationState(pending.TransactionId, "confirmed", stalePendingSnapshot.UpdatedAt);
                bool staleTransactionRejected = false;
                try { BankTransactionLedgerService.Save(stalePendingSnapshot); }
                catch (InvalidOperationException) { staleTransactionRejected = true; }
                Assert(staleTransactionRejected, "Editing a bank transaction with a stale manager snapshot was accepted.");
                Assert(Database.LoadInvoiceByUid(fourth.Uid).Paid == 20m && ListPaid(fourth.Uid) == 20m,
                    "Confirming a still-linked transaction did not update the issued invoice balance.");

                DataTable journal = PaymentJournal.Load();
                var firstRows = journal.Rows.Cast<DataRow>().Where(row => Convert.ToString(row["شناسه سند"]) == first.Uid).ToList();
                decimal firstDebit = firstRows.Sum(row => (decimal)row["بدهکار"]);
                decimal firstCredit = firstRows.Sum(row => (decimal)row["بستانکار"]);
                Assert(firstCredit - firstDebit == issuedFirst.Balance &&
                    firstRows.Any(row => Convert.ToString(row["رویداد"]) == "پرداخت بانکی"),
                    "The payment journal did not reconcile an issued invoice bank allocation.");

                File.WriteAllText(Path.Combine(Database.DataDirectory, "bank-allocation-smoke.log"),
                    "PASS v13 migration rollback/backup guards; separate bank source, CustomerCode/currency/direction filters, split remainder, immutable allocated identity, unlink release, draft exclusion, issue-time confirmed allocation, pending confirmation, stale transaction rejection, and legacy Payments preservation");
            }
            finally
            {
                Environment.SetEnvironmentVariable("MAZAN_INVOICE_DATA_DIR", originalDirectory);
                Environment.SetEnvironmentVariable("MAZAN_INVOICE_SKIP_DEFAULT_CATALOG", originalSkipCatalog);
                Database.Initialize();
                try { if (Directory.Exists(testDirectory)) Directory.Delete(testDirectory, true); }
                catch { }
            }
        }
    }
}
