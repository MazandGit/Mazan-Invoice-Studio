using System;
using System.IO;
using MazandashtInvoiceStudio.Models;
namespace MazandashtInvoiceStudio.Services
{
    internal static class InvoiceUpgrade
    {
        internal static void Migrate()
        {
            using(var c=Database.Open())using(var q=c.CreateCommand())
            {
                q.CommandText="SELECT MAX(Version) FROM SchemaMigrations";if(Convert.ToInt32(q.ExecuteScalar())>=4)return;
                DatabaseBackupService.CreateBackup(Path.Combine(DatabaseBackupService.BackupDirectory,"BeforeInvoicePolicy-"+DateTime.UtcNow.ToString("yyyyMMdd-HHmmss-fffffff")+".db"));
var o=new InvoiceOptions {KindUnconfirmed=true,Currency=Database.GetSetting("CurrencyUnit","تومان"),IssuerName=Database.GetSetting("IssuerName","مازندشت"),IssuerDetails=Database.GetSetting("IssuerAddress","")+"\nتلفن: "+Database.GetSetting("IssuerPhone","")};
                using(var tx=c.BeginTransaction())
                {
                    q.Transaction=tx;q.CommandText="ALTER TABLE Invoices ADD COLUMN OptionsJson TEXT; ALTER TABLE Customers ADD COLUMN Details TEXT NOT NULL DEFAULT '';";q.ExecuteNonQuery();

                    q.CommandText="UPDATE Invoices SET OptionsJson=@o;INSERT INTO SchemaMigrations VALUES(4,@d,'Invoice kind, tax, currency and financial policy snapshots')";q.Parameters.AddWithValue("@o",o.ToJson());q.Parameters.AddWithValue("@d",DateTime.UtcNow.ToString("s"));q.ExecuteNonQuery();tx.Commit();
                }
            }
        }
    }
}
