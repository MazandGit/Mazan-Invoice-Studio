using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Windows;
using System.Windows.Controls;
using MazandashtInvoiceStudio.Core;
using MazandashtInvoiceStudio.Models;
using MazandashtInvoiceStudio.Services;

namespace MazandashtInvoiceStudio
{
    public partial class EmployeeWorkLedgerView : WorkspaceView
    {
        private sealed class EmployeeChoice
        {
            internal EmployeeChoice(EmployeeRecord employee) { Employee = employee; }
            internal EmployeeRecord Employee { get; }
            public string Label => Employee.EmployeeCode + " · " + Employee.FullName + (Employee.IsActive ? "" : " · غیرفعال");
        }

        private readonly bool canEdit;
        private readonly bool canManageGroups;
        private List<EmployeeChoice> employees = new List<EmployeeChoice>();
        private List<EmployeeWorkGroup> groups = new List<EmployeeWorkGroup>();
        private string periodKey;
        private EmployeeWorkGroup selectedGroup;
        private EmployeeWorkEntry selectedEntry;
        private EmployeeLedgerPayment selectedPayment;
        private bool loading;

        public EmployeeWorkLedgerView()
        {
            UserSecurityService.Demand(AppPermission.ViewEmployeeLedger);
            InitializeComponent();
            canEdit = UserSecurityService.HasPermission(AppPermission.EditEmployeeLedger);
            canManageGroups = UserSecurityService.HasPermission(AppPermission.ManageEmployees);
            EmployeeWorkLedgerReadOnlyHint.Visibility = canEdit && canManageGroups ? Visibility.Collapsed : Visibility.Visible;
            EmployeeWorkLedgerReadOnlyHint.Text = !canEdit && !canManageGroups
                ? "این حساب فقط‌خواندنی است؛ ثبت و ویرایش گروه، کارکرد و پرداخت در دسترس نیست."
                : !canManageGroups
                    ? "این حساب می‌تواند کارکرد و پرداخت را ثبت کند؛ مدیریت گروه و نرخ‌ها به مجوز «مدیریت کارکنان» نیاز دارد."
                    : "این حساب می‌تواند گروه و نرخ‌ها را مدیریت کند؛ ثبت و ویرایش کارکرد و پرداخت به مجوز دفتر کارکرد نیاز دارد.";
            EmployeeLedgerGroupEditor.IsEnabled = canManageGroups;
            EmployeeLedgerEntryEditor.IsEnabled = canEdit;
            EmployeeLedgerPaymentEditor.IsEnabled = canEdit;

            periodKey = EmployeeWorkLedgerService.PeriodKey(DateTime.Today);
            EmployeeWorkPeriodBox.Text = PersianText.Digits(JalaliDate.Format(EmployeeWorkLedgerService.FirstDayOfJalaliMonth(periodKey)));
            EmployeeWorkPeriodLabel.Text = EmployeeWorkLedgerService.PeriodLabel(periodKey);
            ReloadCurrentPeriod(true);
        }

        private void RefreshPeriod_Click(object sender, RoutedEventArgs e)
        {
            try
            {
                string requestedPeriod = ReadPeriodKey();
                periodKey = requestedPeriod;
                EmployeeWorkPeriodBox.Text = PersianText.Digits(JalaliDate.Format(EmployeeWorkLedgerService.FirstDayOfJalaliMonth(periodKey)));
                EmployeeWorkPeriodLabel.Text = EmployeeWorkLedgerService.PeriodLabel(periodKey);
                ReloadCurrentPeriod(true);
                EmployeeWorkLedgerStatusText.Text = "دفتر «" + EmployeeWorkLedgerService.PeriodLabel(periodKey) + "» بازخوانی شد.";
            }
            catch (Exception ex) { EmployeeWorkLedgerStatusText.Text = "بازخوانی انجام نشد: " + ex.Message; }
        }

