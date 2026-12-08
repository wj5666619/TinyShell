using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Drawing;
using System.Drawing.Imaging;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Management;
using System.Net;
using System.Net.Http;
using System.Net.Sockets;
using System.Runtime.InteropServices;
using System.Speech.Synthesis;
using System.Text;
using System.Threading;
using System.Threading.Tasks;
using Newtonsoft.Json;
using Newtonsoft.Json.Linq;
using ZXing;
using ZXing.Common;

namespace TinyShell;

/// <summary>
/// 1.6.0 实验室：局域网文件页、语音转文字、硬件信息、Syncthing、TTS 与 Ollama 代理。
/// 所有外部程序都只从本机数据目录或已安装位置调用，不随 exe 分发。
/// </summary>
internal sealed class LabService : IDisposable
{
    private readonly string _dataDir;
    private readonly string _webRoot;
    private readonly string _labDir;
    private static readonly HttpClient Http = CreateHttpClient();

    private TcpListener? _lanListener;
    private CancellationTokenSource? _lanCts;
    private string? _lanUrl;
    private string? _lanFolder;
    private string? _lanToken;

    private Process? _syncthing;
    private SpeechSynthesizer? _speech;
    private readonly object _speechLock = new object();

    public LabService(string dataDir, string webRoot)
    {
        _dataDir = dataDir;
        _webRoot = webRoot;
        _labDir = Path.Combine(dataDir, "lab");
        Directory.CreateDirectory(_labDir);
    }

    private static HttpClient CreateHttpClient()
    {
        var handler = new HttpClientHandler
        {
            AllowAutoRedirect = true,
            AutomaticDecompression = DecompressionMethods.GZip | DecompressionMethods.Deflate,
            UseCookies = false
        };
        var client = new HttpClient(handler) { Timeout = TimeSpan.FromSeconds(30) };
        client.DefaultRequestHeaders.UserAgent.ParseAdd("TinyShell-Lab/1.8.0");
        return client;
    }

    // ───────────────────────── 状态 ─────────────────────────

    public JObject GetStatus()
    {
        var whisper = FindWhisper();
        var syncthing = FindSyncthing();
        return new JObject
        {
            ["version"] = Program.VersionText(),
            ["dataDir"] = _dataDir,
            ["labDir"] = _labDir,
            ["lan"] = new JObject
            {
                ["running"] = _lanListener != null,
                ["url"] = _lanUrl ?? "",
                ["folder"] = _lanFolder ?? "",
                ["token"] = _lanToken ?? ""
            },
            ["whisper"] = new JObject
            {
                ["installed"] = whisper != null,
                ["path"] = whisper ?? "",
                ["model"] = FindWhisperModel() ?? ""
            },
            ["syncthing"] = new JObject
            {
                ["installed"] = syncthing != null,
                ["path"] = syncthing ?? "",
                ["running"] = _syncthing is { HasExited: false },
                ["url"] = "http://127.0.0.1:8384/"
            },
            ["tts"] = new JObject
            {
                ["voices"] = GetVoices()
            },
            ["ollama"] = new JObject
            {
                ["baseUrl"] = "http://127.0.0.1:11434"
            }
        };
    }

    // ───────────────────────── 局域网文件页 ─────────────────────────

    public JObject StartLan(string folder, int port)
    {
        folder = Path.GetFullPath(folder);
        if (!Directory.Exists(folder))
            throw new InvalidOperationException("文件夹不存在：" + folder);
        if (port < 0 || port > 65535)
            throw new InvalidOperationException("端口 invalid");
        if (_lanListener != null)
            throw new InvalidOperationException("局域网页面已经在运行：" + _lanUrl);

        if (port == 0)
        {
            port = FindFreePort();
        }

        _lanToken = Guid.NewGuid().ToString("N").Substring(0, 8);
        _lanFolder = folder;
        _lanCts = new CancellationTokenSource();
        _lanListener = new TcpListener(IPAddress.Any, port);
        try
        {
            _lanListener.Start();
        }
        catch (SocketException) when (port != 0)
        {
            // 8765 被占用时退回系统分配端口，页面直接显示真实端口。
            try { _lanListener.Stop(); } catch { }
            _lanListener = new TcpListener(IPAddress.Any, 0);
            _lanListener.Start();
            port = ((IPEndPoint)_lanListener.LocalEndpoint).Port;
        }

        var localIp = GetLocalIpv4();
        _lanUrl = $"http://{localIp}:{port}/?k={_lanToken}";
        var token = _lanToken;
        var cts = _lanCts;
        var listener = _lanListener;
        _ = Task.Run(() => AcceptLoopAsync(listener, folder, token, cts.Token));

        Log.Write($"lab lan start: {_lanUrl} -> {folder}");
        return new JObject
        {
            ["running"] = true,
            ["url"] = _lanUrl,
            ["port"] = port,
            ["folder"] = folder,
            ["ip"] = localIp
        };
    }

