using System;
using System.Collections.Concurrent;
using System.Collections.Generic;
using System.Data;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Net;
using System.Net.NetworkInformation;
using System.Net.Security;
using System.Net.Sockets;
using System.Runtime.Serialization;
using System.Runtime.Serialization.Json;
using System.Security.Authentication;
using System.Security.Cryptography;
using System.Security.Cryptography.X509Certificates;
using System.Text;
using System.Threading;
using System.Threading.Tasks;
using MazandashtInvoiceStudio.Models;

namespace MazandashtInvoiceStudio.Services
{
    /// <summary>
    /// Opt-in, read-only HTTPS dashboard host. It accepts only private IPv4 peers,
    /// uses a private CA that must be explicitly trusted on each client, and relies
    /// on existing local accounts for sign-in. It never opens a firewall port.
    /// </summary>
    internal sealed class RemoteDashboardHost : IDisposable
    {
        internal const int MinimumPort = 49152;
        internal const int MaximumPort = 65535;
        internal const int DefaultPort = 49781;
        internal const string PortSettingKey = "RemoteDashboard.Port.v1";
        private const string RootCertificateSettingKey = "RemoteDashboard.RootCertificate.Dpapi.v1";
        private const string SessionCookieName = "MindMazanRemoteSession";
        private const int MaximumHeaderBytes = 16384;
        private const int MaximumBodyBytes = 8192;
        private const int MaximumConcurrentConnections = 12;
        private static readonly TimeSpan InactivityTimeout = TimeSpan.FromMinutes(30);
        private static readonly TimeSpan AbsoluteSessionTimeout = TimeSpan.FromHours(8);
        private static readonly TimeSpan LoginFailureWindow = TimeSpan.FromMinutes(10);
        private static readonly byte[] CertificateEntropy = Encoding.UTF8.GetBytes("Mazan.InvoiceStudio.RemoteDashboard.Certificate.v1");

        private readonly TcpListener listener;
        private readonly X509Certificate2 rootCertificate;
        private readonly X509Certificate2 serverCertificate;
        private readonly CancellationTokenSource shutdown = new CancellationTokenSource();
        private readonly SemaphoreSlim connectionSlots = new SemaphoreSlim(MaximumConcurrentConnections, MaximumConcurrentConnections);
        private readonly ConcurrentDictionary<TcpClient, byte> activeClients = new ConcurrentDictionary<TcpClient, byte>();
        private readonly object sessionLock = new object();
        private readonly Dictionary<string, RemoteSession> sessions = new Dictionary<string, RemoteSession>(StringComparer.Ordinal);
        private readonly object attemptLock = new object();
        private readonly Dictionary<string, LoginAttempt> loginAttempts = new Dictionary<string, LoginAttempt>(StringComparer.Ordinal);
        private readonly HashSet<string> allowedHosts;
        private readonly HashSet<string> allowedAddresses;
        private readonly Dictionary<string, StaticAsset> assets;
        private readonly Task acceptTask;
        private string lastClientDiagnostic;
        private bool disposed;

        internal int Port { get; }
        internal string LastClientDiagnostic => Volatile.Read(ref lastClientDiagnostic);
        internal IList<string> EndpointUrls { get; }
        internal string TrustCertificateThumbprint { get; }
        internal string ServerCertificateThumbprint => serverCertificate.Thumbprint;

        internal RemoteDashboardHost(int port)
        {
            ValidatePort(port);
            Port = port;

            IPAddress[] addresses = GetPrivateIpv4Addresses().ToArray();
            if (addresses.Length == 0)
                throw new InvalidOperationException("هیچ نشانی IPv4 خصوصی برای شبکهٔ محلی یا VPN فعال نیست. اتصال شبکه را بررسی و دوباره تلاش کنید.");

            X509Certificate2 root = null;
            X509Certificate2 server = null;
            TcpListener tcpListener = null;
            try
            {
                root = LoadOrCreateRootCertificate();
                server = CreateServerCertificate(root, addresses);
                tcpListener = new TcpListener(IPAddress.Any, port);
                tcpListener.Start(16);

                rootCertificate = root;
                serverCertificate = server;
                listener = tcpListener;
                TrustCertificateThumbprint = Sha256Fingerprint(rootCertificate.RawData);
                EndpointUrls = addresses.Select(address => "https://" + address + ":" + port.ToString(CultureInfo.InvariantCulture) + "/")
                    .Distinct(StringComparer.OrdinalIgnoreCase).ToList().AsReadOnly();
                allowedAddresses = new HashSet<string>(addresses.Select(address => address.ToString()), StringComparer.OrdinalIgnoreCase)
                { IPAddress.Loopback.ToString() };
                allowedHosts = BuildAllowedHosts(addresses);
                assets = LoadAssets();
                acceptTask = Task.Run((Action)AcceptClients);
            }
            catch
            {
                tcpListener?.Stop();
                server?.Dispose();
                root?.Dispose();
                throw;
            }
        }

        internal static void ValidatePort(int port)
        {
            if (port < MinimumPort || port > MaximumPort)
                throw new ArgumentOutOfRangeException(nameof(port), "درگاه داشبورد باید بین 49152 تا 65535 باشد.");
        }

        internal static bool IsPrivateOrLoopbackAddress(IPAddress address)
        {
            if (address == null) return false;
            if (address.IsIPv4MappedToIPv6) address = address.MapToIPv4();
            if (address.AddressFamily != AddressFamily.InterNetwork) return false;
            if (IPAddress.IsLoopback(address)) return true;
            byte[] octets = address.GetAddressBytes();
            return octets[0] == 10 ||
                (octets[0] == 172 && octets[1] >= 16 && octets[1] <= 31) ||
                (octets[0] == 192 && octets[1] == 168) ||
                (octets[0] == 169 && octets[1] == 254) ||
                (octets[0] == 100 && octets[1] >= 64 && octets[1] <= 127);
        }

        internal byte[] ExportTrustCertificate() => rootCertificate.Export(X509ContentType.Cert);

        public void Dispose()
        {
            if (disposed) return;
            disposed = true;
            shutdown.Cancel();
            try { listener.Stop(); } catch { }
            foreach (TcpClient client in activeClients.Keys)
                try { client.Close(); } catch { }
            lock (sessionLock) sessions.Clear();
            try { acceptTask?.Wait(TimeSpan.FromSeconds(2)); } catch { }
            serverCertificate.Dispose();
            rootCertificate.Dispose();
        }

