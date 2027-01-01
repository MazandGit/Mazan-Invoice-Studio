using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Net;
using System.Net.Http;
using System.Net.Mail;
using System.Security.Cryptography;
using System.Text;
using System.Text.RegularExpressions;
using System.Threading.Tasks;
using MazandashtInvoiceStudio.Core;
using MazandashtInvoiceStudio.Models;

namespace MazandashtInvoiceStudio.Services
{
    internal sealed class InvoiceCommunicationChannel
    {
        internal string Key { get; private set; }
        internal string Title { get; private set; }
        internal string DefaultLaunchUri { get; private set; }
        internal bool SupportsSmtp { get; private set; }

        internal InvoiceCommunicationChannel(string key, string title, string launchUri, bool supportsSmtp = false)
        {
            Key = key;
            Title = title;
            DefaultLaunchUri = launchUri ?? "";
            SupportsSmtp = supportsSmtp;
        }

        public override string ToString() => Title;
    }

    internal sealed class InvoiceCommunicationSettings
    {
        internal string ChannelKey;
        internal string Mode;
        internal string Endpoint;
        internal string HttpMethod;
        internal string ContentType;
        internal string AuthHeaderName;
        internal string AuthHeaderPrefix;
        internal string RequestTemplate;
        internal string LaunchUri;
        internal string ApiSecretInput;
        internal bool ClearApiSecret;
        internal bool HasApiSecret;
        internal string SmtpHost;
        internal string SmtpPort;
        internal string SmtpFrom;
        internal string SmtpUser;
        internal bool SmtpSsl;
        internal string SmtpPasswordInput;
        internal bool ClearSmtpPassword;
        internal bool HasSmtpPassword;
    }

    /// <summary>
    /// Channel-specific message settings and send helpers. Secrets are protected
    /// with Windows DPAPI for the current user before they are written to Settings.
    /// </summary>
    internal static class InvoiceCommunicationService
    {
        private const string SettingsPrefix = "InvoiceCommunication.";
        private const string SecretPrefix = "InvoiceCommunication.Secret.";
        private static readonly byte[] SecretEntropy = Encoding.UTF8.GetBytes("Mazan.InvoiceStudio.InvoiceCommunication.v1");
        private static readonly HttpClient Http = CreateHttpClient();
        private static readonly List<InvoiceCommunicationChannel> ChannelList = new List<InvoiceCommunicationChannel>
        {
            new InvoiceCommunicationChannel("sms", "پیامک (SMS)", "sms:{{recipient_url}}?body={{message_url}}"),
            new InvoiceCommunicationChannel("bale", "بله", "https://bale.ai"),
            new InvoiceCommunicationChannel("eitaa", "ایتا", "https://eitaa.com"),
            new InvoiceCommunicationChannel("rubika", "روبیکا", "https://rubika.ir"),
            new InvoiceCommunicationChannel("soroush", "سروش‌پلاس", "https://splus.ir"),
            new InvoiceCommunicationChannel("gap", "گپ", "https://gap.im"),
            new InvoiceCommunicationChannel("telegram", "تلگرام", "tg://msg?text={{message_url}}"),
            new InvoiceCommunicationChannel("whatsapp", "واتساپ", "https://wa.me/{{recipient_url}}?text={{message_url}}"),
            new InvoiceCommunicationChannel("email", "ایمیل", "mailto:{{recipient_url}}?subject={{subject_url}}&body={{message_url}}", true)
        };

        internal static IList<InvoiceCommunicationChannel> Channels => ChannelList.AsReadOnly();

        private static HttpClient CreateHttpClient()
        {
            // Do not forward an API credential to a different host through redirects.
            var client = new HttpClient(new HttpClientHandler { AllowAutoRedirect = false });
            client.Timeout = TimeSpan.FromSeconds(35);
            return client;
        }

        internal static InvoiceCommunicationChannel FindChannel(string key)
        {
            return ChannelList.FirstOrDefault(x => string.Equals(x.Key, key ?? "", StringComparison.OrdinalIgnoreCase));
        }