        private string ReadPeriodKey()
        {
            if (!JalaliDate.TryParse(EmployeeWorkPeriodBox.Text, DateTime.Today, out DateTime date))
                throw new ArgumentException("یک تاریخ شمسی معتبر از ماه گزارش وارد کنید؛ نمونه: ۱۴۰۵/۰۹/۰۱.");
            return EmployeeWorkLedgerService.PeriodKey(date);
        }

        private void EnsurePeriodUnchanged()
        {
            if (ReadPeriodKey() != periodKey)
                throw new InvalidOperationException("ماه گزارش تغییر کرده است؛ ابتدا «بازخوانی ماه» را بزنید.");
        }

        private void ReloadCurrentPeriod(bool resetEditors)
        {
            loading = true;
            try
            {
                employees = EmployeeService.Load().Select(employee => new EmployeeChoice(employee)).ToList();
                EmployeeLedgerGroupForemanCombo.ItemsSource = employees;
                EmployeeLedgerPaymentEmployeeCombo.ItemsSource = employees;

                groups = EmployeeWorkLedgerService.LoadGroups(true);
                EmployeeLedgerGroupsGrid.ItemsSource = groups;
                EmployeeLedgerWorkGroupCombo.ItemsSource = groups;
                EmployeeLedgerEntriesGrid.ItemsSource = EmployeeWorkLedgerService.LoadEntries(periodKey);
                EmployeeLedgerPaymentsGrid.ItemsSource = EmployeeWorkLedgerService.LoadPayments(periodKey);
                EmployeeLedgerSummaryGrid.ItemsSource = EmployeeWorkLedgerService.Summarize(periodKey);
                EmployeeLedgerSummaryStatusText.Text = EmployeeLedgerSummaryGrid.Items.Count == 0
                    ? "برای این ماه هنوز کارکردی ثبت نشده است."
                    : "تعداد ردیف‌های خلاصه: " + PersianText.Digits(EmployeeLedgerSummaryGrid.Items.Count.ToString(CultureInfo.InvariantCulture));
            }
            finally { loading = false; }

            if (resetEditors)
            {
                NewGroupForm();
                NewEntryForm();
                NewPaymentForm();
            }
        }

        private void GroupSelectionChanged(object sender, SelectionChangedEventArgs e)
        {
            if (loading) return;
            selectedGroup = EmployeeLedgerGroupsGrid.SelectedItem as EmployeeWorkGroup;
            if (selectedGroup == null) return;
            EmployeeLedgerGroupNameBox.Text = selectedGroup.Name;
            EmployeeLedgerGroupForemanCombo.SelectedItem = employees.FirstOrDefault(item => item.Employee.Id == selectedGroup.ForemanEmployeeId);
            EmployeeLedgerMaleDayRateBox.Text = FormatNumber(selectedGroup.MaleDayRate);
            EmployeeLedgerFemaleDayRateBox.Text = FormatNumber(selectedGroup.FemaleDayRate);
            EmployeeLedgerOvertimeRateBox.Text = FormatNumber(selectedGroup.OvertimeHourlyRate);
            EmployeeLedgerGroupCurrencyCombo.SelectedIndex = selectedGroup.Currency == "ریال" ? 1 : 0;
            EmployeeLedgerGroupActiveCombo.SelectedIndex = selectedGroup.IsActive ? 0 : 1;
        }

        private void NewGroup_Click(object sender, RoutedEventArgs e)
        {
            if (!canManageGroups) return;
            NewGroupForm();
        }

        private void NewGroupForm()
        {
            selectedGroup = null;
            if (EmployeeLedgerGroupsGrid != null) EmployeeLedgerGroupsGrid.SelectedItem = null;
            if (EmployeeLedgerGroupNameBox == null) return;
            EmployeeLedgerGroupNameBox.Clear();
            EmployeeLedgerGroupForemanCombo.SelectedItem = employees.FirstOrDefault(item => item.Employee.IsActive);
            EmployeeLedgerMaleDayRateBox.Text = "۰";
            EmployeeLedgerFemaleDayRateBox.Text = "۰";
            EmployeeLedgerOvertimeRateBox.Text = "۰";
            EmployeeLedgerGroupCurrencyCombo.SelectedIndex = 0;
            EmployeeLedgerGroupActiveCombo.SelectedIndex = 0;
        }

