using System;
using System.Collections.ObjectModel;
using System.ComponentModel;
using System.Runtime.CompilerServices;
using MazandashtInvoiceStudio.Core;

namespace MazandashtInvoiceStudio.Models
{
    public class Customer
    {
        public int Id { get; set; }
        public string Code { get; set; }
        public string PartyRole {get;set;}="نامشخص";
        public string Name { get; set; }
        public string FirstName { get; set; }
        public string LastName { get; set; }
        public string Phone { get; set; }
        public string Email { get; set; }
        public string Address { get; set; }
        public string NationalId { get; set; }
        public string Details { get; set; }
        public override string ToString() => Name;
    }

    public class Product
    {
        public int Id { get; set; }
        public string Name { get; set; }
        public string BasketName { get; set; }
        public decimal BasketTareKg { get; set; }
        public decimal DefaultLossPercent { get; set; }
        public decimal DefaultPrice { get; set; }
        public override string ToString() => Name + (string.IsNullOrWhiteSpace(BasketName) ? "" : " — " + BasketName);
    }

    public class InvoiceLine : INotifyPropertyChanged
    {
        public int RowNumber {get;set;}
        public string LineUid { get; set; } = Guid.NewGuid().ToString("N");
        private string weighbridgeRecordId = "";
        public string WeighbridgeRecordId
        {
            get => weighbridgeRecordId;
            set
            {
                weighbridgeRecordId = value ?? "";
                Changed();
                Changed(nameof(WeighbridgeLinkDisplay));
                if (string.IsNullOrWhiteSpace(weighbridgeRecordId) && !string.IsNullOrWhiteSpace(weighbridgeEventDateFA))
                    WeighbridgeEventDateFA = "";
            }
        }
        public string WeighbridgeLinkDisplay => string.IsNullOrWhiteSpace(WeighbridgeRecordId) ? "" : "پیوند به دفتر باسکول";
        public string WeighbridgePayloadHashSnapshot { get; set; }
        public string WeighbridgeInvoiceUidSnapshot { get; set; }
        private string weighbridgeEventDateFA = "";
        public string WeighbridgeEventDateFA
        {
            get => weighbridgeEventDateFA;
            set { weighbridgeEventDateFA = (value ?? "").Trim(); Changed(); Changed(nameof(WeighbridgeEventDateLabel)); }
        }
        public string WeighbridgeEventDateLabel => string.IsNullOrWhiteSpace(WeighbridgeEventDateFA)
            ? "—" : PersianText.Digits(WeighbridgeEventDateFA);
        private bool calculateDecimals=true;
        private string productName = "";
        private string basketName = "";
        private string cargoNameSnapshot = "";
        private string gradeSnapshot = "";
        private int basketCount;
        private decimal grossWeight;
        private decimal tarePerBasket;
        private decimal lossPercent;
        public decimal? AbsoluteLossKg {get;private set;}
        private decimal price;
        private decimal netWeight;
        private decimal billableNetWeight;
        private decimal amount;
        private decimal roundingUnit;
        private string roundingDirection = "nearest";
        private string calculationError = "";

        private int? cargoId;
        public int? CargoId { get => cargoId; set { cargoId=value; Changed(); Changed(nameof(AllowedBaskets)); } }
        public System.Collections.Generic.List<Basket> AllowedBaskets => CargoId.HasValue ? Services.Catalog.Baskets(CargoId.Value) : new System.Collections.Generic.List<Basket>();
        public void NotifyCatalogChanged() { Changed(nameof(AllowedBaskets)); Changed(nameof(BasketId)); }

        private int? basketId;
        public int? BasketId { get=>basketId;set {basketId=value;Changed();} }
        public decimal RoundingStep => roundingUnit;
        public string RoundingDirectionSnapshot => roundingDirection;

