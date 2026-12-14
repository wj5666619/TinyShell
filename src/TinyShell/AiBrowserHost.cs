using Microsoft.Web.WebView2.Core;
using Microsoft.Web.WebView2.WinForms;
using Newtonsoft.Json.Linq;

namespace TinyShell;

/// <summary>
/// AI 浏览器模式：一个不显示（或可选显示）的窗口承载 WebView2，同时开两条通道——
/// 9222 的 DevTools 协议给 Playwright / Puppeteer 这类工具，
/// 9333 的本地 HTTP 接口给模型直接调用（MCP 也转发到它）。
/// </summary>
internal sealed class AiBrowserHost : ApplicationContext
{
    private readonly LaunchOptions _options;
    private readonly string _profileDir;
    private readonly Form _window;
    private readonly WebView2 _view;
    private AiPage? _page;
    private AiHttpServer? _server;
    private NotifyIcon? _tray;

    private AiBrowserHost(LaunchOptions options)
    {
        _options = options;
        _profileDir = string.IsNullOrWhiteSpace(options.ProfileDir)
            ? Path.Combine(ShellPaths.DataRoot, "ai-profile")
            : Path.GetFullPath(options.ProfileDir!);
        Directory.CreateDirectory(_profileDir);

        _view = new WebView2 { Dock = DockStyle.Fill, BackColor = Color.FromArgb(5, 6, 8) };
        _window = new Form
        {
            Text = "TinyShell AI 浏览器",
            FormBorderStyle = FormBorderStyle.None,
            ShowInTaskbar = options.AiVisible,
            StartPosition = FormStartPosition.Manual,
            Location = new Point(0, 0),
            ClientSize = new Size(1400, 900),
            BackColor = Color.FromArgb(5, 6, 8),
            MinimizeBox = false,
            MaximizeBox = false,
            Opacity = options.AiVisible ? 1d : 0d,
            ShowIcon = false,
        };
        _window.Controls.Add(_view);

        _window.Shown += async (_, _) => await BootAsync();
        _window.FormClosing += (_, _) => Shutdown();

        if (!options.AiVisible)
        {
            // 放到屏幕外，任务栏里也不出现；渲染靠下面的参数保持不停。
            _window.Location = new Point(-32000, -32000);
            _window.ShowInTaskbar = false;
            SetupTray();
        }
    }

    /// <summary>无界面模式下至少留一个入口，否则双击完什么也看不见。</summary>
    private void SetupTray()
    {
        try
        {
            var menu = new ContextMenuStrip();
            menu.Items.Add("打开工具工作台", null, (_, _) => OpenWorkbench());
            menu.Items.Add(new ToolStripSeparator());
            menu.Items.Add($"接口地址：http://127.0.0.1:{_options.ApiPort}", null, (_, _) =>
                Clipboard.SetText($"http://127.0.0.1:{_options.ApiPort}"));
            menu.Items.Add($"CDP 端口：{_options.CdpPort}", null, (_, _) =>
                Clipboard.SetText($"http://127.0.0.1:{_options.CdpPort}"));
            menu.Items.Add("打开数据目录", null, (_, _) => OpenFolder(Path.Combine(ShellPaths.DataRoot, "ai")));
            menu.Items.Add(new ToolStripSeparator());
            menu.Items.Add("退出", null, (_, _) => Stop());

            _tray = new NotifyIcon
            {
                Icon = Icon.ExtractAssociatedIcon(Application.ExecutablePath) ?? SystemIcons.Application,
                Text = $"TinyShell AI 浏览器 · 接口 {_options.ApiPort} · CDP {_options.CdpPort}",
                Visible = true,
                ContextMenuStrip = menu,
            };
            _tray.DoubleClick += (_, _) => OpenWorkbench();
        }
        catch (Exception ex)
        {
            Log.Write("ai tray failed: " + ex.Message);
        }
    }

    private static void OpenWorkbench()
    {
        try { System.Diagnostics.Process.Start(Application.ExecutablePath, "--ui"); }
        catch (Exception ex) { Log.Write("open workbench failed: " + ex.Message); }
    }

