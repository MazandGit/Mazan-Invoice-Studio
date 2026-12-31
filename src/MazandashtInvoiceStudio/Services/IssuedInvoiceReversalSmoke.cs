using System;
using System.Data.SQLite;
using System.IO;
using MazandashtInvoiceStudio.Models;

namespace MazandashtInvoiceStudio.Services
{
    internal static class IssuedInvoiceReversalSmoke
    {
        private static void Assert(bool condition, string message)
        {
            if (!condition) throw new InvalidOperationException(message);
        }

        internal static void Run()
        {
            string originalDirectory = Environment.GetEnvironmentVariable("MAZAN_INVOICE_DATA_DIR");
            string originalSkipCatalog = Environment.GetEnvironmentVariable("MAZAN_INVOICE_SKIP_DEFAULT_CATALOG");
            AuthenticatedUserSession originalSession = UserSecurityService.CurrentSession;
            string testDirectory = Path.Combine(Path.GetTempPath(), "Mazan-Invoice-Reversal-Smoke-" + Guid.NewGuid().ToString("N"));
            Directory.CreateDirectory(testDirectory);
            try
            {
                Environment.SetEnvironmentVariable("MAZAN_INVOICE_DATA_DIR", testDirectory);
                Environment.SetEnvironmentVariable("MAZAN_INVOICE_SKIP_DEFAULT_CATALOG", "1");
                Database.Initialize();
                UserSecurityService.Initialize();
                UserSecurityService.ActivateSession(new AuthenticatedUserSession
                {
                    UserId = "invoice-reversal-smoke-admin", Username = "invoice-reversal-smoke-admin",
                    DisplayName = "مدیر آزمون", Role = "administrator", IsTestSession = true
                });

                VerifyDataVersionDetectsExternalCommit();
                VerifyAllowedReturnCreatesBackupAndAtomicAudit();
                VerifyPermissionAndUnsafeDocumentStatesAreRejected();
                VerifyPaymentsAndPaymentHistoryAreRejected();
                VerifyActiveAndHistoricalBankAllocationsAreRejected();
                VerifyActiveAndHistoricalWeighbridgeLinksAreRejected();
                VerifyExternalImportReferenceIsRejected();
                VerifyBackupFailureLeavesInvoiceUntouched();
                VerifyAuditFailureRollsBackStatusAndHistory();
            }
            finally
            {
                Environment.SetEnvironmentVariable("MAZAN_INVOICE_DATA_DIR", originalDirectory);
                Environment.SetEnvironmentVariable("MAZAN_INVOICE_SKIP_DEFAULT_CATALOG", originalSkipCatalog);
                try { Database.Initialize(); } catch { }
                if (originalSession != null) UserSecurityService.ActivateSession(originalSession);
                else UserSecurityService.ClearSession();
                try { if (Directory.Exists(testDirectory)) Directory.Delete(testDirectory, true); } catch { }
            }
        }

        private static void VerifyDataVersionDetectsExternalCommit()
        {
            string fixtureKey = "REVERSAL-DATA-VERSION-" + Guid.NewGuid().ToString("N");
            try
            {
                using (var observer = Database.Open())
                {
                    long before = ReadDataVersion(observer);
                    using (var writer = Database.Open())
                    using (var command = writer.CreateCommand())
                    {
                        command.CommandText = "INSERT INTO Settings(Key,Value) VALUES(@key,@value)";
                        command.Parameters.AddWithValue("@key", fixtureKey);
                        command.Parameters.AddWithValue("@value", "external commit fixture");
                        command.ExecuteNonQuery();
                    }

                    long after = ReadDataVersion(observer);
                    Assert(after != before,
                        "SQLite data_version did not report a committed write made through another database connection.");
                }
            }
            finally
            {
                using (var cleanup = Database.Open())
                using (var command = cleanup.CreateCommand())
                {
                    command.CommandText = "DELETE FROM Settings WHERE Key=@key";
                    command.Parameters.AddWithValue("@key", fixtureKey);
                    command.ExecuteNonQuery();
                }
            }

            using (var verifyCleanup = Database.Open())
            using (var command = verifyCleanup.CreateCommand())
            {
                command.CommandText = "SELECT COUNT(*) FROM Settings WHERE Key=@key";
                command.Parameters.AddWithValue("@key", fixtureKey);
                Assert(Convert.ToInt32(command.ExecuteScalar(), System.Globalization.CultureInfo.InvariantCulture) == 0,
                    "The data_version smoke fixture left its temporary Settings row behind.");
            }
        }

