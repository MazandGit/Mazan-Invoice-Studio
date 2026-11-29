using System;
using System.Collections.ObjectModel;
using System.Data;
using System.Globalization;
using System.Linq;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Documents;
using MazandashtInvoiceStudio.Core;
using MazandashtInvoiceStudio.Models;
using MazandashtInvoiceStudio.Services;

namespace MazandashtInvoiceStudio
{
    public partial class MainWindow : Window
    {
        private readonly ObservableCollection<Customer> customers = new ObservableCollection<Customer>();
        private readonly ObservableCollection<Product> products = new ObservableCollection<Product>();
        private Invoice invoice;

        public MainWindow()
        {
            InitializeComponent();
            LoadCustomers();
            ReloadCatalog();
            NewInvoice();
        }

        private void LoadCustomers()
        {
            customers.Clear();
            using (var connection = Database.Open())
            using (var command = connection.CreateCommand())
            {
                command.CommandText = "SELECT Id,Code,Name,Phone FROM Customers ORDER BY Name";
                using (var reader = command.ExecuteReader())
                    while (reader.Read())
                        customers.Add(new Customer
                        {
                            Id = reader.GetInt32(0),
                            Code = reader.GetString(1),
                            Name = reader.GetString(2),
                            Phone = reader.IsDBNull(3) ? "" : reader.GetString(3)
                        });
            }
            CustomerCombo.ItemsSource = customers;
        }

        private void LoadProducts()
        {
            products.Clear();
            using (var connection = Database.Open())
            using (var command = connection.CreateCommand())
            {
                command.CommandText = "SELECT Id,Name,BasketName,COALESCE(BasketTareKgExact,CAST(BasketTareKg AS TEXT)),COALESCE(DefaultLossPercentExact,CAST(DefaultLossPercent AS TEXT)),COALESCE(DefaultPriceExact,CAST(DefaultPrice AS TEXT)) FROM Products ORDER BY Name";
                using (var reader = command.ExecuteReader())
                    while (reader.Read())
                        products.Add(new Product
                        {
                            Id = reader.GetInt32(0),
                            Name = reader.GetString(1),
                            BasketName = reader.IsDBNull(2) ? "" : reader.GetString(2),
                            BasketTareKg = Convert.ToDecimal(reader[3], CultureInfo.InvariantCulture),
                            DefaultLossPercent = Convert.ToDecimal(reader[4], CultureInfo.InvariantCulture),
                            DefaultPrice = Convert.ToDecimal(reader[5], CultureInfo.InvariantCulture)
                        });
            }
            ProductCombo.ItemsSource = products;
        }

        private string NextNumber() => Database.ReserveNextInvoiceNumber(DateTime.Today);

        private void NewInvoice()
        {
            invoice = new Invoice { InvoiceNumber = NextNumber() };
            invoice.Lines.Add(new InvoiceLine());
            DataContext = invoice;
            LinesGrid.ItemsSource = invoice.Lines;
            PaymentsGrid.ItemsSource = invoice.Payments;
            invoice.Payments.CollectionChanged -= PaymentsChanged;
            invoice.Payments.CollectionChanged += PaymentsChanged;
            InvoiceNumberBox.Text = invoice.InvoiceNumber;
            IssueDatePicker.SelectedDate = DateTime.Today;
            CustomerCombo.SelectedItem = null;
            CustomerCombo.Text = "";
            DiscountBox.Text = "0";
            ExtraCostBox.Text = "0";
            NotesBox.Text = "";
            RoundingCombo.SelectedIndex = 0;
            RoundingDirectionCombo.SelectedIndex = 0;
            StatusText.Text = "پیش‌نویس";
            RefreshTotals();
        }

        private void NewInvoice_Click(object sender, RoutedEventArgs e)
        {
            if(invoice!=null && (invoice.Lines.Any(x=>!string.IsNullOrWhiteSpace(x.ProductName)) || invoice.Payments.Count>0) && invoice.Status=="پیش‌نویس" &&
                MessageBox.Show("فاکتور جدید باز شود؟ تغییرات ذخیره‌نشده کنار گذاشته می‌شود.","فاکتور جدید",MessageBoxButton.YesNo,MessageBoxImage.Question,MessageBoxResult.No)!=MessageBoxResult.Yes)return;
            NewInvoice();CustomerCombo.Focus();
        }

