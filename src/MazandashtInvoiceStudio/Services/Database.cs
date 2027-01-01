using System;
using System.Collections.Generic;
using System.Data;
using System.Data.SQLite;
using System.Globalization;
using System.IO;
using MazandashtInvoiceStudio.Models;
using MazandashtInvoiceStudio.Core;

namespace MazandashtInvoiceStudio.Services
{
    public static class Database
    {
        internal const int CurrentSchemaVersion = InvoiceLineEventDateUpgrade.Version;

        public static string DataDirectory
        {
            get
            {
                string overridePath = Environment.GetEnvironmentVariable("MAZAN_INVOICE_DATA_DIR");
                return string.IsNullOrWhiteSpace(overridePath)
                    ? Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "Mazandasht", "InvoiceStudio")
                    : Path.GetFullPath(overridePath);
            }
        }
        public static string DbPath => Path.Combine(DataDirectory, "invoices.db");
        private static string ConnectionString => "Data Source=" + DbPath + ";Version=3;Pooling=False;Default Timeout=5;";

        public static void Initialize()
        {
            bool fresh=!File.Exists(DbPath);
            Directory.CreateDirectory(DataDirectory);
            if(File.Exists(DbPath))
            {
                int existingVersion=0;
                using(var check=new SQLiteConnection(ConnectionString+"Read Only=True;"))
                {
                    check.Open();using(var q=check.CreateCommand())
                    {
                        q.CommandText="SELECT COUNT(*) FROM sqlite_master WHERE type='table' AND name='SchemaMigrations'";
                        if(Convert.ToInt32(q.ExecuteScalar())>0) {q.CommandText="SELECT COALESCE(MAX(Version),0) FROM SchemaMigrations";existingVersion=Convert.ToInt32(q.ExecuteScalar());}
                    }
                }
                if(existingVersion>CurrentSchemaVersion)throw new InvalidOperationException("پایگاه داده متعلق به نسخه جدیدتری است؛ این نسخه اجازه تغییر آن را ندارد.");
                if(existingVersion<5)DatabaseBackupService.CreateBackup(Path.Combine(DatabaseBackupService.BackupDirectory,"BeforeUpgrade-"+DateTime.UtcNow.ToString("yyyyMMdd-HHmmss-fffffff")+".db"));
            }
            using (var connection = new SQLiteConnection(ConnectionString))
            {
                connection.Open();
                using (var command = connection.CreateCommand())
                {
                    command.CommandText = @"
PRAGMA foreign_keys=ON;
PRAGMA busy_timeout=5000;
CREATE TABLE IF NOT EXISTS Customers(Id INTEGER PRIMARY KEY AUTOINCREMENT, Code TEXT NOT NULL UNIQUE, Name TEXT NOT NULL, Phone TEXT);
CREATE TABLE IF NOT EXISTS Products(Id INTEGER PRIMARY KEY AUTOINCREMENT, Name TEXT NOT NULL, BasketName TEXT, BasketTareKg REAL NOT NULL DEFAULT 0, DefaultLossPercent REAL NOT NULL DEFAULT 0, DefaultPrice REAL NOT NULL DEFAULT 0, BasketTareKgExact TEXT, DefaultLossPercentExact TEXT, DefaultPriceExact TEXT);
CREATE TABLE IF NOT EXISTS Invoices(Uid TEXT PRIMARY KEY, InvoiceNumber TEXT NOT NULL, IssueDate TEXT NOT NULL, CustomerId INTEGER, CustomerName TEXT NOT NULL, CustomerCode TEXT, CustomerPhone TEXT, DiscountAmount REAL NOT NULL, ExtraCost REAL NOT NULL, RoundingUnit REAL NOT NULL DEFAULT 0, RoundingDirection TEXT NOT NULL DEFAULT 'nearest', Notes TEXT, Status TEXT NOT NULL, CreatedAt TEXT NOT NULL, UpdatedAt TEXT NOT NULL, DiscountAmountExact TEXT, ExtraCostExact TEXT, RoundingUnitExact TEXT);
CREATE TABLE IF NOT EXISTS InvoiceLines(Id INTEGER PRIMARY KEY AUTOINCREMENT, InvoiceUid TEXT NOT NULL REFERENCES Invoices(Uid) ON DELETE CASCADE, SortOrder INTEGER NOT NULL, ProductName TEXT, BasketName TEXT, BasketCount INTEGER, GrossWeight REAL, TarePerBasket REAL, LossPercent REAL, NetWeight REAL, BillableNetWeight REAL, Price REAL, Amount REAL, GrossWeightExact TEXT, TarePerBasketExact TEXT, LossPercentExact TEXT, NetWeightExact TEXT, BillableNetWeightExact TEXT, PriceExact TEXT, AmountExact TEXT);
CREATE TABLE IF NOT EXISTS Payments(Id INTEGER PRIMARY KEY AUTOINCREMENT, InvoiceUid TEXT NOT NULL REFERENCES Invoices(Uid) ON DELETE CASCADE, Method TEXT, Amount REAL, PaymentDate TEXT, Bank TEXT, TrackingCode TEXT, ChequeNumber TEXT, DueDate TEXT, Notes TEXT, AmountExact TEXT);
CREATE TABLE IF NOT EXISTS InvoiceHistory(Id INTEGER PRIMARY KEY AUTOINCREMENT, InvoiceUid TEXT, Event TEXT, Details TEXT, CreatedAt TEXT);
CREATE TABLE IF NOT EXISTS Settings(Key TEXT PRIMARY KEY, Value TEXT);
CREATE TABLE IF NOT EXISTS SchemaMigrations(Version INTEGER PRIMARY KEY, AppliedAt TEXT NOT NULL, Description TEXT NOT NULL);
CREATE TABLE IF NOT EXISTS PaymentMethodCatalog(Id INTEGER PRIMARY KEY AUTOINCREMENT, Name TEXT NOT NULL UNIQUE, IsActive INTEGER NOT NULL DEFAULT 1, SortOrder INTEGER NOT NULL DEFAULT 0);
CREATE TABLE IF NOT EXISTS Banks(Id INTEGER PRIMARY KEY AUTOINCREMENT, Name TEXT NOT NULL UNIQUE, AccountTitle TEXT, AccountNumber TEXT, IsActive INTEGER NOT NULL DEFAULT 1, SortOrder INTEGER NOT NULL DEFAULT 0);
CREATE INDEX IF NOT EXISTS IX_Invoices_CustomerDate ON Invoices(CustomerId, IssueDate);";
                    command.ExecuteNonQuery();
                }
                EnsureColumn(connection, "Invoices", "RoundingUnit", "REAL NOT NULL DEFAULT 0");
                EnsureColumn(connection, "Invoices", "RoundingDirection", "TEXT NOT NULL DEFAULT 'nearest'");
                EnsureColumn(connection, "InvoiceLines", "BillableNetWeight", "REAL NOT NULL DEFAULT 0");

                int schemaVersion = GetSchemaVersion(connection);
                if (schemaVersion < 1)
                {
                    using (var migration = connection.CreateCommand())
                    {
                        migration.CommandText = "INSERT OR IGNORE INTO SchemaMigrations(Version,AppliedAt,Description) VALUES(1,@date,'Baseline schema for invoice studio')";
                        migration.Parameters.AddWithValue("@date", DateTime.UtcNow.ToString("s", CultureInfo.InvariantCulture));
                        migration.ExecuteNonQuery();
                    }
                    schemaVersion = 1;
                }

                if (schemaVersion < 2)
                {
                    bool hasExistingData;
                    using (var count = connection.CreateCommand())
                    {
                        count.CommandText = "SELECT (SELECT COUNT(1) FROM Invoices)+(SELECT COUNT(1) FROM Products)+(SELECT COUNT(1) FROM Payments)";
                        hasExistingData = Convert.ToInt64(count.ExecuteScalar(), CultureInfo.InvariantCulture) > 0;
                    }

                    if (hasExistingData)
                    {
                        string backupPath = Path.Combine(DatabaseBackupService.BackupDirectory,
                            "BeforeDecimalMigration-" + DateTime.UtcNow.ToString("yyyyMMdd-HHmmss", CultureInfo.InvariantCulture) + ".db");
                        try { DatabaseBackupService.CreateBackup(backupPath); }
                        catch (Exception ex)
                        {
                            throw new InvalidOperationException("برای مهاجرت دقت اعشاری، تهیه نسخه پشتیبان الزامی است؛ مهاجرت متوقف شد.", ex);
                        }
                    }

                    using (var transaction = connection.BeginTransaction(IsolationLevel.Serializable))
                    {
                        EnsureColumn(connection, "Products", "BasketTareKgExact", "TEXT", transaction);
                        EnsureColumn(connection, "Products", "DefaultLossPercentExact", "TEXT", transaction);
                        EnsureColumn(connection, "Products", "DefaultPriceExact", "TEXT", transaction);
                        EnsureColumn(connection, "Invoices", "DiscountAmountExact", "TEXT", transaction);
                        EnsureColumn(connection, "Invoices", "ExtraCostExact", "TEXT", transaction);
                        EnsureColumn(connection, "Invoices", "RoundingUnitExact", "TEXT", transaction);
                        EnsureColumn(connection, "InvoiceLines", "GrossWeightExact", "TEXT", transaction);
                        EnsureColumn(connection, "InvoiceLines", "TarePerBasketExact", "TEXT", transaction);
                        EnsureColumn(connection, "InvoiceLines", "LossPercentExact", "TEXT", transaction);
                        EnsureColumn(connection, "InvoiceLines", "NetWeightExact", "TEXT", transaction);
                        EnsureColumn(connection, "InvoiceLines", "BillableNetWeightExact", "TEXT", transaction);
                        EnsureColumn(connection, "InvoiceLines", "PriceExact", "TEXT", transaction);
                        EnsureColumn(connection, "InvoiceLines", "AmountExact", "TEXT", transaction);
                        EnsureColumn(connection, "Payments", "AmountExact", "TEXT", transaction);

                        using (var backfill = connection.CreateCommand())
                        {
                            backfill.Transaction = transaction;
                            backfill.CommandText = @"
UPDATE Products SET BasketTareKgExact=CAST(BasketTareKg AS TEXT) WHERE BasketTareKgExact IS NULL;
UPDATE Products SET DefaultLossPercentExact=CAST(DefaultLossPercent AS TEXT) WHERE DefaultLossPercentExact IS NULL;
UPDATE Products SET DefaultPriceExact=CAST(DefaultPrice AS TEXT) WHERE DefaultPriceExact IS NULL;
UPDATE Invoices SET DiscountAmountExact=CAST(DiscountAmount AS TEXT) WHERE DiscountAmountExact IS NULL;
UPDATE Invoices SET ExtraCostExact=CAST(ExtraCost AS TEXT) WHERE ExtraCostExact IS NULL;
UPDATE Invoices SET RoundingUnitExact=CAST(RoundingUnit AS TEXT) WHERE RoundingUnitExact IS NULL;
UPDATE InvoiceLines SET GrossWeightExact=CAST(GrossWeight AS TEXT) WHERE GrossWeightExact IS NULL;
UPDATE InvoiceLines SET TarePerBasketExact=CAST(TarePerBasket AS TEXT) WHERE TarePerBasketExact IS NULL;
UPDATE InvoiceLines SET LossPercentExact=CAST(LossPercent AS TEXT) WHERE LossPercentExact IS NULL;
UPDATE InvoiceLines SET NetWeightExact=CAST(NetWeight AS TEXT) WHERE NetWeightExact IS NULL;
UPDATE InvoiceLines SET BillableNetWeightExact=CAST(BillableNetWeight AS TEXT) WHERE BillableNetWeightExact IS NULL;
UPDATE InvoiceLines SET PriceExact=CAST(Price AS TEXT) WHERE PriceExact IS NULL;
UPDATE InvoiceLines SET AmountExact=CAST(Amount AS TEXT) WHERE AmountExact IS NULL;
UPDATE Payments SET AmountExact=CAST(Amount AS TEXT) WHERE AmountExact IS NULL;
INSERT OR IGNORE INTO SchemaMigrations(Version,AppliedAt,Description)
VALUES(2,@date,'Add invariant decimal text columns; legacy REAL values backfilled best-effort');";
                            backfill.Parameters.AddWithValue("@date", DateTime.UtcNow.ToString("s", CultureInfo.InvariantCulture));
                            backfill.ExecuteNonQuery();
                        }
                        transaction.Commit();
                    }
                }
            }

            Catalog.Migrate();
            InvoiceUpgrade.Migrate();
            WorkspaceUpgrade.Migrate();
            CatalogPresentationUpgrade.Migrate();
            SettlementUpgrade.Migrate();
            AccountService.Migrate();
            LossUpgrade.Migrate();
            FinancialImport.Migrate();
            WeighbridgeUpgrade.Migrate();
            BankLedgerUpgrade.Migrate();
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
            OperationalRegisterUpgrade.Migrate();
            if(fresh && Environment.GetEnvironmentVariable("MAZAN_INVOICE_SKIP_DEFAULT_CATALOG")!="1")DefaultCatalog.Create();
            Seed("NextInvoiceNo", "1");
            Seed("IssuerName", "مازندشت");
            Seed("IssuerSlogan", "دقت در وزن، شفافیت در حساب");
            Seed("IssuerDescription", "همراه شما در خرید و فروش شفاف و دقیق محصولات کشاورزی.");
            Seed("IssuerSubtitle", "فاکتور فروش / خرید");
            Seed("IssuerAddress", "");
            Seed("IssuerPhone", "");
            Seed("FooterText", "مازندشت | ثبت دقیق، پیگیری روشن؛ سپاس از همراهی شما.");
            ContactDirectoryService.SyncIssuerFromSettings();
            Seed("ArchivePath", "");
            Seed("PrintPaper", "A4");
            Seed("PrintFontSize", "12");
            Seed("PrintRowPadding", "2");
            Seed("PrintMarginMm", "12");
            Seed("CurrencyUnit", "تومان");
            SeedPaymentMethod("نقدی", 0);
            SeedPaymentMethod("انتقال بانکی", 1);
            SeedPaymentMethod("چک", 2);
            SeedPaymentMethod("کارتخوان", 3);
            SeedPaymentMethod("تهاتر", 4);
            SeedPaymentMethod("سایر", 5);
            SeedDefaultBanks();
            MazandashtInvoiceStudio.PaymentMethods.Reload();
            MazandashtInvoiceStudio.BankMethods.Reload();
        }

