using System;
using System.IO;
using System.Text.Json;

namespace FanSilencer;

public class EcConfig
{
    public int TelemetryPollMs { get; set; } = 1000;
    public int DefaultMode { get; set; } = 6;
    public bool ApplyModeOnStart { get; set; } = true;
    public string ActiveProfile { get; set; } = "NightSilent";
    public int CpuBoostMode { get; set; } = 0;       // 0=关闭, 4=节能睿频, 2=激进睿频
    public int CpuMaxFreqMhz { get; set; } = 1700;   // 0=不限频
    public bool SyncPowerWithFan { get; set; } = true;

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
