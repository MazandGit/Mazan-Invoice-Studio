using System;
using System.Linq;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using MazandashtInvoiceStudio.Models;
using MazandashtInvoiceStudio.Services;

namespace MazandashtInvoiceStudio
{
    public partial class MainWindow
    {
        internal void RunWindowActionsSmoke()
        {
            NewInvoice();
            ShowInvoiceEditor();
            Pump();
            if (DraftHasChanges() || !CloseApplicationButton.IsVisible)
                throw new InvalidOperationException("The startup draft is dirty or the close button is hidden.");

            CustomerCombo.Text = "طرف‌حساب آزمون حذف";
            var keep = invoice.Lines.Single();
            keep.ProductName = "قلم باقی‌مانده";
            keep.GrossWeight = 10m;
            keep.Price = 100m;
            var remove = new InvoiceLine { ProductName = "قلم اشتباهی", GrossWeight = 10m, Price = 100m };
            invoice.Lines.Add(remove);
            LinesGrid.CurrentCell = new DataGridCellInfo(keep, LinesGrid.Columns[0]);
            LinesGrid.ScrollIntoView(remove);
            Pump();
            var row = (DataGridRow)LinesGrid.ItemContainerGenerator.ContainerFromItem(remove);
            if (row == null || !PrepareInvoiceRowMenu(row))
                throw new InvalidOperationException("The draft row has no removal menu.");

            var item = (MenuItem)row.ContextMenu.Items[0];
            ScheduleRemovalAnswer("خیر", "قلم اشتباهی");
            item.RaiseEvent(new RoutedEventArgs(MenuItem.ClickEvent));
            if (!invoice.Lines.Contains(remove)) throw new InvalidOperationException("Cancelling removed a line.");
            ScheduleRemovalAnswer("بله", "قلم اشتباهی");
            item.RaiseEvent(new RoutedEventArgs(MenuItem.ClickEvent));
            if (invoice.Lines.Single() != keep) throw new InvalidOperationException("The context menu removed the wrong line.");

            var payment = new Payment { Amount = 250m };
            decimal balanceWithoutPayment = invoice.Financial.Balance;
            invoice.Payments.Add(payment);
            PaymentsExpander.IsExpanded = true;
            PaymentsGrid.SelectedItem = payment;
            PaymentsGrid.CurrentCell = new DataGridCellInfo(payment, PaymentsGrid.Columns[0]);
            if (invoice.Financial.Balance != balanceWithoutPayment - payment.Amount)
                throw new InvalidOperationException("The payment fixture has the wrong starting balance.");
            ScheduleRemovalAnswer("بله", "۲۵۰");
            RemovePaymentButton.RaiseEvent(new RoutedEventArgs(ButtonBase.ClickEvent));
            if (invoice.Payments.Count != 0 || invoice.Financial.Balance != balanceWithoutPayment)
                throw new InvalidOperationException("Payment removal did not recalculate the draft balance.");

            if (!DraftHasChanges() || !SaveDraft(showSuccess: false) || DraftHasChanges() ||
                Database.LoadInvoiceByUid(invoice.Uid).Payments.Count != 0)
                throw new InvalidOperationException("Draft changes were not tracked or persisted correctly.");

            invoice.Status = "صادرشده";
            SetEditorState();
            RemoveInvoiceRow(keep);
            if (!invoice.Lines.Contains(keep) || RemovePaymentButton.IsEnabled || PrepareInvoiceRowMenu(row))
                throw new InvalidOperationException("An issued invoice exposed row removal.");

            NewInvoice();
            CloseApplicationButton.RaiseEvent(new RoutedEventArgs(ButtonBase.ClickEvent));
            if (IsVisible) throw new InvalidOperationException("The application close button did not close the clean window.");
        }

        private void ScheduleRemovalAnswer(string answer, string expectedText)
        {
            Dispatcher.BeginInvoke(new Action(() =>
            {
                if (!NoticeLayer.IsVisible || !NoticeText.Text.Contains(expectedText))
                    throw new InvalidOperationException("Removal did not identify the row in its confirmation.");
                var button = NoticeButtons.Children.OfType<Button>().Single(b => Equals(b.Content, answer));
                button.RaiseEvent(new RoutedEventArgs(ButtonBase.ClickEvent));
            }));
        }
    }
}
