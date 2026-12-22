# نصب، ساخت و انتشار — MindMazan

## وضعیت انتشار

نسخهٔ هدف این شاخه `3.0.0` است و در `version.props` نگهداری می‌شود. در آخرین بررسی مخزن، tag موجود `v1.4.0` بود و برای ۳٫۰٫۰ GitHub Release ثبت نشده بود؛ بنابراین این نسخه را انتشار رسمی ندانید. پیش از اعلام انتشار، وضعیت GitHub و Windows CI را دوباره برای SHA نهایی بررسی کنید.

## پیش‌نیازهای اجرای برنامه

- Windows x64؛
- .NET Framework 4.8 Runtime یا نسخهٔ سازگار جدیدتر؛ بستهٔ Setup نسخهٔ رسمی و امضاشدهٔ آفلاین Runtime را همراه دارد و فقط در صورت نیاز نصب می‌کند؛
- برای نصب در Program Files، تأیید UAC مدیر سیستم؛
- برای چاپ، چاپگر و درایور آن از قبل در Windows نصب شده باشد.

Windows 8.1 برای اجرای نسخهٔ net48 به Windows 8.1 Update ‏(KB2919355) نیاز دارد، اما خود سیستم‌عامل دیگر پشتیبانی امنیتی Microsoft دریافت نمی‌کند؛ آن را محیط توصیه‌شدهٔ استفادهٔ عملیاتی ندانید. بستهٔ Setup پس از Extract بدون اینترنت نصب می‌شود و Runtime آفلاین .NET 4.8 را در صورت نیاز راه‌اندازی می‌کند؛ KB2919355 برای Windows 8.1 همچنان باید جداگانه آماده باشد. دامنهٔ هدف فعلی Windows 10/11 x64 نیز هست، اما نصب، چاپ و سازگاری هر دستگاه باید در همان محیط بررسی شود.

## دریافت و راستی‌آزمایی بسته

فقط Artifact اجرای موفق Windows GitHub Actions را بگیرید که برای **همان commit** ساخته شده است. Artifact نصب‌کننده `MindMazan-Setup-x64` نام دارد. Artifactهای مکمل شامل build، screenshot gallery، smoke evidence و test results هستند.

در بستهٔ نصب انتظار می‌رود این فایل‌ها وجود داشته باشند:

- `MindMazan-Setup-x64-<version>.exe` و فایل هش `.sha256`؛
- `MazanInvoiceStudio-Screenshots-<version>.zip` و فایل هش آن؛
- `INSTALL.bat`، `README_FA.md`، `CHANGELOG_FA.md`، `USER_GUIDE_FA.md` و راهنماهای نسخه‌های پیشین؛
- `build-provenance.json` با commit، شمارهٔ run، نسخه و target ساخت.

PowerShell برای محاسبهٔ هش نصب‌کننده:

```powershell
$setups = @(Get-ChildItem -File -Filter 'MindMazan-Setup-x64-*.exe')
if ($setups.Count -ne 1) { throw 'در پوشه دقیقاً یک نصب‌کننده نگه دارید.' }
$setupPath = $setups[0].FullName
$hashPath = $setupPath + '.sha256'
$expected = ((Get-Content -Raw $hashPath).Trim() -split '\s+')[0]
$actual = (Get-FileHash -Path $setupPath -Algorithm SHA256).Hash
if ($actual -ne $expected) { throw 'SHA-256 نصب‌کننده با فایل هش یکسان نیست.' }
Write-Host "SHA-256 تأیید شد: $($setups[0].Name)"
```

هش محاسبه‌شده باید با مقدار فایل `.sha256` یکی باشد. سپس commit و version داخل `build-provenance.json` را با SHA و نسخهٔ اجرای GitHub Actions تطبیق دهید. اگر هر کنترل شکست خورد یا build برای SHA دیگری است، بسته را اجرا نکنید. فایل هش به‌تنهایی هویت ناشر را ثابت نمی‌کند و نصب‌کننده امضای دیجیتال ندارد.

## نصب یا ارتقا

۱. بستهٔ ZIP را کامل در پوشه‌ای محلی Extract کنید؛ `INSTALL.bat` را از داخل پیش‌نمایش ZIP اجرا نکنید.
۲. پیش از نصب مجدد یا ارتقا، MindMazan را ببندید و یک نسخهٔ مستقل از پوشهٔ کامل داده روی دیسک یا رسانهٔ جدا تهیه کنید.
۳. در پوشهٔ استخراج‌شده `INSTALL.bat` یا EXE نسخه‌دار همان بسته را اجرا کنید. BAT فقط نصب‌کننده را پیدا و اجرا می‌کند؛ فایل اجرایی برنامه نیست.
۴. در صورت نمایش UAC، مسیر نصب و منبع فایل را بازبینی کنید. ممکن است Windows هشدار ناشر ناشناس/SmartScreen نشان دهد.
۵. برنامه را از Start Menu اجرا کنید. در نخستین اجرا مدیر محلی را راه‌اندازی کنید؛ سپس اطلاعات پایه، واحد پول و تنظیمات چاپ را بررسی و با دادهٔ ساختگی گردش کار را آزمایش کنید.

## محل داده و نگهداری

مسیر پیش‌فرض:

```text
%LOCALAPPDATA%\Mazandasht\InvoiceStudio\
```

