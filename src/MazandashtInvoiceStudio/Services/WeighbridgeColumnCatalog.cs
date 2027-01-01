using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Text;

namespace MazandashtInvoiceStudio.Services
{
    public sealed class WeighbridgeColumnDefinition
    {
        public string Key { get; set; }
        public string RegisterId => Key ?? "";
        public string Title { get; set; }
        public string DataType { get; set; } = "Text";
        public string OperationFilter { get; set; } = "";
        public string[] Aliases { get; set; } = Array.Empty<string>();
        public bool Required { get; set; }
        public bool Hidden { get; set; }
        public bool Computed { get; set; }
        public bool Editable { get; set; } = true;
        public int Width { get; set; } = 22;
        public int PrintOrder { get; set; }
        public string Unit { get; set; } = "";
        public string ListCode { get; set; } = "";
        public string AliasesDisplay => string.Join("، ", Aliases ?? Array.Empty<string>());
        public override string ToString() => Title;
    }

    public sealed class WeighbridgeCompanyField
    {
        public string Code { get; set; }
        public string Title { get; set; }
        public string Value { get; set; }
        public string Note { get; set; }
    }

    /// <summary>
    /// Portable column contract for weighbridge rows, event logs and company identity.
    /// It deliberately has no WPF, SQLite or ClosedXML dependency so import tests can link it directly.
    /// </summary>
    public static class WeighbridgeColumnCatalog
    {
        public static readonly IReadOnlyList<WeighbridgeColumnDefinition> Definitions = new[]
        {
            new WeighbridgeColumnDefinition { Key="WEIGH.RECORD_ID", Title="شناسه یکتای پنهان", DataType="Text", Hidden=true, Computed=true, Editable=false, Width=28, PrintOrder=0,
                Aliases=new[]{"WeighRecordID","RecordID","WEIGH.RECORD_ID","شناسه یکتا","شناسه پنهان","UID","شناسه رکورد"} },
            new WeighbridgeColumnDefinition { Key="WEIGH.ROW_NO", Title="ردیف", DataType="Integer", Computed=true, Editable=false, Width=10, PrintOrder=1,
                Aliases=new[]{"WEIGH.ROW_NO","No.","No","ردیف","شماره ردیف","RowNo","Row Number"} },
            new WeighbridgeColumnDefinition { Key="WEIGH.EVENT_DATE", Title="تاریخ", DataType="DateJalali", Required=true, Width=16, PrintOrder=2,
                Aliases=new[]{"WEIGH.EVENT_DATE","Date","تاریخ","تاریخ رویداد","EventDateFA","تاریخ شمسی"} },
            new WeighbridgeColumnDefinition { Key="WEIGH.EVENT_TIME", Title="ساعت", DataType="Time", Required=true, Width=14, PrintOrder=3,
                Aliases=new[]{"WEIGH.EVENT_TIME","Time","ساعت","ساعت رویداد","EventTime"} },
            new WeighbridgeColumnDefinition { Key="WEIGH.RECEIPT_NUMBER", Title="شماره سند", DataType="Text", Width=18, PrintOrder=4,
                Aliases=new[]{"WEIGH.RECEIPT_NUMBER","Doc No.","Doc No","شماره سند","شماره قبض","TicketNumber","ReceiptNumber","قبض باسکول"} },
            new WeighbridgeColumnDefinition { Key="WEIGH.OPERATION_DISPLAY", Title="نوع عملیات", DataType="Code", Required=true, ListCode="BASE.Operations", Width=22, PrintOrder=5,
                Aliases=new[]{"WEIGH.OPERATION_DISPLAY","Operation","نوع عملیات","عملیات","OperationCode","خرید","فروش","ورودی بار","خروجی بار","درآمد","انعام","income","revenue","tip","tips","gratuity"} },
            new WeighbridgeColumnDefinition { Key="WEIGH.DIRECTION_DISPLAY", Title="جهت (خودکار)", DataType="Text", Computed=true, Editable=false, Width=18, PrintOrder=6,
                Aliases=new[]{"WEIGH.DIRECTION_DISPLAY","Direction","جهت","جهت (خودکار)","ورود","خروج"} },
            new WeighbridgeColumnDefinition { Key="WEIGH.PRODUCT_GROUP_DISPLAY", Title="گروه خرید / فروش", DataType="Code", ListCode="BASE.MainGroups", Width=22, PrintOrder=7,
                Aliases=new[]{"WEIGH.PRODUCT_GROUP_DISPLAY","Group","MainGroup","گروه","گروه خرید","گروه فروش","گروه عملیات","ProductGroup"} },
            new WeighbridgeColumnDefinition { Key="WEIGH.ACCOUNT_CODE", Title="کد حساب", DataType="Code", Width=16, PrintOrder=8,
                Aliases=new[]{"WEIGH.ACCOUNT_CODE","Account Code","AccountCode","کد حساب","کد طرف حساب"} },
            new WeighbridgeColumnDefinition { Key="WEIGH.ACCOUNT_DISPLAY", Title="نام حساب (خودکار)", DataType="Code", Required=true, ListCode="BASE.Accounts", Width=26, PrintOrder=9,
                Aliases=new[]{"WEIGH.ACCOUNT_DISPLAY","Account Name","AccountName","نام حساب","نام حساب (خودکار)","طرف حساب","نام طرف حساب"} },
            new WeighbridgeColumnDefinition { Key="WEIGH.PRODUCT_SUBGROUP_DISPLAY", Title="زیرگروه خرید / فروش", DataType="Code", ListCode="BASE.SubGroups", Width=22, PrintOrder=10,
                Aliases=new[]{"WEIGH.PRODUCT_SUBGROUP_DISPLAY","Subgroup","SubGroup","زیرگروه","زیرگروه (اختیاری)","زیرگروه خرید","زیرگروه فروش"} },
            new WeighbridgeColumnDefinition { Key="WEIGH.PRODUCT_DISPLAY", Title="نوع مرکبات / محصول", DataType="Code", Required=true, OperationFilter="PURCHASE|SALE", ListCode="BASE.Products", Width=24, PrintOrder=11,
                Aliases=new[]{"WEIGH.PRODUCT_DISPLAY","Citrus Type","CitrusType","Product","نوع مرکبات","نوع محصول","محصول","ProductCode","Products_Buy","Products_Sell"} },
            new WeighbridgeColumnDefinition { Key="WEIGH.BASKET_TYPE_DISPLAY", Title="نوع سبد", DataType="Code", ListCode="BASE.BasketTypes", Width=18, PrintOrder=12,
                Aliases=new[]{"WEIGH.BASKET_TYPE_DISPLAY","BasketType","Basket Type","نوع سبد","سبد","BasketCode"} },
            new WeighbridgeColumnDefinition { Key="WEIGH.BASKET_COUNT", Title="تعداد سبد", DataType="Decimal", Required=true, OperationFilter="PURCHASE|SALE", Unit="COUNT", Width=14, PrintOrder=13,
                Aliases=new[]{"WEIGH.BASKET_COUNT","Basket Count","BasketCount","تعداد سبد","تعداد سبد بار"} },
            new WeighbridgeColumnDefinition { Key="WEIGH.GROSS_WEIGHT_KG", Title="وزن باسکول (kg)", DataType="Decimal", Required=true, OperationFilter="PURCHASE|SALE", Unit="KG", Width=18, PrintOrder=14,
                Aliases=new[]{"WEIGH.GROSS_WEIGHT_KG","Scale Weight","ScaleWeight","GrossWeightKg","وزن باسکول","وزن باسکول (kg)","وزن ناخالص","وزن باسکول کیلوگرم"} },
            new WeighbridgeColumnDefinition { Key="WEIGH.CUMULATIVE_WEIGHT_KG", Title="وزن تجمعی باسکول", DataType="Decimal", Unit="KG", Width=20, PrintOrder=15,
                Aliases=new[]{"WEIGH.CUMULATIVE_WEIGHT_KG","CumulativeWeight","وزن تجمعی","وزن تجمعی باسکول","وزن کل خروجی"} },
            new WeighbridgeColumnDefinition { Key="WEIGH.MANUAL_TARE_KG", Title="وزن خالی هر سبد", DataType="Decimal", Unit="KG", Width=18, PrintOrder=16,
                Aliases=new[]{"WEIGH.MANUAL_TARE_KG","ManualTareKg","وزن خالی هر سبد","وزن دستی هر سبد خالی","تار دستی"} },
            new WeighbridgeColumnDefinition { Key="WEIGH.TARE_TOTAL_KG", Title="جمع وزن سبدها", DataType="Decimal", Computed=true, Editable=false, Unit="KG", Width=18, PrintOrder=17,
                Aliases=new[]{"WEIGH.TARE_TOTAL_KG","TareTotalKg","جمع وزن سبدها","جمع تار"} },
            new WeighbridgeColumnDefinition { Key="WEIGH.NET_AFTER_TARE_KG", Title="وزن خالص (kg)", DataType="Decimal", Computed=true, Editable=false, Unit="KG", Width=18, PrintOrder=18,
                Aliases=new[]{"WEIGH.NET_AFTER_TARE_KG","Net Weight","NetWeight","NetAfterTareKg","وزن خالص","وزن خالص (kg)","وزن خالص پس از کسر سبد"} },
            new WeighbridgeColumnDefinition { Key="WEIGH.LOSS_PERCENT", Title="درصد افت", DataType="Decimal", Unit="PERCENT", Width=14, PrintOrder=19,
                Aliases=new[]{"WEIGH.LOSS_PERCENT","LossPercent","درصد افت","افت درصد"} },
            new WeighbridgeColumnDefinition { Key="WEIGH.TRADE_WEIGHT_KG", Title="وزن مؤثر معامله", DataType="Decimal", Computed=true, Editable=false, Unit="KG", Width=20, PrintOrder=20,
                Aliases=new[]{"WEIGH.TRADE_WEIGHT_KG","TradeWeightKg","وزن مؤثر معامله","وزن قابل معامله"} },
            new WeighbridgeColumnDefinition { Key="WEIGH.AMOUNT_IRR", Title="مبلغ (ریال)", DataType="Currency", Required=true, OperationFilter="INCOME|TIP", Unit="IRR", Width=20, PrintOrder=21,
                Aliases=new[]{"WEIGH.AMOUNT_IRR","Amount","AmountIRR","مبلغ","مبلغ (ریال)","SPECIAL_AMOUNT_IRR","مبلغ عملیات"} },
            new WeighbridgeColumnDefinition { Key="WEIGH.TRANSPORT_COST_IRR", Title="هزینه حمل", DataType="Currency", Unit="IRR", Width=18, PrintOrder=22,
                Aliases=new[]{"WEIGH.TRANSPORT_COST_IRR","TransportCost","هزینه حمل","کرایه","هزینه کرایه"} },
            new WeighbridgeColumnDefinition { Key="WEIGH.OTHER_COST_IRR", Title="سایر هزینهها", DataType="Currency", Unit="IRR", Width=18, PrintOrder=23,
                Aliases=new[]{"WEIGH.OTHER_COST_IRR","OtherCost","سایر هزینهها","هزینه جانبی","هزینه متفرقه"} },
            new WeighbridgeColumnDefinition { Key="WEIGH.VEHICLE_PLATE", Title="شماره پلاک", DataType="Text", OperationFilter="PURCHASE|SALE", Width=20, PrintOrder=24,
                Aliases=new[]{"WEIGH.VEHICLE_PLATE","VehiclePlate","Plate","پلاک","شماره پلاک","پلاک خودرو","پلاک ایرانی"} },
            new WeighbridgeColumnDefinition { Key="WEIGH.DRIVER_NAME", Title="نام راننده", DataType="Text", OperationFilter="PURCHASE|SALE", Width=22, PrintOrder=25,
                Aliases=new[]{"WEIGH.DRIVER_NAME","Driver","DriverName","Driver Name","راننده","نام راننده","رانندهٔ بار"} },
            new WeighbridgeColumnDefinition { Key="WEIGH.DRIVER_PHONE", Title="موبایل راننده", DataType="Text", OperationFilter="PURCHASE|SALE", Width=20, PrintOrder=26,
                Aliases=new[]{"WEIGH.DRIVER_PHONE","DriverPhone","Driver Phone","Driver Mobile","موبایل راننده","شماره راننده","تلفن راننده"} },
            new WeighbridgeColumnDefinition { Key="WEIGH.DESTINATION_CITY", Title="شهر مقصد", DataType="Text", Width=18, PrintOrder=27,
                Aliases=new[]{"WEIGH.DESTINATION_CITY","DestinationCity","Destination City","شهر مقصد","شهر مقصد بار"} },
            new WeighbridgeColumnDefinition { Key="WEIGH.STATUS", Title="وضعیت", DataType="Code", ListCode="WeighbridgeStatus", Width=18, PrintOrder=28,
                Aliases=new[]{"WEIGH.STATUS","STATUS","Status","وضعیت","وضعیت کنترل","محاسبه نشده","در حال بررسی","تأییدشده"} },
            new WeighbridgeColumnDefinition { Key="WEIGH.DESCRIPTION", Title="توضیحات", DataType="Text", Width=32, PrintOrder=29,
                Aliases=new[]{"WEIGH.DESCRIPTION","Notes","Description","توضیحات","ملاحظات","شرح"} },
            new WeighbridgeColumnDefinition { Key="WEIGH.EXTRA_FIELD", Title="فیلد اضافهشونده", DataType="Text", Width=24, PrintOrder=30,
                Aliases=new[]{"WEIGH.EXTRA_FIELD","Extra","ExtraField","فیلد اضافه","ستون اضافه","فیلد سفارشی"} }
        }.ToList().AsReadOnly();

