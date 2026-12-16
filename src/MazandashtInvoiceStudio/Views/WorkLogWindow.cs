using System;
using System.Data;
using System.Data.SQLite;
using System.Globalization;
using System.Linq;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Data;
using System.Windows.Media;
using MazandashtInvoiceStudio.Core;
using MazandashtInvoiceStudio.Services;

namespace MazandashtInvoiceStudio.Views
{
    /// <summary>Daily, account-rated work ledger; all writes use WorkLogService's audited transactions.</summary>
    public sealed class WorkLogWindow : Window
    {
        private sealed class AccountChoice
        {
            internal string Code { get; set; }
            internal string Name { get; set; }
            public string Display => Name + " · " + Code;
        }

        private readonly ComboBox accountBox;
        private readonly TextBox dateBox;
        private readonly TextBox menBox;
        private readonly TextBox womenBox;
        private readonly TextBox overtimeBox;
        private readonly TextBox maleRateBox;
        private readonly TextBox femaleRateBox;
        private readonly TextBox overtimeRateBox;
        private readonly TextBox notesBox;
        private readonly TextBlock totalText;
        private readonly TextBlock statusText;
        private readonly DataGrid entriesGrid;
        private readonly Button saveRatesButton;
        private readonly Button saveEntryButton;
        private WorkLogRate loadedRates;
        private long editingId;
        private bool loading;
        private bool rateControlsDirty;

