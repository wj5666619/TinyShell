using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Drawing;
using System.IO;
using System.Linq;
using System.Windows.Forms;
using Microsoft.Web.WebView2.Core;

namespace TinyShell;

internal sealed class DownloadEntry
{
    public string Id = "";
    public string FilePath = "";
    public string Url = "";
    public string ToolName = "";
    public DateTime StartedAt = DateTime.Now;
    public CoreWebView2DownloadOperation? Operation;

    public string StateText
    {
        get
        {
            var op = Operation;
            if (op == null) return "已结束";
            try
            {
                if (op.State == CoreWebView2DownloadState.Completed) return "已完成";
                if (op.State == CoreWebView2DownloadState.Interrupted)
                    return "已中断" + (op.InterruptReason == CoreWebView2DownloadInterruptReason.None
                        ? "" : "：" + op.InterruptReason);
                var total = op.TotalBytesToReceive ?? 0UL;
                if (total > 0)
                {
                    var percent = Math.Min(99, (int)(op.BytesReceived * 100 / (long)total));
                    return "下载中 " + percent + "%";
                }
                return "下载中";
            }
            catch
            {
                return "已结束";
            }
        }
    }

    public string SizeText
    {
        get
        {
            var op = Operation;
            try
            {
                if (op == null) return "";
                var total = op.TotalBytesToReceive ?? 0UL;
                return FormatBytes(op.BytesReceived) +
                    (total > 0 ? " / " + FormatBytes((long)total) : "");
            }
            catch
            {
                return "";
            }
        }
    }

    private static string FormatBytes(long bytes)
    {
        if (bytes < 1024) return bytes + " B";
        if (bytes < 1024 * 1024) return (bytes / 1024.0).ToString("0.0") + " KB";
        if (bytes < 1024L * 1024 * 1024) return (bytes / 1024.0 / 1024).ToString("0.0") + " MB";
        return (bytes / 1024.0 / 1024 / 1024).ToString("0.00") + " GB";
    }
}

/// <summary>统一下载列表；文件可以直接从列表拖到资源管理器或其他应用。</summary>
internal sealed class DownloadCenterForm : Form
{
    private readonly Func<IReadOnlyList<DownloadEntry>> _snapshot;
    private readonly Action<string> _openFile;
    private readonly Action<string> _openFolder;
    private readonly Action<string> _cancel;
    private readonly Action _clear;
    private readonly Func<string> _downloadDir;
    private readonly ListView _list;
    private readonly Label _dir;
    private readonly System.Windows.Forms.Timer _timer;

