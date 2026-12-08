using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Net;
using System.Net.Http;
using System.Security.Cryptography;
using System.Text;
using System.Threading.Tasks;
using Newtonsoft.Json;
using Newtonsoft.Json.Linq;

namespace TinyShell;

public sealed class SyncConfigView
{
    [JsonProperty("url")]
    public string Url { get; set; } = "";

    [JsonProperty("userName")]
    public string UserName { get; set; } = "";

    [JsonProperty("hasPassword")]
    public bool HasPassword { get; set; }

    [JsonProperty("lastSyncAt")]
    public string? LastSyncAt { get; set; }
}

public sealed class SyncPackage
{
    public int Schema { get; set; } = 2;
    public string DeviceId { get; set; } = "";
    public string UpdatedAt { get; set; } = "";
    public List<JObject> Tools { get; set; } = new();
}

public sealed class SyncOutcome
{
    public int Added { get; set; }
    public int Updated { get; set; }
    public int Deleted { get; set; }
    public int Total { get; set; }
    public int Conflicts { get; set; }
    public List<string> ConflictIds { get; set; } = new();
    public string? HistoryId { get; set; }
    public string LastSyncAt { get; set; } = "";
}

public sealed class SyncHistoryEntry
{
    public string Id { get; set; } = "";
    public string At { get; set; } = "";
    public string Kind { get; set; } = "merged";
    public int Count { get; set; }
    public string DeviceId { get; set; } = "";
}

/// <summary>
/// WebDAV 配置同步：只同步工具卡片，不同步 Cookie、窗口位置和本机绝对路径。
/// 工具按 id 合并，删除用墓碑保留 30 天；写入冲突最多重试两次。
/// </summary>
public sealed class SyncService
{
    private const string ConfigFile = "sync-config.json";
    private const string SecretFile = "sync-secret.bin";
    private const string StateFile = "sync-state.json";
    private const string EntropyText = "TinyShell.Sync.v1";
    private const int TombstoneDays = 30;
    private const int MaxAttempts = 3;

    private readonly string _dataDir;

    public SyncService(string dataDir)
    {
        _dataDir = dataDir;
        Directory.CreateDirectory(_dataDir);
        ServicePointManager.SecurityProtocol |= SecurityProtocolType.Tls12;
    }

    private string ConfigPath => Path.Combine(_dataDir, ConfigFile);
    private string SecretPath => Path.Combine(_dataDir, SecretFile);
    private string StatePath => Path.Combine(_dataDir, StateFile);

    public SyncConfigView GetConfigView()
    {
        var config = LoadConfig();
        var secret = ReadSecret();
        return new SyncConfigView
        {
            Url = config.Url ?? "",
            UserName = string.IsNullOrWhiteSpace(config.UserName) ? (secret?.UserName ?? "") : config.UserName!,
            HasPassword = !string.IsNullOrEmpty(secret?.Password),
            LastSyncAt = config.LastSyncAt
        };
    }

    public SyncConfigView SaveConfig(string? url, string? userName, string? password)
    {
        url = (url ?? "").Trim();
        if (!IsAllowedUrl(url))
            throw new InvalidOperationException("WebDAV 地址必须是 https，或本机 http://127.0.0.1 / localhost");

        var config = LoadConfig();
        config.Url = url;
        config.UserName = (userName ?? "").Trim();

        if (!string.IsNullOrEmpty(password))
        {
            SaveSecret(config.UserName, password!);
        }
        else
        {
            var existing = ReadSecret();
            if (existing != null && !string.Equals(existing.UserName, config.UserName, StringComparison.Ordinal))
            {
                SaveSecret(config.UserName, existing.Password);
            }
        }

        SaveConfigFile(config);
        Log.Write("sync config saved: " + config.Url);
        return GetConfigView();
    }

