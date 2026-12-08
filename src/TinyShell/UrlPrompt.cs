using System;
using System.Drawing;
using System.Windows.Forms;

namespace TinyShell;

/// <summary>一个很小的“打开网址”对话框，配色跟主窗口一致。</summary>
internal sealed class UrlPrompt : Form
{
    private readonly TextBox _input;

    public string Url { get; private set; } = "";

    public UrlPrompt(string? initialUrl = null)
    {
        Text = "新建网页标签";
        FormBorderStyle = FormBorderStyle.FixedDialog;
        StartPosition = FormStartPosition.CenterParent;
        MaximizeBox = false;
        MinimizeBox = false;
        ShowInTaskbar = false;
        ClientSize = new Size(468, 156);
        BackColor = Color.FromArgb(18, 21, 27);
        ForeColor = Color.FromArgb(233, 237, 245);
        Font = new Font("Microsoft YaHei UI", 9F, FontStyle.Regular, GraphicsUnit.Point);

        var title = new Label
        {
            Text = "输入网址，作为一个新标签打开",
            AutoSize = true,
            Location = new Point(22, 20),
            ForeColor = Color.FromArgb(154, 164, 181)
        };

        _input = new TextBox
        {
            Location = new Point(22, 52),
            Width = 424,
            BorderStyle = BorderStyle.FixedSingle,
            BackColor = Color.FromArgb(12, 15, 20),
            ForeColor = Color.FromArgb(233, 237, 245),
            Text = string.IsNullOrWhiteSpace(initialUrl) ? "https://" : initialUrl!.Trim()
        };
        _input.SelectAll();

        var open = new Button
        {
            Text = "打开",
            DialogResult = DialogResult.OK,
            Location = new Point(282, 104),
            Size = new Size(78, 30),
            FlatStyle = FlatStyle.Flat,
            BackColor = Color.FromArgb(47, 107, 255),
            ForeColor = Color.White
        };
        open.FlatAppearance.BorderSize = 0;
        open.Click += (_, _) => Accept();

        var cancel = new Button
        {
            Text = "取消",
            DialogResult = DialogResult.Cancel,
            Location = new Point(368, 104),
            Size = new Size(78, 30),
            FlatStyle = FlatStyle.Flat,
            BackColor = Color.FromArgb(34, 39, 48),
            ForeColor = Color.FromArgb(200, 208, 220)
        };
        cancel.FlatAppearance.BorderColor = Color.FromArgb(52, 59, 72);

        Controls.AddRange(new Control[] { title, _input, open, cancel });
        AcceptButton = open;
        CancelButton = cancel;
    }

    private void Accept()
    {
        var text = _input.Text.Trim();
        if (text.Length == 0)
        {
            DialogResult = DialogResult.None;
            return;
        }

        if (text.IndexOf("://", StringComparison.Ordinal) < 0) text = "https://" + text;

        if (!Uri.TryCreate(text, UriKind.Absolute, out var uri)
            || (uri.Scheme != "http" && uri.Scheme != "https"))
        {
            MessageBox.Show(this, "请输入 http 或 https 开头的网址。", Text,
                MessageBoxButtons.OK, MessageBoxIcon.Warning);
            DialogResult = DialogResult.None;
            return;
        }

        Url = uri.AbsoluteUri;
    }
}