        private void SaveGroup_Click(object sender, RoutedEventArgs e)
        {
            if (!canManageGroups) return;
            try
            {
                var foreman = (EmployeeLedgerGroupForemanCombo.SelectedItem as EmployeeChoice)?.Employee;
                if (foreman == null) throw new ArgumentException("سرپرست گروه را از فهرست کارکنان انتخاب کنید.");
                var group = new EmployeeWorkGroup
                {
                    Id = selectedGroup?.Id ?? 0,
                    Name = EmployeeLedgerGroupNameBox.Text,
                    ForemanEmployeeId = foreman.Id,
                    MaleDayRate = ParseNumber(EmployeeLedgerMaleDayRateBox, "نرخ نفرروز مرد"),
                    FemaleDayRate = ParseNumber(EmployeeLedgerFemaleDayRateBox, "نرخ نفرروز زن"),
                    OvertimeHourlyRate = ParseNumber(EmployeeLedgerOvertimeRateBox, "نرخ اضافه‌کاری"),
                    Currency = SelectedComboText(EmployeeLedgerGroupCurrencyCombo),
                    IsActive = EmployeeLedgerGroupActiveCombo.SelectedIndex != 1
                };
                string backup = EmployeeWorkLedgerService.SaveGroup(group);
                ReloadCurrentPeriod(false);
                EmployeeLedgerGroupsGrid.SelectedItem = groups.FirstOrDefault(item => item.Id == group.Id);
                EmployeeWorkLedgerStatusText.Text = "گروه «" + group.Name + "» ذخیره شد؛ پشتیبان: " + System.IO.Path.GetFileName(backup);
            }
            catch (Exception ex) { EmployeeWorkLedgerStatusText.Text = "ذخیرهٔ گروه انجام نشد: " + ex.Message; }
        }

        private void WorkEntrySelectionChanged(object sender, SelectionChangedEventArgs e)
        {
            if (loading) return;
            selectedEntry = EmployeeLedgerEntriesGrid.SelectedItem as EmployeeWorkEntry;
            if (selectedEntry == null) return;
            EmployeeLedgerWorkGroupCombo.SelectedItem = groups.FirstOrDefault(item => item.Id == selectedEntry.GroupId);
            EmployeeLedgerWorkDateBox.Text = PersianText.Digits(JalaliDate.Format(selectedEntry.WorkDate));
            EmployeeLedgerMaleDaysBox.Text = FormatNumber(selectedEntry.MalePersonDays);
            EmployeeLedgerFemaleDaysBox.Text = FormatNumber(selectedEntry.FemalePersonDays);
            EmployeeLedgerOvertimeBox.Text = FormatNumber(selectedEntry.OvertimeHours);
            EmployeeLedgerWorkNotesBox.Text = selectedEntry.Notes;
            EmployeeLedgerEntryCalculationText.Text = "ناخالص " + selectedEntry.GrossAmountLabel + " · ضمانت ۲۰٪ " +
                selectedEntry.GuaranteeLabel + " · سقف پرداخت ۸۰٪ " + selectedEntry.PayCapLabel;
        }

        private void NewEntry_Click(object sender, RoutedEventArgs e) => NewEntryForm();

