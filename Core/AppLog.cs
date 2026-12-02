using System;
using System.IO;
using System.Text;

namespace SpotlightWallpaperChanger.Core;

/// <summary>写入程序目录下的 autochangelog.txt。</summary>
public static class AppLog
{
    private static readonly object Gate = new();
    private static readonly UTF8Encoding Utf8 = new(true);   // 带 BOM，记事本才不乱码

    public static void Info(string message) => Write("INFO", message);
    public static void Warn(string message) => Write("WARN", message);
    public static void Error(string message) => Write("ERR ", message);

    private static void Write(string level, string message)
    {
        var line = $"[{Clock.Now:yyyy-MM-dd HH:mm:ss}] {level} {message}";
        try
        {
            lock (Gate)
            {
                File.AppendAllText(AppPaths.LogPath, line + Environment.NewLine, Utf8);
            }
        }
        catch
        {
            // 日志失败不能影响主流程
        }

        System.Diagnostics.Debug.WriteLine(line);
    }
}
