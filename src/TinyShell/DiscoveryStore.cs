using System;
using System.Collections.Generic;
using System.IO;
using Newtonsoft.Json;

namespace TinyShell;

/// <summary>工具商店里的一条推荐，不直接写进工具库，安装后才成为卡片。</summary>
public sealed class StoreItem
{
    public string Id { get; set; } = "";
    public string Name { get; set; } = "";
    public string? Description { get; set; }
    public string? Url { get; set; }
    public string? Category { get; set; }
    public string? Color { get; set; }
    public string? Icon { get; set; }
    public List<string> Tags { get; set; } = new();
}

/// <summary>一键场景：只存工具 id，打开时再按当前工具库解析。</summary>
public sealed class SceneItem
{
    public string Id { get; set; } = "";
    public string Name { get; set; } = "";
    public string? Description { get; set; }
    public string? Color { get; set; }
    public List<string> ToolIds { get; set; } = new();
}

/// <summary>随应用打包的商店和场景清单，放在网页根目录的 store.json / scenes.json。</summary>
public sealed class DiscoveryCatalog
{
    [JsonProperty("items")]
    public List<StoreItem> Items { get; set; } = new();

    [JsonProperty("scenes")]
    public List<SceneItem> Scenes { get; set; } = new();

    public static DiscoveryCatalog Load(string webRoot)
    {
        var result = new DiscoveryCatalog();
        result.Items = ReadList<StoreItem>(Path.Combine(webRoot, "store.json"), "items");
        result.Scenes = ReadList<SceneItem>(Path.Combine(webRoot, "scenes.json"), "items");
        foreach (var item in result.Items)
        {
            if (string.IsNullOrWhiteSpace(item.Id)) item.Id = "store-" + Guid.NewGuid().ToString("N").Substring(0, 6);
            item.Id = item.Id.Trim();
            item.Name = string.IsNullOrWhiteSpace(item.Name) ? item.Id : item.Name.Trim();
        }
        foreach (var scene in result.Scenes)
        {
            if (string.IsNullOrWhiteSpace(scene.Id)) scene.Id = "scene-" + Guid.NewGuid().ToString("N").Substring(0, 6);
            scene.ToolIds ??= new List<string>();
        }
        return result;
    }

    private static List<T> ReadList<T>(string path, string property)
    {
        try
        {
            if (!File.Exists(path)) return new List<T>();
            var root = JsonConvert.DeserializeObject<Dictionary<string, object>>(
                File.ReadAllText(path), AppConfig.JsonSettings);
            if (root == null || !root.TryGetValue(property, out var raw)) return new List<T>();
            var json = JsonConvert.SerializeObject(raw);
            return JsonConvert.DeserializeObject<List<T>>(json, AppConfig.JsonSettings) ?? new List<T>();
        }
        catch (Exception ex)
        {
            Log.Write("discovery load failed: " + ex.Message);
            return new List<T>();
        }
    }
}
