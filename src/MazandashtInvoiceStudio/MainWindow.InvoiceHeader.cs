using System;
using System.Linq;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using MazandashtInvoiceStudio.Core;
using MazandashtInvoiceStudio.Models;
using MazandashtInvoiceStudio.Services;

namespace MazandashtInvoiceStudio
{
    public partial class MainWindow
    {
        private bool syncingSaleSettlementInputs;
        private bool syncingDriverContact;
        private bool driverContactEdited;
        private string autoFilledDriverPlate = "";

        private void InvoiceKindTabs_SelectionChanged(object sender, SelectionChangedEventArgs e)
        {
            if (invoice == null || loadingPolicy || e.Source != InvoiceKindTabs) return;
            KindCombo.SelectedIndex = InvoiceKindTabs.SelectedIndex;
        }

        private void SaleMode_SelectionChanged(object sender, SelectionChangedEventArgs e)
        {
            if (invoice == null || loadingPolicy || invoice.Options.Kind != "sale") return;
            invoice.Options.SaleMode = SaleModeChoice.SelectedIndex == 1 ? "consignment" :
                SaleModeChoice.SelectedIndex == 2 ? "settlement" : "cash";
            UpdateInvoiceHeader();
            RefreshTotals();
        }

        private void UpdateInvoiceHeader()
        {
            if (invoice == null) return;
            TaxRateBox.Text = Number(invoice.Options.TaxEnabled ? invoice.Options.TaxPercent : 0);
            PanelDiscountLabel.Text = invoice.Options.DiscountMode == "percent" ? "تخفیف ٪" : "تخفیف مبلغی";
            bool purchase = invoice.Options.Kind == "purchase";
            bool settlementSale = !purchase && invoice.Options.SaleMode == "settlement";
            if (InvoiceVehicleDriverPanel != null)
                InvoiceVehicleDriverPanel.Visibility = purchase ? Visibility.Collapsed : Visibility.Visible;
            if (purchase) ClearInvoiceVehicleDriverFields();
            InvoiceKindTabs.SelectedIndex = purchase ? 1 : 0;
            SaleModeChoice.SelectedIndex = invoice.Options.SaleMode == "consignment" ? 1 :
                invoice.Options.SaleMode == "settlement" ? 2 : 0;

            InvoiceHeading.Text = purchase ? "فاکتور خرید" : settlementSale ? "فاکتور فروش با صافی" : "فاکتور فروش";
            InvoiceHeading.Foreground = (Brush)new BrushConverter().ConvertFromString(purchase ? "#284F78" : "#176B5B");
            InvoiceSubheading.Text = purchase
                ? "ثبت فروشنده، کنترل وزن و افت و برنامهٔ پرداخت به فروشنده"
                : settlementSale
                    ? "مبلغ خالص مستقل مبنای صورت‌حساب است؛ تحلیل صافی باسکول و ردیف‌های وزن فقط اطلاعات گزارش‌اند"
                    : "ثبت خریدار، نوع محصول، تعداد سبد، وزن محصول و مبلغ خالص مستقلِ صورت‌حساب";
            if (InvoiceRowsTitle != null)
                InvoiceRowsTitle.Text = purchase
                    ? "اقلام خرید · نوع محصول، تعداد سبد و وزن خرید"
                    : settlementSale
                        ? "اقلام فروش با صافی · ردیف‌های ارسالی به تفکیک محصول، تعداد سبد و وزن"
                        : "اقلام فروش · نوع محصول، تعداد سبد و وزن محصول";
            if (InvoiceHeaderCard != null)
            {
                InvoiceHeaderCard.Background = (Brush)new BrushConverter().ConvertFromString(purchase ? "#F2F7FB" : settlementSale ? "#FFF9EC" : "#F2FAF6");
                InvoiceHeaderCard.BorderBrush = (Brush)new BrushConverter().ConvertFromString(purchase ? "#AFC4D8" : settlementSale ? "#E4CF9E" : "#BBD7C6");
            }
            if (InvoiceRowsCard != null)
            {
                InvoiceRowsCard.Background = (Brush)new BrushConverter().ConvertFromString(purchase ? "#F8FBFF" : settlementSale ? "#FFFCF4" : "#FBFEFC");
                InvoiceRowsCard.BorderBrush = (Brush)new BrushConverter().ConvertFromString(purchase ? "#AFC4D8" : settlementSale ? "#E4CF9E" : "#BBD7C6");
            }
            if (SaleModeLabel != null) SaleModeLabel.Visibility = purchase ? Visibility.Collapsed : Visibility.Visible;
            if (SaleModeChoice != null) SaleModeChoice.Visibility = purchase ? Visibility.Collapsed : Visibility.Visible;
            if (LinesGrid != null && LinesGrid.Columns.Count > 3)
            {
                LinesGrid.Columns[0].Header = purchase ? "نوع محصول خرید" : "نوع محصول فروش";
                LinesGrid.Columns[3].Header = purchase ? "وزن باسکول خرید · kg" : "وزن محصول / باسکول · kg";
                if (LinesGrid.Columns.Count > 7) LinesGrid.Columns[7].Header = purchase ? "فی خرید" : "فی فروش";
            }

            if (InvoiceWeighbridgeTitle != null)
                InvoiceWeighbridgeTitle.Text = purchase
                    ? "دفتر باسکول خرید · ردیف ورودی به قلم خرید متصل می‌شود؛ پلاک و راننده برای هر ردیف جداگانه و اختیاری ثبت می‌شوند و در سربرگ فاکتور خرید ذخیره نمی‌شوند."
                    : settlementSale
                        ? "دفتر باسکول فروش · ردیف می‌تواند برای ثبت وزن/سبد به قلم پیوند بخورد؛ نتیجهٔ تحلیل صافی فقط گزارش است و مبلغ یا صدور فاکتور را تعیین نمی‌کند."
                        : "دفتر باسکول فروش · ردیف خروجی به قلم فروش متصل می‌شود؛ وضعیت فاکتورشده پس از صدور ثبت می‌شود.";
            if (SaleNetAmountPanel != null) SaleNetAmountPanel.Visibility = purchase ? Visibility.Collapsed : Visibility.Visible;
            if (SaleDispatchPanel != null) SaleDispatchPanel.Visibility = purchase ? Visibility.Collapsed : Visibility.Visible;
            if (SaleSettlementPanel != null) SaleSettlementPanel.Visibility = settlementSale ? Visibility.Visible : Visibility.Collapsed;
            if (SaleWithSettlementButton != null) SaleWithSettlementButton.Visibility = purchase ? Visibility.Collapsed : Visibility.Visible;
            SyncSaleSettlementFieldsFromInvoice();
        }

