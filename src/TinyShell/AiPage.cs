using Microsoft.Web.WebView2.Core;
using Microsoft.Web.WebView2.WinForms;
using Newtonsoft.Json.Linq;

namespace TinyShell;

/// <summary>
/// AI 浏览器的一页。所有 WebView2 调用都排到 UI 线程；对外串行执行，避免两个请求同时动同一页。
/// </summary>
internal sealed class AiPage
{
    private readonly WebView2 _view;
    private readonly SemaphoreSlim _gate = new(1, 1);
    private string _url = "";

    public AiPage(WebView2 view)
    {
        _view = view;
        try
        {
            view.CoreWebView2.SourceChanged += (_, _) => UpdateUrl();
            UpdateUrl();
        }
        catch (Exception ex)
        {
            Log.Write("ai page init failed: " + ex.Message);
        }
    }

    public CoreWebView2 Core => _view.CoreWebView2;

    /// <summary>WebView2 的属性只能读在 UI 线程，这里缓存一份给 HTTP 线程用。</summary>
    public string Url => _url;

    private void UpdateUrl()
    {
        try
        {
            var source = Core.Source;
            if (!string.IsNullOrEmpty(source)) _url = source!;
        }
        catch { }
    }

    public async Task<JObject> NavigateAsync(string url, int timeoutMs)
    {
        if (!Uri.TryCreate(url, UriKind.Absolute, out _))
            return Fail("网址不合法：" + url);

        await _gate.WaitAsync();
        try
        {
            var (ok, error) = await RunNavigationAsync(() => Core.Navigate(url), timeoutMs);
            return ok ? new JObject { ["ok"] = true, ["url"] = Url } : Fail(error ?? "导航失败");
        }
        catch (Exception ex)
        {
            return Fail(ex.Message);
        }
        finally
        {
            _gate.Release();
        }
    }

    public async Task<JObject> ClickAsync(string selector)
    {
        await _gate.WaitAsync();
        try
        {
            var script = """
                (() => {
                  const el = document.querySelector(SEL);
                  if (!el) return { ok: false, error: '找不到元素：' + SEL };
                  el.scrollIntoView({ block: 'center', inline: 'center' });
                  el.focus({ preventScroll: true });
                  el.click();
                  return { ok: true, tag: el.tagName.toLowerCase(), text: (el.innerText || el.value || '').slice(0, 80) };
                })()
                """.Replace("SEL", JsString(selector));

            var value = await EvalValueAsync(script);
            var payload = value as JObject;
            if (payload?["ok"]?.Value<bool>() != true)
                return Fail(payload?["error"]?.ToString() ?? "点击失败：" + selector);

            return new JObject { ["ok"] = true, ["selector"] = selector, ["tag"] = payload["tag"], ["url"] = Url };
        }
        catch (Exception ex)
        {
            return Fail(ex.Message);
        }
        finally
        {
            _gate.Release();
        }
    }

    public async Task<JObject> TypeAsync(string selector, string text, bool submit, bool clearFirst)
    {
        await _gate.WaitAsync();
        try
        {
            var focusScript = """
                (() => {
                  const el = document.querySelector(SEL);
                  if (!el) return false;
                  el.scrollIntoView({ block: 'center' });
                  el.focus({ preventScroll: true });
                  if (CLEAR) {
                    if (el.isContentEditable) {
                      el.textContent = '';
                    } else {
                      const proto = el.tagName === 'TEXTAREA' ? window.HTMLTextAreaElement.prototype : window.HTMLInputElement.prototype;
                      const setter = Object.getOwnPropertyDescriptor(proto, 'value');
                      if (setter && setter.set) {
                        setter.set.call(el, '');
                        el.dispatchEvent(new Event('input', { bubbles: true }));
                      } else {
                        el.value = '';
                      }
                    }
                  }
                  return true;
                })()
                """.Replace("SEL", JsString(selector)).Replace("CLEAR", clearFirst ? "true" : "false");

            var focused = await ExecAsync(focusScript);
            if (!string.Equals(focused, "true", StringComparison.OrdinalIgnoreCase))
                return Fail("找不到元素：" + selector);

            if (text.Length > 0)
                await CdpAsync("Input.insertText", new JObject { ["text"] = text });

            if (submit)
            {
                await PressKeyAsync("Enter");
                await Task.Delay(150);
            }

            return new JObject { ["ok"] = true, ["selector"] = selector, ["length"] = text.Length, ["url"] = Url };
        }
        catch (Exception ex)
        {
            return Fail(ex.Message);
        }
        finally
        {
            _gate.Release();
        }
    }

    public async Task<JObject> PressAsync(string key)
    {
        await _gate.WaitAsync();
        try
        {
            await PressKeyAsync(key);
            return new JObject { ["ok"] = true, ["key"] = key };
        }
        catch (Exception ex)
        {
            return Fail(ex.Message);
        }
        finally
        {
            _gate.Release();
        }
    }

