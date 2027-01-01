using System;
using System.Collections.Generic;
using System.Data;
using System.Globalization;
using System.Linq;
using MazandashtInvoiceStudio.Models;
namespace MazandashtInvoiceStudio.Services
{
    internal sealed class DashboardProductChoice
    {
        public string Key { get; set; }
        public string Label { get; set; }
        public string ProductName { get; set; }
        public string ProductTypeName { get; set; }
        public string PackagingName { get; set; }
    }

    internal sealed class DashboardData
    {
        private sealed class RecentRecord
        {
            internal DateTime Date;
            internal string Number, Kind, Party, Status, Uid;
            internal decimal Amount, Balance;
        }

        internal decimal Purchases, MiscPurchases, Sales, Paid, Received, Receivables, Payables;
        internal decimal GrossPurchased, WeightBeforeLossPurchased, NetPurchased, GrossSold, WeightBeforeLossSold, NetSold, PurchasedLoss, SoldLoss;
        internal long Baskets;
        internal int DraftCount, UnknownCount, LegacyCount, IssuedDocumentCount, ReviewCount, OverduePaymentCount;
        internal int UnconfirmedWeighbridgeCount, WeighbridgeDifferenceCount;
        internal bool WeighbridgeAvailable = true;
        internal string WeighbridgeUnavailableMessage = "";
        internal string SelectedProductLabel = "";
        internal decimal SelectedGrossPurchased, SelectedWeightBeforeLossPurchased, SelectedNetPurchased;
        internal decimal SelectedGrossSold, SelectedWeightBeforeLossSold, SelectedNetSold;
        internal decimal SelectedPurchasedLoss, SelectedSoldLoss, SelectedNetMovement;
        internal decimal? SelectedAveragePurchasePrice, SelectedAverageSalePrice;
        internal bool SelectedProductAvailable;
        internal readonly List<DashboardProductChoice> ProductChoices = new List<DashboardProductChoice>();
        internal readonly List<OperationalProductLine> ProductLines = new List<OperationalProductLine>();
        internal readonly List<ChequeRegisterEntry> ChequeEntries = new List<ChequeRegisterEntry>();
        internal readonly DataTable Recent = new DataTable(), Drafts = new DataTable(), Pending = new DataTable(), Products = new DataTable(), Trend = new DataTable(), AlertRows = new DataTable();
        internal DashboardData()
        {
            foreach (var table in new[] { Recent, Drafts }) foreach (string col in new[] { "شماره", "تاریخ", "نوع", "طرف حساب", "وضعیت", "شناسه" }) table.Columns.Add(col);
            foreach (var table in new[] { Recent, Drafts })
            {
                table.Columns.Add("مبلغ", typeof(decimal)); table.Columns.Add("مانده", typeof(decimal));
                table.Columns.Add("تاریخ مرتب‌سازی", typeof(DateTime));
            }
            foreach (string col in new[] { "شماره", "طرف حساب", "روش", "شماره چک", "تاریخ / سررسید", "وضعیت", "دسته", "شناسه" }) Pending.Columns.Add(col);
            Pending.Columns.Add("مبلغ", typeof(decimal));
            Pending.Columns.Add("تاریخ مرتب‌سازی", typeof(DateTime));
            Products.Columns.Add("گرید / درجه");
            Products.Columns.Add("وزن ناخالص خرید (کیلوگرم)", typeof(decimal));
            Products.Columns.Add("وزن پیش از افت خرید (کیلوگرم)", typeof(decimal));
            Products.Columns.Add("وزن خالص خرید (کیلوگرم)", typeof(decimal));
            Products.Columns.Add("سهم خرید از وزن خالص (%)", typeof(decimal));
            Products.Columns.Add("افت خرید (کیلوگرم)", typeof(decimal));
            Products.Columns.Add("میانگین فی خرید (وزنی)", typeof(decimal));
            Products.Columns.Add("وزن ناخالص فروش (کیلوگرم)", typeof(decimal));
            Products.Columns.Add("وزن پیش از افت فروش (کیلوگرم)", typeof(decimal));
            Products.Columns.Add("وزن خالص فروش (کیلوگرم)", typeof(decimal));
            Products.Columns.Add("سهم فروش از وزن خالص (%)", typeof(decimal));
            Products.Columns.Add("افت فروش (کیلوگرم)", typeof(decimal));
            Products.Columns.Add("میانگین فی فروش (وزنی)", typeof(decimal));
            Trend.Columns.Add("بازه"); Trend.Columns.Add("خرید", typeof(decimal)); Trend.Columns.Add("فروش", typeof(decimal));
            Trend.Columns.Add("گردش خرید + فروش", typeof(decimal)); Trend.Columns.Add("تاریخ آغاز", typeof(DateTime));
            foreach (string column in new[] { "نوع هشدار", "شماره", "تاریخ", "نوع", "طرف حساب", "وضعیت", "شرح", "سررسید", "شناسه", "شناسه باسکول" })
                AlertRows.Columns.Add(column);
            foreach (string column in new[] { "مبلغ", "مانده", "وزن باسکول (کیلوگرم)", "وزن فاکتور (کیلوگرم)" })
                AlertRows.Columns.Add(column, typeof(decimal));
            AlertRows.Columns.Add("تاریخ مرتب‌سازی", typeof(DateTime));
        }