        private decimal Parse(TextBox box)
        {
            decimal value;
            return LocalizedNumberParser.TryParseDecimal(box.Text, out value) ? value : 0m;
        }

        private bool TryParse(TextBox box, string caption, out decimal value)
        {
            if (LocalizedNumberParser.TryParseDecimal(box.Text, out value))
                return true;

            MessageBox.Show("مقدار «" + caption + "» معتبر نیست. از ارقام فارسی، عربی یا لاتین استفاده کنید.",
                "ورودی نامعتبر", MessageBoxButton.OK, MessageBoxImage.Warning);
            box.Focus();
            box.SelectAll();
            return false;
        }

        private decimal SelectedRound()
        {
            var item = RoundingCombo.SelectedItem as ComboBoxItem;
            decimal value;
            return decimal.TryParse(Convert.ToString(item?.Tag ?? "0", CultureInfo.InvariantCulture),
                NumberStyles.Number, CultureInfo.InvariantCulture, out value) ? value : 0m;
        }

        private string SelectedDirection() =>
            Convert.ToString((RoundingDirectionCombo.SelectedItem as ComboBoxItem)?.Tag ?? "nearest", CultureInfo.InvariantCulture);

        private void ApplyCalc()
        {
            if (invoice == null) return;
            invoice.RoundingUnit = SelectedRound();
            invoice.RoundingDirection = SelectedDirection();
            invoice.ApplyRounding();
        }

        private void RefreshTotals()
        {
            if (invoice == null) return;
            try
            {
            ApplyCalc();
            invoice.DiscountAmount = Parse(DiscountBox);
            invoice.ExtraCost = Parse(ExtraCostBox);
            WeightSummary.Text = PersianText.Digits("وزن خالص: " + invoice.NetWeight.ToString("N2", CultureInfo.InvariantCulture));
            SubtotalSummary.Text = PersianText.Digits("جمع اقلام: " + invoice.Subtotal.ToString("#,0.############################", CultureInfo.InvariantCulture));
            TotalSummary.Text = PersianText.Digits("مبلغ نهایی: " + invoice.Total.ToString("#,0.############################", CultureInfo.InvariantCulture));
            PaidSummary.Text = PersianText.Digits("پرداخت: " + invoice.Paid.ToString("#,0.############################", CultureInfo.InvariantCulture));
            BalanceSummary.Text = PersianText.Balance(invoice.Balance) + " " + Database.GetSetting("CurrencyUnit", "تومان");
            } catch(Exception ex) { ArchiveStatus.Text="خطای محاسبه: "+ex.Message;TotalSummary.Text="مبلغ نامعتبر";BalanceSummary.Text="پس از اصلاح ورودی محاسبه می‌شود"; }
        }

        private void PullForm()
        {
            LinesGrid.CommitEdit(DataGridEditingUnit.Cell, true);
            LinesGrid.CommitEdit(DataGridEditingUnit.Row, true);
            PaymentsGrid.CommitEdit(DataGridEditingUnit.Cell, true);
            PaymentsGrid.CommitEdit(DataGridEditingUnit.Row, true);
            invoice.InvoiceNumber = InvoiceNumberBox.Text.Trim();
            invoice.IssueDate = IssueDatePicker.SelectedDate ?? DateTime.Today;
            if (CustomerCombo.SelectedItem is Customer customer)
            {
                invoice.CustomerId = customer.Id;
                invoice.CustomerCode = customer.Code;
                invoice.CustomerName = customer.Name;
                invoice.CustomerPhone = customer.Phone;
            }
            else
            {
                invoice.CustomerId = 0;
                invoice.CustomerCode = "";
                invoice.CustomerPhone = "";
                invoice.CustomerName = CustomerCombo.Text.Trim();
            }
            invoice.DiscountAmount = Parse(DiscountBox);
            invoice.ExtraCost = Parse(ExtraCostBox);
            invoice.Notes = NotesBox.Text;
            ApplyCalc();
        }

