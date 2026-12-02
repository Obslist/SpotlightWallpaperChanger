using System;
using System.IO;

namespace SpotlightWallpaperChanger.Core;

/// <summary>程序运行所需的路径。全部相对于程序自身所在目录。</summary>
public static class AppPaths
{
    /// <summary>程序所在目录（发布为单文件时即 exe 所在目录）。</summary>
    public static string BaseDir { get; } =
        AppContext.BaseDirectory.TrimEnd(Path.DirectorySeparatorChar, Path.AltDirectorySeparatorChar);

    public static string PictureDir => Path.Combine(BaseDir, "picture");

    public static string LogPath => Path.Combine(BaseDir, "autochangelog.txt");

    /// <summary>用户设置（开机自启动等）。</summary>
    public static string SettingsPath => Path.Combine(BaseDir, "settings.json");

    /// <summary>生成 picture 文件夹 与 autochangelog.txt。</summary>
    public static void EnsureInitialized()
    {
        Directory.CreateDirectory(PictureDir);

        if (!File.Exists(LogPath))
        {
            // 用带 BOM 的 UTF-8：Windows 记事本 / PowerShell 5.1 才能正确识别中文
            File.WriteAllText(LogPath,
                $"# Spotlight Wallpaper Changer 运行日志\r\n" +
                $"# 创建时间: {DateTime.Now:yyyy-MM-dd HH:mm:ss}\r\n" +
                $"# 本文件记录时间校准、图片下载与壁纸切换情况。\r\n\r\n",
                new System.Text.UTF8Encoding(true));
        }
    }
}
