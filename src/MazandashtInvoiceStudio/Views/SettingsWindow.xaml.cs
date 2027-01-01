using System;
using System.Collections.Generic;
using System.Collections.ObjectModel;
using System.Globalization;
using System.Linq;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Data;
using Microsoft.Win32;
using MazandashtInvoiceStudio.Core;
using MazandashtInvoiceStudio.Services;

namespace MazandashtInvoiceStudio
{
    public partial class SettingsWindow : WorkspaceView
    {
        private sealed class PrintPaperProfile
        {
            internal string Orientation, FontSize, TitleFontSize, RowPadding, Margin, SectionGap, SignatureGap, FitOnePage, ColumnWidths;
        }

        private readonly ObservableCollection<CurrencyDisplayRate> currencyDisplayRates = new ObservableCollection<CurrencyDisplayRate>();
        private readonly Dictionary<string, string> operationProfileDrafts = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
        private readonly Dictionary<string, PrintPaperProfile> printPaperProfileDrafts = new Dictionary<string, PrintPaperProfile>(StringComparer.OrdinalIgnoreCase);
        private bool loadingOperationProfile, loadingPrintPaperProfile;

        public SettingsWindow()
        {
            InitializeComponent();
            NumericSpinner.ConfigureVector(ColumnWidthsBox, 1m, 12m, 400m);
            ColumnWidthsBox.ToolTip = "برای ویرایش هر عرض، نشانگر را داخل عدد بگذارید و از فلش‌های بالا/پایین یا کلیدهای ↑/↓ استفاده کنید؛ هر یک از ۸ عدد مستقل می‌ماند.";
            RegisterOperationBookCombo.SelectedIndex = 0;
            SaleTitleBox.Text=Database.GetSetting("SalePrintTitle","فاکتور فروش");
            PurchaseTitleBox.Text=Database.GetSetting("PurchasePrintTitle","فاکتور خرید");
            IssuerBox.Text = Database.GetSetting("IssuerName", "مازندشت");
            SloganBox.Text=Database.GetSetting("IssuerSlogan","دقت در وزن، شفافیت در حساب");
            IssuerDescriptionBox.Text=Database.GetSetting("IssuerDescription","همراه شما در خرید و فروش شفاف و دقیق محصولات کشاورزی.");
            SubtitleBox.Text = Database.GetSetting("IssuerSubtitle", "فاکتور فروش / خرید");
            IssuerDetailsBox.Text=Database.GetSetting("IssuerDetails","");
            AddressBox.Text = Database.GetSetting("IssuerAddress", "");
            PhoneBox.Text = Database.GetSetting("IssuerPhone", "");
            FooterBox.Text = Database.GetSetting("FooterText", "");
            ArchiveBox.Text = Database.GetSetting("ArchivePath", "");
            OrientationCombo.SelectedValue=Database.GetSetting("PrintOrientation","Portrait");
            PaperWidthBox.Text=Database.GetSetting("PrintWidthMm","210");PaperHeightBox.Text=Database.GetSetting("PrintHeightMm","297");
            SectionGapBox.Text=Database.GetSetting("PrintSectionGapMm","2");SignatureGapBox.Text=Database.GetSetting("PrintSignatureGapMm","12");SelectPaginationMode(ReadBool("PrintFitOnePage",false));
            FontBox.Text = Database.GetSetting("PrintFontSize", "10");
            TitleFontBox.Text = Database.GetSetting("PrintTitleFontSize", "19");
            PaddingBox.Text = Database.GetSetting("PrintRowPadding", "2");
            MarginBox.Text = Database.GetSetting("PrintMarginMm", "12");
            Select(PaperCombo, Database.GetSetting("PrintPaper", "A4"));
            CustomPaperSizePanel.Visibility = Convert.ToString((PaperCombo.SelectedItem as ComboBoxItem)?.Content) == "Custom" ? Visibility.Visible : Visibility.Collapsed;
            InitializeCurrencyDisplaySettings();
            LoadColumnWidths();

            ShowBasketCountCheck.IsChecked = ReadBool("PrintShowBasketCount", true);
            ShowGrossWeightCheck.IsChecked = ReadBool("PrintShowGrossWeight", true);
            ShowUnitPriceCheck.IsChecked = ReadBool("PrintShowUnitPrice", true);
            ShowAmountCheck.IsChecked = ReadBool("PrintShowAmount", true);
            ShowPaymentsCheck.IsChecked = ReadBool("PrintShowPayments", true);
            ShowCustomerPhoneCheck.IsChecked = ReadBool("PrintShowCustomerPhone", true);
            ShowNotesCheck.IsChecked = ReadBool("PrintShowNotes", true);
            ShowSignaturesCheck.IsChecked = ReadBool("PrintShowSignatures", true);
        }

