using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text;
using System.Text.RegularExpressions;
using Newtonsoft.Json;
using Newtonsoft.Json.Linq;

namespace TinyShell;

/// <summary>工具页面的本地注入：CSS 改外观，JS 补行为，只影响本机。</summary>
public sealed class ToolInjection
{
    /// <summary>附加样式表，例如隐藏广告位、切深色。</summary>
    public string? Css { get; set; }

    /// <summary>附加脚本。默认 DOM 就绪后执行，写普通页面脚本即可。</summary>
    public string? Js { get; set; }

    /// <summary>start 表示文档创建时立刻执行（默认 ready：DOM 就绪后执行）。</summary>
    public string? RunAt { get; set; }
}

/// <summary>工具列表里的一条。url 表示在线站点，path 表示本地页面，二选一。</summary>
public sealed class ToolDefinition
{
    public string Id { get; set; } = "";
    public string Name { get; set; } = "";
    public string? Description { get; set; }

    /// <summary>在线工具地址，必须是 http/https。</summary>
    public string? Url { get; set; }

    /// <summary>本地页面，相对网页根目录，例如 tools/notes/index.html。</summary>
    public string? Path { get; set; }

    /// <summary>图标路径，相对 tools.json 所在目录，找不到会退回首字母色块。</summary>
    public string? Icon { get; set; }

    /// <summary>卡片角标文案，默认“在线”或“本地”。</summary>
    public string? Badge { get; set; }

    /// <summary>卡片主色，用于首字母色块与标签高亮，默认按名称哈希。</summary>
    public string? Color { get; set; }

    /// <summary>Cookie / 缓存的隔离档名。同一个档的工具共享登录状态。</summary>
    public string? Partition { get; set; }

    public bool? DevTools { get; set; }
    public double? Zoom { get; set; }

    /// <summary>置顶常用工具；置顶项排在列表前面。</summary>
    public bool Pinned { get; set; }

    /// <summary>首页自定义分组名称；留空表示未分组。</summary>
    public string? Group { get; set; }

    /// <summary>可选：给这个工具注入 CSS / JS。</summary>
    public ToolInjection? Inject { get; set; }

    [JsonIgnore]
    public bool IsOnline => !string.IsNullOrWhiteSpace(Url);

    [JsonIgnore]
    public string Kind => IsOnline ? "online" : "local";

    [JsonIgnore]
    public string EffectiveBadge =>
        string.IsNullOrWhiteSpace(Badge) ? (IsOnline ? "在线" : "本地") : Badge!.Trim();
}

public sealed class ToolSpace
{
    public string Id { get; set; } = "";
    public string Name { get; set; } = "";
    public string? Color { get; set; }
}

public sealed class ToolCatalog
{
    private const string EmbeddedResource = "TinyShell.tools.json";

    public string? Title { get; set; }
    public List<ToolDefinition> Tools { get; set; } = new();

    /// <summary>空间（分组）本身也是一个实体：可以有空空间、可以改名换色，顺序即侧栏顺序。</summary>
    public List<ToolSpace> Spaces { get; set; } = new();

    [JsonIgnore]
    public string SourcePath { get; private set; } = "";

    public static ToolCatalog Load(string? path)
    {
        var effective = string.IsNullOrWhiteSpace(path)
            ? Path.Combine(ShellPaths.ExeDir, "tools.json")
            : Path.GetFullPath(path);

        string json;
        string source;
        if (File.Exists(effective))
        {
            json = File.ReadAllText(effective);
            source = effective;
        }
        else
        {
            using var stream = typeof(ToolCatalog).Assembly.GetManifestResourceStream(EmbeddedResource)
                ?? throw new InvalidOperationException("没有找到 tools.json，exe 里也没有内置工具列表。");
            using var reader = new StreamReader(stream);
            json = reader.ReadToEnd();
            source = "(内置)";
            Log.Write("tools.json 不存在，使用内置列表：" + effective);
        }

        ToolCatalog catalog;
        try
        {
            catalog = JsonConvert.DeserializeObject<ToolCatalog>(json, AppConfig.JsonSettings)
                ?? throw new InvalidOperationException("工具列表是空的");
        }
        catch (JsonException ex)
        {
            throw new InvalidOperationException($"{Path.GetFileName(effective)} 格式有误：{ex.Message}", ex);
        }

        catalog.SourcePath = source;
        catalog.Validate();
        catalog.ApplyEmbeddedIconDefaults();
        Log.Write($"tools loaded: {catalog.Tools.Count} 个，来源 {source}");
        return catalog;
    }

