using System;

namespace TinyShell;

/// <summary>命令行参数。所有开关都保持“不给就默认”的行为，方便直接双击运行。</summary>
internal sealed class LaunchOptions
{
    public bool Dev { get; private set; }
    public bool Help { get; private set; }
    public bool NoSingleInstance { get; private set; }
    public string? AppDir { get; private set; }
    public string? ConfigPath { get; private set; }
    public string? ToolsPath { get; private set; }
    public string? OpenToolId { get; private set; }
    public string? OpenFilePath { get; private set; }

    public static LaunchOptions Parse(string[] args)
    {
        var options = new LaunchOptions();
        for (var i = 0; i < args.Length; i++)
        {
            var arg = args[i];
            switch (arg.ToLowerInvariant())
            {
                case "--dev":
                    options.Dev = true;
                    break;
                case "--help":
                case "-h":
                case "/?":
                    options.Help = true;
                    break;
                case "--no-single-instance":
                    options.NoSingleInstance = true;
                    break;
                case "--app":
                    options.AppDir = NextValue(args, ref i, "--app");
                    break;
                case "--config":
                    options.ConfigPath = NextValue(args, ref i, "--config");
                    break;
                case "--tools":
                    options.ToolsPath = NextValue(args, ref i, "--tools");
                    break;
                case "--open":
                    options.OpenToolId = NextValue(args, ref i, "--open");
                    break;
                case "--open-file":
                    options.OpenFilePath = NextValue(args, ref i, "--open-file");
                    break;
            }
        }

        return options;
    }

    private static string NextValue(string[] args, ref int index, string flag)
    {
        if (index + 1 >= args.Length) throw new ArgumentException($"{flag} 后面需要跟一个路径");
        var value = args[index + 1];
        if (value.StartsWith("-")) throw new ArgumentException($"{flag} 后面需要跟一个路径，但拿到的是 {value}");
        index++;
        return value;
    }

    public const string HelpText = """
        小壳工作台 TinyShell — 把网页工具收进一个 Windows 窗口

        用法：TinyShell.exe [选项]

          pack <网址> --out <文件>  命令行打包单页 exe；详细参数用 pack --help
          --dev                    开发模式：开发者工具、右键菜单、页面热重载
          --app <目录>             指定网页目录（覆盖 exe 旁的 app 目录）
          --config <文件>          指定配置文件（默认 exe 同目录 app.json）
          --tools <文件>           指定工具列表（默认 exe 同目录 tools.json）
          --open <工具 id>         启动后直接打开某个工具
          --open-file <文件>       配合 --open 把文件交给工具页；单独使用则从卡片选择
          --no-single-instance     跳过单实例限制，允许多开
          -h, --help               显示这份帮助

        资源查找顺序：--app 目录 → exe 旁的 app 目录 → exe 内置网页包
        工具列表查找顺序：--tools → exe 旁的 tools.json → exe 内置列表
        """;
}
