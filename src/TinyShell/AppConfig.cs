using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using Newtonsoft.Json;
using Newtonsoft.Json.Serialization;

namespace TinyShell;

/// <summary>exe 同目录 app.json 的映射。所有字段都有默认值，缺省即按约定运行。</summary>
public sealed class AppConfig
{
    /// <summary>应用名，同时用于窗口标题、托盘提示、注册表启动项与数据目录。</summary>
    public string Name { get; set; } = "小壳";

    /// <summary>窗口标题。留空则用 Name。</summary>
    public string? Title { get; set; } = "小壳工作台";

    /// <summary>首页 HTML，相对网页根目录。工具标签各自加载自己的页面。</summary>
    public string Entry { get; set; } = "home.html";

    public int Width { get; set; } = 1040;
    public int Height { get; set; } = 720;
    public int MinWidth { get; set; } = 760;
    public int MinHeight { get; set; } = 520;
    public bool Resizable { get; set; } = true;
    public bool AlwaysOnTop { get; set; }

    /// <summary>点关闭按钮时缩到托盘而不是退出。</summary>
    public bool HideOnClose { get; set; }

    public bool Tray { get; set; } = true;
    public bool SingleInstance { get; set; } = true;
    public bool RememberWindow { get; set; } = true;

    /// <summary>退出时保存打开的标签，下次启动恢复；命令行 --open 时不恢复。</summary>
    public bool RememberTabs { get; set; } = true;

    /// <summary>写入 HKCU 启动项（之后由托盘菜单接管开关）。</summary>
    public bool AutoStart { get; set; }

    public bool DevTools { get; set; }

    /// <summary>允许网页里的右键菜单。</summary>
    public bool ContextMenu { get; set; }

    /// <summary>全局唤醒热键，例如 Ctrl+Alt+T。留空则关闭。</summary>
    public string? Hotkey { get; set; }

    public double Zoom { get; set; } = 1.0;

    /// <summary>窗口底色，也是 WebView2 的默认背景，用于避免加载前的白闪。</summary>
    public string BackgroundColor { get; set; } = "#0A0C0F";

    /// <summary>窗口与托盘图标，相对 exe 目录，支持 .ico。</summary>
    public string? Icon { get; set; }

    public string? UserAgent { get; set; }

    /// <summary>版本清单地址（静态 JSON），留空则不检查更新。</summary>
    public string? UpdateUrl { get; set; }

    /// <summary>
    /// 更新清单候选地址，按顺序尝试。留空时自动在 updateUrl 后追加
    /// GitHub Pages 对应的 jsDelivr 和 raw.githubusercontent 镜像。
    /// </summary>
    public List<string> UpdateUrls { get; set; } = new();

    /// <summary>发现新版时自动下载并在校验通过后提示重启；关闭后只打开下载页。</summary>
    public bool AutoUpdate { get; set; } = true;

    public static readonly JsonSerializerSettings JsonSettings = new()
    {
        ContractResolver = new CamelCasePropertyNamesContractResolver(),
        MissingMemberHandling = MissingMemberHandling.Ignore,
        NullValueHandling = NullValueHandling.Ignore,
        ObjectCreationHandling = ObjectCreationHandling.Replace,
        DateParseHandling = DateParseHandling.None,
        Formatting = Formatting.Indented
    };

    public string DisplayTitle =>
        string.IsNullOrWhiteSpace(Title) ? Name : Title!.Trim();

    /// <summary>
    /// 返回按顺序尝试的清单地址。updateUrls 为空时，对 GitHub Pages
    /// 地址自动补 jsDelivr 和 raw.githubusercontent 两个镜像。
    /// </summary>
    public IReadOnlyList<string> ResolveUpdateUrls()
    {
        var urls = new List<string>();
        void Add(string? value)
        {
            if (string.IsNullOrWhiteSpace(value)) return;
            var trimmed = value!.Trim();
            if (!urls.Contains(trimmed, StringComparer.OrdinalIgnoreCase))
                urls.Add(trimmed);
        }

        Add(UpdateUrl);
        var explicitCount = 0;
        if (UpdateUrls != null)
        {
            foreach (var url in UpdateUrls)
            {
                if (string.IsNullOrWhiteSpace(url)) continue;
                explicitCount++;
                Add(url);
            }
        }

        if (explicitCount == 0 && urls.Count > 0)
            AddOfficialMirrors(urls[0], urls);

        return urls;
    }

