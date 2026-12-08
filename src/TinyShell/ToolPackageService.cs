using System;
using System.Collections.Generic;
using System.IO;
using System.IO.Compression;
using System.Linq;
using System.Net.Http;
using System.Text;
using System.Text.RegularExpressions;
using System.Threading.Tasks;
using Newtonsoft.Json;
using Newtonsoft.Json.Linq;

namespace TinyShell;

/// <summary>.tinytools 的清单。zip 里是 package.json + icons/，也可以直接用 JSON 交换。</summary>
public sealed class ToolPackageManifest
{
    public int Schema { get; set; } = 1;
    public string Name { get; set; } = "我的工具包";
    public string Version { get; set; } = "1.0";
    public string? Author { get; set; }
    public string? Description { get; set; }
    public DateTime CreatedAt { get; set; } = DateTime.Now;
    public List<ToolDefinition> Tools { get; set; } = new();
}

public sealed class ToolPackageSource
{
    public string Url { get; set; } = "";
    public string Name { get; set; } = "";
    public DateTime LastSyncAt { get; set; }
    public int LastCount { get; set; }
    public string? LastError { get; set; }
}

public sealed class ToolPackageState
{
    public int Schema { get; set; } = 1;
    public List<ToolPackageSource> Sources { get; set; } = new();
}

/// <summary>工具包导入导出、GitHub raw 订阅和更新。所有落盘路径都在应用数据目录内。</summary>
internal sealed class ToolPackageService
{
    private static readonly HttpClient Http = CreateClient();
    private readonly string _dataDir;
    private readonly string _statePath;
    private readonly string _packageRoot;

    public ToolPackageService(string dataDir)
    {
        _dataDir = dataDir;
        _statePath = Path.Combine(dataDir, "toolpackages.json");
        _packageRoot = Path.Combine(dataDir, "toolpackages");
    }

    public string StatePath => _statePath;

    public ToolPackageState LoadState()
    {
        try
        {
            if (!File.Exists(_statePath)) return new ToolPackageState();
            return JsonConvert.DeserializeObject<ToolPackageState>(
                       File.ReadAllText(_statePath), AppConfig.JsonSettings)
                   ?? new ToolPackageState();
        }
        catch (Exception ex)
        {
            Log.Write("tool packages state load failed: " + ex.Message);
            return new ToolPackageState();
        }
    }

    public void SaveState(ToolPackageState state)
    {
        var dir = Path.GetDirectoryName(_statePath);
        if (!string.IsNullOrEmpty(dir)) Directory.CreateDirectory(dir);
        File.WriteAllText(_statePath, JsonConvert.SerializeObject(state, AppConfig.JsonSettings));
    }

    /// <summary>把若干卡片导出成 .tinytools。图标会复制到包内 icons/ 目录。</summary>
    public string Export(IEnumerable<ToolDefinition> tools, string outputPath,
        string packageName, Func<ToolDefinition, string?> resolveIcon)
    {
        var list = tools.ToList();
        if (list.Count == 0) throw new InvalidOperationException("没有可导出的卡片");

        var manifest = new ToolPackageManifest
        {
            Name = string.IsNullOrWhiteSpace(packageName) ? "我的工具包" : packageName.Trim(),
            CreatedAt = DateTime.Now,
            Tools = new List<ToolDefinition>()
        };

        var tempZip = Path.Combine(Path.GetTempPath(), "tinytools-" + Guid.NewGuid().ToString("N") + ".zip");
        try
        {
            using (var archive = new ZipArchive(new FileStream(tempZip, FileMode.CreateNew), ZipArchiveMode.Create))
            {
                var usedIcons = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
                foreach (var source in list)
                {
                    var copy = DeepClone(source);
                    copy.Partition = string.IsNullOrWhiteSpace(copy.Partition) ? copy.Id : copy.Partition;
                    var iconPath = resolveIcon(source) ?? "";
                    if (!string.IsNullOrWhiteSpace(iconPath) && File.Exists(iconPath))
                    {
                        var extension = Path.GetExtension(iconPath);
                        if (string.IsNullOrWhiteSpace(extension)) extension = ".png";
                        var iconName = SafeFile(copy.Id) + extension.ToLowerInvariant();
                        if (!usedIcons.ContainsKey(iconName))
                        {
                            usedIcons[iconName] = iconPath;
                            var entry = archive.CreateEntry("icons/" + iconName, CompressionLevel.Optimal);
                            using var entryStream = entry.Open();
                            using var input = File.OpenRead(iconPath);
                            input.CopyTo(entryStream);
                        }
                        copy.Icon = "icons/" + iconName;
                    }
                    else if (copy.Icon != null && !copy.Icon.StartsWith("http", StringComparison.OrdinalIgnoreCase))
                    {
                        copy.Icon = null;
                    }
                    manifest.Tools.Add(copy);
                }

                var jsonEntry = archive.CreateEntry("package.json", CompressionLevel.Optimal);
                using (var writer = new StreamWriter(jsonEntry.Open(), new UTF8Encoding(false)))
                {
                    writer.Write(JsonConvert.SerializeObject(manifest, AppConfig.JsonSettings));
                }
            }

            var target = Path.GetFullPath(outputPath);
            Directory.CreateDirectory(Path.GetDirectoryName(target)!);
            if (File.Exists(target)) File.Delete(target);
            File.Move(tempZip, target);
            Log.Write($"tool package exported: {target} ({list.Count} tools)");
            return target;
        }
        finally
        {
            TryDelete(tempZip);
        }
    }

