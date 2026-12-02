using System;
using System.Diagnostics;
using System.Runtime.InteropServices;
using System.Windows.Media;
using MazandashtInvoiceStudio.Core;
namespace MazandashtInvoiceStudio.Services
{
    internal sealed class VisualHardware
    {
        internal ulong TotalMemory, AvailableMemory;
        internal long WorkingSet;
        internal int RenderTier;
        internal int Recommended => VisualProfilePolicy.Recommend(TotalMemory,AvailableMemory,RenderTier);
        [StructLayout(LayoutKind.Sequential)]
        private struct MemoryStatus
        {
            public uint Length,Load;
            public ulong TotalPhysical,AvailablePhysical,TotalPageFile,AvailablePageFile,TotalVirtual,AvailableVirtual,AvailableExtendedVirtual;
        }
        [DllImport("kernel32.dll", SetLastError=true)]
        [return: MarshalAs(UnmanagedType.Bool)]
        private static extern bool GlobalMemoryStatusEx(ref MemoryStatus status);
        internal static VisualHardware Capture()
        {
            var sample=new VisualHardware {RenderTier=RenderCapability.Tier >> 16};
            var status=new MemoryStatus {Length=(uint)Marshal.SizeOf(typeof(MemoryStatus))};
            if(GlobalMemoryStatusEx(ref status)){sample.TotalMemory=status.TotalPhysical;sample.AvailableMemory=status.AvailablePhysical;}
            using(var process=Process.GetCurrentProcess())sample.WorkingSet=process.WorkingSet64;
            return sample;
        }
        internal string Description => TotalMemory==0
            ? "اطلاعات رم در دسترس نیست؛ حالت ساده پیشنهاد می‌شود."
            : "رم کل: "+GiB(TotalMemory)+" گیگابایت | آزاد: "+GiB(AvailableMemory)+" گیگابایت | مصرف فعلی برنامه: "+PersianText.Digits((WorkingSet/(1024d*1024)).ToString("0",System.Globalization.CultureInfo.InvariantCulture))+" مگابایت | "+(RenderTier==0?"رندر نرم‌افزاری":RenderTier==1?"شتاب گرافیکی پایه":"شتاب گرافیکی کامل")+" | پیشنهاد: "+VisualProfilePolicy.Name(Recommended);
        private static string GiB(ulong value)=>PersianText.Digits((value/(1024d*1024*1024)).ToString("0.0",System.Globalization.CultureInfo.InvariantCulture));
    }
}
