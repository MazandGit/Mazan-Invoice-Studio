using System;
using System.Collections.Generic;
using System.Data;
using System.Data.SQLite;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Security.Cryptography;
using System.Text;
using System.Windows.Media.Imaging;
using MazandashtInvoiceStudio.Core;
using MazandashtInvoiceStudio.Models;

namespace MazandashtInvoiceStudio.Services
{
    public enum EvidenceOwnerType
    {
        Weighbridge,
        Payment,
        BankTransaction,
        MiscPurchasePayment
    }

    public enum EvidenceAttachmentKind
    {
        Settlement,
        Receipt
    }

    public sealed class EvidenceAttachment
    {
        public string AttachmentId { get; internal set; }
        public EvidenceOwnerType OwnerType { get; internal set; }
        public string OwnerId { get; internal set; }
        public EvidenceAttachmentKind Kind { get; internal set; }
        public string OriginalFileName { get; internal set; }
        public string ContentType { get; internal set; }
        public long SizeBytes { get; internal set; }
        public string Sha256 { get; internal set; }
        public DateTime CreatedAt { get; internal set; }
        public byte[] ImageData { get; internal set; }
    }

    public sealed class WeighbridgeSettlementLine
    {
        public long Id { get; internal set; }
        public string Grade { get; set; }
        public string Packaging { get; set; }
        public decimal Quantity { get; set; }
        public decimal WeightKg { get; set; }
        public decimal Price { get; set; }
        public string RawOcrText { get; set; }

        internal SettlementWeightLine ToComparisonLine() => new SettlementWeightLine
        {
            Grade = Grade,
            Packaging = Packaging,
            Quantity = Quantity,
            WeightKg = WeightKg,
            Price = Price
        };
    }

    public sealed class WeighbridgeSettlementSession
    {
        public string RecordId { get; internal set; }
        public string EventDateFA { get; internal set; }
        public string EventTime { get; internal set; }
        public string ProductDisplay { get; internal set; }
        public string AccountDisplay { get; internal set; }
        public decimal GrossWeightKg { get; internal set; }
        public string InvoiceUid { get; internal set; }
        public string Revision { get; internal set; }
        public EvidenceAttachment Image { get; internal set; }
        public List<WeighbridgeSettlementLine> Lines { get; internal set; }
        public List<SettlementWeightLine> InvoiceLines { get; internal set; }
        public SettlementReconciliationResult Comparison { get; internal set; }
    }

    /// <summary>
    /// Local, typed image evidence stored as SQLite blobs so database backup/restore also
    /// preserves the images. The owner index keeps weighbridge, invoice-payment and bank
    /// transaction evidence separate; image bytes never leave this computer.
    /// </summary>
    public static class EvidenceAttachmentService
    {
        public const int MaximumImageBytes = 15 * 1024 * 1024;

        private sealed class PreparedImage
        {
            internal string FileName;
            internal string ContentType;
            internal string Sha256;
            internal byte[] Bytes;
        }

        public static bool HasAttachment(EvidenceOwnerType ownerType, string ownerId, EvidenceAttachmentKind kind)
        {
            DemandOwnerAccess(ownerType, false);
            if (string.IsNullOrWhiteSpace(ownerId)) return false;
            using (var connection = Database.Open())
            using (var command = connection.CreateCommand())
            {
                command.CommandText = "SELECT 1 FROM EvidenceAttachments WHERE OwnerType=@owner AND OwnerId=@id AND AttachmentKind=@kind LIMIT 1";
                command.Parameters.AddWithValue("@owner", OwnerName(ownerType));
                command.Parameters.AddWithValue("@id", ownerId);
                command.Parameters.AddWithValue("@kind", KindName(kind));
                return command.ExecuteScalar() != null;
            }
        }

        public static EvidenceAttachment GetAttachment(EvidenceOwnerType ownerType, string ownerId, EvidenceAttachmentKind kind)
        {
            DemandOwnerAccess(ownerType, false);
            if (string.IsNullOrWhiteSpace(ownerId)) return null;
            using (var connection = Database.Open())
            using (var command = connection.CreateCommand())
            {
                command.CommandText = @"SELECT AttachmentId,OwnerId,OriginalFileName,ContentType,SizeBytes,Sha256,ImageData,CreatedAt
FROM EvidenceAttachments WHERE OwnerType=@owner AND OwnerId=@id AND AttachmentKind=@kind";
                command.Parameters.AddWithValue("@owner", OwnerName(ownerType));
                command.Parameters.AddWithValue("@id", ownerId);
                command.Parameters.AddWithValue("@kind", KindName(kind));
                using (var reader = command.ExecuteReader())
                {
                    if (!reader.Read()) return null;
                    byte[] bytes = (byte[])reader[6];
                    string hash = Hash(bytes);
                    if (!string.Equals(hash, reader.GetString(5), StringComparison.Ordinal))
                        throw new InvalidDataException("مهر صحت تصویر پیوست با محتوای ذخیره‌شده یکسان نیست؛ نسخه پشتیبان را بررسی کنید.");
                    return new EvidenceAttachment
                    {
                        AttachmentId = reader.GetString(0),
                        OwnerType = ownerType,
                        OwnerId = reader.GetString(1),
                        Kind = kind,
                        OriginalFileName = reader.GetString(2),
                        ContentType = reader.GetString(3),
                        SizeBytes = Convert.ToInt64(reader[4], CultureInfo.InvariantCulture),
                        Sha256 = hash,
                        ImageData = bytes,
                        CreatedAt = DateTime.Parse(reader.GetString(7), CultureInfo.InvariantCulture, DateTimeStyles.RoundtripKind)
                    };
                }
            }
        }

