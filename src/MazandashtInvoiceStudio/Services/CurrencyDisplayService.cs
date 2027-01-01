using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Runtime.Serialization;
using System.Runtime.Serialization.Json;
using System.Text;

namespace MazandashtInvoiceStudio.Services
{
    [DataContract]
    public sealed class CurrencyDisplayRate
    {
        [DataMember(Order = 1)] public string Name { get; set; } = "";
        [DataMember(Order = 2)] public decimal RialPerUnit { get; set; }
    }

    /// <summary>Display-only rates for amounts whose stored/base unit is Rial.</summary>
    internal static class CurrencyDisplayService
    {
        internal const string RatesSettingKey = "CurrencyDisplayRates.v1";

        internal static List<CurrencyDisplayRate> DefaultRates()
        {
            return new List<CurrencyDisplayRate>
            {
                new CurrencyDisplayRate { Name = "ریال", RialPerUnit = 1m },
                new CurrencyDisplayRate { Name = "تومان", RialPerUnit = 10m }
            };
        }

        internal static List<CurrencyDisplayRate> LoadRates()
        {
            string json = Database.GetSetting(RatesSettingKey, "");
            if (string.IsNullOrWhiteSpace(json)) return DefaultRates();
            try
            {
                using (var stream = new MemoryStream(Encoding.UTF8.GetBytes(json)))
                {
                    var serializer = new DataContractJsonSerializer(typeof(List<CurrencyDisplayRate>));
                    return ValidateRates((List<CurrencyDisplayRate>)serializer.ReadObject(stream));
                }
            }
            catch (Exception ex) when (ex is SerializationException || ex is ArgumentException ||
                ex is InvalidOperationException || ex is FormatException)
            {
                throw new InvalidOperationException("فهرست نرخ ارزهای نمایشی معتبر نیست؛ بخش نرخ ارز در تنظیمات را بازبینی و ذخیره کنید. " + ex.Message, ex);
            }
        }

        internal static List<CurrencyDisplayRate> ValidateRates(IEnumerable<CurrencyDisplayRate> source)
        {
            if (source == null) throw new ArgumentNullException(nameof(source));
            var rates = new List<CurrencyDisplayRate>();
            foreach (CurrencyDisplayRate row in source)
            {
                if (row == null) throw new ArgumentException("ردیف نرخ ارز خالی است.");
                string name = (row.Name ?? "").Trim();
                if (name.Length == 0) throw new ArgumentException("نام هر ارز نمایشی را وارد کنید.");
                if (name.Length > 40 || name.IndexOfAny(new[] { '\r', '\n', '\t' }) >= 0)
                    throw new ArgumentException("نام ارز نمایشی باید حداکثر ۴۰ نویسه و بدون خط جدید باشد.");
                if (row.RialPerUnit <= 0m)
                    throw new ArgumentException("نرخ باید مثبت باشد: تعداد ریال به‌ازای یک واحد نمایشی.");
                if (rates.Any(existing => string.Equals(existing.Name, name, StringComparison.OrdinalIgnoreCase)))
                    throw new ArgumentException("نام ارز نمایشی تکراری است: " + name);
                rates.Add(new CurrencyDisplayRate { Name = name, RialPerUnit = row.RialPerUnit });
            }

            if (rates.Count == 0) throw new ArgumentException("دست‌کم واحد پایهٔ ریال باید در فهرست باشد.");
            CurrencyDisplayRate rial = rates.SingleOrDefault(rate => string.Equals(rate.Name, "ریال", StringComparison.Ordinal));
            if (rial == null) throw new ArgumentException("واحد پایهٔ «ریال» باید در فهرست باشد.");
            if (rial.RialPerUnit != 1m) throw new ArgumentException("نرخ واحد پایهٔ ریال باید دقیقاً ۱ باشد.");
            return rates;
        }

        internal static void SaveRates(IEnumerable<CurrencyDisplayRate> source)
        {
            List<CurrencyDisplayRate> rates = ValidateRates(source);
            using (var stream = new MemoryStream())
            {
                new DataContractJsonSerializer(typeof(List<CurrencyDisplayRate>)).WriteObject(stream, rates);
                Database.SetSetting(RatesSettingKey, Encoding.UTF8.GetString(stream.ToArray()));
            }
        }

