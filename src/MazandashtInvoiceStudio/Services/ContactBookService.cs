using System;
using System.Collections.Generic;
using System.Data;
using System.Data.SQLite;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Security.Cryptography;
using System.Text;
using MazandashtInvoiceStudio.Core;

namespace MazandashtInvoiceStudio.Services
{
    internal sealed class ContactImportPlan
    {
        internal DataTable Preview { get; } = new DataTable();
        internal const int MaximumErrorExamples = 5;
        internal int PreviewRowCount { get; private set; }
        internal int ErrorRows { get; set; }
        internal readonly List<string> ErrorExamples = new List<string>();
        internal readonly List<string> ErrorExamplesBeyondPreview = new List<string>();
        internal bool HasErrors { get; set; }
        internal int Updated { get; set; }
        internal int Unchanged { get; set; }
        internal string Revision { get; set; }
        internal List<ContactChange> Changes { get; } = new List<ContactChange>();

        internal void AddPreviewRow(params object[] values)
        {
            PreviewRowCount++;
            if (Preview.Rows.Count < ImportPreviewRows.MaximumDisplayedRows) Preview.Rows.Add(values);
        }

        internal void AddErrorExample(int rowNumber, string details)
        {
            bool beyondPreview = PreviewRowCount >= ImportPreviewRows.MaximumDisplayedRows;
            string example = "ردیف " + rowNumber.ToString(CultureInfo.InvariantCulture) + " · " + (details ?? "");
            if (example.Length > 240) example = example.Substring(0, 237) + "…";
            if (ErrorExamples.Count < MaximumErrorExamples) ErrorExamples.Add(example);
            if (beyondPreview && ErrorExamplesBeyondPreview.Count < MaximumErrorExamples)
                ErrorExamplesBeyondPreview.Add(example);
        }
    }

    internal sealed class ContactChange
    {
        internal string Code;
        internal string Name;
        internal string Phone;
        internal string Email;
        internal bool Changed;
    }

    internal static class ContactBookService
    {
        private sealed class ExistingContact
        {
            internal string Name;
            internal string Phone;
            internal string Email;
        }

        internal static DataTable Load()
        {
            UserSecurityService.Demand(AppPermission.ViewInvoices);
            using (var connection = Database.Open())
            using (var adapter = new SQLiteDataAdapter(
                "SELECT Code AS [کد حساب],Name AS [نام],Phone AS [شماره تلفن],Email AS [ایمیل],PartyRole AS [نوع حساب] FROM Customers ORDER BY Name,Code",
                connection))
            {
                var table = new DataTable();
                adapter.Fill(table);
                return table;
            }
        }

        internal static void ExportCsv(string path)
        {
            UserSecurityService.Demand(AppPermission.ViewInvoices);
            if (!string.Equals(Path.GetExtension(path), ".csv", StringComparison.OrdinalIgnoreCase))
                throw new ArgumentException("برای دفترچه تلفن فقط خروجی CSV پشتیبانی می‌شود.");
            var rows = new List<string[]>
            {
                new[] { "کد حساب", "نام", "شماره تلفن", "ایمیل" }
            };
            using (var connection = Database.Open())
            using (var command = connection.CreateCommand())
            {
                command.CommandText = "SELECT Code,Name,Phone,Email FROM Customers ORDER BY Name,Code";
                using (var reader = command.ExecuteReader())
                    while (reader.Read())
                        rows.Add(new[]
                        {
                            reader.GetString(0), reader.GetString(1),
                            reader.IsDBNull(2) ? "" : reader.GetString(2),
                            reader.IsDBNull(3) ? "" : reader.GetString(3)
                        });
            }
            var safeRows = rows.Select(row => row.Select(ProtectSpreadsheetFormula).ToArray());
            File.WriteAllText(path, TabularText.WriteCsv(safeRows), new UTF8Encoding(true));
        }