        private void AcceptClients()
        {
            while (!shutdown.IsCancellationRequested)
            {
                TcpClient client;
                try { client = listener.AcceptTcpClient(); }
                catch (SocketException) { if (shutdown.IsCancellationRequested) return; else continue; }
                catch (ObjectDisposedException) { return; }

                if (!TryGetPrivateRemoteAddress(client, out _))
                {
                    Volatile.Write(ref lastClientDiagnostic, "Rejected non-private peer " + Convert.ToString(client.Client.RemoteEndPoint, CultureInfo.InvariantCulture));
                    client.Close();
                    continue;
                }
                if (!connectionSlots.Wait(0))
                {
                    Volatile.Write(ref lastClientDiagnostic, "Rejected connection because the concurrent-client limit was reached.");
                    client.Close();
                    continue;
                }
                activeClients.TryAdd(client, 0);

                Task.Run(() =>
                {
                    try { HandleClient(client); }
                    catch (Exception ex)
                    {
                        Volatile.Write(ref lastClientDiagnostic, "Remote-dashboard client handler failed: " + ex);
                        try { client.Close(); } catch { }
                    }
                    finally
                    {
                        activeClients.TryRemove(client, out _);
                        connectionSlots.Release();
                    }
                });
            }
        }

        private void HandleClient(TcpClient client)
        {
            using (client)
            {
                if (!TryGetPrivateRemoteAddress(client, out IPAddress remoteAddress))
                {
                    Volatile.Write(ref lastClientDiagnostic, "Rejected non-private peer during request handling.");
                    return;
                }
                client.NoDelay = true;
                client.ReceiveTimeout = 12000;
                client.SendTimeout = 12000;
                using (var tls = new SslStream(client.GetStream(), false))
                {
                    try { tls.AuthenticateAsServer(serverCertificate, false, SslProtocols.Tls12, false); }
                    catch (Exception ex)
                    {
                        Volatile.Write(ref lastClientDiagnostic, "Remote-dashboard TLS server authentication failed: " + ex);
                        return;
                    }

                    HttpRequest request;
                    try { request = ReadRequest(tls); }
                    catch (RequestTooLargeException)
                    {
                        TryWriteResponse(tls, 413, "application/json; charset=utf-8", JsonBytes(new ApiMessage { Message = "درخواست بیش از حد بزرگ است." }));
                        return;
                    }
                    catch
                    {
                        TryWriteResponse(tls, 400, "application/json; charset=utf-8", JsonBytes(new ApiMessage { Message = "درخواست معتبر نیست." }));
                        return;
                    }

                    try
                    {
                        if (!IsAllowedHost(request.HostHeader))
                        {
                            WriteResponse(tls, 421, "application/json; charset=utf-8", JsonBytes(new ApiMessage { Message = "نام میزبان درخواست پذیرفته نیست." }));
                            return;
                        }
                        try { HandleRequest(tls, request, remoteAddress); }
                        catch { TryWriteResponse(tls, 500, "application/json; charset=utf-8", JsonBytes(new ApiMessage { Message = "درخواست به‌دلیل خطای داخلی انجام نشد." })); }
                    }
                    finally
                    {
                        if (request.Body != null) Array.Clear(request.Body, 0, request.Body.Length);
                    }
                }
            }
        }

        private void HandleRequest(SslStream stream, HttpRequest request, IPAddress remoteAddress)
        {
            Uri requestUri;
            try { requestUri = new Uri("https://" + request.HostHeader + request.Target, UriKind.Absolute); }
            catch
            {
                WriteJson(stream, 400, new ApiMessage { Message = "نشانی درخواست معتبر نیست." });
                return;
            }
            string path = requestUri.AbsolutePath;

            if (request.Method == "GET" && (path == "/" || path == "/index.html"))
            {
                StaticAsset page = assets["/"];
                WriteResponse(stream, 200, page.ContentType, page.Bytes);
                return;
            }
            if (request.Method == "GET" && assets.TryGetValue(path, out StaticAsset asset))
            {
                WriteResponse(stream, 200, asset.ContentType, asset.Bytes);
                return;
            }
            if (request.Method == "GET" && string.Equals(path, "/api/session", StringComparison.Ordinal))
            {
                RemoteSession session = FindSession(request);
                if (session == null) { WriteJson(stream, 401, new ApiMessage { Message = "نشست معتبر نیست." }); return; }
                WriteJson(stream, 200, new SessionResponse { DisplayName = session.DisplayName });
                return;
            }
            if (request.Method == "GET" && string.Equals(path, "/api/dashboard", StringComparison.Ordinal))
            {
                RemoteSession session = FindSession(request);
                if (session == null) { WriteJson(stream, 401, new ApiMessage { Message = "برای مشاهدهٔ داشبورد دوباره وارد شوید." }); return; }
                Dictionary<string, string> query = ParseQuery(requestUri.Query);
                string currency = query.TryGetValue("currency", out string currencyValue) ? currencyValue : "";
                List<CurrencyDisplayRate> configuredRates;
                try { configuredRates = CurrencyDisplayService.LoadRates(); }
                catch (Exception ex) { WriteJson(stream, 500, new ApiMessage { Message = "نرخ‌های ارز نمایشی قابل خواندن نیستند: " + ex.Message }); return; }
                if (string.IsNullOrWhiteSpace(currency)) currency = Database.GetSetting("CurrencyUnit", "تومان");
                if (!configuredRates.Any(rate => string.Equals(rate.Name, currency.Trim(), StringComparison.OrdinalIgnoreCase)))
                { WriteJson(stream, 400, new ApiMessage { Message = "واحد نمایشی انتخاب‌شده در تنظیمات پیدا نشد." }); return; }
                currency = CurrencyDisplayService.ResolveDisplayUnit(configuredRates, currency);
                string period = query.TryGetValue("period", out string periodValue) ? periodValue : "month";
                int periodIndex = period == "today" ? 0 : period == "month" ? 1 : period == "all" ? 2 : -1;
                if (periodIndex < 0) { WriteJson(stream, 400, new ApiMessage { Message = "بازهٔ داشبورد معتبر نیست." }); return; }
                WriteJson(stream, 200, BuildDashboardPayload(currency, periodIndex));
                return;
            }
            if (request.Method == "POST" && string.Equals(path, "/api/login", StringComparison.Ordinal))
            {
                if (!IsSameOrigin(request)) { WriteJson(stream, 403, new ApiMessage { Message = "مبدأ درخواست معتبر نیست." }); return; }
                if (!HasJsonContentType(request)) { WriteJson(stream, 415, new ApiMessage { Message = "درخواست ورود باید JSON امن باشد." }); return; }
                if (IsLoginBlocked(remoteAddress)) { WriteJson(stream, 429, new ApiMessage { Message = "تلاش‌های ورود از این دستگاه موقتاً محدود شده است." }); return; }
                LoginRequest credentials;
                try { credentials = DeserializeJson<LoginRequest>(request.Body); }
                catch { WriteJson(stream, 400, new ApiMessage { Message = "فرم ورود معتبر نیست." }); return; }
                if (credentials == null || string.IsNullOrWhiteSpace(credentials.Username) ||
                    credentials.Username.Length > 50 || string.IsNullOrEmpty(credentials.Password) || credentials.Password.Length > 256)
                { RegisterLoginFailure(remoteAddress); WriteJson(stream, 401, new ApiMessage { Message = "نام کاربری یا گذرواژه نادرست است." }); return; }

                AuthenticatedUserSession authenticated;
                try { authenticated = UserSecurityService.Authenticate(credentials.Username, credentials.Password, out _); }
                finally
                {
                    credentials.Password = null;
                    Array.Clear(request.Body, 0, request.Body.Length);
                }
                if (authenticated == null)
                {
                    RegisterLoginFailure(remoteAddress);
                    WriteJson(stream, 401, new ApiMessage { Message = "نام کاربری یا گذرواژه نادرست است." });
                    return;
                }
                ClearLoginFailures(remoteAddress);
                if (!TryCreateSession(authenticated, out string token))
                {
                    WriteJson(stream, 429, new ApiMessage { Message = "ظرفیت نشست‌های داشبورد پر است؛ چند دقیقه بعد دوباره تلاش کنید." });
                    return;
                }
                string cookie = SessionCookieName + "=" + token + "; Path=/; Max-Age=28800; Secure; HttpOnly; SameSite=Strict";
                WriteJson(stream, 200, new SessionResponse { DisplayName = authenticated.DisplayName }, cookie);
                return;
            }
            if (request.Method == "POST" && string.Equals(path, "/api/logout", StringComparison.Ordinal))
            {
                if (!IsSameOrigin(request)) { WriteJson(stream, 403, new ApiMessage { Message = "مبدأ درخواست معتبر نیست." }); return; }
                RemoveSession(request);
                string cookie = SessionCookieName + "=; Path=/; Max-Age=0; Secure; HttpOnly; SameSite=Strict";
                WriteResponse(stream, 204, "application/json; charset=utf-8", Array.Empty<byte>(), cookie);
                return;
            }

            if (request.Method != "GET" && request.Method != "POST")
            {
                WriteJson(stream, 405, new ApiMessage { Message = "این روش فقط‌خواندنی پشتیبانی نمی‌شود." });
                return;
            }
            WriteJson(stream, 404, new ApiMessage { Message = "مسیر در دسترس نیست." });
        }

