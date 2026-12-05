using System;
using System.IO;
using System.Runtime.InteropServices;

namespace TinyShell;

/// <summary>
/// WebView2 的托管封装最终要 P/Invoke 到原生 WebView2Loader.dll。
/// 为了保持“一个 exe”，这里把 loader 作为资源带着，启动时释放到数据目录，
/// 再用 SetDllDirectory 把它加进 DLL 搜索路径（必须发生在任何 WebView2 调用之前）。
/// </summary>
internal static class NativeBootstrap
{
    private const string LoaderResource = "TinyShell.native.WebView2Loader.dll";

    [DllImport("kernel32.dll", CharSet = CharSet.Unicode, SetLastError = true)]
    private static extern bool SetDllDirectory(string path);

    public static void PrepareWebView2Loader()
    {
        try
        {
            using var stream = typeof(NativeBootstrap).Assembly.GetManifestResourceStream(LoaderResource);
            if (stream == null)
            {
                Log.Write("loader 未内置，改为依赖 exe 同目录的 WebView2Loader.dll");
                return;
            }

            var bytes = new byte[stream.Length];
            var offset = 0;
            while (offset < bytes.Length)
            {
                var read = stream.Read(bytes, offset, bytes.Length - offset);
                if (read <= 0) break;
                offset += read;
            }

            if (offset < bytes.Length)
            {
                Log.Write("loader 资源读取不完整");
                return;
            }

            var directory = Path.Combine(ShellPaths.DataRoot, "bin");
            Directory.CreateDirectory(directory);
            var target = Path.Combine(directory, "WebView2Loader.dll");

            if (!File.Exists(target) || new FileInfo(target).Length != bytes.Length)
            {
                var temp = target + ".tmp";
                File.WriteAllBytes(temp, bytes);
                if (File.Exists(target)) File.Delete(target);
                File.Move(temp, target);
            }

            if (!SetDllDirectory(directory))
            {
                Log.Write("SetDllDirectory 失败，WebView2 可能找不到 loader");
            }

            Log.Write("loader ready: " + target);
        }
        catch (Exception ex)
        {
            Log.Write("loader 准备失败: " + ex.Message);
        }
    }
}