        internal static DashboardData Build(OperationalSnapshot snapshot, string currency, DateTime? start, DateTime? end,
            int periodIndex = 2, DateTime? asOf = null)
        {
            if (snapshot == null) throw new ArgumentNullException(nameof(snapshot));
            var data = new DashboardData();
            DateTime today = (asOf ?? DateTime.Today).Date;
            data.ChequeEntries.AddRange(ChequeRegisterService.Build(snapshot));
            Func<DateTime, bool> inRange = date =>
                (!start.HasValue || date.Date >= start.Value.Date) && (!end.HasValue || date.Date <= end.Value.Date);
            // Currency is a presentation choice only. Stored financial amounts share the Rial base,
            // so source display labels must never filter or split this snapshot.
            List<Invoice> invoicesForCurrency = snapshot.Invoices.Where(invoice => invoice != null).ToList();
            List<MiscellaneousPurchaseDocument> miscellaneousForCurrency = snapshot.MiscellaneousPurchases
                .Where(document => document != null).ToList();
            List<Invoice> selected = invoicesForCurrency.Where(invoice => inRange(invoice.IssueDate)).ToList();
            List<MiscellaneousPurchaseDocument> selectedMisc = miscellaneousForCurrency.Where(document => inRange(document.IssueDate)).ToList();
            var allInvoices = invoicesForCurrency.Where(invoice => !string.IsNullOrWhiteSpace(invoice.Uid))
                .GroupBy(invoice => invoice.Uid, StringComparer.Ordinal).ToDictionary(group => group.Key, group => group.First(), StringComparer.Ordinal);
            var recent = new List<RecentRecord>();
            data.UnknownCount = selected.Count(invoice => !IsKnownKind(invoice.Options));
            data.DraftCount = selected.Count(invoice => invoice.Status == "پیش‌نویس") + selectedMisc.Count(document => !document.IsIssued);

            foreach (Invoice invoice in selected.OrderByDescending(item => item.IssueDate)
                .ThenByDescending(item => item.InvoiceNumber, StringComparer.Ordinal))
            {
                bool draft = invoice.Status == "پیش‌نویس";
                bool kindUnknown = !IsKnownKind(invoice.Options);
                bool issued = IsIssued(invoice.Status);
                bool purchase = !kindUnknown && invoice.Options.Kind == "purchase";
                string kind = kindUnknown ? "تعیین نشده" : purchase ? "خرید" : "فروش";
                decimal invoiceBalance = !kindUnknown && !purchase
                    ? SalesReceiptPolicy.Balance(invoice, today) : invoice.Balance;
                string date = Core.PersianText.Digits(Core.JalaliDate.Format(invoice.IssueDate));
                recent.Add(new RecentRecord { Date = invoice.IssueDate.Date, Number = invoice.InvoiceNumber, Kind = kind,
                    Party = invoice.CustomerName, Status = invoice.Status, Uid = invoice.Uid, Amount = invoice.Total, Balance = invoiceBalance });
                if (draft)
                    data.Drafts.Rows.Add(invoice.InvoiceNumber, date, kind, invoice.CustomerName, invoice.Status, invoice.Uid,
                        invoice.Total, invoiceBalance, invoice.IssueDate.Date);
                if (draft) continue;

                string reviewReason = "";
                if (kindUnknown) reviewReason = "نوع خرید یا فروش سند مشخص نشده است.";
                if (!issued)
                    reviewReason = AppendReason(reviewReason, "وضعیت سند «" + (invoice.Status ?? "نامشخص") + "» نیازمند بررسی است.");
                int legacyPayments = invoice.Payments.Count(payment => payment.ConfirmationState == "legacy");
                data.LegacyCount += legacyPayments;
                if (legacyPayments > 0)
                    reviewReason = AppendReason(reviewReason, Persian(legacyPayments) + " پرداخت قدیمی برای تطبیق مدرک مبدأ.");
                int undatedOrFutureSales = !kindUnknown && !purchase
                    ? invoice.Payments.Count(payment => payment.ConfirmationState == "confirmed" &&
                        !SalesReceiptPolicy.IsEligible(payment, today)) : 0;
                if (undatedOrFutureSales > 0)
                    reviewReason = AppendReason(reviewReason, Persian(undatedOrFutureSales) +
                        " دریافت تأییدشدهٔ بدون تاریخ واقعی یا با تاریخ آینده از ماندهٔ قطعی فروش کنار گذاشته شد.");
                if (!string.IsNullOrWhiteSpace(reviewReason))
                {
                    data.ReviewCount++;
                    AddAlert(data, "review", invoice.InvoiceNumber, invoice.IssueDate, kind, invoice.CustomerName,
                        "نیازمند بررسی", reviewReason, invoice.Total, invoiceBalance, null, null, null, invoice.Uid, "");
                }
                if (!issued || kindUnknown) continue;

                data.IssuedDocumentCount++;
                AddAlert(data, "confirmed", invoice.InvoiceNumber, invoice.IssueDate, kind, invoice.CustomerName,
                    invoice.Status, "سند صادرشده در بازهٔ انتخابی.", invoice.Total, invoiceBalance, null, null, null, invoice.Uid, "");
                decimal recognizedPaid = purchase ? invoice.Paid : SalesReceiptPolicy.ConfirmedDatedAmount(invoice, today);
                if (purchase) { data.Purchases += invoice.Total; data.Paid += recognizedPaid; }
                else { data.Sales += invoice.Total; data.Received += recognizedPaid; }
                bool receivable = purchase ? invoiceBalance < 0m : invoiceBalance > 0m;
                if (receivable) data.Receivables += Math.Abs(invoiceBalance); else data.Payables += Math.Abs(invoiceBalance);
            }

            foreach (Invoice invoice in allInvoices.Values.Where(item => item.Status != "پیش‌نویس" &&
                IsKnownKind(item.Options) && IsIssued(item.Status)))
            {
                bool purchase = invoice.Options.Kind == "purchase";
                string kind = purchase ? "خرید" : "فروش";
                decimal invoiceBalance = purchase ? invoice.Balance : SalesReceiptPolicy.Balance(invoice, today);
                foreach (Payment payment in invoice.Payments)
                {
                    bool legacy = payment.ConfirmationState == "legacy";
                    bool pending = payment.ConfirmationState == "pending";
                    if (pending || legacy)
                    {
                        string state = legacy ? "نیازمند تطبیق" : "در انتظار";
                        DateTime? reviewDate = purchase ? payment.DueDate : payment.PaymentDate ?? payment.DueDate;
                        decimal amount = SalesReceiptPolicy.NormalizeAmount(payment.Amount, invoice.Options.CalculateDecimals);
                        AddPending(data, invoice.InvoiceNumber, invoice.CustomerName, payment.Method, payment.ChequeNumber,
                            reviewDate, state, purchase ? "پرداخت فاکتور" : "دریافت فروش · خارج از ماندهٔ قطعی",
                            invoice.Uid, amount, reviewDate ?? invoice.IssueDate);
                        if (pending && payment.DueDate.HasValue && payment.DueDate.Value.Date <= today)
                        {
                            data.OverduePaymentCount++;
                            AddAlert(data, "overdue", invoice.InvoiceNumber, payment.DueDate, purchase ? "پرداخت خرید" : "دریافت فروش",
                                invoice.CustomerName, "سررسید تا امروز", "پرداخت/وصول تأییدنشده و موعد آن گذشته یا امروز است.",
                                amount, invoiceBalance, null, null, payment.DueDate, invoice.Uid, "");
                        }
                        continue;
                    }

                    if (!purchase && !SalesReceiptPolicy.IsEligible(payment, today))
                    {
                        DateTime? reviewDate = payment.PaymentDate ?? payment.DueDate;
                        string state = payment.PaymentDate.HasValue
                            ? "تاریخ آینده · خارج از دریافت قطعی"
                            : "تاریخ واقعی ثبت نشده · خارج از دریافت قطعی";
                        decimal amount = SalesReceiptPolicy.NormalizeAmount(payment.Amount, invoice.Options.CalculateDecimals);
                        AddPending(data, invoice.InvoiceNumber, invoice.CustomerName, payment.Method, payment.ChequeNumber,
                            reviewDate, state, "دریافت فروش · خارج از ماندهٔ قطعی", invoice.Uid,
                            amount, reviewDate ?? invoice.IssueDate);
                        continue;
                    }

                    if (!payment.IsConfirmed) continue;
                    DateTime paymentDate = (purchase ? payment.PaymentDate ?? invoice.IssueDate : payment.PaymentDate.Value).Date;
                    if (!inRange(paymentDate)) continue;
                    recent.Add(new RecentRecord { Date = paymentDate, Number = invoice.InvoiceNumber,
                        Kind = purchase ? "پرداخت" : "دریافت", Party = invoice.CustomerName,
                        Status = payment.StateLabel, Uid = invoice.Uid, Amount = payment.Amount, Balance = invoiceBalance });
                }

                foreach (BankTransactionAllocation allocation in invoice.BankTransactionAllocations.Where(item => item.IsLinked))
                {
                    if (!allocation.IsConfirmed)
                    {
                        AddPending(data, invoice.InvoiceNumber, invoice.CustomerName, "تخصیص دفتر بانکی", allocation.Reference,
                            allocation.TransactionDate, "در انتظار تأیید", "تخصیص بانکی", invoice.Uid, allocation.Amount, allocation.TransactionDate);
                        continue;
                    }
                    if (!inRange(allocation.TransactionDate)) continue;
                    recent.Add(new RecentRecord { Date = allocation.TransactionDate.Date, Number = invoice.InvoiceNumber,
                        Kind = purchase ? "پرداخت بانکی" : "دریافت بانکی", Party = invoice.CustomerName,
                        Status = allocation.ConfirmationLabel, Uid = invoice.Uid, Amount = allocation.Amount, Balance = invoiceBalance });
                }
            }

            foreach (MiscellaneousPurchaseDocument document in selectedMisc.OrderByDescending(item => item.IssueDate)
                .ThenByDescending(item => item.DocumentNumber, StringComparer.Ordinal))
            {
                string date = Core.PersianText.Digits(Core.JalaliDate.Format(document.IssueDate));
                string uid = MiscellaneousPurchaseService.BankDocumentPrefix + document.Uid;
                recent.Add(new RecentRecord { Date = document.IssueDate.Date, Number = document.DocumentNumber, Kind = "خرید متفرقه",
                    Party = document.CustomerNameSnapshot, Status = document.StatusLabel, Uid = uid, Amount = document.Total, Balance = document.Balance });
                if (!document.IsIssued)
                {
                    data.Drafts.Rows.Add(document.DocumentNumber, date, "خرید متفرقه", document.CustomerNameSnapshot,
                        document.StatusLabel, uid, document.Total, document.Balance, document.IssueDate.Date);
                    continue;
                }
                data.IssuedDocumentCount++;
                data.Purchases += document.Total;
                data.MiscPurchases += document.Total;
                data.Paid += document.Paid;
                if (document.Balance > 0m) data.Payables += document.Balance;
                else if (document.Balance < 0m) data.Receivables += Math.Abs(document.Balance);
                AddAlert(data, "confirmed", document.DocumentNumber, document.IssueDate, "خرید متفرقه",
                    document.CustomerNameSnapshot, document.StatusLabel, "سند خرید متفرقهٔ صادرشده در بازهٔ انتخابی.",
                    document.Total, document.Balance, null, null, null, uid, "");
            }

            foreach (MiscellaneousPurchaseDocument document in miscellaneousForCurrency.Where(item => item.IsIssued))
            {
                string uid = MiscellaneousPurchaseService.BankDocumentPrefix + document.Uid;
                foreach (MiscellaneousPurchasePayment payment in document.Payments)
                {
                    DateTime? due = payment.DueDate;
                    if (!payment.IsConfirmed)
                    {
                        string state = payment.ConfirmationState == "pending" ? "در انتظار" : "نیازمند تطبیق";
                        AddPending(data, document.DocumentNumber, document.CustomerNameSnapshot, payment.Method,
                            payment.ChequeNumber, due, state, "پرداخت خرید متفرقه", uid, payment.Amount, due ?? document.IssueDate);
                        if (payment.ConfirmationState == "pending" && due.HasValue && due.Value.Date <= today)
                        {
                            data.OverduePaymentCount++;
                            AddAlert(data, "overdue", document.DocumentNumber, due, "پرداخت خرید متفرقه",
                                document.CustomerNameSnapshot, "سررسید تا امروز", "پرداخت تأییدنشده و موعد آن گذشته یا امروز است.",
                                payment.Amount, document.Balance, null, null, due, uid, "");
                        }
                        continue;
                    }
                    DateTime paymentDate = (payment.PaymentDate ?? document.IssueDate).Date;
                    if (inRange(paymentDate))
                        recent.Add(new RecentRecord { Date = paymentDate, Number = document.DocumentNumber,
                            Kind = "پرداخت خرید متفرقه", Party = document.CustomerNameSnapshot,
                            Status = payment.ConfirmationLabel, Uid = uid, Amount = payment.Amount, Balance = document.Balance });
                }
                foreach (MiscPurchaseBankAllocation allocation in document.BankAllocations.Where(item => item.IsLinked))
                {
                    if (!allocation.IsConfirmed)
                    {
                        AddPending(data, document.DocumentNumber, document.CustomerNameSnapshot, "تخصیص دفتر بانکی",
                            allocation.Reference, allocation.TransactionDate, "در انتظار تأیید", "تخصیص بانکی", uid,
                            allocation.Amount, allocation.TransactionDate);
                        continue;
                    }
                    if (inRange(allocation.TransactionDate))
                        recent.Add(new RecentRecord { Date = allocation.TransactionDate.Date, Number = document.DocumentNumber,
                            Kind = "پرداخت بانکی خرید متفرقه", Party = document.CustomerNameSnapshot,
                            Status = allocation.ConfirmationLabel, Uid = uid, Amount = allocation.Amount, Balance = document.Balance });
                }
            }

            foreach (RecentRecord row in recent.OrderByDescending(item => item.Date)
                .ThenByDescending(item => item.Number, StringComparer.Ordinal).Take(18))
                data.Recent.Rows.Add(row.Number, Core.PersianText.Digits(Core.JalaliDate.Format(row.Date)), row.Kind, row.Party,
                    row.Status, row.Uid, row.Amount, row.Balance, row.Date);
            data.Recent.DefaultView.Sort = "[تاریخ مرتب‌سازی] DESC, [شماره] DESC";
            data.Drafts.DefaultView.Sort = "[تاریخ مرتب‌سازی] DESC, [شماره] DESC";
            data.Pending.DefaultView.Sort = "[تاریخ مرتب‌سازی] ASC, [شماره] ASC";

            var selectedIssued = selected.Where(invoice => IsIssued(invoice.Status) && IsKnownKind(invoice.Options))
                .ToDictionary(invoice => invoice.Uid, invoice => invoice, StringComparer.Ordinal);
            foreach (Invoice invoice in selectedIssued.Values)
                data.ProductInvoiceKinds[invoice.Uid] = invoice.Options.Kind == "purchase";
            foreach (OperationalProductLine line in snapshot.ProductLines.Where(item => item != null && selectedIssued.ContainsKey(item.InvoiceUid)))
            {
                Invoice invoice = selectedIssued[line.InvoiceUid];
                data.ProductLines.Add(line);
                if (invoice.Options.Kind == "purchase")
                {
                    data.GrossPurchased += line.GrossWeightKg;
                    data.WeightBeforeLossPurchased += line.WeightBeforeLossKg;
                    data.NetPurchased += line.NetWeightKg;
                    data.PurchasedLoss += line.LossWeightKg;
                    data.Baskets = checked(data.Baskets + line.BasketCount);
                }
                else
                {
                    data.GrossSold += line.GrossWeightKg;
                    data.WeightBeforeLossSold += line.WeightBeforeLossKg;
                    data.NetSold += line.NetWeightKg;
                    data.SoldLoss += line.LossWeightKg;
                }
            }
            data.ProductChoices.AddRange(data.ProductLines.GroupBy(line => ProductKey(line.ProductName, line.ProductTypeName, line.PackagingName))
                .Select(group =>
                {
                    OperationalProductLine first = group.First();
                    string product = DisplayValue(first.ProductName);
                    string type = DisplayValue(first.ProductTypeName);
                    string packaging = DisplayValue(first.PackagingName);
                    string label = product;
                    if (first.PackagingName?.Trim().Length > 0) label += " · " + packaging;
                    if (first.ProductTypeName?.Trim().Length > 0 && !string.Equals(first.ProductTypeName.Trim(), first.ProductName?.Trim(), StringComparison.Ordinal))
                        label += " · " + type;
                    return new DashboardProductChoice { Key = group.Key, Label = label, ProductName = first.ProductName ?? "",
                        ProductTypeName = first.ProductTypeName ?? "", PackagingName = first.PackagingName ?? "" };
                })
                .OrderBy(choice => choice.Label, StringComparer.CurrentCulture));
            data.SelectProduct(data.ProductChoices.FirstOrDefault()?.Key);

            BuildTrend(data, invoicesForCurrency, miscellaneousForCurrency, currency, periodIndex, start, today);
            BuildWeighbridgeAlerts(data, snapshot, today);
            return data;
        }