        public static string SaveReceiptImage(EvidenceOwnerType ownerType, string ownerId, string originalFileName, byte[] imageData)
        {
            DemandOwnerAccess(ownerType, true);
            if (ownerType == EvidenceOwnerType.Weighbridge)
                throw new ArgumentException("تصویر صافی باسکول باید همراه با بازبینی ردیف‌های صافی ذخیره شود.", nameof(ownerType));
            if (string.IsNullOrWhiteSpace(ownerId)) throw new ArgumentException("شناسه ردیف برای پیوند تصویر الزامی است.", nameof(ownerId));
            PreparedImage image = PrepareImage(originalFileName, imageData);
            string backup = CreateRequiredBackup();
            string now = DateTime.UtcNow.ToString("o", CultureInfo.InvariantCulture);
            using (var connection = Database.Open())
            using (var transaction = connection.BeginTransaction(IsolationLevel.Serializable))
            {
                ValidateReceiptOwner(connection, transaction, ownerType, ownerId);
                string before = ReadAttachmentHash(connection, transaction, ownerType, ownerId, EvidenceAttachmentKind.Receipt);
                WriteAttachment(connection, transaction, ownerType, ownerId, EvidenceAttachmentKind.Receipt, image, now);
                AuditReceiptChange(connection, transaction, ownerType, ownerId, before, image.Sha256, now, false);
                transaction.Commit();
            }
            return backup;
        }

        public static string RemoveReceiptImage(EvidenceOwnerType ownerType, string ownerId)
        {
            DemandOwnerAccess(ownerType, true);
            if (ownerType == EvidenceOwnerType.Weighbridge)
                throw new ArgumentException("تصویر صافی باسکول باید از پنل صافی حذف شود.", nameof(ownerType));
            if (string.IsNullOrWhiteSpace(ownerId)) throw new ArgumentException("شناسه ردیف برای حذف تصویر الزامی است.", nameof(ownerId));
            string backup = CreateRequiredBackup();
            string now = DateTime.UtcNow.ToString("o", CultureInfo.InvariantCulture);
            using (var connection = Database.Open())
            using (var transaction = connection.BeginTransaction(IsolationLevel.Serializable))
            {
                ValidateReceiptOwner(connection, transaction, ownerType, ownerId);
                string before = ReadAttachmentHash(connection, transaction, ownerType, ownerId, EvidenceAttachmentKind.Receipt);
                if (string.IsNullOrWhiteSpace(before))
                {
                    transaction.Commit();
                    return backup;
                }
                DeleteAttachment(connection, transaction, ownerType, ownerId, EvidenceAttachmentKind.Receipt);
                AuditReceiptChange(connection, transaction, ownerType, ownerId, before, "", now, true);
                transaction.Commit();
            }
            return backup;
        }

