using System;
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
        {if(invoice!=null && invoice.Status=="پیش‌نویس")return true;ArchiveStatus.Text="سند صادرشده فقط برای مشاهده و چاپ است؛ فاکتور جدید ایجاد کنید.";return false;}
        private void SetEditorState()
        {
            bool edit=invoice.Status=="پیش‌نویس";if(!edit && InvoiceToolsPopup?.IsOpen==true)CloseInvoiceTools_Click(this,new RoutedEventArgs());InvoiceToolsToggleButton.IsEnabled=edit;InvoiceToolsMenuItem.IsEnabled=edit;InvoiceControls.IsEnabled=edit;TotalsAdjustments.IsEnabled=edit;InvoiceKindTabs.IsEnabled=edit;SaveDraftButton.IsEnabled=edit;DeleteInvoiceButton.IsEnabled=edit;RefreshInvoiceButton.IsEnabled=true;AddPaymentButton.IsEnabled=edit;ProductCombo.IsEnabled=edit;LinesGrid.IsReadOnly=!edit;PaymentsGrid.IsReadOnly=!edit;CustomerCombo.IsEnabled=edit;KindCombo.IsEnabled=edit;CurrencyButton.IsEnabled=edit;FinanceInvoiceButton.IsEnabled=edit;IssueDateBox.IsReadOnly=!edit;NotesBox.IsReadOnly=!edit;DriverPhoneBox.IsReadOnly=!edit;SaleSettlementFreightBox.IsReadOnly=!edit;SaleSettlementCommissionPercentBox.IsReadOnly=!edit;SaleSettlementCommissionAmountBox.IsReadOnly=!edit;SaleSettlementOtherCostBox.IsReadOnly=!edit;SaleNetAmountBox.IsReadOnly=!edit;SaleWithSettlementButton.IsEnabled=invoice.Options.Kind=="sale" && (edit || invoice.Options.SaleMode=="settlement");SendToFreightSellerButton.IsEnabled=invoice.Options.Kind=="sale" && !edit;IssuePrintButton.IsEnabled=edit;PrintButton.IsEnabled=!edit;PrintManagementButton.IsEnabled=!edit;PreviewManagementButton.IsEnabled=!edit;
            UpdatePaymentTemplateControls();
            UpdateBankAllocationButtons();
        }
        private void IssueOnly_Click(object sender,RoutedEventArgs e)
        {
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
