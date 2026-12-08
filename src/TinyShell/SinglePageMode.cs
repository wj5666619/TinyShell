using System;
using System.Drawing;
using System.IO;
using System.IO.Compression;
using System.Security.Cryptography;
using System.Text;
using System.Windows.Forms;
using Microsoft.Web.WebView2.Core;
using Microsoft.Web.WebView2.WinForms;
using Newtonsoft.Json;

namespace TinyShell;

/// <summary>导出单页 exe 时附在宿主后面的说明。宿主启动时先读它，命中就不进入工作台。</summary>
public sealed class SinglePagePayload
{
    private const int MaxBundleChars = 90_000_000;

    public string Url { get; set; } = "";
    public string Title { get; set; } = "小壳单页";
    public int Width { get; set; } = 1100;
    public int Height { get; set; } = 800;

    /// <summary>离线包入口，例如 index.html。</summary>
    public string Entry { get; set; } = "index.html";

    /// <summary>离线网页 zip 的 Base64；为空表示在线网址。</summary>
    public string Bundle { get; set; } = "";

    /// <summary>离线包内容的短哈希，用于隔离每个单页 exe 的缓存目录。</summary>
    public string BundleId { get; set; } = "";

    /// <summary>PNG 图标的 Base64，可选。为空时沿用宿主 exe 的图标。</summary>
    public string Icon { get; set; } = "";

    /// <summary>启动图的 Base64，可选。显示约 1.2 秒后进入网页。</summary>
    public string Splash { get; set; } = "";

    public bool TopMost { get; set; }
    public bool AutoStart { get; set; }

    /// <summary>下载目录；为空时使用 WebView2 默认下载目录。</summary>
    public string DownloadDir { get; set; } = "";

    [JsonIgnore]
    public bool IsOffline => !string.IsNullOrWhiteSpace(Bundle);

    [JsonIgnore]
    public string Key => Hash(Encoding.UTF8.GetBytes(
        BundleId.Length == 0 ? Url : Url + "\n" + BundleId)).Substring(0, 12);

    public void Validate()
    {
        Title = (Title ?? "").Trim();
        if (Title.Length == 0) Title = "小壳单页";
        if (Title.Length > 80) Title = Title.Substring(0, 80);

        if (IsOffline)
        {
            if (Bundle.Length > MaxBundleChars)
                throw new InvalidOperationException("离线网页包超过 64 MB 上限");
            Entry = (Entry ?? "index.html").Trim().TrimStart('/');
            if (Entry.Length == 0 || Entry.Contains("..")
                || Entry.IndexOfAny(Path.GetInvalidPathChars()) >= 0)
                throw new InvalidOperationException("离线入口路径不合法");
            if (!Entry.EndsWith(".html", StringComparison.OrdinalIgnoreCase)
                && !Entry.EndsWith(".htm", StringComparison.OrdinalIgnoreCase))
                throw new InvalidOperationException("离线入口必须是 .html / .htm 文件");
            if (BundleId.Length == 0)
            {
                try { BundleId = Hash(Convert.FromBase64String(Bundle)).Substring(0, 12); }
                catch (FormatException)
                {
                    throw new InvalidOperationException("离线网页包不是有效的 Base64");
                }
            }
            Url = new Uri(new Uri("https://tinyshell.local/"), Entry).AbsoluteUri;
        }
        else if (!Uri.TryCreate(Url, UriKind.Absolute, out var uri)
                 || (uri.Scheme != Uri.UriSchemeHttp && uri.Scheme != Uri.UriSchemeHttps))
        {
            throw new InvalidOperationException("单页 exe 只支持 http/https 网址，或带内嵌网页包的离线模式");
        }

        Width = Math.Max(480, Math.Min(Width, 8000));
        Height = Math.Max(320, Math.Min(Height, 6000));

        if (Icon.Length > 2 * 1024 * 1024) throw new InvalidOperationException("图标不能超过 2 MB");
        if (Splash.Length > 4 * 1024 * 1024) throw new InvalidOperationException("启动图不能超过 4 MB");
        DownloadDir = (DownloadDir ?? "").Trim();
        if (DownloadDir.Length > 0 && !Path.IsPathRooted(DownloadDir))
            DownloadDir = Path.GetFullPath(DownloadDir);
    }

    public static string Hash(byte[] bytes) =>
        BitConverter.ToString(HashBytes(bytes)).Replace("-", "").ToLowerInvariant();

