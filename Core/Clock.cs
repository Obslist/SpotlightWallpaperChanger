using System;
using System.Threading;

namespace SpotlightWallpaperChanger.Core;

/// <summary>
/// 应用内部时钟。主板电池失效导致系统时间错乱时，
/// 由时间校准得到的偏移量来修正——这样即使拿不到管理员权限改系统时钟，
/// 程序内部的日期（用于图片命名、日志）依然是正确的。
/// </summary>
public static class Clock
{
    private static long _offsetTicks;

    public static bool Synced { get; private set; }

    public static TimeSpan Offset => TimeSpan.FromTicks(Interlocked.Read(ref _offsetTicks));

    public static DateTime Now => DateTime.Now + Offset;

    public static DateTime UtcNow => DateTime.UtcNow + Offset;

    public static void ApplyOffset(TimeSpan offset)
    {
        Interlocked.Exchange(ref _offsetTicks, offset.Ticks);
        Synced = true;
    }

    public static void Reset()
    {
        Interlocked.Exchange(ref _offsetTicks, 0);
        Synced = false;
    }
}