        public static WeighbridgeSettlementSession LoadSettlement(string recordId)
        {
            UserSecurityService.Demand(AppPermission.ViewWeighbridgeLedger);
            if (string.IsNullOrWhiteSpace(recordId)) throw new ArgumentException("شناسه ردیف باسکول الزامی است.", nameof(recordId));
            string before = Snapshot(recordId);
            var session = new WeighbridgeSettlementSession
            {
                RecordId = recordId,
                Lines = LoadSettlementLines(recordId),
                InvoiceLines = new List<SettlementWeightLine>()
            };
            using (var connection = Database.Open())
            using (var command = connection.CreateCommand())
            {
                command.CommandText = @"SELECT EventDateFA,EventTime,OperationDisplay,ProductDisplay,AccountDisplay,
GrossWeightExact,InvoiceUid FROM WeighbridgeRows WHERE RecordID=@id";
                command.Parameters.AddWithValue("@id", recordId);
                using (var reader = command.ExecuteReader())
                {
                    if (!reader.Read()) throw new InvalidOperationException("ردیف باسکول پیدا نشد؛ دفتر را دوباره بارگذاری کنید.");
                    if (!string.Equals(reader.GetString(2), "فروش", StringComparison.Ordinal))
                        throw new InvalidOperationException("تصویر صافی فقط برای ردیف خروجی / فروش در دسترس است.");
                    session.EventDateFA = reader.GetString(0);
                    session.EventTime = reader.GetString(1);
                    session.ProductDisplay = reader.GetString(3);
                    session.AccountDisplay = reader.GetString(4);
                    session.GrossWeightKg = decimal.Parse(reader.GetString(5), NumberStyles.Float, CultureInfo.InvariantCulture);
                    session.InvoiceUid = reader.IsDBNull(6) ? "" : reader.GetString(6);
                }
            }
            session.Image = GetAttachment(EvidenceOwnerType.Weighbridge, recordId, EvidenceAttachmentKind.Settlement);
            if (!string.IsNullOrWhiteSpace(session.InvoiceUid))
            {
                Invoice invoice = Database.LoadInvoiceByUid(session.InvoiceUid);
                if (invoice != null)
                    session.InvoiceLines = invoice.Lines.Where(line => !string.IsNullOrWhiteSpace(line.ProductName))
                        .Select(line => new SettlementWeightLine
                        {
                            Grade = line.ProductName,
                            Packaging = line.BasketName,
                            Price = line.Price,
                            Quantity = line.BasketCount,
                            WeightKg = line.BillableNetWeight
                        }).ToList();
            }
            session.Comparison = SettlementReconciliation.Analyze(session.InvoiceLines, session.Lines.Select(line => line.ToComparisonLine()),
                session.GrossWeightKg);
            string after = Snapshot(recordId);
            if (!string.Equals(before, after, StringComparison.Ordinal))
                throw new InvalidOperationException("ردیف صافی یا پیوست همزمان تغییر کرده است؛ پنل را دوباره باز کنید.");
            session.Revision = before;
            return session;
        }

        public static string SaveSettlement(WeighbridgeSettlementSession session, IEnumerable<WeighbridgeSettlementLine> lines,
            bool imageChanged, string imageFileName, byte[] imageData, bool removeImage)
        {
            UserSecurityService.Demand(AppPermission.EditWeighbridgeLedger);
            if (session == null) throw new ArgumentNullException(nameof(session));
            if (string.IsNullOrWhiteSpace(session.RecordId) || string.IsNullOrWhiteSpace(session.Revision))
                throw new InvalidOperationException("نشست معتبر صافی باسکول در دسترس نیست؛ پنل را دوباره باز کنید.");
            if (removeImage && (!imageChanged || imageData != null))
                throw new ArgumentException("درخواست حذف تصویر با بارگذاری تصویر جدید همزمان مجاز نیست.");
            if (imageChanged && !removeImage && imageData == null)
                throw new ArgumentException("برای جایگزینی تصویر، ابتدا یک تصویر انتخاب کنید.");
            List<WeighbridgeSettlementLine> preparedLines = ValidateSettlementLines(lines);
            PreparedImage preparedImage = imageChanged && !removeImage ? PrepareImage(imageFileName, imageData) : null;
            string backup = CreateRequiredBackup();
            string now = DateTime.UtcNow.ToString("o", CultureInfo.InvariantCulture);
            using (var connection = Database.Open())
            using (var transaction = connection.BeginTransaction(IsolationLevel.Serializable))
            {
                string before = Snapshot(connection, transaction, session.RecordId);
                if (!string.Equals(before, session.Revision, StringComparison.Ordinal))
                    throw new InvalidOperationException("ردیف باسکول یا صافی از زمان بازشدن پنل تغییر کرده است؛ دوباره باز کنید. چیزی ذخیره نشد.");
                EnsureOutbound(connection, transaction, session.RecordId);
                using (var command = connection.CreateCommand())
                {
                    command.Transaction = transaction;
                    command.CommandText = "DELETE FROM WeighbridgeSettlementLines WHERE RecordID=@id";
                    command.Parameters.AddWithValue("@id", session.RecordId);
                    command.ExecuteNonQuery();
                }
                int sort = 0;
                foreach (WeighbridgeSettlementLine line in preparedLines)
                using (var command = connection.CreateCommand())
                {
                    command.Transaction = transaction;
                    command.CommandText = @"INSERT INTO WeighbridgeSettlementLines
(RecordID,SortOrder,Grade,Packaging,QuantityExact,WeightKgExact,PriceExact,RawOcrText,CreatedAt,UpdatedAt)
VALUES(@record,@sort,@grade,@packaging,@quantity,@weight,@price,@ocr,@now,@now)";
                    command.Parameters.AddWithValue("@record", session.RecordId);
                    command.Parameters.AddWithValue("@sort", sort++);
                    command.Parameters.AddWithValue("@grade", line.Grade);
                    command.Parameters.AddWithValue("@packaging", line.Packaging ?? "");
                    command.Parameters.AddWithValue("@quantity", Exact(line.Quantity));
                    command.Parameters.AddWithValue("@weight", Exact(line.WeightKg));
                    command.Parameters.AddWithValue("@price", Exact(line.Price));
                    command.Parameters.AddWithValue("@ocr", line.RawOcrText ?? "");
                    command.Parameters.AddWithValue("@now", now);
                    command.ExecuteNonQuery();
                }

                if (imageChanged)
                {
                    if (removeImage) DeleteAttachment(connection, transaction, EvidenceOwnerType.Weighbridge, session.RecordId, EvidenceAttachmentKind.Settlement);
                    else WriteAttachment(connection, transaction, EvidenceOwnerType.Weighbridge, session.RecordId, EvidenceAttachmentKind.Settlement, preparedImage, now);
                }
                string after = Snapshot(connection, transaction, session.RecordId);
                WriteOperationEvent(connection, transaction, "WEIGH_SETTLEMENT_UPDATE", session.RecordId,
                    "ثبت " + preparedLines.Count.ToString(CultureInfo.InvariantCulture) + " ردیف صافی" +
                    (imageChanged ? (removeImage ? " و حذف تصویر" : " و ذخیره تصویر " + preparedImage.FileName) : ""),
                    session.Revision, after, now);
                transaction.Commit();
            }
            return backup;
        }