        public static readonly string[] WeighbridgeSheetKeys =
        {
            "WEIGH.RECORD_ID", "WEIGH.ROW_NO", "WEIGH.EVENT_DATE", "WEIGH.EVENT_TIME", "WEIGH.RECEIPT_NUMBER",
            "WEIGH.OPERATION_DISPLAY", "WEIGH.DIRECTION_DISPLAY", "WEIGH.PRODUCT_GROUP_DISPLAY",
            "WEIGH.ACCOUNT_CODE", "WEIGH.ACCOUNT_DISPLAY", "WEIGH.PRODUCT_SUBGROUP_DISPLAY", "WEIGH.PRODUCT_DISPLAY",
            "WEIGH.BASKET_TYPE_DISPLAY", "WEIGH.BASKET_COUNT", "WEIGH.GROSS_WEIGHT_KG", "WEIGH.CUMULATIVE_WEIGHT_KG",
            "WEIGH.MANUAL_TARE_KG", "WEIGH.TARE_TOTAL_KG", "WEIGH.NET_AFTER_TARE_KG", "WEIGH.LOSS_PERCENT",
            "WEIGH.TRADE_WEIGHT_KG", "WEIGH.AMOUNT_IRR", "WEIGH.TRANSPORT_COST_IRR", "WEIGH.OTHER_COST_IRR",
            "WEIGH.VEHICLE_PLATE", "WEIGH.DRIVER_NAME", "WEIGH.DRIVER_PHONE", "WEIGH.DESTINATION_CITY",
            "WEIGH.STATUS", "WEIGH.DESCRIPTION", "WEIGH.EXTRA_FIELD"
        };

