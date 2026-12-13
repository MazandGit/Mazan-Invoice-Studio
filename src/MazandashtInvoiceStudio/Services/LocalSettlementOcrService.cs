using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Text.RegularExpressions;
using MazandashtInvoiceStudio.Core;

namespace MazandashtInvoiceStudio.Services
{
    public sealed class LocalSettlementOcrResult
    {
        public string RecognizedText { get; internal set; }
        public string EnginePath { get; internal set; }
        public string Languages { get; internal set; }
        public IReadOnlyList<SettlementOcrProposal> Proposals { get; internal set; }
    }

    /// <summary>
    /// Runs an already-installed Tesseract executable against a temporary local copy of the
    /// selected image. No HTTP, cloud OCR, telemetry, or remote file transfer is used.
    /// </summary>
    public static class LocalSettlementOcrService
    {
        private static readonly Regex LanguageName = new Regex(@"^[A-Za-z0-9_]+$", RegexOptions.Compiled | RegexOptions.CultureInvariant);

        public static LocalSettlementOcrResult Recognize(byte[] imageData, string originalFileName)
        {
            EvidenceAttachmentService.ValidateImage(originalFileName, imageData);
            string engine = FindTesseract();
            if (engine == null)
                throw new InvalidOperationException("موتور OCR محلی پیدا نشد. برای استخراج خودکار، Tesseract OCR را همراه دادهٔ زبان فارسی (fas) یا عربی نصب کنید؛ تصویر از این رایانه خارج نمی‌شود. ورود دستی همچنان در دسترس است.");

            List<string> installedLanguages = ListLanguages(engine);
            string languages = SelectLanguages(installedLanguages);
            if (string.IsNullOrWhiteSpace(languages))
                throw new InvalidOperationException("Tesseract نصب است، اما هیچ دادهٔ زبان قابل استفاده پیدا نشد. دادهٔ fas، ara یا eng را به‌صورت محلی نصب کنید؛ ورود دستی همچنان در دسترس است.");

            string extension = Path.GetExtension(Path.GetFileName(originalFileName ?? "")).ToLowerInvariant();
            if (extension.Length == 0) extension = ".img";
            string temporaryImage = Path.Combine(Path.GetTempPath(), "Mazan-Local-OCR-" + Guid.NewGuid().ToString("N") + extension);
            try
            {
                File.WriteAllBytes(temporaryImage, imageData);
                var start = new ProcessStartInfo
                {
                    FileName = engine,
                    Arguments = Quote(temporaryImage) + " stdout --oem 1 --psm 6 -l " + Quote(languages),
                    WorkingDirectory = Path.GetDirectoryName(engine),
                    UseShellExecute = false,
                    CreateNoWindow = true,
                    RedirectStandardOutput = true,
                    RedirectStandardError = true
                };
                string output;
                string error;
                using (var process = new Process { StartInfo = start })
                {
                    if (!process.Start()) throw new InvalidOperationException("اجرای Tesseract محلی انجام نشد.");
                    var outputTask = process.StandardOutput.ReadToEndAsync();
                    var errorTask = process.StandardError.ReadToEndAsync();
                    if (!process.WaitForExit(90000))
                    {
                        try { process.Kill(); } catch { }
                        throw new TimeoutException("تشخیص تصویر بیش از ۹۰ ثانیه طول کشید و برای حفظ پاسخ‌گویی متوقف شد.");
                    }
                    output = outputTask.GetAwaiter().GetResult();
                    error = errorTask.GetAwaiter().GetResult();
                    if (process.ExitCode != 0)
                        throw new InvalidOperationException("OCR محلی کامل نشد: " + TrimError(error));
                }

                return new LocalSettlementOcrResult
                {
                    RecognizedText = (output ?? "").Trim(),
                    EnginePath = engine,
                    Languages = languages,
                    Proposals = SettlementOcrTextParser.Parse(output)
                };
            }
            finally
            {
                try { if (File.Exists(temporaryImage)) File.Delete(temporaryImage); }
                catch { }
            }
        }

        private static string FindTesseract()
        {
            var candidates = new List<string>
            {
                Path.Combine(AppDomain.CurrentDomain.BaseDirectory, "tesseract.exe")
            };
            string programFiles = Environment.GetFolderPath(Environment.SpecialFolder.ProgramFiles);
            string programFilesX86 = Environment.GetFolderPath(Environment.SpecialFolder.ProgramFilesX86);
            if (!string.IsNullOrWhiteSpace(programFiles)) candidates.Add(Path.Combine(programFiles, "Tesseract-OCR", "tesseract.exe"));
            if (!string.IsNullOrWhiteSpace(programFilesX86)) candidates.Add(Path.Combine(programFilesX86, "Tesseract-OCR", "tesseract.exe"));
            string localPrograms = Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData);
            if (!string.IsNullOrWhiteSpace(localPrograms)) candidates.Add(Path.Combine(localPrograms, "Programs", "Tesseract-OCR", "tesseract.exe"));
            string path = Environment.GetEnvironmentVariable("PATH") ?? "";
            foreach (string directory in path.Split(Path.PathSeparator).Where(value => !string.IsNullOrWhiteSpace(value)))
                candidates.Add(Path.Combine(directory.Trim().Trim('"'), "tesseract.exe"));
            return candidates.FirstOrDefault(File.Exists);
        }

        private static List<string> ListLanguages(string engine)
        {
            var start = new ProcessStartInfo
            {
                FileName = engine,
                Arguments = "--list-langs",
                WorkingDirectory = Path.GetDirectoryName(engine),
                UseShellExecute = false,
                CreateNoWindow = true,
                RedirectStandardOutput = true,
                RedirectStandardError = true
            };
            using (var process = new Process { StartInfo = start })
            {
                if (!process.Start()) return new List<string>();
                var outputTask = process.StandardOutput.ReadToEndAsync();
                var errorTask = process.StandardError.ReadToEndAsync();
                if (!process.WaitForExit(15000))
                {
                    try { process.Kill(); } catch { }
                    return new List<string>();
                }
                string text = (outputTask.GetAwaiter().GetResult() ?? "") + Environment.NewLine +
                    (errorTask.GetAwaiter().GetResult() ?? "");
                return text.Split(new[] { '\r', '\n' }, StringSplitOptions.RemoveEmptyEntries)
                    .Select(value => value.Trim())
                    .Where(value => LanguageName.IsMatch(value))
                    .Distinct(StringComparer.OrdinalIgnoreCase)
                    .ToList();
            }
        }

        private static string SelectLanguages(IEnumerable<string> available)
        {
            var names = new HashSet<string>(available ?? Enumerable.Empty<string>(), StringComparer.OrdinalIgnoreCase);
            string[] preferred = { "fas", "ara", "eng" };
            return string.Join("+", preferred.Where(names.Contains));
        }

        private static string Quote(string value) => "\"" + (value ?? "").Replace("\"", "\\\"") + "\"";

        private static string TrimError(string error)
        {
            string value = (error ?? "").Trim();
            if (value.Length > 600) value = value.Substring(0, 600);
            return value.Length == 0 ? "موتور OCR محلی پیام خطا برنگرداند." : value;
        }
    }
}