    public async Task<SyncOutcome> SyncAsync(ToolCatalog catalog, string toolsPath)
    {
        var config = LoadConfig();
        if (!IsAllowedUrl(config.Url ?? ""))
            throw new InvalidOperationException("还没有配置 WebDAV 同步地址");
        if (string.IsNullOrWhiteSpace(toolsPath))
            throw new InvalidOperationException("当前工具库没有可写入的路径");

        var secret = ReadSecret();
        var state = LoadState();
        var firstSync = state.Tools.Count == 0;
        var stamp = DateTime.UtcNow.ToString("o", CultureInfo.InvariantCulture);
        catalog.Validate();

        using var http = CreateHttpClient(config, secret);
        for (var attempt = 1; attempt <= MaxAttempts; attempt++)
        {
            var remote = await GetRemoteAsync(http, config.Url!);
            var local = BuildLocalPackage(catalog, state, stamp);

            var merged = Merge(local, remote?.Package, firstSync, catalog, state.LastSyncAt);
            var put = await PutRemoteAsync(http, config.Url!, merged.Package, remote?.ETag);
            if (put == HttpStatusCode.PreconditionFailed)
            {
                Log.Write("sync conflict (412), retrying: " + attempt);
                await Task.Delay(150);
                continue;
            }
            if ((int)put < 200 || (int)put >= 300)
                throw new InvalidOperationException("WebDAV 写入失败（" + (int)put + "）");

            catalog.Tools = merged.Tools;
            catalog.Validate();
            catalog.Save(toolsPath);

            state.Tools = merged.State;
            state.LastSyncAt = stamp;
            SaveState(state);

            var historyId = SaveHistory(merged.Package, "merged");
            if (remote?.Package != null) SaveHistory(remote.Package, "remote");

            var outcome = new SyncOutcome
            {
                Added = merged.Added,
                Updated = merged.Updated,
                Deleted = merged.Deleted,
                Total = catalog.Tools.Count,
                Conflicts = merged.Conflicts,
                ConflictIds = merged.ConflictIds,
                HistoryId = historyId,
                LastSyncAt = stamp
            };
            Log.Write($"sync done: +{outcome.Added} ~{outcome.Updated} -{outcome.Deleted} total={outcome.Total}");
            return outcome;
        }

        throw new InvalidOperationException("同步冲突重试 3 次仍失败，请稍后再试");
    }

    // ───────────────────────── 同步历史 ─────────────────────────

    private string HistoryDir => Path.Combine(_dataDir, "sync-history");
    private string HistoryIndexPath => Path.Combine(_dataDir, "sync-history.json");

    public List<SyncHistoryEntry> History()
    {
        try
        {
            if (!File.Exists(HistoryIndexPath)) return new List<SyncHistoryEntry>();
            return JsonConvert.DeserializeObject<List<SyncHistoryEntry>>(
                File.ReadAllText(HistoryIndexPath), AppConfig.JsonSettings) ?? new List<SyncHistoryEntry>();
        }
        catch (Exception ex)
        {
            Log.Write("sync history load failed: " + ex.Message);
            return new List<SyncHistoryEntry>();
        }
    }

    private string SaveHistory(SyncPackage package, string kind)
    {
        var dir = HistoryDir;
        Directory.CreateDirectory(dir);
        var id = "sh-" + DateTime.Now.ToString("yyMMddHHmmss") + "-" + Guid.NewGuid().ToString("N").Substring(0, 4);
        File.WriteAllText(Path.Combine(dir, id + ".json"),
            JsonConvert.SerializeObject(package, AppConfig.JsonSettings));

        var list = History();
        list.Insert(0, new SyncHistoryEntry
        {
            Id = id,
            At = DateTime.Now.ToString("yyyy-MM-dd HH:mm:ss"),
            Kind = kind,
            Count = package.Tools.Count(t => t["deleted"]?.ToObject<bool>() != true),
            DeviceId = package.DeviceId
        });
        if (list.Count > 20)
        {
            foreach (var old in list.Skip(20))
            {
                try { File.Delete(Path.Combine(dir, old.Id + ".json")); } catch { }
            }
            list = list.Take(20).ToList();
        }
        SaveHistoryIndex(list);
        return id;
    }

    private void SaveHistoryIndex(List<SyncHistoryEntry> list)
    {
        var temp = HistoryIndexPath + ".tmp";
        File.WriteAllText(temp, JsonConvert.SerializeObject(list, AppConfig.JsonSettings));
        if (File.Exists(HistoryIndexPath)) File.Delete(HistoryIndexPath);
        File.Move(temp, HistoryIndexPath);
    }

    public JObject HistoryView()
    {
        var list = History();
        return new JObject
        {
            ["items"] = JArray.FromObject(list.Select(item => new Dictionary<string, object?>
            {
                ["id"] = item.Id,
                ["at"] = item.At,
                ["kind"] = item.Kind,
                ["count"] = item.Count
            }).ToList())
        };
    }