        public static readonly string[] ModelBaskolPersianHeaders =
        {
            "ردیف", "تاریخ", "ساعت", "شماره سند", "نوع عملیات", "جهت (خودکار)", "کد حساب", "نام حساب (خودکار)",
            "زیرگروه (اختیاری)", "نوع مرکبات", "وزن باسکول (kg)", "تعداد سبد", "وزن خالص (kg)", "مبلغ (ریال)", "توضیحات"
        };

        public static readonly string[] ModelBaskolEnglishHeaders =
        {
            "No.", "Date", "Time", "Doc No.", "Operation", "Direction", "Account Code", "Account Name",
            "Subgroup", "Citrus Type", "Scale Weight", "Basket Count", "Net Weight", "Amount", "Notes"
        };

        public static readonly IReadOnlyList<KeyValuePair<string, string>> EventColumns = new[]
        {
            new KeyValuePair<string,string>("EVENT.ID", "شناسه رویداد"),
            new KeyValuePair<string,string>("EVENT.CREATED_AT", "زمان ثبت"),
            new KeyValuePair<string,string>("EVENT.TYPE", "نوع عملیات"),
            new KeyValuePair<string,string>("EVENT.MODULE", "بخش"),
            new KeyValuePair<string,string>("EVENT.REFERENCE_TYPE", "نوع سند مرجع"),
            new KeyValuePair<string,string>("EVENT.REFERENCE_ID", "شناسه سند مرجع"),
            new KeyValuePair<string,string>("EVENT.ACTOR", "ثبتکننده"),
            new KeyValuePair<string,string>("EVENT.DESCRIPTION", "شرح"),
            new KeyValuePair<string,string>("EVENT.BEFORE_HASH", "روند پیش از تغییر"),
            new KeyValuePair<string,string>("EVENT.AFTER_HASH", "روند پس از تغییر"),
            new KeyValuePair<string,string>("EVENT.WARNING", "هشدار")
        }.ToList().AsReadOnly();

