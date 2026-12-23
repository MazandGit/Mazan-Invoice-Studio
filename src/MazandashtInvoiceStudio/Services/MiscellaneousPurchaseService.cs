using System;
using System.Collections.Generic;
using System.Data;
using System.Data.SQLite;
using System.Globalization;
using System.Linq;
using MazandashtInvoiceStudio.Core;
using MazandashtInvoiceStudio.Models;

namespace MazandashtInvoiceStudio.Services
{
    /// <summary>Independent single-total purchase documents, their settlements and explicit bank allocations.</summary>
    internal static class MiscellaneousPurchaseService
    {
        internal const string BankDocumentPrefix = "MISC:";

        internal static MiscellaneousPurchaseDocument SaveDocument(MiscellaneousPurchaseDocument document, bool issue)
        {
            UserSecurityService.Demand(AppPermission.EditMiscPurchases);
            if (document == null) throw new ArgumentNullException(nameof(document));
            ValidateDocument(document);

            DatabaseBackupService.CreateBackup();
            string now = DateTime.UtcNow.ToString("o", CultureInfo.InvariantCulture);
            bool isNew = string.IsNullOrWhiteSpace(document.Uid);
            string uid = isNew ? Guid.NewGuid().ToString("N") : document.Uid.Trim();
            string number = document.DocumentNumber ?? "";
            string partyName = "";

            using (var connection = Database.Open())
            using (var transaction = connection.BeginTransaction(IsolationLevel.Serializable))
            {
                if (!string.IsNullOrWhiteSpace(document.CustomerCode))
                {
                    using (var account = connection.CreateCommand())
                    {
                        account.Transaction = transaction;
                        account.CommandText = "SELECT Name,PartyRole FROM Customers WHERE Code=@code";
                        account.Parameters.AddWithValue("@code", document.CustomerCode.Trim());
                        using (var reader = account.ExecuteReader())
                        {
                            if (!reader.Read()) throw new InvalidOperationException("فروشندهٔ انتخاب‌شده در اطلاعات پایه پیدا نشد.");
                            partyName = reader.IsDBNull(0) ? "" : reader.GetString(0);
                            string role = reader.IsDBNull(1) ? "نامشخص" : reader.GetString(1);
                            if (role != "فروشنده" && role != "هر دو")
                                throw new InvalidOperationException("برای خرید متفرقه فقط حسابی با نقش فروشنده یا هر دو طرف قابل انتخاب است.");
                        }
                    }
                }

                if (isNew)
                {
                    number = ReserveDocumentNumber(connection, transaction, document.IssueDate);
                    Execute(connection, transaction, @"INSERT INTO MiscellaneousPurchaseDocuments
(Uid,DocumentNumber,IssueDate,Description,Total,TotalExact,Currency,CustomerCode,CustomerNameSnapshot,Notes,Status,CreatedAt,UpdatedAt)
VALUES(@uid,@number,@date,@description,@total,@exact,@currency,@code,@party,@notes,@status,@now,@now)",
                        ("@uid", uid), ("@number", number), ("@date", DateText(document.IssueDate)),
                        ("@description", document.Description.Trim()), ("@total", document.Total), ("@exact", Exact(document.Total)),
                        ("@currency", document.Currency), ("@code", document.CustomerCode?.Trim() ?? ""),
                        ("@party", partyName), ("@notes", document.Notes?.Trim() ?? ""),
                        ("@status", issue ? "صادرشده" : "پیش‌نویس"), ("@now", now));
                    WriteEvent(connection, transaction, now, issue ? "MISC_PURCHASE_ISSUE" : "MISC_PURCHASE_CREATE",
                        uid, (issue ? "ایجاد و صدور" : "ایجاد پیش‌نویس") + " سند خرید متفرقه «" + number + "»؛ مبلغ=" + Exact(document.Total) + " " + document.Currency);
                }
                else
                {
                    string currentStatus, currentUpdatedAt;
                    using (var current = connection.CreateCommand())
                    {
                        current.Transaction = transaction;
                        current.CommandText = "SELECT Status,UpdatedAt FROM MiscellaneousPurchaseDocuments WHERE Uid=@uid";
                        current.Parameters.AddWithValue("@uid", uid);
                        using (var reader = current.ExecuteReader())
                        {
                            if (!reader.Read()) throw new InvalidOperationException("سند خرید متفرقه دیگر وجود ندارد؛ فهرست را بازخوانی کنید.");
                            currentStatus = reader.GetString(0);
                            currentUpdatedAt = reader.GetString(1);
                        }
                    }
                    if (currentStatus != "پیش‌نویس") throw new InvalidOperationException("سند صادرشده قفل است؛ برای اصلاح سند، پیش‌نویس تازه ثبت کنید.");
                    if (string.IsNullOrWhiteSpace(document.UpdatedAt) || !string.Equals(currentUpdatedAt, document.UpdatedAt, StringComparison.Ordinal))
                        throw new InvalidOperationException("این پیش‌نویس از زمان بارگذاری تغییر کرده است؛ فهرست را بازخوانی کنید تا تغییر همزمان از بین نرود.");
                    number = document.DocumentNumber;
                    int changed = Execute(connection, transaction, @"UPDATE MiscellaneousPurchaseDocuments
SET IssueDate=@date,Description=@description,Total=@total,TotalExact=@exact,Currency=@currency,
    CustomerCode=@code,CustomerNameSnapshot=@party,Notes=@notes,Status=@status,UpdatedAt=@now
WHERE Uid=@uid AND Status='پیش‌نویس' AND UpdatedAt=@expected",
                        ("@date", DateText(document.IssueDate)), ("@description", document.Description.Trim()),
                        ("@total", document.Total), ("@exact", Exact(document.Total)), ("@currency", document.Currency),
                        ("@code", document.CustomerCode?.Trim() ?? ""), ("@party", partyName),
                        ("@notes", document.Notes?.Trim() ?? ""), ("@status", issue ? "صادرشده" : "پیش‌نویس"),
                        ("@now", now), ("@uid", uid), ("@expected", document.UpdatedAt));
                    if (changed != 1) throw new InvalidOperationException("پیش‌نویس همزمان تغییر کرد؛ فهرست را بازخوانی کنید.");
                    WriteEvent(connection, transaction, now, issue ? "MISC_PURCHASE_ISSUE" : "MISC_PURCHASE_EDIT",
                        uid, (issue ? "صدور" : "ویرایش پیش‌نویس") + " سند خرید متفرقه «" + number + "»؛ مبلغ=" + Exact(document.Total) + " " + document.Currency);
                }
                transaction.Commit();
            }

            document.Uid = uid;
            document.DocumentNumber = number;
            document.CustomerNameSnapshot = partyName;
            document.Status = issue ? "صادرشده" : "پیش‌نویس";
            document.UpdatedAt = now;
            return LoadByUid(uid);
        }

