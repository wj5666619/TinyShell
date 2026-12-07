using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Drawing;
using System.IO;
using System.Linq;
using System.Net;
using System.Net.Http;
using System.Runtime.InteropServices;
using System.Text.RegularExpressions;
using System.Threading;
using System.Threading.Tasks;
using System.Windows.Forms;
using Microsoft.Web.WebView2.Core;
using Microsoft.Web.WebView2.WinForms;
using Newtonsoft.Json;
using Newtonsoft.Json.Linq;

namespace TinyShell;

internal enum TabKind
{
    Home,
    Online,
    Local
}

/// <summary>
/// 工作台窗口：顶部标签栏 + 一块内容区，每个标签是一个独立的 WebView2。
/// 在线工具各自使用独立的 profile 保存 Cookie，本地页面则直接读网页目录里的文件。
/// </summary>
internal sealed class ShellWindow : Form
{
    private const int WmHotkey = 0x0312;
    private const string BridgeResourceName = "TinyShell.bridge.js";

    private const int DwmwaUseImmersiveDarkMode = 20;
    private const int DwmwaUseImmersiveDarkModeLegacy = 19;

    [DllImport("dwmapi.dll")]
    private static extern int DwmSetWindowAttribute(IntPtr hwnd, int attribute, ref int value, int size);

    [DllImport("user32.dll")]
    private static extern bool SetForegroundWindow(IntPtr hWnd);

    private sealed record SavedTab(string Kind, string? ToolId, string? Url, string Title);

    private sealed record SavedTabs(int Schema, List<SavedTab> Tabs, int ActiveIndex);

    private sealed class Tab
    {
        public string Id = "";
        public string Title = "";
        public TabKind Kind = TabKind.Home;
        public ToolDefinition? Tool;
        public bool Closable = true;
        public bool TitleCustom;
        public string Profile = "home";
        public WebView2? View;
        public Image? Icon;
        public Color Accent = Color.FromArgb(79, 155, 255);
    }

    private readonly AppConfig _config;
    private readonly string _webRoot;
    private readonly LaunchOptions _options;
    private readonly string _appId;
    private readonly string _dataDir;
    private readonly string _statePath;
    private readonly string _tabsStatePath;
    private readonly string _userToolsPath;
    private readonly string _toolsSavePath;
    private readonly bool _canResetTools;
    private readonly SyncService _sync;
    private readonly LabService _lab;
    private readonly Panel _host;
    private readonly TabStrip _tabBar;
    private readonly List<Tab> _tabs = new();
    private readonly Dictionary<string, Image?> _iconCache = new();
    private static readonly HttpClient HealthClient = CreateHealthClient();
    private string? _readabilityScript;

    private ToolCatalog _catalog;
    private Tab? _active;
    private CoreWebView2Environment? _environment;
    private Image? _appIcon;
    private int _adHocSeq;
    private bool _started;
    private string? _pendingOpenId;

    private NotifyIcon? _tray;
    private ToolStripMenuItem? _trayToggleItem;
    private ToolStripMenuItem? _trayStartupItem;
    private FileSystemWatcher? _watcher;
    private System.Windows.Forms.Timer? _reloadTimer;
    private Hotkey? _hotkey;
    private bool _reallyExit;
    private bool _trayHintShown;
    private bool _updateBusy;

    public ShellWindow(AppConfig config, string webRoot, LaunchOptions options,
        SingleInstance? single, ToolCatalog catalog)
    {
        _config = config;
        _webRoot = webRoot;
        _options = options;
        _catalog = catalog;
        _appId = ShellPaths.Sanitize(config.Name);
        _dataDir = ShellPaths.AppData(_appId);
        _statePath = Path.Combine(_dataDir, "window.json");
        _tabsStatePath = Path.Combine(_dataDir, "tabs.json");
        _userToolsPath = Path.Combine(_dataDir, "tools.json");
        _toolsSavePath = !string.IsNullOrWhiteSpace(_options.ToolsPath)
            ? Path.GetFullPath(_options.ToolsPath!)
            : _userToolsPath;
        _canResetTools = string.IsNullOrWhiteSpace(_options.ToolsPath);
        _sync = new SyncService(_dataDir);
        _lab = new LabService(_dataDir, _webRoot);

        Text = config.DisplayTitle;
        AutoScaleMode = AutoScaleMode.None;
        StartPosition = FormStartPosition.CenterScreen;
        MinimumSize = new Size(config.MinWidth, config.MinHeight);
        ClientSize = new Size(config.Width, config.Height);
        FormBorderStyle = config.Resizable ? FormBorderStyle.Sizable : FormBorderStyle.FixedSingle;
        MaximizeBox = config.Resizable;
        TopMost = config.AlwaysOnTop;
        BackColor = ParseColor(config.BackgroundColor);
        Icon = LoadWindowIcon();
        _appIcon = CopyIcon(Icon);

        _host = new Panel
        {
            Dock = DockStyle.None,
            BackColor = BackColor,
            Padding = new Padding(0)
        };

        _tabBar = new TabStrip();
        _tabBar.Dock = DockStyle.None;
        _tabBar.TabSelected += OnTabBarSelected;
        _tabBar.TabCloseRequested += OnTabBarClose;
        _tabBar.NewTabRequested += () => ShowUrlPrompt();

        Controls.Add(_host);
        Controls.Add(_tabBar);

        if (config.RememberWindow) LoadWindowState();

        Shown += async (_, _) => await StartAsync();
        FormClosing += OnFormClosing;
        FormClosed += (_, _) => Cleanup();

        if (single is not null && config.SingleInstance)
        {
            single.ShowRequested += OnShowRequested;
            single.OpenRequested += OnOpenRequested;
        }

        BuildTray();

        if (config.AutoStart && !Startup.IsEnabled(_appId))
        {
            Startup.Enable(_appId, StartupCommand());
        }
    }

    // ───────────────────────── 启动 ─────────────────────────

    private async Task StartAsync()
    {
        if (_started) return;
        _started = true;

        try
        {
            var userData = Path.Combine(_dataDir, "webview");
            Directory.CreateDirectory(userData);
            _environment = await CreateEnvironmentWithRetryAsync(userData);
            Log.Write("webview environment ready: " + userData);

            await CreateHomeTabAsync();

            // 快捷方式带 --open 时以目标工具为准，不恢复上次标签，避免一次弹出多个页面。
            if (string.IsNullOrWhiteSpace(_options.OpenToolId))
            {
                await RestoreTabsAsync();
            }

            if (!string.IsNullOrWhiteSpace(_options.OpenToolId))
            {
                var tool = _catalog.Tools.FirstOrDefault(t =>
                    string.Equals(t.Id, _options.OpenToolId, StringComparison.OrdinalIgnoreCase));
                if (tool != null) OpenTool(tool);
                else Log.Write("--open 找不到工具：" + _options.OpenToolId);
            }

            if (!string.IsNullOrWhiteSpace(_pendingOpenId))
            {
                var pending = _pendingOpenId!;
                _pendingOpenId = null;
                var tool = _catalog.Tools.FirstOrDefault(t =>
                    string.Equals(t.Id, pending, StringComparison.OrdinalIgnoreCase));
                if (tool != null) OpenTool(tool);
                else Log.Write("ipc open（启动期）找不到工具：" + pending);
            }

            if (_options.Dev) StartHotReload();
            _ = CheckForUpdatesAsync(false);
        }
        catch (Exception ex)
        {
            Log.Write("startup failed: " + ex);
            var message = IsWebViewFolderBusy(ex)
                ? "网页内核启动失败：WebView 数据目录仍被占用。\n\n"
                  + "小壳可能还在后台退出，或托盘里已有一个实例。请从托盘双击打开；"
                  + "如果托盘里没有小壳，打开任务管理器结束 TinyShell.exe 后再启动。\n\n"
                  + $"日志：{Log.FilePath}"
                : $"网页内核启动失败：\n{ex.Message}\n\n日志：{Log.FilePath}";
            MessageBox.Show(this, message, Text, MessageBoxButtons.OK, MessageBoxIcon.Error);
        }
    }

    private const int ErrorSharingViolation = unchecked((int)0x800700AA);

    private static bool IsWebViewFolderBusy(Exception ex)
    {
        if (ex.HResult == ErrorSharingViolation) return true;
        var message = ex.Message ?? "";
        return message.IndexOf("0x800700AA", StringComparison.OrdinalIgnoreCase) >= 0
            || message.IndexOf("在使用中", StringComparison.Ordinal) >= 0
            || message.IndexOf("being used by another process", StringComparison.OrdinalIgnoreCase) >= 0
            || message.IndexOf("in use", StringComparison.OrdinalIgnoreCase) >= 0;
    }

    /// <summary>
    /// WebView2 的自定义数据目录同一时间只能被一个浏览器进程占用。
    /// 自动更新或快速重启时，旧 WebView2 进程可能还没释放目录，这里等它退出再重试。
    /// </summary>
    private static async Task<CoreWebView2Environment> CreateEnvironmentWithRetryAsync(string userData)
    {
        Exception? last = null;
        for (var attempt = 1; attempt <= 6; attempt++)
        {
            try
            {
                return await CoreWebView2Environment.CreateAsync(null, userData);
            }
            catch (Exception ex)
            {
                last = ex;
                if (!IsWebViewFolderBusy(ex) || attempt == 6) throw;
                Log.Write($"webview environment busy ({attempt}/6), retrying: {ex.Message}");
                await Task.Delay(1500);
            }
        }

        throw last!;
    }

    private async Task CreateHomeTabAsync()
    {
        var tab = new Tab
        {
            Id = "home",
            Title = "首页",
            Kind = TabKind.Home,
            Closable = false,
            Profile = "home",
            Icon = _appIcon,
            Accent = Color.FromArgb(45, 212, 191)
        };

        _tabs.Add(tab);
        SelectTab(tab);
        RefreshTabBar();

        var view = CreateView(tab);
        await EnsureCoreAsync(tab, view);

        var core = view.CoreWebView2;
        var entry = Path.Combine(_webRoot, _config.Entry);
        if (File.Exists(entry))
        {
            core.Navigate(new Uri(entry).AbsoluteUri);
        }
        else
        {
            Log.Write("home page missing: " + entry);
            core.NavigateToString(ErrorPage("找不到首页", $"首页文件不存在：{entry}"));
        }
    }

    // ───────────────────────── 标签 ─────────────────────────

    private async Task RestoreTabsAsync()
    {
        if (!_config.RememberTabs || !File.Exists(_tabsStatePath)) return;

        SavedTabs? saved;
        try
        {
            saved = JsonConvert.DeserializeObject<SavedTabs>(
                File.ReadAllText(_tabsStatePath), AppConfig.JsonSettings);
        }
        catch (Exception ex)
        {
            Log.Write("read tabs state failed: " + ex.Message);
            return;
        }

        if (saved?.Tabs is not { Count: > 0 }) return;

        var restored = new List<Tab?>();
        foreach (var item in saved.Tabs)
        {
            Tab? tab = null;
            try
            {
                ToolDefinition? tool = null;
                if (!string.IsNullOrWhiteSpace(item.ToolId))
                {
                    tool = _catalog.Tools.FirstOrDefault(t =>
                        string.Equals(t.Id, item.ToolId, StringComparison.OrdinalIgnoreCase));
                }

                if (tool != null)
                {
                    tab = await CreateToolTabAsync(tool, select: false);
                }
                else if (!string.IsNullOrWhiteSpace(item.Url))
                {
                    tab = await OpenUrlTabAsync(item.Url!, item.Title, null, select: false);
                }
            }
            catch (Exception ex)
            {
                Log.Write($"restore tab failed: {item.ToolId ?? item.Title}: {ex.Message}");
            }
            restored.Add(tab);
        }

        var active = saved.ActiveIndex >= 0 && saved.ActiveIndex < restored.Count
            ? restored[saved.ActiveIndex]
            : restored.LastOrDefault(t => t != null);
        if (active != null) SelectTab(active);
        Log.Write($"tabs restored: {restored.Count(t => t != null)}");
    }