        private RemoteDashboardPayload BuildDashboardPayload(string currency, int period)
        {
            DateTime today = DateTime.Today;
            DateTime? start = null;
            DateTime? end = null;
            if (period == 0)
            {
                start = today;
                end = today;
            }
            else if (period == 1)
            {
                var calendar = new PersianCalendar();
                start = calendar.ToDateTime(calendar.GetYear(today), calendar.GetMonth(today), 1, 0, 0, 0, 0);
                end = today;
            }
            List<CurrencyDisplayRate> rates = CurrencyDisplayService.LoadRates();
            string displayUnit = CurrencyDisplayService.ResolveDisplayUnit(rates, currency);
            decimal rialPerDisplayUnit = CurrencyDisplayService.RialPerUnit(rates, displayUnit);
            DashboardData data = DashboardData.Build(OperationalLedger.Read(true, true), displayUnit, start, end);
            return RemoteDashboardPayload.From(data, displayUnit, rialPerDisplayUnit, rates.Select(rate => rate.Name).ToList());
        }

        private bool TryGetPrivateRemoteAddress(TcpClient client, out IPAddress address)
        {
            address = null;
            if (!(client.Client.RemoteEndPoint is IPEndPoint endpoint)) return false;
            address = endpoint.Address.IsIPv4MappedToIPv6 ? endpoint.Address.MapToIPv4() : endpoint.Address;
            return IsPrivateOrLoopbackAddress(address);
        }

        private bool IsAllowedHost(string hostHeader)
        {
            if (string.IsNullOrWhiteSpace(hostHeader) || hostHeader.Length > 255) return false;
            if (!Uri.TryCreate("https://" + hostHeader + "/", UriKind.Absolute, out Uri hostUri) || hostUri.Port != Port ||
                !string.IsNullOrWhiteSpace(hostUri.UserInfo) || !string.IsNullOrEmpty(hostUri.Query) || !string.IsNullOrEmpty(hostUri.Fragment)) return false;
            string host = hostUri.DnsSafeHost.TrimEnd('.');
            if (IPAddress.TryParse(host, out IPAddress address))
                return allowedAddresses.Contains(address.IsIPv4MappedToIPv6 ? address.MapToIPv4().ToString() : address.ToString());
            return allowedHosts.Contains(host);
        }

        private bool IsSameOrigin(HttpRequest request)
        {
            if (!request.Headers.TryGetValue("Origin", out string originText) ||
                !Uri.TryCreate(originText, UriKind.Absolute, out Uri origin) || origin.Scheme != Uri.UriSchemeHttps ||
                origin.Port != Port || !IsAllowedHost(request.HostHeader)) return false;
            Uri requestOrigin;
            try { requestOrigin = new Uri("https://" + request.HostHeader + "/", UriKind.Absolute); }
            catch { return false; }
            return string.Equals(origin.Host, requestOrigin.Host, StringComparison.OrdinalIgnoreCase);
        }

        private static bool HasJsonContentType(HttpRequest request)
        {
            if (!request.Headers.TryGetValue("Content-Type", out string contentType)) return false;
            string mediaType = contentType.Split(';')[0].Trim();
            return string.Equals(mediaType, "application/json", StringComparison.OrdinalIgnoreCase);
        }

