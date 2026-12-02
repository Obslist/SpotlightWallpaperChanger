using System;
using System.Collections.Generic;
using System.Net;
using System.Net.Sockets;
using System.Runtime.InteropServices;
using System.Threading;
using System.Threading.Tasks;

namespace SpotlightWallpaperChanger.Core;

public sealed record TimeSyncResult(
    bool Success,
    TimeSpan Offset,
    DateTime LocalTime,
    bool SystemClockUpdated,
    string Message);

/// <summary>
/// 通过 SNTP(UDP 123) 向 time.windows.com 校准时间。
/// 主板电池没电导致系统时间错乱时：
///   - 若程序有管理员权限，直接修正系统时钟；
///   - 否则退化为“仅修正本程序内部时钟”，保证图片命名/日志的日期依然正确。
/// </summary>
public static class TimeSync
{
    public const string DefaultServer = "time.windows.com";

    // Windows 纪元(1900-01-01) 与 Unix/DateTime 纪元的差值
    private static readonly DateTime NtpEpoch = new(1900, 1, 1, 0, 0, 0, DateTimeKind.Utc);

    /// <summary>最多重试 3 次；网络抖动时总有一次能成功。</summary>
    public static async Task<TimeSyncResult> SyncAsync(
        string server = DefaultServer,
        int timeoutMs = 6000,
        CancellationToken ct = default)
    {
        var failures = new List<string>();

        for (int attempt = 1; attempt <= 3; attempt++)
        {
            TimeSyncResult r = await TryOnceAsync(server, timeoutMs, ct).ConfigureAwait(false);
            if (r.Success) return r;

            failures.Add($"第 {attempt} 次：{r.Message}");

            if (attempt < 3)
            {
                try { await Task.Delay(700, ct).ConfigureAwait(false); }
                catch (OperationCanceledException) { break; }
            }
        }

        return Fail(string.Join("；", failures));
    }

    private static async Task<TimeSyncResult> TryOnceAsync(
        string server,
        int timeoutMs,
        CancellationToken ct)
    {
        try
        {
            IPAddress ip = await ResolveAsync(server, ct).ConfigureAwait(false);

            byte[] request = new byte[48];
            request[0] = 0x1B; // LI=0, VN=3, Mode=3 (client)

            using var udp = new UdpClient(AddressFamily.InterNetwork);
            var endpoint = new IPEndPoint(ip, 123);

            await udp.SendAsync(request, request.Length, endpoint).ConfigureAwait(false);

            using var cts = CancellationTokenSource.CreateLinkedTokenSource(ct);
            cts.CancelAfter(timeoutMs);
            UdpReceiveResult recv = await udp.ReceiveAsync(cts.Token).ConfigureAwait(false);

            byte[] data = recv.Buffer;
            if (data.Length < 48)
                return Fail($"服务器返回的数据长度异常（{data.Length} 字节）");

            // Transmit Timestamp 位于偏移 40，8 字节：前 4 字节为整秒，后 4 字节为小数
            long seconds = ((long)data[40] << 24) | ((long)data[41] << 16) | ((long)data[42] << 8) | data[43];
            long fraction = ((long)data[44] << 24) | ((long)data[45] << 16) | ((long)data[46] << 8) | data[47];

            if (seconds == 0)
                return Fail("服务器返回的时间戳为 0");

            DateTime networkUtc = NtpEpoch
                .AddSeconds(seconds)
                .AddTicks(fraction * TimeSpan.TicksPerSecond / 0x100000000L);

            TimeSpan offset = networkUtc - DateTime.UtcNow;

            // 尝试修正系统时钟（需要管理员权限）
            bool applied = false;
            string applyNote;
            try
            {
                var st = ToSystemTime(networkUtc);
                applied = SetSystemTime(ref st);
                applyNote = applied
                    ? "系统时钟已修正"
                    : $"未获授权修改系统时钟（错误码 {Marshal.GetLastWin32Error()}），已改为仅修正本程序时钟";
            }
            catch (Exception ex)
            {
                applyNote = $"修正系统时钟失败：{ex.Message}，已改为仅修正本程序时钟";
            }

            string sign = offset >= TimeSpan.Zero ? "+" : "-";
            string msg = $"与 {server} 校准成功，偏差 {sign}{offset.Duration():hh\\:mm\\:ss\\.fff}；{applyNote}";

            return new TimeSyncResult(true, offset, networkUtc.ToLocalTime(), applied, msg);
        }
        catch (OperationCanceledException)
        {
            return Fail($"连接 {server} 超时（{timeoutMs} ms）");
        }
        catch (Exception ex)
        {
            return Fail($"校准失败：{ex.Message}");
        }
    }

    private static TimeSyncResult Fail(string message)
        => new(false, TimeSpan.Zero, Clock.Now, false, message);

    private static async Task<IPAddress> ResolveAsync(string host, CancellationToken ct)
    {
        if (IPAddress.TryParse(host, out var direct))
            return direct;

        IPAddress[] all = await Dns.GetHostAddressesAsync(host, ct).ConfigureAwait(false);
        foreach (var a in all)
            if (a.AddressFamily == AddressFamily.InterNetwork)
                return a;

        if (all.Length > 0) return all[0];
        throw new SocketException((int)SocketError.HostNotFound);
    }

    // ---------------- Win32 ----------------

    [StructLayout(LayoutKind.Sequential)]
    private struct SYSTEMTIME
    {
        public ushort wYear, wMonth, wDayOfWeek, wDay;
        public ushort wHour, wMinute, wSecond, wMilliseconds;
    }

    [DllImport("kernel32.dll", SetLastError = true)]
    private static extern bool SetSystemTime(ref SYSTEMTIME st);

    private static SYSTEMTIME ToSystemTime(DateTime utc) => new()
    {
        wYear = (ushort)utc.Year,
        wMonth = (ushort)utc.Month,
        wDayOfWeek = (ushort)utc.DayOfWeek,
        wDay = (ushort)utc.Day,
        wHour = (ushort)utc.Hour,
        wMinute = (ushort)utc.Minute,
        wSecond = (ushort)utc.Second,
        wMilliseconds = (ushort)utc.Millisecond,
    };
}