    public JObject RestoreHistory(string id, ToolCatalog catalog, string toolsPath)
    {
        if (string.IsNullOrWhiteSpace(id)) throw new InvalidOperationException("缺少历史快照 id");
        var path = Path.Combine(HistoryDir, id + ".json");
        if (!File.Exists(path)) throw new InvalidOperationException("这条同步快照已经被清理");
        var package = JsonConvert.DeserializeObject<SyncPackage>(
            File.ReadAllText(path), AppConfig.JsonSettings);
        if (package == null) throw new InvalidOperationException("同步快照读取失败");

        var restored = package.Tools
            .Where(entry => !IsDeleted(entry))
            .Select(ToTool)
            .Where(tool => tool != null)
            .Cast<ToolDefinition>()
            .ToList();
        catalog.Tools = restored;
        catalog.Validate();
        catalog.Save(toolsPath);
        return new JObject
        {
            ["restored"] = restored.Count,
            ["id"] = id
        };
    }

    // ───────────────────────── WebDAV ─────────────────────────

    private sealed class RemoteDocument
    {
        public SyncPackage? Package;
        public string? ETag;
    }

    private static HttpClient CreateHttpClient(SyncConfig config, SyncSecret? secret)
    {
        var handler = new HttpClientHandler
        {
            PreAuthenticate = true,
            Credentials = secret == null || string.IsNullOrEmpty(secret.UserName)
                ? null
                : new NetworkCredential(secret.UserName, secret.Password)
        };
        var client = new HttpClient(handler)
        {
            Timeout = TimeSpan.FromSeconds(20)
        };
        client.DefaultRequestHeaders.UserAgent.ParseAdd("TinyShell/1.4.1");
        return client;
    }

    private static async Task<RemoteDocument?> GetRemoteAsync(HttpClient http, string url)
    {
        using var response = await http.GetAsync(url);
        if (response.StatusCode == HttpStatusCode.NotFound) return null;
        if (response.StatusCode == HttpStatusCode.Unauthorized)
            throw new InvalidOperationException("WebDAV 认证失败（401），请检查用户名和密码");
        if (response.StatusCode == HttpStatusCode.Forbidden)
            throw new InvalidOperationException("WebDAV 拒绝访问（403），请检查目录权限");
        if (!response.IsSuccessStatusCode)
            throw new InvalidOperationException("WebDAV 读取失败（" + (int)response.StatusCode + "）");

        var text = await response.Content.ReadAsStringAsync();
        if (string.IsNullOrWhiteSpace(text))
            throw new InvalidOperationException("远端同步文件是空的");

        SyncPackage package;
        try
        {
            package = JsonConvert.DeserializeObject<SyncPackage>(text, AppConfig.JsonSettings)
                ?? throw new JsonException("空内容");
        }
        catch (JsonException ex)
        {
            throw new InvalidOperationException("远端同步文件格式有误：" + ex.Message, ex);
        }

        return new RemoteDocument
        {
            Package = package,
            ETag = response.Headers.ETag?.Tag
        };
    }

    private static async Task<HttpStatusCode> PutRemoteAsync(HttpClient http, string url, SyncPackage package, string? etag)
    {
        var json = JsonConvert.SerializeObject(package, AppConfig.JsonSettings);
        using var content = new StringContent(json, new UTF8Encoding(false), "application/json");
        using var request = new HttpRequestMessage(HttpMethod.Put, url) { Content = content };
        if (!string.IsNullOrWhiteSpace(etag))
            request.Headers.TryAddWithoutValidation("If-Match", etag);

        using var response = await http.SendAsync(request);
        return response.StatusCode;
    }

    // ───────────────────────── 合并 ─────────────────────────

    private sealed class MergeResult
    {
        public SyncPackage Package = new();
        public List<ToolDefinition> Tools = new();
        public Dictionary<string, ToolState> State = new(StringComparer.OrdinalIgnoreCase);
        public int Added;
        public int Updated;
        public int Deleted;
        public int Conflicts;
        public List<string> ConflictIds = new();
    }

