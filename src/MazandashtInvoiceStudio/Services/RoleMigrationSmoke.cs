using System;
using System.IO;
using System.Linq;
namespace MazandashtInvoiceStudio.Services
{
    internal static class RoleMigrationSmoke
    {
        internal static void Run()
        {
            string original=Environment.GetEnvironmentVariable("MAZAN_INVOICE_DATA_DIR"),parent=Database.DataDirectory;string backup=Directory.GetFiles(DatabaseBackupService.BackupDirectory,"BeforeWorkspace-*.db").First();
            try
            {
                foreach(bool fail in new[]{false,true})
                {
                    string dir=Path.Combine(parent,fail?"role-rollback":"role-migration");Directory.CreateDirectory(dir);File.Copy(backup,Path.Combine(dir,"invoices.db"));Environment.SetEnvironmentVariable("MAZAN_INVOICE_DATA_DIR",dir);
                    using(var c=Database.Open())using(var q=c.CreateCommand()){q.CommandText="INSERT INTO Customers(Code,Name,Phone) VALUES('0007','حساب قدیمی','09110000000')";q.ExecuteNonQuery();if(fail){q.CommandText="CREATE TRIGGER FailRole BEFORE INSERT ON SchemaMigrations WHEN NEW.Version=5 BEGIN SELECT RAISE(ABORT,'fixture'); END";q.ExecuteNonQuery();}}
                    bool failed=false;try{Database.Initialize();}catch(Exception){failed=true;}
                    if(fail)
                    {
                        if(!failed)throw new InvalidOperationException("Role migration rollback fixture did not fail.");
                        using(var c=Database.Open())using(var q=c.CreateCommand()){q.CommandText="PRAGMA table_info(Customers)";using(var r=q.ExecuteReader())while(r.Read())if(Convert.ToString(r["name"])=="PartyRole")throw new InvalidOperationException("Role DDL survived rollback.");q.CommandText="SELECT MAX(Version) FROM SchemaMigrations";if(Convert.ToInt32(q.ExecuteScalar())!=4)throw new InvalidOperationException("Role rollback advanced schema.");}
                    }
                    else
                    {
                        if(failed)throw new InvalidOperationException("Role migration failed.");var row=CatalogTransfer.Load("Accounts").Rows[0];if(Convert.ToString(row["Code"])!="0007" || Convert.ToString(row["PartyRole"])!="نامشخص")throw new InvalidOperationException("Migration guessed role or changed code.");int count=Directory.GetFiles(DatabaseBackupService.BackupDirectory,"BeforeWorkspace-*.db").Length;Database.Initialize();if(Directory.GetFiles(DatabaseBackupService.BackupDirectory,"BeforeWorkspace-*.db").Length!=count)throw new InvalidOperationException("Role migration not idempotent.");
                    }
                }
            }finally{Environment.SetEnvironmentVariable("MAZAN_INVOICE_DATA_DIR",original);Database.Initialize();}
        }
    }
}
