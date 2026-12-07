using System;
using System.Diagnostics;
using System.Text.RegularExpressions;

namespace FanSilencer;

public enum SyncProfile
{
    NightSilent,
    DayBalanced,
    Performance,
    Custom
}

/// <summary>
/// Windows 电源与 CPU 性能调度器：
/// 维护一个专属电源方案「Nako X15 联动方案」，通过 powercfg 同步调节
/// CPU 睿频模式（PERFBOOSTMODE）、P/E 核频率上限（PROCFREQMAX/1）、
/// 最大处理器状态、系统散热策略（被动/主动）与能效偏好（EPP）。
/// 全程不调用 nvidia-smi，避免误唤醒休眠中的独显。
/// </summary>
internal static class PowerProfileManager
{
    private const string BalancedGuid = "381b4222-f694-41f0-9685-ff5bb260df2e";
    private const string SubProc = "54533251-82be-4824-96c1-47b60b740d00";
    private const string GuidBoost = "be337238-0d82-4146-a960-4f3749d470c7";
    private const string GuidMaxPct0 = "bc5038f7-23e0-4960-96da-33abaf5935ec";
    private const string GuidMaxPct1 = "bc5038f7-23e0-4960-96da-33abaf5935ed";
    private const string GuidFreq0 = "75b0ae3f-bce0-45a7-8c89-c9611c25e100";
    private const string GuidFreq1 = "75b0ae3f-bce0-45a7-8c89-c9611c25e101";
    private const string GuidCooling = "94d3a615-a899-4ac5-ae2b-e4d8f634367f";
    private const string GuidEpp = "36687f9e-e3a5-4dbf-b1dc-15eb381c6863";
    private const string PlanName = "Nako X15 联动方案";

    private static string _planGuid;
    private static string _originalPlanGuid;

    public static SyncProfile CurrentProfile { get; private set; } = SyncProfile.NightSilent;
    public static int CurrentBoostMode { get; private set; } = 4;
    public static int CurrentMaxFreqMhz { get; private set; } = 3200;

    public static string CurrentSummary
    {
        get
        {
            string pName = CurrentProfile switch
            {
                SyncProfile.NightSilent => "夜间极静",
                SyncProfile.DayBalanced => "日间均衡",
                SyncProfile.Performance => "满血性能",
                _ => "自定义性能"
            };
            string fStr = CurrentMaxFreqMhz <= 0 ? "不限频" : $"{CurrentMaxFreqMhz}MHz";
            string bStr = CurrentBoostMode switch
            {
                0 => "关睿频",
                4 => "节能睿频",
                2 => "激进睿频",
                _ => $"睿频{CurrentBoostMode}"
            };
            return $"{pName} · {fStr} · {bStr}";
        }
    }

    public static void CaptureOriginalPlan()
    {
        try
        {
            string active = RunPowerCfg("/getactivescheme");
            var m = Regex.Match(active, @"([0-9a-fA-F]{8}-[0-9a-fA-F]{4}-[0-9a-fA-F]{4}-[0-9a-fA-F]{4}-[0-9a-fA-F]{12})");
            if (m.Success)
            {
                _originalPlanGuid = m.Groups[1].Value;
                Logger.Info($"已记录原始电源方案: {_originalPlanGuid}");
            }
        }
        catch (Exception ex)
        {
            Logger.Error("记录原始电源方案失败: " + ex.Message);
        }
    }

    public static bool RestoreOriginalPlan()
    {
        try
        {
            string target = string.IsNullOrEmpty(_originalPlanGuid) ? BalancedGuid : _originalPlanGuid;
            RunPowerCfg($"/setactive {target}");
            Logger.Info($"已恢复原始电源方案: {target}");
            return true;
        }
        catch (Exception ex)
        {
            Logger.Error("恢复原始电源方案失败: " + ex.Message);
            return false;
        }
    }