        public static void ValidateImage(string fileName, byte[] imageData)
        {
            PrepareImage(fileName, imageData);
        }

        private static List<WeighbridgeSettlementLine> LoadSettlementLines(string recordId)
        {
            var rows = new List<WeighbridgeSettlementLine>();
            using (var connection = Database.Open())
            using (var command = connection.CreateCommand())
            {
                command.CommandText = @"SELECT Id,Grade,Packaging,QuantityExact,WeightKgExact,PriceExact,RawOcrText
FROM WeighbridgeSettlementLines WHERE RecordID=@id ORDER BY SortOrder,Id";
                command.Parameters.AddWithValue("@id", recordId);
                using (var reader = command.ExecuteReader())
                    while (reader.Read())
                        rows.Add(new WeighbridgeSettlementLine
                        {
                            Id = Convert.ToInt64(reader[0], CultureInfo.InvariantCulture),
                            Grade = reader.GetString(1),
                            Packaging = reader.GetString(2),
                            Quantity = decimal.Parse(reader.GetString(3), NumberStyles.Float, CultureInfo.InvariantCulture),
                            WeightKg = decimal.Parse(reader.GetString(4), NumberStyles.Float, CultureInfo.InvariantCulture),
                            Price = decimal.Parse(reader.GetString(5), NumberStyles.Float, CultureInfo.InvariantCulture),
                            RawOcrText = reader.GetString(6)
                        });
            }
            return rows;
        }

        private static List<WeighbridgeSettlementLine> ValidateSettlementLines(IEnumerable<WeighbridgeSettlementLine> lines)
        {
            var result = new List<WeighbridgeSettlementLine>();
            foreach (WeighbridgeSettlementLine line in lines ?? Enumerable.Empty<WeighbridgeSettlementLine>())
            {
                if (line == null) throw new ArgumentException("ردیف خالی در صافی وجود دارد.");
                string grade = (line.Grade ?? "").Trim();
                string packaging = (line.Packaging ?? "").Trim();
                if (grade.Length == 0) throw new ArgumentException("برای هر ردیف صافی، درجه / نام بار را وارد کنید.");
                if (grade.Length > 120 || packaging.Length > 120) throw new ArgumentException("نام درجه یا بسته‌بندی بیش از حد طولانی است.");
                if (line.Quantity < 0m || line.WeightKg <= 0m || line.Price < 0m)
                    throw new ArgumentException("تعداد و فی باید نامنفی و وزن باید مثبت باشد.");
                string raw = line.RawOcrText ?? "";
                if (raw.Length > 2000) raw = raw.Substring(0, 2000);
                result.Add(new WeighbridgeSettlementLine
                {
                    Grade = grade,
                    Packaging = packaging,
                    Quantity = line.Quantity,
                    WeightKg = line.WeightKg,
                    Price = line.Price,
                    RawOcrText = raw
                });
            }
            return result;
        }

