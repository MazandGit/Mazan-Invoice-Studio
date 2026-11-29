using System;
using System.IO;
namespace MazandashtInvoiceStudio.Services
{
    internal static class WorkspaceUpgrade
    {
        internal static void Migrate()
        {
            using(var c=Database.Open())using(var q=c.CreateCommand())
            {
                q.CommandText="SELECT MAX(Version) FROM SchemaMigrations";if(Convert.ToInt32(q.ExecuteScalar())>=5)return;
                DatabaseBackupService.CreateBackup(Path.Combine(DatabaseBackupService.BackupDirectory,"BeforeWorkspace-"+DateTime.UtcNow.ToString("yyyyMMdd-HHmmss-fffffff")+".db"));
                using(var tx=c.BeginTransaction()){q.Transaction=tx;q.CommandText="ALTER TABLE Customers ADD COLUMN PartyRole TEXT NOT NULL DEFAULT 'نامشخص'; INSERT INTO SchemaMigrations VALUES(5,@d,'Party role and transactional catalog transfer')";q.Parameters.AddWithValue("@d",DateTime.UtcNow.ToString("s"));q.ExecuteNonQuery();tx.Commit();}
            }
        }
    }
}