        public static readonly IReadOnlyList<WeighbridgeCompanyField> CompanyFields = new[]
        {
            new WeighbridgeCompanyField { Code="CO05", Title="نام کامل شرکت", Value="شرکت سورتینگ و بسته بندی مرکبات مازندشت", Note="شرکت عامل فعلی؛ قابل تغییر" },
            new WeighbridgeCompanyField { Code="CO06", Title="برند", Value="مازندشت", Note="نام نمایشی سربرگ" },
            new WeighbridgeCompanyField { Code="CO07", Title="زمینه فعالیت", Value="سورتینگ، بسته بندی و بازرگانی مرکبات", Note="" },
            new WeighbridgeCompanyField { Code="CO08", Title="نشانی", Value="باغدشت، بخش مرکزی، شهرستان قائم شهر، استان مازندران، ایران", Note="" },
            new WeighbridgeCompanyField { Code="CO09", Title="تلفن ثابت", Value="", Note="قابل تعریف" },
            new WeighbridgeCompanyField { Code="CO10", Title="تلفن همراه", Value="", Note="قابل تعریف" },
            new WeighbridgeCompanyField { Code="CO11", Title="مدیرعامل", Value="", Note="قابل تعریف" },
            new WeighbridgeCompanyField { Code="CO12", Title="سال مالی", Value="", Note="قابل تعریف" },
            new WeighbridgeCompanyField { Code="CO13", Title="واحد پول", Value="ریال", Note="تغییر مبنای محاسبه نیاز تصمیم جداگانه دارد" },
            new WeighbridgeCompanyField { Code="CO14", Title="یادداشت", Value="این اطلاعات در سربرگ فایلها و چاپ تکرار میشود.", Note="" },
            new WeighbridgeCompanyField { Code="CO15", Title="شناسه ملی", Value="", Note="فیلد هویتی اضافهشونده" },
            new WeighbridgeCompanyField { Code="CO16", Title="کد اقتصادی", Value="", Note="فیلد هویتی اضافهشونده" },
            new WeighbridgeCompanyField { Code="CO17", Title="شماره ثبت", Value="", Note="فیلد هویتی اضافهشونده" },
            new WeighbridgeCompanyField { Code="CO18", Title="کد پستی", Value="", Note="فیلد هویتی اضافهشونده" },
            new WeighbridgeCompanyField { Code="CO19", Title="رایانامه", Value="", Note="فیلد هویتی اضافهشونده" },
            new WeighbridgeCompanyField { Code="CO20", Title="متن حقوقی پایین فاکتور", Value="", Note="پیشنویس کوتاه حقوقی پس از تأیید مالک قرار میگیرد" }
        }.ToList().AsReadOnly();

