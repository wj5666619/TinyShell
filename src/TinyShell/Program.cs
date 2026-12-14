using System;
using System.IO;
using System.Net;
using System.Reflection;
using System.Windows.Forms;
using Microsoft.Web.WebView2.Core;

namespace TinyShell;

internal static class Program
{
    [STAThread]
    private static int Main(string[] args)
    {
        // .NET Framework 在部分系统上仍默认 TLS 1.0；GitHub Pages/Release 只接受 TLS 1.2。
        ServicePointManager.SecurityProtocol |= SecurityProtocolType.Tls12;
        Log.Write("TinyShell start: " + string.Join(" ", args));

        if (PackCommand.IsPack(args))
            return PackCommand.Run(args);

        Application.EnableVisualStyles();
        Application.SetCompatibleTextRenderingDefault(false);
        Application.SetUnhandledExceptionMode(UnhandledExceptionMode.CatchException);
        Application.ThreadException += (_, e) =>
        {
            Log.Write("ui exception: " + e.Exception);
            ShowError("界面线程出现异常：\n" + e.Exception.Message);
        };

        var singlePayload = SinglePageStore.ReadSelf();
        if (singlePayload != null)
        {
            return RunSinglePage(singlePayload);
        }

        LaunchOptions options;
        try
        {
            options = LaunchOptions.Parse(args);
        }
        catch (ArgumentException ex)
        {
            ShowError(ex.Message);
            return 1;
        }

        if (options.Help)
        {
            MessageBox.Show(LaunchOptions.HelpText, "小壳 TinyShell",
                MessageBoxButtons.OK, MessageBoxIcon.Information);
            return 0;
        }

        // MCP 只是个转发进程，不碰 WebView2，也不读 app.json。
        if (options.Mcp)
            return McpServer.Run(options);

        // AI 浏览器模式：无界面常驻，起 CDP + 本地 HTTP。
        if (options.Ai)
        {
            Log.UseDirectory(Path.Combine(ShellPaths.DataRoot, "ai", "logs"));
            Log.Write($"ai mode: cdp={options.CdpPort} api={options.ApiPort} visible={options.AiVisible}");

            try
            {
                NativeBootstrap.PrepareWebView2Loader();
                var runtime = CoreWebView2Environment.GetAvailableBrowserVersionString();
                Log.Write("webview2 runtime: " + runtime);
            }
            catch (Exception ex)
            {
                Log.Write("ai mode webview2 missing: " + ex.Message);
                Console.Error.WriteLine("缺少 WebView2 运行时，AI 浏览器起不来：" + ex.Message);
                return 2;
            }

            return AiBrowserHost.Run(options);
        }

        AppConfig config;
        try
        {
            config = AppConfig.Load(options.ConfigPath);
        }
        catch (Exception ex)
        {
            Log.Write("config error: " + ex);
            ShowError($"配置文件有问题：\n{ex.Message}");
            return 1;
        }

        var appId = ShellPaths.Sanitize(config.Name);
        Log.UseDirectory(Path.Combine(ShellPaths.AppData(appId), "logs"));
        Log.Write($"TinyShell {VersionText()} / app={appId} / dev={options.Dev}");

        // 必须在任何 WebView2 调用之前把原生 loader 准备好
        NativeBootstrap.PrepareWebView2Loader();

        try
        {
            var runtime = CoreWebView2Environment.GetAvailableBrowserVersionString();
            Log.Write("webview2 runtime: " + runtime);
        }
        catch (Exception ex)
        {
            Log.Write("webview2 runtime missing: " + ex.Message);
            var answer = MessageBox.Show(
                "这台电脑缺少 WebView2 运行时。\nWindows 10/11 通常已经自带；点“是”打开官方下载页，安装后重新启动小壳。",
                "小壳 TinyShell", MessageBoxButtons.YesNo, MessageBoxIcon.Warning);
            if (answer == DialogResult.Yes)
            {
                Shell.OpenExternal("https://go.microsoft.com/fwlink/p/?LinkId=2124703");
            }
            return 2;
        }

        SingleInstance? single = null;
        if (config.SingleInstance && !options.NoSingleInstance)
        {
            single = new SingleInstance(appId);
            if (!single.TryAcquire())
            {
                single.NotifyRunning(options.OpenToolId, options.OpenFilePath);
                Log.Write("another instance is running, exiting");
                return 0;
            }
        }

        string webRoot;
        try
        {
            webRoot = ShellPaths.ResolveWebRoot(config, options).Root;
        }
        catch (Exception ex)
        {
            Log.Write("web root error: " + ex);
            ShowError(ex.Message);
            single?.Dispose();
            return 1;
        }

        var entry = Path.Combine(webRoot, config.Entry);
        if (!File.Exists(entry))
        {
            Log.Write("home page missing: " + entry);
            ShowError($"首页文件不存在：{entry}\n\n网页根目录：{webRoot}\n检查 app.json 的 entry，或把页面放到 exe 旁边的 app 目录。");
            single?.Dispose();
            return 1;
        }

        ToolCatalog catalog;
        var userToolsPath = Path.Combine(ShellPaths.AppData(appId), "tools.json");
        var initialToolsPath = !string.IsNullOrWhiteSpace(options.ToolsPath)
            ? options.ToolsPath
            : (File.Exists(userToolsPath) ? userToolsPath : null);

        try
        {
            catalog = ToolCatalog.Load(initialToolsPath);
        }
        catch (Exception ex)
        {
            Log.Write("tools error: " + ex);
            if (!string.IsNullOrWhiteSpace(options.ToolsPath) || !File.Exists(userToolsPath))
            {
                ShowError("工具列表有问题：\n" + ex.Message);
                single?.Dispose();
                return 1;
            }

            // 用户工具库损坏时退回安装自带列表，避免应用直接打不开。
            Log.Write("user tools broken, falling back to built-in list");
            try
            {
                catalog = ToolCatalog.Load(null);
            }
            catch (Exception fallback)
            {
                Log.Write("fallback tools error: " + fallback);
                ShowError("用户工具库和内置工具列表都无法读取：\n" + ex.Message);
                single?.Dispose();
                return 1;
            }
        }

        EnsureLabCards(catalog, options, userToolsPath, appId);

        try
        {
            using var window = new ShellWindow(config, webRoot, options, single, catalog);
            Application.Run(window);
            return 0;
        }
        catch (Exception ex)
        {
            Log.Write("fatal: " + ex);
            ShowError("启动失败：\n" + ex.Message + "\n\n日志：" + Log.FilePath);
            return 1;
        }
        finally
        {
            single?.Dispose();
        }
    }