        internal static InvoiceCommunicationSettings Load(string channelKey)
        {
            InvoiceCommunicationChannel channel = FindChannel(channelKey);
            if (channel == null) throw new ArgumentException("کانال ارتباطی شناخته‌شده نیست.", nameof(channelKey));
            string root = SettingsPrefix + channel.Key + ".";
            return new InvoiceCommunicationSettings
            {
                ChannelKey = channel.Key,
                Mode = ReadSetting(root + "Mode", "app"),
                Endpoint = ReadSetting(root + "Endpoint", DefaultEndpoint(channel.Key)),
                HttpMethod = ReadSetting(root + "HttpMethod", "POST"),
                ContentType = ReadSetting(root + "ContentType", "application/json"),
                AuthHeaderName = ReadSetting(root + "AuthHeaderName", DefaultAuthHeaderName(channel.Key)),
                AuthHeaderPrefix = ReadSetting(root + "AuthHeaderPrefix", "Bearer "),
                RequestTemplate = ReadSetting(root + "RequestTemplate", DefaultRequestTemplate(channel.Key)),
                LaunchUri = ReadSetting(root + "LaunchUri", channel.DefaultLaunchUri),
                HasApiSecret = HasSecret(channel.Key + ".Api"),
                SmtpHost = ReadSetting(root + "SmtpHost", ""),
                SmtpPort = ReadSetting(root + "SmtpPort", "587"),
                SmtpFrom = ReadSetting(root + "SmtpFrom", ""),
                SmtpUser = ReadSetting(root + "SmtpUser", ""),
                SmtpSsl = ReadBool(root + "SmtpSsl", true),
                HasSmtpPassword = HasSecret(channel.Key + ".Smtp")
            };
        }

        internal static void Save(InvoiceCommunicationSettings settings)
        {
            if (settings == null) throw new ArgumentNullException(nameof(settings));
            InvoiceCommunicationChannel channel = FindChannel(settings.ChannelKey);
            if (channel == null) throw new ArgumentException("کانال ارتباطی شناخته‌شده نیست.", nameof(settings));
            string root = SettingsPrefix + channel.Key + ".";
            Database.SetSetting(root + "Mode", NormalizeMode(settings.Mode, channel));
            Database.SetSetting(root + "Endpoint", settings.Endpoint ?? "");
            Database.SetSetting(root + "HttpMethod", NormalizeMethod(settings.HttpMethod));
            Database.SetSetting(root + "ContentType", string.IsNullOrWhiteSpace(settings.ContentType) ? "application/json" : settings.ContentType.Trim());
            Database.SetSetting(root + "AuthHeaderName", (settings.AuthHeaderName ?? "").Trim());
            Database.SetSetting(root + "AuthHeaderPrefix", settings.AuthHeaderPrefix ?? "");
            Database.SetSetting(root + "RequestTemplate", settings.RequestTemplate ?? "");
            Database.SetSetting(root + "LaunchUri", settings.LaunchUri ?? "");
            Database.SetSetting(root + "SmtpHost", settings.SmtpHost ?? "");
            Database.SetSetting(root + "SmtpPort", settings.SmtpPort ?? "587");
            Database.SetSetting(root + "SmtpFrom", settings.SmtpFrom ?? "");
            Database.SetSetting(root + "SmtpUser", settings.SmtpUser ?? "");
            Database.SetSetting(root + "SmtpSsl", settings.SmtpSsl.ToString());

            SaveSecret(channel.Key + ".Api", settings.ApiSecretInput, settings.ClearApiSecret);
            SaveSecret(channel.Key + ".Smtp", settings.SmtpPasswordInput, settings.ClearSmtpPassword);
        }

        internal static string ModeLabel(InvoiceCommunicationSettings settings)
        {
            if (settings == null) return "تنظیمات کانال بارگذاری نشد.";
            if (settings.Mode == "http") return "ارسال مستقیم از API تنظیم‌شده؛ هیچ فایل یا پیوستی خودکار ارسال نمی‌شود.";
            if (settings.Mode == "smtp") return "ارسال مستقیم از سرور SMTP تنظیم‌شده؛ فقط متن خلاصه فرستاده می‌شود.";
            return "متن آماده کپی می‌شود و پیوند برنامه باز خواهد شد؛ در صورت نیاز، متن را در برنامه جای‌گذاری کنید.";
        }