        private static void SeedPaymentMethod(string name, int sortOrder)
        {
            using (var connection = Open())
            using (var command = connection.CreateCommand())
            {
                command.CommandText = "INSERT OR IGNORE INTO PaymentMethodCatalog(Name,IsActive,SortOrder) VALUES(@name,1,@sortOrder)";
                command.Parameters.AddWithValue("@name", name);
                command.Parameters.AddWithValue("@sortOrder", sortOrder);
                command.ExecuteNonQuery();
            }
        }

        private static void SeedDefaultBanks()
        {
            var banks = new[]
            {
                Tuple.Create("بانک ملی ایران", true),
                Tuple.Create("بانک سپه", true),
                Tuple.Create("بانک ملت", true),
                Tuple.Create("بانک تجارت", true),
                Tuple.Create("بانک صادرات ایران", true),
                Tuple.Create("بانک رفاه کارگران", true),
                Tuple.Create("بانک کشاورزی", true),
                Tuple.Create("بانک مسکن", true),
                Tuple.Create("بانک صنعت و معدن", true),
                Tuple.Create("بانک توسعه صادرات ایران", true),
                Tuple.Create("بانک توسعه تعاون", true),
                Tuple.Create("پست بانک ایران", true),
                Tuple.Create("بانک اقتصاد نوین", true),
                Tuple.Create("بانک پارسیان", true),
                Tuple.Create("بانک پاسارگاد", true),
                Tuple.Create("بانک سامان", true),
                Tuple.Create("بانک کارآفرین", true),
                Tuple.Create("بانک سرمایه", true),
                Tuple.Create("بانک سینا", true),
                Tuple.Create("بانک شهر", true),
                Tuple.Create("بانک دی", true),
                Tuple.Create("بانک گردشگری", true),
                Tuple.Create("بانک ایران زمین", true),
                Tuple.Create("بانک خاورمیانه", true),
                Tuple.Create("بانک قرض‌الحسنه مهر ایران", true),
                Tuple.Create("بانک قرض‌الحسنه رسالت", true),
                Tuple.Create("بانک آینده", true),
                Tuple.Create("بانک ایران و ونزوئلا", true),
                Tuple.Create("مؤسسه اعتباری ملل", true),
                // Historical merged institutions remain available in setup for legacy matching,
                // but are not offered for new payment entries unless an administrator reactivates them.
                Tuple.Create("بانک انصار", false),
                Tuple.Create("بانک قوامین", false),
                Tuple.Create("بانک مهر اقتصاد", false),
                Tuple.Create("بانک حکمت ایرانیان", false),
                Tuple.Create("مؤسسه اعتباری کوثر", false),
                Tuple.Create("مؤسسه اعتباری نور", false),
                Tuple.Create("مؤسسه اعتباری توسعه", false),
                Tuple.Create("مؤسسه اعتباری کاسپین", false),
                Tuple.Create("بانک تات", false)
            };

            using (var connection = Open())
            using (var transaction = connection.BeginTransaction(IsolationLevel.Serializable))
            using (var command = connection.CreateCommand())
            {
                command.Transaction = transaction;
                command.CommandText = "INSERT OR IGNORE INTO Banks(Name,IsActive,SortOrder) VALUES(@name,@active,@order)";
                for (int index = 0; index < banks.Length; index++)
                {
                    command.Parameters.Clear();
                    command.Parameters.AddWithValue("@name", banks[index].Item1);
                    command.Parameters.AddWithValue("@active", banks[index].Item2 ? 1 : 0);
                    command.Parameters.AddWithValue("@order", index);
                    command.ExecuteNonQuery();
                }
                transaction.Commit();
            }
        }

        private static int GetSchemaVersion(SQLiteConnection connection)
        {
            using (var command = connection.CreateCommand())
            {
                command.CommandText = "SELECT COALESCE(MAX(Version),0) FROM SchemaMigrations";
                return Convert.ToInt32(command.ExecuteScalar(), CultureInfo.InvariantCulture);
            }
        }

        private static void EnsureColumn(SQLiteConnection connection, string table, string column,
            string definition, SQLiteTransaction transaction = null)
        {
            bool exists = false;
            using (var command = connection.CreateCommand())
            {
                command.Transaction = transaction;
                command.CommandText = "PRAGMA table_info(" + table + ")";
                using (var reader = command.ExecuteReader())
                    while (reader.Read())
                        if (string.Equals(Convert.ToString(reader["name"]), column, StringComparison.OrdinalIgnoreCase))
                            exists = true;
            }

            if (!exists)
            {
                using (var command = connection.CreateCommand())
                {
                    command.Transaction = transaction;
                    command.CommandText = "ALTER TABLE " + table + " ADD COLUMN " + column + " " + definition;
                    command.ExecuteNonQuery();
                }
            }
        }

        private static void Seed(string key, string value)
        {
            using (var connection = Open())
            using (var command = connection.CreateCommand())
            {
                command.CommandText = "INSERT OR IGNORE INTO Settings(Key,Value) VALUES(@key,@value)";
                command.Parameters.AddWithValue("@key", key);
                command.Parameters.AddWithValue("@value", value);
                command.ExecuteNonQuery();
            }
        }

        public static SQLiteConnection Open()
        {
            var connection = new SQLiteConnection(ConnectionString);
            connection.Open();
            using (var command = connection.CreateCommand())
            {
                command.CommandText = "PRAGMA foreign_keys=ON; PRAGMA busy_timeout=5000;";
                command.ExecuteNonQuery();
            }
            return connection;
        }

        public static string GetSetting(string key, string fallback = "")
        {
            using (var connection = Open())
            using (var command = connection.CreateCommand())
            {
                command.CommandText = "SELECT Value FROM Settings WHERE Key=@key";
                command.Parameters.AddWithValue("@key", key);
                var value = command.ExecuteScalar();
                return value == null || value == DBNull.Value ? fallback : Convert.ToString(value, CultureInfo.InvariantCulture);
            }
        }

        public static void SetSetting(string key, string value)
        {
            using (var connection = Open())
            using (var command = connection.CreateCommand())
            {
                command.CommandText = "INSERT OR REPLACE INTO Settings(Key,Value) VALUES(@key,@value)";
                command.Parameters.AddWithValue("@key", key);
                command.Parameters.AddWithValue("@value", value ?? "");
                command.ExecuteNonQuery();
            }
        }

