using System;
using System.Drawing;
using System.Runtime.InteropServices;
using System.Windows.Forms;

namespace QidongqiPortable
{
    internal static class MemoryPlanner
    {
        [StructLayout(LayoutKind.Sequential)]
        private struct MemoryStatus
        {
            public uint Length;
            public uint Load;
            public ulong TotalPhysical;
            public ulong AvailablePhysical;
            public ulong TotalPageFile;
            public ulong AvailablePageFile;
            public ulong TotalVirtual;
            public ulong AvailableVirtual;
            public ulong AvailableExtendedVirtual;
        }

        [DllImport("kernel32.dll", SetLastError = true)]
        private static extern bool GlobalMemoryStatusEx(ref MemoryStatus status);

        public static bool TryRead(out int totalMb, out int availableMb)
        {
            totalMb = availableMb = 0;
            try
            {
                var status = new MemoryStatus { Length = (uint)Marshal.SizeOf(typeof(MemoryStatus)) };
                if (!GlobalMemoryStatusEx(ref status)) return false;
                totalMb = (int)Math.Min(status.TotalPhysical / 1048576UL, (ulong)Int32.MaxValue);
                availableMb = (int)Math.Min(status.AvailablePhysical / 1048576UL, (ulong)Int32.MaxValue);
                return totalMb >= 1024 && availableMb >= 0;
            }
            catch { return false; }
        }

        // Independent estimate: respect current free memory, leave room for Windows,
        // and increase the target only when the selected instance contains mods.
        public static int SuggestMb(int totalMb, int availableMb, int modCount)
        {
            if (totalMb < 1024 || availableMb < 0) return 4096;
            int reserve = Math.Max(1024, Math.Min(4096, totalMb / 8));
            int budget = Math.Max(1024, availableMb - reserve);
            int desired = 3072 + Math.Min(Math.Max(modCount, 0), 800) * 16;
            int totalCap = Math.Max(1024, (int)(totalMb * 0.60));
            int chosen = Math.Min(Math.Min(desired, budget), Math.Min(totalCap, 16384));
            return Math.Max(1024, chosen / 256 * 256);
        }

        public static int CustomMaximumMb(int totalMb)
        {
            if (totalMb < 1536) return 1024;
            return Math.Max(1024, Math.Min(65536, totalMb - 512));
        }
    }

    internal sealed class MemoryUsageBar : Control
    {
        public int TotalMb { get; set; }
        public int AvailableMb { get; set; }
        public int GameMb { get; set; }

        public MemoryUsageBar()
        {
            SetStyle(ControlStyles.UserPaint | ControlStyles.AllPaintingInWmPaint |
                ControlStyles.OptimizedDoubleBuffer, true);
            Height = 8;
        }

        protected override void OnPaint(PaintEventArgs e)
        {
            if (TotalMb <= 0)
            {
                using (var empty = new SolidBrush(Color.FromArgb(220, 235, 249)))
                    e.Graphics.FillRectangle(empty, ClientRectangle);
                return;
            }
            var total = TotalMb;
            int used = Math.Max(0, Math.Min(total, total - AvailableMb));
            int game = Math.Max(0, Math.Min(GameMb, total - used));
            using (var background = new SolidBrush(Color.FromArgb(220, 235, 249)))
                e.Graphics.FillRectangle(background, ClientRectangle);
            int usedWidth = (int)Math.Round(Width * (double)used / total);
            int gameWidth = (int)Math.Round(Width * (double)game / total);
            using (var fill = new SolidBrush(Color.FromArgb(19, 105, 199)))
                e.Graphics.FillRectangle(fill, 0, 0, usedWidth, Height);
            using (var fill = new SolidBrush(Color.FromArgb(126, 180, 236)))
                e.Graphics.FillRectangle(fill, usedWidth, 0, Math.Min(gameWidth, Width - usedWidth), Height);
        }
    }
}
