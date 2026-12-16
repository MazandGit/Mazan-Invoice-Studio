using System;
using System.Globalization;
using System.Linq;
using System.Windows;
using System.Windows.Documents;
using System.Windows.Media;
using MazandashtInvoiceStudio.Core;
using MazandashtInvoiceStudio.Models;

namespace MazandashtInvoiceStudio.Services
{
    internal static class InternalPrintLayout
    {
        private static readonly Brush GridStroke = FrozenBrush(190, 199, 205);
        private static readonly Brush LabelFill = FrozenBrush(232, 237, 240);
        private static readonly Brush AlternateRowFill = FrozenBrush(247, 249, 251);

        private static Brush FrozenBrush(byte red, byte green, byte blue)
        {
            var brush = new SolidColorBrush(Color.FromRgb(red, green, blue));
            brush.Freeze();
            return brush;
        }

        internal static FlowDocument Create(double marginScale = 1d)
        {
            var paper = PrintLayout.Paper();
            double margin = Math.Max(8, Math.Min(22, Number("PrintMarginMm", 12))) * 96 / 25.4 * marginScale;
            double fontSize = Math.Max(8, Math.Min(18, Number("PrintFontSize", 12)));
            return new FlowDocument
            {
                PageWidth = paper.Width,
                PageHeight = paper.Height,
                PagePadding = new Thickness(margin),
                ColumnWidth = 10000,
                FontFamily = AppTypography.Resolve(),
                FontSize = fontSize,
                Foreground = Brushes.Black,
                Background = Brushes.White,
                FlowDirection = FlowDirection.RightToLeft
            };
        }

        internal static double UsableWidth(FlowDocument document) => document.PageWidth - document.PagePadding.Left - document.PagePadding.Right;

        internal static string Money(decimal value) => PersianText.Digits(value.ToString("#,0.00;-#,0.00;0.00", CultureInfo.InvariantCulture));
        internal static string Number(decimal value) => PersianText.Digits(value.ToString("#,0.00;-#,0.00;0.00", CultureInfo.InvariantCulture));
        internal static string Date(DateTime? value) => value.HasValue ? PersianText.Digits(JalaliDate.Format(value.Value)) : "ثبت نشده";
        internal static string State(Invoice invoice) => string.IsNullOrWhiteSpace(invoice.Status) ? "نامشخص" : invoice.Status;
        internal static string Weight(decimal value) => Number(value) + " کیلوگرم";
        internal static decimal EffectiveUnitPrice(Invoice invoice, InvoiceLine line) => invoice.Options.CalculateDecimals ? line.Price : decimal.Truncate(line.Price);
        internal static double Number(string key, double fallback)
        {
            return double.TryParse(Database.GetSetting(key, fallback.ToString(CultureInfo.InvariantCulture)), NumberStyles.Float, CultureInfo.InvariantCulture, out double value) && !double.IsNaN(value) && !double.IsInfinity(value)
                ? value
                : fallback;
        }

        internal static Paragraph Paragraph(string text, double size, bool bold = false, TextAlignment alignment = TextAlignment.Right, Brush foreground = null)
        {
            return new Paragraph(new Run(PersianText.Digits(text ?? "")))
            {
                FontSize = Math.Max(8, size),
                FontWeight = bold ? FontWeights.Bold : FontWeights.Normal,
                Foreground = foreground ?? Brushes.Black,
                TextAlignment = alignment,
                LineHeight = Math.Max(12, size * 1.45),
                LineStackingStrategy = LineStackingStrategy.BlockLineHeight,
                Margin = new Thickness(0, 3, 0, 3)
            };
        }

        internal static Table Table(double usableWidth, params double[] proportions)
        {
            var table = new Table
            {
                CellSpacing = 0,
                BorderBrush = GridStroke,
                BorderThickness = new Thickness(.45),
                Margin = new Thickness(0, 2, 0, 4)
            };
            foreach (double proportion in proportions) table.Columns.Add(new TableColumn { Width = new GridLength(usableWidth * proportion) });
            table.RowGroups.Add(new TableRowGroup());
            return table;
        }

        internal static TableCell Cell(TableRow row, string text, bool heading = false, double fontSize = 9.5, int columnSpan = 1)
        {
            var paragraph = Paragraph(text, fontSize, heading, TextAlignment.Center);
            var cell = new TableCell(paragraph)
            {
                Padding = new Thickness(4, 3, 4, 3),
                BorderBrush = GridStroke,
                BorderThickness = new Thickness(.45),
                Background = heading ? LabelFill : Brushes.White,
                ColumnSpan = columnSpan
            };
            row.Cells.Add(cell);
            return cell;
        }

        internal static TableRow AddRow(Table table, params string[] values)
        {
            var rows = table.RowGroups[0].Rows;
            bool alternate = rows.Count % 2 == 1;
            var row = new TableRow();
            rows.Add(row);
            foreach (string value in values)
            {
                var cell = Cell(row, value);
                if (alternate) cell.Background = AlternateRowFill;
            }
            return row;
        }

        internal static void AddPairs(Table table, double fontSize, params Tuple<string, string>[] values)
        {
            var row = new TableRow();
            table.RowGroups[0].Rows.Add(row);
            foreach (var pair in values)
            {
                Cell(row, pair.Item1, true, fontSize);
                Cell(row, pair.Item2, false, fontSize);
            }
        }

        internal static void AddSection(FlowDocument document, double fontSize, string title, string intro = null)
        {
            document.Blocks.Add(Paragraph(title, fontSize + 2, true));
            if (!string.IsNullOrWhiteSpace(intro)) document.Blocks.Add(Paragraph(intro, fontSize - 1, false, TextAlignment.Justify, new SolidColorBrush(Color.FromRgb(72, 86, 91))));
        }