        private void ClearInvoiceVehicleDriverFields()
        {
            if (invoice?.Options == null) return;
            invoice.Options.VehiclePlate = "";
            invoice.Options.DriverName = "";
            invoice.Options.DriverPhone = "";
            autoFilledDriverPlate = "";
            driverContactEdited = false;
            if (InvoiceVehiclePlateControl != null && InvoiceVehiclePlateControl.Plate.Length > 0)
                InvoiceVehiclePlateControl.Plate = "";
            SetDriverContactFields("", "");
        }

        private decimal CalculatedSettlementCommissionAmount()
        {
            if (invoice == null) return 0m;
            decimal amount = invoice.Options.CommissionInputMode == "amount"
                ? invoice.Options.CommissionAmount
                : checked(invoice.Subtotal * invoice.Options.CommissionPercent / 100m);
            return invoice.Options.CalculateDecimals ? amount : decimal.Truncate(amount);
        }

        private void UpdateSettlementCommissionFromModel()
        {
            if (invoice == null || invoice.Options.Kind != "sale" || invoice.Options.SaleMode != "settlement") return;
            if (invoice.Options.CommissionInputMode == "amount")
            {
                invoice.Options.CommissionAmount = CalculatedSettlementCommissionAmount();
                invoice.Options.CommissionPercent = invoice.Subtotal == 0m
                    ? 0m
                    : checked(invoice.Options.CommissionAmount * 100m / invoice.Subtotal);
            }
            else
            {
                invoice.Options.CommissionInputMode = "percent";
                invoice.Options.CommissionAmount = CalculatedSettlementCommissionAmount();
            }
        }

