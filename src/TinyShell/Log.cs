using System;
using System.IO;

namespace TinyShell;

/// <summary>极简文件日志：全局锁 + 单文件 1MB 滚动，任何异常都不得影响主流程。</summary>
internal static class Log
{
    private static readonly object Gate = new();
    private static string _directory = Path.Combine(
        Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "TinyShell", "logs");
    private static string _file = Path.Combine(_directory, "tiny-shell.log");

    public static void UseDirectory(string directory)
    {
        lock (Gate)
        {
            _directory = directory;
            _file = Path.Combine(directory, "tiny-shell.log");
        }
        Write("log file: " + _file);
    }

    public static string FilePath
    {
        get { lock (Gate) return _file; }
    }

    public static void Write(string message)
    {
        try
        {
            lock (Gate)
            {
                Directory.CreateDirectory(_directory);
                var info = new FileInfo(_file);
                if (info.Exists && info.Length > 1024 * 1024)
                {
                    var rolled = _file + ".1";
                    if (File.Exists(rolled)) File.Delete(rolled);
                    File.Move(_file, rolled);
                }
                File.AppendAllText(_file,
                    $"[{DateTime.Now:yyyy-MM-dd HH:mm:ss.fff}] {message}{Environment.NewLine}");
            }
        }
        catch
        {
            // 日志失败不打断应用
        }
    }
}
