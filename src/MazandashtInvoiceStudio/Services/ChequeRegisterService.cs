using System;
using System.Collections.Generic;
using System.Linq;
using MazandashtInvoiceStudio.Core;
using MazandashtInvoiceStudio.Models;

namespace MazandashtInvoiceStudio.Services
{
    /// <summary>A cheque row shown in the dashboard. It is a view of recorded settlement data, not a ledger posting.</summary>
    public sealed class ChequeRegisterEntry
    {
        public string Direction { get; set; }
        public string DocumentNumber { get; set; }
        public string DocumentType { get; set; }
        public string Counterparty { get; set; }
        public string ChequeNumber { get; set; }
        public string PaymentMethod { get; set; }
        public string Bank { get; set; }
        /// <summary>The source payment amount in the Rial base unit; never rewritten for display.</summary>
        public decimal Amount { get; set; }
        /// <summary>The read-only converted amount for the selected display unit.</summary>
        public decimal DisplayAmount { get; set; }
        /// <summary>The active display-unit label, not a document currency.</summary>
        public string Currency { get; set; }
        public string DueDate { get; set; }
        public string RecordedDate { get; set; }
        public string State { get; set; }
        public string TrackingCode { get; set; }
        public string Notes { get; set; }

        internal string DirectionKey;
        internal string StateKey;
        internal string BankKey;
        internal string OwnerType;
        internal string OwnerUid;
        internal DateTime? DueDateValue;
        internal string SearchText;
    }

    internal static class ChequeRegisterService
    {
        internal static List<ChequeRegisterEntry> Build(OperationalSnapshot snapshot)
        {
            if (snapshot == null) throw new ArgumentNullException(nameof(snapshot));
            var entries = new List<ChequeRegisterEntry>();
            foreach (Invoice invoice in snapshot.Invoices)
            {
                if (invoice == null || !IsIssued(invoice.Status) || invoice.Payments == null) continue;
                bool knownKind = invoice.Options != null && !invoice.Options.KindUnconfirmed &&
                    (invoice.Options.Kind == "purchase" || invoice.Options.Kind == "sale");
                string directionKey = !knownKind ? "unknown" : invoice.Options.Kind == "purchase" ? "outgoing" : "incoming";
                string direction = directionKey == "outgoing" ? "پرداختی · به تأمین‌کننده" :
                    directionKey == "incoming" ? "دریافتی · از خریدار" : "نامشخص · بررسی نوع سند";
                string documentType = !knownKind ? "نوع نامشخص" : invoice.Options.Kind == "purchase" ? "خرید" : "فروش";
                foreach (Payment payment in invoice.Payments)
                {
                    if (payment == null || !IsCheque(payment.Method, payment.ChequeNumber)) continue;
                    entries.Add(CreateEntry(directionKey, direction, invoice.InvoiceNumber, documentType,
                        invoice.CustomerName, payment.ChequeNumber, payment.Method, payment.Bank, payment.Amount,
                        payment.DueDate, payment.PaymentDate, payment.ConfirmationState,
                        payment.TrackingCode, payment.Notes, "invoice", invoice.Uid));
                }
            }

            foreach (MiscellaneousPurchaseDocument document in snapshot.MiscellaneousPurchases)
            {
                if (document == null || !document.IsIssued) continue;
                foreach (MiscellaneousPurchasePayment payment in document.Payments)
                {
                    if (payment == null || !IsCheque(payment.Method, payment.ChequeNumber)) continue;
                    entries.Add(CreateEntry("outgoing", "پرداختی · به تأمین‌کننده", document.DocumentNumber,
                        "خرید متفرقه", document.CustomerNameSnapshot, payment.ChequeNumber, payment.Method,
                        payment.Bank, payment.Amount, payment.DueDate, payment.PaymentDate,
                        payment.ConfirmationState, payment.TrackingCode, payment.Notes, "misc-purchase", document.Uid));
                }
            }

            return entries.OrderBy(entry => entry.StateKey == "pending" ? 0 : entry.StateKey == "legacy" ? 1 : entry.StateKey == "unknown" ? 2 : 3)
                .ThenBy(entry => entry.DueDateValue.HasValue ? 0 : 1)
                .ThenBy(entry => entry.DueDateValue ?? DateTime.MaxValue)
                .ThenBy(entry => entry.DocumentNumber, StringComparer.Ordinal).ToList();
        }

        internal static bool IsIssued(string status)
        {
            return string.Equals(status, "صادرشده", StringComparison.Ordinal) ||
                string.Equals(status, "ارسال‌شده برای چاپ", StringComparison.Ordinal);
        }

