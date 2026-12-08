using System;
using System.Collections.Generic;
using System.IO;
using System.IO.Compression;
using System.Linq;
using System.Text;
using Newtonsoft.Json;

namespace TinyShell;

public sealed class BackupManifest
{
    public int Schema { get; set; } = 1;
    public string AppId { get; set; } = "";
    public string AppVersion { get; set; } = "";
    public DateTime CreatedAt { get; set; } = DateTime.Now;
    public bool IncludesProfiles { get; set; }
    public bool Portable { get; set; }
}

public sealed class BackupResult
{
    public string Path { get; set; } = "";
    public long Size { get; set; }
    public int Files { get; set; }
    public bool IncludesProfiles { get; set; }
}

public sealed class RestoreResult
{
    public int Files { get; set; }
    public int Skipped { get; set; }
    public List<string> Warnings { get; set; } = new();
    public bool IncludesProfiles { get; set; }
}

/// <summary>
/// 一键备份/迁移。备份包是一个 zip：manifest.json + data/（应用数据目录内容）。
/// 默认只带配置和卡片；用户选择“包含登录态”时才复制 WebView2 profile（跳过缓存）。
/// </summary>
internal static class BackupService
{
    private static readonly string[] SkipDirectories =
    {
        "Cache", "Code Cache", "GPUCache", "GrShaderCache", "ShaderCache",
        "DawnCache", "DawnGraphiteCache", "DawnWebGPUCache", "Service Worker",
        "logs", "Crashpad"
    };

    public static BackupResult Create(string appData, string appId, string appVersion,
        string outputPath, bool includeProfiles)
    {
        var target = Path.GetFullPath(outputPath);
        Directory.CreateDirectory(Path.GetDirectoryName(target)!);
        var temp = target + ".tmp";
        var result = new BackupResult { Path = target, IncludesProfiles = includeProfiles };
        try
        {
            if (File.Exists(temp)) File.Delete(temp);
            using (var archive = new ZipArchive(new FileStream(temp, FileMode.CreateNew), ZipArchiveMode.Create))
            {
                var manifest = new BackupManifest
                {
                    AppId = appId,
                    AppVersion = appVersion,
                    IncludesProfiles = includeProfiles,
                    Portable = ShellPaths.Portable
                };
                var manifestEntry = archive.CreateEntry("manifest.json", CompressionLevel.Optimal);
                using (var writer = new StreamWriter(manifestEntry.Open(), new UTF8Encoding(false)))
                    writer.Write(JsonConvert.SerializeObject(manifest, AppConfig.JsonSettings));

                foreach (var file in EnumerateFiles(appData, includeProfiles))
                {
                    var relative = GetRelative(appData, file);
                    if (relative.StartsWith("logs" + Path.DirectorySeparatorChar, StringComparison.OrdinalIgnoreCase))
                        continue;
                    try
                    {
                        var info = new FileInfo(file);
                        if (info.Length > 120L * 1024 * 1024) continue;
                        var entry = archive.CreateEntry("data/" + relative.Replace('\\', '/'), CompressionLevel.Optimal);
                        using var entryStream = entry.Open();
                        using var input = new FileStream(file, FileMode.Open, FileAccess.Read,
                            FileShare.ReadWrite | FileShare.Delete);
                        input.CopyTo(entryStream);
                        result.Files++;
                    }
                    catch (Exception ex)
                    {
                        Log.Write("backup skip " + relative + ": " + ex.Message);
                    }
                }
            }

            if (File.Exists(target)) File.Delete(target);
            File.Move(temp, target);
            result.Size = new FileInfo(target).Length;
            Log.Write($"backup created: {target} ({result.Files} files, {result.Size} bytes)");
            return result;
        }
        finally
        {
            TryDelete(temp);
        }
    }

