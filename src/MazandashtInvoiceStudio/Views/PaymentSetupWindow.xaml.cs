using System;
using System.Data;
using System.Data.SQLite;
using System.Windows;
using System.Windows.Controls;
using MazandashtInvoiceStudio.Services;

namespace MazandashtInvoiceStudio
{
    public partial class PaymentSetupWindow : WorkspaceView
    {
        private int selectedMethodId;
        private int selectedBankId;

        public PaymentSetupWindow()
        {
            InitializeComponent();
            RefreshMethods();
            RefreshBanks();
        }

        private void RefreshMethods()
        {
            using (var connection = Database.Open())
            using (var adapter = new SQLiteDataAdapter(
                "SELECT Id,Name AS [روش پرداخت],SortOrder AS [ترتیب],CASE IsActive WHEN 1 THEN 'فعال' ELSE 'غیرفعال' END AS [وضعیت] FROM PaymentMethodCatalog ORDER BY SortOrder,Name",
                connection))
            {
                var table = new DataTable();
                adapter.Fill(table);
                MethodsGrid.ItemsSource = table.DefaultView;
            }
            PaymentMethods.Reload();
        }

        private void RefreshBanks()
        {
            using (var connection = Database.Open())
            using (var adapter = new SQLiteDataAdapter(
                "SELECT Id,Name AS [بانک],AccountTitle AS [صاحب حساب],AccountNumber AS [شماره حساب / شبا],CASE IsActive WHEN 1 THEN 'فعال' ELSE 'غیرفعال' END AS [وضعیت] FROM Banks ORDER BY SortOrder,Name",
                connection))
            {
                var table = new DataTable();
                adapter.Fill(table);
                BanksGrid.ItemsSource = table.DefaultView;
            }
            BankMethods.Reload();
        }

        private void AddMethod_Click(object sender, RoutedEventArgs e)
        {
            string name = MethodNameBox.Text.Trim();
            if (string.IsNullOrWhiteSpace(name))
            {
                UiNotice.Show("نام روش پرداخت الزامی است.");
                return;
            }

            try
            {
                using (var connection = Database.Open())
                using (var command = connection.CreateCommand())
                {
                    command.CommandText = "INSERT INTO PaymentMethodCatalog(Name,IsActive,SortOrder) VALUES(@name,1,COALESCE((SELECT MAX(SortOrder)+1 FROM PaymentMethodCatalog),0))";
                    command.Parameters.AddWithValue("@name", name);
                    command.ExecuteNonQuery();
                }
                MethodNameBox.Clear();
                RefreshMethods();
            }
            catch (SQLiteException ex)
            {
                UiNotice.Show("این روش پرداخت احتمالاً قبلاً تعریف شده است.\n" + ex.Message);
            }
        }

        private void DeactivateMethod_Click(object sender, RoutedEventArgs e)
        {
            if (selectedMethodId <= 0) return;
            if (UiNotice.Show("روش منتخب از فهرست انتخاب‌های جدید غیرفعال شود؟ سوابق پرداخت قبلی حفظ می‌شوند.",
                "تأیید", MessageBoxButton.YesNo, MessageBoxImage.Question) != MessageBoxResult.Yes) return;

            using (var connection = Database.Open())
            using (var command = connection.CreateCommand())
            {
                command.CommandText = "UPDATE PaymentMethodCatalog SET IsActive=0 WHERE Id=@id";
                command.Parameters.AddWithValue("@id", selectedMethodId);
                command.ExecuteNonQuery();
            }
            selectedMethodId = 0;
            RefreshMethods();
        }

        private void MethodsGrid_SelectionChanged(object sender, SelectionChangedEventArgs e)
        {
            var row = MethodsGrid.SelectedItem as DataRowView;
            selectedMethodId = row == null ? 0 : Convert.ToInt32(row["Id"]);
            if (row != null) MethodNameBox.Text = Convert.ToString(row["روش پرداخت"]);
        }

        private void SaveBank_Click(object sender, RoutedEventArgs e)
        {
            if (string.IsNullOrWhiteSpace(BankNameBox.Text))
            {
                UiNotice.Show("نام بانک الزامی است.");
                return;
            }

            try
            {
                using (var connection = Database.Open())
                using (var command = connection.CreateCommand())
                {
                    if (selectedBankId > 0)
                    {
                        command.CommandText = "UPDATE Banks SET Name=@name,AccountTitle=@title,AccountNumber=@number,IsActive=1 WHERE Id=@id";
                        command.Parameters.AddWithValue("@id", selectedBankId);
                    }
                    else
                    {
                        command.CommandText = "INSERT INTO Banks(Name,AccountTitle,AccountNumber,IsActive,SortOrder) VALUES(@name,@title,@number,1,COALESCE((SELECT MAX(SortOrder)+1 FROM Banks),0))";
                    }

                    command.Parameters.AddWithValue("@name", BankNameBox.Text.Trim());
                    command.Parameters.AddWithValue("@title", AccountTitleBox.Text.Trim());
                    command.Parameters.AddWithValue("@number", AccountNumberBox.Text.Trim());
                    command.ExecuteNonQuery();
                }
                NewBankForm();
                RefreshBanks();
            }
            catch (SQLiteException ex)
            {
                UiNotice.Show("ذخیره بانک انجام نشد؛ نام بانک ممکن است تکراری باشد.\n" + ex.Message);
            }
        }

        private void DeactivateBank_Click(object sender, RoutedEventArgs e)
        {
            if (selectedBankId <= 0) return;
            if (UiNotice.Show("بانک منتخب از فهرست انتخاب‌های جدید غیرفعال شود؟ سوابق فاکتور تغییر نمی‌کنند.",
                "تأیید", MessageBoxButton.YesNo, MessageBoxImage.Question) != MessageBoxResult.Yes) return;

            using (var connection = Database.Open())
            using (var command = connection.CreateCommand())
            {
                command.CommandText = "UPDATE Banks SET IsActive=0 WHERE Id=@id";
                command.Parameters.AddWithValue("@id", selectedBankId);
                command.ExecuteNonQuery();
            }
            NewBankForm();
            RefreshBanks();
        }

        private void BanksGrid_SelectionChanged(object sender, SelectionChangedEventArgs e)
        {
            var row = BanksGrid.SelectedItem as DataRowView;
            if (row == null) return;
            selectedBankId = Convert.ToInt32(row["Id"]);
            BankNameBox.Text = Convert.ToString(row["بانک"]);
            AccountTitleBox.Text = Convert.ToString(row["صاحب حساب"]);
            AccountNumberBox.Text = Convert.ToString(row["شماره حساب / شبا"]);
        }

        private void NewBankForm()
        {
            selectedBankId = 0;
            BanksGrid.SelectedItem = null;
            BankNameBox.Clear();
            AccountTitleBox.Clear();
            AccountNumberBox.Clear();
        }

        private void NewBank_Click(object sender, RoutedEventArgs e) => NewBankForm();
        private void Close_Click(object sender, RoutedEventArgs e) => Close();
    }
}