        internal static string Kind(Invoice invoice) => invoice.Options.Kind == "purchase" ? "خرید" : "فروش";
        internal static string Mode(Invoice invoice) => invoice.Options.Kind == "sale" && invoice.Options.SaleMode == "consignment" ? "فروش امانی" : invoice.Options.Kind == "purchase" ? "خرید کالا" : "فروش عادی";
        internal static string WeightRounding(Invoice invoice)
        {
            string direction = invoice.RoundingDirection == "up" ? "رو به بالا" : invoice.RoundingDirection == "down" ? "رو به پایین" : "نزدیک‌ترین؛ نیم به بالا";
            return invoice.RoundingUnit <= 0m ? "بدون گام گردکردن" : "گام " + Number(invoice.RoundingUnit) + " کیلوگرم، " + direction;
        }
        internal static string WeightRounding(InvoiceLine line)
        {
            string direction = line.RoundingDirectionSnapshot == "up" ? "رو به بالا" : line.RoundingDirectionSnapshot == "down" ? "رو به پایین" : "نزدیک‌ترین؛ نیم به بالا";
            return line.RoundingStep <= 0m ? "بدون گام گردکردن" : "گام " + Number(line.RoundingStep) + " کیلوگرم، " + direction;
        }
        internal static string MoneyRounding(Invoice invoice)
        {
            string direction = invoice.Options.MoneyRoundDirection == "up" ? "رو به بالا" : invoice.Options.MoneyRoundDirection == "down" ? "رو به پایین" : "نزدیک‌ترین؛ نیم به بالا";
            return invoice.Options.MoneyRoundStep <= 0m ? "بدون گام گردکردن" : "گام " + Money(invoice.Options.MoneyRoundStep) + " " + invoice.Options.Currency + "، " + direction;
        }
        internal static string Treatment(string value) => value == "buyer" ? "افزوده به خریدار" : value == "owner" ? "کسر از صاحب بار" : "نمایشی؛ بدون اثر در مبلغ قابل پرداخت";
    }

