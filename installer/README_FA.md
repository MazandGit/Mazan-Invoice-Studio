# بسته نصب Windows — Mazan Invoice Studio

## پیش‌نیاز
- Windows 8.1 Pro x64 به‌همراه Windows 8.1 Update (KB2919355)
- .NET Framework 4.8 Runtime یا بالاتر
- حساب کاربری ویندوز با اجازه نصب در Program Files
- چاپگر از قبل در Windows نصب شده باشد

نصب‌کننده، .NET Framework را داخل بسته قرار نمی‌دهد. در سیستم آفلاین باید .NET Framework 4.8 Offline Installer رسمی Microsoft پیش از نصب برنامه اجرا شود. نصب‌کننده فعلی x64 است.

## ساخت
از ریشه مخزن:
1. Build Release برنامه WPF روی Windows runner
2. نصب Inno Setup 6
3. اجرای `iscc installer/MazanInvoiceStudio.iss`
4. خروجی در `artifacts/installer`

GitHub Actions خروجی را با نام `MazandashtInvoiceStudio-Setup-x64` بارگذاری می‌کند و checksum SHA-256 کنار فایل قرار می‌دهد.

## زبان
محیط خود نرم‌افزار فارسی و راست‌چین است. پنجره نصب فعلی از پیام‌های پیش‌فرض انگلیسی Inno Setup استفاده می‌کند؛ ترجمه کامل فارسی نصب‌کننده هنوز انجام نشده است.

## داده‌های کاربر
برنامه در `%LOCALAPPDATA%\Mazandasht\InvoiceStudio\` پایگاه داده، آرشیو و نسخه‌های پشتیبان را نگهداری می‌کند. حذف برنامه نباید این پوشه را حذف کند.

## محدودیت‌های تأیید
- ساخته شدن Setup در CI، به معنی آزمون نصب روی Windows 8.1/10/11 نیست.
- نصب تمیز، ارتقا، uninstall و اجرای برنامه باید روی VM یا دستگاه واقعی هر سیستم‌عامل آزمایش شود.
- چاپ فیزیکی با مدل چاپگر و درایور مقصد باید جداگانه تست شود.
- فایل Setup امضای دیجیتال ناشر ندارد؛ SmartScreen ممکن است هشدار ناشر ناشناس نشان دهد.