    public static bool ApplyPreset(SyncProfile profile)
    {
        return profile switch
        {
            SyncProfile.NightSilent => ApplySettings(SyncProfile.NightSilent, boostMode: 4, maxFreqMhz: 3200, maxPct: 100, coolingPolicy: 1, epp: 45),
            SyncProfile.DayBalanced => ApplySettings(SyncProfile.DayBalanced, boostMode: 4, maxFreqMhz: 0, maxPct: 100, coolingPolicy: 1, epp: 45),
            SyncProfile.Performance => ApplySettings(SyncProfile.Performance, boostMode: 2, maxFreqMhz: 0, maxPct: 100, coolingPolicy: 1, epp: 10),
            _ => ApplySettings(SyncProfile.Custom, CurrentBoostMode, CurrentMaxFreqMhz, CurrentMaxFreqMhz > 0 && CurrentMaxFreqMhz <= 2500 ? 95 : 100, CurrentBoostMode == 0 ? 0 : 1, CurrentBoostMode == 0 ? 70 : 40)
        };
    }

    public static bool ApplyCustom(int boostMode, int maxFreqMhz)
    {
        int maxPct = (maxFreqMhz > 0 && maxFreqMhz <= 2500) ? 95 : 100;
        int cooling = boostMode == 0 ? 0 : 1;
        int epp = boostMode == 0 ? 75 : (boostMode == 4 ? 45 : 15);
        return ApplySettings(SyncProfile.Custom, boostMode, maxFreqMhz, maxPct, cooling, epp);
    }

    private static bool ApplySettings(SyncProfile profile, int boostMode, int maxFreqMhz, int maxPct, int coolingPolicy, int epp)
    {
        try
        {
            string guid = EnsurePlan();
            if (string.IsNullOrEmpty(guid)) return false;

            SetBoth(guid, GuidBoost, boostMode);
            SetBoth(guid, GuidMaxPct0, maxPct);
            SetBoth(guid, GuidMaxPct1, maxPct);
            SetBoth(guid, GuidFreq0, maxFreqMhz);
            SetBoth(guid, GuidFreq1, maxFreqMhz);
            SetBoth(guid, GuidCooling, coolingPolicy);
            SetBoth(guid, GuidEpp, epp);
            RunPowerCfg($"/setactive {guid}");

            CurrentProfile = profile;
            CurrentBoostMode = boostMode;
            CurrentMaxFreqMhz = maxFreqMhz;
            Logger.Info($"性能调度已生效: {CurrentSummary} (MaxPct={maxPct}%, Cool={coolingPolicy}, EPP={epp})");
            return true;
        }
        catch (Exception ex)
        {
            Logger.Error("性能调度应用失败: " + ex.Message);
            return false;
        }
    }

    private static string EnsurePlan()
    {
        if (!string.IsNullOrEmpty(_planGuid)) return _planGuid;

        string list = RunPowerCfg("/list");
        foreach (string line in list.Split('\n'))
        {
            if (line.Contains(PlanName, StringComparison.OrdinalIgnoreCase))
            {
                var m = Regex.Match(line, @"([0-9a-fA-F]{8}-[0-9a-fA-F]{4}-[0-9a-fA-F]{4}-[0-9a-fA-F]{4}-[0-9a-fA-F]{12})");
                if (m.Success)
                {
                    _planGuid = m.Groups[1].Value;
                    return _planGuid;
                }
            }
        }

        string dup = RunPowerCfg($"/duplicatescheme {BalancedGuid}");
        var dm = Regex.Match(dup, @"([0-9a-fA-F]{8}-[0-9a-fA-F]{4}-[0-9a-fA-F]{4}-[0-9a-fA-F]{4}-[0-9a-fA-F]{12})");
        if (dm.Success)
        {
            _planGuid = dm.Groups[1].Value;
            RunPowerCfg($"/changename {_planGuid} \"{PlanName}\" \"X15 风扇管家 v2.0 性能与风扇同步调度方案\"");
            Logger.Info($"已创建专属电源方案: {PlanName} ({_planGuid})");
        }
        return _planGuid;
    }

    private static void SetBoth(string guid, string settingGuid, int val)
    {
        RunPowerCfg($"/setacvalueindex {guid} {SubProc} {settingGuid} {val}");
        RunPowerCfg($"/setdcvalueindex {guid} {SubProc} {settingGuid} {val}");
    }

    private static string RunPowerCfg(string args)
    {
        var psi = new ProcessStartInfo("powercfg", args)
        {
            UseShellExecute = false,
            CreateNoWindow = true,
            RedirectStandardOutput = true,
            RedirectStandardError = true
        };
        using var p = Process.Start(psi);
        string stdout = p.StandardOutput.ReadToEnd();
        p.WaitForExit(3000);
        return stdout;
    }
}