    private SyncPackage BuildLocalPackage(ToolCatalog catalog, SyncState state, string stamp)
    {
        var entries = new List<JObject>();
        var seen = new HashSet<string>(StringComparer.OrdinalIgnoreCase);

        foreach (var tool in catalog.Tools)
        {
            var item = JObject.Parse(JsonConvert.SerializeObject(tool, AppConfig.JsonSettings));
            // 图标如果是本机绝对路径，换一台电脑就不存在；同步包里丢掉，远端回退首字母色块。
            if (!string.IsNullOrWhiteSpace(tool.Icon) && Path.IsPathRooted(tool.Icon))
                item.Remove("icon");
            var id = tool.Id;
            var hash = Hash(item);

            if (!state.Tools.TryGetValue(id, out var toolState))
            {
                toolState = new ToolState { UpdatedAt = stamp };
                state.Tools[id] = toolState;
            }
            else if (!string.Equals(toolState.Hash, hash, StringComparison.Ordinal) || toolState.Deleted)
            {
                toolState.UpdatedAt = stamp;
            }

            toolState.Hash = hash;
            toolState.Deleted = false;
            seen.Add(id);

            item["updatedAt"] = toolState.UpdatedAt;
            item["deleted"] = false;
            entries.Add(item);
        }

        foreach (var pair in state.Tools.OrderBy(p => p.Key, StringComparer.OrdinalIgnoreCase))
        {
            if (seen.Contains(pair.Key)) continue;
            if (!pair.Value.Deleted)
            {
                pair.Value.Deleted = true;
                pair.Value.Hash = "";
                pair.Value.UpdatedAt = stamp;
            }
            entries.Add(new JObject
            {
                ["id"] = pair.Key,
                ["updatedAt"] = pair.Value.UpdatedAt,
                ["deleted"] = true
            });
        }

        return new SyncPackage
        {
            Schema = 2,
            DeviceId = state.DeviceId,
            UpdatedAt = stamp,
            Tools = entries
        };
    }

    private MergeResult Merge(SyncPackage local, SyncPackage? remote, bool firstSync, ToolCatalog original, string? lastSyncAt)
    {
        var localMap = ToMap(local.Tools);
        var remoteMap = remote == null ? new Dictionary<string, JObject>() : ToMap(remote.Tools);
        var allIds = localMap.Keys.Concat(remoteMap.Keys)
            .Distinct(StringComparer.OrdinalIgnoreCase)
            .ToList();

        var mergedEntries = new List<JObject>();
        var selected = new Dictionary<string, JObject>(StringComparer.OrdinalIgnoreCase);
        var conflictIds = new List<string>();
        var lastSync = string.IsNullOrWhiteSpace(lastSyncAt) ? (DateTime?)null : ParseTime(lastSyncAt!);
        foreach (var id in allIds)
        {
            localMap.TryGetValue(id, out var localEntry);
            remoteMap.TryGetValue(id, out var remoteEntry);

            if (!firstSync && lastSync != null && localEntry != null && remoteEntry != null &&
                ParseTime(EntryTime(localEntry)) > lastSync.Value &&
                ParseTime(EntryTime(remoteEntry)) > lastSync.Value &&
                !string.Equals(Hash(localEntry), Hash(remoteEntry), StringComparison.Ordinal))
            {
                conflictIds.Add(id);
            }

            JObject? chosen;
            if (remoteEntry == null) chosen = localEntry;
            else if (localEntry == null) chosen = remoteEntry;
            else if (firstSync) chosen = remoteEntry;
            else chosen = CompareTime(remoteEntry, localEntry) > 0 ? remoteEntry : localEntry;

            if (chosen != null)
            {
                selected[id] = chosen;
                mergedEntries.Add(chosen);
            }
        }

        var localActiveIds = original.Tools.Select(t => t.Id).ToHashSet(StringComparer.OrdinalIgnoreCase);
        var mergedTools = new List<ToolDefinition>();
        var state = new Dictionary<string, ToolState>(StringComparer.OrdinalIgnoreCase);

        foreach (var tool in original.Tools)
        {
            if (!selected.TryGetValue(tool.Id, out var entry)) continue;
            if (IsDeleted(entry)) continue;
            var replacement = ToTool(entry);
            if (replacement == null) continue;
            // 本机绝对图标路径不会上传，但本机自己应该保留原来的图标。
            if (replacement.Icon == null && tool.Icon != null) replacement.Icon = tool.Icon;
            mergedTools.Add(replacement);
        }

        foreach (var pair in selected)
        {
            if (localActiveIds.Contains(pair.Key)) continue;
            if (IsDeleted(pair.Value)) continue;
            var tool = ToTool(pair.Value);
            if (tool == null) continue;
            mergedTools.Add(tool);
        }

        var added = 0;
        var updated = 0;
        var deleted = 0;
        foreach (var pair in selected)
        {
            var entry = pair.Value;
            if (IsDeleted(entry))
            {
                if (localActiveIds.Contains(pair.Key)) deleted++;
                continue;
            }

            if (!localActiveIds.Contains(pair.Key))
            {
                added++;
                continue;
            }

            if (!remoteMap.TryGetValue(pair.Key, out var remoteEntry) || IsDeleted(remoteEntry))
            {
                // 本地有、远端没有：对远端来说是一张新卡片。
                added++;
            }
            else if (!SameContent(entry, remoteEntry))
            {
                updated++;
            }
        }

        foreach (var pair in selected)
        {
            var entry = pair.Value;
            if (IsDeleted(entry))
            {
                state[pair.Key] = new ToolState
                {
                    Hash = "",
                    Deleted = true,
                    UpdatedAt = EntryTime(entry)
                };
            }
            else
            {
                var tool = ToTool(entry);
                if (tool == null) continue;
                var json = JObject.Parse(JsonConvert.SerializeObject(tool, AppConfig.JsonSettings));
                state[pair.Key] = new ToolState
                {
                    Hash = Hash(json),
                    Deleted = false,
                    UpdatedAt = EntryTime(entry)
                };
            }
        }

        var cutoff = DateTime.UtcNow.AddDays(-TombstoneDays);
        foreach (var id in state.Where(p => p.Value.Deleted).Select(p => p.Key).ToList())
        {
            if (!DateTime.TryParse(state[id].UpdatedAt, CultureInfo.InvariantCulture,
                    DateTimeStyles.RoundtripKind, out var when) || when < cutoff)
                state.Remove(id);
        }

        var package = new SyncPackage
        {
            Schema = 2,
            DeviceId = local.DeviceId,
            UpdatedAt = DateTime.UtcNow.ToString("o", CultureInfo.InvariantCulture),
            Tools = mergedEntries
        };

        return new MergeResult
        {
            Package = package,
            Tools = mergedTools,
            State = state,
            Added = added,
            Updated = updated,
            Deleted = deleted,
            Conflicts = conflictIds.Count,
            ConflictIds = conflictIds
        };
    }