    private static void OpenFolder(string path)
    {
        try
        {
            Directory.CreateDirectory(path);
            System.Diagnostics.Process.Start("explorer.exe", path);
        }
        catch (Exception ex) { Log.Write("open folder failed: " + ex.Message); }
    }

    public static int Run(LaunchOptions options)
    {
        try
        {
            var host = new AiBrowserHost(options);
            host._window.Show();
            Application.Run(host);
            return 0;
        }
        catch (Exception ex)
        {
            Log.Write("ai host fatal: " + ex);
            WriteState(new JObject { ["ok"] = false, ["error"] = ex.Message });
            return 1;
        }
    }

    private async Task BootAsync()
    {
        try
        {
            var args = string.Join(" ",
                $"--remote-debugging-port={_options.CdpPort}",
                "--remote-allow-origins=*",
                "--no-first-run",
                "--disable-features=CalculateNativeWinOcclusion",
                "--disable-background-timer-throttling",
                "--disable-renderer-backgrounding",
                "--disable-backgrounding-occluded-windows",
                "--autoplay-policy=no-user-gesture-required");

            var environment = await CoreWebView2Environment.CreateAsync(
                null, _profileDir, new CoreWebView2EnvironmentOptions(args));

            await _view.EnsureCoreWebView2Async(environment);
            var core = _view.CoreWebView2;
            core.Settings.AreDevToolsEnabled = true;
            core.Settings.AreDefaultContextMenusEnabled = false;
            core.Settings.IsStatusBarEnabled = false;
            core.Settings.IsZoomControlEnabled = true;

            _page = new AiPage(_view);
            _server = new AiHttpServer(_options.ApiPort, _page, _options.ApiToken, Stop);
            try
            {
                _server.Start();
            }
            catch (Exception ex)
            {
                Log.Write($"ai http bind {_options.ApiPort} failed: {ex.Message}");
                WriteState(new JObject
                {
                    ["ok"] = false,
                    ["error"] = $"端口 {_options.ApiPort} 被占用，可能已经有一个 AI 浏览器在跑",
                });
                _server = null;
                Stop();
                return;
            }

            Log.Write($"ai browser ready: cdp={_options.CdpPort} api={_options.ApiPort} profile={_profileDir}");

            if (!string.IsNullOrWhiteSpace(_options.AiUrl))
            {
                var result = await _page.NavigateAsync(_options.AiUrl!, _options.AiNavTimeoutMs);
                Log.Write("ai initial navigate: " + result.ToString(Newtonsoft.Json.Formatting.None));
            }

            WriteState(new JObject
            {
                ["ok"] = true,
                ["pid"] = System.Diagnostics.Process.GetCurrentProcess().Id,
                ["version"] = Program.VersionText(),
                ["cdpPort"] = _options.CdpPort,
                ["apiPort"] = _options.ApiPort,
                ["profile"] = _profileDir,
                ["url"] = _page.Url,
                ["startedAt"] = DateTime.Now.ToString("yyyy-MM-dd HH:mm:ss"),
            });
        }
        catch (Exception ex)
        {
            Log.Write("ai boot failed: " + ex);
            WriteState(new JObject { ["ok"] = false, ["error"] = ex.Message });
        }
    }

    public void Stop()
    {
        try
        {
            if (_window.InvokeRequired) _window.BeginInvoke(new Action(Stop));
            else
            {
                _server?.Dispose();
                _window.Close();
                ExitThread();
            }
        }
        catch (Exception ex)
        {
            Log.Write("ai stop failed: " + ex.Message);
        }
    }

    private void Shutdown()
    {
        try { _server?.Dispose(); } catch { }
        _server = null;

        try
        {
            if (_tray != null)
            {
                _tray.Visible = false;
                _tray.Dispose();
                _tray = null;
            }
        }
        catch { }
    }

    private static void WriteState(JObject state)
    {
        try
        {
            var dir = Path.Combine(ShellPaths.DataRoot, "ai");
            Directory.CreateDirectory(dir);
            File.WriteAllText(Path.Combine(dir, "state.json"), state.ToString(Newtonsoft.Json.Formatting.Indented));
        }
        catch (Exception ex)
        {
            Log.Write("ai state write failed: " + ex.Message);
        }
    }
}