    private Tab? FindTab(string id) => _tabs.FirstOrDefault(t => t.Id == id);

    private void OnTabBarSelected(string id)
    {
        var tab = FindTab(id);
        if (tab != null) SelectTab(tab);
    }

    private void OnTabBarClose(string id)
    {
        var tab = FindTab(id);
        if (tab != null) CloseTab(tab);
    }

    private void SelectTab(Tab tab)
    {
        if (!_tabs.Contains(tab)) return;
        _active = tab;

        foreach (var item in _tabs)
        {
            if (item.View != null) item.View.Visible = ReferenceEquals(item, tab);
        }

        if (tab.View != null)
        {
            tab.View.Visible = true;
            tab.View.BringToFront();
        }

        _tabBar.Select(tab.Id);
        UpdateWindowTitle();
    }

    protected override bool ProcessCmdKey(ref Message msg, Keys keyData)
    {
        if ((keyData & Keys.Control) == Keys.Control && (keyData & Keys.Alt) == 0)
        {
            var key = (Keys)(keyData & Keys.KeyCode);
            if (TryOpenToolShortcut(key)) return true;
            if (key == Keys.Tab)
            {
                CycleTab((keyData & Keys.Shift) == Keys.Shift ? -1 : 1);
                return true;
            }
            if (key == Keys.D0)
            {
                ShowHome();
                return true;
            }
        }
        return base.ProcessCmdKey(ref msg, keyData);
    }

    private bool TryOpenToolShortcut(Keys key)
    {
        if (key < Keys.D1 || key > Keys.D9) return false;
        var index = (int)key - (int)Keys.D1;
        var tools = _catalog.DisplayTools;
        if (index < 0 || index >= tools.Count || index >= 9) return false;

        var tool = tools[index];
        BeginInvoke(new Action(() => OpenTool(tool)));
        return true;
    }

    private void CycleTab(int delta)
    {
        if (_tabs.Count == 0) return;
        var index = _active == null ? 0 : _tabs.IndexOf(_active);
        if (index < 0) index = 0;
        var next = (index + delta + _tabs.Count) % _tabs.Count;
        SelectTab(_tabs[next]);
    }

    private void CloseTab(Tab tab)
    {
        if (!tab.Closable || tab.Kind == TabKind.Home) return;

        var index = _tabs.IndexOf(tab);
        _tabs.Remove(tab);

        if (tab.View != null)
        {
            try
            {
                _host.Controls.Remove(tab.View);
                tab.View.Dispose();
            }
            catch (Exception ex)
            {
                Log.Write("dispose tab failed: " + ex.Message);
            }
        }

        if (ReferenceEquals(_active, tab))
        {
            _active = null;
            var next = _tabs.Count == 0 ? null : _tabs[Math.Min(index, _tabs.Count - 1)];
            if (next != null) SelectTab(next);
        }

        RefreshTabBar();
        Log.Write("tab closed: " + tab.Id);
    }

    private void RefreshTabBar()
    {
        var items = _tabs.Select(t => new TabStripItem
        {
            Id = t.Id,
            Title = t.Title,
            Icon = t.Icon,
            Closable = t.Closable,
            Accent = t.Accent
        }).ToList();

        _tabBar.SetTabs(items, _active?.Id);
        PerformLayout();
    }

    private void UpdateWindowTitle()
    {
        Text = _active is { Kind: TabKind.Home } || _active == null
            ? _config.DisplayTitle
            : $"{_active.Title} · {_config.DisplayTitle}";
    }

    private void SetTabTitle(Tab tab, string title, bool custom)
    {
        var clean = title.Trim();
        if (clean.Length == 0) return;
        if (clean.Length > 90) clean = clean.Substring(0, 90);
        if (tab.Title == clean && custom == tab.TitleCustom) return;

        tab.Title = clean;
        tab.TitleCustom = tab.TitleCustom || custom;
        RefreshTabBar();
        if (ReferenceEquals(tab, _active)) UpdateWindowTitle();
    }

    // ───────────────────────── 打开工具 ─────────────────────────

    private void OpenTool(ToolDefinition tool)
    {
        var existing = _tabs.FirstOrDefault(t => t.Tool?.Id == tool.Id && t.Kind != TabKind.Home);
        if (existing != null)
        {
            SelectTab(existing);
            return;
        }

        _ = CreateToolTabAsync(tool);
    }

    private async Task<Tab> CreateToolTabAsync(ToolDefinition tool, bool select = true)
    {
        var tab = new Tab
        {
            Id = "tool-" + tool.Id,
            Title = tool.Name,
            Kind = tool.IsOnline ? TabKind.Online : TabKind.Local,
            Tool = tool,
            Closable = true,
            Profile = SafeProfile(tool.Partition ?? tool.Id),
            Icon = LoadToolIcon(tool),
            Accent = ParseColor(tool.Color ?? ToolCatalog.ColorFor(tool.Name))
        };

        _tabs.Add(tab);
        if (select) SelectTab(tab);
        RefreshTabBar();

        var view = CreateView(tab);
        await CreateTabViewAsync(tab, view);
        if (view.CoreWebView2 == null) return tab;

        string? uri = null;
        if (tool.IsOnline)
        {
            uri = tool.Url;
        }
        else
        {
            var path = Path.Combine(_webRoot, tool.Path!);
            if (File.Exists(path)) uri = new Uri(path).AbsoluteUri;
            else
            {
                Log.Write("local tool missing: " + path);
                view.CoreWebView2!.NavigateToString(
                    ErrorPage("页面不存在", $"找不到本地页面：{path}"));
                return tab;
            }
        }

        view.CoreWebView2!.Navigate(uri);
        Log.Write($"tab open: {tool.Id} -> {uri}");
        return tab;
    }

    private void OpenUrlTab(string url, string? title, string? profile)
    {
        _ = OpenUrlTabAsync(url, title, profile);
    }

    private async Task<Tab?> OpenUrlTabAsync(string url, string? title, string? profile, bool select = true)
    {
        if (!Uri.TryCreate(url, UriKind.Absolute, out var uri)
            || (uri.Scheme != "http" && uri.Scheme != "https"))
        {
            Log.Write("invalid url: " + url);
            return null;
        }

        var tab = new Tab
        {
            Id = "web-" + (++_adHocSeq),
            Title = string.IsNullOrWhiteSpace(title) ? uri.Host : title!.Trim(),
            Kind = TabKind.Online,
            Tool = null,
            Closable = true,
            Profile = SafeProfile(profile ?? "default"),
            Accent = ParseColor(ToolCatalog.ColorFor(uri.Host))
        };

        _tabs.Add(tab);
        if (select) SelectTab(tab);
        RefreshTabBar();

        var view = CreateView(tab);
        await CreateTabViewAsync(tab, view);
        if (view.CoreWebView2 == null) return tab;

        view.CoreWebView2.Navigate(uri.AbsoluteUri);
        Log.Write($"tab open (ad hoc): {uri.AbsoluteUri}");
        return tab;
    }

    private async Task CreateTabViewAsync(Tab tab, WebView2 view)
    {
        try
        {
            await EnsureCoreAsync(tab, view);
        }
        catch (Exception ex)
        {
            Log.Write("webview init failed: " + ex);
            if (view.CoreWebView2 != null)
            {
                view.CoreWebView2.NavigateToString(ErrorPage("网页内核启动失败", ex.Message));
            }
        }
    }

    private WebView2 CreateView(Tab tab)
    {
        var view = new WebView2
        {
            Dock = DockStyle.Fill,
            Visible = false,
            DefaultBackgroundColor = BackColor
        };
        _host.Controls.Add(view);
        tab.View = view;

        // 选中发生在控件创建之前时，这里补上可见性
        if (ReferenceEquals(_active, tab))
        {
            view.Visible = true;
            view.BringToFront();
        }

        return view;
    }

    private async Task EnsureCoreAsync(Tab tab, WebView2 view)
    {
        if (_environment == null)
            throw new InvalidOperationException("WebView2 环境还没有准备好");

        var profile = SafeProfile(tab.Profile);
        Exception? last = null;

        for (var attempt = 1; attempt <= 8; attempt++)
        {
            try
            {
                var options = _environment.CreateCoreWebView2ControllerOptions();
                options.ProfileName = profile;
                await view.EnsureCoreWebView2Async(_environment, options);
                Log.Write($"profile ready: {profile}");
                last = null;
                break;
            }
            catch (Exception ex)
            {
                last = ex;
                if (IsWebViewFolderBusy(ex))
                {
                    Log.Write($"profile {profile} busy ({attempt}/8), retrying: {ex.Message}");
                    await Task.Delay(1500);
                    continue;
                }

                // 老运行时可能不支持多 profile，退回共享默认档，功能不受影响
                Log.Write($"profile {profile} failed, fallback to default: {ex.Message}");
                try
                {
                    await view.EnsureCoreWebView2Async(_environment);
                    last = null;
                    break;
                }
                catch (Exception fallbackEx)
                {
                    last = fallbackEx;
                    if (!IsWebViewFolderBusy(fallbackEx))
                    {
                        throw;
                    }

                    Log.Write($"default profile busy ({attempt}/8), retrying: {fallbackEx.Message}");
                    await Task.Delay(1500);
                }
            }
        }

        if (last != null) throw last;

        var core = view.CoreWebView2;
        ApplySettings(tab, core.Settings);

        if (!string.IsNullOrWhiteSpace(_config.UserAgent))
        {
            core.Settings.UserAgent = _config.UserAgent!;
        }

        core.WebMessageReceived += (_, e) => OnWebMessage(tab, e);
        core.NavigationStarting += (_, e) => OnNavigationStarting(tab, e);
        core.NewWindowRequested += (_, e) => OnNewWindowRequested(tab, e);
        core.DocumentTitleChanged += (_, _) =>
        {
            if (tab.Kind == TabKind.Home || tab.TitleCustom) return;
            var title = core.DocumentTitle?.Trim();
            if (!string.IsNullOrWhiteSpace(title)) SetTabTitle(tab, title!, false);
        };
        core.ProcessFailed += (_, e) => Log.Write($"process failed ({tab.Id}): {e.ProcessFailedKind}");

        await core.AddScriptToExecuteOnDocumentCreatedAsync(LoadBridgeScript());

        if (tab.Tool != null)
        {
            var injection = Injection.Build(tab.Tool);
            if (injection != null)
            {
                try
                {
                    await core.AddScriptToExecuteOnDocumentCreatedAsync(injection);
                }
                catch (Exception ex)
                {
                    Log.Write($"inject failed: {tab.Tool.Id}: {ex.Message}");
                }
            }
        }

        view.ZoomFactor = Compat.Clamp(tab.Tool?.Zoom ?? _config.Zoom, 0.5, 3.0);

        if (ReferenceEquals(_active, tab))
        {
            view.Visible = true;
            view.BringToFront();
            UpdateWindowTitle();
        }
    }

