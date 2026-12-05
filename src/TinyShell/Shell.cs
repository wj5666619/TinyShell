using System;
using System.Diagnostics;

namespace TinyShell;

internal static class Shell
{
    /// <summary>只放行 http/https/mailto，其他协议一律拒绝，避免从网页里拉起任意本地程序。</summary>
    public static bool OpenExternal(string? url)
    {
        if (string.IsNullOrWhiteSpace(url)) return false;
        if (!Uri.TryCreate(url!.Trim(), UriKind.Absolute, out var uri)) return false;
        if (uri.Scheme is not ("http" or "https" or "mailto")) return false;

        try
        {
            Process.Start(new ProcessStartInfo(uri.AbsoluteUri) { UseShellExecute = true });
            Log.Write("open external: " + uri.AbsoluteUri);
            return true;
        }
        catch (Exception ex)
        {
            Log.Write("open external failed: " + ex.Message);
            return false;
        }
    }
}
