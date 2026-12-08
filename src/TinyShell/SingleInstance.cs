using System;
using System.IO;
using System.IO.Pipes;
using System.Runtime.InteropServices;
using System.Threading;

namespace TinyShell;

/// <summary>
/// 单实例：命名互斥量判重，命名管道把“show”传给已在运行的实例。
/// 两个名字都必须基于同一 appId，否则不同名字的小工具之间会互相干扰。
/// </summary>
internal sealed class SingleInstance : IDisposable
{
    private readonly Mutex _mutex;
    private readonly string _mutexName;
    private readonly string _pipeName;
    private Thread? _listener;
    private volatile bool _stopping;
    private bool _owned;
    private bool _disposed;

    public SingleInstance(string appId)
    {
        _mutexName = @"Local\TinyShell." + appId;
        _pipeName = "TinyShell." + appId;
        _mutex = new Mutex(false, _mutexName);
        Log.Write("instance name: " + _mutexName);
    }

    public event Action? ShowRequested;

    /// <summary>第二个实例带了 --open：请首个实例把对应工具打开。</summary>
    public event Action<string>? OpenRequested;

    /// <summary>第二个实例带了 --open-file：工具 id（可为空）和文件路径。</summary>
    public event Action<string, string>? OpenFileRequested;

    [DllImport("user32.dll")]
    private static extern bool AllowSetForegroundWindow(int processId);

    public bool TryAcquire()
    {
        try
        {
            _owned = _mutex.WaitOne(0);
        }
        catch (AbandonedMutexException)
        {
            // 上一个实例异常退出，互斥量已由本进程接管
            _owned = true;
        }

        if (_owned) StartListener();
        return _owned;
    }

    /// <summary>第二个实例调用：请求首个实例把窗口拿出来，然后自己退出。</summary>
    public void NotifyRunning(string? openToolId = null, string? openFile = null)
    {
        // 刚被用户启动的进程持有前台权限，把它让给已经在运行的那个实例，
        // 否则 SetForegroundWindow 会被系统拦下，窗口只会闪一下任务栏。
        try { AllowSetForegroundWindow(-1); }
        catch (Exception ex) { Log.Write("AllowSetForegroundWindow failed: " + ex.Message); }

        try
        {
            using var client = new NamedPipeClientStream(".", _pipeName, PipeDirection.Out);
            client.Connect(1500);
            using var writer = new StreamWriter(client);
            var message = "show";
            if (!string.IsNullOrWhiteSpace(openFile))
                message = "openfile " + (openToolId ?? "") + "\t" + openFile;
            else if (!string.IsNullOrWhiteSpace(openToolId))
                message = "open " + openToolId!.Trim();
            writer.WriteLine(message);
            writer.Flush();
            Log.Write("notified running instance: " + message);
        }
        catch (Exception ex)
        {
            Log.Write("notify running instance failed: " + ex.Message);
        }
    }

    private void StartListener()
    {
        _listener = new Thread(Listen) { IsBackground = true, Name = "tiny-shell-ipc" };
        _listener.Start();
    }

    private void Listen()
    {
        while (!_stopping)
        {
            try
            {
                using var server = new NamedPipeServerStream(
                    _pipeName, PipeDirection.In, 1, PipeTransmissionMode.Byte, PipeOptions.None);
                server.WaitForConnection();
                using var reader = new StreamReader(server);
                var message = reader.ReadLine() ?? "";
                if (message == "show")
                {
                    ShowRequested?.Invoke();
                }
                else if (message.StartsWith("open ", StringComparison.Ordinal) && message.Length > 5)
                {
                    OpenRequested?.Invoke(message.Substring(5).Trim());
                }
                else if (message.StartsWith("openfile ", StringComparison.Ordinal)
                         && message.Length > 9)
                {
                    var payload = message.Substring(9);
                    var split = payload.IndexOf('\t');
                    var toolId = split >= 0 ? payload.Substring(0, split) : payload;
                    var file = split >= 0 ? payload.Substring(split + 1) : "";
                    if (file.Length > 0) OpenFileRequested?.Invoke(toolId, file);
                }
            }
            catch (Exception ex)
            {
                if (_stopping) return;
                Log.Write("ipc listener error: " + ex.Message);
                Thread.Sleep(50);
            }
        }
    }

    public void Dispose()
    {
        if (_disposed) return;
        _disposed = true;
        _stopping = true;

        // 用一个空连接把阻塞在 WaitForConnection 的线程放出来
        try
        {
            using var client = new NamedPipeClientStream(".", _pipeName, PipeDirection.Out);
            client.Connect(300);
            using var writer = new StreamWriter(client);
            writer.WriteLine("bye");
            writer.Flush();
        }
        catch
        {
            // 忽略：监听线程本来就要退出了
        }

        try { _listener?.Join(500); } catch { }

        if (_owned)
        {
            try { _mutex.ReleaseMutex(); } catch { }
        }

        _mutex.Dispose();
    }
}
