using System;
using System.Runtime.InteropServices;
using System.Windows.Forms;

namespace TinyShell;

/// <summary>全局唤醒热键。失败（被别的程序占用）只记日志，不影响启动。</summary>
internal sealed class Hotkey
{
    public const int Id = 1;

    private const uint ModAlt = 0x0001;
    private const uint ModControl = 0x0002;
    private const uint ModShift = 0x0004;
    private const uint ModWin = 0x0008;
    private const uint ModNoRepeat = 0x4000;

    private Hotkey(uint modifiers, uint virtualKey, string text)
    {
        Modifiers = modifiers;
        VirtualKey = virtualKey;
        Text = text;
    }

    public uint Modifiers { get; }
    public uint VirtualKey { get; }
    public string Text { get; }

    public static Hotkey? TryParse(string? text)
    {
        if (string.IsNullOrWhiteSpace(text)) return null;

        var modifiers = 0u;
        var keyName = string.Empty;

        foreach (var raw in text!.Split(new[] { '+' }, StringSplitOptions.RemoveEmptyEntries))
        {
            var token = raw.Trim();
            switch (token.ToLowerInvariant())
            {
                case "ctrl":
                case "control":
                    modifiers |= ModControl;
                    break;
                case "alt":
                    modifiers |= ModAlt;
                    break;
                case "shift":
                    modifiers |= ModShift;
                    break;
                case "win":
                case "windows":
                case "meta":
                    modifiers |= ModWin;
                    break;
                default:
                    if (keyName.Length > 0)
                    {
                        Log.Write($"hotkey 解析失败（出现多个主键）：{text}");
                        return null;
                    }
                    keyName = token;
                    break;
            }
        }

        if (modifiers == 0 || keyName.Length == 0)
        {
            Log.Write($"hotkey 解析失败（需要至少一个修饰键和一个主键）：{text}");
            return null;
        }

        var virtualKey = KeyToVirtualKey(keyName);
        if (virtualKey == 0)
        {
            Log.Write($"hotkey 解析失败（不认识的主键 {keyName}）：{text}");
            return null;
        }

        return new Hotkey(modifiers, virtualKey, text.Trim());
    }

    private static uint KeyToVirtualKey(string key)
    {
        if (key.Length == 1)
        {
            var upper = char.ToUpperInvariant(key[0]);
            if (upper is >= 'A' and <= 'Z') return (uint)Keys.A + (uint)(upper - 'A');
            if (upper is >= '0' and <= '9') return (uint)Keys.D0 + (uint)(upper - '0');
            return upper switch
            {
                '`' => (uint)Keys.Oemtilde,
                '-' => (uint)Keys.OemMinus,
                '=' => (uint)Keys.Oemplus,
                ';' => (uint)Keys.OemSemicolon,
                ',' => (uint)Keys.Oemcomma,
                '.' => (uint)Keys.OemPeriod,
                _ => 0
            };
        }

        if (key.Length is 2 or 3 && (key[0] is 'f' or 'F') && int.TryParse(key.Substring(1), out var index)
            && index is >= 1 and <= 24)
        {
            return (uint)(Keys.F1 + index - 1);
        }

        return key.ToLowerInvariant() switch
        {
            "space" => (uint)Keys.Space,
            "enter" or "return" => (uint)Keys.Enter,
            "tab" => (uint)Keys.Tab,
            "esc" or "escape" => (uint)Keys.Escape,
            "insert" => (uint)Keys.Insert,
            "delete" or "del" => (uint)Keys.Delete,
            "home" => (uint)Keys.Home,
            "end" => (uint)Keys.End,
            "pageup" or "pgup" => (uint)Keys.PageUp,
            "pagedown" or "pgdn" => (uint)Keys.PageDown,
            "up" or "arrowup" => (uint)Keys.Up,
            "down" or "arrowdown" => (uint)Keys.Down,
            "left" or "arrowleft" => (uint)Keys.Left,
            "right" or "arrowright" => (uint)Keys.Right,
            _ => 0
        };
    }

    public bool Register(IntPtr handle)
    {
        var ok = RegisterHotKey(handle, Id, Modifiers | ModNoRepeat, VirtualKey);
        if (!ok) Log.Write($"RegisterHotKey failed: {Text} (可能被其他程序占用)");
        return ok;
    }

    public void Unregister(IntPtr handle) => UnregisterHotKey(handle, Id);

    [DllImport("user32.dll", SetLastError = true)]
    private static extern bool RegisterHotKey(IntPtr hWnd, int id, uint fsModifiers, uint vk);

    [DllImport("user32.dll", SetLastError = true)]
    private static extern bool UnregisterHotKey(IntPtr hWnd, int id);
}