        private static long ReadDataVersion(SQLiteConnection connection)
        {
            using (var command = connection.CreateCommand())
            {
                command.CommandText = "PRAGMA data_version";
                return Convert.ToInt64(command.ExecuteScalar(), System.Globalization.CultureInfo.InvariantCulture);
            }
        }

        private static void VerifyAllowedReturnCreatesBackupAndAtomicAudit()
        {
            const string reason = "اصلاح پیش از ارسال برای چاپ";
            Invoice issued = CreateIssuedSale("REVERSAL-ALLOWED");
            string originalUid = issued.Uid;
            int originalLineCount = issued.Lines.Count;
            string backup = IssuedInvoiceReversalService.ReturnToDraft(issued.Uid, reason);
            Assert(File.Exists(backup), "A permitted return-to-draft did not leave a valid SQLite backup file.");

            Invoice restored = Database.LoadInvoiceByUid(originalUid);
            Assert(restored != null && restored.Status == "پیش‌نویس" &&
                   restored.InvoiceAmountSnapshot == null && restored.ManualNetAmount == 500m &&
                   restored.Lines.Count == originalLineCount,
                "A permitted return-to-draft changed the wrong invoice state or lost its editable sale amount/lines.");

            using (var backupConnection = new SQLiteConnection(
                "Data Source=" + Path.GetFullPath(backup) + ";Version=3;Read Only=True;Pooling=False;"))
            {
                backupConnection.Open();
                using (var command = backupConnection.CreateCommand())
                {
                    command.CommandText = "SELECT Status,InvoiceAmountSnapshotExact FROM Invoices WHERE Uid=@uid";
                    command.Parameters.AddWithValue("@uid", originalUid);
                    using (var reader = command.ExecuteReader())
                    {
                        Assert(reader.Read() && reader.GetString(0) == "صادرشده" &&
                               !reader.IsDBNull(1) && reader.GetString(1) == "500",
                            "The recovery backup did not preserve the complete pre-reversal issued snapshot.");
                    }
                }
            }

            using (var connection = Database.Open())
            using (var command = connection.CreateCommand())
            {
                command.CommandText = @"SELECT COUNT(*) FROM InvoiceHistory
WHERE InvoiceUid=@uid AND Event='RETURN_TO_DRAFT' AND Details LIKE @reason";
                command.Parameters.AddWithValue("@uid", originalUid);
                command.Parameters.AddWithValue("@reason", "%" + reason + "%");
                Assert(Convert.ToInt32(command.ExecuteScalar()) == 1,
                    "The invoice history does not contain the return reason in the same transaction.");
                command.CommandText = @"SELECT COUNT(*) FROM LocalUserAudit
WHERE UserId=@actor AND ActorUserId=@actor AND EventType='INVOICE_RETURN_TO_DRAFT' AND Details LIKE @uid";
                command.Parameters.Clear();
                command.Parameters.AddWithValue("@actor", "invoice-reversal-smoke-admin");
                command.Parameters.AddWithValue("@uid", "%InvoiceUid=" + originalUid + "%");
                Assert(Convert.ToInt32(command.ExecuteScalar()) == 1,
                    "The authenticated actor audit is missing or was not committed with the invoice change.");
            }
        }