        internal static string SavePayments(string documentUid, IEnumerable<MiscellaneousPurchasePayment> source, string expectedUpdatedAt)
        {
            UserSecurityService.Demand(AppPermission.EditMiscPurchases);
            if (string.IsNullOrWhiteSpace(documentUid)) throw new ArgumentException("ابتدا سند خرید متفرقه را ذخیره و صادر کنید.", nameof(documentUid));
            List<MiscellaneousPurchasePayment> payments = (source ?? Enumerable.Empty<MiscellaneousPurchasePayment>()).ToList();
            var evidenceKeys = new HashSet<string>(StringComparer.Ordinal);
            foreach (MiscellaneousPurchasePayment payment in payments)
            {
                if (payment != null && string.IsNullOrWhiteSpace(payment.EvidenceKey))
                    payment.EvidenceKey = Guid.NewGuid().ToString("N");
                ValidatePayment(payment);
                if (!evidenceKeys.Add(payment.EvidenceKey))
                    throw new ArgumentException("هر ردیف پرداخت باید شناسهٔ رسید جداگانه داشته باشد.");
            }

            string backup = DatabaseBackupService.CreateBackup();
            string now = DateTime.UtcNow.ToString("o", CultureInfo.InvariantCulture);
            using (var connection = Database.Open())
            using (var transaction = connection.BeginTransaction(IsolationLevel.Serializable))
            {
                string status, currentUpdatedAt;
                using (var current = connection.CreateCommand())
                {
                    current.Transaction = transaction;
                    current.CommandText = "SELECT Status,UpdatedAt FROM MiscellaneousPurchaseDocuments WHERE Uid=@uid";
                    current.Parameters.AddWithValue("@uid", documentUid);
                    using (var reader = current.ExecuteReader())
                    {
                        if (!reader.Read()) throw new InvalidOperationException("سند خرید متفرقه پیدا نشد؛ فهرست را بازخوانی کنید.");
                        status = reader.GetString(0);
                        currentUpdatedAt = reader.GetString(1);
                    }
                }
                if (status != "صادرشده") throw new InvalidOperationException("پرداخت فقط برای سند خرید متفرقهٔ صادرشده ثبت می‌شود.");
                if (!string.IsNullOrWhiteSpace(expectedUpdatedAt) && !string.Equals(currentUpdatedAt, expectedUpdatedAt, StringComparison.Ordinal))
                    throw new InvalidOperationException("سند از زمان بارگذاری تغییر کرده است؛ ابتدا آن را بازخوانی کنید.");

                var previousEvidenceKeys = new HashSet<string>(StringComparer.Ordinal);
                using (var existing = connection.CreateCommand())
                {
                    existing.Transaction = transaction;
                    existing.CommandText = "SELECT EvidenceKey FROM MiscellaneousPurchasePayments WHERE DocumentUid=@uid";
                    existing.Parameters.AddWithValue("@uid", documentUid);
                    using (var reader = existing.ExecuteReader())
                        while (reader.Read())
                            if (!reader.IsDBNull(0) && !string.IsNullOrWhiteSpace(reader.GetString(0))) previousEvidenceKeys.Add(reader.GetString(0));
                }
                Execute(connection, transaction, "DELETE FROM MiscellaneousPurchasePayments WHERE DocumentUid=@uid", ("@uid", documentUid));
                foreach (MiscellaneousPurchasePayment payment in payments)
                    Execute(connection, transaction, @"INSERT INTO MiscellaneousPurchasePayments
(DocumentUid,Method,Amount,AmountExact,PaymentDate,DueDate,Bank,TrackingCode,ChequeNumber,Notes,ConfirmationState,EvidenceKey,CreatedAt,UpdatedAt)
VALUES(@uid,@method,@amount,@exact,@paid,@due,@bank,@tracking,@cheque,@notes,@state,@evidenceKey,@now,@now)",
                        ("@uid", documentUid), ("@method", payment.Method.Trim()), ("@amount", payment.Amount),
                        ("@exact", Exact(payment.Amount)), ("@paid", DateText(payment.PaymentDate)), ("@due", DateText(payment.DueDate)),
                        ("@bank", payment.Bank?.Trim() ?? ""), ("@tracking", payment.TrackingCode?.Trim() ?? ""),
                        ("@cheque", payment.ChequeNumber?.Trim() ?? ""), ("@notes", payment.Notes?.Trim() ?? ""),
                        ("@state", payment.ConfirmationState), ("@evidenceKey", payment.EvidenceKey), ("@now", now));
                var retainedEvidenceKeys = new HashSet<string>(payments.Select(payment => payment.EvidenceKey), StringComparer.Ordinal);
                foreach (string evidenceKey in previousEvidenceKeys)
                    if (!retainedEvidenceKeys.Contains(evidenceKey))
                        Execute(connection, transaction, @"DELETE FROM EvidenceAttachments
WHERE OwnerType='MISC_PURCHASE_PAYMENT' AND OwnerId=@id AND AttachmentKind='RECEIPT'", ("@id", evidenceKey));
                Execute(connection, transaction, "UPDATE MiscellaneousPurchaseDocuments SET UpdatedAt=@now WHERE Uid=@uid",
                    ("@now", now), ("@uid", documentUid));
                WriteEvent(connection, transaction, now, "MISC_PURCHASE_SETTLEMENT", documentUid,
                    "ثبت ردیف‌های پرداخت سند خرید متفرقه؛ تعداد=" + payments.Count.ToString(CultureInfo.InvariantCulture));
                transaction.Commit();
            }
            return backup;
        }

        internal static List<BankTransaction> LoadEligibleBankTransactions(string documentUid)
        {
            UserSecurityService.Demand(AppPermission.ViewMiscPurchases);
            MiscellaneousPurchaseDocument document = LoadByUid(documentUid);
            if (document == null) throw new InvalidOperationException("سند خرید متفرقه پیدا نشد.");
            if (!document.IsIssued) return new List<BankTransaction>();
            if (string.IsNullOrWhiteSpace(document.CustomerCode)) return new List<BankTransaction>();
            return BankTransactionLedgerService.LoadEligibleForMiscPurchase(document.CustomerCode, document.Currency, document.Uid);
        }

        internal static string AllocateBankTransaction(string documentUid, string transactionId, decimal amount, string expectedUpdatedAt = null)
        {
            UserSecurityService.Demand(AppPermission.EditMiscPurchases);
            if (string.IsNullOrWhiteSpace(documentUid) || string.IsNullOrWhiteSpace(transactionId))
                throw new ArgumentException("سند خرید متفرقه و تراکنش بانکی باید مشخص باشند.");
            if (amount <= 0m) throw new ArgumentOutOfRangeException(nameof(amount), "مبلغ تخصیص باید مثبت باشد.");

            string backup = DatabaseBackupService.CreateBackup();
            string now = DateTime.UtcNow.ToString("o", CultureInfo.InvariantCulture);
            using (var connection = Database.Open())
            using (var transaction = connection.BeginTransaction(IsolationLevel.Serializable))
            {
                string documentStatus, documentCode, documentCurrency, documentUpdatedAt;
                using (var command = connection.CreateCommand())
                {
                    command.Transaction = transaction;
                    command.CommandText = "SELECT Status,CustomerCode,Currency,UpdatedAt FROM MiscellaneousPurchaseDocuments WHERE Uid=@uid";
                    command.Parameters.AddWithValue("@uid", documentUid);
                    using (var reader = command.ExecuteReader())
                    {
                        if (!reader.Read()) throw new InvalidOperationException("سند خرید متفرقه پیدا نشد؛ فهرست را بازخوانی کنید.");
                        documentStatus = reader.GetString(0); documentCode = reader.GetString(1);
                        documentCurrency = reader.GetString(2); documentUpdatedAt = reader.GetString(3);
                    }
                }
                if (documentStatus != "صادرشده") throw new InvalidOperationException("تخصیص دفتر بانک فقط پس از صدور سند خرید متفرقه انجام می‌شود.");
                if (string.IsNullOrWhiteSpace(expectedUpdatedAt) || !string.Equals(documentUpdatedAt, expectedUpdatedAt, StringComparison.Ordinal))
                    throw new InvalidOperationException("سند از زمان بارگذاری تغییر کرده است؛ دفتر را بازخوانی کنید.");
                if (string.IsNullOrWhiteSpace(documentCode)) throw new InvalidOperationException("برای تخصیص بانکی، فروشندهٔ ثبت‌شده را ابتدا به سند پیوند دهید.");

                var bank = ReadBankTransaction(connection, transaction, transactionId);
                if (bank == null || !bank.CanAllocate)
                    throw new InvalidOperationException("تراکنش بانکی ناقص، نامعتبر یا فاقد طرف حساب ثبت‌شده است.");
                if (bank.Direction != "debit" || bank.Currency != documentCurrency || bank.CustomerCode != documentCode)
                    throw new InvalidOperationException("تخصیص فقط از برداشت بانکیِ همان فروشنده و همان واحد پول مجاز است.");
                decimal allocated = SumLinkedAllocations(connection, transaction, transactionId);
                decimal available = bank.Amount - allocated;
                if (amount > available)
                    throw new InvalidOperationException("مبلغ تخصیص از باقیماندهٔ آزاد تراکنش بیشتر است؛ باقیمانده: " + Exact(Math.Max(0m, available)) + " " + bank.Currency);

                Execute(connection, transaction, @"INSERT INTO MiscPurchaseBankAllocations
(TransactionId,DocumentUid,Amount,AmountExact,IsLinked,CreatedAt,UpdatedAt,UnlinkedAt)
VALUES(@transaction,@document,@amount,@exact,1,@now,@now,NULL)",
                    ("@transaction", transactionId), ("@document", documentUid), ("@amount", amount),
                    ("@exact", Exact(amount)), ("@now", now));
                Execute(connection, transaction, "UPDATE BankTransactions SET UpdatedAt=@now WHERE TransactionId=@id", ("@now", now), ("@id", transactionId));
                Execute(connection, transaction, "UPDATE MiscellaneousPurchaseDocuments SET UpdatedAt=@now WHERE Uid=@uid", ("@now", now), ("@uid", documentUid));
                WriteEvent(connection, transaction, now, "MISC_PURCHASE_BANK_ALLOCATE", documentUid,
                    "تخصیص صریح مبلغ " + Exact(amount) + " " + bank.Currency + " از تراکنش بانکی " + transactionId + " به سند خرید متفرقه");
                transaction.Commit();
            }
            return backup;
        }

        internal static string UnlinkBankAllocation(long allocationId, string documentUid)
        {
            UserSecurityService.Demand(AppPermission.EditMiscPurchases);
            if (allocationId <= 0 || string.IsNullOrWhiteSpace(documentUid))
                throw new ArgumentException("ردیف تخصیص و سند خرید متفرقه باید مشخص باشند.");
            string backup = DatabaseBackupService.CreateBackup();
            string now = DateTime.UtcNow.ToString("o", CultureInfo.InvariantCulture);
            using (var connection = Database.Open())
            using (var transaction = connection.BeginTransaction(IsolationLevel.Serializable))
            {
                string transactionId, amount, currency;
                using (var command = connection.CreateCommand())
                {
                    command.Transaction = transaction;
                    command.CommandText = @"SELECT a.TransactionId,a.AmountExact,t.Currency
FROM MiscPurchaseBankAllocations a JOIN BankTransactions t ON t.TransactionId=a.TransactionId
WHERE a.Id=@id AND a.DocumentUid=@uid AND a.IsLinked=1";
                    command.Parameters.AddWithValue("@id", allocationId);
                    command.Parameters.AddWithValue("@uid", documentUid);
                    using (var reader = command.ExecuteReader())
                    {
                        if (!reader.Read()) throw new InvalidOperationException("تخصیص انتخاب‌شده دیگر فعال نیست؛ دفتر را بازخوانی کنید.");
                        transactionId = reader.GetString(0); amount = reader.GetString(1); currency = reader.GetString(2);
                    }
                }
                Execute(connection, transaction, @"UPDATE MiscPurchaseBankAllocations
SET IsLinked=0,UnlinkedAt=@now,UpdatedAt=@now WHERE Id=@id AND DocumentUid=@uid AND IsLinked=1",
                    ("@now", now), ("@id", allocationId), ("@uid", documentUid));
                Execute(connection, transaction, "UPDATE BankTransactions SET UpdatedAt=@now WHERE TransactionId=@id", ("@now", now), ("@id", transactionId));
                Execute(connection, transaction, "UPDATE MiscellaneousPurchaseDocuments SET UpdatedAt=@now WHERE Uid=@uid", ("@now", now), ("@uid", documentUid));
                WriteEvent(connection, transaction, now, "MISC_PURCHASE_BANK_UNLINK", documentUid,
                    "لغو پیوند مبلغ " + amount + " " + currency + " از سند خرید متفرقه؛ مبلغ دوباره آزاد شد.");
                transaction.Commit();
            }
            return backup;
        }

        internal static string DeleteDraft(string documentUid, string expectedUpdatedAt)
        {
            UserSecurityService.Demand(AppPermission.EditMiscPurchases);
            if (string.IsNullOrWhiteSpace(documentUid)) throw new ArgumentException("شناسهٔ سند الزامی است.", nameof(documentUid));
            string backup = DatabaseBackupService.CreateBackup();
            string now = DateTime.UtcNow.ToString("o", CultureInfo.InvariantCulture);
            using (var connection = Database.Open())
            using (var transaction = connection.BeginTransaction(IsolationLevel.Serializable))
            {
                string status, updatedAt, number;
                using (var command = connection.CreateCommand())
                {
                    command.Transaction = transaction;
                    command.CommandText = "SELECT DocumentNumber,Status,UpdatedAt FROM MiscellaneousPurchaseDocuments WHERE Uid=@uid";
                    command.Parameters.AddWithValue("@uid", documentUid);
                    using (var reader = command.ExecuteReader())
                    {
                        if (!reader.Read()) throw new InvalidOperationException("سند خرید متفرقه پیدا نشد.");
                        number = reader.GetString(0); status = reader.GetString(1); updatedAt = reader.GetString(2);
                    }
                }
                if (status != "پیش‌نویس") throw new InvalidOperationException("سند صادرشده حذف نمی‌شود.");
                if (string.IsNullOrWhiteSpace(expectedUpdatedAt) || !string.Equals(updatedAt, expectedUpdatedAt, StringComparison.Ordinal))
                    throw new InvalidOperationException("پیش‌نویس از زمان بارگذاری تغییر کرده است؛ فهرست را بازخوانی کنید.");
                WriteEvent(connection, transaction, now, "MISC_PURCHASE_DELETE_DRAFT", documentUid,
                    "حذف پیش‌نویس سند خرید متفرقه «" + number + "»");
                Execute(connection, transaction, "DELETE FROM MiscellaneousPurchaseDocuments WHERE Uid=@uid AND Status='پیش‌نویس'", ("@uid", documentUid));
                transaction.Commit();
            }
            return backup;
        }

        internal static List<MiscellaneousPurchaseDocument> LoadAll(bool includeDrafts = true)
        {
            using (var connection = Database.Open())
            using (var transaction = connection.BeginTransaction(IsolationLevel.Serializable))
            {
                List<MiscellaneousPurchaseDocument> result = ReadAll(connection, transaction, includeDrafts);
                transaction.Commit();
                return result;
            }
        }

        internal static MiscellaneousPurchaseDocument LoadByUid(string uid)
        {
            if (string.IsNullOrWhiteSpace(uid)) return null;
            return LoadAll(true).FirstOrDefault(document => string.Equals(document.Uid, uid, StringComparison.Ordinal));
        }

        internal static List<MiscellaneousPurchaseDocument> ReadAll(SQLiteConnection connection, SQLiteTransaction transaction, bool includeDrafts)
        {
            var result = new List<MiscellaneousPurchaseDocument>();
            var byUid = new Dictionary<string, MiscellaneousPurchaseDocument>(StringComparer.Ordinal);
            using (var command = connection.CreateCommand())
            {
                command.Transaction = transaction;
                command.CommandText = @"SELECT Uid,DocumentNumber,IssueDate,Description,TotalExact,Currency,CustomerCode,
CustomerNameSnapshot,Notes,Status,UpdatedAt FROM MiscellaneousPurchaseDocuments" +
                    (includeDrafts ? "" : " WHERE Status='صادرشده'") + " ORDER BY IssueDate DESC,DocumentNumber DESC";
                using (var reader = command.ExecuteReader())
                    while (reader.Read())
                    {
                        var document = new MiscellaneousPurchaseDocument
                        {
                            Uid = reader.GetString(0), DocumentNumber = reader.GetString(1),
                            IssueDate = DateTime.ParseExact(reader.GetString(2), "yyyy-MM-dd", CultureInfo.InvariantCulture),
                            Description = reader.GetString(3), Total = ParseDecimal(reader.GetString(4)), Currency = reader.GetString(5),
                            CustomerCode = reader.IsDBNull(6) ? "" : reader.GetString(6),
                            CustomerNameSnapshot = reader.IsDBNull(7) ? "" : reader.GetString(7),
                            Notes = reader.IsDBNull(8) ? "" : reader.GetString(8), Status = reader.GetString(9),
                            UpdatedAt = reader.IsDBNull(10) ? "" : reader.GetString(10)
                        };
                        result.Add(document);
                        byUid.Add(document.Uid, document);
                    }
            }
            if (byUid.Count == 0) return result;

            using (var command = connection.CreateCommand())
            {
                command.Transaction = transaction;
                command.CommandText = @"SELECT p.Id,p.DocumentUid,p.Method,p.AmountExact,p.PaymentDate,p.DueDate,p.Bank,p.TrackingCode,p.ChequeNumber,p.Notes,p.ConfirmationState,p.EvidenceKey,
EXISTS(SELECT 1 FROM EvidenceAttachments a WHERE a.OwnerType='MISC_PURCHASE_PAYMENT' AND a.OwnerId=p.EvidenceKey AND a.AttachmentKind='RECEIPT')
FROM MiscellaneousPurchasePayments p ORDER BY p.DocumentUid,p.Id";
                using (var reader = command.ExecuteReader())
                    while (reader.Read())
                    {
                        if (!byUid.TryGetValue(reader.GetString(1), out MiscellaneousPurchaseDocument document)) continue;
                        document.Payments.Add(new MiscellaneousPurchasePayment
                        {
                            Id = reader.GetInt64(0), EvidenceKey = reader.IsDBNull(11) ? "" : reader.GetString(11),
                            HasReceiptEvidence = Convert.ToInt32(reader[12], CultureInfo.InvariantCulture) == 1,
                            Method = reader.IsDBNull(2) ? "" : reader.GetString(2),
                            Amount = ParseDecimal(reader.GetString(3)), PaymentDate = ParseDate(reader.IsDBNull(4) ? "" : reader.GetString(4)),
                            DueDate = ParseDate(reader.IsDBNull(5) ? "" : reader.GetString(5)), Bank = reader.IsDBNull(6) ? "" : reader.GetString(6),
                            TrackingCode = reader.IsDBNull(7) ? "" : reader.GetString(7), ChequeNumber = reader.IsDBNull(8) ? "" : reader.GetString(8),
                            Notes = reader.IsDBNull(9) ? "" : reader.GetString(9), ConfirmationState = reader.GetString(10)
                        });
                    }
            }

            using (var command = connection.CreateCommand())
            {
                command.Transaction = transaction;
                command.CommandText = @"SELECT a.Id,a.TransactionId,a.DocumentUid,t.TransactionDate,a.AmountExact,t.Currency,
 t.Bank,t.Reference,t.Description,t.ConfirmationState,a.IsLinked
FROM MiscPurchaseBankAllocations a JOIN BankTransactions t ON t.TransactionId=a.TransactionId
WHERE a.IsLinked=1 ORDER BY t.TransactionDate,a.Id";
                using (var reader = command.ExecuteReader())
                    while (reader.Read())
                    {
                        if (!byUid.TryGetValue(reader.GetString(2), out MiscellaneousPurchaseDocument document)) continue;
                        if (reader.IsDBNull(3)) continue;
                        document.BankAllocations.Add(new MiscPurchaseBankAllocation
                        {
                            AllocationId = reader.GetInt64(0), TransactionId = reader.GetString(1), DocumentUid = reader.GetString(2),
                            TransactionDate = DateTime.ParseExact(reader.GetString(3), "yyyy-MM-dd", CultureInfo.InvariantCulture),
                            Amount = ParseDecimal(reader.GetString(4)), Currency = reader.GetString(5),
                            Bank = reader.IsDBNull(6) ? "" : reader.GetString(6), Reference = reader.IsDBNull(7) ? "" : reader.GetString(7),
                            Description = reader.IsDBNull(8) ? "" : reader.GetString(8), ConfirmationState = reader.GetString(9),
                            IsLinked = Convert.ToInt32(reader[10], CultureInfo.InvariantCulture) == 1
                        });
                    }
            }
            return result;
        }

        internal static void TouchLinkedDocuments(SQLiteConnection connection, SQLiteTransaction transaction, string transactionId, string now)
        {
            Execute(connection, transaction, @"UPDATE MiscellaneousPurchaseDocuments SET UpdatedAt=@now WHERE Uid IN
(SELECT DocumentUid FROM MiscPurchaseBankAllocations WHERE TransactionId=@id AND IsLinked=1)",
                ("@now", now), ("@id", transactionId));
        }

        private static BankTransaction ReadBankTransaction(SQLiteConnection connection, SQLiteTransaction transaction, string transactionId)
        {
            BankTransaction bank;
            using (var command = connection.CreateCommand())
            {
                command.Transaction = transaction;
                command.CommandText = @"SELECT t.TransactionId,t.CustomerCode,t.CustomerName,t.TransactionDate,t.Direction,
CASE WHEN t.AmountExact IS NULL OR length(trim(t.AmountExact))=0 THEN CASE WHEN t.Amount>0 THEN CAST(t.Amount AS TEXT) ELSE '' END ELSE t.AmountExact END,
t.Currency,t.Bank,t.Reference,t.Description,t.ConfirmationState,t.TransactionTime,t.OperationType,t.GroupName,t.SubgroupName,
t.SourceBalanceExact,t.SourceFileName,t.ImportWarnings,EXISTS(SELECT 1 FROM Customers c WHERE c.Code=t.CustomerCode)
FROM BankTransactions t WHERE t.TransactionId=@id";
                command.Parameters.AddWithValue("@id", transactionId);
                using (var reader = command.ExecuteReader())
                {
                    if (!reader.Read()) return null;
                    bank = new BankTransaction
                    {
                        TransactionId = reader.GetString(0), CustomerCode = reader.IsDBNull(1) ? "" : reader.GetString(1),
                        CustomerName = reader.IsDBNull(2) ? "" : reader.GetString(2),
                        TransactionDate = reader.IsDBNull(3) ? (DateTime?)null : DateTime.ParseExact(reader.GetString(3), "yyyy-MM-dd", CultureInfo.InvariantCulture),
                        Direction = reader.IsDBNull(4) ? "" : reader.GetString(4),
                        AmountExact = reader.IsDBNull(5) ? "" : Convert.ToString(reader[5], CultureInfo.InvariantCulture),
                        Currency = reader.IsDBNull(6) ? "" : reader.GetString(6), Bank = reader.IsDBNull(7) ? "" : reader.GetString(7),
                        Reference = reader.IsDBNull(8) ? "" : reader.GetString(8), Description = reader.IsDBNull(9) ? "" : reader.GetString(9),
                        ConfirmationState = reader.IsDBNull(10) ? "" : reader.GetString(10),
                        TransactionTime = reader.IsDBNull(11) ? "" : reader.GetString(11),
                        OperationType = reader.IsDBNull(12) ? "" : reader.GetString(12), GroupName = reader.IsDBNull(13) ? "" : reader.GetString(13),
                        SubgroupName = reader.IsDBNull(14) ? "" : reader.GetString(14), SourceBalanceExact = reader.IsDBNull(15) ? "" : reader.GetString(15),
                        SourceFileName = reader.IsDBNull(16) ? "" : reader.GetString(16), ImportWarnings = reader.IsDBNull(17) ? "" : reader.GetString(17),
                        IsPartyRegistered = Convert.ToInt32(reader[18], CultureInfo.InvariantCulture) == 1
                    };
                }
            }
            bank.Amount = string.IsNullOrWhiteSpace(bank.AmountExact) ? 0m : ParseDecimal(bank.AmountExact);
            bank.AllocatedAmount = SumLinkedAllocations(connection, transaction, transactionId);
            return bank;
        }

        private static decimal SumLinkedAllocations(SQLiteConnection connection, SQLiteTransaction transaction, string transactionId)
        {
            decimal sum = 0m;
            using (var command = connection.CreateCommand())
            {
                command.Transaction = transaction;
                command.CommandText = @"SELECT COALESCE(AmountExact,CAST(Amount AS TEXT)) FROM BankTransactionAllocations WHERE TransactionId=@id AND IsLinked=1
UNION ALL SELECT COALESCE(AmountExact,CAST(Amount AS TEXT)) FROM MiscPurchaseBankAllocations WHERE TransactionId=@id AND IsLinked=1";
                command.Parameters.AddWithValue("@id", transactionId);
                using (var reader = command.ExecuteReader())
                    while (reader.Read()) sum += ParseDecimal(Convert.ToString(reader[0], CultureInfo.InvariantCulture));
            }
            return sum;
        }

        private static string ReserveDocumentNumber(SQLiteConnection connection, SQLiteTransaction transaction, DateTime date)
        {
            int year = new PersianCalendar().GetYear(date);
            string key = "NextMiscPurchaseNo:" + year.ToString(CultureInfo.InvariantCulture);
            int next = 1;
            using (var command = connection.CreateCommand())
            {
                command.Transaction = transaction;
                command.CommandText = "SELECT Value FROM Settings WHERE Key=@key";
                command.Parameters.AddWithValue("@key", key);
                object value = command.ExecuteScalar();
                if (value != null && value != DBNull.Value && !int.TryParse(Convert.ToString(value, CultureInfo.InvariantCulture), NumberStyles.None, CultureInfo.InvariantCulture, out next))
                    throw new InvalidOperationException("شمارندهٔ شمارهٔ اسناد خرید متفرقه نامعتبر است؛ تنظیمات پایگاه داده بررسی شود.");
            }
            using (var command = connection.CreateCommand())
            {
                command.Transaction = transaction;
                command.CommandText = "INSERT OR REPLACE INTO Settings(Key,Value) VALUES(@key,@value)";
                command.Parameters.AddWithValue("@key", key);
                command.Parameters.AddWithValue("@value", checked(next + 1).ToString(CultureInfo.InvariantCulture));
                command.ExecuteNonQuery();
            }
            return "MP-" + year.ToString(CultureInfo.InvariantCulture) + "-" + next.ToString("D5", CultureInfo.InvariantCulture);
        }

        private static void ValidateDocument(MiscellaneousPurchaseDocument document)
        {
            if (document.IssueDate == DateTime.MinValue) throw new ArgumentException("تاریخ سند خرید متفرقه را وارد کنید.");
            if (string.IsNullOrWhiteSpace(document.Description)) throw new ArgumentException("شرح یا دستهٔ هزینه را وارد کنید.");
            if (document.Description.Trim().Length > 300) throw new ArgumentException("شرح هزینه حداکثر ۳۰۰ نویسه است.");
            if (document.Total <= 0m) throw new ArgumentException("مبلغ کل سند خرید متفرقه باید بزرگ‌تر از صفر باشد.");
            if (document.Currency != "تومان" && document.Currency != "ریال") throw new ArgumentException("واحد پول سند را انتخاب کنید.");
            if (document.Notes != null && document.Notes.Trim().Length > 2000) throw new ArgumentException("توضیحات تکمیلی حداکثر ۲۰۰۰ نویسه است.");
        }

        private static void ValidatePayment(MiscellaneousPurchasePayment payment)
        {
            if (payment == null) throw new ArgumentException("ردیف پرداخت خالی است.");
            Guid evidenceKey;
            if (!Guid.TryParseExact(payment.EvidenceKey, "N", out evidenceKey))
                throw new ArgumentException("شناسهٔ رسید ردیف پرداخت معتبر نیست.");
            if (payment.Amount <= 0m) throw new ArgumentException("مبلغ پرداخت باید بزرگ‌تر از صفر باشد.");
            if (string.IsNullOrWhiteSpace(payment.Method)) throw new ArgumentException("روش پرداخت را انتخاب کنید.");
            if (payment.ConfirmationState != "pending" && payment.ConfirmationState != "confirmed")
                throw new ArgumentException("وضعیت تأیید پرداخت معتبر نیست.");
            if (!payment.IsConfirmed) payment.PaymentDate = null;
            bool cheque = payment.Method.IndexOf("چک", StringComparison.OrdinalIgnoreCase) >= 0 ||
                payment.Method.IndexOf("cheque", StringComparison.OrdinalIgnoreCase) >= 0;
            if (cheque && !payment.DueDate.HasValue) throw new ArgumentException("برای چک، تاریخ سررسید را وارد کنید.");
            if (cheque && payment.IsConfirmed && string.IsNullOrWhiteSpace(payment.ChequeNumber))
                throw new ArgumentException("برای تأیید چک، شمارهٔ آن را وارد کنید.");
            if (payment.IsConfirmed && !payment.PaymentDate.HasValue)
                throw new ArgumentException("برای پرداخت تأییدشده، تاریخ واقعی پرداخت را وارد کنید.");
            if (payment.IsConfirmed && payment.PaymentDate.Value.Date > DateTime.Today)
                throw new ArgumentException("تاریخ پرداخت تأییدشده نمی‌تواند در آینده باشد.");
        }

        private static void WriteEvent(SQLiteConnection connection, SQLiteTransaction transaction, string now, string eventType, string uid, string description)
        {
            Execute(connection, transaction, @"INSERT INTO OperationEvents
(CreatedAt,EventType,Module,ReferenceType,ReferenceID,Actor,Description,BeforeHash,AfterHash,Warning)
VALUES(@now,@event,'misc-purchase-ledger','MiscellaneousPurchaseDocument',@uid,@actor,@description,NULL,NULL,'')",
                ("@now", now), ("@event", eventType), ("@uid", uid),
                ("@actor", UserSecurityService.CurrentDisplayName ?? ""), ("@description", description));
        }

        private static int Execute(SQLiteConnection connection, SQLiteTransaction transaction, string sql, params (string, object)[] values)
        {
            using (var command = connection.CreateCommand())
            {
                command.Transaction = transaction;
                command.CommandText = sql;
                foreach (var value in values) command.Parameters.AddWithValue(value.Item1, value.Item2 ?? DBNull.Value);
                return command.ExecuteNonQuery();
            }
        }

        private static string DateText(DateTime? value) => value.HasValue ? value.Value.Date.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture) : null;
        private static string DateText(DateTime value) => value.Date.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture);
        private static DateTime? ParseDate(string value) => string.IsNullOrWhiteSpace(value) ? (DateTime?)null : DateTime.ParseExact(value, "yyyy-MM-dd", CultureInfo.InvariantCulture);
        private static string Exact(decimal value) => value.ToString(CultureInfo.InvariantCulture);
        private static decimal ParseDecimal(string value) => string.IsNullOrWhiteSpace(value) ? 0m : decimal.Parse(value, NumberStyles.Float, CultureInfo.InvariantCulture);
    }
}