    private void ApplySettings(Tab tab, CoreWebView2Settings settings)
    {
        var isOnline = tab.Kind == TabKind.Online;
        settings.AreDefaultContextMenusEnabled = isOnline || _options.Dev || _config.ContextMenu;
        settings.AreDevToolsEnabled = _options.Dev || _config.DevTools || (tab.Tool?.DevTools ?? false);
        settings.IsStatusBarEnabled = false;
        settings.IsSwipeNavigationEnabled = false;
        settings.IsZoomControlEnabled = false;
        settings.AreBrowserAcceleratorKeysEnabled = _options.Dev || isOnline;
        settings.IsGeneralAutofillEnabled = false;
        settings.IsPasswordAutosaveEnabled = false;
        settings.IsBuiltInErrorPageEnabled = false;
    }

    // ───────────────────────── 导航策略 ─────────────────────────

    private void OnNavigationStarting(Tab tab, CoreWebView2NavigationStartingEventArgs e)
    {
        if (IsAllowedNavigation(tab, e.Uri)) return;

        e.Cancel = true;
        Log.Write($"blocked navigation ({tab.Kind}): {e.Uri}");
        Shell.OpenExternal(e.Uri);
    }

    private bool IsAllowedNavigation(Tab tab, string url)
    {
        if (!Uri.TryCreate(url, UriKind.Absolute, out var uri)) return false;

        switch (uri.Scheme)
        {
            case "about":
            case "data":
            case "blob":
                return true;

            case "http":
            case "https":
            case "mailto":
                return tab.Kind != TabKind.Local && tab.Kind != TabKind.Home;

            case "file":
                if (tab.Kind == TabKind.Online) return false;
                return IsUnderWebRoot(uri);

            case "chrome":
            case "edge":
            case "devtools":
                return _options.Dev || _config.DevTools;

            default:
                return false;
        }
    }

    private bool IsUnderWebRoot(Uri uri)
    {
        try
        {
            var root = Path.GetFullPath(_webRoot);
            var target = Path.GetFullPath(uri.LocalPath);
            return target.Equals(root, StringComparison.OrdinalIgnoreCase)
                   || target.StartsWith(root + Path.DirectorySeparatorChar, StringComparison.OrdinalIgnoreCase);
        }
        catch
        {
            return false;
        }
    }

    private void OnNewWindowRequested(Tab tab, CoreWebView2NewWindowRequestedEventArgs e)
    {
        e.Handled = true;

        if (tab.Kind == TabKind.Online && Uri.TryCreate(e.Uri, UriKind.Absolute, out var uri)
            && (uri.Scheme == "http" || uri.Scheme == "https"))
        {
            Log.Write("popup -> new tab: " + e.Uri);
            OpenUrlTab(e.Uri, null, tab.Profile);
            return;
        }

        Log.Write("new window external: " + e.Uri);
        Shell.OpenExternal(e.Uri);
    }

    // ───────────────────────── 图标与配色 ─────────────────────────

    private string? ResolveIconPath(ToolDefinition tool) => ResolveIconPath(tool, _catalog);

    private string? ResolveIconPath(ToolDefinition tool, ToolCatalog catalog)
    {
        if (string.IsNullOrWhiteSpace(tool.Icon)) return null;
        var icon = tool.Icon!.Trim();
        if (icon.StartsWith("http://", StringComparison.OrdinalIgnoreCase)
            || icon.StartsWith("https://", StringComparison.OrdinalIgnoreCase)) return null;

        if (Path.IsPathRooted(icon)) return File.Exists(icon) ? icon : null;

        var configDir = catalog.SourcePath != "(内置)"
            ? Path.GetDirectoryName(catalog.SourcePath)
            : null;

        foreach (var dir in new[] { configDir, _webRoot, ShellPaths.ExeDir })
        {
            if (string.IsNullOrEmpty(dir)) continue;
            var candidate = Path.Combine(dir!, icon);
            if (File.Exists(candidate)) return candidate;
        }

        return null;
    }

    private string? IconDataUri(ToolDefinition tool)
    {
        if (!string.IsNullOrWhiteSpace(tool.Icon) && tool.Icon!.Trim().StartsWith("http", StringComparison.OrdinalIgnoreCase))
            return tool.Icon!.Trim();

        var path = ResolveIconPath(tool);
        if (path == null) return null;

        try
        {
            var bytes = File.ReadAllBytes(path);
            if (bytes.Length > 512 * 1024) return null;
            var mime = Path.GetExtension(path).ToLowerInvariant() switch
            {
                ".jpg" or ".jpeg" => "image/jpeg",
                ".webp" => "image/webp",
                ".gif" => "image/gif",
                ".svg" => "image/svg+xml",
                _ => "image/png"
            };
            return $"data:{mime};base64,{Convert.ToBase64String(bytes)}";
        }
        catch (Exception ex)
        {
            Log.Write("icon read failed: " + ex.Message);
            return null;
        }
    }

    private Image? LoadToolIcon(ToolDefinition tool)
    {
        var path = ResolveIconPath(tool);
        if (path == null) return null;
        if (_iconCache.TryGetValue(path, out var cached)) return cached;

        try
        {
            using var stream = File.OpenRead(path);
            using var source = Image.FromStream(stream);
            var bitmap = new Bitmap(36, 36);
            using (var g = Graphics.FromImage(bitmap))
            {
                g.InterpolationMode = System.Drawing.Drawing2D.InterpolationMode.HighQualityBicubic;
                g.SmoothingMode = System.Drawing.Drawing2D.SmoothingMode.HighQuality;
                g.DrawImage(source, new Rectangle(0, 0, 36, 36));
            }

            _iconCache[path] = bitmap;
            return bitmap;
        }
        catch (Exception ex)
        {
            Log.Write("tab icon failed: " + ex.Message);
            return null;
        }
    }

    private static Image? CopyIcon(Icon? icon)
    {
        if (icon == null) return null;
        try
        {
            return new Bitmap(icon.ToBitmap(), new Size(36, 36));
        }
        catch
        {
            return null;
        }
    }

    private static Color ParseColor(string? value)
    {
        if (string.IsNullOrWhiteSpace(value)) return Color.FromArgb(79, 155, 255);
        try
        {
            return ColorTranslator.FromHtml(value);
        }
        catch
        {
            return Color.FromArgb(79, 155, 255);
        }
    }

    private static string SafeProfile(string value)
    {
        var clean = Regex.Replace(value ?? "", "[^A-Za-z0-9_-]", "_").Trim('_');
        if (clean.Length == 0) clean = "default";
        return clean.Length > 40 ? clean.Substring(0, 40) : clean;
    }

    // ───────────────────────── JS 桥 ─────────────────────────