        public static string ReserveNextInvoiceNumber(DateTime issueDate)
        {
            string year = new PersianCalendar().GetYear(issueDate).ToString(CultureInfo.InvariantCulture);
            using (var connection = Open())
            using (var transaction = connection.BeginTransaction(IsolationLevel.Serializable))
            {
                int next = 1;
                using (var command = connection.CreateCommand())
                {
                    command.Transaction = transaction;
                    command.CommandText = "SELECT Value FROM Settings WHERE Key='NextInvoiceNo'";
                    var value = command.ExecuteScalar();
                    if (value != null && value != DBNull.Value)
                        int.TryParse(Convert.ToString(value, CultureInfo.InvariantCulture), NumberStyles.None, CultureInfo.InvariantCulture, out next);
                }
                if (next < 1) next = 1;

                string number;
                while (true)
                {
                    number = "INV-" + year + "-" + next.ToString("D5", CultureInfo.InvariantCulture);
                    using (var command = connection.CreateCommand())
                    {
                        command.Transaction = transaction;
                        command.CommandText = "SELECT COUNT(1) FROM Invoices WHERE InvoiceNumber=@number";
                        command.Parameters.AddWithValue("@number", number);
                        if (Convert.ToInt32(command.ExecuteScalar(), CultureInfo.InvariantCulture) == 0)
                            break;
                    }
                    next++;
                    if (next == int.MaxValue)
                        throw new InvalidOperationException("ظرفیت شماره‌گذاری فاکتور به پایان رسیده است.");
                }

                using (var command = connection.CreateCommand())
                {
                    command.Transaction = transaction;
                    command.CommandText = "INSERT OR REPLACE INTO Settings(Key,Value) VALUES('NextInvoiceNo',@next)";
                    command.Parameters.AddWithValue("@next", (next + 1).ToString(CultureInfo.InvariantCulture));
                    command.ExecuteNonQuery();
                }

                transaction.Commit();
                return number;
            }
        }

        public static void SaveInvoice(Invoice invoice) => SaveInvoice(invoice, null, null, false);

        internal static void SaveInvoice(Invoice invoice, SQLiteConnection suppliedConnection, SQLiteTransaction suppliedTransaction)
        {
            SaveInvoice(invoice, suppliedConnection, suppliedTransaction, false);
        }

        internal static void SaveInvoiceAfterWeighbridgeUnlink(Invoice invoice)
        {
            SaveInvoice(invoice, null, null, true);
        }