        private void InitializeCurrencyDisplaySettings()
        {
            List<CurrencyDisplayRate> initialRates;
            string invalidRatesMessage = null;
            try { initialRates = CurrencyDisplayService.LoadRates(); }
            catch (Exception ex)
            {
                initialRates = CurrencyDisplayService.DefaultRates();
                invalidRatesMessage = ex.Message;
            }
            foreach (CurrencyDisplayRate rate in initialRates)
                currencyDisplayRates.Add(new CurrencyDisplayRate { Name = rate.Name, RialPerUnit = rate.RialPerUnit });
            CurrencyRatesGrid.ItemsSource = currencyDisplayRates;
            CurrencyRatesGrid.CellEditEnding += (sender, args) => Dispatcher.BeginInvoke(new Action(() =>
                RefreshCurrencyUnitChoices(CurrencyCombo.Text)));
            DataGridTextColumn rateColumn = CurrencyRatesGrid.Columns.OfType<DataGridTextColumn>().Skip(1).FirstOrDefault();
            if (rateColumn != null)
            {
                var binding = new Binding(nameof(CurrencyDisplayRate.RialPerUnit))
                {
                    Mode = BindingMode.TwoWay,
                    Converter = new LocalizedNumberConverter(),
                    UpdateSourceTrigger = UpdateSourceTrigger.LostFocus,
                    ValidatesOnExceptions = true,
                    NotifyOnValidationError = true
                };
                binding.ValidationRules.Add(new LocalizedNumberValidationRule());
                rateColumn.Binding = binding;
            }
            RefreshCurrencyUnitChoices(Database.GetSetting("CurrencyUnit", "تومان"));
            AddCurrencyRateButton.Click += (sender, args) =>
            {
                var rate = new CurrencyDisplayRate { Name = "", RialPerUnit = 1m };
                currencyDisplayRates.Add(rate);
                CurrencyRatesGrid.SelectedItem = rate;
                CurrencyRatesGrid.ScrollIntoView(rate);
                CurrencyRatesGrid.CurrentCell = new DataGridCellInfo(rate, CurrencyRatesGrid.Columns[0]);
                CurrencyRatesGrid.BeginEdit();
            };
            RemoveCurrencyRateButton.Click += (sender, args) =>
            {
                var selected = CurrencyRatesGrid.SelectedItem as CurrencyDisplayRate;
                if (selected == null) { UiNotice.Show("ابتدا ردیف ارز نمایشی را انتخاب کنید."); return; }
                if (string.Equals((selected.Name ?? "").Trim(), "ریال", StringComparison.Ordinal))
                { UiNotice.Show("ریال واحد پایه است و قابل حذف نیست."); return; }
                string previous = CurrencyCombo.Text;
                currencyDisplayRates.Remove(selected);
                RefreshCurrencyUnitChoices(previous);
            };
            if (!string.IsNullOrWhiteSpace(invalidRatesMessage))
                UiNotice.Show("نرخ‌های ذخیره‌شده قابل خواندن نبودند؛ نرخ‌های پیش‌فرض برای اصلاح بارگذاری شدند. پس از بازبینی، تنظیمات را ذخیره کنید.\n" + invalidRatesMessage,
                    "بازیابی تنظیمات ارز", MessageBoxButton.OK, MessageBoxImage.Warning);
        }

        private void RefreshCurrencyUnitChoices(string preferred)
        {
            string[] names = currencyDisplayRates.Where(rate => !string.IsNullOrWhiteSpace(rate.Name))
                .Select(rate => rate.Name.Trim()).Distinct(StringComparer.OrdinalIgnoreCase).ToArray();
            CurrencyCombo.ItemsSource = names;
            string selected = names.FirstOrDefault(name => string.Equals(name, preferred, StringComparison.OrdinalIgnoreCase)) ??
                names.FirstOrDefault(name => string.Equals(name, "تومان", StringComparison.Ordinal)) ??
                names.FirstOrDefault(name => string.Equals(name, "ریال", StringComparison.Ordinal)) ?? names.FirstOrDefault();
            CurrencyCombo.SelectedItem = selected;
            CurrencyCombo.Text = selected ?? "";
        }

        private bool ReadBool(string key, bool fallback)
        {
            bool value;
            return bool.TryParse(Database.GetSetting(key, fallback.ToString()), out value) ? value : fallback;
        }

        private static void Select(ComboBox combo, string value)
        {
            foreach (ComboBoxItem item in combo.Items)
            {
                if (string.Equals(Convert.ToString(item.Content), value, StringComparison.OrdinalIgnoreCase))
                {
                    combo.SelectedItem = item;
                    return;
                }
            }
            combo.SelectedIndex = 0;
        }

        private static void SelectByTag(ComboBox combo, string tag)
        {
            foreach (ComboBoxItem item in combo.Items)
            {
                if (string.Equals(Convert.ToString(item.Tag, CultureInfo.InvariantCulture), tag, StringComparison.OrdinalIgnoreCase))
                {
                    combo.SelectedItem = item;
                    return;
                }
            }
            combo.SelectedIndex = 0;
        }

