using System;
using System.Drawing;
using System.Runtime.InteropServices;
using System.Windows.Forms;

namespace TinyShell;

/// <summary>手动检查更新时显示的下载进度窗。自动后台检查不弹窗，避免打断用户。</summary>
internal sealed class UpdateProgressForm : Form
{
    private readonly string _version;
    private readonly Label _title;
    private readonly Label _detail;
    private readonly Label _percent;
    private readonly Label _size;
    private readonly BarPanel _bar;

    public UpdateProgressForm(string version)
    {
        _version = version;
        Text = "下载更新";
        ClientSize = new Size(420, 154);
        FormBorderStyle = FormBorderStyle.FixedDialog;
        StartPosition = FormStartPosition.CenterParent;
        MaximizeBox = false;
        MinimizeBox = false;
        ShowIcon = false;
        ShowInTaskbar = false;
        BackColor = Color.FromArgb(15, 19, 24);
        ForeColor = Color.FromArgb(215, 225, 234);
        Font = new Font("Microsoft YaHei UI", 9f, FontStyle.Regular, GraphicsUnit.Point);

        _title = new Label
        {
            Text = $"正在下载 v{_version}",
            AutoSize = true,
            Location = new Point(20, 18),
            ForeColor = Color.FromArgb(236, 244, 250),
            Font = new Font("Microsoft YaHei UI", 11f, FontStyle.Bold, GraphicsUnit.Point)
        };
        _detail = new Label
        {
            Text = "正在连接下载源",
            AutoEllipsis = true,
            Location = new Point(20, 52),
            Size = new Size(380, 20),
            ForeColor = Color.FromArgb(139, 152, 165)
        };
        _bar = new BarPanel
        {
            Location = new Point(20, 86),
            Size = new Size(380, 10)
        };
        _percent = new Label
        {
            Text = "0%",
            AutoSize = true,
            Location = new Point(20, 108),
            ForeColor = Color.FromArgb(61, 224, 192),
            Font = new Font("Microsoft YaHei UI", 9f, FontStyle.Bold, GraphicsUnit.Point)
        };
        _size = new Label
        {
            Text = "",
            AutoSize = false,
            TextAlign = ContentAlignment.TopRight,
            Location = new Point(220, 108),
            Size = new Size(180, 20),
            ForeColor = Color.FromArgb(139, 152, 165)
        };

        Controls.AddRange(new Control[] { _title, _detail, _bar, _percent, _size });
    }

    protected override void OnHandleCreated(EventArgs e)
    {
        base.OnHandleCreated(e);
        if (Environment.OSVersion.Version.Major < 10) return;

        // Windows 10/11：让原生标题栏跟深色窗体一致，避免下载窗顶着一条白条。
        var dark = 1;
        try { DwmSetWindowAttribute(Handle, 20, ref dark, sizeof(int)); }
        catch { /* 旧系统没有这个属性，保持默认标题栏 */ }
    }

    [DllImport("dwmapi.dll")]
    private static extern int DwmSetWindowAttribute(
        IntPtr hwnd, int attribute, ref int value, int size);

    public void Report(UpdateService.DownloadProgress progress)
    {
        if (IsDisposed || Disposing) return;
        if (InvokeRequired)
        {
            BeginInvoke(new Action<UpdateService.DownloadProgress>(Report), progress);
            return;
        }

        _title.Text = progress.Phase == "done"
            ? $"v{_version} 下载完成"
            : $"正在下载 v{_version}";
        _detail.Text = progress.Message ?? "正在下载";
        if (progress.SourceCount > 1)
            _detail.Text += $"（来源 {progress.SourceIndex}/{progress.SourceCount}）";

        var percent = progress.Percent;
        if (percent >= 0 && progress.Phase == "download")
        {
            _bar.Value = percent;
            _percent.Text = percent + "%";
        }
        else if (progress.Phase == "done")
        {
            _bar.Value = 100;
            _percent.Text = "100%";
        }
        else if (progress.Phase == "verifying")
        {
            _bar.Value = 100;
            _percent.Text = "校验中";
        }
        else
        {
            _bar.Value = 0;
            _percent.Text = progress.Phase == "source-failed" ? "重试" : "连接中";
        }

        _size.Text = progress.Total.HasValue
            ? $"{FormatBytes(progress.Received)} / {FormatBytes(progress.Total.Value)}"
            : FormatBytes(progress.Received);
    }

    private static string FormatBytes(long bytes)
    {
        if (bytes >= 1024 * 1024) return $"{bytes / 1024.0 / 1024.0:F1} MB";
        if (bytes >= 1024) return $"{bytes / 1024.0:F0} KB";
        return bytes + " B";
    }

    private sealed class BarPanel : Control
    {
        private int _value;

        public BarPanel()
        {
            SetStyle(ControlStyles.UserPaint | ControlStyles.AllPaintingInWmPaint |
                     ControlStyles.OptimizedDoubleBuffer, true);
            BackColor = Color.FromArgb(26, 34, 43);
        }

        public int Value
        {
            get => _value;
            set
            {
                var v = Math.Max(0, Math.Min(100, value));
                if (v == _value) return;
                _value = v;
                Invalidate();
            }
        }

        protected override void OnPaint(PaintEventArgs e)
        {
            e.Graphics.Clear(Color.FromArgb(26, 34, 43));
            if (_value <= 0) return;
            var width = (int)Math.Round(Width * _value / 100.0);
            using var brush = new SolidBrush(Color.FromArgb(61, 224, 192));
            e.Graphics.FillRectangle(brush, 0, 0, width, Height);
        }
    }
}
