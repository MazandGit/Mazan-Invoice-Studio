using System;
using System.Globalization;
using System.Linq;
namespace MazandashtInvoiceStudio.Core
{
    public sealed class FinanceInput
    {
        public string DiscountMode = "amount";
        public string CommissionInputMode = "percent";
        public decimal DiscountPercent;
        public decimal Subtotal, Discount, Extra, Freight, TaxPercent, CommissionPercent, CommissionAmount, Paid, RoundStep;
        public bool TaxEnabled, TaxOnCharges, Consignment, SaleWithSettlement, CalculateDecimals = true;
        public string ExtraTreatment = "buyer";
        public string FreightTreatment = "display", RoundDirection = "nearest";
    }

    public sealed class FinanceResult
    {
        public decimal Subtotal, Discount, Extra, FreightCharged, TaxBase, Tax, BeforeRounding, RoundingDifference,
            Payable, Paid, Balance, Commission, OwnerSettlement;
    }

    public static class InvoiceFinance
    {
        /// <summary>Reproduces the pre-independent-amount formula for historical invoices.</summary>
        public static FinanceResult CalculateLegacy(FinanceInput x)
        {
            if (x == null) throw new ArgumentNullException(nameof(x));
            var legacyInput = new FinanceInput
            {
                DiscountMode = x.DiscountMode,
                DiscountPercent = x.DiscountPercent,
                Subtotal = x.Subtotal,
                Discount = x.Discount,
                Extra = x.Extra,
                Freight = x.Freight,
                TaxPercent = x.TaxPercent,
                CommissionPercent = x.CommissionPercent,
                Paid = x.Paid,
                RoundStep = x.RoundStep,
                TaxEnabled = x.TaxEnabled,
                TaxOnCharges = x.TaxOnCharges,
                Consignment = x.Consignment,
                CalculateDecimals = x.CalculateDecimals,
                ExtraTreatment = x.ExtraTreatment,
                FreightTreatment = x.FreightTreatment,
                RoundDirection = x.RoundDirection
            };
            FinanceResult result = Calculate(legacyInput);
            decimal freightDeduction = legacyInput.FreightTreatment == "owner"
                ? (legacyInput.CalculateDecimals ? legacyInput.Freight : decimal.Truncate(legacyInput.Freight)) : 0m;
            decimal extraDeduction = legacyInput.ExtraTreatment == "owner"
                ? (legacyInput.CalculateDecimals ? legacyInput.Extra : decimal.Truncate(legacyInput.Extra)) : 0m;
            result.OwnerSettlement = checked(result.Subtotal - result.Discount - result.Commission - freightDeduction - extraDeduction);
            return result;
        }

