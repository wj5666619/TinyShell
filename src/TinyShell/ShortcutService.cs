using System;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Drawing.Text;
using System.IO;
using System.Runtime.InteropServices;
using System.Text;
using System.Windows.Forms;

namespace TinyShell;

/// <summary>
/// 给单个工具创建桌面快捷方式：.lnk 指向 TinyShell.exe --open &lt;id&gt;，
/// 图标用工具自己的图标；没有图标就画一个首字母色块。
/// </summary>
internal static class ShortcutService
{
    private const int IconSize = 256;

    public static string Create(ToolDefinition tool, string? iconSource, string dataDir, string arguments)
    {
        var iconPath = EnsureIcon(tool, iconSource, dataDir);
        var shortcutPath = Path.Combine(
            Environment.GetFolderPath(Environment.SpecialFolder.DesktopDirectory),
            SafeFileName(tool.Name, tool.Id) + ".lnk");

        var shellType = Type.GetTypeFromProgID("WScript.Shell")
            ?? throw new InvalidOperationException("系统没有 WScript.Shell，无法创建快捷方式");

        object? shell = null;
        object? link = null;
        try
        {
            shell = Activator.CreateInstance(shellType);
            dynamic dShell = shell!;
            link = dShell.CreateShortcut(shortcutPath);
            dynamic dLink = link!;
            dLink.TargetPath = Application.ExecutablePath;
            dLink.Arguments = arguments;
            dLink.WorkingDirectory = ShellPaths.ExeDir;
            dLink.IconLocation = iconPath + ",0";
            dLink.Description = "小壳工作台 · " + tool.Name;
            dLink.WindowStyle = 1;
            dLink.Save();
        }
        finally
        {
            if (link != null) Marshal.FinalReleaseComObject(link);
            if (shell != null) Marshal.FinalReleaseComObject(shell);
        }

        Log.Write($"shortcut created: {shortcutPath} -> {arguments}, icon {iconPath}");
        return shortcutPath;
    }

    /// <summary>把工具图标转成 256×256 的 .ico；没有可用图片就生成首字母图标。</summary>
    public static string EnsureIcon(ToolDefinition tool, string? sourcePath, string dataDir)
    {
        var iconDir = Path.Combine(dataDir, "shortcuts", "icons");
        Directory.CreateDirectory(iconDir);
        var target = Path.Combine(iconDir, SafeFileName(tool.Id, "tool") + ".ico");

        if (!string.IsNullOrWhiteSpace(sourcePath)
            && File.Exists(sourcePath)
            && string.Equals(Path.GetExtension(sourcePath), ".ico", StringComparison.OrdinalIgnoreCase))
        {
            try
            {
                File.Copy(sourcePath, target, true);
                return target;
            }
            catch (Exception ex)
            {
                Log.Write("shortcut icon copy failed, fallback to letter: " + ex.Message);
            }
        }

        using var bitmap = string.IsNullOrWhiteSpace(sourcePath) || !File.Exists(sourcePath)
            ? DrawLetterIcon(tool)
            : DrawImageIcon(sourcePath!, tool);
        WriteIco(bitmap, target);
        return target;
    }

    private static Bitmap DrawImageIcon(string path, ToolDefinition tool)
    {
        try
        {
            using var stream = File.OpenRead(path);
            using var source = Image.FromStream(stream);
            var canvas = new Bitmap(IconSize, IconSize);
            using (var g = Graphics.FromImage(canvas))
            {
                g.Clear(Color.Transparent);
                g.InterpolationMode = InterpolationMode.HighQualityBicubic;
                g.PixelOffsetMode = PixelOffsetMode.HighQuality;
                g.SmoothingMode = SmoothingMode.HighQuality;

                var scale = Math.Min((float)IconSize / source.Width, (float)IconSize / source.Height);
                var w = (int)Math.Round(source.Width * scale);
                var h = (int)Math.Round(source.Height * scale);
                g.DrawImage(source, new Rectangle((IconSize - w) / 2, (IconSize - h) / 2, w, h));
            }
            return canvas;
        }
        catch (Exception ex)
        {
            Log.Write("shortcut icon convert failed, fallback to letter: " + ex.Message);
            return DrawLetterIcon(tool);
        }
    }

