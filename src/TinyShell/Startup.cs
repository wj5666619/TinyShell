using System;
using Microsoft.Win32;

namespace TinyShell;

/// <summary>开机启动只写当前用户 Run 键，不碰系统级配置，也不需要管理员权限。</summary>
internal static class Startup
{
    private const string RunKey = @"Software\Microsoft\Windows\CurrentVersion\Run";

    public static bool IsEnabled(string appId)
    {
        try
        {
            using var key = Registry.CurrentUser.OpenSubKey(RunKey, false);
            return key?.GetValue(appId) is string value && value.Length > 0;
        }
        catch (Exception ex)
        {
            Log.Write("autostart query failed: " + ex.Message);
            return false;
        }
    }

    public static bool Enable(string appId, string command)
    {
        try
        {
            using var key = Registry.CurrentUser.CreateSubKey(RunKey, true);
            if (key == null) return false;
            key.SetValue(appId, command, RegistryValueKind.String);
            Log.Write("autostart enabled: " + command);
            return true;
        }
        catch (Exception ex)
        {
            Log.Write("autostart enable failed: " + ex.Message);
            return false;
        }
    }

    public static bool Disable(string appId)
    {
        try
        {
            using var key = Registry.CurrentUser.OpenSubKey(RunKey, true);
            key?.DeleteValue(appId, false);
            Log.Write("autostart disabled");
            return true;
        }
        catch (Exception ex)
        {
            Log.Write("autostart disable failed: " + ex.Message);
            return false;
        }
    }
}
