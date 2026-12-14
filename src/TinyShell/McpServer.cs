using System.Net.Http;
using System.Text;
using Newtonsoft.Json.Linq;

namespace TinyShell;

/// <summary>
/// MCP 服务（stdio）：把 AI 浏览器本体的本地 HTTP 接口翻译成 MCP 工具。
/// 用法：TinyShell.exe --mcp  然后让支持 MCP 的客户端把它当子进程起起来。
/// 浏览器本体要先跑：TinyShell.exe --ai
/// </summary>
internal static class McpServer
{
    private const string ProtocolVersion = "2025-06-18";

    private static readonly HttpClient Http = new() { Timeout = TimeSpan.FromMinutes(3) };

    public static int Run(LaunchOptions options)
    {
        var port = options.ApiPort;
        var baseUrl = $"http://127.0.0.1:{port}";
        var stdin = new StreamReader(Console.OpenStandardInput(), new UTF8Encoding(false));
        var stdout = Console.OpenStandardOutput();

        Log.Write($"mcp started, api={baseUrl}");

        while (true)
        {
            var line = stdin.ReadLine();
            if (line == null) break;
            if (string.IsNullOrWhiteSpace(line)) continue;

            JObject request;
            try { request = JObject.Parse(line); }
            catch (Exception ex)
            {
                Write(stdout, Error(JValue.CreateNull(), -32700, "JSON 解析失败：" + ex.Message));
                continue;
            }

            var id = request["id"];
            var method = request["method"]?.ToString() ?? "";

            try
            {
                switch (method)
                {
                    case "initialize":
                        Write(stdout, new JObject
                        {
                            ["jsonrpc"] = "2.0",
                            ["id"] = id,
                            ["result"] = new JObject
                            {
                                ["protocolVersion"] = ProtocolVersion,
                                ["capabilities"] = new JObject { ["tools"] = new JObject() },
                                ["serverInfo"] = new JObject { ["name"] = "tinyshell-ai", ["version"] = Program.VersionText() },
                            },
                        });
                        break;

                    case "notifications/initialized":
                    case "notifications/cancelled":
                        break;

                    case "ping":
                        Write(stdout, new JObject { ["jsonrpc"] = "2.0", ["id"] = id, ["result"] = new JObject() });
                        break;

                    case "tools/list":
                        Write(stdout, new JObject { ["jsonrpc"] = "2.0", ["id"] = id, ["result"] = new JObject { ["tools"] = Tools() } });
                        break;

                    case "tools/call":
                        Write(stdout, new JObject
                        {
                            ["jsonrpc"] = "2.0",
                            ["id"] = id,
                            ["result"] = CallTool(request["params"] as JObject, baseUrl),
                        });
                        break;

                    default:
                        Write(stdout, Error(id, -32601, "没有这个方法：" + method));
                        break;
                }
            }
            catch (Exception ex)
            {
                Write(stdout, Error(id, -32603, ex.Message));
            }
        }

        return 0;
    }

