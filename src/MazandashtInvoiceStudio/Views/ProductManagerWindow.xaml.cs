using System;
using System.Data;
using System.Globalization;
using System.Linq;
using System.Windows;
using System.Windows.Controls;
using MazandashtInvoiceStudio.Core;
using MazandashtInvoiceStudio.Models;
using MazandashtInvoiceStudio.Services;

namespace MazandashtInvoiceStudio
{
    public partial class ProductManagerWindow : WorkspaceView
    {
        private bool loading;
        private bool quickAddingReference;
        public ProductManagerWindow() { InitializeComponent(); Refresh(); }

        private void Refresh()
        {
            loading = true;
            try
            {
                LoadReferenceChoices();
                GridProducts.ItemsSource = CatalogTransfer.Load("CargoBaskets").DefaultView;
                NewForm();
            }
            catch (Exception ex) { MessageText.Text = "بارگذاری اطلاعات ناموفق بود: " + ex.Message; }
            finally { loading = false; }
        }

        private void LoadReferenceChoices(CargoType selectedCargo = null, Basket selectedBasket = null)
        {
            CargoChoice.ItemsSource = QuickAddItems.WithOption(Catalog.LoadsForManagement(),QuickAddItems.CanAdd(QuickAddEntity.Cargo));
            BasketChoice.ItemsSource = QuickAddItems.WithOption(Catalog.BasketsForManagement(),QuickAddItems.CanAdd(QuickAddEntity.Basket));
            CargoChoice.SelectedItem = selectedCargo == null ? null : CargoChoice.Items.Cast<object>().OfType<CargoType>().FirstOrDefault(item => item.Id == selectedCargo.Id);
            BasketChoice.SelectedItem = selectedBasket == null ? null : BasketChoice.Items.Cast<object>().OfType<Basket>().FirstOrDefault(item => item.Id == selectedBasket.Id);
        }

        private void QuickAddReference(bool cargo, SelectionChangedEventArgs args)
        {
            if (loading || quickAddingReference) return;
            CargoType previousCargo = cargo ? args.RemovedItems.Cast<object>().OfType<CargoType>().FirstOrDefault() : CargoChoice.SelectedItem as CargoType;
            Basket previousBasket = cargo ? BasketChoice.SelectedItem as Basket : args.RemovedItems.Cast<object>().OfType<Basket>().FirstOrDefault();
            quickAddingReference = true;
            try
            {
                QuickAddResult result = QuickAddItems.Show(Application.Current?.MainWindow, cargo ? QuickAddEntity.Cargo : QuickAddEntity.Basket);
                if (cargo) previousCargo = result?.Item as CargoType ?? previousCargo;
                else previousBasket = result?.Item as Basket ?? previousBasket;
                loading = true;
                try { LoadReferenceChoices(previousCargo, previousBasket); }
                finally { loading = false; }
                Reference_Changed(this, null);
                if (result != null) MessageText.Text = (cargo ? "نوع مرکبات" : "سبد") + " افزوده و در فهرست انتخاب شد.";
            }
            catch (Exception ex)
            {
                try
                {
                    loading = true;
                    LoadReferenceChoices(previousCargo, previousBasket);
                }
                catch { }
                finally { loading = false; }
                try { Reference_Changed(this, null); } catch { }
                MessageText.Text = "افزودن سریع انجام نشد: " + ex.Message;
            }
            finally { quickAddingReference = false; }
        }

        private void Reference_Changed(object sender, SelectionChangedEventArgs e)
        {
            if (loading || ReferenceSummary == null) return;
            if (QuickAddItems.IsChoice(CargoChoice.SelectedItem)) { QuickAddReference(true, e); return; }
            if (QuickAddItems.IsChoice(BasketChoice.SelectedItem)) { QuickAddReference(false, e); return; }
            var cargo = CargoChoice.SelectedItem as CargoType;
            var basket = BasketChoice.SelectedItem as Basket;
            ReferenceSummary.Text = basket == null ? "سبد را از فهرست انتخاب کنید؛ وزن از تعریف سبد خوانده می‌شود." :
                PersianText.Digits("وزن خالی هر سبد: " + basket.TareKg.ToString("0.############################", CultureInfo.InvariantCulture) + " کیلوگرم · رنگ: " + basket.ColorHex);
            if (cargo != null && basket != null) NameBox.Text = cargo.Name + " - " + basket.Name;
        }

