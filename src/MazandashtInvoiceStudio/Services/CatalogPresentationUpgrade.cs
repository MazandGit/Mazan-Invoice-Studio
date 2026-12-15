using System;
using System.Data.SQLite;
using System.Globalization;
using System.IO;

namespace MazandashtInvoiceStudio.Services
{
    internal static class CatalogPresentationUpgrade
    {
        internal static void Migrate()
        {
            using (var c = Database.Open())
            {
                int version;
                using (var q = c.CreateCommand())
                {
                    q.CommandText = "SELECT COALESCE(MAX(Version),0) FROM SchemaMigrations";
                    version = Convert.ToInt32(q.ExecuteScalar(), CultureInfo.InvariantCulture);
                }
                if (version > OperationalFinanceUpgrade.Version)
                    throw new InvalidOperationException("پایگاه داده متعلق به نسخه جدیدتری است؛ این نسخه اجازه تغییر آن را ندارد.");
                if (version >= 6) return;
            }

            // v6 adds the basket appearance and turns allowed cargo/basket pairs
            // into named, selectable product definitions. Never run DDL without a backup.
            string backup = Path.Combine(DatabaseBackupService.BackupDirectory,
                "BeforeCatalogProducts-v6-" + DateTime.UtcNow.ToString("yyyyMMdd-HHmmss-fffffff", CultureInfo.InvariantCulture) + ".db");
            try
            {
                DatabaseBackupService.CreateBackup(backup);
            }
            catch (Exception ex)
            {
                throw new InvalidOperationException("برای ارتقای اطلاعات پایه به نسخه ۶، تهیه نسخه پشتیبان الزامی است؛ تغییری اعمال نشد.", ex);
            }

            using (var c = Database.Open())
            using (var tx = c.BeginTransaction(System.Data.IsolationLevel.Serializable))
            {
                EnsureColumn(c, tx, "Baskets", "ColorHex", "TEXT NOT NULL DEFAULT '#D8E1E8'");
                EnsureColumn(c, tx, "Baskets", "IsActive", "INTEGER NOT NULL DEFAULT 1");
                EnsureColumn(c, tx, "CargoTypes", "IsActive", "INTEGER NOT NULL DEFAULT 1");
                EnsureColumn(c, tx, "CargoBaskets", "ProductName", "TEXT NOT NULL DEFAULT ''");
                EnsureColumn(c, tx, "CargoBaskets", "IsActive", "INTEGER NOT NULL DEFAULT 1");

                using (var q = c.CreateCommand())
                {
                    q.Transaction = tx;
                    q.CommandText = @"UPDATE CargoBaskets
SET ProductName=(
    SELECT trim(c.Name) || ' - ' || trim(b.Name)
    FROM CargoTypes c, Baskets b
    WHERE c.Id=CargoBaskets.CargoId AND b.Id=CargoBaskets.BasketId
)
WHERE ProductName IS NULL OR trim(ProductName)='';";
                    q.ExecuteNonQuery();
                }

                using (var q = c.CreateCommand())
                {
                    q.Transaction = tx;
                    q.CommandText = @"INSERT INTO SchemaMigrations(Version,AppliedAt,Description)
VALUES(6,@date,'Basket color and active state; named cargo-basket product combinations')";
                    q.Parameters.AddWithValue("@date", DateTime.UtcNow.ToString("s", CultureInfo.InvariantCulture));
                    q.ExecuteNonQuery();
                }
                tx.Commit();
            }
        }

        private static void EnsureColumn(SQLiteConnection c, SQLiteTransaction tx, string table, string column, string definition)
        {
            bool exists = false;
            using (var q = c.CreateCommand())
            {
                q.Transaction = tx;
                q.CommandText = "PRAGMA table_info(" + table + ")";
                using (var r = q.ExecuteReader())
                {
                    while (r.Read())
                        if (string.Equals(Convert.ToString(r["name"], CultureInfo.InvariantCulture), column, StringComparison.OrdinalIgnoreCase))
                            exists = true;
                }
            }

            if (!exists)
            {
                using (var q = c.CreateCommand())
                {
                    q.Transaction = tx;
                    q.CommandText = "ALTER TABLE " + table + " ADD COLUMN " + column + " " + definition;
                    q.ExecuteNonQuery();
                }
            }
        }
    }
}