        internal static string BuildSummary(Invoice invoice)
        {
            if (invoice == null) throw new ArgumentNullException(nameof(invoice));
            string issuer = string.IsNullOrWhiteSpace(invoice.Options?.IssuerName) ? "مازندشت" : invoice.Options.IssuerName.Trim();
            string kind = invoice.Options == null || invoice.Options.KindUnconfirmed
                ? "صورتحساب"
                : invoice.Options.Kind == "purchase" ? "فاکتور خرید" : "فاکتور فروش";
            string customerLabel = invoice.Options != null && invoice.Options.Kind == "purchase" ? "فروشنده" : "خریدار";
            bool saleInvoice = invoice.Options != null && !invoice.Options.KindUnconfirmed && invoice.Options.Kind == "sale";
            decimal displayedPaid = saleInvoice
                ? SalesReceiptPolicy.ConfirmedDatedAmount(invoice)
                : invoice.Financial.Paid;
            var lines = new List<string>
            {
                issuer + " · " + kind,
                "شماره: " + (invoice.InvoiceNumber ?? "—"),
                "تاریخ: " + JalaliDate.Format(invoice.IssueDate),
                customerLabel + ": " + (string.IsNullOrWhiteSpace(invoice.CustomerName) ? "—" : invoice.CustomerName.Trim()),
                "مبلغ کل: " + InvoiceDocument.Money(invoice, invoice.Total) + " " + (invoice.Options?.Currency ?? "تومان"),
                (saleInvoice ? "دریافت فاکتوری تأییدشده و تاریخ‌دار تا امروز برای حساب · بدون تخصیص بانکی به این فاکتور: " : "پرداخت / وصول ثبت‌شده: ") +
                    InvoiceDocument.Money(invoice, displayedPaid) + " " + (invoice.Options?.Currency ?? "تومان"),
                "وضعیت حساب: " + InvoiceDocument.BalanceSummaryText(invoice)
            };
            return PersianText.Digits(string.Join(Environment.NewLine, lines));
        }

        internal static string BuildSaleDispatchSummary(Invoice invoice)
        {
            if (invoice == null) throw new ArgumentNullException(nameof(invoice));
            if (invoice.Options == null || invoice.Options.Kind != "sale")
                throw new InvalidOperationException("خلاصهٔ ارسال بار فقط برای فاکتور فروش ساخته می‌شود.");
            string issuer = string.IsNullOrWhiteSpace(invoice.Options.IssuerName) ? "مازندشت" : invoice.Options.IssuerName.Trim();
            var lines = new List<string>
            {
                issuer + " · خلاصهٔ ارسال بار برای بارفروش",
                "شمارهٔ فاکتور: " + (invoice.InvoiceNumber ?? "—"),
                "تاریخ: " + JalaliDate.Format(invoice.IssueDate),
                "طرف حساب: " + (string.IsNullOrWhiteSpace(invoice.CustomerName) ? "—" : invoice.CustomerName.Trim()),
                "وزن خالص / قابل ارسال: " + invoice.NetWeight.ToString("#,0.###", CultureInfo.InvariantCulture) + " kg",
                "وزن ناخالص باسکول: " + invoice.Lines.Where(line => !string.IsNullOrWhiteSpace(line.ProductName)).Sum(line => line.GrossWeight).ToString("#,0.###", CultureInfo.InvariantCulture) + " kg"
            };
            foreach (InvoiceLine line in invoice.Lines.Where(item => !string.IsNullOrWhiteSpace(item.ProductName)))
                lines.Add("• " + line.ProductName.Trim() + " · تعداد سبد: " + line.BasketCount.ToString(CultureInfo.InvariantCulture) +
                    " · وزن ارسالی: " + line.BillableNetWeight.ToString("#,0.###", CultureInfo.InvariantCulture) + " kg");
            string vehiclePlate = WeighbridgeColumnCatalog.NormalizeIranianVehiclePlate(invoice.Options.VehiclePlate);
            lines.Add("پلاک خودرو: " + (string.IsNullOrWhiteSpace(vehiclePlate) ? "ثبت نشده" : vehiclePlate));
            lines.Add("نام راننده: " + (string.IsNullOrWhiteSpace(invoice.Options.DriverName) ? "ثبت نشده" : invoice.Options.DriverName.Trim()));
            lines.Add("موبایل راننده: " + (string.IsNullOrWhiteSpace(invoice.Options.DriverPhone) ? "ثبت نشده" : invoice.Options.DriverPhone.Trim()));
            string localizedSummary = PersianText.Digits(string.Join(Environment.NewLine, lines.Take(lines.Count - 1)));
            return localizedSummary + Environment.NewLine + lines[lines.Count - 1];
        }

        internal static string Subject(Invoice invoice) => "صورتحساب " + (invoice?.InvoiceNumber ?? "");