        public WorkLogWindow()
        {
            Title = "دفتر روزانهٔ کارکرد | مازندشت";
            Width = 1180;
            Height = 820;
            MinWidth = 980;
            MinHeight = 680;
            WindowStartupLocation = WindowStartupLocation.CenterOwner;
            FlowDirection = FlowDirection.RightToLeft;
            Background = Brush("#F1F4F8");

            accountBox = new ComboBox { MinWidth = 360, Height = 36, DisplayMemberPath = "Display", SelectedValuePath = "Code" };
            dateBox = NumberBox(PersianText.Digits(JalaliDate.Format(DateTime.Today)), 145);
            menBox = NumberBox("0", 115);
            womenBox = NumberBox("0", 115);
            overtimeBox = NumberBox("0", 145);
            maleRateBox = NumberBox("0", 170);
            femaleRateBox = NumberBox("0", 170);
            overtimeRateBox = NumberBox("0", 190);
            notesBox = new TextBox { MinHeight = 60, MaxLength = 2000, AcceptsReturn = true, TextWrapping = TextWrapping.Wrap, VerticalScrollBarVisibility = ScrollBarVisibility.Auto };
            totalText = new TextBlock { Text = "جمع ردیف: —", FontSize = 19, FontWeight = FontWeights.Bold, Foreground = Brush("#174B38"), VerticalAlignment = VerticalAlignment.Center };
            statusText = new TextBlock { TextWrapping = TextWrapping.Wrap, Foreground = Brush("#586B61"), VerticalAlignment = VerticalAlignment.Center, MinWidth = 280, Margin = new Thickness(8, 4, 8, 4) };
            saveRatesButton = Button("ذخیرهٔ نرخ‌های این حساب", "ثبت نرخ روزانهٔ مرد، زن و نرخ ساعتی اضافه‌کاری برای طرف حساب انتخاب‌شده");
            saveEntryButton = Button("ثبت / ویرایش ردیف کارکرد", "ثبت یک ردیف روزانه با نرخ‌های ذخیره‌شده و پشتیبان؛ ثبت نهایی نیازمند اقدام صریح است");
            var newEntryButton = Button("ردیف تازه", "پاک‌کردن فرم برای ثبت ردیف دیگر");
            var refreshButton = Button("بازخوانی دفتر", "بازخوانی ردیف‌های ثبت‌شده");
            entriesGrid = new DataGrid
            {
                AutoGenerateColumns = true,
                IsReadOnly = true,
                CanUserAddRows = false,
                CanUserDeleteRows = false,
                SelectionMode = DataGridSelectionMode.Single,
                HeadersVisibility = DataGridHeadersVisibility.Column,
                MinHeight = 230,
                RowHeight = 34,
                BorderBrush = Brush("#D6E2DA"),
                BorderThickness = new Thickness(1),
                Background = Brushes.White,
                FlowDirection = FlowDirection.RightToLeft,
                GridLinesVisibility = DataGridGridLinesVisibility.Horizontal
            };
            entriesGrid.AutoGeneratingColumn += EntriesGrid_AutoGeneratingColumn;
            entriesGrid.SelectionChanged += EntriesGrid_SelectionChanged;

            var root = new StackPanel { Margin = new Thickness(16, 10, 16, 20) };
            root.Children.Add(new TextBlock { Text = "دفتر روزانهٔ کارکرد", FontSize = 26, FontWeight = FontWeights.Bold, Foreground = Brush("#173F33") });
            root.Children.Add(new TextBlock
            {
                Text = "برای هر طرف حساب/کارگاه و هر روز، یک ردیف مستقل ثبت می‌شود. ساعات اضافه‌کاری، جمع کل ساعات گروه است؛ آن را با گام ۰٫۲۵ ساعت وارد کنید.",
                TextWrapping = TextWrapping.Wrap,
                Foreground = Brush("#62766D"),
                Margin = new Thickness(0, 4, 0, 10)
            });
            root.Children.Add(new Border
            {
                Child = new TextBlock
                {
                    Text = "فرمول جمع روز = تعداد مرد × نرخ روزانهٔ مرد + تعداد زن × نرخ روزانهٔ زن + ساعات اضافه‌کاری جمعی × نرخ ساعتی اضافه‌کاری. نرخ‌های استفاده‌شده همراه هر ردیف ذخیره می‌شوند؛ تغییر نرخ امروز، ردیف‌های قبلی را بازنویسی نمی‌کند.",
                    TextWrapping = TextWrapping.Wrap,
                    Foreground = Brush("#405C50")
                },
                Padding = new Thickness(12),
                Margin = new Thickness(0, 0, 0, 10),
                Background = Brush("#E8F2EC"),
                BorderBrush = Brush("#C7DCCF"),
                BorderThickness = new Thickness(1),
                CornerRadius = new CornerRadius(10)
            });

            var context = new WrapPanel { Margin = new Thickness(0, 0, 0, 8) };
            context.Children.Add(Field("تاریخ کارکرد · شمسی یا میلادی کامل", dateBox));
            context.Children.Add(Field("طرف حساب / کارگاه", accountBox));
            root.Children.Add(Card("۱ · تاریخ و طرف حساب", context));

            var rates = new WrapPanel();
            rates.Children.Add(Field("نرخ روزانهٔ مرد", maleRateBox));
            rates.Children.Add(Field("نرخ روزانهٔ زن", femaleRateBox));
            rates.Children.Add(Field("نرخ ساعتی اضافه‌کاری", overtimeRateBox));
            var rateActions = new WrapPanel { VerticalAlignment = VerticalAlignment.Bottom, Margin = new Thickness(4, 19, 4, 4) };
            rateActions.Children.Add(saveRatesButton);
            rates.Children.Add(rateActions);
            root.Children.Add(Card("۲ · نرخ‌های جاری این طرف حساب", rates));

            var counts = new WrapPanel();
            counts.Children.Add(Field("تعداد مرد", menBox));
            counts.Children.Add(Field("تعداد زن", womenBox));
            counts.Children.Add(Field("ساعات اضافه‌کاری جمعی · گام ۰٫۲۵", overtimeBox));
            root.Children.Add(Card("۳ · تعداد و ساعات کار", counts));

            var notesPanel = new StackPanel();
            notesPanel.Children.Add(new TextBlock { Text = "شرح / توضیح", Margin = new Thickness(3, 2, 3, 4), Foreground = Brush("#52675B") });
            notesPanel.Children.Add(notesBox);
            root.Children.Add(Card("۴ · یادداشت", notesPanel));

            var actions = new WrapPanel { Margin = new Thickness(0, 7, 0, 8), VerticalAlignment = VerticalAlignment.Center };
            actions.Children.Add(totalText);
            actions.Children.Add(saveEntryButton);
            actions.Children.Add(newEntryButton);
            actions.Children.Add(refreshButton);
            actions.Children.Add(statusText);
            root.Children.Add(actions);

            var ledgerHeader = new DockPanel { Margin = new Thickness(2, 12, 2, 6) };
            ledgerHeader.Children.Add(new TextBlock { Text = "ردیف‌های ثبت‌شده", FontSize = 18, FontWeight = FontWeights.SemiBold, Foreground = Brush("#24483A") });
            root.Children.Add(ledgerHeader);
            root.Children.Add(entriesGrid);

            var scroll = new ScrollViewer { Content = root, VerticalScrollBarVisibility = ScrollBarVisibility.Auto, HorizontalScrollBarVisibility = ScrollBarVisibility.Disabled };
            Content = scroll;

            accountBox.SelectionChanged += AccountBox_SelectionChanged;
            saveRatesButton.Click += SaveRates_Click;
            saveEntryButton.Click += SaveEntry_Click;
            newEntryButton.Click += (sender, args) => ClearEntryForm();
            refreshButton.Click += (sender, args) => { RefreshEntries(); statusText.Text = "دفتر بازخوانی شد."; };
            foreach (TextBox box in new[] { dateBox, menBox, womenBox, overtimeBox, maleRateBox, femaleRateBox, overtimeRateBox, notesBox })
                box.TextChanged += Input_TextChanged;

            LoadAccounts();
            RefreshEntries();
            UpdateCalculationPreview();
        }