    public JObject StopLan()
    {
        try { _lanCts?.Cancel(); } catch { }
        try { _lanListener?.Stop(); } catch { }
        _lanListener = null;
        _lanCts = null;
        _lanUrl = null;
        _lanFolder = null;
        _lanToken = null;
        Log.Write("lab lan stopped");
        return new JObject { ["running"] = false };
    }

    private async Task AcceptLoopAsync(TcpListener listener, string folder, string token, CancellationToken ct)
    {
        while (!ct.IsCancellationRequested)
        {
            TcpClient client;
            try
            {
                client = await listener.AcceptTcpClientAsync().ConfigureAwait(false);
            }
            catch (ObjectDisposedException) { break; }
            catch (SocketException) { break; }
            catch (Exception ex)
            {
                Log.Write("lab lan accept: " + ex.Message);
                continue;
            }

            _ = Task.Run(() => HandleClientAsync(client, folder, token), ct);
        }
    }

    private async Task HandleClientAsync(TcpClient client, string folder, string token)
    {
        using (client)
        {
            try
            {
                client.ReceiveTimeout = 15000;
                client.SendTimeout = 15000;
                using var stream = client.GetStream();
                using var reader = new StreamReader(stream, Encoding.UTF8, false, 1024, true);
                using var writer = new StreamWriter(stream, new UTF8Encoding(false), 1024, true)
                {
                    NewLine = "\r\n",
                    AutoFlush = true
                };

                var requestLine = await reader.ReadLineAsync().ConfigureAwait(false);
                if (string.IsNullOrWhiteSpace(requestLine)) return;
                var parts = requestLine.Split(' ');
                if (parts.Length < 2) return;
                var method = parts[0].ToUpperInvariant();
                var target = parts[1];

                var headers = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
                string? line;
                while (!string.IsNullOrEmpty(line = await reader.ReadLineAsync().ConfigureAwait(false)))
                {
                    var colon = line.IndexOf(':');
                    if (colon > 0) headers[line.Substring(0, colon).Trim()] = line.Substring(colon + 1).Trim();
                }

                var uri = new Uri("http://localhost" + target);
                var query = ParseQuery(uri.Query);
                if (!query.TryGetValue("k", out var key) || key != token)
                {
                    await WriteTextAsync(writer, 403, "Forbidden", "text/plain; charset=utf-8", "链接密钥不对").ConfigureAwait(false);
                    return;
                }

                if (method == "GET" && uri.AbsolutePath == "/")
                {
                    var html = BuildLanPage(folder, token);
                    await WriteTextAsync(writer, 200, "OK", "text/html; charset=utf-8", html).ConfigureAwait(false);
                    return;
                }

                if (method == "GET" && uri.AbsolutePath == "/download")
                {
                    var rel = query.TryGetValue("path", out var p) ? p : "";
                    var full = SafeCombine(folder, rel);
                    if (full == null || !File.Exists(full))
                    {
                        await WriteTextAsync(writer, 404, "Not Found", "text/plain; charset=utf-8", "文件不存在").ConfigureAwait(false);
                        return;
                    }

                    var info = new FileInfo(full);
                    writer.WriteLine("HTTP/1.1 200 OK");
                    writer.WriteLine("Content-Type: application/octet-stream");
                    writer.WriteLine("Content-Length: " + info.Length);
                    writer.WriteLine("Content-Disposition: attachment; filename*=UTF-8''" + Uri.EscapeDataString(info.Name));
                    writer.WriteLine("Connection: close");
                    writer.WriteLine();
                    await writer.FlushAsync().ConfigureAwait(false);
                    using var file = File.OpenRead(full);
                    await file.CopyToAsync(stream).ConfigureAwait(false);
                    return;
                }

                if (method == "PUT" && uri.AbsolutePath == "/upload")
                {
                    var name = query.TryGetValue("name", out var n) ? Path.GetFileName(n) : "";
                    if (string.IsNullOrWhiteSpace(name)) name = "upload.bin";
                    var full = SafeCombine(folder, name);
                    if (full == null)
                    {
                        await WriteTextAsync(writer, 400, "Bad Request", "text/plain; charset=utf-8", "文件名不合法").ConfigureAwait(false);
                        return;
                    }

                    var length = headers.TryGetValue("Content-Length", out var lenText)
                        && long.TryParse(lenText, out var parsed) ? parsed : 0;
                    if (length <= 0 || length > 1024L * 1024 * 1024)
                    {
                        await WriteTextAsync(writer, 400, "Bad Request", "text/plain; charset=utf-8", "文件大小不合法").ConfigureAwait(false);
                        return;
                    }

                    var buffer = new byte[81920];
                    long remaining = length;
                    using (var output = File.Create(full))
                    {
                        while (remaining > 0)
                        {
                            var read = await stream.ReadAsync(buffer, 0, (int)Math.Min(buffer.Length, remaining)).ConfigureAwait(false);
                            if (read <= 0) break;
                            await output.WriteAsync(buffer, 0, read).ConfigureAwait(false);
                            remaining -= read;
                        }
                    }

                    await WriteTextAsync(writer, 200, "OK", "application/json; charset=utf-8",
                        JsonConvert.SerializeObject(new { ok = true, name = Path.GetFileName(full), size = new FileInfo(full).Length }))
                        .ConfigureAwait(false);
                    return;
                }

                await WriteTextAsync(writer, 404, "Not Found", "text/plain; charset=utf-8", "没有这个页面").ConfigureAwait(false);
            }
            catch (Exception ex)
            {
                Log.Write("lab lan client: " + ex.Message);
            }
        }
    }