        internal static async Task SendHttpAsync(InvoiceCommunicationSettings settings, string recipient, string message, Invoice invoice)
        {
            if (settings == null) throw new ArgumentNullException(nameof(settings));
            InvoiceCommunicationChannel channel = FindChannel(settings.ChannelKey);
            if (channel == null) throw new InvalidOperationException("کانال انتخاب‌شده معتبر نیست.");
            if (string.IsNullOrWhiteSpace(settings.Endpoint)) throw new InvalidOperationException("نشانی API این کانال را در تنظیمات وارد کنید.");
            string token = ReadSecret(channel.Key + ".Api");
            string endpoint = ExpandUriTemplate(settings.Endpoint, recipient, message, invoice, token);
            if (!Uri.TryCreate(endpoint, UriKind.Absolute, out Uri uri) ||
                (uri.Scheme != Uri.UriSchemeHttps && uri.Scheme != Uri.UriSchemeHttp))
                throw new InvalidOperationException("نشانی API باید یک آدرس کامل HTTP یا HTTPS باشد.");

            string methodText = NormalizeMethod(settings.HttpMethod);
            var request = new HttpRequestMessage(new HttpMethod(methodText), uri);
            if (!string.Equals(methodText, "GET", StringComparison.OrdinalIgnoreCase))
            {
                string contentType = string.IsNullOrWhiteSpace(settings.ContentType) ? "application/json" : settings.ContentType.Trim();
                string body = contentType.StartsWith("application/x-www-form-urlencoded", StringComparison.OrdinalIgnoreCase)
                    ? ExpandUriTemplate(settings.RequestTemplate, recipient, message, invoice, token)
                    : ExpandJsonTemplate(settings.RequestTemplate, recipient, message, invoice, token);
                if (!string.IsNullOrWhiteSpace(body))
                    request.Content = new StringContent(body, Encoding.UTF8, contentType);
            }

            string headerName = (settings.AuthHeaderName ?? "").Trim();
            if (!string.IsNullOrWhiteSpace(token) && !string.IsNullOrWhiteSpace(headerName))
            {
                string headerValue = (settings.AuthHeaderPrefix ?? "") + token;
                if (headerValue.IndexOf('\r') >= 0 || headerValue.IndexOf('\n') >= 0 ||
                    !request.Headers.TryAddWithoutValidation(headerName, headerValue))
                    throw new InvalidOperationException("نام یا مقدار هدر احراز هویت معتبر نیست؛ تنظیمات درگاه را بررسی کنید.");
            }

            try
            {
                using (request)
                using (HttpResponseMessage response = await Http.SendAsync(request).ConfigureAwait(false))
                {
                    if (!response.IsSuccessStatusCode)
                        throw new InvalidOperationException("درگاه " + channel.Title + " پاسخ موفق نداد (HTTP " +
                            ((int)response.StatusCode).ToString(CultureInfo.InvariantCulture) + " · " + response.StatusCode + "). تنظیمات، اعتبار دسترسی و قالب درخواست را بررسی کنید.");
                }
            }
            catch (TaskCanceledException)
            {
                throw new InvalidOperationException("مهلت پاسخ درگاه پایان یافت؛ اتصال و نشانی API را بررسی کنید.");
            }
            catch (HttpRequestException)
            {
                throw new InvalidOperationException("اتصال به درگاه برقرار نشد؛ شبکه، گواهی HTTPS و نشانی API را بررسی کنید.");
            }
        }

        internal static async Task SendSmtpAsync(InvoiceCommunicationSettings settings, string recipient, string subject, string message)
        {
            if (settings == null) throw new ArgumentNullException(nameof(settings));
            if (string.IsNullOrWhiteSpace(settings.SmtpHost)) throw new InvalidOperationException("نام سرور SMTP را در تنظیمات ایمیل وارد کنید.");
            if (!int.TryParse(settings.SmtpPort, NumberStyles.Integer, CultureInfo.InvariantCulture, out int port) || port < 1 || port > 65535)
                throw new InvalidOperationException("درگاه SMTP باید بین ۱ تا ۶۵۵۳۵ باشد.");
            if (string.IsNullOrWhiteSpace(settings.SmtpFrom)) throw new InvalidOperationException("نشانی فرستنده را در تنظیمات ایمیل وارد کنید.");
            if (string.IsNullOrWhiteSpace(recipient)) throw new InvalidOperationException("نشانی ایمیل گیرنده را وارد کنید.");

            string password = ReadSecret(settings.ChannelKey + ".Smtp");
            using (var mail = new MailMessage())
            {
                mail.From = new MailAddress(settings.SmtpFrom.Trim());
                mail.To.Add(new MailAddress(recipient.Trim()));
                mail.Subject = subject ?? "صورتحساب";
                mail.SubjectEncoding = Encoding.UTF8;
                mail.Body = message ?? "";
                mail.BodyEncoding = Encoding.UTF8;
                mail.IsBodyHtml = false;
                using (var client = new SmtpClient(settings.SmtpHost.Trim(), port))
                {
                    client.Timeout = 35000;
                    client.EnableSsl = settings.SmtpSsl;
                    if (!string.IsNullOrWhiteSpace(settings.SmtpUser))
                        client.Credentials = new NetworkCredential(settings.SmtpUser.Trim(), password);
                    await client.SendMailAsync(mail).ConfigureAwait(false);
                }
            }
        }

