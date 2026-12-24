using System;
using System.Linq;
using System.Windows;
using System.Windows.Controls;
using MazandashtInvoiceStudio.Models;
using MazandashtInvoiceStudio.Services;

namespace MazandashtInvoiceStudio
{
    public partial class MainWindow
    {
        private bool updatingPaymentTemplatePreference;

        private void LoadPaymentTemplatePreference()
        {
            if (invoice == null || AutoApplyPaymentsCheck == null) return;
            updatingPaymentTemplatePreference = true;
            try
            {
                bool enabled = bool.TryParse(Database.GetSetting(
                    PaymentTemplateService.AutoApplySettingKey(invoice.Options.Kind, invoice.Options.Currency), "False"), out bool value) && value;
                AutoApplyPaymentsCheck.IsChecked = enabled;
            }
            finally { updatingPaymentTemplatePreference = false; }
            UpdatePaymentTemplateControls();
        }

        private void UpdatePaymentTemplateControls()
        {
            if (SavePaymentTemplateButton == null || ApplyPaymentTemplateButton == null || DeletePaymentButton == null) return;
            bool editable = invoice != null && invoice.Status == "پیش‌نویس" &&
                UserSecurityService.HasPermission(AppPermission.EditInvoices);
            bool canManagePayments = UserSecurityService.HasPermission(AppPermission.ManagePayments);
            bool hasTemplate = invoice != null && PaymentTemplateService.HasTemplate(invoice.Options.Kind, invoice.Options.Currency);
            SavePaymentTemplateButton.IsEnabled = editable && canManagePayments && invoice.Payments.Count > 0;
            ApplyPaymentTemplateButton.IsEnabled = editable && canManagePayments && hasTemplate;
            DeletePaymentButton.IsEnabled = editable && canManagePayments && PaymentsGrid.SelectedItem is Payment;
            AutoApplyPaymentsCheck.IsEnabled = canManagePayments;
        }

        private void PaymentsGrid_SelectionChanged(object sender, SelectionChangedEventArgs e) => UpdatePaymentTemplateControls();

        private void AutoApplyPayments_Changed(object sender, RoutedEventArgs e)
        {
            if (updatingPaymentTemplatePreference || invoice == null || !IsLoaded) return;
            if (!UserSecurityService.HasPermission(AppPermission.ManagePayments))
            {
                LoadPaymentTemplatePreference();
                return;
            }
            try
            {
                Database.SetSetting(PaymentTemplateService.AutoApplySettingKey(invoice.Options.Kind, invoice.Options.Currency),
                    (AutoApplyPaymentsCheck.IsChecked == true).ToString());
                ArchiveStatus.Text = AutoApplyPaymentsCheck.IsChecked == true
                    ? "الگوی هم‌نوع و هم‌واحد پول، به‌صورت ردیف‌های در انتظار به پیش‌نویس‌های جدید افزوده می‌شود؛ مبلغ یا ماندهٔ فاکتور قبلی منتقل نمی‌شود."
                    : "افزودن خودکار الگوی پرداخت به پیش‌نویس‌های جدید خاموش شد.";
            }
            catch (Exception ex)
            {
                UiNotice.Show("تنظیم الگوی پرداخت ذخیره نشد: " + ex.Message, "تنظیمات پرداخت");
                LoadPaymentTemplatePreference();
            }
        }

        private void SavePaymentTemplate_Click(object sender, RoutedEventArgs e)
        {
            if (!CanEditInvoice()) return;
            if (!UserSecurityService.HasPermission(AppPermission.ManagePayments))
            {
                UiNotice.Show("مجوز مدیریت پرداخت‌ها برای ذخیرهٔ الگوی پرداخت لازم است.", "عدم دسترسی");
                return;
            }
            if (!CommitGrid(PaymentsGrid)) return;
            if (!TryReadIssueDate(out DateTime invoiceDate)) return;
            if (invoice.Payments.Count == 0)
            {
                UiNotice.Show("برای ذخیرهٔ الگو، ابتدا دست‌کم یک ردیف پرداخت اضافه کنید.", "الگوی پرداخت");
                return;
            }
            bool replacing = PaymentTemplateService.HasTemplate(invoice.Options.Kind, invoice.Options.Currency);
            if (replacing && UiNotice.Show("الگوی پرداخت همین نوع فاکتور و واحد پول جایگزین شود؟ تاریخ واقعی، شمارهٔ چک، کد پیگیری و تصویر رسید ذخیره نمی‌شوند.",
                    "جایگزینی الگو", MessageBoxButton.YesNo, MessageBoxImage.Question) != MessageBoxResult.Yes) return;
            try
            {
                foreach (Payment payment in invoice.Payments) payment.Validate();
                invoice.IssueDate = invoiceDate;
                PaymentTemplateService.Save(invoice.Payments, invoiceDate, invoice.Options.Kind, invoice.Options.Currency);
                UpdatePaymentTemplateControls();
                ArchiveStatus.Text = "الگوی برنامهٔ پرداخت برای فاکتورهای آینده ذخیره شد؛ پرداخت یا ماندهٔ این فاکتور منتقل نمی‌شود.";
            }
            catch (Exception ex) { UiNotice.Show(ex.Message, "ذخیرهٔ الگو ناموفق بود", MessageBoxButton.OK, MessageBoxImage.Warning); }
        }