        internal void SelectProduct(string key)
        {
            Products.Clear();
            SelectedProductAvailable = false;
            SelectedProductLabel = "";
            SelectedGrossPurchased = SelectedWeightBeforeLossPurchased = SelectedNetPurchased = 0m;
            SelectedGrossSold = SelectedWeightBeforeLossSold = SelectedNetSold = 0m;
            SelectedPurchasedLoss = SelectedSoldLoss = SelectedNetMovement = 0m;
            SelectedAveragePurchasePrice = SelectedAverageSalePrice = null;
            DashboardProductChoice choice = ProductChoices.FirstOrDefault(item => string.Equals(item.Key, key, StringComparison.Ordinal));
            if (choice == null) return;

            List<OperationalProductLine> lines = ProductLines.Where(line =>
                string.Equals(ProductKey(line.ProductName, line.ProductTypeName, line.PackagingName), choice.Key, StringComparison.Ordinal)).ToList();
            SelectedProductAvailable = lines.Count > 0;
            SelectedProductLabel = choice.Label;
            List<OperationalProductLine> purchaseLines = lines.Where(line => IsPurchase(line.InvoiceUid)).ToList();
            List<OperationalProductLine> saleLines = lines.Where(line => !IsPurchase(line.InvoiceUid)).ToList();
            SelectedGrossPurchased = purchaseLines.Sum(line => line.GrossWeightKg);
            SelectedWeightBeforeLossPurchased = purchaseLines.Sum(line => line.WeightBeforeLossKg);
            SelectedNetPurchased = purchaseLines.Sum(line => line.NetWeightKg);
            SelectedPurchasedLoss = purchaseLines.Sum(line => line.LossWeightKg);
            SelectedGrossSold = saleLines.Sum(line => line.GrossWeightKg);
            SelectedWeightBeforeLossSold = saleLines.Sum(line => line.WeightBeforeLossKg);
            SelectedNetSold = saleLines.Sum(line => line.NetWeightKg);
            SelectedSoldLoss = saleLines.Sum(line => line.LossWeightKg);
            SelectedNetMovement = SelectedNetPurchased - SelectedNetSold;
            SelectedAveragePurchasePrice = WeightedPrice(purchaseLines);
            SelectedAverageSalePrice = WeightedPrice(saleLines);
            decimal totalPurchaseNet = SelectedNetPurchased, totalSaleNet = SelectedNetSold;

            foreach (var group in lines.GroupBy(line => DisplayValue(line.GradeSnapshot))
                .OrderBy(group => group.Key, StringComparer.CurrentCulture))
            {
                List<OperationalProductLine> gradePurchase = group.Where(line => IsPurchase(line.InvoiceUid)).ToList();
                List<OperationalProductLine> gradeSales = group.Where(line => !IsPurchase(line.InvoiceUid)).ToList();
                decimal purchaseNet = gradePurchase.Sum(line => line.NetWeightKg);
                decimal saleNet = gradeSales.Sum(line => line.NetWeightKg);
                Products.Rows.Add(group.Key,
                    gradePurchase.Sum(line => line.GrossWeightKg), gradePurchase.Sum(line => line.WeightBeforeLossKg), purchaseNet,
                    totalPurchaseNet > 0m ? (object)(purchaseNet / totalPurchaseNet * 100m) : DBNull.Value,
                    gradePurchase.Sum(line => line.LossWeightKg), (object)WeightedPrice(gradePurchase) ?? DBNull.Value,
                    gradeSales.Sum(line => line.GrossWeightKg), gradeSales.Sum(line => line.WeightBeforeLossKg), saleNet,
                    totalSaleNet > 0m ? (object)(saleNet / totalSaleNet * 100m) : DBNull.Value,
                    gradeSales.Sum(line => line.LossWeightKg), (object)WeightedPrice(gradeSales) ?? DBNull.Value);
            }

            bool IsPurchase(string invoiceUid)
            {
                return ProductInvoiceKinds.TryGetValue(invoiceUid ?? "", out bool purchase) && purchase;
            }
        }

