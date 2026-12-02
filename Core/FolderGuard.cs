using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;

namespace SpotlightWallpaperChanger.Core;

/// <summary>
/// 检查程序是否位于「独立的文件夹」中：除程序自身以及程序生成的
/// picture 文件夹 / autochangelog.txt 之外，不允许存在其它文件。
/// </summary>
public static class FolderGuard
{
    /// <summary>允许存在的文件名（不区分大小写）。</summary>
    private static readonly HashSet<string> AllowedFiles = new(StringComparer.OrdinalIgnoreCase)
    {
        "autochangelog.txt",
        "settings.json",
    };

    /// <summary>允许存在的文件夹名（不区分大小写）。</summary>
    private static readonly HashSet<string> AllowedDirs = new(StringComparer.OrdinalIgnoreCase)
    {
        "picture",
    };

    /// <summary>程序本体文件名。</summary>
    public static string ExeName =>
        Path.GetFileName(Environment.ProcessPath ?? (AppDomain.CurrentDomain.FriendlyName + ".exe"));

    public static bool IsIsolated(out List<string> offenders)
    {
        offenders = new List<string>();
        var dir = AppPaths.BaseDir;

        if (!Directory.Exists(dir))
        {
            offenders.Add("（无法确定程序所在目录）");
            return false;
        }

        IEnumerable<string> entries;
        try
        {
            entries = Directory.EnumerateFileSystemEntries(dir);
        }
        catch (Exception ex)
        {
            offenders.Add($"（读取目录失败：{ex.Message}）");
            return false;
        }

        foreach (var path in entries)
        {
            var name = Path.GetFileName(path);

            // 程序本体本身
            if (string.Equals(name, ExeName, StringComparison.OrdinalIgnoreCase))
                continue;

            bool isDir = Directory.Exists(path);

            if (isDir)
            {
                if (!AllowedDirs.Contains(name))
                    offenders.Add(name + Path.DirectorySeparatorChar);
                continue;
            }

            if (!AllowedFiles.Contains(name))
                offenders.Add(name);
        }

        return offenders.Count == 0;
    }

    /// <summary>提示用户移动到独立文件夹，然后程序退出。</summary>
    public static void ShowNotIsolatedPrompt(IReadOnlyList<string> offenders)
    {
        const int MaxShow = 8;
        var shown = offenders.Take(MaxShow).ToList();
        var list = string.Join("\n", shown.Select(o => "    • " + o));
        if (offenders.Count > MaxShow)
            list += $"\n    … 另有 {offenders.Count - MaxShow} 个";

        var text =
            "Spotlight Wallpaper Changer 无法启动。\n\n" +
            $"程序当前所在的文件夹不是独立文件夹，其中除了程序本体之外，还有 {offenders.Count} 个其它项目：\n\n" +
            list + "\n\n" +
            "为避免与其它文件混在一起（程序需要在自己的文件夹里生成 picture 图片文件夹和 autochangelog.txt 日志），\n" +
            "请完成以下操作后重新启动：\n\n" +
            "    1. 新建一个单独的文件夹（例如 D:\\SpotlightWallpaperChanger）\n" +
            "    2. 把本程序（SpotlightWallpaperChanger.exe）移动进去\n" +
            "    3. 再次双击运行\n\n" +
            "程序即将退出。";

        // 注意：此处刻意不写日志——该目录已被判定为不合适，
        // 不应在用户目录里留下 autochangelog.txt。
        NativeMessageBox.Show("需要独立的文件夹 — Spotlight Wallpaper Changer", text, warning: true);
    }
}