        private static Brush Brush(string color) => new SolidColorBrush((Color)ColorConverter.ConvertFromString(color));

        private static TextBox NumberBox(string value, double width)
        {
            return new TextBox
            {
                Text = value,
                Width = width,
                Height = 36,
                FlowDirection = FlowDirection.LeftToRight,
                TextAlignment = TextAlignment.Left,
                VerticalContentAlignment = VerticalAlignment.Center,
                Padding = new Thickness(8, 4, 8, 4),
                MaxLength = 40
            };
        }

        private static Button Button(string title, string tooltip)
        {
            var button = new Button
            {
                Content = title,
                ToolTip = tooltip,
                MinHeight = 36,
                MinWidth = 125,
                Margin = new Thickness(3),
                Padding = new Thickness(10, 5, 10, 5),
                Background = Brush("#E5EFE8"),
                BorderBrush = Brush("#BCD2C4"),
                Foreground = Brush("#24483A")
            };
            AutomationProperties.SetName(button, title);
            return button;
        }

        private static StackPanel Field(string title, Control control)
        {
            var field = new StackPanel { Margin = new Thickness(4), MinWidth = 170 };
            field.Children.Add(new TextBlock { Text = title, Margin = new Thickness(3, 2, 3, 4), Foreground = Brush("#52675B"), TextWrapping = TextWrapping.Wrap });
            field.Children.Add(control);
            return field;
        }

        private static Border Card(string title, UIElement content)
        {
            var panel = new DockPanel();
            var heading = new TextBlock { Text = title, FontSize = 15, FontWeight = FontWeights.SemiBold, Foreground = Brush("#24483A"), Margin = new Thickness(3, 1, 3, 7) };
            DockPanel.SetDock(heading, Dock.Top);
            panel.Children.Add(heading);
            panel.Children.Add(content);
            return new Border
            {
                Child = panel,
                Padding = new Thickness(11, 9, 11, 10),
                Margin = new Thickness(0, 0, 0, 8),
                Background = Brushes.White,
                BorderBrush = Brush("#DCE7DF"),
                BorderThickness = new Thickness(1),
                CornerRadius = new CornerRadius(12)
            };
        }

        private void LoadAccounts()
        {
            string selected = Convert.ToString(accountBox.SelectedValue);
            var accounts = new System.Collections.Generic.List<AccountChoice>();
            using (var connection = Database.Open())
            using (var command = connection.CreateCommand())
            {
                command.CommandText = "SELECT Code,Name FROM Customers ORDER BY Name,Code";
                using (var reader = command.ExecuteReader())
                    while (reader.Read()) accounts.Add(new AccountChoice { Code = reader.GetString(0), Name = reader.GetString(1) });
            }
            loading = true;
            accountBox.ItemsSource = accounts;
            if (!string.IsNullOrWhiteSpace(selected)) accountBox.SelectedValue = selected;
            if (accountBox.SelectedItem == null && accounts.Count > 0) accountBox.SelectedIndex = 0;
            loading = false;
            LoadRatesForSelectedAccount();
        }