        private static void VerifyPermissionAndUnsafeDocumentStatesAreRejected()
        {
            Invoice permissionInvoice = CreateIssuedSale("REVERSAL-PERMISSION");
            UserSecurityService.ActivateSession(new AuthenticatedUserSession
            {
                UserId = "invoice-reversal-smoke-operator", Username = "invoice-reversal-smoke-operator",
                DisplayName = "اپراتور آزمون", Role = "operator", IsTestSession = true
            });
            bool permissionRejected = false;
            try { IssuedInvoiceReversalService.ReturnToDraft(permissionInvoice.Uid, "دلیل آزمون مجوز"); }
            catch (UnauthorizedAccessException) { permissionRejected = true; }
            Assert(permissionRejected && Database.LoadInvoiceByUid(permissionInvoice.Uid).Status == "صادرشده" &&
                   CountInvoiceHistory(permissionInvoice.Uid, "RETURN_TO_DRAFT") == 0,
                "A user without issued-invoice permission changed an issued invoice or wrote a reversal audit.");

            UserSecurityService.ActivateSession(new AuthenticatedUserSession
            {
                UserId = "invoice-reversal-smoke-admin", Username = "invoice-reversal-smoke-admin",
                DisplayName = "مدیر آزمون", Role = "administrator", IsTestSession = true
            });
            Invoice invalidReasonInvoice = CreateIssuedSale("REVERSAL-INVALID-REASON");
            bool invalidReasonRejected = false;
            try { IssuedInvoiceReversalService.ReturnToDraft(invalidReasonInvoice.Uid, "نامعتبر\nدلیل"); }
            catch (ArgumentException) { invalidReasonRejected = true; }
            Assert(invalidReasonRejected && Database.LoadInvoiceByUid(invalidReasonInvoice.Uid).Status == "صادرشده" &&
                   CountInvoiceHistory(invalidReasonInvoice.Uid, "RETURN_TO_DRAFT") == 0,
                "A control character in the required correction reason was accepted or changed the invoice.");

            Invoice intentOnlyInvoice = CreateIssuedSale("REVERSAL-PRINT-INTENT");
            Database.RecordInvoicePrintAttempt(intentOnlyInvoice.Uid);
            AssertRejectedWithoutReturn(intentOnlyInvoice,
                "A confirmed print-dialog intent without a completed queue write was allowed to return to draft.", "ارسال‌شده برای چاپ");

            Invoice printedInvoice = CreateIssuedSale("REVERSAL-PRINTED");
            Database.RecordInvoicePrintAttempt(printedInvoice.Uid);
            Database.RecordInvoicePrintSubmission(printedInvoice.Uid);
            bool printedRejected = false;
            try { IssuedInvoiceReversalService.ReturnToDraft(printedInvoice.Uid, "دلیل آزمون چاپ"); }
            catch (InvalidOperationException) { printedRejected = true; }
            Invoice printedAfterAttempt = Database.LoadInvoiceByUid(printedInvoice.Uid);
            Assert(printedRejected && printedAfterAttempt != null && printedAfterAttempt.Status == "ارسال‌شده برای چاپ" &&
                   CountInvoiceHistory(printedInvoice.Uid, "PRINT_SUBMIT_ATTEMPT") == 1 &&
                   CountInvoiceHistory(printedInvoice.Uid, "PRINT_SUBMITTED") == 1 &&
                   CountInvoiceHistory(printedInvoice.Uid, "RETURN_TO_DRAFT") == 0,
                "A document already submitted to printing was returned to draft or its pre-queue audit was lost.");
        }

        private static void VerifyPaymentsAndPaymentHistoryAreRejected()
        {
            var pending = new Payment
            {
                Method = "چک", Amount = 20m, ConfirmationState = "pending",
                PaymentDate = null, DueDate = DateTime.Today.AddDays(2), ChequeNumber = "REV-PENDING"
            };
            Invoice pendingInvoice = CreateIssuedPurchase("REVERSAL-PENDING", pending);
            AssertRejectedWithoutReturn(pendingInvoice, "A pending cheque/payment was removed or ignored during reversal.");

            var confirmed = new Payment
            {
                Method = "نقدی", Amount = 20m, ConfirmationState = "confirmed", PaymentDate = DateTime.Today
            };
            Invoice confirmedInvoice = CreateIssuedPurchase("REVERSAL-CONFIRMED", confirmed);
            AssertRejectedWithoutReturn(confirmedInvoice, "A confirmed payment was removed or ignored during reversal.");

            Invoice changedInvoice = CreateIssuedPurchase("REVERSAL-REMOVED-PAYMENT");
            changedInvoice.Payments.Add(new Payment
            {
                Method = "نقدی", Amount = 10m, ConfirmationState = "confirmed", PaymentDate = DateTime.Today
            });
            Database.SaveInvoice(changedInvoice);
            changedInvoice.Payments.Clear();
            Database.SaveInvoice(changedInvoice);
            Assert(Database.LoadInvoiceByUid(changedInvoice.Uid).Payments.Count == 0,
                "The payment-history fixture did not remove its current payment row.");
            AssertRejectedWithoutReturn(changedInvoice,
                "A payment that had been added and removed from an issued invoice left no reversal guard.");
        }