    private async void OnWebMessage(Tab tab, CoreWebView2WebMessageReceivedEventArgs e)
    {
        long id = 0;
        try
        {
            var token = JToken.Parse(e.WebMessageAsJson);
            if (token.Type == JTokenType.String) token = JToken.Parse(token.ToString());

            var root = token as JObject
                       ?? throw new InvalidOperationException("消息必须是 JSON 对象");
            id = root["id"]?.ToObject<long>() ?? 0;

            var method = root["method"]?.Type == JTokenType.String
                ? root["method"]!.ToString()
                : string.Empty;

            var args = root["args"] as JArray;
            object? result = null;

            switch (method)
            {
                case "setTitle":
                {
                    var title = ArgString(args, 0);
                    if (string.IsNullOrWhiteSpace(title))
                        throw new InvalidOperationException("setTitle 需要一个非空字符串");
                    if (tab.Kind != TabKind.Home) SetTabTitle(tab, title!, true);
                    break;
                }
                case "getVersion":
                    result = Program.VersionText();
                    break;
                case "getConfig":
                    result = new Dictionary<string, object?>
                    {
                        ["name"] = _config.Name,
                        ["title"] = _config.DisplayTitle,
                        ["version"] = Program.VersionText(),
                        ["dev"] = _options.Dev,
                        ["webRoot"] = _webRoot,
                        ["dataDir"] = _dataDir,
                        ["toolsFile"] = _catalog.SourcePath,
                        ["toolsSource"] = _catalog.SourcePath == "(内置)"
                            ? "内置工具列表"
                            : (_catalog.SourcePath == _userToolsPath ? "本机工具库" : Path.GetFileName(_catalog.SourcePath)),
                        ["toolsSavePath"] = _toolsSavePath,
                        ["canResetTools"] = _canResetTools,
                        ["updateConfigured"] = _config.ResolveUpdateUrls().Count > 0,
                        ["autoUpdate"] = _config.AutoUpdate,
                        ["toolCount"] = _catalog.Tools.Count,
                        ["activeTool"] = tab.Tool?.Id
                    };
                    break;
                case "getSyncConfig":
                    result = _sync.GetConfigView();
                    break;
                case "saveSyncConfig":
                {
                    if (tab.Kind != TabKind.Home)
                        throw new InvalidOperationException("只允许在首页修改同步设置");
                    result = _sync.SaveConfig(
                        ArgString(args, 0),
                        ArgString(args, 1),
                        ArgString(args, 2));
                    break;
                }
                case "syncNow":
                {
                    if (tab.Kind != TabKind.Home)
                        throw new InvalidOperationException("只允许在首页触发同步");
                    if (!_canResetTools)
                        throw new InvalidOperationException("当前使用 --tools 指定的外部工具列表，不能在这里同步");
                    var outcome = await _sync.SyncAsync(_catalog, _toolsSavePath);
                    _catalog = ToolCatalog.Load(_toolsSavePath);
                    RefreshHomeAfterSync();
                    result = new Dictionary<string, object?>
                    {
                        ["added"] = outcome.Added,
                        ["updated"] = outcome.Updated,
                        ["deleted"] = outcome.Deleted,
                        ["total"] = outcome.Total,
                        ["lastSyncAt"] = outcome.LastSyncAt,
                        ["tools"] = _catalog.ToClientArray(IconDataUri)
                    };
                    break;
                }
                case "exportExe":
                {
                    if (tab.Kind != TabKind.Home)
                        throw new InvalidOperationException("只允许在首页导出 EXE");
                    var toolId = ArgString(args, 0);
                    if (string.IsNullOrWhiteSpace(toolId))
                        throw new InvalidOperationException("exportExe 需要一个工具 id");
                    var tool = _catalog.Tools.FirstOrDefault(t =>
                        string.Equals(t.Id, toolId, StringComparison.OrdinalIgnoreCase));
                    if (tool == null)
                        throw new InvalidOperationException("没有这个工具：" + toolId);
                    result = ExportSingleExe(tool);
                    break;
                }
                case "listTools":
                    result = _catalog.ToClientArray(IconDataUri);
                    break;
                case "checkTools":
                {
                    if (tab.Kind != TabKind.Home)
                        throw new InvalidOperationException("只允许在首页检查工具状态");
                    var ids = args?[0]?.ToObject<string[]>() ?? Array.Empty<string>();
                    var wanted = new HashSet<string>(ids, StringComparer.OrdinalIgnoreCase);
                    var targets = _catalog.Tools
                        .Where(t => t.IsOnline && (wanted.Count == 0 || wanted.Contains(t.Id)))
                        .ToList();
                    result = await CheckToolStatusesAsync(targets);
                    break;
                }
                case "toggleReader":
                    result = await ToggleReaderAsync(tab);
                    break;
                case "commandPalette":
                {
                    ShowHome();
                    var home = _tabs.FirstOrDefault(t => t.Kind == TabKind.Home);
                    if (home?.View?.CoreWebView2 != null)
                    {
                        await home.View.CoreWebView2.ExecuteScriptAsync(
                            "window.tinyPalette && window.tinyPalette.open();");
                    }
                    result = true;
                    break;
                }
                case "labInfo":
                    result = _lab.GetStatus();
                    break;
                case "labPickFolder":
                {
                    using var dialog = new FolderBrowserDialog
                    {
                        Description = "选择要共享给手机的文件夹",
                        ShowNewFolderButton = false
                    };
                    var initial = ArgString(args, 0);
                    if (!string.IsNullOrWhiteSpace(initial) && Directory.Exists(initial))
                        dialog.SelectedPath = initial!;
                    result = dialog.ShowDialog(this) == DialogResult.OK ? dialog.SelectedPath : null;
                    break;
                }
                case "labPickFile":
                {
                    using var dialog = new OpenFileDialog
                    {
                        Title = "选择音频或图片",
                        Filter = ArgString(args, 0) ?? "音频|*.wav;*.mp3;*.m4a;*.ogg;*.flac|所有文件|*.*"
                    };
                    result = dialog.ShowDialog(this) == DialogResult.OK ? dialog.FileName : null;
                    break;
                }
                case "labLanStart":
                {
                    var folder = ArgString(args, 0);
                    if (string.IsNullOrWhiteSpace(folder))
                        throw new InvalidOperationException("先选择一个文件夹");
                    var port = args?[1]?.ToObject<int>() ?? 8765;
                    result = _lab.StartLan(folder!, port);
                    break;
                }
                case "labLanStop":
                    result = _lab.StopLan();
                    break;
                case "labWhisper":
                {
                    var file = ArgString(args, 0);
                    if (string.IsNullOrWhiteSpace(file))
                        throw new InvalidOperationException("先选择一个音频文件");
                    result = await _lab.TranscribeAsync(file!);
                    break;
                }
                case "labHardware":
                    result = _lab.GetHardware();
                    break;
                case "labScan":
                {
                    var image = ArgString(args, 0);
                    if (string.IsNullOrWhiteSpace(image))
                        throw new InvalidOperationException("先选择一张图片");
                    result = _lab.ScanBarcode(image!);
                    break;
                }
                case "labHttp":
                {
                    var httpMethod = ArgString(args, 0) ?? "GET";
                    var url = ArgString(args, 1);
                    if (string.IsNullOrWhiteSpace(url))
                        throw new InvalidOperationException("填写请求地址");
                    Dictionary<string, string>? headers = null;
                    if (args?[2] is JObject headerObject)
                    {
                        headers = new Dictionary<string, string>();
                        foreach (var property in headerObject.Properties())
                            headers[property.Name] = property.Value.ToString();
                    }
                    result = await _lab.HttpRequestAsync(httpMethod, url!, headers, ArgString(args, 3));
                    break;
                }
                case "labSyncthingStatus":
                    result = _lab.GetStatus()["syncthing"];
                    break;
                case "labSyncthingStart":
                    result = _lab.StartSyncthing();
                    break;
                case "labSyncthingStop":
                    result = _lab.StopSyncthing();
                    break;
                case "labVoices":
                    result = _lab.GetVoices();
                    break;
                case "labSpeak":
                {
                    var text = ArgString(args, 0);
                    if (string.IsNullOrWhiteSpace(text))
                        throw new InvalidOperationException("输入要朗读的文字");
                    result = _lab.Speak(text!,
                        ArgString(args, 1),
                        args?[2]?.ToObject<int>() ?? 0,
                        args?[3]?.ToObject<int>() ?? 80);
                    break;
                }
                case "labStopSpeak":
                    result = _lab.StopSpeak();
                    break;
                case "labOllamaModels":
                    result = await _lab.OllamaModelsAsync(ArgString(args, 0) ?? "http://127.0.0.1:11434");
                    break;
                case "labOllamaChat":
                {
                    var baseUrl = ArgString(args, 0) ?? "http://127.0.0.1:11434";
                    var model = ArgString(args, 1) ?? "";
                    var prompt = ArgString(args, 2);
                    if (string.IsNullOrWhiteSpace(prompt))
                        throw new InvalidOperationException("输入对话内容");
                    result = await _lab.OllamaChatAsync(baseUrl, model, prompt!, ArgString(args, 3));
                    break;
                }
                case "saveTool":
                {
                    if (tab.Kind != TabKind.Home)
                        throw new InvalidOperationException("只允许在首页编辑卡片");
                    var input = ArgObject(args, 0)
                        ?? throw new InvalidOperationException("saveTool 需要一个工具对象");
                    result = SaveTool(input);
                    break;
                }
                case "deleteTool":
                {
                    if (tab.Kind != TabKind.Home)
                        throw new InvalidOperationException("只允许在首页编辑卡片");
                    var toolId = ArgString(args, 0);
                    if (string.IsNullOrWhiteSpace(toolId))
                        throw new InvalidOperationException("deleteTool 需要一个工具 id");
                    result = DeleteTool(toolId!);
                    break;
                }
                case "resetTools":
                {
                    if (tab.Kind != TabKind.Home)
                        throw new InvalidOperationException("只允许在首页编辑卡片");
                    result = ResetTools();
                    break;
                }
                case "checkUpdate":
                    _ = CheckForUpdatesAsync(true);
                    result = new Dictionary<string, object?> { ["started"] = true };
                    break;
                case "setPinned":
                {
                    if (tab.Kind != TabKind.Home)
                        throw new InvalidOperationException("只允许在首页置顶卡片");
                    var toolId = ArgString(args, 0);
                    if (string.IsNullOrWhiteSpace(toolId))
                        throw new InvalidOperationException("setPinned 需要一个工具 id");
                    var pinned = args?[1]?.ToObject<bool>() ?? false;
                    result = SetPinned(toolId!, pinned);
                    break;
                }
                case "reorderTools":
                {
                    if (tab.Kind != TabKind.Home)
                        throw new InvalidOperationException("只允许在首页调整卡片顺序");
                    var ids = args?[0]?.ToObject<string[]>() ?? Array.Empty<string>();
                    result = ReorderTools(ids);
                    break;
                }
                case "toolShortcut":
                {
                    var n = args?[0]?.ToObject<int>() ?? 0;
                    if (n < 1 || n > 9 || n > _catalog.Tools.Count)
                        throw new InvalidOperationException("没有第 " + n + " 个工具");
                    OpenTool(_catalog.Tools[n - 1]);
                    result = true;
                    break;
                }
                case "homeShortcut":
                    ShowHome();
                    result = true;
                    break;
                case "openTool":
                {
                    var toolId = ArgString(args, 0);
                    if (string.IsNullOrWhiteSpace(toolId))
                        throw new InvalidOperationException("openTool 需要一个工具 id");
                    var tool = _catalog.Tools.FirstOrDefault(t =>
                        string.Equals(t.Id, toolId, StringComparison.OrdinalIgnoreCase));
                    if (tool == null)
                        throw new InvalidOperationException("没有这个工具：" + toolId);
                    OpenTool(tool);
                    result = true;
                    break;
                }
                case "createShortcut":
                {
                    if (tab.Kind != TabKind.Home)
                        throw new InvalidOperationException("只允许在首页创建快捷方式");
                    var toolId = ArgString(args, 0);
                    if (string.IsNullOrWhiteSpace(toolId))
                        throw new InvalidOperationException("createShortcut 需要一个工具 id");
                    var tool = _catalog.Tools.FirstOrDefault(t =>
                        string.Equals(t.Id, toolId, StringComparison.OrdinalIgnoreCase));
                    if (tool == null)
                        throw new InvalidOperationException("没有这个工具：" + toolId);

                    var path = ShortcutService.Create(
                        tool,
                        ResolveIconPath(tool),
                        _dataDir,
                        BuildShortcutArguments(tool));
                    result = new Dictionary<string, object?> { ["path"] = path };
                    break;
                }
                case "openUrl":
                {
                    var url = ArgString(args, 0);
                    if (url == null) throw new InvalidOperationException("openUrl 需要一个链接");
                    if (!Uri.TryCreate(url, UriKind.Absolute, out var uri)
                        || (uri.Scheme != "http" && uri.Scheme != "https"))
                        throw new InvalidOperationException("只支持 http/https 链接");
                    OpenUrlTab(url, ArgString(args, 1), tab.Profile);
                    result = true;
                    break;
                }
                case "getTool":
                    result = new Dictionary<string, object?>
                    {
                        ["id"] = tab.Tool?.Id ?? (tab.Kind == TabKind.Home ? "home" : tab.Id),
                        ["name"] = tab.Tool?.Name ?? tab.Title,
                        ["kind"] = tab.Kind == TabKind.Home ? "home" : (tab.Tool?.Kind ?? "online"),
                        ["badge"] = tab.Tool?.EffectiveBadge
                    };
                    break;
                case "openUrlDialog":
                    ShowUrlPrompt();
                    result = true;
                    break;
                case "closeTab":
                    if (tab.Closable) CloseTab(tab);
                    break;
                case "openExternal":
                {
                    var url = ArgString(args, 0);
                    if (url == null) throw new InvalidOperationException("openExternal 需要一个链接");
                    if (!Shell.OpenExternal(url)) throw new InvalidOperationException("这个链接不被允许：" + url);
                    result = true;
                    break;
                }
                case "minimize":
                    WindowState = FormWindowState.Minimized;
                    break;
                case "toggleMaximize":
                    if (!_config.Resizable) throw new InvalidOperationException("窗口在 app.json 里被设为不可缩放");
                    WindowState = WindowState == FormWindowState.Maximized
                        ? FormWindowState.Normal
                        : FormWindowState.Maximized;
                    break;
                case "setAlwaysOnTop":
                {
                    var value = ArgBool(args, 0);
                    if (value == null) throw new InvalidOperationException("setAlwaysOnTop 需要一个布尔值");
                    TopMost = value.Value;
                    break;
                }
                case "reload":
                    tab.View?.CoreWebView2?.Reload();
                    break;
                case "quit":
                    _reallyExit = true;
                    Close();
                    break;
                default:
                    throw new InvalidOperationException("未知方法：" + method);
            }

            Log.Write($"bridge[{tab.Id}]: {method}");
            Reply(tab, id, result, null);
        }
        catch (Exception ex)
        {
            Log.Write($"bridge error[{tab.Id}] #{id}: {ex.Message}");
            Reply(tab, id, null, ex.Message);
        }
    }

    private void Reply(Tab tab, long id, object? result, string? error)
    {
        var core = tab.View?.CoreWebView2;
        if (core == null) return;

        var payload = new JObject
        {
            ["id"] = id,
            ["ok"] = error == null,
            ["error"] = error == null ? JValue.CreateNull() : new JValue(error),
            ["result"] = result == null
                ? JValue.CreateNull()
                : result is JToken token ? token : JToken.FromObject(result)
        }.ToString(Formatting.None);

        try
        {
            core.PostWebMessageAsJson(payload);
        }
        catch (Exception ex)
        {
            Log.Write("bridge reply failed: " + ex.Message);
        }
    }

    private static string? ArgString(JArray? args, int index) =>
        args != null && args.Count > index && args[index].Type == JTokenType.String
            ? args[index].ToString()
            : null;

    // ───────────────────────── 工具状态点 ─────────────────────────

    private static HttpClient CreateHealthClient()
    {
        var handler = new HttpClientHandler
        {
            AllowAutoRedirect = true,
            AutomaticDecompression = DecompressionMethods.GZip | DecompressionMethods.Deflate,
            UseCookies = false
        };
        var client = new HttpClient(handler) { Timeout = TimeSpan.FromSeconds(10) };
        client.DefaultRequestHeaders.UserAgent.ParseAdd("TinyShell/1.6.0");
        client.DefaultRequestHeaders.Accept.ParseAdd("text/html,application/xhtml+xml");
        return client;
    }

