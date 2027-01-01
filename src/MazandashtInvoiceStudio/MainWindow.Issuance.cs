using System;
using System.Linq;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Documents;
using MazandashtInvoiceStudio.Models;
using MazandashtInvoiceStudio.Services;
namespace MazandashtInvoiceStudio
{
    public partial class MainWindow
    {
        private bool CanEditInvoice()
        {
            if (invoice == null) return false;
            bool canEdit = UserSecurityService.HasPermission(AppPermission.EditInvoices) &&
                (invoice.Status == "پیش‌نویس" || UserSecurityService.HasPermission(AppPermission.EditIssuedInvoices));
            if (canEdit) return true;
            ArchiveStatus.Text = !UserSecurityService.HasPermission(AppPermission.EditInvoices)
                ? "این حساب مجوز ویرایش فاکتور ندارد."
                : "ویرایش فاکتور صادرشده برای این حساب مجاز نیست؛ برای تغییر، مجوز صریح مدیر لازم است.";
            return false;
        }

        private void SetEditorState()
        {
            if (invoice == null) return;
            bool isDraft = invoice.Status == "پیش‌نویس";
            bool canEdit = UserSecurityService.HasPermission(AppPermission.EditInvoices) &&
                (isDraft || UserSecurityService.HasPermission(AppPermission.EditIssuedInvoices));
            bool canManagePayments = UserSecurityService.HasPermission(AppPermission.ManagePayments);
            bool canViewInvoices = UserSecurityService.HasPermission(AppPermission.ViewInvoices);
            bool canEditWeighbridge = isDraft && canEdit &&
                UserSecurityService.HasPermission(AppPermission.EditWeighbridgeLedger);
            bool hasLinkedWeighbridgeLine = invoice.Lines != null &&
                invoice.Lines.Any(line => !string.IsNullOrWhiteSpace(line.WeighbridgeRecordId));
            bool canIssue = isDraft && canEdit && UserSecurityService.HasPermission(AppPermission.IssueInvoices);
            bool canReturnToDraft = !isDraft && string.Equals(invoice.Status, "صادرشده", StringComparison.Ordinal) &&
                UserSecurityService.HasPermission(AppPermission.EditInvoices) &&
                UserSecurityService.HasPermission(AppPermission.EditIssuedInvoices);
            if (!canEdit && InvoiceControls?.Visibility == Visibility.Visible)
                CloseInvoiceTools_Click(this, new RoutedEventArgs());

            InvoiceToolsToggleButton.IsEnabled = canEdit;
            InvoiceToolsMenuItem.IsEnabled = canEdit;
            InvoiceVehiclePlateControl.IsReadOnly = !canEdit;
            if (InvoiceVehicleDriverPanel != null) InvoiceVehicleDriverPanel.IsEnabled = canEdit && invoice.Options.Kind == "sale";
            InvoiceDestinationCityBox.IsReadOnly = !canEdit;
            OpenInvoiceDataPickerButton.IsEnabled = canEdit && isDraft;
            QuickInvoiceWeighbridgeRowButton.IsEnabled = canEditWeighbridge;
            UnlinkInvoiceWeighbridgeRowButton.IsEnabled = canEditWeighbridge;
            InvoiceControls.IsEnabled = canEdit;
            TotalsAdjustments.IsEnabled = canEdit;
            InvoiceKindTabs.IsEnabled = canEdit && isDraft;
            SaveDraftButton.IsEnabled = canEdit;
            SaveDraftButton.ToolTip = isDraft ? "ذخیرهٔ پیش‌نویس · Ctrl+S" : "ذخیرهٔ تغییرات مجاز فاکتور صادرشده · Ctrl+S";
            System.Windows.Automation.AutomationProperties.SetName(SaveDraftButton,
                isDraft ? "ذخیره پیش‌نویس" : "ذخیره تغییرات فاکتور صادرشده");
            SaveInvoiceMenuItem.Header = isDraft ? "ذخیره پیش‌نویس" : "ذخیره تغییرات فاکتور صادرشده";
            SaveInvoiceMenuItem.IsEnabled = canEdit;
            DeleteInvoiceButton.IsEnabled = isDraft && canEdit && UserSecurityService.HasPermission(AppPermission.DeleteDrafts);
            DeleteInvoiceMenuItem.IsEnabled = DeleteInvoiceButton.IsEnabled;
            ReturnInvoiceToDraftButton.IsEnabled = canReturnToDraft;
            ReturnInvoiceToDraftMenuItem.IsEnabled = canReturnToDraft;
            IssueInvoiceMenuItem.IsEnabled = canIssue;
            AddInvoiceLineMenuItem.IsEnabled = canEdit;
            AddInvoicePaymentMenuItem.IsEnabled = canEdit && canManagePayments;
            bool canUseSettlement = canManagePayments && UserSecurityService.HasPermission(AppPermission.ViewInvoices) &&
                (!isDraft || canEdit);
            SettleInvoiceMenuItem.IsEnabled = canUseSettlement;
            SettleInvoiceButton.IsEnabled = canUseSettlement;
            RefreshInvoiceButton.IsEnabled = true;
            InvoiceMessageButton.IsEnabled = canViewInvoices;
            InvoiceMessageMenuItem.IsEnabled = canViewInvoices;
            InvoiceMessageButton.ToolTip = isDraft
                ? "ارسال یا آماده‌سازی خلاصهٔ پیش‌نویس؛ متن و گیرنده را بازبینی کنید"
                : "ارسال خلاصهٔ فاکتور ثبت‌شده با SMS، پیام‌رسان یا ایمیل";
            AddPaymentButton.IsEnabled = canEdit && canManagePayments;
            ProductCombo.IsEnabled = canEdit;
            LinesGrid.IsReadOnly = !canEdit;
            PaymentsGrid.IsReadOnly = !canEdit || !canManagePayments;
            CustomerCombo.IsEnabled = canEdit;
            KindCombo.IsEnabled = canEdit && isDraft;
            CurrencyButton.IsEnabled = canEdit;
            FinanceInvoiceButton.IsEnabled = canEdit;
            SaleModeChoice.IsEnabled = canEdit && isDraft;
            IssueDateBox.IsReadOnly = !canEdit;
            NotesBox.IsReadOnly = !canEdit;
            DriverNameBox.IsReadOnly = !canEdit;
            DriverPhoneBox.IsReadOnly = !canEdit;
            SaleSettlementFreightBox.IsReadOnly = !canEdit;
            SaleSettlementCommissionPercentBox.IsReadOnly = !canEdit;
            SaleSettlementCommissionAmountBox.IsReadOnly = !canEdit;
            SaleSettlementOtherCostBox.IsReadOnly = !canEdit;
            SaleNetAmountBox.IsReadOnly = !canEdit || !isDraft;
            SaleWithSettlementButton.IsEnabled = invoice.Options.Kind == "sale" &&
                (isDraft
                    ? canEdit && UserSecurityService.HasPermission(AppPermission.EditWeighbridgeLedger)
                    : invoice.Options.SaleMode == "settlement" && hasLinkedWeighbridgeLine &&
                      UserSecurityService.HasPermission(AppPermission.EditWeighbridgeLedger));
            SendToFreightSellerButton.IsEnabled = invoice.Options.Kind == "sale" && canViewInvoices;
            SendToFreightSellerButton.ToolTip = isDraft
                ? "پیش‌نمایش و ارسال خلاصهٔ بارِ پیش‌نویس همراه پلاک خودرو و شمارهٔ راننده به شمارهٔ طرف حساب؛ پیش از ارسال تأیید می‌گیرد"
                : "خلاصهٔ وزن، پلاک خودرو و شمارهٔ رانندهٔ فاکتور ثبت‌شده را به شمارهٔ طرف حساب آماده یا ارسال می‌کند";
            IssuePrintButton.IsEnabled = canIssue;
            PrintButton.IsEnabled = !isDraft && UserSecurityService.HasPermission(AppPermission.ViewInvoices);
            PrintManagementButton.IsEnabled = !isDraft && UserSecurityService.HasPermission(AppPermission.ViewInvoices);
            PreviewManagementButton.IsEnabled = !isDraft && UserSecurityService.HasPermission(AppPermission.ViewInvoices);
            UpdatePaymentTemplateControls();
            UpdateBankAllocationButtons();
        }
        private void IssueOnly_Click(object sender,RoutedEventArgs e)
        {
            if (invoice == null || invoice.Status != "پیش‌نویس")
            {
                ArchiveStatus.Text = "فقط پیش‌نویس فعال را می‌توان صادر کرد؛ سند صادرشده با این دکمه دوباره صادر نمی‌شود.";
                return;
            }
            if (!UserSecurityService.HasPermission(AppPermission.EditInvoices) || !UserSecurityService.HasPermission(AppPermission.IssueInvoices))
            {
                UiNotice.Show("این حساب مجوز ویرایش و صدور فاکتور را ندارد.", "دسترسی محدود");
                return;
            }
            App.SetSmokeProgress("UI smoke: invoice issue: validation starting");
            if(!ValidateInvoice())
            {
                App.SetSmokeProgress("UI smoke: invoice issue: validation returned false; notice="+
                    (NoticeLayer.Visibility==Visibility.Visible?NoticeText.Text:"none"));
                return;
            }
            App.SetSmokeProgress("UI smoke: invoice issue: validation passed");
            if(invoice.Options.Kind=="sale" && !invoice.ManualNetAmount.HasValue)
            {
                UiNotice.Show("برای صدور هر فاکتور فروش، مبلغ خالص مستقل را ثبت کنید. این مبلغ به‌عنوان Snapshot صورت‌حساب ذخیره می‌شود و از جمع ردیف‌ها یا تحلیل باسکول به دست نمی‌آید.","مبلغ خالص فروش لازم است");
                SaleNetAmountBox.Focus();
                return;
            }
            if(invoice.Options.Kind=="sale" && !TrySaveDraft(showSuccessNotice:false))return;
            // Weighbridge settlement analysis is optional, report-only context; it must never gate invoice issuance.
            try
            {
                invoice.Status="صادرشده";
                App.SetSmokeProgress("UI smoke: invoice issue: database save starting");
                Database.SaveInvoice(invoice);
                App.SetSmokeProgress("UI smoke: invoice issue: database save complete");
                LoadInvoiceWeighbridgeRows();
                LoadInvoiceBankTransactions();
                App.SetSmokeProgress("UI smoke: invoice issue: bank transaction reload complete");
                StatusText.Text=invoice.Status;SetEditorState();RefreshTotals();
                App.SetSmokeProgress("UI smoke: invoice issue: editor refresh complete");
                try{ExcelArchive.Upsert(invoice);ArchiveStatus.Text="فاکتور ثبت و صادر شد؛ چاپ از دکمه چاپ فاکتور انجام می‌شود.";}
                catch(Exception ex){ArchiveStatus.Text="فاکتور در پایگاه داده ثبت شد؛ آرشیو Excel نیازمند همگام‌سازی است: "+ex.Message;}
            }catch(Exception ex)
            {
                App.SetSmokeProgress("UI smoke: invoice issue: save failed: "+ex.GetType().Name+": "+ex.Message);
                invoice.Status="پیش‌نویس";SetEditorState();UiNotice.Show(ex.Message,"صدور انجام نشد");
            }
        }
        private void PrintCurrent_Click(object sender,RoutedEventArgs e)
        {
            if(invoice==null)return;
            if(invoice.Status=="پیش‌نویس"){ArchiveStatus.Text="ابتدا فاکتور را ثبت و صادر کنید.";return;}
            try
            {
                Invoice saved=Database.LoadInvoiceByUid(invoice.Uid);
                if(saved==null)throw new InvalidOperationException("سند ثبت‌شده پیدا نشد.");
                ShowInvoicePreview(saved,InvoiceDocument.Printable(saved),true);
            }
            catch(Exception ex){UiNotice.Show(ex.Message,"پیش‌نمایش چاپ");}
        }
    }
}