    internal static class ManagementPrintDocument
    {
        internal static FlowDocument Printable(Invoice invoice)
        {
            if (invoice == null) throw new ArgumentNullException(nameof(invoice));
            if (invoice.Status == "پیش‌نویس") throw new InvalidOperationException("نسخهٔ مدیریتی فقط برای فاکتور صادرشده قابل پیش‌نمایش و چاپ است.");
            if (invoice.Options.KindUnconfirmed) throw new InvalidOperationException("نوع خرید یا فروش این سند قدیمی هنوز تعیین نشده است.");

            var document = InternalPrintLayout.Create();
            double width = InternalPrintLayout.UsableWidth(document);
            double fontSize = document.FontSize;
            FinanceResult finance = invoice.Financial;
            bool purchase = invoice.Options.Kind == "purchase";
            string partyRole = purchase ? "فروشنده" : "خریدار";
            string invoiceKind = purchase ? "فاکتور خرید" : "فاکتور فروش";

            document.Blocks.Add(InternalPrintLayout.Paragraph("نسخهٔ داخلی مدیریت · " + invoiceKind, fontSize + 7, true, TextAlignment.Center));
            document.Blocks.Add(InternalPrintLayout.Paragraph("گزارش کنترل محاسبات، پرداخت‌ها و اسناد · مخصوص پروندهٔ داخلی مجموعه", fontSize + 1, true, TextAlignment.Center));
            document.Blocks.Add(InternalPrintLayout.Paragraph("این نسخهٔ مدیریتی از چاپ مشتری جداست و جزئیات داخلی محاسبه را برای بازبینی حسابدار و مدیر/سرپرست نشان می‌دهد.", fontSize - 1, false, TextAlignment.Center, new SolidColorBrush(Color.FromRgb(75, 91, 98))));

            var identity = InternalPrintLayout.Table(width, .19, .31, .19, .31);
            InternalPrintLayout.AddPairs(identity, fontSize - 1,
                Tuple.Create("شمارهٔ فاکتور", invoice.InvoiceNumber ?? "—"),
                Tuple.Create("تاریخ فاکتور", InternalPrintLayout.Date(invoice.IssueDate)));
            InternalPrintLayout.AddPairs(identity, fontSize - 1,
                Tuple.Create(partyRole, invoice.CustomerName ?? "—"),
                Tuple.Create("واحد مبالغ", invoice.Options.Currency ?? "—"));
            InternalPrintLayout.AddPairs(identity, fontSize - 1,
                Tuple.Create("نام مجموعه", invoice.Options.IssuerName ?? "—"),
                Tuple.Create("وضعیت سند", InternalPrintLayout.State(invoice)));
            InternalPrintLayout.AddPairs(identity, fontSize - 1,
                Tuple.Create("نسخهٔ مالی", invoice.SettlementRevision == 0 ? "ثبت اولیه" : invoice.SettlementRevision.ToString(CultureInfo.InvariantCulture)),
                Tuple.Create("شناسهٔ داخلی", invoice.Uid ?? "—"));
            InternalPrintLayout.AddPairs(identity, fontSize - 1,
                Tuple.Create("نوع عملیات", InternalPrintLayout.Mode(invoice)),
                Tuple.Create("زمان چاپ (تهران)", PrintLayout.Stamp(DateTimeOffset.UtcNow)));
            document.Blocks.Add(identity);

            InternalPrintLayout.AddSection(document, fontSize, "تنظیمات محاسبهٔ اعمال‌شده");
            var settings = InternalPrintLayout.Table(width, .19, .31, .19, .31);
            InternalPrintLayout.AddPairs(settings, fontSize - 1,
                Tuple.Create("محاسبهٔ اعشار", invoice.Options.CalculateDecimals ? "روشن؛ دقت اعشاری در محاسبه اعمال شد" : "خاموش؛ وزن قابل‌محاسبه و فی پیش از ضرب به عدد صحیح بریده شد"),
                Tuple.Create("نمایش اعشار مشتری", invoice.Options.ShowDecimals ? "روشن" : "خاموش؛ فقط ظاهر چاپ مشتری"));
            InternalPrintLayout.AddPairs(settings, fontSize - 1,
                Tuple.Create("گردکردن وزن هر ردیف", InternalPrintLayout.WeightRounding(invoice)),
                Tuple.Create("گردکردن مبلغ فاکتور", InternalPrintLayout.MoneyRounding(invoice)));
            InternalPrintLayout.AddPairs(settings, fontSize - 1,
                Tuple.Create("شیوهٔ تخفیف", invoice.Options.DiscountMode == "percent" ? "درصدی · " + InternalPrintLayout.Number(invoice.Options.DiscountValue) + "٪" : "مبلغی"),
                Tuple.Create("مالیات", invoice.Options.TaxEnabled ? InternalPrintLayout.Number(invoice.Options.TaxPercent) + "٪" : "غیرفعال"));
            InternalPrintLayout.AddPairs(settings, fontSize - 1,
                Tuple.Create("مالیات بر هزینه‌های افزوده", invoice.Options.TaxOnCharges ? "اعمال می‌شود" : "اعمال نمی‌شود"),
                Tuple.Create("روش تسهیم فی مؤثر", "به نسبت مبلغ ردیف به جمع اقلام"));
            if (invoice.Options.Kind == "sale" && invoice.Options.SaleMode == "consignment")
                InternalPrintLayout.AddPairs(settings, fontSize - 1,
                    Tuple.Create("درصد کارمزد فروش امانی", InternalPrintLayout.Number(invoice.Options.CommissionPercent) + "٪"),
                    Tuple.Create("صاحب بار", invoice.Options.OwnerName ?? "—"));
            document.Blocks.Add(settings);

            InternalPrintLayout.AddSection(document, fontSize, "ریز وزن و مبلغ هر ردیف", "مقادیر داخلی برای کنترل باسکول، سبد، افت، وزن خالص دقیق و وزن قابل‌محاسبه؛ در صورت اختلاف، مبنای اصلی همان مقادیر ذخیره‌شده و تنظیمات درج‌شده در این نسخه است.");
            var lines = invoice.Lines.Where(line => !string.IsNullOrWhiteSpace(line.ProductName) || line.GrossWeight != 0m || line.BasketCount != 0 || line.Price != 0m).ToList();
            if (lines.Count == 0) document.Blocks.Add(InternalPrintLayout.Paragraph("ردیف کالای ثبت‌شده‌ای وجود ندارد.", fontSize, false));
            int index = 0;
            foreach (var line in lines)
            {
                index++;
                var lineTable = InternalPrintLayout.Table(width, .19, .31, .19, .31);
                var title = line.ProductName ?? "(بدون نام)";
                if (!string.IsNullOrWhiteSpace(line.BasketName)) title += " · " + line.BasketName;
                var heading = new TableRow();
                lineTable.RowGroups[0].Rows.Add(heading);
                InternalPrintLayout.Cell(heading, "ردیف " + PersianText.Digits(index.ToString(CultureInfo.InvariantCulture)) + " · " + title, true, fontSize, 4);
                InternalPrintLayout.AddPairs(lineTable, fontSize - 1,
                    Tuple.Create("تعداد سبد", InternalPrintLayout.Number(line.BasketCount)),
                    Tuple.Create("وزن باسکول", InternalPrintLayout.Weight(line.GrossWeight)));
                InternalPrintLayout.AddPairs(lineTable, fontSize - 1,
                    Tuple.Create("تنظیم گردکردن وزن همین ردیف", InternalPrintLayout.WeightRounding(line)),
                    Tuple.Create("وزن کل سبد", InternalPrintLayout.Weight(line.BasketTareTotal)));
                InternalPrintLayout.AddPairs(lineTable, fontSize - 1,
                    Tuple.Create("وزن پس از کسر سبد", InternalPrintLayout.Weight(line.WeightBeforeLoss)),
                    Tuple.Create("افت ثبت‌شده", InternalPrintLayout.Number(line.LossPercent) + "٪"));
                InternalPrintLayout.AddPairs(lineTable, fontSize - 1,
                    Tuple.Create("مقدار افت", InternalPrintLayout.Weight(line.LossWeight)),
                    Tuple.Create("وزن خالص دقیق", InternalPrintLayout.Weight(line.NetWeight)));
                InternalPrintLayout.AddPairs(lineTable, fontSize - 1,
                    Tuple.Create("وزن قابل‌محاسبه", InternalPrintLayout.Weight(line.BillableNetWeight)),
                    Tuple.Create("اختلاف وزن پس از گردکردن", InternalPrintLayout.Weight(line.BillableNetWeight - line.NetWeight)));
                decimal baseUnitPrice = InternalPrintLayout.EffectiveUnitPrice(invoice, line);
                InternalPrintLayout.AddPairs(lineTable, fontSize - 1,
                    Tuple.Create("فی ثبت‌شده", InternalPrintLayout.Money(line.Price) + " " + invoice.Options.Currency),
                    Tuple.Create("فی مؤثر پس از تنظیم اعشار", InternalPrintLayout.Money(baseUnitPrice) + " " + invoice.Options.Currency));
                InternalPrintLayout.AddPairs(lineTable, fontSize - 1,
                    Tuple.Create("مبلغ ردیف محاسبه‌شده", InternalPrintLayout.Money(line.Amount) + " " + invoice.Options.Currency),
                    Tuple.Create("اثر وزن قابل‌محاسبه بر مبلغ", InternalPrintLayout.Money((line.BillableNetWeight - line.NetWeight) * baseUnitPrice) + " " + invoice.Options.Currency));
                if (!string.IsNullOrWhiteSpace(line.WeighbridgeRecordId))
                    InternalPrintLayout.AddPairs(lineTable, fontSize - 1,
                        Tuple.Create("شناسهٔ باسکول", line.WeighbridgeRecordId),
                        Tuple.Create("خطای محاسبه", string.IsNullOrWhiteSpace(line.CalculationError) ? "ندارد" : line.CalculationError));
                else if (!string.IsNullOrWhiteSpace(line.CalculationError))
                    InternalPrintLayout.AddPairs(lineTable, fontSize - 1,
                        Tuple.Create("خطای محاسبه", line.CalculationError),
                        Tuple.Create("پیوند باسکول", "ثبت نشده"));
                document.Blocks.Add(lineTable);
            }

            InternalPrintLayout.AddSection(document, fontSize, "جمع، تخفیف، هزینه‌ها و اختلاف گردکردن");
            var totals = InternalPrintLayout.Table(width, .19, .31, .19, .31);
            InternalPrintLayout.AddPairs(totals, fontSize - 1,
                Tuple.Create("جمع اقلام", InternalPrintLayout.Money(finance.Subtotal) + " " + invoice.Options.Currency),
                Tuple.Create("تخفیف محاسبه‌شده", InternalPrintLayout.Money(finance.Discount) + " " + invoice.Options.Currency));
            InternalPrintLayout.AddPairs(totals, fontSize - 1,
                Tuple.Create("هزینهٔ جانبی ثبت‌شده", InternalPrintLayout.Money(invoice.ExtraCost) + " · " + InternalPrintLayout.Treatment(invoice.Options.ExtraTreatment)),
                Tuple.Create("اثر هزینهٔ جانبی در مبلغ", InternalPrintLayout.Money(finance.Extra) + " " + invoice.Options.Currency));
            InternalPrintLayout.AddPairs(totals, fontSize - 1,
                Tuple.Create("کرایهٔ ثبت‌شده", InternalPrintLayout.Money(invoice.Options.Freight) + " · " + InternalPrintLayout.Treatment(invoice.Options.FreightTreatment)),
                Tuple.Create("اثر کرایه در مبلغ", InternalPrintLayout.Money(finance.FreightCharged) + " " + invoice.Options.Currency));
            InternalPrintLayout.AddPairs(totals, fontSize - 1,
                Tuple.Create("پایهٔ مالیات", InternalPrintLayout.Money(finance.TaxBase) + " " + invoice.Options.Currency),
                Tuple.Create("مالیات محاسبه‌شده", InternalPrintLayout.Money(finance.Tax) + " " + invoice.Options.Currency));
            InternalPrintLayout.AddPairs(totals, fontSize - 1,
                Tuple.Create("مبلغ پیش از گردکردن", InternalPrintLayout.Money(finance.BeforeRounding) + " " + invoice.Options.Currency),
                Tuple.Create("اختلاف ناشی از گردکردن مبلغ", InternalPrintLayout.Money(finance.RoundingDifference) + " " + invoice.Options.Currency));
            decimal confirmedPayments = invoice.Payments.Where(payment => payment.ConfirmationState == "confirmed").Sum(payment => payment.EffectiveAmount(invoice.Options.CalculateDecimals)) +
                invoice.BankTransactionAllocations.Sum(allocation => allocation.EffectiveAmount(invoice.Options.CalculateDecimals));
            decimal legacyPaymentAmount = invoice.Payments.Where(payment => payment.ConfirmationState == "legacy").Sum(payment => payment.EffectiveAmount(invoice.Options.CalculateDecimals));
            int legacyPayments = invoice.Payments.Count(payment => payment.ConfirmationState == "legacy");
            InternalPrintLayout.AddPairs(totals, fontSize,
                Tuple.Create("مبلغ قابل پرداخت", InternalPrintLayout.Money(finance.Payable) + " " + invoice.Options.Currency),
                Tuple.Create("پرداخت / وصول تأییدشده", InternalPrintLayout.Money(confirmedPayments) + " " + invoice.Options.Currency));
            if (legacyPayments > 0)
                InternalPrintLayout.AddPairs(totals, fontSize - 1,
                    Tuple.Create("اثر ثبت قدیمی در ماندهٔ فعلی · نیازمند تطبیق", InternalPrintLayout.Money(legacyPaymentAmount) + " " + invoice.Options.Currency),
                    Tuple.Create("مجموع منظورشده طبق ثبت فعلی", InternalPrintLayout.Money(finance.Paid) + " " + invoice.Options.Currency));
            if (invoice.Options.Kind == "sale" && invoice.Options.SaleMode == "consignment")
                InternalPrintLayout.AddPairs(totals, fontSize - 1,
                    Tuple.Create("کارمزد فروش امانی", InternalPrintLayout.Money(finance.Commission) + " " + invoice.Options.Currency),
                    Tuple.Create("خالص سهم صاحب بار", InternalPrintLayout.Money(finance.OwnerSettlement) + " " + invoice.Options.Currency));
            decimal pendingPayments = invoice.Payments.Where(payment => payment.ConfirmationState == "pending").Sum(payment => payment.Amount);
            decimal pendingBank = invoice.BankTransactionAllocations.Where(allocation => allocation.IsLinked && !allocation.IsConfirmed).Sum(allocation => allocation.Amount);
            InternalPrintLayout.AddPairs(totals, fontSize - 1,
                Tuple.Create("پرداخت/وصول در انتظار", InternalPrintLayout.Money(pendingPayments + pendingBank) + " " + invoice.Options.Currency),
                Tuple.Create(legacyPayments > 0 ? "ماندهٔ محاسباتی طبق ثبت فعلی" : "ماندهٔ طرف حساب", InvoiceFinance.CounterpartyBalanceLabel(invoice.Options.Kind, finance.Balance, invoice.Options.IssuerName, invoice.CustomerName) + " · " + InternalPrintLayout.Money(Math.Abs(finance.Balance)) + " " + invoice.Options.Currency));
            document.Blocks.Add(totals);
            if (legacyPayments > 0)
                document.Blocks.Add(InternalPrintLayout.Paragraph(PersianText.Digits(legacyPayments.ToString(CultureInfo.InvariantCulture)) + " ردیف پرداخت با وضعیت ثبت قدیمی در سوابق نگهداری شده و برای قطعیت به تطبیق مدرک نیاز دارد.", fontSize - 1, true, TextAlignment.Justify, new SolidColorBrush(Color.FromRgb(102, 71, 24))));

            InternalPrintLayout.AddSection(document, fontSize, "فی مؤثر مدیریتی و اثر تنظیم وزن و فی بر مبلغ", "تخفیف و هزینه‌های مؤثر بر مبلغ قابل‌پرداخت، صرفاً برای تحلیل داخلی و به نسبت مبلغ هر ردیف تسهیم شده‌اند؛ این نمایش، فی ثبت‌شده یا مبلغ فاکتور را بازنویسی نمی‌کند. سهم‌ها و فی مؤثر با دو رقم اعشار نمایش داده می‌شوند؛ اثر تنظیم فی و اثر وزن قابل‌محاسبه جداگانه آمده و مالیات و اختلاف گردکردن مبلغ در جمع بالا دیده می‌شوند.");
            decimal allocatedCharges = finance.Extra + finance.FreightCharged;
            var priceTable = InternalPrintLayout.Table(width, .19, .31, .19, .31);
            foreach (var line in lines)
            {
                decimal basePrice = InternalPrintLayout.EffectiveUnitPrice(invoice, line);
                decimal ratio = finance.Subtotal == 0m ? 0m : line.Amount / finance.Subtotal;
                decimal discountShare = finance.Discount * ratio;
                decimal chargesShare = allocatedCharges * ratio;
                decimal adjustedPrice = line.BillableNetWeight == 0m
                    ? basePrice
                    : basePrice + (chargesShare - discountShare) / line.BillableNetWeight;
                decimal amountAtEnteredPriceAndRawWeight = line.NetWeight * line.Price;
                decimal amountAtEffectivePriceAndRawWeight = line.NetWeight * basePrice;
                decimal priceSettingEffect = amountAtEffectivePriceAndRawWeight - amountAtEnteredPriceAndRawWeight;
                decimal weightRoundingEffect = (line.BillableNetWeight - line.NetWeight) * basePrice;
                decimal totalLineEffect = line.Amount - amountAtEnteredPriceAndRawWeight;
                var rowTitle = new TableRow();
                priceTable.RowGroups[0].Rows.Add(rowTitle);
                InternalPrintLayout.Cell(rowTitle, "ردیف " + PersianText.Digits((lines.IndexOf(line) + 1).ToString(CultureInfo.InvariantCulture)) + " · " + line.ProductName, true, fontSize - 1, 4);
                InternalPrintLayout.AddPairs(priceTable, fontSize - 1,
                    Tuple.Create("فی ثبت‌شده", InternalPrintLayout.Money(line.Price) + " " + invoice.Options.Currency),
                    Tuple.Create("فی مؤثر پس از تنظیم اعشار", InternalPrintLayout.Money(basePrice) + " " + invoice.Options.Currency));
                InternalPrintLayout.AddPairs(priceTable, fontSize - 1,
                    Tuple.Create("سهم تخفیف", InternalPrintLayout.Money(discountShare) + " " + invoice.Options.Currency),
                    Tuple.Create("سهم هزینهٔ مؤثر", InternalPrintLayout.Money(chargesShare) + " " + invoice.Options.Currency));
                InternalPrintLayout.AddPairs(priceTable, fontSize - 1,
                    Tuple.Create("فی مؤثر پس از تسهیم", InternalPrintLayout.Money(adjustedPrice) + " " + invoice.Options.Currency),
                    Tuple.Create("نسبت تخصیص به ردیف", InternalPrintLayout.Number(ratio * 100m) + "٪"));
                InternalPrintLayout.AddPairs(priceTable, fontSize - 1,
                    Tuple.Create("وزن خالص دقیق", InternalPrintLayout.Weight(line.NetWeight)),
                    Tuple.Create("وزن صورتحساب", InternalPrintLayout.Weight(line.BillableNetWeight)));
                InternalPrintLayout.AddPairs(priceTable, fontSize - 1,
                    Tuple.Create("مبلغ دقیق با فی ثبت‌شده", InternalPrintLayout.Money(amountAtEnteredPriceAndRawWeight) + " " + invoice.Options.Currency),
                    Tuple.Create("مبلغ دقیق با فی مؤثر", InternalPrintLayout.Money(amountAtEffectivePriceAndRawWeight) + " " + invoice.Options.Currency));
                InternalPrintLayout.AddPairs(priceTable, fontSize - 1,
                    Tuple.Create("اثر تنظیم اعشار در فی", InternalPrintLayout.Money(priceSettingEffect) + " " + invoice.Options.Currency),
                    Tuple.Create("اثر وزن قابل‌محاسبه بر مبلغ", InternalPrintLayout.Money(weightRoundingEffect) + " " + invoice.Options.Currency));
                InternalPrintLayout.AddPairs(priceTable, fontSize - 1,
                    Tuple.Create("مبلغ محاسبه‌شدهٔ ردیف", InternalPrintLayout.Money(line.Amount) + " " + invoice.Options.Currency),
                    Tuple.Create("تغییر کل نسبت به مقدار دقیق", InternalPrintLayout.Money(totalLineEffect) + " " + invoice.Options.Currency));
            }
            if (lines.Count == 0)
                InternalPrintLayout.AddPairs(priceTable, fontSize - 1, Tuple.Create("فی مؤثر", "—"), Tuple.Create("اثر گردکردن", "—"));
            document.Blocks.Add(priceTable);

            InternalPrintLayout.AddSection(document, fontSize, "ردیف‌های پرداخت و اسناد تسویه", "مبلغ‌های در انتظار یا ثبت قدیمی در بخش وضعیت مشخص شده‌اند و لزوماً به معنی دریافت یا پرداخت قطعی نیستند.");
            var paymentTable = InternalPrintLayout.Table(width, .08, .34, .17, .22, .19);
            var paymentHeader = new TableRow();
            paymentTable.RowGroups[0].Rows.Add(paymentHeader);
            foreach (string caption in new[] { "ردیف", "روش و مشخصات سند", "مبلغ", "سررسید / پرداخت واقعی", "وضعیت" }) InternalPrintLayout.Cell(paymentHeader, caption, true, fontSize - 1);
            int paymentIndex = 0;
            foreach (Payment payment in invoice.Payments)
            {
                paymentIndex++;
                string details = payment.Method ?? "روش ثبت‌نشده";
                if (!string.IsNullOrWhiteSpace(payment.Bank)) details += "\nبانک: " + payment.Bank;
                if (!string.IsNullOrWhiteSpace(payment.ChequeNumber)) details += "\nشمارهٔ چک: " + payment.ChequeNumber;
                if (!string.IsNullOrWhiteSpace(payment.TrackingCode)) details += "\nپیگیری: " + payment.TrackingCode;
                if (!string.IsNullOrWhiteSpace(payment.Notes)) details += "\nتوضیحات: " + payment.Notes;
                InternalPrintLayout.AddRow(paymentTable,
                    PersianText.Digits(paymentIndex.ToString(CultureInfo.InvariantCulture)), details,
                    InternalPrintLayout.Money(payment.Amount) + " " + invoice.Options.Currency,
                    "سررسید: " + InternalPrintLayout.Date(payment.DueDate) + "\nپرداخت/وصول: " + InternalPrintLayout.Date(payment.PaymentDate),
                    payment.StateLabel);
            }
            if (invoice.Payments.Count == 0) InternalPrintLayout.AddRow(paymentTable, "—", "ردیف پرداختی ثبت نشده است.", "—", "—", "—");
            document.Blocks.Add(paymentTable);

            InternalPrintLayout.AddSection(document, fontSize, "تراکنش‌های بانکی پیوندخورده", "هر تخصیص با شناسهٔ تراکنش مستقل است؛ فقط ردیف پیوندخورده و تأییدشده در ماندهٔ پرداخت‌شده اثر می‌گذارد.");
            var allocationTable = InternalPrintLayout.Table(width, .08, .14, .17, .25, .18, .18);
            var allocationHeader = new TableRow();
            allocationTable.RowGroups[0].Rows.Add(allocationHeader);
            foreach (string caption in new[] { "ردیف", "تاریخ", "بانک / پیگیری", "شناسهٔ تراکنش", "مبلغ تخصیص", "وضعیت پیوند و تأیید" }) InternalPrintLayout.Cell(allocationHeader, caption, true, fontSize - 1);
            int allocationIndex = 0;
            foreach (BankTransactionAllocation allocation in invoice.BankTransactionAllocations)
            {
                allocationIndex++;
                string bankDetails = (allocation.Bank ?? "") + (string.IsNullOrWhiteSpace(allocation.Reference) ? "" : "\nپیگیری: " + allocation.Reference);
                string state = (allocation.IsLinked ? "پیوند فعال" : "پیوند لغوشده") + " · " + allocation.ConfirmationLabel;
                InternalPrintLayout.AddRow(allocationTable,
                    PersianText.Digits(allocationIndex.ToString(CultureInfo.InvariantCulture)),
                    InternalPrintLayout.Date(allocation.TransactionDate), bankDetails,
                    allocation.TransactionId ?? "—",
                    InternalPrintLayout.Money(allocation.Amount) + " " + (allocation.Currency ?? invoice.Options.Currency), state);
            }
            if (invoice.BankTransactionAllocations.Count == 0) InternalPrintLayout.AddRow(allocationTable, "—", "—", "تخصیص بانکی ثبت نشده است.", "—", "—", "—");
            document.Blocks.Add(allocationTable);

            InternalPrintLayout.AddSection(document, fontSize, "توضیح پرونده و تأیید داخلی", ReceiptWording.ManagementReview);
            var signatures = InternalPrintLayout.Table(width, .5, .5);
            var signRow = new TableRow();
            signatures.RowGroups[0].Rows.Add(signRow);
            InternalPrintLayout.Cell(signRow, "تهیه و تطبیق حسابدار\nنام و سمت: ................................\nتاریخ: ........................\nامضا: ........................", false, fontSize, 1);
            InternalPrintLayout.Cell(signRow, "بازبینی مدیر / مافوق حسابدار\nنام و سمت: ................................\nتاریخ: ........................\nامضا: ........................", false, fontSize, 1);
            document.Blocks.Add(signatures);
            document.Blocks.Add(InternalPrintLayout.Paragraph("نسخهٔ داخلی · شمارهٔ فاکتور " + invoice.InvoiceNumber + " · نسخهٔ مالی " + invoice.SettlementRevision.ToString(CultureInfo.InvariantCulture), fontSize - 2, false, TextAlignment.Center, new SolidColorBrush(Color.FromRgb(92, 100, 104))));
            return document;
        }
    }

