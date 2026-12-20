using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using MazandashtInvoiceStudio.Models;

namespace MazandashtInvoiceStudio.Services
{
    /// <summary>
    /// Produces a transparent running balance from recorded deposits and withdrawals.
    /// Each bank/account and currency is independent; calculation starts at zero because
    /// the ledger does not store an opening balance. Unknown movements are never guessed.
    /// </summary>
    public static class BankTransactionBalanceCalculator
    {
        private static readonly string[] TimeFormats =
        {
            @"h\:m", @"hh\:mm", @"h\:mm", @"hh\:m", @"h\:m\:s", @"hh\:mm\:ss", @"h\:mm\:ss", @"hh\:m\:ss"
        };

        public static List<BankTransaction> NewestFirst(IEnumerable<BankTransaction> transactions)
        {
            if (transactions == null) return new List<BankTransaction>();
            return transactions.Where(transaction => transaction != null)
                .OrderByDescending(transaction => transaction.TransactionDate.HasValue
                    ? transaction.TransactionDate.Value.Date : DateTime.MinValue)
                .ThenByDescending(transaction => TimeValue(transaction.TransactionTime))
                .ThenBy(transaction => transaction.SourceRowNumber)
                .ThenBy(transaction => transaction.TransactionId ?? "", StringComparer.Ordinal)
                .ToList();
        }

        public static void ApplyRunningBalances(IEnumerable<BankTransaction> transactions)
        {
            if (transactions == null) return;
            BankTransaction[] rows = transactions.Where(transaction => transaction != null).ToArray();
            foreach (BankTransaction row in rows) row.CalculatedBalance = null;

            foreach (var account in rows
                .Where(transaction => !string.IsNullOrWhiteSpace(transaction.Bank) && !string.IsNullOrWhiteSpace(transaction.Currency))
                .GroupBy(AccountKey, StringComparer.OrdinalIgnoreCase))
            {
                // An undated movement could fall anywhere in the statement, so no dated
                // running balance for this account can be asserted safely.
                if (account.Any(transaction => !transaction.TransactionDate.HasValue && transaction.HasMovementData))
                    continue;

                decimal balance = 0m;
                bool balanceIsKnown = true;
                IEnumerable<BankTransaction> ordered = account
                    .Where(transaction => transaction.TransactionDate.HasValue)
                    .OrderBy(transaction => transaction.TransactionDate.Value.Date)
                    .ThenBy(transaction => TimeValue(transaction.TransactionTime))
                    .ThenBy(transaction => transaction.SourceRowNumber)
                    .ThenBy(transaction => transaction.TransactionId ?? "", StringComparer.Ordinal);

                foreach (BankTransaction transaction in ordered)
                {
                    if (!transaction.TryGetNetMovement(out decimal movement))
                    {
                        balanceIsKnown = false;
                        continue;
                    }
                    if (!balanceIsKnown) continue;
                    balance += movement;
                    transaction.CalculatedBalance = balance;
                }
            }
        }

        private static string AccountKey(BankTransaction transaction)
        {
            return transaction.Bank.Trim().ToUpperInvariant() + "\u001f" + transaction.Currency.Trim().ToUpperInvariant();
        }

        private static TimeSpan TimeValue(string value)
        {
            if (!string.IsNullOrWhiteSpace(value) && TimeSpan.TryParseExact(value.Trim(), TimeFormats,
                CultureInfo.InvariantCulture, out TimeSpan parsed) && parsed >= TimeSpan.Zero && parsed < TimeSpan.FromDays(1))
                return parsed;
            return TimeSpan.Zero;
        }
    }
}
