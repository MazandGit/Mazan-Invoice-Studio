using System;
using System.Data;
using System.Data.SQLite;
using System.Globalization;
using System.IO;

namespace MazandashtInvoiceStudio.Services
{
    /// <summary>v20 adds stable invoice-line identities, real weighbridge source links,
    /// itemized miscellaneous costs, and monthly employee-work ledger tables.</summary>
    internal static class BusinessOperationsUpgrade
    {
        internal const int Version = 20;

        internal static void Migrate()
        {
            int version = ReadVersion();
            if (version > Database.CurrentSchemaVersion)
                throw new InvalidOperationException("پایگاه داده متعلق به نسخهٔ جدیدتری است؛ این نسخه اجازهٔ تغییر آن را ندارد.");
            if (version < 19)
                throw new InvalidOperationException("برای ارتقای دفاتر عملیاتی، مهاجرت‌های نسخهٔ ۱ تا ۱۹ باید کامل باشند.");
            if (version >= Version)
            {
                ValidateObjects();
                return;
            }

            string backupPath = Path.Combine(DatabaseBackupService.BackupDirectory,
                "BeforeBusinessOperations-v20-" + DateTime.UtcNow.ToString("yyyyMMdd-HHmmss-fffffff", CultureInfo.InvariantCulture) + ".db");
            try { DatabaseBackupService.CreateBackup(backupPath); }
            catch (Exception ex)
            {
                throw new InvalidOperationException("برای افزودن کارکرد کارکنان، ریز هزینه‌ها و پیوند خواندنی باسکول، تهیهٔ پشتیبان الزامی است؛ مهاجرت متوقف شد.", ex);
            }

            using (var connection = Database.Open())
            using (var transaction = connection.BeginTransaction(IsolationLevel.Serializable))
            using (var command = connection.CreateCommand())
            {
                command.Transaction = transaction;
                command.CommandText = "SELECT COALESCE(MAX(Version),0) FROM SchemaMigrations";
                version = Convert.ToInt32(command.ExecuteScalar(), CultureInfo.InvariantCulture);
                if (version > Database.CurrentSchemaVersion)
                    throw new InvalidOperationException("پایگاه داده هنگام مهاجرت به نسخهٔ جدیدتری تغییر کرد.");
                if (version >= Version)
                {
                    transaction.Commit();
                    ValidateObjects();
                    return;
                }
                if (version != 19)
                    throw new InvalidOperationException("برای افزودن دفاتر عملیاتی، نسخهٔ ۱۹ باید کامل باشد.");

                command.CommandText = @"
ALTER TABLE InvoiceLines ADD COLUMN LineUid TEXT NOT NULL DEFAULT '';
UPDATE InvoiceLines SET LineUid=lower(hex(randomblob(16))) WHERE length(trim(LineUid))=0;
CREATE UNIQUE INDEX UX_InvoiceLines_LineUid ON InvoiceLines(InvoiceUid,LineUid);

CREATE TABLE InvoiceWeighbridgeSources(
    InvoiceUid TEXT NOT NULL REFERENCES Invoices(Uid) ON DELETE CASCADE,
    RecordID TEXT NOT NULL REFERENCES WeighbridgeRows(RecordID) ON DELETE RESTRICT,
    SortOrder INTEGER NOT NULL,
    ProductDisplaySnapshot TEXT NOT NULL,
    GrossWeightExact TEXT NOT NULL,
    PayloadHash TEXT NOT NULL,
    LinkedAt TEXT NOT NULL,
    LinkedBy TEXT NOT NULL DEFAULT '',
    PRIMARY KEY(InvoiceUid,RecordID),
    UNIQUE(RecordID),
    CHECK(CAST(GrossWeightExact AS REAL)>0),
    CHECK(length(trim(PayloadHash))>0)
);
CREATE INDEX IX_InvoiceWeighbridgeSources_InvoiceSort ON InvoiceWeighbridgeSources(InvoiceUid,SortOrder,RecordID);
INSERT INTO InvoiceWeighbridgeSources(InvoiceUid,RecordID,SortOrder,ProductDisplaySnapshot,GrossWeightExact,PayloadHash,LinkedAt,LinkedBy)
SELECT w.InvoiceUid,w.RecordID,0,w.ProductDisplay,w.GrossWeightExact,w.PayloadHash,w.UpdatedAt,''
FROM WeighbridgeRows w
WHERE w.InvoiceUid IS NOT NULL AND length(trim(w.PayloadHash))>0 AND CAST(w.GrossWeightExact AS REAL)>0;

CREATE TABLE MiscellaneousPurchaseLines(
    LineId INTEGER PRIMARY KEY AUTOINCREMENT,
    DocumentUid TEXT NOT NULL REFERENCES MiscellaneousPurchaseDocuments(Uid) ON DELETE CASCADE,
    SortOrder INTEGER NOT NULL,
    Category TEXT NOT NULL,
    Description TEXT NOT NULL,
    Amount REAL NOT NULL CHECK(Amount>0),
    AmountExact TEXT NOT NULL CHECK(CAST(AmountExact AS REAL)>0),
    CreatedAt TEXT NOT NULL,
    UpdatedAt TEXT NOT NULL,
    CHECK(length(trim(Category))>0),
    CHECK(length(trim(Description))>0)
);
CREATE INDEX IX_MiscPurchaseLines_DocumentSort ON MiscellaneousPurchaseLines(DocumentUid,SortOrder,LineId);
INSERT INTO MiscellaneousPurchaseLines(DocumentUid,SortOrder,Category,Description,Amount,AmountExact,CreatedAt,UpdatedAt)
SELECT d.Uid,0,'عمومی',d.Description,d.Total,d.TotalExact,d.CreatedAt,d.UpdatedAt
FROM MiscellaneousPurchaseDocuments d
WHERE NOT EXISTS(SELECT 1 FROM MiscellaneousPurchaseLines l WHERE l.DocumentUid=d.Uid);

CREATE TABLE EmployeeWorkGroups(
    GroupId INTEGER PRIMARY KEY AUTOINCREMENT,
    Name TEXT NOT NULL,
    ForemanEmployeeId INTEGER NOT NULL REFERENCES Employees(Id) ON DELETE RESTRICT,
    MaleDayRateExact TEXT NOT NULL CHECK(CAST(MaleDayRateExact AS REAL)>=0),
    FemaleDayRateExact TEXT NOT NULL CHECK(CAST(FemaleDayRateExact AS REAL)>=0),
    OvertimeHourlyRateExact TEXT NOT NULL CHECK(CAST(OvertimeHourlyRateExact AS REAL)>=0),
    Currency TEXT NOT NULL CHECK(Currency IN ('تومان','ریال')),
    IsActive INTEGER NOT NULL DEFAULT 1 CHECK(IsActive IN (0,1)),
    CreatedAt TEXT NOT NULL,
    UpdatedAt TEXT NOT NULL,
    UNIQUE(ForemanEmployeeId,Name),
    CHECK(length(trim(Name))>0)
);
CREATE INDEX IX_EmployeeWorkGroups_ForemanActive ON EmployeeWorkGroups(ForemanEmployeeId,IsActive,Name);
CREATE TABLE EmployeeWorkEntries(
    EntryId TEXT PRIMARY KEY NOT NULL,
    GroupId INTEGER NOT NULL REFERENCES EmployeeWorkGroups(GroupId) ON DELETE RESTRICT,
    ForemanEmployeeId INTEGER NOT NULL REFERENCES Employees(Id) ON DELETE RESTRICT,
    GroupNameSnapshot TEXT NOT NULL,
    ForemanCodeSnapshot TEXT NOT NULL,
    ForemanNameSnapshot TEXT NOT NULL,
    WorkDate TEXT NOT NULL,
    PeriodKey TEXT NOT NULL,
    MalePersonDaysExact TEXT NOT NULL CHECK(CAST(MalePersonDaysExact AS REAL)>=0),
    FemalePersonDaysExact TEXT NOT NULL CHECK(CAST(FemalePersonDaysExact AS REAL)>=0),
    OvertimeHoursExact TEXT NOT NULL CHECK(CAST(OvertimeHoursExact AS REAL)>=0),
    MaleDayRateExact TEXT NOT NULL CHECK(CAST(MaleDayRateExact AS REAL)>=0),
    FemaleDayRateExact TEXT NOT NULL CHECK(CAST(FemaleDayRateExact AS REAL)>=0),
    OvertimeHourlyRateExact TEXT NOT NULL CHECK(CAST(OvertimeHourlyRateExact AS REAL)>=0),
    GrossAmountExact TEXT NOT NULL CHECK(CAST(GrossAmountExact AS REAL)>=0),
    GuaranteeAmountExact TEXT NOT NULL CHECK(CAST(GuaranteeAmountExact AS REAL)>=0),
    PayCapExact TEXT NOT NULL CHECK(CAST(PayCapExact AS REAL)>=0),
    Currency TEXT NOT NULL CHECK(Currency IN ('تومان','ریال')),
    Notes TEXT NOT NULL DEFAULT '',
    CreatedAt TEXT NOT NULL,
    UpdatedAt TEXT NOT NULL,
    CreatedBy TEXT NOT NULL DEFAULT '',
    UpdatedBy TEXT NOT NULL DEFAULT '',
    CHECK(length(trim(EntryId))>0),
    CHECK(length(WorkDate)=10),
    CHECK(length(PeriodKey)=7),
    CHECK(CAST(GuaranteeAmountExact AS REAL)<=CAST(GrossAmountExact AS REAL)+0.00000001),
    CHECK(CAST(PayCapExact AS REAL)<=CAST(GrossAmountExact AS REAL)+0.00000001)
);
CREATE INDEX IX_EmployeeWorkEntries_PeriodForeman ON EmployeeWorkEntries(PeriodKey,ForemanEmployeeId,WorkDate,EntryId);
CREATE INDEX IX_EmployeeWorkEntries_GroupDate ON EmployeeWorkEntries(GroupId,WorkDate,EntryId);
CREATE TABLE EmployeeLedgerPayments(
    Id INTEGER PRIMARY KEY AUTOINCREMENT,
    PaymentKey TEXT NOT NULL UNIQUE,
    ForemanEmployeeId INTEGER NOT NULL REFERENCES Employees(Id) ON DELETE RESTRICT,
    PeriodKey TEXT NOT NULL,
    PaymentDate TEXT NOT NULL,
    Amount REAL NOT NULL CHECK(Amount>0),
    AmountExact TEXT NOT NULL CHECK(CAST(AmountExact AS REAL)>0),
    Currency TEXT NOT NULL CHECK(Currency IN ('تومان','ریال')),
    Method TEXT NOT NULL,
    ConfirmationState TEXT NOT NULL CHECK(ConfirmationState IN ('pending','confirmed')),
    Notes TEXT NOT NULL DEFAULT '',
    CreatedAt TEXT NOT NULL,
    UpdatedAt TEXT NOT NULL,
    CreatedBy TEXT NOT NULL DEFAULT '',
    CHECK(length(trim(PaymentKey))>0),
    CHECK(length(PeriodKey)=7),
    CHECK(length(PaymentDate)=10),
    CHECK(length(trim(Method))>0)
);
CREATE INDEX IX_EmployeeLedgerPayments_PeriodForeman ON EmployeeLedgerPayments(PeriodKey,ForemanEmployeeId,PaymentDate,Id);
CREATE TABLE EmployeeWorkEvents(
    Id INTEGER PRIMARY KEY AUTOINCREMENT,
    EntityType TEXT NOT NULL CHECK(EntityType IN ('GROUP','WORK_ENTRY','PAYMENT')),
    EntityId TEXT NOT NULL,
    EventType TEXT NOT NULL,
    Actor TEXT NOT NULL DEFAULT '',
    BeforeSnapshot TEXT NOT NULL DEFAULT '',
    AfterSnapshot TEXT NOT NULL DEFAULT '',
    Details TEXT NOT NULL DEFAULT '',
    CreatedAt TEXT NOT NULL
);
CREATE INDEX IX_EmployeeWorkEvents_EntityDate ON EmployeeWorkEvents(EntityType,EntityId,CreatedAt DESC,Id DESC);

INSERT INTO SchemaMigrations(Version,AppliedAt,Description)
VALUES(20,@date,'Stable invoice-line IDs, immutable actual weighbridge links, itemized costs and employee work ledger');";
                command.Parameters.AddWithValue("@date", DateTime.UtcNow.ToString("o", CultureInfo.InvariantCulture));
                command.ExecuteNonQuery();
                ValidateObjects(connection, transaction);
                command.CommandText = "PRAGMA foreign_key_check";
                using (var reader = command.ExecuteReader())
                    if (reader.Read()) throw new InvalidOperationException("مهاجرت دفاتر عملیاتی پیوندهای پایگاه داده را حفظ نکرد؛ هیچ تغییری ثبت نشد.");
                transaction.Commit();
            }
            ValidateObjects();
        }

