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

    // ——— AI 浏览器模式 ———
    public bool Ai { get; private set; }
    public bool Ui { get; private set; }
    public bool Mcp { get; private set; }
    public bool AiVisible { get; private set; }
    public int CdpPort { get; private set; } = 9222;
    public int ApiPort { get; private set; } = 9333;
    public string? ProfileDir { get; private set; }
    public string? AiUrl { get; private set; }
    public string? ApiToken { get; private set; }
    public int AiNavTimeoutMs { get; private set; } = 20000;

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
                case "--ai":
                case "--headless":
                    options.Ai = true;
                    break;
                case "--ui":
                    options.Ui = true;
                    options.Ai = false;
                    break;
                case "--mcp":
                    options.Mcp = true;
                    break;
                case "--ai-visible":
                    options.AiVisible = true;
                    break;
                case "--cdp-port":
                    options.CdpPort = NextInt(args, ref i, "--cdp-port", 9222);
                    break;
                case "--api-port":
                    options.ApiPort = NextInt(args, ref i, "--api-port", 9333);
                    break;
                case "--profile":
                    options.ProfileDir = NextValue(args, ref i, "--profile");
                    break;
                case "--ai-url":
                    options.AiUrl = NextValue(args, ref i, "--ai-url");
                    break;
                case "--api-token":
                    options.ApiToken = NextValue(args, ref i, "--api-token");
                    break;
                case "--nav-timeout":
                    options.AiNavTimeoutMs = NextInt(args, ref i, "--nav-timeout", 20000);
                    break;
            }
        }

        // 默认形态是给 AI 用的无头浏览器；只有明确要工作台（--ui 或工作台专属参数）才开界面。
        if (!options.Ai && !options.Mcp && !options.Ui)
        {
            var uiIntent = options.Dev
                || options.AppDir != null
                || options.ConfigPath != null
                || options.ToolsPath != null
                || options.OpenToolId != null
                || options.OpenFilePath != null
                || options.Help;
            if (!uiIntent) options.Ai = true;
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

    private static int NextInt(string[] args, ref int index, string flag, int fallback)
    {
        if (index + 1 >= args.Length) throw new ArgumentException($"{flag} 后面需要跟一个数字");
        if (!int.TryParse(args[index + 1], out var value) || value <= 0 || value > 65535)
            throw new ArgumentException($"{flag} 需要 1–65535 之间的端口或毫秒数，收到 {args[index + 1]}");
        index++;
        return value == 0 ? fallback : value;
    }

    public const string HelpText = """
        小壳 TinyShell — 给 AI 用的无头浏览器，也能把网页工具收进一个窗口

        用法：TinyShell.exe [选项]

          （不带参数）              直接起 AI 浏览器：无界面常驻，CDP 9222 + 本地接口 9333
          --ui                      打开工具工作台（原来的形态）
          --ai                      AI 浏览器模式（默认形态，写出来更明确）
          --mcp                     以 MCP（stdio）服务运行，转发到已启动的 AI 浏览器
          --ai-visible              AI 模式下把窗口显示出来，方便人工排查
          --cdp-port <端口>         DevTools 协议端口，默认 9222
          --api-port <端口>         本地 HTTP 接口端口，默认 9333
          --profile <目录>          AI 模式的浏览器数据目录
          --ai-url <网址>           启动后先打开这个网址
          --api-token <字符串>      要求每个请求带 X-TinyShell-Token
          --nav-timeout <毫秒>      单次导航超时，默认 20000

          --dev                     开发模式：开发者工具、右键菜单、页面热重载（隐含 --ui）
          --app <目录>              指定网页目录（覆盖 exe 旁的 app 目录）
          --config <文件>           指定配置文件（默认 exe 同目录 app.json）
          --tools <文件>            指定工具列表（默认 exe 同目录 tools.json）
          --open <工具 id>          启动后直接打开某个工具
          --open-file <文件>        配合 --open 把文件交给工具页；单独使用则从卡片选择
          --no-single-instance      跳过单实例限制，允许多开
          -h, --help                显示这份帮助

        资源查找顺序：--app 目录 → exe 旁的 app 目录 → exe 内置网页包
        工具列表查找顺序：--tools → exe 旁的 tools.json → exe 内置列表

        AI 模式接口（全部只绑 127.0.0.1）：
          GET  /health /url /text /html /screenshot /pdf /cookies
          POST /navigate /click /type /press /eval /wait /viewport
               /back /forward /reload /shutdown
        """;
}