        private void SyncSaleSettlementFieldsFromInvoice()
        {
            if (invoice == null || syncingSaleSettlementInputs) return;
            UpdateSettlementCommissionFromModel();
            syncingSaleSettlementInputs = true;
            syncingDriverContact = true;
            try
            {
                if (DriverNameBox != null && !DriverNameBox.IsKeyboardFocusWithin)
                    DriverNameBox.Text = invoice.Options.DriverName ?? "";
                if (DriverPhoneBox != null && !DriverPhoneBox.IsKeyboardFocusWithin)
                    DriverPhoneBox.Text = invoice.Options.DriverPhone ?? "";
                if (SaleSettlementFreightBox != null && !SaleSettlementFreightBox.IsKeyboardFocusWithin)
                    SaleSettlementFreightBox.Text = Number(invoice.Options.Freight);
                if (SaleSettlementCommissionPercentBox != null && !SaleSettlementCommissionPercentBox.IsKeyboardFocusWithin)
                    SaleSettlementCommissionPercentBox.Text = Number(invoice.Options.CommissionPercent);
                if (SaleSettlementCommissionAmountBox != null && !SaleSettlementCommissionAmountBox.IsKeyboardFocusWithin)
                    SaleSettlementCommissionAmountBox.Text = Number(CalculatedSettlementCommissionAmount());
                if (SaleSettlementOtherCostBox != null && !SaleSettlementOtherCostBox.IsKeyboardFocusWithin)
                    SaleSettlementOtherCostBox.Text = Number(invoice.ExtraCost);
                if (SaleNetAmountBox != null && !SaleNetAmountBox.IsKeyboardFocusWithin)
                    SaleNetAmountBox.Text = invoice.ManualNetAmount.HasValue ? Number(invoice.ManualNetAmount.Value) : "";
            }
            finally
            {
                syncingDriverContact = false;
                syncingSaleSettlementInputs = false;
            }
        }

        private bool TryReadSettlementValue(TextBox box, string caption, out decimal value)
        {
            if (string.IsNullOrWhiteSpace(box?.Text))
            {
                value = 0m;
                return true;
            }
            return TryParse(box, caption, out value);
        }

        private bool TryApplySaleNetAmount()
        {
            if (invoice == null || invoice.Options.Kind != "sale") return true;
            if (string.IsNullOrWhiteSpace(SaleNetAmountBox?.Text))
            {
                invoice.ManualNetAmount = null;
                return true;
            }
            if (!TryParse(SaleNetAmountBox, "مبلغ خالص مستقل فروش", out decimal amount)) return false;
            if (amount < 0m)
            {
                UiNotice.Show("مبلغ خالص مستقل فروش نمی‌تواند منفی باشد.", "مبلغ صورت‌حساب");
                SaleNetAmountBox.Focus();
                return false;
            }
            invoice.ManualNetAmount = amount;
            return true;
        }

        private void SaleNetAmount_Changed(object sender, TextChangedEventArgs e)
        {
            if (invoice == null || invoice.Options.Kind != "sale" || syncingSaleSettlementInputs) return;
            if (string.IsNullOrWhiteSpace(SaleNetAmountBox.Text))
            {
                invoice.ManualNetAmount = null;
                RefreshTotals();
                return;
            }
            if (!LocalizedNumberParser.TryParseDecimal(SaleNetAmountBox.Text, out decimal amount))
            {
                ArchiveStatus.Text = "مبلغ خالص مستقل فروش را با رقم فارسی، عربی یا لاتین وارد کنید.";
                return;
            }
            if (amount < 0m)
            {
                ArchiveStatus.Text = "مبلغ خالص مستقل فروش نمی‌تواند منفی باشد.";
                return;
            }
            invoice.ManualNetAmount = amount;
            RefreshTotals();
        }

