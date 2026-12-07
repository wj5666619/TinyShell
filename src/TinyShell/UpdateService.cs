using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Net.Http;
using System.Security.Cryptography;
using System.Text;
using System.Text.RegularExpressions;
using System.Windows.Forms;

namespace TinyShell;

/// <summary>
/// 更新下载与替换。exe 运行中不能被覆盖，所以先下载并校验，
/// 再由一个隐藏的 PowerShell 助手等主进程退出后替换并重启。
/// </summary>
internal static class UpdateService
{
    private static readonly HttpClient Http = CreateClient();

    private static HttpClient CreateClient()
    {
        var client = new HttpClient { Timeout = TimeSpan.FromMinutes(3) };
        client.DefaultRequestHeaders.Add("User-Agent", "TinyShell/updater");
        return client;
    }

    public static string UpdateDir(string dataDir)
    {
        var dir = Path.Combine(dataDir, "updates");
        Directory.CreateDirectory(dir);
        return dir;
    }

    public sealed class UpdateDownloadException : Exception
    {
        public UpdateDownloadException(IReadOnlyList<string> attempts)
            : base(BuildMessage(attempts))
        {
            Attempts = attempts;
        }

        public IReadOnlyList<string> Attempts { get; }

        public string ShortMessage => $"所有 {Attempts.Count} 个下载地址均不可用";

        private static string BuildMessage(IReadOnlyList<string> attempts)
        {
            if (attempts.Count == 0) return "更新包下载失败：没有可用的下载地址。";
            return "更新包下载失败，已尝试以下地址：\n\n" + string.Join("\n", attempts);
        }
    }

    public static async System.Threading.Tasks.Task<string> DownloadAsync(
        UpdateChecker.UpdateInfo info, string dataDir)
    {
        if (string.IsNullOrWhiteSpace(info.Sha256))
            throw new InvalidOperationException("更新清单缺少 sha256，已拒绝自动下载");

        var urls = info.DownloadUrls ?? Array.Empty<string>();
        if (urls.Count == 0) urls = new[] { info.Url };

        var safeVersion = Regex.Replace(info.Version, "[^A-Za-z0-9._-]", "_");
        var dir = UpdateDir(dataDir);
        var target = Path.Combine(dir, $"TinyShell-{safeVersion}.exe");
        var temp = target + ".part";
        var attempts = new List<string>();

        foreach (var raw in urls)
        {
            var url = raw?.Trim() ?? "";
            if (url.Length == 0) continue;
            if (!UpdateChecker.IsAllowedUrl(url, allowLocalHttp: true))
            {
                attempts.Add($"{DisplayUrl(url)}：不是允许的 https 地址");
                continue;
            }

            try
            {
                var downloaded = await DownloadOneAsync(url, info, target, temp).ConfigureAwait(false);
                if (attempts.Count > 0)
                    Log.Write($"update download succeeded after {attempts.Count} failures: {url}");
                return downloaded;
            }
            catch (Exception ex)
            {
                var reason = $"{DisplayUrl(url)}：{Friendly(ex)}";
                attempts.Add(reason);
                Log.Write($"update download source failed: {url}: {ex.GetType().Name}: {ex.Message}");
                TryDelete(temp);
            }
        }

        throw new UpdateDownloadException(attempts);
    }

    private static async System.Threading.Tasks.Task<string> DownloadOneAsync(
        string url, UpdateChecker.UpdateInfo info, string target, string temp)
    {
        TryDelete(temp);
        using (var response = await Http.GetAsync(url, HttpCompletionOption.ResponseHeadersRead)
                   .ConfigureAwait(false))
        {
            response.EnsureSuccessStatusCode();
            var total = response.Content.Headers.ContentLength;
            if (info.Size.HasValue && total.HasValue && total.Value != info.Size.Value)
                throw new InvalidOperationException("下载大小与清单不一致");

            using var input = await response.Content.ReadAsStreamAsync().ConfigureAwait(false);
            using var output = new FileStream(temp, FileMode.Create, FileAccess.Write, FileShare.None);
            await input.CopyToAsync(output).ConfigureAwait(false);
        }

        var length = new FileInfo(temp).Length;
        if (info.Size.HasValue && length != info.Size.Value)
            throw new InvalidOperationException($"下载大小不匹配：期望 {info.Size.Value}，实际 {length}");

        var actual = Sha256File(temp);
        if (!string.Equals(actual, info.Sha256, StringComparison.OrdinalIgnoreCase))
            throw new InvalidOperationException("SHA-256 校验失败，已丢弃下载文件");

        if (File.Exists(target)) File.Delete(target);
        File.Move(temp, target);
        Log.Write($"update downloaded: {target}, {length} bytes, sha256 ok");
        return target;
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
        if (ex is HttpRequestException) return "网络错误：" + Detail(ex);
        if (ex is System.Net.WebException) return "网络错误：" + Detail(ex);
        if (ex is IOException) return "网络中断：" + Detail(ex);
        return ex.Message;
    }

    private static string Detail(Exception ex)
    {
        var inner = ex.InnerException?.Message;
        return string.IsNullOrWhiteSpace(inner) ? ex.Message : inner!;
    }

    public static bool CanWriteExeDir()
    {
        try
        {
            var probe = Path.Combine(ShellPaths.ExeDir, ".tinyshell-write-test-" + Guid.NewGuid().ToString("N"));
            using (var stream = new FileStream(probe, FileMode.CreateNew, FileAccess.Write, FileShare.None))
            {
                stream.WriteByte(0);
            }
            File.Delete(probe);
            return true;
        }
        catch (Exception ex)
        {
            Log.Write("exe dir not writable: " + ex.Message);
            return false;
        }
    }

