using System;
using System.Data;
using System.Data.SQLite;
using System.Globalization;
using System.Windows;
using System.Windows.Controls;
using MazandashtInvoiceStudio.Core;

namespace MazandashtInvoiceStudio
{
    public partial class ProductManagerWindow : WorkspaceView
    {
        private int selectedProductId;

        public ProductManagerWindow()
        {
            InitializeComponent();
            Refresh();
        }

        private void Refresh()
        {
            using (var connection = Services.Database.Open())
            using (var adapter = new SQLiteDataAdapter(
                "SELECT Id,Name AS [محصول],BasketName AS [سبد],COALESCE(BasketTareKgExact,CAST(BasketTareKg AS TEXT)) AS [وزن سبد],COALESCE(DefaultLossPercentExact,CAST(DefaultLossPercent AS TEXT)) AS [افت ٪],COALESCE(DefaultPriceExact,CAST(DefaultPrice AS TEXT)) AS [فی] FROM Products ORDER BY Name,BasketName",
                connection))
            {
                var table = new DataTable();
                adapter.Fill(table);
                GridProducts.ItemsSource = table.DefaultView;
            }
        }

        private bool TryValue(TextBox box, string title, out decimal value)
        {
            if (LocalizedNumberParser.TryParseDecimal(box.Text, out value))
                return true;
            UiNotice.Show("مقدار «" + title + "» معتبر نیست.", "ورودی نامعتبر",
                MessageBoxButton.OK, MessageBoxImage.Warning);
            box.Focus();
            box.SelectAll();
            return false;
        }

        private void Save_Click(object sender, RoutedEventArgs e)
        {
            if (string.IsNullOrWhiteSpace(NameBox.Text))
            {
                UiNotice.Show("نام محصول الزامی است.");
                NameBox.Focus();
                return;
            }

            decimal tare;
            decimal loss;
            decimal price;
            if (!TryValue(TareBox, "وزن سبد", out tare) ||
                !TryValue(LossBox, "درصد افت", out loss) ||
                !TryValue(PriceBox, "فی", out price))
                return;

            if (tare < 0m || loss < 0m || loss > 100m || price < 0m)
            {
                UiNotice.Show("وزن سبد و فی باید نامنفی باشند و درصد افت باید بین صفر تا صد باشد.");
                return;
            }

            try
            {
                using (var connection = Services.Database.Open())
                using (var command = connection.CreateCommand())
                {
                    if (selectedProductId > 0)
                    {
                        command.CommandText = @"UPDATE Products SET Name=@name,BasketName=@basket,
BasketTareKg=@tare,BasketTareKgExact=@tareExact,DefaultLossPercent=@loss,DefaultLossPercentExact=@lossExact,DefaultPrice=@price,DefaultPriceExact=@priceExact WHERE Id=@id";
                        command.Parameters.AddWithValue("@id", selectedProductId);
                    }
                    else
                    {
                        command.CommandText = @"INSERT INTO Products(Name,BasketName,BasketTareKg,DefaultLossPercent,DefaultPrice,BasketTareKgExact,DefaultLossPercentExact,DefaultPriceExact)
VALUES(@name,@basket,@tare,@loss,@price,@tareExact,@lossExact,@priceExact)";
                    }

                    command.Parameters.AddWithValue("@name", NameBox.Text.Trim());
                    command.Parameters.AddWithValue("@basket", BasketBox.Text.Trim());
                    command.Parameters.AddWithValue("@tare", tare);
                    command.Parameters.AddWithValue("@tareExact", tare.ToString(CultureInfo.InvariantCulture));
                    command.Parameters.AddWithValue("@loss", loss);
                    command.Parameters.AddWithValue("@lossExact", loss.ToString(CultureInfo.InvariantCulture));
                    command.Parameters.AddWithValue("@price", price);
                    command.Parameters.AddWithValue("@priceExact", price.ToString(CultureInfo.InvariantCulture));
                    command.ExecuteNonQuery();
                }

                NewForm();
                Refresh();
            }
            catch (Exception ex)
            {
                UiNotice.Show("ذخیره محصول ناموفق بود: " + ex.Message, "خطای ذخیره‌سازی");
            }
        }

        private void GridProducts_SelectionChanged(object sender, SelectionChangedEventArgs e)
        {
            var row = GridProducts.SelectedItem as DataRowView;
            if (row == null) return;

            selectedProductId = Convert.ToInt32(row["Id"], CultureInfo.InvariantCulture);
            NameBox.Text = Convert.ToString(row["محصول"]);
            BasketBox.Text = Convert.ToString(row["سبد"]);
            TareBox.Text = Convert.ToString(row["وزن سبد"], CultureInfo.InvariantCulture);
            LossBox.Text = Convert.ToString(row["افت ٪"], CultureInfo.InvariantCulture);
            PriceBox.Text = Convert.ToString(row["فی"], CultureInfo.InvariantCulture);
        }

        private void NewForm()
        {
            selectedProductId = 0;
            GridProducts.SelectedItem = null;
            NameBox.Clear();
            BasketBox.Clear();
            TareBox.Text = "0";
            LossBox.Text = "0";
            PriceBox.Text = "0";
            NameBox.Focus();
        }

        private void New_Click(object sender, RoutedEventArgs e) => NewForm();
        private void Close_Click(object sender, RoutedEventArgs e) => Close();
    }
}

