using System;
using System.IO;
using System.Data.SQLite;
using System.Linq;
using System.Windows;
using System.Windows.Documents;
using MazandashtInvoiceStudio.Core;
using MazandashtInvoiceStudio.Models;
using MazandashtInvoiceStudio.Services;

namespace MazandashtInvoiceStudio
{
    public partial class App : Application
    {
        protected override void OnStartup(StartupEventArgs e)
        {
            bool selfTest = e.Args.Any(x => string.Equals(x, "--self-test", StringComparison.OrdinalIgnoreCase));
            base.OnStartup(e);
            try
            {
                Database.Initialize();
                if (selfTest)
                {
                    RunSmokeTest();
                    File.WriteAllText(Path.Combine(Database.DataDirectory, "self-test.log"),
                        "PASS " + DateTime.UtcNow.ToString("s") + Environment.NewLine);
                    Shutdown(0);
                }
                else
                {
                    var mainWindow = new MainWindow();
                    MainWindow = mainWindow;
                    mainWindow.Show();
                }
            }
            catch (Exception ex)
            {
                if (selfTest)
                {
                    Directory.CreateDirectory(Database.DataDirectory);
                    File.WriteAllText(Path.Combine(Database.DataDirectory, "self-test-failure.txt"), ex.ToString());
                    Shutdown(1);
                }
                else
                {
                    MessageBox.Show("راه‌اندازی پایگاه داده ناموفق بود:\n" + ex.Message,
                        "خطای راه‌اندازی", MessageBoxButton.OK, MessageBoxImage.Error);
                    Shutdown(1);
                }
            }
        }

        private static void RunSmokeTest()
        {
            decimal parsed;
            if (!LocalizedNumberParser.TryParseDecimal("۱٬۲۳۴٫۵۶", out parsed) || parsed != 1234.56m)
                throw new InvalidOperationException("Localized number parser smoke test failed.");

            var invoice = new Invoice
            {
                InvoiceNumber = Database.ReserveNextInvoiceNumber(DateTime.Today),
                CustomerName = "CI Smoke Test",
                CustomerCode = "CI-001",
                Status = "پیش‌نویس",
                DiscountAmount = 1000m,
                ExtraCost = 500m,
                RoundingUnit = 1m,
                RoundingDirection = "nearest"
            };
            invoice.Lines.Add(new InvoiceLine
            {
                ProductName = "Smoke Product",
                BasketName = "Smoke Basket",
                BasketCount = 10,
                GrossWeight = 100m,
                TarePerBasket = 0.5m,
                LossPercent = 2m,
                Price = 1000m
            });
            invoice.Lines[0].SetRounding(invoice.RoundingUnit, invoice.RoundingDirection);
            invoice.Payments.Add(new Payment
            {
                Method = "نقدی",
                Amount = 10000m,
                PaymentDate = DateTime.Now
            });

            if (invoice.Lines[0].NetWeight != 93.1m ||
                invoice.Lines[0].BillableNetWeight != 93m ||
                invoice.Lines[0].Amount != 93000m ||
                invoice.Total != 92500m ||
                invoice.Balance != 82500m)
                throw new InvalidOperationException("Invoice calculation smoke test failed.");

            Database.SaveInvoice(invoice);
            var loaded = Database.LoadInvoiceByUid(invoice.Uid);
            if (loaded == null || loaded.Lines.Count != 1 || loaded.Payments.Count != 1 ||
                loaded.Lines[0].BillableNetWeight != 93m || loaded.Balance != 82500m)
                throw new InvalidOperationException("SQLite save/load smoke test failed.");

            var exactInvoice = new Invoice
            {
                InvoiceNumber = Database.ReserveNextInvoiceNumber(DateTime.Today),
                CustomerName = "Decimal Precision Smoke Test",
                CustomerCode = "CI-DECIMAL",
                Status = "پیش‌نویس"
            };
            exactInvoice.Lines.Add(new InvoiceLine
            {
                ProductName = "Decimal Product",
                BasketName = "Decimal Basket",
                BasketCount = 1,
                GrossWeight = 0.3m,
                TarePerBasket = 0.1m,
                LossPercent = 0m,
                Price = 0.1m
            });
            Database.SaveInvoice(exactInvoice);
            var exactLoaded = Database.LoadInvoiceByUid(exactInvoice.Uid);
            if (exactLoaded == null || exactLoaded.Lines[0].GrossWeight != 0.3m ||
                exactLoaded.Lines[0].TarePerBasket != 0.1m || exactLoaded.Lines[0].NetWeight != 0.2m ||
                exactLoaded.Lines[0].Price != 0.1m || exactLoaded.Lines[0].Amount != 0.02m)
                throw new InvalidOperationException("Exact decimal SQLite persistence smoke test failed.");

            string backup = DatabaseBackupService.CreateBackup(
                Path.Combine(Database.DataDirectory, "ci-smoke-backup.db"));
            DatabaseBackupService.RestoreBackup(backup, true);
            loaded = Database.LoadInvoiceByUid(invoice.Uid);
            exactLoaded = Database.LoadInvoiceByUid(exactInvoice.Uid);
            if (loaded == null || exactLoaded == null || exactLoaded.Lines[0].Amount != 0.02m)
                throw new InvalidOperationException("SQLite backup/restore smoke test failed.");

            ExcelArchive.Upsert(loaded);
            if (!File.Exists(ExcelArchive.EffectivePath))
                throw new InvalidOperationException("Excel archive creation smoke test failed.");

            int count = ExcelArchive.RebuildAll();
            if (count != 2)
                throw new InvalidOperationException("Excel archive rebuild smoke test failed.");

            var document = InvoiceDocument.Build(loaded);
            var paginator = ((IDocumentPaginatorSource)document).DocumentPaginator;
            paginator.ComputePageCount();
            if (paginator.PageCount < 1)
                throw new InvalidOperationException("Invoice print document pagination smoke test failed.");

            RunLegacyMigrationSmokeTest();
        }