        private void AccountBox_SelectionChanged(object sender, SelectionChangedEventArgs e)
        {
            if (loading) return;
            LoadRatesForSelectedAccount();
        }

        private void LoadRatesForSelectedAccount()
        {
            var selected = accountBox.SelectedItem as AccountChoice;
            if (selected == null)
            {
                loadedRates = null;
                SetRateFields(0m, 0m, 0m);
                statusText.Text = "ابتدا طرف حساب یا کارگاه را در اطلاعات پایه ثبت و انتخاب کنید.";
                UpdateCalculationPreview();
                return;
            }
            try
            {
                loadedRates = WorkLogService.ReadRates(selected.Code);
                SetRateFields(loadedRates.MaleDailyRate, loadedRates.FemaleDailyRate, loadedRates.OvertimeHourlyRate);
                statusText.Text = loadedRates.IsConfigured
                    ? "نرخ‌های ذخیره‌شدهٔ همین طرف حساب بارگذاری شد."
                    : "برای این طرف حساب هنوز نرخ ذخیره نشده است؛ ابتدا نرخ‌ها را ثبت کنید.";
                UpdateCalculationPreview();
            }
            catch (Exception ex)
            {
                loadedRates = null;
                statusText.Text = "خواندن نرخ‌ها ناموفق بود: " + ex.Message;
                UpdateCalculationPreview();
            }
        }

        private void SetRateFields(decimal male, decimal female, decimal overtime)
        {
            loading = true;
            maleRateBox.Text = Exact(male);
            femaleRateBox.Text = Exact(female);
            overtimeRateBox.Text = Exact(overtime);
            loading = false;
            rateControlsDirty = loadedRates == null || !loadedRates.IsConfigured;
            saveRatesButton.IsEnabled = accountBox.SelectedItem is AccountChoice;
        }

        private void Input_TextChanged(object sender, TextChangedEventArgs e)
        {
            if (loading) return;
            RefreshRateDirtyState();
            UpdateCalculationPreview();
        }

        private void RefreshRateDirtyState()
        {
            if (loadedRates == null || !loadedRates.IsConfigured)
                rateControlsDirty = true;
            else if (TryNumber(maleRateBox.Text, out decimal male) && TryNumber(femaleRateBox.Text, out decimal female) &&
                TryNumber(overtimeRateBox.Text, out decimal overtime))
                rateControlsDirty = male != loadedRates.MaleDailyRate || female != loadedRates.FemaleDailyRate || overtime != loadedRates.OvertimeHourlyRate;
            else rateControlsDirty = true;
            saveRatesButton.IsEnabled = accountBox.SelectedItem is AccountChoice;
        }

        private void SaveRates_Click(object sender, RoutedEventArgs e)
        {
            var selected = accountBox.SelectedItem as AccountChoice;
            if (selected == null) { statusText.Text = "ابتدا یک طرف حساب یا کارگاه انتخاب کنید."; return; }
            if (!TryNumber(maleRateBox.Text, out decimal male) || !TryNumber(femaleRateBox.Text, out decimal female) ||
                !TryNumber(overtimeRateBox.Text, out decimal overtime) || male < 0 || female < 0 || overtime < 0)
            {
                statusText.Text = "هر سه نرخ را به‌صورت عدد نامنفی و بدون جداکنندهٔ هزارگان وارد کنید.";
                return;
            }
            try
            {
                string backup = WorkLogService.SaveRates(selected.Code, male, female, overtime);
                loadedRates = WorkLogService.ReadRates(selected.Code);
                rateControlsDirty = false;
                UpdateCalculationPreview();
                statusText.Text = "نرخ‌ها ذخیره شد. پشتیبان پیش از تغییر: " + System.IO.Path.GetFileName(backup);
            }
            catch (Exception ex) { statusText.Text = "ذخیرهٔ نرخ‌ها انجام نشد: " + ex.Message; }
        }