        private void NewEntryForm()
        {
            selectedEntry = null;
            if (EmployeeLedgerEntriesGrid != null) EmployeeLedgerEntriesGrid.SelectedItem = null;
            if (EmployeeLedgerWorkDateBox == null) return;
            EmployeeLedgerWorkDateBox.Text = PersianText.Digits(JalaliDate.Format(EmployeeWorkLedgerService.FirstDayOfJalaliMonth(periodKey)));
            EmployeeLedgerWorkGroupCombo.SelectedItem = groups.FirstOrDefault(item => item.IsActive);
            EmployeeLedgerMaleDaysBox.Text = "۰";
            EmployeeLedgerFemaleDaysBox.Text = "۰";
            EmployeeLedgerOvertimeBox.Text = "۰";
            EmployeeLedgerWorkNotesBox.Clear();
            EmployeeLedgerEntryCalculationText.Text = "نرخ‌ها و جمع ردیف پس از ذخیره از گروه انتخاب‌شده محاسبه می‌شوند.";
        }

        private void SaveEntry_Click(object sender, RoutedEventArgs e)
        {
            if (!canEdit) return;
            try
            {
                EnsurePeriodUnchanged();
                if (!JalaliDate.TryParse(EmployeeLedgerWorkDateBox.Text, DateTime.Today, out DateTime workDate))
                    throw new ArgumentException("تاریخ کارکرد شمسی معتبر نیست؛ نمونه: ۱۴۰۵/۰۹/۰۱.");
                if (EmployeeWorkLedgerService.PeriodKey(workDate) != periodKey)
                    throw new ArgumentException("تاریخ کارکرد باید در ماه گزارش انتخاب‌شده باشد.");
                var group = EmployeeLedgerWorkGroupCombo.SelectedItem as EmployeeWorkGroup;
                if (group == null) throw new ArgumentException("ابتدا یک گروه کاری تعریف و انتخاب کنید.");
                var entry = new EmployeeWorkEntry
                {
                    EntryId = selectedEntry == null ? "" : selectedEntry.EntryId,
                    UpdatedAt = selectedEntry?.UpdatedAt ?? "",
                    GroupId = group.Id,
                    WorkDate = workDate.Date,
                    PeriodKey = periodKey,
                    MalePersonDays = ParseNumber(EmployeeLedgerMaleDaysBox, "نفرروز مرد"),
                    FemalePersonDays = ParseNumber(EmployeeLedgerFemaleDaysBox, "نفرروز زن"),
                    OvertimeHours = ParseNumber(EmployeeLedgerOvertimeBox, "ساعت اضافه‌کاری"),
                    Notes = EmployeeLedgerWorkNotesBox.Text
                };
                EmployeeWorkLedgerService.SaveEntry(entry);
                ReloadCurrentPeriod(false);
                EmployeeLedgerEntriesGrid.SelectedItem = (EmployeeLedgerEntriesGrid.ItemsSource as IEnumerable<EmployeeWorkEntry>)
                    ?.FirstOrDefault(item => item.EntryId == entry.EntryId);
                EmployeeWorkLedgerStatusText.Text = "کارکرد ذخیره شد؛ ناخالص: " + entry.GrossAmountLabel + " " + entry.Currency +
                    " · ضمانت ۲۰٪: " + entry.GuaranteeLabel + " · سقف پرداخت ۸۰٪: " + entry.PayCapLabel;
            }
            catch (Exception ex) { EmployeeWorkLedgerStatusText.Text = "ثبت کارکرد انجام نشد: " + ex.Message; }
        }

        private void PaymentSelectionChanged(object sender, SelectionChangedEventArgs e)
        {
            if (loading) return;
            selectedPayment = EmployeeLedgerPaymentsGrid.SelectedItem as EmployeeLedgerPayment;
            if (selectedPayment == null) return;
            EmployeeLedgerPaymentEmployeeCombo.SelectedItem = employees.FirstOrDefault(item => item.Employee.Id == selectedPayment.ForemanEmployeeId);
            EmployeeLedgerPaymentDateBox.Text = PersianText.Digits(JalaliDate.Format(selectedPayment.PaymentDate));
            EmployeeLedgerPaymentAmountBox.Text = FormatNumber(selectedPayment.Amount);
            EmployeeLedgerPaymentCurrencyCombo.SelectedIndex = selectedPayment.Currency == "ریال" ? 1 : 0;
            int methodIndex = FindComboItem(EmployeeLedgerPaymentMethodCombo, selectedPayment.Method);
            EmployeeLedgerPaymentMethodCombo.SelectedIndex = methodIndex;
            if (methodIndex < 0) EmployeeLedgerPaymentMethodCombo.Text = selectedPayment.Method;
            EmployeeLedgerPaymentStateCombo.SelectedIndex = selectedPayment.IsConfirmed ? 0 : 1;
            EmployeeLedgerPaymentNotesBox.Text = selectedPayment.Notes;
        }

