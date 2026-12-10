using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Drawing;
using System.Globalization;
using System.Drawing.Imaging;
using System.IO;
using System.Linq;
using System.Net;
using System.Net.Http;
using System.Runtime.InteropServices;
using System.Text;
using System.Text.RegularExpressions;
using System.Threading;
using System.Threading.Tasks;
using System.Windows.Forms;
using Microsoft.Web.WebView2.Core;
using Microsoft.Web.WebView2.WinForms;
using Newtonsoft.Json;
using Newtonsoft.Json.Linq;
using ZXing;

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

    private sealed record SavedTab(string Kind, string? ToolId, string? Url, string Title, string? Profile = null);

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
        public string? PendingFile;
        public int Unread;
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
    private readonly IntroStore _introStore;
    private readonly WorkspaceStore _workspaces;
    private readonly ToolPackageService _packages;
    private readonly DiscoveryCatalog _discovery;
    private readonly UiSettingsStore _uiStore;
    private UiSettings _ui;
    private readonly Panel _host;
    private readonly TabStrip _tabBar;
    private readonly List<Tab> _tabs = new();
    private readonly Dictionary<string, Image?> _iconCache = new();
    private static readonly HttpClient HealthClient = CreateHealthClient();
    private string? _readabilityScript;
    private string? _findBarScript;

    private ToolCatalog _catalog;
    private Tab? _active;
    private Tab? _splitTab;
    private bool _layoutViews;
    private readonly List<Form> _detached = new();
    private readonly List<DownloadEntry> _downloads = new();
    private DownloadCenterForm? _downloadForm;
    private CoreWebView2Environment? _environment;
    private Image? _appIcon;
    private int _adHocSeq;
    private bool _started;
    private string? _pendingOpenId;
    private string? _pendingOpenFile;
    private bool _loadingWorkspace;

    private NotifyIcon? _tray;
    private ToolStripMenuItem? _trayToggleItem;
    private ToolStripMenuItem? _trayStartupItem;
    private FileSystemWatcher? _watcher;
    private System.Windows.Forms.Timer? _reloadTimer;
    private System.Windows.Forms.Timer? _clipboardTimer;
    private Hotkey? _hotkey;
    private bool _reallyExit;
    private bool _trayHintShown;
    private bool _updateBusy;
    private string? _clipboardPendingUrl;
    private WebView2? _introView;
    private Form? _introForm;
    private System.Windows.Forms.Timer? _introTimer;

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
        _introStore = new IntroStore(_dataDir);
        _workspaces = new WorkspaceStore(_dataDir);
        _packages = new ToolPackageService(_dataDir);
        _discovery = DiscoveryCatalog.Load(_webRoot);
        _uiStore = new UiSettingsStore(_dataDir);
        _ui = _uiStore.Load();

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
            single.OpenFileRequested += OnOpenFileRequested;
        }

        BuildTray();
        EnableDragAndDrop();
        StartClipboardWatcher();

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
                if (tool != null) OpenTool(tool, null, _options.OpenFilePath);
                else Log.Write("--open 找不到工具：" + _options.OpenToolId);
            }
            else if (!string.IsNullOrWhiteSpace(_options.OpenFilePath))
            {
                _pendingOpenFile = _options.OpenFilePath;
                ChooseToolForFile(_options.OpenFilePath!);
            }

            if (!string.IsNullOrWhiteSpace(_pendingOpenId))
            {
                var pending = _pendingOpenId!;
                var pendingFile = _pendingOpenFile;
                _pendingOpenId = null;
                _pendingOpenFile = null;
                var tool = _catalog.Tools.FirstOrDefault(t =>
                    string.Equals(t.Id, pending, StringComparison.OrdinalIgnoreCase));
                if (tool != null) OpenTool(tool, null, pendingFile);
                else Log.Write("ipc open（启动期）找不到工具：" + pending);
            }

            if (_options.Dev) StartHotReload();

            // 正常启动时用一段动画覆盖工作台；--open 直达工具时跳过，避免拖慢快捷入口。
            if (string.IsNullOrWhiteSpace(_options.OpenToolId) && _introStore.ShouldShow())
            {
                _ = ShowIntroAsync();
            }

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

    private async Task ShowIntroAsync(bool force = false, bool markShown = true)
    {
        if (_environment == null || _introView != null) return;

        var introPath = Path.Combine(_webRoot, "intro.html");
        if (!File.Exists(introPath)) return;
        if (!force && !_introStore.ShouldShow()) return;

        // 正常启动时一旦开始播放就记为“今天已播”，避免用户重启后重复看。
        if (markShown) _introStore.MarkShown();

        var view = new WebView2
        {
            Dock = DockStyle.Fill,
            BackColor = Color.FromArgb(5, 6, 8)
        };

        // 用独立的无边框 Form 承载启动页，而不是把它叠进主窗体。
        // 主窗体里已经有一堆 WebView2 子窗口，子控件抢 z-order 时动画会被标签页盖住。
        var form = new Form
        {
            FormBorderStyle = FormBorderStyle.None,
            ShowInTaskbar = false,
            StartPosition = FormStartPosition.Manual,
            BackColor = Color.FromArgb(5, 6, 8),
            Bounds = this.Bounds,
            MinimizeBox = false,
            MaximizeBox = false
        };
        form.Controls.Add(view);

        _introForm = form;
        _introView = view;
        Text = _config.DisplayTitle + " · 启动中";

        try
        {
            form.Show(this);
            form.BringToFront();
            view.BringToFront();

            await view.EnsureCoreWebView2Async(_environment);
            if (_introView != view) return;

            var core = view.CoreWebView2;
            core.Settings.AreDefaultContextMenusEnabled = false;
            core.Settings.AreDevToolsEnabled = false;
            core.Settings.IsStatusBarEnabled = false;
            core.WebMessageReceived += (_, e) =>
            {
                if (e.WebMessageAsJson.IndexOf("tiny-intro-done", StringComparison.Ordinal) >= 0)
                    CloseIntro();
            };
            core.NavigationCompleted += (_, _) =>
            {
                if (_introView != view) return;
                form.BringToFront();
                view.BringToFront();
                view.Focus();
            };
            core.Navigate(new Uri(introPath).AbsoluteUri +
                (_introStore.Settings.Muted ? "#muted=1" : "#muted=0"));
        }
        catch (Exception ex)
        {
            Log.Write("intro failed: " + ex.Message);
            CloseIntro();
            return;
        }

        // 页面消息丢失、视频解码失败或用户没有操作时，最多覆盖 13 秒。
        _introTimer = new System.Windows.Forms.Timer { Interval = 13000 };
        _introTimer.Tick += (_, _) => CloseIntro();
        _introTimer.Start();
    }

    private void CloseIntro()
    {
        if (_introTimer != null)
        {
            _introTimer.Stop();
            _introTimer.Dispose();
            _introTimer = null;
        }

        var form = _introForm;
        var view = _introView;
        _introForm = null;
        _introView = null;

        if (form != null)
        {
            try
            {
                form.Hide();
                form.Close();
                form.Dispose();
            }
            catch (Exception ex)
            {
                Log.Write("close intro failed: " + ex.Message);
            }
        }
        else if (view != null)
        {
            try { view.Dispose(); } catch (Exception ex) { Log.Write("close intro failed: " + ex.Message); }
        }

        UpdateWindowTitle();
        _active?.View?.Focus();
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
                    tab = await CreateToolTabAsync(tool, select: false, item.Profile);
                }
                else if (!string.IsNullOrWhiteSpace(item.Url))
                {
                    tab = await OpenUrlTabAsync(item.Url!, item.Title, item.Profile, select: false);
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
        if (_splitTab != null) _splitTab.Unread = 0;
        tab.Unread = 0;
        if (_splitTab != null)
        {
            if (ReferenceEquals(tab, _splitTab))
            {
                var previous = _active;
                _active = tab;
                _splitTab = previous;
                LayoutViews();
                _tabBar.Select(tab.Id);
                UpdateWindowTitle();
                return;
            }
            _splitTab = null;
        }
        _active = tab;
        LayoutViews();
        _tabBar.Select(tab.Id);
        UpdateWindowTitle();
    }

    private void ShowSplit(Tab first, Tab second)
    {
        if (!_tabs.Contains(first) || !_tabs.Contains(second) || ReferenceEquals(first, second))
            return;
        _active = first;
        _splitTab = second;
        first.Unread = 0;
        second.Unread = 0;
        LayoutViews();
        _tabBar.Select(first.Id);
        UpdateWindowTitle();
    }

    private static readonly Regex UnreadHead = new(@"^\s*[\(\[]\s*(\d{1,3})\s*\+?\s*[\)\]]", RegexOptions.Compiled);
    private static readonly Regex UnreadTail = new(@"[\(\[]\s*(\d{1,3})\s*\+?\s*[\)\]]\s*$", RegexOptions.Compiled);

    // 站点把未读数写在窗口标题里：Gmail "(3) 收件箱"、飞书 "飞书 (2)"、Discord "[5] #常规"。
    // 只认标题开头或结尾的括号，正文里的年份、版本号不会被当成未读。
    private static int ParseUnread(string? title)
    {
        if (string.IsNullOrWhiteSpace(title)) return 0;
        var match = UnreadHead.Match(title!);
        if (!match.Success) match = UnreadTail.Match(title!);
        if (!match.Success) return 0;
        if (!int.TryParse(match.Groups[1].Value, NumberStyles.Integer, CultureInfo.InvariantCulture, out var count))
            return 0;
        return Math.Min(Math.Max(count, 0), 999);
    }

    private JObject GetUnreadState()
    {
        var items = new JArray();
        foreach (var tab in _tabs)
        {
            if (tab.Tool == null || tab.Unread <= 0) continue;
            items.Add(new JObject
            {
                ["id"] = tab.Tool.Id,
                ["count"] = tab.Unread,
                ["profile"] = tab.Profile
            });
        }
        return new JObject { ["items"] = items };
    }

    private void LayoutViews()
    {
        if (_host == null || _layoutViews) return;
        _layoutViews = true;
        try
        {
            LayoutViewsCore();
        }
        finally
        {
            _layoutViews = false;
        }
    }

    private void LayoutViewsCore()
    {
        if (_host == null) return;

        var split = _splitTab != null && _tabs.Contains(_splitTab)
            && _active != null && _tabs.Contains(_active)
            && !ReferenceEquals(_active, _splitTab)
            && _active.Kind != TabKind.Home && _splitTab.Kind != TabKind.Home;

        if (!split && _splitTab != null && !_tabs.Contains(_splitTab)) _splitTab = null;

        if (split)
        {
            var gap = 8;
            var width = Math.Max(160, (_host.ClientSize.Width - gap) / 2);
            var height = Math.Max(100, _host.ClientSize.Height);
            foreach (var item in _tabs)
            {
                if (item.View == null) continue;
                var visible = ReferenceEquals(item, _active) || ReferenceEquals(item, _splitTab);
                item.View.Visible = visible;
                if (!visible) continue;
                item.View.Dock = DockStyle.None;
                item.View.Bounds = ReferenceEquals(item, _active)
                    ? new Rectangle(0, 0, width, height)
                    : new Rectangle(width + gap, 0, width, height);
                item.View.BringToFront();
            }
            return;
        }

        foreach (var item in _tabs)
        {
            if (item.View == null) continue;
            var visible = ReferenceEquals(item, _active);
            item.View.Visible = visible;
            if (visible)
            {
                item.View.Dock = DockStyle.Fill;
                item.View.Bounds = _host.ClientRectangle;
                item.View.BringToFront();
            }
        }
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
        if (ReferenceEquals(_splitTab, tab)) _splitTab = null;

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
            if (_splitTab != null)
            {
                var promoted = _splitTab;
                _splitTab = null;
                SelectTab(promoted);
            }
            else
            {
                var next = _tabs.Count == 0 ? null : _tabs[Math.Min(index, _tabs.Count - 1)];
                if (next != null) SelectTab(next);
            }
        }
        else if (_splitTab == null)
        {
            LayoutViews();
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
        if (_introView != null)
        {
            Text = _config.DisplayTitle + " · 启动中";
            return;
        }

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

    private void OpenTool(ToolDefinition tool, string? profile = null, string? filePath = null,
        bool split = false)
    {
        RememberRecent(tool.Id);
        var effectiveProfile = SafeProfile(profile ?? tool.Partition ?? tool.Id);
        var existing = _tabs.FirstOrDefault(t =>
            t.Tool?.Id == tool.Id && t.Kind != TabKind.Home
            && string.Equals(t.Profile, effectiveProfile, StringComparison.OrdinalIgnoreCase));
        if (existing != null)
        {
            if (split && _active != null && _active.Kind != TabKind.Home
                && !ReferenceEquals(_active, existing))
            {
                ShowSplit(_active, existing);
                if (!string.IsNullOrWhiteSpace(filePath)) _ = AttachFileToTabAsync(existing, filePath!);
                return;
            }

            SelectTab(existing);
            if (!string.IsNullOrWhiteSpace(filePath)) _ = AttachFileToTabAsync(existing, filePath!);
            return;
        }

        _ = CreateToolTabAsync(tool, !split, effectiveProfile, filePath, split);
    }

    private void OpenDetached(ToolDefinition tool)
    {
        if (_environment == null)
            throw new InvalidOperationException("WebView2 环境还没有准备好");
        var profile = SafeProfile(tool.Partition ?? tool.Id);
        var window = new DetachedToolWindow(_environment, tool, _webRoot, profile, LoadBridgeScript());
        window.FormClosed += (_, _) => _detached.Remove(window);
        _detached.Add(window);
        window.Show(this);
    }

    private void RememberRecent(string toolId)
    {
        if (string.IsNullOrWhiteSpace(toolId)) return;
        var list = _ui.RecentToolIds ??= new List<string>();
        list.RemoveAll(id => string.Equals(id, toolId, StringComparison.OrdinalIgnoreCase));
        list.Insert(0, toolId);
        if (list.Count > 12) list.RemoveRange(12, list.Count - 12);
        _uiStore.Save(_ui);
    }

    private async Task<Tab> CreateToolTabAsync(ToolDefinition tool, bool select = true,
        string? profile = null, string? filePath = null, bool split = false)
    {
        var effectiveProfile = SafeProfile(profile ?? tool.Partition ?? tool.Id);
        var defaultProfile = SafeProfile(tool.Partition ?? tool.Id);
        var tab = new Tab
        {
            Id = "tool-" + tool.Id + (effectiveProfile == defaultProfile ? "" : "-" + effectiveProfile),
            Title = effectiveProfile == defaultProfile ? tool.Name : tool.Name + " · 会话",
            Kind = tool.IsOnline ? TabKind.Online : TabKind.Local,
            Tool = tool,
            Closable = true,
            Profile = effectiveProfile,
            Icon = LoadToolIcon(tool),
            Accent = ParseColor(tool.Color ?? ToolCatalog.ColorFor(tool.Name)),
            PendingFile = filePath
        };

        _tabs.Add(tab);
        var canSplit = split && _active != null && _active.Kind != TabKind.Home;
        if (canSplit)
        {
            _splitTab = tab;
            RefreshTabBar();
        }
        else if (select || split) SelectTab(tab);
        else RefreshTabBar();

        var view = CreateView(tab);
        await CreateTabViewAsync(tab, view);
        if (view.CoreWebView2 == null) return tab;
        if (canSplit) LayoutViews();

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

        if (!string.IsNullOrWhiteSpace(filePath))
        {
            // 不在网址上拼 ?file=，避免把陌生参数塞给第三方站点；文件在导航完成后送进上传框。
            Log.Write($"pending file for {tool.Id}: {filePath}");
        }

        view.CoreWebView2!.Navigate(uri);
        Log.Write($"tab open: {tool.Id} -> {uri}");
        return tab;
    }

    /// <summary>把外部文件送进当前网页：优先填 &lt;input type=file&gt;，找不到就广播事件并提示路径。</summary>
    private async Task AttachFileToTabAsync(Tab tab, string filePath)
    {
        var core = tab.View?.CoreWebView2;
        if (core == null) return;
        var full = Path.GetFullPath(filePath);
        if (!File.Exists(full))
        {
            Log.Write("file handoff missing: " + full);
            return;
        }

        await Task.Delay(700);
        var filled = false;
        try
        {
            var documentJson = await core.CallDevToolsProtocolMethodAsync(
                "DOM.getDocument", "{\"depth\":-1}");
            var rootId = JObject.Parse(documentJson)["root"]?["nodeId"]?.ToObject<int>() ?? 0;
            if (rootId > 0)
            {
                var foundJson = await core.CallDevToolsProtocolMethodAsync(
                    "DOM.querySelectorAll",
                    JsonConvert.SerializeObject(new { nodeId = rootId, selector = "input[type=file]" }));
                var nodeIds = JObject.Parse(foundJson)["nodeIds"]?.ToObject<int[]>() ?? Array.Empty<int>();
                foreach (var nodeId in nodeIds.Take(3))
                {
                    try
                    {
                        await core.CallDevToolsProtocolMethodAsync(
                            "DOM.setFileInputFiles",
                            JsonConvert.SerializeObject(new { files = new[] { full }, nodeId }));
                        filled = true;
                    }
                    catch (Exception ex)
                    {
                        Log.Write("set file input failed: " + ex.Message);
                    }
                }
            }
        }
        catch (Exception ex)
        {
            Log.Write("file handoff CDP failed: " + ex.Message);
        }

        try
        {
            var info = JsonConvert.SerializeObject(new
            {
                path = full,
                name = Path.GetFileName(full),
                directory = Path.GetDirectoryName(full) ?? ""
            });
            await core.ExecuteScriptAsync(
                "window.__tinyshellFile=" + info + ";" +
                "window.dispatchEvent(new CustomEvent('tinyshell-file',{detail:" + info + "}));");
        }
        catch (Exception ex)
        {
            Log.Write("file handoff event failed: " + ex.Message);
        }

        ShowBalloon(filled
            ? "已把文件送进当前工具的上传框：" + Path.GetFileName(full)
            : "文件已交给小壳：" + Path.GetFileName(full) + "。页面没有上传框，路径已复制。");
        if (!filled)
        {
            try { Clipboard.SetText(full); } catch { }
        }
        Log.Write($"file handoff: {tab.Id} <- {full} filled={filled}");
    }

    private void OpenUrlTab(string url, string? title, string? profile)
    {
        _ = OpenUrlTabAsync(url, title, profile);
    }

    // ───────────────────────── 文件拖放与文件关联 ─────────────────────────

    private void EnableDragAndDrop()
    {
        AllowDrop = true;
        _host.AllowDrop = true;
        _tabBar.AllowDrop = true;
        foreach (var control in new Control[] { this, _host, _tabBar })
        {
            control.DragEnter += OnFileDragEnter;
            control.DragOver += OnFileDragEnter;
            control.DragDrop += OnFileDrop;
        }
    }

    private static void OnFileDragEnter(object? sender, DragEventArgs e)
    {
        e.Effect = e.Data?.GetDataPresent(DataFormats.FileDrop) == true
            ? DragDropEffects.Copy
            : DragDropEffects.None;
    }

    private async void OnFileDrop(object? sender, DragEventArgs e)
    {
        try
        {
            var files = e.Data?.GetData(DataFormats.FileDrop) as string[];
            if (files == null || files.Length == 0) return;
            var file = files[0];
            if (!File.Exists(file)) return;

            ToolDefinition? tool = null;
            var activeTool = _active?.Tool;
            if (activeTool != null) tool = activeTool;

            if (tool == null && _active is { Kind: TabKind.Home } && _active.View?.CoreWebView2 != null)
            {
                var point = _active.View.PointToClient(Cursor.Position);
                var raw = await _active.View.CoreWebView2.ExecuteScriptAsync(
                    "(()=>{var el=document.elementFromPoint(" + point.X + "," + point.Y +
                    ");var card=el&&el.closest('[data-tool-id]');return card?card.dataset.toolId:''})()");
                string? id = null;
                try { id = JsonConvert.DeserializeObject<string>(raw); } catch { }
                if (!string.IsNullOrWhiteSpace(id))
                {
                    tool = _catalog.Tools.FirstOrDefault(t =>
                        string.Equals(t.Id, id, StringComparison.OrdinalIgnoreCase));
                }
            }

            if (tool == null)
            {
                ChooseToolForFile(file);
                return;
            }

            OpenTool(tool, null, file);
        }
        catch (Exception ex)
        {
            Log.Write("file drop failed: " + ex.Message);
        }
    }

    private void ChooseToolForFile(string filePath)
    {
        var tools = _catalog.DisplayTools;
        if (tools.Count == 0)
        {
            ShowBalloon("还没有可用的工具卡片，先添加一张卡片再拖文件。");
            return;
        }

        using var dialog = new Form
        {
            Text = "用哪个工具打开文件",
            FormBorderStyle = FormBorderStyle.FixedDialog,
            StartPosition = FormStartPosition.CenterParent,
            MaximizeBox = false,
            MinimizeBox = false,
            ShowInTaskbar = false,
            ClientSize = new Size(430, 170),
            BackColor = Color.FromArgb(18, 21, 27),
            ForeColor = Color.FromArgb(233, 237, 245),
            Font = new Font("Microsoft YaHei UI", 9F)
        };
        var label = new Label
        {
            Text = "文件：" + Path.GetFileName(filePath) + "\n把文件交给你选中的工具页",
            AutoSize = false,
            Location = new Point(20, 16),
            Size = new Size(390, 44),
            ForeColor = Color.FromArgb(154, 164, 181)
        };
        var combo = new ComboBox
        {
            DropDownStyle = ComboBoxStyle.DropDownList,
            Location = new Point(20, 66),
            Width = 390,
            BackColor = Color.FromArgb(12, 15, 20),
            ForeColor = Color.FromArgb(233, 237, 245)
        };
        foreach (var tool in tools) combo.Items.Add(tool.Name + (tool.IsOnline ? "  · 在线" : "  · 本地"));
        combo.SelectedIndex = 0;
        var ok = new Button
        {
            Text = "打开",
            DialogResult = DialogResult.OK,
            Location = new Point(254, 118),
            Size = new Size(76, 30),
            FlatStyle = FlatStyle.Flat,
            BackColor = Color.FromArgb(47, 107, 255),
            ForeColor = Color.White
        };
        ok.FlatAppearance.BorderSize = 0;
        var cancel = new Button
        {
            Text = "取消",
            DialogResult = DialogResult.Cancel,
            Location = new Point(338, 118),
            Size = new Size(76, 30),
            FlatStyle = FlatStyle.Flat,
            BackColor = Color.FromArgb(34, 39, 48),
            ForeColor = Color.FromArgb(200, 208, 220)
        };
        cancel.FlatAppearance.BorderColor = Color.FromArgb(52, 59, 72);
        dialog.Controls.AddRange(new Control[] { label, combo, ok, cancel });
        dialog.AcceptButton = ok;
        dialog.CancelButton = cancel;
        if (dialog.ShowDialog(this) != DialogResult.OK) return;

        var index = combo.SelectedIndex;
        if (index >= 0 && index < tools.Count) OpenTool(tools[index], null, filePath);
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
            AllowExternalDrop = false,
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
        core.NavigationCompleted += async (_, e) =>
        {
            if (!e.IsSuccess) return;
            if (!string.IsNullOrWhiteSpace(tab.PendingFile))
            {
                var file = tab.PendingFile;
                tab.PendingFile = null;
                await AttachFileToTabAsync(tab, file!);
            }
            if (tab.Kind == TabKind.Online && tab.Tool != null)
                _ = CacheOnlineToolAsync(tab);
        };
        core.NewWindowRequested += (_, e) => OnNewWindowRequested(tab, e);
        core.DownloadStarting += (_, e) => OnDownloadStarting(tab, e);
        core.PermissionRequested += (_, e) => OnPermissionRequested(tab, e);
        core.DocumentTitleChanged += (_, _) =>
        {
            if (tab.Kind == TabKind.Home) return;
            var title = core.DocumentTitle?.Trim();
            if (!tab.TitleCustom && !string.IsNullOrWhiteSpace(title)) SetTabTitle(tab, title!, false);
            if (tab.Kind != TabKind.Online) return;
            var visible = ReferenceEquals(_active, tab) || ReferenceEquals(_splitTab, tab);
            tab.Unread = visible ? 0 : ParseUnread(title);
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

    // ───────────────────────── 下载中心 ─────────────────────────

    private string DownloadDir()
    {
        var configured = _ui.DownloadDir;
        var dir = string.IsNullOrWhiteSpace(configured)
            ? Path.Combine(_dataDir, "downloads")
            : configured!;
        try { Directory.CreateDirectory(dir); } catch (Exception ex) { Log.Write("download dir failed: " + ex.Message); }
        return dir;
    }

    private static string UniqueDestination(string dir, string fileName)
    {
        Directory.CreateDirectory(dir);
        fileName = string.IsNullOrWhiteSpace(fileName) ? "download.bin" : fileName;
        var path = Path.Combine(dir, fileName);
        var name = Path.GetFileNameWithoutExtension(fileName);
        var ext = Path.GetExtension(fileName);
        var n = 2;
        while (File.Exists(path)) path = Path.Combine(dir, name + " (" + n++ + ")" + ext);
        return path;
    }

    private void OnPermissionRequested(Tab tab, CoreWebView2PermissionRequestedEventArgs e)
    {
        var key = PermissionKey(e.PermissionKind);
        var host = PermissionHost(e.Uri);
        var site = SitePermissionPolicy(host, key);
        var policy = site ?? (_ui.Permissions.TryGetValue(key, out var saved) ? saved : "ask");
        var source = site == null ? "global" : "site:" + host;
        if (string.Equals(policy, "allow", StringComparison.OrdinalIgnoreCase))
        {
            e.State = CoreWebView2PermissionState.Allow;
            e.Handled = true;
            RecordPermissionAudit(host, key, policy, "allow", source);
            return;
        }

        if (string.Equals(policy, "deny", StringComparison.OrdinalIgnoreCase))
        {
            e.State = CoreWebView2PermissionState.Deny;
            e.Handled = true;
            RecordPermissionAudit(host, key, policy, "deny", source);
            return;
        }

        var owner = tab.Tool?.Name ?? tab.Title;
        var label = PermissionLabel(key);
        var uri = e.Uri ?? "";
        if (uri.Length > 120) uri = uri.Substring(0, 120) + "…";
        var answer = MessageBox.Show(
            this,
            $"“{owner}”请求{label}权限。\n\n{uri}\n\n允许这一次？",
            "小壳 · 权限请求",
            MessageBoxButtons.YesNo,
            MessageBoxIcon.Question,
            MessageBoxDefaultButton.Button2);
        var granted = answer == DialogResult.Yes;
        e.State = granted
            ? CoreWebView2PermissionState.Allow
            : CoreWebView2PermissionState.Deny;
        e.Handled = true;
        RecordPermissionAudit(host, key, "ask", granted ? "allow" : "deny", source);
    }

    private static string PermissionHost(string? uri)
    {
        if (string.IsNullOrWhiteSpace(uri)) return "";
        try { return new Uri(uri).Host.ToLowerInvariant(); }
        catch { return ""; }
    }

    private string? SitePermissionPolicy(string host, string key)
    {
        if (string.IsNullOrWhiteSpace(host)) return null;
        foreach (var pair in _ui.SitePermissions)
        {
            if (!HostMatches(host, pair.Key)) continue;
            if (pair.Value != null && pair.Value.TryGetValue(key, out var policy))
            {
                policy = policy.Trim().ToLowerInvariant();
                if (policy == "allow" || policy == "deny" || policy == "ask") return policy;
            }
        }
        return null;
    }

    private static bool HostMatches(string host, string pattern)
    {
        pattern = NormalizePermissionHost(pattern);
        if (pattern.Length == 0) return false;
        if (pattern.StartsWith("*.", StringComparison.Ordinal))
            return host.EndsWith(pattern.Substring(1), StringComparison.OrdinalIgnoreCase);
        return string.Equals(host, pattern, StringComparison.OrdinalIgnoreCase);
    }

    private static string NormalizePermissionHost(string? value)
    {
        var text = (value ?? "").Trim().ToLowerInvariant();
        if (text.Length == 0) return "";
        if (text.Contains("://"))
        {
            try { return new Uri(text).Host.ToLowerInvariant(); }
            catch { }
        }
        var slash = text.IndexOf('/');
        if (slash >= 0) text = text.Substring(0, slash);
        return text.Trim().TrimEnd('.');
    }

    private void RecordPermissionAudit(string host, string key, string policy, string result, string source)
    {
        _ui.PermissionAudit ??= new List<PermissionAuditEntry>();
        _ui.PermissionAudit.Insert(0, new PermissionAuditEntry
        {
            At = DateTime.Now.ToString("yyyy-MM-dd HH:mm:ss"),
            Host = host,
            Key = key,
            Policy = policy,
            Result = result,
            Source = source
        });
        if (_ui.PermissionAudit.Count > 60)
            _ui.PermissionAudit.RemoveRange(60, _ui.PermissionAudit.Count - 60);
        _uiStore.Save(_ui);
    }

    private static string PermissionKey(CoreWebView2PermissionKind kind)
    {
        switch (kind.ToString())
        {
            case "Camera": return "camera";
            case "Microphone": return "microphone";
            case "Geolocation": return "geolocation";
            case "Notifications": return "notifications";
            case "ClipboardRead": return "clipboard";
            case "OtherSensors": return "sensors";
            default: return "other";
        }
    }

    private static string PermissionLabel(string key)
    {
        switch (key)
        {
            case "camera": return "摄像头";
            case "microphone": return "麦克风";
            case "geolocation": return "定位";
            case "notifications": return "通知";
            case "clipboard": return "读取剪贴板";
            case "sensors": return "传感器";
            default: return "网页";
        }
    }

    private void OnDownloadStarting(Tab tab, CoreWebView2DownloadStartingEventArgs e)
    {
        var op = e.DownloadOperation;
        if (op == null) return;

        var dir = DownloadDir();
        var suggested = e.ResultFilePath;
        if (string.IsNullOrWhiteSpace(suggested))
        {
            try { suggested = Uri.UnescapeDataString(new Uri(op.Uri).AbsolutePath); }
            catch { /* 保底文件名 */ }
        }

        var name = Path.GetFileName(suggested ?? "");
        var target = UniqueDestination(dir, name);
        e.Handled = true;
        e.ResultFilePath = target;

        var entry = new DownloadEntry
        {
            Id = "dl-" + Guid.NewGuid().ToString("N").Substring(0, 10),
            FilePath = target,
            Url = op.Uri ?? "",
            ToolName = tab.Tool?.Name ?? "网页",
            StartedAt = DateTime.Now,
            Operation = op
        };
        _downloads.Insert(0, entry);
        if (_downloads.Count > 200) _downloads.RemoveRange(200, _downloads.Count - 200);

        op.StateChanged += (_, _) =>
        {
            var state = "unknown";
            try { state = op.State.ToString(); } catch { /* 操作可能已释放 */ }
            Log.Write($"download {state}: {target}");
            if (state == "Completed") ShowBalloon("下载完成：" + Path.GetFileName(target));
            RefreshDownloads();
        };
        op.BytesReceivedChanged += (_, _) => RefreshDownloads();

        Log.Write($"download start: {op.Uri} -> {target}");
        ShowBalloon("开始下载：" + Path.GetFileName(target));
        RefreshDownloads();
    }

    private void RefreshDownloads()
    {
        if (IsDisposed) return;
        if (_downloadForm != null && !_downloadForm.IsDisposed) _downloadForm.RefreshList();
    }

    private void OpenDownloadCenter()
    {
        if (_downloadForm == null || _downloadForm.IsDisposed)
        {
            _downloadForm = new DownloadCenterForm(
                () => _downloads.ToList(),
                DownloadDir,
                path => ShellOpenPath(path),
                path => ShellOpenFolder(path),
                id =>
                {
                    var entry = _downloads.FirstOrDefault(d => d.Id == id);
                    try { entry?.Operation?.Cancel(); } catch (Exception ex) { Log.Write("cancel download: " + ex.Message); }
                    RefreshDownloads();
                },
                () =>
                {
                    _downloads.RemoveAll(d => d.Operation?.State != CoreWebView2DownloadState.InProgress);
                    RefreshDownloads();
                });
            _downloadForm.FormClosed += (_, _) => _downloadForm = null;
        }
        _downloadForm.Show(this);
        _downloadForm.RefreshList();
    }

    private static void ShellOpenPath(string path)
    {
        try { Process.Start(new ProcessStartInfo(path) { UseShellExecute = true }); }
        catch (Exception ex) { Log.Write("open download failed: " + ex.Message); }
    }

    private static void ShellOpenFolder(string path)
    {
        try { Process.Start(new ProcessStartInfo("explorer.exe", "\"" + path + "\"") { UseShellExecute = true }); }
        catch (Exception ex) { Log.Write("open download dir failed: " + ex.Message); }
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
                            : (_catalog.SourcePath == _userToolsPath
                                || string.Equals(Path.GetFileName(_catalog.SourcePath), "tools.json", StringComparison.OrdinalIgnoreCase)
                                ? "本机工具库"
                                : Path.GetFileName(_catalog.SourcePath)),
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
                case "getIntroSettings":
                    result = _introStore.ToView();
                    break;
                case "saveIntroSettings":
                {
                    if (tab.Kind != TabKind.Home)
                        throw new InvalidOperationException("只允许在首页修改开启动画设置");
                    var muted = args?[1]?.ToObject<bool>() ?? true;
                    result = _introStore.Save(ArgString(args, 0) ?? "daily", muted);
                    break;
                }
                case "previewIntro":
                {
                    if (tab.Kind != TabKind.Home)
                        throw new InvalidOperationException("只允许在首页预览开启动画");
                    _ = ShowIntroAsync(true, false);
                    result = new JObject { ["started"] = true };
                    break;
                }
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
                        ["conflicts"] = outcome.Conflicts,
                        ["conflictIds"] = JArray.FromObject(outcome.ConflictIds),
                        ["historyId"] = outcome.HistoryId,
                        ["lastSyncAt"] = outcome.LastSyncAt,
                        ["tools"] = _catalog.ToClientArray(IconDataUri)
                    };
                    break;
                }
                case "listSyncHistory":
                    result = _sync.HistoryView();
                    break;
                case "restoreSyncHistory":
                {
                    if (tab.Kind != TabKind.Home)
                        throw new InvalidOperationException("只允许在首页恢复同步快照");
                    if (!_canResetTools)
                        throw new InvalidOperationException("当前使用 --tools 指定的外部工具列表，不能恢复同步快照");
                    var historyId = ArgString(args, 0);
                    if (string.IsNullOrWhiteSpace(historyId))
                        throw new InvalidOperationException("restoreSyncHistory 需要一个快照 id");
                    result = _sync.RestoreHistory(historyId!, _catalog, _toolsSavePath);
                    _catalog = ToolCatalog.Load(_toolsSavePath);
                    RefreshHomeAfterSync();
                    ((JObject)result)["tools"] = _catalog.ToClientArray(IconDataUri);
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
                case "listStore":
                    result = StoreView();
                    break;
                case "installStoreItem":
                {
                    var storeId = ArgString(args, 0);
                    if (string.IsNullOrWhiteSpace(storeId)) throw new InvalidOperationException("installStoreItem 需要一个 id");
                    result = InstallStoreItem(storeId!);
                    break;
                }
                case "listScenes":
                    result = SceneView();
                    break;
                case "openScene":
                {
                    var sceneId = ArgString(args, 0);
                    if (string.IsNullOrWhiteSpace(sceneId)) throw new InvalidOperationException("openScene 需要一个 id");
                    result = OpenScene(sceneId!);
                    break;
                }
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
                case "getUnread":
                    result = GetUnreadState();
                    break;
                case "toggleReader":
                    result = await ToggleReaderAsync(tab);
                    break;
                case "findInPage":
                    result = await OpenFindAsync(tab);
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
                case "probeUrl":
                {
                    if (tab.Kind != TabKind.Home)
                        throw new InvalidOperationException("只允许在首页识别网页信息");
                    var url = ArgString(args, 0);
                    if (string.IsNullOrWhiteSpace(url))
                        throw new InvalidOperationException("probeUrl 需要一个网页地址");
                    result = await ProbeToolUrlAsync(url!);
                    break;
                }
                case "toolQr":
                {
                    if (tab.Kind != TabKind.Home)
                        throw new InvalidOperationException("只允许在首页生成工具二维码");
                    var toolId = ArgString(args, 0);
                    if (string.IsNullOrWhiteSpace(toolId))
                        throw new InvalidOperationException("toolQr 需要一个工具 id");
                    result = ToolQr(toolId!);
                    break;
                }
                case "shareQr":
                {
                    if (tab.Kind != TabKind.Home)
                        throw new InvalidOperationException("只允许在首页生成分享二维码");
                    var toolId = ArgString(args, 0);
                    if (string.IsNullOrWhiteSpace(toolId))
                        throw new InvalidOperationException("shareQr 需要一个工具 id");
                    result = ShareQr(toolId!);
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
                case "setToolGroup":
                {
                    if (tab.Kind != TabKind.Home)
                        throw new InvalidOperationException("只允许在首页设置分组");
                    var toolId = ArgString(args, 0);
                    if (string.IsNullOrWhiteSpace(toolId))
                        throw new InvalidOperationException("setToolGroup 需要一个工具 id");
                    result = SetToolGroup(toolId!, ArgString(args, 1) ?? "");
                    break;
                }
                case "listSpaces":
                    result = ListSpaces();
                    break;
                case "saveSpace":
                {
                    if (tab.Kind != TabKind.Home)
                        throw new InvalidOperationException("只允许在首页管理空间");
                    var input = ArgObject(args, 0)
                        ?? throw new InvalidOperationException("saveSpace 需要一个空间对象");
                    result = SaveSpace(input);
                    break;
                }
                case "deleteSpace":
                {
                    if (tab.Kind != TabKind.Home)
                        throw new InvalidOperationException("只允许在首页管理空间");
                    result = DeleteSpace(ArgString(args, 0) ?? "");
                    break;
                }
                case "reorderSpaces":
                {
                    if (tab.Kind != TabKind.Home)
                        throw new InvalidOperationException("只允许在首页调整空间顺序");
                    result = ReorderSpaces(args?[0]?.ToObject<string[]>() ?? Array.Empty<string>());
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
                    var split = args?.Count > 2 && (args[2]?.ToObject<bool>() ?? false);
                    OpenTool(tool, ArgString(args, 1), null, split);
                    result = true;
                    break;
                }
                case "openDetached":
                {
                    var toolId = ArgString(args, 0);
                    if (string.IsNullOrWhiteSpace(toolId))
                        throw new InvalidOperationException("openDetached 需要一个工具 id");
                    var tool = _catalog.Tools.FirstOrDefault(t =>
                        string.Equals(t.Id, toolId, StringComparison.OrdinalIgnoreCase));
                    if (tool == null)
                        throw new InvalidOperationException("没有这个工具：" + toolId);
                    OpenDetached(tool);
                    result = true;
                    break;
                }
                case "openDownloadCenter":
                    OpenDownloadCenter();
                    result = true;
                    break;
                case "newToolSession":
                {
                    var toolId = ArgString(args, 0);
                    if (string.IsNullOrWhiteSpace(toolId))
                        throw new InvalidOperationException("newToolSession 需要一个工具 id");
                    var tool = _catalog.Tools.FirstOrDefault(t =>
                        string.Equals(t.Id, toolId, StringComparison.OrdinalIgnoreCase));
                    if (tool == null)
                        throw new InvalidOperationException("没有这个工具：" + toolId);
                    var baseProfile = SafeProfile(tool.Partition ?? tool.Id);
                    var profile = baseProfile;
                    for (var n = 2; n < 100; n++)
                    {
                        profile = SafeProfile(baseProfile + "-s" + n);
                        if (!_tabs.Any(t => t.Tool?.Id == tool.Id
                            && string.Equals(t.Profile, profile, StringComparison.OrdinalIgnoreCase)))
                            break;
                    }
                    OpenTool(tool, profile);
                    result = new Dictionary<string, object?> { ["profile"] = profile, ["tool"] = tool.Id };
                    break;
                }
                case "getFeatureState":
                    result = FeatureState();
                    break;
                case "getPermissions":
                    result = PermissionView();
                    break;
                case "setPermissions":
                {
                    if (tab.Kind != TabKind.Home)
                        throw new InvalidOperationException("只允许在首页修改权限策略");
                    var input = ArgObject(args, 0);
                    if (input == null) throw new InvalidOperationException("setPermissions 需要一个权限对象");
                    result = SavePermissions(input);
                    break;
                }
                case "setClipboardCapture":
                {
                    var enabled = ArgBool(args, 0);
                    if (enabled == null) throw new InvalidOperationException("setClipboardCapture 需要布尔值");
                    _ui.ClipboardCapture = enabled.Value;
                    _uiStore.Save(_ui);
                    result = FeatureState();
                    break;
                }
                case "listWorkspaces":
                    result = WorkspaceView();
                    break;
                case "saveWorkspace":
                {
                    var name = ArgString(args, 0);
                    if (string.IsNullOrWhiteSpace(name))
                        throw new InvalidOperationException("工作区需要一个名字");
                    result = SaveWorkspace(name!);
                    break;
                }
                case "openWorkspace":
                {
                    var workspaceId = ArgString(args, 0);
                    if (string.IsNullOrWhiteSpace(workspaceId)) throw new InvalidOperationException("openWorkspace 需要一个 id");
                    result = await OpenWorkspaceAsync(workspaceId!);
                    break;
                }
                case "deleteWorkspace":
                {
                    var workspaceId = ArgString(args, 0);
                    if (string.IsNullOrWhiteSpace(workspaceId)) throw new InvalidOperationException("deleteWorkspace 需要一个 id");
                    result = DeleteWorkspace(workspaceId!);
                    break;
                }
                case "importToolPackage":
                    result = ImportToolPackageDialog();
                    break;
                case "importToolPackageUrl":
                {
                    var url = ArgString(args, 0);
                    if (string.IsNullOrWhiteSpace(url)) throw new InvalidOperationException("请填写工具包地址");
                    var imported = await _packages.ImportUrlAsync(url!, false);
                    result = MergeImported(imported.Manifest, imported.Tools, "网络工具包");
                    break;
                }
                case "exportToolPackage":
                    result = ExportToolPackageDialog(ArgString(args, 0));
                    break;
                case "listToolPackageSources":
                    result = _packages.Sources();
                    break;
                case "syncToolPackages":
                    result = await SyncToolPackagesAsync();
                    break;
                case "listOfflineCache":
                    result = ListOfflineCache();
                    break;
                case "openOfflineCache":
                {
                    if (tab.Kind != TabKind.Home)
                        throw new InvalidOperationException("只允许在首页打开离线副本");
                    var cacheId = ArgString(args, 0);
                    if (string.IsNullOrWhiteSpace(cacheId))
                        throw new InvalidOperationException("openOfflineCache 需要一个工具 id");
                    result = OpenOfflineCache(cacheId!);
                    break;
                }
                case "saveOffline":
                    result = await SaveOfflineAsync(tab);
                    break;
                case "backupData":
                    result = BackupNow();
                    break;
                case "restoreBackup":
                    result = RestoreNow();
                    break;
                case "enablePortable":
                    result = EnablePortable();
                    break;
                case "registerOpenWith":
                {
                    var toolId = ArgString(args, 0);
                    var extensions = ArgString(args, 1);
                    if (string.IsNullOrWhiteSpace(toolId) || string.IsNullOrWhiteSpace(extensions))
                        throw new InvalidOperationException("需要工具 id 和扩展名");
                    var tool = _catalog.Tools.FirstOrDefault(t =>
                        string.Equals(t.Id, toolId, StringComparison.OrdinalIgnoreCase));
                    if (tool == null) throw new InvalidOperationException("没有这个工具：" + toolId);
                    var count = OpenWithService.Register(tool.Id, tool.Name,
                        extensions!.Split(new[] { ' ', ',', ';' }, StringSplitOptions.RemoveEmptyEntries));
                    result = new Dictionary<string, object?> { ["extensions"] = count };
                    break;
                }
                case "prompt":
                    result = PromptForm.Ask(this, ArgString(args, 0) ?? "输入", ArgString(args, 1) ?? "",
                        ArgString(args, 2) ?? "");
                    break;
                case "pickFileForTool":
                {
                    var toolId = ArgString(args, 0);
                    var tool = _catalog.Tools.FirstOrDefault(t =>
                        string.Equals(t.Id, toolId, StringComparison.OrdinalIgnoreCase));
                    if (tool == null) throw new InvalidOperationException("没有这个工具：" + toolId);
                    using var dialog = new OpenFileDialog { Title = "选择要交给这个工具的文件" };
                    if (dialog.ShowDialog(this) != DialogResult.OK)
                    {
                        result = new Dictionary<string, object?> { ["canceled"] = true };
                        break;
                    }
                    OpenTool(tool, null, dialog.FileName);
                    result = new Dictionary<string, object?> { ["path"] = dialog.FileName };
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
        client.DefaultRequestHeaders.UserAgent.ParseAdd("TinyShell/1.8.0");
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

    // ───────────────────────── 页内查找 ─────────────────────────

    private async Task<Dictionary<string, object?>> OpenFindAsync(Tab tab)
    {
        var core = tab.View?.CoreWebView2
            ?? throw new InvalidOperationException("当前标签还没有准备好");

        if (tab.Kind == TabKind.Home)
        {
            await core.ExecuteScriptAsync(
                "(function(){var q=document.getElementById('q');if(q){q.focus();q.select();}}());")
                .ConfigureAwait(true);
            return new Dictionary<string, object?> { ["ok"] = true, ["home"] = true };
        }

        var raw = await core.ExecuteScriptAsync(LoadFindBarScript()).ConfigureAwait(true);
        var state = raw == null ? "" : raw.Trim('"');
        return new Dictionary<string, object?> { ["ok"] = true, ["state"] = state };
    }

    private string LoadFindBarScript()
    {
        if (_findBarScript != null) return _findBarScript;
        var path = Path.Combine(_webRoot, "assets", "FindBar.js");
        if (!File.Exists(path))
            throw new InvalidOperationException("缺少页内查找组件 assets/FindBar.js");
        _findBarScript = File.ReadAllText(path);
        return _findBarScript;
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

    private void ShowUrlPrompt(string? initialUrl = null)
    {
        using var dialog = new UrlPrompt(initialUrl);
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
        if (_loadingWorkspace) return;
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

                tabs.Add(new SavedTab(tab.Kind.ToString(), tab.Tool?.Id, url, tab.Title, tab.Profile));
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
        _tray.BalloonTipClicked += (_, _) =>
        {
            if (string.IsNullOrWhiteSpace(_clipboardPendingUrl)) return;
            var url = _clipboardPendingUrl!;
            _clipboardPendingUrl = null;
            ShowFromHidden();
            ShowUrlPrompt(url);
        };
        UpdateTrayToggleText();
        Log.Write($"tray created: visible={_tray.Visible}");
    }

    private void ShowHome()
    {
        ShowFromHidden();
        var home = _tabs.FirstOrDefault(t => t.Kind == TabKind.Home);
        if (home != null) SelectTab(home);
    }

    private void ShowBalloon(string message, int timeout = 5000)
    {
        if (_tray == null) return;
        try
        {
            _tray.BalloonTipTitle = _config.DisplayTitle;
            _tray.BalloonTipText = message;
            _tray.BalloonTipIcon = ToolTipIcon.Info;
            _tray.ShowBalloonTip(timeout);
        }
        catch (Exception ex)
        {
            Log.Write("balloon failed: " + ex.Message);
        }
    }

    private void StartClipboardWatcher()
    {
        _clipboardTimer = new System.Windows.Forms.Timer { Interval = 1200 };
        _clipboardTimer.Tick += (_, _) =>
        {
            if (!_ui.ClipboardCapture || _tray == null) return;
            string? text = null;
            try
            {
                if (Clipboard.ContainsText(TextDataFormat.UnicodeText))
                    text = Clipboard.GetText(TextDataFormat.UnicodeText).Trim();
            }
            catch { return; }
            if (string.IsNullOrWhiteSpace(text) || text!.Length > 2048) return;
            if (!Uri.TryCreate(text, UriKind.Absolute, out var uri)
                || (uri.Scheme != Uri.UriSchemeHttp && uri.Scheme != Uri.UriSchemeHttps)) return;
            if (string.Equals(text, _ui.LastClipboardUrl, StringComparison.Ordinal)) return;
            if (_tabs.Any(t => t.Kind == TabKind.Online && t.Tool?.Url == text)) return;

            _ui.LastClipboardUrl = text;
            _uiStore.Save(_ui);
            _clipboardPendingUrl = text;
            ShowBalloon("复制到网址：" + uri.Host + "\n点击这里，把「" + uri.Host + "」收进小壳。", 8000);
        };
        _clipboardTimer.Start();
    }

    private ToolCatalog LoadToolsFromStore()
    {
        var path = !string.IsNullOrWhiteSpace(_options.ToolsPath)
            ? _options.ToolsPath
            : (File.Exists(_userToolsPath) ? _userToolsPath : null);
        return ToolCatalog.Load(path);
    }

    private JObject ToolQr(string toolId)
    {
        var tool = _catalog.Tools.FirstOrDefault(t =>
            string.Equals(t.Id, toolId, StringComparison.OrdinalIgnoreCase))
            ?? throw new InvalidOperationException("找不到这张工具卡");
        if (string.IsNullOrWhiteSpace(tool.Url))
            throw new InvalidOperationException("本地页面不能生成手机二维码，请选择在线工具");

        var payload = new JObject
        {
            ["type"] = "tinyshell.tool",
            ["version"] = 1,
            ["name"] = tool.Name,
            ["description"] = tool.Description ?? "",
            ["url"] = tool.Url,
            ["color"] = tool.Color ?? "",
            ["icon"] = !string.IsNullOrWhiteSpace(tool.Icon)
                && tool.Icon!.StartsWith("http", StringComparison.OrdinalIgnoreCase)
                    ? tool.Icon
                    : ""
        };
        var json = payload.ToString(Formatting.None);
        return QrPayload(tool.Name, json);
    }

    private JObject ShareQr(string toolId)
    {
        var tool = _catalog.Tools.FirstOrDefault(t =>
            string.Equals(t.Id, toolId, StringComparison.OrdinalIgnoreCase))
            ?? throw new InvalidOperationException("找不到这张工具卡");
        if (string.IsNullOrWhiteSpace(tool.Url))
            throw new InvalidOperationException("本地页面不能生成分享二维码");
        var payload = new JObject
        {
            ["type"] = "tinyshell.link",
            ["version"] = 1,
            ["name"] = tool.Name,
            ["url"] = tool.Url
        };
        return QrPayload(tool.Name, payload.ToString(Formatting.None));
    }

    private JObject PageQr(Tab tab)
    {
        var url = tab.View?.CoreWebView2?.Source ?? "";
        if (!url.StartsWith("http", StringComparison.OrdinalIgnoreCase))
            throw new InvalidOperationException("当前页面不是可分享的在线网址");
        var payload = new JObject
        {
            ["type"] = "tinyshell.link",
            ["version"] = 1,
            ["name"] = tab.Title ?? url,
            ["url"] = url
        };
        return QrPayload(tab.Title ?? "当前页面", payload.ToString(Formatting.None));
    }

    private static JObject QrPayload(string name, string json)
    {
        var hints = new Dictionary<EncodeHintType, object>
        {
            [EncodeHintType.MARGIN] = 4,
            [EncodeHintType.CHARACTER_SET] = "UTF-8"
        };
        var matrix = new MultiFormatWriter().encode(json, BarcodeFormat.QR_CODE, 360, 360, hints);
        using var bitmap = new Bitmap(matrix.Width, matrix.Height, PixelFormat.Format24bppRgb);
        for (var y = 0; y < matrix.Height; y++)
        {
            for (var x = 0; x < matrix.Width; x++)
            {
                bitmap.SetPixel(x, y, matrix[x, y] ? Color.Black : Color.White);
            }
        }

        using var stream = new MemoryStream();
        bitmap.Save(stream, ImageFormat.Png);
        return new JObject
        {
            ["name"] = name,
            ["payload"] = json,
            ["dataUri"] = "data:image/png;base64," + Convert.ToBase64String(stream.ToArray())
        };
    }

    private async Task<JObject> ProbeToolUrlAsync(string rawUrl)
    {
        if (!Uri.TryCreate(rawUrl.Trim(), UriKind.Absolute, out var uri)
            || (uri.Scheme != Uri.UriSchemeHttp && uri.Scheme != Uri.UriSchemeHttps))
            throw new InvalidOperationException("网页地址必须是 http:// 或 https:// 开头的完整链接");

        var host = uri.Host.StartsWith("www.", StringComparison.OrdinalIgnoreCase)
            ? uri.Host.Substring(4)
            : uri.Host;
        var fallbackName = LimitText(host, 40);
        var fallbackIcon = new Uri(uri, "/favicon.ico").AbsoluteUri;

        var result = new JObject
        {
            ["ok"] = false,
            ["url"] = uri.AbsoluteUri,
            ["host"] = uri.Host,
            ["name"] = fallbackName,
            ["description"] = "",
            ["icon"] = fallbackIcon,
            ["color"] = ""
        };

        try
        {
            using var handler = new HttpClientHandler
            {
                AutomaticDecompression = DecompressionMethods.GZip | DecompressionMethods.Deflate,
                AllowAutoRedirect = true
            };
            using var client = new HttpClient(handler) { Timeout = TimeSpan.FromSeconds(8) };
            client.DefaultRequestHeaders.TryAddWithoutValidation("User-Agent", "TinyShell/1.9.0");
            client.DefaultRequestHeaders.TryAddWithoutValidation(
                "Accept", "text/html,application/xhtml+xml;q=0.9,*/*;q=0.8");
            client.DefaultRequestHeaders.TryAddWithoutValidation(
                "Accept-Language", "zh-CN,zh;q=0.9,en;q=0.8");

            using var response = await client.GetAsync(uri, HttpCompletionOption.ResponseHeadersRead);
            if (!response.IsSuccessStatusCode)
            {
                result["error"] = "HTTP " + (int)response.StatusCode + " " + response.ReasonPhrase;
                return result;
            }

            var html = await ReadLimitedTextAsync(response.Content, 512 * 1024);
            var meta = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
            foreach (Match tag in Regex.Matches(html, "<meta\\b[^>]*>", RegexOptions.IgnoreCase))
            {
                var key = HtmlAttr(tag.Value, "property");
                if (key.Length == 0) key = HtmlAttr(tag.Value, "name");
                if (key.Length == 0) continue;
                var content = HtmlAttr(tag.Value, "content");
                if (content.Length == 0 || meta.ContainsKey(key)) continue;
                meta[key] = content;
            }

            var pageTitle = HtmlTagText(html, "title");
            var siteName = meta.TryGetValue("og:site_name", out var site) ? CleanHtmlText(site) : "";
            var displayName = !string.IsNullOrWhiteSpace(siteName) ? siteName : pageTitle;
            if (string.IsNullOrWhiteSpace(displayName)) displayName = fallbackName;
            result["name"] = LimitText(displayName, 40);
            result["title"] = pageTitle;

            var description = meta.TryGetValue("og:description", out var ogDesc)
                ? CleanHtmlText(ogDesc)
                : (meta.TryGetValue("description", out var desc) ? CleanHtmlText(desc) : "");
            result["description"] = LimitText(description, 160);

            var icon = "";
            var iconScore = 0;
            foreach (Match link in Regex.Matches(html, "<link\\b[^>]*>", RegexOptions.IgnoreCase))
            {
                var rel = HtmlAttr(link.Value, "rel").ToLowerInvariant();
                if (rel.IndexOf("icon", StringComparison.Ordinal) < 0) continue;
                var href = HtmlAttr(link.Value, "href");
                if (href.Length == 0 || href.StartsWith("data:", StringComparison.OrdinalIgnoreCase)) continue;
                var score = rel.IndexOf("apple-touch-icon", StringComparison.Ordinal) >= 0
                    ? 3
                    : (rel.IndexOf("shortcut", StringComparison.Ordinal) >= 0 ? 2 : 1);
                if (score > iconScore)
                {
                    iconScore = score;
                    icon = href;
                }
            }

            if (icon.Length > 0)
            {
                try
                {
                    var resolved = new Uri(uri, icon);
                    if (resolved.Scheme == Uri.UriSchemeHttp || resolved.Scheme == Uri.UriSchemeHttps)
                        result["icon"] = resolved.AbsoluteUri;
                }
                catch (UriFormatException)
                {
                    // 相对地址解析失败时保留默认 favicon.ico
                }
            }

            var theme = meta.TryGetValue("theme-color", out var themeRaw)
                ? NormalizeThemeColor(themeRaw)
                : null;
            if (theme != null) result["color"] = theme;
            result["ok"] = true;
        }
        catch (Exception ex)
        {
            result["error"] = LimitText(ex.Message, 160);
            Log.Write("probe url failed: " + uri.AbsoluteUri + " / " + ex.Message);
        }

        return result;
    }

    private static async Task<string> ReadLimitedTextAsync(HttpContent content, int maxBytes)
    {
        using var stream = await content.ReadAsStreamAsync();
        using var memory = new MemoryStream();
        var buffer = new byte[16 * 1024];
        var total = 0;
        while (total < maxBytes)
        {
            var read = await stream.ReadAsync(buffer, 0, Math.Min(buffer.Length, maxBytes - total));
            if (read <= 0) break;
            memory.Write(buffer, 0, read);
            total += read;
        }

        var bytes = memory.ToArray();
        var charset = content.Headers.ContentType?.CharSet?.Trim('"', ' ', '\'');
        if (string.IsNullOrWhiteSpace(charset))
        {
            var head = Encoding.ASCII.GetString(bytes, 0, Math.Min(bytes.Length, 4096));
            var match = Regex.Match(head,
                "charset\\s*=\\s*[\\\"']?([a-zA-Z0-9._-]+)", RegexOptions.IgnoreCase);
            if (match.Success) charset = match.Groups[1].Value;
        }

        Encoding encoding;
        try
        {
            encoding = string.IsNullOrWhiteSpace(charset)
                ? Encoding.UTF8
                : Encoding.GetEncoding(charset!);
        }
        catch (ArgumentException)
        {
            encoding = Encoding.UTF8;
        }

        return encoding.GetString(bytes);
    }

    private static string HtmlTagText(string html, string tag)
    {
        var match = Regex.Match(html,
            "<" + Regex.Escape(tag) + "\\b[^>]*>(.*?)</" + Regex.Escape(tag) + ">",
            RegexOptions.IgnoreCase | RegexOptions.Singleline);
        return match.Success ? CleanHtmlText(match.Groups[1].Value) : "";
    }

    private static string HtmlAttr(string tag, string name)
    {
        var match = Regex.Match(tag,
            "(?<![\\w-])" + Regex.Escape(name) +
            "\\s*=\\s*(\"([^\"]*)\"|'([^']*)'|([^\\s>]+))",
            RegexOptions.IgnoreCase);
        if (!match.Success) return "";
        var raw = match.Groups[2].Success
            ? match.Groups[2].Value
            : match.Groups[3].Success
                ? match.Groups[3].Value
                : match.Groups[4].Value;
        return WebUtility.HtmlDecode(raw).Trim();
    }

    private static string CleanHtmlText(string? value)
    {
        if (string.IsNullOrWhiteSpace(value)) return "";
        var text = Regex.Replace(value, "<[^>]*>", " ");
        text = WebUtility.HtmlDecode(text);
        return Regex.Replace(text, "\\s+", " ").Trim();
    }

    private static string LimitText(string value, int max)
    {
        value = CleanHtmlText(value);
        if (value.Length <= max) return value;
        var cut = value.Substring(0, max);
        var lastSpace = cut.LastIndexOf(' ');
        if (lastSpace > max / 2) cut = cut.Substring(0, lastSpace);
        return cut.TrimEnd(' ', '·', '-', '—', '–') + "…";
    }

    private static string? NormalizeThemeColor(string? raw)
    {
        var value = (raw ?? "").Trim();
        if (value.StartsWith("#", StringComparison.Ordinal))
        {
            var hex = value.Substring(1).Trim();
            if (hex.Length == 3)
                hex = new string(new[] { hex[0], hex[0], hex[1], hex[1], hex[2], hex[2] });
            if (hex.Length == 6 && Regex.IsMatch(hex, "^[0-9A-Fa-f]{6}$"))
                return "#" + hex.ToUpperInvariant();
        }

        var rgb = Regex.Match(value,
            "^rgba?\\s*\\(\\s*(\\d{1,3})\\s*,\\s*(\\d{1,3})\\s*,\\s*(\\d{1,3})",
            RegexOptions.IgnoreCase);
        if (!rgb.Success) return null;

        var parts = new int[3];
        for (var i = 0; i < 3; i++)
        {
            if (!int.TryParse(rgb.Groups[i + 1].Value, out var n) || n < 0 || n > 255) return null;
            parts[i] = n;
        }

        return "#" + string.Join("", parts.Select(n => n.ToString("X2")));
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

        // 卡片级缩放：留空表示跟随全局；范围 0.5–2.0，避免把页面缩成一团。
        var zoomText = ToolText(input, "zoom");
        if (zoomText.Length == 0)
        {
            tool.Zoom = null;
        }
        else
        {
            if (!double.TryParse(zoomText, NumberStyles.Float, CultureInfo.InvariantCulture, out var zoom))
                throw new InvalidOperationException("缩放需要填 0.5 到 2 之间的数字");
            if (zoom < 0.5 || zoom > 2.0)
                throw new InvalidOperationException("缩放范围是 0.5 到 2.0");
            tool.Zoom = Math.Round(zoom, 2);
        }

        // 卡片级注入：CSS 改外观，JS 补行为；两者都留空即视为不注入。
        var injectCss = ToolText(input, "injectCss");
        var injectJs = ToolText(input, "injectJs");
        if (injectCss.Length == 0 && injectJs.Length == 0)
        {
            tool.Inject = null;
        }
        else
        {
            if (injectCss.Length + injectJs.Length > Injection.MaxLength)
                throw new InvalidOperationException($"注入内容不能超过 {Injection.MaxLength} 个字符");
            var runAt = ToolText(input, "injectRunAt");
            tool.Inject = new ToolInjection
            {
                Css = injectCss.Length == 0 ? null : injectCss,
                Js = injectJs.Length == 0 ? null : injectJs,
                RunAt = string.Equals(runAt, "start", StringComparison.OrdinalIgnoreCase) ? "start" : "ready"
            };
        }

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

        // 只有明确带了 space 字段才改归属，旧客户端（Android / Tauri）编辑卡片时不会误清空空间。
        if (input["space"] != null)
        {
            var spaceName = ToolText(input, "space");
            if (spaceName.Length > 20) throw new InvalidOperationException("空间名称不能超过 20 个字符");
            tool.Group = spaceName.Length == 0 ? null : spaceName;
            if (spaceName.Length > 0
                && !candidate.Spaces.Any(s => string.Equals(s.Name, spaceName, StringComparison.Ordinal)))
            {
                candidate.Spaces.Add(new ToolSpace
                {
                    Id = ToolCatalog.NewSpaceId(spaceName, candidate.Spaces),
                    Name = spaceName
                });
            }
        }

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

    private JObject SetToolGroup(string toolId, string group)
    {
        var clean = Regex.Replace((group ?? "").Trim(), @"\s+", " ");
        if (clean.Length > 20) throw new InvalidOperationException("分组名称不能超过 20 个字符");

        var candidate = _catalog.Clone();
        var tool = candidate.Tools.FirstOrDefault(t =>
            string.Equals(t.Id, toolId, StringComparison.OrdinalIgnoreCase));
        if (tool == null) throw new InvalidOperationException("要设置分组的卡片不存在");

        tool.Group = clean.Length == 0 ? null : clean;
        candidate.Save(_toolsSavePath);
        _catalog = ToolCatalog.Load(_toolsSavePath);
        Log.Write($"tool group: {tool.Id} = {clean}");
        return new JObject { ["tools"] = _catalog.ToClientArray(IconDataUri) };
    }

    private JArray BuildSpaces()
    {
        var array = new JArray();
        foreach (var space in _catalog.Spaces)
        {
            var count = _catalog.Tools.Count(t => string.Equals(t.Group, space.Name, StringComparison.Ordinal));
            array.Add(new JObject
            {
                ["id"] = space.Id,
                ["name"] = space.Name,
                ["color"] = space.Color ?? "",
                ["count"] = count
            });
        }
        return array;
    }

    private JObject ListSpaces() => new JObject
    {
        ["spaces"] = BuildSpaces(),
        ["loose"] = _catalog.Tools.Count(t => string.IsNullOrWhiteSpace(t.Group))
    };

    private JObject SaveSpace(JObject input)
    {
        var name = ToolText(input, "name");
        if (name.Length == 0) throw new InvalidOperationException("空间名称不能为空");
        if (name.Length > 20) throw new InvalidOperationException("空间名称不能超过 20 个字符");

        var oldName = ToolText(input, "oldName");
        var color = ToolText(input, "color");
        if (color.Length > 0 && !Regex.IsMatch(color, "^#[0-9A-Fa-f]{6}$"))
            throw new InvalidOperationException("颜色必须是 #RRGGBB 格式");

        var candidate = _catalog.Clone();
        var target = candidate.Spaces.FirstOrDefault(s => string.Equals(s.Name, oldName, StringComparison.Ordinal))
            ?? candidate.Spaces.FirstOrDefault(s => string.Equals(s.Name, name, StringComparison.Ordinal));
        var conflict = candidate.Spaces.FirstOrDefault(s =>
            string.Equals(s.Name, name, StringComparison.Ordinal) && !ReferenceEquals(s, target));
        if (conflict != null) throw new InvalidOperationException("已经有同名空间");

        if (target == null)
        {
            candidate.Spaces.Add(new ToolSpace
            {
                Id = ToolCatalog.NewSpaceId(name, candidate.Spaces),
                Name = name,
                Color = color.Length == 0 ? null : color
            });
        }
        else
        {
            var previous = target.Name;
            target.Name = name;
            target.Color = color.Length == 0 ? null : color;
            if (!string.Equals(previous, name, StringComparison.Ordinal))
            {
                foreach (var tool in candidate.Tools)
                {
                    if (string.Equals(tool.Group, previous, StringComparison.Ordinal)) tool.Group = name;
                }
            }
        }

        candidate.Validate();
        candidate.Save(_toolsSavePath);
        _catalog = ToolCatalog.Load(_toolsSavePath);
        Log.Write($"space saved: {oldName} -> {name}");
        return new JObject
        {
            ["tools"] = _catalog.ToClientArray(IconDataUri),
            ["spaces"] = BuildSpaces(),
            ["loose"] = _catalog.Tools.Count(t => string.IsNullOrWhiteSpace(t.Group))
        };
    }

    private JObject DeleteSpace(string name)
    {
        if (string.IsNullOrWhiteSpace(name)) throw new InvalidOperationException("deleteSpace 需要一个空间名称");
        var candidate = _catalog.Clone();
        var target = candidate.Spaces.FirstOrDefault(s => string.Equals(s.Name, name, StringComparison.Ordinal))
            ?? throw new InvalidOperationException("空间不存在，可能已被删除");
        candidate.Spaces.Remove(target);
        foreach (var tool in candidate.Tools)
        {
            if (string.Equals(tool.Group, name, StringComparison.Ordinal)) tool.Group = null;
        }

        candidate.Save(_toolsSavePath);
        _catalog = ToolCatalog.Load(_toolsSavePath);
        Log.Write($"space deleted: {name}");
        return new JObject
        {
            ["tools"] = _catalog.ToClientArray(IconDataUri),
            ["spaces"] = BuildSpaces(),
            ["loose"] = _catalog.Tools.Count(t => string.IsNullOrWhiteSpace(t.Group))
        };
    }

    private JObject ReorderSpaces(string[] names)
    {
        if (names.Length == 0) throw new InvalidOperationException("reorderSpaces 需要空间名称列表");
        var candidate = _catalog.Clone();
        var byName = candidate.Spaces.ToDictionary(s => s.Name, StringComparer.Ordinal);
        var ordered = new List<ToolSpace>();
        foreach (var name in names)
        {
            if (name != null && byName.TryGetValue(name, out var space) && !ordered.Contains(space)) ordered.Add(space);
        }
        foreach (var space in candidate.Spaces)
        {
            if (!ordered.Contains(space)) ordered.Add(space);
        }

        candidate.Spaces = ordered;
        candidate.Save(_toolsSavePath);
        _catalog = ToolCatalog.Load(_toolsSavePath);
        return new JObject { ["spaces"] = BuildSpaces() };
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

    // ───────────────────────── 工作区 / 工具包 / 备份 / 便携 ─────────────────────────

    private static readonly string[] KnownPermissions =
    {
        "camera", "microphone", "clipboard", "notifications", "geolocation", "sensors", "other"
    };

    private JObject PermissionView()
    {
        var view = new JObject();
        foreach (var key in KnownPermissions)
        {
            var value = _ui.Permissions.TryGetValue(key, out var saved) ? saved : "ask";
            if (value != "allow" && value != "deny") value = "ask";
            view[key] = value;
        }
        var sites = new List<Dictionary<string, object?>>();
        foreach (var host in _ui.SitePermissions.Keys.OrderBy(k => k, StringComparer.OrdinalIgnoreCase))
        {
            var rules = _ui.SitePermissions[host];
            if (rules == null) continue;
            foreach (var key in KnownPermissions)
            {
                if (!rules.TryGetValue(key, out var policy)) continue;
                if (policy != "allow" && policy != "deny" && policy != "ask") continue;
                sites.Add(new Dictionary<string, object?>
                {
                    ["host"] = host,
                    ["key"] = key,
                    ["policy"] = policy
                });
            }
        }
        view["sites"] = JArray.FromObject(sites);
        view["audit"] = JArray.FromObject((_ui.PermissionAudit ?? new List<PermissionAuditEntry>())
            .Take(12)
            .Select(a => new Dictionary<string, object?>
            {
                ["at"] = a.At,
                ["host"] = a.Host,
                ["key"] = a.Key,
                ["policy"] = a.Policy,
                ["result"] = a.Result,
                ["source"] = a.Source
            }).ToList());
        return view;
    }

    private JObject SavePermissions(JObject input)
    {
        foreach (var key in KnownPermissions)
        {
            var token = input[key];
            if (token == null || token.Type == JTokenType.Null) continue;
            var value = token.ToString().Trim().ToLowerInvariant();
            if (value != "ask" && value != "allow" && value != "deny")
                throw new InvalidOperationException("权限策略只能是 ask、allow 或 deny");
            _ui.Permissions[key] = value;
        }

        if (input["clearAudit"]?.ToObject<bool>() == true)
            _ui.PermissionAudit.Clear();

        if (input["sites"] is JArray sites)
        {
            var rebuilt = new Dictionary<string, Dictionary<string, string>>(StringComparer.OrdinalIgnoreCase);
            foreach (var token in sites)
            {
                if (token is not JObject row) continue;
                var host = NormalizePermissionHost(row["host"]?.ToString());
                var key = (row["key"]?.ToString() ?? "").Trim().ToLowerInvariant();
                var policy = (row["policy"]?.ToString() ?? "").Trim().ToLowerInvariant();
                if (host.Length == 0 || !KnownPermissions.Contains(key)) continue;
                if (policy != "ask" && policy != "allow" && policy != "deny") continue;
                if (!rebuilt.TryGetValue(host, out var rules))
                {
                    rules = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
                    rebuilt[host] = rules;
                }
                rules[key] = policy;
            }
            _ui.SitePermissions = rebuilt;
        }

        _uiStore.Save(_ui);
        return PermissionView();
    }

    private Dictionary<string, object?> FeatureState() => new()
    {
        ["clipboardCapture"] = _ui.ClipboardCapture,
        ["portable"] = ShellPaths.Portable,
        ["dataDir"] = _dataDir,
        ["canPortable"] = !ShellPaths.Portable,
        ["workspaces"] = _workspaces.Load().Count,
        ["packageSources"] = _packages.Sources().Count,
        ["activeTool"] = _active?.Tool?.Id,
        ["recent"] = _ui.RecentToolIds ?? new List<string>(),
        ["downloads"] = _downloads.Count,
        ["downloadDir"] = DownloadDir()
    };

    private JObject StoreView()
    {
        var installed = _catalog.Tools.ToDictionary(t => t.Id, StringComparer.OrdinalIgnoreCase);
        var items = new List<Dictionary<string, object?>>();
        foreach (var item in _discovery.Items)
        {
            items.Add(new Dictionary<string, object?>
            {
                ["id"] = item.Id,
                ["name"] = item.Name,
                ["description"] = item.Description ?? "",
                ["url"] = item.Url ?? "",
                ["category"] = item.Category ?? "其他",
                ["color"] = item.Color ?? "#4F9BFF",
                ["tags"] = item.Tags,
                ["installed"] = installed.ContainsKey(item.Id)
            });
        }
        return new JObject
        {
            ["items"] = JArray.FromObject(items),
            ["categories"] = JArray.FromObject(_discovery.Items
                .Select(i => i.Category ?? "其他")
                .Distinct(StringComparer.OrdinalIgnoreCase)
                .OrderBy(i => i, StringComparer.OrdinalIgnoreCase)
                .ToList())
        };
    }

    private JObject InstallStoreItem(string storeId)
    {
        var item = _discovery.Items.FirstOrDefault(i =>
            string.Equals(i.Id, storeId, StringComparison.OrdinalIgnoreCase));
        if (item == null) throw new InvalidOperationException("商店里没有这个工具");
        if (string.IsNullOrWhiteSpace(item.Url))
            throw new InvalidOperationException("这个商店条目还没有地址");

        var existing = _catalog.Tools.FirstOrDefault(t =>
            string.Equals(t.Id, item.Id, StringComparison.OrdinalIgnoreCase) ||
            string.Equals(t.Url, item.Url, StringComparison.OrdinalIgnoreCase));
        if (existing != null)
        {
            return new JObject
            {
                ["installed"] = true,
                ["already"] = true,
                ["tool"] = JObject.FromObject(existing),
                ["tools"] = _catalog.ToClientArray(IconDataUri)
            };
        }

        if (!Uri.TryCreate(item.Url, UriKind.Absolute, out var uri) ||
            (uri.Scheme != Uri.UriSchemeHttp && uri.Scheme != Uri.UriSchemeHttps))
            throw new InvalidOperationException("商店工具地址必须是 http 或 https");

        var tool = new ToolDefinition
        {
            Id = item.Id,
            Name = item.Name,
            Description = item.Description,
            Url = item.Url,
            Color = item.Color,
            Badge = "商店",
            Group = item.Category
        };
        var candidate = _catalog.Clone();
        candidate.Tools.Add(tool);
        candidate.Validate();
        candidate.Save(_toolsSavePath);
        _catalog = ToolCatalog.Load(_toolsSavePath);
        Log.Write("store install: " + tool.Id);
        return new JObject
        {
            ["installed"] = true,
            ["already"] = false,
            ["id"] = tool.Id,
            ["name"] = tool.Name,
            ["tools"] = _catalog.ToClientArray(IconDataUri)
        };
    }

    private JObject SceneView()
    {
        var installedIds = _catalog.Tools.Select(t => t.Id).ToHashSet(StringComparer.OrdinalIgnoreCase);
        var items = new List<Dictionary<string, object?>>();
        foreach (var scene in _discovery.Scenes)
        {
            var resolved = scene.ToolIds
                .Select(id => id.StartsWith("store:", StringComparison.OrdinalIgnoreCase) ? id.Substring(6) : id)
                .ToList();
            var ready = resolved.Count(id => installedIds.Contains(id));
            items.Add(new Dictionary<string, object?>
            {
                ["id"] = scene.Id,
                ["name"] = scene.Name,
                ["description"] = scene.Description ?? "",
                ["color"] = scene.Color ?? "#2DD4BF",
                ["total"] = resolved.Count,
                ["ready"] = ready,
                ["toolIds"] = resolved
            });
        }
        return new JObject { ["items"] = JArray.FromObject(items) };
    }

    private JObject OpenScene(string sceneId)
    {
        var scene = _discovery.Scenes.FirstOrDefault(s =>
            string.Equals(s.Id, sceneId, StringComparison.OrdinalIgnoreCase));
        if (scene == null) throw new InvalidOperationException("没有这个场景");

        var opened = new List<string>();
        var missing = new List<string>();
        foreach (var rawId in scene.ToolIds)
        {
            var id = rawId.StartsWith("store:", StringComparison.OrdinalIgnoreCase)
                ? rawId.Substring(6)
                : rawId;
            var tool = _catalog.Tools.FirstOrDefault(t =>
                string.Equals(t.Id, id, StringComparison.OrdinalIgnoreCase));
            if (tool == null)
            {
                missing.Add(id);
                continue;
            }
            OpenTool(tool);
            opened.Add(tool.Id);
        }
        return new JObject
        {
            ["id"] = scene.Id,
            ["opened"] = opened.Count,
            ["missing"] = JArray.FromObject(missing)
        };
    }


    private static List<Dictionary<string, object?>> WorkspaceList(List<WorkspaceSnapshot> list) =>
        list.Select(item => new Dictionary<string, object?>
        {
            ["id"] = item.Id,
            ["name"] = item.Name,
            ["count"] = item.Tabs.Count,
            ["createdAt"] = item.CreatedAt.ToString("yyyy-MM-dd HH:mm")
        }).ToList();

    private JObject WorkspaceView()
    {
        var list = _workspaces.Load();
        return new JObject        {
            ["items"] = JArray.FromObject(WorkspaceList(list))
        };
    }

    private JObject SaveWorkspace(string name)
    {
        var snapshot = new WorkspaceSnapshot
        {
            Name = name.Trim(),
            CreatedAt = DateTime.Now
        };
        foreach (var tab in _tabs)
        {
            if (tab.Kind == TabKind.Home) continue;
            if (ReferenceEquals(tab, _active)) snapshot.ActiveIndex = snapshot.Tabs.Count;
            var url = tab.Tool?.Url;
            if (tab.View?.CoreWebView2 != null)
            {
                try
                {
                    var source = tab.View.CoreWebView2.Source;
                    if (source.StartsWith("http://", StringComparison.OrdinalIgnoreCase)
                        || source.StartsWith("https://", StringComparison.OrdinalIgnoreCase))
                        url = source;
                }
                catch { }
            }
            snapshot.Tabs.Add(new WorkspaceTab
            {
                Kind = tab.Kind.ToString(),
                ToolId = tab.Tool?.Id,
                Url = url,
                Title = tab.Title,
                Profile = tab.Profile
            });
        }

        if (snapshot.Tabs.Count == 0)
            throw new InvalidOperationException("当前没有可保存的工具标签");
        if (snapshot.Name.Length > 60) snapshot.Name = snapshot.Name.Substring(0, 60);

        var list = _workspaces.Load();
        var existing = list.FirstOrDefault(w =>
            string.Equals(w.Name, snapshot.Name, StringComparison.OrdinalIgnoreCase));
        if (existing != null)
        {
            snapshot.Id = existing.Id;
            existing.Tabs = snapshot.Tabs;
            existing.ActiveIndex = snapshot.ActiveIndex;
            existing.CreatedAt = snapshot.CreatedAt;
        }
        else
        {
            snapshot.Id = WorkspaceStore.NewId();
            list.Add(snapshot);
        }
        _workspaces.Save(list);
        Log.Write($"workspace saved: {snapshot.Name} / {snapshot.Tabs.Count} tabs");
        return new JObject
        {
            ["name"] = snapshot.Name,
            ["count"] = snapshot.Tabs.Count,
            ["items"] = JArray.FromObject(WorkspaceList(list))
        };
    }

    private async Task<JObject> OpenWorkspaceAsync(string id)
    {
        var snapshot = _workspaces.Load().FirstOrDefault(w =>
            string.Equals(w.Id, id, StringComparison.OrdinalIgnoreCase));
        if (snapshot == null) throw new InvalidOperationException("工作区不存在，可能已被删除");

        _loadingWorkspace = true;
        try
        {
            foreach (var tab in _tabs.Where(t => t.Kind != TabKind.Home).ToList())
                CloseTab(tab);

            var restored = new List<Tab?>();
            foreach (var item in snapshot.Tabs)
            {
                Tab? tab = null;
                try
                {
                    ToolDefinition? tool = null;
                    if (!string.IsNullOrWhiteSpace(item.ToolId))
                        tool = _catalog.Tools.FirstOrDefault(t =>
                            string.Equals(t.Id, item.ToolId, StringComparison.OrdinalIgnoreCase));

                    if (tool != null)
                        tab = await CreateToolTabAsync(tool, false, item.Profile);
                    else if (!string.IsNullOrWhiteSpace(item.Url))
                        tab = await OpenUrlTabAsync(item.Url!, item.Title, item.Profile, false);
                }
                catch (Exception ex)
                {
                    Log.Write("workspace tab failed: " + ex.Message);
                }
                restored.Add(tab);
            }

            var active = snapshot.ActiveIndex >= 0 && snapshot.ActiveIndex < restored.Count
                ? restored[snapshot.ActiveIndex]
                : restored.LastOrDefault(t => t != null);
            if (active != null) SelectTab(active);
            Log.Write($"workspace opened: {snapshot.Name} / {restored.Count(t => t != null)} tabs");
            return new JObject
            {
                ["name"] = snapshot.Name,
                ["opened"] = restored.Count(t => t != null),
                ["skipped"] = snapshot.Tabs.Count - restored.Count(t => t != null),
                ["tools"] = _catalog.ToClientArray(IconDataUri)
            };
        }
        finally
        {
            _loadingWorkspace = false;
        }
    }

    private JObject DeleteWorkspace(string id)
    {
        var list = _workspaces.Load();
        var item = list.FirstOrDefault(w => string.Equals(w.Id, id, StringComparison.OrdinalIgnoreCase));
        if (item == null) throw new InvalidOperationException("工作区不存在");
        list.Remove(item);
        _workspaces.Save(list);
        return new JObject { ["items"] = JArray.FromObject(WorkspaceList(list)) };
    }

    private JObject ImportToolPackageDialog()
    {
        using var dialog = new OpenFileDialog
        {
            Title = "导入工具包",
            Filter = "小壳工具包 (*.tinytools;*.json)|*.tinytools;*.json|所有文件 (*.*)|*.*"
        };
        if (dialog.ShowDialog(this) != DialogResult.OK)
            return new JObject { ["canceled"] = true };
        var imported = _packages.Import(dialog.FileName, false);
        return MergeImported(imported.Manifest, imported.Tools, Path.GetFileName(dialog.FileName));
    }

    private JObject ExportToolPackageDialog(string? toolId)
    {
        var tools = string.IsNullOrWhiteSpace(toolId)
            ? _catalog.Tools.ToList()
            : _catalog.Tools.Where(t => string.Equals(t.Id, toolId, StringComparison.OrdinalIgnoreCase)).ToList();
        if (tools.Count == 0) throw new InvalidOperationException("没有可导出的工具");

        var packageName = string.IsNullOrWhiteSpace(toolId)
            ? _config.DisplayTitle + " 工具包"
            : tools[0].Name;
        using var dialog = new SaveFileDialog
        {
            Title = "导出工具包",
            Filter = "小壳工具包 (*.tinytools)|*.tinytools",
            DefaultExt = "tinytools",
            AddExtension = true,
            OverwritePrompt = true,
            FileName = SafeFileName(packageName) + ".tinytools",
            InitialDirectory = Environment.GetFolderPath(Environment.SpecialFolder.DesktopDirectory)
        };
        if (dialog.ShowDialog(this) != DialogResult.OK)
            return new JObject { ["canceled"] = true };

        var path = _packages.Export(tools, dialog.FileName, packageName, ResolveIconPath);
        return new JObject
        {
            ["canceled"] = false,
            ["path"] = path,
            ["count"] = tools.Count,
            ["size"] = new FileInfo(path).Length
        };
    }

    private JObject MergeImported(ToolPackageManifest manifest, List<ToolDefinition> imported, string source)
    {
        var candidate = _catalog.Clone();
        var added = 0;
        var updated = 0;
        foreach (var sourceTool in imported)
        {
            var id = sourceTool.Id;
            var existing = candidate.Tools.FirstOrDefault(t =>
                string.Equals(t.Id, id, StringComparison.OrdinalIgnoreCase));
            if (existing != null)
            {
                var index = candidate.Tools.IndexOf(existing);
                candidate.Tools[index] = sourceTool;
                updated++;
            }
            else
            {
                if (string.IsNullOrWhiteSpace(sourceTool.Id)
                    || candidate.Tools.Any(t => string.Equals(t.Id, sourceTool.Id, StringComparison.OrdinalIgnoreCase)))
                    sourceTool.Id = NewToolId(sourceTool.Name, candidate);
                sourceTool.Partition = sourceTool.Id;
                candidate.Tools.Add(sourceTool);
                added++;
            }
        }

        candidate.Validate();
        candidate.Save(_toolsSavePath);
        _catalog = ToolCatalog.Load(_toolsSavePath);
        RefreshHomeAfterSync();
        Log.Write($"tool package merged: {manifest.Name} +{added} ~{updated}");
        return new JObject
        {
            ["canceled"] = false,
            ["name"] = manifest.Name,
            ["source"] = source,
            ["added"] = added,
            ["updated"] = updated,
            ["total"] = _catalog.Tools.Count,
            ["tools"] = _catalog.ToClientArray(IconDataUri)
        };
    }

    private async Task<JObject> SyncToolPackagesAsync()
    {
        var sources = _packages.Sources();
        if (sources.Count == 0) throw new InvalidOperationException("还没有订阅源。先用“从链接导入”添加一个。");
        var added = 0;
        var updated = 0;
        var errors = new List<string>();
        foreach (var source in sources)
        {
            try
            {
                var imported = await _packages.ImportUrlAsync(source.Url, false);
                var result = MergeImported(imported.Manifest, imported.Tools, source.Url);
                added += result["added"]?.ToObject<int>() ?? 0;
                updated += result["updated"]?.ToObject<int>() ?? 0;
            }
            catch (Exception ex)
            {
                errors.Add(source.Url + "：" + ex.Message);
                _packages.RememberSource(source.Url,
                    new ToolPackageManifest { Name = source.Name }, 0, ex.Message);
            }
        }

        return new JObject
        {
            ["added"] = added,
            ["updated"] = updated,
            ["errors"] = JArray.FromObject(errors),
            ["sources"] = JArray.FromObject(_packages.Sources()),
            ["tools"] = _catalog.ToClientArray(IconDataUri)
        };
    }

    private async Task CacheOnlineToolAsync(Tab tab)
    {
        try
        {
            var tool = tab.Tool;
            if (tool == null || tab.View?.CoreWebView2 == null) return;
            var source = tab.View.CoreWebView2.Source ?? "";
            if (!source.StartsWith("http", StringComparison.OrdinalIgnoreCase)) return;
            await Task.Delay(900);
            if (tab.View?.CoreWebView2 == null) return;
            if (!string.Equals(tab.View.CoreWebView2.Source, source, StringComparison.OrdinalIgnoreCase)) return;

            var core = tab.View.CoreWebView2;
            var raw = await core.ExecuteScriptAsync(LoadReadabilityScript() + "\n" + OfflineCaptureScript);
            var result = ParseScriptObject(raw);
            if (result?["ok"]?.ToObject<bool>() != true) return;
            var content = result["content"]?.ToString() ?? "";
            if (content.Length < 20) return;

            var folder = Path.Combine(OfflineCacheRoot, SafeFileName(tool.Id));
            Directory.CreateDirectory(folder);
            var title = (result["title"]?.ToString() ?? tab.Title).Trim();
            var url = result["url"]?.ToString() ?? source;
            var html = BuildOfflineHtml(title, url, result["byline"]?.ToString() ?? "", content);
            File.WriteAllText(Path.Combine(folder, "index.html"), html, new System.Text.UTF8Encoding(false));
            var meta = new JObject
            {
                ["id"] = tool.Id,
                ["name"] = tool.Name,
                ["title"] = title,
                ["url"] = url,
                ["at"] = DateTime.Now.ToString("yyyy-MM-dd HH:mm"),
                ["bytes"] = new FileInfo(Path.Combine(folder, "index.html")).Length
            };
            File.WriteAllText(Path.Combine(folder, "meta.json"),
                meta.ToString(Formatting.None), new System.Text.UTF8Encoding(false));
            Log.Write("offline cache: " + tool.Id);
        }
        catch (Exception ex)
        {
            Log.Write("offline cache failed: " + ex.Message);
        }
    }

    private string OfflineCacheRoot => Path.Combine(_webRoot, "offline", "cache");

    private JObject ListOfflineCache()
    {
        var items = new List<Dictionary<string, object?>>();
        var root = OfflineCacheRoot;
        if (Directory.Exists(root))
        {
            foreach (var dir in Directory.GetDirectories(root))
            {
                var metaPath = Path.Combine(dir, "meta.json");
                var htmlPath = Path.Combine(dir, "index.html");
                if (!File.Exists(metaPath) || !File.Exists(htmlPath)) continue;
                try
                {
                    var meta = JObject.Parse(File.ReadAllText(metaPath));
                    items.Add(new Dictionary<string, object?>
                    {
                        ["id"] = meta["id"]?.ToString() ?? Path.GetFileName(dir),
                        ["name"] = meta["name"]?.ToString() ?? "离线副本",
                        ["title"] = meta["title"]?.ToString() ?? "",
                        ["url"] = meta["url"]?.ToString() ?? "",
                        ["at"] = meta["at"]?.ToString() ?? "",
                        ["bytes"] = meta["bytes"]?.ToObject<long>() ?? new FileInfo(htmlPath).Length
                    });
                }
                catch { }
            }
        }
        return new JObject { ["items"] = JArray.FromObject(items.OrderByDescending(i => (string?)i["at"] ?? "").ToList()) };
    }

    private JObject OpenOfflineCache(string toolId)
    {
        var folder = Path.Combine(OfflineCacheRoot, SafeFileName(toolId));
        var html = Path.Combine(folder, "index.html");
        if (!File.Exists(html)) throw new InvalidOperationException("这个工具还没有离线副本，先联网打开一次");
        var meta = File.Exists(Path.Combine(folder, "meta.json"))
            ? JObject.Parse(File.ReadAllText(Path.Combine(folder, "meta.json")))
            : new JObject();
        var tool = new ToolDefinition
        {
            Id = "cache-" + toolId,
            Name = meta["name"]?.ToString() ?? "离线副本",
            Description = "离线副本 · " + (meta["at"]?.ToString() ?? ""),
            Path = "offline/cache/" + SafeFileName(toolId) + "/index.html",
            Partition = "cache-" + toolId,
            Color = "#F5CF87"
        };
        OpenTool(tool);
        return new JObject { ["id"] = tool.Id, ["name"] = tool.Name };
    }

    private async Task<JObject> SaveOfflineAsync(Tab caller)
    {
        var target = caller.Tool != null ? caller : _active;
        if (target == null || target.Kind != TabKind.Online || target.View?.CoreWebView2 == null)
            throw new InvalidOperationException("先打开一个在线工具页，再收藏");
        var core = target.View.CoreWebView2;
        var script = LoadReadabilityScript() + "\n" + OfflineCaptureScript;
        var raw = await core.ExecuteScriptAsync(script);
        var result = ParseScriptObject(raw);
        if (result?["ok"]?.ToObject<bool>() != true)
            throw new InvalidOperationException(
                result?["error"]?.ToString() ?? "这个页面没有可收藏的正文");

        var title = (result["title"]?.ToString() ?? target.Title).Trim();
        if (title.Length == 0) title = "离线收藏";
        if (title.Length > 40) title = title.Substring(0, 40);
        var content = result["content"]?.ToString() ?? "";
        if (content.Length == 0) throw new InvalidOperationException("页面正文为空");

        var slug = SafeFileName(title);
        var id = "offline-" + slug + "-" + DateTime.Now.ToString("MMddHHmm");
        id = Regex.Replace(id, "[^A-Za-z0-9_-]", "-");
        if (id.Length > 48) id = id.Substring(0, 48);
        var folder = Path.Combine(_webRoot, "offline", id);
        var relative = "offline/" + id + "/index.html";
        Directory.CreateDirectory(folder);
        var html = BuildOfflineHtml(title, result["url"]?.ToString() ?? "", result["byline"]?.ToString() ?? "", content);
        var path = Path.Combine(folder, "index.html");
        File.WriteAllText(path, html, new System.Text.UTF8Encoding(false));

        var tool = new ToolDefinition
        {
            Id = id,
            Name = title,
            Description = "离线收藏 · " + (result["url"]?.ToString() ?? ""),
            Path = relative,
            Partition = id,
            Color = "#2DD4BF"
        };
        var candidate = _catalog.Clone();
        candidate.Tools.Add(tool);
        candidate.Validate();
        candidate.Save(_toolsSavePath);
        _catalog = ToolCatalog.Load(_toolsSavePath);
        Log.Write($"offline saved: {relative}");
        return new JObject
        {
            ["id"] = id,
            ["title"] = title,
            ["path"] = relative,
            ["bytes"] = new FileInfo(path).Length,
            ["tools"] = _catalog.ToClientArray(IconDataUri)
        };
    }

    private static string BuildOfflineHtml(string title, string url, string byline, string content)
    {
        var safeTitle = System.Security.SecurityElement.Escape(title) ?? "";
        var safeUrl = System.Security.SecurityElement.Escape(url) ?? "";
        var safeByline = System.Security.SecurityElement.Escape(byline) ?? "";
        return """
            <!doctype html><html lang="zh-CN"><head><meta charset="utf-8">
            <meta name="viewport" content="width=device-width,initial-scale=1">
            <title>__TITLE__</title>
            <style>
              html,body { margin:0; background:#0c0f13; color:#dbe2ea; }
              main { max-width:760px; margin:0 auto; padding:56px 26px 96px;
                font:18px/1.85 "Segoe UI","Microsoft YaHei UI","PingFang SC",sans-serif; }
              header { padding-bottom:24px; margin-bottom:30px; border-bottom:1px solid #27313b; }
              h1 { margin:0; color:#f2f5f8; font-size:34px; line-height:1.28; letter-spacing:-.02em; }
              .meta { margin-top:12px; color:#7f8b99; font:12px/1.5 "Cascadia Mono",Consolas,monospace; }
              .meta a { color:#5eead4; text-decoration:none; }
              h2 { margin:2em 0 .7em; color:#f2f5f8; font-size:24px; }
              h3 { margin:1.7em 0 .5em; color:#e6edf3; font-size:20px; }
              p { margin:0 0 1.15em; }
              a { color:#5eead4; text-decoration:none; border-bottom:1px solid rgba(94,234,212,.35); }
              img { max-width:100%; height:auto; border-radius:6px; }
              blockquote { margin:1.6em 0; padding:2px 0 2px 18px; border-left:2px solid #2dd4bf; color:#9aa6b4; }
              pre { overflow:auto; padding:14px 16px; border:1px solid #26303a; border-radius:8px; background:#11161c;
                font:13px/1.6 "Cascadia Mono",Consolas,monospace; }
              code { color:#b7f7ec; font-family:"Cascadia Mono",Consolas,monospace; }
              li { margin-bottom:.45em; }
            </style></head><body><main><header><h1>__TITLE__</h1>
            <div class="meta">__BYLINE____SEP__<a href="__URL__">__URL__</a></div></header>
            <article>__CONTENT__</article></main></body></html>
            """
            .Replace("__TITLE__", safeTitle)
            .Replace("__BYLINE__", safeByline)
            .Replace("__SEP__", safeByline.Length > 0 && safeUrl.Length > 0 ? " · " : "")
            .Replace("__URL__", safeUrl)
            .Replace("__CONTENT__", content);
    }

    private const string OfflineCaptureScript = """
        (function () {
          try {
            if (!window.Readability) return { ok: false, error: "Readability 没有加载" };
            var article = new window.Readability(document.cloneNode(true), {
              charThreshold: 0, keepClasses: false
            }).parse();
            if (!article || !article.content) return { ok: false, error: "这个页面没有可读正文" };
            return {
              ok: true,
              title: article.title || document.title || "",
              byline: article.byline || "",
              content: article.content,
              url: location.href
            };
          } catch (e) {
            return { ok: false, error: String((e && e.message) || e) };
          }
        })()
        """;

    private static JObject? ParseScriptObject(string raw)
    {
        try
        {
            var token = JToken.Parse(raw);
            if (token.Type == JTokenType.String) token = JToken.Parse(token.ToString());
            return token as JObject;
        }
        catch
        {
            return null;
        }
    }

    private JObject BackupNow()
    {
        var answer = MessageBox.Show(this,
            "备份会保存工具卡片、工作区和设置。\n\n是否同时包含网页登录态？\n包含登录态体积会明显变大，恢复后需要重启小壳。",
            "一键备份", MessageBoxButtons.YesNoCancel, MessageBoxIcon.Question);
        if (answer == DialogResult.Cancel) return new JObject { ["canceled"] = true };
        var includeProfiles = answer == DialogResult.Yes;

        using var dialog = new SaveFileDialog
        {
            Title = "保存小壳备份",
            Filter = "小壳备份 (*.tinyshell-backup.zip)|*.tinyshell-backup.zip",
            DefaultExt = "zip",
            AddExtension = true,
            OverwritePrompt = true,
            FileName = "小壳备份-" + DateTime.Now.ToString("yyyyMMdd-HHmm") + ".tinyshell-backup.zip",
            InitialDirectory = Environment.GetFolderPath(Environment.SpecialFolder.DesktopDirectory)
        };
        if (dialog.ShowDialog(this) != DialogResult.OK)
            return new JObject { ["canceled"] = true };

        var result = BackupService.Create(_dataDir, _appId, Program.VersionText(),
            dialog.FileName, includeProfiles);
        return new JObject
        {
            ["canceled"] = false,
            ["path"] = result.Path,
            ["size"] = result.Size,
            ["files"] = result.Files,
            ["includesProfiles"] = result.IncludesProfiles
        };
    }

    private JObject RestoreNow()
    {
        using var dialog = new OpenFileDialog
        {
            Title = "选择小壳备份",
            Filter = "小壳备份 (*.tinyshell-backup.zip;*.zip)|*.tinyshell-backup.zip;*.zip|所有文件 (*.*)|*.*"
        };
        if (dialog.ShowDialog(this) != DialogResult.OK)
            return new JObject { ["canceled"] = true };
        if (MessageBox.Show(this,
                "恢复会覆盖当前工具卡片、工作区和设置。\n当前数据不会自动另存，确定继续吗？",
                "恢复备份", MessageBoxButtons.YesNo, MessageBoxIcon.Warning) != DialogResult.Yes)
            return new JObject { ["canceled"] = true };

        var result = BackupService.Restore(dialog.FileName, _dataDir, _appId);
        _catalog = ToolCatalog.Load(_toolsSavePath);
        _ui = _uiStore.Load();
        RefreshHomeAfterSync();
        return new JObject
        {
            ["canceled"] = false,
            ["files"] = result.Files,
            ["skipped"] = result.Skipped,
            ["warnings"] = JArray.FromObject(result.Warnings),
            ["restart"] = result.IncludesProfiles,
            ["tools"] = _catalog.ToClientArray(IconDataUri)
        };
    }

    private JObject EnablePortable()
    {
        if (ShellPaths.Portable)
            return new JObject { ["already"] = true, ["dataDir"] = ShellPaths.DataRoot };

        var flag = Path.Combine(ShellPaths.ExeDir, "portable.flag");
        var targetRoot = Path.Combine(ShellPaths.ExeDir, "data");
        var targetApp = Path.Combine(targetRoot, "apps", _appId);
        Directory.CreateDirectory(targetApp);
        File.WriteAllText(flag, "TinyShell portable mode" + Environment.NewLine);

        var copied = 0;
        var candidate = _catalog.Clone();
        candidate.Save(Path.Combine(targetApp, "tools.json"));
        copied++;
        foreach (var name in new[]
        {
            "window.json", "tabs.json", "intro.json", "workspaces.json",
            "toolpackages.json", "sync.json", "sync-state.json", "ui.json"
        })
        {
            var source = Path.Combine(_dataDir, name);
            if (!File.Exists(source)) continue;
            File.Copy(source, Path.Combine(targetApp, name), true);
            copied++;
        }

        Log.Write("portable mode enabled: " + targetRoot);
        return new JObject
        {
            ["enabled"] = true,
            ["flag"] = flag,
            ["dataDir"] = targetRoot,
            ["copied"] = copied,
            ["restart"] = true
        };
    }

    private void ReloadHomePage()
    {
        var home = _tabs.FirstOrDefault(t => t.Kind == TabKind.Home);
        try { home?.View?.CoreWebView2?.Reload(); } catch { }
    }

    private JObject ExportSingleExe(ToolDefinition tool)
    {
        if (string.IsNullOrWhiteSpace(tool.Url) && string.IsNullOrWhiteSpace(tool.Path))
            throw new InvalidOperationException("这张卡片没有可导出的网址或本地页面");

        using var options = new ExportOptionsForm(tool.Name, 1100, 800);
        if (options.ShowDialog(this) != DialogResult.OK)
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

        options.Apply(payload);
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

    private void OnOpenFileRequested(string toolId, string filePath)
    {
        try
        {
            if (!_started || !IsHandleCreated)
            {
                _pendingOpenId = string.IsNullOrWhiteSpace(toolId) ? null : toolId;
                _pendingOpenFile = filePath;
                Log.Write("ipc open-file queued: " + toolId + " / " + filePath);
                return;
            }

            BeginInvoke(new Action(() =>
            {
                ShowFromHidden();
                var tool = string.IsNullOrWhiteSpace(toolId)
                    ? null
                    : _catalog.Tools.FirstOrDefault(t =>
                        string.Equals(t.Id, toolId, StringComparison.OrdinalIgnoreCase));
                if (tool != null) OpenTool(tool, null, filePath);
                else ChooseToolForFile(filePath);
                Log.Write("ipc open-file: " + filePath);
            }));
        }
        catch (Exception ex)
        {
            Log.Write("ipc open-file failed: " + ex.Message);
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
        if (_splitTab != null) LayoutViews();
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

