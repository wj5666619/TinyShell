using System;
using System.Drawing;
using System.IO;
using System.Windows.Forms;

namespace TinyShell;

/// <summary>导出单页 EXE 前的小选项面板：窗口尺寸、图标、启动图、置顶、开机启动和下载目录。</summary>
internal sealed class ExportOptionsForm : Form
{
    private readonly NumericUpDown _width;
    private readonly NumericUpDown _height;
    private readonly CheckBox _topMost;
    private readonly CheckBox _autoStart;
    private readonly TextBox _icon;
    private readonly TextBox _splash;
    private readonly TextBox _download;

    public int WindowWidth => (int)_width.Value;
    public int WindowHeight => (int)_height.Value;
    public bool TopMostWindow => _topMost.Checked;
    public bool AutoStart => _autoStart.Checked;
    public string IconPath => _icon.Text.Trim();
    public string SplashPath => _splash.Text.Trim();
    public string DownloadDir => _download.Text.Trim();

    public ExportOptionsForm(string title, int width, int height)
    {
        Text = "导出单页 EXE";
        FormBorderStyle = FormBorderStyle.FixedDialog;
        StartPosition = FormStartPosition.CenterParent;
        MaximizeBox = false;
        MinimizeBox = false;
        ShowInTaskbar = false;
        ClientSize = new Size(560, 442);
        BackColor = Color.FromArgb(18, 21, 27);
        ForeColor = Color.FromArgb(233, 237, 245);
        Font = new Font("Microsoft YaHei UI", 9F);

        var head = new Label
        {
            Text = title,
            AutoSize = false,
            Location = new Point(22, 18),
            Size = new Size(516, 28),
            Font = new Font("Microsoft YaHei UI", 12F, FontStyle.Bold),
            ForeColor = Color.FromArgb(242, 245, 248)
        };
        var sub = new Label
        {
            Text = "可选项会写进单页 exe 的内嵌配置；留空则用默认值。",
            AutoSize = false,
            Location = new Point(22, 48),
            Size = new Size(516, 24),
            ForeColor = Color.FromArgb(127, 139, 153)
        };

        var sizeLabel = new Label { Text = "窗口尺寸", Location = new Point(22, 92), AutoSize = true };
        _width = new NumericUpDown
        {
            Location = new Point(22, 116), Width = 120, Minimum = 480, Maximum = 8000,
            Value = Math.Max(480, Math.Min(8000, width)),
            BackColor = Color.FromArgb(12, 15, 20), ForeColor = Color.FromArgb(233, 237, 245)
        };
        var x = new Label { Text = "×", Location = new Point(150, 120), AutoSize = true };
        _height = new NumericUpDown
        {
            Location = new Point(172, 116), Width = 120, Minimum = 320, Maximum = 6000,
            Value = Math.Max(320, Math.Min(6000, height)),
            BackColor = Color.FromArgb(12, 15, 20), ForeColor = Color.FromArgb(233, 237, 245)
        };

        _topMost = new CheckBox
        {
            Text = "窗口置顶", Location = new Point(330, 116), AutoSize = true,
            ForeColor = Color.FromArgb(200, 208, 220)
        };
        _autoStart = new CheckBox
        {
            Text = "开机启动", Location = new Point(440, 116), AutoSize = true,
            ForeColor = Color.FromArgb(200, 208, 220)
        };

        var iconLabel = new Label { Text = "自定义图标（PNG / JPG）", Location = new Point(22, 160), AutoSize = true };
        _icon = new TextBox
        {
            Location = new Point(22, 184), Width = 430, BackColor = Color.FromArgb(12, 15, 20),
            ForeColor = Color.FromArgb(233, 237, 245), BorderStyle = BorderStyle.FixedSingle
        };
        var iconBrowse = MakeButton("浏览", 462, 182);
        iconBrowse.Click += (_, _) => BrowseImage(_icon);

        var splashLabel = new Label { Text = "启动图（PNG / JPG）", Location = new Point(22, 228), AutoSize = true };
        _splash = new TextBox
        {
            Location = new Point(22, 252), Width = 430, BackColor = Color.FromArgb(12, 15, 20),
            ForeColor = Color.FromArgb(233, 237, 245), BorderStyle = BorderStyle.FixedSingle
        };
        var splashBrowse = MakeButton("浏览", 462, 250);
        splashBrowse.Click += (_, _) => BrowseImage(_splash);

        var downloadLabel = new Label { Text = "下载目录", Location = new Point(22, 296), AutoSize = true };
        _download = new TextBox
        {
            Location = new Point(22, 320), Width = 430, BackColor = Color.FromArgb(12, 15, 20),
            ForeColor = Color.FromArgb(233, 237, 245), BorderStyle = BorderStyle.FixedSingle
        };
        var downloadBrowse = MakeButton("选择", 462, 318);
        downloadBrowse.Click += (_, _) =>
        {
            using var dialog = new FolderBrowserDialog
            {
                Description = "选择单页 exe 的默认下载目录",
                SelectedPath = Directory.Exists(_download.Text) ? _download.Text : ""
            };
            if (dialog.ShowDialog(this) == DialogResult.OK) _download.Text = dialog.SelectedPath;
        };

        var hint = new Label
        {
            Text = "图标/启动图会内嵌进 exe；开机启动只写当前用户 Run 键。",
            AutoSize = false,
            Location = new Point(22, 360),
            Size = new Size(516, 22),
            ForeColor = Color.FromArgb(127, 139, 153)
        };

        var ok = new Button
        {
            Text = "生成 EXE", DialogResult = DialogResult.OK,
            Location = new Point(362, 396), Size = new Size(100, 30),
            FlatStyle = FlatStyle.Flat, BackColor = Color.FromArgb(47, 107, 255), ForeColor = Color.White
        };
        ok.FlatAppearance.BorderSize = 0;
        var cancel = new Button
        {
            Text = "取消", DialogResult = DialogResult.Cancel,
            Location = new Point(468, 396), Size = new Size(70, 30),
            FlatStyle = FlatStyle.Flat, BackColor = Color.FromArgb(34, 39, 48),
            ForeColor = Color.FromArgb(200, 208, 220)
        };
        cancel.FlatAppearance.BorderColor = Color.FromArgb(52, 59, 72);

        Controls.AddRange(new Control[]
        {
            head, sub, sizeLabel, _width, x, _height, _topMost, _autoStart,
            iconLabel, _icon, iconBrowse, splashLabel, _splash, splashBrowse,
            downloadLabel, _download, downloadBrowse, hint, ok, cancel
        });
        AcceptButton = ok;
        CancelButton = cancel;
    }

