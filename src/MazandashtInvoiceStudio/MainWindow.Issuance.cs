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
            bool edit=invoice.Status=="پیش‌نویس";InvoiceControls.IsEnabled=edit;TotalsAdjustments.IsEnabled=edit;InvoiceKindTabs.IsEnabled=edit;SaveDraftButton.IsEnabled=edit;AddPaymentButton.IsEnabled=edit;ProductCombo.IsEnabled=edit;LinesGrid.IsReadOnly=!edit;PaymentsGrid.IsReadOnly=!edit;CustomerCombo.IsEnabled=edit;KindCombo.IsEnabled=edit;CurrencyButton.IsEnabled=edit;FinanceInvoiceButton.IsEnabled=edit;IssueDateBox.IsReadOnly=!edit;NotesBox.IsReadOnly=!edit;IssuePrintButton.IsEnabled=edit;PrintButton.IsEnabled=!edit;PrintManagementButton.IsEnabled=!edit;PreviewManagementButton.IsEnabled=!edit;
            UpdatePaymentTemplateControls();
            UpdateBankAllocationButtons();
        }
        private void IssueOnly_Click(object sender,RoutedEventArgs e)
        {
            if(!ValidateInvoice())return;
            try
            {
                invoice.Status="صادرشده";Database.SaveInvoice(invoice);LoadInvoiceBankTransactions();StatusText.Text=invoice.Status;SetEditorState();RefreshTotals();
                try{ExcelArchive.Upsert(invoice);ArchiveStatus.Text="فاکتور ثبت و صادر شد؛ چاپ از دکمه چاپ فاکتور انجام می‌شود.";}
                catch(Exception ex){ArchiveStatus.Text="فاکتور در پایگاه داده ثبت شد؛ آرشیو Excel نیازمند همگام‌سازی است: "+ex.Message;}
            }catch(Exception ex){invoice.Status="پیش‌نویس";SetEditorState();UiNotice.Show(ex.Message,"صدور انجام نشد");}
        }
        private void PrintCurrent_Click(object sender,RoutedEventArgs e)
        {
            if(invoice.Status=="پیش‌نویس"){ArchiveStatus.Text="ابتدا فاکتور را ثبت و صادر کنید.";return;}
            try
            {
                Invoice saved=Database.LoadInvoiceByUid(invoice.Uid);if(saved==null)throw new InvalidOperationException("سند ثبت‌شده پیدا نشد.");
                var document=InvoiceDocument.Printable(saved);var dialog=new PrintDialog();PrintLayout.Configure(dialog);if(dialog.ShowDialog()!=true)return;
                document=InvoiceDocument.Printable(saved);
                PrintLayout.Validate(dialog,document);
                if(dialog.PrintableAreaWidth<document.PageWidth-document.PagePadding.Left-document.PagePadding.Right || dialog.PrintableAreaHeight<document.PageHeight-document.PagePadding.Top-document.PagePadding.Bottom)throw new InvalidOperationException("اندازه کاغذ و فضای قابل چاپ چاپگر را بررسی کنید.");
                dialog.PrintDocument(((IDocumentPaginatorSource)document).DocumentPaginator,"Invoice "+saved.InvoiceNumber);saved.Status="ارسال‌شده برای چاپ";Database.SaveInvoice(saved);invoice=saved;LoadDraft(saved);try{ExcelArchive.Upsert(saved);}catch(Exception ex){ArchiveStatus.Text="چاپ ارسال شد؛ آرشیو Excel: "+ex.Message;}StatusText.Text=saved.Status;
            }catch(Exception ex){UiNotice.Show(ex.Message,"چاپ انجام نشد");}
        }
    }
}
