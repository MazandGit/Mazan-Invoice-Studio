# راهنمای توسعهٔ MindMazan

این فایل راهنمای توسعه‌دهندگان پوشهٔ برنامه است؛ راهنمای کاربر و نصب در [README ریشه](../../README.md)، [راهنمای کاربر](../../docs/V300_USER_GUIDE_FA.md) و [راهنمای نصب و انتشار](../../docs/INSTALLATION_AND_RELEASE_FA.md) قرار دارند.

## نسخه و معماری

- نسخهٔ هدف توسعه `3.0.0` است و فقط در `../../version.props` تعریف می‌شود؛ فایل اجرایی یا برچسب نسخه به‌تنهایی به معنی انتشار نیست.
- رابط اصلی: WPF، C# 8، `net48`، x64.
- محاسبات و قواعد مشترک: `MazandashtInvoiceStudio.Core` با هدف `netstandard2.0`.
- ماشین‌حساب: WPF/`net48` مستقل در `../MazandashtCalculator`؛ پروژهٔ اصلی آن را در خروجی کنار برنامه کپی می‌کند. تاریخچه و فرمول‌های ماندگار آن در sidecar کاربرمحور `CalculatorData.db` و پشتیبان‌های جدا ذخیره می‌شوند، نه در `invoices.db`؛ متغیرها فقط در حافظهٔ نشست جاری‌اند.
- ذخیره‌سازی: SQLite از طریق `System.Data.SQLite.Core`؛ آرشیو XLSX از طریق ClosedXML.
- آزمون‌های Core و Import روی `net8.0` اجرا می‌شوند.
- schema جاری در کد `27` است (`Database.CurrentSchemaVersion` ← `InvoiceLineEventDateUpgrade.Version`). `SalesProductReportUpgrade` نسخهٔ migration `19` است، نه schema فعلی؛ زنجیرهٔ بعدی v22 تا v27 در [فرهنگ داده و تنظیمات](../../docs/DATA_AND_SETTINGS_FA.md) مستند شده است. migrationهای افزایشی باید کنترل نسخه، پشتیبان، حفظ داده و رفتار retry/rollback روشن داشته باشند؛ Grade تاریخیِ ناموجود حدس زده نمی‌شود.

## قراردادهای غیرقابل‌تغییر

1. **SQLite مرجع اصلی است؛ Excel آرشیو ثانویه است.** بازسازی Excel از SQLite انجام می‌شود و Excel جایگزین backup کامل نیست.
2. **Restore ادغام نیست.** Restore پایگاه فعال را با یک backup انتخاب‌شده جایگزین می‌کند و ابتدا کپی ایمنی می‌سازد. برای واردکردن فایل‌های کاری فقط از مسیرهای صریح واردسازی و preview استفاده کنید.
3. هرگونه backup/restore، مهاجرت، ورود فایل، تغییر حساب یا نوشتن روی داده باید فقط با مسیر آزمایشی جدا انجام و با fixture ساختگی آزموده شود؛ دادهٔ عملیاتی کاربر هرگز fixture نیست.
4. مبالغ و وزن با `decimal`/نمایش invariant نگهداری شوند؛ از `double` برای حساب مالی و وزن استفاده نکنید. واحد پول، سیاست گردکردن و Snapshot سندهای موجود را بی‌طرح مهاجرت تغییر ندهید.
5. ورود گروهی باید بازبینی‌پذیر باشد؛ مقدارهای مبهم را حدس نزنید، ستون‌های اضافی/مقادیر خام را بی‌دلیل دور نریزید و تعارض را بی‌تأیید بازنویسی نکنید.
6. UI قابل‌مشاهده برای کاربر فارسی و راست‌به‌چپ است؛ مسیر صفحه‌کلید، فوکوس، اعتبارسنجی و دسترس‌پذیری را با تغییر بصری حفظ کنید.

## پیش‌نیازهای ساخت روی Windows

