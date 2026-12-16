using System;
using System.Data;
using System.Data.SQLite;
using System.Globalization;
using System.Collections.Generic;
using MazandashtInvoiceStudio.Models;

namespace MazandashtInvoiceStudio.Services
{
    internal static class OperationalFinanceUpgrade
    {
        internal const int Version = 12;
        private const int OperationalLedgerVersion = 11;

        internal static void Migrate()
        {
            int current;
            using (var c = Database.Open())
            using (var check = c.CreateCommand())
            {
                check.CommandText = "SELECT COALESCE(MAX(Version),0) FROM SchemaMigrations";
                current = Convert.ToInt32(check.ExecuteScalar(), CultureInfo.InvariantCulture);
            }
            if (current >= Version) return;
            if (current == OperationalLedgerVersion)
            {
                MigrateRialOnlyCurrencyPolicy();
                return;
            }
            if (current != 10)
                throw new InvalidOperationException("پیش‌نیاز مهاجرت دفترهای عملیاتی و مالی نسخه ۱۱ موجود نیست؛ ساختار دیتابیس تغییر نکرد.");

            // Require a verified backup before any persistent schema change.
            DatabaseBackupService.CreateBackup();

            // Financial and operational values are persisted as invariant decimal TEXT.
            // No currency conversion or floating-point arithmetic is performed in this migration.
            using (var c = Database.Open())
            using (var tx = c.BeginTransaction(IsolationLevel.Serializable))
            {
                Exec(c, tx, @"
CREATE TABLE IF NOT EXISTS BankAccounts(
    Id INTEGER PRIMARY KEY AUTOINCREMENT,
    Code TEXT NOT NULL UNIQUE,
    BankName TEXT NOT NULL,
    AccountTitle TEXT NOT NULL,
    AccountNumber TEXT NOT NULL DEFAULT '',
    Iban TEXT NOT NULL DEFAULT '',
    CurrencyCode TEXT NOT NULL DEFAULT 'IRR',
    OpeningBalanceRialExact TEXT NOT NULL DEFAULT '0',
    OpeningBalanceDate TEXT NOT NULL,
    IsActive INTEGER NOT NULL DEFAULT 1,
    CreatedAt TEXT NOT NULL,
    UpdatedAt TEXT NOT NULL
);
CREATE TABLE IF NOT EXISTS ImportProfiles(
    Id INTEGER PRIMARY KEY AUTOINCREMENT,
    Name TEXT NOT NULL,
    EntityType TEXT NOT NULL,
    FileExtension TEXT NOT NULL DEFAULT '',
    SheetName TEXT NOT NULL DEFAULT '',
    HeaderRow INTEGER NOT NULL DEFAULT 1,
    MappingJson TEXT NOT NULL,
    TransformJson TEXT NOT NULL DEFAULT '{}',
    IsDefault INTEGER NOT NULL DEFAULT 0,
    CreatedAt TEXT NOT NULL,
    UpdatedAt TEXT NOT NULL
);
CREATE INDEX IF NOT EXISTS IX_ImportProfiles_Entity ON ImportProfiles(EntityType,IsDefault);
CREATE TABLE IF NOT EXISTS ImportBatches(
    Uid TEXT PRIMARY KEY,
    FileName TEXT NOT NULL,
    FileSha256 TEXT NOT NULL,
    ProfileId INTEGER REFERENCES ImportProfiles(Id),
    EntityType TEXT NOT NULL,
    StartedAt TEXT NOT NULL,
    CompletedAt TEXT,
    Status TEXT NOT NULL,
    TotalRows INTEGER NOT NULL DEFAULT 0,
    ImportedRows INTEGER NOT NULL DEFAULT 0,
    DuplicateRows INTEGER NOT NULL DEFAULT 0,
    ReviewRows INTEGER NOT NULL DEFAULT 0,
    ErrorRows INTEGER NOT NULL DEFAULT 0
);
CREATE INDEX IF NOT EXISTS IX_ImportBatches_FileHash ON ImportBatches(FileSha256,EntityType);
CREATE TABLE IF NOT EXISTS ImportRows(
    Id INTEGER PRIMARY KEY AUTOINCREMENT,
    BatchUid TEXT NOT NULL REFERENCES ImportBatches(Uid) ON DELETE CASCADE,
    SourceRowNumber INTEGER NOT NULL,
    SourceKey TEXT,
    PayloadHash TEXT NOT NULL,
    RawJson TEXT NOT NULL,
    NormalizedJson TEXT NOT NULL DEFAULT '{}',
    Decision TEXT NOT NULL DEFAULT 'new',
    TargetEntityUid TEXT,
    ErrorText TEXT,
    UNIQUE(BatchUid,SourceRowNumber)
);
CREATE TABLE IF NOT EXISTS DuplicateCandidates(
    Id INTEGER PRIMARY KEY AUTOINCREMENT,
    ImportRowId INTEGER NOT NULL REFERENCES ImportRows(Id) ON DELETE CASCADE,
    CandidateEntityType TEXT NOT NULL,
    CandidateEntityUid TEXT NOT NULL,
    MatchScore INTEGER NOT NULL,
    MatchReason TEXT NOT NULL,
    Resolution TEXT NOT NULL DEFAULT 'pending',
    ResolvedAt TEXT,
    UNIQUE(ImportRowId,CandidateEntityType,CandidateEntityUid)
);
CREATE INDEX IF NOT EXISTS IX_DuplicateCandidates_Resolution ON DuplicateCandidates(Resolution,MatchScore DESC);
CREATE TABLE IF NOT EXISTS WeighbridgeEntries(
    Uid TEXT PRIMARY KEY,
    EntryDate TEXT NOT NULL,
    EntryTime TEXT NOT NULL,
    OperationType TEXT NOT NULL CHECK(OperationType IN ('purchase','sale')),
    Direction TEXT NOT NULL CHECK(Direction IN ('in','out')),
    PlateNumber TEXT NOT NULL DEFAULT '',
    PartyId INTEGER REFERENCES Customers(Id),
    PartyNameSnapshot TEXT NOT NULL DEFAULT '',
    CargoId INTEGER,
    BasketId INTEGER,
    ProductNameSnapshot TEXT NOT NULL DEFAULT '',
    GroupName TEXT NOT NULL DEFAULT '',
    SubgroupName TEXT NOT NULL DEFAULT '',
    BasketCount INTEGER NOT NULL DEFAULT 0 CHECK(BasketCount>=0),
    GrossWeightExact TEXT NOT NULL DEFAULT '0',
    TarePerBasketExact TEXT NOT NULL DEFAULT '0',
    NetWeightExact TEXT NOT NULL DEFAULT '0',
    AmountRialExact TEXT NOT NULL DEFAULT '0',
    Notes TEXT NOT NULL DEFAULT '',
    Status TEXT NOT NULL DEFAULT 'uncomputed'
        CHECK(Status IN ('uncomputed','review','approved','invoiced','voided')),
    InvoiceUid TEXT REFERENCES Invoices(Uid),
    InvoiceLineId INTEGER,
    ImportBatchUid TEXT REFERENCES ImportBatches(Uid),
    TransferUid TEXT REFERENCES Transfers(Uid),
    CreatedAt TEXT NOT NULL,
    UpdatedAt TEXT NOT NULL,
    VoidedAt TEXT,
    VoidReason TEXT
);
CREATE INDEX IF NOT EXISTS IX_Weighbridge_PartyStatusDate ON WeighbridgeEntries(PartyId,Status,EntryDate DESC,EntryTime DESC);
CREATE INDEX IF NOT EXISTS IX_Weighbridge_Invoice ON WeighbridgeEntries(InvoiceUid,InvoiceLineId);
CREATE INDEX IF NOT EXISTS IX_Weighbridge_Transfer ON WeighbridgeEntries(TransferUid);
CREATE INDEX IF NOT EXISTS IX_Weighbridge_PlateDate ON WeighbridgeEntries(PlateNumber,EntryDate DESC);
CREATE TABLE IF NOT EXISTS Transfers(
    Uid TEXT PRIMARY KEY,
    TransferKind TEXT NOT NULL CHECK(TransferKind IN ('goods','bank')),
    TransferDate TEXT NOT NULL,
    TransferTime TEXT NOT NULL,
    FromPartyId INTEGER REFERENCES Customers(Id),
    ToPartyId INTEGER REFERENCES Customers(Id),
    FromBankAccountId INTEGER REFERENCES BankAccounts(Id),
    ToBankAccountId INTEGER REFERENCES BankAccounts(Id),
    CargoId INTEGER,
    BasketId INTEGER,
    ProductNameSnapshot TEXT NOT NULL DEFAULT '',
    BasketCount INTEGER NOT NULL DEFAULT 0,
    GrossWeightExact TEXT NOT NULL DEFAULT '0',
    AmountRialExact TEXT NOT NULL DEFAULT '0',
    FeeRialExact TEXT NOT NULL DEFAULT '0',
    Status TEXT NOT NULL DEFAULT 'posted' CHECK(Status IN ('draft','posted','voided')),
    Notes TEXT NOT NULL DEFAULT '',
    CreatedAt TEXT NOT NULL,
    UpdatedAt TEXT NOT NULL,
    VoidedAt TEXT,
    VoidReason TEXT,
    CHECK((TransferKind='goods' AND FromPartyId IS NOT NULL AND ToPartyId IS NOT NULL) OR
          (TransferKind='bank' AND FromBankAccountId IS NOT NULL AND ToBankAccountId IS NOT NULL))
);
CREATE TABLE IF NOT EXISTS OperationalEntries(
    Uid TEXT PRIMARY KEY,
    EntryDate TEXT NOT NULL,
    EntryTime TEXT NOT NULL,
    OperationType TEXT NOT NULL CHECK(OperationType IN ('purchase','sale','transfer','gratuity','income','scale_debt')),
    Direction TEXT NOT NULL DEFAULT '',
    PartyId INTEGER REFERENCES Customers(Id),
    CounterpartyPartyId INTEGER REFERENCES Customers(Id),
    ProductNameSnapshot TEXT NOT NULL DEFAULT '',
    GroupName TEXT NOT NULL DEFAULT '',
    SubgroupName TEXT NOT NULL DEFAULT '',
    BasketCount INTEGER NOT NULL DEFAULT 0,
    GrossWeightExact TEXT NOT NULL DEFAULT '0',
    AmountRialExact TEXT NOT NULL DEFAULT '0',
    Notes TEXT NOT NULL DEFAULT '',
    Status TEXT NOT NULL DEFAULT 'posted',
    WeighbridgeUid TEXT REFERENCES WeighbridgeEntries(Uid),
    InvoiceUid TEXT REFERENCES Invoices(Uid),
    TransferUid TEXT REFERENCES Transfers(Uid),
    CreatedAt TEXT NOT NULL,
    UpdatedAt TEXT NOT NULL,
    VoidedAt TEXT,
    VoidReason TEXT
);
CREATE INDEX IF NOT EXISTS IX_OperationalEntries_Date ON OperationalEntries(EntryDate DESC,EntryTime DESC);
CREATE INDEX IF NOT EXISTS IX_OperationalEntries_PartyDate ON OperationalEntries(PartyId,EntryDate DESC,EntryTime DESC);
CREATE INDEX IF NOT EXISTS IX_OperationalEntries_Transfer ON OperationalEntries(TransferUid);
CREATE TABLE IF NOT EXISTS BankTransactions(
    Id INTEGER PRIMARY KEY AUTOINCREMENT,
    Uid TEXT NOT NULL UNIQUE,
    BankAccountId INTEGER NOT NULL REFERENCES BankAccounts(Id),
    TransactionDate TEXT NOT NULL,
    TransactionTime TEXT NOT NULL DEFAULT '',
    Direction TEXT NOT NULL CHECK(Direction IN ('in','out')),
    TransactionType TEXT NOT NULL,
    AmountRialExact TEXT NOT NULL,
    BalanceRialExact TEXT,
    SourceCurrencyCode TEXT NOT NULL DEFAULT 'IRR',
    SourceAmountExact TEXT,
    ExchangeRateToRialExact TEXT,
    ExternalReference TEXT NOT NULL DEFAULT '',
    SourceKey TEXT,
    Description TEXT NOT NULL DEFAULT '',
    CounterpartyRaw TEXT NOT NULL DEFAULT '',
    PartyId INTEGER REFERENCES Customers(Id),
    ImportBatchUid TEXT REFERENCES ImportBatches(Uid),
    DuplicateState TEXT NOT NULL DEFAULT 'new',
    TransferUid TEXT REFERENCES Transfers(Uid),
    JournalUid TEXT,
    CreatedAt TEXT NOT NULL
);
CREATE UNIQUE INDEX IF NOT EXISTS UX_BankTransactions_SourceKey
    ON BankTransactions(BankAccountId,SourceKey) WHERE SourceKey IS NOT NULL AND SourceKey<>'';
CREATE INDEX IF NOT EXISTS IX_BankTransactions_AccountDate ON BankTransactions(BankAccountId,TransactionDate DESC,TransactionTime DESC);
CREATE INDEX IF NOT EXISTS IX_BankTransactions_PartyDate ON BankTransactions(PartyId,TransactionDate DESC);
CREATE TABLE IF NOT EXISTS EntityFieldDefinitions(
    Id INTEGER PRIMARY KEY AUTOINCREMENT,
    EntityType TEXT NOT NULL,
    FieldKey TEXT NOT NULL,
    Label TEXT NOT NULL,
    DataType TEXT NOT NULL CHECK(DataType IN ('text','number','money','date','time','boolean','choice')),
    IsRequired INTEGER NOT NULL DEFAULT 0,
    IsActive INTEGER NOT NULL DEFAULT 1,
    SortOrder INTEGER NOT NULL DEFAULT 0,
    OptionsJson TEXT NOT NULL DEFAULT '[]',
    ValidationJson TEXT NOT NULL DEFAULT '{}',
    UNIQUE(EntityType,FieldKey)
);
CREATE TABLE IF NOT EXISTS EntityFieldValues(
    Id INTEGER PRIMARY KEY AUTOINCREMENT,
    DefinitionId INTEGER NOT NULL REFERENCES EntityFieldDefinitions(Id),
    EntityType TEXT NOT NULL,
    EntityUid TEXT NOT NULL,
    TextValue TEXT,
    NumberExact TEXT,
    MoneyRialExact TEXT,
    DateValue TEXT,
    BooleanValue INTEGER,
    UNIQUE(DefinitionId,EntityType,EntityUid)
);
CREATE INDEX IF NOT EXISTS IX_EntityFieldValues_Entity ON EntityFieldValues(EntityType,EntityUid);
CREATE TABLE IF NOT EXISTS AccountingAccounts(
    Id INTEGER PRIMARY KEY AUTOINCREMENT,
    AccountCode TEXT NOT NULL UNIQUE,
    Name TEXT NOT NULL,
    AccountType TEXT NOT NULL CHECK(AccountType IN ('asset','liability','equity','income','expense')),
    ParentId INTEGER REFERENCES AccountingAccounts(Id),
    IsSystem INTEGER NOT NULL DEFAULT 0,
    IsActive INTEGER NOT NULL DEFAULT 1,
    CreatedAt TEXT NOT NULL
);
CREATE TABLE IF NOT EXISTS JournalEntries(
    Uid TEXT PRIMARY KEY,
    EntryDate TEXT NOT NULL,
    Description TEXT NOT NULL,
    SourceType TEXT NOT NULL,
    SourceUid TEXT NOT NULL,
    Status TEXT NOT NULL DEFAULT 'posted' CHECK(Status IN ('draft','posted','reversed')),
    ReversalOfUid TEXT REFERENCES JournalEntries(Uid),
    CreatedAt TEXT NOT NULL,
    CreatedBy TEXT NOT NULL DEFAULT ''
);
CREATE UNIQUE INDEX IF NOT EXISTS UX_JournalEntries_Source
    ON JournalEntries(SourceType,SourceUid) WHERE Status<>'reversed';
CREATE INDEX IF NOT EXISTS IX_JournalEntries_Date ON JournalEntries(EntryDate,Status);
CREATE TABLE IF NOT EXISTS JournalLines(
    Id INTEGER PRIMARY KEY AUTOINCREMENT,
    JournalUid TEXT NOT NULL REFERENCES JournalEntries(Uid) ON DELETE CASCADE,
    LineNumber INTEGER NOT NULL,
    AccountId INTEGER NOT NULL REFERENCES AccountingAccounts(Id),
    PartyId INTEGER REFERENCES Customers(Id),
    BankAccountId INTEGER REFERENCES BankAccounts(Id),
    DebitRialExact TEXT NOT NULL DEFAULT '0',
    CreditRialExact TEXT NOT NULL DEFAULT '0',
    Description TEXT NOT NULL DEFAULT '',
    UNIQUE(JournalUid,LineNumber)
);
CREATE INDEX IF NOT EXISTS IX_JournalLines_Account ON JournalLines(AccountId,JournalUid);
CREATE INDEX IF NOT EXISTS IX_JournalLines_Party ON JournalLines(PartyId,JournalUid);
CREATE INDEX IF NOT EXISTS IX_JournalLines_Bank ON JournalLines(BankAccountId,JournalUid);
CREATE TABLE IF NOT EXISTS ExchangeRates(
    Id INTEGER PRIMARY KEY AUTOINCREMENT,
    FromCurrencyCode TEXT NOT NULL,
    ToCurrencyCode TEXT NOT NULL DEFAULT 'IRR',
    RateToRialExact TEXT NOT NULL,
    EffectiveAt TEXT NOT NULL,
    Source TEXT NOT NULL DEFAULT 'manual',
    Notes TEXT NOT NULL DEFAULT '',
    CreatedAt TEXT NOT NULL,
    UNIQUE(FromCurrencyCode,ToCurrencyCode,EffectiveAt)
);
CREATE INDEX IF NOT EXISTS IX_ExchangeRates_Lookup ON ExchangeRates(FromCurrencyCode,ToCurrencyCode,EffectiveAt DESC);
CREATE TABLE IF NOT EXISTS AuditEvents(
    Id INTEGER PRIMARY KEY AUTOINCREMENT,
    EntityType TEXT NOT NULL,
    EntityUid TEXT NOT NULL,
    EventType TEXT NOT NULL,
    BeforeJson TEXT,
    AfterJson TEXT,
    Reason TEXT NOT NULL DEFAULT '',
    CreatedAt TEXT NOT NULL,
    UserName TEXT NOT NULL DEFAULT ''
);
CREATE INDEX IF NOT EXISTS IX_AuditEvents_Entity ON AuditEvents(EntityType,EntityUid,CreatedAt DESC);
CREATE INDEX IF NOT EXISTS IX_AuditEvents_Date ON AuditEvents(CreatedAt DESC);
INSERT OR IGNORE INTO Settings(Key,Value) VALUES('BaseCurrencyCode','IRR');
INSERT OR IGNORE INTO Settings(Key,Value) VALUES('DisplayCurrencyCode','IRR');
INSERT OR IGNORE INTO Settings(Key,Value) VALUES('DisplayCurrencyDecimals','0');
INSERT OR IGNORE INTO Settings(Key,Value) VALUES('DisplayCurrencySymbol','ریال');
INSERT OR IGNORE INTO AccountingAccounts(AccountCode,Name,AccountType,IsSystem,CreatedAt)
VALUES
('1000','وجوه نقد و بانک','asset',1,@now),
('1100','حساب‌های دریافتنی','asset',1,@now),
('1200','موجودی کالا','asset',1,@now),
('2000','حساب‌های پرداختنی','liability',1,@now),
('3000','سرمایه','equity',1,@now),
('4000','درآمد فروش','income',1,@now),
('4100','سایر درآمدها','income',1,@now),
('5000','بهای تمام‌شده کالای فروش‌رفته','expense',1,@now),
('5100','هزینه حمل و عملیات','expense',1,@now),
('5200','هزینه بانکی','expense',1,@now);
", ("@now", DateTime.UtcNow.ToString("o", CultureInfo.InvariantCulture)));

                using (var q = c.CreateCommand())
                {
                    q.Transaction = tx;
                    q.CommandText = "INSERT INTO SchemaMigrations(Version,AppliedAt,Description) VALUES(@version,@date,@description)";
                    q.Parameters.AddWithValue("@version", OperationalLedgerVersion);
                    q.Parameters.AddWithValue("@date", DateTime.UtcNow.ToString("o", CultureInfo.InvariantCulture));
                    q.Parameters.AddWithValue("@description", "Operational ledger, weighbridge, bank books, flexible imports, custom fields, exchange rates, double-entry journal and audit foundation");
                    q.ExecuteNonQuery();
                }
                ConvertLegacyAmountsToRial(c,tx);
                tx.Commit();
            }
            MigrateRialOnlyCurrencyPolicy();
        }

        private static void MigrateRialOnlyCurrencyPolicy()
        {
            using(var c=Database.Open())using(var check=c.CreateCommand())
            {
                check.CommandText="SELECT COALESCE(MAX(Version),0) FROM SchemaMigrations";
                int current=Convert.ToInt32(check.ExecuteScalar(),CultureInfo.InvariantCulture);
                if(current>=Version)return;
                if(current!=OperationalLedgerVersion)throw new InvalidOperationException("پیش‌نیاز تثبیت واحد پول ریال موجود نیست؛ دیتابیس تغییر نکرد.");
            }
            DatabaseBackupService.CreateBackup();
            using(var c=Database.Open())using(var tx=c.BeginTransaction(IsolationLevel.Serializable))
            {
                Exec(c,tx,@"INSERT OR REPLACE INTO Settings(Key,Value) VALUES('BaseCurrencyCode','IRR');
INSERT OR IGNORE INTO Settings(Key,Value) VALUES
('DisplayCurrencyCode','IRR'),
('DisplayCurrencySymbol','ریال'),
('DisplayCurrencyDecimals','0');
INSERT OR REPLACE INTO Settings(Key,Value) VALUES
('CurrencyUnit','ریال'),
('ConvertCurrencyValues','False')");
                Exec(c,tx,@"INSERT INTO SchemaMigrations(Version,AppliedAt,Description)
VALUES(@version,@date,'Lock persisted and calculation base currency to IRR; allow user-selected read-only display currency and import-only source conversion')",
                    ("@version",Version),("@date",DateTime.UtcNow.ToString("o",CultureInfo.InvariantCulture)));
                tx.Commit();
            }
        }

        internal static void ConvertLegacyAmountsToRial(SQLiteConnection c,SQLiteTransaction tx)
        {
            string defaultCurrency=Setting(c,tx,"CurrencyUnit","تومان");
            if(IsToman(defaultCurrency))
            {
                var products=new List<Tuple<long,decimal>>();
                using(var q=c.CreateCommand())
                {
                    q.Transaction=tx;q.CommandText="SELECT Id,COALESCE(DefaultPriceExact,CAST(DefaultPrice AS TEXT)) FROM Products";
                    using(var r=q.ExecuteReader())while(r.Read())products.Add(Tuple.Create(r.GetInt64(0),DecimalValue(r.GetValue(1))*10m));
                }
                foreach(var item in products)Exec(c,tx,"UPDATE Products SET DefaultPrice=@value,DefaultPriceExact=@exact WHERE Id=@id",("@value",Convert.ToDouble(item.Item2,CultureInfo.InvariantCulture)),("@exact",Exact(item.Item2)),("@id",item.Item1));
                var cargos=new List<Tuple<long,decimal>>();
                using(var q=c.CreateCommand())
                {
                    q.Transaction=tx;q.CommandText="SELECT Id,PriceExact FROM CargoTypes";
                    using(var r=q.ExecuteReader())while(r.Read())cargos.Add(Tuple.Create(r.GetInt64(0),DecimalValue(r.GetValue(1))*10m));
                }
                foreach(var item in cargos)Exec(c,tx,"UPDATE CargoTypes SET PriceExact=@exact WHERE Id=@id",("@exact",Exact(item.Item2)),("@id",item.Item1));
            }

            var invoices=new List<Tuple<string,string,string,string>>();
            using(var q=c.CreateCommand())
            {
                q.Transaction=tx;q.CommandText="SELECT Uid,COALESCE(DiscountAmountExact,CAST(DiscountAmount AS TEXT)),COALESCE(ExtraCostExact,CAST(ExtraCost AS TEXT)),COALESCE(OptionsJson,'') FROM Invoices";
                using(var r=q.ExecuteReader())while(r.Read())invoices.Add(Tuple.Create(r.GetString(0),Convert.ToString(r.GetValue(1),CultureInfo.InvariantCulture),Convert.ToString(r.GetValue(2),CultureInfo.InvariantCulture),Convert.ToString(r.GetValue(3),CultureInfo.InvariantCulture)));
            }
            foreach(var invoice in invoices)
            {
                InvoiceOptions options=InvoiceOptions.FromJson(invoice.Item4);
                if(IsToman(options.Currency))
                {
                    decimal discount=DecimalValue(invoice.Item2)*10m,extra=DecimalValue(invoice.Item3)*10m;
                    Exec(c,tx,"UPDATE Invoices SET DiscountAmount=@discount,DiscountAmountExact=@discountExact,ExtraCost=@extra,ExtraCostExact=@extraExact WHERE Uid=@uid",
                        ("@discount",Convert.ToDouble(discount,CultureInfo.InvariantCulture)),("@discountExact",Exact(discount)),
                        ("@extra",Convert.ToDouble(extra,CultureInfo.InvariantCulture)),("@extraExact",Exact(extra)),("@uid",invoice.Item1));
                    var lines=new List<Tuple<long,decimal,decimal>>();
                    using(var q=c.CreateCommand())
                    {
                        q.Transaction=tx;q.CommandText="SELECT Id,COALESCE(PriceExact,CAST(Price AS TEXT)),COALESCE(AmountExact,CAST(Amount AS TEXT)) FROM InvoiceLines WHERE InvoiceUid=@uid";q.Parameters.AddWithValue("@uid",invoice.Item1);
                        using(var r=q.ExecuteReader())while(r.Read())lines.Add(Tuple.Create(r.GetInt64(0),DecimalValue(r.GetValue(1))*10m,DecimalValue(r.GetValue(2))*10m));
                    }
                    foreach(var line in lines)Exec(c,tx,"UPDATE InvoiceLines SET Price=@price,PriceExact=@priceExact,Amount=@amount,AmountExact=@amountExact WHERE Id=@id",
                        ("@price",Convert.ToDouble(line.Item2,CultureInfo.InvariantCulture)),("@priceExact",Exact(line.Item2)),
                        ("@amount",Convert.ToDouble(line.Item3,CultureInfo.InvariantCulture)),("@amountExact",Exact(line.Item3)),("@id",line.Item1));
                    var payments=new List<Tuple<long,decimal>>();
                    using(var q=c.CreateCommand())
                    {
                        q.Transaction=tx;q.CommandText="SELECT Id,COALESCE(AmountExact,CAST(Amount AS TEXT)) FROM Payments WHERE InvoiceUid=@uid";q.Parameters.AddWithValue("@uid",invoice.Item1);
                        using(var r=q.ExecuteReader())while(r.Read())payments.Add(Tuple.Create(r.GetInt64(0),DecimalValue(r.GetValue(1))*10m));
                    }
                    foreach(var payment in payments)Exec(c,tx,"UPDATE Payments SET Amount=@amount,AmountExact=@exact WHERE Id=@id",
                        ("@amount",Convert.ToDouble(payment.Item2,CultureInfo.InvariantCulture)),("@exact",Exact(payment.Item2)),("@id",payment.Item1));
                    options.Freight*=10m;options.DefaultExtra*=10m;options.MoneyRoundStep*=10m;
                    if(!string.Equals(options.DiscountMode,"percent",StringComparison.OrdinalIgnoreCase))options.DiscountValue*=10m;
                }
                options.Currency="ریال";
                Exec(c,tx,"UPDATE Invoices SET OptionsJson=@json WHERE Uid=@uid",("@json",options.ToJson()),("@uid",invoice.Item1));
            }

            var policies=new List<Tuple<string,string>>();
            using(var q=c.CreateCommand())
            {
                q.Transaction=tx;q.CommandText="SELECT Key,Value FROM Settings WHERE Key LIKE 'DefaultInvoicePolicy%'";
                using(var r=q.ExecuteReader())while(r.Read())policies.Add(Tuple.Create(r.GetString(0),r.GetString(1)));
            }
            foreach(var policy in policies)
            {
                InvoiceOptions options=InvoiceOptions.FromJson(policy.Item2);
                if(IsToman(options.Currency))
                {
                    options.Freight*=10m;options.DefaultExtra*=10m;options.MoneyRoundStep*=10m;
                    if(!string.Equals(options.DiscountMode,"percent",StringComparison.OrdinalIgnoreCase))options.DiscountValue*=10m;
                }
                options.Currency="ریال";
                Exec(c,tx,"UPDATE Settings SET Value=@value WHERE Key=@key",("@value",options.ToJson()),("@key",policy.Item1));
            }
            Exec(c,tx,"INSERT OR REPLACE INTO Settings(Key,Value) VALUES('CurrencyUnit','ریال')");
            Exec(c,tx,"INSERT OR REPLACE INTO Settings(Key,Value) VALUES('ConvertCurrencyValues','False')");
        }

        private static string Setting(SQLiteConnection c,SQLiteTransaction tx,string key,string fallback)
        {
            using(var q=c.CreateCommand()){q.Transaction=tx;q.CommandText="SELECT Value FROM Settings WHERE Key=@key";q.Parameters.AddWithValue("@key",key);object value=q.ExecuteScalar();return value==null||value==DBNull.Value?fallback:Convert.ToString(value,CultureInfo.InvariantCulture);}
        }
        private static bool IsToman(string currency)=>string.Equals((currency??"").Trim(),"تومان",StringComparison.OrdinalIgnoreCase)||string.Equals((currency??"").Trim(),"TOMAN",StringComparison.OrdinalIgnoreCase)||string.Equals((currency??"").Trim(),"IRT",StringComparison.OrdinalIgnoreCase);
        private static decimal DecimalValue(object value)=>Convert.ToDecimal(Convert.ToString(value,CultureInfo.InvariantCulture),CultureInfo.InvariantCulture);
        private static string Exact(decimal value)=>value.ToString(CultureInfo.InvariantCulture);

        private static void Exec(SQLiteConnection c, SQLiteTransaction tx, string sql, params (string, object)[] values)
        {
            using (var q = c.CreateCommand())
            {
                q.Transaction = tx;
                q.CommandText = sql;
                foreach (var value in values)
                    q.Parameters.AddWithValue(value.Item1, value.Item2 ?? DBNull.Value);
                q.ExecuteNonQuery();
            }
        }
    }
}
