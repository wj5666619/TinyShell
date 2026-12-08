using System;
using System.IO;
using Newtonsoft.Json;
using Newtonsoft.Json.Linq;

namespace TinyShell;

internal sealed class IntroSettings
{
    public string Mode { get; set; } = "daily";
    public bool Muted { get; set; } = true;
    public string LastShownDate { get; set; } = "";
    public bool ShownOnce { get; set; }
}

/// <summary>
/// 开启动画的播放策略。配置单独放在 app data 里，开启动画在首页加载之前就能读取。
/// </summary>
internal sealed class IntroStore
{
    private readonly string _path;
    private readonly string _legacyPath;
    public IntroSettings Settings { get; private set; } = new IntroSettings();

    public IntroStore(string dataDir)
    {
        _path = Path.Combine(dataDir, "intro.json");
        _legacyPath = Path.Combine(dataDir, "intro-settings.json");
        Load();
    }

    public void Load()
    {
        var path = File.Exists(_path) ? _path : (_legacyPath);
        if (!File.Exists(path))
        {
            Settings = new IntroSettings();
            return;
        }

        try
        {
            var parsed = JsonConvert.DeserializeObject<IntroSettings>(File.ReadAllText(path));
            if (parsed != null) Settings = Normalize(parsed);
        }
        catch
        {
            Settings = new IntroSettings();
        }
    }

    public bool ShouldShow()
    {
        var today = DateTime.Now.ToString("yyyy-MM-dd");
        switch (Settings.Mode)
        {
            case "off":
                return false;
            case "once":
                return !Settings.ShownOnce;
            case "daily":
                return !string.Equals(Settings.LastShownDate, today, StringComparison.Ordinal);
            default:
                return true;
        }
    }

    public void MarkShown()
    {
        var today = DateTime.Now.ToString("yyyy-MM-dd");
        if (Settings.Mode == "once")
        {
            Settings.ShownOnce = true;
            Save();
        }
        else if (Settings.Mode == "daily")
        {
            Settings.LastShownDate = today;
            Save();
        }
    }

    public JObject ToView()
    {
        return new JObject
        {
            ["mode"] = Settings.Mode,
            ["muted"] = Settings.Muted,
            ["lastShownDate"] = Settings.LastShownDate,
            ["shownOnce"] = Settings.ShownOnce,
            ["quality"] = "1080p"
        };
    }

    public JObject Save(string mode, bool muted)
    {
        mode = mode == "always" || mode == "daily" || mode == "once" || mode == "off"
            ? mode
            : "daily";

        if (!string.Equals(mode, Settings.Mode, StringComparison.Ordinal))
        {
            if (mode == "once") Settings.ShownOnce = false;
            if (mode == "daily") Settings.LastShownDate = "";
        }

        Settings.Mode = mode;
        Settings.Muted = muted;
        Save();
        return ToView();
    }

    private static IntroSettings Normalize(IntroSettings input)
    {
        input.Mode = input.Mode == "always" || input.Mode == "daily" || input.Mode == "once" || input.Mode == "off"
            ? input.Mode
            : "daily";
        return input;
    }

    private void Save()
    {
        try
        {
            var dir = Path.GetDirectoryName(_path);
            if (dir != null) Directory.CreateDirectory(dir);
            File.WriteAllText(_path, JsonConvert.SerializeObject(Settings, Formatting.Indented));
        }
        catch
        {
            // 设置写入失败不影响启动；下次仍按当前内存里的策略运行。
        }
    }
}