        private static PreparedImage PrepareImage(string fileName, byte[] imageData)
        {
            if (imageData == null || imageData.Length == 0) throw new ArgumentException("یک تصویر انتخاب کنید.");
            if (imageData.Length > MaximumImageBytes)
                throw new InvalidDataException("حجم تصویر بیش از ۱۵ مگابایت است؛ نسخه کوچک‌تر یا فشرده‌تر را انتخاب کنید.");
            string safeName = Path.GetFileName(fileName ?? "");
            if (safeName.Length == 0) safeName = "evidence-image";
            if (safeName.Length > 240) safeName = safeName.Substring(safeName.Length - 240);
            string contentType = DetectContentType(safeName, imageData);
            try
            {
                using (var stream = new MemoryStream(imageData, false))
                {
                    BitmapDecoder decoder = BitmapDecoder.Create(stream, BitmapCreateOptions.PreservePixelFormat, BitmapCacheOption.OnLoad);
                    if (decoder.Frames.Count == 0 || decoder.Frames[0].PixelWidth <= 0 || decoder.Frames[0].PixelHeight <= 0 ||
                        decoder.Frames[0].PixelWidth > 12000 || decoder.Frames[0].PixelHeight > 12000 ||
                        (long)decoder.Frames[0].PixelWidth * decoder.Frames[0].PixelHeight > 40000000L)
                        throw new InvalidDataException("ابعاد تصویر معتبر نیست یا از سقف ۴۰ مگاپیکسل فراتر می‌رود.");
                }
            }
            catch (InvalidDataException) { throw; }
            catch (Exception ex) { throw new InvalidDataException("فایل انتخاب‌شده تصویر معتبر و قابل خواندن نیست.", ex); }
            return new PreparedImage { FileName = safeName, ContentType = contentType, Bytes = imageData.ToArray(), Sha256 = Hash(imageData) };
        }

        private static string DetectContentType(string fileName, byte[] data)
        {
            string extension = Path.GetExtension(fileName).ToLowerInvariant();
            bool jpeg = data.Length >= 3 && data[0] == 0xFF && data[1] == 0xD8 && data[2] == 0xFF;
            bool png = data.Length >= 8 && data[0] == 0x89 && data[1] == 0x50 && data[2] == 0x4E && data[3] == 0x47 &&
                data[4] == 0x0D && data[5] == 0x0A && data[6] == 0x1A && data[7] == 0x0A;
            bool gif = data.Length >= 6 && (Encoding.ASCII.GetString(data, 0, 6) == "GIF87a" || Encoding.ASCII.GetString(data, 0, 6) == "GIF89a");
            bool bmp = data.Length >= 2 && data[0] == (byte)'B' && data[1] == (byte)'M';
            bool tiff = data.Length >= 4 && ((data[0] == (byte)'I' && data[1] == (byte)'I' && data[2] == 42 && data[3] == 0) ||
                (data[0] == (byte)'M' && data[1] == (byte)'M' && data[2] == 0 && data[3] == 42));
            if (jpeg && (extension == ".jpg" || extension == ".jpeg")) return "image/jpeg";
            if (png && extension == ".png") return "image/png";
            if (gif && extension == ".gif") return "image/gif";
            if (bmp && extension == ".bmp") return "image/bmp";
            if (tiff && (extension == ".tif" || extension == ".tiff")) return "image/tiff";
            throw new InvalidDataException("فقط تصویرهای JPEG، PNG، GIF، BMP و TIFF با پسوند و محتوای سازگار پذیرفته می‌شوند.");
        }

        private static string CreateRequiredBackup()
        {
            try { return DatabaseBackupService.CreateBackup(); }
            catch (Exception ex) { throw new InvalidOperationException("برای تغییر تصویر محلی، تهیه نسخه پشتیبان الزامی است؛ چیزی تغییر نکرد.", ex); }
        }

        private static void DemandOwnerAccess(EvidenceOwnerType ownerType, bool write)
        {
            if (ownerType == EvidenceOwnerType.Weighbridge)
                UserSecurityService.Demand(write ? AppPermission.EditWeighbridgeLedger : AppPermission.ViewWeighbridgeLedger);
            else if (ownerType == EvidenceOwnerType.Payment)
                UserSecurityService.Demand(write ? AppPermission.ManagePayments : AppPermission.ViewInvoices);
            else if (ownerType == EvidenceOwnerType.MiscPurchasePayment)
                UserSecurityService.Demand(write ? AppPermission.EditMiscPurchases : AppPermission.ViewMiscPurchases);
        }

        private static string OwnerName(EvidenceOwnerType ownerType)
        {
            switch (ownerType)
            {
                case EvidenceOwnerType.Weighbridge: return "WEIGHBRIDGE";
                case EvidenceOwnerType.Payment: return "PAYMENT";
                case EvidenceOwnerType.BankTransaction: return "BANK_TRANSACTION";
                case EvidenceOwnerType.MiscPurchasePayment: return "MISC_PURCHASE_PAYMENT";
                default: throw new ArgumentOutOfRangeException(nameof(ownerType));
            }
        }

        private static string KindName(EvidenceAttachmentKind kind)
        {
            switch (kind)
            {
                case EvidenceAttachmentKind.Settlement: return "SETTLEMENT";
                case EvidenceAttachmentKind.Receipt: return "RECEIPT";
                default: throw new ArgumentOutOfRangeException(nameof(kind));
            }
        }

        private static string Exact(decimal value) => value.ToString(CultureInfo.InvariantCulture);

