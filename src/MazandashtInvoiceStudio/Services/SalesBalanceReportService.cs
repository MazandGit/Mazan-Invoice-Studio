using System;
using System.Collections.Generic;
using System.Data;
using System.Data.SQLite;
using System.Globalization;
using MazandashtInvoiceStudio.Core;
using MazandashtInvoiceStudio.Models;

namespace MazandashtInvoiceStudio.Services
{
    /// <summary>
    /// Sales receivables grouped by account and the currency recorded on each document/transaction.
    /// Sales, invoice payment rows and bank credits remain independent sources; no transaction-to-invoice
    /// allocation table is consulted.
    /// </summary>
    internal static class SalesBalanceReportService
    {
        private const string IssuedSql = "Status IN ('صادرشده','ارسال‌شده برای چاپ')";

        private sealed class SaleDocument
        {
            internal string Uid, InvoiceNumber, CustomerCode, CustomerName;
            internal DateTime IssueDate;
            internal decimal Discount, Extra, Subtotal;
            internal decimal? ManualNetAmount, AmountSnapshot;
            internal InvoiceOptions Options;
            internal BalanceRow Account;
        }

        private sealed class BalanceRow
        {
            internal string Key, CustomerCode, CustomerName, Currency;
            internal decimal SalesSnapshotBefore, SalesLegacyBefore;
            internal decimal SalesSnapshotPeriod, SalesLegacyPeriod;
            internal decimal InvoicePaymentsBefore, InvoicePaymentsPeriod;
            internal decimal BankCreditsBefore, BankCreditsPeriod;
            internal decimal PendingChecksInPeriod, PendingChecksThroughEnd, PendingChecksUndated;
            internal decimal ConfirmedInvoicePaymentsUndated;
            internal decimal LegacyInvoicePaymentsBefore, LegacyInvoicePaymentsPeriod, LegacyInvoicePaymentsUndated;
            internal int LegacyInvoicesBefore, LegacyInvoicesPeriod;
            internal int LegacyPaymentRowsThroughEnd, LegacyPaymentRowsUndated;
        }

        internal static DataTable Build(DateTime fromDate, DateTime throughDate)
        {
            DateTime start = fromDate.Date;
            DateTime end = throughDate.Date;
            if (start > end) throw new ArgumentException("تاریخ آغاز بازه بعد از تاریخ پایان است.");

            var accounts = new Dictionary<string, BalanceRow>(StringComparer.Ordinal);
            var sales = new Dictionary<string, SaleDocument>(StringComparer.Ordinal);
            using (var connection = Database.Open())
            {
                ReadSales(connection, accounts, sales, start, end);
                ReadLineSubtotals(connection, sales);
                AddSalesAmounts(accounts, sales.Values, start, end);
                ReadInvoiceReceipts(connection, sales, start, end);
                ReadConfirmedBankCredits(connection, accounts, start, end);
            }

            DataTable table = CreateTable();
            foreach (BalanceRow account in accounts.Values)
            {
                decimal salesBefore = account.SalesSnapshotBefore + account.SalesLegacyBefore;
                decimal salesPeriod = account.SalesSnapshotPeriod + account.SalesLegacyPeriod;
                decimal salesToEnd = salesBefore + salesPeriod;
                decimal invoiceReceiptsBefore = account.InvoicePaymentsBefore;
                decimal invoiceReceiptsPeriod = account.InvoicePaymentsPeriod;
                decimal invoiceReceiptsToEnd = invoiceReceiptsBefore + invoiceReceiptsPeriod;
                decimal bankCreditsBefore = account.BankCreditsBefore;
                decimal bankCreditsPeriod = account.BankCreditsPeriod;
                decimal bankCreditsToEnd = bankCreditsBefore + bankCreditsPeriod;
                decimal openingBalance = salesBefore - invoiceReceiptsBefore - bankCreditsBefore;
                decimal periodMovement = salesPeriod - invoiceReceiptsPeriod - bankCreditsPeriod;
                decimal closingBalance = openingBalance + periodMovement;
                decimal forecastBalance = closingBalance - account.PendingChecksThroughEnd;
                decimal legacyInvoiceReceiptsToEnd = account.LegacyInvoicePaymentsBefore + account.LegacyInvoicePaymentsPeriod;
                table.Rows.Add(
                    account.CustomerCode, account.CustomerName, account.Currency,
                    salesToEnd, account.SalesLegacyBefore + account.SalesLegacyPeriod, invoiceReceiptsToEnd,
                    bankCreditsToEnd, closingBalance, openingBalance,
                    salesPeriod, account.SalesSnapshotPeriod, account.SalesLegacyPeriod,
                    invoiceReceiptsPeriod, bankCreditsPeriod, periodMovement, closingBalance,
                    account.PendingChecksInPeriod, account.PendingChecksThroughEnd, forecastBalance,
                    account.LegacyInvoicesBefore + account.LegacyInvoicesPeriod,
                    legacyInvoiceReceiptsToEnd, account.LegacyInvoicePaymentsPeriod, account.LegacyInvoicePaymentsUndated,
                    account.ConfirmedInvoicePaymentsUndated, account.PendingChecksUndated,
                    account.LegacyPaymentRowsThroughEnd, account.LegacyPaymentRowsUndated);
            }
            return table;
        }

