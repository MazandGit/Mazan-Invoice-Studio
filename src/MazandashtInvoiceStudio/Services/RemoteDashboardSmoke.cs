using System;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Net;
using System.Net.Security;
using System.Net.Sockets;
using System.Security.Authentication;
using System.Security.Cryptography.X509Certificates;
using System.Text;
using System.Text.RegularExpressions;
using System.Threading;
using MazandashtInvoiceStudio.Models;

namespace MazandashtInvoiceStudio.Services
{
    internal static class RemoteDashboardSmoke
    {
        internal static void Run()
        {
            if (RemoteDashboardHost.IsPrivateOrLoopbackAddress(IPAddress.Parse("10.8.0.3")) == false ||
                !RemoteDashboardHost.IsPrivateOrLoopbackAddress(IPAddress.Parse("192.168.10.8")) ||
                !RemoteDashboardHost.IsPrivateOrLoopbackAddress(IPAddress.Parse("172.20.0.4")) ||
                !RemoteDashboardHost.IsPrivateOrLoopbackAddress(IPAddress.Parse("100.100.100.9")) ||
                RemoteDashboardHost.IsPrivateOrLoopbackAddress(IPAddress.Parse("8.8.8.8")) ||
                RemoteDashboardHost.IsPrivateOrLoopbackAddress(IPAddress.IPv6Loopback))
                throw new InvalidOperationException("Remote-dashboard network policy did not limit access to private IPv4 peers.");

            string originalDirectory = Environment.GetEnvironmentVariable("MAZAN_INVOICE_DATA_DIR");
            string originalSkipCatalog = Environment.GetEnvironmentVariable("MAZAN_INVOICE_SKIP_DEFAULT_CATALOG");
            AuthenticatedUserSession originalSession = UserSecurityService.CurrentSession;
            string fixture = Path.Combine(Path.GetTempPath(), "Mazan-Remote-Dashboard-Smoke-" + Guid.NewGuid().ToString("N"));
            Directory.CreateDirectory(fixture);
            RemoteDashboardHost host = null;
            try
            {
                Environment.SetEnvironmentVariable("MAZAN_INVOICE_DATA_DIR", fixture);
                Environment.SetEnvironmentVariable("MAZAN_INVOICE_SKIP_DEFAULT_CATALOG", "1");
                Database.Initialize();
                UserSecurityService.Initialize();
                const string username = "majideisapour";
                const string password = "RemoteSmoke123!";
                UserSecurityService.CreateFirstAdministrator(username, UserSecurityService.DeveloperAdministratorDisplayName, password);
                AuthenticatedUserSession desktopSessionBeforeRemoteLogin = UserSecurityService.CurrentSession;

                var invoice = new Invoice { InvoiceNumber = "REMOTE-SMOKE-001", CustomerName = "REMOTE-SMOKE-PARTY", Status = "صادرشده" };
                invoice.Options.Kind = "sale";
                invoice.Options.Currency = "تومان";
                invoice.ManualNetAmount = 1800m;
                invoice.Lines.Add(new InvoiceLine
                {
                    ProductName = "REMOTE-SMOKE-SALE-PRODUCT", BasketName = "REMOTE-SMOKE-PACK",
                    BasketCount = 2, GrossWeight = 3m, TarePerBasket = 0.5m, LossPercent = 10m, Price = 1000m
                });
                Database.SaveInvoice(invoice);
                var purchase = new Invoice { InvoiceNumber = "REMOTE-SMOKE-BUY", CustomerName = "REMOTE-SMOKE-SUPPLIER", Status = "صادرشده" };
                purchase.Options.Kind = "purchase";
                purchase.Options.Currency = "تومان";
                purchase.Lines.Add(new InvoiceLine
                {
                    ProductName = "REMOTE-SMOKE-PRODUCT-A", CargoNameSnapshot = "REMOTE-SMOKE-CITRUS",
                    GradeSnapshot = "REMOTE-SMOKE-GRADE-A", BasketName = "REMOTE-SMOKE-PACK-A",
                    BasketCount = 2, GrossWeight = 4m, TarePerBasket = 0.5m, LossPercent = 10m, Price = 800m
                });
                purchase.Lines.Add(new InvoiceLine
                {
                    ProductName = "REMOTE-SMOKE-PRODUCT-B", CargoNameSnapshot = "REMOTE-SMOKE-CITRUS",
                    GradeSnapshot = "REMOTE-SMOKE-GRADE-B", BasketName = "REMOTE-SMOKE-PACK-B",
                    BasketCount = 3, GrossWeight = 6m, TarePerBasket = 0.5m, LossPercent = 10m, Price = 700m
                });
                purchase.Lines.Add(new InvoiceLine
                {
                    ProductName = "REMOTE-SMOKE-ROOT-PRODUCT", CargoNameSnapshot = "REMOTE-SMOKE-ROOT",
                    GradeSnapshot = "REMOTE-SMOKE-GRADE-A", BasketName = "REMOTE-SMOKE-PACK-A",
                    BasketCount = 1, GrossWeight = 2m, TarePerBasket = 0.5m, LossPercent = 10m, Price = 600m
                });
                purchase.Payments.Add(new Payment { Method = "Legacy fixture", Amount = 123m, ConfirmationState = "legacy" });
                Database.SaveInvoice(purchase);

                int port = FindAvailablePort();
                host = new RemoteDashboardHost(port);
                using (X509Certificate2 publicRoot = new X509Certificate2(host.ExportTrustCertificate()))
                    if (publicRoot.HasPrivateKey || !publicRoot.Extensions.OfType<X509BasicConstraintsExtension>().Any(extension => extension.CertificateAuthority))
                        throw new InvalidOperationException("Remote-dashboard trust export included private key material or was not a public CA certificate.");

                string page;
                try
                {
                    page = SendRequest(port, host.ServerCertificateThumbprint,
                        "GET / HTTP/1.1\r\nHost: localhost:" + port.ToString(CultureInfo.InvariantCulture) + "\r\nConnection: close\r\n\r\n");
                }
                catch (Exception ex)
                {
                    throw new InvalidOperationException("The first remote-dashboard TLS smoke request failed. Server diagnostic: " +
                        (host.LastClientDiagnostic ?? "none"), ex);
                }
                if (!page.StartsWith("HTTP/1.1 200", StringComparison.Ordinal) || !page.Contains("داشبورد امن و فقط‌خواندنی") ||
                    !page.Contains("تفکیک نوع محصول، گرید و بسته‌بندی") || !page.Contains("لزوماً پیوند باسکول تأییدشده ندارد") ||
                    !page.Contains("id=\"toolbar-toggle\"") || !page.Contains("aria-controls=\"toolbar-controls\"") ||
                    !page.Contains("id=\"toolbar-controls\" class=\"toolbar-controls\" hidden") ||
                    !page.Contains("Cache-Control: no-store") || !page.Contains("Content-Security-Policy: default-src 'none'"))
                    throw new InvalidOperationException("The HTTPS remote-dashboard landing page, responsive toolbar controls or browser-security headers did not load as expected.");
                string script = SendRequest(port, host.ServerCertificateThumbprint,
                    "GET /assets/remote-dashboard.js HTTP/1.1\r\nHost: localhost:" + port.ToString(CultureInfo.InvariantCulture) + "\r\nConnection: close\r\n\r\n");
                if (!script.StartsWith("HTTP/1.1 200", StringComparison.Ordinal) || !script.Contains("async function loadDashboard") ||
                    !script.Contains("پرداخت منظورشده در مانده") || !script.Contains("مدرک مبدأ") ||
                    !script.Contains("weightBeforeLossKg") || !script.Contains("productType") || !script.Contains("grade") ||
                    !script.Contains("window.matchMedia(\"(max-width: 720px)\")") ||
                    !script.Contains("toolbarToggle.addEventListener(\"click\"") || !script.Contains("setToolbarExpanded(!mobileToolbarQuery || !mobileToolbarQuery.matches)"))
                    throw new InvalidOperationException("The remote-dashboard script is missing its payment-evidence warning, product fields or mobile toolbar toggle behavior.");
                string stylesheet = SendRequest(port, host.ServerCertificateThumbprint,
                    "GET /assets/remote-dashboard.css HTTP/1.1\r\nHost: localhost:" + port.ToString(CultureInfo.InvariantCulture) + "\r\nConnection: close\r\n\r\n");
                if (!stylesheet.StartsWith("HTTP/1.1 200", StringComparison.Ordinal) || !stylesheet.Contains("@media(max-width:720px)") ||
                    !stylesheet.Contains(".toolbar-toggle{display:flex}") || !stylesheet.Contains(".toolbar-controls:not([hidden]){display:flex;flex-direction:column"))
                    throw new InvalidOperationException("The remote-dashboard stylesheet did not enable a stacked, expandable toolbar on mobile widths.");

                string denied = SendRequest(port, host.ServerCertificateThumbprint,
                    "GET /api/dashboard?currency=%D8%AA%D9%88%D9%85%D8%A7%D9%86&period=all HTTP/1.1\r\nHost: localhost:" + port.ToString(CultureInfo.InvariantCulture) + "\r\nConnection: close\r\n\r\n");
                if (!denied.StartsWith("HTTP/1.1 401", StringComparison.Ordinal))
                    throw new InvalidOperationException("An unauthenticated remote-dashboard request was not rejected.");

                string wrongHost = SendRequest(port, host.ServerCertificateThumbprint,
                    "GET / HTTP/1.1\r\nHost: public.example:" + port.ToString(CultureInfo.InvariantCulture) + "\r\nConnection: close\r\n\r\n");
                if (!wrongHost.StartsWith("HTTP/1.1 421", StringComparison.Ordinal))
                    throw new InvalidOperationException("Remote-dashboard host-header validation accepted an unrelated host.");

                string json = "{\"username\":\"" + username + "\",\"password\":\"" + password + "\"}";
                byte[] body = Encoding.UTF8.GetBytes(json);
                string wrongOrigin = SendRequest(port, host.ServerCertificateThumbprint,
                    "POST /api/login HTTP/1.1\r\nHost: localhost:" + port.ToString(CultureInfo.InvariantCulture) +
                    "\r\nOrigin: https://untrusted.example:" + port.ToString(CultureInfo.InvariantCulture) +
                    "\r\nContent-Type: application/json\r\nContent-Length: " + body.Length.ToString(CultureInfo.InvariantCulture) +
                    "\r\nConnection: close\r\n\r\n" + json);
                if (!wrongOrigin.StartsWith("HTTP/1.1 403", StringComparison.Ordinal))
                    throw new InvalidOperationException("Remote-dashboard login accepted a cross-origin request.");

                string login = SendRequest(port, host.ServerCertificateThumbprint,
                    "POST /api/login HTTP/1.1\r\nHost: localhost:" + port.ToString(CultureInfo.InvariantCulture) +
                    "\r\nOrigin: https://localhost:" + port.ToString(CultureInfo.InvariantCulture) +
                    "\r\nContent-Type: application/json\r\nContent-Length: " + body.Length.ToString(CultureInfo.InvariantCulture) +
                    "\r\nConnection: close\r\n\r\n" + json);
                string setCookie = ReadSetCookie(login);
                string cookie = (setCookie ?? "").Split(';').FirstOrDefault() ?? "";
                if (!login.StartsWith("HTTP/1.1 200", StringComparison.Ordinal) || string.IsNullOrWhiteSpace(cookie) ||
                    setCookie.IndexOf("Secure", StringComparison.OrdinalIgnoreCase) < 0 ||
                    setCookie.IndexOf("HttpOnly", StringComparison.OrdinalIgnoreCase) < 0 ||
                    setCookie.IndexOf("SameSite=Strict", StringComparison.OrdinalIgnoreCase) < 0)
                    throw new InvalidOperationException("Local-account HTTPS login did not issue a secure, HttpOnly session cookie.");
                if (!ReferenceEquals(desktopSessionBeforeRemoteLogin, UserSecurityService.CurrentSession))
                    throw new InvalidOperationException("Remote-dashboard authentication changed the process-wide desktop user session.");
                Array.Clear(body, 0, body.Length);

                string dashboard = SendRequest(port, host.ServerCertificateThumbprint,
                    "GET /api/dashboard?currency=%D8%AA%D9%88%D9%85%D8%A7%D9%86&period=all HTTP/1.1\r\nHost: localhost:" +
                    port.ToString(CultureInfo.InvariantCulture) + "\r\nCookie: " + cookie + "\r\nConnection: close\r\n\r\n");
                int citrusRows = dashboard.Split(new[] { "\"productType\":\"REMOTE-SMOKE-CITRUS\"" }, StringSplitOptions.None).Length - 1;
                if (!dashboard.StartsWith("HTTP/1.1 200", StringComparison.Ordinal) ||
                    !dashboard.Contains("REMOTE-SMOKE-PARTY") || !dashboard.Contains("REMOTE-SMOKE-001") ||
                    !dashboard.Contains("REMOTE-SMOKE-PRODUCT-A") || !dashboard.Contains("REMOTE-SMOKE-PRODUCT-B") ||
                    !dashboard.Contains("REMOTE-SMOKE-GRADE-A") || !dashboard.Contains("REMOTE-SMOKE-GRADE-B") ||
                    !dashboard.Contains("REMOTE-SMOKE-PACK-A") || !dashboard.Contains("REMOTE-SMOKE-PACK-B") ||
                    !dashboard.Contains("REMOTE-SMOKE-ROOT") || citrusRows != 2 ||
                    !dashboard.Contains("\"sales\":") || !HasJsonDecimal(dashboard, "paid", 12.3m) ||
                    !HasJsonDecimal(dashboard, "legacyCount", 1m) ||
                    !HasJsonDecimal(dashboard, "grossPurchased", 12m) ||
                    !HasJsonDecimal(dashboard, "weightBeforeLossPurchased", 9m) ||
                    !HasJsonDecimal(dashboard, "lossPurchased", 0.9m) ||
                    !HasJsonDecimal(dashboard, "netPurchased", 8.1m) ||
                    !HasJsonDecimal(dashboard, "grossSold", 3m) ||
                    !HasJsonDecimal(dashboard, "weightBeforeLossSold", 2m) ||
                    !HasJsonDecimal(dashboard, "lossSold", 0.2m) ||
                    !HasJsonDecimal(dashboard, "netSold", 1.8m))
                    throw new InvalidOperationException("The authenticated dashboard did not preserve separate product/grade/packaging combinations or mark the legacy payment as unverified in its balance summary.");

                string logout = SendRequest(port, host.ServerCertificateThumbprint,
                    "POST /api/logout HTTP/1.1\r\nHost: localhost:" + port.ToString(CultureInfo.InvariantCulture) +
                    "\r\nOrigin: https://localhost:" + port.ToString(CultureInfo.InvariantCulture) +
                    "\r\nContent-Type: application/json\r\nContent-Length: 2\r\nCookie: " + cookie + "\r\nConnection: close\r\n\r\n{}");
                if (!logout.StartsWith("HTTP/1.1 204", StringComparison.Ordinal))
                    throw new InvalidOperationException("Remote-dashboard logout did not complete.");
                string afterLogout = SendRequest(port, host.ServerCertificateThumbprint,
                    "GET /api/dashboard?currency=%D8%AA%D9%88%D9%85%D8%A7%D9%86&period=all HTTP/1.1\r\nHost: localhost:" +
                    port.ToString(CultureInfo.InvariantCulture) + "\r\nCookie: " + cookie + "\r\nConnection: close\r\n\r\n");
                if (!afterLogout.StartsWith("HTTP/1.1 401", StringComparison.Ordinal))
                    throw new InvalidOperationException("A logged-out remote session remained usable.");
            }
            finally
            {
                try { host?.Dispose(); } catch { }
                Environment.SetEnvironmentVariable("MAZAN_INVOICE_DATA_DIR", originalDirectory);
                Environment.SetEnvironmentVariable("MAZAN_INVOICE_SKIP_DEFAULT_CATALOG", originalSkipCatalog);
                try { Database.Initialize(); UserSecurityService.Initialize(); } catch { }
                if (originalSession != null) UserSecurityService.ActivateSession(originalSession);
                else UserSecurityService.ClearSession();
                try { if (Directory.Exists(fixture)) Directory.Delete(fixture, true); } catch { }
            }
        }