        private void SelectPaginationMode(bool fitOnePage)
        {
            SelectByTag(PaginationModeCombo, fitOnePage ? "FitOnePage" : "MultiPage");
        }

        private bool IsFitOnePageSelected()
        {
            return string.Equals(Convert.ToString(PaginationModeCombo.SelectedValue, CultureInfo.InvariantCulture),
                "FitOnePage", StringComparison.OrdinalIgnoreCase);
        }

        private string PaperSetting(string key, string paper, string fallback)
        {
            string configured = Database.GetSetting(PrintColumnLayout.PaperProfileSettingKey(key, paper), "");
            return string.IsNullOrWhiteSpace(configured) ? Database.GetSetting(key, fallback) : configured;
        }

        private PrintPaperProfile ReadPaperProfile(string paper)
        {
            string configuredWidths = Database.GetSetting(PrintColumnLayout.SettingKey(paper), "");
            return new PrintPaperProfile
            {
                Orientation = PaperSetting("PrintOrientation", paper, "Portrait"),
                FontSize = PaperSetting("PrintFontSize", paper, "10"),
                TitleFontSize = PaperSetting("PrintTitleFontSize", paper, "19"),
                RowPadding = PaperSetting("PrintRowPadding", paper, "2"),
                Margin = PaperSetting("PrintMarginMm", paper, "12"),
                SectionGap = PaperSetting("PrintSectionGapMm", paper, "2"),
                SignatureGap = PaperSetting("PrintSignatureGapMm", paper, "12"),
                FitOnePage = PaperSetting("PrintFitOnePage", paper, "False"),
                ColumnWidths = NormalizeColumnWidthsForPaper(configuredWidths, paper)
            };
        }

        private static string NormalizeColumnWidthsForPaper(string configuredWidths, string paper)
        {
            double[] values = PrintColumnLayout.Parse(configuredWidths, PrintColumnLayout.DefaultWidths(paper));
            return string.Join(",", values.Select(value => value.ToString("0.##", CultureInfo.InvariantCulture)));
        }

        private PrintPaperProfile CapturePaperProfile()
        {
            string widths = ColumnWidthsBox == null ? "" : ColumnWidthsBox.Text;
            return new PrintPaperProfile
            {
                Orientation = Convert.ToString(OrientationCombo.SelectedValue, CultureInfo.InvariantCulture) ?? "Portrait",
                FontSize = FontBox.Text, TitleFontSize = TitleFontBox.Text, RowPadding = PaddingBox.Text, Margin = MarginBox.Text,
                SectionGap = SectionGapBox.Text, SignatureGap = SignatureGapBox.Text,
                FitOnePage = IsFitOnePageSelected().ToString(CultureInfo.InvariantCulture), ColumnWidths = widths
            };
        }

        private void ApplyPaperProfile(PrintPaperProfile profile)
        {
            if (profile == null) return;
            loadingPrintPaperProfile = true;
            try
            {
                OrientationCombo.SelectedValue = profile.Orientation;
                FontBox.Text = profile.FontSize;
                TitleFontBox.Text = profile.TitleFontSize;
                PaddingBox.Text = profile.RowPadding;
                MarginBox.Text = profile.Margin;
                SectionGapBox.Text = profile.SectionGap;
                SignatureGapBox.Text = profile.SignatureGap;
                SelectPaginationMode(bool.TryParse(profile.FitOnePage, out bool fit) && fit);
                ColumnWidthsBox.Text = profile.ColumnWidths;
            }
            finally { loadingPrintPaperProfile = false; }
        }

        private void LoadColumnWidths()
        {
            string paper = Convert.ToString((PaperCombo.SelectedItem as ComboBoxItem)?.Content);
            if (printPaperProfileDrafts.TryGetValue(paper, out PrintPaperProfile draft))
            {
                ColumnWidthsBox.Text = draft.ColumnWidths;
                return;
            }
            string configured = Database.GetSetting(PrintColumnLayout.SettingKey(paper), "");
            ColumnWidthsBox.Text = NormalizeColumnWidthsForPaper(configured, paper);
        }

        private void PaperCombo_SelectionChanged(object sender, SelectionChangedEventArgs e)
        {
            if (loadingPrintPaperProfile) return;
            string previousPaper = e.RemovedItems.OfType<ComboBoxItem>()
                .Select(item => Convert.ToString(item.Content, CultureInfo.InvariantCulture))
                .FirstOrDefault(value => !string.IsNullOrWhiteSpace(value));
            if (!string.IsNullOrWhiteSpace(previousPaper))
                printPaperProfileDrafts[previousPaper] = CapturePaperProfile();

            string paper = Convert.ToString((PaperCombo.SelectedItem as ComboBoxItem)?.Content);
            if (CustomPaperSizePanel != null)
                CustomPaperSizePanel.Visibility = paper == "Custom" ? Visibility.Visible : Visibility.Collapsed;
            if (string.IsNullOrWhiteSpace(paper)) return;
            if (!printPaperProfileDrafts.TryGetValue(paper, out PrintPaperProfile profile))
                profile = ReadPaperProfile(paper);
            ApplyPaperProfile(profile);
        }