        private static int ReadVersion()
        {
            using (var connection = Database.Open())
            using (var command = connection.CreateCommand())
            {
                command.CommandText = "SELECT COALESCE(MAX(Version),0) FROM SchemaMigrations";
                return Convert.ToInt32(command.ExecuteScalar(), CultureInfo.InvariantCulture);
            }
        }

        private static void ValidateObjects(SQLiteConnection connection = null, SQLiteTransaction transaction = null)
        {
            bool ownsConnection = connection == null;
            if (ownsConnection) connection = Database.Open();
            try
            {
                using (var command = connection.CreateCommand())
                {
                    command.Transaction = transaction;
                    command.CommandText = "SELECT COUNT(*) FROM sqlite_master WHERE type='table' AND name IN ('InvoiceWeighbridgeSources','MiscellaneousPurchaseLines','EmployeeWorkGroups','EmployeeWorkEntries','EmployeeLedgerPayments','EmployeeWorkEvents')";
                    if (Convert.ToInt32(command.ExecuteScalar(), CultureInfo.InvariantCulture) != 6)
                        throw new InvalidOperationException("جداول نسخهٔ ۲۰ دفاتر عملیاتی ناقص هستند.");
                    command.CommandText = "SELECT COUNT(*) FROM sqlite_master WHERE type='index' AND name IN ('UX_InvoiceLines_LineUid','IX_InvoiceWeighbridgeSources_InvoiceSort','IX_MiscPurchaseLines_DocumentSort','IX_EmployeeWorkGroups_ForemanActive','IX_EmployeeWorkEntries_PeriodForeman','IX_EmployeeWorkEntries_GroupDate','IX_EmployeeLedgerPayments_PeriodForeman','IX_EmployeeWorkEvents_EntityDate')";
                    if (Convert.ToInt32(command.ExecuteScalar(), CultureInfo.InvariantCulture) != 8)
                        throw new InvalidOperationException("نمایه‌های لازم برای دفاتر عملیاتی نسخهٔ ۲۰ ناقص هستند.");
                    ValidateColumns(connection, transaction, "InvoiceLines", "LineUid");
                    ValidateColumns(connection, transaction, "InvoiceWeighbridgeSources", "InvoiceUid", "RecordID", "SortOrder", "PayloadHash");
                    ValidateColumns(connection, transaction, "MiscellaneousPurchaseLines", "DocumentUid", "Category", "Description", "AmountExact");
                    ValidateColumns(connection, transaction, "EmployeeWorkGroups", "ForemanEmployeeId", "MaleDayRateExact", "FemaleDayRateExact", "OvertimeHourlyRateExact", "Currency", "IsActive");
                    ValidateColumns(connection, transaction, "EmployeeWorkEntries", "EntryId", "GroupId", "ForemanEmployeeId", "PeriodKey", "GrossAmountExact", "GuaranteeAmountExact", "PayCapExact");
                    ValidateColumns(connection, transaction, "EmployeeLedgerPayments", "PaymentKey", "ForemanEmployeeId", "PeriodKey", "AmountExact", "ConfirmationState");
                    ValidateColumns(connection, transaction, "EmployeeWorkEvents", "EntityType", "EntityId", "BeforeSnapshot", "AfterSnapshot", "Actor");
                    command.CommandText = "SELECT COALESCE(MAX(Version),0) FROM SchemaMigrations";
                    if (Convert.ToInt32(command.ExecuteScalar(), CultureInfo.InvariantCulture) < Version)
                        throw new InvalidOperationException("نشانگر مهاجرت دفاتر عملیاتی ثبت نشده است.");
                }
            }
            finally { if (ownsConnection) connection.Dispose(); }
        }

        private static void ValidateColumns(SQLiteConnection connection, SQLiteTransaction transaction, string table, params string[] requiredColumns)
        {
            var columns = new System.Collections.Generic.HashSet<string>(StringComparer.OrdinalIgnoreCase);
            using (var command = connection.CreateCommand())
            {
                command.Transaction = transaction;
                command.CommandText = "PRAGMA table_info(" + table + ")";
                using (var reader = command.ExecuteReader())
                    while (reader.Read()) columns.Add(Convert.ToString(reader["name"], CultureInfo.InvariantCulture));
            }
            foreach (string column in requiredColumns)
                if (!columns.Contains(column))
                    throw new InvalidOperationException("ستون لازم در ساختار نسخهٔ ۲۰ پیدا نشد: " + table + "." + column + ".");
        }
    }
}