        private void NewPayment_Click(object sender, RoutedEventArgs e) => NewPaymentForm();

        private void NewPaymentForm()
        {
            selectedPayment = null;
            if (EmployeeLedgerPaymentsGrid != null) EmployeeLedgerPaymentsGrid.SelectedItem = null;
            if (EmployeeLedgerPaymentEmployeeCombo == null) return;
            EmployeeLedgerPaymentEmployeeCombo.SelectedItem = employees.FirstOrDefault(item => item.Employee.IsActive);
            EmployeeLedgerPaymentDateBox.Text = PersianText.Digits(JalaliDate.Format(EmployeeWorkLedgerService.FirstDayOfJalaliMonth(periodKey)));
            EmployeeLedgerPaymentAmountBox.Clear();
            EmployeeLedgerPaymentCurrencyCombo.SelectedIndex = 0;
            EmployeeLedgerPaymentMethodCombo.SelectedIndex = 0;
            EmployeeLedgerPaymentStateCombo.SelectedIndex = 0;
            EmployeeLedgerPaymentNotesBox.Clear();
        }

        private void SavePayment_Click(object sender, RoutedEventArgs e)
        {
            if (!canEdit) return;
            try
            {
                EnsurePeriodUnchanged();
                var foreman = (EmployeeLedgerPaymentEmployeeCombo.SelectedItem as EmployeeChoice)?.Employee;
                if (foreman == null) throw new ArgumentException("سرپرست پرداخت را انتخاب کنید.");
                if (!JalaliDate.TryParse(EmployeeLedgerPaymentDateBox.Text, DateTime.Today, out DateTime paymentDate))
                    throw new ArgumentException("تاریخ پرداخت شمسی معتبر نیست؛ نمونه: ۱۴۰۵/۰۹/۰۱.");
                var payment = new EmployeeLedgerPayment
                {
                    PaymentKey = selectedPayment == null ? "" : selectedPayment.PaymentKey,
                    UpdatedAt = selectedPayment?.UpdatedAt ?? "",
                    ForemanEmployeeId = foreman.Id,
                    EmployeeCode = foreman.EmployeeCode,
                    EmployeeName = foreman.FullName,
                    PeriodKey = periodKey,
                    PaymentDate = paymentDate.Date,
                    Amount = ParseNumber(EmployeeLedgerPaymentAmountBox, "مبلغ پرداخت"),
                    Currency = SelectedComboText(EmployeeLedgerPaymentCurrencyCombo),
                    Method = SelectedComboText(EmployeeLedgerPaymentMethodCombo),
                    ConfirmationState = EmployeeLedgerPaymentStateCombo.SelectedIndex == 1 ? "pending" : "confirmed",
                    Notes = EmployeeLedgerPaymentNotesBox.Text
                };
                EmployeeWorkLedgerService.SavePayment(payment);
                ReloadCurrentPeriod(false);
                EmployeeLedgerPaymentsGrid.SelectedItem = (EmployeeLedgerPaymentsGrid.ItemsSource as IEnumerable<EmployeeLedgerPayment>)
                    ?.FirstOrDefault(item => item.PaymentKey == payment.PaymentKey);
                EmployeeWorkLedgerStatusText.Text = "پرداخت «" + payment.EmployeeCode + "» ذخیره شد: " + payment.AmountLabel + " " + payment.Currency +
                    " · " + payment.StateLabel;
            }
            catch (Exception ex) { EmployeeWorkLedgerStatusText.Text = "ثبت پرداخت انجام نشد: " + ex.Message; }
        }