        private bool TryApplySaleSettlementFields()
        {
            if (invoice == null) return true;
            if (invoice.Options.Kind == "sale" && !TryApplySaleNetAmount()) return false;
            if (invoice.Options.Kind != "sale" || invoice.Options.SaleMode != "settlement") return true;
            if (!TryReadSettlementValue(SaleSettlementFreightBox, "کرایهٔ حمل", out decimal freight) ||
                !TryReadSettlementValue(SaleSettlementOtherCostBox, "سایر هزینه‌ها", out decimal otherCost) ||
                !TryReadSettlementValue(SaleSettlementCommissionPercentBox, "درصد کمیسیون", out decimal percent) ||
                !TryReadSettlementValue(SaleSettlementCommissionAmountBox, "مبلغ کمیسیون", out decimal amount)) return false;
            if (freight < 0m || otherCost < 0m || amount < 0m || percent < 0m || percent > 100m)
            {
                UiNotice.Show("کرایه و سایر هزینه‌ها نامنفی و درصد کمیسیون بین صفر تا صد باشد.", "فروش با صافی");
                return false;
            }
            invoice.Options.Freight = freight;
            invoice.ExtraCost = otherCost;
            if (invoice.Options.CommissionInputMode == "amount")
            {
                invoice.Options.CommissionAmount = amount;
                invoice.Options.CommissionPercent = invoice.Subtotal == 0m ? 0m : checked(amount * 100m / invoice.Subtotal);
            }
            else
            {
                invoice.Options.CommissionInputMode = "percent";
                invoice.Options.CommissionPercent = percent;
                invoice.Options.CommissionAmount = CalculatedSettlementCommissionAmount();
            }
            SyncSaleSettlementFieldsFromInvoice();
            return true;
        }

        private void SaleWithSettlement_Click(object sender, RoutedEventArgs e)
        {
            if (invoice == null) return;
            if (invoice.Options.Kind != "sale")
            {
                UiNotice.Show("جریان فروش با صافی فقط برای فاکتور فروش فعال است.", "فروش با صافی");
                return;
            }
            bool isDraft = invoice.Status == "پیش‌نویس";
            if (isDraft)
            {
                if (!CanEditInvoice()) return;
                if (!UserSecurityService.HasPermission(AppPermission.EditWeighbridgeLedger))
                {
                    UiNotice.Show("مجوز تغییر دفتر باسکول برای آغاز فروش با صافی لازم است.", "دسترسی محدود");
                    return;
                }
                SaleModeChoice.SelectedIndex = 2;
                if (!TryApplySaleSettlementFields() || !TrySaveDraft(showSuccessNotice: false)) return;
            }
            else if (invoice.Options.SaleMode != "settlement")
            {
                UiNotice.Show("فاکتور صادرشده قابل تبدیل به فروش با صافی نیست؛ فاکتور فروش تازه باز کنید.", "فروش با صافی");
                return;
            }
            else if (!UserSecurityService.HasPermission(AppPermission.EditWeighbridgeLedger))
            {
                UiNotice.Show("این حساب اجازهٔ بازبینی یا تغییر صافی ردیف باسکول را ندارد.", "دسترسی محدود");
                return;
            }

            InvoiceLine linkedLine = invoice.Lines.FirstOrDefault(line => !string.IsNullOrWhiteSpace(line.WeighbridgeRecordId));
            if (linkedLine == null)
            {
                if (!isDraft)
                {
                    ArchiveStatus.Text = "فاکتور صادرشده پیوند باسکول ندارد؛ پس از صدور، ردیف جدید به آن پیوند نمی‌خورد.";
                    return;
                }
                ArchiveStatus.Text = "روش فروش با صافی فعال و پیش‌نویس ذخیره شد؛ ابتدا ردیف باسکول فروش را به فاکتور پیوند دهید.";
                OpenInvoiceDataPicker_Click(this, new RoutedEventArgs());
                return;
            }
            if (invoice.Status == "پیش‌نویس" && (!TryApplySaleSettlementFields() || !TrySaveDraft(showSuccessNotice: false))) return;
            OpenWeighbridgeSettlementEditor(linkedLine.WeighbridgeRecordId);
        }

