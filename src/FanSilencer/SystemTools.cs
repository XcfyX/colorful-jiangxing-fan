using System;
using System.Diagnostics;
using System.Runtime.InteropServices;

namespace FanSilencer;

internal static class SystemTools
{
    public const int WM_HOTKEY = 0x0312;
    public const uint MOD_ALT = 0x0001;
    public const uint MOD_CONTROL = 0x0002;
    public const uint MOD_NOREPEAT = 0x4000;

    [DllImport("user32.dll")]
    public static extern bool RegisterHotKey(IntPtr hWnd, int id, uint fsModifiers, uint vk);

    [DllImport("user32.dll")]
    public static extern bool UnregisterHotKey(IntPtr hWnd, int id);

    [DllImport("psapi.dll")]
    private static extern bool EmptyWorkingSet(IntPtr hProcess);

    [StructLayout(LayoutKind.Sequential, CharSet = CharSet.Auto)]
    private class MEMORYSTATUSEX
    {
        public uint dwLength = (uint)Marshal.SizeOf(typeof(MEMORYSTATUSEX));
        public uint dwMemoryLoad;
        public ulong ullTotalPhys;
        public ulong ullAvailPhys;
        public ulong ullTotalPageFile;
        public ulong ullAvailPageFile;
        public ulong ullTotalVirtual;
        public ulong ullAvailVirtual;
        public ulong ullAvailExtendedVirtual;
    }

    [DllImport("kernel32.dll", CharSet = CharSet.Auto, SetLastError = true)]
    private static extern bool GlobalMemoryStatusEx([In, Out] MEMORYSTATUSEX lpBuffer);

    public static (int usedPct, double usedGb, double totalGb) GetRamInfo()
    {
        try
        {
            var ms = new MEMORYSTATUSEX();
            if (GlobalMemoryStatusEx(ms))
            {
                double tot = ms.ullTotalPhys / (1024.0 * 1024 * 1024);
                double avail = ms.ullAvailPhys / (1024.0 * 1024 * 1024);
                return ((int)ms.dwMemoryLoad, Math.Round(tot - avail, 1), Math.Round(tot, 1));
            }
        }
        catch { }
        return (0, 0, 0);
    }

    /// <summary>温和回收各进程闲置工作集，不结束任何进程，安全释放内存。</summary>
    public static int TrimMemoryMb()
    {
        var (_, beforeUsed, _) = GetRamInfo();
        int trimmed = 0;
        foreach (var p in Process.GetProcesses())
        {
            try
            {
                if (p.Id <= 4) continue;
                if (EmptyWorkingSet(p.Handle)) trimmed++;
            }
            catch { }
            finally { p.Dispose(); }
        }
        var (_, afterUsed, _) = GetRamInfo();
        int freedMb = Math.Max(0, (int)Math.Round((beforeUsed - afterUsed) * 1024));
        Logger.Info($"一键内存瘦身完成：整理 {trimmed} 个进程，释放约 {freedMb} MB（当前已用 {afterUsed:0.0} GB）");
        return freedMb;
    }

    /// <summary>终止抢占 EC 风控的 Control Center 后台进程 FanSpeedSetting。</summary>
    public static int KillConflictingFanTools()
    {
        int killed = 0;
        foreach (var p in Process.GetProcessesByName("FanSpeedSetting"))
        {
            try
            {
                p.Kill(true);
                killed++;
            }
            catch { }
            finally { p.Dispose(); }
        }
        if (killed > 0)
            Logger.Info($"冲突守卫：已自动终止抢占风控的 FanSpeedSetting.exe (x{killed})");
        return killed;
    }
}