        private void RegisterOperationBookCombo_SelectionChanged(object sender, SelectionChangedEventArgs e)
        {
            if (loadingOperationProfile || RegisterOperationTypesBox == null) return;
            string previousCode = e.RemovedItems.OfType<ComboBoxItem>()
                .Select(item => Convert.ToString(item.Tag, CultureInfo.InvariantCulture))
                .FirstOrDefault(code => !string.IsNullOrWhiteSpace(code));
            if (!string.IsNullOrWhiteSpace(previousCode))
                operationProfileDrafts[previousCode] = RegisterOperationTypesBox.Text ?? "";

            string registerCode = Convert.ToString((RegisterOperationBookCombo.SelectedItem as ComboBoxItem)?.Tag, CultureInfo.InvariantCulture);
            if (string.IsNullOrWhiteSpace(registerCode)) return;
            loadingOperationProfile = true;
            try
            {
                RegisterOperationTypesBox.Text = operationProfileDrafts.TryGetValue(registerCode, out string draft)
                    ? draft
                    : string.Join(Environment.NewLine, OperationalRegisterOperationSettings.Load(registerCode));
            }
            finally { loadingOperationProfile = false; }
        }

        private Dictionary<string, string> ValidateOperationProfiles()
        {
            var validated = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
            foreach (ComboBoxItem item in RegisterOperationBookCombo.Items.OfType<ComboBoxItem>())
            {
                string code = Convert.ToString(item.Tag, CultureInfo.InvariantCulture);
                string text = string.Equals(code, Convert.ToString((RegisterOperationBookCombo.SelectedItem as ComboBoxItem)?.Tag, CultureInfo.InvariantCulture), StringComparison.OrdinalIgnoreCase)
                    ? RegisterOperationTypesBox.Text
                    : operationProfileDrafts.TryGetValue(code, out string draft) ? draft : string.Join(Environment.NewLine, OperationalRegisterOperationSettings.Load(code));
                validated[code] = OperationalRegisterOperationSettings.Validate(code, text);
            }
            return validated;
        }

        private bool TryNumber(TextBox box, string title, out decimal value)
        {
            if (LocalizedNumberParser.TryParseDecimal(box.Text, out value)) return true;
            UiNotice.Show("مقدار «" + title + "» معتبر نیست.", "ورودی نامعتبر",
                MessageBoxButton.OK, MessageBoxImage.Warning);
            box.Focus();
            box.SelectAll();
            return false;
        }

        private static bool TryNormalizeColumnWidths(string text, out string normalized, out string error)
        {
            normalized = "";
            error = "";
            string[] parts = (text ?? "").Split(',');
            if (parts.Length != 8)
            {
                error = "باید دقیقاً ۸ عرض ستون وارد شود؛ مثال: 34,180,58,58,70,75,72,88";
                return false;
            }
            var values = new decimal[8];
            for (int i = 0; i < parts.Length; i++)
            {
                if (!LocalizedNumberParser.TryParseDecimal(parts[i], out values[i]) || values[i] < 12m || values[i] > 400m)
                {
                    error = "هر عرض ستون باید بین ۱۲ تا ۴۰۰ واحد نسبی باشد.";
                    return false;
                }
            }
            normalized = string.Join(",", values.Select(value => value.ToString(CultureInfo.InvariantCulture)));
            return true;
        }

        private bool TryColumnWidths(out string normalized)
        {
            if (TryNormalizeColumnWidths(ColumnWidthsBox.Text, out normalized, out string error)) return true;
            UiNotice.Show(error);
            ColumnWidthsBox.Focus();
            ColumnWidthsBox.SelectAll();
            return false;
        }

