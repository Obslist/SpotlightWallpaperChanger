using System;
using System.IO;
using System.Text;
using System.Text.Json;
using System.Text.Json.Serialization;

namespace SpotlightWallpaperChanger.Core;

/// <summary>保存到 settings.json 的用户设置。</summary>
public sealed class AppSettings
{
    /// <summary>开机自启动：显示主界面。</summary>
    public const string ModeShowWindow = "ShowWindow";

    /// <summary>开机自启动：不显示界面，静默换一张壁纸后退出。</summary>
    public const string ModeWallpaperOnly = "WallpaperOnly";

    public bool AutoStart { get; set; }

    public string AutoStartMode { get; set; } = ModeShowWindow;

    /// <summary>是否「仅更新壁纸」模式（不写入配置文件）。</summary>
    [JsonIgnore]
    public bool IsWallpaperOnly =>
        string.Equals(AutoStartMode, ModeWallpaperOnly, StringComparison.OrdinalIgnoreCase);

    public static AppSettings Load()
    {
        try
        {
            if (File.Exists(AppPaths.SettingsPath))
            {
                string json = File.ReadAllText(AppPaths.SettingsPath, Encoding.UTF8);
                AppSettings? s = JsonSerializer.Deserialize<AppSettings>(json);
                if (s is not null)
                {
                    if (string.IsNullOrWhiteSpace(s.AutoStartMode))
                        s.AutoStartMode = ModeShowWindow;
                    return s;
                }
            }
        }
        catch (Exception ex)
        {
            AppLog.Warn("读取 settings.json 失败，使用默认设置：" + ex.Message);
        }

        return new AppSettings();
    }

    public void Save()
    {
        try
        {
            string json = JsonSerializer.Serialize(this, new JsonSerializerOptions
            {
                WriteIndented = true,
            });
            File.WriteAllText(AppPaths.SettingsPath, json, new UTF8Encoding(false));
        }
        catch (Exception ex)
        {
            AppLog.Error("保存 settings.json 失败：" + ex.Message);
        }
    }
}