    public static byte[] HashBytes(byte[] bytes)
    {
        using var sha = SHA256.Create();
        return sha.ComputeHash(bytes);
    }
}

internal static class SinglePageStore
{
    private const int FooterSize = 48;
    private static readonly byte[] Magic = Encoding.ASCII.GetBytes("TSG1EXE!");

    public static SinglePagePayload? ReadSelf() => ReadFrom(Application.ExecutablePath);

    public static SinglePagePayload? ReadFrom(string path)
    {
        try
        {
            using var stream = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.ReadWrite);
            var length = stream.Length;
            if (length < FooterSize + 2) return null;

            stream.Seek(length - Magic.Length, SeekOrigin.Begin);
            var magic = new byte[Magic.Length];
            ReadExact(stream, magic);
            if (!magic.SequenceEqual(Magic)) return null;

            stream.Seek(length - Magic.Length - 8, SeekOrigin.Begin);
            var payloadLength = ReadInt64(stream);
            if (payloadLength <= 0 || payloadLength > length - FooterSize) return null;

            var payloadOffset = length - FooterSize - payloadLength;
            stream.Seek(payloadOffset, SeekOrigin.Begin);
            var payloadBytes = new byte[payloadLength];
            ReadExact(stream, payloadBytes);
            var expected = new byte[32];
            ReadExact(stream, expected);

            if (!SinglePagePayload.HashBytes(payloadBytes).SequenceEqual(expected))
            {
                Log.Write("single page payload hash mismatch, ignoring");
                return null;
            }

            var payload = JsonConvert.DeserializeObject<SinglePagePayload>(
                Encoding.UTF8.GetString(payloadBytes), AppConfig.JsonSettings);
            if (payload == null) return null;
            payload.Validate();
            return payload;
        }
        catch (Exception ex)
        {
            Log.Write("single page payload unreadable: " + ex.Message);
            return null;
        }
    }

    public static string Build(SinglePagePayload payload, string outputPath) =>
        BuildFrom(Application.ExecutablePath, payload, outputPath);

    /// <summary>把网页目录压成 zip 并转为 Base64，供单页 exe 内嵌。目录需自包含。</summary>
    public static string BuildBundle(string folder)
    {
        var temp = Path.Combine(Path.GetTempPath(), "tinyshell-pack-" + Guid.NewGuid().ToString("N") + ".zip");
        try
        {
            ZipFile.CreateFromDirectory(folder, temp, CompressionLevel.Optimal, false);
            var length = new FileInfo(temp).Length;
            if (length > 64L * 1024 * 1024)
                throw new InvalidOperationException("网页目录压缩后超过 64 MB 上限");
            return Convert.ToBase64String(File.ReadAllBytes(temp));
        }
        finally
        {
            if (File.Exists(temp)) File.Delete(temp);
        }
    }

    /// <summary>把离线包解到按 BundleId 隔离的缓存目录，返回 WebView2 虚拟主机根目录。</summary>
    public static string PrepareBundle(SinglePagePayload payload)
    {
        if (!payload.IsOffline)
            throw new InvalidOperationException("这不是离线网页包");

        var root = Path.Combine(ShellPaths.DataRoot, "single", payload.Key, "web");
        var ready = Path.Combine(root, ".ready");
        if (File.Exists(ready) && File.ReadAllText(ready).Trim() == payload.BundleId)
            return root;

        var temp = root + ".tmp";
        var zipPath = root + ".zip";
        try
        {
            if (Directory.Exists(temp)) Directory.Delete(temp, true);
            Directory.CreateDirectory(temp);
            File.WriteAllBytes(zipPath, Convert.FromBase64String(payload.Bundle));

            var tempRoot = Path.GetFullPath(temp) + Path.DirectorySeparatorChar;
            using (var archive = ZipFile.OpenRead(zipPath))
            {
                foreach (var entry in archive.Entries)
                {
                    var destination = Path.GetFullPath(Path.Combine(temp, entry.FullName));
                    if (!destination.StartsWith(tempRoot, StringComparison.OrdinalIgnoreCase))
                        throw new InvalidDataException("离线包包含越界路径：" + entry.FullName);
                    if (entry.FullName.EndsWith("/", StringComparison.Ordinal))
                    {
                        Directory.CreateDirectory(destination);
                        continue;
                    }
                    Directory.CreateDirectory(Path.GetDirectoryName(destination)!);
                    entry.ExtractToFile(destination, true);
                }
            }

            if (Directory.Exists(root)) Directory.Delete(root, true);
            Directory.Move(temp, root);
            File.WriteAllText(ready, payload.BundleId);
            return root;
        }
        finally
        {
            if (File.Exists(zipPath)) File.Delete(zipPath);
            if (Directory.Exists(temp)) Directory.Delete(temp, true);
        }
    }

    public static string BuildFrom(string sourcePath, SinglePagePayload payload, string outputPath)
    {
        payload.Validate();
        var source = Path.GetFullPath(sourcePath);
        var target = Path.GetFullPath(outputPath);
        if (string.Equals(source, target, StringComparison.OrdinalIgnoreCase))
            throw new InvalidOperationException("不能覆盖正在运行的小壳主程序");

        var payloadBytes = Encoding.UTF8.GetBytes(JsonConvert.SerializeObject(payload, AppConfig.JsonSettings));
        var hash = SinglePagePayload.Hash(payloadBytes);
        var temp = target + ".tmp";
        Directory.CreateDirectory(Path.GetDirectoryName(target)!);

        File.Copy(source, temp, true);
        using (var stream = new FileStream(temp, FileMode.Append, FileAccess.Write, FileShare.None))
        {
            stream.Write(payloadBytes, 0, payloadBytes.Length);
            var hashBytes = HexToBytes(hash);
            stream.Write(hashBytes, 0, hashBytes.Length);
            stream.Write(BitConverter.GetBytes((long)payloadBytes.Length), 0, 8);
            stream.Write(Magic, 0, Magic.Length);
        }

        Directory.CreateDirectory(Path.GetDirectoryName(target)!);
        if (File.Exists(target)) File.Delete(target);
        File.Move(temp, target);

        var sidecar = Path.ChangeExtension(target, ".sha256");
        File.WriteAllText(sidecar, hash + "  " + Path.GetFileName(target) + Environment.NewLine,
            new UTF8Encoding(false));
        Log.Write("single exe exported: " + target);
        return hash;
    }

    private static long ReadInt64(Stream stream)
    {
        var bytes = new byte[8];
        ReadExact(stream, bytes);
        return BitConverter.ToInt64(bytes, 0);
    }

    private static void ReadExact(Stream stream, byte[] buffer)
    {
        var offset = 0;
        while (offset < buffer.Length)
        {
            var read = stream.Read(buffer, offset, buffer.Length - offset);
            if (read <= 0) throw new EndOfStreamException("单页 exe 尾部数据不完整");
            offset += read;
        }
    }

    private static byte[] HexToBytes(string value)
    {
        var bytes = new byte[value.Length / 2];
        for (var i = 0; i < bytes.Length; i++)
            bytes[i] = Convert.ToByte(value.Substring(i * 2, 2), 16);
        return bytes;
    }
}