        private static readonly Dictionary<string, WeighbridgeColumnDefinition> ByKey =
            new Dictionary<string, WeighbridgeColumnDefinition>(StringComparer.OrdinalIgnoreCase);
        private static string[] configuredOperationTypes = { "خرید", "فروش", "درآمد", "انعام" };
        private static readonly Dictionary<string, WeighbridgeColumnDefinition> ByAlias =
            new Dictionary<string, WeighbridgeColumnDefinition>(StringComparer.Ordinal);

        static WeighbridgeColumnCatalog()
        {
            foreach (WeighbridgeColumnDefinition definition in Definitions)
            {
                ByKey[definition.Key] = definition;
                IEnumerable<string> aliases = new[] { definition.Key, definition.Title }
                    .Concat(definition.Aliases ?? Array.Empty<string>());
                foreach (string alias in aliases)
                {
                    string normalized = NormalizeHeader(alias);
                    if (normalized.Length > 0 && !ByAlias.ContainsKey(normalized)) ByAlias[normalized] = definition;
                }
            }
        }

        public static IReadOnlyList<WeighbridgeColumnDefinition> WeighbridgeSheetColumns =>
            WeighbridgeSheetKeys.Select(Find).Where(d => d != null).ToArray();

        public static WeighbridgeColumnDefinition Find(string key)
        {
            if (string.IsNullOrWhiteSpace(key)) return null;
            WeighbridgeColumnDefinition definition;
            return ByKey.TryGetValue(key, out definition) ? definition : null;
        }