        private static bool TryNormalizePrintProfile(string paper, PrintPaperProfile profile, out PrintPaperProfile normalized, out string error)
        {
            normalized = null;
            error = "";
            if (profile == null) { error = "قالب چاپ خالی است."; return false; }
            if (profile.Orientation != "Portrait" && profile.Orientation != "Landscape")
            { error = "جهت چاپ باید عمودی یا افقی باشد."; return false; }

            decimal font, titleFont, padding, margin, sectionGap, signatureGap;
            if (!LocalizedNumberParser.TryParseDecimal(profile.FontSize, out font) || font < 8m || font > 16m)
            { error = "اندازه قلم متن باید بین ۸ تا ۱۶ باشد."; return false; }
            if (!LocalizedNumberParser.TryParseDecimal(profile.TitleFontSize, out titleFont) || titleFont < 14m || titleFont > 28m)
            { error = "اندازه عنوان باید بین ۱۴ تا ۲۸ باشد."; return false; }
            if (!LocalizedNumberParser.TryParseDecimal(profile.RowPadding, out padding) || padding < 0m || padding > 8m)
            { error = "فاصله داخلی ردیف باید بین صفر تا ۸ باشد."; return false; }
            if (!LocalizedNumberParser.TryParseDecimal(profile.Margin, out margin) || margin < 8m || margin > 22m)
            { error = "حاشیه صفحه باید بین ۸ تا ۲۲ میلی‌متر باشد."; return false; }
            if (!LocalizedNumberParser.TryParseDecimal(profile.SectionGap, out sectionGap) || sectionGap < 0m || sectionGap > 12m)
            { error = "فاصله بخش‌ها باید بین صفر تا ۱۲ میلی‌متر باشد."; return false; }
            if (!LocalizedNumberParser.TryParseDecimal(profile.SignatureGap, out signatureGap) || signatureGap < 5m || signatureGap > 30m)
            { error = "فضای امضا باید بین ۵ تا ۳۰ میلی‌متر باشد."; return false; }
            if (!bool.TryParse(profile.FitOnePage, out bool fitOnePage))
            { error = "حالت صفحه‌بندی فاکتور نامعتبر است."; return false; }
            if (!TryNormalizeColumnWidths(profile.ColumnWidths, out string widths, out error)) return false;

            normalized = new PrintPaperProfile
            {
                Orientation = profile.Orientation,
                FontSize = font.ToString(CultureInfo.InvariantCulture),
                TitleFontSize = titleFont.ToString(CultureInfo.InvariantCulture),
                RowPadding = padding.ToString(CultureInfo.InvariantCulture),
                Margin = margin.ToString(CultureInfo.InvariantCulture),
                SectionGap = sectionGap.ToString(CultureInfo.InvariantCulture),
                SignatureGap = signatureGap.ToString(CultureInfo.InvariantCulture),
                FitOnePage = fitOnePage.ToString(CultureInfo.InvariantCulture),
                ColumnWidths = widths
            };
            return true;
        }

        private bool TryCollectPrintPaperProfiles(string selectedPaper, string currentColumnWidths, out Dictionary<string, PrintPaperProfile> profiles)
        {
            profiles = new Dictionary<string, PrintPaperProfile>(StringComparer.OrdinalIgnoreCase);
            var sources = new Dictionary<string, PrintPaperProfile>(printPaperProfileDrafts, StringComparer.OrdinalIgnoreCase);
            foreach (string paper in new[] { "A4", "A5", "A3", "Letter", "Custom" })
                if (!sources.ContainsKey(paper)) sources[paper] = ReadPaperProfile(paper);
            PrintPaperProfile current = CapturePaperProfile();
            current.ColumnWidths = currentColumnWidths;
            sources[selectedPaper] = current;
            foreach (KeyValuePair<string, PrintPaperProfile> pair in sources)
            {
                if (!TryNormalizePrintProfile(pair.Key, pair.Value, out PrintPaperProfile normalized, out string error))
                {
                    UiNotice.Show("تنظیمات قالب «" + pair.Key + "» ذخیره نشد: " + error, "قالب چاپ نامعتبر",
                        MessageBoxButton.OK, MessageBoxImage.Warning);
                    return false;
                }
                profiles[pair.Key] = normalized;
            }
            return true;
        }

