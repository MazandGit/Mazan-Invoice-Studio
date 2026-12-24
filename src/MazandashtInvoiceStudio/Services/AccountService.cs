using System;
using System.Collections.Generic;
using System.Data;
using System.Data.SQLite;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Net.Mail;
using MazandashtInvoiceStudio.Models;

namespace MazandashtInvoiceStudio.Services
{
    internal static class AccountService
    {
        internal static void Migrate()
        {
            using(var c=Database.Open())using(var q=c.CreateCommand())
            {
                q.CommandText="SELECT COALESCE(MAX(Version),0) FROM SchemaMigrations";
                if(Convert.ToInt32(q.ExecuteScalar())>=8)return;
            }
            Backup("BeforeAccounts-v8");
            using(var c=Database.Open())using(var tx=c.BeginTransaction(IsolationLevel.Serializable))using(var q=c.CreateCommand())
            {
                q.Transaction=tx;
                q.CommandText="ALTER TABLE Customers ADD COLUMN FirstName TEXT NOT NULL DEFAULT ''; ALTER TABLE Customers ADD COLUMN LastName TEXT NOT NULL DEFAULT ''; ALTER TABLE Customers ADD COLUMN NationalId TEXT NOT NULL DEFAULT ''; ALTER TABLE Customers ADD COLUMN Address TEXT NOT NULL DEFAULT ''; CREATE TABLE AccountSequence(Id INTEGER PRIMARY KEY CHECK(Id=1),NextValue INTEGER NOT NULL); INSERT INTO AccountSequence VALUES(1,1); INSERT INTO SchemaMigrations(Version,AppliedAt,Description) VALUES(8,@date,'Structured account profiles and automatic codes; legacy identities preserved');";
                q.Parameters.AddWithValue("@date",DateTime.UtcNow.ToString("s",CultureInfo.InvariantCulture));q.ExecuteNonQuery();tx.Commit();
            }
        }
        private static void Backup(string prefix)=>DatabaseBackupService.CreateBackup(Path.Combine(DatabaseBackupService.BackupDirectory,prefix+"-"+DateTime.UtcNow.ToString("yyyyMMdd-HHmmss-fffffff",CultureInfo.InvariantCulture)+".db"));
        private static string Digits(string text)
        {
            return new string((text??"").Trim().Select(ch=>ch>='۰'&&ch<='۹'?(char)('0'+ch-'۰'):ch>='٠'&&ch<='٩'?(char)('0'+ch-'٠'):ch).ToArray());
        }
        internal static string Mobile(string text)
        {
            var value=Digits(text).Replace(" ","").Replace("-","");
            if(value.StartsWith("+98",StringComparison.Ordinal))value="0"+value.Substring(3);
            else if(value.StartsWith("0098",StringComparison.Ordinal))value="0"+value.Substring(4);
            if(value.Length!=11||!value.StartsWith("09",StringComparison.Ordinal)||value.Any(ch=>ch<'0'||ch>'9'))throw new ArgumentException("شماره موبایل الزامی است؛ شماره ۱۱ رقمی با ۰۹ وارد کنید.");
            return value;
        }
        internal static bool PhonesEqual(string left, string right)
        {
            if (string.IsNullOrWhiteSpace(left) || string.IsNullOrWhiteSpace(right))
                return string.IsNullOrWhiteSpace(left) && string.IsNullOrWhiteSpace(right);
            try { return string.Equals(Mobile(left), Mobile(right), StringComparison.Ordinal); }
            catch (ArgumentException) { return string.Equals(Digits(left), Digits(right), StringComparison.Ordinal); }
        }
        internal static string Email(string text)
        {
            string value=(text??"").Trim();
            if(value.Length==0)return "";
            if(value.Length>254 || value.Any(char.IsControl) || value.Any(char.IsWhiteSpace))throw new ArgumentException("نشانی ایمیل معتبر نیست یا بیش از ۲۵۴ نویسه دارد.");
            try
            {
                var address=new MailAddress(value);
                if(!string.Equals(address.Address,value,StringComparison.OrdinalIgnoreCase))throw new ArgumentException("نشانی ایمیل معتبر نیست.");
            }
            catch(FormatException ex){throw new ArgumentException("نشانی ایمیل معتبر نیست.",ex);}
            return value;
        }
        internal static string National(string text)
        {
            var value=Digits(text);
            if(value.Length==0)return "";
            if(value.Length!=10||value.Any(ch=>ch<'0'||ch>'9')||value.All(ch=>ch==value[0]))throw new ArgumentException("کد ملی باید ۱۰ رقم معتبر باشد یا خالی بماند.");
            int sum=0;for(int i=0;i<9;i++)sum+=(value[i]-'0')*(10-i);int rem=sum%11;
            if(value[9]-'0'!=(rem<2?rem:11-rem))throw new ArgumentException("رقم کنترل کد ملی صحیح نیست؛ کد را اصلاح کنید یا خالی بگذارید.");
            return value;
        }
        internal static Customer FindByPhoneOrName(string displayName, string phone, int excludeId = 0)
        {
            string name = (displayName ?? "").Trim();
            string normalizedPhone = "";
            if (!string.IsNullOrWhiteSpace(phone))
            {
                try { normalizedPhone = Mobile(phone); }
                catch (ArgumentException) { }
            }

            using (var connection = Database.Open())
            {
                if (normalizedPhone.Length > 0)
                {
                    List<Customer> byPhone = ReadContactMatches(connection,
                        "Phone=@phone", "@phone", normalizedPhone, excludeId);
                    if (byPhone.Count == 1) return byPhone[0];
                    if (byPhone.Count > 1)
                    {
                        List<Customer> namedMatches = byPhone.Where(item =>
                            string.Equals(item.Name, name, StringComparison.OrdinalIgnoreCase)).Take(2).ToList();
                        return namedMatches.Count == 1 ? namedMatches[0] : null;
                    }
                }
                if (name.Length == 0) return null;
                List<Customer> byName = ReadContactMatches(connection,
                    "Name=@name COLLATE NOCASE", "@name", name, excludeId);
                return byName.Count == 1 ? byName[0] : null;
            }
        }