        private Dictionary<string, bool> ProductInvoiceKinds { get; } = new Dictionary<string, bool>(StringComparer.Ordinal);

        internal bool IsPurchaseProductLine(string invoiceUid)
        {
            return ProductInvoiceKinds.TryGetValue(invoiceUid ?? "", out bool purchase) && purchase;
        }

        private static decimal? WeightedPrice(IEnumerable<OperationalProductLine> lines)
        {
            decimal weight = 0m, amount = 0m;
            foreach (OperationalProductLine line in lines)
            {
                weight += line.NetWeightKg;
                amount += line.UnitPrice * line.NetWeightKg;
            }
            return weight > 0m ? (decimal?)(amount / weight) : null;
        }

        private static void BuildTrend(DashboardData data, IEnumerable<Invoice> invoices, IEnumerable<MiscellaneousPurchaseDocument> miscellaneous,
            string currency, int periodIndex, DateTime? selectedStart, DateTime today)
        {
            var calendar = new PersianCalendar();
            var buckets = new List<Tuple<DateTime, DateTime, string>>();
            if (periodIndex == 0)
            {
                DateTime first = today.AddDays(-6);
                for (int index = 0; index < 7; index++)
                {
                    DateTime date = first.AddDays(index);
                    buckets.Add(Tuple.Create(date, date, Core.PersianText.Digits(Core.JalaliDate.Format(date).Substring(5))));
                }
            }
            else if (periodIndex == 1)
            {
                DateTime first = (selectedStart ?? calendar.ToDateTime(calendar.GetYear(today), calendar.GetMonth(today), 1, 0, 0, 0, 0)).Date;
                int count = Math.Max(1, (today - first).Days / 7 + 1);
                for (int index = 0; index < count; index++)
                {
                    DateTime from = first.AddDays(index * 7);
                    DateTime to = from.AddDays(6) < today ? from.AddDays(6) : today;
                    string label = "هفتهٔ " + Core.PersianText.Digits((index + 1).ToString(CultureInfo.InvariantCulture)) +
                        " · " + Core.PersianText.Digits(Core.JalaliDate.Format(from).Substring(5));
                    buckets.Add(Tuple.Create(from, to, label));
                }
            }
            else
            {
                DateTime currentMonth = calendar.ToDateTime(calendar.GetYear(today), calendar.GetMonth(today), 1, 0, 0, 0, 0);
                DateTime first = selectedStart ?? calendar.AddMonths(currentMonth, -11);
                DateTime monthStart = calendar.ToDateTime(calendar.GetYear(first), calendar.GetMonth(first), 1, 0, 0, 0, 0);
                while (monthStart <= currentMonth)
                {
                    DateTime from = monthStart < first ? first : monthStart;
                    DateTime nextMonth = calendar.AddMonths(monthStart, 1);
                    DateTime to = nextMonth.AddDays(-1);
                    if (to > today) to = today;
                    if (to >= from)
                        buckets.Add(Tuple.Create(from, to, Core.PersianText.Digits(Core.JalaliDate.Format(monthStart).Substring(0, 7))));
                    monthStart = nextMonth;
                }
            }

            List<Invoice> invoiceList = invoices.Where(invoice => invoice != null && IsIssued(invoice.Status) && IsKnownKind(invoice.Options)).ToList();
            List<MiscellaneousPurchaseDocument> miscList = miscellaneous.Where(document => document != null && document.IsIssued).ToList();
            foreach (var bucket in buckets)
            {
                decimal purchases = invoiceList.Where(invoice => invoice.Options.Kind == "purchase" && invoice.IssueDate.Date >= bucket.Item1.Date && invoice.IssueDate.Date <= bucket.Item2.Date).Sum(invoice => invoice.Total)
                    + miscList.Where(document => document.IssueDate.Date >= bucket.Item1.Date && document.IssueDate.Date <= bucket.Item2.Date).Sum(document => document.Total);
                decimal sales = invoiceList.Where(invoice => invoice.Options.Kind == "sale" && invoice.IssueDate.Date >= bucket.Item1.Date && invoice.IssueDate.Date <= bucket.Item2.Date).Sum(invoice => invoice.Total);
                data.Trend.Rows.Add(bucket.Item3, purchases, sales, purchases + sales, bucket.Item1.Date);
            }
            data.Trend.DefaultView.Sort = "[تاریخ آغاز] ASC";
        }