        private void SaveEntry_Click(object sender, RoutedEventArgs e)
        {
            if (!TryBuildEntry(out WorkLogEntry entry, out string error))
            {
                statusText.Text = error;
                return;
            }
            try
            {
                entry.Id = editingId;
                string backup = WorkLogService.SaveEntry(entry);
                editingId = entry.Id;
                RefreshEntries(editingId);
                statusText.Text = "ردیف کارکرد با نرخ‌های ثبت‌شده ذخیره شد. پشتیبان: " + System.IO.Path.GetFileName(backup);
                UpdateCalculationPreview();
            }
            catch (Exception ex) { statusText.Text = "ثبت ردیف انجام نشد: " + ex.Message; }
        }

        private bool TryBuildEntry(out WorkLogEntry entry, out string error)
        {
            entry = null;
            error = "";
            var selected = accountBox.SelectedItem as AccountChoice;
            if (selected == null) { error = "ابتدا طرف حساب یا کارگاه را انتخاب کنید."; return false; }
            if (loadedRates == null || !loadedRates.IsConfigured)
            { error = "برای این حساب نرخ‌ها ثبت نشده‌اند؛ ابتدا سه نرخ را ذخیره کنید."; return false; }
            if (rateControlsDirty)
            { error = "نرخ‌ها نسبت به مقدار ذخیره‌شده تغییر کرده‌اند؛ ابتدا آن‌ها را ذخیره کنید یا بازخوانی کنید."; return false; }
            if (!TryCount(menBox.Text, out int men) || !TryCount(womenBox.Text, out int women))
            { error = "تعداد مرد و زن باید عدد صحیح نامنفی باشد."; return false; }
            if (!TryNumber(overtimeBox.Text, out decimal overtime))
            { error = "ساعات اضافه‌کاری باید عدد نامنفی باشد؛ مقدار ۰٫۲۵ یعنی یک‌چهارم ساعت."; return false; }
            DateTime date;
            try { date = WorkLogService.ParseDate(dateBox.Text); }
            catch (FormatException ex) { error = ex.Message; return false; }
            try
            {
                WorkLogService.CalculateTotal(men, women, overtime,
                    loadedRates.MaleDailyRate, loadedRates.FemaleDailyRate, loadedRates.OvertimeHourlyRate);
            }
            catch (Exception ex) when (ex is ArgumentOutOfRangeException || ex is OverflowException)
            { error = ex.Message; return false; }
            entry = new WorkLogEntry
            {
                Id = editingId,
                WorkDate = date,
                AccountCode = selected.Code,
                MenCount = men,
                WomenCount = women,
                OvertimeHours = overtime,
                Notes = notesBox.Text
            };
            return true;
        }

        private void UpdateCalculationPreview()
        {
            if (!TryNumber(maleRateBox.Text, out decimal male) || !TryNumber(femaleRateBox.Text, out decimal female) ||
                !TryNumber(overtimeRateBox.Text, out decimal overtimeRate) || !TryCount(menBox.Text, out int men) ||
                !TryCount(womenBox.Text, out int women) || !TryNumber(overtimeBox.Text, out decimal overtimeHours))
            {
                totalText.Text = "جمع ردیف: مقدار نامعتبر";
                saveEntryButton.IsEnabled = false;
                return;
            }
            try
            {
                decimal total = WorkLogService.CalculateTotal(men, women, overtimeHours, male, female, overtimeRate);
                string currency = Database.GetSetting("CurrencyUnit", "تومان");
                totalText.Text = "جمع ردیف: " + PersianText.Digits(total.ToString("0.############################", CultureInfo.InvariantCulture)) + " " + currency;
                bool hasAccount = accountBox.SelectedItem is AccountChoice;
                bool ratesReady = loadedRates != null && loadedRates.IsConfigured && !rateControlsDirty;
                bool hasValidDate;
                try { WorkLogService.ParseDate(dateBox.Text); hasValidDate = true; }
                catch { hasValidDate = false; }
                saveEntryButton.IsEnabled = hasAccount && ratesReady && hasValidDate;
            }
            catch (Exception ex) when (ex is ArgumentOutOfRangeException || ex is OverflowException)
            {
                totalText.Text = ex is ArgumentOutOfRangeException ? "اضافه‌کاری باید با گام ۰٫۲۵ ساعت باشد." : "جمع از محدودهٔ عدد اعشاری خارج است.";
                saveEntryButton.IsEnabled = false;
            }
        }