        private bool ValidateInvoice()
        {
            decimal discount;
            decimal extra;
            if (!TryParse(DiscountBox, "تخفیف", out discount)) return false;
            if (!TryParse(ExtraCostBox, "هزینه اضافی", out extra)) return false;
            if (discount < 0m || extra < 0m)
            {
                MessageBox.Show("تخفیف و هزینه اضافی نمی‌توانند منفی باشند.");
                return false;
            }

            if (!CommitGrid(LinesGrid) || !CommitGrid(PaymentsGrid)) { ArchiveStatus.Text="ورودی نامعتبر را اصلاح کنید."; return false; }
            PullForm();
            if (!string.Equals(invoice.Status,"پیش‌نویس",StringComparison.Ordinal)) { MessageBox.Show("فاکتور صادرشده قابل ویرایش یا صدور مجدد از این فرم نیست؛ فاکتور جدید ایجاد کنید.");return false; }
            foreach(var line in invoice.Lines.Where(x=>!string.IsNullOrWhiteSpace(x.ProductName)))
            {
                if(line.GrossWeight<=0 || line.BasketTareTotal>line.GrossWeight) { MessageBox.Show("وزن باسکول باید مثبت و حداقل برابر وزن سبدها باشد.");return false; }
                if(line.CargoId.HasValue && (!line.BasketId.HasValue || !Catalog.IsAllowed(line.CargoId.Value,line.BasketId.Value))) { MessageBox.Show("سبد مجاز برای نوع بار انتخاب کنید.");return false; }
            }

            if(invoice.Lines.Any(x=>string.IsNullOrWhiteSpace(x.ProductName) && (x.GrossWeight!=0 || x.BasketCount!=0 || x.Price!=0))) { MessageBox.Show("نوع بار ردیف ناقص را انتخاب کنید.");return false; }
            foreach(var empty in invoice.Lines.Where(x=>string.IsNullOrWhiteSpace(x.ProductName)).ToList())invoice.Lines.Remove(empty);

            if (string.IsNullOrWhiteSpace(invoice.InvoiceNumber))
            {
                MessageBox.Show("شماره فاکتور الزامی است.");
                return false;
            }
            if (string.IsNullOrWhiteSpace(invoice.CustomerName))
            {
                MessageBox.Show("طرف حساب را انتخاب یا وارد کنید.");
                CustomerCombo.Focus();
                return false;
            }
            if (!invoice.Lines.Any())
            {
                MessageBox.Show("حداقل یک قلم محصول ثبت کنید.");
                ProductCombo.Focus();
                return false;
            }
            var invalidLine = invoice.Lines.FirstOrDefault(x => !string.IsNullOrWhiteSpace(x.CalculationError));
            if (invalidLine != null)
            {
                MessageBox.Show(invalidLine.CalculationError, "مقادیر ردیف نامعتبر", MessageBoxButton.OK, MessageBoxImage.Warning);
                LinesGrid.SelectedItem = invalidLine;
                LinesGrid.Focus();
                return false;
            }
            if (discount > invoice.Subtotal + extra)
            {
                MessageBox.Show("تخفیف از مبلغ قابل پرداخت بیشتر است.");
                DiscountBox.Focus();
                return false;
            }
            if (invoice.Payments.Any(x => x.Amount < 0m))
            {
                MessageBox.Show("مبلغ پرداخت نمی‌تواند منفی باشد.");
                return false;
            }
            if (invoice.Payments.Any(x => x.Method == "چک" && string.IsNullOrWhiteSpace(x.ChequeNumber)))
            {
                MessageBox.Show("برای پرداخت چکی، شماره چک را وارد کنید.");
                return false;
            }
            return true;
        }

        private void SaveDraft_Click(object sender, RoutedEventArgs e)
        {
            if (!ValidateInvoice()) return;
            try
            {
                invoice.Status = "پیش‌نویس";
                Database.SaveInvoice(invoice);
                StatusText.Text = invoice.Status;
                MessageBox.Show("پیش‌نویس در پایگاه داده محلی ذخیره شد.\nشناسه یکتا: " + invoice.Uid);
            }
            catch (Exception ex)
            {
                MessageBox.Show("ذخیره پیش‌نویس ناموفق بود: " + ex.Message, "خطای ذخیره‌سازی");
            }
        }

