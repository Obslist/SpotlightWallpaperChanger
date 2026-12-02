using System;
using System.Collections.Generic;
using System.Net.Http;
using System.Text.Json;
using System.Threading;
using System.Threading.Tasks;

namespace SpotlightWallpaperChanger.Core;

public sealed record SpotlightCandidate(string Url, string Title, string Copyright, string Description);

/// <summary>
/// 读取 Windows 聚焦(Spotlight) 图片。
///
/// 说明：Microsoft Learn 上「Configure Windows spotlight」只说明该功能与相关策略，
/// 并没有公开的图片下载 API。Windows 桌面聚焦自身调用的是
///   https://fd.api.iris.microsoft.com/v4/api/selection?placement=...&amp;country=..&amp;locale=..
/// 该接口单次只返回 1 张（3840×2160）。因此这里轮询多个国家/语言区域，
/// 去重后凑齐当日需要的张数（默认 3 张），这与聚焦“每天换图”的行为一致。
/// </summary>
public static class SpotlightClient
{
    private const string Endpoint =
        "https://fd.api.iris.microsoft.com/v4/api/selection" +
        "?placement=88000820&aid=1395760786&oem=dl&fmt=json&country={0}&locale={1}";

    private static readonly (string Country, string Locale)[] Regions =
    {
        ("cn", "zh-cn"),
        ("us", "en-us"),
        ("jp", "ja-jp"),
        ("gb", "en-gb"),
        ("de", "de-de"),
        ("fr", "fr-fr"),
        ("au", "en-au"),
        ("ca", "en-ca"),
        ("it", "it-it"),
    };

    private static readonly HttpClient Http = CreateClient();

    private static HttpClient CreateClient()
    {
        var client = new HttpClient { Timeout = TimeSpan.FromSeconds(40) };
        client.DefaultRequestHeaders.TryAddWithoutValidation(
            "User-Agent",
            "Mozilla/5.0 (Windows NT 10.0; Win64; x64) AppleWebKit/537.36 " +
            "(KHTML, like Gecko) Chrome/120.0.0.0 Safari/537.36 Edg/120.0.0.0");
        client.DefaultRequestHeaders.TryAddWithoutValidation("Accept", "application/json");
        return client;
    }

    /// <summary>取回最多 want 个不重复的聚焦图片信息。</summary>
    public static async Task<List<SpotlightCandidate>> FetchCandidatesAsync(
        int want, CancellationToken ct = default)
    {
        var result = new List<SpotlightCandidate>();
        var seen = new HashSet<string>(StringComparer.OrdinalIgnoreCase);

        foreach (var (country, locale) in Regions)
        {
            if (result.Count >= want) break;

            string url = string.Format(Endpoint, country, locale);
            try
            {
                string json = await Http.GetStringAsync(url, ct).ConfigureAwait(false);
                using JsonDocument doc = JsonDocument.Parse(json);

                if (!doc.RootElement.TryGetProperty("ad", out JsonElement ad)) continue;
                if (!ad.TryGetProperty("landscapeImage", out JsonElement landscape)) continue;
                if (!landscape.TryGetProperty("asset", out JsonElement assetEl)) continue;

                string? asset = assetEl.GetString();
                if (string.IsNullOrWhiteSpace(asset)) continue;

                string fileName = asset.Split('/')[^1];
                if (!seen.Add(fileName)) continue;   // 不同区域可能返回同一张

                result.Add(new SpotlightCandidate(
                    Url: asset,
                    Title: GetString(ad, "title"),
                    Copyright: GetString(ad, "copyright"),
                    Description: GetString(ad, "description")));

                AppLog.Info($"聚焦候选[{country}]：{GetString(ad, "title")}");
            }
            catch (OperationCanceledException)
            {
                throw;
            }
            catch (Exception ex)
            {
                AppLog.Warn($"聚焦接口 region={country} 失败：{ex.Message}");
            }
        }

        return result;
    }

    public static async Task<byte[]> DownloadAsync(string url, CancellationToken ct = default)
        => await Http.GetByteArrayAsync(url, ct).ConfigureAwait(false);

    private static string GetString(JsonElement parent, string name)
        => parent.TryGetProperty(name, out JsonElement el) && el.ValueKind == JsonValueKind.String
            ? (el.GetString() ?? string.Empty)
            : string.Empty;
}
