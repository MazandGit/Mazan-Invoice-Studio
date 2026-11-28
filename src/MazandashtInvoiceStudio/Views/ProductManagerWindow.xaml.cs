using System;
using System.Data;
using System.Data.SQLite;
using System.Globalization;
using System.Windows;

namespace MazandashtInvoiceStudio
{
    public partial class ProductManagerWindow : Window
    {
        public ProductManagerWindow(){InitializeComponent();Refresh();}
        private void Refresh(){using(var c=Services.Database.Open())using(var da=new SQLiteDataAdapter("SELECT Id,Name AS [محصول],BasketName AS [سبد],BasketTareKg AS [وزن سبد],DefaultLossPercent AS [افت ٪],DefaultPrice AS [فی] FROM Products ORDER BY Name",c)){var t=new DataTable();da.Fill(t);GridProducts.ItemsSource=t.DefaultView;}}
        private decimal D(string s){decimal v;return decimal.TryParse(s,NumberStyles.Any,CultureInfo.CurrentCulture,out v)?v:0;}
        private void Save_Click(object s,RoutedEventArgs e){if(string.IsNullOrWhiteSpace(NameBox.Text)){MessageBox.Show("نام محصول الزامی است.");return;}using(var c=Services.Database.Open())using(var cmd=c.CreateCommand()){cmd.CommandText="INSERT INTO Products(Name,BasketName,BasketTareKg,DefaultLossPercent,DefaultPrice) VALUES(@n,@b,@t,@l,@p)";cmd.Parameters.AddWithValue("@n",NameBox.Text.Trim());cmd.Parameters.AddWithValue("@b",BasketBox.Text.Trim());cmd.Parameters.AddWithValue("@t",D(TareBox.Text));cmd.Parameters.AddWithValue("@l",D(LossBox.Text));cmd.Parameters.AddWithValue("@p",D(PriceBox.Text));cmd.ExecuteNonQuery();}NameBox.Clear();Refresh();}
        private void Close_Click(object s,RoutedEventArgs e)=>Close();
    }
}