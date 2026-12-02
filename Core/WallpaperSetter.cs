using System;
using System.IO;
using Microsoft.Win32;
using System.Runtime.InteropServices;

namespace SpotlightWallpaperChanger.Core;

/// <summary>调用 SystemParametersInfo 切换桌面壁纸。</summary>
public static class WallpaperSetter
{
    private const uint SPI_SETDESKWALLPAPER = 0x0014;
    private const uint SPIF_UPDATEINIFILE = 0x01;
    private const uint SPIF_SENDWININICHANGE = 0x02;

    [DllImport("user32.dll", CharSet = CharSet.Unicode, SetLastError = true)]
    private static extern int SystemParametersInfoW(uint uAction, uint uParam, string lpvParam, uint fuWinIni);

    /// <summary>把指定图片设为壁纸（填充模式）。</summary>
    public static bool Set(string imagePath)
    {
        if (!File.Exists(imagePath))
            throw new FileNotFoundException("图片不存在", imagePath);

        // 壁纸铺放方式：10 = 填充(Fill)
        try
        {
            using RegistryKey key = Registry.CurrentUser.OpenSubKey(
                @"Control Panel\Desktop", writable: true)
                ?? Registry.CurrentUser.CreateSubKey(@"Control Panel\Desktop");
            key.SetValue("WallpaperStyle", "10", RegistryValueKind.String);
            key.SetValue("TileWallpaper", "0", RegistryValueKind.String);
        }
        catch
        {
            // 改注册表失败不影响设壁纸本身
        }

        int ok = SystemParametersInfoW(
            SPI_SETDESKWALLPAPER, 0, imagePath,
            SPIF_UPDATEINIFILE | SPIF_SENDWININICHANGE);

        return ok != 0;
    }
}
