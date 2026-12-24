using System;
using System.IO;
using System.Runtime.Serialization;
using System.Runtime.Serialization.Json;
using System.Text;
namespace MazandashtInvoiceStudio.Models
{
    [DataContract]
    public sealed class InvoiceOptions
    {
        [DataMember] public string Kind="sale";
        [DataMember] public bool KindUnconfirmed;
        [DataMember] public string SaleMode="cash";
        [DataMember] public string Currency="تومان";
        [DataMember] public string PartyDetails="";
        [DataMember] public string IssuerName="مازندشت";
        [DataMember] public string IssuerDetails="";
        [DataMember] public string OwnerName="";
        [DataMember] public string DriverName="";
        [DataMember] public string DriverPhone="";
        [DataMember] public string VehiclePlate="";
        [DataMember] public string DestinationCity="";
        [DataMember] public string CommissionInputMode="percent";
        [DataMember] public decimal CommissionAmount;
        [DataMember] public string FreightTreatment="display";
        [DataMember] public string ExtraTreatment="buyer";
        [DataMember] public string ExtraTitle="هزینه جانبی";
        [DataMember] public string DiscountMode="amount";
        [DataMember] public decimal DiscountValue,DefaultExtra,WeightStep;
        [DataMember] public string WeightDirection="nearest";
        [DataMember] public decimal Freight,TaxPercent,CommissionPercent,MoneyRoundStep;
        [DataMember] public string MoneyRoundDirection="nearest";
        [DataMember] public bool TaxEnabled,TaxOnCharges;
        [DataMember] public bool CalculateDecimals=true,ShowDecimals=true,ShowPayments=true;
        [OnDeserializing] private void Defaults(StreamingContext context)
        {
            WeightDirection="nearest";DiscountMode="amount";Kind="sale";SaleMode="cash";Currency="تومان";PartyDetails="";IssuerName="مازندشت";IssuerDetails="";OwnerName="";DriverName="";DriverPhone="";VehiclePlate="";DestinationCity="";CommissionInputMode="percent";FreightTreatment="display";ExtraTreatment="buyer";ExtraTitle="هزینه جانبی";MoneyRoundDirection="nearest";CalculateDecimals=true;ShowDecimals=true;ShowPayments=true;
        }
        public string ToJson(){using(var s=new MemoryStream()){new DataContractJsonSerializer(typeof(InvoiceOptions)).WriteObject(s,this);return Encoding.UTF8.GetString(s.ToArray());}}
        public static InvoiceOptions FromJson(string json){if(string.IsNullOrWhiteSpace(json))return new InvoiceOptions();using(var s=new MemoryStream(Encoding.UTF8.GetBytes(json)))return (InvoiceOptions)new DataContractJsonSerializer(typeof(InvoiceOptions)).ReadObject(s);}
    }
}