        internal static ContactImportPlan PrepareImportCsv(string path)
        {
            UserSecurityService.Demand(AppPermission.ViewInvoices);
            if (!string.Equals(Path.GetExtension(path), ".csv", StringComparison.OrdinalIgnoreCase))
                throw new FormatException("فقط فایل CSV برای ورود دفترچه تلفن پذیرفته می‌شود.");
            if (!File.Exists(path)) throw new FileNotFoundException("فایل CSV پیدا نشد.", path);
            if (new FileInfo(path).Length > 20 * 1024 * 1024)
                throw new FormatException("حجم فایل CSV حداکثر ۲۰ مگابایت باشد.");

            DataTable source = CatalogTransfer.Read(path, delimiter: ',');
            if (source.Columns.Count == 0)
                throw new FormatException("فایل CSV سطر عنوان ندارد.");
            int codeColumn = -1, nameColumn = -1, phoneColumn = -1, emailColumn = -1;
            for (int index = 0; index < source.Columns.Count; index++)
            {
                string key = HeaderKey(source.Columns[index].ColumnName);
                int field = key == "کدحساب" || key == "کد" || key == "accountcode" || key == "code" ? 0
                    : key == "نام" || key == "نامصاحبحساب" || key == "نامحساب" || key == "name" || key == "accountname" ? 1
                    : key == "شمارهتلفن" || key == "شمارهتماس" || key == "موبایل" || key == "تلفن" || key == "phone" || key == "mobile" ? 2
                    : key == "ایمیل" || key == "email" ? 3 : -1;
                if (field < 0) continue;
                int current = field == 0 ? codeColumn : field == 1 ? nameColumn : field == 2 ? phoneColumn : emailColumn;
                if (current >= 0) throw new FormatException("عنوان ستون تکراری برای دفترچه تلفن: " + source.Columns[index].ColumnName);
                if (field == 0) codeColumn = index;
                else if (field == 1) nameColumn = index;
                else if (field == 2) phoneColumn = index;
                else emailColumn = index;
            }
            if (codeColumn < 0 || nameColumn < 0 || phoneColumn < 0 || emailColumn < 0)
                throw new FormatException("ستون‌های لازم عبارت‌اند از: کد حساب، نام، شماره تلفن و ایمیل. عنوان انگلیسی Code, Name, Phone, Email هم پذیرفته می‌شود.");
            if (source.Rows.Count == 0)
                throw new FormatException("فایل CSV هیچ ردیف مخاطبی ندارد.");

            var plan = new ContactImportPlan();
            foreach (string title in new[] { "ردیف فایل", "کد حساب", "نام", "وضعیت", "شماره تلفن", "ایمیل", "شرح" })
                plan.Preview.Columns.Add(title);
            var sourceRowNumbers = source.ExtendedProperties["SourceRowNumbers"] as int[];
            var seen = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            using (var connection = Database.Open())
            {
                plan.Revision = Revision(connection, null);
                var existing = new Dictionary<string, ExistingContact>(StringComparer.OrdinalIgnoreCase);
                using (var command = connection.CreateCommand())
                {
                    command.CommandText = "SELECT Code,Name,Phone,Email FROM Customers";
                    using (var reader = command.ExecuteReader())
                        while (reader.Read())
                            existing.Add(reader.GetString(0), new ExistingContact
                            {
                                Name = reader.GetString(1),
                                Phone = reader.IsDBNull(2) ? "" : reader.GetString(2),
                                Email = reader.IsDBNull(3) ? "" : reader.GetString(3)
                            });
                }

                for (int index = 0; index < source.Rows.Count; index++)
                {
                    DataRow row = source.Rows[index];
                    int rowNumber = sourceRowNumbers != null && index < sourceRowNumbers.Length ? sourceRowNumbers[index] : index + 2;
                    try
                    {
                        string code = UnprotectSpreadsheetFormula(Text(row[codeColumn]));
                        string name = UnprotectSpreadsheetFormula(Text(row[nameColumn]));
                        string phoneInput = UnprotectSpreadsheetFormula(Text(row[phoneColumn]));
                        string emailInput = UnprotectSpreadsheetFormula(Text(row[emailColumn]));
                        if (code.Length == 0 || code.Length > 200 || code.Any(char.IsControl))
                            throw new FormatException("کد حساب الزامی است و نباید نویسهٔ کنترلی داشته باشد.");
                        if (name.Length == 0 || name.Any(char.IsControl))
                            throw new FormatException("نام صاحب حساب الزامی است.");
                        if (!seen.Add(code))
                            throw new FormatException("کد حساب در همین فایل بیش از یک‌بار آمده است.");
                        if (!existing.TryGetValue(code, out ExistingContact current))
                            throw new FormatException("کد حساب در دفتر اشخاص وجود ندارد؛ ورود این فایل حساب جدید ایجاد نمی‌کند.");
                        if (!string.Equals(name, current.Name, StringComparison.Ordinal))
                            throw new FormatException("نام فایل با حساب «" + current.Name + "» مطابقت ندارد؛ نام را در دفتر اشخاص ویرایش کنید.");
                        string phone = phoneInput.Length == 0 ? "" : AccountService.Mobile(phoneInput);
                        string email = AccountService.Email(emailInput);
                        bool changed = phone != current.Phone || email != current.Email;
                        plan.Changes.Add(new ContactChange { Code = code, Name = name, Phone = phone, Email = email, Changed = changed });
                        if (changed) plan.Updated++; else plan.Unchanged++;
                        plan.AddPreviewRow(rowNumber.ToString(CultureInfo.InvariantCulture), code, name,
                            changed ? "آمادهٔ به‌روزرسانی" : "بدون تغییر", phone, email, "");
                    }
                    catch (Exception ex) when (ex is FormatException || ex is ArgumentException || ex is OverflowException)
                    {
                        plan.HasErrors = true;
                        plan.ErrorRows++;
                        plan.AddErrorExample(rowNumber, ex.Message);
                        plan.AddPreviewRow(rowNumber.ToString(CultureInfo.InvariantCulture),
                            UnprotectSpreadsheetFormula(Text(row[codeColumn])),
                            UnprotectSpreadsheetFormula(Text(row[nameColumn])), "خطا", "", "", ex.Message);
                    }
                }
            }
            return plan;
        }

