using System;
using System.Collections;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Net;
using System.Net.Http;
using System.Net.Sockets;
using System.Text;
using System.Text.RegularExpressions;
using System.Threading;
using System.Threading.Tasks;
using System.Web.Script.Serialization;
using MazandashtInvoiceStudio.Core;

namespace MazandashtInvoiceStudio.Services
{
    internal static class DashboardFeedService
    {
        private const int MaximumResponseBytes = 256 * 1024;
        private static readonly Regex Markup = new Regex("<[^>]*>", RegexOptions.CultureInvariant, TimeSpan.FromMilliseconds(50));
        private static readonly HttpClient Client = CreateClient();

        private static HttpClient CreateClient()
        {
            var handler = new HttpClientHandler
            {
                AllowAutoRedirect = false,
                UseCookies = false,
                AutomaticDecompression = DecompressionMethods.GZip | DecompressionMethods.Deflate
            };
            var client = new HttpClient(handler) { Timeout = Timeout.InfiniteTimeSpan };
            client.DefaultRequestHeaders.Accept.ParseAdd("application/json");
            client.DefaultRequestHeaders.UserAgent.ParseAdd("MazanInvoiceStudio/1.0");
            return client;
        }

        internal static bool IsValidEndpoint(string value)
        {
            if (string.IsNullOrWhiteSpace(value) || value.Length > 2048 ||
                !Uri.TryCreate(value, UriKind.Absolute, out var uri) || uri.Scheme != Uri.UriSchemeHttps ||
                uri.IsLoopback || !string.IsNullOrWhiteSpace(uri.UserInfo) || !string.IsNullOrEmpty(uri.Fragment)) return false;

            string host = uri.DnsSafeHost.ToLowerInvariant();
            if (host == "localhost" || host.EndsWith(".localhost", StringComparison.Ordinal) ||
                host.EndsWith(".local", StringComparison.Ordinal) || host.EndsWith(".internal", StringComparison.Ordinal) ||
                host.EndsWith(".lan", StringComparison.Ordinal) || host.EndsWith(".home", StringComparison.Ordinal)) return false;
            if (IPAddress.TryParse(host, out var address) && !IsPublicAddress(address)) return false;

            foreach (string pair in uri.Query.TrimStart('?').Split('&'))
            {
                if (string.IsNullOrWhiteSpace(pair)) continue;
                string name = Uri.UnescapeDataString(pair.Split('=')[0].Replace('+', ' '));
                string normalized = Regex.Replace(name, "[^a-zA-Z0-9]", "").ToLowerInvariant();
                if (new[] { "key", "apikey", "token", "accesstoken", "secret", "clientsecret", "password", "authorization", "auth", "subscriptionkey" }.Contains(normalized))
                    return false;
            }
            return true;
        }

        internal static async Task<string> ReadWeatherAsync(string endpoint, string city, CancellationToken cancellationToken)
        {
            string json = await ReadJsonAsync(endpoint, cancellationToken).ConfigureAwait(false);
            return FormatWeather(json, city);
        }

        internal static async Task<string> ReadNewsAsync(string endpoint, CancellationToken cancellationToken)
        {
            string json = await ReadJsonAsync(endpoint, cancellationToken).ConfigureAwait(false);
            return FormatNews(json);
        }

