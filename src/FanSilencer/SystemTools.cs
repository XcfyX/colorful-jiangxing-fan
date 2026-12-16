using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Runtime.InteropServices;
using System.Windows.Forms;

namespace FanSilencer;

internal record ProcMemItem(int Pid, string Name, int MemMb);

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

    public static (bool acPlugged, int batteryPct) GetPowerInfo()
    {
        try
        {
            var ps = SystemInformation.PowerStatus;
            bool ac = ps.PowerLineStatus != PowerLineStatus.Offline;
            int pct = (int)Math.Round(Math.Clamp(ps.BatteryLifePercent, 0f, 1f) * 100);
            return (ac, pct);
        }
        catch { return (true, 100); }
    }

    public static int TrimMemoryMb()
    {
        var (_, beforeUsed, _) = GetRamInfo();
        int trimmed = 0;
        foreach (var p in Process.GetProcesses())
        {
            try { if (p.Id > 4 && EmptyWorkingSet(p.Handle)) trimmed++; }
            catch { }
            finally { p.Dispose(); }
        }
        var (_, afterUsed, _) = GetRamInfo();
        int freedMb = Math.Max(0, (int)Math.Round((beforeUsed - afterUsed) * 1024));
        Logger.Info($"一键内存瘦身完成：整理 {trimmed} 个进程，释放约 {freedMb} MB（当前已用 {afterUsed:0.0} GB）");
        return freedMb;
    }

    public static (int freedMb, int deletedFiles) CleanTempCaches()
    {
        long bytes = 0;
        int count = 0;
        DateTime cutoff = DateTime.Now.AddMinutes(-15);
        string local = Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData);
        string[] dirs =
        {
            Path.GetTempPath(),
            Path.Combine(local, "uv", "cache"),
            Path.Combine(local, "npm-cache"),
            Path.Combine(local, "pip", "cache"),
            Path.Combine(local, "CrashDumps"),
            @"C:\ProgramData\Microsoft\Windows\WER\ReportArchive"
        };

        foreach (string dir in dirs)
        {
            if (string.IsNullOrEmpty(dir) || !Directory.Exists(dir)) continue;
            bool checkAge = string.Equals(dir.TrimEnd('\\'), Path.GetTempPath().TrimEnd('\\'), StringComparison.OrdinalIgnoreCase);
            try
            {
                foreach (string file in Directory.EnumerateFiles(dir, "*", SearchOption.AllDirectories))
                {
                    try
                    {
                        var fi = new FileInfo(file);
                        if (checkAge && fi.LastWriteTime > cutoff) continue;
                        long len = fi.Length;
                        fi.Delete();
                        bytes += len;
                        count++;
                    }
                    catch { }
                }
            }
            catch { }
        }
        int mb = (int)Math.Round(bytes / (1024.0 * 1024.0));
        Logger.Info($"一键缓存清理完成：删除 {count} 个文件，释放约 {mb} MB");
        return (mb, count);
    }

    public static List<ProcMemItem> GetTopMemoryProcesses(int top = 6)
    {
        var list = new List<ProcMemItem>();
        foreach (var p in Process.GetProcesses())
        {
            try
            {
                if (p.Id <= 4) continue;
                int mb = (int)(p.WorkingSet64 / (1024 * 1024));
                if (mb >= 80) list.Add(new ProcMemItem(p.Id, p.ProcessName, mb));
            }
            catch { }
            finally { p.Dispose(); }
        }
        return list.OrderByDescending(x => x.MemMb).Take(top).ToList();
    }

    public static bool KillProcessById(int pid)
    {
        try
        {
            using var p = Process.GetProcessById(pid);
            string name = p.ProcessName;
            p.Kill(true);
            Logger.Info($"已手动结束进程: {name} (PID {pid})");
            return true;
        }
        catch { return false; }
    }

    public static int KillConflictingFanTools()
    {
        int killed = 0;
        foreach (var procName in new[] { "FanSpeedSetting", "OSDUtility", "CRPS", "CClnk" })
        {
            foreach (var p in Process.GetProcessesByName(procName))
            {
                try { p.Kill(true); killed++; }
                catch { }
                finally { p.Dispose(); }
            }
        }
        if (killed > 0)
            Logger.Info($"冲突守卫：已自动终止抢占风控的 OEM 进程 (x{killed})");
        return killed;
    }
}