    private Button MakeButton(string text, int x, int y) => new()
    {
        Text = text,
        Location = new Point(x, y),
        Size = new Size(76, 26),
        FlatStyle = FlatStyle.Flat,
        BackColor = Color.FromArgb(34, 39, 48),
        ForeColor = Color.FromArgb(200, 208, 220)
    };

    private void BrowseImage(TextBox target)
    {
        using var dialog = new OpenFileDialog
        {
            Title = "选择图片",
            Filter = "图片 (*.png;*.jpg;*.jpeg)|*.png;*.jpg;*.jpeg"
        };
        if (dialog.ShowDialog(this) == DialogResult.OK) target.Text = dialog.FileName;
    }

    public void Apply(SinglePagePayload payload)
    {
        payload.Width = WindowWidth;
        payload.Height = WindowHeight;
        payload.TopMost = TopMostWindow;
        payload.AutoStart = AutoStart;
        payload.DownloadDir = DownloadDir;

        if (!string.IsNullOrWhiteSpace(IconPath))
        {
            if (!File.Exists(IconPath)) throw new InvalidOperationException("图标文件不存在");
            var bytes = File.ReadAllBytes(IconPath);
            if (bytes.Length > 1024 * 1024) throw new InvalidOperationException("图标不能超过 1 MB");
            payload.Icon = Convert.ToBase64String(bytes);
        }

        if (!string.IsNullOrWhiteSpace(SplashPath))
        {
            if (!File.Exists(SplashPath)) throw new InvalidOperationException("启动图不存在");
            var bytes = File.ReadAllBytes(SplashPath);
            if (bytes.Length > 3 * 1024 * 1024) throw new InvalidOperationException("启动图不能超过 3 MB");
            payload.Splash = Convert.ToBase64String(bytes);
        }

        if (!string.IsNullOrWhiteSpace(DownloadDir) && !Directory.Exists(DownloadDir))
            throw new InvalidOperationException("下载目录不存在：" + DownloadDir);
    }
}