        internal static string FormatWeather(string json, string city)
        {
            object root = Deserialize(json);
            object temperatureValue = FirstValue(root,
                "current.temperature_2m", "current.temp_c", "current.temp", "main.temp",
                "temperature", "temperature_c", "temp");
            object conditionValue = FirstValue(root,
                "current.condition.text", "current.weather[0].description", "current.weather[0].main",
                "weather[0].description", "weather[0].main", "condition", "description", "summary", "current.weather_code");
            string temperature = Scalar(temperatureValue);
            string condition = Scalar(conditionValue);
            string unit = Scalar(FirstValue(root,
                "current_units.temperature_2m", "current_units.temp_c", "units.temperature_2m", "units.temperature", "temperatureUnit", "unit"));

            if (string.IsNullOrWhiteSpace(unit) && FirstValue(root, "current.temperature_2m", "current.temp_c", "temperature_c") != null)
                unit = "°C";
            if (IsNumeric(conditionValue) && int.TryParse(condition, NumberStyles.Integer, CultureInfo.InvariantCulture, out int weatherCode))
                condition = WeatherCodeDescription(weatherCode);
            if (string.IsNullOrWhiteSpace(temperature) && string.IsNullOrWhiteSpace(condition))
                throw new InvalidDataException("پاسخ آب‌وهوا باید فیلد دما یا وضعیت هوا را داشته باشد.");

            var parts = new System.Collections.Generic.List<string>();
            string cityName = SafeText(city, 80);
            if (!string.IsNullOrWhiteSpace(cityName)) parts.Add(cityName);
            if (!string.IsNullOrWhiteSpace(temperature)) parts.Add(PersianTypography.Digits(temperature) + (string.IsNullOrWhiteSpace(unit) ? "" : " " + SafeText(unit, 16)));
            if (!string.IsNullOrWhiteSpace(condition)) parts.Add(PersianTypography.Digits(SafeText(condition, 100)));
            return string.Join(" · ", parts);
        }

        internal static string FormatNews(string json)
        {
            object root = Deserialize(json);
            object value = FirstValue(root, "articles", "items", "news", "results", "data.articles", "data.items", "data");
            var rows = value as IList ?? root as IList;
            var output = new System.Collections.Generic.List<string>();
            if (rows != null)
            {
                foreach (object item in rows)
                {
                    string title = SafeText(Scalar(FirstValue(item, "title", "headline", "name")), 180);
                    if (string.IsNullOrWhiteSpace(title)) continue;
                    string summary = SafeText(Scalar(FirstValue(item, "summary", "description", "excerpt", "content")), 240);
                    output.Add("• " + PersianTypography.Digits(title) + (string.IsNullOrWhiteSpace(summary) ? "" : "\n  " + PersianTypography.Digits(summary)));
                    if (output.Count == 3) break;
                }
            }
            else
            {
                string title = SafeText(Scalar(FirstValue(root, "title", "headline")), 180);
                if (!string.IsNullOrWhiteSpace(title))
                {
                    string summary = SafeText(Scalar(FirstValue(root, "summary", "description", "excerpt")), 240);
                    output.Add("• " + PersianTypography.Digits(title) + (string.IsNullOrWhiteSpace(summary) ? "" : "\n  " + PersianTypography.Digits(summary)));
                }
            }
            if (output.Count == 0) throw new InvalidDataException("پاسخ خبر باید آرایهٔ articles/items با عنوان خبر داشته باشد.");
            return string.Join(Environment.NewLine, output);
        }

        private static async Task<string> ReadJsonAsync(string endpoint, CancellationToken cancellationToken)
        {
            if (!Uri.TryCreate(endpoint, UriKind.Absolute, out var uri) || !IsValidEndpoint(endpoint))
                throw new InvalidOperationException("منبع باید نشانی HTTPS عمومی و بدون اطلاعات ورود یا کلید دسترسی باشد.");

            await EnsurePublicHostAsync(uri, cancellationToken).ConfigureAwait(false);
            using (var timeout = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken))
            {
                timeout.CancelAfter(TimeSpan.FromSeconds(12));
                using (var request = new HttpRequestMessage(HttpMethod.Get, uri))
                using (var response = await Client.SendAsync(request, HttpCompletionOption.ResponseHeadersRead, timeout.Token).ConfigureAwait(false))
                {
                    if ((int)response.StatusCode >= 300 && (int)response.StatusCode < 400)
                        throw new InvalidDataException("منبع خبر یا آب‌وهوا تغییرمسیر می‌دهد؛ نشانی نهایی HTTPS را مستقیم وارد کنید.");
                    if (!response.IsSuccessStatusCode)
                        throw new HttpRequestException("منبع با کد HTTP " + (int)response.StatusCode + " پاسخ داد.");
                    string mediaType = response.Content.Headers.ContentType?.MediaType ?? "";
                    if (!string.IsNullOrWhiteSpace(mediaType) && !mediaType.EndsWith("json", StringComparison.OrdinalIgnoreCase))
                        throw new InvalidDataException("پاسخ منبع JSON نیست.");
                    long? contentLength = response.Content.Headers.ContentLength;
                    if (contentLength.HasValue && contentLength.Value > MaximumResponseBytes)
                        throw new InvalidDataException("پاسخ منبع از حد ۲۵۶ کیلوبایت بیشتر است.");

                    using (var input = await response.Content.ReadAsStreamAsync().ConfigureAwait(false))
                    using (var output = new MemoryStream())
                    {
                        var buffer = new byte[8192];
                        int count;
                        while ((count = await input.ReadAsync(buffer, 0, buffer.Length, timeout.Token).ConfigureAwait(false)) > 0)
                        {
                            if (output.Length + count > MaximumResponseBytes)
                                throw new InvalidDataException("پاسخ منبع از حد ۲۵۶ کیلوبایت بیشتر است.");
                            output.Write(buffer, 0, count);
                        }
                        return new UTF8Encoding(false, true).GetString(output.ToArray());
                    }
                }
            }
        }

