using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;

namespace SpotlightWallpaperChanger.Core;

public sealed class DownloadReport
{
    public int Saved { get; set; }
    public int Skipped { get; set; }
    public bool AlreadyDone { get; set; }
    public List<string> SavedFiles { get; } = new();
    public List<string> Notes { get; } = new();
    public string Summary { get; set; } = string.Empty;
}

/// <summary>每日聚焦图片的下载、校验、重命名与落盘。</summary>
public static class SpotlightService
{
    /// <summary>聚焦每天提供的图片数量。</summary>
    public const int DailyCount = 3;

    /// <summary>取当天的文件前缀，例如 20260602。</summary>
    public static string DayPrefix(DateTime day) => day.ToString("yyyyMMdd");

    /// <summary>picture 目录下所有图片，按文件名倒序（最新的在前）。</summary>
    public static List<FileInfo> ListWallpapers()
    {
        var dir = new DirectoryInfo(AppPaths.PictureDir);
        if (!dir.Exists) return new List<FileInfo>();

        return dir.GetFiles("*.jpg")
            .OrderByDescending(f => f.Name, StringComparer.OrdinalIgnoreCase)
            .ToList();
    }

    /// <summary>当天已下载的张数。</summary>
    public static int CountForDay(DateTime day)
    {
        string prefix = DayPrefix(day) + "(";
        return ListWallpapers().Count(f =>
            f.Name.StartsWith(prefix, StringComparison.OrdinalIgnoreCase));
    }

    /// <summary>当天的图片文件（供静默模式随机挑选）。</summary>
    public static List<FileInfo> ListTodayWallpapers() => TodayFiles(Clock.Now.Date);

    /// <summary>
    /// 确保当天有 3 张 1920×1080 的聚焦图片；不足则补齐，够了就不再下载。
    /// </summary>
    public static async Task<DownloadReport> EnsureTodayAsync(
        IProgress<string>? progress = null,
        CancellationToken ct = default)
    {
        var report = new DownloadReport();
        DateTime today = Clock.Now.Date;

        int existing = CountForDay(today);
        if (existing >= DailyCount)
        {
            report.AlreadyDone = true;
            report.Summary = $"今日（{DayPrefix(today)}）已有 {existing} 张，无需重复下载";
            AppLog.Info(report.Summary);
            return report;
        }

        int want = DailyCount - existing;
        progress?.Report($"正在向聚焦服务请求 {want} 张候选图片…");

        // 多取几个候选，防止部分图片分辨率不合格被丢弃后凑不够数
        List<SpotlightCandidate> candidates =
            await SpotlightClient.FetchCandidatesAsync(want + 4, ct).ConfigureAwait(false);

        if (candidates.Count == 0)
        {
            report.Summary = "未能从聚焦服务获取到任何图片（可能是网络问题）";
            AppLog.Warn(report.Summary);
            return report;
        }

        progress?.Report($"已获取 {candidates.Count} 个候选，开始下载…");

        foreach (SpotlightCandidate candidate in candidates)
        {
            if (report.Saved >= want) break;
            ct.ThrowIfCancellationRequested();

            try
            {
                progress?.Report($"正在下载：{candidate.Title}");
                byte[] bytes = await SpotlightClient.DownloadAsync(candidate.Url, ct).ConfigureAwait(false);

                (int Width, int Height)? size = ImageProcessor.TryGetSize(bytes);
                if (size is null)
                {
                    report.Skipped++;
                    report.Notes.Add($"跳过（无法识别图片）：{candidate.Title}");
                    AppLog.Warn($"跳过（无法识别图片）：{candidate.Title}");
                    continue;
                }

                string dest = NextPath(today);
                string temp = dest + ".tmp";

                if (ImageProcessor.SaveAs1920x1080(bytes, temp, out string reason))
                {
                    File.Move(temp, dest, overwrite: true);
                    report.Saved++;
                    report.SavedFiles.Add(Path.GetFileName(dest));

                    AppLog.Info($"下载并保存：{Path.GetFileName(dest)}  ← {candidate.Title}  ({size.Value.Width}×{size.Value.Height})；{reason}");
                    if (!string.IsNullOrWhiteSpace(candidate.Copyright))
                        AppLog.Info($"    版权：{candidate.Copyright}");
                }
                else
                {
                    TryDelete(temp);
                    report.Skipped++;
                    report.Notes.Add($"跳过（{size.Value.Width}×{size.Value.Height}）：{reason}");
                    AppLog.Warn($"跳过：{candidate.Title} —— {reason}");
                }
            }
            catch (OperationCanceledException)
            {
                throw;
            }
            catch (Exception ex)
            {
                report.Skipped++;
                report.Notes.Add($"下载失败：{candidate.Title}（{ex.Message}）");
                AppLog.Error($"下载失败：{candidate.Title} —— {ex.Message}");
            }
        }

        report.Summary = report.Saved > 0
            ? $"今日新增 {report.Saved} 张 1920×1080 图片" + (report.Skipped > 0 ? $"，跳过 {report.Skipped} 个候选" : "")
            : "本次没有可用的图片（候选分辨率均不符合 1920×1080）";

        AppLog.Info(report.Summary);
        return report;
    }

