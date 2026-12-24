using System;
using System.Data;
using System.Data.SQLite;
using System.Globalization;
using System.Linq;
using System.Net.Mail;

namespace MazandashtInvoiceStudio.Services
{
    internal sealed class ContactDirectoryRecord
    {
        internal string SourceType;
        internal string SourceKey;
        internal string DisplayName;
        internal string Phone;
        internal string Email;
        internal string Address;
        internal string Details;
        internal string NationalId;
        internal string PartyRole;
    }

    /// <summary>Synchronizes contact details from the source forms without creating invoice accounts.</summary>
    internal static class ContactDirectoryService
    {
        internal static void Upsert(SQLiteConnection connection, SQLiteTransaction transaction,
            string sourceType, string sourceKey, string displayName, string phone = null, string email = null,
            string address = null, string details = null, string nationalId = null, string partyRole = null)
        {
            if (connection == null) throw new ArgumentNullException(nameof(connection));
            sourceType = CleanRequired(sourceType, "نوع مخاطب", 40);
            sourceKey = CleanRequired(sourceKey, "شناسه مخاطب", 200);
            displayName = Clean(displayName, "نام مخاطب", 200);
            phone = CleanOptional(phone, "شماره تماس", 100);
            email = CleanOptional(email, "ایمیل", 254);
            address = CleanOptional(address, "نشانی", 2000);
            details = CleanOptional(details, "اطلاعات تکمیلی", 4000);
            nationalId = CleanOptional(nationalId, "شناسه ملی", 80);
            partyRole = CleanOptional(partyRole, "نوع حساب", 80);
            string now = DateTime.UtcNow.ToString("o", CultureInfo.InvariantCulture);

            using (var update = connection.CreateCommand())
            {
                update.Transaction = transaction;
                update.CommandText = @"UPDATE ContactDirectory SET DisplayName=@name,
Phone=CASE WHEN @phone IS NULL THEN Phone ELSE @phone END,
Email=CASE WHEN @email IS NULL THEN Email ELSE @email END,
Address=CASE WHEN @address IS NULL THEN Address ELSE @address END,
Details=CASE WHEN @details IS NULL THEN Details ELSE @details END,
NationalId=CASE WHEN @national IS NULL THEN NationalId ELSE @national END,
PartyRole=CASE WHEN @role IS NULL THEN PartyRole ELSE @role END,UpdatedAt=@updated
WHERE SourceType=@type AND SourceKey=@key";
                AddParameters(update, sourceType, sourceKey, displayName, phone, email, address, details, nationalId, partyRole, now);
                if (update.ExecuteNonQuery() != 0) return;
            }

            using (var insert = connection.CreateCommand())
            {
                insert.Transaction = transaction;
                insert.CommandText = @"INSERT INTO ContactDirectory
(SourceType,SourceKey,DisplayName,Phone,Email,Address,Details,NationalId,PartyRole,UpdatedAt)
VALUES(@type,@key,@name,@phone,@email,@address,@details,@national,@role,@updated)";
                AddParameters(insert, sourceType, sourceKey, displayName, phone ?? "", email ?? "", address ?? "",
                    details ?? "", nationalId ?? "", partyRole ?? "", now);
                insert.ExecuteNonQuery();
            }
        }

        internal static void SyncAccount(SQLiteConnection connection, SQLiteTransaction transaction, string code)
        {
            ContactDirectoryRecord record = null;
            using (var command = connection.CreateCommand())
            {
                command.Transaction = transaction;
                command.CommandText = @"SELECT Code,Name,Phone,Email,Address,Details,NationalId,PartyRole
FROM Customers WHERE Code=@code";
                command.Parameters.AddWithValue("@code", code ?? "");
                using (var reader = command.ExecuteReader())
                    if (reader.Read())
                        record = new ContactDirectoryRecord
                        {
                            SourceType = "account",
                            SourceKey = reader.GetString(0),
                            DisplayName = reader.IsDBNull(1) ? "" : reader.GetString(1),
                            Phone = reader.IsDBNull(2) ? "" : reader.GetString(2),
                            Email = reader.IsDBNull(3) ? "" : reader.GetString(3),
                            Address = reader.IsDBNull(4) ? "" : reader.GetString(4),
                            Details = reader.IsDBNull(5) ? "" : reader.GetString(5),
                            NationalId = reader.IsDBNull(6) ? "" : reader.GetString(6),
                            PartyRole = reader.IsDBNull(7) ? "" : reader.GetString(7)
                        };
            }
            if (record == null) throw new InvalidOperationException("حساب برای همگام‌سازی با دفتر مخاطبین پیدا نشد.");
            Upsert(connection, transaction, record.SourceType, record.SourceKey, record.DisplayName,
                record.Phone, record.Email, record.Address, record.Details, record.NationalId, record.PartyRole);
        }

