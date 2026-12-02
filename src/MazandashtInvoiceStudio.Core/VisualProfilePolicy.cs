using System;
namespace MazandashtInvoiceStudio.Core
{
    public static class VisualProfilePolicy
    {
        private const ulong GiB = 1024UL * 1024 * 1024;
        public static int Normalize(int level) => Math.Max(0, Math.Min(2, level));
        public static int FramesPerSecond(int level) => Normalize(level) == 0 ? 0 : Normalize(level) == 1 ? 30 : 60;
        // Missing hardware evidence must not select expensive effects. This is a recommendation,
        // not a promise of a particular working set or a change to the user's saved choice.
        public static int Recommend(ulong totalMemory, ulong availableMemory, int renderTier)
        {
            if (totalMemory == 0 || availableMemory > totalMemory || renderTier <= 0 || totalMemory <= 4 * GiB || availableMemory <= GiB) return 0;
            if (renderTier == 1 || totalMemory <= 8 * GiB || availableMemory <= 3 * GiB) return 1;
            return 2;
        }
        public static string Name(int level) => Normalize(level) == 0 ? "ساده" : Normalize(level) == 1 ? "متعادل" : "پیشرفته";
    }
}