        private static bool HasJsonDecimal(string json, string property, decimal expected)
        {
            Match match = Regex.Match(json ?? "", "\\\"" + Regex.Escape(property) + "\\\"\\s*:\\s*(-?\\d+(?:\\.\\d+)?(?:[eE][+-]?\\d+)?)");
            return match.Success && decimal.TryParse(match.Groups[1].Value, NumberStyles.Float,
                CultureInfo.InvariantCulture, out decimal actual) && actual == expected;
        }

        private static int FindAvailablePort()
        {
            for (int port = 54000; port < 55000; port++)
            {
                TcpListener probe = null;
                try
                {
                    probe = new TcpListener(IPAddress.Loopback, port);
                    probe.Start();
                    probe.Stop();
                    return port;
                }
                catch (SocketException) { try { probe?.Stop(); } catch { } }
            }
            throw new InvalidOperationException("No unused private-dashboard smoke-test port was found.");
        }

        private static string SendRequest(int port, string expectedThumbprint, string request)
        {
            using (var client = new TcpClient())
            {
                client.ReceiveTimeout = 10000;
                client.SendTimeout = 10000;
                client.Connect(IPAddress.Loopback, port);
                using (var tls = new SslStream(client.GetStream(), false, (sender, certificate, chain, errors) =>
                {
                    if (certificate == null) return false;
                    using (var presented = new X509Certificate2(certificate))
                        return string.Equals(presented.Thumbprint, expectedThumbprint, StringComparison.OrdinalIgnoreCase);
                }))
                {
                    tls.AuthenticateAsClient("localhost", null, SslProtocols.Tls12, false);
                    byte[] bytes = Encoding.UTF8.GetBytes(request);
                    tls.Write(bytes, 0, bytes.Length);
                    tls.Flush();
                    using (var response = new MemoryStream())
                    {
                        var buffer = new byte[4096];
                        int read;
                        while ((read = tls.Read(buffer, 0, buffer.Length)) > 0) response.Write(buffer, 0, read);
                        return Encoding.UTF8.GetString(response.ToArray());
                    }
                }
            }
        }

        private static string ReadSetCookie(string response)
        {
            string headers = response.Split(new[] { "\r\n\r\n" }, StringSplitOptions.None).FirstOrDefault() ?? "";
            foreach (string line in headers.Split(new[] { "\r\n" }, StringSplitOptions.None))
                if (line.StartsWith("Set-Cookie:", StringComparison.OrdinalIgnoreCase))
                    return line.Substring("Set-Cookie:".Length).Trim();
            return "";
        }
    }
}