    /// <summary>启动替换助手。成功后调用方应立即退出。</summary>
    public static void ApplyAndRestart(string downloadedExe, string[] relaunchArgs, string dataDir)
    {
        if (!CanWriteExeDir())
            throw new InvalidOperationException("程序目录不可写，无法自动替换。请把 exe 放到用户目录，或手动下载新版。");

        var target = Application.ExecutablePath;
        var helper = Path.Combine(Path.GetTempPath(), "tinyshell-update-" + Guid.NewGuid().ToString("N") + ".ps1");
        var logFile = Path.Combine(UpdateDir(dataDir), "update-helper.log");
        var backup = target + ".bak";
        var argLine = string.Join(" ", relaunchArgs.Select(QuoteArgument));
        var startLine = "Start-Process -FilePath $target -WorkingDirectory $wd";
        if (!string.IsNullOrWhiteSpace(argLine)) startLine += " -ArgumentList $argLine";
        var script = BuildScript(target, downloadedExe, backup, logFile, argLine, startLine, Process.GetCurrentProcess().Id);
        File.WriteAllText(helper, script, new UTF8Encoding(true));

        var powershell = Path.Combine(
            Environment.GetFolderPath(Environment.SpecialFolder.System),
            "WindowsPowerShell", "v1.0", "powershell.exe");
        if (!File.Exists(powershell)) powershell = "powershell.exe";

        var psi = new ProcessStartInfo
        {
            FileName = powershell,
            Arguments = $"-NoProfile -ExecutionPolicy Bypass -WindowStyle Hidden -File \"{helper}\"",
            UseShellExecute = false,
            CreateNoWindow = true,
            WindowStyle = ProcessWindowStyle.Hidden,
            WorkingDirectory = ShellPaths.ExeDir
        };
        Process.Start(psi);
        Log.Write($"update helper started: {helper} -> {target}");
    }

    private static string BuildScript(
        string target, string newExe, string backup, string logFile, string argLine, string startLine, int pid)
    {
        var wd = Path.GetDirectoryName(target) ?? ShellPaths.ExeDir;
        var script = new StringBuilder();
        script.AppendLine("$ErrorActionPreference = 'Stop'");
        script.AppendLine("$target = '" + Ps(target) + "'");
        script.AppendLine("$new = '" + Ps(newExe) + "'");
        script.AppendLine("$backup = '" + Ps(backup) + "'");
        script.AppendLine("$log = '" + Ps(logFile) + "'");
        script.AppendLine("$wd = '" + Ps(wd) + "'");
        script.AppendLine("$pidToWait = " + pid);
        script.AppendLine("$argLine = '" + Ps(argLine) + "'");
        script.AppendLine("try {");
        script.AppendLine("    while (Get-Process -Id $pidToWait -ErrorAction SilentlyContinue) {");
        script.AppendLine("        Start-Sleep -Milliseconds 500");
        script.AppendLine("    }");
        script.AppendLine();
        script.AppendLine("    for ($i = 0; $i -lt 20; $i++) {");
        script.AppendLine("        try {");
        script.AppendLine("            Copy-Item -LiteralPath $target -Destination $backup -Force");
        script.AppendLine("            break");
        script.AppendLine("        } catch {");
        script.AppendLine("            if ($i -eq 19) { throw }");
        script.AppendLine("            Start-Sleep -Milliseconds 300");
        script.AppendLine("        }");
        script.AppendLine("    }");
        script.AppendLine();
        script.AppendLine("    for ($i = 0; $i -lt 30; $i++) {");
        script.AppendLine("        try {");
        script.AppendLine("            Copy-Item -LiteralPath $new -Destination $target -Force");
        script.AppendLine("            break");
        script.AppendLine("        } catch {");
        script.AppendLine("            if ($i -eq 29) { throw }");
        script.AppendLine("            Start-Sleep -Milliseconds 300");
        script.AppendLine("        }");
        script.AppendLine("    }");
        script.AppendLine();
        script.AppendLine("    " + startLine);
        script.AppendLine("    Add-Content -LiteralPath $log -Value ((Get-Date).ToString('s') + ' updated ' + $target)");
        script.AppendLine("} catch {");
        script.AppendLine("    Add-Content -LiteralPath $log -Value ((Get-Date).ToString('s') + ' update failed: ' + $_)");
        script.AppendLine("    if (Test-Path -LiteralPath $backup) {");
        script.AppendLine("        Copy-Item -LiteralPath $backup -Destination $target -Force");
        script.AppendLine("        " + startLine);
        script.AppendLine("    }");
        script.AppendLine("} finally {");
        script.AppendLine("    Remove-Item -LiteralPath $new -Force -ErrorAction SilentlyContinue");
        script.AppendLine("    Remove-Item -LiteralPath $PSCommandPath -Force -ErrorAction SilentlyContinue");
        script.AppendLine("}");
        return script.ToString();
    }

    private static string QuoteArgument(string value)
    {
        if (string.IsNullOrEmpty(value)) return "\"\"";
        return value.Any(char.IsWhiteSpace) || value.Contains('"')
            ? "\"" + value.Replace("\"", "\\\"") + "\""
            : value;
    }

    private static string Ps(string value) => value.Replace("'", "''");

    private static string Sha256File(string path)
    {
        using var sha = SHA256.Create();
        using var stream = File.OpenRead(path);
        return BitConverter.ToString(sha.ComputeHash(stream)).Replace("-", "").ToLowerInvariant();
    }

    private static void TryDelete(string path)
    {
        try { if (File.Exists(path)) File.Delete(path); } catch { }
    }
}
