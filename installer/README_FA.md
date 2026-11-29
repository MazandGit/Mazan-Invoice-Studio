> سابقه نسخه قبلی: این سند به‌عنوان گزارش تاریخی حفظ شده است. راهنمای جاری نسخه ۰٫۴ در README ریشه و `docs/V040_USER_GUIDE_FA.md` و حدود تأیید در `docs/V040_ACCEPTANCE_FA.md` است. نتیجه CI هر commit فقط برای همان commit معتبر است.

# بسته نصب Windows — Mazan Invoice Studio 0.3.0

## وضعیت آخرین بسته
- CI run: https://github.com/MazandGit/Mazan-Invoice-Studio/actions/runs/46228778577
- Setup: `MazanInvoiceStudio-Setup-x64-0.3.0.exe`
- ساخت Setup موفق
- نصب بی‌صدا و حذف بی‌صدا روی Windows hosted runner موفق
- SHA-256 checksum در Artifact کنار فایل Setup قرار دارد.

برای دریافت فایل، وارد صفحه Run شوید و از بخش Artifacts، بسته `MazandashtInvoiceStudio-Setup-x64` را دانلود کنید.

## پیش‌نیاز
- Windows x64
- Windows 8.1 Pro: Windows 8.1 Update (KB2919355)
- .NET Framework 4.8 Runtime یا بالاتر
- چاپگر و درایور آن از قبل در Windows نصب شده باشد

Runtime داخل Setup نیست. در سیستم آفلاین باید .NET Framework 4.8 Offline Installer رسمی Microsoft پیش از نصب برنامه اجرا شود.

## داده‌های کاربر
`%LOCALAPPDATA%\Mazandasht\InvoiceStudio\`
- `invoices.db`: پایگاه داده اصلی
- `InvoiceArchive.xlsx`: آرشیو ثانویه
- `Backups\`: نسخه‌های پشتیبان و نسخه ایمنی قبل از Restore

حذف برنامه نباید پوشه داده را حذف کند.

## زبان و امضا
رابط برنامه فارسی و راست‌چین است. پنجره نصب فعلی از پیام‌های انگلیسی Inno Setup استفاده می‌کند. Setup امضای دیجیتال ناشر ندارد و ممکن است SmartScreen هشدار ناشر ناشناس نشان دهد.

## محدودیت آزمون
نصب و حذف Setup روی GitHub Windows hosted runner تأیید شده است؛ نصب و اجرا روی Windows 8.1/10/11 مقصد و چاپ فیزیکی باید جداگانه انجام شود.

