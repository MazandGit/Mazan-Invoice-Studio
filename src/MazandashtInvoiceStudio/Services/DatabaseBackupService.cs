using System;
using System.Data.SQLite;
using System.IO;
using System.Linq;

namespace MazandashtInvoiceStudio.Services
{
    public static class DatabaseBackupService
    {
        public static string BackupDirectory => Path.Combine(Database.DataDirectory, "Backups");

        public static string CreateBackup(string destinationPath = null)
        {
            if (!File.Exists(Database.DbPath))
                throw new FileNotFoundException("فایل پایگاه داده هنوز ایجاد نشده است.", Database.DbPath);

            Directory.CreateDirectory(BackupDirectory);
            string target = string.IsNullOrWhiteSpace(destinationPath)
                ? Path.Combine(BackupDirectory, "InvoiceStudio-" + DateTime.Now.ToString("yyyyMMdd-HHmmss-fffffff") + ".db")
                : Path.GetFullPath(destinationPath);

            if (string.Equals(target, Database.DbPath, StringComparison.OrdinalIgnoreCase))
                throw new InvalidOperationException("مسیر پشتیبان نمی‌تواند با فایل پایگاه داده اصلی یکسان باشد.");

            string directory = Path.GetDirectoryName(target);
            if (string.IsNullOrWhiteSpace(directory))
                throw new InvalidOperationException("مسیر مقصد پشتیبان معتبر نیست.");
            Directory.CreateDirectory(directory);

            string temporary = target + ".tmp-" + Guid.NewGuid().ToString("N");
            try
            {
                using (var source = Database.Open())
                using (var destination = new SQLiteConnection("Data Source=" + temporary + ";Version=3;Pooling=False;"))
                {
                    destination.Open();
                    source.BackupDatabase(destination, "main", "main", -1, null, 0);
                }

                ValidateDatabase(temporary);
                ReplaceFile(temporary, target);
                return target;
            }
            finally
            {
                if (File.Exists(temporary)) File.Delete(temporary);
            }
        }

        public static void RestoreBackup(string backupPath, bool confirmed)
        {
            if (!confirmed)
                throw new InvalidOperationException("بازیابی پایگاه داده بدون تأیید صریح مجاز نیست.");

            string sourcePath = Path.GetFullPath(backupPath ?? "");
            if (!File.Exists(sourcePath))
                throw new FileNotFoundException("فایل پشتیبان پیدا نشد.", sourcePath);
            if (string.Equals(sourcePath, Database.DbPath, StringComparison.OrdinalIgnoreCase))
                throw new InvalidOperationException("فایل انتخاب‌شده، پایگاه داده فعال است نه نسخه پشتیبان.");

            ValidateDatabase(sourcePath);

            // Create a safety copy of the current database before replacing it.
            string safetyCopy = CreateBackup(
                Path.Combine(BackupDirectory, "BeforeRestore-" + DateTime.Now.ToString("yyyyMMdd-HHmmss-fffffff") + ".db"));

            string temporary = Database.DbPath + ".restore-" + Guid.NewGuid().ToString("N");
            try
            {
                using (var source = new SQLiteConnection("Data Source=" + sourcePath + ";Version=3;Read Only=True;Pooling=False;"))
                using (var destination = new SQLiteConnection("Data Source=" + temporary + ";Version=3;Pooling=False;"))
                {
                    source.Open();
                    destination.Open();
                    source.BackupDatabase(destination, "main", "main", -1, null, 0);
                }

                ValidateDatabase(temporary);
                SQLiteConnection.ClearAllPools();
                ReplaceFile(temporary, Database.DbPath);
                Database.Initialize();
            }
            catch (Exception ex)
            {
                if (File.Exists(temporary)) File.Delete(temporary);
                throw new InvalidOperationException(
                    "بازیابی کامل نشد. نسخه پشتیبان ایمنی پیش از عملیات: " + safetyCopy +
                    ". وضعیت فایل پایگاه داده را پیش از اجرای مجدد بررسی کنید.", ex);
            }
            finally
            {
                if (File.Exists(temporary)) File.Delete(temporary);
            }
        }

        private static void ValidateDatabase(string path)
        {
            using (var connection = new SQLiteConnection("Data Source=" + path + ";Version=3;Read Only=True;Pooling=False;"))
            {
                connection.Open();
                using (var command = connection.CreateCommand())
                {
                    command.CommandText = "PRAGMA quick_check";
                    var result = Convert.ToString(command.ExecuteScalar());
                    if (!string.Equals(result, "ok", StringComparison.OrdinalIgnoreCase))
                        throw new InvalidDataException("سلامت پایگاه داده تأیید نشد: " + result);
                }
            }
        }

        private static void ReplaceFile(string temporary, string target)
        {
            if (File.Exists(target))
                File.Replace(temporary, target, null);
            else
                File.Move(temporary, target);
        }
    }
}