    internal static class PaymentReceiptDocument
    {
        internal static FlowDocument Printable(Invoice invoice, Payment payment)
        {
            if (invoice == null) throw new ArgumentNullException(nameof(invoice));
            if (payment == null) throw new ArgumentNullException(nameof(payment));
            if (invoice.Options.KindUnconfirmed) throw new InvalidOperationException("نوع خرید یا فروش فاکتور مشخص نشده است.");
            if (invoice.Status == "پیش‌نویس") throw new InvalidOperationException("رسید مستقل فقط برای ردیف ثبت‌شدهٔ فاکتور صادرشده چاپ می‌شود.");
            if (payment.Amount <= 0m && payment.ConfirmationState != "legacy") throw new InvalidOperationException("برای چاپ رسید، مبلغ ردیف باید مثبت باشد؛ ردیف‌های قدیمی فقط به‌صورت برگهٔ بازبینی قابل چاپ‌اند.");
            int index = invoice.Payments.IndexOf(payment);
            if (index < 0) throw new InvalidOperationException("این ردیف پرداخت به فاکتور انتخاب‌شده تعلق ندارد.");
            index++;

            var document = InternalPrintLayout.Create(.85d);
            double width = InternalPrintLayout.UsableWidth(document);
            double fontSize = document.FontSize;
            bool purchase = invoice.Options.Kind == "purchase";
            string payer = purchase ? invoice.Options.IssuerName : invoice.CustomerName;
            string receiver = purchase ? invoice.CustomerName : invoice.Options.IssuerName;
            bool confirmed = payment.ConfirmationState == "confirmed";
            bool legacy = payment.ConfirmationState == "legacy";
            string title = legacy ? "برگهٔ بازبینی ردیف مالی قدیمی" : confirmed
                ? (purchase ? "رسید پرداخت وجه" : "رسید دریافت وجه")
                : payment.IsCheque ? "برگهٔ ثبت چک در انتظار وصول" : "برگهٔ پرداخت / دریافت در انتظار تأیید";

            document.Blocks.Add(InternalPrintLayout.Paragraph(title, fontSize + 7, true, TextAlignment.Center));
            document.Blocks.Add(InternalPrintLayout.Paragraph("برگهٔ مستقل برای یک ردیف تراکنش · نسخهٔ طرفین", fontSize + 1, true, TextAlignment.Center));
            var identity = InternalPrintLayout.Table(width, .2, .3, .2, .3);
            InternalPrintLayout.AddPairs(identity, fontSize,
                Tuple.Create("شمارهٔ فاکتور", invoice.InvoiceNumber ?? "—"),
                Tuple.Create("تاریخ فاکتور", InternalPrintLayout.Date(invoice.IssueDate)));
            InternalPrintLayout.AddPairs(identity, fontSize,
                Tuple.Create("ردیف تراکنش", PersianText.Digits(index.ToString(CultureInfo.InvariantCulture))),
                Tuple.Create("نسخهٔ مالی", invoice.SettlementRevision == 0 ? "ثبت اولیه" : invoice.SettlementRevision.ToString(CultureInfo.InvariantCulture)));
            InternalPrintLayout.AddPairs(identity, fontSize,
                Tuple.Create(purchase ? "فروشنده" : "خریدار", invoice.CustomerName ?? "—"),
                Tuple.Create("واحد", invoice.Options.Currency ?? "—"));
            document.Blocks.Add(identity);

            InternalPrintLayout.AddSection(document, fontSize, "مشخصات همین پرداخت / سند");
            var details = InternalPrintLayout.Table(width, .2, .3, .2, .3);
            InternalPrintLayout.AddPairs(details, fontSize,
                Tuple.Create("روش", payment.Method ?? "—"),
                Tuple.Create("مبلغ ثبت‌شده", InternalPrintLayout.Money(payment.Amount) + " " + invoice.Options.Currency));
            string effectiveAmountLabel = legacy ? "اثر این ردیف در ماندهٔ قطعی" : "مبلغ مؤثر در مانده طبق تنظیمات";
            string effectiveAmountValue = legacy ? "نامشخص تا تطبیق مدرک اولیه" : InternalPrintLayout.Money(payment.EffectiveAmount(invoice.Options.CalculateDecimals)) + " " + invoice.Options.Currency;
            InternalPrintLayout.AddPairs(details, fontSize,
                Tuple.Create(effectiveAmountLabel, effectiveAmountValue),
                Tuple.Create("محاسبه اعشار", invoice.Options.CalculateDecimals ? "روشن" : "خاموش؛ مبالغ اعشاری بریده می‌شوند"));
            InternalPrintLayout.AddPairs(details, fontSize,
                Tuple.Create("تاریخ پرداخت / وصول", InternalPrintLayout.Date(payment.PaymentDate)),
                Tuple.Create("تاریخ سررسید", InternalPrintLayout.Date(payment.DueDate)));
            InternalPrintLayout.AddPairs(details, fontSize,
                Tuple.Create("بانک", string.IsNullOrWhiteSpace(payment.Bank) ? "ثبت نشده" : payment.Bank),
                Tuple.Create("شمارهٔ چک", string.IsNullOrWhiteSpace(payment.ChequeNumber) ? "ندارد" : payment.ChequeNumber));
            InternalPrintLayout.AddPairs(details, fontSize,
                Tuple.Create("کد پیگیری", string.IsNullOrWhiteSpace(payment.TrackingCode) ? "ثبت نشده" : payment.TrackingCode),
                Tuple.Create("وضعیت", payment.StateLabel));
            if (!string.IsNullOrWhiteSpace(payment.Notes))
                InternalPrintLayout.AddPairs(details, fontSize,
                    Tuple.Create("توضیحات همین ردیف", payment.Notes),
                    Tuple.Create("تصویر مدرک", payment.HasReceiptEvidence ? "پیوست‌شده در پروندهٔ دیجیتال" : "پیوست ثبت نشده"));
            document.Blocks.Add(details);

            string statement;
            if (legacy)
                statement = "این ردیف از سوابق قدیمی بازیابی شده و تا تطبیق با مدرک اولیه، این برگه تأیید تازه یا رسید قطعی پرداخت محسوب نمی‌شود.";
            else if (!confirmed)
                statement = payment.IsCheque
                    ? "این ردیف سند / تعهد در انتظار ثبت شده است؛ تحویل یا صدور چک به‌تنهایی به معنی وصول یا تسویه نیست و مبلغ تا تأیید پرداخت / وصول واقعی در پرداخت قطعی منظور نمی‌شود."
                    : "این ردیف در انتظار پرداخت / دریافت یا تأیید است؛ تا ثبت تاریخ واقعی و تأیید، مبلغ پرداخت قطعی محسوب نمی‌شود.";
            else
                statement = "این رسید فقط پرداخت / وصول تأییدشدهٔ همین ردیف را با مبلغ، روش و تاریخ درج‌شده ثبت می‌کند و به‌تنهایی رسید ردیف‌های دیگر یا تسویهٔ کل فاکتور نیست.";
            document.Blocks.Add(InternalPrintLayout.Paragraph(statement, fontSize, true, TextAlignment.Justify, new SolidColorBrush(confirmed ? Color.FromRgb(40, 80, 66) : Color.FromRgb(112, 76, 18))));

            var signatures = InternalPrintLayout.Table(width, .5, .5);
            var signRow = new TableRow();
            signatures.RowGroups[0].Rows.Add(signRow);
            string payerRole = legacy ? "طرف پرداخت‌کنندهٔ ثبت‌شده" : confirmed ? "پرداخت‌کنندهٔ وجه" : payment.IsCheque ? "تحویل‌دهندهٔ چک / سند" : "طرف متعهد به پرداخت / ارائهٔ سند";
            string receiverRole = legacy ? "طرف دریافت‌کنندهٔ ثبت‌شده" : confirmed ? "دریافت‌کنندهٔ وجه / سند" : "دریافت‌کنندهٔ تعهد / ذی‌نفع";
            InternalPrintLayout.Cell(signRow,
                payerRole + "\n" + (payer ?? "نام ثبت نشده") + "\nتاریخ: ........................\nامضا: ........................",
                false, fontSize + 1);
            InternalPrintLayout.Cell(signRow,
                receiverRole + "\n" + (receiver ?? "نام ثبت نشده") + "\nتاریخ: ........................\nامضا: ........................",
                false, fontSize + 1);
            document.Blocks.Add(signatures);
            document.Blocks.Add(InternalPrintLayout.Paragraph("این برگه به فاکتور " + invoice.InvoiceNumber + " و فقط ردیف " + PersianText.Digits(index.ToString(CultureInfo.InvariantCulture)) + " مربوط است.", fontSize - 1, true, TextAlignment.Center));
            string footer = confirmed ? ReceiptWording.Payments : legacy ? ReceiptWording.LegacyPaymentReceiptCaveat : ReceiptWording.PendingPaymentReceiptCaveat;
            document.Blocks.Add(InternalPrintLayout.Paragraph(footer, fontSize - 2, false, TextAlignment.Justify, new SolidColorBrush(Color.FromRgb(77, 86, 90))));
            return document;
        }

