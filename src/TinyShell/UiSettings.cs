using System;
using System.Collections.Generic;
using System.IO;
using Newtonsoft.Json;

namespace TinyShell;

/// <summary>界面级小开关，和工作台配置分开存放，避免把敏感同步信息混在一起。</summary>
public sealed class UiSettings
{
    /// <summary>复制网址时是否在托盘里提示“收进小壳”。</summary>
    public bool ClipboardCapture { get; set; } = true;

    /// <summary>最近一次被提示过的剪贴板网址，防止同一段文字反复弹气泡。</summary>
    public string? LastClipboardUrl { get; set; }

    /// <summary>最近打开的工具 id，首页“最近使用”使用；最新在前。</summary>
    public List<string> RecentToolIds { get; set; } = new();

    /// <summary>工作台统一下载目录；为空时使用 data/downloads。</summary>
    public string? DownloadDir { get; set; }

    /// <summary>网页工具权限策略：ask / allow / deny，键为 camera、microphone 等。</summary>
    public Dictionary<string, string> Permissions { get; set; } = new(StringComparer.OrdinalIgnoreCase);

    /// <summary>按域名覆盖权限：host（支持 *.example.com）→ 权限键 → 策略。</summary>
    public Dictionary<string, Dictionary<string, string>> SitePermissions { get; set; } =
        new(StringComparer.OrdinalIgnoreCase);

    /// <summary>最近的权限决策，最多保留 60 条，只在本地保存。</summary>
    public List<PermissionAuditEntry> PermissionAudit { get; set; } = new();
}

public sealed class PermissionAuditEntry
{
    public string At { get; set; } = "";
    public string Host { get; set; } = "";
    public string Key { get; set; } = "";
    public string Policy { get; set; } = "ask";
    public string Result { get; set; } = "";
    public string Source { get; set; } = "global";
}

internal sealed class UiSettingsStore
{
    private readonly string _path;

    public UiSettingsStore(string dataDir)
    {
        _path = Path.Combine(dataDir, "ui.json");
    }

    public string FilePath => _path;

    public UiSettings Load()
    {
        try
        {
            if (!File.Exists(_path)) return new UiSettings();
            var loaded = JsonConvert.DeserializeObject<UiSettings>(File.ReadAllText(_path), AppConfig.JsonSettings)
                   ?? new UiSettings();
            loaded.Permissions ??= new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
            loaded.SitePermissions ??= new Dictionary<string, Dictionary<string, string>>(StringComparer.OrdinalIgnoreCase);
            loaded.PermissionAudit ??= new List<PermissionAuditEntry>();
            return loaded;
        }
        catch (Exception ex)
        {
            Log.Write("ui settings load failed: " + ex.Message);
            return new UiSettings();
        }
    }

    public void Save(UiSettings settings)
    {
        try
        {
            var dir = Path.GetDirectoryName(_path);
            if (!string.IsNullOrEmpty(dir)) Directory.CreateDirectory(dir);
            File.WriteAllText(_path, JsonConvert.SerializeObject(settings, AppConfig.JsonSettings));
        }
        catch (Exception ex)
        {
            Log.Write("ui settings save failed: " + ex.Message);
        }
    }
}