        private static void SaveInvoice(Invoice invoice, SQLiteConnection suppliedConnection, SQLiteTransaction suppliedTransaction, bool allowWeighbridgeUnlink)
        {
            if (invoice == null) throw new ArgumentNullException(nameof(invoice));
            if (invoice.Options == null) invoice.Options = new InvoiceOptions();
            bool purchaseInvoice = string.Equals(invoice.Options.Kind, "purchase", StringComparison.Ordinal);
            if (purchaseInvoice)
            {
                invoice.Options.VehiclePlate = "";
                invoice.Options.DriverName = "";
                invoice.Options.DriverPhone = "";
            }
            UserSecurityService.Demand(AppPermission.EditInvoices);
            // Explicit links/unlinks and complete purchase lines synchronize the weighbridge ledger.
            bool touchesWeighbridge = allowWeighbridgeUnlink || WeighbridgeInvoiceLinkService.RequiresWeighbridgeSync(invoice);
            if (!touchesWeighbridge)
                foreach (InvoiceLine line in invoice.Lines)
                    if (line != null && !string.IsNullOrWhiteSpace(line.WeighbridgeRecordId))
                    {
                        touchesWeighbridge = true;
                        break;
                    }
            if (touchesWeighbridge) UserSecurityService.Demand(AppPermission.EditWeighbridgeLedger);
            if (string.IsNullOrWhiteSpace(invoice.Uid)) throw new InvalidOperationException("شناسه یکتای فاکتور الزامی است.");
            if (string.IsNullOrWhiteSpace(invoice.InvoiceNumber)) throw new InvalidOperationException("شماره فاکتور الزامی است.");
            // Catalog pair compatibility is deliberately rechecked for every status just below.
            bool isDraft=string.Equals(invoice.Status,"پیش‌نویس",StringComparison.Ordinal);
            bool saleInvoice=invoice.Options!=null && !invoice.Options.KindUnconfirmed && invoice.Options.Kind=="sale";
            if (invoice.Payments != null)
                foreach (Payment payment in invoice.Payments)
                    payment?.ValidateChequeNumber();
            if(invoice.ManualNetAmount.HasValue && invoice.ManualNetAmount.Value<0m)
                throw new InvalidOperationException("مبلغ خالص فاکتور فروش نمی‌تواند منفی باشد.");
            if(invoice.InvoiceAmountSnapshot.HasValue && invoice.InvoiceAmountSnapshot.Value<0m)
                throw new InvalidOperationException("Snapshot مبلغ فاکتور فروش نمی‌تواند منفی باشد.");
            if(!isDraft)foreach(var payment in invoice.Payments)payment.Validate();
            invoice.ApplyRounding();
            var calculations=new System.Collections.Generic.List<Core.InvoiceLineCalculationResult>();
            foreach(var row in invoice.Lines)
            {
                if(row.CargoId.HasValue && (!row.BasketId.HasValue || !Catalog.IsAllowed(row.CargoId.Value,row.BasketId.Value)))throw new InvalidOperationException("سبد برای نوع بار مجاز نیست.");
                if((row.GradeSnapshot??"").Length>120 || (row.CargoNameSnapshot??"").Length>200)
                    throw new InvalidOperationException("نام گرید حداکثر ۱۲۰ و نوع محصول حداکثر ۲۰۰ نویسه باشد.");
                if(isDraft)continue;
                if(!string.IsNullOrWhiteSpace(row.CalculationError))throw new InvalidOperationException(row.CalculationError);
                calculations.Add(Core.InvoiceCalculationEngine.Calculate(new Core.InvoiceLineCalculationInput {IncludeDecimals=invoice.Options.CalculateDecimals,GrossWeightKg=row.GrossWeight,BasketCount=row.BasketCount,TarePerBasketKg=row.TarePerBasket,LossPercent=row.LossPercent,AbsoluteLossKg=row.AbsoluteLossKg,UnitPrice=row.Price},row.RoundingStep,row.RoundingDirectionSnapshot=="up"?Core.WeightRoundingDirection.Up:row.RoundingDirectionSnapshot=="down"?Core.WeightRoundingDirection.Down:Core.WeightRoundingDirection.Nearest));
            }
            if(!isDraft)
            {
                var checkedFinancial=invoice.Financial;
                decimal validationDiscount=invoice.DiscountAmount;
                decimal validationExtra=checkedFinancial.Extra+checkedFinancial.FreightCharged;
                if(invoice.Options.Kind=="sale" && invoice.Options.SaleMode=="settlement")
                {
                    validationDiscount=checked(validationDiscount+checkedFinancial.Extra+checkedFinancial.FreightCharged+checkedFinancial.Commission);
                    validationExtra=0m;
                }
                if (!saleInvoice || (!invoice.ManualNetAmount.HasValue && !invoice.InvoiceAmountSnapshot.HasValue))
                    Core.InvoiceCalculationEngine.CalculateTotals(calculations,validationDiscount,validationExtra,System.Linq.Enumerable.Select(invoice.Payments,x=>x.Amount));
            }
            var previousWeighbridgeSnapshots = new List<Tuple<InvoiceLine, string, string, string, string>>();
            foreach (InvoiceLine row in invoice.Lines)
                previousWeighbridgeSnapshots.Add(Tuple.Create(row, row.WeighbridgeRecordId, row.WeighbridgePayloadHashSnapshot,
                    row.WeighbridgeInvoiceUidSnapshot, row.WeighbridgeEventDateFA));

            bool owns = suppliedConnection == null;
            var connection = suppliedConnection ?? Open();
            var transaction = suppliedTransaction ?? connection.BeginTransaction(IsolationLevel.Serializable);
            try
            {
                BankTransactionLedgerService.ValidateInvoiceAllocations(connection, transaction, invoice);
                using(var revision=connection.CreateCommand())
                {
                    revision.Transaction=transaction;revision.CommandText="SELECT COALESCE(MAX(Id),0) FROM InvoiceHistory WHERE InvoiceUid=@uid AND Event='SETTLEMENT_UPDATE'";
                    revision.Parameters.AddWithValue("@uid",invoice.Uid);
                    if(Convert.ToInt64(revision.ExecuteScalar(),CultureInfo.InvariantCulture)!=invoice.SettlementRevision)
                        throw new InvalidOperationException("پرداخت‌های این سند تغییر کرده‌اند؛ سند را دوباره از آرشیو باز کنید تا پرداخت‌های جدید حفظ شوند.");
                }
                bool storedInvoiceExists = false;
                string storedNumber = null;
                string storedStatus = null;
                string storedInvoiceKind = null;
                string storedManualNetAmount = null;
                string storedInvoiceAmountSnapshot = null;
                using (var current = connection.CreateCommand())
                {
                    current.Transaction = transaction;
                    current.CommandText = "SELECT InvoiceNumber,Status,InvoiceKind,ManualNetAmountExact,InvoiceAmountSnapshotExact FROM Invoices WHERE Uid=@uid";
                    current.Parameters.AddWithValue("@uid", invoice.Uid);
                    using (var reader = current.ExecuteReader())
                        if (reader.Read())
                        {
                            storedInvoiceExists = true;
                            storedNumber = reader.IsDBNull(0) ? null : reader.GetString(0);
                            storedStatus = reader.IsDBNull(1) ? "پیش‌نویس" : reader.GetString(1);
                            storedInvoiceKind = reader.IsDBNull(2) ? "unknown" : reader.GetString(2);
                            storedManualNetAmount = reader.IsDBNull(3) ? null : reader.GetString(3);
                            storedInvoiceAmountSnapshot = reader.IsDBNull(4) ? null : reader.GetString(4);
                        }
                }

                bool isNewInvoice = !storedInvoiceExists;
                bool storedDraft = !storedInvoiceExists || string.Equals(storedStatus, "پیش‌نویس", StringComparison.Ordinal);
                bool invoiceNumberChanged = storedInvoiceExists &&
                    !string.Equals(storedNumber, invoice.InvoiceNumber.Trim(), StringComparison.Ordinal);
                bool renamedAfterWeighbridgeHistory = invoiceNumberChanged && storedDraft &&
                    HasWeighbridgeHistoryForInvoice(connection, transaction, invoice.Uid, storedNumber);
                bool paymentsChanged = !ExistingPaymentsMatch(connection, transaction, invoice.Uid, invoice.Payments);
                if (paymentsChanged)
                    UserSecurityService.Demand(AppPermission.ManagePayments);
                if (!isNewInvoice && !storedDraft)
                {
                    UserSecurityService.Demand(AppPermission.EditIssuedInvoices);
                    if (isDraft)
                        throw new InvalidOperationException("وضعیت فاکتور صادرشده از این مسیر به پیش‌نویس بازگردانده نمی‌شود.");
                    if (!string.Equals(invoice.Status, storedStatus, StringComparison.Ordinal))
                        throw new InvalidOperationException("وضعیت فاکتور صادرشده فقط از مسیر ثبت امن چاپ می‌تواند از صادرشده به ارسال‌شده برای چاپ پیش برود؛ وضعیت موجود قابل تنزل یا جایگزینی نیست.");
                }
                if ((isNewInvoice || storedDraft) && !isDraft)
                {
                    if (!string.Equals(invoice.Status, "صادرشده", StringComparison.Ordinal))
                        throw new InvalidOperationException("فقط پیش‌نویس از مسیر صدور می‌تواند به وضعیت «صادرشده» منتقل شود.");
                    UserSecurityService.Demand(AppPermission.IssueInvoices);
                }
                bool issuingSaleInvoice = saleInvoice && !isDraft &&
                    (isNewInvoice || string.Equals(storedStatus, "پیش‌نویس", StringComparison.Ordinal));
                if (issuingSaleInvoice && !invoice.ManualNetAmount.HasValue)
                    throw new InvalidOperationException("برای صدور هر فاکتور فروش، مبلغ خالص مستقل و توافق‌شده را ثبت کنید؛ این مبلغ Snapshot صورت‌حساب خواهد شد.");
                if (issuingSaleInvoice && !isNewInvoice &&
                    !string.Equals(storedManualNetAmount ?? "", Exact(invoice.ManualNetAmount.Value), StringComparison.Ordinal))
                    throw new InvalidOperationException("مبلغ پیش‌نویس فروش از آخرین ذخیره تغییر کرده است؛ پیش از صدور، پیش‌نویس را ذخیره/بازخوانی کنید تا مبلغ نهایی مبهم نشود.");
                if (issuingSaleInvoice)
                    invoice.InvoiceAmountSnapshot = invoice.ManualNetAmount;

                if (!isNewInvoice && !string.Equals(storedStatus, "پیش‌نویس", StringComparison.Ordinal))
                {
                    string incomingKind = invoice.Options.KindUnconfirmed ? "unknown" : invoice.Options.Kind;
                    string incomingManualAmount = invoice.ManualNetAmount.HasValue ? Exact(invoice.ManualNetAmount.Value) : null;
                    string incomingSnapshot = invoice.InvoiceAmountSnapshot.HasValue ? Exact(invoice.InvoiceAmountSnapshot.Value) : null;
                    if (!string.Equals(storedInvoiceKind ?? "unknown", incomingKind ?? "unknown", StringComparison.Ordinal))
                        throw new InvalidOperationException("نوع فاکتور صادرشده تغییرناپذیر است؛ سند اصلاحی را جداگانه ثبت کنید.");
                    if (!string.Equals(storedManualNetAmount ?? "", incomingManualAmount ?? "", StringComparison.Ordinal) ||
                        !string.Equals(storedInvoiceAmountSnapshot ?? "", incomingSnapshot ?? "", StringComparison.Ordinal))
                        throw new InvalidOperationException("مبلغ خالص و Snapshot فاکتور صادرشده تغییرناپذیر است؛ برای اصلاح، سند اصلاحی مصوب ثبت کنید.");
                }
                else if (isDraft)
                    invoice.InvoiceAmountSnapshot = null;

                if (!string.Equals(storedNumber, invoice.InvoiceNumber.Trim(), StringComparison.Ordinal))
                {
                    using (var duplicate = connection.CreateCommand())
                    {
                        duplicate.Transaction = transaction;
                        duplicate.CommandText = "SELECT COUNT(1) FROM Invoices WHERE InvoiceNumber=@number AND Uid<>@uid";
                        duplicate.Parameters.AddWithValue("@number", invoice.InvoiceNumber.Trim());
                        duplicate.Parameters.AddWithValue("@uid", invoice.Uid);
                        if (Convert.ToInt32(duplicate.ExecuteScalar(), CultureInfo.InvariantCulture) > 0)
                            throw new InvalidOperationException("شماره فاکتور تکراری است. شماره دیگری انتخاب کنید.");
                    }
                }

                string now = DateTime.Now.ToString("s", CultureInfo.InvariantCulture);
                int updated;
                using (var command = connection.CreateCommand())
                {
                    command.Transaction = transaction;
                    command.CommandText = @"UPDATE Invoices SET InvoiceNumber=@number,IssueDate=@date,CustomerId=@customerId,
CustomerName=@customerName,CustomerCode=@customerCode,CustomerPhone=@customerPhone,DiscountAmount=@discount,DiscountAmountExact=@discountExact,
ExtraCost=@extra,ExtraCostExact=@extraExact,RoundingUnit=@roundingUnit,RoundingUnitExact=@roundingUnitExact,
RoundingDirection=@roundingDirection,Notes=@notes,Status=@status,UpdatedAt=@now,InvoiceKind=@invoiceKind,
ManualNetAmountExact=@manualNetAmountExact,InvoiceAmountSnapshotExact=@invoiceAmountSnapshotExact
WHERE Uid=@uid";
                    AddInvoiceParameters(command, invoice, now);
                    updated = command.ExecuteNonQuery();
                }

                if (updated == 0)
                {
                    using (var command = connection.CreateCommand())
                    {
                        command.Transaction = transaction;
                        command.CommandText = @"INSERT INTO Invoices
(Uid,InvoiceNumber,IssueDate,CustomerId,CustomerName,CustomerCode,CustomerPhone,DiscountAmount,ExtraCost,RoundingUnit,RoundingDirection,Notes,Status,CreatedAt,UpdatedAt,DiscountAmountExact,ExtraCostExact,RoundingUnitExact,InvoiceKind,ManualNetAmountExact,InvoiceAmountSnapshotExact)
VALUES(@uid,@number,@date,@customerId,@customerName,@customerCode,@customerPhone,@discount,@extra,@roundingUnit,@roundingDirection,@notes,@status,@now,@now,@discountExact,@extraExact,@roundingUnitExact,@invoiceKind,@manualNetAmountExact,@invoiceAmountSnapshotExact)";
                        AddInvoiceParameters(command, invoice, now);
                        command.ExecuteNonQuery();
                    }
                }

                WeighbridgeInvoiceLinkService.Save(connection, transaction, invoice, allowWeighbridgeUnlink);
                foreach (InvoiceLine line in invoice.Lines)
                    if (string.IsNullOrWhiteSpace(line.WeighbridgeRecordId))
                    {
                        line.WeighbridgePayloadHashSnapshot = null;
                        line.WeighbridgeInvoiceUidSnapshot = null;
                        line.WeighbridgeEventDateFA = "";
                    }

                Execute(connection,transaction,"UPDATE Invoices SET OptionsJson=@o WHERE Uid=@u",("@o",invoice.Options.ToJson()),("@u",invoice.Uid));
                if (!purchaseInvoice)
                    VehicleDriverService.Save(connection, transaction, invoice.Options.VehiclePlate,
                        invoice.Options.DriverName, invoice.Options.DriverPhone);
                Execute(connection, transaction, "DELETE FROM InvoiceLines WHERE InvoiceUid=@uid", ("@uid", invoice.Uid));
                int order = 0;
                var lineUids = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
                foreach (var line in invoice.Lines)
                {
                    bool hasDraftContent = !string.IsNullOrWhiteSpace(line.ProductName) || !string.IsNullOrWhiteSpace(line.BasketName) ||
                        !string.IsNullOrWhiteSpace(line.CargoNameSnapshot) || !string.IsNullOrWhiteSpace(line.GradeSnapshot) ||
                        line.CargoId.HasValue || line.BasketId.HasValue || line.BasketCount != 0 || line.GrossWeight != 0m ||
                        line.TarePerBasket != 0m || line.LossPercent != 0m || line.Price != 0m;
                    if (isDraft ? !hasDraftContent : string.IsNullOrWhiteSpace(line.ProductName)) continue;
                    if (!isDraft && !string.IsNullOrWhiteSpace(line.CalculationError))
                        throw new InvalidOperationException(line.CalculationError);
                    if (string.IsNullOrWhiteSpace(line.LineUid) || !lineUids.Add(line.LineUid))
                    {
                        do { line.LineUid = Guid.NewGuid().ToString("N"); }
                        while (!lineUids.Add(line.LineUid));
                    }

                    Execute(connection, transaction,
@"INSERT INTO InvoiceLines(InvoiceUid,SortOrder,ProductName,BasketName,BasketCount,GrossWeight,TarePerBasket,LossPercent,NetWeight,BillableNetWeight,Price,Amount,GrossWeightExact,TarePerBasketExact,LossPercentExact,NetWeightExact,BillableNetWeightExact,PriceExact,AmountExact,CargoId,BasketId,RoundingStepExact,RoundingDirectionSnapshot,AbsoluteLossExact,WeighbridgeRecordId,WeighbridgeEventDateFA,CargoNameSnapshot,GradeSnapshot,LineUid)
VALUES(@uid,@order,@product,@basket,@count,@gross,@tare,@loss,@net,@billable,@price,@amount,@grossExact,@tareExact,@lossExact,@netExact,@billableExact,@priceExact,@amountExact,@cargoId,@basketId,@stepSnapshot,@directionSnapshot,@absoluteLoss,@weighbridgeRecordId,@weighbridgeEventDateFA,@cargoNameSnapshot,@gradeSnapshot,@lineUid)",

                        ("@uid", invoice.Uid), ("@order", order++), ("@product", line.ProductName),
                        ("@basket", line.BasketName), ("@count", line.BasketCount), ("@gross", line.GrossWeight),
                        ("@tare", line.TarePerBasket), ("@loss", line.LossPercent), ("@net", line.NetWeight),
                        ("@billable", line.BillableNetWeight), ("@price", line.Price), ("@amount", line.Amount),
                        ("@grossExact", Exact(line.GrossWeight)), ("@tareExact", Exact(line.TarePerBasket)),
                        ("@lossExact", Exact(line.LossPercent)), ("@netExact", Exact(line.NetWeight)),
                        ("@billableExact", Exact(line.BillableNetWeight)), ("@priceExact", Exact(line.Price)),
                        ("@amountExact", Exact(line.Amount)), ("@cargoId", line.CargoId), ("@basketId",line.BasketId),
                        ("@absoluteLoss",line.AbsoluteLossKg.HasValue?(object)Exact(line.AbsoluteLossKg.Value):DBNull.Value),
                        ("@stepSnapshot",Exact(line.RoundingStep)), ("@directionSnapshot",line.RoundingDirectionSnapshot),
                        ("@weighbridgeRecordId",string.IsNullOrWhiteSpace(line.WeighbridgeRecordId)?(object)DBNull.Value:line.WeighbridgeRecordId),
                        ("@weighbridgeEventDateFA",string.IsNullOrWhiteSpace(line.WeighbridgeEventDateFA)?(object)DBNull.Value:line.WeighbridgeEventDateFA),
                        ("@cargoNameSnapshot",line.CargoNameSnapshot), ("@gradeSnapshot",line.GradeSnapshot), ("@lineUid",line.LineUid));
                }

                var previousPaymentEvidenceKeys = new HashSet<string>(StringComparer.Ordinal);
                using (var paymentKeys = connection.CreateCommand())
                {
                    paymentKeys.Transaction = transaction;
                    paymentKeys.CommandText = "SELECT EvidenceKey FROM Payments WHERE InvoiceUid=@uid";
                    paymentKeys.Parameters.AddWithValue("@uid", invoice.Uid);
                    using (var reader = paymentKeys.ExecuteReader())
                        while (reader.Read())
                            if (!reader.IsDBNull(0) && !string.IsNullOrWhiteSpace(reader.GetString(0))) previousPaymentEvidenceKeys.Add(reader.GetString(0));
                }
                Execute(connection, transaction, "DELETE FROM Payments WHERE InvoiceUid=@uid", ("@uid", invoice.Uid));
                var retainedPaymentEvidenceKeys = new HashSet<string>(StringComparer.Ordinal);
                foreach (var payment in invoice.Payments)
                {
                    if (string.IsNullOrWhiteSpace(payment.EvidenceKey)) payment.EvidenceKey = Guid.NewGuid().ToString("N");
                    retainedPaymentEvidenceKeys.Add(payment.EvidenceKey);
                    Execute(connection, transaction,
                        @"INSERT INTO Payments(InvoiceUid,Method,Amount,PaymentDate,Bank,TrackingCode,ChequeNumber,DueDate,Notes,AmountExact,ConfirmationState,EvidenceKey)
VALUES(@uid,@method,@amount,@date,@bank,@tracking,@cheque,@due,@notes,@amountExact,@confirmation,@evidenceKey)",
                        ("@uid", invoice.Uid), ("@method", payment.Method), ("@amount", payment.Amount),
                        ("@date", payment.PaymentDate?.ToString("s", CultureInfo.InvariantCulture)), ("@bank", payment.Bank),
                        ("@tracking", payment.TrackingCode), ("@cheque", payment.ChequeNumber),
                        ("@due", payment.DueDate?.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture)), ("@notes", payment.Notes),
                        ("@amountExact", Exact(payment.Amount)), ("@confirmation",payment.ConfirmationState),
                        ("@evidenceKey", payment.EvidenceKey));
                }
                foreach (string evidenceKey in previousPaymentEvidenceKeys)
                    if (!retainedPaymentEvidenceKeys.Contains(evidenceKey))
                        Execute(connection, transaction,
                            "DELETE FROM EvidenceAttachments WHERE OwnerType='PAYMENT' AND OwnerId=@key AND AttachmentKind='RECEIPT'",
                            ("@key", evidenceKey));

                if (renamedAfterWeighbridgeHistory)
                    Execute(connection, transaction,
                        "INSERT INTO InvoiceHistory(InvoiceUid,Event,Details,CreatedAt) VALUES(@uid,'WEIGHBRIDGE_HISTORY_REFERENCE',@details,@now)",
                        ("@uid", invoice.Uid),
                        ("@details", "شمارهٔ فاکتور پس از سابقهٔ باسکول تغییر کرد؛ قبلی=" + storedNumber +
                            "; جدید=" + invoice.InvoiceNumber.Trim() + "; سابقه برای ممیزی حفظ شد."),
                        ("@now", now));

                Execute(connection, transaction,
                    "INSERT INTO InvoiceHistory(InvoiceUid,Event,Details,CreatedAt) VALUES(@uid,'SAVE',@details,@now)",
                    ("@uid", invoice.Uid), ("@details", invoice.Status), ("@now", now));
                if (paymentsChanged)
                    Execute(connection, transaction,
                        "INSERT INTO InvoiceHistory(InvoiceUid,Event,Details,CreatedAt) VALUES(@uid,'PAYMENT_CHANGE',@details,@now)",
                        ("@uid", invoice.Uid),
                        ("@details", "ردیف‌های پرداخت در مسیر ذخیرهٔ فاکتور تغییر کردند؛ تعداد فعلی=" +
                            (invoice.Payments == null ? 0 : invoice.Payments.Count).ToString(CultureInfo.InvariantCulture)),
                        ("@now", now));
                if(owns)transaction.Commit();
            }
            catch
            {
                foreach (Tuple<InvoiceLine, string, string, string, string> previousSnapshot in previousWeighbridgeSnapshots)
                {
                    previousSnapshot.Item1.WeighbridgeRecordId = previousSnapshot.Item2;
                    previousSnapshot.Item1.WeighbridgePayloadHashSnapshot = previousSnapshot.Item3;
                    previousSnapshot.Item1.WeighbridgeInvoiceUidSnapshot = previousSnapshot.Item4;
                    previousSnapshot.Item1.WeighbridgeEventDateFA = previousSnapshot.Item5;
                }
                throw;
            }
            finally { if(owns){transaction.Dispose();connection.Dispose();} }
        }

        private static bool ExistingPaymentsMatch(SQLiteConnection connection, SQLiteTransaction transaction,
            string invoiceUid, IList<Payment> incoming)
        {
            var stored = new List<Tuple<Payment, string>>();
            using (var command = connection.CreateCommand())
            {
                command.Transaction = transaction;
                command.CommandText = @"SELECT Method,COALESCE(AmountExact,CAST(Amount AS TEXT)),PaymentDate,Bank,TrackingCode,
ChequeNumber,DueDate,Notes,ConfirmationState,EvidenceKey
FROM Payments WHERE InvoiceUid=@uid ORDER BY Id";
                command.Parameters.AddWithValue("@uid", invoiceUid);
                using (var reader = command.ExecuteReader())
                {
                    while (reader.Read())
                    {
                        var payment = new Payment
                        {
                            Method = reader.IsDBNull(0) ? "" : reader.GetString(0),
                            Amount = ReadDecimal(reader, 1),
                            PaymentDate = reader.IsDBNull(2) ? (DateTime?)null : DateTime.Parse(reader.GetString(2), CultureInfo.InvariantCulture),
                            Bank = reader.IsDBNull(3) ? "" : reader.GetString(3),
                            TrackingCode = reader.IsDBNull(4) ? "" : reader.GetString(4),
                            ChequeNumber = reader.IsDBNull(5) ? "" : reader.GetString(5),
                            DueDate = reader.IsDBNull(6) ? (DateTime?)null : DateTime.ParseExact(reader.GetString(6), "yyyy-MM-dd", CultureInfo.InvariantCulture),
                            Notes = reader.IsDBNull(7) ? "" : reader.GetString(7),
                            ConfirmationState = reader.IsDBNull(8) || string.IsNullOrWhiteSpace(reader.GetString(8))
                                ? "legacy" : reader.GetString(8)
                        };
                        stored.Add(Tuple.Create(payment, reader.IsDBNull(9) ? "" : reader.GetString(9)));
                    }
                }
            }

            if (incoming == null || stored.Count != incoming.Count) return false;
            for (int index = 0; index < stored.Count; index++)
            {
                Payment current = stored[index].Item1;
                string storedEvidenceKey = stored[index].Item2;
                Payment candidate = incoming[index];
                if (candidate == null ||
                    !string.Equals(current.Method ?? "", candidate.Method ?? "", StringComparison.Ordinal) ||
                    current.Amount != candidate.Amount ||
                    !SamePaymentDate(current.PaymentDate, candidate.PaymentDate, false) ||
                    !string.Equals(current.Bank ?? "", candidate.Bank ?? "", StringComparison.Ordinal) ||
                    !string.Equals(current.TrackingCode ?? "", candidate.TrackingCode ?? "", StringComparison.Ordinal) ||
                    !string.Equals(current.ChequeNumber ?? "", candidate.ChequeNumber ?? "", StringComparison.Ordinal) ||
                    !SamePaymentDate(current.DueDate, candidate.DueDate, true) ||
                    !string.Equals(current.Notes ?? "", candidate.Notes ?? "", StringComparison.Ordinal) ||
                    !string.Equals(current.ConfirmationState ?? "legacy", candidate.ConfirmationState ?? "legacy", StringComparison.Ordinal) ||
                    (!string.IsNullOrWhiteSpace(storedEvidenceKey) &&
                     !string.Equals(storedEvidenceKey, candidate.EvidenceKey ?? "", StringComparison.Ordinal)))
                    return false;
            }
            return true;
        }

        private static bool HasWeighbridgeHistoryForInvoice(SQLiteConnection connection,
            SQLiteTransaction transaction, string invoiceUid, string invoiceNumber)
        {
            if (connection == null) throw new ArgumentNullException(nameof(connection));
            if (transaction == null) throw new ArgumentNullException(nameof(transaction));
            if (string.IsNullOrWhiteSpace(invoiceUid)) return false;

            using (var command = connection.CreateCommand())
            {
                command.Transaction = transaction;
                command.CommandText = @"SELECT COUNT(*) FROM OperationEvents
WHERE Module='Weighbridge' AND EventType GLOB 'WEIGH_INVOICE_*'
  AND (instr(COALESCE(Description,''),'[InvoiceUid='||@uid||']')>0
       OR (@number<>'' AND substr(COALESCE(Description,''),-length(@suffix))=@suffix))";
                command.Parameters.AddWithValue("@uid", invoiceUid);
                command.Parameters.AddWithValue("@number", invoiceNumber ?? "");
                command.Parameters.AddWithValue("@suffix", "فاکتور " + (invoiceNumber ?? ""));
                return Convert.ToInt64(command.ExecuteScalar(), CultureInfo.InvariantCulture) > 0;
            }
        }

        private static bool SamePaymentDate(DateTime? left, DateTime? right, bool dateOnly)
        {
            if (left.HasValue != right.HasValue) return false;
            if (!left.HasValue) return true;
            return dateOnly ? left.Value.Date == right.Value.Date : left.Value.Ticks == right.Value.Ticks;
        }

        internal static void RecordInvoicePrintAttempt(string uid)
        {
            UserSecurityService.Demand(AppPermission.ViewInvoices);
            if (string.IsNullOrWhiteSpace(uid)) throw new ArgumentException("شناسهٔ فاکتور الزامی است.", nameof(uid));
            using (var connection = Open())
            using (var transaction = connection.BeginTransaction(IsolationLevel.Serializable))
            {
                string status;
                using (var query = connection.CreateCommand())
                {
                    query.Transaction = transaction;
                    query.CommandText = "SELECT Status FROM Invoices WHERE Uid=@uid";
                    query.Parameters.AddWithValue("@uid", uid);
                    object value = query.ExecuteScalar();
                    if (value == null || value == DBNull.Value) throw new InvalidOperationException("فاکتور ذخیره‌شده پیدا نشد.");
                    status = Convert.ToString(value, CultureInfo.InvariantCulture);
                }
                bool alreadySubmitted = string.Equals(status, "ارسال‌شده برای چاپ", StringComparison.Ordinal);
                if (!alreadySubmitted && !string.Equals(status, "صادرشده", StringComparison.Ordinal))
                    throw new InvalidOperationException("فقط فاکتور صادرشده یا پیش‌تر ارسال‌شده را می‌توان به صف چاپ فرستاد.");

                string now = DateTime.Now.ToString("s", CultureInfo.InvariantCulture);
                if (!alreadySubmitted)
                {
                    using (var update = connection.CreateCommand())
                    {
                        update.Transaction = transaction;
                        update.CommandText = "UPDATE Invoices SET Status='ارسال‌شده برای چاپ',UpdatedAt=@now WHERE Uid=@uid AND Status='صادرشده'";
                        update.Parameters.AddWithValue("@now", now);
                        update.Parameters.AddWithValue("@uid", uid);
                        if (update.ExecuteNonQuery() != 1) throw new InvalidOperationException("وضعیت فاکتور برای صف چاپ تغییر کرد؛ آن را دوباره بارگذاری کنید.");
                    }
                }
                using (var history = connection.CreateCommand())
                {
                    history.Transaction = transaction;
                    history.CommandText = @"INSERT INTO InvoiceHistory(InvoiceUid,Event,Details,CreatedAt)
VALUES(@uid,'PRINT_SUBMIT_ATTEMPT','کاربر ارسال سند به چاپ را در پنجرهٔ چاپ تأیید کرد؛ سابقه پیش از واگذاری به چاپگر ثبت شد.',@now)";
                    history.Parameters.AddWithValue("@uid", uid);
                    history.Parameters.AddWithValue("@now", now);
                    history.ExecuteNonQuery();
                }
                transaction.Commit();
            }
        }

        internal static void RecordInvoicePrintSubmission(string uid)
        {
            UserSecurityService.Demand(AppPermission.ViewInvoices);
            if (string.IsNullOrWhiteSpace(uid)) throw new ArgumentException("شناسهٔ فاکتور الزامی است.", nameof(uid));
            using (var connection = Open())
            using (var transaction = connection.BeginTransaction(IsolationLevel.Serializable))
            {
                string status;
                using (var query = connection.CreateCommand())
                {
                    query.Transaction = transaction;
                    query.CommandText = "SELECT Status FROM Invoices WHERE Uid=@uid";
                    query.Parameters.AddWithValue("@uid", uid);
                    object value = query.ExecuteScalar();
                    if (value == null || value == DBNull.Value) throw new InvalidOperationException("فاکتور ذخیره‌شده پیدا نشد.");
                    status = Convert.ToString(value, CultureInfo.InvariantCulture);
                }
                bool alreadySubmitted = string.Equals(status, "ارسال‌شده برای چاپ", StringComparison.Ordinal);
                if (!alreadySubmitted && !string.Equals(status, "صادرشده", StringComparison.Ordinal))
                    throw new InvalidOperationException("فقط فاکتور صادرشده یا پیش‌تر ارسال‌شده را می‌توان به صف چاپ فرستاد.");
                string now = DateTime.Now.ToString("s", CultureInfo.InvariantCulture);
                if (!alreadySubmitted)
                {
                    using (var update = connection.CreateCommand())
                    {
                        update.Transaction = transaction;
                        update.CommandText = "UPDATE Invoices SET Status='ارسال‌شده برای چاپ',UpdatedAt=@now WHERE Uid=@uid AND Status='صادرشده'";
                        update.Parameters.AddWithValue("@now", now);
                        update.Parameters.AddWithValue("@uid", uid);
                        if (update.ExecuteNonQuery() != 1) throw new InvalidOperationException("وضعیت فاکتور برای صف چاپ تغییر کرد؛ آن را دوباره بارگذاری کنید.");
                    }
                }
                using (var history = connection.CreateCommand())
                {
                    history.Transaction = transaction;
                    history.CommandText = "INSERT INTO InvoiceHistory(InvoiceUid,Event,Details,CreatedAt) VALUES(@uid,'PRINT_SUBMITTED','ارسال به صف چاپ ویندوز',@now)";
                    history.Parameters.AddWithValue("@uid", uid);
                    history.Parameters.AddWithValue("@now", now);
                    history.ExecuteNonQuery();
                }
                transaction.Commit();
            }
        }

        public static bool HasFinancialImportReference(string uid)
        {
            if (string.IsNullOrWhiteSpace(uid)) return false;
            using (var connection = Open())
            using (var command = connection.CreateCommand())
            {
                command.CommandText = "SELECT COUNT(1) FROM FinancialImportKeys WHERE InvoiceUid=@uid";
                command.Parameters.AddWithValue("@uid", uid);
                return Convert.ToInt64(command.ExecuteScalar(), CultureInfo.InvariantCulture) > 0;
            }
        }

        public static string DeleteDraftInvoice(string uid)
        {
            if (string.IsNullOrWhiteSpace(uid)) throw new ArgumentException("شناسه فاکتور الزامی است.", nameof(uid));
            UserSecurityService.Demand(AppPermission.EditInvoices);
            UserSecurityService.Demand(AppPermission.DeleteDrafts);
            string backup = DatabaseBackupService.CreateBackup();
            using (var connection = Open())
            using (var transaction = connection.BeginTransaction(IsolationLevel.Serializable))
            {
                string number = null;
                string status = null;
                using (var invoice = connection.CreateCommand())
                {
                    invoice.Transaction = transaction;
                    invoice.CommandText = "SELECT InvoiceNumber,Status FROM Invoices WHERE Uid=@uid";
                    invoice.Parameters.AddWithValue("@uid", uid);
                    using (var reader = invoice.ExecuteReader())
                        if (reader.Read())
                        {
                            number = reader.IsDBNull(0) ? "" : reader.GetString(0);
                            status = reader.IsDBNull(1) ? "" : reader.GetString(1);
                        }
                }
                if (number == null) throw new InvalidOperationException("فاکتور برای حذف پیدا نشد؛ فهرست را بازخوانی کنید.");
                if (!string.Equals(status, "پیش‌نویس", StringComparison.Ordinal))
                    throw new InvalidOperationException("فقط پیش‌نویس حذف‌پذیر است؛ فاکتور صادرشده یا چاپ‌شده برای حفظ سابقه باقی می‌ماند.");

                string restriction = null;
                foreach (var check in new[]
                {
                    Tuple.Create("SELECT COUNT(1) FROM Payments WHERE InvoiceUid=@uid", "این فاکتور ردیف پرداخت یا رسید دارد"),
                    Tuple.Create("SELECT COUNT(1) FROM BankTransactionAllocations WHERE InvoiceUid=@uid", "این فاکتور سابقهٔ تخصیص بانکی دارد"),
                    Tuple.Create("SELECT COUNT(1) FROM FinancialImportKeys WHERE InvoiceUid=@uid", "این فاکتور با شناسهٔ واردسازی خارجی ثبت شده است"),
                    Tuple.Create("SELECT COUNT(1) FROM InvoiceLines WHERE InvoiceUid=@uid AND COALESCE(WeighbridgeRecordId,'')<>''", "این فاکتور ردیف پیوندخوردهٔ باسکول دارد"),
                    Tuple.Create("SELECT COUNT(1) FROM WeighbridgeRows WHERE InvoiceUid=@uid", "دفتر باسکول به این فاکتور ارجاع می‌دهد")
                })
                {
                    using (var checkCommand = connection.CreateCommand())
                    {
                        checkCommand.Transaction = transaction;
                        checkCommand.CommandText = check.Item1;
                        checkCommand.Parameters.AddWithValue("@uid", uid);
                        if (Convert.ToInt64(checkCommand.ExecuteScalar(), CultureInfo.InvariantCulture) > 0)
                        {
                            restriction = check.Item2;
                            break;
                        }
                    }
                }
                if (restriction != null)
                    throw new InvalidOperationException(restriction + "؛ برای حفظ سوابق مالی و عملیاتی، حذف این سند مجاز نیست.");

                string now = DateTime.UtcNow.ToString("o", CultureInfo.InvariantCulture);
                using (var history = connection.CreateCommand())
                {
                    history.Transaction = transaction;
                    history.CommandText = "INSERT INTO InvoiceHistory(InvoiceUid,Event,Details,CreatedAt) VALUES(@uid,'DELETE_DRAFT',@details,@now)";
                    history.Parameters.AddWithValue("@uid", uid);
                    history.Parameters.AddWithValue("@details", "Draft deleted by user; InvoiceNumber=" + number + "; Backup=" + backup);
                    history.Parameters.AddWithValue("@now", now);
                    history.ExecuteNonQuery();
                }
                using (var delete = connection.CreateCommand())
                {
                    delete.Transaction = transaction;
                    delete.CommandText = "DELETE FROM Invoices WHERE Uid=@uid AND Status='پیش‌نویس'";
                    delete.Parameters.AddWithValue("@uid", uid);
                    if (delete.ExecuteNonQuery() != 1)
                        throw new InvalidOperationException("وضعیت فاکتور هم‌زمان تغییر کرده است؛ هیچ سندی حذف نشد.");
                }
                transaction.Commit();
            }
            return backup;
        }

        private static string Exact(decimal value) => value.ToString(CultureInfo.InvariantCulture);

        private static decimal ReadDecimal(IDataRecord reader, int index)
        {
            if (reader.IsDBNull(index)) return 0m;
            object value = reader.GetValue(index);
            if (value is string)
                return decimal.Parse((string)value, NumberStyles.Float, CultureInfo.InvariantCulture);
            return Convert.ToDecimal(value, CultureInfo.InvariantCulture);
        }

        private static void AddInvoiceParameters(SQLiteCommand command, Invoice invoice, string now)
        {
            command.Parameters.AddWithValue("@uid", invoice.Uid);
            command.Parameters.AddWithValue("@number", invoice.InvoiceNumber.Trim());
            command.Parameters.AddWithValue("@date", invoice.IssueDate.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture));
            command.Parameters.AddWithValue("@customerId", invoice.CustomerId);
            command.Parameters.AddWithValue("@customerName", invoice.CustomerName ?? "");
            command.Parameters.AddWithValue("@customerCode", invoice.CustomerCode ?? "");
            command.Parameters.AddWithValue("@customerPhone", invoice.CustomerPhone ?? "");
            command.Parameters.AddWithValue("@discount", invoice.DiscountAmount);
            command.Parameters.AddWithValue("@discountExact", Exact(invoice.DiscountAmount));
            command.Parameters.AddWithValue("@extra", invoice.ExtraCost);
            command.Parameters.AddWithValue("@extraExact", Exact(invoice.ExtraCost));
            command.Parameters.AddWithValue("@roundingUnit", invoice.RoundingUnit);
            command.Parameters.AddWithValue("@roundingUnitExact", Exact(invoice.RoundingUnit));
            command.Parameters.AddWithValue("@roundingDirection", invoice.RoundingDirection ?? "nearest");
            command.Parameters.AddWithValue("@notes", invoice.Notes ?? "");
            command.Parameters.AddWithValue("@status", invoice.Status ?? "پیش‌نویس");
            command.Parameters.AddWithValue("@invoiceKind", invoice.Options == null || invoice.Options.KindUnconfirmed
                ? "unknown" : invoice.Options.Kind);
            command.Parameters.AddWithValue("@manualNetAmountExact", invoice.ManualNetAmount.HasValue
                ? (object)Exact(invoice.ManualNetAmount.Value) : DBNull.Value);
            command.Parameters.AddWithValue("@invoiceAmountSnapshotExact", invoice.InvoiceAmountSnapshot.HasValue
                ? (object)Exact(invoice.InvoiceAmountSnapshot.Value) : DBNull.Value);
            command.Parameters.AddWithValue("@now", now);
        }

        public static Invoice LoadInvoiceByUid(string uid)
        {
            if (string.IsNullOrWhiteSpace(uid)) throw new ArgumentException("شناسه فاکتور الزامی است.", nameof(uid));
            Invoice invoice = null;
            using (var connection = Open())
            using (var command = connection.CreateCommand())
            {
                command.CommandText = @"SELECT Uid,InvoiceNumber,IssueDate,CustomerId,CustomerName,CustomerCode,CustomerPhone,
COALESCE(DiscountAmountExact,CAST(DiscountAmount AS TEXT)),COALESCE(ExtraCostExact,CAST(ExtraCost AS TEXT)),COALESCE(RoundingUnitExact,CAST(RoundingUnit AS TEXT)),RoundingDirection,Notes,Status,OptionsJson,ManualNetAmountExact,InvoiceAmountSnapshotExact FROM Invoices WHERE Uid=@uid";
                command.Parameters.AddWithValue("@uid", uid);
                using (var reader = command.ExecuteReader())
                {
                    if (reader.Read())
                    {
                        invoice = new Invoice
                        {
                            Options=InvoiceOptions.FromJson(reader.IsDBNull(13)?null:reader.GetString(13)),
                            ManualNetAmount = reader.IsDBNull(14) ? (decimal?)null : ReadDecimal(reader, 14),
                            InvoiceAmountSnapshot = reader.IsDBNull(15) ? (decimal?)null : ReadDecimal(reader, 15),
                            Uid = reader.GetString(0),
                            InvoiceNumber = reader.GetString(1),
                            IssueDate = DateTime.ParseExact(reader.GetString(2), "yyyy-MM-dd", CultureInfo.InvariantCulture),
                            CustomerId = reader.IsDBNull(3) ? 0 : Convert.ToInt32(reader[3], CultureInfo.InvariantCulture),
                            CustomerName = reader.IsDBNull(4) ? "" : reader.GetString(4),
                            CustomerCode = reader.IsDBNull(5) ? "" : reader.GetString(5),
                            CustomerPhone = reader.IsDBNull(6) ? "" : reader.GetString(6),
                            DiscountAmount = ReadDecimal(reader, 7),
                            ExtraCost = ReadDecimal(reader, 8),
                            RoundingUnit = ReadDecimal(reader, 9),
                            RoundingDirection = reader.IsDBNull(10) ? "nearest" : reader.GetString(10),
                            Notes = reader.IsDBNull(11) ? "" : reader.GetString(11),
                            Status = reader.IsDBNull(12) ? "پیش‌نویس" : reader.GetString(12)
                        };
                    }
                }

                if (invoice == null) return null;

                using (var lines = connection.CreateCommand())
                {
                    lines.CommandText = @"SELECT ProductName,BasketName,BasketCount,
COALESCE(GrossWeightExact,CAST(GrossWeight AS TEXT)),
COALESCE(TarePerBasketExact,CAST(TarePerBasket AS TEXT)),
COALESCE(LossPercentExact,CAST(LossPercent AS TEXT)),
COALESCE(PriceExact,CAST(Price AS TEXT)),
COALESCE(NetWeightExact,CAST(NetWeight AS TEXT)),
COALESCE(BillableNetWeightExact,CAST(BillableNetWeight AS TEXT)),
COALESCE(AmountExact,CAST(Amount AS TEXT)),CargoId,BasketId,RoundingStepExact,RoundingDirectionSnapshot,AbsoluteLossExact,WeighbridgeRecordId,
(SELECT w.PayloadHash FROM WeighbridgeRows w WHERE w.RecordID=InvoiceLines.WeighbridgeRecordId),
(SELECT w.InvoiceUid FROM WeighbridgeRows w WHERE w.RecordID=InvoiceLines.WeighbridgeRecordId),CargoNameSnapshot,GradeSnapshot,LineUid,WeighbridgeEventDateFA
FROM InvoiceLines WHERE InvoiceUid=@uid ORDER BY SortOrder";
                    lines.Parameters.AddWithValue("@uid", uid);
                    using (var reader = lines.ExecuteReader())
                    {
                        while (reader.Read())
                        {
                            var line = new InvoiceLine
                            {
                                ProductName = reader.IsDBNull(0) ? "" : reader.GetString(0),
                                BasketName = reader.IsDBNull(1) ? "" : reader.GetString(1),
                                BasketCount = Convert.ToInt32(reader[2], CultureInfo.InvariantCulture),
                                GrossWeight = ReadDecimal(reader, 3),
                                TarePerBasket = ReadDecimal(reader, 4),
                                LossPercent = ReadDecimal(reader, 5),
                                Price = ReadDecimal(reader, 6),
                                CargoId = reader.IsDBNull(10) ? (int?)null : reader.GetInt32(10),
                                BasketId = reader.IsDBNull(11) ? (int?)null : reader.GetInt32(11),
                                WeighbridgeRecordId = reader.IsDBNull(15) ? "" : reader.GetString(15),
                                WeighbridgePayloadHashSnapshot = reader.IsDBNull(16) ? null : reader.GetString(16),
                                WeighbridgeInvoiceUidSnapshot = reader.IsDBNull(17) ? "" : reader.GetString(17),
                                CargoNameSnapshot = reader.IsDBNull(18) ? "" : reader.GetString(18),
                                GradeSnapshot = reader.IsDBNull(19) ? "" : reader.GetString(19),
                                LineUid = reader.IsDBNull(20) ? "" : reader.GetString(20),
                                WeighbridgeEventDateFA = reader.IsDBNull(21) ? "" : reader.GetString(21)
                            };
                            if(!reader.IsDBNull(14))line.LossWeight=ReadDecimal(reader,14);
                            line.SetRounding(reader.IsDBNull(12) ? invoice.RoundingUnit : ReadDecimal(reader,12),
                                reader.IsDBNull(13) ? invoice.RoundingDirection : reader.GetString(13),invoice.Options.CalculateDecimals);
                            line.RestoreCalculatedValues(ReadDecimal(reader, 7), ReadDecimal(reader, 8), ReadDecimal(reader, 9));
                            invoice.Lines.Add(line);
                        }
                    }
                }

                using (var payments = connection.CreateCommand())
                {
                    payments.CommandText = @"SELECT Method,COALESCE(AmountExact,CAST(Amount AS TEXT)),PaymentDate,Bank,TrackingCode,ChequeNumber,DueDate,Notes,ConfirmationState,EvidenceKey,
EXISTS(SELECT 1 FROM EvidenceAttachments a WHERE a.OwnerType='PAYMENT' AND a.OwnerId=Payments.EvidenceKey AND a.AttachmentKind='RECEIPT')
FROM Payments WHERE InvoiceUid=@uid ORDER BY Id";
                    payments.Parameters.AddWithValue("@uid", uid);
                    using (var reader = payments.ExecuteReader())
                    {
                        while (reader.Read())
                        {
                            invoice.Payments.Add(new Payment
                            {
                                Method = reader.IsDBNull(0) ? "" : reader.GetString(0),
                                Amount = ReadDecimal(reader, 1),
                                PaymentDate = reader.IsDBNull(2) ? (DateTime?)null : DateTime.Parse(reader.GetString(2), CultureInfo.InvariantCulture),
                                Bank = reader.IsDBNull(3) ? "" : reader.GetString(3),
                                TrackingCode = reader.IsDBNull(4) ? "" : reader.GetString(4),
                                ChequeNumber = reader.IsDBNull(5) ? "" : reader.GetString(5),
                                DueDate = reader.IsDBNull(6) ? (DateTime?)null : DateTime.ParseExact(reader.GetString(6), "yyyy-MM-dd", CultureInfo.InvariantCulture),
                                Notes = reader.IsDBNull(7) ? "" : reader.GetString(7),
                                ConfirmationState = reader.IsDBNull(8) || string.IsNullOrWhiteSpace(reader.GetString(8))
                                    ? "legacy" : reader.GetString(8),
                                EvidenceKey = reader.IsDBNull(9) ? Guid.NewGuid().ToString("N") : reader.GetString(9),
                                HasReceiptEvidence = Convert.ToInt32(reader[10], CultureInfo.InvariantCulture) == 1
                            });
                        }
                    }
                }

                foreach (BankTransactionAllocation allocation in BankTransactionLedgerService.LoadAllocations(connection, null, uid))
                    invoice.BankTransactionAllocations.Add(allocation);
            }
            using(var c=Open())using(var q=c.CreateCommand())
            {
                q.CommandText="SELECT COALESCE(MAX(Id),0) FROM InvoiceHistory WHERE InvoiceUid=@uid AND Event='SETTLEMENT_UPDATE'";
                q.Parameters.AddWithValue("@uid",uid);invoice.SettlementRevision=Convert.ToInt64(q.ExecuteScalar(),CultureInfo.InvariantCulture);
            }
            return invoice;
        }

        private sealed class InvoiceListSummary
        {
            internal string Uid,InvoiceNumber,IssueDate,CustomerName,Status;
            internal decimal Discount,Extra,NetWeight,Subtotal,Paid;
            internal decimal? ManualNetAmount,InvoiceAmountSnapshot;
            internal InvoiceOptions Options;
        }

        public static DataTable LoadInvoices()
        {
            var table=new DataTable();
            table.Columns.Add("شماره",typeof(string));table.Columns.Add("تاریخ",typeof(string));table.Columns.Add("طرف حساب",typeof(string));
            table.Columns.Add("وزن خالص",typeof(decimal));table.Columns.Add("مبلغ",typeof(decimal));table.Columns.Add("پرداخت",typeof(decimal));
            table.Columns.Add("مانده",typeof(decimal));table.Columns.Add("وضعیت",typeof(string));table.Columns.Add("شناسه یکتا",typeof(string));

            // Read headers, line totals and payments in three bounded queries instead of loading
            // every invoice, its lines and its payments individually (the former 1+3N query path).
            var invoices=new Dictionary<string,InvoiceListSummary>(StringComparer.Ordinal);
            var orderedInvoices=new List<InvoiceListSummary>();
            using(var connection=Open())
            {
                using(var command=connection.CreateCommand())
                {
                    command.CommandText=@"SELECT Uid,InvoiceNumber,IssueDate,CustomerName,
COALESCE(DiscountAmountExact,CAST(DiscountAmount AS TEXT)),
COALESCE(ExtraCostExact,CAST(ExtraCost AS TEXT)),Status,OptionsJson,ManualNetAmountExact,InvoiceAmountSnapshotExact
FROM Invoices ORDER BY IssueDate DESC,InvoiceNumber DESC";
                    using(var reader=command.ExecuteReader())while(reader.Read())
                    {
                        var item=new InvoiceListSummary
                        {
                            Uid=reader.GetString(0),InvoiceNumber=reader.GetString(1),IssueDate=reader.GetString(2),
                            CustomerName=reader.IsDBNull(3)?"":reader.GetString(3),Discount=ReadDecimal(reader,4),Extra=ReadDecimal(reader,5),
                            Status=reader.IsDBNull(6)?"پیش‌نویس":reader.GetString(6),Options=InvoiceOptions.FromJson(reader.IsDBNull(7)?null:reader.GetString(7)),
                            ManualNetAmount=reader.IsDBNull(8)?(decimal?)null:ReadDecimal(reader,8),
                            InvoiceAmountSnapshot=reader.IsDBNull(9)?(decimal?)null:ReadDecimal(reader,9)
                        };
                        invoices.Add(item.Uid,item);orderedInvoices.Add(item);
                    }
                }
                using(var command=connection.CreateCommand())
                {
                    command.CommandText=@"SELECT InvoiceUid,COALESCE(BillableNetWeightExact,CAST(BillableNetWeight AS TEXT)),
COALESCE(AmountExact,CAST(Amount AS TEXT)) FROM InvoiceLines";
                    using(var reader=command.ExecuteReader())while(reader.Read())
                    {
                        if(!invoices.TryGetValue(reader.GetString(0),out InvoiceListSummary item))continue;
                        item.NetWeight+=ReadDecimal(reader,1);item.Subtotal+=ReadDecimal(reader,2);
                    }
                }
                using(var command=connection.CreateCommand())
                {
                    command.CommandText="SELECT InvoiceUid,COALESCE(AmountExact,CAST(Amount AS TEXT)),ConfirmationState,PaymentDate FROM Payments WHERE ConfirmationState<>'pending' OR ConfirmationState IS NULL";
                    using(var reader=command.ExecuteReader())while(reader.Read())
                    {
                        if(!invoices.TryGetValue(reader.GetString(0),out InvoiceListSummary item))continue;
                        string state=reader.IsDBNull(2)||string.IsNullOrWhiteSpace(reader.GetString(2))?"legacy":reader.GetString(2);
                        bool sale=item.Options!=null && !item.Options.KindUnconfirmed && item.Options.Kind=="sale";
                        DateTime? paymentDate=null;
                        if(!reader.IsDBNull(3) && DateTime.TryParse(reader.GetString(3),CultureInfo.InvariantCulture,
                            DateTimeStyles.AllowWhiteSpaces,out DateTime parsedPaymentDate))paymentDate=parsedPaymentDate;
                        if(sale && !SalesReceiptPolicy.IsEligible(state,paymentDate,DateTime.Today))continue;
                        decimal amount=ReadDecimal(reader,1);
                        item.Paid+=SalesReceiptPolicy.NormalizeAmount(amount,item.Options==null || item.Options.CalculateDecimals);
                    }
                }
                using(var command=connection.CreateCommand())
                {
                    command.CommandText=@"SELECT a.InvoiceUid,COALESCE(a.AmountExact,CAST(a.Amount AS TEXT))
FROM BankTransactionAllocations a JOIN BankTransactions t ON t.TransactionId=a.TransactionId
JOIN Invoices i ON i.Uid=a.InvoiceUid
WHERE a.IsLinked=1 AND t.ConfirmationState='confirmed' AND i.Status<>'پیش‌نویس' AND i.InvoiceKind='purchase'";
                    using(var reader=command.ExecuteReader())while(reader.Read())
                    {
                        if(!invoices.TryGetValue(reader.GetString(0),out InvoiceListSummary item))continue;
                        decimal amount=ReadDecimal(reader,1);item.Paid+=item.Options.CalculateDecimals?amount:decimal.Truncate(amount);
                    }
                }
            }

            foreach(var item in orderedInvoices)
            {
                var options=item.Options;
                bool saleInvoice=options!=null && !options.KindUnconfirmed && options.Kind=="sale";
                bool draft=string.Equals(item.Status,"پیش‌نویس",StringComparison.Ordinal);
                decimal? storedSaleAmount = !saleInvoice ? (decimal?)null : draft ? item.ManualNetAmount : item.InvoiceAmountSnapshot;
                if(saleInvoice && !draft && !item.InvoiceAmountSnapshot.HasValue && item.ManualNetAmount.HasValue)
                    throw new InvalidOperationException("فاکتور فروش «"+item.InvoiceNumber+"» مبلغ دستی دارد اما Snapshot ندارد؛ فهرست برای جلوگیری از محاسبهٔ نادرست متوقف شد.");
                FinanceResult finance;
                if (saleInvoice && storedSaleAmount.HasValue)
                    finance = new FinanceResult
                    {
                        Subtotal = item.Subtotal, Paid = item.Paid, Payable = storedSaleAmount.Value,
                        BeforeRounding = storedSaleAmount.Value, Balance = checked(storedSaleAmount.Value - item.Paid)
                    };
                else if (saleInvoice && draft)
                    finance = new FinanceResult { Subtotal = item.Subtotal, Payable = 0m, Paid = 0m, Balance = 0m };
                else
                {
                    var financeInput = new FinanceInput
                    {
                        Subtotal=item.Subtotal,Discount=item.Discount,DiscountMode=options.DiscountMode,DiscountPercent=options.DiscountValue,
                        Extra=item.Extra,ExtraTreatment=options.ExtraTreatment,Freight=options.Freight,FreightTreatment=options.FreightTreatment,
                        TaxEnabled=options.TaxEnabled,TaxPercent=options.TaxPercent,TaxOnCharges=options.TaxOnCharges,
                        CommissionPercent=options.CommissionPercent,CommissionAmount=options.CommissionAmount,CommissionInputMode=options.CommissionInputMode,
                        Consignment=saleInvoice && options.SaleMode=="consignment",SaleWithSettlement=saleInvoice && options.SaleMode=="settlement",
                        RoundStep=options.MoneyRoundStep,RoundDirection=options.MoneyRoundDirection,
                        CalculateDecimals=options.CalculateDecimals,Paid=item.Paid
                    };
                    finance=saleInvoice && !draft && !item.InvoiceAmountSnapshot.HasValue
                        ? InvoiceFinance.CalculateLegacy(financeInput)
                        : InvoiceFinance.Calculate(financeInput);
                }
                table.Rows.Add(item.InvoiceNumber,DateTime.ParseExact(item.IssueDate,"yyyy-MM-dd",CultureInfo.InvariantCulture).ToString("yyyy/MM/dd",CultureInfo.InvariantCulture),
                    item.CustomerName,item.NetWeight,finance.Payable,finance.Paid,finance.Balance,item.Status,item.Uid);
            }
            return table;
        }

        private static void Execute(SQLiteConnection connection, SQLiteTransaction transaction, string sql, params (string, object)[] parameters)
        {
            using (var command = connection.CreateCommand())
            {
                command.Transaction = transaction;
                command.CommandText = sql;
                foreach (var parameter in parameters)
                    command.Parameters.AddWithValue(parameter.Item1, parameter.Item2 ?? DBNull.Value);
                command.ExecuteNonQuery();
            }
        }
    }
}

