using System;
using System.Globalization;
using System.Linq;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Data;
using MazandashtInvoiceStudio.Core;
using MazandashtInvoiceStudio.Models;
using MazandashtInvoiceStudio.Services;

namespace MazandashtInvoiceStudio
{
    public partial class MainWindow
    {
        private sealed class ProductComboTextSnapshot
        {
            internal string LastText = "";
        }

        private bool updatingCatalogFilters;
        private bool suppressProductComboAutoFill;
        private bool handlingPaymentMethodQuickAdd;
        private bool handlingBankQuickAdd;
        private bool handlingInvoiceProductQuickAdd;
        private void SetProductComboItems(System.Collections.IEnumerable items)
        {
            suppressProductComboAutoFill = true;
            try { ProductCombo.ItemsSource = QuickAddItems.WithOption(items,QuickAddItems.CanAdd(QuickAddEntity.Product)); }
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
            if (QuickAddItems.IsChoice(ProductCombo.SelectedItem))
            {
                QuickAddProductFromPicker(e);
                return;
            }
            if (!(ProductCombo.SelectedItem is CatalogProduct)) return;
            AddSelectedProduct_Click(this, new RoutedEventArgs());
        }

        private void QuickAddProductFromPicker(SelectionChangedEventArgs e)
        {
            CatalogProduct previous = e.RemovedItems.Cast<object>().OfType<CatalogProduct>().FirstOrDefault();
            try
            {
                QuickAddResult result = QuickAddItems.Show(this,QuickAddEntity.Product);
                if (result?.Item is CatalogProduct created)
                {
                    ReloadCatalog();
                    CatalogProduct selected = ProductCombo.Items.Cast<object>().OfType<CatalogProduct>()
                        .FirstOrDefault(item=>item.CargoId==created.CargoId && item.BasketId==created.BasketId);
                    if (selected == null) throw new InvalidOperationException("محصول ذخیره شد اما در فهرست فاکتور بازخوانی نشد.");
                    SetProductComboSelection(selected);
                    AddSelectedProduct_Click(this,new RoutedEventArgs());
                }
                else SetProductComboSelection(previous);
            }
            catch (Exception ex)
            {
                SetProductComboSelection(previous);
                ArchiveStatus.Text="افزودن محصول انجام نشد: "+ex.Message;
            }
        }

        private void InvoiceLineProduct_SelectionChanged(object sender, SelectionChangedEventArgs e)
        {
            if (!(sender is ComboBox selector) || (!selector.IsKeyboardFocusWithin && !selector.IsDropDownOpen) ||
                !(selector.DataContext is InvoiceLine line)) return;
            if (QuickAddItems.IsChoice(selector.SelectedItem))
            {
                QuickAddProductToLine(selector,line,e);
                return;
            }
            if (!(selector.SelectedItem is CatalogProduct selected) || !CanEditInvoice()) return;

            CatalogProduct product = Catalog.Products().FirstOrDefault(item =>
                item.CargoId == selected.CargoId && item.BasketId == selected.BasketId);
            if (product == null)
            {
                ArchiveStatus.Text = "این محصول دیگر فعال نیست؛ فهرست را دوباره انتخاب کنید.";
                ReloadCatalog();
                return;
            }
            ApplyCatalogProduct(line,product);
            selector.Text = product.Name;
            CurrentLine_Changed(this, EventArgs.Empty);
            RefreshTotals();
        }

