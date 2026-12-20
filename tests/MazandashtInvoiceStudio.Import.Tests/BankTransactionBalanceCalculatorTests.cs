using System;
using MazandashtInvoiceStudio.Models;
using MazandashtInvoiceStudio.Services;
using Microsoft.VisualStudio.TestTools.UnitTesting;

namespace MazandashtInvoiceStudio.Import.Tests
{
    [TestClass]
    public class BankTransactionBalanceCalculatorTests
    {
        [TestMethod]
        public void CalculatesRunningBalanceByBankCurrencyAndChronologicalTime()
        {
            var latest = new BankTransaction
            {
                TransactionId = "latest", Bank = "بانک ملی / حساب اصلی", Currency = "تومان",
                TransactionDate = new DateTime(2026, 3, 2), TransactionTime = "11:00",
                Direction = "debit", Amount = 15m, ConfirmationState = "confirmed"
            };
            var otherBank = new BankTransaction
            {
                TransactionId = "other-bank", Bank = "بانک ملت", Currency = "تومان",
                TransactionDate = new DateTime(2026, 3, 2), TransactionTime = "10:00",
                Direction = "credit", Amount = 500m, ConfirmationState = "confirmed"
            };
            var earliest = new BankTransaction
            {
                TransactionId = "earliest", Bank = "بانک ملی / حساب اصلی", Currency = "تومان",
                TransactionDate = new DateTime(2026, 3, 2), TransactionTime = "09:30",
                Direction = "credit", Amount = 100m, DepositExact = "100", SourceBalanceExact = "5000",
                ConfirmationState = "confirmed"
            };
            var otherCurrency = new BankTransaction
            {
                TransactionId = "other-currency", Bank = "بانک ملی / حساب اصلی", Currency = "ریال",
                TransactionDate = new DateTime(2026, 3, 2), TransactionTime = "10:00",
                Direction = "credit", Amount = 200m, ConfirmationState = "confirmed"
            };

            BankTransaction[] inputOrder = { latest, otherBank, earliest, otherCurrency };
            BankTransactionBalanceCalculator.ApplyRunningBalances(inputOrder);
            var displayOrder = BankTransactionBalanceCalculator.NewestFirst(inputOrder);

            Assert.AreSame(latest, displayOrder[0]);
            Assert.AreSame(earliest, displayOrder[3]);
            Assert.IsTrue(earliest.CalculatedBalance.HasValue);
            Assert.IsTrue(latest.CalculatedBalance.HasValue);
            Assert.IsTrue(otherBank.CalculatedBalance.HasValue);
            Assert.IsTrue(otherCurrency.CalculatedBalance.HasValue);
            Assert.AreEqual(100m, earliest.CalculatedBalance.Value);
            Assert.AreEqual(85m, latest.CalculatedBalance.Value);
            Assert.AreEqual(500m, otherBank.CalculatedBalance.Value);
            Assert.AreEqual(200m, otherCurrency.CalculatedBalance.Value);
            Assert.AreEqual("۱۰۰", earliest.DepositLabel);
            Assert.AreEqual("۱۵", latest.WithdrawalLabel, "Manual rows should show their direction-derived withdrawal in the requested column.");
            Assert.AreEqual("۵٬۰۰۰", earliest.BalanceLabel, "The imported source balance must remain separate from the calculated balance.");
            Assert.AreEqual("۱۰۰", earliest.CalculatedBalanceLabel);
        }

        [TestMethod]
        public void DoesNotInventBalancesAfterAnAmbiguousMovement()
        {
            var beforeAmbiguity = new BankTransaction
            {
                TransactionId = "before", Bank = "Bank A", Currency = "تومان",
                TransactionDate = new DateTime(2026, 3, 1), TransactionTime = "09:00",
                Direction = "credit", Amount = 100m
            };
            var ambiguous = new BankTransaction
            {
                TransactionId = "ambiguous", Bank = "Bank A", Currency = "تومان",
                TransactionDate = new DateTime(2026, 3, 1), TransactionTime = "10:00",
                DepositExact = "20", WithdrawalExact = "10", SourceFileName = "statement.xlsx"
            };
            var afterAmbiguity = new BankTransaction
            {
                TransactionId = "after", Bank = "Bank A", Currency = "تومان",
                TransactionDate = new DateTime(2026, 3, 1), TransactionTime = "11:00",
                Direction = "debit", Amount = 5m
            };

            BankTransactionBalanceCalculator.ApplyRunningBalances(new[] { afterAmbiguity, ambiguous, beforeAmbiguity });

            Assert.IsTrue(beforeAmbiguity.CalculatedBalance.HasValue);
            Assert.AreEqual(100m, beforeAmbiguity.CalculatedBalance.Value);
            Assert.IsNull(ambiguous.CalculatedBalance);
            Assert.IsNull(afterAmbiguity.CalculatedBalance);
            Assert.AreEqual("نامشخص", afterAmbiguity.CalculatedBalanceLabel);
        }

        [TestMethod]
        public void LeavesBalanceUnknownWhenAccountOrCurrencyIsUnspecified()
        {
            var noBank = new BankTransaction
            {
                TransactionId = "no-bank", Currency = "تومان", Direction = "credit", Amount = 30m,
                TransactionDate = new DateTime(2026, 3, 1)
            };
            var noCurrency = new BankTransaction
            {
                TransactionId = "no-currency", Bank = "Bank A", Direction = "credit", Amount = 40m,
                TransactionDate = new DateTime(2026, 3, 1)
            };
            var datedSameAccount = new BankTransaction
            {
                TransactionId = "dated", Bank = "Bank B", Currency = "ریال", Direction = "credit", Amount = 10m,
                TransactionDate = new DateTime(2026, 3, 1)
            };
            var undatedMovement = new BankTransaction
            {
                TransactionId = "undated", Bank = "Bank B", Currency = "ریال", Direction = "debit", Amount = 2m,
                TransactionDate = null
            };

            BankTransactionBalanceCalculator.ApplyRunningBalances(new[] { noBank, noCurrency, datedSameAccount, undatedMovement });

            Assert.IsNull(noBank.CalculatedBalance);
            Assert.IsNull(noCurrency.CalculatedBalance);
            Assert.IsNull(datedSameAccount.CalculatedBalance);
            Assert.IsNull(undatedMovement.CalculatedBalance);
        }
    }
}