        public static void SetConfiguredOperationTypes(IEnumerable<string> operations)
        {
            string[] configured = (operations ?? Array.Empty<string>()).Select(value => (value ?? "").Trim())
                .Where(value => value.Length > 0).Distinct(StringComparer.OrdinalIgnoreCase).ToArray();
            configuredOperationTypes = configured.Length == 0
                ? new[] { "خرید", "فروش", "درآمد", "انعام" }
                : configured;
        }

        public static string FindConfiguredOperation(string normalizedValue)
        {
            string normalized = NormalizeHeader(normalizedValue);
            return configuredOperationTypes.FirstOrDefault(operation => NormalizeHeader(operation) == normalized);
        }

        public static WeighbridgeColumnDefinition Match(string header)
        {
            if (string.IsNullOrWhiteSpace(header)) return null;
            string normalized = NormalizeHeader(header);
            WeighbridgeColumnDefinition definition;
            return normalized.Length > 0 && ByAlias.TryGetValue(normalized, out definition) ? definition : null;
        }

        public static bool AllowsAmountForOperation(string operationDisplay)
        {
            string operation = NormalizeHeader(operationDisplay);
            return operation == NormalizeHeader("درآمد") || operation == NormalizeHeader("انعام") ||
                operation == "income" || operation == "revenue" || operation == "tip" ||
                operation == "tips" || operation == "gratuity";
        }

        public static bool IsCargoOperation(string operationDisplay) => IsPurchaseOperation(operationDisplay) || IsSaleOperation(operationDisplay);

        private static bool IsPurchaseOperation(string operationDisplay)
        {
            string operation = NormalizeHeader(operationDisplay);
            return new[] { NormalizeHeader("خرید"), NormalizeHeader("ورودی"), NormalizeHeader("ورودی بار"), NormalizeHeader("ورود بار"),
                "purchase", "purchases", "buy", "in", "input", "inbound", "buyinput" }.Contains(operation);
        }