        private static void VerifyActiveAndHistoricalBankAllocationsAreRejected()
        {
            const string customerCode = "REVERSAL-BANK-ACCOUNT";
            AddCustomer(customerCode);
            BankTransaction bank = CreateBankTransaction(customerCode, "REV-BANK-ACTIVE", 100m);

            Invoice activeDraft = CreateDraftPurchaseWithoutLines("REVERSAL-BANK-ACTIVE", customerCode);
            BankTransactionLedgerService.Allocate(bank.TransactionId, activeDraft.Uid, 20m);
            Invoice activeIssued = Database.LoadInvoiceByUid(activeDraft.Uid);
            activeIssued.Status = "صادرشده";
            Database.SaveInvoice(activeIssued);
            AssertRejectedWithoutReturn(activeIssued, "An active bank allocation was not protected from reversal.");

            Invoice historicalDraft = CreateDraftPurchaseWithoutLines("REVERSAL-BANK-HISTORY", customerCode);
            BankTransactionLedgerService.Allocate(bank.TransactionId, historicalDraft.Uid, 15m);
            long allocationId;
            using (var connection = Database.Open())
            using (var command = connection.CreateCommand())
            {
                command.CommandText = "SELECT Id FROM BankTransactionAllocations WHERE InvoiceUid=@uid AND IsLinked=1";
                command.Parameters.AddWithValue("@uid", historicalDraft.Uid);
                allocationId = Convert.ToInt64(command.ExecuteScalar());
            }
            BankTransactionLedgerService.Unlink(allocationId, historicalDraft.Uid);
            Invoice historicalIssued = Database.LoadInvoiceByUid(historicalDraft.Uid);
            Assert(historicalIssued.BankTransactionAllocations.Count == 0,
                "The unlinked bank-allocation fixture still appears as active.");
            historicalIssued.Status = "صادرشده";
            Database.SaveInvoice(historicalIssued);
            AssertRejectedWithoutReturn(historicalIssued,
                "An unlinked historical bank allocation was not protected from reversal.");

            Invoice auditOnlyIssued = CreateIssuedSale("REVERSAL-BANK-AUDIT-ONLY");
            using (var connection = Database.Open())
            using (var command = connection.CreateCommand())
            {
                command.CommandText = @"INSERT INTO OperationEvents
(CreatedAt,EventType,Module,ReferenceType,ReferenceID,Actor,Description,BeforeHash,AfterHash,Warning)
VALUES(@now,'BANK_ALLOCATION_UNLINK','bank-ledger','BankTransactionAllocation','REVERSAL-BANK-AUDIT-ONLY','smoke',@description,NULL,NULL,'')";
                command.Parameters.AddWithValue("@now", DateTime.UtcNow.ToString("o", System.Globalization.CultureInfo.InvariantCulture));
                command.Parameters.AddWithValue("@description", "لغو پیوند مبلغ تاریخی از فاکتور " + auditOnlyIssued.Uid);
                command.ExecuteNonQuery();
            }
            AssertRejectedWithoutReturn(auditOnlyIssued,
                "A bank allocation audit event without a current allocation row was not protected from reversal.");
        }

