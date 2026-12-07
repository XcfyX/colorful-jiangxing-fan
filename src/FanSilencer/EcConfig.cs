using System;
using System.Collections.Generic;
using System.IO;
using System.Text.Json;

namespace FanSilencer;

public class EcConfig
{
    public int TelemetryPollMs { get; set; } = 1000;
    public int DefaultMode { get; set; } = 6;
    public bool ApplyModeOnStart { get; set; } = true;
    public string ActiveProfile { get; set; } = "NightSilent";
    public int CpuBoostMode { get; set; } = 4;
    public int CpuMaxFreqMhz { get; set; } = 0;
    public bool SyncPowerWithFan { get; set; } = true;
    public bool AutoScheduleEnabled { get; set; } = true;
    public int NightStartHour { get; set; } = 23;
    public int NightEndHour { get; set; } = 7;
    public bool GuardFanConflict { get; set; } = true;
    public bool EnableHotkeys { get; set; } = true;
    public bool ShowMiniHud { get; set; } = true;
    public bool AppAutoSwitchEnabled { get; set; } = true;
    public bool NightSilentLock { get; set; } = true;
    public bool BatteryAutoSave { get; set; } = true;
    public int LocalApiPort { get; set; } = 18737;
    public List<string> PerformanceApps { get; set; } = new() { "blender", "Overwatch", "HogwartsLegacy", "Adobe Premiere Pro" };

    public static EcConfig Load(string path)
    {
        try
        {
            if (File.Exists(path))
            {
                var options = new JsonSerializerOptions
                {
                    PropertyNameCaseInsensitive = true,
                    ReadCommentHandling = JsonCommentHandling.Skip,
                    AllowTrailingCommas = true
                };
                return JsonSerializer.Deserialize<EcConfig>(File.ReadAllText(path), options) ?? new EcConfig();
            }
        }
        catch (Exception ex)
        {
            Logger.Error("配置读取失败，使用默认配置: " + ex.Message);
        }
        return new EcConfig();
    }
}