    private static async Task WriteTextAsync(StreamWriter writer, int status, string reason, string type, string body)
    {
        var bytes = Encoding.UTF8.GetBytes(body);
        writer.WriteLine($"HTTP/1.1 {status} {reason}");
        writer.WriteLine("Content-Type: " + type);
        writer.WriteLine("Content-Length: " + bytes.Length);
        writer.WriteLine("Connection: close");
        writer.WriteLine();
        await writer.FlushAsync().ConfigureAwait(false);
        await writer.BaseStream.WriteAsync(bytes, 0, bytes.Length).ConfigureAwait(false);
    }

    private static Dictionary<string, string> ParseQuery(string query)
    {
        var result = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
        foreach (var pair in query.TrimStart('?').Split(new[] { '&' }, StringSplitOptions.RemoveEmptyEntries))
        {
            var idx = pair.IndexOf('=');
            var key = idx >= 0 ? pair.Substring(0, idx) : pair;
            var value = idx >= 0 ? pair.Substring(idx + 1) : "";
            result[WebUtility.UrlDecode(key)] = WebUtility.UrlDecode(value);
        }
        return result;
    }

    private static string? SafeCombine(string folder, string relative)
    {
        if (string.IsNullOrWhiteSpace(relative) || relative.Contains("..")) return null;
        var root = Path.GetFullPath(folder);
        var full = Path.GetFullPath(Path.Combine(root, relative));
        var prefix = root.TrimEnd(Path.DirectorySeparatorChar) + Path.DirectorySeparatorChar;
        return full.StartsWith(prefix, StringComparison.OrdinalIgnoreCase) ? full : null;
    }

    private static int FindFreePort()
    {
        var listener = new TcpListener(IPAddress.Loopback, 0);
        listener.Start();
        var port = ((IPEndPoint)listener.LocalEndpoint).Port;
        listener.Stop();
        return port;
    }

    private static string GetLocalIpv4()
    {
        try
        {
            foreach (var address in Dns.GetHostEntry(Dns.GetHostName()).AddressList)
            {
                if (address.AddressFamily == AddressFamily.InterNetwork
                    && !IPAddress.IsLoopback(address))
                    return address.ToString();
            }
        }
        catch { }
        return "127.0.0.1";
    }