        private void ShowCurrentSummary_Click(object sender, RoutedEventArgs e)
        {
            try
            {
                EnsurePeriodUnchanged();
                var rows = EmployeeWorkLedgerService.Summarize(periodKey);
                EmployeeLedgerSummaryGrid.ItemsSource = rows;
                EmployeeLedgerSummaryStatusText.Text = "خلاصهٔ «" + EmployeeWorkLedgerService.PeriodLabel(periodKey) + "» · ردیف: " + PersianText.Digits(rows.Count.ToString(CultureInfo.InvariantCulture));
            }
            catch (Exception ex) { EmployeeLedgerSummaryStatusText.Text = "خلاصه بارگذاری نشد: " + ex.Message; }
        }

        private void ShowAllSummary_Click(object sender, RoutedEventArgs e)
        {
            try
            {
                var rows = EmployeeWorkLedgerService.SummarizeAllPeriods();
                EmployeeLedgerSummaryGrid.ItemsSource = rows;
                EmployeeLedgerSummaryStatusText.Text = "خلاصهٔ همهٔ ماه‌ها · ردیف: " + PersianText.Digits(rows.Count.ToString(CultureInfo.InvariantCulture));
            }
            catch (Exception ex) { EmployeeLedgerSummaryStatusText.Text = "خلاصه بارگذاری نشد: " + ex.Message; }
        }

        private static decimal ParseNumber(TextBox box, string title)
        {
            if (!LocalizedNumberParser.TryParseDecimal(box.Text, out decimal value))
                throw new ArgumentException(title + " را به‌صورت عدد فارسی یا لاتین وارد کنید.");
            return value;
        }

        private static string FormatNumber(decimal value) => PersianText.Digits(value.ToString("0.############################", CultureInfo.InvariantCulture));

        private static string SelectedComboText(ComboBox combo)
        {
            string value = combo.IsEditable
                ? combo.Text
                : Convert.ToString((combo.SelectedItem as ComboBoxItem)?.Content, CultureInfo.InvariantCulture);
            return (value ?? "").Trim();
        }

        private static int FindComboItem(ComboBox combo, string value)
        {
            for (int index = 0; index < combo.Items.Count; index++)
                if (string.Equals(Convert.ToString((combo.Items[index] as ComboBoxItem)?.Content, CultureInfo.InvariantCulture), value, StringComparison.Ordinal))
                    return index;
            return -1;
        }

        internal void RunEmployeeLedgerUiSmoke()
        {
            bool permissionControlsMatch = EmployeeLedgerGroupEditor.IsEnabled == canManageGroups &&
                EmployeeLedgerGroupSaveButton.IsEnabled == canManageGroups && EmployeeLedgerGroupNewButton.IsEnabled == canManageGroups &&
                EmployeeLedgerEntrySaveButton.IsEnabled == canEdit && EmployeeLedgerPaymentSaveButton.IsEnabled == canEdit;
            Visibility expectedHintVisibility = canEdit && canManageGroups ? Visibility.Collapsed : Visibility.Visible;
            if (!UserSecurityService.HasPermission(AppPermission.ViewEmployeeLedger) ||
                EmployeeWorkLedgerTabs.Items.Count != 4 || EmployeeLedgerGroupsGrid.Columns.Count != 8 ||
                EmployeeLedgerEntriesGrid.Columns.Count != 11 || EmployeeLedgerPaymentsGrid.Columns.Count != 8 ||
                EmployeeLedgerSummaryGrid.Columns.Count != 13 || !permissionControlsMatch ||
                EmployeeWorkLedgerReadOnlyHint.Visibility != expectedHintVisibility)
                throw new InvalidOperationException("The employee work-ledger UI is missing a ledger section or does not enforce the current account permissions.");
        }
    }
}