        private static List<Customer> ReadContactMatches(SQLiteConnection connection, string predicate,
            string parameterName, string value, int excludeId)
        {
            var matches = new List<Customer>();
            using (var command = connection.CreateCommand())
            {
                command.CommandText = @"SELECT Id,Code,Name,FirstName,LastName,Phone,Email,Address,Details,NationalId,PartyRole
FROM Customers WHERE " + predicate + " AND Id<>@exclude ORDER BY Name,Code";
                command.Parameters.AddWithValue(parameterName, value);
                command.Parameters.AddWithValue("@exclude", excludeId);
                using (var reader = command.ExecuteReader())
                    while (reader.Read())
                        matches.Add(new Customer
                        {
                            Id = reader.GetInt32(0), Code = reader.GetString(1), Name = reader.GetString(2),
                            FirstName = reader.IsDBNull(3) ? "" : reader.GetString(3),
                            LastName = reader.IsDBNull(4) ? "" : reader.GetString(4),
                            Phone = reader.IsDBNull(5) ? "" : reader.GetString(5),
                            Email = reader.IsDBNull(6) ? "" : reader.GetString(6),
                            Address = reader.IsDBNull(7) ? "" : reader.GetString(7),
                            Details = reader.IsDBNull(8) ? "" : reader.GetString(8),
                            NationalId = reader.IsDBNull(9) ? "" : reader.GetString(9),
                            PartyRole = reader.IsDBNull(10) ? "نامشخص" : reader.GetString(10)
                        });
            }
            return matches;
        }

        internal static string Save(string first,string last,string phone,string national,int id=0,string role="هر دو",string address="",string details="",string legacyName=null,string email="")
        {
            first=(first??"").Trim();last=(last??"").Trim();
            bool keepLegacy=id>0&&first.Length==0&&last.Length==0&&!string.IsNullOrWhiteSpace(legacyName);
            if(!keepLegacy&&(first.Length==0||last.Length==0))throw new ArgumentException("نام و نام خانوادگی را وارد کنید.");
            phone=Mobile(phone);national=National(national);email=Email(email);
            if(!new[]{"هر دو","خریدار","فروشنده","نامشخص"}.Contains(role))throw new ArgumentException("نوع حساب معتبر نیست.");
            Backup("BeforeAccountSave");
            using(var c=Database.Open())using(var tx=c.BeginTransaction(IsolationLevel.Serializable))using(var q=c.CreateCommand())
            {
                q.Transaction=tx;
                string code;
                if(id>0)
                {
                    q.CommandText="SELECT Code FROM Customers WHERE Id=@id";q.Parameters.AddWithValue("@id",id);
                    code=Convert.ToString(q.ExecuteScalar());if(string.IsNullOrEmpty(code))throw new ArgumentException("حساب دیگر موجود نیست؛ فهرست را تازه‌سازی کنید.");
                }
                else
                {
                    q.CommandText="SELECT NextValue FROM AccountSequence WHERE Id=1";long next=Convert.ToInt64(q.ExecuteScalar());
                    do {code="P-"+next.ToString("D6",CultureInfo.InvariantCulture);next++;q.CommandText="SELECT COUNT(*) FROM Customers WHERE Code=@candidate";q.Parameters.Clear();q.Parameters.AddWithValue("@candidate",code);}while(Convert.ToInt32(q.ExecuteScalar())!=0);
                    q.CommandText="UPDATE AccountSequence SET NextValue=@next WHERE Id=1";q.Parameters.Clear();q.Parameters.AddWithValue("@next",next);q.ExecuteNonQuery();
                }
                q.Parameters.Clear();
                q.CommandText=id>0?"UPDATE Customers SET Name=@name,FirstName=@first,LastName=@last,Phone=@phone,NationalId=@national,PartyRole=@role,Address=@address,Details=@details,Email=@email WHERE Id=@id":"INSERT INTO Customers(Code,Name,FirstName,LastName,Phone,NationalId,PartyRole,Address,Details,Email) VALUES(@code,@name,@first,@last,@phone,@national,@role,@address,@details,@email)";
                q.Parameters.AddWithValue("@id",id);q.Parameters.AddWithValue("@code",code);q.Parameters.AddWithValue("@name",keepLegacy?legacyName.Trim():first+" "+last);q.Parameters.AddWithValue("@first",first);q.Parameters.AddWithValue("@last",last);q.Parameters.AddWithValue("@phone",phone);q.Parameters.AddWithValue("@national",national);q.Parameters.AddWithValue("@role",role);q.Parameters.AddWithValue("@address",(address??"").Trim());q.Parameters.AddWithValue("@details",(details??"").Trim());q.Parameters.AddWithValue("@email",email);
                q.ExecuteNonQuery();
                ContactDirectoryService.SyncAccount(c, tx, code);
                tx.Commit();return code;
            }
        }
    }
}