    private static ToolCatalog? _embeddedDefaults;

    /// <summary>
    /// 旧版本的用户工具库没有 icon 字段。升级后按 id 用内置清单补上图标，
    /// 不覆盖用户自己填过的图标，也不改动排序和自定义卡片。
    /// </summary>
    private void ApplyEmbeddedIconDefaults()
    {
        if (SourcePath == "(内置)") return;

        try
        {
            if (_embeddedDefaults == null)
            {
                using var stream = typeof(ToolCatalog).Assembly.GetManifestResourceStream(EmbeddedResource);
                if (stream == null) return;
                using var reader = new StreamReader(stream);
                var embedded = JsonConvert.DeserializeObject<ToolCatalog>(reader.ReadToEnd(), AppConfig.JsonSettings);
                if (embedded == null) return;
                embedded.Validate();
                _embeddedDefaults = embedded;
            }

            var icons = _embeddedDefaults.Tools
                .Where(tool => !string.IsNullOrWhiteSpace(tool.Icon))
                .GroupBy(tool => tool.Id, StringComparer.OrdinalIgnoreCase)
                .ToDictionary(group => group.Key, group => group.First().Icon!, StringComparer.OrdinalIgnoreCase);

            foreach (var tool in Tools.Where(tool => string.IsNullOrWhiteSpace(tool.Icon)))
            {
                if (icons.TryGetValue(tool.Id, out var icon)) tool.Icon = icon;
            }
        }
        catch (Exception ex)
        {
            Log.Write("embedded icon defaults failed: " + ex.Message);
        }
    }

    /// <summary>
    /// 1.6.0 升级：把实验室卡片补进旧用户工具库，只补缺失的 id。
    /// 调用方用一次性标记控制，避免用户删掉后每次启动又被加回来。
    /// </summary>
    public bool AppendEmbeddedTools(IEnumerable<string> ids, string? savePath)
    {
        if (SourcePath == "(内置)" || string.IsNullOrWhiteSpace(savePath)) return false;

        try
        {
            using var stream = typeof(ToolCatalog).Assembly.GetManifestResourceStream(EmbeddedResource);
            if (stream == null) return false;
            using var reader = new StreamReader(stream);
            var embedded = JsonConvert.DeserializeObject<ToolCatalog>(reader.ReadToEnd(), AppConfig.JsonSettings);
            if (embedded == null) return false;
            embedded.Validate();

            var wanted = new HashSet<string>(ids, StringComparer.OrdinalIgnoreCase);
            var existing = new HashSet<string>(Tools.Select(t => t.Id), StringComparer.OrdinalIgnoreCase);
            var changed = false;
            foreach (var tool in embedded.Tools.Where(t => wanted.Contains(t.Id)))
            {
                if (existing.Contains(tool.Id)) continue;
                var copy = JsonConvert.DeserializeObject<ToolDefinition>(
                    JsonConvert.SerializeObject(tool, AppConfig.JsonSettings), AppConfig.JsonSettings);
                if (copy == null) continue;
                Tools.Add(copy);
                existing.Add(copy.Id);
                changed = true;
            }

            if (changed)
            {
                Save(savePath!);
                Log.Write("embedded lab tools appended: " + string.Join(",", ids));
            }
            return changed;
        }
        catch (Exception ex)
        {
            Log.Write("append embedded tools failed: " + ex.Message);
            return false;
        }
    }

    /// <summary>深拷贝一份，用于“先保存成功、再替换内存”的编辑流程。</summary>
    public ToolCatalog Clone()
    {
        var json = JsonConvert.SerializeObject(this, AppConfig.JsonSettings);
        return JsonConvert.DeserializeObject<ToolCatalog>(json, AppConfig.JsonSettings) ?? new ToolCatalog();
    }