        private bool TryCreateSession(AuthenticatedUserSession authenticated, out string token)
        {
            token = "";
            lock (sessionLock)
            {
                PurgeExpiredSessions(DateTime.UtcNow);
                if (sessions.Count >= 64) return false;
                token = CreateRandomToken();
                DateTime now = DateTime.UtcNow;
                sessions.Add(token, new RemoteSession
                {
                    UserId = authenticated.UserId,
                    Username = authenticated.Username,
                    DisplayName = authenticated.DisplayName,
                    CreatedUtc = now,
                    LastActivityUtc = now
                });
                return true;
            }
        }

        private RemoteSession FindSession(HttpRequest request)
        {
            string token = ReadCookie(request, SessionCookieName);
            if (string.IsNullOrWhiteSpace(token)) return null;
            RemoteSession session;
            lock (sessionLock)
            {
                PurgeExpiredSessions(DateTime.UtcNow);
                if (!sessions.TryGetValue(token, out session)) return null;
            }

            bool active;
            using (var connection = Database.Open())
            using (var command = connection.CreateCommand())
            {
                command.CommandText = "SELECT IsActive FROM LocalUsers WHERE UserId=@id";
                command.Parameters.AddWithValue("@id", session.UserId);
                object value = command.ExecuteScalar();
                active = value != null && value != DBNull.Value && Convert.ToInt32(value, CultureInfo.InvariantCulture) == 1;
            }
            if (!active)
            {
                lock (sessionLock) sessions.Remove(token);
                return null;
            }
            lock (sessionLock)
            {
                if (!sessions.TryGetValue(token, out RemoteSession current)) return null;
                current.LastActivityUtc = DateTime.UtcNow;
                return current;
            }
        }

        private void RemoveSession(HttpRequest request)
        {
            string token = ReadCookie(request, SessionCookieName);
            if (string.IsNullOrWhiteSpace(token)) return;
            lock (sessionLock) sessions.Remove(token);
        }

        private void PurgeExpiredSessions(DateTime now)
        {
            foreach (string token in sessions.Where(pair => now - pair.Value.LastActivityUtc > InactivityTimeout ||
                now - pair.Value.CreatedUtc > AbsoluteSessionTimeout).Select(pair => pair.Key).ToArray())
                sessions.Remove(token);
        }

        private bool IsLoginBlocked(IPAddress address)
        {
            string key = address.ToString();
            lock (attemptLock)
            {
                if (!loginAttempts.TryGetValue(key, out LoginAttempt attempt)) return false;
                DateTime now = DateTime.UtcNow;
                if (attempt.BlockedUntilUtc > now) return true;
                if (now - attempt.WindowStartedUtc > LoginFailureWindow)
                {
                    loginAttempts.Remove(key);
                    return false;
                }
                return false;
            }
        }

        private void RegisterLoginFailure(IPAddress address)
        {
            string key = address.ToString();
            lock (attemptLock)
            {
                DateTime now = DateTime.UtcNow;
                if (!loginAttempts.TryGetValue(key, out LoginAttempt attempt) || now - attempt.WindowStartedUtc > LoginFailureWindow)
                    attempt = new LoginAttempt { WindowStartedUtc = now };
                attempt.Failures++;
                if (attempt.Failures >= 5) attempt.BlockedUntilUtc = now.Add(LoginFailureWindow);
                loginAttempts[key] = attempt;
                if (loginAttempts.Count > 256)
                    foreach (string expired in loginAttempts.Where(pair => now - pair.Value.WindowStartedUtc > LoginFailureWindow)
                        .Select(pair => pair.Key).Take(loginAttempts.Count - 128).ToArray()) loginAttempts.Remove(expired);
            }
        }

        private void ClearLoginFailures(IPAddress address)
        {
            lock (attemptLock) loginAttempts.Remove(address.ToString());
        }

        private static HttpRequest ReadRequest(SslStream stream)
        {
            string requestLine = ReadAsciiLine(stream, 4096);
            string[] pieces = requestLine.Split(' ');
            if (pieces.Length != 3 || pieces[0].Length > 10 || pieces[1].Length == 0 || pieces[1].Length > 2048 ||
                !pieces[1].StartsWith("/", StringComparison.Ordinal) || pieces[1].StartsWith("//", StringComparison.Ordinal) ||
                pieces[1].IndexOf('#') >= 0 || pieces[2] != "HTTP/1.1")
                throw new InvalidDataException("Malformed request line.");

            var headers = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
            int totalBytes = requestLine.Length + 2;
            while (true)
            {
                string line = ReadAsciiLine(stream, 8192);
                totalBytes += line.Length + 2;
                if (totalBytes > MaximumHeaderBytes) throw new RequestTooLargeException();
                if (line.Length == 0) break;
                if (line[0] == ' ' || line[0] == '\t') throw new InvalidDataException("Folded headers are not supported.");
                int colon = line.IndexOf(':');
                if (colon <= 0) throw new InvalidDataException("Malformed header.");
                string name = line.Substring(0, colon).Trim();
                string value = line.Substring(colon + 1).Trim();
                if (name.Length > 100 || value.Length > 4096 || headers.ContainsKey(name)) throw new InvalidDataException("Duplicate or oversized header.");
                headers.Add(name, value);
            }
            if (!headers.TryGetValue("Host", out string host) || string.IsNullOrWhiteSpace(host)) throw new InvalidDataException("Missing host header.");
            if (headers.ContainsKey("Transfer-Encoding") || headers.ContainsKey("Expect")) throw new InvalidDataException("Unsupported transfer coding.");

            int contentLength = 0;
            if (headers.TryGetValue("Content-Length", out string lengthText) &&
                (!int.TryParse(lengthText, NumberStyles.None, CultureInfo.InvariantCulture, out contentLength) || contentLength < 0))
                throw new InvalidDataException("Invalid content length.");
            if (contentLength > MaximumBodyBytes) throw new RequestTooLargeException();
            byte[] body = new byte[contentLength];
            try
            {
                int offset = 0;
                while (offset < body.Length)
                {
                    int read = stream.Read(body, offset, body.Length - offset);
                    if (read <= 0) throw new EndOfStreamException();
                    offset += read;
                }
                return new HttpRequest { Method = pieces[0].ToUpperInvariant(), Target = pieces[1], HostHeader = host, Headers = headers, Body = body };
            }
            catch
            {
                Array.Clear(body, 0, body.Length);
                throw;
            }
        }

