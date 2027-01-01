using System;
using System.Linq;
using System.Windows;
using System.Windows.Controls;
using MazandashtInvoiceStudio.Core;
using MazandashtInvoiceStudio.Models;
using MazandashtInvoiceStudio.Services;

namespace MazandashtInvoiceStudio
{
    public partial class EmployeeDirectoryView : WorkspaceView
    {
        private readonly bool canManage;
        private int selectedEmployeeId;

        public EmployeeDirectoryView()
        {
            UserSecurityService.Demand(AppPermission.ViewEmployees);
            InitializeComponent();
            canManage = UserSecurityService.HasPermission(AppPermission.ManageEmployees);
            EmployeeEditorCard.Visibility = canManage ? Visibility.Visible : Visibility.Collapsed;
            EmployeeReadOnlyHint.Visibility = canManage ? Visibility.Collapsed : Visibility.Visible;
            foreach (var column in EmployeesGrid.Columns.OfType<DataGridTextColumn>())
            {
                if (new[] { "شناسه", "موبایل", "تاریخ استخدام", "حقوق پایه" }.Contains(Convert.ToString(column.Header)))
                {
                    var style = new Style(typeof(TextBlock));
                    style.Setters.Add(new Setter(FrameworkElement.FlowDirectionProperty, FlowDirection.LeftToRight));
                    style.Setters.Add(new Setter(TextBlock.TextAlignmentProperty, TextAlignment.Center));
                    column.ElementStyle = style;
                }
            }
            Reload();
            NewForm();
        }

        private void Reload(string selectedCode = null)
        {
            EmployeesGrid.ItemsSource = EmployeeService.Load();
            if (!string.IsNullOrWhiteSpace(selectedCode))
                EmployeesGrid.SelectedItem = (EmployeesGrid.ItemsSource as System.Collections.Generic.IEnumerable<EmployeeRecord>)
                    ?.FirstOrDefault(employee => employee.EmployeeCode == selectedCode);
            EmployeeStatusText.Text = "تعداد کارکنان: " + PersianText.Digits(EmployeesGrid.Items.Count.ToString());
        }

        private void EmployeesGrid_SelectionChanged(object sender, SelectionChangedEventArgs e)
        {
            var employee = EmployeesGrid.SelectedItem as EmployeeRecord;
            if (employee == null)
            {
                if (canManage) ToggleEmployeeStatusButton.IsEnabled = false;
                return;
            }
            if (!canManage) return;
            selectedEmployeeId = employee.Id;
            EmployeeFirstNameBox.Text = employee.FirstName;
            EmployeeLastNameBox.Text = employee.LastName;
            EmployeeMobileBox.Text = employee.Mobile;
            EmployeePositionBox.Text = employee.Position;
            EmployeeHireDateBox.Text = employee.HireDateLabel;
            EmployeeSalaryBox.Text = PersianText.Digits(employee.BaseSalary.ToString("0.############################", System.Globalization.CultureInfo.InvariantCulture));
            EmployeeNotesBox.Text = employee.Notes;
            EmployeeStatusCombo.SelectedIndex = employee.IsActive ? 0 : 1;
            ToggleEmployeeStatusButton.Content = employee.IsActive ? "غیرفعال‌سازی" : "فعال‌سازی";
            ToggleEmployeeStatusButton.IsEnabled = true;
            EmployeeStatusText.Text = "کارمند منتخب: " + employee.EmployeeCode + " · " + employee.FullName;
        }

        private void EmployeeContact_LostFocus(object sender, RoutedEventArgs e)
        {
            if (!canManage || selectedEmployeeId > 0) return;
            string fullName = ((EmployeeFirstNameBox?.Text ?? "").Trim() + " " + (EmployeeLastNameBox?.Text ?? "").Trim()).Trim();
            if (string.IsNullOrWhiteSpace(fullName) && string.IsNullOrWhiteSpace(EmployeeMobileBox?.Text)) return;
            try
            {
                ContactDirectoryRecord match = ContactDirectoryService.FindByPhoneOrName(fullName, EmployeeMobileBox?.Text);
                if (match == null) return;
                if (string.Equals(match.SourceType, "employee", StringComparison.Ordinal))
                {
                    EmployeeRecord existing = EmployeesGrid.Items.OfType<EmployeeRecord>()
                        .FirstOrDefault(item => string.Equals(item.EmployeeCode, match.SourceKey, StringComparison.Ordinal));
                    if (existing != null)
                    {
                        EmployeesGrid.SelectedItem = existing;
                        EmployeeStatusText.Text = "اطلاعات کارمند «" + existing.EmployeeCode + "» از دفتر مخاطبین بازیابی شد.";
                        return;
                    }
                }
                string[] nameParts = (match.DisplayName ?? "").Split(new[] { ' ' }, StringSplitOptions.RemoveEmptyEntries);
                if (string.IsNullOrWhiteSpace(EmployeeFirstNameBox.Text) && nameParts.Length > 1)
                    EmployeeFirstNameBox.Text = string.Join(" ", nameParts.Take(nameParts.Length - 1));
                if (string.IsNullOrWhiteSpace(EmployeeLastNameBox.Text) && nameParts.Length > 0)
                    EmployeeLastNameBox.Text = nameParts[nameParts.Length - 1];
                if (string.IsNullOrWhiteSpace(EmployeeMobileBox.Text)) EmployeeMobileBox.Text = match.Phone;
                EmployeeStatusText.Text = "اطلاعات تماس «" + match.DisplayName + "» از دفتر بازیابی شد؛ فیلدها را بازبینی کنید.";
            }
            catch (Exception ex)
            {
                EmployeeStatusText.Text = "بازیابی اطلاعات تماس انجام نشد: " + ex.Message;
            }
        }