        private static void BuildWeighbridgeAlerts(DashboardData data, OperationalSnapshot snapshot, DateTime asOf)
        {
            List<WeighbridgeLedgerRecord> rows;
            try { rows = WeighbridgeLedgerService.LoadRows(); }
            catch (Exception ex)
            {
                data.WeighbridgeAvailable = false;
                data.WeighbridgeUnavailableMessage = ex.Message;
                return;
            }

            var linesByRecordId = snapshot.ProductLines.Where(line => !string.IsNullOrWhiteSpace(line.WeighbridgeRecordId))
                .GroupBy(line => line.WeighbridgeRecordId, StringComparer.Ordinal)
                .ToDictionary(group => group.Key, group => group.First(), StringComparer.Ordinal);
            var linesByInvoice = snapshot.ProductLines.Where(line => !string.IsNullOrWhiteSpace(line.InvoiceUid))
                .GroupBy(line => line.InvoiceUid, StringComparer.Ordinal)
                .ToDictionary(group => group.Key, group => group.ToList(), StringComparer.Ordinal);
            var invoiceByUid = snapshot.Invoices.Where(invoice => !string.IsNullOrWhiteSpace(invoice.Uid))
                .GroupBy(invoice => invoice.Uid, StringComparer.Ordinal)
                .ToDictionary(group => group.Key, group => group.First(), StringComparer.Ordinal);

            foreach (WeighbridgeLedgerRecord row in rows)
            {
                bool confirmed = string.Equals(row.WorkflowStatus, WeighbridgeInvoiceLinkService.InvoicedWorkflowStatus, StringComparison.Ordinal);
                if (!confirmed)
                {
                    data.UnconfirmedWeighbridgeCount++;
                    DateTime? rowDate = TryJalaliDate(row.EventDateFA, out DateTime parsedDate) ? parsedDate : (DateTime?)null;
                    AddAlert(data, "weighbridge-open", row.RecordId, rowDate, row.OperationDisplay, row.AccountDisplay,
                        row.WorkflowStatus, "ردیف باسکول هنوز وضعیت فاکتورشدهٔ تأییدشده ندارد.", null, null,
                        TryDecimal(row.GrossWeight, out decimal openWeight) ? (decimal?)openWeight : null, null, null,
                        row.InvoiceUid, row.RecordId);
                }

                if (string.IsNullOrWhiteSpace(row.InvoiceUid)) continue;
                OperationalProductLine line = null;
                if (!string.IsNullOrWhiteSpace(row.RecordId)) linesByRecordId.TryGetValue(row.RecordId, out line);
                if (line == null && linesByInvoice.TryGetValue(row.InvoiceUid, out List<OperationalProductLine> invoiceLines) && invoiceLines.Count == 1)
                    line = invoiceLines[0];
                bool weightValid = TryDecimal(row.GrossWeight, out decimal sourceWeight);
                bool basketValid = TryDecimal(row.BasketCount, out decimal sourceBaskets);
                bool grossDifference = line == null || !weightValid || sourceWeight != line.GrossWeightKg;
                bool basketDifference = line == null || !basketValid || sourceBaskets != line.BasketCount;
                if (!grossDifference && !basketDifference) continue;

                data.WeighbridgeDifferenceCount++;
                invoiceByUid.TryGetValue(row.InvoiceUid, out Invoice linkedInvoice);
                DateTime? linkedDate = linkedInvoice == null ?
                    (TryJalaliDate(row.EventDateFA, out DateTime parsedLinkedDate) ? parsedLinkedDate : (DateTime?)null) : linkedInvoice.IssueDate;
                string reason = line == null ? "قلم متناظر فاکتور برای پیوند باسکول پیدا نشد یا پیوند مبهم است." :
                    !weightValid ? "وزن ناخالص در ردیف باسکول قابل خواندن نیست." :
                    !basketValid ? "تعداد سبد در ردیف باسکول قابل خواندن نیست." :
                    grossDifference && string.Equals(row.OperationDisplay, "فروش", StringComparison.Ordinal)
                        ? "وزن ناخالص خام با قلم فروش متفاوت است؛ صدور فاکتور پیوندخورده تا تطبیق دقیق متوقف می‌شود."
                        : grossDifference ? "وزن ناخالص خام با قلم فاکتور متفاوت است؛ ردیف برای بازبینی است."
                        : "تعداد سبد با قلم فاکتور متفاوت است؛ ردیف برای بازبینی است.";
                string linkedKind = linkedInvoice == null ? row.OperationDisplay : !IsKnownKind(linkedInvoice.Options) ? "تعیین نشده" :
                    linkedInvoice.Options.Kind == "purchase" ? "خرید" : "فروش";
                AddAlert(data, "weight-difference", linkedInvoice?.InvoiceNumber ?? row.RecordId, linkedDate,
                    linkedKind, linkedInvoice?.CustomerName ?? row.AccountDisplay, "بازبینی خام", reason, linkedInvoice?.Total,
                    linkedInvoice == null ? (decimal?)null : SalesReceiptPolicy.Balance(linkedInvoice, asOf),
                    weightValid ? (decimal?)sourceWeight : null,
                    line == null ? (decimal?)null : line.GrossWeightKg, null, row.InvoiceUid, row.RecordId);
            }
        }

