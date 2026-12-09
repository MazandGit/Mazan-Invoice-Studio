using System;
using System.Windows;
using System.Windows.Controls;
using MazandashtInvoiceStudio.Core;
using MazandashtInvoiceStudio.Models;

namespace MazandashtInvoiceStudio
{
    public partial class MainWindow
    {
        private void InvoiceRowMenu_Opening(object sender, ContextMenuEventArgs e)
        {
            if (!e.Handled) e.Handled = !PrepareInvoiceRowMenu((DataGridRow)sender);
        }

        private bool PrepareInvoiceRowMenu(DataGridRow row)
        {
            if (invoice?.Status != "پیش‌نویس" ||
                (!(row.Item is InvoiceLine) && !(row.Item is Payment)))
                return false;
            var menu = row.ContextMenu;
            menu.Tag = row.Item;
            ((MenuItem)menu.Items[0]).Header = row.Item is Payment ? "حذف پرداخت / چک" : "حذف ردیف";
            return true;
        }

        private void InvoiceRowMenu_Remove(object sender, RoutedEventArgs e)
        {
            if (((MenuItem)sender).Parent is ContextMenu menu) RemoveInvoiceRow(menu.Tag);
        }

        private void RemoveLine_Click(object sender, RoutedEventArgs e) =>
            RemoveInvoiceRow(LinesGrid.CurrentItem ?? LinesGrid.SelectedItem);

        private void RemovePayment_Click(object sender, RoutedEventArgs e) =>
            RemoveInvoiceRow(PaymentsGrid.CurrentItem ?? PaymentsGrid.SelectedItem);

        private void RemoveInvoiceRow(object item)
        {
            if (item == null || !CanEditInvoice()) return;
            if (item is InvoiceLine line && invoice.Lines.Contains(line))
            {
                string product = string.IsNullOrWhiteSpace(line.ProductName) ? "ردیف انتخاب‌شده" : "ردیف «" + line.ProductName + "»";
                if (!ConfirmRemoval(product, "حذف ردیف") || !FinishEditForRemoval(LinesGrid, line)) return;

                if (invoice.Lines.Count == 1) invoice.Lines[0] = new InvoiceLine();
                else invoice.Lines.Remove(line);
                RefreshTotals();
            }
            else if (item is Payment payment && invoice.Payments.Contains(payment))
            {
                string description = payment.Method + " به مبلغ " + PersianText.Digits(Number(payment.Amount)) + " " + invoice.Options.Currency;
                if (!ConfirmRemoval(description, "حذف پرداخت / چک") ||
                    !FinishEditForRemoval(PaymentsGrid, payment)) return;
                invoice.Payments.Remove(payment); // PaymentsChanged refreshes the balance.
            }
        }

        private static bool ConfirmRemoval(string description, string title) =>
            UiNotice.Show(description + " حذف شود؟", title, MessageBoxButton.YesNo,
                MessageBoxImage.Question, MessageBoxResult.No) == MessageBoxResult.Yes;

        private bool FinishEditForRemoval(DataGrid grid, object item)
        {
            if (!ReferenceEquals(grid.CurrentItem, item)) return CommitGrid(grid);

            // An invalid value in the row being removed should not prevent its deletion.
            grid.CancelEdit(DataGridEditingUnit.Cell);
            grid.CancelEdit(DataGridEditingUnit.Row);
            return true;
        }
    }
}
