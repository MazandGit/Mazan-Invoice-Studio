using System;
using System.Linq;

namespace MazandashtInvoiceStudio.Services
{
    internal static class BankCatalogSmoke
    {
        internal static void Run()
        {
            string[] allDefaults =
            {
                "بانک ملی ایران", "بانک سپه", "بانک ملت", "بانک تجارت", "بانک صادرات ایران",
                "بانک رفاه کارگران", "بانک کشاورزی", "بانک مسکن", "بانک صنعت و معدن",
                "بانک توسعه صادرات ایران", "بانک توسعه تعاون", "پست بانک ایران", "بانک اقتصاد نوین",
                "بانک پارسیان", "بانک پاسارگاد", "بانک سامان", "بانک کارآفرین", "بانک سرمایه",
                "بانک سینا", "بانک شهر", "بانک دی", "بانک گردشگری", "بانک ایران زمین",
                "بانک خاورمیانه", "بانک قرض‌الحسنه مهر ایران", "بانک قرض‌الحسنه رسالت", "بانک آینده",
                "بانک ایران و ونزوئلا", "مؤسسه اعتباری ملل", "بانک انصار", "بانک قوامین",
                "بانک مهر اقتصاد", "بانک حکمت ایرانیان", "مؤسسه اعتباری کوثر", "مؤسسه اعتباری نور",
                "مؤسسه اعتباری توسعه", "مؤسسه اعتباری کاسپین", "بانک تات"
            };
            using (var connection = Database.Open())
            using (var command = connection.CreateCommand())
            {
                command.CommandText = "SELECT COUNT(*) FROM Banks WHERE Name=@name";
                foreach (string name in allDefaults)
                {
                    command.Parameters.Clear();
                    command.Parameters.AddWithValue("@name", name);
                    if (Convert.ToInt32(command.ExecuteScalar()) != 1)
                        throw new InvalidOperationException("A default Iranian bank/credit-institution name is missing or duplicated: " + name);
                }
            }

            MazandashtInvoiceStudio.BankMethods.Reload();
            string[] activeDefaults = allDefaults.Take(29).ToArray();
            if (activeDefaults.Any(name => !MazandashtInvoiceStudio.BankMethods.Items.Contains(name)) ||
                MazandashtInvoiceStudio.BankMethods.Items.Distinct(StringComparer.Ordinal).Count() != MazandashtInvoiceStudio.BankMethods.Items.Count)
                throw new InvalidOperationException("Active default banks are not all available once in the payment bank selector.");
        }
    }
}