        private void AddLine_Click(object sender, RoutedEventArgs e)
        {
            if (!CommitGrid(LinesGrid)) return;
            var previous = invoice.Lines.LastOrDefault(x => !string.IsNullOrWhiteSpace(x.ProductName));
            var empty = invoice.Lines.FirstOrDefault(x => string.IsNullOrWhiteSpace(x.ProductName));
            var line = empty ?? new InvoiceLine();
            if (empty == null) invoice.Lines.Add(line);
            if (previous != null)
            {
                line.CargoId = previous.CargoId;
                line.BasketId = previous.BasketId;
                line.ProductName = previous.ProductName;
                line.BasketName = previous.BasketName;
                line.TarePerBasket = previous.TarePerBasket;
                line.LossPercent = previous.LossPercent;
                line.Price = previous.Price;
            }
            line.SetRounding(invoice.RoundingUnit, invoice.RoundingDirection);
            LinesGrid.SelectedItem = line;
            LinesGrid.ScrollIntoView(line);
            RefreshTotals();
        }

        private void AddSelectedProduct_Click(object sender, RoutedEventArgs e)
        {
            if (!(ProductCombo.SelectedItem is CargoType cargo)) { ProductCombo.Focus(); return; }
            var baskets = Catalog.Baskets(cargo.Id);
            if (baskets.Count==0) { ArchiveStatus.Text="برای این بار سبد مجاز تعریف کنید."; OpenQuick("cargo"); return; }
            var line=invoice.Lines.FirstOrDefault(x=>string.IsNullOrWhiteSpace(x.ProductName));
            if(line==null) { line=new InvoiceLine();invoice.Lines.Add(line); }
            line.CargoId=cargo.Id;line.ProductName=cargo.Name;line.LossPercent=cargo.LossPercent;line.Price=cargo.Price;
            line.BasketId=baskets[0].Id;line.BasketName=baskets[0].Name;line.TarePerBasket=baskets[0].TareKg;
            line.SetRounding(invoice.RoundingUnit,invoice.RoundingDirection);line.NotifyCatalogChanged();
            FocusLine(invoice.Lines.IndexOf(line),2);RefreshTotals();
        }

        private void RemoveLine_Click(object sender, RoutedEventArgs e)
        {
            if ((LinesGrid.CurrentItem ?? LinesGrid.SelectedItem) is InvoiceLine line)
            {
                if (MessageBox.Show("ردیف انتخاب‌شده حذف شود؟", "حذف ردیف", MessageBoxButton.YesNo, MessageBoxImage.Question, MessageBoxResult.No) != MessageBoxResult.Yes) return;
                if (!CommitGrid(LinesGrid)) return;
                if (invoice.Lines.Count == 1)
                {
                    line.CargoId = null; line.BasketId = null;
                    line.ProductName = "";
                    line.BasketName = "";
                    line.BasketCount = 0;
                    line.GrossWeight = 0m;
                    line.TarePerBasket = 0m;
                    line.LossPercent = 0m;
                    line.Price = 0m;
                }
                else invoice.Lines.Remove(line);
            }
            RefreshTotals();
        }

        private void PaymentsChanged(object sender,System.Collections.Specialized.NotifyCollectionChangedEventArgs e)=>RefreshTotals();

        private void AddPayment_Click(object sender, RoutedEventArgs e)
        {
            invoice.Payments.Add(new Payment { Method = "نقدی", PaymentDate = DateTime.Now });

            RefreshTotals();
        }

        private void CustomerCombo_SelectionChanged(object sender, SelectionChangedEventArgs e)
        {
            if (invoice != null && CustomerCombo.SelectedItem is Customer customer)
            {
                invoice.CustomerId = customer.Id;
                invoice.CustomerCode = customer.Code;
                invoice.CustomerName = customer.Name;
                invoice.CustomerPhone = customer.Phone;
            }
        }

        private void TotalsInput_Changed(object sender, TextChangedEventArgs e)
        {
            if (invoice != null) RefreshTotals();
        }

        private void Rounding_Changed(object sender, SelectionChangedEventArgs e)
        {
            if (invoice != null)
            {
                RefreshTotals();
                LinesGrid.Items.Refresh();
            }
        }

        private void LinesGrid_CellEditEnding(object sender, DataGridCellEditEndingEventArgs e)
        {
            Dispatcher.BeginInvoke(new Action(RefreshTotals), System.Windows.Threading.DispatcherPriority.Background);
        }

        private FlowDocument Document()
        {
            PullForm();
            return InvoiceDocument.SinglePage(invoice);
        }