        internal static FlowDocument Printable(Invoice invoice, BankTransactionAllocation allocation)
        {
            if (invoice == null) throw new ArgumentNullException(nameof(invoice));
            if (allocation == null) throw new ArgumentNullException(nameof(allocation));
            if (invoice.Options.KindUnconfirmed) throw new InvalidOperationException("نوع خرید یا فروش فاکتور مشخص نشده است.");
            if (invoice.Status == "پیش‌نویس") throw new InvalidOperationException("برگهٔ تخصیص مستقل فقط پس از صدور فاکتور چاپ می‌شود.");
            if (!string.IsNullOrWhiteSpace(allocation.InvoiceUid) && !string.Equals(allocation.InvoiceUid, invoice.Uid, StringComparison.Ordinal))
                throw new InvalidOperationException("این تخصیص به فاکتور انتخاب‌شده تعلق ندارد.");
            var document = InternalPrintLayout.Create(.85d);
            double width = InternalPrintLayout.UsableWidth(document);
            double fontSize = document.FontSize;

            document.Blocks.Add(InternalPrintLayout.Paragraph("برگهٔ تطبیق تخصیص تراکنش بانکی", fontSize + 6, true, TextAlignment.Center));
            document.Blocks.Add(InternalPrintLayout.Paragraph("برگهٔ تطبیق داخلی برای یک ردیف پیوند بانکی · جهت پروندهٔ حسابداری و بازبینی مدیریت", fontSize, true, TextAlignment.Center));
            var details = InternalPrintLayout.Table(width, .2, .3, .2, .3);
            InternalPrintLayout.AddPairs(details, fontSize,
                Tuple.Create("شمارهٔ فاکتور", invoice.InvoiceNumber ?? "—"),
                Tuple.Create("شناسهٔ تخصیص", allocation.AllocationId.ToString(CultureInfo.InvariantCulture)));
            InternalPrintLayout.AddPairs(details, fontSize,
                Tuple.Create("تاریخ تراکنش", InternalPrintLayout.Date(allocation.TransactionDate)),
                Tuple.Create("جهت", allocation.DirectionLabel));
            InternalPrintLayout.AddPairs(details, fontSize,
                Tuple.Create("بانک", allocation.Bank ?? "—"),
                Tuple.Create("شناسهٔ تراکنش", allocation.TransactionId ?? "—"));
            InternalPrintLayout.AddPairs(details, fontSize,
                Tuple.Create("شناسه / پیگیری", string.IsNullOrWhiteSpace(allocation.Reference) ? "ثبت نشده" : allocation.Reference),
                Tuple.Create("مبلغ تخصیص ثبت‌شده", InternalPrintLayout.Money(allocation.Amount) + " " + (allocation.Currency ?? invoice.Options.Currency)));
            InternalPrintLayout.AddPairs(details, fontSize,
                Tuple.Create("اثر مؤثر در مانده · فقط پیوند تأییدشده", InternalPrintLayout.Money(allocation.EffectiveAmount(invoice.Options.CalculateDecimals)) + " " + (allocation.Currency ?? invoice.Options.Currency)),
                Tuple.Create("محاسبه اعشار", invoice.Options.CalculateDecimals ? "روشن" : "خاموش؛ مبلغ اعشاری بریده می‌شود"));
            InternalPrintLayout.AddPairs(details, fontSize,
                Tuple.Create("وضعیت تخصیص", allocation.IsLinked ? "پیوند فعال" : "پیوند لغوشده"),
                Tuple.Create("وضعیت تأیید", allocation.ConfirmationLabel));
            if (!string.IsNullOrWhiteSpace(allocation.Description))
                InternalPrintLayout.AddPairs(details, fontSize,
                    Tuple.Create("شرح تراکنش", allocation.Description),
                    Tuple.Create("کد طرف حساب", allocation.CustomerCode ?? "—"));
            document.Blocks.Add(details);

            string note = !allocation.IsLinked
                ? "این پیوند لغو شده است و مبلغ آن در ماندهٔ فاکتور لحاظ نمی‌شود؛ این برگه صرفاً سابقهٔ تخصیص را نشان می‌دهد."
                : allocation.IsConfirmed
                    ? "تخصیص به تراکنش تأییدشده پیوند دارد؛ این برگه فقط همین مبلغ تخصیص‌یافته را مستند می‌کند و رسید کل تراکنش یا تسویهٔ کامل فاکتور نیست."
                    : "تراکنش یا تخصیص هنوز تأیید نشده است؛ تا تأیید واقعی، این مبلغ در پرداخت قطعی منظور نمی‌شود.";
            document.Blocks.Add(InternalPrintLayout.Paragraph(note, fontSize, true, TextAlignment.Justify, new SolidColorBrush(Color.FromRgb(85, 76, 36))));
            document.Blocks.Add(InternalPrintLayout.Paragraph(ReceiptWording.ManagementReview, fontSize - 1, false, TextAlignment.Justify));

            var signatures = InternalPrintLayout.Table(width, .5, .5);
            var signRow = new TableRow();
            signatures.RowGroups[0].Rows.Add(signRow);
            InternalPrintLayout.Cell(signRow, "ثبت و تطبیق حسابدار\nنام و سمت: ........................\nتاریخ: ........................\nامضا: ........................", false, fontSize + 1);
            InternalPrintLayout.Cell(signRow, "بازبینی مدیر / مافوق حسابدار\nنام و سمت: ........................\nتاریخ: ........................\nامضا: ........................", false, fontSize + 1);
            document.Blocks.Add(signatures);
            return document;
        }
    }
}