        public static FinanceResult Calculate(FinanceInput x)
        {
            if (x == null) throw new ArgumentNullException(nameof(x));
            if (new[] { x.Subtotal, x.Discount, x.Extra, x.Freight, x.Paid, x.RoundStep, x.CommissionAmount }.Any(v => v < 0m) ||
                x.TaxPercent < 0m || x.TaxPercent > 100m || x.CommissionPercent < 0m || x.CommissionPercent > 100m)
                throw new ArgumentException("مبالغ نامنفی و درصدها بین صفر تا صد باشند.");
            if (x.ExtraTreatment != "buyer" && x.ExtraTreatment != "owner" && x.ExtraTreatment != "display")
                throw new ArgumentException("نحوه احتساب هزینه جانبی نامعتبر است.");
            if (x.FreightTreatment != "display" && x.FreightTreatment != "buyer" && x.FreightTreatment != "owner")
                throw new ArgumentException("نحوه احتساب کرایه نامعتبر است.");
            if (!x.Consignment && !x.SaleWithSettlement && (x.FreightTreatment == "owner" || x.ExtraTreatment == "owner"))
                throw new ArgumentException("کسر هزینه از صاحب بار فقط در فروش امانی قابل انتخاب است.");
            if (x.Consignment && x.SaleWithSettlement)
                throw new ArgumentException("فروش امانی و فروش با صافی دو روش جداگانه‌اند.");
            if (x.SaleWithSettlement && x.CommissionInputMode != "percent" && x.CommissionInputMode != "amount")
                throw new ArgumentException("مبنای ورود کمیسیون معتبر نیست.");
            if (x.RoundDirection != "nearest" && x.RoundDirection != "up" && x.RoundDirection != "down")
                throw new ArgumentException("جهت گردکردن نامعتبر است.");
            if ((x.DiscountMode != "amount" && x.DiscountMode != "percent") ||
                (x.DiscountMode == "percent" && (x.DiscountPercent < 0m || x.DiscountPercent > 100m)))
                throw new ArgumentException("شیوه یا درصد تخفیف نامعتبر است.");

            Func<decimal, decimal> n = value => x.CalculateDecimals ? value : decimal.Truncate(value);
            var r = new FinanceResult
            {
                Subtotal = n(x.Subtotal),
                Discount = n(x.DiscountMode == "percent" ? checked(x.Subtotal * x.DiscountPercent / 100m) : x.Discount),
                Paid = n(x.Paid)
            };

            if (x.SaleWithSettlement)
            {
                // The commission is based on the gross sale subtotal, before invoice discount.
                r.Extra = n(x.Extra);
                r.FreightCharged = n(x.Freight);
                r.Commission = n(x.CommissionInputMode == "amount"
                    ? x.CommissionAmount
                    : checked(r.Subtotal * x.CommissionPercent / 100m));
                decimal deductions = checked(r.Discount + r.Extra + r.FreightCharged + r.Commission);
                if (deductions > r.Subtotal)
                    throw new ArgumentException("جمع تخفیف، کمیسیون، کرایهٔ حمل و سایر هزینه‌ها از مبلغ فروش بیشتر است.");
                r.TaxBase = Math.Max(0m, checked(r.Subtotal - deductions));
                r.Tax = x.TaxEnabled ? n(checked(r.TaxBase * x.TaxPercent / 100m)) : 0m;
                r.BeforeRounding = checked(r.TaxBase + r.Tax);
            }
            else
            {
                r.Extra = x.ExtraTreatment == "buyer" ? n(x.Extra) : 0m;
                r.FreightCharged = x.FreightTreatment == "buyer" ? n(x.Freight) : 0m;
                if (r.Discount > r.Subtotal + r.Extra + r.FreightCharged)
                    throw new ArgumentException("تخفیف از جمع اقلام و هزینه‌های مؤثر بیشتر است.");
                r.TaxBase = Math.Max(0m, checked(r.Subtotal - r.Discount +
                    (x.TaxOnCharges ? r.Extra + r.FreightCharged : 0m)));
                r.Tax = x.TaxEnabled ? n(checked(r.TaxBase * x.TaxPercent / 100m)) : 0m;
                r.BeforeRounding = checked(r.Subtotal - r.Discount + r.Extra + r.FreightCharged + r.Tax);
                r.Commission = x.Consignment
                    ? n(checked((r.Subtotal - r.Discount) * x.CommissionPercent / 100m))
                    : 0m;
            }

            var direction = x.RoundDirection == "up" ? WeightRoundingDirection.Up :
                x.RoundDirection == "down" ? WeightRoundingDirection.Down : WeightRoundingDirection.Nearest;
            r.Payable = InvoiceCalculationEngine.ApplyRounding(r.BeforeRounding, x.RoundStep, direction);
            r.RoundingDifference = r.Payable - r.BeforeRounding;
            r.Balance = r.Payable - r.Paid;
            r.OwnerSettlement = x.Consignment
                ? checked(r.Subtotal - r.Discount - r.Commission -
                    (x.FreightTreatment == "owner" ? n(x.Freight) : 0m) -
                    (x.ExtraTreatment == "owner" ? n(x.Extra) : 0m))
                : 0m;
            return r;
        }