        private void Preview_Click(object sender, RoutedEventArgs e)
        {
            if (!ValidateInvoice()) return;
            var window = new Window
            {
                Title = "پیش‌نمایش فاکتور",
                Width = 1000,
                Height = 900,
                Owner = this,
                WindowStartupLocation = WindowStartupLocation.CenterOwner
            };
            try { window.Content = new FlowDocumentPageViewer { Document = Document() }; }
            catch(Exception ex) { MessageBox.Show(ex.Message,"پیش‌نمایش چاپ");return; }
            window.ShowDialog();
        }

        private void IssuePrint_Click(object sender, RoutedEventArgs e)
        {
            if (!ValidateInvoice()) return;
            FlowDocument printDocument;
            try { printDocument=Document(); } catch(Exception ex) { MessageBox.Show(ex.Message,"کنترل چاپ تک‌صفحه‌ای");return; }
            var dialog = new PrintDialog();
            if (dialog.ShowDialog() != true) return;

            try
            {
                dialog.PrintTicket.PageMediaSize=new System.Printing.PageMediaSize(Database.GetSetting("PrintPaper","A4")=="A5"?System.Printing.PageMediaSizeName.ISOA5:System.Printing.PageMediaSizeName.ISOA4);
                dialog.PrintTicket.PageOrientation=System.Printing.PageOrientation.Portrait;
                if(dialog.PrintableAreaWidth < printDocument.PageWidth-printDocument.PagePadding.Left-printDocument.PagePadding.Right ||
                   dialog.PrintableAreaHeight < printDocument.PageHeight-printDocument.PagePadding.Top-printDocument.PagePadding.Bottom)
                    throw new InvalidOperationException("فضای قابل چاپ چاپگر با قالب انتخابی سازگار نیست. کاغذ و حاشیه چاپگر را تنظیم کنید.");
                invoice.Status = "صادرشده";
                Database.SaveInvoice(invoice);

                string archiveWarning = "";
                try
                {
                    ExcelArchive.Upsert(invoice);
                    ArchiveStatus.Text = "آرشیو به‌روزرسانی شد: " + ExcelArchive.EffectivePath;
                }
                catch (Exception archiveError)
                {
                    archiveWarning = "\nهشدار: آرشیو Excel به‌روزرسانی نشد؛ اطلاعات اصلی در SQLite محفوظ است. " + archiveError.Message;
                }

                dialog.PrintDocument(((IDocumentPaginatorSource)printDocument).DocumentPaginator, "Invoice " + invoice.InvoiceNumber);
                invoice.Status = "ارسال‌شده برای چاپ";
                Database.SaveInvoice(invoice);
                try { ExcelArchive.Upsert(invoice); }
                catch (Exception archiveError) { archiveWarning += "\nهمگام‌سازی نهایی Excel ناموفق بود: " + archiveError.Message; }

                StatusText.Text = invoice.Status;
                MessageBox.Show("فاکتور در پایگاه داده ذخیره و سند به صف چاپ ویندوز ارسال شد.\nشناسه یکتا: " +
                    invoice.Uid + archiveWarning, "صدور فاکتور");
            }
            catch (Exception ex)
            {
                ArchiveStatus.Text = "خطا در چاپ؛ اصل اطلاعات در SQLite حفظ شده است.";
                MessageBox.Show("عملیات صدور/چاپ ناموفق بود: " + ex.Message +
                    "\nاگر فاکتور ذخیره شده باشد، با همان شناسه قابل بازیابی خواهد بود.", "خطای چاپ");
            }
        }

        private void LoadDraft(Invoice loaded)
        {
            invoice = loaded;
            invoice.Payments.CollectionChanged -= PaymentsChanged;
            invoice.Payments.CollectionChanged += PaymentsChanged;
            DataContext = invoice;
            LinesGrid.ItemsSource = invoice.Lines;
            PaymentsGrid.ItemsSource = invoice.Payments;
            InvoiceNumberBox.Text = invoice.InvoiceNumber;
            IssueDatePicker.SelectedDate = invoice.IssueDate;
            CustomerCombo.SelectedItem = customers.FirstOrDefault(x => x.Id == invoice.CustomerId);
            if (CustomerCombo.SelectedItem == null) CustomerCombo.Text = invoice.CustomerName;
            DiscountBox.Text = invoice.DiscountAmount.ToString(CultureInfo.InvariantCulture);
            ExtraCostBox.Text = invoice.ExtraCost.ToString(CultureInfo.InvariantCulture);
            NotesBox.Text = invoice.Notes ?? "";
            RoundingCombo.SelectedItem = RoundingCombo.Items.OfType<ComboBoxItem>().FirstOrDefault(x =>
                Convert.ToString(x.Tag, CultureInfo.InvariantCulture) == invoice.RoundingUnit.ToString(CultureInfo.InvariantCulture));
            RoundingDirectionCombo.SelectedItem = RoundingDirectionCombo.Items.OfType<ComboBoxItem>().FirstOrDefault(x =>
                Convert.ToString(x.Tag, CultureInfo.InvariantCulture) == (invoice.RoundingDirection ?? "nearest"));
            StatusText.Text = invoice.Status;
            ApplyCalc();
            RefreshTotals();
        }