        private static async Task EnsurePublicHostAsync(Uri uri, CancellationToken cancellationToken)
        {
            if (IPAddress.TryParse(uri.DnsSafeHost, out var literal))
            {
                if (!IsPublicAddress(literal)) throw new InvalidOperationException("نشانی‌های شبکهٔ محلی یا خصوصی برای فید مجاز نیستند.");
                return;
            }

            Task<IPAddress[]> lookup = Dns.GetHostAddressesAsync(uri.DnsSafeHost);
            Task timeout = Task.Delay(TimeSpan.FromSeconds(4), cancellationToken);
            if (await Task.WhenAny(lookup, timeout).ConfigureAwait(false) != lookup)
            {
                cancellationToken.ThrowIfCancellationRequested();
                throw new TimeoutException("بررسی نشانی سرور بیش از ۴ ثانیه طول کشید.");
            }
            IPAddress[] addresses = await lookup.ConfigureAwait(false);
            if (addresses.Length == 0 || addresses.Any(address => !IsPublicAddress(address)))
                throw new InvalidOperationException("نام میزبان به نشانی شبکهٔ محلی یا خصوصی اشاره می‌کند؛ فید عمومی HTTPS انتخاب کنید.");
        }

        private static bool IsPublicAddress(IPAddress address)
        {
            if (address == null || IPAddress.IsLoopback(address)) return false;
            if (address.IsIPv4MappedToIPv6) return IsPublicAddress(address.MapToIPv4());
            byte[] bytes = address.GetAddressBytes();
            if (address.AddressFamily == AddressFamily.InterNetworkV6)
            {
                if (address.Equals(IPAddress.IPv6Any) || address.Equals(IPAddress.IPv6None) || address.IsIPv6LinkLocal || address.IsIPv6SiteLocal || address.IsIPv6Multicast) return false;
                if (bytes[0] == 0x20 && bytes[1] == 0x01 && bytes[2] == 0x0d && bytes[3] == 0xb8) return false;
                return (bytes[0] & 0xe0) == 0x20; // Global-unicast IPv6 (2000::/3) only.
            }
            if (address.AddressFamily != AddressFamily.InterNetwork) return false;
            byte first = bytes[0], second = bytes[1], third = bytes[2];
            if (first == 0 || first == 10 || first == 127 || first >= 224) return false;
            if (first == 169 && second == 254 || first == 172 && second >= 16 && second <= 31 || first == 192 && second == 168) return false;
            if (first == 100 && second >= 64 && second <= 127) return false;
            if (first == 192 && second == 0 && (third == 0 || third == 2) || first == 192 && second == 88 && third == 99) return false;
            if (first == 198 && (second == 18 || second == 19 || second == 51 && third == 100)) return false;
            if (first == 203 && second == 0 && third == 113) return false;
            return true;
        }