        private static void VerifyActiveAndHistoricalWeighbridgeLinksAreRejected()
        {
            Invoice linked = CreateIssuedSale("REVERSAL-WEIGHBRIDGE-LINK");
            const string recordId = "REVERSAL-WB-LINKED";
            string now = DateTime.UtcNow.ToString("o", System.Globalization.CultureInfo.InvariantCulture);
            using (var connection = Database.Open())
            using (var command = connection.CreateCommand())
            {
                command.CommandText = @"INSERT INTO WeighbridgeRows
(RecordID,EventDateFA,EventTime,OperationDisplay,AccountCode,AccountDisplay,ProductDisplay,
 BasketCountExact,GrossWeightExact,PayloadJson,PayloadHash,WorkflowStatus,InvoiceUid,CreatedAt,UpdatedAt)
VALUES(@record,'1405/09/22','12:00:01','خروج','','','محصول آزمون','0','10','{}','fixture-hash','تأییدشده/فاکتورشده',@uid,@now,@now);
UPDATE InvoiceLines SET WeighbridgeRecordId=@record WHERE InvoiceUid=@uid AND SortOrder=0;";
                command.Parameters.AddWithValue("@record", recordId);
                command.Parameters.AddWithValue("@uid", linked.Uid);
                command.Parameters.AddWithValue("@now", now);
                command.ExecuteNonQuery();
            }
            AssertRejectedWithoutReturn(linked, "An active invoice-line/weighbridge link was not protected from reversal.");

            Invoice historical = CreateIssuedSale("REVERSAL-WEIGHBRIDGE-HISTORY");
            using (var connection = Database.Open())
            using (var command = connection.CreateCommand())
            {
                command.CommandText = @"INSERT INTO OperationEvents
(CreatedAt,EventType,Module,ReferenceType,ReferenceID,Actor,Description,BeforeHash,AfterHash,Warning)
VALUES(@now,'WEIGH_INVOICE_UNLINK','Weighbridge','WeighbridgeRow','REVERSAL-WB-HISTORY','smoke',@description,NULL,NULL,'')";
                command.Parameters.AddWithValue("@now", now);
                command.Parameters.AddWithValue("@description", "لغو پیوند ردیف باسکول از پیش‌نویس فاکتور " + historical.InvoiceNumber);
                command.ExecuteNonQuery();
            }
            AssertRejectedWithoutReturn(historical,
                "A legacy weighbridge-link history event without a current row was not protected from reversal.");

            var renamedAfterLegacyLink = new Invoice
            {
                InvoiceNumber = "REVERSAL-WEIGHBRIDGE-OLD-NUMBER",
                CustomerName = "حساب آزمایشی",
                Status = "پیش‌نویس",
                ManualNetAmount = 500m,
                Options = new InvoiceOptions { Kind = "sale" }
            };
            renamedAfterLegacyLink.Lines.Add(new InvoiceLine { ProductName = "محصول آزمون", GrossWeight = 10m, Price = 10m });
            Database.SaveInvoice(renamedAfterLegacyLink);
            using (var connection = Database.Open())
            using (var command = connection.CreateCommand())
            {
                command.CommandText = @"INSERT INTO OperationEvents
(CreatedAt,EventType,Module,ReferenceType,ReferenceID,Actor,Description,BeforeHash,AfterHash,Warning)
VALUES(@now,'WEIGH_INVOICE_UNLINK','Weighbridge','WeighbridgeRow','REVERSAL-WB-OLD-NUMBER','smoke',@description,NULL,NULL,'')";
                command.Parameters.AddWithValue("@now", now);
                command.Parameters.AddWithValue("@description", "لغو پیوند ردیف باسکول از پیش‌نویس فاکتور " + renamedAfterLegacyLink.InvoiceNumber);
                command.ExecuteNonQuery();
            }
            renamedAfterLegacyLink.InvoiceNumber = "REVERSAL-WEIGHBRIDGE-NEW-NUMBER";
            Database.SaveInvoice(renamedAfterLegacyLink);
            renamedAfterLegacyLink.Status = "صادرشده";
            Database.SaveInvoice(renamedAfterLegacyLink);
            Assert(CountInvoiceHistory(renamedAfterLegacyLink.Uid, "WEIGHBRIDGE_HISTORY_REFERENCE") == 1,
                "Renaming an invoice after a legacy weighbridge event did not preserve a UID-scoped guard.");
            AssertRejectedWithoutReturn(renamedAfterLegacyLink,
                "A legacy weighbridge event was lost from the reversal guard after the invoice number changed.");
        }

