using System.Net;
using System.Net.Sockets;
using System.Text;
using Newtonsoft.Json.Linq;

namespace TinyShell;

/// <summary>
/// 极简 HTTP 服务（只绑 127.0.0.1）：不依赖 HttpListener，免去 urlacl / 管理员权限。
/// 请求 → AiPage → JSON。截图和 PDF 直接回二进制。
/// </summary>
internal sealed class AiHttpServer : IDisposable
{
    private readonly int _port;
    private readonly AiPage _page;
    private readonly string? _token;
    private readonly Action _shutdown;
    private readonly CancellationTokenSource _cts = new();
    private TcpListener? _listener;

    public AiHttpServer(int port, AiPage page, string? token, Action shutdown)
    {
        _port = port;
        _page = page;
        _token = string.IsNullOrWhiteSpace(token) ? null : token!.Trim();
        _shutdown = shutdown;
    }

    public void Start()
    {
        _listener = new TcpListener(IPAddress.Loopback, _port);
        _listener.Start();
        Log.Write($"ai http listening on 127.0.0.1:{_port}");
        _ = Task.Run(AcceptLoopAsync);
    }

    private async Task AcceptLoopAsync()
    {
        while (!_cts.IsCancellationRequested)
        {
            TcpClient client;
            try { client = await _listener!.AcceptTcpClientAsync(); }
            catch (ObjectDisposedException) { return; }
            catch (SocketException) { return; }
            catch (Exception ex) { Log.Write("ai http accept failed: " + ex.Message); continue; }

            _ = Task.Run(() => HandleAsync(client));
        }
    }

    private async Task HandleAsync(TcpClient client)
    {
        try
        {
            client.ReceiveTimeout = 15000;
            using (client)
            using (var stream = client.GetStream())
            {
                var request = await ReadRequestAsync(stream);
                if (request == null) return;

                if (request.Value.Method == "OPTIONS")
                {
                    await WriteAsync(stream, 204, "text/plain", Array.Empty<byte>(), null);
                    return;
                }

                if (_token != null)
                {
                    request.Value.Headers.TryGetValue("x-tinyshell-token", out var token);
                    if (!string.Equals(token, _token, StringComparison.Ordinal))
                    {
                        await WriteJsonAsync(stream, 401, new JObject { ["ok"] = false, ["error"] = "令牌不对，检查请求头 X-TinyShell-Token" });
                        return;
                    }
                }

                var (status, contentType, body) = await DispatchAsync(request.Value);
                await WriteAsync(stream, status, contentType, body, null);
            }
        }
        catch (Exception ex)
        {
            Log.Write("ai http request failed: " + ex.Message);
        }
    }

