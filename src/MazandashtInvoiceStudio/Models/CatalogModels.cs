using System.Globalization;
namespace MazandashtInvoiceStudio.Models
{
    public sealed class CargoType
    {
        public int Id {get;set;}
        public string Name {get;set;}
        public decimal LossPercent {get;set;}
        public decimal Price {get;set;}
        public override string ToString()=>Name;
    }
    public sealed class Basket
    {
        public int Id {get;set;}
        public string Name {get;set;}
        public decimal TareKg {get;set;}
        public override string ToString()=>Core.PersianText.Digits(Name+" — "+TareKg.ToString("0.###",CultureInfo.InvariantCulture)+" کیلوگرم");
    }
}