        private static ChequeRegisterEntry CreateEntry(string directionKey, string direction, string documentNumber,
            string documentType, string counterparty, string chequeNumber, string method, string bank, decimal amount,
            DateTime? dueDate, DateTime? recordedDate, string confirmationState,
            string trackingCode, string notes, string ownerType, string ownerUid)
        {
            string stateKey = NormalizeState(confirmationState);
            string bankKey = (bank ?? "").Trim();
            var entry = new ChequeRegisterEntry
            {
                Direction = direction,
                DocumentNumber = Display(documentNumber),
                DocumentType = Display(documentType),
                Counterparty = Display(counterparty),
                ChequeNumber = Display(chequeNumber),
                PaymentMethod = Display(method),
                Bank = Display(bank),
                Amount = amount,
                DisplayAmount = amount,
                Currency = "ریال",
                DueDate = FormatDate(dueDate),
                RecordedDate = FormatDate(recordedDate),
                State = StateLabel(stateKey),
                TrackingCode = Display(trackingCode),
                Notes = Display(notes),
                DirectionKey = directionKey,
                StateKey = stateKey,
                BankKey = bankKey,
                OwnerType = ownerType,
                OwnerUid = ownerUid ?? "",
                DueDateValue = dueDate.HasValue ? dueDate.Value.Date : (DateTime?)null
            };
            entry.SearchText = string.Join(" ", new[]
            {
                entry.Direction, entry.DocumentNumber, entry.DocumentType, entry.Counterparty,
                entry.ChequeNumber, entry.PaymentMethod, entry.Bank, entry.State,
                entry.TrackingCode, entry.Notes
            });
            return entry;
        }

        private static bool IsCheque(string method, string chequeNumber)
        {
            return !string.IsNullOrWhiteSpace(chequeNumber) ||
                (!string.IsNullOrWhiteSpace(method) &&
                    (method.IndexOf("چک", StringComparison.OrdinalIgnoreCase) >= 0 ||
                     method.IndexOf("cheque", StringComparison.OrdinalIgnoreCase) >= 0));
        }

        private static string NormalizeState(string state)
        {
            if (string.Equals(state, "pending", StringComparison.Ordinal)) return "pending";
            if (string.Equals(state, "confirmed", StringComparison.Ordinal)) return "confirmed";
            if (string.Equals(state, "legacy", StringComparison.Ordinal)) return "legacy";
            return "unknown";
        }

        private static string StateLabel(string state)
        {
            switch (state)
            {
                case "pending": return "در انتظار";
                case "confirmed": return "تأییدشده";
                case "legacy": return "نیازمند تطبیق";
                default: return "نامشخص";
            }
        }

        private static string FormatDate(DateTime? date)
        {
            return date.HasValue ? PersianText.Digits(JalaliDate.Format(date.Value)) : "—";
        }

        private static string Display(string value)
        {
            return string.IsNullOrWhiteSpace(value) ? "—" : value.Trim();
        }
    }