    private static string BuildLanPage(string folder, string token)
    {
        var files = Directory.EnumerateFiles(folder)
            .Select(path => new FileInfo(path))
            .OrderBy(info => info.Name)
            .ToList();
        var list = new StringBuilder();
        foreach (var file in files)
        {
            var name = WebUtility.HtmlEncode(file.Name);
            var href = "/download?path=" + Uri.EscapeDataString(file.Name) + "&k=" + Uri.EscapeDataString(token);
            list.Append($"<li><a href=\"{href}\">{name}</a><span>{FormatSize(file.Length)}</span></li>");
        }
        if (files.Count == 0) list.Append("<li class=\"empty\">这个文件夹还没有文件</li>");

        return """
<!doctype html><html lang="zh-CN"><head><meta charset="utf-8">
<meta name="viewport" content="width=device-width,initial-scale=1">
<title>小壳 · 局域网文件</title>
<style>
:root{color-scheme:dark;--bg:#0b0f14;--card:#141b23;--line:#27323d;--text:#eaf1f8;--muted:#8b9aaa;--blue:#4f9bff}
*{box-sizing:border-box}body{margin:0;background:radial-gradient(circle at 20% 0,#12324d, transparent 40%),var(--bg);color:var(--text);font:15px/1.5 -apple-system,BlinkMacSystemFont,"Segoe UI","Microsoft YaHei",sans-serif}
.wrap{max-width:760px;margin:0 auto;padding:28px 16px 48px}
h1{font-size:24px;margin:0 0 6px}.sub{color:var(--muted);margin-bottom:18px}
.card{background:var(--card);border:1px solid var(--line);border-radius:16px;padding:18px;margin:14px 0}
ul{list-style:none;margin:0;padding:0}li{display:flex;justify-content:space-between;gap:16px;padding:12px 0;border-bottom:1px solid var(--line)}
li:last-child{border:0}a{color:var(--text);text-decoration:none}span{color:var(--muted);font-size:13px}
.empty{color:var(--muted)}
.upload{border:1px dashed #3b4a5a;border-radius:14px;padding:22px;text-align:center;color:var(--muted);margin-top:10px}
input[type=file]{display:none}.btn{display:inline-block;background:var(--blue);color:#fff;border:0;border-radius:10px;padding:10px 16px;font:inherit;cursor:pointer}
.status{color:var(--muted);font-size:13px;margin-top:10px}
</style></head><body><div class="wrap">
<h1>小壳 · 局域网文件</h1><div class="sub">同一个 Wi-Fi 下，用手机浏览器打开这个地址即可下载或上传。</div>
<div class="card"><ul>__LIST__</ul></div>
<div class="card"><div class="upload" id="drop">把文件拖到这里，或
<label class="btn" for="file">选择文件</label><input id="file" type="file" multiple></div><div class="status" id="status"></div></div>
</div><script>
var token="__TOKEN__";
function upload(files){Array.from(files||[]).forEach(function(file){
 var xhr=new XMLHttpRequest();xhr.open('PUT','/upload?name='+encodeURIComponent(file.name)+'&k='+encodeURIComponent(token));
 xhr.upload.onprogress=function(e){if(e.lengthComputable)document.getElementById('status').textContent=file.name+' '+Math.round(e.loaded/e.total*100)+'%';};
 xhr.onload=function(){document.getElementById('status').textContent=file.name+' 已上传';setTimeout(function(){location.reload()},600)};
 xhr.onerror=function(){document.getElementById('status').textContent=file.name+' 上传失败'};
 xhr.send(file);});}
document.getElementById('file').onchange=function(e){upload(e.target.files)};
var drop=document.getElementById('drop');drop.ondragover=function(e){e.preventDefault();drop.style.borderColor='#4f9bff'};
drop.ondragleave=function(){drop.style.borderColor='#3b4a5a'};
drop.ondrop=function(e){e.preventDefault();drop.style.borderColor='#3b4a5a';upload(e.dataTransfer.files)};
</script></body></html>
""".Replace("__LIST__", list.ToString()).Replace("__TOKEN__", token);
    }

