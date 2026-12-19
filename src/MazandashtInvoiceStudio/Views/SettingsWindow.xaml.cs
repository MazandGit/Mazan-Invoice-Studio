using System;
using System.Globalization;
using System.Linq;
using System.Windows;
using System.Windows.Controls;
using Microsoft.Win32;
using MazandashtInvoiceStudio.Core;
using MazandashtInvoiceStudio.Services;

namespace MazandashtInvoiceStudio
{
    public partial class SettingsWindow : WorkspaceView
    {
        public SettingsWindow()
        {
            InitializeComponent();
            SaleTitleBox.Text=Database.GetSetting("SalePrintTitle","فاکتور فروش");
            PurchaseTitleBox.Text=Database.GetSetting("PurchasePrintTitle","فاکتور خرید");
            IssuerBox.Text = Database.GetSetting("IssuerName", "مازندشت");
            SloganBox.Text=Database.GetSetting("IssuerSlogan","دقت در وزن، شفافیت در حساب");
            SubtitleBox.Text = Database.GetSetting("IssuerSubtitle", "فاکتور فروش / خرید");
            IssuerDetailsBox.Text=Database.GetSetting("IssuerDetails","");
            AddressBox.Text = Database.GetSetting("IssuerAddress", "");
            PhoneBox.Text = Database.GetSetting("IssuerPhone", "");
            FooterBox.Text = Database.GetSetting("FooterText", "");
            ArchiveBox.Text = Database.GetSetting("ArchivePath", "");
            OrientationCombo.SelectedValue=Database.GetSetting("PrintOrientation","Portrait");
            PaperWidthBox.Text=Database.GetSetting("PrintWidthMm","210");PaperHeightBox.Text=Database.GetSetting("PrintHeightMm","297");
            SectionGapBox.Text=Database.GetSetting("PrintSectionGapMm","2");SignatureGapBox.Text=Database.GetSetting("PrintSignatureGapMm","12");FitOnePageCheck.IsChecked=ReadBool("PrintFitOnePage",false);
            FontBox.Text = Database.GetSetting("PrintFontSize", "10");
            TitleFontBox.Text = Database.GetSetting("PrintTitleFontSize", "19");
            PaddingBox.Text = Database.GetSetting("PrintRowPadding", "2");
            MarginBox.Text = Database.GetSetting("PrintMarginMm", "12");
            Select(PaperCombo, Database.GetSetting("PrintPaper", "A4"));
            CustomPaperSizePanel.Visibility = Convert.ToString((PaperCombo.SelectedItem as ComboBoxItem)?.Content) == "Custom" ? Visibility.Visible : Visibility.Collapsed;
            Select(CurrencyCombo, Database.GetSetting("CurrencyUnit", "تومان"));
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

        private void LoadColumnWidths()
        {
            string paper = Convert.ToString((PaperCombo.SelectedItem as ComboBoxItem)?.Content);
            string configured = Database.GetSetting(PrintColumnLayout.SettingKey(paper), "");
            ColumnWidthsBox.Text = string.IsNullOrWhiteSpace(configured) ? PrintColumnLayout.DefaultWidthsText(paper) : configured;
        }

        private void PaperCombo_SelectionChanged(object sender, SelectionChangedEventArgs e)
        {
            string paper = Convert.ToString((PaperCombo.SelectedItem as ComboBoxItem)?.Content);
            if (CustomPaperSizePanel != null)
                CustomPaperSizePanel.Visibility = paper == "Custom" ? Visibility.Visible : Visibility.Collapsed;
            if (ColumnWidthsBox != null) LoadColumnWidths();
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

        private bool TryColumnWidths(out string normalized)
        {
            normalized = "";
            var parts = ColumnWidthsBox.Text.Split(',');
            if (parts.Length != 7)
            {
                UiNotice.Show("باید دقیقاً ۷ عرض ستون وارد شود؛ مثال: 34,180,58,70,75,72,88");
                ColumnWidthsBox.Focus();
                return false;
            }

            var values = new decimal[7];
            for (int i = 0; i < parts.Length; i++)
            {
                if (!LocalizedNumberParser.TryParseDecimal(parts[i], out values[i]) || values[i] < 12m || values[i] > 400m)
                {
                    UiNotice.Show("هر عرض ستون باید بین ۱۲ تا ۴۰۰ واحد نسبی باشد.");
                    ColumnWidthsBox.Focus();
                    ColumnWidthsBox.SelectAll();
                    return false;
                }
            }
            normalized = string.Join(",", values.Select(x => x.ToString(CultureInfo.InvariantCulture)));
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

            if (PaperCombo.SelectedItem == null || CurrencyCombo.SelectedItem == null)
            {
                UiNotice.Show("اندازه کاغذ و واحد پول را انتخاب کنید.");
                return;
            }

            string selectedPaper = Convert.ToString(((ComboBoxItem)PaperCombo.SelectedItem).Content);
            Database.SetSetting("SalePrintTitle",SaleTitleBox.Text.Trim());
            Database.SetSetting("PurchasePrintTitle",PurchaseTitleBox.Text.Trim());
            Database.SetSetting("IssuerSlogan",SloganBox.Text.Trim());
            Database.SetSetting("IssuerName", IssuerBox.Text.Trim());
            Database.SetSetting("IssuerSubtitle", SubtitleBox.Text.Trim());
            Database.SetSetting("IssuerDetails",IssuerDetailsBox.Text.Trim());
            Database.SetSetting("IssuerAddress", AddressBox.Text.Trim());
            Database.SetSetting("IssuerPhone", PhoneBox.Text.Trim());
            Database.SetSetting("FooterText", FooterBox.Text.Trim());
            Database.SetSetting("ArchivePath", ArchiveBox.Text.Trim());
            Database.SetSetting("PrintOrientation",Convert.ToString(OrientationCombo.SelectedValue));
            Database.SetSetting("PrintWidthMm",pw.ToString(CultureInfo.InvariantCulture));Database.SetSetting("PrintHeightMm",ph.ToString(CultureInfo.InvariantCulture));Database.SetSetting("PrintSectionGapMm",sg.ToString(CultureInfo.InvariantCulture));Database.SetSetting("PrintSignatureGapMm",sign.ToString(CultureInfo.InvariantCulture));Database.SetSetting("PrintFitOnePage",(FitOnePageCheck.IsChecked==true).ToString());
            Database.SetSetting("PrintFontSize", font.ToString(CultureInfo.InvariantCulture));
            Database.SetSetting("PrintTitleFontSize", titleFont.ToString(CultureInfo.InvariantCulture));
            Database.SetSetting("PrintRowPadding", padding.ToString(CultureInfo.InvariantCulture));
            Database.SetSetting("PrintMarginMm", margin.ToString(CultureInfo.InvariantCulture));
            Database.SetSetting("PrintPaper", Convert.ToString(((ComboBoxItem)PaperCombo.SelectedItem).Content));
            Database.SetSetting("CurrencyUnit", Convert.ToString(((ComboBoxItem)CurrencyCombo.SelectedItem).Content));
            Database.SetSetting(PrintColumnLayout.SettingKey(selectedPaper), columnWidths);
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
            string previousWidths = ColumnWidthsBox.Text;
            try
            {
                foreach (string paper in new[] {"A4", "A5", "A3", "Letter", "Custom"})
                {
                    Select(PaperCombo, paper);
                    bool customVisible = CustomPaperSizePanel.Visibility == Visibility.Visible;
                    if (customVisible != (paper == "Custom"))
                        throw new InvalidOperationException("Custom paper dimensions were not shown only for the custom paper profile.");
                    string expected = Database.GetSetting(PrintColumnLayout.SettingKey(paper), "");
                    if (string.IsNullOrWhiteSpace(expected)) expected = PrintColumnLayout.DefaultWidthsText(paper);
                    if (!string.Equals(ColumnWidthsBox.Text, expected, StringComparison.Ordinal))
                        throw new InvalidOperationException("The print settings editor did not load the selected paper's independent column profile.");
                }
            }
            finally
            {
                Select(PaperCombo, previousPaper);
                ColumnWidthsBox.Text = previousWidths;
            }
        }

        private void Close_Click(object sender, RoutedEventArgs e) => Close();
    }
}