    private async Task<(int Status, string ContentType, byte[] Body)> DispatchAsync(HttpRequest request)
    {
        var segments = request.Path.Trim('/').ToLowerInvariant();
        var query = ParseQuery(request.Query);

        try
        {
            var json = (Func<Task<JObject>>?)null;
            switch (segments)
            {
                case "health":
                    return Json(new JObject
                    {
                        ["ok"] = true,
                        ["name"] = "TinyShell AI",
                        ["version"] = Program.VersionText(),
                        ["url"] = _page.Url,
                        ["cdpPort"] = CurrentCdpPort(),
                        ["apiPort"] = _port,
                    });

                case "url":
                    return Json(await _page.InfoAsync());

                case "text":
                    return Json(await _page.TextAsync(QueryValue(query, "selector")));

                case "html":
                    return Json(await _page.HtmlAsync(QueryValue(query, "selector")));

                case "screenshot":
                    {
                        var shot = await _page.ScreenshotAsync(Flag(query, "full"));
                        if (shot["ok"]?.Value<bool>() != true) return Json(shot);
                        var data = Convert.FromBase64String(shot["base64"]!.ToString());
                        return (200, "image/png", data);
                    }

                case "pdf":
                    {
                        var pdf = await _page.PdfAsync(Flag(query, "landscape"));
                        if (pdf["ok"]?.Value<bool>() != true) return Json(pdf);
                        return (200, "application/pdf", Convert.FromBase64String(pdf["base64"]!.ToString()));
                    }

                case "cookies":
                    return Json(await _page.CookiesAsync());

                case "shutdown":
                    _ = Task.Run(async () => { await Task.Delay(150); _shutdown(); });
                    return Json(new JObject { ["ok"] = true, ["message"] = "正在退出" });

                case "navigate":
                    json = async () =>
                    {
                        var body = Body(request);
                        var url = Text(body, "url");
                        if (string.IsNullOrWhiteSpace(url)) return Missing("url");
                        return await _page.NavigateAsync(url!, Int(body, "timeoutMs", 20000));
                    };
                    break;

                case "click":
                    json = async () =>
                    {
                        var body = Body(request);
                        var selector = Text(body, "selector");
                        if (string.IsNullOrWhiteSpace(selector)) return Missing("selector");
                        return await _page.ClickAsync(selector!);
                    };
                    break;

                case "type":
                    json = async () =>
                    {
                        var body = Body(request);
                        var selector = Text(body, "selector");
                        if (string.IsNullOrWhiteSpace(selector)) return Missing("selector");
                        return await _page.TypeAsync(selector!, Text(body, "text") ?? "",
                            Bool(body, "submit", false), Bool(body, "clear", false));
                    };
                    break;

                case "press":
                    json = async () =>
                    {
                        var body = Body(request);
                        var key = Text(body, "key");
                        if (string.IsNullOrWhiteSpace(key)) return Missing("key");
                        return await _page.PressAsync(key!);
                    };
                    break;

                case "eval":
                    json = async () =>
                    {
                        var body = Body(request);
                        var js = Text(body, "js") ?? Text(body, "script");
                        if (string.IsNullOrWhiteSpace(js)) return Missing("js");
                        return await _page.EvalAsync(js!);
                    };
                    break;

                case "wait":
                    json = () => _page.WaitAsync(Text(Body(request), "selector"), Text(Body(request), "js"),
                        Int(Body(request), "timeoutMs", 15000));
                    break;

                case "viewport":
                    json = async () =>
                    {
                        var body = Body(request);
                        return await _page.SetViewportAsync(Int(body, "width", 1400), Int(body, "height", 900));
                    };
                    break;

                case "back":
                    json = () => _page.HistoryAsync("back");
                    break;

                case "forward":
                    json = () => _page.HistoryAsync("forward");
                    break;

                case "reload":
                    json = () => _page.HistoryAsync("reload");
                    break;

                default:
                    return Json(new JObject
                    {
                        ["ok"] = false,
                        ["error"] = "没有这个接口：" + request.Path,
                        ["endpoints"] = new JArray("GET /health", "GET /url", "GET /text?selector=", "GET /html?selector=",
                            "GET /screenshot?full=1", "GET /pdf", "GET /cookies", "POST /navigate", "POST /click",
                            "POST /type", "POST /press", "POST /eval", "POST /wait", "POST /viewport",
                            "POST /back", "POST /forward", "POST /reload", "POST /shutdown"),
                    }, 404);
            }

            return Json(await json!());
        }
        catch (Exception ex)
        {
            return Json(new JObject { ["ok"] = false, ["error"] = ex.Message }, 500);
        }
    }

    private static int CurrentCdpPort()
    {
        try
        {
            var path = Path.Combine(ShellPaths.DataRoot, "ai", "state.json");
            if (!File.Exists(path)) return 0;
            var state = JObject.Parse(File.ReadAllText(path));
            return state["cdpPort"]?.Value<int>() ?? 0;
        }
        catch { return 0; }
    }

    private static JObject Missing(string field) =>
        new() { ["ok"] = false, ["error"] = $"缺少参数 {field}" };

    private static (int Status, string ContentType, byte[] Body) Json(JObject payload, int status = 200) =>
        (status, "application/json; charset=utf-8", Encoding.UTF8.GetBytes(payload.ToString(Newtonsoft.Json.Formatting.None)));

    private static async Task WriteJsonAsync(NetworkStream stream, int status, JObject payload) =>
        await WriteAsync(stream, status, "application/json; charset=utf-8",
            Encoding.UTF8.GetBytes(payload.ToString(Newtonsoft.Json.Formatting.None)), null);

    private static async Task WriteAsync(NetworkStream stream, int status, string contentType, byte[] body, string? extraHeaders)
    {
        var head = new StringBuilder();
        head.Append("HTTP/1.1 ").Append(status).Append(' ').Append(Reason(status)).Append("\r\n");
        head.Append("Content-Type: ").Append(contentType).Append("\r\n");
        head.Append("Content-Length: ").Append(body.Length).Append("\r\n");
        head.Append("Cache-Control: no-store\r\n");
        head.Append("Access-Control-Allow-Origin: *\r\n");
        head.Append("Access-Control-Allow-Headers: Content-Type, X-TinyShell-Token\r\n");
        head.Append("Access-Control-Allow-Methods: GET, POST, OPTIONS\r\n");
        head.Append("Connection: close\r\n");
        if (!string.IsNullOrEmpty(extraHeaders)) head.Append(extraHeaders);
        head.Append("\r\n");

        var bytes = Encoding.ASCII.GetBytes(head.ToString());
        await stream.WriteAsync(bytes, 0, bytes.Length);
        if (body.Length > 0) await stream.WriteAsync(body, 0, body.Length);
        await stream.FlushAsync();
    }

