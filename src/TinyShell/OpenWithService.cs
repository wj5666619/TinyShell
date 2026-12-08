using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Windows.Forms;
using Microsoft.Win32;

namespace TinyShell;

/// <summary>
/// 只往 HKCU 的 OpenWithProgids 里加一项，不抢默认打开方式。
/// 用户在资源管理器里右键“打开方式”能看到“小壳 · 工具名”。
/// </summary>
internal static class OpenWithService
{
    public static int Register(string toolId, string toolName, IEnumerable<string> extensions)
    {
        var safeId = new string(toolId.Select(c =>
            char.IsLetterOrDigit(c) || c == '_' || c == '-' ? c : '_').ToArray());
        if (safeId.Length == 0) throw new InvalidOperationException("工具 id 不合法");

        var progId = "TinyShell." + safeId;
        var exe = Application.ExecutablePath;
        var command = $"\"{exe}\" --open \"{toolId}\" --open-file \"%1\"";
        var exts = extensions.Select(NormalizeExtension).Where(x => x.Length > 1).Distinct().ToList();
        if (exts.Count == 0) throw new InvalidOperationException("至少填写一个扩展名，例如 pdf png");

        using (var root = Registry.CurrentUser.CreateSubKey(@"Software\Classes\" + progId, true))
        {
            if (root == null) throw new InvalidOperationException("无法写入注册表");
            root.SetValue("", "小壳 · " + (string.IsNullOrWhiteSpace(toolName) ? toolId : toolName));
            using var icon = root.CreateSubKey("DefaultIcon", true);
            icon?.SetValue("", exe + ",0");
            using var shell = root.CreateSubKey(@"shell\open\command", true);
            shell?.SetValue("", command);
        }

        foreach (var ext in exts)
        {
            using var key = Registry.CurrentUser.CreateSubKey(@"Software\Classes\" + ext + @"\OpenWithProgids", true);
            key?.SetValue(progId, Array.Empty<byte>(), RegistryValueKind.None);
        }

        Log.Write($"open-with registered: {progId} -> {string.Join(",", exts)}");
        return exts.Count;
    }

    private static string NormalizeExtension(string value)
    {
        var clean = (value ?? "").Trim().ToLowerInvariant();
        if (clean.Length == 0) return "";
        return clean.StartsWith(".", StringComparison.Ordinal) ? clean : "." + clean;
    }
}