        private static bool IsSaleOperation(string operationDisplay)
        {
            string operation = NormalizeHeader(operationDisplay);
            return new[] { NormalizeHeader("فروش"), NormalizeHeader("خروجی"), NormalizeHeader("خروج"),
                NormalizeHeader("خروجی بار"), NormalizeHeader("خروج بار"), "sale", "sales", "sell", "out", "output", "outbound", "saleoutput" }.Contains(operation);
        }

        public static bool IsApplicableToOperation(WeighbridgeColumnDefinition definition, string operationDisplay)
        {
            if (definition == null || string.IsNullOrWhiteSpace(definition.OperationFilter)) return definition != null;
            string operation = NormalizeHeader(operationDisplay);
            foreach (string filter in definition.OperationFilter.Split('|'))
            {
                string token = (filter ?? "").Trim().ToUpperInvariant();
                if (token == "PURCHASE" && IsPurchaseOperation(operationDisplay)) return true;
                if (token == "SALE" && IsSaleOperation(operationDisplay)) return true;
                if (token == "INCOME" && AllowsAmountForOperation(operationDisplay) &&
                    (operation == NormalizeHeader("درآمد") || operation == "income" || operation == "revenue")) return true;
                if (token == "TIP" && AllowsAmountForOperation(operationDisplay) &&
                    (operation == NormalizeHeader("انعام") || operation == "tip" || operation == "tips" || operation == "gratuity")) return true;
            }
            return false;
        }

        public static bool IsRequiredForOperation(WeighbridgeColumnDefinition definition, string operationDisplay) =>
            definition != null && definition.Required && IsApplicableToOperation(definition, operationDisplay);

        public static IReadOnlyList<WeighbridgeColumnDefinition> RequiredFieldsForOperation(string operationDisplay) =>
            Definitions.Where(definition => IsRequiredForOperation(definition, operationDisplay)).ToArray();

        public static string NormalizeHeader(string text)
        {
            if (text == null) return "";
            var builder = new StringBuilder();
            foreach (char raw in text)
            {
                char ch = raw;
                if (ch >= '۰' && ch <= '۹') ch = (char)('0' + ch - '۰');
                else if (ch >= '٠' && ch <= '٩') ch = (char)('0' + ch - '٠');
                else if (ch == 'ي') ch = 'ی';
                else if (ch == 'ك') ch = 'ک';
                else if (ch == 'ة') ch = 'ه';
                else if (ch == '\u200c') continue;
                if (char.IsLetterOrDigit(ch)) builder.Append(char.ToLowerInvariant(ch));
            }
            return builder.ToString();
        }

        public static string NormalizeValue(string value)
        {
            if (value == null) return "";
            var builder = new StringBuilder();
            foreach (char raw in value)
            {
                char ch = raw;
                if (ch >= '۰' && ch <= '۹') ch = (char)('0' + ch - '۰');
                else if (ch >= '٠' && ch <= '٩') ch = (char)('0' + ch - '٠');
                else if (ch == '٫') ch = '.';
                else if (ch == '٬' || ch == ',' || ch == ' ') continue;
                else if (ch == 'ي') ch = 'ی';
                else if (ch == 'ك') ch = 'ک';
                else if (ch == 'ة') ch = 'ه';
                else if (ch == '\u200c') continue;
                if (char.IsLetterOrDigit(ch) || ch == '.' || ch == '-' || ch == '+') builder.Append(ch);
            }
            string text = builder.ToString().Trim();
            decimal number;
            if (decimal.TryParse(text, NumberStyles.AllowDecimalPoint | NumberStyles.AllowLeadingSign,
                CultureInfo.InvariantCulture, out number))
                return number.ToString("0.############################", CultureInfo.InvariantCulture);
            return NormalizeHeader(text);
        }

