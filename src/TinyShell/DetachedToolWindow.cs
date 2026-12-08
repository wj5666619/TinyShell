using System;
using System.Drawing;
using System.IO;
using System.Threading.Tasks;
using System.Windows.Forms;
using Microsoft.Web.WebView2.Core;
using Microsoft.Web.WebView2.WinForms;

namespace TinyShell;

/// <summary>把单个工具放进独立的顶层窗口；不依赖主窗口标签栏，适合临时多屏对照。</summary>
internal sealed class DetachedToolWindow : Form
{
    private readonly WebView2 _view;
    private readonly CoreWebView2Environment _environment;
    private readonly ToolDefinition _tool;
    private readonly string _webRoot;
    private readonly string _profile;
    private readonly string _bridgeScript;
    private readonly string? _injection;
    private bool _ready;

    public DetachedToolWindow(CoreWebView2Environment environment, ToolDefinition tool,
        string webRoot, string profile, string bridgeScript)
    {
        _environment = environment;
        _tool = tool;
        _webRoot = webRoot;
        _profile = profile;
        _bridgeScript = bridgeScript;
        _injection = Injection.Build(tool);

        Text = tool.Name + " · 独立窗口";
        Width = 1120;
        Height = 760;
        MinimumSize = new Size(560, 380);
        StartPosition = FormStartPosition.CenterScreen;
        BackColor = Color.FromArgb(14, 17, 23);

        _view = new WebView2
        {
            Dock = DockStyle.Fill,
            AllowExternalDrop = false,
            DefaultBackgroundColor = BackColor
        };
        Controls.Add(_view);
        Shown += async (_, _) => await InitializeAsync();
        FormClosed += (_, _) =>
        {
            try { _view.Dispose(); } catch { /* 窗口关闭时忽略释放异常 */ }
        };
    }

    private async Task InitializeAsync()
    {
        if (_ready) return;
        _ready = true;
        try
        {
            var options = _environment.CreateCoreWebView2ControllerOptions();
            options.ProfileName = _profile;
            await _view.EnsureCoreWebView2Async(_environment, options);
        }
        catch (Exception ex)
        {
            Log.Write($"detached profile failed, using default: {ex.Message}");
            await _view.EnsureCoreWebView2Async(_environment);
        }

        var core = _view.CoreWebView2;
        if (core == null) return;

        core.Settings.IsStatusBarEnabled = false;
        core.Settings.IsSwipeNavigationEnabled = false;
        core.Settings.IsZoomControlEnabled = false;
        core.Settings.AreDefaultContextMenusEnabled = true;
        core.Settings.AreDevToolsEnabled = false;
        core.Settings.IsPasswordAutosaveEnabled = false;
        core.Settings.IsGeneralAutofillEnabled = false;

        core.DocumentTitleChanged += (_, _) =>
        {
            var title = core.DocumentTitle?.Trim();
            if (!string.IsNullOrWhiteSpace(title)) Text = title + " · 独立窗口";
        };
        core.NewWindowRequested += (_, e) =>
        {
            e.Handled = true;
            if (Uri.TryCreate(e.Uri, UriKind.Absolute, out var uri) &&
                (uri.Scheme == "http" || uri.Scheme == "https" || uri.Scheme == "mailto"))
            {
                Shell.OpenExternal(e.Uri);
            }
        };
        core.ProcessFailed += (_, e) => Log.Write($"detached process failed: {e.ProcessFailedKind}");

        await core.AddScriptToExecuteOnDocumentCreatedAsync(_bridgeScript);
        if (_injection != null)
        {
            try { await core.AddScriptToExecuteOnDocumentCreatedAsync(_injection); }
            catch (Exception ex) { Log.Write($"detached inject failed: {ex.Message}"); }
        }

        if (_tool.IsOnline)
        {
            core.Navigate(_tool.Url);
            return;
        }

        var path = Path.Combine(_webRoot, _tool.Path ?? "");
        if (!File.Exists(path)) return;
        core.Navigate(new Uri(path).AbsoluteUri);
    }
}