public sealed class SinglePageWindow : Form
{
    private readonly SinglePagePayload _payload;
    private readonly WebView2 _view = new();
    private Form? _splash;

    public SinglePageWindow(SinglePagePayload payload)
    {
        _payload = payload;
        Text = payload.Title;
        StartPosition = FormStartPosition.CenterScreen;
        ClientSize = new Size(payload.Width, payload.Height);
        MinimumSize = new Size(480, 320);
        BackColor = Color.FromArgb(10, 12, 15);
        DoubleBuffered = true;
        TopMost = payload.TopMost;
        try
        {
            if (!string.IsNullOrWhiteSpace(payload.Icon))
                Icon = DecodeIcon(payload.Icon) ?? System.Drawing.Icon.ExtractAssociatedIcon(Application.ExecutablePath);
            else
                Icon = System.Drawing.Icon.ExtractAssociatedIcon(Application.ExecutablePath);
        }
        catch { }

        _view.Dock = DockStyle.Fill;
        _view.DefaultBackgroundColor = Color.FromArgb(10, 12, 15);
        Controls.Add(_view);
        Shown += async (_, _) => await StartAsync();
        FormClosed += (_, _) =>
        {
            try { _splash?.Close(); } catch { }
        };

        if (payload.AutoStart)
        {
            try
            {
                Startup.Enable("single-" + payload.Key,
                    "\"" + Application.ExecutablePath + "\"");
            }
            catch (Exception ex)
            {
                Log.Write("single autostart failed: " + ex.Message);
            }
        }
    }

