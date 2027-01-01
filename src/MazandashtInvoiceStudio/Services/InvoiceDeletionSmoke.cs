using System;
using System.IO;
using System.Linq;
using ClosedXML.Excel;
using MazandashtInvoiceStudio.Models;

namespace MazandashtInvoiceStudio.Services
{
    internal static class InvoiceDeletionSmoke
    {
        private static void Assert(bool condition, string message)
        {
            if (!condition) throw new InvalidOperationException(message);
        }

        internal static void Run()
        {
            string originalDirectory = Environment.GetEnvironmentVariable("MAZAN_INVOICE_DATA_DIR");
            string testDirectory = Path.Combine(Path.GetTempPath(), "Mazan-Invoice-Delete-Smoke-" + Guid.NewGuid().ToString("N"));
            Directory.CreateDirectory(testDirectory);
            try
            {
                Environment.SetEnvironmentVariable("MAZAN_INVOICE_DATA_DIR", testDirectory);
                Database.Initialize();

                var removable = new Invoice { InvoiceNumber = "DELETE-DRAFT", CustomerName = "حساب آزمون", Status = "پیش‌نویس" };
                removable.Lines.Add(new InvoiceLine { ProductName = "قلم پیش‌نویس", GrossWeight = 10m, Price = 100m });
                Database.SaveInvoice(removable);
                string uid = removable.Uid;
                string backup = Database.DeleteDraftInvoice(uid);
                Assert(File.Exists(backup), "Deleting a draft did not create a recovery backup.");
                Assert(Database.LoadInvoiceByUid(uid) == null, "A safe draft was not deleted.");
                using (var connection = Database.Open())
                using (var command = connection.CreateCommand())
                {
                    command.CommandText = "SELECT COUNT(1) FROM InvoiceHistory WHERE InvoiceUid=@uid AND Event='DELETE_DRAFT'";
                    command.Parameters.AddWithValue("@uid", uid);
                    Assert(Convert.ToInt32(command.ExecuteScalar()) == 1, "Draft deletion did not leave its audit tombstone.");
                }

                string archive = Path.Combine(testDirectory, "archive.xlsx");
                Database.SetSetting("ArchivePath", archive);
                using (var workbook = new XLWorkbook())
                {
                    var sheet = workbook.Worksheets.Add("فاکتورها");
                    sheet.Cell(1, 1).Value = "شناسه یکتا";
                    sheet.Cell(2, 1).Value = uid;
                    sheet.Cell(3, 1).Value = "KEEP-ROW";
                    workbook.SaveAs(archive);
                }
                Assert(ExcelArchive.RemoveInvoice(uid), "An existing archive was not updated after deletion.");
                using (var workbook = new XLWorkbook(archive))
                {
                    var sheet = workbook.Worksheet("فاکتورها");
                    Assert(!sheet.Column(1).CellsUsed().Any(cell => cell.GetString() == uid) &&
                           sheet.Column(1).CellsUsed().Any(cell => cell.GetString() == "KEEP-ROW"),
                        "Archive deletion removed unrelated rows or left the deleted draft behind.");
                }

                var issued = new Invoice { InvoiceNumber = "KEEP-ISSUED", CustomerName = "حساب آزمون", Status = "صادرشده", Options = new InvoiceOptions { Kind = "purchase" } };
                issued.Lines.Add(new InvoiceLine { ProductName = "قلم صادرشده", GrossWeight = 1m, Price = 1m });
                Database.SaveInvoice(issued);
                bool issuedProtected = false;
                try { Database.DeleteDraftInvoice(issued.Uid); }
                catch (InvalidOperationException) { issuedProtected = true; }
                Assert(issuedProtected && Database.LoadInvoiceByUid(issued.Uid) != null, "An issued invoice was deleted.");

                var withPayment = new Invoice { InvoiceNumber = "KEEP-PAYMENT", CustomerName = "حساب آزمون", Status = "پیش‌نویس" };
                withPayment.Lines.Add(new InvoiceLine { ProductName = "قلم دارای پرداخت", GrossWeight = 1m, Price = 1m });
                withPayment.Payments.Add(new Payment { Method = "چک", Amount = 100m, ChequeNumber = "DELETE-PENDING-001", ConfirmationState = "pending", DueDate = DateTime.Today.AddDays(3) });
                Database.SaveInvoice(withPayment);
                bool paymentProtected = false;
                try { Database.DeleteDraftInvoice(withPayment.Uid); }
                catch (InvalidOperationException) { paymentProtected = true; }
                Assert(paymentProtected && Database.LoadInvoiceByUid(withPayment.Uid) != null,
                    "A draft with a payment row or receipt history was deleted.");

                var withAllocation = new Invoice { InvoiceNumber = "KEEP-BANK", CustomerName = "حساب آزمون", CustomerCode = "DELETE-BANK", Status = "پیش‌نویس", Options = new InvoiceOptions { Kind = "purchase" } };
                withAllocation.Lines.Add(new InvoiceLine { ProductName = "قلم دارای تخصیص", GrossWeight = 1m, Price = 1m });
                Database.SaveInvoice(withAllocation);
                string now = DateTime.UtcNow.ToString("o", System.Globalization.CultureInfo.InvariantCulture);
                using (var connection = Database.Open())
                using (var command = connection.CreateCommand())
                {
                    command.CommandText = @"INSERT INTO Customers(Code,Name,Phone,PartyRole) VALUES('DELETE-BANK','حساب آزمون','','هر دو');
INSERT INTO BankTransactions(TransactionId,CustomerCode,CustomerName,TransactionDate,Direction,Amount,AmountExact,Currency,Bank,Reference,Description,ConfirmationState,CreatedAt,UpdatedAt)
VALUES('DELETE-BANK-TX','DELETE-BANK','حساب آزمون','2026-12-13','debit',10,'10','تومان','','DELETE-BANK-REF','','pending',@now,@now);
INSERT INTO BankTransactionAllocations(TransactionId,InvoiceUid,Amount,AmountExact,CreatedAt,UpdatedAt)
VALUES('DELETE-BANK-TX',@uid,10,'10',@now,@now);";
                    command.Parameters.AddWithValue("@uid", withAllocation.Uid);
                    command.Parameters.AddWithValue("@now", now);
                    command.ExecuteNonQuery();
                }
                bool allocationProtected = false;
                try { Database.DeleteDraftInvoice(withAllocation.Uid); }
                catch (InvalidOperationException) { allocationProtected = true; }
                Assert(allocationProtected && Database.LoadInvoiceByUid(withAllocation.Uid) != null,
                    "A draft with a bank allocation was deleted.");

                var withImportKey = new Invoice { InvoiceNumber = "KEEP-IMPORT", CustomerName = "حساب آزمون", Status = "پیش‌نویس" };
                withImportKey.Lines.Add(new InvoiceLine { ProductName = "قلم واردشده", GrossWeight = 1m, Price = 1m });
                Database.SaveInvoice(withImportKey);
                using (var connection = Database.Open())
                using (var command = connection.CreateCommand())
                {
                    command.CommandText = "INSERT INTO FinancialImportKeys(ExternalKey,PayloadHash,InvoiceUid,Kind,CreatedAt) VALUES('DELETE-IMPORT-KEY','fixture-hash',@uid,'PurchaseInvoices',@now)";
                    command.Parameters.AddWithValue("@uid", withImportKey.Uid);
                    command.Parameters.AddWithValue("@now", now);
                    command.ExecuteNonQuery();
                }
                Assert(Database.HasFinancialImportReference(withImportKey.Uid), "The external import idempotency reference was not detected.");
                bool importKeyProtected = false;
                try { Database.DeleteDraftInvoice(withImportKey.Uid); }
                catch (InvalidOperationException) { importKeyProtected = true; }
                Assert(importKeyProtected && Database.LoadInvoiceByUid(withImportKey.Uid) != null,
                    "A draft referenced by the external import idempotency ledger was deleted.");

                var withWeighbridge = new Invoice { InvoiceNumber = "KEEP-WEIGHBRIDGE", CustomerName = "حساب آزمون", CustomerCode = "DELETE-WEIGHBRIDGE", Status = "پیش‌نویس" };
                withWeighbridge.Lines.Add(new InvoiceLine { ProductName = "قلم باسکول", GrossWeight = 1m, Price = 1m });
                Database.SaveInvoice(withWeighbridge);
                using (var connection = Database.Open())
                using (var command = connection.CreateCommand())
                {
                    command.CommandText = @"INSERT INTO WeighbridgeRows(RecordID,EventDateFA,EventTime,OperationDisplay,AccountCode,AccountDisplay,ProductDisplay,BasketCountExact,GrossWeightExact,PayloadJson,PayloadHash,InvoiceUid,CreatedAt,UpdatedAt)
VALUES('DELETE-WB-ROW','1405/09/22','12:00','خروج','DELETE-WEIGHBRIDGE','حساب آزمون','محصول آزمون','1','1','{}','delete-fixture',@uid,@now,@now)";
                    command.Parameters.AddWithValue("@uid", withWeighbridge.Uid);
                    command.Parameters.AddWithValue("@now", now);
                    command.ExecuteNonQuery();
                }
                bool weighbridgeProtected = false;
                try { Database.DeleteDraftInvoice(withWeighbridge.Uid); }
                catch (InvalidOperationException) { weighbridgeProtected = true; }
                Assert(weighbridgeProtected && Database.LoadInvoiceByUid(withWeighbridge.Uid) != null,
                    "A draft still referenced by the weighbridge ledger was deleted.");

                var backupProtected = new Invoice { InvoiceNumber = "KEEP-BACKUP", CustomerName = "حساب آزمون", Status = "پیش‌نویس" };
                backupProtected.Lines.Add(new InvoiceLine { ProductName = "قلم پشتیبان", GrossWeight = 1m, Price = 1m });
                Database.SaveInvoice(backupProtected);
                string backupDirectory = DatabaseBackupService.BackupDirectory;
                string movedBackupDirectory = backupDirectory + "-blocked-fixture";
                Directory.Move(backupDirectory, movedBackupDirectory);
                File.WriteAllText(backupDirectory, "block backup creation");
                try
                {
                    bool backupFailureStoppedDeletion = false;
                    try { Database.DeleteDraftInvoice(backupProtected.Uid); }
                    catch { backupFailureStoppedDeletion = true; }
                    Assert(backupFailureStoppedDeletion && Database.LoadInvoiceByUid(backupProtected.Uid) != null,
                        "A backup failure did not prevent draft deletion.");
                }
                finally
                {
                    File.Delete(backupDirectory);
                    Directory.Move(movedBackupDirectory, backupDirectory);
                }
            }
            finally
            {
                Environment.SetEnvironmentVariable("MAZAN_INVOICE_DATA_DIR", originalDirectory);
                Database.Initialize();
                try { if (Directory.Exists(testDirectory)) Directory.Delete(testDirectory, true); }
                catch { }
            }
        }
    }
}