        internal static string BuildLaunchUri(InvoiceCommunicationSettings settings, string recipient, string message, Invoice invoice)
        {
            if (settings == null) throw new ArgumentNullException(nameof(settings));
            string template = settings.LaunchUri ?? "";
            if (string.IsNullOrWhiteSpace(template)) return "";
            string target = string.Equals(settings.ChannelKey, "whatsapp", StringComparison.OrdinalIgnoreCase)
                ? NormalizePhoneDigits(recipient)
                : recipient;
            string address = ExpandUriTemplate(template, target, message, invoice, "");
            if (template.StartsWith("mailto:", StringComparison.OrdinalIgnoreCase) || template.StartsWith("sms:", StringComparison.OrdinalIgnoreCase))
            {
                int queryStart = address.IndexOf('?');
                string prefix = queryStart < 0 ? address : address.Substring(0, queryStart);
                prefix = prefix.Replace("%40", "@").Replace("%2B", "+").Replace("%2b", "+");
                address = queryStart < 0 ? prefix : prefix + address.Substring(queryStart);
            }
            return address;
        }

        private static string NormalizePhoneDigits(string value)
        {
            var digits = new StringBuilder();
            foreach (char character in value ?? "")
            {
                double digit = char.GetNumericValue(character);
                if (char.IsDigit(character) && digit >= 0 && digit <= 9)
                    digits.Append(((int)digit).ToString(CultureInfo.InvariantCulture));
            }
            return digits.ToString();
        }

        internal static bool IsAllowedLaunchUri(string address)
        {
            if (!Uri.TryCreate(address, UriKind.Absolute, out Uri uri)) return false;
            string scheme = uri.Scheme.ToLowerInvariant();
            return scheme == Uri.UriSchemeHttp || scheme == Uri.UriSchemeHttps || scheme == "mailto" ||
                scheme == "sms" || scheme == "tg" || scheme == "whatsapp" || scheme == "bale" ||
                scheme == "eitaa" || scheme == "rubika" || scheme == "splus" || scheme == "gap";
        }

        internal static string DefaultRecipient(string channelKey, Invoice invoice)
        {
            if (invoice == null) return "";
            string key = (channelKey ?? "").Trim().ToLowerInvariant();
            if (key == "sms" || key == "bale" || key == "eitaa" || key == "rubika" || key == "soroush" || key == "gap" || key == "whatsapp")
                return invoice.CustomerPhone ?? "";
            return "";
        }

        private static string DefaultAuthHeaderName(string key) => key == "telegram" ? "" : "Authorization";

        private static string DefaultEndpoint(string key)
        {
            if (key == "telegram") return "https://api.telegram.org/bot{{token}}/sendMessage";
            return "";
        }

        private static string DefaultRequestTemplate(string key)
        {
            if (key == "telegram") return "{\"chat_id\":\"{{recipient}}\",\"text\":\"{{message}}\"}";
            if (key == "whatsapp") return "{\"messaging_product\":\"whatsapp\",\"to\":\"{{recipient}}\",\"type\":\"text\",\"text\":{\"body\":\"{{message}}\"}}";
            if (key == "email") return "{\"to\":\"{{recipient}}\",\"subject\":\"{{subject}}\",\"text\":\"{{message}}\"}";
            return "{\"to\":\"{{recipient}}\",\"message\":\"{{message}}\"}";
        }

        private static string NormalizeMode(string mode, InvoiceCommunicationChannel channel)
        {
            string value = (mode ?? "").Trim().ToLowerInvariant();
            if (value == "http") return value;
            if (value == "smtp" && channel.SupportsSmtp) return value;
            return "app";
        }