    public static RestoreResult Restore(string archivePath, string appData, string appId)
    {
        var full = Path.GetFullPath(archivePath);
        if (!File.Exists(full)) throw new InvalidOperationException("备份包不存在：" + full);

        var result = new RestoreResult();
        using var archive = ZipFile.OpenRead(full);
        BackupManifest? manifest = null;
        var manifestEntry = archive.GetEntry("manifest.json");
        if (manifestEntry != null)
        {
            using var reader = new StreamReader(manifestEntry.Open(), Encoding.UTF8);
            manifest = JsonConvert.DeserializeObject<BackupManifest>(reader.ReadToEnd(), AppConfig.JsonSettings);
        }
        if (manifest == null) throw new InvalidOperationException("备份包里缺少 manifest.json");
        if (!string.IsNullOrWhiteSpace(manifest.AppId)
            && !string.Equals(manifest.AppId, appId, StringComparison.OrdinalIgnoreCase))
            throw new InvalidOperationException(
                $"这个备份属于「{manifest.AppId}」，当前应用是「{appId}」，不能直接恢复。");
        result.IncludesProfiles = manifest.IncludesProfiles;

        var root = Path.GetFullPath(appData) + Path.DirectorySeparatorChar;
        foreach (var entry in archive.Entries)
        {
            if (entry.FullName.EndsWith("/", StringComparison.Ordinal)) continue;
            if (!entry.FullName.StartsWith("data/", StringComparison.OrdinalIgnoreCase)) continue;
            var relative = entry.FullName.Substring(5).Replace('/', Path.DirectorySeparatorChar);
            if (relative.Length == 0 || relative.Contains("..")) continue;
            var destination = Path.GetFullPath(Path.Combine(appData, relative));
            if (!destination.StartsWith(root, StringComparison.OrdinalIgnoreCase)) continue;
            try
            {
                Directory.CreateDirectory(Path.GetDirectoryName(destination)!);
                entry.ExtractToFile(destination, true);
                result.Files++;
            }
            catch (Exception ex)
            {
                result.Skipped++;
                if (result.Warnings.Count < 6) result.Warnings.Add(relative + "：" + ex.Message);
            }
        }

        Log.Write($"backup restored: {full} ({result.Files} files, {result.Skipped} skipped)");
        return result;
    }

    private static IEnumerable<string> EnumerateFiles(string root, bool includeProfiles)
    {
        var files = new List<string>();
        Walk(root, root, files, includeProfiles);
        return files;
    }

    private static void Walk(string root, string dir, List<string> files, bool includeProfiles)
    {
        if (!Directory.Exists(dir)) return;
        try
        {
            foreach (var file in Directory.EnumerateFiles(dir))
            {
                if (!includeProfiles && IsProfileFile(root, file)) continue;
                if (IsInSkipDirectory(root, file)) continue;
                files.Add(file);
            }
            foreach (var child in Directory.EnumerateDirectories(dir))
            {
                var name = Path.GetFileName(child);
                if (SkipDirectories.Contains(name, StringComparer.OrdinalIgnoreCase)) continue;
                if (!includeProfiles && string.Equals(name, "webview", StringComparison.OrdinalIgnoreCase)
                    && string.Equals(Path.GetFullPath(dir), Path.GetFullPath(root), StringComparison.OrdinalIgnoreCase))
                    continue;
                Walk(root, child, files, includeProfiles);
            }
        }
        catch (Exception ex)
        {
            Log.Write("backup walk skip " + dir + ": " + ex.Message);
        }
    }

    private static bool IsProfileFile(string root, string file)
    {
        var relative = GetRelative(root, file);
        return relative.StartsWith("webview" + Path.DirectorySeparatorChar, StringComparison.OrdinalIgnoreCase);
    }

    private static bool IsInSkipDirectory(string root, string file)
    {
        var relative = GetRelative(root, file);
        var parts = relative.Split(Path.DirectorySeparatorChar);
        return parts.Any(part => SkipDirectories.Contains(part, StringComparer.OrdinalIgnoreCase));
    }

    private static string GetRelative(string root, string file)
    {
        var fullRoot = Path.GetFullPath(root) + Path.DirectorySeparatorChar;
        var full = Path.GetFullPath(file);
        return full.StartsWith(fullRoot, StringComparison.OrdinalIgnoreCase)
            ? full.Substring(fullRoot.Length)
            : Path.GetFileName(file);
    }

    private static void TryDelete(string path)
    {
        try { if (File.Exists(path)) File.Delete(path); } catch { }
    }
}
