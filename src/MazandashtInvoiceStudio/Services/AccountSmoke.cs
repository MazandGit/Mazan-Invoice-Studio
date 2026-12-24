using System;
using System.IO;
using System.Linq;
using System.Data;
using MazandashtInvoiceStudio.Models;
namespace MazandashtInvoiceStudio.Services
{
    internal static class AccountSmoke
    {
        internal static void Run()
        {
            var before=Database.LoadInvoices();
            string first=AccountService.Save("حساب","آزمون","۰۹۱۲۱۲۳۴۵۶۷","");
            string second=AccountService.Save("شخص","دوم","+989121234568","");
            if(first==second||!first.StartsWith("P-"))throw new InvalidOperationException("Automatic account codes are not unique.");
            int id;
            using(var c=Database.Open())using(var q=c.CreateCommand())
            {
                q.CommandText="SELECT Id FROM Customers WHERE Code=@code";q.Parameters.AddWithValue("@code",first);id=Convert.ToInt32(q.ExecuteScalar());
            }
            string edited=AccountService.Save("حساب","ویرایش","09121234567","",id,"هر دو","نشانی آزمون","جزئیات قابل ویرایش",email:"account-smoke@example.com");
            if(edited!=first)throw new InvalidOperationException("Editing changed the automatic code.");
            Customer byPhone=AccountService.FindByPhoneOrName("حساب ویرایش","۰۹۱۲۱۲۳۴۵۶۷");
            Customer byName=AccountService.FindByPhoneOrName("حساب ویرایش","");
            Customer byNameAfterPhoneChange=AccountService.FindByPhoneOrName("حساب ویرایش","09120009999");
            if(byPhone?.Code!=first || byName?.Code!=first || byNameAfterPhoneChange?.Code!=first ||
                byPhone.Address!="نشانی آزمون" || byPhone.Details!="جزئیات قابل ویرایش" || byPhone.Email!="account-smoke@example.com")
                throw new InvalidOperationException("Account lookup did not match by phone/name or return its supplemental profile after an entered phone changed.");
            foreach(var phone in new[]{"","123","0912123456x"})
            {bool rejected=false;try{AccountService.Save("نام","خانوادگی",phone,"");}catch(ArgumentException){rejected=true;}if(!rejected)throw new InvalidOperationException("Invalid mobile accepted.");}
            bool invalid=false;try{AccountService.Save("نام","", "09121234567","");}catch(ArgumentException){invalid=true;}if(!invalid)throw new InvalidOperationException("Missing last name accepted.");
            invalid=false;try{AccountService.National("1111111111");}catch(ArgumentException){invalid=true;}if(!invalid)throw new InvalidOperationException("Invalid national ID accepted.");
            using(var c=Database.Open())using(var q=c.CreateCommand())
            {
                q.CommandText="SELECT Name||'|'||Phone||'|'||Address||'|'||Details FROM Customers WHERE Id=@id";q.Parameters.AddWithValue("@id",id);
                if(Convert.ToString(q.ExecuteScalar())!="حساب ویرایش|09121234567|نشانی آزمون|جزئیات قابل ویرایش")throw new InvalidOperationException("Account profile did not round-trip.");
                // An imported code must not collide with the next automatically allocated one.
                q.CommandText="SELECT NextValue FROM AccountSequence WHERE Id=1";long next=Convert.ToInt64(q.ExecuteScalar());
                q.CommandText="INSERT INTO Customers(Code,Name,Phone,PartyRole) VALUES(@collision,'Legacy unchanged','old phone','نامشخص')";q.Parameters.AddWithValue("@collision","P-"+next.ToString("D6"));q.ExecuteNonQuery();
                var allocated=AccountService.Save("حساب","بعدی","09121234569","");if(allocated=="P-"+next.ToString("D6"))throw new InvalidOperationException("Imported code collision.");
            }
            if(Database.LoadInvoices().Rows.Count!=before.Rows.Count)throw new InvalidOperationException("Account editing changed invoices.");
            if(!Directory.GetFiles(DatabaseBackupService.BackupDirectory,"BeforeAccounts-v8-*.db").Any())throw new InvalidOperationException("Account migration backup missing.");
            AccountService.Migrate();
            MigrationFailures();
            File.WriteAllText(Path.Combine(Database.DataDirectory,"account-test.log"),"PASS automatic unique codes, imported collision, immutable edit code, required mobile/name, optional national ID, editable profile, migration backup and idempotence");
        }
        private static void MigrationFailures()
        {
            string original=Environment.GetEnvironmentVariable("MAZAN_INVOICE_DATA_DIR"),parent=Database.DataDirectory;
            string source=Directory.GetFiles(DatabaseBackupService.BackupDirectory,"BeforeAccounts-v8-*.db").First();
            try
            {
                foreach(string mode in new[]{"success","rollback","backup-failure"})
                {
                    string dir=Path.Combine(parent,"account-migration-"+mode);Directory.CreateDirectory(dir);File.Copy(source,Path.Combine(dir,"invoices.db"));Environment.SetEnvironmentVariable("MAZAN_INVOICE_DATA_DIR",dir);
                    using(var c=Database.Open())using(var q=c.CreateCommand())
                    {
                        q.CommandText="INSERT INTO Customers(Code,Name,Phone,PartyRole,Details) VALUES('000009','نام تاریخی بدون تفکیک','تلفن قدیمی','نامشخص','جزئیات قبلی')";q.ExecuteNonQuery();
                        if(mode=="rollback"){q.CommandText="CREATE TRIGGER FailAccountMigration BEFORE INSERT ON SchemaMigrations WHEN NEW.Version=8 BEGIN SELECT RAISE(ABORT,'rollback fixture'); END";q.ExecuteNonQuery();}
                    }
                    if(mode=="backup-failure"){Directory.CreateDirectory(Path.GetDirectoryName(DatabaseBackupService.BackupDirectory));File.WriteAllText(DatabaseBackupService.BackupDirectory,"block backup");}
                    bool failed=false;try{AccountService.Migrate();}catch(Exception){failed=true;}
                    if(failed==(mode=="success"))throw new InvalidOperationException("Account migration scenario failed: "+mode);
                    using(var c=Database.Open())using(var q=c.CreateCommand())
                    {
                        q.CommandText="SELECT MAX(Version) FROM SchemaMigrations";if(Convert.ToInt32(q.ExecuteScalar())!=(mode=="success"?8:7))throw new InvalidOperationException("Failed account migration advanced version.");
                        q.CommandText="SELECT Name||'|'||Phone||'|'||Details FROM Customers WHERE Code='000009'";
                        if(Convert.ToString(q.ExecuteScalar())!="نام تاریخی بدون تفکیک|تلفن قدیمی|جزئیات قبلی")throw new InvalidOperationException("Account migration altered legacy identity.");
                        q.CommandText="PRAGMA table_info(Customers)";bool found=false;using(var rd=q.ExecuteReader())while(rd.Read())if(Convert.ToString(rd["name"])=="FirstName")found=true;
                        if(found!=(mode=="success"))throw new InvalidOperationException("Account migration DDL did not roll back.");
                    }
                }
            }
            finally{Environment.SetEnvironmentVariable("MAZAN_INVOICE_DATA_DIR",original);}
        }
    }
}