        internal static void SyncIssuerFromSettings()
        {
            using (var connection = Database.Open())
            using (var transaction = connection.BeginTransaction(IsolationLevel.Serializable))
            {
                string name = Database.GetSetting("IssuerName", "مازندشت");
                string phone = Database.GetSetting("IssuerPhone", "");
                string address = Database.GetSetting("IssuerAddress", "");
                string slogan = Database.GetSetting("IssuerSlogan", "");
                string introduction = Database.GetSetting("IssuerDescription", "");
                string details = string.Join("\n", new[]
                {
                    string.IsNullOrWhiteSpace(slogan) ? "" : "شعار: " + slogan.Trim(),
                    string.IsNullOrWhiteSpace(introduction) ? "" : "معرفی: " + introduction.Trim(),
                    Database.GetSetting("IssuerDetails", "").Trim()
                }.Where(value => !string.IsNullOrWhiteSpace(value)));
                Upsert(connection, transaction, "company", "primary", name, phone,
                    null, address, details, null, "مجموعه");
                transaction.Commit();
            }
        }

        internal static void RememberCommunicationRecipient(string displayName, string recipient, string channel)
        {
            string value = (recipient ?? "").Trim();
            if (value.Length == 0) return;
            string phone = "", email = "";
            try { phone = AccountService.Mobile(value); }
            catch (ArgumentException)
            {
                try
                {
                    var address = new MailAddress(value);
                    if (!string.Equals(address.Address, value, StringComparison.OrdinalIgnoreCase)) return;
                    email = address.Address;
                }
                catch (FormatException) { return; }
            }

            string sourceKey = phone.Length > 0 ? "phone:" + phone : "email:" + email.ToLowerInvariant();
            string name = string.IsNullOrWhiteSpace(displayName) ? "گیرندهٔ پیام" : displayName.Trim();
            string details = "گیرندهٔ ثبت‌شده در کانال " + (string.IsNullOrWhiteSpace(channel) ? "ارتباطی" : channel.Trim());
            using (var connection = Database.Open())
            using (var transaction = connection.BeginTransaction(IsolationLevel.Serializable))
            {
                using (var existing = connection.CreateCommand())
                {
                    existing.Transaction = transaction;
                    existing.CommandText = @"SELECT COUNT(*) FROM ContactDirectory
WHERE SourceType<>'communication' AND ((@phone<>'' AND Phone=@phone) OR (@email<>'' AND lower(Email)=@email))";
                    existing.Parameters.AddWithValue("@phone", phone);
                    existing.Parameters.AddWithValue("@email", email.ToLowerInvariant());
                    if (Convert.ToInt32(existing.ExecuteScalar(), CultureInfo.InvariantCulture) > 0)
                    {
                        transaction.Commit();
                        return;
                    }
                }
                Upsert(connection, transaction, "communication", sourceKey, name, phone, email,
                    "", details, "", "گیرنده");
                transaction.Commit();
            }
        }