    private static readonly Dictionary<string, (int Code, string Text, int Vk)> Keys = new(StringComparer.OrdinalIgnoreCase)
    {
        ["Enter"] = (13, "\r", 13),
        ["Tab"] = (9, "\t", 9),
        ["Escape"] = (27, "", 27),
        ["Backspace"] = (8, "", 8),
        ["ArrowUp"] = (38, "", 38),
        ["ArrowDown"] = (40, "", 40),
        ["ArrowLeft"] = (37, "", 37),
        ["ArrowRight"] = (39, "", 39),
        ["Space"] = (32, " ", 32),
        ["PageDown"] = (34, "", 34),
        ["PageUp"] = (33, "", 33),
        ["End"] = (35, "", 35),
        ["Home"] = (36, "", 36),
    };

    private async Task PressKeyAsync(string key)
    {
        if (!Keys.TryGetValue(key, out var info))
            throw new InvalidOperationException("不支持的按键：" + key);

        var baseArgs = new JObject
        {
            ["windowsVirtualKeyCode"] = info.Vk,
            ["nativeVirtualKeyCode"] = info.Vk,
            ["key"] = key,
            ["code"] = key,
        };
        if (info.Text.Length > 0) baseArgs["text"] = info.Text;

        var down = (JObject)baseArgs.DeepClone();
        down["type"] = info.Text.Length > 0 ? "keyDown" : "rawKeyDown";
        await CdpAsync("Input.dispatchKeyEvent", down);

        var up = (JObject)baseArgs.DeepClone();
        up["type"] = "keyUp";
        up.Remove("text");
        await CdpAsync("Input.dispatchKeyEvent", up);
    }

    public async Task<JObject> EvalAsync(string script)
    {
        await _gate.WaitAsync();
        try
        {
            var value = await EvalValueAsync(script);
            return new JObject { ["ok"] = true, ["value"] = value, ["url"] = Url };
        }
        catch (Exception ex)
        {
            return Fail(ex.Message);
        }
        finally
        {
            _gate.Release();
        }
    }

    public async Task<JObject> TextAsync(string? selector)
    {
        var target = string.IsNullOrWhiteSpace(selector) ? "document.body" : $"document.querySelector({JsString(selector!)})";
        var script = $"(function(){{const el={target}; if(!el) return null; return el.innerText;}})()";
        var value = await EvalValueAsync(script);
        if (value == null || value.Type == JTokenType.Null) return Fail("找不到元素：" + (selector ?? "body"));
        return new JObject { ["ok"] = true, ["text"] = value.ToString(), ["url"] = Url };
    }

    public async Task<JObject> HtmlAsync(string? selector)
    {
        var target = string.IsNullOrWhiteSpace(selector) ? "document.documentElement" : $"document.querySelector({JsString(selector!)})";
        var script = $"(function(){{const el={target}; if(!el) return null; return el.outerHTML;}})()";
        var value = await EvalValueAsync(script);
        if (value == null || value.Type == JTokenType.Null) return Fail("找不到元素：" + (selector ?? "html"));
        var html = value.ToString();
        return new JObject { ["ok"] = true, ["html"] = html, ["length"] = html.Length, ["url"] = Url };
    }

    public async Task<JObject> ScreenshotAsync(bool fullPage)
    {
        var args = new JObject { ["format"] = "png" };
        if (fullPage) args["captureBeyondViewport"] = true;
        var json = await CdpAsync("Page.captureScreenshot", args);
        var data = (JObject.Parse(json)["data"] ?? "").ToString();
        return new JObject
        {
            ["ok"] = true,
            ["format"] = "png",
            ["base64"] = data,
            ["bytes"] = data.Length * 3 / 4,
            ["url"] = Url
        };
    }

    public async Task<JObject> PdfAsync(bool landscape)
    {
        var args = new JObject
        {
            ["printBackground"] = true,
            ["landscape"] = landscape,
            ["paperWidth"] = 8.27,
            ["paperHeight"] = 11.69,
        };
        var json = await CdpAsync("Page.printToPDF", args);
        var data = (JObject.Parse(json)["data"] ?? "").ToString();
        return new JObject { ["ok"] = true, ["format"] = "pdf", ["base64"] = data, ["bytes"] = data.Length * 3 / 4 };
    }

    public async Task<JObject> WaitAsync(string? selector, string? script, int timeoutMs)
    {
        if (string.IsNullOrWhiteSpace(selector) && string.IsNullOrWhiteSpace(script))
            return Fail("selector 和 js 至少给一个");

        var condition = !string.IsNullOrWhiteSpace(script)
            ? $"(function(){{ try {{ return !!({script}); }} catch (e) {{ return false; }} }})()"
            : $"(function(){{ return !!document.querySelector({JsString(selector!)}); }})()";

        var started = Environment.TickCount;
        var deadline = started + Math.Max(200, timeoutMs);
        while (Environment.TickCount < deadline)
        {
            var raw = await ExecAsync(condition);
            if (string.Equals(raw, "true", StringComparison.OrdinalIgnoreCase))
                return new JObject { ["ok"] = true, ["matched"] = true, ["waited"] = Environment.TickCount - started };
            await Task.Delay(150);
        }

        return new JObject { ["ok"] = false, ["matched"] = false, ["error"] = $"等待超时（{timeoutMs}ms）" };
    }