        private void InvoiceVehiclePlate_Changed(object sender, EventArgs e)
        {
            if (invoice == null || loadingInvoice || invoice.Options == null) return;
            try
            {
                string normalized = WeighbridgeColumnCatalog.NormalizeIranianVehiclePlate(InvoiceVehiclePlateControl?.Plate);
                invoice.Options.VehiclePlate = normalized;
                ApplyDriverForPlate(normalized);
            }
            catch (FormatException)
            {
                invoice.Options.VehiclePlate = InvoiceVehiclePlateControl?.Plate ?? "";
            }
        }

        private void ApplyDriverForPlate(string plate)
        {
            string normalized;
            try { normalized = WeighbridgeColumnCatalog.NormalizeIranianVehiclePlate(plate); }
            catch (FormatException) { return; }

            if (string.Equals(normalized, autoFilledDriverPlate, StringComparison.Ordinal) && !driverContactEdited) return;
            if (!string.Equals(normalized, autoFilledDriverPlate, StringComparison.Ordinal) &&
                !string.IsNullOrWhiteSpace(autoFilledDriverPlate) && !driverContactEdited)
            {
                SetDriverContactFields("", "");
                autoFilledDriverPlate = "";
            }
            if (normalized.Length == 0) return;
            if (!string.IsNullOrWhiteSpace(DriverNameBox?.Text) || !string.IsNullOrWhiteSpace(DriverPhoneBox?.Text)) return;

            VehicleDriverRecord driver = VehicleDriverService.Find(normalized);
            if (driver == null) return;
            SetDriverContactFields(driver.DriverName, driver.DriverPhone);
            autoFilledDriverPlate = normalized;
            driverContactEdited = false;
        }

        private void RestoreDriverContactForInvoice()
        {
            string plate;
            try { plate = WeighbridgeColumnCatalog.NormalizeIranianVehiclePlate(InvoiceVehiclePlateControl?.Plate); }
            catch (FormatException) { plate = ""; }
            autoFilledDriverPlate = string.IsNullOrWhiteSpace(DriverNameBox?.Text) && string.IsNullOrWhiteSpace(DriverPhoneBox?.Text)
                ? "" : plate;
            driverContactEdited = false;
            if (autoFilledDriverPlate.Length == 0 && plate.Length > 0) ApplyDriverForPlate(plate);
        }

        private void SetDriverContactFields(string name, string phone)
        {
            bool previous = syncingDriverContact;
            syncingDriverContact = true;
            try
            {
                string normalizedName = name ?? "";
                string normalizedPhone = phone ?? "";
                if (DriverNameBox != null) DriverNameBox.Text = normalizedName;
                if (DriverPhoneBox != null) DriverPhoneBox.Text = normalizedPhone;
                if (invoice?.Options != null)
                {
                    invoice.Options.DriverName = normalizedName.Trim();
                    invoice.Options.DriverPhone = normalizedPhone.Trim();
                }
            }
            finally { syncingDriverContact = previous; }
        }