    private async Task<List<Dictionary<string, object?>>> CheckToolStatusesAsync(
        IReadOnlyList<ToolDefinition> tools)
    {
        var gate = new SemaphoreSlim(4);
        var tasks = tools.Select(async tool =>
        {
            await gate.WaitAsync().ConfigureAwait(false);
            try
            {
                return await ProbeToolAsync(tool).ConfigureAwait(false);
            }
            finally
            {
                gate.Release();
            }
        }).ToArray();

        var rows = await Task.WhenAll(tasks).ConfigureAwait(false);
        gate.Dispose();
        return rows.ToList();
    }

    private static async Task<Dictionary<string, object?>> ProbeToolAsync(ToolDefinition tool)
    {
        var started = Stopwatch.StartNew();
        var url = tool.Url!;
        try
        {
            var response = await ProbeOnceAsync(url, HttpMethod.Head).ConfigureAwait(false);
            if (response.StatusCode == HttpStatusCode.MethodNotAllowed
                || response.StatusCode == HttpStatusCode.NotImplemented
                || response.StatusCode == HttpStatusCode.Forbidden)
            {
                response.Dispose();
                response = await ProbeOnceAsync(url, HttpMethod.Get).ConfigureAwait(false);
            }

            using (response)
            {
                var code = (int)response.StatusCode;
                var state = code >= 200 && code < 400
                    ? "ok"
                    : (code == 401 || code == 403 ? "auth" : "down");
                return new Dictionary<string, object?>
                {
                    ["id"] = tool.Id,
                    ["status"] = state,
                    ["code"] = code,
                    ["ms"] = (int)started.ElapsedMilliseconds,
                    ["error"] = state == "down" ? (response.ReasonPhrase ?? "") : ""
                };
            }
        }
        catch (Exception ex)
        {
            return new Dictionary<string, object?>
            {
                ["id"] = tool.Id,
                ["status"] = "down",
                ["code"] = 0,
                ["ms"] = (int)started.ElapsedMilliseconds,
                ["error"] = TrimError(ex.InnerException?.Message ?? ex.Message)
            };
        }
    }

    private static async Task<HttpResponseMessage> ProbeOnceAsync(string url, HttpMethod method)
    {
        using var request = new HttpRequestMessage(method, url);
        return await HealthClient
            .SendAsync(request, HttpCompletionOption.ResponseHeadersRead)
            .ConfigureAwait(false);
    }

    private static string TrimError(string message)
    {
        var text = message.Trim();
        return text.Length <= 120 ? text : text.Substring(0, 120) + "…";
    }

    // ───────────────────────── 阅读模式 ─────────────────────────

    private async Task<Dictionary<string, object?>> ToggleReaderAsync(Tab tab)
    {
        var core = tab.View?.CoreWebView2
            ?? throw new InvalidOperationException("当前标签还没有准备好");
        if (tab.Kind != TabKind.Online)
            throw new InvalidOperationException("阅读模式只适用于在线工具");

        var script = LoadReadabilityScript() + "\n" + ReaderToggleScript;
        var raw = await core.ExecuteScriptAsync(script).ConfigureAwait(true);
        if (string.IsNullOrWhiteSpace(raw) || raw == "null")
            throw new InvalidOperationException("阅读模式没有返回结果，请刷新页面后重试");

        var token = JToken.Parse(raw);
        if (token.Type == JTokenType.String)
            token = JToken.Parse(token.ToString());

        if (token is not JObject result)
            throw new InvalidOperationException("阅读模式返回了无法识别的结果");

        if (result["ok"]?.ToObject<bool>() != true)
            throw new InvalidOperationException(
                result["error"]?.ToString() ?? "这个页面没有找到可读正文");

        var readerOn = result["on"]?.ToObject<bool>() ?? false;
        Log.Write($"reader toggle: {tab.Tool?.Id} on={readerOn}");
        return new Dictionary<string, object?>
        {
            ["on"] = readerOn,
            ["title"] = result["title"]?.ToString() ?? "",
            ["chars"] = result["chars"]?.ToObject<int>() ?? 0
        };
    }

    private string LoadReadabilityScript()
    {
        if (_readabilityScript != null) return _readabilityScript;
        var path = Path.Combine(_webRoot, "assets", "Readability.js");
        if (!File.Exists(path))
            throw new InvalidOperationException("缺少阅读模式组件 assets/Readability.js");
        _readabilityScript = File.ReadAllText(path);
        return _readabilityScript;
    }

    private const string ReaderToggleScript = """
        (function () {
          try {
            if (window.__tinyReaderOn) {
              window.__tinyReaderOn = false;
              location.reload();
              return { ok: true, on: false };
            }
            if (!window.Readability) {
              return { ok: false, error: "Readability 没有加载" };
            }

            var article = new window.Readability(document.cloneNode(true), {
              charThreshold: 0,
              keepClasses: false
            }).parse();
            if (!article || !article.content) {
              return { ok: false, error: "这个页面没有找到可读正文" };
            }

            var style = document.createElement("style");
            style.setAttribute("data-tinyshell", "reader");
            style.textContent = `
              html, body { background: #0c0f13 !important; color: #dbe2ea !important; }
              body { margin: 0 !important; }
              #tinyshell-reader {
                max-width: 760px; margin: 0 auto; padding: 64px 28px 96px;
                color: #dbe2ea;
                font: 18px/1.85 "Segoe UI", "Microsoft YaHei UI", "PingFang SC", sans-serif;
              }
              #tinyshell-reader header { margin-bottom: 34px; padding-bottom: 24px; border-bottom: 1px solid #27313b; }
              #tinyshell-reader h1 { margin: 0; color: #f2f5f8; font-size: 34px; line-height: 1.28; letter-spacing: -.02em; }
              #tinyshell-reader .tinyshell-byline { margin-top: 12px; color: #7f8b99; font: 12px/1.5 "Cascadia Mono", Consolas, monospace; }
              #tinyshell-reader .tinyshell-reader-body { font-size: 18px; }
              #tinyshell-reader .tinyshell-reader-body h2 { margin: 2.1em 0 .7em; color: #f2f5f8; font-size: 24px; line-height: 1.35; }
              #tinyshell-reader .tinyshell-reader-body h3 { margin: 1.7em 0 .5em; color: #e6edf3; font-size: 20px; }
              #tinyshell-reader .tinyshell-reader-body p { margin: 0 0 1.15em; }
              #tinyshell-reader .tinyshell-reader-body a { color: #5eead4; text-decoration: none; border-bottom: 1px solid rgba(94, 234, 212, .35); }
              #tinyshell-reader .tinyshell-reader-body img { max-width: 100%; height: auto; border-radius: 6px; }
              #tinyshell-reader .tinyshell-reader-body blockquote { margin: 1.6em 0; padding: 2px 0 2px 18px; border-left: 2px solid #2dd4bf; color: #9aa6b4; }
              #tinyshell-reader .tinyshell-reader-body pre { overflow: auto; padding: 14px 16px; border: 1px solid #26303a; border-radius: 8px; background: #11161c; font: 13px/1.6 "Cascadia Mono", Consolas, monospace; }
              #tinyshell-reader .tinyshell-reader-body code { color: #b7f7ec; font-family: "Cascadia Mono", Consolas, monospace; }
              #tinyshell-reader .tinyshell-reader-body li { margin-bottom: .45em; }
              @media (max-width: 640px) {
                #tinyshell-reader { padding: 38px 20px 70px; font-size: 17px; }
                #tinyshell-reader h1 { font-size: 27px; }
              }
            `;
            document.head.appendChild(style);

            var main = document.createElement("main");
            main.id = "tinyshell-reader";
            var header = document.createElement("header");
            var h1 = document.createElement("h1");
            h1.textContent = article.title || document.title || "未命名页面";
            header.appendChild(h1);
            if (article.byline) {
              var byline = document.createElement("div");
              byline.className = "tinyshell-byline";
              byline.textContent = article.byline;
              header.appendChild(byline);
            }
            main.appendChild(header);

            var body = document.createElement("div");
            body.className = "tinyshell-reader-body";
            body.innerHTML = article.content;
            main.appendChild(body);

            document.body.innerHTML = "";
            document.body.appendChild(main);
            document.body.setAttribute("data-tinyshell-reader", "on");
            window.__tinyReaderOn = true;
            window.scrollTo(0, 0);

            return {
              ok: true,
              on: true,
              title: article.title || document.title || "",
              chars: (article.textContent || "").length
            };
          } catch (e) {
            return { ok: false, error: String((e && e.message) || e) };
          }
        })()
        """;

    private static bool? ArgBool(JArray? args, int index) =>
        args != null && args.Count > index && args[index].Type == JTokenType.Boolean
            ? args[index].Value<bool>()
            : null;

    private static JObject? ArgObject(JArray? args, int index) =>
        args != null && args.Count > index && args[index] is JObject obj
            ? obj
            : null;

    private void ShowUrlPrompt()
    {
        using var dialog = new UrlPrompt();
        if (dialog.ShowDialog(this) != DialogResult.OK) return;
        OpenUrlTab(dialog.Url, null, "default");
    }

    // ───────────────────────── 网页资源 ─────────────────────────

    private static string LoadBridgeScript()
    {
        var assembly = typeof(ShellWindow).Assembly;
        using var stream = assembly.GetManifestResourceStream(BridgeResourceName);
        if (stream == null) return "window.tiny=window.tiny||{};";

        using var reader = new StreamReader(stream);
        return reader.ReadToEnd();
    }

    private static string ErrorPage(string title, string detail)
    {
        var titleSafe = System.Security.SecurityElement.Escape(title) ?? "";
        var detailSafe = System.Security.SecurityElement.Escape(detail) ?? "";
        return """
            <!doctype html><html lang="zh-CN"><head><meta charset="utf-8">
            <style>
              body { margin:0; height:100vh; display:grid; place-items:center; background:#0f1115;
                     color:#e9edf5; font:14px/1.7 "Microsoft YaHei UI",sans-serif; }
              .box { max-width:560px; padding:28px 32px; border:1px solid #2a303a; border-radius:14px;
                      background:#161a20; box-shadow:0 18px 40px rgba(0,0,0,.45); }
              h1 { font-size:17px; margin:0 0 10px; }
              p { color:#9aa4b5; margin:0; word-break:break-all; }
            </style></head><body><div class="box"><h1>__TITLE__</h1>
            <p>__DETAIL__</p></div></body></html>
            """
            .Replace("__TITLE__", titleSafe)
            .Replace("__DETAIL__", detailSafe);
    }

    // ───────────────────────── 窗口状态 ─────────────────────────

    private sealed record WindowBounds(int X, int Y, int W, int H, bool Maximized);

    private void SaveTabsState()
    {
        if (!_config.RememberTabs) return;
        try
        {
            var tabs = new List<SavedTab>();
            var activeIndex = -1;
            foreach (var tab in _tabs)
            {
                if (tab.Kind == TabKind.Home) continue;
                if (ReferenceEquals(tab, _active)) activeIndex = tabs.Count;

                string? url = null;
                if (tab.Kind == TabKind.Online)
                {
                    try
                    {
                        var source = tab.View?.CoreWebView2?.Source ?? "";
                        if (source.Length > 0 &&
                            (source.StartsWith("http://", StringComparison.OrdinalIgnoreCase) ||
                             source.StartsWith("https://", StringComparison.OrdinalIgnoreCase)))
                        {
                            url = source;
                        }
                    }
                    catch { }
                }

                tabs.Add(new SavedTab(tab.Kind.ToString(), tab.Tool?.Id, url, tab.Title));
            }

            var state = new SavedTabs(1, tabs, activeIndex);
            Directory.CreateDirectory(Path.GetDirectoryName(_tabsStatePath)!);
            File.WriteAllText(_tabsStatePath,
                JsonConvert.SerializeObject(state, AppConfig.JsonSettings));
        }
        catch (Exception ex)
        {
            Log.Write("save tabs failed: " + ex.Message);
        }
    }