        private static void ValidateReceiptOwner(SQLiteConnection connection, SQLiteTransaction transaction, EvidenceOwnerType ownerType, string ownerId)
        {
            using (var command = connection.CreateCommand())
            {
                command.Transaction = transaction;
                if (ownerType == EvidenceOwnerType.BankTransaction)
                {
                    command.CommandText = "SELECT 1 FROM BankTransactions WHERE TransactionId=@id";
                    command.Parameters.AddWithValue("@id", ownerId);
                    if (command.ExecuteScalar() == null) throw new InvalidOperationException("تراکنش بانکی برای پیوند تصویر پیدا نشد؛ ابتدا تراکنش را ثبت کنید.");
                    return;
                }
                if (ownerType == EvidenceOwnerType.MiscPurchasePayment)
                {
                    command.CommandText = "SELECT 1 FROM MiscellaneousPurchasePayments WHERE EvidenceKey=@id LIMIT 1";
                    command.Parameters.AddWithValue("@id", ownerId);
                    if (command.ExecuteScalar() == null) throw new InvalidOperationException("ردیف پرداخت خرید متفرقه برای پیوند رسید پیدا نشد؛ ابتدا پرداخت‌ها را ثبت و بازخوانی کنید.");
                    return;
                }
                if (ownerType != EvidenceOwnerType.Payment)
                    throw new ArgumentException("نوع پیوست رسید معتبر نیست.", nameof(ownerType));
                command.CommandText = "SELECT 1 FROM Payments WHERE EvidenceKey=@id LIMIT 1";
                command.Parameters.AddWithValue("@id", ownerId);
                if (command.ExecuteScalar() != null) return;
                Guid parsed;
                if (!Guid.TryParseExact(ownerId, "N", out parsed))
                    throw new InvalidOperationException("شناسه پرداخت برای پیوند تصویر معتبر نیست.");
            }
        }

        private static string ReadAttachmentHash(SQLiteConnection connection, SQLiteTransaction transaction,
            EvidenceOwnerType ownerType, string ownerId, EvidenceAttachmentKind kind)
        {
            using (var command = connection.CreateCommand())
            {
                command.Transaction = transaction;
                command.CommandText = "SELECT Sha256 FROM EvidenceAttachments WHERE OwnerType=@owner AND OwnerId=@id AND AttachmentKind=@kind";
                command.Parameters.AddWithValue("@owner", OwnerName(ownerType));
                command.Parameters.AddWithValue("@id", ownerId);
                command.Parameters.AddWithValue("@kind", KindName(kind));
                return Convert.ToString(command.ExecuteScalar(), CultureInfo.InvariantCulture) ?? "";
            }
        }

        private static void WriteAttachment(SQLiteConnection connection, SQLiteTransaction transaction,
            EvidenceOwnerType ownerType, string ownerId, EvidenceAttachmentKind kind, PreparedImage image, string now)
        {
            using (var delete = connection.CreateCommand())
            {
                delete.Transaction = transaction;
                delete.CommandText = "DELETE FROM EvidenceAttachments WHERE OwnerType=@owner AND OwnerId=@id AND AttachmentKind=@kind";
                delete.Parameters.AddWithValue("@owner", OwnerName(ownerType));
                delete.Parameters.AddWithValue("@id", ownerId);
                delete.Parameters.AddWithValue("@kind", KindName(kind));
                delete.ExecuteNonQuery();
            }
            using (var command = connection.CreateCommand())
            {
                command.Transaction = transaction;
                command.CommandText = @"INSERT INTO EvidenceAttachments
(AttachmentId,OwnerType,OwnerId,AttachmentKind,OriginalFileName,ContentType,SizeBytes,Sha256,ImageData,CreatedAt,UpdatedAt)
VALUES(@attachment,@owner,@id,@kind,@file,@content,@size,@hash,@data,@now,@now)";
                command.Parameters.AddWithValue("@attachment", Guid.NewGuid().ToString("N"));
                command.Parameters.AddWithValue("@owner", OwnerName(ownerType));
                command.Parameters.AddWithValue("@id", ownerId);
                command.Parameters.AddWithValue("@kind", KindName(kind));
                command.Parameters.AddWithValue("@file", image.FileName);
                command.Parameters.AddWithValue("@content", image.ContentType);
                command.Parameters.AddWithValue("@size", image.Bytes.LongLength);
                command.Parameters.AddWithValue("@hash", image.Sha256);
                command.Parameters.Add("@data", DbType.Binary).Value = image.Bytes;
                command.Parameters.AddWithValue("@now", now);
                command.ExecuteNonQuery();
            }
        }

        private static void DeleteAttachment(SQLiteConnection connection, SQLiteTransaction transaction,
            EvidenceOwnerType ownerType, string ownerId, EvidenceAttachmentKind kind)
        {
            using (var command = connection.CreateCommand())
            {
                command.Transaction = transaction;
                command.CommandText = "DELETE FROM EvidenceAttachments WHERE OwnerType=@owner AND OwnerId=@id AND AttachmentKind=@kind";
                command.Parameters.AddWithValue("@owner", OwnerName(ownerType));
                command.Parameters.AddWithValue("@id", ownerId);
                command.Parameters.AddWithValue("@kind", KindName(kind));
                command.ExecuteNonQuery();
            }
        }