        private static string ReadAsciiLine(Stream stream, int maximumLength)
        {
            using (var buffer = new MemoryStream())
            {
                while (buffer.Length <= maximumLength)
                {
                    int value = stream.ReadByte();
                    if (value < 0) throw new EndOfStreamException();
                    if (value == '\r')
                    {
                        int next = stream.ReadByte();
                        if (next != '\n') throw new InvalidDataException("HTTP line ending is invalid.");
                        return Encoding.ASCII.GetString(buffer.ToArray());
                    }
                    if (value == '\n' || value > 0x7f || (value < 0x20 && value != '\t'))
                        throw new InvalidDataException("HTTP header contains unsupported characters.");
                    buffer.WriteByte((byte)value);
                }
            }
            throw new RequestTooLargeException();
        }

        private static Dictionary<string, string> ParseQuery(string query)
        {
            var result = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
            foreach (string pair in (query ?? "").TrimStart('?').Split('&'))
            {
                if (pair.Length == 0) continue;
                int equals = pair.IndexOf('=');
                string key = DecodeQuery(equals < 0 ? pair : pair.Substring(0, equals));
                string value = DecodeQuery(equals < 0 ? "" : pair.Substring(equals + 1));
                if (key.Length > 40 || value.Length > 100) continue;
                if (!result.ContainsKey(key)) result.Add(key, value);
            }
            return result;
        }

        private static string DecodeQuery(string value)
        {
            try { return Uri.UnescapeDataString((value ?? "").Replace('+', ' ')); }
            catch { return ""; }
        }

        private static string ReadCookie(HttpRequest request, string key)
        {
            if (!request.Headers.TryGetValue("Cookie", out string cookie) || cookie.Length > 4096) return "";
            foreach (string part in cookie.Split(';'))
            {
                int equals = part.IndexOf('=');
                if (equals <= 0) continue;
                if (string.Equals(part.Substring(0, equals).Trim(), key, StringComparison.Ordinal))
                    return part.Substring(equals + 1).Trim();
            }
            return "";
        }

        private static T DeserializeJson<T>(byte[] body)
        {
            if (body == null || body.Length == 0) throw new InvalidDataException("JSON body is empty.");
            using (var input = new MemoryStream(body))
            {
                var serializer = new DataContractJsonSerializer(typeof(T));
                return (T)serializer.ReadObject(input);
            }
        }

        private static byte[] JsonBytes(object value)
        {
            using (var output = new MemoryStream())
            {
                new DataContractJsonSerializer(value.GetType()).WriteObject(output, value);
                return output.ToArray();
            }
        }

        private static void WriteJson(SslStream stream, int statusCode, object value, string setCookie = null) =>
            WriteResponse(stream, statusCode, "application/json; charset=utf-8", JsonBytes(value), setCookie);

        private static void WriteResponse(SslStream stream, int statusCode, string contentType, byte[] body, string setCookie = null)
        {
            string reason = statusCode == 200 ? "OK" : statusCode == 204 ? "No Content" : statusCode == 400 ? "Bad Request" :
                statusCode == 401 ? "Unauthorized" : statusCode == 403 ? "Forbidden" : statusCode == 404 ? "Not Found" :
                statusCode == 405 ? "Method Not Allowed" : statusCode == 413 ? "Payload Too Large" : statusCode == 415 ? "Unsupported Media Type" :
                statusCode == 421 ? "Misdirected Request" : statusCode == 429 ? "Too Many Requests" : "Internal Server Error";
            var header = new StringBuilder();
            header.Append("HTTP/1.1 ").Append(statusCode.ToString(CultureInfo.InvariantCulture)).Append(' ').Append(reason).Append("\r\n");
            header.Append("Date: ").Append(DateTime.UtcNow.ToString("r", CultureInfo.InvariantCulture)).Append("\r\n");
            header.Append("Content-Type: ").Append(contentType).Append("\r\n");
            header.Append("Content-Length: ").Append((body?.Length ?? 0).ToString(CultureInfo.InvariantCulture)).Append("\r\n");
            header.Append("Connection: close\r\n");
            header.Append("Cache-Control: no-store, no-cache, max-age=0\r\nPragma: no-cache\r\n");
            header.Append("X-Content-Type-Options: nosniff\r\nX-Frame-Options: DENY\r\nReferrer-Policy: no-referrer\r\n");
            header.Append("Permissions-Policy: camera=(), microphone=(), geolocation=()\r\n");
            header.Append("Strict-Transport-Security: max-age=86400\r\n");
            header.Append("Content-Security-Policy: default-src 'none'; script-src 'self'; style-src 'self'; connect-src 'self'; img-src 'self'; base-uri 'none'; form-action 'self'; frame-ancestors 'none'\r\n");
            if (!string.IsNullOrWhiteSpace(setCookie)) header.Append("Set-Cookie: ").Append(setCookie).Append("\r\n");
            header.Append("\r\n");
            byte[] headerBytes = Encoding.ASCII.GetBytes(header.ToString());
            stream.Write(headerBytes, 0, headerBytes.Length);
            if (body != null && body.Length > 0) stream.Write(body, 0, body.Length);
            stream.Flush();
        }

        private static void TryWriteResponse(SslStream stream, int statusCode, string contentType, byte[] body)
        {
            try { WriteResponse(stream, statusCode, contentType, body); } catch { }
        }

        private static X509Certificate2 LoadOrCreateRootCertificate()
        {
            string stored = Database.GetSetting(RootCertificateSettingKey, "");
            if (string.IsNullOrWhiteSpace(stored))
            {
                X509Certificate2 created = CreateRootCertificate();
                try
                {
                    SaveProtectedCertificate(created);
                    return created;
                }
                catch { created.Dispose(); throw; }
            }
            try
            {
                byte[] protectedPfx = Convert.FromBase64String(stored);
                byte[] pfx = ProtectedData.Unprotect(protectedPfx, CertificateEntropy, DataProtectionScope.CurrentUser);
                try
                {
                    var certificate = new X509Certificate2(pfx, "", X509KeyStorageFlags.Exportable | X509KeyStorageFlags.EphemeralKeySet);
                    var constraints = certificate.Extensions.OfType<X509BasicConstraintsExtension>().FirstOrDefault();
                    if (!certificate.HasPrivateKey || constraints == null || !constraints.CertificateAuthority)
                    {
                        certificate.Dispose();
                        throw new CryptographicException("Stored dashboard CA is not a valid private CA certificate.");
                    }
                    return certificate;
                }
                finally
                {
                    Array.Clear(protectedPfx, 0, protectedPfx.Length);
                    Array.Clear(pfx, 0, pfx.Length);
                }
            }
            catch (Exception ex)
            {
                throw new InvalidOperationException("گواهی خصوصی داشبورد قابل رمزگشایی یا اعتبارسنجی نیست؛ سرویس برای حفظ امنیت شروع نشد. پایگاه داده را حذف نکنید.", ex);
            }
        }