        private void Archive_Click(object sender, RoutedEventArgs e)
        {
            var window = new Window { Title = "آرشیو فاکتورها", Width = 1200, Height = 700, Owner = this };
            var panel = new DockPanel { Margin = new Thickness(10) };
            var bar = new StackPanel { Orientation = Orientation.Horizontal };
            var sync = new Button
            {
                Content = "همگام‌سازی کامل Excel",
                Background = System.Windows.Media.Brushes.SeaGreen,
                Foreground = System.Windows.Media.Brushes.White
            };
            sync.Click += (a, b) =>
            {
                try
                {
                    int count = ExcelArchive.RebuildAll();
                    MessageBox.Show(count + " فاکتور در Excel همگام‌سازی شد.");
                }
                catch (Exception ex) { MessageBox.Show("همگام‌سازی ناموفق بود: " + ex.Message); }
            };

            var openDraft = new Button { Content = "بازکردن پیش‌نویس انتخاب‌شده", Background = System.Windows.Media.Brushes.SteelBlue, Foreground = System.Windows.Media.Brushes.White };
            var grid = new DataGrid
            {
                IsReadOnly = true,
                AutoGenerateColumns = true,
                SelectionMode = DataGridSelectionMode.Single,
                ItemsSource = Database.LoadInvoices().DefaultView,
                Margin = new Thickness(0, 10, 0, 0)
            };
            openDraft.Click += (a, b) =>
            {
                var selected = grid.SelectedItem as DataRowView;
                if (selected == null)
                {
                    MessageBox.Show("ابتدا یک فاکتور را انتخاب کنید.");
                    return;
                }

                string uid = Convert.ToString(selected["شناسه یکتا"]);
                try
                {
                    var loaded = Database.LoadInvoiceByUid(uid);
                    if (loaded == null)
                    {
                        MessageBox.Show("فاکتور موردنظر پیدا نشد.");
                        return;
                    }
                    if (!string.Equals(loaded.Status, "پیش‌نویس", StringComparison.Ordinal))
                    {
                        MessageBox.Show("فاکتور صادرشده فقط برای مشاهده و چاپ مجدد قابل استفاده است؛ ویرایش مستقیم آن مجاز نیست.",
                            "محدودیت ویرایش", MessageBoxButton.OK, MessageBoxImage.Information);
                        return;
                    }
                    LoadDraft(loaded);
                    window.Close();
                }
                catch (Exception ex) { MessageBox.Show("بازیابی پیش‌نویس ناموفق بود: " + ex.Message); }
            };

            bar.Children.Add(sync);
            bar.Children.Add(openDraft);
            bar.Children.Add(new TextBlock
            {
                Text = "هر شناسه یکتا یک ردیف آرشیو دارد",
                VerticalAlignment = VerticalAlignment.Center,
                Margin = new Thickness(12, 0, 0, 0)
            });
            DockPanel.SetDock(bar, Dock.Top);
            panel.Children.Add(bar);
            panel.Children.Add(grid);
            window.Content = panel;
            window.ShowDialog();
        }

        private void Customers_Click(object sender, RoutedEventArgs e)
        {
            new CustomerManagerWindow { Owner = this }.ShowDialog();
            LoadCustomers();
        }

        private void Products_Click(object sender, RoutedEventArgs e)
        {
            OpenQuick("cargo");
        }

        private void PaymentsSetup_Click(object sender, RoutedEventArgs e)
        {
            new PaymentSetupWindow { Owner = this }.ShowDialog();
            PaymentMethods.Reload();
            BankMethods.Reload();
        }

        private void Settings_Click(object sender, RoutedEventArgs e)
        {
            new SettingsWindow { Owner = this }.ShowDialog();
        }
    }
}