        private static void VerifyExternalImportReferenceIsRejected()
        {
            Invoice imported = CreateIssuedSale("REVERSAL-IMPORT-KEY");
            using (var connection = Database.Open())
            using (var command = connection.CreateCommand())
            {
                command.CommandText = @"INSERT INTO FinancialImportKeys(ExternalKey,PayloadHash,InvoiceUid,Kind,CreatedAt)
VALUES('REVERSAL-EXTERNAL-KEY','fixture-hash',@uid,'PurchaseInvoices',@now)";
                command.Parameters.AddWithValue("@uid", imported.Uid);
                command.Parameters.AddWithValue("@now", DateTime.UtcNow.ToString("o", System.Globalization.CultureInfo.InvariantCulture));
                command.ExecuteNonQuery();
            }
            AssertRejectedWithoutReturn(imported,
                "An invoice with an external import idempotency key was returned to draft.");
        }

        private static void VerifyBackupFailureLeavesInvoiceUntouched()
        {
            Invoice issued = CreateIssuedSale("REVERSAL-BACKUP-FAILURE");
            string backupDirectory = DatabaseBackupService.BackupDirectory;
            string movedBackupDirectory = backupDirectory + "-blocked-fixture";
            Directory.Move(backupDirectory, movedBackupDirectory);
            File.WriteAllText(backupDirectory, "backup creation failure fixture");
            try
            {
                bool failed = false;
                try { IssuedInvoiceReversalService.ReturnToDraft(issued.Uid, "دلیل آزمون شکست پشتیبان"); }
                catch (Exception) { failed = true; }
                Invoice after = Database.LoadInvoiceByUid(issued.Uid);
                Assert(failed && after != null && after.Status == "صادرشده" &&
                       CountInvoiceHistory(issued.Uid, "RETURN_TO_DRAFT") == 0,
                    "A backup failure did not leave invoice state and audit history untouched.");
            }
            finally
            {
                if (File.Exists(backupDirectory)) File.Delete(backupDirectory);
                if (Directory.Exists(movedBackupDirectory)) Directory.Move(movedBackupDirectory, backupDirectory);
            }
        }

        private static void VerifyAuditFailureRollsBackStatusAndHistory()
        {
            Invoice issued = CreateIssuedSale("REVERSAL-AUDIT-ROLLBACK");
            using (var connection = Database.Open())
            using (var command = connection.CreateCommand())
            {
                command.CommandText = @"CREATE TRIGGER TR_ReversalSmoke_AuditFail
BEFORE INSERT ON LocalUserAudit
WHEN NEW.EventType='INVOICE_RETURN_TO_DRAFT'
BEGIN
    SELECT RAISE(ABORT,'invoice reversal audit rollback fixture');
END";
                command.ExecuteNonQuery();
            }

            try
            {
                bool failed = false;
                try { IssuedInvoiceReversalService.ReturnToDraft(issued.Uid, "دلیل آزمون بازگشت تراکنش"); }
                catch (Exception) { failed = true; }
                Invoice after = Database.LoadInvoiceByUid(issued.Uid);
                Assert(failed && after != null && after.Status == "صادرشده" &&
                       CountInvoiceHistory(issued.Uid, "RETURN_TO_DRAFT") == 0 &&
                       CountLocalAudit("INVOICE_RETURN_TO_DRAFT", issued.Uid) == 0,
                    "A failure writing the second audit record did not roll back the invoice status and first audit record.");
            }
            finally
            {
                using (var connection = Database.Open())
                using (var command = connection.CreateCommand())
                {
                    command.CommandText = "DROP TRIGGER IF EXISTS TR_ReversalSmoke_AuditFail";
                    command.ExecuteNonQuery();
                }
            }
        }