        public static string NormalizeIranianVehiclePlate(string value)
        {
            string text=(value??"").Trim().Replace("ایران","");
            text=System.Text.RegularExpressions.Regex.Replace(text,"IRAN","",System.Text.RegularExpressions.RegexOptions.IgnoreCase);
            var compact=new StringBuilder();
            foreach(char raw in text)
            {
                char ch=raw;
                if(ch>='۰'&&ch<='۹')ch=(char)('0'+ch-'۰');
                else if(ch>='٠'&&ch<='٩')ch=(char)('0'+ch-'٠');
                else if(ch=='ي')ch='ی';
                else if(ch=='ك')ch='ک';
                if(char.IsLetterOrDigit(ch))compact.Append(ch);
            }
            string plate=compact.ToString();
            if(plate.Length==0)return "";
            bool numeric(string part)=>part.All(ch=>ch>='0'&&ch<='9');
            if(plate.Length!=8||!numeric(plate.Substring(0,2))||!numeric(plate.Substring(3,3))||
                !numeric(plate.Substring(6,2))||plate[2]<'\u0621'||plate[2]>'\u06cc'||!char.IsLetter(plate[2]))
                throw new FormatException("پلاک سواری ایران را به شکل ۱۲ ب ۳۴۵ ۶۷ وارد کنید.");
            return plate.Substring(0,2)+" "+plate[2]+" "+plate.Substring(3,3)+" "+plate.Substring(6,2);
        }

        public static string DuplicateKey(IDictionary<string, string> row)
        {
            // Date + time are the explicit match key. The remaining fields are compared
            // only after a match, so a user must choose merge, replace or reject.
            string date = NormalizeValue(Lookup(row, "WEIGH.EVENT_DATE"));
            string time = NormalizeTimeKey(Lookup(row, "WEIGH.EVENT_TIME"));
            return date.Length == 0 || time.Length == 0 ? "" : date + "\u001f" + time;
        }

        private static string NormalizeTimeKey(string value)
        {
            string[] parts = (value ?? "").Trim().Replace('.', ':').Split(':');
            if (parts.Length == 2 || parts.Length == 3)
            {
                int hour, minute, second = 0;
                if (int.TryParse(NormalizeValue(parts[0]), NumberStyles.None, CultureInfo.InvariantCulture, out hour) &&
                    int.TryParse(NormalizeValue(parts[1]), NumberStyles.None, CultureInfo.InvariantCulture, out minute) &&
                    (parts.Length == 2 || int.TryParse(NormalizeValue(parts[2]), NumberStyles.None, CultureInfo.InvariantCulture, out second)) &&
                    hour >= 0 && hour < 24 && minute >= 0 && minute < 60 && second >= 0 && second < 60)
                    return hour.ToString("D2", CultureInfo.InvariantCulture) + minute.ToString("D2", CultureInfo.InvariantCulture) +
                        (second == 0 ? "" : second.ToString("D2", CultureInfo.InvariantCulture));
            }
            return NormalizeValue(value);
        }

        private static string Lookup(IDictionary<string, string> row, string key)
        {
            if (row == null) return "";
            foreach (KeyValuePair<string, string> pair in row)
                if (string.Equals(pair.Key, key, StringComparison.OrdinalIgnoreCase)) return pair.Value ?? "";
            WeighbridgeColumnDefinition definition = Match(key) ?? Find(key);
            if (definition == null) return "";
            foreach (KeyValuePair<string, string> pair in row)
                if (string.Equals(pair.Key, definition.Key, StringComparison.OrdinalIgnoreCase)) return pair.Value ?? "";
            foreach (string alias in definition.Aliases ?? Array.Empty<string>())
                foreach (KeyValuePair<string, string> pair in row)
                    if (string.Equals(pair.Key, alias, StringComparison.OrdinalIgnoreCase)) return pair.Value ?? "";
            return "";
        }
    }
}