        private static void AuditReceiptChange(SQLiteConnection connection, SQLiteTransaction transaction,
            EvidenceOwnerType ownerType, string ownerId, string beforeHash, string afterHash, string now, bool removed)
        {
            if (ownerType == EvidenceOwnerType.BankTransaction)
            {
                WriteOperationEvent(connection, transaction, "BANK_TRANSACTION_EVIDENCE", ownerId,
                    removed ? "حذف تصویر رسید تراکنش بانکی" : "ثبت / جایگزینی تصویر رسید تراکنش بانکی",
                    beforeHash, afterHash, now, "BankLedger", "BankTransaction");
                using (var update = connection.CreateCommand())
                {
                    update.Transaction = transaction;
                    update.CommandText = "UPDATE BankTransactions SET UpdatedAt=@now WHERE TransactionId=@id";
                    update.Parameters.AddWithValue("@now", now);
                    update.Parameters.AddWithValue("@id", ownerId);
                    update.ExecuteNonQuery();
                }
                return;
            }
            if (ownerType == EvidenceOwnerType.MiscPurchasePayment)
            {
                WriteOperationEvent(connection, transaction, "MISC_PURCHASE_PAYMENT_EVIDENCE", ownerId,
                    removed ? "حذف تصویر رسید ردیف پرداخت خرید متفرقه" : "ثبت / جایگزینی تصویر رسید ردیف پرداخت خرید متفرقه",
                    beforeHash, afterHash, now, "misc-purchase-ledger", "MiscellaneousPurchasePayment");
                return;
            }
            if (ownerType == EvidenceOwnerType.Payment)
            {
                using (var find = connection.CreateCommand())
                {
                    find.Transaction = transaction;
                    find.CommandText = "SELECT InvoiceUid FROM Payments WHERE EvidenceKey=@id LIMIT 1";
                    find.Parameters.AddWithValue("@id", ownerId);
                    object value = find.ExecuteScalar();
                    if (value == null || value == DBNull.Value) return;
                    string invoiceUid = Convert.ToString(value, CultureInfo.InvariantCulture);
                    using (var history = connection.CreateCommand())
                    {
                        history.Transaction = transaction;
                        history.CommandText = "INSERT INTO InvoiceHistory(InvoiceUid,Event,Details,CreatedAt) VALUES(@uid,'PAYMENT_EVIDENCE',@details,@now)";
                        history.Parameters.AddWithValue("@uid", invoiceUid);
                        history.Parameters.AddWithValue("@details", (removed ? "حذف تصویر رسید پرداخت" : "ثبت / جایگزینی تصویر رسید پرداخت") + "; Before=" + beforeHash + "; After=" + afterHash);
                        history.Parameters.AddWithValue("@now", now);
                        history.ExecuteNonQuery();
                    }
                    using (var update = connection.CreateCommand())
                    {
                        update.Transaction = transaction;
                        update.CommandText = "UPDATE Invoices SET UpdatedAt=@now WHERE Uid=@uid";
                        update.Parameters.AddWithValue("@now", now);
                        update.Parameters.AddWithValue("@uid", invoiceUid);
                        update.ExecuteNonQuery();
                    }
                }
            }
        }

        private static void WriteOperationEvent(SQLiteConnection connection, SQLiteTransaction transaction,
            string eventType, string referenceId, string description, string beforeHash, string afterHash, string now,
            string module = "Weighbridge", string referenceType = "WeighbridgeRow")
        {
            using (var command = connection.CreateCommand())
            {
                command.Transaction = transaction;
                command.CommandText = @"INSERT INTO OperationEvents
(CreatedAt,EventType,Module,ReferenceType,ReferenceID,Actor,Description,BeforeHash,AfterHash,Warning)
VALUES(@created,@type,@module,@referenceType,@reference,@actor,@description,@before,@after,'')";
                command.Parameters.AddWithValue("@created", now);
                command.Parameters.AddWithValue("@type", eventType);
                command.Parameters.AddWithValue("@module", module);
                command.Parameters.AddWithValue("@referenceType", referenceType);
                command.Parameters.AddWithValue("@reference", referenceId);
                command.Parameters.AddWithValue("@actor", Environment.UserName ?? "");
                command.Parameters.AddWithValue("@description", description);
                command.Parameters.AddWithValue("@before", string.IsNullOrWhiteSpace(beforeHash) ? (object)DBNull.Value : beforeHash);
                command.Parameters.AddWithValue("@after", string.IsNullOrWhiteSpace(afterHash) ? (object)DBNull.Value : afterHash);
                command.ExecuteNonQuery();
            }
        }

