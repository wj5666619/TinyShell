using System;
using System.Linq;
using System.Net.Http;
using System.Threading.Tasks;
using Newtonsoft.Json.Linq;

namespace TinyShell;

/// <summary>
/// 更新清单格式：
/// 旧版：{ "version":"0.4.1", "url":"https://.../TinyShell.exe",
///        "sha256":"64位小写十六进制", "size":123456, "notes":"..." }
/// 1.0：{ "version":"1.0.0", "platforms":{ "windows-x64":{...} } }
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

    private const string WindowsPlatform = "windows-x64";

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

        // 1.0 清单优先按平台取资产；旧清单没有 platforms，继续读顶层字段。
        // 平台条目一旦存在，就必须自带 version/url/sha256/size，不能拿顶层
        // 的旧 Windows 资产哈希去配新 URL。
        var platform = root["platforms"]?[WindowsPlatform] as JObject;
        string? version;
        string? link;
        string? notes;
        string? sha;
        long? size;
        if (platform != null)
        {
            version = platform.Value<string>("version");
            link = platform.Value<string>("url");
            notes = platform.Value<string>("notes") ?? root.Value<string>("notes");
            sha = platform.Value<string>("sha256");
            size = platform.Value<long?>("size");
        }
        else
        {
            version = root.Value<string>("version");
            link = root.Value<string>("url");
            notes = root.Value<string>("notes");
            sha = root.Value<string>("sha256");
            size = root.Value<long?>("size");
        }

        if (string.IsNullOrWhiteSpace(version) || string.IsNullOrWhiteSpace(link)) return null;
        if (!IsAllowedUrl(link!, allowLocalHttp: true)) return null;

        sha = string.IsNullOrWhiteSpace(sha) ? null : sha!.Trim().ToLowerInvariant();
        if (sha != null && !IsSha256(sha)) return null;
        if (platform != null && sha == null) return null;
        if (size.HasValue && size.Value <= 0) return null;
        if (platform != null && !size.HasValue) return null;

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