        private void SaveEmployee_Click(object sender, RoutedEventArgs e)
        {
            if (!canManage) return;
            try
            {
                if (!JalaliDate.TryParse(EmployeeHireDateBox.Text, DateTime.Today, out DateTime hireDate))
                    throw new ArgumentException("تاریخ استخدام شمسی معتبر نیست؛ نمونه: ۱۴۰۵/۰۵/۰۸.");
                if (!LocalizedNumberParser.TryParseDecimal(EmployeeSalaryBox.Text, out decimal salary) || salary < 0m)
                    throw new ArgumentException("حقوق پایه باید عددی نامنفی باشد.");
                bool isActive = Convert.ToString((EmployeeStatusCombo.SelectedItem as ComboBoxItem)?.Tag,
                    System.Globalization.CultureInfo.InvariantCulture) == "True";
                var employee = new EmployeeRecord
                {
                    Id = selectedEmployeeId,
                    FirstName = EmployeeFirstNameBox.Text,
                    LastName = EmployeeLastNameBox.Text,
                    Mobile = EmployeeMobileBox.Text,
                    Position = EmployeePositionBox.Text,
                    HireDate = hireDate.Date,
                    BaseSalary = salary,
                    IsActive = isActive,
                    Notes = EmployeeNotesBox.Text
                };
                string code = EmployeeService.Save(employee);
                Reload(code);
                EmployeeStatusText.Text = "اطلاعات «" + code + "» ذخیره شد.";
            }
            catch (Exception ex)
            {
                EmployeeStatusText.Text = "ذخیره انجام نشد: " + ex.Message;
            }
        }

        private void ToggleEmployeeStatus_Click(object sender, RoutedEventArgs e)
        {
            if (!canManage || selectedEmployeeId <= 0) return;
            var employee = EmployeesGrid.SelectedItem as EmployeeRecord;
            if (employee == null) return;
            bool nextState = !employee.IsActive;
            string action = nextState ? "فعال‌سازی" : "غیرفعال‌سازی";
            if (UiNotice.Show("آیا «" + employee.EmployeeCode + " · " + employee.FullName + "» " + action + " شود؟",
                    "تأیید تغییر وضعیت", MessageBoxButton.YesNo, MessageBoxImage.Warning) != MessageBoxResult.Yes)
                return;
            try
            {
                EmployeeService.SetActive(employee.Id, nextState);
                Reload(employee.EmployeeCode);
                EmployeeStatusText.Text = "وضعیت «" + employee.EmployeeCode + "» به «" + (nextState ? "فعال" : "غیرفعال") + "» تغییر کرد.";
            }
            catch (Exception ex)
            {
                EmployeeStatusText.Text = "تغییر وضعیت انجام نشد: " + ex.Message;
            }
        }

        private void NewEmployee_Click(object sender, RoutedEventArgs e) => NewForm();

        private void NewForm()
        {
            selectedEmployeeId = 0;
            if (EmployeesGrid != null) EmployeesGrid.SelectedItem = null;
            if (EmployeeFirstNameBox == null) return;
            EmployeeFirstNameBox.Clear();
            EmployeeLastNameBox.Clear();
            EmployeeMobileBox.Clear();
            EmployeePositionBox.Clear();
            EmployeeHireDateBox.Text = PersianText.Digits(JalaliDate.Format(DateTime.Today));
            EmployeeSalaryBox.Text = "۰";
            EmployeeNotesBox.Clear();
            EmployeeStatusCombo.SelectedIndex = 0;
            ToggleEmployeeStatusButton.IsEnabled = false;
            EmployeeStatusText.Text = "برای تعریف جدید، فیلدهای الزامی را تکمیل کنید؛ شناسه به‌صورت خودکار ساخته می‌شود.";
            EmployeeFirstNameBox.Focus();
        }

        internal void RunEmployeeUiSmoke()
        {
            if (!canManage || EmployeeEditorCard.Visibility != Visibility.Visible ||
                !SaveEmployeeButton.IsEnabled || EmployeesGrid.Columns.Count != 9 ||
                !EmployeesGrid.Columns.Any(column => Convert.ToString(column.Header) == "حقوق پایه") ||
                !EmployeesGrid.Columns.Any(column => Convert.ToString(column.Header) == "تاریخ استخدام"))
                throw new InvalidOperationException("The manager employee-register UI is missing its write controls or required employment fields.");
            NewForm();
        }
    }
}