    public async Task<JObject> SetViewportAsync(int width, int height)
    {
        if (width < 200 || height < 200) return Fail("视口太小了，宽高各至少 200");

        await CdpAsync("Emulation.setDeviceMetricsOverride", new JObject
        {
            ["width"] = width,
            ["height"] = height,
            ["deviceScaleFactor"] = 1,
            ["mobile"] = false
        });

        await RunOnUi(() =>
        {
            if (_view.FindForm() is { } form) form.ClientSize = new Size(width, height);
            return true;
        });

        return new JObject { ["ok"] = true, ["width"] = width, ["height"] = height };
    }

    public async Task<JObject> CookiesAsync()
    {
        var json = await CdpAsync("Network.getCookies", new JObject());
        var cookies = JObject.Parse(json)["cookies"] as JArray ?? new JArray();
        var slim = new JArray(cookies.Select(c => new JObject
        {
            ["name"] = c["name"],
            ["value"] = c["value"],
            ["domain"] = c["domain"],
            ["path"] = c["path"],
            ["expires"] = c["expires"],
            ["httpOnly"] = c["httpOnly"],
            ["secure"] = c["secure"],
        }));
        return new JObject { ["ok"] = true, ["cookies"] = slim };
    }

    public async Task<JObject> HistoryAsync(string action)
    {
        await _gate.WaitAsync();
        try
        {
            switch (action)
            {
                case "back":
                    await RunOnUi(() => { if (Core.CanGoBack) Core.GoBack(); return true; });
                    break;
                case "forward":
                    await RunOnUi(() => { if (Core.CanGoForward) Core.GoForward(); return true; });
                    break;
                default:
                    await RunOnUi(() => { Core.Reload(); return true; });
                    break;
            }
            await Task.Delay(400);
            return new JObject { ["ok"] = true, ["url"] = Url };
        }
        catch (Exception ex)
        {
            return Fail(ex.Message);
        }
        finally
        {
            _gate.Release();
        }
    }

    public async Task<JObject> InfoAsync()
    {
        return await RunOnUi(() =>
        {
            var info = new JObject { ["ok"] = true, ["url"] = Core.Source ?? _url };
            try { info["title"] = Core.DocumentTitle; } catch { info["title"] = ""; }
            try
            {
                info["canGoBack"] = Core.CanGoBack;
                info["canGoForward"] = Core.CanGoForward;
            }
            catch { }
            return info;
        });
    }

    // ——— 内部 ———

    private async Task<JToken> EvalValueAsync(string script)
    {
        var raw = await ExecAsync(script);
        if (string.IsNullOrWhiteSpace(raw)) return JValue.CreateNull();
        try { return JToken.Parse(raw); }
        catch { return new JValue(raw); }
    }

    private async Task<string> ExecAsync(string script)
    {
        var task = await RunOnUi(() => Core.ExecuteScriptAsync(script));
        return await task;
    }

    private async Task<string> CdpAsync(string method, JObject parameters)
    {
        var payload = parameters.ToString(Newtonsoft.Json.Formatting.None);
        var task = await RunOnUi(() => Core.CallDevToolsProtocolMethodAsync(method, payload));
        return await task;
    }

    private async Task<(bool Ok, string? Error)> RunNavigationAsync(Action start, int timeoutMs)
    {
        var tcs = new TaskCompletionSource<(bool, string?)>(TaskCreationOptions.RunContinuationsAsynchronously);
        void Handler(object? sender, CoreWebView2NavigationCompletedEventArgs e) =>
            tcs.TrySetResult((e.IsSuccess, e.IsSuccess ? null : "导航失败：" + e.WebErrorStatus));

        await RunOnUi(() => { Core.NavigationCompleted += Handler; return true; });
        try
        {
            await RunOnUi(() => { start(); return true; });
            var finished = await Task.WhenAny(tcs.Task, Task.Delay(Math.Max(1000, timeoutMs)));
            if (finished != tcs.Task) return (false, $"导航超时（{timeoutMs}ms）");
            var result = await tcs.Task;

            // 单页应用导航完成后再渲染一会儿，给一个很短的缓冲，避免紧接着截图是白屏。
            await Task.Delay(200);
            return result;
        }
        finally
        {
            try { await RunOnUi(() => { Core.NavigationCompleted -= Handler; return true; }); } catch { }
        }
    }

    private Task RunOnUi(Action action) => RunOnUi(() => { action(); return true; });

    private Task<T> RunOnUi<T>(Func<T> func)
    {
        var form = _view.FindForm();
        if (form == null || form.IsDisposed || !form.IsHandleCreated)
            throw new InvalidOperationException("浏览器窗口还没准备好");

        var tcs = new TaskCompletionSource<T>(TaskCreationOptions.RunContinuationsAsynchronously);
        form.BeginInvoke(new Action(() =>
        {
            try { tcs.TrySetResult(func()); }
            catch (Exception ex) { tcs.TrySetException(ex); }
        }));
        return tcs.Task;
    }

    private static JObject Fail(string error) => new() { ["ok"] = false, ["error"] = error };

    private static string JsString(string value) => Newtonsoft.Json.JsonConvert.ToString(value);
}