    /// <summary>导入本地 .tinytools / .json，返回包信息和合并后的卡片。</summary>
    public (ToolPackageManifest Manifest, List<ToolDefinition> Tools, string Source) Import(
        string path, bool copyIds)
    {
        var full = Path.GetFullPath(path);
        if (!File.Exists(full)) throw new InvalidOperationException("工具包不存在：" + full);

        var manifest = ReadManifest(full, out var tempDir);
        var packageId = SafeFile(manifest.Name) + "-" + ShortHash(full);
        var outTools = new List<ToolDefinition>();
        try
        {
            foreach (var sourceTool in manifest.Tools)
            {
                var tool = DeepClone(sourceTool);
                tool.Name = (tool.Name ?? "").Trim();
                if (tool.Name.Length == 0) tool.Name = "未命名工具";
                if (tool.Name.Length > 40) tool.Name = tool.Name.Substring(0, 40);
                tool.Id = SafeId(tool.Id);
                if (string.IsNullOrWhiteSpace(tool.Id)) tool.Id = SafeId(tool.Name);

                tool.Partition = tool.Id;
                if (tool.Icon != null && tool.Icon.StartsWith("icons/", StringComparison.OrdinalIgnoreCase)
                    && !string.IsNullOrWhiteSpace(tempDir))
                {
                    var iconEntry = Path.Combine(tempDir, tool.Icon.Replace('/', Path.DirectorySeparatorChar));
                    if (File.Exists(iconEntry))
                    {
                        var targetDir = Path.Combine(_packageRoot, packageId, "icons");
                        Directory.CreateDirectory(targetDir);
                        var target = Path.Combine(targetDir, Path.GetFileName(iconEntry));
                        File.Copy(iconEntry, target, true);
                        tool.Icon = "toolpackages/" + packageId + "/icons/" + Path.GetFileName(iconEntry);
                    }
                    else tool.Icon = null;
                }
                outTools.Add(tool);
            }

            return (manifest, outTools, full);
        }
        finally
        {
            if (tempDir != null && tempDir.Length > 0) TryDeleteDir(tempDir);
        }
    }

    public async Task<(ToolPackageManifest Manifest, List<ToolDefinition> Tools, string Source)> ImportUrlAsync(
        string url, bool copyIds)
    {
        if (!Uri.TryCreate(url, UriKind.Absolute, out var uri)
            || (uri.Scheme != Uri.UriSchemeHttp && uri.Scheme != Uri.UriSchemeHttps))
            throw new InvalidOperationException("订阅地址必须是 http 或 https");

        using var response = await Http.GetAsync(uri).ConfigureAwait(false);
        response.EnsureSuccessStatusCode();
        var bytes = await response.Content.ReadAsByteArrayAsync().ConfigureAwait(false);
        if (bytes.Length == 0) throw new InvalidOperationException("工具包是空文件");
        if (bytes.Length > 8 * 1024 * 1024) throw new InvalidOperationException("工具包超过 8 MB");

        var extension = bytes.Length > 1 && bytes[0] == 'P' && bytes[1] == 'K' ? ".tinytools" : ".json";
        var temp = Path.Combine(Path.GetTempPath(), "tinytools-" + Guid.NewGuid().ToString("N") + extension);
        try
        {
            File.WriteAllBytes(temp, bytes);
            var result = Import(temp, copyIds);
            RememberSource(url, result.Manifest, result.Tools.Count, null);
            return result;
        }
        finally
        {
            TryDelete(temp);
        }
    }