        private static void RunLegacyMigrationSmokeTest()
        {
            string originalDirectory = Environment.GetEnvironmentVariable("MAZAN_INVOICE_DATA_DIR");
            string migrationDirectory = Path.Combine(Database.DataDirectory, "legacy-migration-smoke");
            Environment.SetEnvironmentVariable("MAZAN_INVOICE_DATA_DIR", migrationDirectory);
            try
            {
                Directory.CreateDirectory(migrationDirectory);
                using (var connection = new SQLiteConnection("Data Source=" + Database.DbPath + ";Version=3;Pooling=False;"))
                {
                    connection.Open();
                    using (var command = connection.CreateCommand())
                    {
                        command.CommandText = @"
CREATE TABLE Invoices(
 Uid TEXT PRIMARY KEY, InvoiceNumber TEXT NOT NULL, IssueDate TEXT NOT NULL, CustomerId INTEGER,
 CustomerName TEXT NOT NULL, CustomerCode TEXT, CustomerPhone TEXT, DiscountAmount REAL NOT NULL,
 ExtraCost REAL NOT NULL, RoundingUnit REAL NOT NULL DEFAULT 0, RoundingDirection TEXT NOT NULL DEFAULT 'nearest',
 Notes TEXT, Status TEXT NOT NULL, CreatedAt TEXT NOT NULL, UpdatedAt TEXT NOT NULL);
CREATE TABLE InvoiceLines(
 Id INTEGER PRIMARY KEY AUTOINCREMENT, InvoiceUid TEXT NOT NULL, SortOrder INTEGER NOT NULL,
 ProductName TEXT, BasketName TEXT, BasketCount INTEGER, GrossWeight REAL, TarePerBasket REAL,
 LossPercent REAL, NetWeight REAL, BillableNetWeight REAL, Price REAL, Amount REAL);
CREATE TABLE Payments(
 Id INTEGER PRIMARY KEY AUTOINCREMENT, InvoiceUid TEXT NOT NULL, Method TEXT, Amount REAL,
 PaymentDate TEXT, Bank TEXT, TrackingCode TEXT, ChequeNumber TEXT, DueDate TEXT, Notes TEXT);
CREATE TABLE SchemaMigrations(Version INTEGER PRIMARY KEY, AppliedAt TEXT NOT NULL, Description TEXT NOT NULL);
INSERT INTO SchemaMigrations(Version,AppliedAt,Description) VALUES(1,'2026-01-01T00:00:00','legacy baseline');
INSERT INTO Invoices(Uid,InvoiceNumber,IssueDate,CustomerName,DiscountAmount,ExtraCost,RoundingUnit,RoundingDirection,Status,CreatedAt,UpdatedAt)
VALUES('legacy-smoke-uid','INV-LEGACY-00001','2026-01-01','Legacy smoke',0,0,0,'nearest','پیش‌نویس','2026-01-01T00:00:00','2026-01-01T00:00:00');
INSERT INTO InvoiceLines(InvoiceUid,SortOrder,ProductName,BasketName,BasketCount,GrossWeight,TarePerBasket,LossPercent,NetWeight,BillableNetWeight,Price,Amount)
VALUES('legacy-smoke-uid',0,'Legacy product','Legacy basket',1,0.3,0.1,0,0.2,0.2,0.1,0.02);";
                        command.ExecuteNonQuery();
                    }
                }

                Database.Initialize();
                var migrated = Database.LoadInvoiceByUid("legacy-smoke-uid");
                if (migrated == null || migrated.Lines.Count != 1 ||
                    migrated.Lines[0].GrossWeight != 0.3m ||
                    migrated.Lines[0].TarePerBasket != 0.1m ||
                    migrated.Lines[0].Amount != 0.02m)
                    throw new InvalidOperationException("Legacy schema decimal migration smoke test failed.");

                var backups = Directory.Exists(DatabaseBackupService.BackupDirectory)
                    ? Directory.GetFiles(DatabaseBackupService.BackupDirectory, "BeforeDecimalMigration-*.db")
                    : new string[0];
                if (backups.Length == 0)
                    throw new InvalidOperationException("Legacy migration did not create its mandatory pre-migration backup.");
            }
            finally
            {
                Environment.SetEnvironmentVariable("MAZAN_INVOICE_DATA_DIR", originalDirectory);
                Database.Initialize();
            }
        }
        }
    }
}