    /// <summary>原子写入工具库；失败时保留原文件。</summary>
    public void Save(string path)
    {
        var effective = Path.GetFullPath(path);
        var dir = Path.GetDirectoryName(effective);
        if (!string.IsNullOrWhiteSpace(dir)) Directory.CreateDirectory(dir);

        var json = JsonConvert.SerializeObject(this, AppConfig.JsonSettings);
        var temp = effective + ".tmp";
        File.WriteAllText(temp, json, new UTF8Encoding(false));

        if (File.Exists(effective))
        {
            try
            {
                File.Replace(temp, effective, null);
            }
            catch (IOException)
            {
                File.Copy(temp, effective, true);
                TryDelete(temp);
            }
        }
        else
        {
            File.Move(temp, effective);
        }

        SourcePath = effective;
        Log.Write("tools saved: " + effective);
    }

    public void Validate()
    {
        var seen = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        var valid = new List<ToolDefinition>();

        foreach (var tool in Tools)
        {
            if (tool == null) continue;

            tool.Id = Regex.Replace(tool.Id?.Trim() ?? "", "[^A-Za-z0-9_-]", "");
            if (tool.Id.Length == 0) tool.Id = "tool" + (valid.Count + 1);

            if (!seen.Add(tool.Id))
            {
                Log.Write("工具 id 重复，已跳过：" + tool.Id);
                continue;
            }

            tool.Name = (tool.Name ?? "").Trim();
            if (tool.Name.Length == 0) tool.Name = tool.Id;
            if (tool.Name.Length > 40) tool.Name = tool.Name.Substring(0, 40).Trim();

            tool.Description = (tool.Description ?? "").Trim();
            if (tool.Description.Length > 160)
                tool.Description = tool.Description.Substring(0, 160).Trim();

            tool.Icon = string.IsNullOrWhiteSpace(tool.Icon) ? null : tool.Icon!.Trim();
            tool.Group = string.IsNullOrWhiteSpace(tool.Group)
                ? null
                : Regex.Replace(tool.Group!.Trim(), @"\s+", " ");
            if (tool.Group != null && tool.Group.Length > 20)
                tool.Group = tool.Group.Substring(0, 20).Trim();
            if (!string.IsNullOrWhiteSpace(tool.Color)
                && !Regex.IsMatch(tool.Color!, "^#[0-9A-Fa-f]{6}$"))
            {
                tool.Color = null;
            }

            if (!string.IsNullOrWhiteSpace(tool.Partition))
            {
                tool.Partition = Regex.Replace(tool.Partition!.Trim(), "[^A-Za-z0-9_-]", "");
                if (tool.Partition.Length == 0) tool.Partition = null;
            }

            if (!string.IsNullOrWhiteSpace(tool.Url))
            {
                if (!Uri.TryCreate(tool.Url, UriKind.Absolute, out var uri)
                    || (uri.Scheme != "http" && uri.Scheme != "https"))
                {
                    Log.Write($"工具 {tool.Id} 的 url 不合法，已跳过");
                    continue;
                }
                tool.Url = uri.AbsoluteUri;
                tool.Path = null;
            }
            else if (!string.IsNullOrWhiteSpace(tool.Path))
            {
                tool.Path = tool.Path!.Replace('\\', '/').TrimStart('/');
                if (tool.Path.Contains(".."))
                {
                    Log.Write($"工具 {tool.Id} 的 path 不允许包含 ..，已跳过");
                    continue;
                }
            }
            else
            {
                Log.Write($"工具 {tool.Id} 既没有 url 也没有 path，已跳过");
                continue;
            }

            if (tool.Zoom.HasValue) tool.Zoom = Compat.Clamp(tool.Zoom.Value, 0.5, 3.0);
            valid.Add(tool);
        }

        Tools = valid;
        ValidateSpaces();
    }

