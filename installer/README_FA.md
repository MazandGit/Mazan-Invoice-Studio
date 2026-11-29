# بسته نصب Windows — Mazan Invoice Studio

## پیش‌نیاز
- Windows 8.1 Pro x64 با Windows 8.1 Update (KB2919355)
- .NET Framework 4.8 Runtime یا بالاتر
- حساب کاربری ویندوز با اجازه نصب در Program Files
- چاپگر از قبل در Windows نصب شده باشد

نصب‌کننده، .NET Framework را داخل بسته قرار نمی‌دهد؛ به‌دلیل حجم و مدیریت پیش‌نیاز، Runtime باید جداگانه روی سیستم مقصد نصب شود. برای نصب آفلاین، از بسته Offline Installer رسمی Microsoft استفاده کنید.

## ساخت
از ریشه مخزن:
1. Build Release برنامه WPF روی Windows runner
2. نصب Inno Setup 6
3. اجرای:
   `iscc installer/MazanInvoiceStudio.iss`
4. خروجی در `artifacts/installer`

## داده‌های کاربر
برنامه در:
`%LOCALAPPDATA%\Mazandasht\InvoiceStudio\`
پایگاه داده و آرشیو را نگهداری می‌کند. حذف برنامه نباید این پوشه را حذف کند.

## محدودیت‌های تأیید
- ساخته شدن Setup در CI، به معنی آزمون نصب روی Windows 8.1/10/11 نیست.
- نصب تمیز، ارتقا، uninstall و اجرای برنامه باید روی VM یا دستگاه واقعی هر سیستم‌عامل آزمایش شود.
- چاپ فیزیکی با مدل چاپگر و درایور مقصد باید جداگانه تست شود.
- فایل Setup در حال حاضر امضای دیجیتال ناشر ندارد؛ Windows SmartScreen ممکن است هشدار ناشر ناشناس نشان دهد.