        private void Save_Click(object sender, RoutedEventArgs e)
        {
            decimal font;
            decimal titleFont;
            decimal padding;
            decimal margin;
            decimal pw,ph,sg,sign;
            if(!TryNumber(PaperWidthBox,"عرض کاغذ",out pw)||!TryNumber(PaperHeightBox,"ارتفاع کاغذ",out ph)||pw<80||pw>500||ph<80||ph>700||!TryNumber(SectionGapBox,"فاصله بخش",out sg)||sg<0||sg>12||!TryNumber(SignatureGapBox,"فضای امضا",out sign)||sign<5||sign>30){UiNotice.Show("ابعاد کاغذ، فاصله بخش‌ها یا فضای امضا معتبر نیست.");return;}
            string columnWidths;
            if (!TryNumber(FontBox, "اندازه قلم", out font) || font < 8m || font > 16m ||
                !TryNumber(TitleFontBox, "اندازه عنوان", out titleFont) || titleFont < 14m || titleFont > 28m ||
                !TryNumber(PaddingBox, "فاصله ردیف", out padding) || padding < 0m || padding > 8m ||
                !TryNumber(MarginBox, "حاشیه صفحه", out margin) || margin < 8m || margin > 22m ||
                !TryColumnWidths(out columnWidths))
            {
                UiNotice.Show("مقادیر قالب چاپ خارج از محدوده مجاز هستند.",
                    "تنظیمات نامعتبر", MessageBoxButton.OK, MessageBoxImage.Warning);
                return;
            }

            if (PaperCombo.SelectedItem == null || string.IsNullOrWhiteSpace(CurrencyCombo.Text))
            {
                UiNotice.Show("اندازه کاغذ و واحد نمایشی را انتخاب کنید.");
                return;
            }
            string selectedPaper = Convert.ToString(((ComboBoxItem)PaperCombo.SelectedItem).Content);
            if (!TryCollectPrintPaperProfiles(selectedPaper, columnWidths, out Dictionary<string, PrintPaperProfile> printProfilesToSave)) return;

            Dictionary<string, string> validatedOperationProfiles;
            try { validatedOperationProfiles = ValidateOperationProfiles(); }
            catch (Exception ex)
            {
                UiNotice.Show("فهرست نوع عملیات ذخیره نشد: " + ex.Message, "نوع عملیات نامعتبر", MessageBoxButton.OK, MessageBoxImage.Warning);
                return;
            }

            if (!CurrencyRatesGrid.CommitEdit(DataGridEditingUnit.Cell, true) || !CurrencyRatesGrid.CommitEdit(DataGridEditingUnit.Row, true))
            {
                UiNotice.Show("ویرایش نرخ ارز نمایشی کامل نیست؛ سلول انتخاب‌شده را ثبت یا اصلاح کنید.", "نرخ ارز نامعتبر");
                return;
            }
            List<CurrencyDisplayRate> validatedDisplayRates;
            try { validatedDisplayRates = CurrencyDisplayService.ValidateRates(currencyDisplayRates); }
            catch (Exception ex)
            {
                UiNotice.Show("تنظیمات نرخ ارز ذخیره نشد: " + ex.Message, "نرخ ارز نامعتبر");
                return;
            }
            string selectedDisplayUnit = (CurrencyCombo.Text ?? "").Trim();
            if (!validatedDisplayRates.Any(rate => string.Equals(rate.Name, selectedDisplayUnit, StringComparison.OrdinalIgnoreCase)))
            {
                UiNotice.Show("واحد نمایشی پیش‌فرض باید یکی از ارزهای تعریف‌شده باشد.", "واحد نمایشی نامعتبر");
                return;
            }
            try
            {
                CurrencyDisplayService.SaveRates(validatedDisplayRates);
                Database.SetSetting("CurrencyUnit", selectedDisplayUnit);
                RefreshCurrencyUnitChoices(selectedDisplayUnit);
            }
            catch (Exception ex)
            {
                UiNotice.Show("ذخیرهٔ تنظیمات ارز کامل نشد: " + ex.Message, "خطای تنظیمات ارز");
                return;
            }

            Database.SetSetting("SalePrintTitle",SaleTitleBox.Text.Trim());
            Database.SetSetting("PurchasePrintTitle",PurchaseTitleBox.Text.Trim());
            Database.SetSetting("IssuerSlogan",SloganBox.Text.Trim());
            Database.SetSetting("IssuerName", IssuerBox.Text.Trim());
            Database.SetSetting("IssuerDescription", IssuerDescriptionBox.Text.Trim());
            Database.SetSetting("IssuerSubtitle", SubtitleBox.Text.Trim());
            Database.SetSetting("IssuerDetails",IssuerDetailsBox.Text.Trim());
            Database.SetSetting("IssuerAddress", AddressBox.Text.Trim());
            Database.SetSetting("IssuerPhone", PhoneBox.Text.Trim());
            ContactDirectoryService.SyncIssuerFromSettings();
            Database.SetSetting("FooterText", FooterBox.Text.Trim());
            Database.SetSetting("ArchivePath", ArchiveBox.Text.Trim());
            Database.SetSetting("PrintOrientation",Convert.ToString(OrientationCombo.SelectedValue));
            Database.SetSetting("PrintWidthMm",pw.ToString(CultureInfo.InvariantCulture));Database.SetSetting("PrintHeightMm",ph.ToString(CultureInfo.InvariantCulture));Database.SetSetting("PrintSectionGapMm",sg.ToString(CultureInfo.InvariantCulture));Database.SetSetting("PrintSignatureGapMm",sign.ToString(CultureInfo.InvariantCulture));Database.SetSetting("PrintFitOnePage",IsFitOnePageSelected().ToString(CultureInfo.InvariantCulture));
            Database.SetSetting("PrintFontSize", font.ToString(CultureInfo.InvariantCulture));
            Database.SetSetting("PrintTitleFontSize", titleFont.ToString(CultureInfo.InvariantCulture));
            Database.SetSetting("PrintRowPadding", padding.ToString(CultureInfo.InvariantCulture));
            Database.SetSetting("PrintMarginMm", margin.ToString(CultureInfo.InvariantCulture));
            Database.SetSetting("PrintPaper", selectedPaper);
            foreach (KeyValuePair<string, PrintPaperProfile> profile in printProfilesToSave)
            {
                PrintPaperProfile value = profile.Value;
                Database.SetSetting(PrintColumnLayout.PaperProfileSettingKey("PrintOrientation", profile.Key), value.Orientation);
                Database.SetSetting(PrintColumnLayout.PaperProfileSettingKey("PrintFontSize", profile.Key), value.FontSize);
                Database.SetSetting(PrintColumnLayout.PaperProfileSettingKey("PrintTitleFontSize", profile.Key), value.TitleFontSize);
                Database.SetSetting(PrintColumnLayout.PaperProfileSettingKey("PrintRowPadding", profile.Key), value.RowPadding);
                Database.SetSetting(PrintColumnLayout.PaperProfileSettingKey("PrintMarginMm", profile.Key), value.Margin);
                Database.SetSetting(PrintColumnLayout.PaperProfileSettingKey("PrintSectionGapMm", profile.Key), value.SectionGap);
                Database.SetSetting(PrintColumnLayout.PaperProfileSettingKey("PrintSignatureGapMm", profile.Key), value.SignatureGap);
                Database.SetSetting(PrintColumnLayout.PaperProfileSettingKey("PrintFitOnePage", profile.Key), value.FitOnePage);
                Database.SetSetting(PrintColumnLayout.SettingKey(profile.Key), value.ColumnWidths);
                printPaperProfileDrafts[profile.Key] = value;
            }
            foreach (KeyValuePair<string, string> profile in validatedOperationProfiles)
                Database.SetSetting(OperationalRegisterOperationSettings.SettingKey(profile.Key), profile.Value);
            Database.SetSetting("PrintShowBasketCount", (ShowBasketCountCheck.IsChecked == true).ToString());
            Database.SetSetting("PrintShowGrossWeight", (ShowGrossWeightCheck.IsChecked == true).ToString());
            Database.SetSetting("PrintShowUnitPrice", (ShowUnitPriceCheck.IsChecked == true).ToString());
            Database.SetSetting("PrintShowAmount", (ShowAmountCheck.IsChecked == true).ToString());
            Database.SetSetting("PrintShowPayments", (ShowPaymentsCheck.IsChecked == true).ToString());
            Database.SetSetting("PrintShowCustomerPhone", (ShowCustomerPhoneCheck.IsChecked == true).ToString());
            Database.SetSetting("PrintShowNotes", (ShowNotesCheck.IsChecked == true).ToString());
            Database.SetSetting("PrintShowSignatures", (ShowSignaturesCheck.IsChecked == true).ToString());

            UiNotice.Show("تنظیمات ذخیره شد.", "موفق", MessageBoxButton.OK, MessageBoxImage.Information);
        }