        internal static string Commit(ContactImportPlan plan)
        {
            UserSecurityService.Demand(AppPermission.ManageAccounts);
            if (plan == null || plan.HasErrors || plan.Changes.Count == 0)
                throw new InvalidOperationException("پیش‌نمایش معتبر و بدون خطا لازم است.");
            string backup;
            try { backup = DatabaseBackupService.CreateBackup(); }
            catch (Exception ex) { throw new InvalidOperationException("برای ورود دفترچه تلفن پشتیبان‌گیری لازم است؛ هیچ مخاطبی تغییر نکرد.", ex); }

            using (var connection = Database.Open())
            using (var transaction = connection.BeginTransaction(IsolationLevel.Serializable))
            {
                if (!string.Equals(Revision(connection, transaction), plan.Revision, StringComparison.Ordinal))
                    throw new InvalidOperationException("دفتر اشخاص از زمان پیش‌نمایش تغییر کرده است؛ فایل را دوباره بررسی کنید.");
                foreach (var change in plan.Changes.Where(item => item.Changed))
                {
                    using (var command = connection.CreateCommand())
                    {
                        command.Transaction = transaction;
                        command.CommandText = "UPDATE Customers SET Phone=@phone,Email=@email WHERE Code=@code AND Name=@name";
                        command.Parameters.AddWithValue("@phone", change.Phone);
                        command.Parameters.AddWithValue("@email", change.Email);
                        command.Parameters.AddWithValue("@code", change.Code);
                        command.Parameters.AddWithValue("@name", change.Name);
                        if (command.ExecuteNonQuery() != 1)
                            throw new InvalidOperationException("حساب «" + change.Code + "» هنگام ورود تغییر کرده است؛ هیچ تغییری ثبت نشد.");
                    }
                }
                using (var command = connection.CreateCommand())
                {
                    command.Transaction = transaction;
                    command.CommandText = "INSERT INTO InvoiceHistory(InvoiceUid,Event,Details,CreatedAt) VALUES(NULL,'CONTACT_BOOK_IMPORT',@details,@created)";
                    command.Parameters.AddWithValue("@details", "Updated=" + plan.Updated.ToString(CultureInfo.InvariantCulture) + ";Unchanged=" +
                        plan.Unchanged.ToString(CultureInfo.InvariantCulture) + ";Backup=" + backup);
                    command.Parameters.AddWithValue("@created", DateTime.UtcNow.ToString("o", CultureInfo.InvariantCulture));
                    command.ExecuteNonQuery();
                }
                transaction.Commit();
            }
            return backup;
        }

        private static string Revision(SQLiteConnection connection, SQLiteTransaction transaction)
        {
            var value = new StringBuilder();
            using (var command = connection.CreateCommand())
            {
                command.Transaction = transaction;
                command.CommandText = "SELECT Code,Name,Phone,Email FROM Customers ORDER BY Code";
                using (var reader = command.ExecuteReader())
                    while (reader.Read())
                        for (int index = 0; index < 4; index++)
                        {
                            string field = reader.IsDBNull(index) ? "" : reader.GetString(index);
                            value.Append(field.Length.ToString(CultureInfo.InvariantCulture)).Append(':').Append(field);
                        }
            }
            using (var hash = SHA256.Create())
                return Convert.ToBase64String(hash.ComputeHash(Encoding.UTF8.GetBytes(value.ToString())));
        }

        private static string HeaderKey(string value)
        {
            return (value ?? "").Trim().ToLowerInvariant().Replace('ي', 'ی').Replace('ك', 'ک')
                .Replace(" ", "").Replace("_", "").Replace("-", "").Replace("ـ", "");
        }

        private static string ProtectSpreadsheetFormula(string value)
        {
            return value.Length > 0 && "=+-@".Contains(value[0]) ? "\t" + value : value;
        }

        private static string UnprotectSpreadsheetFormula(string value)
        {
            return value.Length > 1 && value[0] == '\t' && "=+-@".Contains(value[1]) ? value.Substring(1) : value;
        }

        private static string Text(object value)
        {
            return value == null || value == DBNull.Value ? "" : Convert.ToString(value, CultureInfo.InvariantCulture).Trim();
        }
    }
}