        private static DataTable CreateTable()
        {
            var table = new DataTable();
            table.Columns.Add("کد حساب", typeof(string));
            table.Columns.Add("طرف حساب", typeof(string));
            table.Columns.Add("واحد پول", typeof(string));
            table.Columns.Add("فروش کل تا پایان بازه", typeof(decimal));
            table.Columns.Add("از فروش تا پایان بازه · Legacy محاسباتی", typeof(decimal));
            table.Columns.Add("دریافت فاکتوری قطعی تا پایان بازه", typeof(decimal));
            table.Columns.Add("واریزی بانکی قطعی تا پایان بازه", typeof(decimal));
            table.Columns.Add("مانده قطعی تا تاریخ گزارش", typeof(decimal));
            table.Columns.Add("مانده قطعی ابتدای بازه", typeof(decimal));
            table.Columns.Add("فروش کل بازه", typeof(decimal));
            table.Columns.Add("فروش Snapshot در بازه", typeof(decimal));
            table.Columns.Add("فروش Legacy محاسباتی در بازه", typeof(decimal));
            table.Columns.Add("دریافت فاکتوری قطعی در بازه", typeof(decimal));
            table.Columns.Add("واریزی بانکی قطعی در بازه", typeof(decimal));
            table.Columns.Add("خالص گردش قطعی بازه", typeof(decimal));
            table.Columns.Add("مانده قطعی پایان بازه", typeof(decimal));
            table.Columns.Add("چک pending سررسید در بازه", typeof(decimal));
            table.Columns.Add("چک pending سررسید تا پایان بازه", typeof(decimal));
            table.Columns.Add("مانده پیش‌بینی‌شده پایان بازه", typeof(decimal));
            table.Columns.Add("تعداد فاکتور Legacy تا پایان بازه", typeof(int));
            table.Columns.Add("دریافت فاکتوری Legacy با تاریخ تا پایان بازه · غیرقطعی", typeof(decimal));
            table.Columns.Add("دریافت فاکتوری Legacy با تاریخ در بازه · غیرقطعی", typeof(decimal));
            table.Columns.Add("دریافت فاکتوری Legacy بدون تاریخ معتبر · خارج از مانده قطعی", typeof(decimal));
            table.Columns.Add("دریافت فاکتوری تأییدشده بدون تاریخ واقعی · خارج از مانده قطعی", typeof(decimal));
            table.Columns.Add("چک pending بدون سررسید معتبر · خارج از پیش‌بینی", typeof(decimal));
            table.Columns.Add("تعداد ردیف‌های پرداخت Legacy تا پایان بازه", typeof(int));
            table.Columns.Add("تعداد ردیف‌های پرداخت Legacy بدون تاریخ معتبر", typeof(int));
            return table;
        }

