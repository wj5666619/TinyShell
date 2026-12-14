using System;
using System.Collections.Generic;
using System.Linq;
using System.Net;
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
        long? Size,
        IReadOnlyList<string> DownloadUrls);

    public sealed record UpdateCheckResult(
        UpdateInfo? Info,
        string? SourceUrl,
        IReadOnlyList<string> Attempts);

    public sealed class UpdateCheckException : Exception
    {
        public UpdateCheckException(IReadOnlyList<string> attempts)
            : base(BuildMessage(attempts))
        {
            Attempts = attempts;
        }

        public IReadOnlyList<string> Attempts { get; }

        public string ShortMessage => $"所有 {Attempts.Count} 个更新源均不可用";

        private static string BuildMessage(IReadOnlyList<string> attempts)
        {
            if (attempts.Count == 0) return "更新检查失败：没有可用的更新地址。";
            return "更新检查失败，已尝试以下地址：\n\n" + string.Join("\n", attempts);
        }
    }

    private const string WindowsPlatform = "windows-x64";

    private static readonly HttpClient Http = CreateClient();

    private static HttpClient CreateClient()
    {
        var client = new HttpClient { Timeout = TimeSpan.FromSeconds(12) };
        client.DefaultRequestHeaders.Add("User-Agent", "TinyShell/update-check");
        return client;
    }

    public static Task<UpdateCheckResult> CheckAsync(string url, string? localVersion = null) =>
        CheckAsync(new[] { url }, localVersion);

    /// <summary>
    /// 并行请求所有清单地址，哪个先返回合法清单就用哪个；全部失败时抛出带逐项原因的异常。
    /// 不同网络下 Pages / jsDelivr 的快慢并不固定，串行等待第一个源超时会让用户白等 12 秒。
    /// 传入 localVersion 时，版本低于当前版本的清单会被忽略：CDN 分支缓存可能仍返回上一版，
    /// 不能让这种过期清单抢在正常源前面结束检查。
    /// </summary>
    public static async Task<UpdateCheckResult> CheckAsync(
        IReadOnlyList<string> urls,
        string? localVersion = null)
    {
        if (urls == null || urls.Count == 0)
            throw new ArgumentException("没有配置更新地址", nameof(urls));

        var local = ParseVersion(localVersion);
        var attempts = new List<string>();
        var pending = new Dictionary<Task<UpdateInfo?>, string>();
        var stale = false;
        foreach (var raw in urls)
        {
            var url = raw?.Trim() ?? "";
            if (url.Length == 0) continue;
            if (!IsAllowedUrl(url, allowLocalHttp: true))
            {
                attempts.Add($"{DisplayUrl(url)}：不是允许的 https 地址");
                continue;
            }
            if (pending.Values.Contains(url, StringComparer.OrdinalIgnoreCase)) continue;
            pending[CheckOneAsync(url)] = url;
        }

        if (pending.Count == 0)
            throw new UpdateCheckException(attempts);

        try
        {
            while (pending.Count > 0)
            {
                var done = await Task.WhenAny(pending.Keys).ConfigureAwait(false);
                var url = pending[done];
                pending.Remove(done);

                try
                {
                    var info = await done.ConfigureAwait(false);
                    if (info == null)
                        throw new InvalidOperationException("清单缺少 version/url，或字段不合法");

                    if (local != null && ParseVersion(info.Version) is Version remote && remote < local)
                    {
                        attempts.Add($"{DisplayUrl(url)}：清单版本 {info.Version} 低于当前 {localVersion}，已忽略");
                        Log.Write($"update check source stale: {url}: {info.Version} < {localVersion}");
                        stale = true;
                        continue;
                    }

                    Log.Write($"update check source ok: {url}");
                    return new UpdateCheckResult(info, url, attempts);
                }
                catch (Exception ex)
                {
                    var reason = $"{DisplayUrl(url)}：{Friendly(ex)}";
                    attempts.Add(reason);
                    Log.Write($"update check source failed: {url}: {ex.GetType().Name}: {ex.Message}");
                }
            }
        }
        finally
        {
            // 已经有一个源成功时，其余请求可能还在跑；观察异常，避免未处理任务。
            foreach (var task in pending.Keys)
            {
                _ = task.ContinueWith(t => { var ignored = t.Exception; }, TaskScheduler.Default);
            }
        }

        // 只要有一个源拿到了合法清单、而且版本不比本地新，就说明已经没有更新。
        // 其余源被墙/超时不算“更新失败”，更不能因此弹出“所有源均不可用”。
        if (stale)
        {
            Log.Write("update check: local build is up to date, ignore unreachable sources");
            return new UpdateCheckResult(null, null, attempts);
        }

        throw new UpdateCheckException(attempts);
    }

    private static Version? ParseVersion(string? value) =>
        Version.TryParse(value, out var version) ? version : null;

    private static async Task<UpdateInfo?> CheckOneAsync(string url)
    {
        if (!IsAllowedUrl(url, allowLocalHttp: true))
            throw new InvalidOperationException("必须是 https，或本机 http://127.0.0.1 调试地址");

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
        JArray? downloadArray;
        if (platform != null)
        {
            version = platform.Value<string>("version");
            link = platform.Value<string>("url");
            notes = platform.Value<string>("notes") ?? root.Value<string>("notes");
            sha = platform.Value<string>("sha256");
            size = platform.Value<long?>("size");
            downloadArray = platform["downloadUrls"] as JArray;
        }
        else
        {
            version = root.Value<string>("version");
            link = root.Value<string>("url");
            notes = root.Value<string>("notes");
            sha = root.Value<string>("sha256");
            size = root.Value<long?>("size");
            downloadArray = root["downloadUrls"] as JArray;
        }

        if (string.IsNullOrWhiteSpace(version) || string.IsNullOrWhiteSpace(link)) return null;
        if (!IsAllowedUrl(link!, allowLocalHttp: true)) return null;

        sha = string.IsNullOrWhiteSpace(sha) ? null : sha!.Trim().ToLowerInvariant();
        if (sha != null && !IsSha256(sha)) return null;
        if (platform != null && sha == null) return null;
        if (size.HasValue && size.Value <= 0) return null;
        if (platform != null && !size.HasValue) return null;

        var downloads = new List<string>();
        if (downloadArray != null)
        {
            foreach (var token in downloadArray)
            {
                var candidate = token?.ToString().Trim() ?? "";
                if (candidate.Length == 0) continue;
                if (!IsAllowedUrl(candidate, allowLocalHttp: true))
                {
                    Log.Write("update manifest ignored invalid download url: " + candidate);
                    continue;
                }
                if (!downloads.Contains(candidate, StringComparer.OrdinalIgnoreCase))
                    downloads.Add(candidate);
            }
        }
        var primary = link!.Trim();
        if (!downloads.Contains(primary, StringComparer.OrdinalIgnoreCase))
            downloads.Add(primary);
        if (downloads.Count == 0) downloads.Add(primary);

        return new UpdateInfo(version!.Trim(), primary, notes, sha, size, downloads);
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

    private static string DisplayUrl(string url)
    {
        if (!Uri.TryCreate(url, UriKind.Absolute, out var uri)) return url;
        var host = uri.IsDefaultPort ? uri.Host : uri.Host + ":" + uri.Port;
        return host + uri.AbsolutePath;
    }

    private static string Friendly(Exception ex)
    {
        if (ex is TaskCanceledException) return "请求超时";
        if (ex is HttpRequestException http)
            return "网络错误：" + Detail(http);
        if (ex is WebException web)
            return "网络错误：" + Detail(web);
        return ex.Message;
    }

    private static string Detail(Exception ex)
    {
        var inner = ex.InnerException?.Message;
        return string.IsNullOrWhiteSpace(inner) ? ex.Message : inner!;
    }

    private static bool IsSha256(string value) =>
        value.Length == 64 && value.All(c =>
            (c >= '0' && c <= '9') || (c >= 'a' && c <= 'f'));
}