        internal static DataTable Load()
        {
            using (var connection = Database.Open())
            using (var adapter = new SQLiteDataAdapter(@"SELECT SourceKey AS [شناسه],DisplayName AS [نام],Phone AS [شماره تماس],
Email AS [ایمیل],Address AS [نشانی],Details AS [اطلاعات تکمیلی],
CASE SourceType WHEN 'account' THEN 'حساب' WHEN 'employee' THEN 'کارمند' WHEN 'driver' THEN 'راننده' WHEN 'company' THEN 'مجموعه' WHEN 'communication' THEN 'گیرندهٔ پیام' ELSE SourceType END AS [نوع مخاطب]
FROM ContactDirectory ORDER BY DisplayName COLLATE NOCASE,SourceType,SourceKey", connection))
            {
                var table = new DataTable();
                adapter.Fill(table);
                return table;
            }
        }

        internal static ContactDirectoryRecord FindByPhoneOrName(string displayName, string phone)
        {
            string name = (displayName ?? "").Trim();
            string normalizedPhone = NormalizePhone(phone);
            using (var connection = Database.Open())
            using (var command = connection.CreateCommand())
            {
                command.CommandText = @"SELECT SourceType,SourceKey,DisplayName,Phone,Email,Address,Details,NationalId,PartyRole
FROM ContactDirectory
WHERE (@phone<>'' AND Phone=@phone) OR (@name<>'' AND DisplayName=@name COLLATE NOCASE)
ORDER BY CASE WHEN @phone<>'' AND Phone=@phone THEN 0 ELSE 1 END,UpdatedAt DESC,SourceType,SourceKey";
                command.Parameters.AddWithValue("@phone", normalizedPhone);
                command.Parameters.AddWithValue("@name", name);
                using (var reader = command.ExecuteReader())
                {
                    ContactDirectoryRecord match = null;
                    while (reader.Read())
                    {
                        var current = new ContactDirectoryRecord
                        {
                            SourceType = reader.GetString(0), SourceKey = reader.GetString(1), DisplayName = reader.GetString(2),
                            Phone = reader.IsDBNull(3) ? "" : reader.GetString(3), Email = reader.IsDBNull(4) ? "" : reader.GetString(4),
                            Address = reader.IsDBNull(5) ? "" : reader.GetString(5), Details = reader.IsDBNull(6) ? "" : reader.GetString(6),
                            NationalId = reader.IsDBNull(7) ? "" : reader.GetString(7), PartyRole = reader.IsDBNull(8) ? "" : reader.GetString(8)
                        };
                        bool exactPhone = normalizedPhone.Length > 0 && string.Equals(NormalizePhone(current.Phone), normalizedPhone, StringComparison.Ordinal);
                        bool exactName = name.Length > 0 && string.Equals(current.DisplayName, name, StringComparison.OrdinalIgnoreCase);
                        if (match == null) match = current;
                        else
                        {
                            bool matchHasPhone = normalizedPhone.Length > 0 && string.Equals(NormalizePhone(match.Phone), normalizedPhone, StringComparison.Ordinal);
                            bool matchHasName = name.Length > 0 && string.Equals(match.DisplayName, name, StringComparison.OrdinalIgnoreCase);
                            if (exactPhone && exactName) return current;
                            if (matchHasPhone && matchHasName) return match;
                            // Shared numbers or common names are ambiguous; don't guess a different person's data.
                            return null;
                        }
                    }
                    return match;
                }
            }
        }

        private static void AddParameters(SQLiteCommand command, string sourceType, string sourceKey, string displayName,
            string phone, string email, string address, string details, string nationalId, string partyRole, string now)
        {
            command.Parameters.AddWithValue("@type", sourceType);
            command.Parameters.AddWithValue("@key", sourceKey);
            command.Parameters.AddWithValue("@name", displayName);
            command.Parameters.AddWithValue("@phone", phone == null ? (object)DBNull.Value : phone);
            command.Parameters.AddWithValue("@email", email == null ? (object)DBNull.Value : email);
            command.Parameters.AddWithValue("@address", address == null ? (object)DBNull.Value : address);
            command.Parameters.AddWithValue("@details", details == null ? (object)DBNull.Value : details);
            command.Parameters.AddWithValue("@national", nationalId == null ? (object)DBNull.Value : nationalId);
            command.Parameters.AddWithValue("@role", partyRole == null ? (object)DBNull.Value : partyRole);
            command.Parameters.AddWithValue("@updated", now);
        }

        private static string NormalizePhone(string value)
        {
            string text = (value ?? "").Trim();
            if (text.Length == 0) return "";
            try { return AccountService.Mobile(text); }
            catch (ArgumentException)
            {
                return new string(text.Where(char.IsDigit).ToArray());
            }
        }

        private static string CleanRequired(string value, string label, int maxLength)
        {
            string result = Clean(value, label, maxLength);
            if (result.Length == 0) throw new ArgumentException(label + " الزامی است.");
            return result;
        }

        private static string Clean(string value, string label, int maxLength)
        {
            string result = (value ?? "").Trim();
            if (result.Length > maxLength || result.Any(char.IsControl) && result.Any(ch => char.IsControl(ch) && ch != '\r' && ch != '\n' && ch != '\t'))
                throw new ArgumentException(label + " طولانی است یا نویسهٔ کنترلی نامعتبر دارد.");
            return result;
        }

        private static string CleanOptional(string value, string label, int maxLength)
        {
            return value == null ? null : Clean(value, label, maxLength);
        }
    }
}
