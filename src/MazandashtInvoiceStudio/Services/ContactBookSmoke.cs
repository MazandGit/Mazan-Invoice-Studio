using System;
using System.IO;
using System.Linq;
using System.Text;
using MazandashtInvoiceStudio.Core;

namespace MazandashtInvoiceStudio.Services
{
    internal static class ContactBookSmoke
    {
        internal static void Run()
        {
            AuthenticatedUserSession originalSession = UserSecurityService.CurrentSession;
            UserSecurityService.ActivateSession(new AuthenticatedUserSession
            {
                UserId = "contact-book-smoke-admin", Username = "contact-smoke", DisplayName = "مدیر آزمون", Role = "administrator", IsTestSession = true
            });
            string csvPath = Path.Combine(Database.DataDirectory, "contact-book-smoke.csv");
            string exportPath = Path.Combine(Database.DataDirectory, "contact-book-export-smoke.csv");
            try
            {
                string code = AccountService.Save("مخاطب,", "آزمون دفترچه", "۰۹۱۲۱۲۳۴۵۶۷", "", role: "هر دو", email: "before@example.com");
                AccountService.Save("=contact-formula", "آزمون خروجی", "09121234568", "", role: "هر دو", email: "formula@example.com");
                WriteCsv(csvPath, code, "مخاطب, آزمون دفترچه", "+989121234568", "contact@example.com");
                ContactImportPlan plan = ContactBookService.PrepareImportCsv(csvPath);
                Assert(!plan.HasErrors && plan.Updated == 1 && plan.Unchanged == 0,
                    "A valid UTF-8 CSV phone-book row did not create a clean update preview.");
                ContactBookService.Commit(plan);
                using (var connection = Database.Open())
                using (var command = connection.CreateCommand())
                {
                    command.CommandText = "SELECT Name,Phone,Email FROM Customers WHERE Code=@code";
                    command.Parameters.AddWithValue("@code", code);
                    using (var reader = command.ExecuteReader())
                    {
                        Assert(reader.Read() && reader.GetString(0) == "مخاطب, آزمون دفترچه" &&
                            reader.GetString(1) == "09121234568" && reader.GetString(2) == "contact@example.com",
                            "CSV import did not preserve the account name and normalize the mobile/email fields.");
                    }
                }
                var loaded = ContactBookService.Load();
                Assert(loaded.Columns.Contains("ایمیل") && loaded.Columns.Contains("نشانی") && loaded.Columns.Contains("نوع مخاطب") &&
                    loaded.Rows.Cast<System.Data.DataRow>().Any(row => Convert.ToString(row["شناسه"]) == code && Convert.ToString(row["نوع مخاطب"]) == "حساب"),
                    "The contact book is not reading account-backed contact details.");
                string issuerName = Database.GetSetting("IssuerName", "مازندشت");
                string issuerPhone = Database.GetSetting("IssuerPhone", "");
                string issuerAddress = Database.GetSetting("IssuerAddress", "");
                string issuerSlogan = Database.GetSetting("IssuerSlogan", "");
                string issuerDescription = Database.GetSetting("IssuerDescription", "");
                using (var connection = Database.Open())
                using (var command = connection.CreateCommand())
                {
                    command.CommandText = "SELECT DisplayName,Phone,Email,Address,Details,PartyRole FROM ContactDirectory WHERE SourceType='company' AND SourceKey='primary'";
                    using (var reader = command.ExecuteReader())
                    {
                        Assert(reader.Read() && reader.GetString(0) == issuerName && reader.GetString(1) == issuerPhone &&
                            reader.GetString(2) == "" && reader.GetString(3) == issuerAddress && reader.GetString(5) == "مجموعه" &&
                            (string.IsNullOrWhiteSpace(issuerSlogan) || reader.GetString(4).Contains("شعار: " + issuerSlogan)) &&
                            (string.IsNullOrWhiteSpace(issuerDescription) || reader.GetString(4).Contains("معرفی: " + issuerDescription)),
                            "The issuer's name, phone, blank optional email, address, slogan or short introduction was not synchronized to the contact book.");
                    }
                }
                const string driverPlate = "12 ب 345 67";
                const string firstDriverName = "رانندهٔ آزمون دفتر";
                const string firstDriverPhone = "09121234567";
                const string latestDriverName = "رانندهٔ ویرایش‌شده";
                const string latestDriverPhone = "09121234568";
                VehicleDriverService.Save("۱۲ ب ۳۴۵ ۶۷", firstDriverName, "۰۹۱۲۱۲۳۴۵۶۷");
                VehicleDriverRecord driver = VehicleDriverService.Find("12ب34567");
                Assert(driver != null && driver.VehiclePlate == driverPlate && driver.DriverName == firstDriverName &&
                    driver.DriverPhone == firstDriverPhone, "Vehicle plate lookup did not normalize the plate and restore its saved driver.");
                VehicleDriverService.Save(driverPlate, latestDriverName, latestDriverPhone);
                driver = VehicleDriverService.Find("۱۲ ب ۳۴۵ ۶۷");
                Assert(driver != null && driver.DriverName == latestDriverName && driver.DriverPhone == latestDriverPhone,
                    "Looking up a plate did not restore its most recently saved driver combination.");
                using (var connection = Database.Open())
                using (var command = connection.CreateCommand())
                {
                    command.CommandText = "SELECT COUNT(*) FROM VehicleDriverHistory WHERE VehiclePlate=@plate";
                    command.Parameters.AddWithValue("@plate", driverPlate);
                    Assert(Convert.ToInt32(command.ExecuteScalar(), System.Globalization.CultureInfo.InvariantCulture) == 2,
                        "Saving another driver for one plate replaced a prior plate/driver combination instead of appending history.");
                    command.CommandText = "SELECT DriverName,DriverPhone FROM VehicleDrivers WHERE VehiclePlate=@plate";
                    using (var reader = command.ExecuteReader())
                        Assert(reader.Read() && reader.GetString(0) == latestDriverName && reader.GetString(1) == latestDriverPhone,
                            "The compatibility lookup cache did not track the most recent plate/driver combination.");
                    command.Parameters.Clear();
                    command.CommandText = "SELECT COUNT(*) FROM ContactDirectory WHERE SourceType='driver' AND SourceKey IN (@first,@latest)";
                    command.Parameters.AddWithValue("@first", VehicleDriverService.BuildContactSourceKey(driverPlate, firstDriverName, firstDriverPhone));
                    command.Parameters.AddWithValue("@latest", VehicleDriverService.BuildContactSourceKey(driverPlate, latestDriverName, latestDriverPhone));
                    Assert(Convert.ToInt32(command.ExecuteScalar(), System.Globalization.CultureInfo.InvariantCulture) == 2,
                        "The unified contact directory did not retain both driver identities for the same plate.");
                }
                ContactDirectoryService.RememberCommunicationRecipient("گیرندهٔ آزمون پیام", "۰۹۱۲۹۹۹۸۸۷۶", "sms");
                ContactDirectoryService.RememberCommunicationRecipient("گیرندهٔ به‌روزشده", "+989129998876", "whatsapp");
                using (var connection = Database.Open())
                using (var command = connection.CreateCommand())
                {
                    command.CommandText = "SELECT COUNT(*),MIN(DisplayName),MIN(Phone),MIN(Details) FROM ContactDirectory WHERE SourceType='communication' AND SourceKey='phone:09129998876'";
                    using (var reader = command.ExecuteReader())
                        Assert(reader.Read() && reader.GetInt32(0) == 1 && reader.GetString(1) == "گیرندهٔ به‌روزشده" &&
                            reader.GetString(2) == "09129998876" && reader.GetString(3).Contains("whatsapp"),
                            "Communication recipients were not normalized, persisted and updated in the contact book.");
                }
                loaded = ContactBookService.Load();
                string latestDriverKey = VehicleDriverService.BuildContactSourceKey(driverPlate, latestDriverName, latestDriverPhone);
                string firstDriverKey = VehicleDriverService.BuildContactSourceKey(driverPlate, firstDriverName, firstDriverPhone);
                Assert(loaded.Rows.Cast<System.Data.DataRow>().Any(row => Convert.ToString(row["شناسه"]) == latestDriverKey &&
                    Convert.ToString(row["نوع مخاطب"]) == "راننده" && Convert.ToString(row["نام"]) == latestDriverName) &&
                    loaded.Rows.Cast<System.Data.DataRow>().Any(row => Convert.ToString(row["شناسه"]) == firstDriverKey &&
                    Convert.ToString(row["نوع مخاطب"]) == "راننده" && Convert.ToString(row["نام"]) == firstDriverName),
                    "The contact book did not retain both driver combinations for the same vehicle plate.");
                Assert(CatalogTransfer.Load("Accounts").Columns.Contains("Email"),
                    "The base account-transfer schema omitted the new email field.");

                ContactBookService.ExportCsv(exportPath);
                byte[] bytes = File.ReadAllBytes(exportPath);
                Assert(bytes.Length > 3 && bytes[0] == 0xEF && bytes[1] == 0xBB && bytes[2] == 0xBF,
                    "Contact-book CSV export is missing its UTF-8 BOM.");
                string exported = File.ReadAllText(exportPath, Encoding.UTF8);
                Assert(exported.Contains("\t=contact-formula") && exported.Contains("مخاطب,") && exported.Contains("ایمیل"),
                    "CSV export did not quote contact data or protect spreadsheet formulas.");
                var roundtrip = CatalogTransfer.Read(exportPath, delimiter: ',');
                Assert(roundtrip.Rows.Count >= 2 && roundtrip.Columns.Contains("ایمیل"),
                    "The generated contact CSV did not round-trip through the shared CSV reader.");

                WriteCsv(csvPath, code, "نام نادرست", "09121234569", "wrong@example.com");
                ContactImportPlan wrongName = ContactBookService.PrepareImportCsv(csvPath);
                Assert(wrongName.HasErrors && wrongName.Updated == 0,
                    "CSV import accepted a name that did not match its account code.");
                WriteCsv(csvPath, code, "مخاطب, آزمون دفترچه", "123", "bad@example.com");
                ContactImportPlan wrongMobile = ContactBookService.PrepareImportCsv(csvPath);
                Assert(wrongMobile.HasErrors && wrongMobile.Updated == 0,
                    "CSV import accepted an invalid Iranian mobile number.");
                WriteCsv(csvPath, code, "مخاطب, آزمون دفترچه", "09121234569", "not-an-email");
                ContactImportPlan wrongEmail = ContactBookService.PrepareImportCsv(csvPath);
                Assert(wrongEmail.HasErrors && wrongEmail.Updated == 0,
                    "CSV import accepted an invalid email address.");
                WriteCsv(csvPath, code, "مخاطب, آزمون دفترچه", "09121234569", "next@example.com", code, "مخاطب, آزمون دفترچه", "09121234570", "again@example.com");
                Assert(ContactBookService.PrepareImportCsv(csvPath).HasErrors,
                    "CSV import accepted a duplicate account code in one file.");
                WriteCsv(csvPath, "UNKNOWN-ACCOUNT", "حساب ناشناخته", "09121234569", "unknown@example.com");
                Assert(ContactBookService.PrepareImportCsv(csvPath).HasErrors,
                    "CSV import created a contact instead of matching an existing person account.");

                WriteCsv(csvPath, code, "مخاطب, آزمون دفترچه", "09121234569", "next@example.com");
                ContactImportPlan stale = ContactBookService.PrepareImportCsv(csvPath);
                using (var connection = Database.Open())
                using (var command = connection.CreateCommand())
                {
                    command.CommandText = "UPDATE Customers SET Email='changed-after-preview@example.com' WHERE Code=@code";
                    command.Parameters.AddWithValue("@code", code);
                    command.ExecuteNonQuery();
                }
                AssertDenied(() => ContactBookService.Commit(stale), "Contact-book import committed after its account data changed.");

                WriteCsv(csvPath, code, "مخاطب, آزمون دفترچه", "09121234569", "next@example.com");
                ContactImportPlan forbidden = ContactBookService.PrepareImportCsv(csvPath);
                UserSecurityService.ActivateSession(new AuthenticatedUserSession
                {
                    UserId = "contact-book-smoke-operator", Username = "contact-operator", DisplayName = "اپراتور", Role = "operator", IsTestSession = true
                });
                AssertDenied(() => ContactBookService.Commit(forbidden), "An operator imported contact changes without account-management permission.");
                File.WriteAllText(Path.Combine(Database.DataDirectory, "contact-book-test.log"),
                    "PASS account-backed contacts, UTF-8 BOM CSV, quoted Persian data, spreadsheet-formula protection, phone/email validation, preview, stale-plan and account-permission checks");
            }
            finally
            {
                UserSecurityService.ClearSession();
                if (originalSession != null) UserSecurityService.ActivateSession(originalSession);
                else UserSecurityService.ClearSession();
                try { if (File.Exists(csvPath)) File.Delete(csvPath); } catch { }
                try { if (File.Exists(exportPath)) File.Delete(exportPath); } catch { }
            }
        }

        private static void WriteCsv(string path, params string[] values)
        {
            var rows = new System.Collections.Generic.List<string[]> { new[] { "کد حساب", "نام", "شماره تلفن", "ایمیل" } };
            for (int index = 0; index < values.Length; index += 4)
                rows.Add(values.Skip(index).Take(4).ToArray());
            File.WriteAllText(path, TabularText.WriteCsv(rows), new UTF8Encoding(true));
        }

        private static void AssertDenied(Action action, string message)
        {
            bool denied = false;
            try { action(); }
            catch (UnauthorizedAccessException) { denied = true; }
            catch (InvalidOperationException) { denied = true; }
            Assert(denied, message);
        }

        private static void Assert(bool condition, string message)
        {
            if (!condition) throw new InvalidOperationException(message);
        }
    }
}