        private void QuickAddProductToLine(ComboBox selector,InvoiceLine line,SelectionChangedEventArgs e)
        {
            if(handlingInvoiceProductQuickAdd)return;
            CatalogProduct previous=e.RemovedItems.Cast<object>().OfType<CatalogProduct>().FirstOrDefault();
            var snapshot=selector.Tag as ProductComboTextSnapshot;
            string previousText=previous?.Name??snapshot?.LastText??line.ProductName??"";
            handlingInvoiceProductQuickAdd=true;
            try
            {
                if(!CanEditInvoice()) { RestoreInvoiceLineProductChoice(selector,line,previous,previousText); return; }
                QuickAddResult result=QuickAddItems.Show(this,QuickAddEntity.Product);
                if(!(result?.Item is CatalogProduct created))
                {
                    RestoreInvoiceLineProductChoice(selector,line,previous,previousText);
                    return;
                }
                ReloadCatalog();
                CatalogProduct fresh=catalogProducts.FirstOrDefault(item=>item.CargoId==created.CargoId && item.BasketId==created.BasketId);
                if(fresh==null)throw new InvalidOperationException("محصول ذخیره شد اما در فهرست فعال بازخوانی نشد.");
                ApplyCatalogProduct(line,fresh);
                selector.SelectedItem=(LinesGrid.Tag as System.Collections.IEnumerable)?.Cast<object>().OfType<CatalogProduct>()
                    .FirstOrDefault(item=>item.CargoId==fresh.CargoId && item.BasketId==fresh.BasketId);
                selector.Text=fresh.Name;
                CurrentLine_Changed(this,EventArgs.Empty);
                RefreshTotals();
            }
            catch(Exception ex)
            {
                RestoreInvoiceLineProductChoice(selector,line,previous,previousText);
                ArchiveStatus.Text="افزودن محصول انجام نشد: "+ex.Message;
            }
            finally { handlingInvoiceProductQuickAdd=false; }
        }

        private void RestoreInvoiceLineProductChoice(ComboBox selector,InvoiceLine line,CatalogProduct previous,string previousText)
        {
            if(previous!=null)
            {
                selector.SelectedItem=previous;
                ApplyCatalogProduct(line,previous);
                selector.Text=previous.Name;
            }
            else
            {
                selector.SelectedItem=null;
                line.ProductName=previousText;
                selector.Text=previousText;
            }
        }

        private void ApplyCatalogProduct(InvoiceLine line,CatalogProduct product)
        {
            if(line.CargoId.HasValue && line.CargoId.Value!=product.CargoId)line.GradeSnapshot="";
            line.CargoNameSnapshot=product.CargoName;
            line.CargoId=product.CargoId;
            line.BasketId=product.BasketId;
            line.ProductName=product.Name;
            line.BasketName=product.BasketName;
            line.TarePerBasket=product.TareKg;
            line.LossPercent=product.LossPercent;
            line.Price=product.Price;
            line.SetRounding(invoice.RoundingUnit,invoice.RoundingDirection,invoice.Options.CalculateDecimals);
            line.NotifyCatalogChanged();
        }