    private static string Reason(int status) => status switch
    {
        200 => "OK",
        204 => "No Content",
        400 => "Bad Request",
        401 => "Unauthorized",
        404 => "Not Found",
        500 => "Internal Server Error",
        _ => "OK",
    };

    private readonly record struct HttpRequest(string Method, string Path, string Query, Dictionary<string, string> Headers, byte[] Body);

    private static async Task<HttpRequest?> ReadRequestAsync(NetworkStream stream)
    {
        var buffer = new MemoryStream();
        var chunk = new byte[8192];
        var headerEnd = -1;

        while (headerEnd < 0)
        {
            var read = await stream.ReadAsync(chunk, 0, chunk.Length);
            if (read <= 0) return null;
            buffer.Write(chunk, 0, read);
            var text = Encoding.ASCII.GetString(buffer.ToArray());
            headerEnd = text.IndexOf("\r\n\r\n", StringComparison.Ordinal);
            if (buffer.Length > 1024 * 64) return null;
        }

        var all = buffer.ToArray();
        var headerText = Encoding.ASCII.GetString(all, 0, headerEnd);
        var lines = headerText.Split(new[] { "\r\n" }, StringSplitOptions.None);
        var parts = lines[0].Split(' ');
        if (parts.Length < 2) return null;

        var method = parts[0].ToUpperInvariant();
        var target = parts[1];
        var queryIndex = target.IndexOf('?');
        var path = queryIndex >= 0 ? target.Substring(0, queryIndex) : target;
        var query = queryIndex >= 0 ? target.Substring(queryIndex + 1) : "";

        var headers = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
        for (var i = 1; i < lines.Length; i++)
        {
            var index = lines[i].IndexOf(':');
            if (index <= 0) continue;
            headers[lines[i].Substring(0, index).Trim()] = lines[i].Substring(index + 1).Trim();
        }

        var bodyLength = headers.TryGetValue("Content-Length", out var lengthText) && int.TryParse(lengthText, out var n) ? n : 0;
        var bodyStart = headerEnd + 4;
        var body = new byte[bodyLength];
        var already = all.Length - bodyStart;
        if (already > 0) Array.Copy(all, bodyStart, body, 0, Math.Min(already, bodyLength));
        var remaining = bodyLength - Math.Min(Math.Max(already, 0), bodyLength);
        var offset = Math.Max(already, 0);
        while (remaining > 0)
        {
            var read = await stream.ReadAsync(chunk, 0, Math.Min(chunk.Length, remaining));
            if (read <= 0) break;
            Array.Copy(chunk, 0, body, offset, read);
            offset += read;
            remaining -= read;
        }

        return new HttpRequest(method, path, query, headers, body);
    }

    private static JObject Body(HttpRequest request)
    {
        if (request.Body.Length == 0) return new JObject();
        try { return JObject.Parse(Encoding.UTF8.GetString(request.Body)); }
        catch { return new JObject(); }
    }

    private static string? Text(JObject body, string name)
    {
        var token = body[name];
        return token == null || token.Type == JTokenType.Null ? null : token.ToString();
    }

    private static int Int(JObject body, string name, int fallback)
    {
        var token = body[name];
        return token != null && int.TryParse(token.ToString(), out var value) ? value : fallback;
    }

    private static bool Bool(JObject body, string name, bool fallback)
    {
        var token = body[name];
        if (token == null) return fallback;
        return token.Type == JTokenType.Boolean ? token.Value<bool>() : bool.TryParse(token.ToString(), out var value) && value;
    }

    private static Dictionary<string, string> ParseQuery(string query)
    {
        var map = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
        if (string.IsNullOrEmpty(query)) return map;
        foreach (var pair in query.Split('&'))
        {
            var index = pair.IndexOf('=');
            if (index <= 0) continue;
            map[Uri.UnescapeDataString(pair.Substring(0, index))] = Uri.UnescapeDataString(pair.Substring(index + 1));
        }
        return map;
    }

    private static string? QueryValue(Dictionary<string, string> query, string name) =>
        query.TryGetValue(name, out var value) && !string.IsNullOrWhiteSpace(value) ? value : null;

    private static bool Flag(Dictionary<string, string> query, string name) =>
        query.TryGetValue(name, out var value) && (value == "1" || value.Equals("true", StringComparison.OrdinalIgnoreCase));

    public void Dispose()
    {
        try { _cts.Cancel(); } catch { }
        try { _listener?.Stop(); } catch { }
        _listener = null;
    }
}