    private void ValidateSpaces()
    {
        var seen = new HashSet<string>(StringComparer.Ordinal);
        var list = new List<ToolSpace>();

        foreach (var space in Spaces ?? new List<ToolSpace>())
        {
            if (space == null) continue;
            var name = Regex.Replace((space.Name ?? "").Trim(), @"\s+", " ");
            if (name.Length == 0) continue;
            if (name.Length > 20) name = name.Substring(0, 20).Trim();
            if (!seen.Add(name)) continue;

            space.Name = name;
            var id = Regex.Replace((space.Id ?? "").Trim(), "[^A-Za-z0-9_-]", "");
            space.Id = id.Length == 0 ? "space" + (list.Count + 1) : id;
            if (!string.IsNullOrWhiteSpace(space.Color)
                && !Regex.IsMatch(space.Color!, "^#[0-9A-Fa-f]{6}$"))
            {
                space.Color = null;
            }
            list.Add(space);
        }

        // 旧版本只有卡片上的自由文本分组，没有 spaces 清单：这里按名字补齐，保存时落盘。
        foreach (var name in Tools.Select(t => t.Group ?? "")
                     .Where(g => g.Length > 0)
                     .Distinct(StringComparer.Ordinal))
        {
            if (!seen.Add(name)) continue;
            list.Add(new ToolSpace { Id = NewSpaceId(name, list), Name = name, Color = null });
        }

        Spaces = list;
    }

    public static string NewSpaceId(string name, IEnumerable<ToolSpace> existing)
    {
        var taken = new HashSet<string>(existing.Select(s => s.Id), StringComparer.OrdinalIgnoreCase);
        var slug = Regex.Replace(name.ToLowerInvariant(), "[^a-z0-9]+", "-").Trim('-');
        if (slug.Length == 0) slug = "space";
        if (slug.Length > 24) slug = slug.Substring(0, 24);
        var candidate = slug;
        var index = 2;
        while (!taken.Add(candidate)) candidate = slug + "-" + index++;
        return candidate;
    }

    [JsonIgnore]
    public IReadOnlyList<ToolDefinition> OrderedTools =>
        Tools.Select((tool, index) => (tool, index))
            .OrderBy(item => item.tool.Pinned ? 0 : 1)
            .ThenBy(item => item.index)
            .Select(item => item.tool)
            .ToList();

    /// <summary>首页实际显示顺序：在线工具在前、本地页面在后，各自置顶优先。</summary>
    [JsonIgnore]
    public IReadOnlyList<ToolDefinition> DisplayTools
    {
        get
        {
            var ordered = OrderedTools;
            return ordered.Where(tool => tool.IsOnline)
                .Concat(ordered.Where(tool => !tool.IsOnline))
                .ToList();
        }
    }

    /// <summary>给页面用的列表。图标由宿主转成 data URI 后再填；location / iconRaw 供编辑表单回填。</summary>
    public JArray ToClientArray(Func<ToolDefinition, string?> iconProvider)
    {
        var array = new JArray();
        foreach (var tool in DisplayTools)
        {
            array.Add(new JObject
            {
                ["id"] = tool.Id,
                ["name"] = tool.Name,
                ["description"] = tool.Description ?? "",
                ["kind"] = tool.Kind,
                ["badge"] = tool.EffectiveBadge,
                ["color"] = tool.Color ?? ColorFor(tool.Name),
                ["colorValue"] = tool.Color ?? "",
                ["icon"] = iconProvider(tool),
                ["iconRaw"] = tool.Icon ?? "",
                ["location"] = tool.Url ?? tool.Path ?? "",
                ["pinned"] = tool.Pinned,
                ["group"] = tool.Group ?? "",
                ["zoom"] = tool.Zoom ?? 0,
                ["inject"] = tool.Inject != null,
                ["injectCss"] = tool.Inject?.Css ?? "",
                ["injectJs"] = tool.Inject?.Js ?? "",
                ["injectRunAt"] = string.IsNullOrWhiteSpace(tool.Inject?.RunAt) ? "ready" : tool.Inject!.RunAt
            });
        }
        return array;
    }

    /// <summary>没有配颜色时按名字散列出一个稳定的低饱和色。</summary>
    public static string ColorFor(string name)
    {
        string[] palette =
        {
            "#4F9BFF", "#3DBE8B", "#E8A33D", "#B07CFF",
            "#E46A6A", "#3FB6C8", "#C98A4B", "#7C8AA5"
        };

        var hash = 0;
        foreach (var c in name) hash = (hash * 31 + c) & 0x7FFFFFFF;
        return palette[hash % palette.Length];
    }

    private static void TryDelete(string path)
    {
        try { if (File.Exists(path)) File.Delete(path); } catch { }
    }
}
