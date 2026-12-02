using System;
using System.Collections.Generic;
using Avalonia;
using SpotlightWallpaperChanger.Core;

namespace SpotlightWallpaperChanger;

internal static class Program
{
    /// <summary>
    /// 启动流程（严格按需求顺序）：
    ///   1. 检查程序是否位于独立文件夹；不独立 -> 提示 + 退出
    ///   2. 生成 picture 文件夹 与 autochangelog.txt
    ///   3. 若带 --silent：后台静默换一张壁纸后立即退出（开机自启动「仅更新壁纸」模式）
    ///      否则进入主界面（时间校准、图片下载在界面内异步进行）
    /// </summary>
    [STAThread]
    public static void Main(string[] args)
    {
        // ---------- 第 1 步：独立文件夹检查 ----------
        bool skipGuard =
#if DEBUG
            true;   // 调试构建（dotnet run）时产物是一堆 dll，跳过检查以便开发
#else
            Environment.GetEnvironmentVariable("SWC_SKIP_GUARD") == "1";
#endif

        if (!skipGuard && !FolderGuard.IsIsolated(out List<string> offenders))
        {
            FolderGuard.ShowNotIsolatedPrompt(offenders);
            return; // 直接退出
        }

        // ---------- 第 2 步：初始化目录与日志 ----------
        try
        {
            AppPaths.EnsureInitialized();
        }
        catch (Exception ex)
        {
            NativeMessageBox.Show(
                "初始化失败",
                $"无法创建 picture 文件夹或 autochangelog.txt：\n{ex.Message}\n\n请检查程序所在文件夹的写入权限。");
            return;
        }

        // ---------- 静默模式：不显示界面，换完壁纸立即退出 ----------
        if (IsSilent(args))
        {
            Environment.ExitCode = SilentRunner.Run();
            return;
        }

        AppLog.Info("=========== 程序启动 ===========");
        AppLog.Info($"程序目录: {AppPaths.BaseDir}");

        // ---------- 第 3 步：主界面 ----------
        BuildAvaloniaApp().StartWithClassicDesktopLifetime(args);
    }

    private static bool IsSilent(string[] args)
    {
        foreach (string a in args)
        {
            if (string.Equals(a, AutoStartService.SilentArgument, StringComparison.OrdinalIgnoreCase))
                return true;
        }

        return false;
    }

    public static AppBuilder BuildAvaloniaApp()
        => AppBuilder.Configure<App>()
            .UsePlatformDetect()
            .LogToTrace();
}
