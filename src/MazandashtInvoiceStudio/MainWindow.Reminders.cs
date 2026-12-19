using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Data;
using System.Windows.Threading;
using MazandashtInvoiceStudio.Core;
using MazandashtInvoiceStudio.Services;

namespace MazandashtInvoiceStudio
{
    public partial class MainWindow
    {
        private DispatcherTimer reminderClockTimer;
        private List<AppReminder> reminderCache = new List<AppReminder>();
        private string displayedJalaliDate = "";

        private void InitializeReminderClock()
        {
            if (reminderClockTimer != null) return;
            ReloadReminderCache();
            UpdateClockLabels(DateTime.Now);
            reminderClockTimer = new DispatcherTimer { Interval = TimeSpan.FromSeconds(1) };
            reminderClockTimer.Tick += ReminderClock_Tick;
            reminderClockTimer.Start();
            CheckDueReminders(DateTime.Now);
        }

        private void ReminderClock_Tick(object sender, EventArgs e)
        {
            DateTime now = DateTime.Now;
            UpdateClockLabels(now);
            CheckDueReminders(now);
        }

        private void UpdateClockLabels(DateTime now)
        {
            if (ClockTimeText != null)
                ClockTimeText.Text = PersianText.Digits(now.ToString("HH:mm:ss", CultureInfo.InvariantCulture));
            string date = PersianText.Digits(JalaliDate.Format(now.Date));
            if (ClockDateText != null && displayedJalaliDate != date)
            {
                ClockDateText.Text = date;
                displayedJalaliDate = date;
            }
        }

        private void ReloadReminderCache()
        {
            try
            {
                reminderCache = ReminderService.Load();
                RefreshReminderSummary();
            }
            catch (Exception ex)
            {
                reminderCache = new List<AppReminder>();
                if (ReminderSummaryText != null) ReminderSummaryText.Text = "فهرست یادآورها خوانده نشد";
                if (!string.IsNullOrWhiteSpace(ex.Message)) System.Diagnostics.Debug.WriteLine(ex.Message);
            }
        }

        private void RefreshReminderSummary()
        {
            if (ReminderSummaryText == null) return;
            AppReminder next = reminderCache.Where(item => !item.Completed)
                .OrderBy(item => item.DueAtLocalTicks).FirstOrDefault();
            ReminderSummaryText.Text = next == null
                ? "یادآور فعالی ندارید"
                : "نزدیک‌ترین: " + next.DueLabel + "\n" + next.Title;
        }

        private void CheckDueReminders(DateTime now)
        {
            AppReminder[] due = reminderCache.Where(item => !item.Completed && !item.Notified && item.DueAtLocal <= now)
                .OrderBy(item => item.DueAtLocalTicks).ToArray();
            if (due.Length == 0) return;

            foreach (AppReminder reminder in due) reminder.Notified = true;
            try { ReminderService.MarkNotified(due.Select(item => item.Id)); }
            catch (Exception ex) { System.Diagnostics.Debug.WriteLine("Reminder notification state could not be saved: " + ex.Message); }
            RefreshReminderSummary();

            string message = string.Join("\n", due.Select(item => "• " + item.Title + " — " + item.DueLabel));
            UiNotice.Show(message, due.Length == 1 ? "یادآور سررسید شد" : "یادآورها سررسید شدند",
                MessageBoxButton.OK, MessageBoxImage.Information);
        }

