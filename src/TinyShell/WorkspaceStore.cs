using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using Newtonsoft.Json;

namespace TinyShell;

/// <summary>工作区里保存的一个标签。只存重建标签需要的信息，不存页面内容。</summary>
public sealed class WorkspaceTab
{
    public string Kind { get; set; } = "Online";
    public string? ToolId { get; set; }
    public string? Url { get; set; }
    public string Title { get; set; } = "";
    public string? Profile { get; set; }
}

public sealed class WorkspaceSnapshot
{
    public int Schema { get; set; } = 1;
    public string Id { get; set; } = "";
    public string Name { get; set; } = "";
    public DateTime CreatedAt { get; set; } = DateTime.Now;
    public List<WorkspaceTab> Tabs { get; set; } = new();
    public int ActiveIndex { get; set; }

    public int TabCount => Tabs.Count;
}

/// <summary>工作区快照文件，默认放在应用数据目录的 workspaces.json。</summary>
internal sealed class WorkspaceStore
{
    private readonly string _path;

    public WorkspaceStore(string dataDir)
    {
        _path = Path.Combine(dataDir, "workspaces.json");
    }

    public string FilePath => _path;

    public List<WorkspaceSnapshot> Load()
    {
        try
        {
            if (!File.Exists(_path)) return new List<WorkspaceSnapshot>();
            var list = JsonConvert.DeserializeObject<List<WorkspaceSnapshot>>(
                File.ReadAllText(_path), AppConfig.JsonSettings);
            if (list == null) return new List<WorkspaceSnapshot>();
            foreach (var item in list)
            {
                item.Id = string.IsNullOrWhiteSpace(item.Id) ? NewId() : item.Id;
                item.Name = string.IsNullOrWhiteSpace(item.Name) ? "未命名工作区" : item.Name.Trim();
                item.Tabs ??= new List<WorkspaceTab>();
                if (item.Tabs.Count == 0) continue;
            }
            return list.Where(x => x.Tabs.Count > 0).ToList();
        }
        catch (Exception ex)
        {
            Log.Write("workspaces load failed: " + ex.Message);
            return new List<WorkspaceSnapshot>();
        }
    }

    public void Save(IEnumerable<WorkspaceSnapshot> items)
    {
        var list = items.ToList();
        var dir = Path.GetDirectoryName(_path);
        if (!string.IsNullOrEmpty(dir)) Directory.CreateDirectory(dir);
        var temp = _path + ".tmp";
        File.WriteAllText(temp, JsonConvert.SerializeObject(list, AppConfig.JsonSettings));
        if (File.Exists(_path)) File.Delete(_path);
        File.Move(temp, _path);
    }

    public static string NewId() =>
        "ws-" + DateTime.Now.ToString("yyMMddHHmmss") + "-" + Guid.NewGuid().ToString("N").Substring(0, 4);
}
