using System;
using System.IO;
using System.Runtime.InteropServices;
using System.Text;

namespace SpotlightWallpaperChanger.Core;

/// <summary>
/// 开机自启动：在「启动」文件夹里创建一个指向本程序的 .lnk 快捷方式。
/// 快捷方式的参数决定自启动行为：
///   无参数        -> 正常显示主界面
///   --silent      -> 静默换一张壁纸后立即退出
/// </summary>
public static class AutoStartService
{
    public const string ShortcutName = "Spotlight Wallpaper Changer.lnk";

    /// <summary>静默模式命令行参数。</summary>
    public const string SilentArgument = "--silent";

    public static string StartupFolder =>
        Environment.GetFolderPath(Environment.SpecialFolder.Startup);

    public static string ShortcutPath => Path.Combine(StartupFolder, ShortcutName);

    public static bool ShortcutExists => File.Exists(ShortcutPath);

    public static string ArgumentsFor(string mode) =>
        string.Equals(mode, AppSettings.ModeWallpaperOnly, StringComparison.OrdinalIgnoreCase)
            ? SilentArgument
            : string.Empty;

    /// <summary>当前实际的自启动状态（以快捷方式是否存在为准）。</summary>
    public static bool IsEnabled => ShortcutExists;

    /// <summary>启用/禁用开机自启动；enabled=false 时删除快捷方式。</summary>
    public static bool Apply(bool enabled, string mode, out string message)
    {
        try
        {
            if (!enabled)
            {
                if (File.Exists(ShortcutPath))
                {
                    File.Delete(ShortcutPath);
                    AppLog.Info("已删除开机自启动快捷方式");
                }

                message = "已关闭开机自启动";
                return true;
            }

            string exe = Environment.ProcessPath
                         ?? Path.Combine(AppPaths.BaseDir, "SpotlightWallpaperChanger.exe");

            if (!File.Exists(exe))
            {
                message = "找不到程序自身路径，无法创建快捷方式";
                return false;
            }

            Directory.CreateDirectory(StartupFolder);
            string args = ArgumentsFor(mode);
            CreateShortcut(ShortcutPath, exe, args, AppPaths.BaseDir, exe);

            message = args.Length > 0
                ? "已启用开机自启动（后台静默换壁纸）"
                : "已启用开机自启动（显示主界面）";

            AppLog.Info($"{message} -> {ShortcutPath}");
            if (args.Length > 0) AppLog.Info($"    快捷方式参数：{args}");

            return true;
        }
        catch (Exception ex)
        {
            message = "设置开机自启动失败：" + ex.Message;
            AppLog.Error(message);
            return false;
        }
    }

    private static void CreateShortcut(
        string linkPath, string target, string arguments, string workingDirectory, string iconPath)
    {
        var link = (IShellLinkW)new ShellLink();

        try
        {
            link.SetPath(target);
            if (!string.IsNullOrEmpty(arguments)) link.SetArguments(arguments);
            if (!string.IsNullOrEmpty(workingDirectory)) link.SetWorkingDirectory(workingDirectory);
            link.SetIconLocation(iconPath, 0);
            link.SetDescription("Spotlight Wallpaper Changer 开机自动更新壁纸");

            ((IPersistFile)link).Save(linkPath, true);
        }
        finally
        {
            Marshal.ReleaseComObject(link);
        }
    }

    // ---------------- COM 互操作 ----------------

    [ComImport]
    [Guid("00021401-0000-0000-C000-000000000046")]
    private class ShellLink
    {
    }

    [ComImport]
    [InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
    [Guid("000214F9-0000-0000-C000-000000000046")]
    private interface IShellLinkW
    {
        void GetPath([Out, MarshalAs(UnmanagedType.LPWStr)] StringBuilder pszFile, int cch,
            IntPtr pfd, uint fFlags);

        void GetIDList(out IntPtr ppidl);
        void SetIDList(IntPtr pidl);

        void GetDescription([Out, MarshalAs(UnmanagedType.LPWStr)] StringBuilder pszName, int cch);
        void SetDescription([MarshalAs(UnmanagedType.LPWStr)] string pszName);

        void GetWorkingDirectory([Out, MarshalAs(UnmanagedType.LPWStr)] StringBuilder pszDir, int cch);
        void SetWorkingDirectory([MarshalAs(UnmanagedType.LPWStr)] string pszDir);

        void GetArguments([Out, MarshalAs(UnmanagedType.LPWStr)] StringBuilder pszArgs, int cch);
        void SetArguments([MarshalAs(UnmanagedType.LPWStr)] string pszArgs);

        void GetHotkey(out short pwHotkey);
        void SetHotkey(short wHotkey);

        void GetShowCmd(out int piShowCmd);
        void SetShowCmd(int iShowCmd);

        void GetIconLocation([Out, MarshalAs(UnmanagedType.LPWStr)] StringBuilder pszIconPath,
            int cch, out int piIcon);
        void SetIconLocation([MarshalAs(UnmanagedType.LPWStr)] string pszIconPath, int iIcon);

        void SetRelativePath([MarshalAs(UnmanagedType.LPWStr)] string pszPathRel, uint dwReserved);
        void Resolve(IntPtr hwnd, uint fFlags);

        void SetPath([MarshalAs(UnmanagedType.LPWStr)] string pszFile);
    }

    [ComImport]
    [InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
    [Guid("0000010b-0000-0000-C000-000000000046")]
    private interface IPersistFile
    {
        void GetClassID(out Guid pClassID);

        [PreserveSig]
        int IsDirty();

        void Load([MarshalAs(UnmanagedType.LPWStr)] string pszFileName, uint dwMode);

        void Save([MarshalAs(UnmanagedType.LPWStr)] string pszFileName,
            [MarshalAs(UnmanagedType.Bool)] bool fRemember);

        void SaveCompleted([MarshalAs(UnmanagedType.LPWStr)] string pszFileName);

        void GetCurFile([MarshalAs(UnmanagedType.LPWStr)] out string ppszFileName);
    }
}