        // Balance is payable minus payments from our business's point of view. This helper
        // translates that signed amount into the counterparty's debit/credit position.
        public static string CounterpartyBalanceLabel(string invoiceKind, decimal balance)
        {
            if (balance == 0m) return "تسویه";
            if (invoiceKind == "purchase") return balance > 0m ? "بدهی ما به فروشنده" : "طلب ما از فروشنده";
            return balance > 0m ? "بدهی خریدار به ما" : "طلب خریدار از ما";
        }

        public static string CounterpartyBalanceLabel(string invoiceKind, decimal balance, string issuerName, string counterpartyName)
        {
            if (balance == 0m) return "تسویه";
            string issuer = string.IsNullOrWhiteSpace(issuerName) ? "ما" : issuerName.Trim();
            string counterparty = string.IsNullOrWhiteSpace(counterpartyName) ? "طرف حساب" : counterpartyName.Trim();
            if (invoiceKind == "purchase")
                return balance > 0m ? "بدهی " + issuer + " به فروشنده " + counterparty : "طلب " + issuer + " از فروشنده " + counterparty;
            return balance > 0m
                ? "بدهی خریدار " + counterparty + " به فروشنده " + issuer
                : "طلب خریدار " + counterparty + " از فروشنده " + issuer;
        }
    }
    public static class JalaliDate
    {
        public static string Format(DateTime date)=>new PersianCalendar().GetYear(date).ToString("0000",CultureInfo.InvariantCulture)+"/"+new PersianCalendar().GetMonth(date).ToString("00",CultureInfo.InvariantCulture)+"/"+new PersianCalendar().GetDayOfMonth(date).ToString("00",CultureInfo.InvariantCulture);
        public static bool TryParse(string input,DateTime reference,out DateTime result)
        {
            result=default(DateTime);if(string.IsNullOrWhiteSpace(input))return false;
            var chars=input.Trim().ToCharArray();for(int i=0;i<chars.Length;i++){if(chars[i]>='۰' && chars[i]<='۹')chars[i]=(char)('0'+chars[i]-'۰');else if(chars[i]>='٠' && chars[i]<='٩')chars[i]=(char)('0'+chars[i]-'٠');}
            string s=new string(chars).Replace('-','/').Replace('.','/');var pc=new PersianCalendar();int y=pc.GetYear(reference),m=pc.GetMonth(reference),d;
            try
            {
                if(s.Contains('/')) {var p=s.Split('/');if(p.Length==3){y=int.Parse(p[0],CultureInfo.InvariantCulture);if(y<100)y+=1400;m=int.Parse(p[1],CultureInfo.InvariantCulture);d=int.Parse(p[2],CultureInfo.InvariantCulture);}else if(p.Length==2){m=int.Parse(p[0],CultureInfo.InvariantCulture);d=int.Parse(p[1],CultureInfo.InvariantCulture);}else return false;}
                else if(s.Length<=2)d=int.Parse(s,CultureInfo.InvariantCulture);
                else if(s.Length==4){m=int.Parse(s.Substring(0,2),CultureInfo.InvariantCulture);d=int.Parse(s.Substring(2,2),CultureInfo.InvariantCulture);}
                else if(s.Length==6 || s.Length==8){int k=s.Length-4;y=int.Parse(s.Substring(0,k),CultureInfo.InvariantCulture);if(k==2)y+=1400;m=int.Parse(s.Substring(k,2),CultureInfo.InvariantCulture);d=int.Parse(s.Substring(k+2,2),CultureInfo.InvariantCulture);}
                else return false;
                result=pc.ToDateTime(y,m,d,0,0,0,0);return true;
            }catch(FormatException){return false;}catch(ArgumentOutOfRangeException){return false;}catch(OverflowException){return false;}
        }
    }
}