    private static ToolDefinition? ToTool(JObject entry)
    {
        var clone = (JObject)entry.DeepClone();
        clone.Remove("updatedAt");
        clone.Remove("deleted");
        try
        {
            return JsonConvert.DeserializeObject<ToolDefinition>(clone.ToString(Formatting.None), AppConfig.JsonSettings);
        }
        catch
        {
            return null;
        }
    }

    private static bool IsDeleted(JObject entry) =>
        entry["deleted"]?.Type == JTokenType.Boolean && entry["deleted"]!.Value<bool>();

    private static bool SameContent(JObject a, JObject b)
    {
        var left = ToTool(a);
        var right = ToTool(b);
        if (left == null || right == null) return false;
        left.Id = (left.Id ?? "").Trim();
        right.Id = (right.Id ?? "").Trim();
        left.Name = (left.Name ?? "").Trim();
        right.Name = (right.Name ?? "").Trim();
        left.Description = (left.Description ?? "").Trim();
        right.Description = (right.Description ?? "").Trim();
        return string.Equals(
            JsonConvert.SerializeObject(left, AppConfig.JsonSettings),
            JsonConvert.SerializeObject(right, AppConfig.JsonSettings),
            StringComparison.Ordinal);
    }

    private static string EntryTime(JObject entry)
    {
        var text = entry["updatedAt"]?.ToString();
        return string.IsNullOrWhiteSpace(text) ? DateTime.UtcNow.ToString("o", CultureInfo.InvariantCulture) : text!;
    }

    private static int CompareTime(JObject a, JObject b)
    {
        var ta = ParseTime(EntryTime(a));
        var tb = ParseTime(EntryTime(b));
        return ta.CompareTo(tb);
    }

    private static DateTime ParseTime(string value) =>
        DateTime.TryParse(value, CultureInfo.InvariantCulture, DateTimeStyles.RoundtripKind, out var result)
            ? result.ToUniversalTime()
            : DateTime.MinValue;

    private static Dictionary<string, JObject> ToMap(List<JObject>? tools)
    {
        var map = new Dictionary<string, JObject>(StringComparer.OrdinalIgnoreCase);
        if (tools == null) return map;
        foreach (var token in tools)
        {
            var id = token["id"]?.ToString();
            if (!string.IsNullOrWhiteSpace(id)) map[id!] = token;
        }
        return map;
    }