        private static void ReadSales(SQLiteConnection connection, Dictionary<string, BalanceRow> accounts,
            Dictionary<string, SaleDocument> sales, DateTime start, DateTime end)
        {
            using (var command = connection.CreateCommand())
            {
                command.CommandText = @"SELECT Uid,InvoiceNumber,IssueDate,COALESCE(CustomerCode,''),COALESCE(CustomerName,''),
COALESCE(DiscountAmountExact,CAST(DiscountAmount AS TEXT)),
COALESCE(ExtraCostExact,CAST(ExtraCost AS TEXT)),ManualNetAmountExact,InvoiceAmountSnapshotExact,OptionsJson
FROM Invoices WHERE InvoiceKind='sale' AND " + IssuedSql + " AND IssueDate<=@end ORDER BY IssueDate,InvoiceNumber";
                command.Parameters.AddWithValue("@end", end.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture));
                using (var reader = command.ExecuteReader())
                {
                    while (reader.Read())
                    {
                        string uid = reader.GetString(0);
                        InvoiceOptions options;
                        try { options = InvoiceOptions.FromJson(reader.IsDBNull(9) ? null : reader.GetString(9)); }
                        catch (Exception ex)
                        {
                            throw new InvalidOperationException("گزینه‌های فاکتور فروش «" + reader.GetString(1) + "» برای گزارش مانده خوانده نشد.", ex);
                        }
                        if (options == null || options.KindUnconfirmed || !string.Equals(options.Kind, "sale", StringComparison.Ordinal))
                            continue;
                        string customerCode = reader.IsDBNull(3) ? "" : reader.GetString(3).Trim();
                        string customerName = reader.IsDBNull(4) ? "" : reader.GetString(4).Trim();
                        var invoice = new SaleDocument
                        {
                            Uid = uid,
                            InvoiceNumber = reader.IsDBNull(1) ? "" : reader.GetString(1),
                            IssueDate = DateTime.ParseExact(reader.GetString(2), "yyyy-MM-dd", CultureInfo.InvariantCulture),
                            CustomerCode = customerCode,
                            CustomerName = customerName,
                            Discount = ReadDecimal(reader, 5),
                            Extra = ReadDecimal(reader, 6),
                            Options = options,
                            ManualNetAmount = reader.IsDBNull(7) ? (decimal?)null : ReadDecimal(reader, 7),
                            AmountSnapshot = reader.IsDBNull(8) ? (decimal?)null : ReadDecimal(reader, 8)
                        };
                        string currency = string.IsNullOrWhiteSpace(options.Currency) ? "نامشخص" : options.Currency.Trim();
                        invoice.Account = GetAccount(accounts, customerCode, customerName, currency,
                            string.IsNullOrWhiteSpace(customerCode) ? uid : null, invoice.InvoiceNumber);
                        sales.Add(uid, invoice);
                    }
                }
            }
        }

        private static void ReadLineSubtotals(SQLiteConnection connection, Dictionary<string, SaleDocument> sales)
        {
            if (sales.Count == 0) return;
            using (var command = connection.CreateCommand())
            {
                command.CommandText = "SELECT InvoiceUid,COALESCE(AmountExact,CAST(Amount AS TEXT)) FROM InvoiceLines";
                using (var reader = command.ExecuteReader())
                {
                    while (reader.Read())
                    {
                        if (!sales.TryGetValue(reader.GetString(0), out SaleDocument invoice)) continue;
                        invoice.Subtotal = checked(invoice.Subtotal + ReadDecimal(reader, 1));
                    }
                }
            }
        }

        private static void AddSalesAmounts(Dictionary<string, BalanceRow> accounts, IEnumerable<SaleDocument> documents,
            DateTime start, DateTime end)
        {
            foreach (SaleDocument invoice in documents)
            {
                if (invoice.IssueDate.Date > end) continue;
                bool inPeriod = invoice.IssueDate.Date >= start;
                bool hasSnapshot = invoice.AmountSnapshot.HasValue;
                if (!hasSnapshot && invoice.ManualNetAmount.HasValue)
                    throw new InvalidOperationException("فاکتور فروش «" + invoice.InvoiceNumber +
                        "» مبلغ دستی دارد اما Snapshot ندارد؛ برای جلوگیری از بازسازی نادرست، مانده محاسبه نشد.");
                decimal amount;
                if (hasSnapshot)
                    amount = invoice.AmountSnapshot.Value;
                else
                {
                    // Old issued invoices had no independent net amount. Retain their historical
                    // application calculation, but keep its contribution explicitly labelled Legacy.
                    try { amount = CalculateLegacyAmount(invoice); }
                    catch (Exception ex)
                    {
                        throw new InvalidOperationException("مبلغ Legacy فاکتور «" + invoice.InvoiceNumber +
                            "» با محاسبات ذخیره‌شده قابل بازسازی نیست؛ گزارش برای جلوگیری از حدس متوقف شد.", ex);
                    }
                }
                if (amount < 0m)
                    throw new InvalidOperationException("مبلغ فاکتور «" + invoice.InvoiceNumber + "» منفی است و در گزارش مانده قابل استفاده نیست.");
                if (inPeriod)
                {
                    if (hasSnapshot) invoice.Account.SalesSnapshotPeriod += amount;
                    else
                    {
                        invoice.Account.SalesLegacyPeriod += amount;
                        invoice.Account.LegacyInvoicesPeriod++;
                    }
                }
                else if (hasSnapshot) invoice.Account.SalesSnapshotBefore += amount;
                else
                {
                    invoice.Account.SalesLegacyBefore += amount;
                    invoice.Account.LegacyInvoicesBefore++;
                }
            }
        }

