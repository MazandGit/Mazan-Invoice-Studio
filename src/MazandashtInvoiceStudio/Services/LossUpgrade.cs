using System;
using System.Data;
using System.Globalization;
using System.IO;
namespace MazandashtInvoiceStudio.Services
{
    internal static class LossUpgrade
    {
        internal static void Migrate()
        {
            using(var c=Database.Open())using(var q=c.CreateCommand()){q.CommandText="SELECT MAX(Version) FROM SchemaMigrations";if(Convert.ToInt32(q.ExecuteScalar())>=9)return;}
            DatabaseBackupService.CreateBackup(Path.Combine(DatabaseBackupService.BackupDirectory,"BeforeLoss-v9-"+DateTime.UtcNow.ToString("yyyyMMdd-HHmmss-fffffff",CultureInfo.InvariantCulture)+".db"));
            using(var c=Database.Open())using(var tx=c.BeginTransaction(IsolationLevel.Serializable))using(var q=c.CreateCommand())
            {q.Transaction=tx;q.CommandText="ALTER TABLE InvoiceLines ADD COLUMN AbsoluteLossExact TEXT; UPDATE Settings SET Value='34' WHERE Key='UiRowHeight' AND Value IN ('48','52'); UPDATE Settings SET Value='2' WHERE Key='PrintRowPadding' AND Value='5'; INSERT INTO SchemaMigrations VALUES(9,@date,'Exact manual loss weight; historical percentage snapshots unchanged');";q.Parameters.AddWithValue("@date",DateTime.UtcNow.ToString("s"));q.ExecuteNonQuery();tx.Commit();}
        }
    }
}
