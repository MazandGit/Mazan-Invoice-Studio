using System;
using System.Globalization;
using System.Linq;
using System.Windows;
using System.Windows.Controls;
using MazandashtInvoiceStudio.Core;
using MazandashtInvoiceStudio.Models;
using MazandashtInvoiceStudio.Services;

namespace MazandashtInvoiceStudio
{
    public partial class MainWindow
    {
        private bool updatingCatalogFilters;
        private bool suppressProductComboAutoFill;
        private void SetProductComboItems(System.Collections.IEnumerable items)
        {
            suppressProductComboAutoFill = true;
            try { ProductCombo.ItemsSource = items; }
            finally { suppressProductComboAutoFill = false; }
        }
        private void SetProductComboSelection(object item)
        {
            suppressProductComboAutoFill = true;
            try { ProductCombo.SelectedItem = item; }
            finally { suppressProductComboAutoFill = false; }
        }
        private void ProductCombo_SelectionChanged(object sender, SelectionChangedEventArgs e)
        {
            if (suppressProductComboAutoFill) return;
            if (!ProductCombo.IsKeyboardFocusWithin && !ProductCombo.IsDropDownOpen) return;
            if (invoice == null || invoice.Status != "پیش‌نویس") return;
            if (!(ProductCombo.SelectedItem is CatalogProduct)) return;
            AddSelectedProduct_Click(this, new RoutedEventArgs());
        }
        private void InvoiceLineProduct_SelectionChanged(object sender, SelectionChangedEventArgs e)
        {
            if (!(sender is ComboBox selector) || (!selector.IsKeyboardFocusWithin && !selector.IsDropDownOpen) ||
                !(selector.DataContext is InvoiceLine line) || !(selector.SelectedItem is CatalogProduct selected) ||
                !CanEditInvoice()) return;

            CatalogProduct product = Catalog.Products().FirstOrDefault(item =>
                item.CargoId == selected.CargoId && item.BasketId == selected.BasketId);
            if (product == null)
            {
                ArchiveStatus.Text = "این محصول دیگر فعال نیست؛ فهرست را دوباره انتخاب کنید.";
                ReloadCatalog();
                return;
            }

            line.CargoId = product.CargoId;
            line.BasketId = product.BasketId;
            line.ProductName = product.Name;
            line.BasketName = product.BasketName;
            line.TarePerBasket = product.TareKg;
            line.LossPercent = product.LossPercent;
            line.Price = product.Price;
            line.SetRounding(invoice.RoundingUnit, invoice.RoundingDirection, invoice.Options.CalculateDecimals);
            line.NotifyCatalogChanged();
            selector.Text = product.Name;
            CurrentLine_Changed(this, EventArgs.Empty);
            RefreshTotals();
        }
        private void InvoiceLineProductCombo_Loaded(object sender, RoutedEventArgs e)
        {
            if (!(sender is ComboBox combo)) return;
            combo.ApplyTemplate();
            var editor = FindChild<TextBox>(combo);
            if (editor != null) editor.MaxLength = 200;
        }
        private InvoiceLine controlsRow;
        private decimal controlsPrice,controlsLoss,controlsTare;
        private void CargoCatalog_Click(object s,RoutedEventArgs e)=>ShowSettingsHub(0,2);
        private void BasketCatalog_Click(object s,RoutedEventArgs e)=>ShowSettingsHub(0,1);
        private void ProductCatalog_Click(object s,RoutedEventArgs e)=>ShowSettingsHub(0,3);
        private void CatalogFilter_Changed(object s,SelectionChangedEventArgs e)
        {
            if(updatingCatalogFilters || invoice==null)return;
            int cargo=(CargoFilterChoice.SelectedItem as CargoType)?.Id??0;
            int basket=(BasketFilterChoice.SelectedItem as Basket)?.Id??0;
            var products=Catalog.Products().Where(p=>(cargo==0 || p.CargoId==cargo) && (basket==0 || p.BasketId==basket)).ToList();
            SetProductComboItems(products);
            if(products.Count==0)ArchiveStatus.Text="برای این انتخاب، محصول ثبت‌شده‌ای وجود ندارد.";
        }
        private void CurrentLine_Changed(object sender,EventArgs e)
        {
            if(LinesGrid!=null && LinesGrid.Columns.Count>7)LinesGrid.Columns[7].Header=invoice?.Options.Kind=="purchase"?"فی خرید":"فی فروش";
            if(PanelPriceBox==null || !(LinesGrid.CurrentItem is InvoiceLine row))return;
            if(ReferenceEquals(controlsRow,row) && InvoiceControls.IsKeyboardFocusWithin)return;
            if(ReferenceEquals(controlsRow,row) && controlsPrice==row.Price && controlsLoss==row.LossPercent && controlsTare==row.TarePerBasket)return;
            controlsRow=row;controlsPrice=row.Price;controlsLoss=row.LossPercent;controlsTare=row.TarePerBasket;
            PanelPriceBox.Text=PersianText.Digits(row.Price.ToString(CultureInfo.InvariantCulture));
            PanelLossBox.Text=PersianText.Digits(row.LossPercent.ToString(CultureInfo.InvariantCulture));
            PanelTareText.Text=PersianText.Digits(row.TarePerBasket.ToString("0.###",CultureInfo.InvariantCulture)+" کیلوگرم");
        }
        private void ApplyRowControls_Click(object s,RoutedEventArgs e)=>ApplyRowControls(false);
        private void ApplyAllControls_Click(object s,RoutedEventArgs e)=>ApplyRowControls(true);
        private void ApplyRowControls(bool all)
        {
            if(!CanEditInvoice())return;
            try
            {
                decimal price=Read(PanelPriceBox),loss=Read(PanelLossBox);
                var selected=LinesGrid.CurrentItem as InvoiceLine ?? LinesGrid.SelectedItem as InvoiceLine;
                if(selected==null && controlsRow!=null && invoice.Lines.Contains(controlsRow))selected=controlsRow;
                if(!CommitGrid(LinesGrid))throw new ArgumentException("ورودی ردیف را اصلاح کنید.");
                if(price<0 || loss<0 || loss>100)throw new ArgumentException("فی نامنفی و افت بین صفر تا صد وارد کنید.");
                var rows=all?invoice.Lines.Where(r=>!string.IsNullOrWhiteSpace(r.ProductName)).ToList():new[]{selected}.Where(r=>r!=null && invoice.Lines.Contains(r)).ToList();
                if(rows.Count==0)throw new ArgumentException("یک ردیف انتخاب کنید.");
                if(all && UiNotice.Show("فی و افت روی همهٔ ردیف‌های همین پیش‌نویس اعمال شوند؟","اعمال گروهی",MessageBoxButton.YesNo)!=MessageBoxResult.Yes)return;
                foreach(var row in rows){row.Price=price;if(row.LossPercent!=loss && (all || row.AbsoluteLossKg==null || loss!=controlsLoss))row.LossPercent=loss;}
                RefreshTotals();PanelErrorText.Text="اعمال شد";
            }
            catch(Exception ex){PanelErrorText.Text=ex.Message;}
        }
        private void PaymentsPane_Changed(object s,RoutedEventArgs e)
        {
            if(InvoiceRowsCard!=null)InvoiceRowsCard.Visibility=Visibility.Visible;
        }
    }
}
