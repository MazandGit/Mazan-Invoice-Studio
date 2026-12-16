using System;
using System.Globalization;
using System.Data.SQLite;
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
        public event EventHandler SettingsSaved;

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
            UsdRateBox.Text=LatestRate("USD");EurRateBox.Text=LatestRate("EUR");
            AedRateBox.Text=LatestRate("AED");GbpRateBox.Text=LatestRate("GBP");
            SelectCurrency(DisplayCurrencyCombo,Database.GetSetting("DisplayCurrencyCode","IRR"));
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

        private string LatestRate(string code)
        {
            using(var c=Database.Open())using(var q=c.CreateCommand())
            {
                q.CommandText="SELECT RateToRialExact FROM ExchangeRates WHERE FromCurrencyCode=@code AND ToCurrencyCode='IRR' ORDER BY EffectiveAt DESC,Id DESC LIMIT 1";
                q.Parameters.AddWithValue("@code",code);return Convert.ToString(q.ExecuteScalar(),CultureInfo.InvariantCulture);
            }
        }

        private static void SelectCurrency(ComboBox combo,string code)
        {
            foreach(ComboBoxItem item in combo.Items)
                if(string.Equals(Convert.ToString(item.Tag,CultureInfo.InvariantCulture),code,StringComparison.OrdinalIgnoreCase))
                {combo.SelectedItem=item;return;}
            combo.SelectedIndex=0;
        }

        private bool TryRate(TextBox box,string title,out decimal rate)
        {
            rate=0m;if(string.IsNullOrWhiteSpace(box.Text))return true;
            if(!LocalizedNumberParser.TryParseDecimal(box.Text,out rate)||rate<=0m)
            {
                UiNotice.Show("نرخ "+title+" باید عدد مثبت و برحسب ریال برای هر واحد ارز باشد.");box.Focus();box.SelectAll();return false;
            }
            return true;
        }

        private void SaveRate(string code,decimal rate)
        {
            if(rate<=0m)return;
            using(var c=Database.Open())using(var tx=c.BeginTransaction(System.Data.IsolationLevel.Serializable))using(var q=c.CreateCommand())
            {
                q.Transaction=tx;q.CommandText=@"INSERT OR REPLACE INTO ExchangeRates(FromCurrencyCode,ToCurrencyCode,RateToRialExact,EffectiveAt,Source,Notes,CreatedAt)
VALUES(@from,'IRR',@rate,@date,'manual','نرخ مبنای تبدیل فایل ورودی به ریال',@now)";
                q.Parameters.AddWithValue("@from",code);q.Parameters.AddWithValue("@rate",rate.ToString(CultureInfo.InvariantCulture));
                q.Parameters.AddWithValue("@date",DateTime.Today.ToString("yyyy-MM-dd",CultureInfo.InvariantCulture));q.Parameters.AddWithValue("@now",DateTime.UtcNow.ToString("o",CultureInfo.InvariantCulture));
                q.ExecuteNonQuery();tx.Commit();
            }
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
            bool a5 = Convert.ToString((PaperCombo.SelectedItem as ComboBoxItem)?.Content) == "A5";
            string key = a5 ? "PrintColumnWidthsA5" : "PrintColumnWidthsA4";
            string fallback = a5 ? "18,82,32,42,42,38,48" : "34,180,58,70,75,72,88";
            ColumnWidthsBox.Text = Database.GetSetting(key, fallback);
        }

        private void PaperCombo_SelectionChanged(object sender, SelectionChangedEventArgs e)
        {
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

            if (PaperCombo.SelectedItem == null)
            {
                UiNotice.Show("اندازه کاغذ را انتخاب کنید.");
                return;
            }

            decimal usdRate=0m,eurRate=0m,aedRate=0m,gbpRate=0m;
            if(!TryRate(UsdRateBox,"دلار",out usdRate)||!TryRate(EurRateBox,"یورو",out eurRate)||
                !TryRate(AedRateBox,"درهم",out aedRate)||!TryRate(GbpRateBox,"پوند",out gbpRate))return;
            if(usdRate>0m)SaveRate("USD",usdRate);if(eurRate>0m)SaveRate("EUR",eurRate);
            if(aedRate>0m)SaveRate("AED",aedRate);if(gbpRate>0m)SaveRate("GBP",gbpRate);
            string displayCode=Convert.ToString(DisplayCurrencyCombo.SelectedValue,CultureInfo.InvariantCulture);
            if(string.IsNullOrWhiteSpace(displayCode)){UiNotice.Show("واحد نمایش مبالغ را انتخاب کنید.");return;}
            try{FinancialLedgerService.ResolveRateToRial(displayCode,DateTime.Today);}
            catch(Exception ex){UiNotice.Show("برای ارز انتخابی نرخ معتبر به ریال ثبت نشده است: "+ex.Message,"نرخ تبدیل نامعتبر");return;}
            string displaySymbol=displayCode=="IRR"?"ریال":displayCode=="TOMAN"?"تومان":displayCode=="USD"?"دلار":displayCode=="EUR"?"یورو":displayCode=="AED"?"درهم":"پوند";
            string displayDecimals=displayCode=="USD"||displayCode=="EUR"||displayCode=="AED"||displayCode=="GBP"?"2":"0";
            bool a5 = Convert.ToString(((ComboBoxItem)PaperCombo.SelectedItem).Content) == "A5";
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
            Database.SetSetting("BaseCurrencyCode","IRR");
            Database.SetSetting("DisplayCurrencyCode",displayCode);
            Database.SetSetting("DisplayCurrencySymbol",displaySymbol);
            Database.SetSetting("DisplayCurrencyDecimals",displayDecimals);
            Database.SetSetting("CurrencyUnit","ریال");
            Database.SetSetting("ConvertCurrencyValues","False");
            Database.SetSetting(a5 ? "PrintColumnWidthsA5" : "PrintColumnWidthsA4", columnWidths);
            Database.SetSetting("PrintShowBasketCount", (ShowBasketCountCheck.IsChecked == true).ToString());
            Database.SetSetting("PrintShowGrossWeight", (ShowGrossWeightCheck.IsChecked == true).ToString());
            Database.SetSetting("PrintShowUnitPrice", (ShowUnitPriceCheck.IsChecked == true).ToString());
            Database.SetSetting("PrintShowAmount", (ShowAmountCheck.IsChecked == true).ToString());
            Database.SetSetting("PrintShowPayments", (ShowPaymentsCheck.IsChecked == true).ToString());
            Database.SetSetting("PrintShowCustomerPhone", (ShowCustomerPhoneCheck.IsChecked == true).ToString());
            Database.SetSetting("PrintShowNotes", (ShowNotesCheck.IsChecked == true).ToString());
            Database.SetSetting("PrintShowSignatures", (ShowSignaturesCheck.IsChecked == true).ToString());

            SettingsSaved?.Invoke(this,EventArgs.Empty);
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

        private void Close_Click(object sender, RoutedEventArgs e) => Close();
    }
}