        private static void SaveProtectedCertificate(X509Certificate2 certificate)
        {
            byte[] pfx = certificate.Export(X509ContentType.Pfx, "");
            try
            {
                byte[] protectedPfx = ProtectedData.Protect(pfx, CertificateEntropy, DataProtectionScope.CurrentUser);
                try { Database.SetSetting(RootCertificateSettingKey, Convert.ToBase64String(protectedPfx)); }
                finally { Array.Clear(protectedPfx, 0, protectedPfx.Length); }
            }
            finally { Array.Clear(pfx, 0, pfx.Length); }
        }

        private static X509Certificate2 CreateRootCertificate()
        {
            RSA key = RSA.Create();
            key.KeySize = 3072;
            try
            {
                var request = new CertificateRequest("CN=MindMazan Remote Dashboard Root, O=MindMazan", key,
                    HashAlgorithmName.SHA256, RSASignaturePadding.Pkcs1);
                request.CertificateExtensions.Add(new X509BasicConstraintsExtension(true, false, 0, true));
                request.CertificateExtensions.Add(new X509KeyUsageExtension(X509KeyUsageFlags.KeyCertSign | X509KeyUsageFlags.CrlSign, true));
                request.CertificateExtensions.Add(new X509SubjectKeyIdentifierExtension(request.PublicKey, false));
                DateTimeOffset now = DateTimeOffset.UtcNow;
                return request.CreateSelfSigned(now.AddMinutes(-5), now.AddYears(10));
            }
            finally { key.Dispose(); }
        }

        private static X509Certificate2 CreateServerCertificate(X509Certificate2 root, IEnumerable<IPAddress> addresses)
        {
            RSA key = RSA.Create();
            key.KeySize = 2048;
            try
            {
                string machineName = Environment.MachineName;
                var request = new CertificateRequest("CN=" + machineName, key, HashAlgorithmName.SHA256, RSASignaturePadding.Pkcs1);
                request.CertificateExtensions.Add(new X509BasicConstraintsExtension(false, false, 0, true));
                request.CertificateExtensions.Add(new X509KeyUsageExtension(X509KeyUsageFlags.DigitalSignature | X509KeyUsageFlags.KeyEncipherment, true));
                var usages = new OidCollection { new Oid("1.3.6.1.5.5.7.3.1") };
                request.CertificateExtensions.Add(new X509EnhancedKeyUsageExtension(usages, true));
                request.CertificateExtensions.Add(new X509SubjectKeyIdentifierExtension(request.PublicKey, false));
                var alternativeNames = new SubjectAlternativeNameBuilder();
                alternativeNames.AddDnsName(machineName);
                alternativeNames.AddDnsName("localhost");
                alternativeNames.AddIpAddress(IPAddress.Loopback);
                try
                {
                    string fqdn = Dns.GetHostEntry(Dns.GetHostName()).HostName;
                    if (!string.IsNullOrWhiteSpace(fqdn) && !string.Equals(fqdn, machineName, StringComparison.OrdinalIgnoreCase))
                        alternativeNames.AddDnsName(fqdn);
                }
                catch { }
                foreach (IPAddress address in addresses) alternativeNames.AddIpAddress(address);
                request.CertificateExtensions.Add(alternativeNames.Build());

                byte[] serial = RandomBytes(16);
                serial[0] &= 0x7f;
                if (serial.All(value => value == 0)) serial[serial.Length - 1] = 1;
                DateTimeOffset notBefore = DateTimeOffset.UtcNow.AddMinutes(-5);
                DateTimeOffset notAfter = DateTimeOffset.UtcNow.AddYears(2);
                using (X509Certificate2 publicOnly = request.Create(root, notBefore, notAfter, serial))
                using (X509Certificate2 generated = publicOnly.CopyWithPrivateKey(key))
                {
                    byte[] pfx = generated.Export(X509ContentType.Pfx, "");
                    try
                    {
                        // Schannel needs a key-store-backed private key to acquire server credentials.
                        // Import without EphemeralKeySet; disposing the certificate removes this temporary user-key-set.
                        return new X509Certificate2(pfx, "", X509KeyStorageFlags.UserKeySet);
                    }
                    finally { Array.Clear(pfx, 0, pfx.Length); }
                }
            }
            finally { key.Dispose(); }
        }

        private static byte[] RandomBytes(int length)
        {
            var bytes = new byte[length];
            using (var generator = RandomNumberGenerator.Create()) generator.GetBytes(bytes);
            return bytes;
        }

        private static string CreateRandomToken()
        {
            byte[] bytes = RandomBytes(32);
            try { return Convert.ToBase64String(bytes).TrimEnd('=').Replace('+', '-').Replace('/', '_'); }
            finally { Array.Clear(bytes, 0, bytes.Length); }
        }

        private static string Sha256Fingerprint(byte[] bytes)
        {
            using (SHA256 sha = SHA256.Create())
                return BitConverter.ToString(sha.ComputeHash(bytes)).Replace('-', ':');
        }

        private static IEnumerable<IPAddress> GetPrivateIpv4Addresses()
        {
            var addresses = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            foreach (NetworkInterface network in NetworkInterface.GetAllNetworkInterfaces())
            {
                if (network.OperationalStatus != OperationalStatus.Up || network.NetworkInterfaceType == NetworkInterfaceType.Loopback) continue;
                IPInterfaceProperties properties;
                try { properties = network.GetIPProperties(); }
                catch { continue; }
                foreach (UnicastIPAddressInformation item in properties.UnicastAddresses)
                {
                    IPAddress address = item.Address;
                    if (address.AddressFamily == AddressFamily.InterNetwork && IsPrivateOrLoopbackAddress(address))
                        addresses.Add(address.ToString());
                }
            }
            return addresses.Select(IPAddress.Parse).OrderBy(address => address.ToString(), StringComparer.OrdinalIgnoreCase).ToArray();
        }

