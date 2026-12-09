using System;
using System.ComponentModel;
using System.Linq;
using System.Runtime.InteropServices;
using System.Windows;
using System.Windows.Interop;

namespace MazandashtInvoiceStudio
{
    public partial class MainWindow
    {
        private object[] draftSnapshot;

        private void FitStartupWindow()
        {
            Rect workArea = SystemParameters.WorkArea;
            MinWidth = Math.Min(MinWidth, workArea.Width);
            MinHeight = Math.Min(MinHeight, workArea.Height);
            Width = Math.Max(MinWidth, Math.Min(Width, workArea.Width - 16));
            Height = Math.Max(MinHeight, Math.Min(Height, workArea.Height - 16));
        }

        private void FitRestoredWindow()
        {
            IntPtr handle = new WindowInteropHelper(this).Handle;
            if (handle == IntPtr.Zero || !GetWindowRect(handle, out NativeRect bounds)) return;
            IntPtr monitor = MonitorFromWindow(handle, 2); // MONITOR_DEFAULTTONEAREST
            var info = new MonitorInfo { Size = Marshal.SizeOf(typeof(MonitorInfo)) };
            if (!GetMonitorInfo(monitor, ref info)) return;

            var work = info.WorkArea;
            int width = Math.Min(bounds.Right - bounds.Left, work.Right - work.Left);
            int height = Math.Min(bounds.Bottom - bounds.Top, work.Bottom - work.Top);
            int left = Math.Max(work.Left, Math.Min(bounds.Left, work.Right - width));
            int top = Math.Max(work.Top, Math.Min(bounds.Top, work.Bottom - height));
            if (left == bounds.Left && top == bounds.Top && width == bounds.Right - bounds.Left &&
                height == bounds.Bottom - bounds.Top) return;

            // Both rectangles are in the same native coordinate space, including on mixed-DPI displays.
            SetWindowPos(handle, IntPtr.Zero, left, top, width, height, 0x0014); // NOZORDER | NOACTIVATE
        }

        [StructLayout(LayoutKind.Sequential)]
        private struct NativeRect
        {
            public int Left, Top, Right, Bottom;
        }

        [StructLayout(LayoutKind.Sequential)]
        private struct MonitorInfo
        {
            public int Size;
            public NativeRect MonitorArea, WorkArea;
            public int Flags;
        }

        [DllImport("user32.dll")]
        private static extern bool GetWindowRect(IntPtr window, out NativeRect bounds);

        [DllImport("user32.dll")]
        private static extern IntPtr MonitorFromWindow(IntPtr window, uint flags);

        [DllImport("user32.dll", CharSet = CharSet.Auto)]
        private static extern bool GetMonitorInfo(IntPtr monitor, ref MonitorInfo info);

        [DllImport("user32.dll")]
        private static extern bool SetWindowPos(IntPtr window, IntPtr insertAfter, int x, int y, int width, int height, uint flags);

        private void CloseApplication_Click(object sender, RoutedEventArgs e) => Close();

        protected override void OnClosing(CancelEventArgs e)
        {
            base.OnClosing(e);
            if (e.Cancel || NoticeLayer == null) return;
            if (NoticeLayer.IsVisible)
            {
                e.Cancel = true;
                return;
            }
            if (invoice?.Status != "پیش‌نویس" || !DraftHasChanges()) return;

            e.Cancel = true;
            var choice = MessageBox.Show(this,
                "پیش‌نویس تغییرات ذخیره‌نشده دارد. پیش از خروج ذخیره شود؟\n\nبله: ذخیره و خروج\nخیر: خروج بدون ذخیره\nانصراف: ادامهٔ کار",
                "بستن برنامه", MessageBoxButton.YesNoCancel, MessageBoxImage.Question,
                MessageBoxResult.Cancel, MessageBoxOptions.RightAlign | MessageBoxOptions.RtlReading);
            if (choice == MessageBoxResult.No) e.Cancel = false;
            if (choice == MessageBoxResult.Yes)
            {
                ShowInvoiceEditor();
                e.Cancel = !SaveDraft(showSuccess: false);
            }
        }

        private bool DraftHasChanges() =>
            !CommitGrid(LinesGrid) || !CommitGrid(PaymentsGrid) ||
            draftSnapshot == null || !draftSnapshot.SequenceEqual(CaptureDraft());

        private void RememberDraft() => draftSnapshot = invoice.Status == "پیش‌نویس" ? CaptureDraft() : null;

        private object[] CaptureDraft()
        {
            var fields = new object[]
            {
                invoice.Uid, IssueDateBox.Text, CustomerCombo.SelectedItem is Models.Customer party ? party.Id : 0,
                CustomerCombo.Text, DiscountBox.Text, ExtraCostBox.Text, TaxRateBox.Text, NotesBox.Text,
                RoundingCombo.SelectedIndex, RoundingDirectionCombo.SelectedIndex, invoice.Options.ToJson(),
                invoice.Lines.Count, invoice.Payments.Count
            };
            return fields.Concat(invoice.Lines.SelectMany(line => new object[]
            {
                line.CargoId, line.BasketId, line.ProductName, line.BasketName, line.BasketCount,
                line.GrossWeight, line.TarePerBasket, line.LossPercent, line.AbsoluteLossKg, line.Price
            })).Concat(invoice.Payments.SelectMany(payment => new object[]
            {
                payment.Method, payment.Amount, payment.PaymentDate, payment.DueDate, payment.Bank,
                payment.TrackingCode, payment.ChequeNumber, payment.Notes, payment.ConfirmationState
            })).ToArray();
        }
    }
}