    private void LoadWindowState()
    {
        try
        {
            if (!File.Exists(_statePath)) return;
            var state = JsonConvert.DeserializeObject<WindowBounds>(File.ReadAllText(_statePath), AppConfig.JsonSettings);
            if (state is not { W: > 0, H: > 0 }) return;

            var width = Math.Max(state.W, MinimumSize.Width);
            var height = Math.Max(state.H, MinimumSize.Height);
            var bounds = new Rectangle(state.X, state.Y, width, height);
            if (!IsVisibleOnAnyScreen(bounds))
            {
                Log.Write("saved window off-screen, falling back to center");
                return;
            }

            StartPosition = FormStartPosition.Manual;
            Bounds = bounds;
            if (state.Maximized && _config.Resizable) WindowState = FormWindowState.Maximized;
        }
        catch (Exception ex)
        {
            Log.Write("restore window failed: " + ex.Message);
        }
    }

    private static bool IsVisibleOnAnyScreen(Rectangle bounds)
    {
        foreach (var screen in Screen.AllScreens)
        {
            var overlap = Rectangle.Intersect(screen.WorkingArea, bounds);
            if (overlap.Width >= 80 && overlap.Height >= 40) return true;
        }
        return false;
    }

    private void SaveWindowState()
    {
        if (!_config.RememberWindow) return;
        try
        {
            var bounds = WindowState == FormWindowState.Normal ? Bounds : RestoreBounds;
            if (bounds.Width <= 0 || bounds.Height <= 0) return;

            var state = new WindowBounds(
                bounds.X, bounds.Y, bounds.Width, bounds.Height,
                WindowState == FormWindowState.Maximized);

            Directory.CreateDirectory(Path.GetDirectoryName(_statePath)!);
            File.WriteAllText(_statePath, JsonConvert.SerializeObject(state, AppConfig.JsonSettings));
        }
        catch (Exception ex)
        {
            Log.Write("save window failed: " + ex.Message);
        }
    }

    // ───────────────────────── 托盘 ─────────────────────────

    private void BuildTray()
    {
        if (!_config.Tray) return;

        _tray = new NotifyIcon
        {
            Icon = Icon ?? SystemIcons.Application,
            Text = _config.DisplayTitle,
            Visible = true
        };

        var menu = new ContextMenuStrip();

        _trayToggleItem = new ToolStripMenuItem("隐藏窗口", null, (_, _) => ToggleVisibility());
        menu.Items.Add(new ToolStripMenuItem("首页", null, (_, _) => ShowHome()));
        menu.Items.Add(_trayToggleItem);
        menu.Items.Add(new ToolStripSeparator());

        _trayStartupItem = new ToolStripMenuItem("开机启动")
        {
            Checked = Startup.IsEnabled(_appId)
        };
        _trayStartupItem.Click += (_, _) => ToggleStartup();
        menu.Items.Add(_trayStartupItem);

        menu.Items.Add(new ToolStripMenuItem("新建网页标签", null, (_, _) => ShowUrlPrompt()));
        menu.Items.Add(new ToolStripMenuItem("重新加载工具列表", null, (_, _) => ReloadTools()));
        menu.Items.Add(new ToolStripMenuItem("编辑工具列表", null, (_, _) => EditToolsFile()));
        menu.Items.Add(new ToolStripMenuItem("检查更新", null, (_, _) => _ = CheckForUpdatesAsync(true)));
        menu.Items.Add(new ToolStripMenuItem("打开程序目录", null,
            (_, _) => OpenFolder(ShellPaths.ExeDir)));
        menu.Items.Add(new ToolStripMenuItem("打开网页目录", null,
            (_, _) => OpenFolder(_webRoot)));

        if (_options.Dev || _config.DevTools)
        {
            menu.Items.Add(new ToolStripMenuItem("开发者工具", null, (_, _) =>
                _active?.View?.CoreWebView2?.OpenDevToolsWindow()));
        }

        menu.Items.Add(new ToolStripSeparator());
        menu.Items.Add(new ToolStripMenuItem("关于", null, (_, _) => ShowAbout()));
        menu.Items.Add(new ToolStripMenuItem("退出", null, (_, _) =>
        {
            _reallyExit = true;
            Close();
        }));

        _tray.ContextMenuStrip = menu;
        _tray.DoubleClick += (_, _) => ToggleVisibility();
        UpdateTrayToggleText();
        Log.Write($"tray created: visible={_tray.Visible}");
    }

    private void ShowHome()
    {
        ShowFromHidden();
        var home = _tabs.FirstOrDefault(t => t.Kind == TabKind.Home);
        if (home != null) SelectTab(home);
    }

    private ToolCatalog LoadToolsFromStore()
    {
        var path = !string.IsNullOrWhiteSpace(_options.ToolsPath)
            ? _options.ToolsPath
            : (File.Exists(_userToolsPath) ? _userToolsPath : null);
        return ToolCatalog.Load(path);
    }

    private JObject SaveTool(JObject input)
    {
        var name = ToolText(input, "name");
        if (name.Length == 0) throw new InvalidOperationException("卡片名称不能为空");
        if (name.Length > 40) throw new InvalidOperationException("卡片名称不能超过 40 个字符");

        var kind = ToolText(input, "kind").ToLowerInvariant();
        if (kind != "online" && kind != "local")
            throw new InvalidOperationException("卡片类型必须是在线网站或本地页面");

        var location = ToolText(input, "location");
        if (location.Length == 0) throw new InvalidOperationException("链接或本地路径不能为空");

        var id = ToolText(input, "id");
        var candidate = _catalog.Clone();
        ToolDefinition tool;
        var created = string.IsNullOrWhiteSpace(id);

        if (created)
        {
            id = NewToolId(name, candidate);
            tool = new ToolDefinition
            {
                Id = id,
                Name = name,
                Partition = id
            };
            candidate.Tools.Add(tool);
        }
        else
        {
            tool = candidate.Tools.FirstOrDefault(t =>
                string.Equals(t.Id, id, StringComparison.OrdinalIgnoreCase))
                ?? throw new InvalidOperationException("要编辑的卡片不存在，可能已被删除");
        }

        var oldUrl = tool.Url;
        var oldPath = tool.Path;

        tool.Name = name;
        tool.Description = ToolText(input, "description");
        if (tool.Description.Length > 160)
            throw new InvalidOperationException("说明不能超过 160 个字符");

        var icon = ToolText(input, "icon");
        tool.Icon = icon.Length == 0 ? null : icon;

        var color = ToolText(input, "color");
        if (color.Length > 0 && !Regex.IsMatch(color, "^#[0-9A-Fa-f]{6}$"))
            throw new InvalidOperationException("颜色必须是 #RRGGBB 格式");
        tool.Color = color.Length == 0 ? null : color;

        if (kind == "online")
        {
            if (!Uri.TryCreate(location, UriKind.Absolute, out var uri)
                || (uri.Scheme != Uri.UriSchemeHttp && uri.Scheme != Uri.UriSchemeHttps))
                throw new InvalidOperationException("在线网站必须填 http:// 或 https:// 地址");
            tool.Url = uri.AbsoluteUri;
            tool.Path = null;
        }
        else
        {
            var localPath = location.Replace('\\', '/').TrimStart('/');
            if (Path.IsPathRooted(location) || localPath.IndexOf("..", StringComparison.Ordinal) >= 0)
                throw new InvalidOperationException("本地页面必须使用网页目录内的相对路径");
            var fullPath = Path.Combine(_webRoot, localPath);
            if (!File.Exists(fullPath))
                throw new InvalidOperationException("本地页面不存在：" + localPath);
            tool.Path = localPath;
            tool.Url = null;
        }

        if (string.IsNullOrWhiteSpace(tool.Partition)) tool.Partition = tool.Id;
        CanonicalizeIcons(candidate);
        candidate.Validate();

        var savedCheck = candidate.Tools.FirstOrDefault(t =>
            string.Equals(t.Id, tool.Id, StringComparison.OrdinalIgnoreCase));
        if (savedCheck == null)
            throw new InvalidOperationException("卡片校验失败，请检查地址或名称");

        candidate.Save(_toolsSavePath);
        _catalog = ToolCatalog.Load(_toolsSavePath);
        var saved = _catalog.Tools.First(t =>
            string.Equals(t.Id, savedCheck.Id, StringComparison.OrdinalIgnoreCase));

        SyncTabsAfterEdit(saved, oldUrl, oldPath, created);
        Log.Write($"tool saved: {saved.Id} / {saved.Name} / {saved.Kind}");
        return new JObject
        {
            ["created"] = created,
            ["id"] = saved.Id,
            ["tools"] = _catalog.ToClientArray(IconDataUri)
        };
    }

    private JObject SetPinned(string toolId, bool pinned)
    {
        var candidate = _catalog.Clone();
        var tool = candidate.Tools.FirstOrDefault(t =>
            string.Equals(t.Id, toolId, StringComparison.OrdinalIgnoreCase));
        if (tool == null) throw new InvalidOperationException("要置顶的卡片不存在");

        tool.Pinned = pinned;
        candidate.Save(_toolsSavePath);
        _catalog = ToolCatalog.Load(_toolsSavePath);
        Log.Write($"tool pinned: {tool.Id} = {pinned}");
        return new JObject { ["tools"] = _catalog.ToClientArray(IconDataUri) };
    }

    private JObject ReorderTools(string[] ids)
    {
        if (ids.Length == 0) throw new InvalidOperationException("reorderTools 需要卡片 id 列表");

        var candidate = _catalog.Clone();
        var byId = candidate.Tools.ToDictionary(t => t.Id, StringComparer.OrdinalIgnoreCase);
        var ordered = candidate.Tools.ToList();
        var slots = Enumerable.Range(0, ordered.Count)
            .Where(i => ids.Any(id => string.Equals(id, ordered[i].Id, StringComparison.OrdinalIgnoreCase)))
            .ToList();

        var slot = 0;
        var seen = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        foreach (var id in ids)
        {
            if (!seen.Add(id)) continue;
            if (slot >= slots.Count) break;
            var tool = byId.TryGetValue(id, out var found) ? found : null;
            if (tool == null) continue;
            ordered[slots[slot]] = tool;
            slot++;
        }

        candidate.Tools = ordered;
        candidate.Save(_toolsSavePath);
        _catalog = ToolCatalog.Load(_toolsSavePath);
        Log.Write($"tools reordered: {ids.Length} ids");
        return new JObject { ["tools"] = _catalog.ToClientArray(IconDataUri) };
    }

    private JObject DeleteTool(string toolId)
    {
        var candidate = _catalog.Clone();
        var tool = candidate.Tools.FirstOrDefault(t =>
            string.Equals(t.Id, toolId, StringComparison.OrdinalIgnoreCase));
        if (tool == null) throw new InvalidOperationException("要删除的卡片不存在");
        candidate.Tools.Remove(tool);
        candidate.Save(_toolsSavePath);

        _catalog = ToolCatalog.Load(_toolsSavePath);
        CloseToolTabs(new[] { tool.Id });
        Log.Write($"tool deleted: {tool.Id}");
        return new JObject { ["tools"] = _catalog.ToClientArray(IconDataUri) };
    }