    private static string FormatSize(long bytes)
    {
        if (bytes < 1024) return bytes + " B";
        if (bytes < 1024 * 1024) return (bytes / 1024.0).ToString("0.0", CultureInfo.InvariantCulture) + " KB";
        if (bytes < 1024L * 1024 * 1024) return (bytes / 1024.0 / 1024).ToString("0.0", CultureInfo.InvariantCulture) + " MB";
        return (bytes / 1024.0 / 1024 / 1024).ToString("0.0", CultureInfo.InvariantCulture) + " GB";
    }

    // ───────────────────────── 条码 / 二维码 ─────────────────────────

    public JObject ScanBarcode(string imagePath)
    {
        if (!File.Exists(imagePath)) throw new InvalidOperationException("图片不存在：" + imagePath);
        using var bitmap = new Bitmap(imagePath);
        var rect = new Rectangle(0, 0, bitmap.Width, bitmap.Height);
        var data = bitmap.LockBits(rect, ImageLockMode.ReadOnly, PixelFormat.Format32bppArgb);
        try
        {
            var bytes = new byte[Math.Abs(data.Stride) * bitmap.Height];
            Marshal.Copy(data.Scan0, bytes, 0, bytes.Length);
            var reader = new BarcodeReaderGeneric
            {
                AutoRotate = true,
                Options = new DecodingOptions
                {
                    TryHarder = true,
                    PossibleFormats = new List<BarcodeFormat>
                    {
                        BarcodeFormat.QR_CODE,
                        BarcodeFormat.DATA_MATRIX,
                        BarcodeFormat.CODE_128,
                        BarcodeFormat.CODE_39,
                        BarcodeFormat.EAN_13,
                        BarcodeFormat.EAN_8,
                        BarcodeFormat.UPC_A,
                        BarcodeFormat.UPC_E
                    }
                }
            };
            var result = reader.Decode(bytes, bitmap.Width, bitmap.Height, RGBLuminanceSource.BitmapFormat.BGRA32);
            return new JObject
            {
                ["ok"] = result != null,
                ["text"] = result?.Text ?? "",
                ["format"] = result?.BarcodeFormat.ToString() ?? "",
                ["points"] = result?.ResultPoints?.Length ?? 0
            };
        }
        finally
        {
            bitmap.UnlockBits(data);
        }
    }

    // ───────────────────────── 语音转文字 ─────────────────────────

    public string? FindWhisper()
    {
        var candidates = new[]
        {
            Path.Combine(_labDir, "whisper", "whisper-cli.exe"),
            Path.Combine(_labDir, "whisper", "main.exe"),
            Path.Combine(_labDir, "whisper-cli.exe"),
            Path.Combine(_dataDir, "tools", "whisper", "whisper-cli.exe"),
            Path.Combine(_webRoot, "tools", "whisper", "whisper-cli.exe")
        };
        return candidates.FirstOrDefault(File.Exists);
    }

    public string? FindWhisperModel()
    {
        var dirs = new[]
        {
            Path.Combine(_labDir, "whisper"),
            Path.Combine(_labDir, "whisper-models"),
            _labDir
        };
        foreach (var dir in dirs)
        {
            if (!Directory.Exists(dir)) continue;
            foreach (var name in new[] { "ggml-base.bin", "ggml-small.bin", "ggml-medium.bin", "ggml-tiny.bin" })
            {
                var path = Path.Combine(dir, name);
                if (File.Exists(path)) return path;
            }
        }
        return null;
    }