    private static Bitmap DrawLetterIcon(ToolDefinition tool)
    {
        var canvas = new Bitmap(IconSize, IconSize);
        using var g = Graphics.FromImage(canvas);
        g.Clear(Color.Transparent);
        g.SmoothingMode = SmoothingMode.HighQuality;
        g.TextRenderingHint = TextRenderingHint.AntiAliasGridFit;

        var color = ParseColor(tool.Color) ?? ParseColor(ToolCatalog.ColorFor(tool.Name)) ?? Color.FromArgb(79, 155, 255);
        var rect = new Rectangle(12, 12, IconSize - 24, IconSize - 24);
        using (var path = RoundedRect(rect, 44))
        using (var brush = new LinearGradientBrush(rect, Lighten(color, .10), Darken(color, .16), 90f))
        {
            g.FillPath(brush, path);
        }

        using (var path = RoundedRect(rect, 44))
        using (var pen = new Pen(Color.FromArgb(70, 255, 255, 255), 2))
        {
            g.DrawPath(pen, path);
        }

        var letter = string.IsNullOrWhiteSpace(tool.Name) ? "?" : tool.Name.Trim().Substring(0, 1).ToUpperInvariant();
        using var font = new Font("Microsoft YaHei UI", 104, FontStyle.Bold, GraphicsUnit.Pixel);
        using var textBrush = new SolidBrush(Color.White);
        using var format = new StringFormat { Alignment = StringAlignment.Center, LineAlignment = StringAlignment.Center };
        g.DrawString(letter, font, textBrush, new RectangleF(0, 2, IconSize, IconSize), format);

        return canvas;
    }

    private static GraphicsPath RoundedRect(Rectangle rect, int radius)
    {
        var path = new GraphicsPath();
        var d = radius * 2;
        path.AddArc(rect.X, rect.Y, d, d, 180, 90);
        path.AddArc(rect.Right - d, rect.Y, d, d, 270, 90);
        path.AddArc(rect.Right - d, rect.Bottom - d, d, d, 0, 90);
        path.AddArc(rect.X, rect.Bottom - d, d, d, 90, 90);
        path.CloseFigure();
        return path;
    }

    private static Color Lighten(Color color, double amount) => Color.FromArgb(
        color.A,
        (int)Math.Min(255, color.R + 255 * amount),
        (int)Math.Min(255, color.G + 255 * amount),
        (int)Math.Min(255, color.B + 255 * amount));

    private static Color Darken(Color color, double amount) => Color.FromArgb(
        color.A,
        (int)Math.Max(0, color.R * (1 - amount)),
        (int)Math.Max(0, color.G * (1 - amount)),
        (int)Math.Max(0, color.B * (1 - amount)));

    private static Color? ParseColor(string? value)
    {
        if (string.IsNullOrWhiteSpace(value)) return null;
        try
        {
            var text = value!.Trim().TrimStart('#');
            if (text.Length == 6
                && int.TryParse(text, System.Globalization.NumberStyles.HexNumber, null, out var rgb))
            {
                return Color.FromArgb(255, (rgb >> 16) & 0xFF, (rgb >> 8) & 0xFF, rgb & 0xFF);
            }
        }
        catch
        {
            // 颜色写错就按名字散列
        }
        return null;
    }

    /// <summary>写一个只含 256×256 PNG 的 .ico，Windows Vista 以后都认这种格式。</summary>
    private static void WriteIco(Bitmap bitmap, string path)
    {
        using var png = new MemoryStream();
        bitmap.Save(png, System.Drawing.Imaging.ImageFormat.Png);
        var data = png.ToArray();

        using var file = File.Create(path);
        using var writer = new BinaryWriter(file);
        writer.Write((short)0);      // reserved
        writer.Write((short)1);      // type: icon
        writer.Write((short)1);      // count
        writer.Write((byte)0);       // width 256
        writer.Write((byte)0);       // height 256
        writer.Write((byte)0);       // palette
        writer.Write((byte)0);       // reserved
        writer.Write((short)1);      // planes
        writer.Write((short)32);     // bpp
        writer.Write(data.Length);
        writer.Write(6 + 16);        // offset
        writer.Write(data);
    }

    public static string SafeFileName(string? name, string fallback)
    {
        var text = string.IsNullOrWhiteSpace(name) ? fallback : name!.Trim();
        var invalid = Path.GetInvalidFileNameChars();
        var builder = new StringBuilder(text.Length);
        foreach (var c in text)
        {
            builder.Append(char.IsControl(c) || Array.IndexOf(invalid, c) >= 0 ? '-' : c);
        }

        var result = builder.ToString().Trim().Trim('.');
        if (result.Length == 0) result = fallback;
        if (result.Length > 60) result = result.Substring(0, 60).Trim();
        return result;
    }

    /// <summary>命令行参数里带空格的路径统一加引号。</summary>
    public static string Quote(string value) => "\"" + value.Replace("\"", "") + "\"";
}