    private static int RunSinglePage(SinglePagePayload payload)
    {
        var appId = "single-" + payload.Key;
        try
        {
            Log.UseDirectory(Path.Combine(ShellPaths.AppData(appId), "logs"));
            Log.Write($"single page mode: {payload.Title} -> {payload.Url}");

            NativeBootstrap.PrepareWebView2Loader();
            var runtime = CoreWebView2Environment.GetAvailableBrowserVersionString();
            Log.Write("webview2 runtime: " + runtime);

            using var window = new SinglePageWindow(payload);
            Application.Run(window);
            return 0;
        }
        catch (Exception ex)
        {
            Log.Write("single page fatal: " + ex);
            var runtimeMissing = ex.Message.IndexOf("WebView2", StringComparison.OrdinalIgnoreCase) >= 0;
            if (runtimeMissing)
            {
                var answer = MessageBox.Show(
                    "这台电脑缺少 WebView2 运行时。\n点“是”打开官方下载页，安装后重新打开这个 exe。",
                    "小壳单页", MessageBoxButtons.YesNo, MessageBoxIcon.Warning);
                if (answer == DialogResult.Yes)
                    Shell.OpenExternal("https://go.microsoft.com/fwlink/p/?LinkId=2124703");
                return 2;
            }

            ShowError("单页程序启动失败：\n" + ex.Message + "\n\n日志：" + Log.FilePath);
            return 1;
        }
    }

    private static void EnsureLabCards(ToolCatalog catalog, LaunchOptions options,
        string userToolsPath, string appId)
    {
        if (!string.IsNullOrWhiteSpace(options.ToolsPath)) return;
        if (!File.Exists(userToolsPath)) return;
        if (catalog.SourcePath != userToolsPath) return;

        var marker = Path.Combine(ShellPaths.AppData(appId), "lab-tools-1.6");
        if (File.Exists(marker)) return;

        try
        {
            catalog.AppendEmbeddedTools(new[]
            {
                "lab-lan", "lab-whisper", "lab-hardware", "lab-qr",
                "lab-api", "lab-syncthing", "lab-tts", "lab-ollama"
            }, userToolsPath);
            File.WriteAllText(marker, DateTime.Now.ToString("yyyy-MM-dd HH:mm:ss"));
        }
        catch (Exception ex)
        {
            Log.Write("ensure lab cards failed: " + ex.Message);
        }
    }

    public static string VersionText()
    {
        var version = Assembly.GetExecutingAssembly().GetName().Version;
        return version == null ? "0.0.0" : $"{version.Major}.{version.Minor}.{version.Build}";
    }

    private static void ShowError(string message) =>
        MessageBox.Show(message, "小壳 TinyShell", MessageBoxButtons.OK, MessageBoxIcon.Error);
}