        private static string NormalizeMethod(string method)
        {
            string value = (method ?? "POST").Trim().ToUpperInvariant();
            return value == "GET" || value == "PUT" || value == "PATCH" ? value : "POST";
        }

        private static string ReadSetting(string key, string fallback)
        {
            string value = Database.GetSetting(key, fallback);
            return value ?? fallback;
        }

        private static bool ReadBool(string key, bool fallback)
        {
            return bool.TryParse(Database.GetSetting(key, fallback.ToString()), out bool value) ? value : fallback;
        }

        private static string SecretKey(string key) => SecretPrefix + key;

        private static bool HasSecret(string key) => !string.IsNullOrWhiteSpace(Database.GetSetting(SecretKey(key), ""));

        private static string ReadSecret(string key)
        {
            string protectedValue = Database.GetSetting(SecretKey(key), "");
            if (string.IsNullOrWhiteSpace(protectedValue)) return "";
            byte[] encrypted = Convert.FromBase64String(protectedValue);
            byte[] clear = ProtectedData.Unprotect(encrypted, SecretEntropy, DataProtectionScope.CurrentUser);
            return Encoding.UTF8.GetString(clear);
        }

        private static void SaveSecret(string key, string input, bool clear)
        {
            if (clear)
            {
                Database.SetSetting(SecretKey(key), "");
                return;
            }
            if (string.IsNullOrEmpty(input)) return;
            byte[] clearBytes = Encoding.UTF8.GetBytes(input);
            byte[] encrypted = ProtectedData.Protect(clearBytes, SecretEntropy, DataProtectionScope.CurrentUser);
            Database.SetSetting(SecretKey(key), Convert.ToBase64String(encrypted));
        }

        private static string ExpandJsonTemplate(string template, string recipient, string message, Invoice invoice, string token)
        {
            string amount = invoice == null ? "" : InvoiceDocument.Money(invoice, invoice.Total);
            return ReplaceTokens(template ?? "", value => EscapeJson(value), recipient, message, invoice, token, amount);
        }

        private static string ExpandUriTemplate(string template, string recipient, string message, Invoice invoice, string token)
        {
            string amount = invoice == null ? "" : InvoiceDocument.Money(invoice, invoice.Total);
            return ReplaceTokens(template ?? "", value => Uri.EscapeDataString(value ?? ""), recipient, message, invoice, token, amount);
        }

        private static string ReplaceTokens(string template, Func<string, string> encode, string recipient, string message, Invoice invoice, string token, string amount)
        {
            string number = invoice?.InvoiceNumber ?? "";
            string customer = invoice?.CustomerName ?? "";
            string currency = invoice?.Options?.Currency ?? "تومان";
            string subject = Subject(invoice);
            var values = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase)
            {
                { "{{recipient}}", recipient ?? "" }, { "{{recipient_url}}", recipient ?? "" }, { "{{phone}}", recipient ?? "" },
                { "{{message}}", message ?? "" }, { "{{message_url}}", message ?? "" }, { "{{invoice_number}}", number },
                { "{{customer}}", customer }, { "{{amount}}", amount }, { "{{currency}}", currency },
                { "{{subject}}", subject }, { "{{subject_url}}", subject }, { "{{token}}", token ?? "" }
            };
            return Regex.Replace(template, @"\{\{[a-z_]+\}\}", match =>
            {
                return values.TryGetValue(match.Value, out string value) ? encode(value) : match.Value;
            }, RegexOptions.IgnoreCase | RegexOptions.CultureInvariant);
        }

        private static string EscapeJson(string value)
        {
            if (value == null) return "";
            var result = new StringBuilder(value.Length + 8);
            foreach (char character in value)
            {
                switch (character)
                {
                    case '\\': result.Append("\\\\"); break;
                    case '"': result.Append("\\\""); break;
                    case '\b': result.Append("\\b"); break;
                    case '\f': result.Append("\\f"); break;
                    case '\n': result.Append("\\n"); break;
                    case '\r': result.Append("\\r"); break;
                    case '\t': result.Append("\\t"); break;
                    default:
                        if (character < 0x20) result.Append("\\u").Append(((int)character).ToString("x4", CultureInfo.InvariantCulture));
                        else result.Append(character);
                        break;
                }
            }
            return result.ToString();
        }
    }
}
