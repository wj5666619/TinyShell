using System;
using System.Drawing;
using System.IO;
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
    public string Url { get; set; } = "";
    public string Title { get; set; } = "小壳单页";
    public int Width { get; set; } = 1100;
    public int Height { get; set; } = 800;

    [JsonIgnore]
    public string Key => Hash(Encoding.UTF8.GetBytes(Url)).Substring(0, 12);

    public void Validate()
    {
        Title = (Title ?? "").Trim();
        if (Title.Length == 0) Title = "小壳单页";
        if (Title.Length > 80) Title = Title.Substring(0, 80);
        if (!Uri.TryCreate(Url, UriKind.Absolute, out var uri)
            || (uri.Scheme != Uri.UriSchemeHttp && uri.Scheme != Uri.UriSchemeHttps))
            throw new InvalidOperationException("单页 exe 只支持 http/https 网址");
        Width = Math.Max(480, Math.Min(Width, 8000));
        Height = Math.Max(320, Math.Min(Height, 6000));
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

    public SinglePageWindow(SinglePagePayload payload)
    {
        _payload = payload;
        Text = payload.Title;
        StartPosition = FormStartPosition.CenterScreen;
        ClientSize = new Size(payload.Width, payload.Height);
        MinimumSize = new Size(480, 320);
        BackColor = Color.FromArgb(10, 12, 15);
        DoubleBuffered = true;
        try { Icon = Icon.ExtractAssociatedIcon(Application.ExecutablePath); } catch { }

        _view.Dock = DockStyle.Fill;
        _view.DefaultBackgroundColor = Color.FromArgb(10, 12, 15);
        Controls.Add(_view);
        Shown += async (_, _) => await StartAsync();
    }

    private async System.Threading.Tasks.Task StartAsync()
    {
        try
        {
            var userData = Path.Combine(ShellPaths.DataRoot, "single", _payload.Key, "webview");
            Directory.CreateDirectory(userData);
            var environment = await CoreWebView2Environment.CreateAsync(null, userData);
            await _view.EnsureCoreWebView2Async(environment);

            var core = _view.CoreWebView2;
            core.Settings.AreDefaultContextMenusEnabled = true;
            core.Settings.AreDevToolsEnabled = false;
            core.Settings.IsStatusBarEnabled = false;
            core.Settings.IsZoomControlEnabled = true;
            core.NewWindowRequested += (_, e) =>
            {
                e.Handled = true;
                Shell.OpenExternal(e.Uri);
            };
            core.NavigationStarting += (_, e) =>
            {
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
}