        private static Invoice CreateIssuedSale(string number)
        {
            var invoice = new Invoice
            {
                InvoiceNumber = number,
                CustomerName = "حساب آزمایشی",
                Status = "صادرشده",
                ManualNetAmount = 500m,
                Options = new InvoiceOptions { Kind = "sale" }
            };
            invoice.Lines.Add(new InvoiceLine { ProductName = "محصول آزمون", GrossWeight = 10m, Price = 10m });
            Database.SaveInvoice(invoice);
            return invoice;
        }

        private static Invoice CreateIssuedPurchase(string number, Payment payment = null)
        {
            var invoice = new Invoice
            {
                InvoiceNumber = number,
                CustomerName = "حساب آزمایشی",
                Status = "صادرشده",
                Options = new InvoiceOptions { Kind = "purchase" }
            };
            invoice.Lines.Add(new InvoiceLine { ProductName = "محصول آزمون", GrossWeight = 10m, Price = 10m });
            if (payment != null) invoice.Payments.Add(payment);
            Database.SaveInvoice(invoice);
            return invoice;
        }

        private static Invoice CreateDraftPurchaseWithoutLines(string number, string customerCode)
        {
            var invoice = new Invoice
            {
                InvoiceNumber = number,
                CustomerName = "حساب آزمون بانک",
                CustomerCode = customerCode,
                Status = "پیش‌نویس",
                Options = new InvoiceOptions { Kind = "purchase" }
            };
            Database.SaveInvoice(invoice);
            return invoice;
        }

        private static BankTransaction CreateBankTransaction(string customerCode, string reference, decimal amount)
        {
            var transaction = new BankTransaction
            {
                CustomerCode = customerCode,
                TransactionDate = DateTime.Today,
                Direction = "debit",
                Amount = amount,
                Currency = "تومان",
                Reference = reference,
                Description = "تراکنش آزمایشی برای ممیزی بازگشت فاکتور",
                ConfirmationState = "confirmed"
            };
            BankTransactionLedgerService.Save(transaction);
            return transaction;
        }

        private static void AddCustomer(string code)
        {
            using (var connection = Database.Open())
            using (var command = connection.CreateCommand())
            {
                command.CommandText = "INSERT INTO Customers(Code,Name,Phone,PartyRole) VALUES(@code,'حساب آزمون بانک','','هر دو')";
                command.Parameters.AddWithValue("@code", code);
                command.ExecuteNonQuery();
            }
        }

        private static void AssertRejectedWithoutReturn(Invoice invoice, string failureMessage,
            string expectedStatus = "صادرشده")
        {
            bool rejected = false;
            try { IssuedInvoiceReversalService.ReturnToDraft(invoice.Uid, "دلیل آزمون رد ایمن"); }
            catch (InvalidOperationException) { rejected = true; }
            Invoice after = Database.LoadInvoiceByUid(invoice.Uid);
            Assert(rejected && after != null && string.Equals(after.Status, expectedStatus, StringComparison.Ordinal) &&
                   CountInvoiceHistory(invoice.Uid, "RETURN_TO_DRAFT") == 0,
                failureMessage);
        }

        private static int CountInvoiceHistory(string invoiceUid, string eventType)
        {
            using (var connection = Database.Open())
            using (var command = connection.CreateCommand())
            {
                command.CommandText = "SELECT COUNT(*) FROM InvoiceHistory WHERE InvoiceUid=@uid AND Event=@event";
                command.Parameters.AddWithValue("@uid", invoiceUid);
                command.Parameters.AddWithValue("@event", eventType);
                return Convert.ToInt32(command.ExecuteScalar());
            }
        }

        private static int CountLocalAudit(string eventType, string invoiceUid)
        {
            using (var connection = Database.Open())
            using (var command = connection.CreateCommand())
            {
                command.CommandText = @"SELECT COUNT(*) FROM LocalUserAudit
WHERE EventType=@event AND instr(Details,'InvoiceUid='||@uid)>0";
                command.Parameters.AddWithValue("@event", eventType);
                command.Parameters.AddWithValue("@uid", invoiceUid);
                return Convert.ToInt32(command.ExecuteScalar());
            }
        }
    }
}