        private static HashSet<string> BuildAllowedHosts(IEnumerable<IPAddress> addresses)
        {
            var hosts = new HashSet<string>(StringComparer.OrdinalIgnoreCase)
            {
                "localhost",
                Environment.MachineName.TrimEnd('.')
            };
            try
            {
                string fqdn = Dns.GetHostEntry(Dns.GetHostName()).HostName;
                if (!string.IsNullOrWhiteSpace(fqdn)) hosts.Add(fqdn.TrimEnd('.'));
            }
            catch { }
            foreach (IPAddress address in addresses) hosts.Add(address.ToString());
            return hosts;
        }

        private static Dictionary<string, StaticAsset> LoadAssets()
        {
            string assetDirectory = Path.Combine(AppDomain.CurrentDomain.BaseDirectory, "Assets");
            return new Dictionary<string, StaticAsset>(StringComparer.Ordinal)
            {
                { "/", ReadAsset(Path.Combine(assetDirectory, "remote-dashboard.html"), "text/html; charset=utf-8") },
                { "/assets/remote-dashboard.css", ReadAsset(Path.Combine(assetDirectory, "remote-dashboard.css"), "text/css; charset=utf-8") },
                { "/assets/remote-dashboard.js", ReadAsset(Path.Combine(assetDirectory, "remote-dashboard.js"), "application/javascript; charset=utf-8") }
            };
        }

        private static StaticAsset ReadAsset(string path, string contentType)
        {
            if (!File.Exists(path)) throw new FileNotFoundException("Remote dashboard web asset is missing from the application package.", path);
            return new StaticAsset { ContentType = contentType, Bytes = File.ReadAllBytes(path) };
        }

        private static class DataRows
        {
            internal static IEnumerable<DataRow> Sorted(DataTable table) => table.DefaultView.Cast<DataRowView>().Select(view => view.Row);
            internal static string Text(DataRow row, string column) => row[column] == DBNull.Value
                ? "" : Convert.ToString(row[column], CultureInfo.InvariantCulture) ?? "";
            internal static decimal Decimal(DataRow row, string column) => row[column] == DBNull.Value
                ? 0m : Convert.ToDecimal(row[column], CultureInfo.InvariantCulture);
            internal static long Long(DataRow row, string column) => row[column] == DBNull.Value
                ? 0L : Convert.ToInt64(row[column], CultureInfo.InvariantCulture);
        }

        [DataContract]
        private sealed class LoginRequest
        {
            [DataMember(Name = "username")] public string Username { get; set; }
            [DataMember(Name = "password")] public string Password { get; set; }
        }

        [DataContract]
        private sealed class ApiMessage
        {
            [DataMember(Name = "message")] public string Message { get; set; }
        }

        [DataContract]
        private sealed class SessionResponse
        {
            [DataMember(Name = "displayName")] public string DisplayName { get; set; }
        }

        [DataContract]
        private sealed class RemoteDashboardPayload
        {
            [DataMember(Name = "currency")] public string Currency { get; set; }
            [DataMember(Name = "currencyUnits")] public List<string> CurrencyUnits { get; set; }
            [DataMember(Name = "refreshedAt")] public string RefreshedAt { get; set; }
            [DataMember(Name = "purchases")] public decimal Purchases { get; set; }
            [DataMember(Name = "miscPurchases")] public decimal MiscPurchases { get; set; }
            [DataMember(Name = "sales")] public decimal Sales { get; set; }
            [DataMember(Name = "paid")] public decimal Paid { get; set; }
            [DataMember(Name = "received")] public decimal Received { get; set; }
            [DataMember(Name = "receivables")] public decimal Receivables { get; set; }
            [DataMember(Name = "payables")] public decimal Payables { get; set; }
            [DataMember(Name = "grossPurchased")] public decimal GrossPurchased { get; set; }
            [DataMember(Name = "weightBeforeLossPurchased")] public decimal WeightBeforeLossPurchased { get; set; }
            [DataMember(Name = "lossPurchased")] public decimal LossPurchased { get; set; }
            [DataMember(Name = "netPurchased")] public decimal NetPurchased { get; set; }
            [DataMember(Name = "grossSold")] public decimal GrossSold { get; set; }
            [DataMember(Name = "weightBeforeLossSold")] public decimal WeightBeforeLossSold { get; set; }
            [DataMember(Name = "lossSold")] public decimal LossSold { get; set; }
            [DataMember(Name = "netSold")] public decimal NetSold { get; set; }
            [DataMember(Name = "baskets")] public long Baskets { get; set; }
            [DataMember(Name = "draftCount")] public int DraftCount { get; set; }
            [DataMember(Name = "unknownCount")] public int UnknownCount { get; set; }
            [DataMember(Name = "legacyCount")] public int LegacyCount { get; set; }
            [DataMember(Name = "listsTruncated")] public bool ListsTruncated { get; set; }
            [DataMember(Name = "recent")] public List<RemoteDashboardRow> Recent { get; set; }
            [DataMember(Name = "drafts")] public List<RemoteDashboardRow> Drafts { get; set; }
            [DataMember(Name = "pending")] public List<RemotePendingRow> Pending { get; set; }
            [DataMember(Name = "products")] public List<RemoteProductRow> Products { get; set; }

            private static string ReportValue(string value) => string.IsNullOrWhiteSpace(value)
                ? SalesProductReportBuilder.Unrecorded : value.Trim();

