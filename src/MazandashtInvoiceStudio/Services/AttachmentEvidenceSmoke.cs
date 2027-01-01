using System;
using System.Collections.Generic;
using System.Data.SQLite;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using MazandashtInvoiceStudio.Core;
using MazandashtInvoiceStudio.Models;

namespace MazandashtInvoiceStudio.Services
{
    internal static class AttachmentEvidenceSmoke
    {
        private static void Assert(bool condition, string message)
        {
            if (!condition) throw new InvalidOperationException(message);
        }

        internal static void Run()
        {
            string originalDirectory = Environment.GetEnvironmentVariable("MAZAN_INVOICE_DATA_DIR");
            string originalSkipCatalog = Environment.GetEnvironmentVariable("MAZAN_INVOICE_SKIP_DEFAULT_CATALOG");
            string testDirectory = Path.Combine(Path.GetTempPath(), "Mazan-Local-Evidence-Smoke-" + Guid.NewGuid().ToString("N"));
            Directory.CreateDirectory(testDirectory);
            try
            {
                Environment.SetEnvironmentVariable("MAZAN_INVOICE_DATA_DIR", testDirectory);
                Environment.SetEnvironmentVariable("MAZAN_INVOICE_SKIP_DEFAULT_CATALOG", "1");
                Database.Initialize();
                VerifyV14RollbackAndIdempotence(testDirectory);
                Assert(SchemaVersion() == Database.CurrentSchemaVersion, "The isolated evidence smoke database did not reach the current schema.");

                const string customerCode = "EVIDENCE-SMOKE-001";
                const string customerName = "طرف حساب آزمون پیوست";
                using (var connection = Database.Open())
                using (var command = connection.CreateCommand())
                {
                    command.CommandText = "INSERT INTO Customers(Code,Name,Phone,PartyRole) VALUES(@code,@name,'','هر دو')";
                    command.Parameters.AddWithValue("@code", customerCode);
                    command.Parameters.AddWithValue("@name", customerName);
                    command.ExecuteNonQuery();
                }

                var invoice = new Invoice
                {
                    InvoiceNumber = "EVIDENCE-SMOKE-INV",
                    CustomerCode = customerCode,
                    CustomerName = customerName,
                    Status = "پیش‌نویس",
                    ManualNetAmount = 10000m,
                    Options = new InvoiceOptions { Kind = "sale" }
                };
                invoice.Lines.Add(new InvoiceLine { ProductName = "پرتقال آزمون", BasketName = "سبد", BasketCount = 10, GrossWeight = 100m, Price = 100m });
                invoice.Payments.Add(new Payment { Method = "انتقال بانکی", Amount = 50m, PaymentDate = DateTime.Today, TrackingCode = "EVIDENCE-TRACK" });
                Database.SaveInvoice(invoice);
                string paymentKey = invoice.Payments[0].EvidenceKey;
                byte[] image = OnePixelPng();

                string receiptBackup = EvidenceAttachmentService.SaveReceiptImage(EvidenceOwnerType.Payment, paymentKey, "receipt.png", image);
                Assert(File.Exists(receiptBackup), "Payment receipt upload did not create its required pre-write backup.");
                Invoice loaded = Database.LoadInvoiceByUid(invoice.Uid);
                Assert(loaded.Payments.Count == 1 && loaded.Payments[0].EvidenceKey == paymentKey && loaded.Payments[0].HasReceiptEvidence,
                    "Invoice-owned payment evidence did not persist independently under its stable key.");
                Database.SaveInvoice(loaded);
                loaded = Database.LoadInvoiceByUid(invoice.Uid);
                Assert(loaded.Payments[0].HasReceiptEvidence && loaded.Payments[0].EvidenceKey == paymentKey,
                    "Saving invoice-owned Payments discarded their linked receipt image.");
                loaded.Status = "صادرشده";
                Database.SaveInvoice(loaded);
                var settlement = PaymentSettlementService.Load(invoice.Uid);
                PaymentSettlementService.Save(settlement);
                loaded = Database.LoadInvoiceByUid(invoice.Uid);
                Assert(loaded.Payments[0].HasReceiptEvidence && loaded.Payments[0].EvidenceKey == paymentKey,
                    "Settlement save/delete-and-reinsert did not preserve the payment evidence key.");
                var removablePayment = new Payment { Method = "نقدی", Amount = 10m, PaymentDate = DateTime.Today };
                loaded.Payments.Add(removablePayment);
                Database.SaveInvoice(loaded);
                string removableKey = removablePayment.EvidenceKey;
                EvidenceAttachmentService.SaveReceiptImage(EvidenceOwnerType.Payment, removableKey, "removable.png", image);
                loaded = Database.LoadInvoiceByUid(invoice.Uid);
                loaded.Payments.Remove(loaded.Payments.Single(payment => payment.EvidenceKey == removableKey));
                Database.SaveInvoice(loaded);
                Assert(EvidenceAttachmentService.GetAttachment(EvidenceOwnerType.Payment, removableKey, EvidenceAttachmentKind.Receipt) == null,
                    "Removing an invoice-owned payment left its receipt image orphaned.");

                var bankTransaction = new BankTransaction
                {
                    CustomerCode = customerCode,
                    CustomerName = customerName,
                    TransactionDate = DateTime.Today,
                    Direction = "credit",
                    Amount = 50m,
                    Currency = "تومان",
                    Bank = "بانک آزمون",
                    Reference = "EVIDENCE-BANK-REF",
                    ConfirmationState = "confirmed"
                };
                BankTransactionLedgerService.Save(bankTransaction);
                EvidenceAttachmentService.SaveReceiptImage(EvidenceOwnerType.BankTransaction, bankTransaction.TransactionId, "deposit.png", image);
                Assert(BankTransactionLedgerService.LoadAll().Single(row => row.TransactionId == bankTransaction.TransactionId).HasReceiptEvidence,
                    "Independent bank transaction receipt evidence did not load.");
                BankTransactionLedgerService.Delete(bankTransaction.TransactionId);
                Assert(EvidenceAttachmentService.GetAttachment(EvidenceOwnerType.BankTransaction, bankTransaction.TransactionId, EvidenceAttachmentKind.Receipt) == null,
                    "Deleting an unallocated bank transaction left its receipt image orphaned.");

                string recordId = "EVIDENCE-WEIGHBRIDGE-001";
                var emptyPayload = new Dictionary<string, string>(StringComparer.Ordinal);
                using (var connection = Database.Open())
                using (var command = connection.CreateCommand())
                {
                    command.CommandText = @"INSERT INTO WeighbridgeRows
(RecordID,EventDateFA,EventTime,OperationDisplay,AccountCode,AccountDisplay,ProductDisplay,BasketCountExact,GrossWeightExact,PayloadJson,PayloadHash,WorkflowStatus,InvoiceUid,CreatedAt,UpdatedAt)
VALUES(@id,'1405/01/01','10:00:00','فروش',@code,@name,'پرتقال آزمون','10','100',@payload,@hash,'محاسبه نشده',NULL,@now,@now)";
                    command.Parameters.AddWithValue("@id", recordId);
                    command.Parameters.AddWithValue("@code", customerCode);
                    command.Parameters.AddWithValue("@name", customerName);
                    command.Parameters.AddWithValue("@payload", WeighbridgeImportService.SerializePayload(emptyPayload));
                    command.Parameters.AddWithValue("@hash", WeighbridgeImportService.HashPayload(emptyPayload));
                    command.Parameters.AddWithValue("@now", DateTime.UtcNow.ToString("o", CultureInfo.InvariantCulture));
                    command.ExecuteNonQuery();
                }

                WeighbridgeSettlementSession noPhoto = EvidenceAttachmentService.LoadSettlement(recordId);
                var firstLine = new WeighbridgeSettlementLine
                {
                    Grade = "پرتقال آزمون",
                    Packaging = "سبد",
                    Quantity = 10m,
                    WeightKg = 80m,
                    Price = 100m,
                    RawOcrText = "ورود دستی"
                };
                string weighbridgeBackup = EvidenceAttachmentService.SaveSettlement(noPhoto, new[] { firstLine }, false, "", null, false);
                Assert(File.Exists(weighbridgeBackup), "Saving manually entered settlement rows without a photo failed.");
                WeighbridgeSettlementSession stale = EvidenceAttachmentService.LoadSettlement(recordId);
                WeighbridgeSettlementSession current = EvidenceAttachmentService.LoadSettlement(recordId);
                current.Lines[0].WeightKg = 81m;
                EvidenceAttachmentService.SaveSettlement(current, current.Lines, false, "", null, false);
                bool staleRejected = false;
                try { EvidenceAttachmentService.SaveSettlement(stale, stale.Lines, false, "", null, false); }
                catch (InvalidOperationException) { staleRejected = true; }
                Assert(staleRejected, "A stale settlement editor overwrote newer rows.");

                current = EvidenceAttachmentService.LoadSettlement(recordId);
                EvidenceAttachmentService.SaveSettlement(current, current.Lines, true, "settlement.png", image, false);
                WeighbridgeSettlementSession saved = EvidenceAttachmentService.LoadSettlement(recordId);
                Assert(saved.Image != null && saved.Image.ImageData.SequenceEqual(image) && saved.Lines.Count == 1 && saved.Lines[0].WeightKg == 81m,
                    "Historical outbound row photo or reviewed settlement row did not round-trip.");
                Assert(!saved.Comparison.HasInvoicePriceCapacity && saved.Comparison.FallbackCapacityKg == 100m,
                    "An unlinked historical weighbridge row did not expose its total-weight fallback capacity.");

                var linkedInvoice = new Invoice
                {
                    InvoiceNumber = "EVIDENCE-SMOKE-CAPACITY",
                    CustomerCode = customerCode,
                    CustomerName = customerName,
                    Status = "صادرشده",
                    ManualNetAmount = 10000m,
                    Options = new InvoiceOptions { Kind = "sale" }
                };
                linkedInvoice.Lines.Add(new InvoiceLine { ProductName = "پرتقال آزمون", BasketName = "سبد", BasketCount = 10, GrossWeight = 100m, Price = 100m });
                Database.SaveInvoice(linkedInvoice);
                string linkedRecordId = "EVIDENCE-WEIGHBRIDGE-LINKED";
                using (var connection = Database.Open())
                using (var command = connection.CreateCommand())
                {
                    command.CommandText = @"INSERT INTO WeighbridgeRows
(RecordID,EventDateFA,EventTime,OperationDisplay,AccountCode,AccountDisplay,ProductDisplay,BasketCountExact,GrossWeightExact,PayloadJson,PayloadHash,WorkflowStatus,InvoiceUid,CreatedAt,UpdatedAt)
VALUES(@id,'1405/01/02','11:00:00','فروش',@code,@name,'پرتقال آزمون','10','100',@payload,@hash,'تأییدشده/فاکتورشده',@invoice,@now,@now)";
                    command.Parameters.AddWithValue("@id", linkedRecordId);
                    command.Parameters.AddWithValue("@code", customerCode);
                    command.Parameters.AddWithValue("@name", customerName);
                    command.Parameters.AddWithValue("@payload", WeighbridgeImportService.SerializePayload(emptyPayload));
                    command.Parameters.AddWithValue("@hash", WeighbridgeImportService.HashPayload(emptyPayload));
                    command.Parameters.AddWithValue("@invoice", linkedInvoice.Uid);
                    command.Parameters.AddWithValue("@now", DateTime.UtcNow.ToString("o", CultureInfo.InvariantCulture));
                    command.ExecuteNonQuery();
                }
                WeighbridgeSettlementSession linked = EvidenceAttachmentService.LoadSettlement(linkedRecordId);
                Assert(linked.Comparison.HasInvoicePriceCapacity && linked.Comparison.InvoiceWeightKg == 100m,
                    "Linked invoice rows were not loaded as settlement comparison capacity.");
                var higherPriceRows = new[]
                {
                    new WeighbridgeSettlementLine { Grade = "پرتقال آزمون", Packaging = "سبد", Quantity = 10m, WeightKg = 100m, Price = 150m, RawOcrText = "قیمت بالاتر" }
                };
                EvidenceAttachmentService.SaveSettlement(linked, higherPriceRows, false, "", null, false);
                linked = EvidenceAttachmentService.LoadSettlement(linkedRecordId);
                Assert(!linked.Comparison.HasPriceBoundaryExcess && linked.Comparison.PriceBoundaries.Last().AssignedAtOrBelowKg == 100m,
                    "Higher-priced assignment within cumulative invoice capacity was incorrectly flagged.");
                WeighbridgeSettlementSession staleInvoiceCapacity = EvidenceAttachmentService.LoadSettlement(linkedRecordId);
                using (var connection = Database.Open())
                using (var command = connection.CreateCommand())
                {
                    command.CommandText = @"UPDATE InvoiceLines SET Price=90,PriceExact='90' WHERE InvoiceUid=@uid;
UPDATE Invoices SET UpdatedAt=@now WHERE Uid=@uid";
                    command.Parameters.AddWithValue("@uid", linkedInvoice.Uid);
                    command.Parameters.AddWithValue("@now", DateTime.UtcNow.AddSeconds(1).ToString("o", CultureInfo.InvariantCulture));
                    command.ExecuteNonQuery();
                }
                bool staleCapacityRejected = false;
                try { EvidenceAttachmentService.SaveSettlement(staleInvoiceCapacity, staleInvoiceCapacity.Lines, false, "", null, false); }
                catch (InvalidOperationException) { staleCapacityRejected = true; }
                Assert(staleCapacityRejected, "A stale settlement editor ignored changes to its linked invoice capacity.");

                EvidenceAttachmentService.RemoveReceiptImage(EvidenceOwnerType.Payment, paymentKey);
                loaded = Database.LoadInvoiceByUid(invoice.Uid);
                Assert(loaded.Payments.Count == 1 && !loaded.Payments[0].HasReceiptEvidence,
                    "Removing optional payment evidence changed or removed the invoice-owned payment row.");
                File.WriteAllText(Path.Combine(Database.DataDirectory, "attachment-evidence-smoke.log"),
                    "PASS local SQLite image BLOBs, stable invoice payment keys across invoice and settlement saves, separate bank receipt owner, optional manual settlement rows, historical outbound image, stale settlement guard, indexed comparison inputs, and v14 rollback/idempotence");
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

        private static void VerifyV14RollbackAndIdempotence(string sourceDirectory)
        {
            string sourceBackup = DatabaseBackupService.CreateBackup();
            string fixture = Path.Combine(sourceDirectory, "v13-rollback-fixture");
            Directory.CreateDirectory(fixture);
            File.Copy(sourceBackup, Path.Combine(fixture, "invoices.db"));
            string original = Environment.GetEnvironmentVariable("MAZAN_INVOICE_DATA_DIR");
            try
            {
                Environment.SetEnvironmentVariable("MAZAN_INVOICE_DATA_DIR", fixture);
                using (var connection = Database.Open())
                using (var command = connection.CreateCommand())
                {
                    command.CommandText = @"DROP TABLE WeighbridgeSettlementLines;
DROP TABLE EvidenceAttachments;
DROP TABLE IF EXISTS RegisterColumnAliases;
DROP TABLE IF EXISTS RegisterColumns;
DROP INDEX UX_Payments_EvidenceKey;
ALTER TABLE Payments DROP COLUMN EvidenceKey;
DELETE FROM SchemaMigrations WHERE Version>=14;
CREATE TRIGGER FailEvidenceV14 BEFORE INSERT ON SchemaMigrations WHEN NEW.Version=14
BEGIN SELECT RAISE(ABORT,'synthetic local evidence migration rollback'); END";
                    command.ExecuteNonQuery();
                }
                bool rolledBack = false;
                try { AttachmentUpgrade.Migrate(); }
                catch (Exception) { rolledBack = true; }
                Assert(rolledBack, "Synthetic v14 rollback fixture unexpectedly succeeded.");
                using (var connection = Database.Open())
                using (var command = connection.CreateCommand())
                {
                    command.CommandText = "SELECT COALESCE(MAX(Version),0) FROM SchemaMigrations";
                    Assert(Convert.ToInt32(command.ExecuteScalar(), CultureInfo.InvariantCulture) == 13,
                        "Failed v14 migration advanced the schema marker.");
                    command.CommandText = "SELECT COUNT(*) FROM sqlite_master WHERE type='table' AND name IN ('EvidenceAttachments','WeighbridgeSettlementLines')";
                    Assert(Convert.ToInt32(command.ExecuteScalar(), CultureInfo.InvariantCulture) == 0,
                        "Failed v14 migration left partial evidence tables.");
                    command.CommandText = "PRAGMA table_info(Payments)";
                    bool hasEvidenceKey = false;
                    using (var reader = command.ExecuteReader())
                        while (reader.Read()) hasEvidenceKey |= string.Equals(Convert.ToString(reader["name"], CultureInfo.InvariantCulture), "EvidenceKey", StringComparison.OrdinalIgnoreCase);
                    Assert(!hasEvidenceKey, "Failed v14 migration left its payment-key column behind.");
                    command.CommandText = "DROP TRIGGER FailEvidenceV14";
                    command.ExecuteNonQuery();
                }
                AttachmentUpgrade.Migrate();
                AttachmentUpgrade.Migrate();
                using (var connection = Database.Open())
                using (var command = connection.CreateCommand())
                {
                    command.CommandText = "SELECT COALESCE(MAX(Version),0) FROM SchemaMigrations";
                    Assert(Convert.ToInt32(command.ExecuteScalar(), CultureInfo.InvariantCulture) == 14,
                        "v14 evidence migration did not recover and remain idempotent.");
                }
            }
            finally { Environment.SetEnvironmentVariable("MAZAN_INVOICE_DATA_DIR", original); }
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

        private static byte[] OnePixelPng()
        {
            BitmapSource source = BitmapSource.Create(1, 1, 96, 96, PixelFormats.Bgra32, null, new byte[] { 30, 90, 40, 255 }, 4);
            source.Freeze();
            using (var stream = new MemoryStream())
            {
                var encoder = new PngBitmapEncoder();
                encoder.Frames.Add(BitmapFrame.Create(source));
                encoder.Save(stream);
                return stream.ToArray();
            }
        }
    }
}