- .NET SDK 8 (طبق `../../global.json`)؛
- .NET Framework 4.8 Developer Pack/Reference Assemblies؛
- Inno Setup 6.7.1 برای بسته‌بندی Setup؛
- PowerShell برای اسکریپت انتشار.

ساخت کامل و آزمون/بسته‌بندی:

```powershell
.\scripts\build-release.ps1
```

ساخت و آزمون‌های جداگانه از ریشهٔ مخزن:

```powershell
dotnet build .\src\MazandashtInvoiceStudio\MazandashtInvoiceStudio.sln -c Release
dotnet test .\tests\MazandashtInvoiceStudio.Core.Tests\MazandashtInvoiceStudio.Core.Tests.csproj -c Release
dotnet test .\tests\MazandashtInvoiceStudio.Import.Tests\MazandashtInvoiceStudio.Import.Tests.csproj -c Release
```

## Smoke test محلی و مسیر دادهٔ ایزوله

آزمون برنامه پایگاه‌داده و آرشیو می‌سازد/تغییر می‌دهد؛ مسیر موقت مستقل را صریحاً تعیین کنید:

```powershell
$env:MAZAN_INVOICE_DATA_DIR = Join-Path $env:TEMP ("MindMazan-Smoke-" + [guid]::NewGuid().ToString("N"))
& .\src\MazandashtInvoiceStudio\bin\Release\net48\MazandashtInvoiceStudio.exe --self-test
```

Self-test برنامه مسیر پیش‌فرض `%LOCALAPPDATA%\Mazandasht\InvoiceStudio` را به‌عنوان مسیر آزمون نمی‌پذیرد و در صورت نیاز به پوشهٔ موقت جدا هدایت می‌شود؛ بااین‌حال در اجرای دستی متغیر بالا را صریح تعیین کنید. `--self-test` ماشین‌حساب محاسبات، sidecar SQLite، مهاجرت، backup/restore و قرارداد handoff را با داده‌های موقت و ساختگی می‌آزماید؛ به پایگاه عملیاتی دست نمی‌زند:

```powershell
& .\src\MazandashtInvoiceStudio\bin\Release\net48\MazandashtCalculator.exe --self-test
```

برای این فرمان‌ها از فایل واقعی کاربر، Backup واقعی یا Excel عملیاتی استفاده نکنید. فایل‌های ساخته‌شدهٔ self-test ساختگی‌اند و باید در خارج از دادهٔ عملیاتی باقی بمانند.

## نقشهٔ پوشه‌ها

| مسیر | مسئولیت |
|---|---|
| `MainWindow*.cs`, `MainWindow.xaml` | ناوبری، میزکار و گردش‌های رابط |
| `Services/` | SQLite، مهاجرت، واردسازی، آرشیو، backup و منطق دامنهٔ سرویس‌ها |
| `Models/` | مدل‌های داده و Snapshotهای عملیاتی |
| `Views/` | پنجره‌ها و نماهای مستقل/درون‌میزکار |
| `../MazandashtInvoiceStudio.Core/` | محاسبات و قراردادهای مستقل از WPF |
| `../MazandashtCalculator/` | ماشین‌حساب فرمول‌محور مستقل |
| `../../tests/` | آزمون‌های Core و واردسازی |
| `../../scripts/build-release.ps1` | build، آزمون‌ها، smoke، بسته‌بندی و provenance محلی |
| `../../.github/workflows/windows-build.yml` | اعتبارسنجی Windows CI و artifactها |

## انتشار و ادعای آزمون

پیش از انتشار، diff کامل را بازبینی و Workflow ویندوز را برای همان SHA نهایی اجرا کنید. نسخه، installer، gallery و `build-provenance.json` باید به همان commit متصل باشند. موفقیت یک SHA قدیمی، خروجی build محلی یا بررسی ساختاری به‌تنهایی تأیید release نیست؛ نصب روی دستگاه مالک، UAT مالی و چاپگر فیزیکی جداگانه‌اند. چک‌لیست کامل در [`RELEASE_CHECKLIST_FA.md`](RELEASE_CHECKLIST_FA.md) نگهداری می‌شود.
