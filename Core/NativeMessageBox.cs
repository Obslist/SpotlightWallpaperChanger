using System;
using System.Runtime.InteropServices;

namespace SpotlightWallpaperChanger.Core;

/// <summary>不依赖 UI 框架的原生消息框，用于 Avalonia 启动之前的提示。</summary>
internal static class NativeMessageBox
{
    private const uint MB_OK = 0x00000000;
    private const uint MB_ICONERROR = 0x00000010;
    private const uint MB_ICONWARNING = 0x00000030;
    private const uint MB_TOPMOST = 0x00040000;

    [DllImport("user32.dll", CharSet = CharSet.Unicode, SetLastError = false)]
    private static extern int MessageBoxW(IntPtr hWnd, string text, string caption, uint type);

    public static void Show(string caption, string text, bool warning = false)
    {
        uint type = MB_OK | MB_TOPMOST | (warning ? MB_ICONWARNING : MB_ICONERROR);
        MessageBoxW(IntPtr.Zero, text, caption, type);
    }
}