    private static JArray Tools() => new(
        Tool("navigate", "打开网址并等加载完成", new JObject
        {
            ["url"] = Prop("string", "要打开的网址"),
            ["timeoutMs"] = Prop("integer", "超时毫秒，默认 20000"),
        }, "url"),
        Tool("click", "按 CSS 选择器点击元素", new JObject
        {
            ["selector"] = Prop("string", "CSS 选择器"),
        }, "selector"),
        Tool("type", "往输入框里输入文字，可回车提交", new JObject
        {
            ["selector"] = Prop("string", "CSS 选择器"),
            ["text"] = Prop("string", "要输入的文字"),
            ["submit"] = Prop("boolean", "输入后按回车"),
            ["clear"] = Prop("boolean", "先清空原有内容"),
        }, "selector", "text"),
        Tool("press", "发送一个按键：Enter / Tab / Escape / ArrowDown 等", new JObject
        {
            ["key"] = Prop("string", "按键名"),
        }, "key"),
        Tool("eval", "在页面里执行 JavaScript 并返回结果", new JObject
        {
            ["js"] = Prop("string", "要执行的脚本，最后一句是返回值"),
        }, "js"),
        Tool("text", "取页面或某个元素的可见文字", new JObject
        {
            ["selector"] = Prop("string", "CSS 选择器，省略则取整个 body"),
        }),
        Tool("html", "取页面或某个元素的 HTML", new JObject
        {
            ["selector"] = Prop("string", "CSS 选择器，省略则取整页"),
        }),
        Tool("screenshot", "截图，返回 PNG 图片；给 savePath 时同时落盘", new JObject
        {
            ["full"] = Prop("boolean", "截整页，默认只截视口"),
            ["savePath"] = Prop("string", "保存到的绝对路径，可省略"),
        }),
        Tool("pdf", "把当前页打印成 PDF，返回保存路径", new JObject
        {
            ["landscape"] = Prop("boolean", "横向"),
            ["savePath"] = Prop("string", "保存到的绝对路径，省略则存到临时目录"),
        }),
        Tool("wait", "等元素出现或表达式为真", new JObject
        {
            ["selector"] = Prop("string", "等待这个选择器出现"),
            ["js"] = Prop("string", "等这个表达式为真，和 selector 二选一"),
            ["timeoutMs"] = Prop("integer", "超时毫秒，默认 15000"),
        }),
        Tool("viewport", "设置视口尺寸", new JObject
        {
            ["width"] = Prop("integer", "宽"),
            ["height"] = Prop("integer", "高"),
        }),
        Tool("back", "后退", new JObject()),
        Tool("forward", "前进", new JObject()),
        Tool("reload", "刷新", new JObject()),
        Tool("current_url", "当前页面地址与标题", new JObject()),
        Tool("cookies", "读取当前页面的 Cookie", new JObject()));

    private static JObject Tool(string name, string description, JObject properties, params string[] required) => new()
    {
        ["name"] = name,
        ["description"] = description,
        ["inputSchema"] = new JObject
        {
            ["type"] = "object",
            ["properties"] = properties,
            ["required"] = new JArray(required),
        },
    };

    private static JObject Prop(string type, string description) => new() { ["type"] = type, ["description"] = description };

    private static JObject CallTool(JObject? parameters, string baseUrl)
    {
        var name = parameters?["name"]?.ToString() ?? "";
        var args = parameters?["arguments"] as JObject ?? new JObject();

        try
        {
            return name switch
            {
                "navigate" => JsonResult(Post(baseUrl, "/navigate", args)),
                "click" => JsonResult(Post(baseUrl, "/click", args)),
                "type" => JsonResult(Post(baseUrl, "/type", args)),
                "press" => JsonResult(Post(baseUrl, "/press", args)),
                "eval" => JsonResult(Post(baseUrl, "/eval", args)),
                "text" => JsonResult(Get(baseUrl, "/text", args)),
                "html" => JsonResult(Get(baseUrl, "/html", args)),
                "wait" => JsonResult(Post(baseUrl, "/wait", args)),
                "viewport" => JsonResult(Post(baseUrl, "/viewport", args)),
                "back" => JsonResult(Post(baseUrl, "/back", args)),
                "forward" => JsonResult(Post(baseUrl, "/forward", args)),
                "reload" => JsonResult(Post(baseUrl, "/reload", args)),
                "current_url" => JsonResult(Get(baseUrl, "/url", args)),
                "cookies" => JsonResult(Get(baseUrl, "/cookies", args)),
                "screenshot" => Screenshot(baseUrl, args),
                "pdf" => Pdf(baseUrl, args),
                _ => TextResult("没有这个工具：" + name, true),
            };
        }
        catch (Exception ex)
        {
            return TextResult("调用失败：" + ex.Message, true);
        }
    }