            internal static RemoteDashboardPayload From(DashboardData data, string currency, decimal rialPerDisplayUnit, List<string> currencyUnits)
            {
                Func<decimal, decimal> display = amount => CurrencyDisplayService.FromRial(amount, rialPerDisplayUnit);
                List<RemoteProductRow> products = data.ProductLines
                    .Where(line => line != null && data.IsPurchaseProductLine(line.InvoiceUid))
                    .GroupBy(line => new
                    {
                        ProductType = ReportValue(line.ProductTypeName),
                        Grade = ReportValue(line.GradeSnapshot),
                        Packaging = ReportValue(line.PackagingName)
                    })
                    .Select(group =>
                    {
                        string[] names = group.Select(line => ReportValue(line.ProductName)).Distinct(StringComparer.Ordinal)
                            .OrderBy(name => name, StringComparer.CurrentCulture).ToArray();
                        return new RemoteProductRow
                        {
                            ProductType = group.Key.ProductType,
                            ProductName = names.Length > 5
                                ? string.Join("، ", names.Take(5)) + "، … (" + names.Length.ToString(CultureInfo.InvariantCulture) + " نام)"
                                : string.Join("، ", names),
                            Grade = group.Key.Grade,
                            Packaging = group.Key.Packaging,
                            Baskets = group.Sum(line => (long)line.BasketCount),
                            GrossKg = group.Sum(line => line.GrossWeightKg),
                            WeightBeforeLossKg = group.Sum(line => line.WeightBeforeLossKg),
                            LossKg = group.Sum(line => line.LossWeightKg),
                            NetKg = group.Sum(line => line.NetWeightKg)
                        };
                    })
                    .OrderByDescending(row => row.NetKg)
                    .ThenBy(row => row.ProductType, StringComparer.CurrentCulture)
                    .ThenBy(row => row.Grade, StringComparer.CurrentCulture)
                    .ThenBy(row => row.Packaging, StringComparer.CurrentCulture)
                    .ToList();

                return new RemoteDashboardPayload
                {
                    Currency = currency,
                    CurrencyUnits = currencyUnits ?? new List<string> { currency },
                    RefreshedAt = Core.PersianText.Digits(DateTime.Now.ToString("yyyy/MM/dd HH:mm", CultureInfo.InvariantCulture)),
                    Purchases = display(data.Purchases),
                    MiscPurchases = display(data.MiscPurchases),
                    Sales = display(data.Sales),
                    Paid = display(data.Paid),
                    Received = display(data.Received),
                    Receivables = display(data.Receivables),
                    Payables = display(data.Payables),
                    GrossPurchased = data.GrossPurchased,
                    WeightBeforeLossPurchased = data.WeightBeforeLossPurchased,
                    LossPurchased = data.PurchasedLoss,
                    NetPurchased = data.NetPurchased,
                    GrossSold = data.GrossSold,
                    WeightBeforeLossSold = data.WeightBeforeLossSold,
                    LossSold = data.SoldLoss,
                    NetSold = data.NetSold,
                    Baskets = data.Baskets,
                    DraftCount = data.DraftCount,
                    UnknownCount = data.UnknownCount,
                    LegacyCount = data.LegacyCount,
                    ListsTruncated = data.Recent.Rows.Count > 12 || data.Drafts.Rows.Count > 100 || data.Pending.Rows.Count > 100 || products.Count > 100,
                    Recent = DataRows.Sorted(data.Recent).Take(12).Select(row => new RemoteDashboardRow
                    {
                        Number = DataRows.Text(row, "شماره"), Date = DataRows.Text(row, "تاریخ"),
                        Kind = DataRows.Text(row, "نوع"), Party = DataRows.Text(row, "طرف حساب"),
                        Status = DataRows.Text(row, "وضعیت"), Amount = display(DataRows.Decimal(row, "مبلغ")), Balance = display(DataRows.Decimal(row, "مانده"))
                    }).ToList(),
                    Drafts = DataRows.Sorted(data.Drafts).Take(100).Select(row => new RemoteDashboardRow
                    {
                        Number = DataRows.Text(row, "شماره"), Date = DataRows.Text(row, "تاریخ"),
                        Kind = DataRows.Text(row, "نوع"), Party = DataRows.Text(row, "طرف حساب"),
                        Status = DataRows.Text(row, "وضعیت"), Amount = display(DataRows.Decimal(row, "مبلغ")), Balance = display(DataRows.Decimal(row, "مانده"))
                    }).ToList(),
                    Pending = DataRows.Sorted(data.Pending).Take(100).Select(row => new RemotePendingRow
                    {
                        Number = DataRows.Text(row, "شماره"), Party = DataRows.Text(row, "طرف حساب"),
                        Method = DataRows.Text(row, "روش"), Reference = DataRows.Text(row, "شماره چک"),
                        DueDate = DataRows.Text(row, "تاریخ / سررسید"), Amount = display(DataRows.Decimal(row, "مبلغ"))
                    }).ToList(),
                    Products = products.Take(100).ToList()
                };
            }
        }

        [DataContract]
        private sealed class RemoteDashboardRow
        {
            [DataMember(Name = "number")] public string Number { get; set; }
            [DataMember(Name = "date")] public string Date { get; set; }
            [DataMember(Name = "kind")] public string Kind { get; set; }
            [DataMember(Name = "party")] public string Party { get; set; }
            [DataMember(Name = "status")] public string Status { get; set; }
            [DataMember(Name = "amount")] public decimal Amount { get; set; }
            [DataMember(Name = "balance")] public decimal Balance { get; set; }
        }

        [DataContract]
        private sealed class RemotePendingRow
        {
            [DataMember(Name = "number")] public string Number { get; set; }
            [DataMember(Name = "party")] public string Party { get; set; }
            [DataMember(Name = "method")] public string Method { get; set; }
            [DataMember(Name = "reference")] public string Reference { get; set; }
            [DataMember(Name = "dueDate")] public string DueDate { get; set; }
            [DataMember(Name = "amount")] public decimal Amount { get; set; }
        }

        [DataContract]
        private sealed class RemoteProductRow
        {
            [DataMember(Name = "productType")] public string ProductType { get; set; }
            [DataMember(Name = "productName")] public string ProductName { get; set; }
            [DataMember(Name = "grade")] public string Grade { get; set; }
            [DataMember(Name = "packaging")] public string Packaging { get; set; }
            [DataMember(Name = "baskets")] public long Baskets { get; set; }
            [DataMember(Name = "grossKg")] public decimal GrossKg { get; set; }
            [DataMember(Name = "weightBeforeLossKg")] public decimal WeightBeforeLossKg { get; set; }
            [DataMember(Name = "lossKg")] public decimal LossKg { get; set; }
            [DataMember(Name = "netKg")] public decimal NetKg { get; set; }
        }

        private sealed class HttpRequest
        {
            internal string Method, Target, HostHeader;
            internal Dictionary<string, string> Headers;
            internal byte[] Body;
        }

        private sealed class RemoteSession
        {
            internal string UserId, Username, DisplayName;
            internal DateTime CreatedUtc, LastActivityUtc;
        }

        private sealed class LoginAttempt
        {
            internal DateTime WindowStartedUtc, BlockedUntilUtc;
            internal int Failures;
        }

        private sealed class StaticAsset
        {
            internal string ContentType;
            internal byte[] Bytes;
        }

        private sealed class RequestTooLargeException : Exception { }
    }
}
