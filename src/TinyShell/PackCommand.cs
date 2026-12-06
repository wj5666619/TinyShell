using System;
using System.Globalization;
using System.IO;
using System.Text;
using System.Windows.Forms;

namespace TinyShell;

/// <summary>
/// 命令行打包：TinyShell.exe pack https://example.com --out Example.exe。
/// 复用当前 exe 作为宿主，把 payload 追加到尾部；不需要装 SDK，也不依赖 GUI。
/// </summary>
internal static class PackCommand
{
    public static bool IsPack(string[] args) =>
        args.Length > 0 && (args[0].Equals("pack", StringComparison.OrdinalIgnoreCase)
                            || args[0].Equals("--pack", StringComparison.OrdinalIgnoreCase));

    private static readonly TextWriter Out = new StreamWriter(Console.OpenStandardOutput(), new UTF8Encoding(false)) { AutoFlush = true };

    public static int Run(string[] args)
    {
        try
        {
            return Execute(args);
        }
        catch (Exception ex)
        {
            try { Out.WriteLine("error: " + ex.Message); } catch { }
            return 1;
        }
    }

    private static int Execute(string[] args)
    {
        try { Console.OutputEncoding = Encoding.UTF8; } catch { }
        if (args.Length == 1 || HasFlag(args, "--help") || HasFlag(args, "-h"))
        {
            Out.WriteLine(HelpText);
            return 0;
        }

        string? url = null;
        string? output = null;
        string? title = null;
        var width = 1100;
        var height = 800;
        var force = false;

        for (var i = 1; i < args.Length; i++)
        {
            var arg = args[i];
            switch (arg.ToLowerInvariant())
            {
                case "--url":
                    url = NextValue(args, ref i, "--url");
                    break;
                case "-o":
                case "--out":
                    output = NextValue(args, ref i, "--out");
                    break;
                case "--title":
                    title = NextValue(args, ref i, "--title");
                    break;
                case "--width":
                    width = ParseInt(NextValue(args, ref i, "--width"), "--width");
                    break;
                case "--height":
                    height = ParseInt(NextValue(args, ref i, "--height"), "--height");
                    break;
                case "--force":
                    force = true;
                    break;
                default:
                    if (arg.StartsWith("-"))
                        throw new ArgumentException("不认识这个选项：" + arg);
                    if (url != null)
                        throw new ArgumentException("只能指定一个网址，多余的参数：" + arg);
                    url = arg;
                    break;
            }
        }

        if (string.IsNullOrWhiteSpace(url))
            throw new ArgumentException("缺少网址。示例：TinyShell.exe pack https://example.com --out Example.exe");

        var payload = new SinglePagePayload { Url = url!.Trim(), Title = title ?? "", Width = width, Height = height };

        if (string.IsNullOrWhiteSpace(payload.Title))
        {
            var host = new Uri(payload.Url).Host;
            payload.Title = host.StartsWith("www.", StringComparison.OrdinalIgnoreCase)
                ? host.Substring(4)
                : host;
        }

        payload.Validate();

        output ??= Path.Combine(Directory.GetCurrentDirectory(), SafeFileName(payload.Title) + ".exe");
        output = Path.GetFullPath(output);
        if (!output.EndsWith(".exe", StringComparison.OrdinalIgnoreCase))
            throw new ArgumentException("输出文件必须用 .exe 结尾：" + output);
        if (File.Exists(output) && !force)
            throw new IOException("目标已存在：" + output + "\n确认覆盖请加 --force");

        var hash = SinglePageStore.BuildFrom(Application.ExecutablePath, payload, output);
        var info = new FileInfo(output);
        Out.WriteLine("packed: " + output);
        Out.WriteLine("title:  " + payload.Title);
        Out.WriteLine("size:   " + info.Length.ToString(CultureInfo.InvariantCulture) + " bytes");
        Out.WriteLine("sha256: " + hash);
        return 0;
    }

    private static int ParseInt(string value, string flag)
    {
        if (!int.TryParse(value, NumberStyles.Integer, CultureInfo.InvariantCulture, out var number))
            throw new ArgumentException(flag + " 需要一个整数，但拿到的是 " + value);
        return number;
    }

    private static bool HasFlag(string[] args, string flag)
    {
        foreach (var arg in args)
            if (arg.Equals(flag, StringComparison.OrdinalIgnoreCase)) return true;
        return false;
    }

    private static string NextValue(string[] args, ref int index, string flag)
    {
        if (index + 1 >= args.Length) throw new ArgumentException(flag + " 后面需要一个值");
        var value = args[index + 1];
        if (value.StartsWith("-", StringComparison.Ordinal))
            throw new ArgumentException(flag + " 后面需要一个值，但拿到的是 " + value);
        index++;
        return value;
    }

    private static string SafeFileName(string value)
    {
        var invalid = Path.GetInvalidFileNameChars();
        foreach (var c in invalid) value = value.Replace(c, '_');
        return string.IsNullOrWhiteSpace(value) ? "TinyShell" : value.Trim();
    }

    private const string HelpText = """
        小壳 TinyShell — 网页打包成单页 exe

        用法：
          TinyShell.exe pack <网址> --out <文件.exe> [选项]

        选项：
          -o, --out <文件>        输出路径；不填则用网址主机名放在当前目录
          --title <标题>          窗口标题，默认取网址主机名
          --width <像素>          初始宽度，默认 1100
          --height <像素>         初始高度，默认 800
          --force                 覆盖已存在的输出文件
          -h, --help              显示这份帮助

        示例：
          TinyShell.exe pack https://example.com --out Example.exe
          TinyShell.exe pack https://example.com/docs --out Docs.exe --title "内部文档" --width 1280 --height 900

        生成的 exe 复用当前小壳宿主，只追加网页地址与窗口参数；输出旁边会写一个 .sha256。
        """;
}