    private JObject ResetTools()
    {
        if (!_canResetTools)
            throw new InvalidOperationException("当前使用 --tools 指定的外部工具列表，不能在这里恢复默认");

        if (File.Exists(_userToolsPath)) File.Delete(_userToolsPath);
        _catalog = ToolCatalog.Load(null);
        CloseAllToolTabs();
        Log.Write("tools reset to built-in list");
        return new JObject { ["tools"] = _catalog.ToClientArray(IconDataUri) };
    }

    private void RefreshHomeAfterSync()
    {
        // 不在同步回复前刷新首页，否则页面会先被销毁，调用方收不到结果。
        CloseAllToolTabs();
        UpdateWindowTitle();
    }

    private JObject ExportSingleExe(ToolDefinition tool)
    {
        if (string.IsNullOrWhiteSpace(tool.Url) && string.IsNullOrWhiteSpace(tool.Path))
            throw new InvalidOperationException("这张卡片没有可导出的网址或本地页面");

        var answer = MessageBox.Show(this,
            $"将把「{tool.Name}」打包成一个单页 Windows 程序。\n\n" +
            "· 生成的是未签名 exe，首次运行可能出现 SmartScreen 提示\n" +
            "· 请只导出你有权打包的网页\n" +
            "· 本地页面按所在目录整包导出，CSS/JS/图片要放在同一目录\n" +
            "· 目标电脑需要 WebView2 运行时（Windows 10/11 通常已有）\n\n继续吗？",
            "导出单页 EXE", MessageBoxButtons.YesNo, MessageBoxIcon.Information);
        if (answer != DialogResult.Yes)
            return new JObject { ["canceled"] = true };

        using var dialog = new SaveFileDialog
        {
            Title = "导出单页 EXE",
            Filter = "Windows 可执行文件 (*.exe)|*.exe",
            DefaultExt = "exe",
            AddExtension = true,
            OverwritePrompt = true,
            FileName = SafeFileName(tool.Name) + ".exe",
            InitialDirectory = Environment.GetFolderPath(Environment.SpecialFolder.DesktopDirectory)
        };
        if (dialog.ShowDialog(this) != DialogResult.OK)
            return new JObject { ["canceled"] = true };

        SinglePagePayload payload;
        if (tool.IsOnline)
        {
            payload = new SinglePagePayload
            {
                Url = tool.Url!,
                Title = tool.Name,
                Width = 1100,
                Height = 800
            };
        }
        else
        {
            var entryPath = Path.GetFullPath(Path.Combine(_webRoot, tool.Path!));
            var root = Path.GetFullPath(_webRoot);
            if (!entryPath.StartsWith(root + Path.DirectorySeparatorChar, StringComparison.OrdinalIgnoreCase))
                throw new InvalidOperationException("本地页面不在网页目录内，不能导出");
            if (!File.Exists(entryPath))
                throw new InvalidOperationException("本地页面文件不存在：" + entryPath);

            var folder = Path.GetDirectoryName(entryPath)!;
            payload = new SinglePagePayload
            {
                Url = "",
                Entry = Path.GetFileName(entryPath),
                Bundle = SinglePageStore.BuildBundle(folder),
                Title = tool.Name,
                Width = 1100,
                Height = 800
            };
        }

        var hash = SinglePageStore.Build(payload, dialog.FileName);
        return new JObject
        {
            ["canceled"] = false,
            ["path"] = dialog.FileName,
            ["sha256"] = hash
        };
    }

    private static string SafeFileName(string value)
    {
        var clean = Regex.Replace(value ?? "", "[\\\\/:*?\"<>|]", "_").Trim().TrimEnd('.');
        if (clean.Length == 0) clean = "单页";
        return clean.Length > 60 ? clean.Substring(0, 60).Trim() : clean;
    }

    private static string ToolText(JObject input, string key)
    {
        var token = input[key];
        return token != null && token.Type == JTokenType.String
            ? token.ToString().Trim()
            : "";
    }

    private static string NewToolId(string name, ToolCatalog catalog)
    {
        var baseId = Regex.Replace(name, "[^A-Za-z0-9_-]", "");
        if (baseId.Length == 0) baseId = "tool";
        if (baseId.Length > 40) baseId = baseId.Substring(0, 40);
        var id = baseId;
        var suffix = 2;
        while (catalog.Tools.Any(t => string.Equals(t.Id, id, StringComparison.OrdinalIgnoreCase)))
        {
            id = baseId + suffix;
            suffix++;
        }
        return id;
    }

    private void CanonicalizeIcons(ToolCatalog catalog)
    {
        foreach (var tool in catalog.Tools)
        {
            if (string.IsNullOrWhiteSpace(tool.Icon)
                || tool.Icon!.StartsWith("http", StringComparison.OrdinalIgnoreCase)
                || Path.IsPathRooted(tool.Icon!)) continue;

            var path = ResolveIconPath(tool, _catalog);
            if (path != null) tool.Icon = path;
        }
    }

    private void SyncTabsAfterEdit(
        ToolDefinition updated, string? oldUrl, string? oldPath, bool created)
    {
        foreach (var tab in _tabs.ToList())
        {
            if (tab.Tool == null || !string.Equals(tab.Tool.Id, updated.Id, StringComparison.OrdinalIgnoreCase))
                continue;

            if (oldUrl != updated.Url || oldPath != updated.Path)
            {
                CloseTab(tab);
                continue;
            }

            tab.Tool = updated;
            if (!tab.TitleCustom) tab.Title = updated.Name;
            tab.Accent = ParseColor(updated.Color ?? ToolCatalog.ColorFor(updated.Name));
            tab.Icon = LoadToolIcon(updated);
        }

        if (!created) RefreshTabBar();
        UpdateWindowTitle();
    }

    private void CloseToolTabs(IEnumerable<string> ids)
    {
        var set = new HashSet<string>(ids, StringComparer.OrdinalIgnoreCase);
        foreach (var tab in _tabs.ToList())
        {
            if (tab.Tool != null && set.Contains(tab.Tool.Id)) CloseTab(tab);
        }
        UpdateWindowTitle();
    }

    private void CloseAllToolTabs()
    {
        foreach (var tab in _tabs.ToList())
        {
            if (tab.Kind != TabKind.Home) CloseTab(tab);
        }
        UpdateWindowTitle();
    }

    private void ReloadTools()
    {
        try
        {
            _catalog = LoadToolsFromStore();
            var home = _tabs.FirstOrDefault(t => t.Kind == TabKind.Home);
            home?.View?.CoreWebView2?.Reload();
            _tray?.ShowBalloonTip(2500, _config.DisplayTitle,
                $"工具列表已重新加载，共 {_catalog.Tools.Count} 个。", ToolTipIcon.Info);
        }
        catch (Exception ex)
        {
            Log.Write("reload tools failed: " + ex);
            MessageBox.Show(this, "工具列表加载失败：\n" + ex.Message,
                _config.DisplayTitle, MessageBoxButtons.OK, MessageBoxIcon.Warning);
        }
    }

    private void EditToolsFile()
    {
        var path = _toolsSavePath;
        try
        {
            if (!File.Exists(path)) _catalog.Save(path);
            Process.Start(new ProcessStartInfo("notepad.exe", $"\"{path}\"") { UseShellExecute = true });
        }
        catch (Exception ex)
        {
            Log.Write("edit tools failed: " + ex.Message);
            OpenFolder(Path.GetDirectoryName(path)!);
        }
    }

    private void UpdateTrayToggleText()
    {
        if (_trayToggleItem == null) return;
        _trayToggleItem.Text = Visible ? "隐藏窗口" : "显示窗口";
    }

    private void ToggleStartup()
    {
        if (Startup.IsEnabled(_appId))
        {
            Startup.Disable(_appId);
        }
        else
        {
            Startup.Enable(_appId, StartupCommand());
        }

        if (_trayStartupItem != null)
        {
            _trayStartupItem.Checked = Startup.IsEnabled(_appId);
        }
    }

    private static void OpenFolder(string path)
    {
        try
        {
            Process.Start(new ProcessStartInfo("explorer.exe", $"\"{path}\"") { UseShellExecute = true });
        }
        catch (Exception ex)
        {
            Log.Write("open folder failed: " + ex.Message);
        }
    }

    private void ShowAbout()
    {
        var updateSources = _config.ResolveUpdateUrls();
        var updateText = updateSources.Count == 0
            ? "未配置"
            : (_config.AutoUpdate ? "自动下载" : "手动下载") + "，" + updateSources.Count + " 个源";
        var message =
            $"{_config.DisplayTitle}\n\n" +
            $"版本：{Program.VersionText()}\n" +
            $"工具数量：{_catalog.Tools.Count}\n" +
            $"工具列表：{_catalog.SourcePath}\n" +
            $"更新检查：{updateText}\n" +
            $"网页目录：{_webRoot}\n" +
            $"数据目录：{_dataDir}\n" +
            $"日志文件：{Log.FilePath}\n\n" +
            "小壳工作台 TinyShell · MIT License";
        MessageBox.Show(this, message, "关于", MessageBoxButtons.OK, MessageBoxIcon.Information);
    }

    // ───────────────────────── 标题栏与热键 ─────────────────────────

    private void ApplyTitleBarTheme()
    {
        try
        {
            var color = BackColor;
            var luminance = 0.299 * color.R + 0.587 * color.G + 0.114 * color.B;
            var dark = luminance < 128 ? 1 : 0;

            if (DwmSetWindowAttribute(Handle, DwmwaUseImmersiveDarkMode, ref dark, sizeof(int)) != 0)
            {
                DwmSetWindowAttribute(Handle, DwmwaUseImmersiveDarkModeLegacy, ref dark, sizeof(int));
            }
        }
        catch (Exception ex)
        {
            Log.Write("titlebar theme failed: " + ex.Message);
        }
    }

    protected override void OnHandleCreated(EventArgs e)
    {
        base.OnHandleCreated(e);
        ApplyTitleBarTheme();
        if (_hotkey != null) return;

        _hotkey = Hotkey.TryParse(_config.Hotkey);
        if (_hotkey == null) return;

        if (!_hotkey.Register(Handle))
        {
            _tray?.ShowBalloonTip(3000, _config.DisplayTitle,
                $"热键 {_hotkey.Text} 被其他程序占用，已跳过。", ToolTipIcon.Warning);
            _hotkey = null;
        }
        else
        {
            Log.Write("hotkey registered: " + _hotkey.Text);
        }
    }

    protected override void WndProc(ref Message m)
    {
        if (m.Msg == WmHotkey && m.WParam.ToInt32() == Hotkey.Id)
        {
            ToggleVisibility();
            return;
        }
        base.WndProc(ref m);
    }

    private void ToggleVisibility()
    {
        if (Visible && WindowState != FormWindowState.Minimized)
        {
            Hide();
        }
        else
        {
            ShowFromHidden();
        }
    }

    private void ShowFromHidden()
    {
        if (!Visible) Show();
        if (WindowState == FormWindowState.Minimized) WindowState = FormWindowState.Normal;

        var topMost = TopMost;
        TopMost = true;
        TopMost = topMost;

        Activate();
        SetForegroundWindow(Handle);
    }

    private void OnShowRequested()
    {
        try
        {
            if (IsHandleCreated) BeginInvoke(ShowFromHidden);
        }
        catch (Exception ex)
        {
            Log.Write("ipc show failed: " + ex.Message);
        }
    }