        private void ClearEntryForm()
        {
            editingId = 0;
            loading = true;
            dateBox.Text = PersianText.Digits(JalaliDate.Format(DateTime.Today));
            menBox.Text = "0";
            womenBox.Text = "0";
            overtimeBox.Text = "0";
            notesBox.Text = "";
            entriesGrid.SelectedItem = null;
            loading = false;
            statusText.Text = "فرم برای ردیف تازه آماده شد؛ تاریخ و طرف حساب را بازبینی کنید.";
            UpdateCalculationPreview();
        }

        private void RefreshEntries(long selectId = 0)
        {
            DataTable table = WorkLogService.LoadEntries();
            entriesGrid.ItemsSource = table.DefaultView;
            if (selectId > 0)
            {
                DataRowView selected = table.DefaultView.Cast<DataRowView>()
                    .FirstOrDefault(row => Convert.ToInt64(row["شناسه"], CultureInfo.InvariantCulture) == selectId);
                if (selected != null) entriesGrid.SelectedItem = selected;
            }
        }

        private void EntriesGrid_AutoGeneratingColumn(object sender, DataGridAutoGeneratingColumnEventArgs e)
        {
            e.Column.Header = e.PropertyName;
            e.Column.Width = e.PropertyName == "جمع ردیف" ? new DataGridLength(145) :
                e.PropertyName == "شرح" ? new DataGridLength(2, DataGridLengthUnitType.Star) :
                new DataGridLength(1, DataGridLengthUnitType.Star);
            e.Column.MinWidth = 72;
            if (e.Column is DataGridTextColumn text)
            {
                var style = new Style(typeof(TextBlock));
                style.Setters.Add(new Setter(FrameworkElement.VerticalAlignmentProperty, VerticalAlignment.Center));
                text.ElementStyle = style;
            }
        }

        private void EntriesGrid_SelectionChanged(object sender, SelectionChangedEventArgs e)
        {
            if (loading || !(entriesGrid.SelectedItem is DataRowView row)) return;
            loading = true;
            editingId = Convert.ToInt64(row["شناسه"], CultureInfo.InvariantCulture);
            dateBox.Text = Convert.ToString(row["تاریخ"], CultureInfo.InvariantCulture);
            accountBox.SelectedValue = Convert.ToString(row["کد حساب"], CultureInfo.InvariantCulture);
            menBox.Text = PersianText.Digits(Convert.ToString(row["تعداد مرد"], CultureInfo.InvariantCulture));
            womenBox.Text = PersianText.Digits(Convert.ToString(row["تعداد زن"], CultureInfo.InvariantCulture));
            overtimeBox.Text = PersianText.Digits(Convert.ToString(row["ساعات اضافه‌کاری"], CultureInfo.InvariantCulture));
            notesBox.Text = Convert.ToString(row["شرح"], CultureInfo.InvariantCulture);
            loading = false;
            LoadRatesForSelectedAccount();
            statusText.Text = "ردیف انتخاب‌شده برای ویرایش بارگذاری شد؛ نرخ فعلی این حساب در محاسبهٔ ویرایش استفاده می‌شود.";
            UpdateCalculationPreview();
        }

        private static bool TryNumber(string text, out decimal value)
        {
            return LocalizedNumberParser.TryParseDecimal(text ?? "", out value) && value >= 0m;
        }

        private static bool TryCount(string text, out int value)
        {
            value = 0;
            if (!LocalizedNumberParser.TryParseDecimal(text ?? "", out decimal parsed) || parsed < 0m ||
                parsed != decimal.Truncate(parsed) || parsed > int.MaxValue) return false;
            value = decimal.ToInt32(parsed);
            return true;
        }

        private static string Exact(decimal value) => value.ToString("0.############################", CultureInfo.InvariantCulture);
    }
}
