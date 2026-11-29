using System;
using System.Collections.Generic;
using System.Data;
using System.Data.SQLite;
using System.Globalization;
using System.IO;
using MazandashtInvoiceStudio.Models;

namespace MazandashtInvoiceStudio.Services
{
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
                    version = Convert.ToInt32(q.ExecuteScalar());
                }
                if (version > 5) throw new InvalidOperationException("این پایگاه داده متعلق به نسخه جدیدتری است؛ ارتقا لازم است.");
                if (version >= 3) return;
                // Always back up v2, including empty databases. Failure must abort before DDL.
                DatabaseBackupService.CreateBackup(Path.Combine(DatabaseBackupService.BackupDirectory,
                    "BeforeCatalogMigration-" + DateTime.UtcNow.ToString("yyyyMMdd-HHmmss-fffffff") + ".db"));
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
                        using (var r = q.ExecuteReader()) while (r.Read()) legacy.Add(new Product {
                            Name = Convert.ToString(r[0]), BasketName = Convert.ToString(r[1]),
                            BasketTareKg = decimal.Parse(Convert.ToString(r[2]), CultureInfo.InvariantCulture),
                            DefaultLossPercent = decimal.Parse(Convert.ToString(r[3]), CultureInfo.InvariantCulture),
                            DefaultPrice = decimal.Parse(Convert.ToString(r[4]), CultureInfo.InvariantCulture) });
                    }
                    foreach (var p in legacy)
                    {
                        Exec(c, tx, "INSERT OR IGNORE INTO CargoTypes(Name,LossExact,PriceExact) VALUES(@n,@l,@p)", ("@n",p.Name),("@l",Exact(p.DefaultLossPercent)),("@p",Exact(p.DefaultPrice)));
                        Exec(c, tx, "INSERT OR IGNORE INTO Baskets(Name,TareExact) VALUES(@b,@t)",("@b",string.IsNullOrWhiteSpace(p.BasketName) ? "بدون سبد" : p.BasketName),("@t",Exact(p.BasketTareKg)));
                        Exec(c, tx, @"INSERT OR IGNORE INTO CargoBaskets(CargoId,BasketId) SELECT c.Id,b.Id FROM CargoTypes c,Baskets b WHERE c.Name=@n AND b.Name=@b AND b.TareExact=@t", ("@n",p.Name),("@b",string.IsNullOrWhiteSpace(p.BasketName) ? "بدون سبد" : p.BasketName),("@t",Exact(p.BasketTareKg)));
                    }
                    // Historical invoice rows deliberately keep their original snapshots and no guessed IDs.
                    Exec(c, tx,"INSERT INTO SchemaMigrations VALUES(3,@d,'Independent cargo and basket catalogs; immutable historical snapshots')",("@d",DateTime.UtcNow.ToString("s")));
                    tx.Commit();
                }
            }
        }

        public static List<CargoType> Loads()
        {
            var result = new List<CargoType>();
            using (var c = Database.Open()) using (var q = c.CreateCommand())
            {
                q.CommandText = "SELECT Id,Name,LossExact,PriceExact FROM CargoTypes ORDER BY Name,Id";
                using (var r = q.ExecuteReader()) while(r.Read()) result.Add(new CargoType { Id=r.GetInt32(0),Name=r.GetString(1),LossPercent=decimal.Parse(r.GetString(2),CultureInfo.InvariantCulture),Price=decimal.Parse(r.GetString(3),CultureInfo.InvariantCulture) });
            }
            return result;
        }
        public static List<Basket> Baskets(int? cargoId = null)
        {
            var result = new List<Basket>();
            using (var c = Database.Open()) using (var q = c.CreateCommand())
            {
                q.CommandText = "SELECT b.Id,b.Name,b.TareExact FROM Baskets b " + (cargoId.HasValue ? "JOIN CargoBaskets cb ON cb.BasketId=b.Id WHERE cb.CargoId=@id " : "") + "ORDER BY b.Name,b.Id";
                if(cargoId.HasValue) q.Parameters.AddWithValue("@id",cargoId.Value);
                using(var r=q.ExecuteReader()) while(r.Read()) result.Add(new Basket { Id=r.GetInt32(0),Name=r.GetString(1),TareKg=decimal.Parse(r.GetString(2),CultureInfo.InvariantCulture) });
            }
            return result;
        }
        public static int SaveCargo(string name, decimal loss, decimal price, int? id = null)
        {
            if(string.IsNullOrWhiteSpace(name) || loss<0 || loss>100 || price<0) throw new ArgumentException("نام بار، افت صفر تا صد و فی نامنفی الزامی است.");
            using(var c=Database.Open()) using(var tx=c.BeginTransaction())
            {
                Exec(c,tx,id.HasValue ? "UPDATE CargoTypes SET Name=@n,LossExact=@l,PriceExact=@p WHERE Id=@id" : "INSERT INTO CargoTypes(Name,LossExact,PriceExact) VALUES(@n,@l,@p)",("@n",name.Trim()),("@l",Exact(loss)),("@p",Exact(price)),("@id",id));
                int result=id ?? (int)c.LastInsertRowId; tx.Commit(); return result;
            }
        }
        public static int SaveBasket(string name,decimal tare,int? id=null)
        {
            if(string.IsNullOrWhiteSpace(name) || tare<0) throw new ArgumentException("نام و وزن نامنفی سبد الزامی است.");
            using(var c=Database.Open()) using(var tx=c.BeginTransaction())
            {
                Exec(c,tx,id.HasValue ? "UPDATE Baskets SET Name=@n,TareExact=@t WHERE Id=@id" : "INSERT INTO Baskets(Name,TareExact) VALUES(@n,@t)",("@n",name.Trim()),("@t",Exact(tare)),("@id",id));
                int result=id ?? (int)c.LastInsertRowId; tx.Commit(); return result;
            }
        }
        public static void AllowBasket(int cargo,int basket)
        {
            using(var c=Database.Open()) using(var tx=c.BeginTransaction()) { Exec(c,tx,"INSERT OR IGNORE INTO CargoBaskets VALUES(@c,@b)",("@c",cargo),("@b",basket)); tx.Commit(); }
        }
        public static bool IsAllowed(int cargo,int basket)
        {
            using(var c=Database.Open()) using(var q=c.CreateCommand()) { q.CommandText="SELECT COUNT(*) FROM CargoBaskets WHERE CargoId=@c AND BasketId=@b";q.Parameters.AddWithValue("@c",cargo);q.Parameters.AddWithValue("@b",basket);return Convert.ToInt32(q.ExecuteScalar())==1; }
        }
        private static string Exact(decimal x)=>x.ToString(CultureInfo.InvariantCulture);
        private static void Exec(SQLiteConnection c,SQLiteTransaction tx,string sql,params (string,object)[] args)
        {
            using(var q=c.CreateCommand()) { q.Transaction=tx;q.CommandText=sql;foreach(var a in args)q.Parameters.AddWithValue(a.Item1,a.Item2??DBNull.Value);q.ExecuteNonQuery(); }
        }
    }
}
