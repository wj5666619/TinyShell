using System;
using System.IO;
using System.IO.Compression;
using System.Linq;
using System.Security.Cryptography;
using System.Windows.Forms;

namespace TinyShell;

/// <summary>路径约定：exe 目录只读，所有可写状态都落在 %LOCALAPPDATA%\TinyShell 下。</summary>
internal static class ShellPaths
{
    private const string EmbeddedWebResource = "TinyShell.webapp.zip";

    public static string ExeDir =>
        Path.GetDirectoryName(Application.ExecutablePath) ?? AppContext.BaseDirectory;

    /// <summary>
    /// 便携模式：exe 旁边放一个 portable.flag，数据就落在 exe\data。
    /// 没有这个标记时保持原来的 %LOCALAPPDATA%\TinyShell。
    /// </summary>
    public static bool Portable =>
        File.Exists(Path.Combine(ExeDir, "portable.flag"));

    public static string DataRoot => Portable
        ? Path.Combine(ExeDir, "data")
        : Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "TinyShell");

    public static string AppData(string appId) => Path.Combine(DataRoot, "apps", appId);

    /// <summary>把应用名压成安全的目录/注册表名。</summary>
    public static string Sanitize(string? name)
    {
        var raw = string.IsNullOrWhiteSpace(name) ? "app" : name!.Trim();
        var invalid = Path.GetInvalidFileNameChars();
        var cleaned = new string(raw.Select(c => invalid.Contains(c) ? '_' : c).ToArray()).Trim();
        if (cleaned.Length == 0) cleaned = "app";
        return cleaned.Length > 40 ? cleaned.Substring(0, 40) : cleaned;
    }

    /// <summary>资源顺序：--app 目录 → exe 旁的 app 目录 → exe 内置网页包。</summary>
    public static (string Root, bool FromDisk) ResolveWebRoot(AppConfig config, LaunchOptions options)
    {
        if (!string.IsNullOrWhiteSpace(options.AppDir))
        {
            var dir = Path.GetFullPath(options.AppDir!);
            if (!Directory.Exists(dir))
            {
                throw new InvalidOperationException($"--app 指定的目录不存在：{dir}");
            }
            return (dir, true);
        }

        var portable = Path.Combine(ExeDir, "app");
        if (Directory.Exists(portable))
        {
            return (portable, true);
        }

        return (ExtractEmbeddedWebApp(), false);
    }

    private static string ExtractEmbeddedWebApp()
    {
        var assembly = typeof(ShellPaths).Assembly;
        using var stream = assembly.GetManifestResourceStream(EmbeddedWebResource)
            ?? throw new InvalidOperationException(
                "这个 exe 里没有内置网页包，exe 旁边也没有 app 目录。\n请用仓库里的 build.ps1 重新打包。");

        var bytes = ReadAll(stream);
        var hash = Sha256Hex(bytes).Substring(0, 12);
        var webRoot = Path.Combine(DataRoot, "web");
        var target = Path.Combine(webRoot, hash);

        if (!Directory.Exists(target))
        {
            Directory.CreateDirectory(webRoot);
            var tempZip = Path.Combine(Path.GetTempPath(), $"tinyshell-{hash}.zip");
            var tempDir = Path.Combine(webRoot, hash + ".tmp");

            File.WriteAllBytes(tempZip, bytes);
            if (Directory.Exists(tempDir)) Directory.Delete(tempDir, true);
            ZipFile.ExtractToDirectory(tempZip, tempDir);

            try
            {
                Directory.Move(tempDir, target);
            }
            catch (IOException)
            {
                // 另一个实例刚好先解压完成
                if (Directory.Exists(tempDir)) Directory.Delete(tempDir, true);
            }
            finally
            {
                TryDelete(tempZip);
            }

            CleanupOldCaches(webRoot, hash);
        }

        Log.Write("embedded web root: " + target);
        return target;
    }

    private static byte[] ReadAll(Stream stream)
    {
        using var memory = new MemoryStream();
        stream.CopyTo(memory);
        return memory.ToArray();
    }

    private static string Sha256Hex(byte[] bytes)
    {
        using var sha = SHA256.Create();
        return BitConverter.ToString(sha.ComputeHash(bytes)).Replace("-", string.Empty).ToLowerInvariant();
    }

    private static void CleanupOldCaches(string webRoot, string current)
    {
        try
        {
            var caches = Directory.EnumerateDirectories(webRoot)
                .Where(d => Path.GetFileName(d).Length == 12 && Path.GetFileName(d) != current)
                .OrderByDescending(Directory.GetLastWriteTimeUtc)
                .Skip(3)
                .ToList();
            foreach (var dir in caches)
            {
                TryDeleteDir(dir);
            }
        }
        catch (Exception ex)
        {
            Log.Write("cache cleanup skipped: " + ex.Message);
        }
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