    public DownloadCenterForm(Func<IReadOnlyList<DownloadEntry>> snapshot,
        Func<string> downloadDir, Action<string> openFile, Action<string> openFolder,
        Action<string> cancel, Action clear)
    {
        _snapshot = snapshot;
        _downloadDir = downloadDir;
        _openFile = openFile;
        _openFolder = openFolder;
        _cancel = cancel;
        _clear = clear;

        Text = "下载中心 · 小壳";
        Width = 820;
        Height = 480;
        MinimumSize = new Size(620, 360);
        StartPosition = FormStartPosition.CenterParent;
        BackColor = Color.FromArgb(16, 19, 24);
        ForeColor = Color.FromArgb(222, 230, 236);

        var root = new TableLayoutPanel
        {
            Dock = DockStyle.Fill,
            ColumnCount = 1,
            RowCount = 5,
            BackColor = Color.FromArgb(16, 19, 24)
        };
        root.RowStyles.Add(new RowStyle(SizeType.Absolute, 34));
        root.RowStyles.Add(new RowStyle(SizeType.Absolute, 26));
        root.RowStyles.Add(new RowStyle(SizeType.Percent, 100));
        root.RowStyles.Add(new RowStyle(SizeType.Absolute, 48));
        root.RowStyles.Add(new RowStyle(SizeType.Absolute, 24));
        Controls.Add(root);

        _dir = new Label
        {
            Dock = DockStyle.Fill,
            Padding = new Padding(12, 10, 12, 0),
            AutoEllipsis = true,
            ForeColor = Color.FromArgb(138, 151, 160)
        };
        root.Controls.Add(_dir, 0, 0);

        var header = new TableLayoutPanel
        {
            Dock = DockStyle.Fill,
            ColumnCount = 4,
            RowCount = 1,
            Margin = new Padding(0),
            Padding = new Padding(6, 0, 0, 0),
            BackColor = Color.FromArgb(24, 29, 36)
        };
        header.ColumnStyles.Add(new ColumnStyle(SizeType.Absolute, 260));
        header.ColumnStyles.Add(new ColumnStyle(SizeType.Absolute, 110));
        header.ColumnStyles.Add(new ColumnStyle(SizeType.Absolute, 150));
        header.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100));
        header.Controls.Add(HeaderLabel("文件"), 0, 0);
        header.Controls.Add(HeaderLabel("状态"), 1, 0);
        header.Controls.Add(HeaderLabel("大小"), 2, 0);
        header.Controls.Add(HeaderLabel("来源"), 3, 0);
        root.Controls.Add(header, 0, 1);

        _list = new ListView
        {
            Dock = DockStyle.Fill,
            View = View.Details,
            HeaderStyle = ColumnHeaderStyle.None,
            FullRowSelect = true,
            HideSelection = false,
            MultiSelect = false,
            BorderStyle = BorderStyle.FixedSingle,
            BackColor = Color.FromArgb(20, 24, 30),
            ForeColor = Color.FromArgb(226, 233, 239)
        };
        _list.Columns.Add("文件", 260);
        _list.Columns.Add("状态", 110);
        _list.Columns.Add("大小", 150);
        _list.Columns.Add("来源", 230);
        _list.ItemDrag += (_, e) =>
        {
            var entry = (e.Item as ListViewItem)?.Tag as DownloadEntry;
            if (entry == null || !File.Exists(entry.FilePath)) return;
            var data = new DataObject();
            data.SetData(DataFormats.FileDrop, new[] { entry.FilePath });
            _list.DoDragDrop(data, DragDropEffects.Copy);
        };
        _list.MouseDoubleClick += (_, _) =>
        {
            if (_list.SelectedItems.Count == 0) return;
            var entry = _list.SelectedItems[0].Tag as DownloadEntry;
            if (entry != null && File.Exists(entry.FilePath)) _openFile(entry.FilePath);
        };
        root.Controls.Add(_list, 0, 2);

        var bottom = new FlowLayoutPanel
        {
            Dock = DockStyle.Fill,
            Padding = new Padding(8, 8, 8, 8),
            FlowDirection = FlowDirection.LeftToRight,
            WrapContents = false,
            BackColor = Color.FromArgb(16, 19, 24)
        };
        bottom.Controls.Add(Button("打开文件", () =>
        {
            var entry = Selected();
            if (entry != null && File.Exists(entry.FilePath)) _openFile(entry.FilePath);
        }));
        bottom.Controls.Add(Button("打开目录", () =>
        {
            var entry = Selected();
            var dir = entry != null && File.Exists(entry.FilePath)
                ? Path.GetDirectoryName(entry.FilePath)!
                : _downloadDir();
            _openFolder(dir);
        }));
        bottom.Controls.Add(Button("取消下载", () =>
        {
            var entry = Selected();
            if (entry != null) _cancel(entry.Id);
        }));
        bottom.Controls.Add(Button("清除已完成", _clear));
        root.Controls.Add(bottom, 0, 3);

        var hint = new Label
        {
            Dock = DockStyle.Fill,
            Padding = new Padding(12, 0, 12, 8),
            Text = "提示：把条目直接拖到资源管理器，就能把文件拿出来。",
            ForeColor = Color.FromArgb(128, 143, 153)
        };
        root.Controls.Add(hint, 0, 4);

        _timer = new System.Windows.Forms.Timer { Interval = 700 };
        _timer.Tick += (_, _) => RefreshList();
        _timer.Start();
        Shown += (_, _) => RefreshList();
        FormClosed += (_, _) => _timer.Stop();
    }

    private static Label HeaderLabel(string text)
    {
        return new Label
        {
            Dock = DockStyle.Fill,
            Text = text,
            TextAlign = ContentAlignment.MiddleLeft,
            Font = new Font("Segoe UI", 8.5f, FontStyle.Bold),
            ForeColor = Color.FromArgb(150, 164, 174),
            Margin = new Padding(4, 0, 0, 0)
        };
    }

    private Button Button(string text, Action action)    {
        var button = new Button
        {
            Text = text,
            AutoSize = true,
            Height = 30,
            FlatStyle = FlatStyle.Flat,
            BackColor = Color.FromArgb(28, 34, 42),
            ForeColor = Color.FromArgb(226, 233, 239),
            Margin = new Padding(0, 0, 8, 0)
        };
        button.FlatAppearance.BorderColor = Color.FromArgb(58, 70, 82);
        button.Click += (_, _) => action();
        return button;
    }

    private DownloadEntry? Selected() =>
        _list.SelectedItems.Count == 0 ? null : _list.SelectedItems[0].Tag as DownloadEntry;

    public void RefreshList()
    {
        if (IsDisposed) return;
        var selected = Selected()?.Id;
        _dir.Text = "保存到：" + _downloadDir();
        var items = _snapshot();
        _list.BeginUpdate();
        try
        {
            _list.Items.Clear();
            foreach (var entry in items)
            {
                var item = new ListViewItem(Path.GetFileName(entry.FilePath));
                item.SubItems.Add(entry.StateText);
                item.SubItems.Add(entry.SizeText);
                item.SubItems.Add(entry.ToolName + " · " + entry.Url);
                item.Tag = entry;
                _list.Items.Add(item);
                if (selected != null && entry.Id == selected) item.Selected = true;
            }
        }
        finally
        {
            _list.EndUpdate();
        }
    }
}