        private void InvoiceLineProductCombo_Loaded(object sender, RoutedEventArgs e)
        {
            if (!(sender is ComboBox combo)) return;
            combo.ApplyTemplate();
            var editor = FindChild<TextBox>(combo);
            if (editor != null) editor.MaxLength = 200;
            if (!(combo.Tag is ProductComboTextSnapshot))
            {
                var snapshot=new ProductComboTextSnapshot {LastText=combo.Text??""};
                combo.Tag=snapshot;
                combo.AddHandler(System.Windows.Controls.Primitives.TextBoxBase.TextChangedEvent,new TextChangedEventHandler((source,args)=>
                {
                    if(QuickAddItems.IsChoice(combo.SelectedItem) || string.Equals(combo.Text,QuickAddChoice.Instance.Name,StringComparison.Ordinal))return;
                    if(combo.Tag is ProductComboTextSnapshot current)current.LastText=combo.Text??"";
                }));
            }
        }
        private InvoiceLine controlsRow;
        private decimal controlsPrice,controlsLoss,controlsTare;
        private void CatalogFilter_Changed(object s,SelectionChangedEventArgs e)
        {
            if(updatingCatalogFilters || invoice==null)return;
            int cargo=(CargoFilterChoice.SelectedItem as CargoType)?.Id??0;
            int basket=(BasketFilterChoice.SelectedItem as Basket)?.Id??0;
            var products=catalogProducts.Where(p=>(cargo==0 || p.CargoId==cargo) && (basket==0 || p.BasketId==basket)).ToList();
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
        private void PaymentMethodQuickAdd_SelectionChanged(object sender,SelectionChangedEventArgs e)
        {
            QuickAddPaymentReference(sender as ComboBox,e,false);
        }

        private void BankQuickAdd_SelectionChanged(object sender,SelectionChangedEventArgs e)
        {
            QuickAddPaymentReference(sender as ComboBox,e,true);
        }

        private void QuickAddPaymentReference(ComboBox combo,SelectionChangedEventArgs e,bool bank)
        {
            if(combo==null || !QuickAddItems.IsChoice(combo.SelectedItem))return;
            bool alreadyHandling=bank?handlingBankQuickAdd:handlingPaymentMethodQuickAdd;
            if(alreadyHandling)return;
            SettlementPayment payment=combo.DataContext as SettlementPayment;
            string previous=e.RemovedItems.Cast<object>().OfType<string>().FirstOrDefault()??
                (bank?payment?.Bank:payment?.Method)??"";
            QuickAddEntity entity=bank?QuickAddEntity.Bank:QuickAddEntity.PaymentMethod;
            var originalChoices=combo.Items.Cast<object>().Where(item=>!QuickAddItems.IsChoice(item)).ToList();
            if(bank)handlingBankQuickAdd=true;else handlingPaymentMethodQuickAdd=true;
            try
            {
                QuickAddResult result=QuickAddItems.Show(this,entity);
                if(bank)BankMethods.Reload();else PaymentMethods.Reload();
                string selected=result?.Name??previous;
                var refreshed=bank?BankMethods.Items.Cast<object>().ToList():PaymentMethods.Items.Cast<object>().ToList();
                if(!string.IsNullOrWhiteSpace(selected)&&!refreshed.Contains(selected))refreshed.Add(selected);
                var choices=QuickAddItems.WithOption(refreshed,QuickAddItems.CanAdd(entity));
                RefreshPaymentPickerColumn(combo,bank,choices);
                combo.ItemsSource=choices;
                combo.SelectedItem=string.IsNullOrWhiteSpace(selected)?null:(object)selected;
                if(payment!=null)
                {
                    if(bank)payment.Bank=selected;
                    else payment.Method=selected;
                }
            }
            catch(Exception ex)
            {
                if(!string.IsNullOrWhiteSpace(previous)&&!originalChoices.Contains(previous))originalChoices.Add(previous);
                var choices=QuickAddItems.WithOption(originalChoices,QuickAddItems.CanAdd(entity));
                RefreshPaymentPickerColumn(combo,bank,choices);
                combo.ItemsSource=choices;
                combo.SelectedItem=string.IsNullOrWhiteSpace(previous)?null:(object)previous;
                if(payment!=null)
                {
                    if(bank)payment.Bank=previous;
                    else payment.Method=previous;
                }
                ArchiveStatus.Text="افزودن مورد به فهرست پرداخت انجام نشد: "+ex.Message;
            }
            finally { if(bank)handlingBankQuickAdd=false;else handlingPaymentMethodQuickAdd=false; }
        }

        private void RefreshPaymentPickerColumn(ComboBox combo,bool bank,System.Collections.IEnumerable items)
        {
            DataGrid grid=Ancestor<DataGrid>(combo);
            if(grid==null)return;
            string property=bank?"Bank":"Method";
            foreach(DataGridComboBoxColumn column in grid.Columns.OfType<DataGridComboBoxColumn>())
            {
                Binding binding=column.SelectedItemBinding as Binding;
                if(binding?.Path?.Path==property)column.ItemsSource=items;
            }
        }

        private void PaymentsPane_Changed(object s,RoutedEventArgs e)
        {
            if(InvoiceRowsCard!=null)InvoiceRowsCard.Visibility=Visibility.Visible;
        }
    }
}
