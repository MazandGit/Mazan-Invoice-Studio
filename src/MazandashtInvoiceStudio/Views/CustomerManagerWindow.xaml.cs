using System;
using System.Data;
using System.Data.SQLite;
using System.Windows;

namespace MazandashtInvoiceStudio
{
    public partial class CustomerManagerWindow : Window
    {
        public CustomerManagerWindow(){InitializeComponent(); Refresh();}
        private void Refresh(){using(var c=Services.Database.Open()) using(var da=new SQLiteDataAdapter("SELECT Id,Code AS [کد],Name AS [نام],Phone AS [تلفن] FROM Customers ORDER BY Name",c)){var t=new DataTable();da.Fill(t);GridCustomers.ItemsSource=t.DefaultView;}}
        private void Save_Click(object s,RoutedEventArgs e)
        {
            if(string.IsNullOrWhiteSpace(CodeBox.Text)||string.IsNullOrWhiteSpace(NameBox.Text)){MessageBox.Show("کد و نام الزامی است.");return;}
            using(var c=Services.Database.Open())using(var cmd=c.CreateCommand()){cmd.CommandText="INSERT OR REPLACE INTO Customers(Code,Name,Phone) VALUES(@c,@n,@p)";cmd.Parameters.AddWithValue("@c",CodeBox.Text.Trim());cmd.Parameters.AddWithValue("@n",NameBox.Text.Trim());cmd.Parameters.AddWithValue("@p",PhoneBox.Text.Trim());cmd.ExecuteNonQuery();}
            CodeBox.Clear();NameBox.Clear();PhoneBox.Clear();Refresh();
        }
        private void Close_Click(object s,RoutedEventArgs e)=>Close();
    }
}