using System.Collections.Generic;
using System.Data;
using System.Linq;
namespace MazandashtInvoiceStudio.Services
{
    public sealed class CatalogField
    {
        public string Key {get;set;}
        public string Title {get;set;}
        public bool Required {get;set;}
        public CatalogField(string key,string title,bool required=false){Key=key;Title=title;Required=required;}
        public override string ToString()=>Title;
    }
    public sealed class CatalogSchema
    {
        public string Key,Title,Table;public CatalogField[] Fields;public string[] Identity;
        public CatalogSchema(){}
        public CatalogSchema(string key,string title,string table,CatalogField[] fields,string[] identity){Key=key;Title=title;Table=table;Fields=fields;Identity=identity;}
        public override string ToString()=>Title;
    }
    public sealed class ImportRequest
    {
        public string Entity,Policy="merge";public DataTable Data;public Dictionary<string,string> Mapping=new Dictionary<string,string>();
    }
    public static class CatalogDefinitions
    {
        public static readonly CatalogSchema[] Schemas={
            new CatalogSchema {Key="Accounts",Title="حساب اشخاص",Table="Customers",Identity=new[]{"Code"},Fields=new[]{new CatalogField("Code","کد حساب",true),new CatalogField("PartyRole","نوع حساب",true),new CatalogField("Name","نام صاحب حساب",true),new CatalogField("Phone","تلفن"),new CatalogField("Details","مشخصات تکمیلی"),new CatalogField("FirstName","نام کوچک"),new CatalogField("LastName","نام خانوادگی"),new CatalogField("NationalId","کد ملی"),new CatalogField("Address","نشانی"),new CatalogField("Email","ایمیل")}},
            new CatalogSchema {Key="Baskets",Title="سبدها",Table="Baskets",Identity=new[]{"Name","TareExact"},Fields=new[]{new CatalogField("Name","نام سبد",true),new CatalogField("TareExact","وزن خالی (کیلوگرم)",true),new CatalogField("ColorHex","رنگ سبد"),new CatalogField("IsActive","وضعیت")}},
            new CatalogSchema {Key="Cargo",Title="انواع مرکبات / نوع بار",Table="CargoTypes",Identity=new[]{"Name"},Fields=new[]{new CatalogField("Name","نام مرکبات",true),new CatalogField("LossExact","افت درصد"),new CatalogField("PriceExact","فی پیش‌فرض"),new CatalogField("IsActive","وضعیت")}},
            new CatalogSchema {Key="CargoBaskets",Title="محصولات (ترکیب مرکبات و سبد)",Table="CargoBaskets",Identity=new[]{"CargoName","BasketName","TareExact"},Fields=new[]{new CatalogField("CargoName","نوع مرکبات",true),new CatalogField("BasketName","سبد انتخابی",true),new CatalogField("TareExact","وزن خالی سبد",true),new CatalogField("ProductName","نام محصول"),new CatalogField("IsActive","وضعیت")}},
            new CatalogSchema {Key="Banks",Title="بانک‌ها",Table="Banks",Identity=new[]{"Name"},Fields=new[]{new CatalogField("Name","نام بانک",true),new CatalogField("AccountTitle","عنوان حساب"),new CatalogField("AccountNumber","شماره حساب"),new CatalogField("IsActive","فعال"),new CatalogField("SortOrder","ترتیب")}},
            new CatalogSchema {Key="PaymentMethods",Title="روش‌های پرداخت",Table="PaymentMethodCatalog",Identity=new[]{"Name"},Fields=new[]{new CatalogField("Name","نام روش",true),new CatalogField("IsActive","فعال"),new CatalogField("SortOrder","ترتیب")}}
        };
        public static CatalogSchema Schema(string key)=>Schemas.First(s=>s.Key==key);
    }
}
