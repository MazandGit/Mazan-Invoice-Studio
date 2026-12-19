using System.Globalization;
using MazandashtInvoiceStudio.Core;

namespace MazandashtInvoiceStudio.Models
{
    public sealed class CargoType
    {
        public int Id { get; set; }
        public string Name { get; set; }
        public decimal LossPercent { get; set; }
        public decimal Price { get; set; }
        public bool IsActive { get; set; } = true;
        public override string ToString() => Name;
    }

    public sealed class CatalogProduct
    {
        public int CargoId { get; set; }
        public int BasketId { get; set; }
        public string Name { get; set; }
        public string CargoName { get; set; }
        public string BasketName { get; set; }
        public string ColorHex { get; set; }
        public decimal TareKg { get; set; }
        public decimal LossPercent { get; set; }
        public decimal Price { get; set; }
        public string DisplayLabel => Name;
        public string InvoiceRowLabel => (Name ?? "") +
            (string.IsNullOrWhiteSpace(CargoName) ? "" : " · " + CargoName) +
            (string.IsNullOrWhiteSpace(BasketName) ? "" : " · " + BasketName);
    }

    public sealed class Basket
    {
        public int Id { get; set; }
        public string Name { get; set; }
        public decimal TareKg { get; set; }
        public string ColorHex { get; set; } = "#D8E1E8";
        public string ProductName { get; set; }
        public bool IsActive { get; set; } = true;
        public string DisplayLabel
        {
            get
            {
                string name = string.IsNullOrWhiteSpace(ProductName) ? Name : ProductName;
                return PersianText.Digits(name + " · " + Name + " · " +
                    TareKg.ToString("0.###", CultureInfo.InvariantCulture) + " کیلوگرم · " + ColorHex);
            }
        }
        public override string ToString() => DisplayLabel;
    }
}