    private static JObject Screenshot(string baseUrl, JObject args)
    {
        var query = args["full"]?.Value<bool>() == true ? "?full=1" : "";
        var (status, contentType, bytes) = GetRaw(baseUrl + "/screenshot" + query);
        if (status != 200 || !contentType.StartsWith("image/", StringComparison.OrdinalIgnoreCase))
            return TextResult("截图失败：" + Encoding.UTF8.GetString(bytes), true);

        var content = new JArray
        {
            new JObject
            {
                ["type"] = "image",
                ["data"] = Convert.ToBase64String(bytes),
                ["mimeType"] = "image/png",
            },
        };

        var savePath = args["savePath"]?.ToString();
        if (!string.IsNullOrWhiteSpace(savePath))
        {
            var full = Path.GetFullPath(savePath!);
            Directory.CreateDirectory(Path.GetDirectoryName(full) ?? ".");
            File.WriteAllBytes(full, bytes);
            content.Add(new JObject { ["type"] = "text", ["text"] = "已保存：" + full });
        }

        return new JObject { ["content"] = content, ["isError"] = false };
    }

    private static JObject Pdf(string baseUrl, JObject args)
    {
        var query = args["landscape"]?.Value<bool>() == true ? "?landscape=1" : "";
        var (status, contentType, bytes) = GetRaw(baseUrl + "/pdf" + query);
        if (status != 200 || !contentType.StartsWith("application/pdf", StringComparison.OrdinalIgnoreCase))
            return TextResult("导出 PDF 失败：" + Encoding.UTF8.GetString(bytes), true);

        var savePath = args["savePath"]?.ToString();
        if (string.IsNullOrWhiteSpace(savePath))
            savePath = Path.Combine(Path.GetTempPath(), "tinyshell", $"page-{DateTime.Now:yyyyMMdd-HHmmss}.pdf");

        var full = Path.GetFullPath(savePath!);
        Directory.CreateDirectory(Path.GetDirectoryName(full) ?? ".");
        File.WriteAllBytes(full, bytes);
        return new JObject
        {
            ["content"] = new JArray(new JObject { ["type"] = "text", ["text"] = "PDF 已保存：" + full }),
            ["isError"] = false,
        };
    }

    private static JObject JsonResult(string json)
    {
        JObject payload;
        try { payload = JObject.Parse(json); }
        catch { payload = new JObject { ["ok"] = true, ["raw"] = json }; }

        var ok = payload["ok"]?.Value<bool>() ?? true;
        return new JObject
        {
            ["content"] = new JArray(new JObject { ["type"] = "text", ["text"] = payload.ToString(Newtonsoft.Json.Formatting.Indented) }),
            ["isError"] = !ok,
        };
    }

    private static JObject TextResult(string text, bool isError) => new()
    {
        ["content"] = new JArray(new JObject { ["type"] = "text", ["text"] = text }),
        ["isError"] = isError,
    };

    private static string Post(string baseUrl, string path, JObject body)
    {
        using var content = new StringContent(body.ToString(Newtonsoft.Json.Formatting.None), Encoding.UTF8, "application/json");
        using var response = Http.PostAsync(baseUrl + path, content).GetAwaiter().GetResult();
        return response.Content.ReadAsStringAsync().GetAwaiter().GetResult();
    }

    private static string Get(string baseUrl, string path, JObject args)
    {
        var selector = args["selector"]?.ToString();
        var query = string.IsNullOrWhiteSpace(selector) ? "" : "?selector=" + Uri.EscapeDataString(selector);
        using var response = Http.GetAsync(baseUrl + path + query).GetAwaiter().GetResult();
        return response.Content.ReadAsStringAsync().GetAwaiter().GetResult();
    }

    private static (int Status, string ContentType, byte[] Body) GetRaw(string url)
    {
        using var response = Http.GetAsync(url).GetAwaiter().GetResult();
        var bytes = response.Content.ReadAsByteArrayAsync().GetAwaiter().GetResult();
        var type = response.Content.Headers.ContentType?.MediaType ?? "";
        return ((int)response.StatusCode, type, bytes);
    }

    private static JObject Error(JToken? id, int code, string message) => new()
    {
        ["jsonrpc"] = "2.0",
        ["id"] = id ?? JValue.CreateNull(),
        ["error"] = new JObject { ["code"] = code, ["message"] = message },
    };

    private static void Write(Stream stdout, JObject payload)
    {
        var bytes = Encoding.UTF8.GetBytes(payload.ToString(Newtonsoft.Json.Formatting.None) + "\n");
        stdout.Write(bytes, 0, bytes.Length);
        stdout.Flush();
    }
}