| فایل/پوشه | نقش |
|---|---|
| `invoices.db` | پایگاه اصلی SQLite؛ شامل رکوردهای عملیاتی و پیوست‌های ذخیره‌شده در پایگاه است. |
| `Backups\` | نسخه‌های ساخته‌شده از برنامه و نسخه‌های ایمنی پیش از برخی عملیات. |
| `InvoiceArchive.xlsx` | آرشیو ثانویهٔ فاکتورها؛ ممکن است با تنظیم `ArchivePath` در محل دیگری باشد. |
| `Diagnostics\` | گزارش‌های خطا و تشخیص؛ پیش از اشتراک‌گذاری، محتوای حساس را بررسی کنید. |

حذف برنامه برای حذف پوشهٔ داده طراحی نشده است، ولی این رفتار جای نسخهٔ پشتیبان مستقل را نمی‌گیرد. اگر مسیر Excel سفارشی خارج از پوشهٔ پیش‌فرض است، آن را نیز جداگانه پشتیبان بگیرید.

### تفاوت Restore، Excel و ادغام

- گزینهٔ Restore یک فایل SQLite را اعتبارسنجی می‌کند و پس از تأیید، آن را **به‌طور کامل جایگزین** پایگاه فعال می‌کند؛ Restore عملیات Merge نیست و داده‌های چند backup را با هم ترکیب نمی‌کند.
- پیش از جایگزینی، برنامه از پایگاه فعال یک نسخهٔ ایمنی `BeforeRestore-*.db` می‌سازد. اگر عملیات موفق شد، برنامه را ببندید و دوباره اجرا کنید؛ سپس چند رکورد کلیدی و نسخهٔ داده را بررسی کنید.
- `InvoiceArchive.xlsx` مرجع اصلی یا backup کامل نیست؛ آرشیو فاکتور است و همهٔ دفترهای مستقل، حساب‌های محلی و پیوست‌های SQLite را شامل نمی‌شود. آرشیو فاکتور از اسناد SQLite بازسازی می‌شود؛ Restore از Excel یا ادغام خودکار تغییرهای Excel در SQLite انجام نمی‌شود.
- برای واردکردن فایل‌های XLSX/CSV از ابزار واردسازی دفتر مربوط استفاده کنید و پیش از commit، نگاشت، پیش‌نمایش، موارد ناقص و تعارض‌ها را بازبینی کنید. واردسازی عمومی/خودکار همهٔ شیت‌ها و همهٔ نوع رکوردها وجود ندارد.

در آزمون یا عیب‌یابی، فقط از مسیر دادهٔ موقت و مستقل استفاده کنید؛ `MAZAN_INVOICE_DATA_DIR` برای این منظور در دسترس است. هیچ فایل واقعی یا پایگاه عملیاتی را به‌عنوان fixture آزمون Restore قرار ندهید.

## ساخت و آزمون محلی

مخزن از .NET SDK 8 استفاده می‌کند (`global.json`)، برنامهٔ WPF روی `net48`/x64 است، Core روی `netstandard2.0` و پروژه‌های تست روی `net8.0` هستند. ساخت بسته به Windows، .NET Framework 4.8 Developer Pack و Inno Setup 6.7.1 نیاز دارد. بسته‌بندی یک‌بار فایل رسمی Runtime را از Microsoft دریافت و امضای Authenticode آن را تأیید می‌کند؛ پس از ساخت، Setup روی دستگاه مقصد به اینترنت نیاز ندارد.

ساخت کامل، آزمون‌ها، smoke و بسته‌بندی:

```powershell
.\scripts\build-release.ps1
```

ساخت برنامه و اجرای جداگانهٔ آزمون‌ها:

```powershell
dotnet build .\src\MazandashtInvoiceStudio\MazandashtInvoiceStudio.sln -c Release
dotnet test .\tests\MazandashtInvoiceStudio.Core.Tests\MazandashtInvoiceStudio.Core.Tests.csproj -c Release
dotnet test .\tests\MazandashtInvoiceStudio.Import.Tests\MazandashtInvoiceStudio.Import.Tests.csproj -c Release
```

Workflow ویندوز build، تست‌های Core و Import، self-test برنامه و ماشین‌حساب، بررسی UI catalog، تولید gallery/provenance، آزمون پاسخ‌گویی idle، ساخت Setup و سناریوهای نصب/حذف/ارتقا را اجرا می‌کند. هر نتیجه فقط برای SHA همان run معتبر است. CI جای نصب روی سیستم مالک، پذیرش محاسبات و دادهٔ واقعی یا چاپ فیزیکی نیست.

## artifactها و مستندات

Artifactهای اصلی Workflow:

- `MazandashtInvoiceStudio-build` — فایل‌های خروجی build؛
- `MindMazan-Setup-x64` — نصب‌کننده و فایل‌های همراه؛
- `MazandashtInvoiceStudio-Screenshots` — راهنمای تصویری و گالری؛
- `MazandashtInvoiceStudio-print-preview` — پیش‌نمایش‌های چاپ برای بررسی؛
- `MazandashtInvoiceStudio-smoke-evidence` و `MazandashtInvoiceStudio-test-results` — شواهد و گزارش‌های آزمون.

تمام تصاویر، نام‌ها، شماره‌ها، وزن‌ها و پرداخت‌های گالری دادهٔ ساختگی آزمون هستند. پیش‌نمایش چاپ تأیید چاپگر واقعی نیست.

برای راهنمای کار روزانه به [راهنمای فارسی ۳٫۰٫۰](V300_USER_GUIDE_FA.md)، برای مسیر داده به [فرهنگ داده و تنظیمات](DATA_AND_SETTINGS_FA.md)، و برای پذیرش نهایی به [`src/MazandashtInvoiceStudio/RELEASE_CHECKLIST_FA.md`](../src/MazandashtInvoiceStudio/RELEASE_CHECKLIST_FA.md) رجوع کنید.