    private async System.Threading.Tasks.Task StartAsync()
    {
        try
        {
            if (!string.IsNullOrWhiteSpace(_payload.Splash))
            {
                ShowSplash();
                await System.Threading.Tasks.Task.Delay(1200);
                _splash?.Close();
                _splash = null;
            }

            var userData = Path.Combine(ShellPaths.DataRoot, "single", _payload.Key, "webview");
            Directory.CreateDirectory(userData);
            var environment = await CoreWebView2Environment.CreateAsync(null, userData);
            await _view.EnsureCoreWebView2Async(environment);

            var core = _view.CoreWebView2;
            core.Settings.AreDefaultContextMenusEnabled = true;
            core.Settings.AreDevToolsEnabled = false;
            core.Settings.IsStatusBarEnabled = false;
            core.Settings.IsZoomControlEnabled = true;

            if (!string.IsNullOrWhiteSpace(_payload.DownloadDir))
            {
                try { Directory.CreateDirectory(_payload.DownloadDir); } catch { }
                core.DownloadStarting += (_, e) =>
                {
                    try
                    {
                        if (!Directory.Exists(_payload.DownloadDir)) return;
                        var name = Path.GetFileName(e.ResultFilePath);
                        if (string.IsNullOrWhiteSpace(name)) name = "download";
                        e.ResultFilePath = Path.Combine(_payload.DownloadDir, name);
                    }
                    catch (Exception ex)
                    {
                        Log.Write("download path failed: " + ex.Message);
                    }
                };
            }

            if (_payload.IsOffline)
            {
                var bundleRoot = SinglePageStore.PrepareBundle(_payload);
                core.SetVirtualHostNameToFolderMapping(
                    "tinyshell.local", bundleRoot, CoreWebView2HostResourceAccessKind.Allow);
                Log.Write("single page bundle ready: " + bundleRoot);
            }

            core.NewWindowRequested += (_, e) =>
            {
                e.Handled = true;
                if (_payload.IsOffline && e.Uri.StartsWith("https://tinyshell.local/", StringComparison.OrdinalIgnoreCase))
                    core.Navigate(e.Uri);
                else
                    Shell.OpenExternal(e.Uri);
            };
            core.NavigationStarting += (_, e) =>
            {
                if (_payload.IsOffline)
                {
                    if (!e.Uri.StartsWith("https://tinyshell.local/", StringComparison.OrdinalIgnoreCase))
                    {
                        e.Cancel = true;
                        if (Uri.TryCreate(e.Uri, UriKind.Absolute, out var external)
                            && (external.Scheme == Uri.UriSchemeHttp || external.Scheme == Uri.UriSchemeHttps))
                            Shell.OpenExternal(e.Uri);
                    }
                    return;
                }

                if (!Uri.TryCreate(e.Uri, UriKind.Absolute, out var uri)
                    || (uri.Scheme != Uri.UriSchemeHttp && uri.Scheme != Uri.UriSchemeHttps))
                    e.Cancel = true;
            };
            core.Navigate(_payload.Url);
        }
        catch (Exception ex)
        {
            Log.Write("single page webview failed: " + ex);
            MessageBox.Show(this, "网页内核启动失败：\n" + ex.Message + "\n\n日志：" + Log.FilePath,
                Text, MessageBoxButtons.OK, MessageBoxIcon.Error);
        }
    }

    private void ShowSplash()
    {
        try
        {
            var bytes = Convert.FromBase64String(_payload.Splash);
            using var ms = new MemoryStream(bytes);
            using var source = Image.FromStream(ms);
            var form = new Form
            {
                FormBorderStyle = FormBorderStyle.None,
                StartPosition = FormStartPosition.CenterScreen,
                ShowInTaskbar = false,
                TopMost = true,
                BackColor = Color.FromArgb(10, 12, 15),
                ClientSize = new Size(_payload.Width, _payload.Height)
            };
            var picture = new PictureBox
            {
                Dock = DockStyle.Fill,
                SizeMode = PictureBoxSizeMode.Zoom,
                Image = new Bitmap(source)
            };
            form.Controls.Add(picture);
            form.Show();
            _splash = form;
        }
        catch (Exception ex)
        {
            Log.Write("splash failed: " + ex.Message);
        }
    }

    private static Icon? DecodeIcon(string base64)
    {
        try
        {
            var bytes = Convert.FromBase64String(base64);
            using var ms = new MemoryStream(bytes);
            using var bitmap = new Bitmap(ms);
            var handle = bitmap.GetHicon();
            using var temp = Icon.FromHandle(handle);
            return new Icon(temp, 32, 32);
        }
        catch
        {
            return null;
        }
    }
}