    private static string Hash(JObject value)
    {
        using var sha = SHA256.Create();
        var bytes = Encoding.UTF8.GetBytes(value.ToString(Formatting.None));
        return BitConverter.ToString(sha.ComputeHash(bytes)).Replace("-", "").ToLowerInvariant();
    }

    // ───────────────────────── 本地状态与凭据 ─────────────────────────

    private sealed class SyncConfig
    {
        public string? Url { get; set; }
        public string? UserName { get; set; }
        public string? LastSyncAt { get; set; }
    }

    private sealed class SyncSecret
    {
        public string UserName { get; set; } = "";
        public string Password { get; set; } = "";
    }

    private sealed class SyncState
    {
        public string DeviceId { get; set; } = Guid.NewGuid().ToString("N");
        public string? LastSyncAt { get; set; }
        public Dictionary<string, ToolState> Tools { get; set; } = new(StringComparer.OrdinalIgnoreCase);
    }

    private sealed class ToolState
    {
        public string Hash { get; set; } = "";
        public string UpdatedAt { get; set; } = "";
        public bool Deleted { get; set; }
    }

    private SyncState LoadState()
    {
        try
        {
            if (!File.Exists(StatePath)) return new SyncState();
            var state = JsonConvert.DeserializeObject<SyncState>(File.ReadAllText(StatePath), AppConfig.JsonSettings);
            return state ?? new SyncState();
        }
        catch (Exception ex)
        {
            Log.Write("sync state broken, starting fresh: " + ex.Message);
            return new SyncState();
        }
    }

    private void SaveState(SyncState state)
    {
        WriteJson(StatePath, state);
    }

    private SyncConfig LoadConfig()
    {
        try
        {
            if (!File.Exists(ConfigPath)) return new SyncConfig();
            return JsonConvert.DeserializeObject<SyncConfig>(File.ReadAllText(ConfigPath), AppConfig.JsonSettings)
                ?? new SyncConfig();
        }
        catch (Exception ex)
        {
            Log.Write("sync config broken: " + ex.Message);
            return new SyncConfig();
        }
    }

    private void SaveConfigFile(SyncConfig config) => WriteJson(ConfigPath, config);

    private SyncSecret? ReadSecret()
    {
        try
        {
            if (!File.Exists(SecretPath)) return null;
            var entropy = Encoding.UTF8.GetBytes(EntropyText);
            var protectedBytes = File.ReadAllBytes(SecretPath);
            var plain = ProtectedData.Unprotect(protectedBytes, entropy, DataProtectionScope.CurrentUser);
            return JsonConvert.DeserializeObject<SyncSecret>(Encoding.UTF8.GetString(plain), AppConfig.JsonSettings);
        }
        catch (Exception ex)
        {
            Log.Write("sync secret unreadable: " + ex.Message);
            return null;
        }
    }

    private void SaveSecret(string userName, string password)
    {
        var secret = new SyncSecret { UserName = userName ?? "", Password = password ?? "" };
        var json = JsonConvert.SerializeObject(secret, AppConfig.JsonSettings);
        var entropy = Encoding.UTF8.GetBytes(EntropyText);
        var protectedBytes = ProtectedData.Protect(
            Encoding.UTF8.GetBytes(json), entropy, DataProtectionScope.CurrentUser);
        File.WriteAllBytes(SecretPath, protectedBytes);
    }

    private static void WriteJson(string path, object value)
    {
        var json = JsonConvert.SerializeObject(value, AppConfig.JsonSettings);
        var temp = path + ".tmp";
        File.WriteAllText(temp, json, new UTF8Encoding(false));
        if (File.Exists(path))
            File.Replace(temp, path, null);
        else
            File.Move(temp, path);
    }

    private static bool IsAllowedUrl(string? value)
    {
        if (string.IsNullOrWhiteSpace(value)) return false;
        if (!Uri.TryCreate(value!.Trim(), UriKind.Absolute, out var uri)) return false;
        if (uri.Scheme == Uri.UriSchemeHttps) return true;
        if (uri.Scheme != Uri.UriSchemeHttp) return false;
        return string.Equals(uri.Host, "127.0.0.1", StringComparison.OrdinalIgnoreCase)
               || string.Equals(uri.Host, "localhost", StringComparison.OrdinalIgnoreCase);
    }
}