    public async Task<JObject> TranscribeAsync(string audioPath)
    {
        if (!File.Exists(audioPath)) throw new InvalidOperationException("音频文件不存在：" + audioPath);
        var exe = FindWhisper() ?? throw new InvalidOperationException("还没有安装 whisper.cpp。把 whisper-cli.exe 放进数据目录 lab\\whisper，并下载 ggml-base.bin 模型。");
        var model = FindWhisperModel() ?? throw new InvalidOperationException("缺少 whisper 模型文件（ggml-base.bin）。");

        var outBase = Path.Combine(_labDir, "transcribe-" + DateTime.Now.ToString("yyyyMMdd-HHmmss"));
        var args = $"-m \"{model}\" -f \"{audioPath}\" -otxt -of \"{outBase}\"";
        var psi = new ProcessStartInfo(exe, args)
        {
            UseShellExecute = false,
            CreateNoWindow = true,
            RedirectStandardOutput = true,
            RedirectStandardError = true,
            WorkingDirectory = Path.GetDirectoryName(exe) ?? _labDir
        };

        using var process = Process.Start(psi) ?? throw new InvalidOperationException("无法启动 whisper.cpp");
        var outputTask = process.StandardOutput.ReadToEndAsync();
        var errorTask = process.StandardError.ReadToEndAsync();
        var exited = await Task.Run(() => process.WaitForExit(600000)).ConfigureAwait(false);
        if (!exited)
        {
            try { process.Kill(); } catch { }
            throw new InvalidOperationException("转写超过 10 分钟，已停止。建议换更小的模型或更短的音频。");
        }

        var output = (await outputTask.ConfigureAwait(false)) + "\n" + (await errorTask.ConfigureAwait(false));
        var textPath = outBase + ".txt";
        var text = File.Exists(textPath) ? File.ReadAllText(textPath, Encoding.UTF8).Trim() : "";
        if (string.IsNullOrWhiteSpace(text)) text = output.Trim();
        return new JObject
        {
            ["text"] = text,
            ["output"] = output,
            ["elapsed"] = "完成",
            ["file"] = textPath
        };
    }

    // ───────────────────────── 硬件信息 ─────────────────────────

    public JObject GetHardware()
    {
        var result = new JObject();
        try
        {
            using var cpuSearcher = new ManagementObjectSearcher("SELECT Name, LoadPercentage FROM Win32_Processor");
            foreach (ManagementObject obj in cpuSearcher.Get())
            {
                result["cpuName"] = (obj["Name"] ?? "").ToString()?.Trim();
                result["cpuLoad"] = Convert.ToInt32(obj["LoadPercentage"] ?? 0);
                break;
            }
        }
        catch (Exception ex) { result["cpuError"] = ex.Message; }

        try
        {
            using var osSearcher = new ManagementObjectSearcher(
                "SELECT TotalVisibleMemorySize, FreePhysicalMemory, LastBootUpTime FROM Win32_OperatingSystem");
            foreach (ManagementObject obj in osSearcher.Get())
            {
                var total = Convert.ToInt64(obj["TotalVisibleMemorySize"] ?? 0L) * 1024;
                var free = Convert.ToInt64(obj["FreePhysicalMemory"] ?? 0L) * 1024;
                result["memTotal"] = total;
                result["memFree"] = free;
                result["memUsed"] = total - free;
                result["memPercent"] = total <= 0 ? 0 : Math.Round((total - free) * 100.0 / total, 1);
                try
                {
                    var boot = ManagementDateTimeConverter.ToDateTime((obj["LastBootUpTime"] ?? "").ToString());
                    result["uptimeMinutes"] = (long)(DateTime.Now - boot).TotalMinutes;
                }
                catch { }
                break;
            }
        }
        catch (Exception ex) { result["memError"] = ex.Message; }

        try
        {
            using var gpuSearcher = new ManagementObjectSearcher("SELECT Name FROM Win32_VideoController");
            var names = new List<string>();
            foreach (ManagementObject obj in gpuSearcher.Get())
            {
                var name = (obj["Name"] ?? "").ToString()?.Trim();
                if (!string.IsNullOrWhiteSpace(name) && !names.Contains(name!)) names.Add(name!);
            }
            result["gpu"] = string.Join(" / ", names);
        }
        catch (Exception ex) { result["gpuError"] = ex.Message; }

        var disks = new JArray();
        foreach (var drive in DriveInfo.GetDrives().Where(d => d.IsReady && d.DriveType == DriveType.Fixed))
        {
            disks.Add(new JObject
            {
                ["name"] = drive.Name,
                ["total"] = drive.TotalSize,
                ["free"] = drive.AvailableFreeSpace,
                ["format"] = drive.DriveFormat
            });
        }
        result["disks"] = disks;
        result["time"] = DateTime.Now.ToString("HH:mm:ss");
        return result;
    }

    // ───────────────────────── Syncthing ─────────────────────────

