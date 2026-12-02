using System;
using System.Collections.Generic;
using System.IO;
using System.Threading.Tasks;

namespace SpotlightWallpaperChanger.Core;

/// <summary>
/// 静默模式（--silent）：不显示任何界面，后台取当天（或新获取）的 3 张图片中
/// 随机挑一张设为壁纸，然后立即退出。用于开机自启动的「仅更新壁纸」模式。
/// </summary>
internal static class SilentRunner
{
    public static int Run()
    {
        try
        {
            AppLog.Info("=========== 静默模式启动（不显示界面）===========");
            AppLog.Info($"程序目录: {AppPaths.BaseDir}");

            // 1) 校准时间：保证“今天”的日期正确，图片命名才不会错
            TimeSyncResult sync = TimeSync.SyncAsync().GetAwaiter().GetResult();
            if (sync.Success)
            {
                if (sync.SystemClockUpdated) Clock.Reset();
                else Clock.ApplyOffset(sync.Offset);
                AppLog.Info("时间校准：" + sync.Message);
            }
            else
            {
                AppLog.Warn("时间校准失败，使用本机时间：" + sync.Message);
            }

            // 2) 保证当天有 3 张图片（不足才下载，已够则直接复用）
            DownloadReport report = SpotlightService.EnsureTodayAsync().GetAwaiter().GetResult();
            AppLog.Info("图片状态：" + report.Summary);

            // 3) 随机挑一张
            FileInfo? chosen = PickRandom();
            if (chosen is null)
            {
                AppLog.Warn("picture 目录中没有可用图片，静默模式结束");
                return 2;
            }

            // 4) 设为壁纸
            bool ok = WallpaperSetter.Set(chosen.FullName);
            if (ok)
            {
                AppLog.Info($"静默更换壁纸 → {chosen.Name}");
                return 0;
            }

            AppLog.Warn($"静默更换壁纸失败 → {chosen.Name}");
            return 3;
        }
        catch (Exception ex)
        {
            AppLog.Error("静默模式异常：" + ex);
            return 1;
        }
    }

    /// <summary>优先从当天的 3 张里随机选；当天没有则从全部图片里随机选。</summary>
    private static FileInfo? PickRandom()
    {
        List<FileInfo> today = SpotlightService.ListTodayWallpapers();
        if (today.Count > 0)
            return today[Random.Shared.Next(today.Count)];

        List<FileInfo> all = SpotlightService.ListWallpapers();
        if (all.Count > 0)
            return all[Random.Shared.Next(all.Count)];

        return null;
    }
}