        private void OpenReminders_Click(object sender, RoutedEventArgs e)
        {
            var window = new Window
            {
                Owner = this,
                Title = "مدیریت یادآورها · تاریخ شمسی",
                Width = 780,
                Height = 600,
                MinWidth = 620,
                MinHeight = 500,
                WindowStartupLocation = WindowStartupLocation.CenterOwner,
                FlowDirection = FlowDirection.RightToLeft,
                Background = Brush("#F4F7F5"),
                FontFamily = FontFamily
            };
            var root = new Grid { Margin = new Thickness(16) };
            root.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
            root.RowDefinitions.Add(new RowDefinition { Height = new GridLength(1, GridUnitType.Star) });
            root.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
            root.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
            var heading = new StackPanel { Margin = new Thickness(0, 0, 0, 10) };
            heading.Children.Add(new TextBlock { Text = "یادآورها", FontSize = 22, FontWeight = FontWeights.Bold, Foreground = Brush("#174B3D") });
            heading.Children.Add(new TextBlock { Text = "تاریخ را شمسی وارد کنید؛ اعلان‌ها هنگام بازبودن برنامه و پس از رسیدن زمان یادآور نمایش داده می‌شوند.",
                TextWrapping = TextWrapping.Wrap, Foreground = Brush("#62766D"), Margin = new Thickness(0, 4, 0, 0) });
            Grid.SetRow(heading, 0); root.Children.Add(heading);

            var grid = new DataGrid
            {
                AutoGenerateColumns = false, IsReadOnly = true, CanUserAddRows = false, CanUserDeleteRows = false,
                SelectionMode = DataGridSelectionMode.Single, SelectionUnit = DataGridSelectionUnit.FullRow,
                HeadersVisibility = DataGridHeadersVisibility.Column, RowHeight = 34, MinHeight = 180,
                Margin = new Thickness(0, 0, 0, 10)
            };
            grid.Columns.Add(new DataGridTextColumn { Header = "عنوان", Binding = new Binding(nameof(AppReminder.Title)), Width = new DataGridLength(2, DataGridLengthUnitType.Star) });
            grid.Columns.Add(new DataGridTextColumn { Header = "زمان شمسی", Binding = new Binding(nameof(AppReminder.DueLabel)), Width = new DataGridLength(1.25, DataGridLengthUnitType.Star) });
            grid.Columns.Add(new DataGridTextColumn { Header = "وضعیت", Binding = new Binding(nameof(AppReminder.StateLabel)), Width = new DataGridLength(.8, DataGridLengthUnitType.Star) });
            Grid.SetRow(grid, 1); root.Children.Add(grid);

            var editor = new StackPanel { Margin = new Thickness(0, 3, 0, 3) };
            editor.Children.Add(new TextBlock { Text = "عنوان یادآور (حداکثر ۱۲۰ نویسه)" });
            var titleBox = new TextBox { MinHeight = 34, Margin = new Thickness(0, 3, 0, 7), MaxLength = 120 };
            editor.Children.Add(titleBox);
            var dateTimeRow = new WrapPanel { VerticalAlignment = VerticalAlignment.Center };
            DateTime defaultDue = DateTime.Now.AddMinutes(30);
            dateTimeRow.Children.Add(new TextBlock { Text = "تاریخ شمسی", VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(3, 0, 6, 0) });
            var dateBox = new TextBox { Text = PersianText.Digits(JalaliDate.Format(defaultDue.Date)), Width = 135,
                FlowDirection = FlowDirection.LeftToRight, Margin = new Thickness(2), ToolTip = "نمونه: ۱۴۰۵/۰۱/۰۱" };
            dateTimeRow.Children.Add(dateBox);
            dateTimeRow.Children.Add(new TextBlock { Text = "ساعت", VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(9, 0, 5, 0) });
            var timeBox = new TextBox { Text = defaultDue.ToString("HH:mm", CultureInfo.InvariantCulture), Width = 82,
                FlowDirection = FlowDirection.LeftToRight, Margin = new Thickness(2), ToolTip = "قالب ۲۴ساعته، مانند ۱۵:۳۰" };
            dateTimeRow.Children.Add(timeBox);
            editor.Children.Add(dateTimeRow);
            Grid.SetRow(editor, 2); root.Children.Add(editor);

            var footer = new DockPanel { Margin = new Thickness(0, 7, 0, 0), LastChildFill = false };
            var status = new TextBlock { TextWrapping = TextWrapping.Wrap, VerticalAlignment = VerticalAlignment.Center,
                Foreground = Brush("#62766D"), Margin = new Thickness(0, 2, 6, 2) };
            DockPanel.SetDock(status, Dock.Right); footer.Children.Add(status);
            var actions = new WrapPanel { HorizontalAlignment = HorizontalAlignment.Left };
            var add = new Button { Content = "ثبت یادآور", Background = Brush("#176B5B"), Foreground = System.Windows.Media.Brushes.White,
                MinHeight = 35, Margin = new Thickness(3), Padding = new Thickness(12, 5, 12, 5) };
            var complete = new Button { Content = "علامت‌گذاری انجام‌شده", MinHeight = 35, Margin = new Thickness(3), Padding = new Thickness(10, 5, 10, 5) };
            var delete = new Button { Content = "حذف منتخب", MinHeight = 35, Margin = new Thickness(3), Padding = new Thickness(10, 5, 10, 5) };
            var close = new Button { Content = "بستن", MinHeight = 35, Margin = new Thickness(3), Padding = new Thickness(12, 5, 12, 5) };
            actions.Children.Add(add); actions.Children.Add(complete); actions.Children.Add(delete); actions.Children.Add(close);
            DockPanel.SetDock(actions, Dock.Left); footer.Children.Add(actions);
            Grid.SetRow(footer, 3); root.Children.Add(footer);

            Action refresh = () =>
            {
                try
                {
                    var reminders = ReminderService.Load().OrderBy(item => item.Completed).ThenBy(item => item.DueAtLocalTicks).ToList();
                    grid.ItemsSource = null;
                    grid.ItemsSource = reminders;
                    reminderCache = reminders;
                    RefreshReminderSummary();
                    status.Text = reminders.Count == 0 ? "یادآوری ثبت نشده است." : "";
                }
                catch (Exception ex) { status.Text = "فهرست یادآورها خوانده نشد: " + ex.Message; }
            };

            add.Click += (sender, args) =>
            {
                try
                {
                    DateTime date = FinancialImport.ParseDate(dateBox.Text.Trim()).Date;
                    if (!TryParseReminderTime(timeBox.Text, out int hour, out int minute))
                        throw new FormatException("ساعت را با قالب ۲۴ساعتهٔ HH:mm وارد کنید.");
                    DateTime due = DateTime.SpecifyKind(date.AddHours(hour).AddMinutes(minute), DateTimeKind.Local);
                    ReminderService.Add(titleBox.Text, due);
                    titleBox.Clear();
                    status.Text = "یادآور ذخیره شد؛ تا رسیدن زمان، اعلان تکراری نمایش داده نمی‌شود.";
                    refresh();
                }
                catch (Exception ex) { status.Text = "یادآور ثبت نشد: " + ex.Message; }
            };
            complete.Click += (sender, args) =>
            {
                if (!(grid.SelectedItem is AppReminder selected)) { status.Text = "ابتدا یک یادآور را انتخاب کنید."; return; }
                try { ReminderService.MarkCompleted(selected.Id); status.Text = "یادآور انجام‌شده علامت خورد."; refresh(); }
                catch (Exception ex) { status.Text = "وضعیت یادآور ذخیره نشد: " + ex.Message; }
            };
            delete.Click += (sender, args) =>
            {
                if (!(grid.SelectedItem is AppReminder selected)) { status.Text = "ابتدا یک یادآور را انتخاب کنید."; return; }
                if (MessageBox.Show(window, "یادآور «" + selected.Title + "» حذف شود؟", "تأیید حذف یادآور",
                    MessageBoxButton.YesNo, MessageBoxImage.Warning, MessageBoxResult.No) != MessageBoxResult.Yes) return;
                try { ReminderService.Delete(selected.Id); status.Text = "یادآور حذف شد."; refresh(); }
                catch (Exception ex) { status.Text = "یادآور حذف نشد: " + ex.Message; }
            };
            close.Click += (sender, args) => window.Close();

            window.Content = root;
            refresh();
            window.ShowDialog();
        }

        private static bool TryParseReminderTime(string value, out int hour, out int minute)
        {
            hour = 0; minute = 0;
            var normalized = new System.Text.StringBuilder();
            foreach (char c in (value ?? "").Trim())
                normalized.Append(c >= '۰' && c <= '۹' ? (char)('0' + c - '۰') : c >= '٠' && c <= '٩' ? (char)('0' + c - '٠') : c);
            string[] parts = normalized.ToString().Split(':');
            return parts.Length == 2 && int.TryParse(parts[0], NumberStyles.None, CultureInfo.InvariantCulture, out hour) &&
                int.TryParse(parts[1], NumberStyles.None, CultureInfo.InvariantCulture, out minute) &&
                hour >= 0 && hour <= 23 && minute >= 0 && minute <= 59;
        }
    }
}
