using System;
using System.Linq;
using System.Net.Http;
using System.Threading.Tasks;
using Newtonsoft.Json.Linq;

namespace TinyShell;

/// <summary>
/// 更新清单格式：
/// { "version":"0.4.1", "url":"https://.../TinyShell.exe",
///   "sha256":"64位小写十六进制", "size":123456, "notes":"..." }
/// 自动更新必须提供 sha256；没有校验值的清单只允许手动下载。
/// </summary>
internal static class UpdateChecker
{
    public sealed record UpdateInfo(
        string Version,
        string Url,
        string? Notes,
        string? Sha256,
        long? Size);

    private static readonly HttpClient Http = CreateClient();

    private static HttpClient CreateClient()
    {
        var client = new HttpClient { Timeout = TimeSpan.FromSeconds(12) };
        client.DefaultRequestHeaders.Add("User-Agent", "TinyShell/update-check");
        return client;
    }

    public static async Task<UpdateInfo?> CheckAsync(string url)
    {
        if (!IsAllowedUrl(url, allowLocalHttp: true))
            throw new InvalidOperationException("更新地址必须是 https，或本机 http://127.0.0.1 调试地址");

        var json = await Http.GetStringAsync(url).ConfigureAwait(false);
        var root = JObject.Parse(json);

        var version = root.Value<string>("version");
        var link = root.Value<string>("url");
        var notes = root.Value<string>("notes");
        var sha = root.Value<string>("sha256");
        var size = root.Value<long?>("size");

        if (string.IsNullOrWhiteSpace(version) || string.IsNullOrWhiteSpace(link)) return null;
        if (!IsAllowedUrl(link!, allowLocalHttp: true)) return null;

        sha = string.IsNullOrWhiteSpace(sha) ? null : sha!.Trim().ToLowerInvariant();
        if (sha != null && !IsSha256(sha)) return null;

        return new UpdateInfo(version!.Trim(), link!.Trim(), notes, sha, size);
    }

    public static bool IsNewer(string remote, string local)
    {
        if (!Version.TryParse(remote, out var remoteVersion)) return false;
        if (!Version.TryParse(local, out var localVersion)) return false;
        return remoteVersion > localVersion;
    }

    public static bool IsAllowedUrl(string url, bool allowLocalHttp)
    {
        if (!Uri.TryCreate(url, UriKind.Absolute, out var uri)) return false;
        if (uri.Scheme == Uri.UriSchemeHttps) return true;
        return allowLocalHttp
               && uri.Scheme == Uri.UriSchemeHttp
               && (uri.Host == "127.0.0.1" || uri.Host.Equals("localhost", StringComparison.OrdinalIgnoreCase));
    }

    private static bool IsSha256(string value) =>
        value.Length == 64 && value.All(c =>
            (c >= '0' && c <= '9') || (c >= 'a' && c <= 'f'));
}