        private void DriverContact_LostFocus(object sender, RoutedEventArgs e)
        {
            if (invoice?.Options == null || loadingInvoice || syncingDriverContact ||
                DriverNameBox?.IsReadOnly == true || DriverPhoneBox?.IsReadOnly == true) return;
            string name = (DriverNameBox?.Text ?? "").Trim();
            string phone = (DriverPhoneBox?.Text ?? "").Trim();
            if (name.Length == 0 && phone.Length == 0) return;
            ContactDirectoryRecord match = ContactDirectoryService.FindByPhoneOrName(name, phone);
            if (match == null) return;
            if (name.Length > 0 && !string.Equals(name, match.DisplayName, StringComparison.OrdinalIgnoreCase) &&
                !match.DisplayName.StartsWith(name + " ", StringComparison.OrdinalIgnoreCase)) return;
            if (name.Length > 0 && phone.Length > 0) return;
            SetDriverContactFields(name.Length == 0 ? match.DisplayName : name,
                phone.Length == 0 ? match.Phone : phone);
        }

        private void DriverName_Changed(object sender, TextChangedEventArgs e)
        {
            if (invoice?.Options == null || loadingInvoice || syncingDriverContact) return;
            invoice.Options.DriverName = DriverNameBox.Text.Trim();
            driverContactEdited = true;
        }

        private void InvoiceDestinationCity_Changed(object sender, TextChangedEventArgs e)
        {
            if (invoice != null && !loadingInvoice && invoice.Options != null)
                invoice.Options.DestinationCity = InvoiceDestinationCityBox.Text.Trim();
        }

        private void DriverPhone_Changed(object sender, TextChangedEventArgs e)
        {
            if (invoice?.Options == null || loadingInvoice || syncingDriverContact || syncingSaleSettlementInputs) return;
            invoice.Options.DriverPhone = DriverPhoneBox.Text.Trim();
            driverContactEdited = true;
        }

        private void SaleSettlementInputs_Changed(object sender, TextChangedEventArgs e)
        {
            if (invoice == null || syncingSaleSettlementInputs) return;
            if (ReferenceEquals(sender, SaleSettlementFreightBox))
            {
                if (LocalizedNumberParser.TryParseDecimal(SaleSettlementFreightBox.Text, out decimal freight) && freight >= 0m)
                    invoice.Options.Freight = freight;
            }
            else if (ReferenceEquals(sender, SaleSettlementOtherCostBox))
            {
                if (LocalizedNumberParser.TryParseDecimal(SaleSettlementOtherCostBox.Text, out decimal otherCost) && otherCost >= 0m)
                {
                    syncingSaleSettlementInputs = true;
                    try { ExtraCostBox.Text = SaleSettlementOtherCostBox.Text; }
                    finally { syncingSaleSettlementInputs = false; }
                    invoice.ExtraCost = otherCost;
                }
            }
            RefreshTotals();
        }

        private void SaleSettlementCommissionPercent_Changed(object sender, TextChangedEventArgs e)
        {
            if (invoice == null || syncingSaleSettlementInputs ||
                !LocalizedNumberParser.TryParseDecimal(SaleSettlementCommissionPercentBox.Text, out decimal percent)) return;
            if (percent < 0m || percent > 100m)
            {
                ArchiveStatus.Text = "درصد کمیسیون باید بین صفر تا صد باشد.";
                return;
            }
            invoice.Options.CommissionInputMode = "percent";
            invoice.Options.CommissionPercent = percent;
            invoice.Options.CommissionAmount = CalculatedSettlementCommissionAmount();
            SyncSaleSettlementFieldsFromInvoice();
            RefreshTotals();
        }

        private void SaleSettlementCommissionAmount_Changed(object sender, TextChangedEventArgs e)
        {
            if (invoice == null || syncingSaleSettlementInputs ||
                !LocalizedNumberParser.TryParseDecimal(SaleSettlementCommissionAmountBox.Text, out decimal amount)) return;
            if (amount < 0m)
            {
                ArchiveStatus.Text = "مبلغ کمیسیون نمی‌تواند منفی باشد.";
                return;
            }
            invoice.Options.CommissionInputMode = "amount";
            invoice.Options.CommissionAmount = amount;
            invoice.Options.CommissionPercent = invoice.Subtotal == 0m ? 0m : checked(amount * 100m / invoice.Subtotal);
            SyncSaleSettlementFieldsFromInvoice();
            RefreshTotals();
        }
    }
}