        public string ProductName { get => productName; set { productName = value ?? ""; Changed(); Recalculate(); } }
        public string BasketName { get => basketName; set { basketName = value ?? ""; Changed(); } }
        public string CargoNameSnapshot { get => cargoNameSnapshot; set { cargoNameSnapshot = (value ?? "").Trim(); Changed(); } }
        public string GradeSnapshot { get => gradeSnapshot; set { gradeSnapshot = (value ?? "").Trim(); Changed(); } }
        public int BasketCount { get => basketCount; set { basketCount = value; Changed(); Recalculate(); } }
        public decimal GrossWeight { get => grossWeight; set { grossWeight = value; Changed(); Recalculate(); } }
        public decimal TarePerBasket { get => tarePerBasket; set { tarePerBasket = value; Changed(); Recalculate(); } }
        public decimal LossPercent { get => lossPercent; set { lossPercent = value; AbsoluteLossKg=null; Changed(); Recalculate(); } }
        public decimal Price { get => price; set { price = value; Changed(); Recalculate(); } }
        public decimal NetWeight { get => netWeight; private set { netWeight = value; Changed(); } }
        public decimal BillableNetWeight { get => billableNetWeight; private set { billableNetWeight = value; Changed(); } }
        public decimal Amount { get => amount; private set { amount = value; Changed(); } }
        public string CalculationError { get => calculationError; private set { calculationError = value ?? ""; Changed(); } }
        public decimal BasketTareTotal => BasketCount * TarePerBasket;
        public decimal WeightBeforeLoss => Math.Max(0m, GrossWeight - BasketTareTotal);
        public decimal LossWeight
        {
            get=>AbsoluteLossKg ?? WeightBeforeLoss * LossPercent / 100m;
            set
            {
                if(value<0 || value>WeightBeforeLoss)throw new ArgumentException("وزن افت باید بین صفر و وزن پس از کسر سبد باشد.");
                AbsoluteLossKg=value;UpdateLinkedLoss();Recalculate();
            }
        }
        private void UpdateLinkedLoss()
        {
            if(AbsoluteLossKg.HasValue){decimal next=WeightBeforeLoss==0?0:AbsoluteLossKg.Value>WeightBeforeLoss?100:Math.Round(AbsoluteLossKg.Value/WeightBeforeLoss*100m,1,MidpointRounding.AwayFromZero);if(lossPercent!=next){lossPercent=next;Changed(nameof(LossPercent));}}
        }

        public void SetRounding(decimal unit, string direction, bool includeDecimals=true)
        {
            calculateDecimals=includeDecimals;
            roundingUnit = unit;
            roundingDirection = direction ?? "nearest";
            Recalculate();
        }

        public void RestoreCalculatedValues(decimal rawNetWeight, decimal billableNetWeight, decimal amount)
        {
            NetWeight = rawNetWeight;
            BillableNetWeight = billableNetWeight;
            Amount = amount;
        }

        public void Recalculate()
        {
            UpdateLinkedLoss();
            var input = new InvoiceLineCalculationInput
            {
                GrossWeightKg = GrossWeight,
                BasketCount = BasketCount,
                TarePerBasketKg = TarePerBasket,
                LossPercent = LossPercent,
                AbsoluteLossKg = AbsoluteLossKg,
                IncludeDecimals=calculateDecimals,
                UnitPrice = Price
            };

            var errors = InvoiceCalculationEngine.ValidateLine(input, roundingUnit);
            if (errors.Count > 0)
            {
                CalculationError = string.Join(" ", errors);
                NetWeight = 0m;
                BillableNetWeight = 0m;
                Amount = 0m;
                Changed(nameof(BasketTareTotal));
                Changed(nameof(WeightBeforeLoss));
                Changed(nameof(LossWeight));
                return;
            }

            try
            {
                var direction = roundingDirection == "up" ? WeightRoundingDirection.Up :
                    roundingDirection == "down" ? WeightRoundingDirection.Down :
                    WeightRoundingDirection.Nearest;
                var result = InvoiceCalculationEngine.Calculate(input, roundingUnit, direction);
                CalculationError = "";
                NetWeight = result.RawNetWeightKg;
                BillableNetWeight = result.BillableNetWeightKg;
                Amount = result.Amount;
            }
            catch (OverflowException)
            {
                CalculationError = "مقدار واردشده از محدوده محاسباتی مجاز بیشتر است.";
                NetWeight = 0m;
                BillableNetWeight = 0m;
                Amount = 0m;
            }

            Changed(nameof(BasketTareTotal));
            Changed(nameof(WeightBeforeLoss));
            Changed(nameof(LossWeight));
        }

