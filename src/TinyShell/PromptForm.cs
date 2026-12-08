using System;
using System.Drawing;
using System.Windows.Forms;

namespace TinyShell;

/// <summary>WebView2 里 window.prompt 不可靠，统一换成原生输入框。</summary>
internal static class PromptForm
{
    public static string? Ask(IWin32Window owner, string title, string initial, string note)
    {
        using var form = new Form
        {
            Text = title,
            FormBorderStyle = FormBorderStyle.FixedDialog,
            StartPosition = FormStartPosition.CenterParent,
            MaximizeBox = false,
            MinimizeBox = false,
            ShowInTaskbar = false,
            ClientSize = new Size(440, note.Length > 0 ? 172 : 132),
            BackColor = Color.FromArgb(18, 21, 27),
            ForeColor = Color.FromArgb(219, 226, 234)
        };

        var label = new Label
        {
            Text = note,
            AutoSize = false,
            Bounds = new Rectangle(18, 14, 404, note.Length > 0 ? 46 : 0),
            ForeColor = Color.FromArgb(150, 160, 173)
        };
        var input = new TextBox
        {
            Text = initial,
            Bounds = new Rectangle(18, note.Length > 0 ? 66 : 24, 404, 28),
            BackColor = Color.FromArgb(25, 29, 37),
            ForeColor = Color.FromArgb(235, 240, 246),
            BorderStyle = BorderStyle.FixedSingle
        };

        var cancel = new Button
        {
            Text = "取消",
            DialogResult = DialogResult.Cancel,
            Bounds = new Rectangle(250, note.Length > 0 ? 130 : 90, 82, 28)
        };
        var ok = new Button
        {
            Text = "确定",
            DialogResult = DialogResult.OK,
            Bounds = new Rectangle(340, note.Length > 0 ? 130 : 90, 82, 28)
        };

        form.Controls.Add(label);
        form.Controls.Add(input);
        form.Controls.Add(cancel);
        form.Controls.Add(ok);
        form.AcceptButton = ok;
        form.CancelButton = cancel;
        form.Shown += (_, _) =>
        {
            input.Select();
            input.SelectAll();
        };

        if (form.ShowDialog(owner) != DialogResult.OK) return null;
        var value = input.Text.Trim();
        return value.Length == 0 ? null : value;
    }
}