    private static void AddOfficialMirrors(string primary, List<string> target)
    {
        if (!Uri.TryCreate(primary, UriKind.Absolute, out var uri)) return;
        if (!uri.Host.EndsWith(".github.io", StringComparison.OrdinalIgnoreCase)) return;

        var segments = uri.AbsolutePath.Trim('/').Split('/');
        if (segments.Length < 2) return;

        // owner.github.io/repo/file：owner 在域名里，repo 和文件在路径里。
        var owner = uri.Host.Substring(0, uri.Host.Length - ".github.io".Length);
        var repo = segments[0];
        var file = string.Join("/", segments.Skip(1));
        if (owner.Length == 0 || repo.Length == 0 || file.Length == 0) return;

        target.Add($"https://cdn.jsdelivr.net/gh/{owner}/{repo}@main/{file}");
        target.Add($"https://raw.githubusercontent.com/{owner}/{repo}/main/{file}");
    }

    public static AppConfig Load(string? path)
    {
        var effective = string.IsNullOrWhiteSpace(path)
            ? Path.Combine(ShellPaths.ExeDir, "app.json")
            : Path.GetFullPath(path);

        if (!File.Exists(effective))
        {
            Log.Write("config missing, using defaults: " + effective);
            return new AppConfig();
        }

        string json;
        try
        {
            json = File.ReadAllText(effective);
        }
        catch (Exception ex)
        {
            throw new InvalidOperationException($"读不到 {effective}：{ex.Message}", ex);
        }

        AppConfig? config;
        try
        {
            config = JsonConvert.DeserializeObject<AppConfig>(json, JsonSettings);
        }
        catch (JsonException ex)
        {
            throw new InvalidOperationException(
                $"{Path.GetFileName(effective)} 格式有误：{ex.Message}", ex);
        }

        config ??= new AppConfig();
        config.Validate();
        Log.Write("config loaded: " + effective);
        return config;
    }

    public void Validate()
    {
        if (string.IsNullOrWhiteSpace(Name)) Name = "小壳";
        Name = Name.Trim();

        if (string.IsNullOrWhiteSpace(UpdateUrl)) UpdateUrl = null;
        else UpdateUrl = UpdateUrl!.Trim();
        UpdateUrls ??= new List<string>();
        UpdateUrls = UpdateUrls
            .Where(url => !string.IsNullOrWhiteSpace(url))
            .Select(url => url.Trim())
            .Distinct(StringComparer.OrdinalIgnoreCase)
            .Take(8)
            .ToList();

        Width = Compat.Clamp(Width, 240, 8000);
        Height = Compat.Clamp(Height, 200, 8000);
        MinWidth = Compat.Clamp(MinWidth, 200, Width);
        MinHeight = Compat.Clamp(MinHeight, 160, Height);
        Zoom = Compat.Clamp(Zoom, 0.5, 3.0);

        if (string.IsNullOrWhiteSpace(Entry)) Entry = "home.html";
        Entry = Entry.Replace('\\', '/').TrimStart('/');
        if (Entry.IndexOf("..", StringComparison.Ordinal) >= 0)
        {
            throw new InvalidOperationException($"entry 不允许包含 \"..\"：{Entry}");
        }

        if (!IsHexColor(BackgroundColor)) BackgroundColor = "#0A0C0F";
        if (!string.IsNullOrWhiteSpace(Hotkey))
        {
            Hotkey = Hotkey!.Trim();
            if (Hotkey.Length > 64) throw new InvalidOperationException("hotkey 太长");
        }
    }

    private static bool IsHexColor(string? value)
    {
        if (string.IsNullOrWhiteSpace(value)) return false;
        var text = value!.Trim();
        if (text.StartsWith("#", StringComparison.Ordinal)) text = text.Substring(1);
        if (text.Length != 6 && text.Length != 8) return false;
        foreach (var c in text)
        {
            if (!Uri.IsHexDigit(c)) return false;
        }
        return true;
    }
}