        private void Backup_Click(object sender, RoutedEventArgs e)
        {
            try
            {
                string path = DatabaseBackupService.CreateBackup();
                UiNotice.Show("نسخه پشتیبان با موفقیت ایجاد شد:\n" + path,
                    "پشتیبان‌گیری", MessageBoxButton.OK, MessageBoxImage.Information);
            }
            catch (Exception ex)
            {
                UiNotice.Show("ایجاد نسخه پشتیبان ناموفق بود:\n" + ex.Message,
                    "خطای پشتیبان‌گیری", MessageBoxButton.OK, MessageBoxImage.Error);
            }
        }

        private void Restore_Click(object sender, RoutedEventArgs e)
        {
            var dialog = new OpenFileDialog
            {
                Title = "انتخاب نسخه پشتیبان SQLite",
                Filter = "SQLite backup (*.db)|*.db|All files (*.*)|*.*",
                CheckFileExists = true,
                Multiselect = false
            };
            if (dialog.ShowDialog(Application.Current.MainWindow) != true) return;

            var confirm = UiNotice.Show(
                "با بازیابی، اطلاعات فعلی با نسخه پشتیبان انتخاب‌شده جایگزین می‌شود. قبل از جایگزینی یک نسخه ایمنی از اطلاعات فعلی ساخته خواهد شد.\n\nآیا ادامه می‌دهید؟",
                "تأیید بازیابی", MessageBoxButton.YesNo, MessageBoxImage.Warning);
            if (confirm != MessageBoxResult.Yes) return;

            try
            {
                DatabaseBackupService.RestoreBackup(dialog.FileName, true);
                UiNotice.Show("بازیابی انجام شد. برای بارگذاری کامل اطلاعات بازیابی‌شده، نرم‌افزار را ببندید و دوباره اجرا کنید.",
                    "بازیابی موفق", MessageBoxButton.OK, MessageBoxImage.Information);
            }
            catch (Exception ex)
            {
                UiNotice.Show("بازیابی کامل نشد:\n" + ex.Message,
                    "خطای بازیابی", MessageBoxButton.OK, MessageBoxImage.Error);
            }
        }