        private static void AddPending(DashboardData data, string number, string party, string method, string reference,
            DateTime? dueDate, string status, string category, string uid, decimal amount, DateTime sortDate)
        {
            data.Pending.Rows.Add(number ?? "", party ?? "", method ?? "", reference ?? "",
                dueDate.HasValue ? Core.PersianText.Digits(Core.JalaliDate.Format(dueDate.Value)) : "تعیین نشده",
                status ?? "", category ?? "", uid ?? "", amount, sortDate.Date);
        }

        private static void AddAlert(DashboardData data, string key, string number, DateTime? date, string kind, string party,
            string status, string reason, decimal? amount, decimal? balance, decimal? sourceWeight, decimal? invoiceWeight,
            DateTime? dueDate, string uid, string weighbridgeId)
        {
            data.AlertRows.Rows.Add(key ?? "", number ?? "", date.HasValue ? Core.PersianText.Digits(Core.JalaliDate.Format(date.Value)) : "—",
                kind ?? "", party ?? "", status ?? "", reason ?? "",
                dueDate.HasValue ? Core.PersianText.Digits(Core.JalaliDate.Format(dueDate.Value)) : "—",
                uid ?? "", weighbridgeId ?? "", amount.HasValue ? (object)amount.Value : DBNull.Value,
                balance.HasValue ? (object)balance.Value : DBNull.Value,
                sourceWeight.HasValue ? (object)sourceWeight.Value : DBNull.Value,
                invoiceWeight.HasValue ? (object)invoiceWeight.Value : DBNull.Value,
                date.HasValue ? (object)date.Value.Date : DBNull.Value);
        }