        public event PropertyChangedEventHandler PropertyChanged;
        private void Changed([CallerMemberName] string name = null) =>
            PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(name));
    }

    public class Payment : SettlementPayment { }

    public class Invoice
    {
        public InvoiceOptions Options {get;set;}=new InvoiceOptions();
        public long SettlementRevision { get; set; }
        public string Uid { get; set; } = Guid.NewGuid().ToString("N");
        public string InvoiceNumber { get; set; }
        public DateTime IssueDate { get; set; } = DateTime.Today;
        public int CustomerId { get; set; }
        public string CustomerName { get; set; }
        public string CustomerCode { get; set; }
        public string CustomerPhone { get; set; }
        public decimal DiscountAmount { get; set; }
        public decimal ExtraCost { get; set; }
        /// <summary>Net invoice amount entered independently from line calculations while a sale is a draft.</summary>
        public decimal? ManualNetAmount { get; set; }
        /// <summary>Immutable exact amount captured at issue time; legacy invoices may have no snapshot.</summary>
        public decimal? InvoiceAmountSnapshot { get; set; }
        public decimal RoundingUnit { get; set; }
        public string RoundingDirection { get; set; } = "nearest";
        public string Notes { get; set; }
        public string Status { get; set; } = "پیش‌نویس";
        public ObservableCollection<InvoiceLine> Lines { get; set; } = new ObservableCollection<InvoiceLine>();
        public ObservableCollection<Payment> Payments { get; set; } = new ObservableCollection<Payment>();
        public ObservableCollection<BankTransactionAllocation> BankTransactionAllocations { get; set; } = new ObservableCollection<BankTransactionAllocation>();

        public decimal Subtotal { get { decimal value = 0m; foreach (var line in Lines) value += line.Amount; return value; } }
        public FinanceResult Financial
        {
            get
            {
                bool saleInvoice = Options != null && !Options.KindUnconfirmed && Options.Kind == "sale";
                bool draft = string.Equals(Status, "پیش‌نویس", StringComparison.Ordinal);
                bool legacySale = saleInvoice && !draft && !InvoiceAmountSnapshot.HasValue;
                decimal? saleAmount = !saleInvoice ? (decimal?)null :
                    !draft ? InvoiceAmountSnapshot : ManualNetAmount;
                var input = new FinanceInput
                {
                    Subtotal = Subtotal, Discount = DiscountAmount, DiscountMode = Options.DiscountMode,
                    DiscountPercent = Options.DiscountValue, Extra = ExtraCost, ExtraTreatment = Options.ExtraTreatment,
                    Freight = Options.Freight, TaxEnabled = Options.TaxEnabled, TaxPercent = Options.TaxPercent,
                    TaxOnCharges = Options.TaxOnCharges, CommissionPercent = Options.CommissionPercent,
                    CommissionAmount = Options.CommissionAmount, CommissionInputMode = Options.CommissionInputMode,
                    Consignment = saleInvoice && Options.SaleMode == "consignment",
                    SaleWithSettlement = saleInvoice && !legacySale && Options.SaleMode == "settlement",
                    FreightTreatment = Options.FreightTreatment, RoundStep = Options.MoneyRoundStep,
                    RoundDirection = Options.MoneyRoundDirection, CalculateDecimals = Options.CalculateDecimals, Paid = Paid
                };
                FinanceResult result;
                try { result = legacySale ? InvoiceFinance.CalculateLegacy(input) : InvoiceFinance.Calculate(input); }
                catch (Exception ex) when (saleInvoice &&
                    (saleAmount.HasValue || draft) &&
                    (ex is ArgumentException || ex is OverflowException))
                {
                    // The saved net amount is authoritative; invalid ancillary line/fee calculations
                    // cannot rewrite or block the sale invoice total.
                    result = new FinanceResult
                    {
                        Subtotal = Subtotal, Discount = DiscountAmount, Extra = ExtraCost,
                        FreightCharged = Options.Freight, Commission = Options.CommissionAmount, Paid = Paid
                    };
                }
                if (saleAmount.HasValue)
                {
                    result.Payable = saleAmount.Value;
                    result.BeforeRounding = saleAmount.Value;
                    result.RoundingDifference = 0m;
                    result.Balance = checked(result.Payable - result.Paid);
                }
                return result;
            }
        }
        public decimal Total
        {
            get
            {
                if (Options != null && !Options.KindUnconfirmed && Options.Kind == "sale")
                {
                    if (string.Equals(Status, "پیش‌نویس", StringComparison.Ordinal))
                        return ManualNetAmount ?? 0m;
                    if (InvoiceAmountSnapshot.HasValue) return InvoiceAmountSnapshot.Value;
                }
                return Financial.Payable;
            }
        }
        public decimal BankAllocatedAmount { get { decimal value = 0m; foreach (var allocation in BankTransactionAllocations) if (allocation.IsLinked) value += allocation.Amount; return value; } }
        public decimal ConfirmedBankAllocatedAmount { get { decimal value = 0m; foreach (var allocation in BankTransactionAllocations) value += allocation.EffectiveAmount(Options.CalculateDecimals); return value; } }
        public decimal Paid
        {
            get
            {
                decimal value = 0m;
                foreach (var payment in Payments) value += payment.EffectiveAmount(Options.CalculateDecimals);
                if (!string.Equals(Status, "پیش‌نویس", StringComparison.Ordinal))
                    foreach (var allocation in BankTransactionAllocations) value += allocation.EffectiveAmount(Options.CalculateDecimals);
                return value;
            }
        }
        public decimal Balance => Financial.Balance;
        public decimal NetWeight { get { decimal value = 0m; foreach (var line in Lines) value += line.BillableNetWeight; return value; } }
        public decimal RawNetWeight { get { decimal value = 0m; foreach (var line in Lines) value += line.NetWeight; return value; } }

        public void ApplyRounding()
        {
            int index=0;foreach (var line in Lines) {line.RowNumber=++index;line.SetRounding(RoundingUnit, RoundingDirection,Options.CalculateDecimals);}
        }
    }
}