    private void OnOpenRequested(string toolId)
    {
        try
        {
            if (!_started || !IsHandleCreated)
            {
                _pendingOpenId = toolId;
                Log.Write("ipc open queued: " + toolId);
                return;
            }

            BeginInvoke(new Action(() =>
            {
                ShowFromHidden();
                var tool = _catalog.Tools.FirstOrDefault(t =>
                    string.Equals(t.Id, toolId, StringComparison.OrdinalIgnoreCase));
                if (tool == null)
                {
                    Log.Write("ipc open: 找不到工具 " + toolId);
                    return;
                }
                OpenTool(tool);
                Log.Write("ipc open: " + toolId);
            }));
        }
        catch (Exception ex)
        {
            Log.Write("ipc open failed: " + ex.Message);
        }
    }

    private string BuildShortcutArguments(ToolDefinition tool)
    {
        var parts = new List<string>();

        void AddPath(string flag, string? value)
        {
            if (string.IsNullOrWhiteSpace(value)) return;
            parts.Add(flag);
            parts.Add(ShortcutService.Quote(Path.GetFullPath(value!)));
        }

        AddPath("--app", _options.AppDir);
        AddPath("--config", _options.ConfigPath);
        AddPath("--tools", _options.ToolsPath);
        parts.Add("--open");
        parts.Add(tool.Id);
        return string.Join(" ", parts);
    }

    // ───────────────────────── 关闭 ─────────────────────────

    private void OnFormClosing(object? sender, FormClosingEventArgs e)
    {
        var forced = e.CloseReason is CloseReason.WindowsShutDown
            or CloseReason.TaskManagerClosing
            or CloseReason.ApplicationExitCall;

        Log.Write($"closing: reason={e.CloseReason} reallyExit={_reallyExit} forced={forced} " +
                  $"hideOnClose={_config.HideOnClose} trayVisible={_tray?.Visible}");

        SaveTabsState();

        if (!_reallyExit && !forced && _config.HideOnClose && _tray is { Visible: true })
        {
            e.Cancel = true;
            SaveWindowState();
            Hide();

            if (!_trayHintShown)
            {
                _trayHintShown = true;
                _tray.ShowBalloonTip(3000, _config.DisplayTitle,
                    "已缩到托盘，双击托盘图标或按热键可以再打开。", ToolTipIcon.Info);
            }
            return;
        }

        SaveWindowState();
    }

    private void Cleanup()
    {
        try
        {
            if (_hotkey != null) _hotkey.Unregister(Handle);
        }
        catch { }

        _watcher?.Dispose();
        _reloadTimer?.Dispose();
        _lab.Dispose();

        foreach (var tab in _tabs)
        {
            try
            {
                tab.View?.Dispose();
            }
            catch { }
        }

        if (_tray != null)
        {
            _tray.Visible = false;
            _tray.Dispose();
        }

        Log.Write("shell window closed");
    }

    // ───────────────────────── 热重载 ─────────────────────────

    private void StartHotReload()
    {
        if (!Directory.Exists(_webRoot)) return;

        _reloadTimer = new System.Windows.Forms.Timer { Interval = 300 };
        _reloadTimer.Tick += (_, _) =>
        {
            _reloadTimer!.Stop();
            ReloadLocalViews();
            Log.Write("hot reload");
        };

        _watcher = new FileSystemWatcher(_webRoot)
        {
            IncludeSubdirectories = true,
            NotifyFilter = NotifyFilters.LastWrite | NotifyFilters.FileName | NotifyFilters.DirectoryName,
            EnableRaisingEvents = true
        };
        _watcher.Changed += (_, _) => RequestReload();
        _watcher.Created += (_, _) => RequestReload();
        _watcher.Deleted += (_, _) => RequestReload();
        _watcher.Renamed += (_, _) => RequestReload();

        Log.Write("hot reload watching: " + _webRoot);
    }

    private void RequestReload()
    {
        try
        {
            if (!IsHandleCreated) return;
            BeginInvoke(ScheduleReload);
        }
        catch
        {
            // 窗口正在销毁
        }
    }

    private void ScheduleReload()
    {
        if (_reloadTimer == null) return;
        _reloadTimer.Stop();
        _reloadTimer.Start();
    }

    private void ReloadLocalViews()
    {
        foreach (var tab in _tabs)
        {
            if (tab.Kind == TabKind.Online) continue;
            try
            {
                tab.View?.CoreWebView2?.Reload();
            }
            catch { }
        }
    }

    // ───────────────────────── 更新 ─────────────────────────

    private async Task CheckForUpdatesAsync(bool manual)
    {
        if (_updateBusy)
        {
            if (manual) MessageBox.Show(this, "正在检查或下载更新，请稍候。",
                _config.DisplayTitle, MessageBoxButtons.OK, MessageBoxIcon.Information);
            return;
        }

        if (_options.Dev)
        {
            if (manual) MessageBox.Show(this, "开发模式已跳过更新检查。",
                _config.DisplayTitle, MessageBoxButtons.OK, MessageBoxIcon.Information);
            return;
        }

        var updateSources = _config.ResolveUpdateUrls();
        if (updateSources.Count == 0)
        {
            if (manual) MessageBox.Show(this,
                "还没有配置更新地址。\n\n在 app.json 里填写 updateUrl，或用 updateUrls 配多个候选地址后再试。",
                _config.DisplayTitle, MessageBoxButtons.OK, MessageBoxIcon.Information);
            return;
        }

        _updateBusy = true;
        try
        {
            var result = await UpdateChecker.CheckAsync(updateSources, Program.VersionText());
            var info = result.Info;
            if (info == null || !UpdateChecker.IsNewer(info.Version, Program.VersionText()))
            {
                Log.Write("update check: latest is " + Program.VersionText() +
                          (result.SourceUrl == null ? "" : " via " + result.SourceUrl));
                if (manual) MessageBox.Show(this,
                    $"当前已是最新版本 v{Program.VersionText()}。",
                    _config.DisplayTitle, MessageBoxButtons.OK, MessageBoxIcon.Information);
                return;
            }

            Log.Write("update available: " + info.Version + " via " + result.SourceUrl);
            var notes = string.IsNullOrWhiteSpace(info.Notes) ? "" : $"\n\n{info.Notes}";

            if (!_config.AutoUpdate)
            {
                var open = MessageBox.Show(this,
                    $"发现新版本 v{info.Version}（当前 v{Program.VersionText()}）。{notes}\n\n现在打开下载页吗？",
                    _config.DisplayTitle, MessageBoxButtons.YesNo, MessageBoxIcon.Information);
                if (open == DialogResult.Yes) Shell.OpenExternal(info.Url);
                return;
            }

            if (string.IsNullOrWhiteSpace(info.Sha256))
            {
                if (manual) MessageBox.Show(this,
                    $"发现新版本 v{info.Version}，但清单没有 sha256 校验值，已停止自动安装。\n\n可以手动打开下载页。",
                    _config.DisplayTitle, MessageBoxButtons.OK, MessageBoxIcon.Warning);
                var open = MessageBox.Show(this, "现在打开下载页吗？",
                    _config.DisplayTitle, MessageBoxButtons.YesNo, MessageBoxIcon.Question);
                if (open == DialogResult.Yes) Shell.OpenExternal(info.Url);
                return;
            }

            if (!UpdateService.CanWriteExeDir())
            {
                MessageBox.Show(this,
                    $"发现新版本 v{info.Version}，但程序目录不可写，无法自动替换。\n\n请把 exe 放到用户目录，或手动下载新版。",
                    _config.DisplayTitle, MessageBoxButtons.OK, MessageBoxIcon.Warning);
                var open = MessageBox.Show(this, "现在打开下载页吗？",
                    _config.DisplayTitle, MessageBoxButtons.YesNo, MessageBoxIcon.Question);
                if (open == DialogResult.Yes) Shell.OpenExternal(info.Url);
                return;
            }

            UpdateProgressForm? progressForm = null;
            if (manual)
            {
                progressForm = new UpdateProgressForm(info.Version);
                progressForm.Show(this);
            }

            string downloaded;
            try
            {
                var progress = progressForm == null
                    ? null
                    : new Progress<UpdateService.DownloadProgress>(progressForm.Report);
                downloaded = await UpdateService.DownloadAsync(info, _dataDir, progress);
            }
            finally
            {
                if (progressForm != null)
                {
                    progressForm.Close();
                    progressForm.Dispose();
                }
            }

            var restart = MessageBox.Show(this,
                $"新版本 v{info.Version} 已下载并通过 SHA-256 校验。{notes}\n\n" +
                "现在重启并安装吗？当前标签会关闭，网页里未保存的内容请先保存。",
                "安装更新", MessageBoxButtons.YesNo, MessageBoxIcon.Question);

            if (restart == DialogResult.Yes)
            {
                UpdateService.ApplyAndRestart(downloaded, RelaunchArguments(), _dataDir);
                _reallyExit = true;
                Close();
            }
            else
            {
                Log.Write("update downloaded but restart declined: " + downloaded);
                MessageBox.Show(this,
                    "更新已下载，下次启动时会再次检查。你也可以从托盘菜单手动检查更新。",
                    _config.DisplayTitle, MessageBoxButtons.OK, MessageBoxIcon.Information);
            }
        }
        catch (Exception ex)
        {
            Log.Write("update failed: " + ex);
            var message = ex switch
            {
                UpdateChecker.UpdateCheckException updateError =>
                    manual ? updateError.Message : updateError.ShortMessage,
                UpdateService.UpdateDownloadException downloadError =>
                    manual ? downloadError.Message : downloadError.ShortMessage,
                _ => "更新失败：" + ex.Message
            };

            if (manual)
            {
                MessageBox.Show(this, message,
                    _config.DisplayTitle, MessageBoxButtons.OK, MessageBoxIcon.Warning);
            }
            else
            {
                _tray?.ShowBalloonTip(2500, _config.DisplayTitle,
                    "更新失败：" + message, ToolTipIcon.Warning);
            }
        }
        finally
        {
            _updateBusy = false;
        }
    }

    private string[] RelaunchArguments()
    {
        var parts = new List<string>();
        void AddPath(string flag, string? value)
        {
            if (string.IsNullOrWhiteSpace(value)) return;
            parts.Add(flag);
            parts.Add(Path.GetFullPath(value!));
        }

        AddPath("--app", _options.AppDir);
        AddPath("--config", _options.ConfigPath);
        AddPath("--tools", _options.ToolsPath);
        return parts.ToArray();
    }

    private string StartupCommand()
    {
        var exe = $"\"{Application.ExecutablePath}\"";
        return string.IsNullOrWhiteSpace(_options.ConfigPath)
            ? exe
            : $"{exe} --config \"{Path.GetFullPath(_options.ConfigPath!)}\"";
    }

    protected override void OnLayout(LayoutEventArgs levent)
    {
        base.OnLayout(levent);
        if (_tabBar == null || _host == null) return;

        var barHeight = _tabBar.Height;
        _tabBar.Bounds = new Rectangle(0, 0, ClientSize.Width, barHeight);
        _host.Bounds = new Rectangle(0, barHeight, ClientSize.Width,
            Math.Max(0, ClientSize.Height - barHeight));
    }

    private Icon LoadWindowIcon()
    {
        try
        {
            if (!string.IsNullOrWhiteSpace(_config.Icon))
            {
                var path = Path.IsPathRooted(_config.Icon)
                    ? _config.Icon!
                    : Path.Combine(ShellPaths.ExeDir, _config.Icon!);
                if (File.Exists(path)) return new Icon(path);
                Log.Write("icon missing: " + path);
            }

            var exeIcon = Icon.ExtractAssociatedIcon(Application.ExecutablePath);
            if (exeIcon != null) return exeIcon;
        }
        catch (Exception ex)
        {
            Log.Write("icon load failed: " + ex.Message);
        }

        return SystemIcons.Application;
    }
}