        private static decimal CalculateLegacyAmount(SaleDocument invoice)
        {
            InvoiceOptions options = invoice.Options;
            return InvoiceFinance.CalculateLegacy(new FinanceInput
            {
                Subtotal = invoice.Subtotal,
                Discount = invoice.Discount,
                DiscountMode = options.DiscountMode,
                DiscountPercent = options.DiscountValue,
                Extra = invoice.Extra,
                ExtraTreatment = options.ExtraTreatment,
                Freight = options.Freight,
                FreightTreatment = options.FreightTreatment,
                TaxEnabled = options.TaxEnabled,
                TaxPercent = options.TaxPercent,
                TaxOnCharges = options.TaxOnCharges,
                CommissionPercent = options.CommissionPercent,
                Consignment = options.SaleMode == "consignment",
                RoundStep = options.MoneyRoundStep,
                RoundDirection = options.MoneyRoundDirection,
                CalculateDecimals = options.CalculateDecimals,
                Paid = 0m
            }).Payable;
        }

        private static void ReadInvoiceReceipts(SQLiteConnection connection, Dictionary<string, SaleDocument> sales,
            DateTime start, DateTime end)
        {
            if (sales.Count == 0) return;
            using (var command = connection.CreateCommand())
            {
                command.CommandText = @"SELECT p.InvoiceUid,p.Method,p.ConfirmationState,
COALESCE(p.AmountExact,CAST(p.Amount AS TEXT)),p.PaymentDate,p.DueDate
FROM Payments p JOIN Invoices i ON i.Uid=p.InvoiceUid
WHERE i.InvoiceKind='sale' AND i." + IssuedSql + " ORDER BY p.Id";
                using (var reader = command.ExecuteReader())
                {
                    while (reader.Read())
                    {
                        if (!sales.TryGetValue(reader.GetString(0), out SaleDocument invoice) || invoice.IssueDate.Date > end) continue;
                        string method = reader.IsDBNull(1) ? "" : reader.GetString(1);
                        string state = reader.IsDBNull(2) || string.IsNullOrWhiteSpace(reader.GetString(2))
                            ? "legacy" : reader.GetString(2);
                        decimal amount = ReadDecimal(reader, 3);
                        if (amount <= 0m) continue;
                        if (!invoice.Options.CalculateDecimals) amount = decimal.Truncate(amount);

                        if (string.Equals(state, "confirmed", StringComparison.Ordinal))
                        {
                            DateTime paymentDate;
                            if (reader.IsDBNull(4) || !TryReadPaymentDate(reader.GetString(4), out paymentDate))
                            {
                                invoice.Account.ConfirmedInvoicePaymentsUndated += amount;
                                continue;
                            }
                            if (paymentDate > end) continue;
                            if (paymentDate < start) invoice.Account.InvoicePaymentsBefore += amount;
                            else invoice.Account.InvoicePaymentsPeriod += amount;
                        }
                        else if (string.Equals(state, "pending", StringComparison.Ordinal) && IsCheque(method))
                        {
                            DateTime dueDate;
                            if (reader.IsDBNull(5) || !DateTime.TryParseExact(reader.GetString(5), "yyyy-MM-dd",
                                CultureInfo.InvariantCulture, DateTimeStyles.None, out dueDate))
                            {
                                invoice.Account.PendingChecksUndated += amount;
                                continue;
                            }
                            dueDate = dueDate.Date;
                            if (dueDate > end) continue;
                            invoice.Account.PendingChecksThroughEnd += amount;
                            if (dueDate >= start) invoice.Account.PendingChecksInPeriod += amount;
                        }
                        else if (string.Equals(state, "pending", StringComparison.Ordinal))
                        {
                            // Non-cheque pending payments are not firm receipts or cheque forecasts.
                            continue;
                        }
                        else if (string.Equals(state, "legacy", StringComparison.Ordinal))
                        {
                            DateTime paymentDate;
                            if (reader.IsDBNull(4) || !TryReadPaymentDate(reader.GetString(4), out paymentDate))
                            {
                                invoice.Account.LegacyInvoicePaymentsUndated += amount;
                                invoice.Account.LegacyPaymentRowsUndated++;
                                continue;
                            }
                            if (paymentDate > end) continue;
                            invoice.Account.LegacyPaymentRowsThroughEnd++;
                            if (paymentDate < start) invoice.Account.LegacyInvoicePaymentsBefore += amount;
                            else invoice.Account.LegacyInvoicePaymentsPeriod += amount;
                        }
                        else
                            throw new InvalidOperationException("وضعیت پرداخت «" + state + "» در فاکتور فروش «" + invoice.InvoiceNumber + "» ناشناخته است؛ مانده محاسبه نشد.");
                    }
                }
            }
        }

