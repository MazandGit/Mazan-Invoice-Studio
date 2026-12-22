using System;
using System.Collections.Generic;
using System.Data;
using System.Data.SQLite;
using System.Globalization;
using System.IO;
using System.Linq;
using MazandashtInvoiceStudio.Models;

namespace MazandashtInvoiceStudio.Services
{
    internal sealed class ActiveCatalogSnapshot
    {
        internal List<CargoType> Loads { get; } = new List<CargoType>();
        internal List<Basket> Baskets { get; } = new List<Basket>();
        internal List<CatalogProduct> Products { get; } = new List<CatalogProduct>();
    }

    public static class Catalog
    {
        public static void Migrate()
        {
            using (var c = Database.Open())
            {
                int version;
                using (var q = c.CreateCommand())
                {
                    q.CommandText = "SELECT COALESCE(MAX(Version),0) FROM SchemaMigrations";
                    version = Convert.ToInt32(q.ExecuteScalar(), CultureInfo.InvariantCulture);
                }
                if (version > Database.CurrentSchemaVersion)
                    throw new InvalidOperationException("این پایگاه داده متعلق به نسخه جدیدتری است؛ ارتقا لازم است.");
                if (version >= 3) return;

                // The v3 migration is deliberately isolated from later migrations.
                // A failed backup must abort before any DDL is applied.
                DatabaseBackupService.CreateBackup(Path.Combine(DatabaseBackupService.BackupDirectory,
                    "BeforeCatalogMigration-" + DateTime.UtcNow.ToString("yyyyMMdd-HHmmss-fffffff", CultureInfo.InvariantCulture) + ".db"));
                using (var tx = c.BeginTransaction(IsolationLevel.Serializable))
                {
                    Exec(c, tx, @"CREATE TABLE CargoTypes(Id INTEGER PRIMARY KEY AUTOINCREMENT,Name TEXT NOT NULL UNIQUE,LossExact TEXT NOT NULL,PriceExact TEXT NOT NULL);
CREATE TABLE Baskets(Id INTEGER PRIMARY KEY AUTOINCREMENT,Name TEXT NOT NULL,TareExact TEXT NOT NULL,UNIQUE(Name,TareExact));
CREATE TABLE CargoBaskets(CargoId INTEGER NOT NULL REFERENCES CargoTypes(Id),BasketId INTEGER NOT NULL REFERENCES Baskets(Id),PRIMARY KEY(CargoId,BasketId));
ALTER TABLE InvoiceLines ADD COLUMN CargoId INTEGER;
ALTER TABLE InvoiceLines ADD COLUMN BasketId INTEGER;
ALTER TABLE InvoiceLines ADD COLUMN RoundingStepExact TEXT;
ALTER TABLE InvoiceLines ADD COLUMN RoundingDirectionSnapshot TEXT;
UPDATE InvoiceLines SET RoundingStepExact=(SELECT COALESCE(RoundingUnitExact,CAST(RoundingUnit AS TEXT),'0') FROM Invoices WHERE Uid=InvoiceUid),RoundingDirectionSnapshot=(SELECT RoundingDirection FROM Invoices WHERE Uid=InvoiceUid);");

                    var legacy = new List<Product>();
                    using (var q = c.CreateCommand())
                    {
                        q.Transaction = tx;
                        q.CommandText = "SELECT Name,BasketName,COALESCE(BasketTareKgExact,CAST(BasketTareKg AS TEXT)),COALESCE(DefaultLossPercentExact,CAST(DefaultLossPercent AS TEXT)),COALESCE(DefaultPriceExact,CAST(DefaultPrice AS TEXT)) FROM Products ORDER BY Id";
                        using (var r = q.ExecuteReader())
                        {
                            while (r.Read())
                            {
                                legacy.Add(new Product
                                {
                                    Name = Convert.ToString(r[0], CultureInfo.InvariantCulture),
                                    BasketName = Convert.ToString(r[1], CultureInfo.InvariantCulture),
                                    BasketTareKg = decimal.Parse(Convert.ToString(r[2], CultureInfo.InvariantCulture), CultureInfo.InvariantCulture),
                                    DefaultLossPercent = decimal.Parse(Convert.ToString(r[3], CultureInfo.InvariantCulture), CultureInfo.InvariantCulture),
                                    DefaultPrice = decimal.Parse(Convert.ToString(r[4], CultureInfo.InvariantCulture), CultureInfo.InvariantCulture)
                                });
                            }
                        }
                    }

                    foreach (var p in legacy)
                    {
                        string basketName = string.IsNullOrWhiteSpace(p.BasketName) ? "بدون سبد" : p.BasketName.Trim();
                        Exec(c, tx, "INSERT OR IGNORE INTO CargoTypes(Name,LossExact,PriceExact) VALUES(@n,@l,@p)",
                            ("@n", p.Name), ("@l", Exact(p.DefaultLossPercent)), ("@p", Exact(p.DefaultPrice)));
                        Exec(c, tx, "INSERT OR IGNORE INTO Baskets(Name,TareExact) VALUES(@b,@t)",
                            ("@b", basketName), ("@t", Exact(p.BasketTareKg)));
                        Exec(c, tx, @"INSERT OR IGNORE INTO CargoBaskets(CargoId,BasketId)
SELECT c.Id,b.Id FROM CargoTypes c,Baskets b WHERE c.Name=@n AND b.Name=@b AND b.TareExact=@t",
                            ("@n", p.Name), ("@b", basketName), ("@t", Exact(p.BasketTareKg)));
                    }

                    Exec(c, tx, "INSERT INTO SchemaMigrations VALUES(3,@d,'Independent cargo and basket catalogs; immutable historical snapshots')",
                        ("@d", DateTime.UtcNow.ToString("s", CultureInfo.InvariantCulture)));
                    tx.Commit();
                }
            }
        }

        public static List<CargoType> Loads()
        {
            using (var connection = Database.Open()) return ReadLoads(connection, null, false);
        }

        public static List<CargoType> LoadsForManagement()
        {
            using (var connection = Database.Open()) return ReadLoads(connection, null, true);
        }

        private static List<CargoType> ReadLoads(SQLiteConnection connection, SQLiteTransaction transaction, bool includeInactive)
        {
            var result = new List<CargoType>();
            using (var command = connection.CreateCommand())
            {
                if (transaction != null) command.Transaction = transaction;
                command.CommandText = "SELECT Id,Name,LossExact,PriceExact,IsActive FROM CargoTypes" +
                    (includeInactive ? "" : " WHERE IsActive=1") + " ORDER BY Name,Id";
                using (var reader = command.ExecuteReader())
                {
                    while (reader.Read())
                    {
                        result.Add(new CargoType
                        {
                            Id = reader.GetInt32(0),
                            Name = reader.GetString(1),
                            LossPercent = decimal.Parse(reader.GetString(2), CultureInfo.InvariantCulture),
                            Price = decimal.Parse(reader.GetString(3), CultureInfo.InvariantCulture),
                            IsActive = Convert.ToInt32(reader[4], CultureInfo.InvariantCulture) == 1
                        });
                    }
                }
            }
            return result;
        }

        public static List<Basket> BasketsForManagement()
        {
            using (var connection = Database.Open()) return ReadBaskets(connection, null, null, true);
        }

        public static List<Basket> Baskets(int? cargoId = null)
        {
            using (var connection = Database.Open()) return ReadBaskets(connection, null, cargoId, false);
        }

        private static List<Basket> ReadBaskets(SQLiteConnection connection, SQLiteTransaction transaction, int? cargoId, bool includeInactive)
        {
            var result = new List<Basket>();
            using (var command = connection.CreateCommand())
            {
                if (transaction != null) command.Transaction = transaction;
                if (includeInactive)
                    command.CommandText = "SELECT Id,Name,TareExact,ColorHex,IsActive FROM Baskets ORDER BY Name,TareExact,Id";
                else if (cargoId.HasValue)
                    command.CommandText = @"SELECT b.Id,b.Name,b.TareExact,b.ColorHex,cb.ProductName
FROM Baskets b JOIN CargoBaskets cb ON cb.BasketId=b.Id
JOIN CargoTypes ct ON ct.Id=cb.CargoId
WHERE cb.CargoId=@id AND b.IsActive=1 AND cb.IsActive=1 AND ct.IsActive=1
ORDER BY cb.ProductName,b.Name,b.Id";
                else
                    command.CommandText = @"SELECT Id,Name,TareExact,ColorHex,'' AS ProductName
FROM Baskets WHERE IsActive=1 ORDER BY Name,TareExact,Id";
                if (!includeInactive && cargoId.HasValue) command.Parameters.AddWithValue("@id", cargoId.Value);
                using (var reader = command.ExecuteReader())
                {
                    while (reader.Read())
                    {
                        var basket = new Basket
                        {
                            Id = reader.GetInt32(0),
                            Name = reader.GetString(1),
                            TareKg = decimal.Parse(reader.GetString(2), CultureInfo.InvariantCulture),
                            ColorHex = reader.IsDBNull(3) ? "#D8E1E8" : reader.GetString(3)
                        };
                        if (includeInactive)
                            basket.IsActive = Convert.ToInt32(reader[4], CultureInfo.InvariantCulture) == 1;
                        else
                        {
                            basket.ProductName = reader.IsDBNull(4) ? "" : reader.GetString(4);
                            basket.IsActive = true;
                        }
                        result.Add(basket);
                    }
                }
            }
            return result;
        }

        public static List<CatalogProduct> Products()
        {
            using (var connection = Database.Open()) return ReadProducts(connection, null);
        }

        private static List<CatalogProduct> ReadProducts(SQLiteConnection connection, SQLiteTransaction transaction)
        {
            var result = new List<CatalogProduct>();
            using (var command = connection.CreateCommand())
            {
                if (transaction != null) command.Transaction = transaction;
                command.CommandText = @"SELECT ct.Id,b.Id,cb.ProductName,ct.Name,b.Name,b.TareExact,b.ColorHex,ct.LossExact,ct.PriceExact
FROM CargoBaskets cb JOIN CargoTypes ct ON ct.Id=cb.CargoId JOIN Baskets b ON b.Id=cb.BasketId
WHERE cb.IsActive=1 AND ct.IsActive=1 AND b.IsActive=1 ORDER BY cb.ProductName,ct.Name,b.Name,b.Id";
                using (var reader = command.ExecuteReader())
                {
                    while (reader.Read()) result.Add(new CatalogProduct
                    {
                        CargoId = reader.GetInt32(0),
                        BasketId = reader.GetInt32(1),
                        Name = reader.GetString(2),
                        CargoName = reader.GetString(3),
                        BasketName = reader.GetString(4),
                        TareKg = decimal.Parse(reader.GetString(5), CultureInfo.InvariantCulture),
                        ColorHex = reader.GetString(6),
                        LossPercent = decimal.Parse(reader.GetString(7), CultureInfo.InvariantCulture),
                        Price = decimal.Parse(reader.GetString(8), CultureInfo.InvariantCulture)
                    });
                }
            }
            return result;
        }

        // Share one read transaction/connection across the invoice selectors; callers keep this snapshot
        // until their explicit catalog reload, while save/selection paths still recheck live database state.
        internal static ActiveCatalogSnapshot ReadActiveSnapshot()
        {
            using (var connection = Database.Open())
            using (var transaction = connection.BeginTransaction(IsolationLevel.Serializable))
            {
                var snapshot = new ActiveCatalogSnapshot();
                snapshot.Loads.AddRange(ReadLoads(connection, transaction, false));
                snapshot.Baskets.AddRange(ReadBaskets(connection, transaction, null, false));
                snapshot.Products.AddRange(ReadProducts(connection, transaction));
                transaction.Commit();
                return snapshot;
            }
        }

        public static int SaveCargo(string name, decimal loss, decimal price, int? id = null, bool isActive = true)
        {
            if (string.IsNullOrWhiteSpace(name) || loss < 0 || loss > 100 || price < 0)
                throw new ArgumentException("نام مرکبات، افت صفر تا صد و فی نامنفی الزامی است.");
            DatabaseBackupService.CreateBackup();
            using (var c = Database.Open())
            using (var tx = c.BeginTransaction())
            {
                Exec(c, tx,
                    id.HasValue
                        ? "UPDATE CargoTypes SET Name=@n,LossExact=@l,PriceExact=@p,IsActive=@active WHERE Id=@id"
                        : "INSERT INTO CargoTypes(Name,LossExact,PriceExact,IsActive) VALUES(@n,@l,@p,@active)",
                    ("@n", name.Trim()), ("@l", Exact(loss)), ("@p", Exact(price)), ("@active", isActive ? 1 : 0), ("@id", id));
                int result = id ?? (int)c.LastInsertRowId;
                RecordChange(c, tx, "CARGO_SAVE", "CargoId=" + result + ";Name=" + name.Trim());
                tx.Commit();
                return result;
            }
        }

        public static int SaveBasket(string name, decimal tare, int? id = null, string colorHex = null, bool isActive = true)
        {
            if (string.IsNullOrWhiteSpace(name) || tare < 0)
                throw new ArgumentException("نام و وزن نامنفی سبد الزامی است.");
            if (string.IsNullOrWhiteSpace(colorHex))
            {
                colorHex = "#D8E1E8";
                if (id.HasValue)
                {
                    using (var read = Database.Open())
                    using (var q = read.CreateCommand())
                    {
                        q.CommandText = "SELECT ColorHex FROM Baskets WHERE Id=@id";
                        q.Parameters.AddWithValue("@id", id.Value);
                        var existingColor = q.ExecuteScalar();
                        if (existingColor != null && existingColor != DBNull.Value) colorHex = Convert.ToString(existingColor, CultureInfo.InvariantCulture);
                    }
                }
            }
            colorHex = NormalizeColor(colorHex);
            DatabaseBackupService.CreateBackup();
            using (var c = Database.Open())
            using (var tx = c.BeginTransaction())
            {
                Exec(c, tx,
                    id.HasValue
                        ? "UPDATE Baskets SET Name=@n,TareExact=@t,ColorHex=@color,IsActive=@active WHERE Id=@id"
                        : "INSERT INTO Baskets(Name,TareExact,ColorHex,IsActive) VALUES(@n,@t,@color,@active)",
                    ("@n", name.Trim()), ("@t", Exact(tare)), ("@color", colorHex), ("@active", isActive ? 1 : 0), ("@id", id));
                int result = id ?? (int)c.LastInsertRowId;
                RecordChange(c, tx, "BASKET_SAVE", "BasketId=" + result + ";Name=" + name.Trim() + ";Tare=" + Exact(tare) + ";Color=" + colorHex);
                tx.Commit();
                return result;
            }
        }

        public static void SaveProductCombination(int cargoId, int basketId, string productName, bool isActive = true)
        {
            DatabaseBackupService.CreateBackup();
            using (var c = Database.Open())
            using (var tx = c.BeginTransaction(IsolationLevel.Serializable))
            {
                string cargoName;
                string basketName;
                using (var q = c.CreateCommand())
                {
                    q.Transaction = tx;
                    q.CommandText = "SELECT Name FROM CargoTypes WHERE Id=@id";
                    q.Parameters.AddWithValue("@id", cargoId);
                    cargoName = Convert.ToString(q.ExecuteScalar(), CultureInfo.InvariantCulture);
                }
                using (var q = c.CreateCommand())
                {
                    q.Transaction = tx;
                    q.CommandText = "SELECT Name FROM Baskets WHERE Id=@id";
                    q.Parameters.AddWithValue("@id", basketId);
                    basketName = Convert.ToString(q.ExecuteScalar(), CultureInfo.InvariantCulture);
                }
                if (string.IsNullOrWhiteSpace(cargoName) || string.IsNullOrWhiteSpace(basketName))
                    throw new ArgumentException("نوع مرکبات و سبد باید از اطلاعات ثبت‌شده انتخاب شوند.");
                string displayName = string.IsNullOrWhiteSpace(productName)
                    ? cargoName.Trim() + " - " + basketName.Trim()
                    : productName.Trim();
                if (displayName.Length > 200 || displayName.Any(char.IsControl))
                    throw new ArgumentException("نام محصول نامعتبر است.");

                Exec(c, tx, @"INSERT OR IGNORE INTO CargoBaskets(CargoId,BasketId,ProductName,IsActive)
VALUES(@cargo,@basket,@name,@active)",
                    ("@cargo", cargoId), ("@basket", basketId), ("@name", displayName), ("@active", isActive ? 1 : 0));
                Exec(c, tx, @"UPDATE CargoBaskets SET ProductName=@name,IsActive=@active
WHERE CargoId=@cargo AND BasketId=@basket",
                    ("@name", displayName), ("@active", isActive ? 1 : 0), ("@cargo", cargoId), ("@basket", basketId));
                RecordChange(c, tx, "PRODUCT_COMBINATION_SAVE", "CargoId=" + cargoId + ";BasketId=" + basketId + ";Name=" + displayName + ";Active=" + (isActive ? "1" : "0"));
                tx.Commit();
            }
        }

        public static int SaveCargoWithBasket(string name, decimal loss, decimal price, int basketId, int? cargoId = null)
        {
            if (string.IsNullOrWhiteSpace(name) || loss < 0 || loss > 100 || price < 0)
                throw new ArgumentException("نام مرکبات، افت صفر تا صد و فی نامنفی الزامی است.");
            DatabaseBackupService.CreateBackup();
            using (var c = Database.Open())
            using (var tx = c.BeginTransaction(IsolationLevel.Serializable))
            {
                string basketName;
                using (var lookup = c.CreateCommand())
                {
                    lookup.Transaction = tx;
                    lookup.CommandText = "SELECT Name FROM Baskets WHERE Id=@id AND IsActive=1";
                    lookup.Parameters.AddWithValue("@id", basketId);
                    basketName = Convert.ToString(lookup.ExecuteScalar(), CultureInfo.InvariantCulture);
                }
                if (string.IsNullOrWhiteSpace(basketName))
                    throw new ArgumentException("سبد انتخابی فعال نیست؛ ابتدا سبد را تعریف یا فعال کنید.");

                if (cargoId.HasValue)
                {
                    Exec(c, tx, "UPDATE CargoTypes SET Name=@n,LossExact=@l,PriceExact=@p,IsActive=1 WHERE Id=@id",
                        ("@n", name.Trim()), ("@l", Exact(loss)), ("@p", Exact(price)), ("@id", cargoId.Value));
                    if (Convert.ToInt32(Scalar(c, tx, "SELECT changes()"), CultureInfo.InvariantCulture) != 1)
                        throw new InvalidOperationException("نوع مرکبات برای ویرایش پیدا نشد.");
                }
                else
                {
                    Exec(c, tx, "INSERT INTO CargoTypes(Name,LossExact,PriceExact,IsActive) VALUES(@n,@l,@p,1)",
                        ("@n", name.Trim()), ("@l", Exact(loss)), ("@p", Exact(price)));
                    cargoId = (int)c.LastInsertRowId;
                }

                string productName = name.Trim() + " - " + basketName.Trim();
                if (productName.Length > 200) throw new ArgumentException("نام ترکیب محصول حداکثر ۲۰۰ نویسه باشد.");
                Exec(c, tx, @"INSERT OR IGNORE INTO CargoBaskets(CargoId,BasketId,ProductName,IsActive)
VALUES(@c,@b,@name,1)", ("@c", cargoId.Value), ("@b", basketId), ("@name", productName));
                Exec(c, tx, @"UPDATE CargoBaskets SET ProductName=@name,IsActive=1 WHERE CargoId=@c AND BasketId=@b",
                    ("@name", productName), ("@c", cargoId.Value), ("@b", basketId));
                RecordChange(c, tx, "CARGO_AND_PRODUCT_SAVE", "CargoId=" + cargoId.Value + ";BasketId=" + basketId + ";ProductName=" + productName);
                tx.Commit();
                return cargoId.Value;
            }
        }

        private static object Scalar(SQLiteConnection c, SQLiteTransaction tx, string sql)
        {
            using (var q = c.CreateCommand())
            {
                q.Transaction = tx;
                q.CommandText = sql;
                return q.ExecuteScalar();
            }
        }

        public static void AllowBasket(int cargo, int basket)
        {
            SaveProductCombination(cargo, basket, null, true);
        }

        public static bool IsAllowed(int cargo, int basket)
        {
            using (var c = Database.Open())
            using (var q = c.CreateCommand())
            {
                q.CommandText = @"SELECT COUNT(*) FROM CargoBaskets cb
JOIN CargoTypes ct ON ct.Id=cb.CargoId JOIN Baskets b ON b.Id=cb.BasketId
WHERE cb.CargoId=@c AND cb.BasketId=@b AND cb.IsActive=1 AND ct.IsActive=1 AND b.IsActive=1";
                q.Parameters.AddWithValue("@c", cargo);
                q.Parameters.AddWithValue("@b", basket);
                return Convert.ToInt32(q.ExecuteScalar(), CultureInfo.InvariantCulture) == 1;
            }
        }

        public static string NormalizeColor(string colorHex)
        {
            string value = (colorHex ?? "").Trim().ToUpperInvariant();
            if (value.Length != 7 || value[0] != '#')
                throw new ArgumentException("رنگ باید در قالب #RRGGBB باشد.");
            for (int i = 1; i < value.Length; i++)
                if (!Uri.IsHexDigit(value[i])) throw new ArgumentException("کد رنگ معتبر نیست.");
            return value;
        }

        private static void RecordChange(SQLiteConnection c, SQLiteTransaction tx, string eventName, string details)
        {
            Exec(c, tx, "INSERT INTO InvoiceHistory(InvoiceUid,Event,Details,CreatedAt) VALUES(NULL,@event,@details,@date)",
                ("@event", eventName), ("@details", details), ("@date", DateTime.UtcNow.ToString("s", CultureInfo.InvariantCulture)));
        }

        private static string Exact(decimal x) => x.ToString(CultureInfo.InvariantCulture);

        private static void Exec(SQLiteConnection c, SQLiteTransaction tx, string sql, params (string, object)[] args)
        {
            using (var q = c.CreateCommand())
            {
                q.Transaction = tx;
                q.CommandText = sql;
                foreach (var a in args) q.Parameters.AddWithValue(a.Item1, a.Item2 ?? DBNull.Value);
                q.ExecuteNonQuery();
            }
        }
    }
}