    /// <summary>
    /// 重新抽取当天的图片，并【替换】当天原有的那一批（不会无限累积）。
    ///
    /// 注意：聚焦服务每次请求都会随机返回一张不同的图片（同一地区连续请求也是不同的），
    /// 所以“重新获取”必然是另一批图；这里负责把它收敛成“每天固定 3 张”。
    /// 安全做法：先全部下载并校验成功，再删除旧文件，最后写入 (1)(2)(3)。
    /// </summary>
    public static async Task<DownloadReport> RefreshTodayAsync(
        IProgress<string>? progress = null,
        CancellationToken ct = default)
    {
        var report = new DownloadReport();
        DateTime today = Clock.Now.Date;
        string staging = Path.Combine(Path.GetTempPath(), "SpotlightWallpaperChanger");
        Directory.CreateDirectory(staging);

        var staged = new List<(string Path, SpotlightCandidate Candidate, string Reason)>();

        try
        {
            progress?.Report($"正在重新抽取 {DailyCount} 张聚焦图片…");
            List<SpotlightCandidate> candidates =
                await SpotlightClient.FetchCandidatesAsync(DailyCount + 5, ct).ConfigureAwait(false);

            if (candidates.Count == 0)
            {
                report.Summary = "未能从聚焦服务获取到任何图片（可能是网络问题），已保留原有图片";
                AppLog.Warn(report.Summary);
                return report;
            }

            foreach (SpotlightCandidate candidate in candidates)
            {
                if (staged.Count >= DailyCount) break;
                ct.ThrowIfCancellationRequested();

                try
                {
                    progress?.Report($"正在下载：{candidate.Title}");
                    byte[] bytes = await SpotlightClient.DownloadAsync(candidate.Url, ct).ConfigureAwait(false);

                    (int Width, int Height)? size = ImageProcessor.TryGetSize(bytes);
                    if (size is null)
                    {
                        report.Skipped++;
                        continue;
                    }

                    string temp = Path.Combine(staging, $"{Guid.NewGuid():N}.jpg");
                    if (ImageProcessor.SaveAs1920x1080(bytes, temp, out string reason))
                    {
                        staged.Add((temp, candidate, reason));
                    }
                    else
                    {
                        TryDelete(temp);
                        report.Skipped++;
                        report.Notes.Add($"跳过（{size.Value.Width}×{size.Value.Height}）：{reason}");
                        AppLog.Warn($"跳过：{candidate.Title} —— {reason}");
                    }
                }
                catch (OperationCanceledException)
                {
                    throw;
                }
                catch (Exception ex)
                {
                    report.Skipped++;
                    report.Notes.Add($"下载失败：{candidate.Title}（{ex.Message}）");
                    AppLog.Error($"下载失败：{candidate.Title} —— {ex.Message}");
                }
            }

            // 没凑够就放弃替换，绝不动用户已有的图片
            if (staged.Count < DailyCount)
            {
                foreach ((string path, _, _) in staged) TryDelete(path);
                report.Summary = $"本次只取到 {staged.Count} 张可用图片（需要 {DailyCount} 张），已保留原有图片未替换";
                AppLog.Warn(report.Summary);
                return report;
            }

            // 删除当天旧文件（含之前误累积的多余份）
            int removed = 0;
            foreach (FileInfo old in TodayFiles(today))
            {
                TryDelete(old.FullName);
                removed++;
            }

            // 写回 (1)(2)(3)
            for (int i = 0; i < DailyCount; i++)
            {
                string dest = Path.Combine(AppPaths.PictureDir, $"{DayPrefix(today)}({i + 1}).jpg");
                File.Move(staged[i].Path, dest, overwrite: true);
                report.Saved++;
                report.SavedFiles.Add(Path.GetFileName(dest));

                AppLog.Info($"重新获取并替换：{Path.GetFileName(dest)}  ← {staged[i].Candidate.Title}；{staged[i].Reason}");
                if (!string.IsNullOrWhiteSpace(staged[i].Candidate.Copyright))
                    AppLog.Info($"    版权：{staged[i].Candidate.Copyright}");
            }

            report.Summary = removed > 0
                ? $"已用新的 {DailyCount} 张替换今日原有 {removed} 张"
                : $"已重新获取今日 {DailyCount} 张";
            AppLog.Info(report.Summary);
            return report;
        }
        finally
        {
            foreach ((string path, _, _) in staged) TryDelete(path);
        }
    }

    /// <summary>当天的所有图片文件。</summary>
    private static List<FileInfo> TodayFiles(DateTime day)
    {
        string prefix = DayPrefix(day) + "(";
        return ListWallpapers()
            .Where(f => f.Name.StartsWith(prefix, StringComparison.OrdinalIgnoreCase))
            .ToList();
    }

    /// <summary>下一个可用文件名，形如 20260602(1).jpg。</summary>
    private static string NextPath(DateTime day)
    {
        string prefix = DayPrefix(day);
        for (int n = 1; n <= 999; n++)
        {
            string path = Path.Combine(AppPaths.PictureDir, $"{prefix}({n}).jpg");
            if (!File.Exists(path)) return path;
        }

        throw new IOException("同一天的文件数已超过 999 个，无法继续命名。");
    }

    private static void TryDelete(string path)
    {
        try
        {
            if (File.Exists(path)) File.Delete(path);
        }
        catch
        {
            // 忽略
        }
    }
}