        private static bool TryReadPaymentDate(string value, out DateTime date)
        {
            if (DateTime.TryParse(value, CultureInfo.InvariantCulture, DateTimeStyles.AllowWhiteSpaces, out date))
            {
                date = date.Date;
                return true;
            }
            date = default(DateTime);
            return false;
        }

        private static void ReadConfirmedBankCredits(SQLiteConnection connection, Dictionary<string, BalanceRow> accounts,
            DateTime start, DateTime end)
        {
            using (var command = connection.CreateCommand())
            {
                command.CommandText = @"SELECT CustomerCode,COALESCE(CustomerName,''),TransactionDate,Direction,
COALESCE(AmountExact,CAST(Amount AS TEXT)),ConfirmationState,COALESCE(Currency,'')
FROM BankTransactions WHERE Direction='credit' AND ConfirmationState='confirmed' ORDER BY TransactionDate,TransactionId";
                using (var reader = command.ExecuteReader())
                {
                    while (reader.Read())
                    {
                        DateTime transactionDate;
                        if (!DateTime.TryParseExact(reader.GetString(2), "yyyy-MM-dd", CultureInfo.InvariantCulture,
                            DateTimeStyles.None, out transactionDate)) continue;
                        transactionDate = transactionDate.Date;
                        if (transactionDate > end) continue;
                        string customerCode = reader.IsDBNull(0) ? "" : reader.GetString(0).Trim();
                        string customerName = reader.IsDBNull(1) ? "" : reader.GetString(1).Trim();
                        string currency = reader.IsDBNull(6) || string.IsNullOrWhiteSpace(reader.GetString(6))
                            ? "نامشخص" : reader.GetString(6).Trim();
                        BalanceRow account = GetAccount(accounts, customerCode, customerName, currency, null, "");
                        decimal amount = ReadDecimal(reader, 4);
                        if (amount <= 0m) continue;
                        if (transactionDate < start) account.BankCreditsBefore += amount;
                        else account.BankCreditsPeriod += amount;
                    }
                }
            }
        }

        private static BalanceRow GetAccount(Dictionary<string, BalanceRow> accounts, string customerCode,
            string customerName, string currency, string orphanIdentity, string invoiceNumber)
        {
            string code = customerCode ?? "";
            string unit = string.IsNullOrWhiteSpace(currency) ? "نامشخص" : currency.Trim();
            string accountKey = string.IsNullOrWhiteSpace(code)
                ? "NO-CODE:" + (orphanIdentity ?? invoiceNumber ?? Guid.NewGuid().ToString("N"))
                : "CODE:" + code.Trim();
            string key = accountKey + "\u001f" + unit;
            if (!accounts.TryGetValue(key, out BalanceRow account))
            {
                account = new BalanceRow
                {
                    Key = key,
                    CustomerCode = string.IsNullOrWhiteSpace(code) ? "کد ثبت‌نشده" : code.Trim(),
                    CustomerName = string.IsNullOrWhiteSpace(customerName)
                        ? (string.IsNullOrWhiteSpace(code) ? "طرف حساب فاقد کد · " + (invoiceNumber ?? "") : "نام ثبت‌نشده")
                        : customerName.Trim(),
                    Currency = unit
                };
                accounts.Add(key, account);
            }
            else if ((account.CustomerName == "نام ثبت‌نشده" || string.IsNullOrWhiteSpace(account.CustomerName)) &&
                !string.IsNullOrWhiteSpace(customerName))
                account.CustomerName = customerName.Trim();
            return account;
        }

        private static bool IsCheque(string method)
        {
            return !string.IsNullOrWhiteSpace(method) &&
                (method.IndexOf("چک", StringComparison.OrdinalIgnoreCase) >= 0 ||
                 method.IndexOf("cheque", StringComparison.OrdinalIgnoreCase) >= 0);
        }

        private static decimal ReadDecimal(IDataRecord reader, int index)
        {
            if (reader.IsDBNull(index)) return 0m;
            object value = reader.GetValue(index);
            if (value is string) return decimal.Parse((string)value, NumberStyles.Float, CultureInfo.InvariantCulture);
            return Convert.ToDecimal(value, CultureInfo.InvariantCulture);
        }
    }
}