        private void ApplyPaymentTemplate_Click(object sender, RoutedEventArgs e)
        {
            if (!CanEditInvoice()) return;
            if (!UserSecurityService.HasPermission(AppPermission.ManagePayments))
            {
                UiNotice.Show("مجوز مدیریت پرداخت‌ها برای افزودن ردیف‌های الگو لازم است.", "عدم دسترسی");
                return;
            }
            if (!CommitGrid(PaymentsGrid)) return;
            if (!PaymentTemplateService.HasTemplate(invoice.Options.Kind, invoice.Options.Currency))
            {
                UiNotice.Show("برای این نوع فاکتور و واحد پول هنوز الگویی ذخیره نشده است.", "الگوی پرداخت");
                return;
            }
            bool automatic = ReferenceEquals(sender, null);
            if (!automatic && UiNotice.Show("ردیف‌های الگو به همین پیش‌نویس افزوده می‌شوند و همگی در انتظار تأیید خواهند بود؛ مبلغ پرداخت‌شده یا ماندهٔ فاکتور دیگری منتقل نمی‌شود. اجرای دوباره، ردیف‌های تکراری می‌سازد. ادامه می‌دهید؟",
                    "افزودن الگوی پرداخت", MessageBoxButton.YesNo, MessageBoxImage.Question) != MessageBoxResult.Yes) return;
            try
            {
                AddPaymentTemplateRows();
                if (!automatic) ArchiveStatus.Text = "ردیف‌های الگو افزوده شدند؛ همه تا ثبت پرداخت یا وصول واقعی در انتظار تعیین‌تکلیف‌اند.";
            }
            catch (Exception ex) { UiNotice.Show(ex.Message, "افزودن الگو ناموفق بود", MessageBoxButton.OK, MessageBoxImage.Warning); }
        }

        private void AddPaymentTemplateRows()
        {
            if (invoice == null || invoice.Status != "پیش‌نویس" ||
                !UserSecurityService.HasPermission(AppPermission.EditInvoices) ||
                !UserSecurityService.HasPermission(AppPermission.ManagePayments)) return;
            var rows = PaymentTemplateService.CreatePayments(invoice.IssueDate, invoice.Options.Kind, invoice.Options.Currency);
            if (rows.Count == 0) return;
            foreach (Payment payment in rows) invoice.Payments.Add(payment);
            PaymentsExpander.IsExpanded = true;
            PaymentsGrid.SelectedItem = rows.Last();
            if (InvoiceScroll.Visibility == Visibility.Visible) PaymentsGrid.ScrollIntoView(rows.Last());
            RefreshTotals();
            UpdatePaymentTemplateControls();
        }

        private void DeletePayment_Click(object sender, RoutedEventArgs e)
        {
            if (!CanEditInvoice()) return;
            if (!UserSecurityService.HasPermission(AppPermission.ManagePayments))
            {
                UiNotice.Show("مجوز مدیریت پرداخت‌ها برای حذف ردیف لازم است.", "عدم دسترسی");
                return;
            }
            if (!CommitGrid(PaymentsGrid)) return;
            var selected = PaymentsGrid.SelectedItem as Payment;
            if (selected == null)
            {
                ArchiveStatus.Text = "برای حذف، یک ردیف پرداخت را انتخاب کنید.";
                return;
            }
            string attachmentWarning = selected.HasReceiptEvidence ? " تصویر رسید پیوست‌شده نیز پس از ذخیرهٔ فاکتور حذف خواهد شد." : "";
            if (UiNotice.Show("ردیف «" + selected.Method + "» به مبلغ " + InvoiceDocument.Money(invoice, selected.Amount) +
                    " " + invoice.Options.Currency + " حذف شود؟" + attachmentWarning,
                    "حذف ردیف پرداخت", MessageBoxButton.YesNo, MessageBoxImage.Warning) != MessageBoxResult.Yes) return;
            invoice.Payments.Remove(selected);
            UpdatePaymentTemplateControls();
        }
    }
}