    public void RememberSource(string url, ToolPackageManifest manifest, int count, string? error)
    {
        var state = LoadState();
        var existing = state.Sources.FirstOrDefault(s => string.Equals(s.Url, url, StringComparison.OrdinalIgnoreCase));
        if (existing == null)
        {
            existing = new ToolPackageSource { Url = url };
            state.Sources.Add(existing);
        }
        existing.Name = manifest.Name;
        existing.LastSyncAt = DateTime.Now;
        existing.LastCount = count;
        existing.LastError = error;
        SaveState(state);
    }

    public List<ToolPackageSource> Sources() => LoadState().Sources;

    private ToolPackageManifest ReadManifest(string path, out string? tempDir)
    {
        tempDir = null;
        var start = File.ReadAllBytes(path);
        if (start.Length > 1 && start[0] == 'P' && start[1] == 'K')
        {
            tempDir = Path.Combine(Path.GetTempPath(), "tinytools-read-" + Guid.NewGuid().ToString("N"));
            Directory.CreateDirectory(tempDir);
            var root = Path.GetFullPath(tempDir) + Path.DirectorySeparatorChar;
            using var archive = ZipFile.OpenRead(path);
            foreach (var entry in archive.Entries)
            {
                var destination = Path.GetFullPath(Path.Combine(tempDir, entry.FullName));
                if (!destination.StartsWith(root, StringComparison.OrdinalIgnoreCase))
                    throw new InvalidDataException("工具包里有越界路径：" + entry.FullName);
                if (entry.FullName.EndsWith("/", StringComparison.Ordinal)) continue;
                Directory.CreateDirectory(Path.GetDirectoryName(destination)!);
                entry.ExtractToFile(destination, true);
            }

            var manifestPath = Path.Combine(tempDir, "package.json");
            if (!File.Exists(manifestPath))
                throw new InvalidOperationException("工具包里没有 package.json");
            return ParseManifest(File.ReadAllText(manifestPath));
        }

        return ParseManifest(Encoding.UTF8.GetString(start));
    }

    private static ToolPackageManifest ParseManifest(string json)
    {
        try
        {
            var manifest = JsonConvert.DeserializeObject<ToolPackageManifest>(json, AppConfig.JsonSettings);
            if (manifest == null) throw new InvalidOperationException("工具包清单无法识别");
            manifest.Tools ??= new List<ToolDefinition>();
            if (manifest.Tools.Count == 0) throw new InvalidOperationException("工具包里没有卡片");
            return manifest;
        }
        catch (JsonException ex)
        {
            throw new InvalidOperationException("工具包 JSON 格式不正确：" + ex.Message);
        }
    }

    private static ToolDefinition DeepClone(ToolDefinition tool) =>
        JsonConvert.DeserializeObject<ToolDefinition>(
            JsonConvert.SerializeObject(tool, AppConfig.JsonSettings), AppConfig.JsonSettings)!;

    private static string SafeId(string? value)
    {
        var clean = Regex.Replace(value ?? "", "[^A-Za-z0-9_-]", "-").Trim('-');
        if (clean.Length == 0) return "";
        return clean.Length > 48 ? clean.Substring(0, 48) : clean;
    }

    private static string SafeFile(string? value)
    {
        var clean = Regex.Replace(value ?? "", "[^A-Za-z0-9_-]", "-").Trim('-');
        if (clean.Length == 0) clean = "package";
        return clean.Length > 32 ? clean.Substring(0, 32) : clean;
    }

    private static string ShortHash(string value)
    {
        using var sha = System.Security.Cryptography.SHA256.Create();
        var bytes = sha.ComputeHash(Encoding.UTF8.GetBytes(value));
        return BitConverter.ToString(bytes).Replace("-", "").Substring(0, 8).ToLowerInvariant();
    }

    private static HttpClient CreateClient()
    {
        var client = new HttpClient { Timeout = TimeSpan.FromSeconds(45) };
        client.DefaultRequestHeaders.UserAgent.ParseAdd("TinyShell/1.8.0");
        return client;
    }

    private static void TryDelete(string path)
    {
        try { if (File.Exists(path)) File.Delete(path); } catch { }
    }

    private static void TryDeleteDir(string path)
    {
        try { if (Directory.Exists(path)) Directory.Delete(path, true); } catch { }
    }
}