        private static bool TryJalaliDate(string value, out DateTime date)
        {
            try { date = FinancialImport.ParseDate(value); return true; }
            catch { date = default(DateTime); return false; }
        }

        private static bool TryDecimal(string value, out decimal result)
        {
            return decimal.TryParse(value, NumberStyles.Number, CultureInfo.InvariantCulture, out result);
        }

        private static string AppendReason(string current, string next) =>
            string.IsNullOrWhiteSpace(current) ? next : current + " " + next;

        private static string Persian(int value) => Core.PersianText.Digits(value.ToString(CultureInfo.InvariantCulture));

        private static bool IsIssued(string status) =>
            string.Equals(status, "صادرشده", StringComparison.Ordinal) ||
            string.Equals(status, "ارسال‌شده برای چاپ", StringComparison.Ordinal);

        private static bool IsKnownKind(InvoiceOptions options) => options != null && !options.KindUnconfirmed &&
            (string.Equals(options.Kind, "purchase", StringComparison.Ordinal) || string.Equals(options.Kind, "sale", StringComparison.Ordinal));

        private static string DisplayValue(string value) => string.IsNullOrWhiteSpace(value)
            ? SalesProductReportBuilder.Unrecorded : value.Trim();

        private static string ProductKey(string productName, string productTypeName, string packagingName)
        {
            string product = productName ?? "", type = productTypeName ?? "", packaging = packagingName ?? "";
            return product.Length.ToString(CultureInfo.InvariantCulture) + ":" + product +
                type.Length.ToString(CultureInfo.InvariantCulture) + ":" + type +
                packaging.Length.ToString(CultureInfo.InvariantCulture) + ":" + packaging;
        }
    }
}