        internal static string ResolveDisplayUnit(IEnumerable<CurrencyDisplayRate> configuredRates, string preferredUnit)
        {
            List<CurrencyDisplayRate> rates = ValidateRates(configuredRates);
            CurrencyDisplayRate selected = rates.FirstOrDefault(rate =>
                string.Equals(rate.Name, (preferredUnit ?? "").Trim(), StringComparison.OrdinalIgnoreCase));
            if (selected != null) return selected.Name;
            CurrencyDisplayRate toman = rates.FirstOrDefault(rate => string.Equals(rate.Name, "تومان", StringComparison.Ordinal));
            return toman?.Name ?? rates[0].Name;
        }

        internal static decimal RialPerUnit(IEnumerable<CurrencyDisplayRate> configuredRates, string displayUnit)
        {
            List<CurrencyDisplayRate> rates = ValidateRates(configuredRates);
            CurrencyDisplayRate rate = rates.FirstOrDefault(item =>
                string.Equals(item.Name, (displayUnit ?? "").Trim(), StringComparison.OrdinalIgnoreCase));
            if (rate == null) throw new ArgumentException("واحد نمایشی انتخاب‌شده در فهرست نرخ‌ها پیدا نشد: " + (displayUnit ?? ""));
            return rate.RialPerUnit;
        }

        internal static decimal FromRial(decimal amountInRial, decimal rialPerUnit)
        {
            if (rialPerUnit <= 0m) throw new ArgumentOutOfRangeException(nameof(rialPerUnit), "نرخ تبدیل باید مثبت باشد.");
            try { return amountInRial / rialPerUnit; }
            catch (OverflowException ex) { throw new InvalidOperationException("تبدیل مبلغ به واحد نمایشی از محدودهٔ عددی مجاز خارج شد.", ex); }
        }
    }

    internal static class CurrencyDisplayServiceSmoke
    {
        internal static void Run()
        {
            List<CurrencyDisplayRate> defaults = CurrencyDisplayService.ValidateRates(CurrencyDisplayService.DefaultRates());
            Assert(CurrencyDisplayService.RialPerUnit(defaults, "ریال") == 1m, "Rial must remain the base unit.");
            Assert(CurrencyDisplayService.FromRial(25_000m, CurrencyDisplayService.RialPerUnit(defaults, "تومان")) == 2_500m,
                "The confirmed default rate must render 25,000 rials as 2,500 tomans.");
            defaults.Add(new CurrencyDisplayRate { Name = "ارز آزمایشی", RialPerUnit = 2.5m });
            List<CurrencyDisplayRate> configured = CurrencyDisplayService.ValidateRates(defaults);
            decimal storedAmount = 100m;
            Assert(CurrencyDisplayService.FromRial(storedAmount, CurrencyDisplayService.RialPerUnit(configured, "ارز آزمایشی")) == 40m && storedAmount == 100m,
                "A configured display conversion changed its source Rial amount.");
            string previousRates = Database.GetSetting(CurrencyDisplayService.RatesSettingKey, "");
            try
            {
                CurrencyDisplayService.SaveRates(configured);
                List<CurrencyDisplayRate> loaded = CurrencyDisplayService.LoadRates();
                Assert(loaded.Count == configured.Count && loaded.Single(rate => rate.Name == "ارز آزمایشی").RialPerUnit == 2.5m,
                    "Configured display rates did not persist and reload accurately.");
            }
            finally { Database.SetSetting(CurrencyDisplayService.RatesSettingKey, previousRates); }
            ExpectInvalid(new[] { new CurrencyDisplayRate { Name = "تومان", RialPerUnit = 10m } }, "a rate list without Rial was accepted");
            ExpectInvalid(new[] { new CurrencyDisplayRate { Name = "ریال", RialPerUnit = 1m }, new CurrencyDisplayRate { Name = "ریال", RialPerUnit = 1m } }, "duplicate display currencies were accepted");
            ExpectInvalid(new[] { new CurrencyDisplayRate { Name = "ریال", RialPerUnit = 2m } }, "the Rial base rate was allowed to change");
            ExpectInvalid(new[] { new CurrencyDisplayRate { Name = "ریال", RialPerUnit = 1m }, new CurrencyDisplayRate { Name = "صفر", RialPerUnit = 0m } }, "a zero exchange rate was accepted");
        }

        private static void ExpectInvalid(IEnumerable<CurrencyDisplayRate> rates, string message)
        {
            try { CurrencyDisplayService.ValidateRates(rates); }
            catch (ArgumentException) { return; }
            throw new InvalidOperationException("Currency-display smoke failed: " + message + ".");
        }

        private static void Assert(bool condition, string message)
        {
            if (!condition) throw new InvalidOperationException("Currency-display smoke failed: " + message);
        }
    }
}
