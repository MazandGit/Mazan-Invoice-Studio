> سابقه نسخه قبلی: این سند به‌عنوان گزارش تاریخی حفظ شده است. راهنمای جاری نسخه ۰٫۴ در README ریشه و `docs/V040_USER_GUIDE_FA.md` و حدود تأیید در `docs/V040_ACCEPTANCE_FA.md` است. نتیجه CI هر commit فقط برای همان commit معتبر است.

# نصب، اجرا و انتشار — Mazan Invoice Studio

## وضعیت بسته‌بندی
- پروژه WPF روی .NET Framework 4.8 x64 ساخته می‌شود.
- CI ویندوزی، تست‌های Core و نصب‌کننده x64 با Inno Setup 6 را اجرا می‌کند.
- نصب‌کننده در Artifact با نام `MazandashtInvoiceStudio-Setup-x64` قرار می‌گیرد.
- نصب‌کننده در حال حاضر امضای دیجیتال ندارد و UI خود Setup انگلیسی است؛ محیط خود نرم‌افزار فارسی است.

## پیش‌نیاز سیستم مقصد
- Windows 8.1 Pro x64 به‌همراه Windows 8.1 Update (KB2919355)
- .NET Framework 4.8 Runtime یا نسخه بالاتر
- چاپگر و درایور آن از قبل در Windows نصب شده باشد
- دسترسی Administrator برای نصب در Program Files

نصب‌کننده Runtime را همراه ندارد. در محیط بدون اینترنت باید .NET Framework 4.8 Offline Installer رسمی Microsoft پیش از نصب برنامه نصب شود.

## ساخت محلی
1. Windows 10/11 x64 و Visual Studio 2019/2022 یا Build Tools
2. .NET Framework 4.8 Developer Pack و .NET 8 SDK
3. باز کردن `src/MazandashtInvoiceStudio/MazandashtInvoiceStudio.sln`
4. Restore NuGet و Build Release
5. اجرای تست‌ها:
   `dotnet test tests/MazandashtInvoiceStudio.Core.Tests/MazandashtInvoiceStudio.Core.Tests.csproj -c Release`
6. نصب Inno Setup 6 و اجرای:
   `iscc installer/MazanInvoiceStudio.iss`

## خروجی CI
- `MazandashtInvoiceStudio-build`: خروجی کامپایل‌شده برنامه
- `MazandashtInvoiceStudio-Setup-x64`: نصب‌کننده x64 و فایل checksum
- `MazandashtInvoiceStudio-test-results`: گزارش تست Core

## محل داده کاربر
`%LOCALAPPDATA%\Mazandasht\InvoiceStudio\`
- دیتابیس: `invoices.db`
- آرشیو: `InvoiceArchive.xlsx`
- پشتیبان‌ها: `Backups\`

حذف برنامه نباید داده‌های کاربر را حذف کند. پیش از ارتقا، از طریق تنظیمات برنامه Backup تهیه شود.

## ماتریس آزمون انتشار
- Build روی Windows runner: خودکار
- تست واحد Core: خودکار
- ساخت Setup: خودکار
- نصب تمیز و ارتقا روی Windows 8.1/10/11: هنوز نیازمند VM یا دستگاه واقعی
- چاپ فیزیکی، scaling، grayscale و A4/A5: هنوز نیازمند چاپگر واقعی
- Backup/Restore end-to-end: نیازمند آزمون عملی

## معیار اعلام نسخه عملیاتی
ساخته‌شدن Setup به‌تنهایی به معنی آماده‌بودن برای استفاده مالی نیست. نسخه عملیاتی فقط پس از نصب/ارتقا، صدور فاکتور، بازیابی پیش‌نویس، چاپ واقعی، بازسازی Excel و آزمون Backup/Restore روی سیستم مقصد تأیید می‌شود.