    internal static class ChequeRegisterSmoke
    {
        internal static void Run()
        {
            CurrencyDisplayServiceSmoke.Run();
            var snapshot = new OperationalSnapshot();
            var payable = new Invoice
            {
                Uid = "CHEQUE-SMOKE-PAYABLE", InvoiceNumber = "CHEQUE-PAYABLE", CustomerName = "فروشندهٔ آزمایش",
                Status = "صادرشده", Options = new InvoiceOptions { Kind = "purchase", Currency = "تومان" }
            };
            payable.Payments.Add(new Payment
            {
                Method = "چک", Amount = 1200m, ChequeNumber = "OUT-001", Bank = "ملت",
                DueDate = DateTime.Today.AddDays(2), ConfirmationState = "pending", TrackingCode = "TRACK-OUT"
            });
            payable.Payments.Add(new Payment { Method = "نقدی", Amount = 10m, PaymentDate = DateTime.Today });
            snapshot.Invoices.Add(payable);

            var receivable = new Invoice
            {
                Uid = "CHEQUE-SMOKE-RECEIVABLE", InvoiceNumber = "CHEQUE-RECEIVABLE", CustomerName = "خریدار آزمایش",
                Status = "صادرشده", Options = new InvoiceOptions { Kind = "sale", Currency = "ریال" }
            };
            receivable.Payments.Add(new Payment
            {
                Method = "چک صیادی", Amount = 3400m, ChequeNumber = "IN-001", Bank = "صادرات",
                DueDate = DateTime.Today.AddDays(-1), PaymentDate = DateTime.Today.AddDays(-1), ConfirmationState = "confirmed"
            });
            receivable.Payments.Add(new Payment
            {
                Method = "نقدی", Amount = 75m, ChequeNumber = "LEGACY-CHECK-ONLY", ConfirmationState = "legacy"
            });
            snapshot.Invoices.Add(receivable);

            var draft = new Invoice
            {
                Uid = "CHEQUE-SMOKE-DRAFT", InvoiceNumber = "CHEQUE-DRAFT", Status = "پیش‌نویس",
                Options = new InvoiceOptions { Kind = "purchase", Currency = "تومان" }
            };
            draft.Payments.Add(new Payment { Method = "چک", Amount = 500m, ChequeNumber = "DRAFT-001", ConfirmationState = "pending" });
            snapshot.Invoices.Add(draft);

            var unknownKind = new Invoice
            {
                Uid = "CHEQUE-SMOKE-UNKNOWN", InvoiceNumber = "CHEQUE-UNKNOWN", Status = "صادرشده",
                Options = new InvoiceOptions { Kind = "sale", KindUnconfirmed = true, Currency = "تومان" }
            };
            unknownKind.Payments.Add(new Payment { Method = "چک", Amount = 90m, ChequeNumber = "UNKNOWN-KIND-001", DueDate = DateTime.Today, ConfirmationState = "pending" });
            snapshot.Invoices.Add(unknownKind);

            var miscellaneous = new MiscellaneousPurchaseDocument
            {
                Uid = "CHEQUE-SMOKE-MISC", DocumentNumber = "MP-CHEQUE-SMOKE", Description = "هزینهٔ آزمایش",
                Total = 1000m, Currency = "تومان", Status = "صادرشده", CustomerNameSnapshot = "فروشندهٔ متفرقه"
            };
            miscellaneous.Payments.Add(new MiscellaneousPurchasePayment
            {
                Method = "چک", Amount = 800m, ChequeNumber = "MISC-001", Bank = "ملی", PaymentDate = null,
                DueDate = DateTime.Today.AddDays(5), ConfirmationState = "pending"
            });
            snapshot.MiscellaneousPurchases.Add(miscellaneous);

            List<ChequeRegisterEntry> entries = ChequeRegisterService.Build(snapshot);
            Assert(entries.Count == 5, "The register must include invoice and miscellaneous cheques, but omit cash and draft cheques.");
            ChequeRegisterEntry pendingOutgoing = entries.Single(row => row.DocumentNumber == "CHEQUE-PAYABLE");
            Assert(pendingOutgoing.DirectionKey == "outgoing" && pendingOutgoing.StateKey == "pending" &&
                pendingOutgoing.Currency == "ریال" && pendingOutgoing.Amount == 1200m && pendingOutgoing.ChequeNumber == "OUT-001",
                "An outgoing pending purchase cheque lost its direction, base-Rial amount, state or cheque number.");
            Assert(pendingOutgoing.DueDate != "—" && pendingOutgoing.RecordedDate == "—",
                "A pending cheque's due date was conflated with an actual payment or receipt date.");
            ChequeRegisterEntry confirmedIncoming = entries.Single(row => row.DocumentNumber == "CHEQUE-RECEIVABLE" && row.ChequeNumber == "IN-001");
            Assert(confirmedIncoming.DirectionKey == "incoming" && confirmedIncoming.StateKey == "confirmed" &&
                confirmedIncoming.Currency == "ریال" &&
                CurrencyDisplayService.FromRial(pendingOutgoing.Amount, 10m) == 120m &&
                CurrencyDisplayService.FromRial(confirmedIncoming.Amount, 10m) == 340m,
                "Cheque display conversion depended on the document's stored currency label or changed its base-Rial amount.");
            Assert(entries.Any(row => row.ChequeNumber == "LEGACY-CHECK-ONLY" && row.StateKey == "legacy"),
                "A legacy cheque identified by its cheque number was not retained for reconciliation.");
            Assert(entries.Any(row => row.DocumentNumber == "MP-CHEQUE-SMOKE" && row.OwnerType == "misc-purchase" &&
                row.DirectionKey == "outgoing"), "Miscellaneous-purchase cheques were omitted from the unified register.");
            Assert(entries.Any(row => row.DocumentNumber == "CHEQUE-UNKNOWN" && row.DirectionKey == "unknown"),
                "A cheque from a document with unconfirmed type was silently assigned a direction.");
            Assert(entries.All(row => row.DocumentNumber != "CHEQUE-DRAFT"), "A draft cheque was presented as an active payable or receivable.");
        }

        private static void Assert(bool condition, string message)
        {
            if (!condition) throw new InvalidOperationException("Cheque-register smoke failed: " + message);
        }
    }
}