        private void Save_Click(object sender, RoutedEventArgs e)
        {
            try
            {
                var cargo = CargoChoice.SelectedItem as CargoType;
                var basket = BasketChoice.SelectedItem as Basket;
                if (cargo == null || basket == null) throw new ArgumentException("مرکبات و سبد را از تعریف‌های ثبت‌شده انتخاب کنید.");
                if (string.IsNullOrWhiteSpace(NameBox.Text)) throw new ArgumentException("نام محصول الزامی است.");
                if (ActiveCheck.IsChecked == true && (!cargo.IsActive || !basket.IsActive))
                    throw new ArgumentException("برای محصول فعال، مرکبات و سبد فعال انتخاب کنید.");
                Catalog.SaveProductCombination(cargo.Id, basket.Id, NameBox.Text, ActiveCheck.IsChecked == true);
                Refresh();
                MessageText.Text = "محصول ذخیره شد؛ ترکیب‌های فعال در فاکتور قابل انتخاب هستند.";
            }
            catch (Exception ex) { MessageText.Text = "ذخیره انجام نشد: " + ex.Message; }
        }

        private void GridProducts_SelectionChanged(object sender, SelectionChangedEventArgs e)
        {
            if (loading || !(GridProducts.SelectedItem is DataRowView row)) return;
            loading = true;
            try
            {
                CargoChoice.SelectedItem = CatalogChoice(row, true);
                BasketChoice.SelectedItem = CatalogChoice(row, false);
                NameBox.Text = Convert.ToString(row["ProductName"]);
                ActiveCheck.IsChecked = Convert.ToString(row["IsActive"]) == "1";
                // Editing the name/status must keep the original pair identity.
                CargoChoice.IsEnabled = BasketChoice.IsEnabled = false;
                ReferenceSummary.Text = PersianText.Digits("وزن خالی سبد: " + Convert.ToString(row["TareExact"]) + " کیلوگرم؛ برای ترکیب دیگر، محصول جدید را بزنید.");
                MessageText.Text = "ویرایش نام و وضعیت همین ترکیب؛ سوابق فاکتور تغییر نمی‌کنند.";
            }
            finally { loading = false; }
        }

        private object CatalogChoice(DataRowView row, bool cargo) => cargo
            ? (object)CargoChoice.Items.Cast<object>().OfType<CargoType>().Single(x => x.Name == Convert.ToString(row["CargoName"]))
            : BasketChoice.Items.Cast<object>().OfType<Basket>().Single(x => x.Name == Convert.ToString(row["BasketName"]) &&
                x.TareKg == decimal.Parse(Convert.ToString(row["TareExact"]), CultureInfo.InvariantCulture));

        private void NewForm()
        {
            GridProducts.SelectedItem = null;
            CargoChoice.IsEnabled = BasketChoice.IsEnabled = true;
            CargoChoice.SelectedItem = BasketChoice.SelectedItem = null;
            NameBox.Clear(); ActiveCheck.IsChecked = true;
            ReferenceSummary.Text = "وزن خالی سبد از تعریف ثبت‌شده گرفته می‌شود و اینجا قابل ویرایش نیست.";
            MessageText.Text = "";
        }
        private void New_Click(object sender, RoutedEventArgs e) => NewForm();
        private void Refresh_Click(object sender, RoutedEventArgs e) => Refresh();
        private void Close_Click(object sender, RoutedEventArgs e) => Close();
    }
}