        private static object Deserialize(string json)
        {
            if (string.IsNullOrWhiteSpace(json) || Encoding.UTF8.GetByteCount(json) > MaximumResponseBytes)
                throw new InvalidDataException("پاسخ JSON خالی یا بزرگ‌تر از حد مجاز است.");
            try
            {
                var serializer = new JavaScriptSerializer { MaxJsonLength = MaximumResponseBytes, RecursionLimit = 24 };
                return serializer.DeserializeObject(json);
            }
            catch (Exception ex) { throw new InvalidDataException("ساختار JSON منبع معتبر نیست.", ex); }
        }

        private static object FirstValue(object source, params string[] paths)
        {
            foreach (string path in paths)
            {
                object value = PathValue(source, path);
                if (value != null) return value;
            }
            return null;
        }

        private static object PathValue(object source, string path)
        {
            object current = source;
            foreach (string segment in path.Split('.'))
            {
                int bracket = segment.IndexOf('[');
                string name = bracket < 0 ? segment : segment.Substring(0, bracket);
                if (!string.IsNullOrEmpty(name)) current = Member(current, name);
                if (current == null) return null;
                if (bracket >= 0)
                {
                    int close = segment.IndexOf(']', bracket + 1);
                    if (close < 0 || !int.TryParse(segment.Substring(bracket + 1, close - bracket - 1), out int index)) return null;
                    var list = current as IList;
                    current = list != null && index >= 0 && index < list.Count ? list[index] : null;
                }
            }
            return current;
        }

        private static object Member(object source, string key)
        {
            var dictionary = source as IDictionary;
            if (dictionary == null) return null;
            foreach (DictionaryEntry entry in dictionary)
                if (string.Equals(Convert.ToString(entry.Key, CultureInfo.InvariantCulture), key, StringComparison.OrdinalIgnoreCase))
                    return entry.Value;
            return null;
        }

        private static string Scalar(object value)
        {
            if (value == null) return "";
            if (value is string text) return CleanText(text);
            if (value is bool boolean) return boolean ? "بله" : "خیر";
            if (value is IConvertible) return Convert.ToString(value, CultureInfo.InvariantCulture) ?? "";
            return "";
        }

        private static bool IsNumeric(object value)
        {
            if (value == null) return false;
            switch (Type.GetTypeCode(value.GetType()))
            {
                case TypeCode.Byte: case TypeCode.SByte: case TypeCode.Int16: case TypeCode.UInt16:
                case TypeCode.Int32: case TypeCode.UInt32: case TypeCode.Int64: case TypeCode.UInt64:
                case TypeCode.Single: case TypeCode.Double: case TypeCode.Decimal: return true;
                default: return false;
            }
        }

        private static string WeatherCodeDescription(int code)
        {
            switch (code)
            {
                case 0: return "آسمان صاف";
                case 1: return "عمدتاً صاف";
                case 2: return "نیمه‌ابری";
                case 3: return "ابری";
                case 45: case 48: return "مه‌آلود";
                case 51: case 53: case 55: return "ریزباران";
                case 56: case 57: return "ریزباران یخ‌زننده";
                case 61: case 63: case 65: return "بارانی";
                case 66: case 67: return "باران یخ‌زننده";
                case 71: case 73: case 75: case 77: return "برفی";
                case 80: case 81: case 82: return "رگبار";
                case 85: case 86: return "رگبار برف";
                case 95: case 96: case 99: return "رعدوبرق";
                default: return "وضعیت هوا، کد " + code.ToString(CultureInfo.InvariantCulture);
            }
        }

        private static string CleanText(string value)
        {
            value = WebUtility.HtmlDecode(value ?? "");
            value = Markup.Replace(value, " ");
            value = new string(value.Where(character => !char.IsControl(character) || character == '\t').ToArray());
            return Regex.Replace(value.Replace('\r', ' ').Replace('\n', ' '), "\\s+", " ").Trim();
        }

        private static string SafeText(string value, int maximumLength)
        {
            value = CleanText(value);
            return value.Length <= maximumLength ? value : value.Substring(0, maximumLength - 1) + "…";
        }
    }
}