        private static string Snapshot(string recordId)
        {
            using (var connection = Database.Open()) return Snapshot(connection, null, recordId);
        }

        private static string Snapshot(SQLiteConnection connection, SQLiteTransaction transaction, string recordId)
        {
            var text = new StringBuilder();
            using (var row = connection.CreateCommand())
            {
                row.Transaction = transaction;
                row.CommandText = @"SELECT w.RecordID,w.OperationDisplay,w.PayloadHash,w.UpdatedAt,w.InvoiceUid,
COALESCE(i.UpdatedAt,''),COALESCE(i.Status,'')
FROM WeighbridgeRows w LEFT JOIN Invoices i ON i.Uid=w.InvoiceUid WHERE w.RecordID=@id";
                row.Parameters.AddWithValue("@id", recordId);
                using (var reader = row.ExecuteReader())
                {
                    if (!reader.Read()) throw new InvalidOperationException("ردیف باسکول برای صافی پیدا نشد.");
                    for (int i = 0; i < reader.FieldCount; i++) AppendPart(text, reader.IsDBNull(i) ? "" : Convert.ToString(reader[i], CultureInfo.InvariantCulture));
                }
            }
            using (var invoiceLines = connection.CreateCommand())
            {
                invoiceLines.Transaction = transaction;
                invoiceLines.CommandText = @"SELECT l.SortOrder,l.ProductName,l.BasketName,COALESCE(l.BasketCount,0),
COALESCE(l.BillableNetWeightExact,CAST(l.BillableNetWeight AS TEXT)),
COALESCE(l.PriceExact,CAST(l.Price AS TEXT))
FROM InvoiceLines l JOIN WeighbridgeRows w ON w.RecordID=l.WeighbridgeRecordId
WHERE w.RecordID=@id ORDER BY l.SortOrder,l.Id";
                invoiceLines.Parameters.AddWithValue("@id", recordId);
                using (var reader = invoiceLines.ExecuteReader())
                    while (reader.Read())
                    {
                        text.Append("INVOICE_LINE|");
                        for (int i = 0; i < reader.FieldCount; i++) AppendPart(text, reader.IsDBNull(i) ? "" : Convert.ToString(reader[i], CultureInfo.InvariantCulture));
                    }
            }
            using (var command = connection.CreateCommand())
            {
                command.Transaction = transaction;
                command.CommandText = "SELECT Grade,Packaging,QuantityExact,WeightKgExact,PriceExact,RawOcrText FROM WeighbridgeSettlementLines WHERE RecordID=@id ORDER BY SortOrder,Id";
                command.Parameters.AddWithValue("@id", recordId);
                using (var reader = command.ExecuteReader())
                    while (reader.Read())
                    {
                        text.Append("LINE|");
                        for (int i = 0; i < reader.FieldCount; i++) AppendPart(text, reader.IsDBNull(i) ? "" : Convert.ToString(reader[i], CultureInfo.InvariantCulture));
                    }
            }
            using (var command = connection.CreateCommand())
            {
                command.Transaction = transaction;
                command.CommandText = "SELECT AttachmentId,Sha256,UpdatedAt FROM EvidenceAttachments WHERE OwnerType='WEIGHBRIDGE' AND OwnerId=@id AND AttachmentKind='SETTLEMENT'";
                command.Parameters.AddWithValue("@id", recordId);
                using (var reader = command.ExecuteReader())
                    if (reader.Read())
                    {
                        text.Append("IMAGE|");
                        for (int i = 0; i < reader.FieldCount; i++) AppendPart(text, Convert.ToString(reader[i], CultureInfo.InvariantCulture));
                    }
            }
            return Hash(Encoding.UTF8.GetBytes(text.ToString()));
        }

        private static void EnsureOutbound(SQLiteConnection connection, SQLiteTransaction transaction, string recordId)
        {
            using (var command = connection.CreateCommand())
            {
                command.Transaction = transaction;
                command.CommandText = "SELECT OperationDisplay FROM WeighbridgeRows WHERE RecordID=@id";
                command.Parameters.AddWithValue("@id", recordId);
                string operation = Convert.ToString(command.ExecuteScalar(), CultureInfo.InvariantCulture);
                if (!string.Equals(operation, "فروش", StringComparison.Ordinal))
                    throw new InvalidOperationException("تصویر صافی فقط برای یک ردیف خروجی/فروش موجود ذخیره می‌شود.");
            }
        }

        private static void AppendPart(StringBuilder builder, string value)
        {
            string text = value ?? "";
            builder.Append(text.Length.ToString(CultureInfo.InvariantCulture)).Append(':').Append(text).Append('|');
        }

        private static string Hash(byte[] bytes)
        {
            using (SHA256 hash = SHA256.Create())
                return BitConverter.ToString(hash.ComputeHash(bytes ?? new byte[0])).Replace("-", "");
        }
    }
}
