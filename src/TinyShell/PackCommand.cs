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
        string? directory = null;
        string? entry = null;
        string? output = null;
        string? title = null;
        string? iconPath = null;
        string? splashPath = null;
        string? downloadDir = null;
        var topMost = false;
        var autoStart = false;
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
                case "--dir":
                    directory = NextValue(args, ref i, "--dir");
                    break;
                case "--entry":
                    entry = NextValue(args, ref i, "--entry");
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
                case "--icon":
                    iconPath = NextValue(args, ref i, "--icon");
                    break;
                case "--splash":
                    splashPath = NextValue(args, ref i, "--splash");
                    break;
                case "--download-dir":
                    downloadDir = NextValue(args, ref i, "--download-dir");
                    break;
                case "--topmost":
                    topMost = true;
                    break;
                case "--autostart":
                    autoStart = true;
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

        var online = !string.IsNullOrWhiteSpace(url);
        var offline = !string.IsNullOrWhiteSpace(directory);
        if (online && offline)
            throw new ArgumentException("网址和 --dir 只能选一个");
        if (!online && !offline)
            throw new ArgumentException("缺少网址或 --dir。示例：TinyShell.exe pack https://example.com --out Example.exe");

        SinglePagePayload payload;
        string sourceText;
        if (offline)
        {
            var folder = Path.GetFullPath(directory!);
            if (!Directory.Exists(folder))
                throw new ArgumentException("网页目录不存在：" + folder);
            entry ??= DetectEntry(folder);
            if (string.IsNullOrWhiteSpace(entry))
                throw new ArgumentException("目录里没有入口页，请用 --entry 指定一个 .html 文件");
            var bundle = SinglePageStore.BuildBundle(folder);
            payload = new SinglePagePayload
            {
                Url = "",
                Entry = entry!.Replace('\\', '/'),
                Bundle = bundle,
                Title = title ?? new DirectoryInfo(folder).Name,
                Width = width,
                Height = height
            };
            sourceText = "offline " + folder;
        }
        else
        {
            payload = new SinglePagePayload
            {
                Url = url!.Trim(),
                Title = title ?? "",
                Width = width,
                Height = height
            };
            if (string.IsNullOrWhiteSpace(payload.Title))
            {
                var host = new Uri(payload.Url).Host;
                payload.Title = host.StartsWith("www.", StringComparison.OrdinalIgnoreCase)
                    ? host.Substring(4)
                    : host;
            }
            sourceText = payload.Url;
        }

        payload.TopMost = topMost;
        payload.AutoStart = autoStart;
        payload.DownloadDir = downloadDir ?? "";
        if (!string.IsNullOrWhiteSpace(iconPath))
        {
            if (!File.Exists(iconPath)) throw new ArgumentException("图标不存在：" + iconPath);
            var bytes = File.ReadAllBytes(iconPath);
            if (bytes.Length > 1024 * 1024) throw new ArgumentException("图标不能超过 1 MB");
            payload.Icon = Convert.ToBase64String(bytes);
        }
        if (!string.IsNullOrWhiteSpace(splashPath))
        {
            if (!File.Exists(splashPath)) throw new ArgumentException("启动图不存在：" + splashPath);
            var bytes = File.ReadAllBytes(splashPath);
            if (bytes.Length > 3 * 1024 * 1024) throw new ArgumentException("启动图不能超过 3 MB");
            payload.Splash = Convert.ToBase64String(bytes);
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
        Out.WriteLine("mode:   " + sourceText);
        Out.WriteLine("title:  " + payload.Title);
        Out.WriteLine("size:   " + info.Length.ToString(CultureInfo.InvariantCulture) + " bytes");
        Out.WriteLine("sha256: " + hash);
        return 0;
    }


    private static string? DetectEntry(string folder)
    {
        foreach (var name in new[] { "index.html", "index.htm", "default.html", "default.htm" })
            if (File.Exists(Path.Combine(folder, name))) return name;

        var rootPages = Directory.GetFiles(folder, "*.htm*", SearchOption.TopDirectoryOnly);
        return rootPages.Length == 1 ? Path.GetFileName(rootPages[0]) : null;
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
          TinyShell.exe pack --dir <目录> --out <文件.exe> [选项]

        选项：
          --dir <目录>            把本地 HTML 目录打进 exe，断网也能用
          --entry <文件>          离线入口页，默认自动找 index.html / 唯一 html
          -o, --out <文件>        输出路径；不填则用标题放在当前目录
          --title <标题>          窗口标题，默认取网址主机名或目录名
          --width <像素>          初始宽度，默认 1100
          --height <像素>         初始高度，默认 800
          --icon <图片>           自定义窗口/任务栏图标（PNG/JPG）
          --splash <图片>         启动时先显示约 1.2 秒的启动图
          --topmost               窗口置顶
          --autostart             写入当前用户开机启动
          --download-dir <目录>   指定网页下载目录
          --force                 覆盖已存在的输出文件
          -h, --help              显示这份帮助

        示例：
          TinyShell.exe pack https://example.com --out Example.exe
          TinyShell.exe pack https://example.com/docs --out Docs.exe --title "内部文档" --width 1280 --height 900
          TinyShell.exe pack --dir .\site --out Site.exe --title "离线站点"

        生成的 exe 复用当前小壳宿主：在线只追加网址与窗口参数，--dir 会内嵌网页 zip；输出旁边会写一个 .sha256。
        """;
}
