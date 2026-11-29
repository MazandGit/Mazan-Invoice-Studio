using System;
using System.Data;
using System.Data.SQLite;
using System.Globalization;
using System.Windows;
using System.Windows.Controls;

namespace MazandashtInvoiceStudio
{
    public partial class CustomerManagerWindow : WorkspaceView
    {
        private int selectedCustomerId;

        public CustomerManagerWindow()
        {
            InitializeComponent();
            Refresh();
        }

        private void Refresh()
        {
            using (var connection = Services.Database.Open())
            using (var adapter = new SQLiteDataAdapter(
                "SELECT Id,Code AS [کد],PartyRole AS [نوع حساب],Name AS [نام],Phone AS [تلفن],Details AS [مشخصات تکمیلی] FROM Customers ORDER BY Name",
                connection))
            {
                var table = new DataTable();
                adapter.Fill(table);
                GridCustomers.ItemsSource = table.DefaultView;
            }
        }

        private void Save_Click(object sender, RoutedEventArgs e)
        {
            if (string.IsNullOrWhiteSpace(CodeBox.Text) || string.IsNullOrWhiteSpace(NameBox.Text))
            {
                UiNotice.Show("کد و نام شخص الزامی است.");
                return;
            }

            try
            {
                using (var connection = Services.Database.Open())
                using (var command = connection.CreateCommand())
                {
                    if (selectedCustomerId > 0)
                    {
                        command.CommandText = "UPDATE Customers SET Code=@code,PartyRole=@role,Name=@name,Phone=@phone,Details=@details WHERE Id=@id";
                        command.Parameters.AddWithValue("@id", selectedCustomerId);
                    }
                    else
                    {
                        command.CommandText = "INSERT INTO Customers(Code,PartyRole,Name,Phone,Details) VALUES(@code,@role,@name,@phone,@details)";
                    }

                    command.Parameters.AddWithValue("@role",Convert.ToString((RoleCombo.SelectedItem as ComboBoxItem)?.Content??"خریدار"));
                    command.Parameters.AddWithValue("@code", CodeBox.Text.Trim());
                    command.Parameters.AddWithValue("@name", NameBox.Text.Trim());
                    command.Parameters.AddWithValue("@details",DetailsBox.Text.Trim());
                    command.Parameters.AddWithValue("@phone", PhoneBox.Text.Trim());
                    command.ExecuteNonQuery();
                }

                NewForm();
                Refresh();
            }
            catch (SQLiteException ex)
            {
                UiNotice.Show("ذخیره شخص انجام نشد. ممکن است کد شخص تکراری باشد.\n" + ex.Message,
                    "خطای اطلاعات", MessageBoxButton.OK, MessageBoxImage.Warning);
            }
            catch (Exception ex)
            {
                UiNotice.Show("ذخیره شخص ناموفق بود: " + ex.Message, "خطای ذخیره‌سازی");
            }
        }

        private void GridCustomers_SelectionChanged(object sender, SelectionChangedEventArgs e)
        {
            var row = GridCustomers.SelectedItem as DataRowView;
            if (row == null) return;

            selectedCustomerId = Convert.ToInt32(row["Id"], CultureInfo.InvariantCulture);
            CodeBox.Text = Convert.ToString(row["کد"]);
            NameBox.Text = Convert.ToString(row["نام"]);
            PhoneBox.Text = Convert.ToString(row["تلفن"]);
            foreach(ComboBoxItem item in RoleCombo.Items)if(Convert.ToString(item.Content)==Convert.ToString(row["نوع حساب"]))RoleCombo.SelectedItem=item;
            DetailsBox.Text=Convert.ToString(row["مشخصات تکمیلی"]);
        }

        private void NewForm()
        {
            selectedCustomerId = 0;
            GridCustomers.SelectedItem = null;
            RoleCombo.SelectedIndex=0;
            CodeBox.Clear();
            NameBox.Clear();
            PhoneBox.Clear();DetailsBox.Clear();
            CodeBox.Focus();
        }

        private void New_Click(object sender, RoutedEventArgs e) => NewForm();
        private void Close_Click(object sender, RoutedEventArgs e) => Close();
    }
}