        internal void RunPrintSettingsUiSmoke()
        {
            string previousPaper = Convert.ToString((PaperCombo.SelectedItem as ComboBoxItem)?.Content);
            PrintPaperProfile previousProfile = CapturePaperProfile();
            var previousDrafts = new Dictionary<string, PrintPaperProfile>(printPaperProfileDrafts, StringComparer.OrdinalIgnoreCase);
            try
            {
                foreach (string paper in new[] {"A4", "A5", "A3", "Letter", "Custom"})
                {
                    Select(PaperCombo, paper);
                    bool customVisible = CustomPaperSizePanel.Visibility == Visibility.Visible;
                    if (customVisible != (paper == "Custom"))
                        throw new InvalidOperationException("Custom paper dimensions were not shown only for the custom paper profile.");
                    PrintPaperProfile expectedProfile = previousDrafts.TryGetValue(paper, out PrintPaperProfile draft)
                        ? draft : ReadPaperProfile(paper);
                    if (!string.Equals(ColumnWidthsBox.Text, expectedProfile.ColumnWidths, StringComparison.Ordinal) ||
                        !string.Equals(FontBox.Text, expectedProfile.FontSize, StringComparison.Ordinal) ||
                        !string.Equals(TitleFontBox.Text, expectedProfile.TitleFontSize, StringComparison.Ordinal) ||
                        !string.Equals(PaddingBox.Text, expectedProfile.RowPadding, StringComparison.Ordinal) ||
                        !string.Equals(MarginBox.Text, expectedProfile.Margin, StringComparison.Ordinal) ||
                        !string.Equals(SectionGapBox.Text, expectedProfile.SectionGap, StringComparison.Ordinal) ||
                        !string.Equals(SignatureGapBox.Text, expectedProfile.SignatureGap, StringComparison.Ordinal) ||
                        !string.Equals(IsFitOnePageSelected().ToString(CultureInfo.InvariantCulture), expectedProfile.FitOnePage, StringComparison.OrdinalIgnoreCase) ||
                        !string.Equals(Convert.ToString(OrientationCombo.SelectedValue, CultureInfo.InvariantCulture), expectedProfile.Orientation, StringComparison.Ordinal))
                        throw new InvalidOperationException("The print settings editor did not load the selected paper's independent pagination/layout profile.");
                }

                Select(PaperCombo, "A4");
                printPaperProfileDrafts.Clear();
                var independentProfiles = new Dictionary<string, PrintPaperProfile>(StringComparer.OrdinalIgnoreCase);
                string[] papers = { "A4", "A5", "A3", "Letter", "Custom" };
                for (int index = 0; index < papers.Length; index++)
                {
                    string paper = papers[index];
                    independentProfiles[paper] = new PrintPaperProfile
                    {
                        Orientation = index % 2 == 0 ? "Portrait" : "Landscape",
                        FontSize = (8 + index).ToString(CultureInfo.InvariantCulture),
                        TitleFontSize = (14 + index).ToString(CultureInfo.InvariantCulture),
                        RowPadding = index.ToString(CultureInfo.InvariantCulture),
                        Margin = (8 + index).ToString(CultureInfo.InvariantCulture),
                        SectionGap = index.ToString(CultureInfo.InvariantCulture),
                        SignatureGap = (5 + index).ToString(CultureInfo.InvariantCulture),
                        FitOnePage = (index % 2 != 0).ToString(CultureInfo.InvariantCulture),
                        ColumnWidths = string.Join(",", Enumerable.Range(0, 8).Select(column => (12 + index + column).ToString(CultureInfo.InvariantCulture)))
                    };
                    printPaperProfileDrafts[paper] = independentProfiles[paper];
                }

                for (int index = 0; index < papers.Length; index++)
                {
                    string paper = papers[index];
                    if (index == 0) ApplyPaperProfile(independentProfiles[paper]);
                    else Select(PaperCombo, paper);
                    PrintPaperProfile expectedProfile = independentProfiles[paper];
                    if (!string.Equals(ColumnWidthsBox.Text, expectedProfile.ColumnWidths, StringComparison.Ordinal) ||
                        !string.Equals(FontBox.Text, expectedProfile.FontSize, StringComparison.Ordinal) ||
                        !string.Equals(TitleFontBox.Text, expectedProfile.TitleFontSize, StringComparison.Ordinal) ||
                        !string.Equals(PaddingBox.Text, expectedProfile.RowPadding, StringComparison.Ordinal) ||
                        !string.Equals(MarginBox.Text, expectedProfile.Margin, StringComparison.Ordinal) ||
                        !string.Equals(SectionGapBox.Text, expectedProfile.SectionGap, StringComparison.Ordinal) ||
                        !string.Equals(SignatureGapBox.Text, expectedProfile.SignatureGap, StringComparison.Ordinal) ||
                        !string.Equals(IsFitOnePageSelected().ToString(CultureInfo.InvariantCulture), expectedProfile.FitOnePage, StringComparison.OrdinalIgnoreCase) ||
                        !string.Equals(Convert.ToString(OrientationCombo.SelectedValue, CultureInfo.InvariantCulture), expectedProfile.Orientation, StringComparison.Ordinal))
                        throw new InvalidOperationException("Unsaved pagination/layout settings leaked across the separate paper profiles.");
                }
            }
            finally
            {
                Select(PaperCombo, previousPaper);
                ApplyPaperProfile(previousProfile);
                printPaperProfileDrafts.Clear();
                foreach (KeyValuePair<string, PrintPaperProfile> item in previousDrafts) printPaperProfileDrafts[item.Key] = item.Value;
            }
        }

        private void Close_Click(object sender, RoutedEventArgs e) => Close();
    }
}