    public string? FindSyncthing()
    {
        var candidates = new[]
        {
            Path.Combine(_labDir, "syncthing", "syncthing.exe"),
            Path.Combine(_labDir, "syncthing.exe"),
            Path.Combine(_dataDir, "tools", "syncthing", "syncthing.exe"),
            Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ProgramFiles), "Syncthing", "syncthing.exe"),
            Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ProgramFilesX86), "Syncthing", "syncthing.exe"),
            Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "Programs", "Syncthing", "syncthing.exe")
        };
        return candidates.FirstOrDefault(File.Exists);
    }

    public JObject StartSyncthing()
    {
        if (_syncthing is { HasExited: false })
            return new JObject { ["running"] = true, ["url"] = "http://127.0.0.1:8384/" };
        var exe = FindSyncthing() ?? throw new InvalidOperationException("还没有安装 Syncthing。把 syncthing.exe 放进数据目录 lab\\syncthing。");
        var psi = new ProcessStartInfo(exe, "serve --gui-address=127.0.0.1:8384 --no-browser")
        {
            UseShellExecute = false,
            CreateNoWindow = true,
            WorkingDirectory = Path.GetDirectoryName(exe) ?? _labDir
        };
        _syncthing = Process.Start(psi) ?? throw new InvalidOperationException("无法启动 Syncthing");
        Log.Write("lab syncthing start: " + exe);
        return new JObject { ["running"] = true, ["url"] = "http://127.0.0.1:8384/", ["path"] = exe };
    }

    public JObject StopSyncthing()
    {
        try
        {
            if (_syncthing is { HasExited: false }) _syncthing.Kill();
        }
        catch { }
        _syncthing = null;
        return new JObject { ["running"] = false };
    }

    // ───────────────────────── TTS ─────────────────────────

    public JArray GetVoices()
    {
        var array = new JArray();
        try
        {
            using var synth = new SpeechSynthesizer();
            foreach (var voice in synth.GetInstalledVoices())
            {
                if (voice.Enabled)
                {
                    array.Add(new JObject
                    {
                        ["name"] = voice.VoiceInfo.Name,
                        ["culture"] = voice.VoiceInfo.Culture?.Name ?? "",
                        ["gender"] = voice.VoiceInfo.Gender.ToString()
                    });
                }
            }
        }
        catch { }
        return array;
    }

    public JObject Speak(string text, string? voiceName, int rate, int volume)
    {
        if (string.IsNullOrWhiteSpace(text)) throw new InvalidOperationException("要朗读的文字是空的");
        lock (_speechLock)
        {
            _speech ??= new SpeechSynthesizer();
            _speech.SpeakCompleted -= OnSpeechCompleted;
            _speech.SpeakCompleted += OnSpeechCompleted;
            try
            {
                if (!string.IsNullOrWhiteSpace(voiceName))
                {
                    _speech.SelectVoice(voiceName);
                }
            }
            catch { }
            _speech.Rate = Math.Max(-10, Math.Min(10, rate));
            _speech.Volume = Math.Max(0, Math.Min(100, volume));
            _speech.SpeakAsyncCancelAll();
            _speech.SpeakAsync(text);
        }
        return new JObject { ["speaking"] = true };
    }

    private void OnSpeechCompleted(object? sender, SpeakCompletedEventArgs e)
    {
        Log.Write("lab tts completed: " + e.Cancelled);
    }

    public JObject StopSpeak()
    {
        lock (_speechLock)
        {
            _speech?.SpeakAsyncCancelAll();
        }
        return new JObject { ["speaking"] = false };
    }

    // ───────────────────────── HTTP 代理 ─────────────────────────

    public async Task<JObject> HttpRequestAsync(string method, string url,
        Dictionary<string, string>? headers, string? body)
    {
        if (!Uri.TryCreate(url, UriKind.Absolute, out var uri)
            || (uri.Scheme != "http" && uri.Scheme != "https"))
            throw new InvalidOperationException("只支持 http/https 地址");

        using var request = new HttpRequestMessage(new HttpMethod(method.ToUpperInvariant()), uri);
        if (!string.IsNullOrEmpty(body))
            request.Content = new StringContent(body, Encoding.UTF8, "text/plain");

        if (headers != null)
        {
            foreach (var pair in headers)
            {
                if (string.Equals(pair.Key, "Content-Type", StringComparison.OrdinalIgnoreCase) && request.Content != null)
                {
                    request.Content.Headers.Remove("Content-Type");
                    request.Content.Headers.TryAddWithoutValidation("Content-Type", pair.Value);
                }
                else if (!request.Headers.TryAddWithoutValidation(pair.Key, pair.Value) && request.Content != null)
                {
                    request.Content.Headers.TryAddWithoutValidation(pair.Key, pair.Value);
                }
            }
        }

        var started = Stopwatch.StartNew();
        using var response = await Http.SendAsync(request).ConfigureAwait(false);
        var bytes = await response.Content.ReadAsByteArrayAsync().ConfigureAwait(false);
        var text = Encoding.UTF8.GetString(bytes, 0, Math.Min(bytes.Length, 2 * 1024 * 1024));
        var responseHeaders = new JObject();
        foreach (var header in response.Headers)
            responseHeaders[header.Key] = string.Join(", ", header.Value);
        foreach (var header in response.Content.Headers)
            responseHeaders[header.Key] = string.Join(", ", header.Value);

        return new JObject
        {
            ["status"] = (int)response.StatusCode,
            ["reason"] = response.ReasonPhrase ?? "",
            ["headers"] = responseHeaders,
            ["body"] = text,
            ["ms"] = started.ElapsedMilliseconds,
            ["truncated"] = bytes.Length > 2 * 1024 * 1024
        };
    }

    // ───────────────────────── Ollama ─────────────────────────

    public async Task<JArray> OllamaModelsAsync(string baseUrl)
    {
        baseUrl = NormalizeBaseUrl(baseUrl);
        var response = await Http.GetAsync(baseUrl + "/api/tags").ConfigureAwait(false);
        var text = await response.Content.ReadAsStringAsync().ConfigureAwait(false);
        if (!response.IsSuccessStatusCode)
            throw new InvalidOperationException("Ollama 返回 " + (int)response.StatusCode + "：" + text);
        var json = JObject.Parse(text);
        var array = new JArray();
        foreach (var model in json["models"] as JArray ?? new JArray())
        {
            array.Add(new JObject
            {
                ["name"] = model["name"]?.ToString() ?? "",
                ["size"] = model["size"]?.ToObject<long>() ?? 0,
                ["modified"] = model["modified_at"]?.ToString() ?? ""
            });
        }
        return array;
    }

    public async Task<JObject> OllamaChatAsync(string baseUrl, string model, string prompt, string? system)
    {
        if (string.IsNullOrWhiteSpace(model)) throw new InvalidOperationException("先选择一个模型");
        if (string.IsNullOrWhiteSpace(prompt)) throw new InvalidOperationException("输入内容是空的");
        baseUrl = NormalizeBaseUrl(baseUrl);

        var messages = new JArray();
        if (!string.IsNullOrWhiteSpace(system))
            messages.Add(new JObject { ["role"] = "system", ["content"] = system });
        messages.Add(new JObject { ["role"] = "user", ["content"] = prompt });

        var payload = new JObject
        {
            ["model"] = model,
            ["messages"] = messages,
            ["stream"] = false
        };
        var content = new StringContent(payload.ToString(Formatting.None), Encoding.UTF8, "application/json");
        using var response = await Http.PostAsync(baseUrl + "/api/chat", content).ConfigureAwait(false);
        var text = await response.Content.ReadAsStringAsync().ConfigureAwait(false);
        if (!response.IsSuccessStatusCode)
            throw new InvalidOperationException("Ollama 返回 " + (int)response.StatusCode + "：" + text);
        var json = JObject.Parse(text);
        return new JObject
        {
            ["content"] = json["message"]?["content"]?.ToString() ?? text,
            ["model"] = json["model"]?.ToString() ?? model,
            ["done"] = json["done"]?.ToObject<bool>() ?? true,
            ["raw"] = text
        };
    }

    private static string NormalizeBaseUrl(string? baseUrl)
    {
        if (string.IsNullOrWhiteSpace(baseUrl)) baseUrl = "http://127.0.0.1:11434";
        return baseUrl!.Trim().TrimEnd('/');
    }

    public void Dispose()
    {
        StopLan();
        StopSyncthing();
        lock (_speechLock)
        {
            try { _speech?.Dispose(); } catch { }
            _speech = null;
        }
    }
}
