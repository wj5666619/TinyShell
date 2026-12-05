using System;
using System.Collections.Generic;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Drawing.Text;
using System.Windows.Forms;

namespace TinyShell;

internal sealed class TabStripItem
{
    public string Id = "";
    public string Title = "";
    public Image? Icon;
    public bool Closable;
    public Color Accent = Color.FromArgb(79, 155, 255);
}

/// <summary>
/// 自绘标签栏：首页 + 各工具标签 + 新建按钮，支持横向滚动、关闭、悬停反馈。
/// 用 GDI 手绘是为了在没有第三方 UI 库的前提下保持和页面一致的深色观感。
/// </summary>
internal sealed class TabStrip : Control
{
    private const int BaseHeight = 50;

    private readonly List<TabStripItem> _items = new();
    private readonly List<Rectangle> _tabRects = new();
    private readonly List<Rectangle> _closeRects = new();
    private string? _selectedId;
    private int _hoverTab = -1;
    private int _hoverClose = -1;
    private bool _hoverPlus;
    private int _scrollX;

    public TabStrip()
    {
        SetStyle(ControlStyles.AllPaintingInWmPaint | ControlStyles.OptimizedDoubleBuffer
                 | ControlStyles.UserPaint | ControlStyles.ResizeRedraw, true);
        BackColor = Color.FromArgb(10, 12, 15);
        Font = new Font("Microsoft YaHei UI", 9.5F, FontStyle.Regular, GraphicsUnit.Point);
        Height = BaseHeight;
        Dock = DockStyle.Top;
    }

    public event Action<string>? TabSelected;
    public event Action<string>? TabCloseRequested;
    public event Action? NewTabRequested;

    private int Px(int value) => (int)Math.Round(value * DeviceDpi / 96f);

    public void SetTabs(IReadOnlyList<TabStripItem> items, string? selectedId)
    {
        _items.Clear();
        _items.AddRange(items);
        _selectedId = selectedId;
        Height = Px(BaseHeight);
        Relayout();
        Invalidate();
    }

    public void Select(string? id)
    {
        _selectedId = id;
        Relayout();
        Invalidate();
    }

    private void Relayout()
    {
        var pad = Px(10);
        var gap = Px(4);
        var contentHeight = Height - Px(10);

        var widths = new int[_items.Count];
        for (var i = 0; i < _items.Count; i++)
        {
            var item = _items[i];
            var textWidth = TextRenderer.MeasureText(item.Title, Font).Width;
            widths[i] = Math.Max(Px(96), Math.Min(Px(216),
                Px(12) + Px(18) + Px(8)
                + Math.Min(textWidth, Px(150)) + (item.Closable ? Px(34) : Px(10))));
        }

        var content = pad;
        for (var i = 0; i < widths.Length; i++) content += widths[i] + gap;
        var viewport = Math.Max(Px(80), Width - Px(44));
        var maxScroll = Math.Max(0, content - viewport);
        _scrollX = Math.Max(0, Math.Min(maxScroll, _scrollX));

        // 选中项必须可见：按需要微调滚动位置后重建一次
        var selectedIndex = _items.FindIndex(i => i.Id == _selectedId);
        if (selectedIndex >= 0)
        {
            var x = pad - _scrollX;
            for (var i = 0; i < selectedIndex; i++) x += widths[i] + gap;
            if (x < Px(4)) _scrollX = Math.Max(0, _scrollX - (Px(4) - x));
            else if (x + widths[selectedIndex] > viewport)
                _scrollX = Math.Min(maxScroll, _scrollX + x + widths[selectedIndex] - viewport);
        }

        _tabRects.Clear();
        _closeRects.Clear();
        var cursor = pad - _scrollX;
        for (var i = 0; i < widths.Length; i++)
        {
            var rect = new Rectangle(cursor, Px(5), widths[i], contentHeight);
            _tabRects.Add(rect);
            _closeRects.Add(_items[i].Closable
                ? new Rectangle(rect.Right - Px(22), rect.Y + (rect.Height - Px(16)) / 2, Px(16), Px(16))
                : Rectangle.Empty);
            cursor += widths[i] + gap;
        }
    }

    protected override void OnPaint(PaintEventArgs e)
    {
        var g = e.Graphics;
        g.SmoothingMode = SmoothingMode.AntiAlias;
        g.TextRenderingHint = TextRenderingHint.ClearTypeGridFit;
        g.Clear(BackColor);

        using (var line = new Pen(Color.FromArgb(34, 40, 49)))
        {
            g.DrawLine(line, 0, Height - 1, Width, Height - 1);
        }

        for (var i = 0; i < _items.Count; i++)
        {
            var item = _items[i];
            var rect = _tabRects[i];
            if (rect.Right < 0 || rect.X > Width) continue;

            var active = item.Id == _selectedId;
            var hover = i == _hoverTab;

            if (active)
            {
                using var path = Rounded(rect, Px(8));
                using var fill = new SolidBrush(Color.FromArgb(19, 24, 31));
                using var border = new Pen(Color.FromArgb(44, 52, 64));
                g.FillPath(fill, path);
                g.DrawPath(border, path);

                using var accent = new SolidBrush(item.Accent);
                g.FillRectangle(accent, rect.X + Px(1), rect.Y + Px(8),
                    Px(2), rect.Height - Px(16));
            }
            else if (hover)
            {
                using var path = Rounded(rect, Px(8));
                using var fill = new SolidBrush(Color.FromArgb(15, 19, 24));
                g.FillPath(fill, path);
            }

            var iconRect = new Rectangle(rect.X + Px(13), rect.Y + (rect.Height - Px(18)) / 2, Px(18), Px(18));
            if (item.Icon != null)
            {
                g.DrawImage(item.Icon, iconRect);
            }
            else
            {
                DrawLetterTile(g, iconRect, item);
            }

            var textX = iconRect.Right + Px(8);
            var textRight = rect.Right - (item.Closable ? Px(25) : Px(9));
            var textRect = new Rectangle(textX, rect.Y, Math.Max(0, textRight - textX), rect.Height);

            var flags = TextFormatFlags.VerticalCenter | TextFormatFlags.EndEllipsis
                        | TextFormatFlags.NoPrefix | TextFormatFlags.SingleLine;

            using var brush = new SolidBrush(active
                ? Color.FromArgb(242, 244, 247)
                : Color.FromArgb(151, 161, 176));
            TextRenderer.DrawText(g, item.Title, Font, textRect, brush.Color, flags);

            if (!_closeRects[i].IsEmpty)
            {
                var close = _closeRects[i];
                var closeHover = i == _hoverClose;
                if (closeHover)
                {
                    using var path = Rounded(close, Px(5));
                    using var fill = new SolidBrush(Color.FromArgb(35, 43, 53));
                    g.FillPath(fill, path);
                }

                var color = closeHover ? Color.FromArgb(235, 239, 244) : Color.FromArgb(118, 129, 144);
                using var pen = new Pen(color, Px(1) + 0.35f);
                var inset = Px(5);
                g.DrawLine(pen, close.Left + inset, close.Top + inset, close.Right - inset, close.Bottom - inset);
                g.DrawLine(pen, close.Right - inset, close.Top + inset, close.Left + inset, close.Bottom - inset);
            }
        }

        // 右侧新建按钮
        var plus = new Rectangle(Width - Px(40), Px(10), Px(28), Px(28));
        using (var path = Rounded(plus, Px(7)))
        using (var fill = new SolidBrush(_hoverPlus
                   ? Color.FromArgb(26, 32, 40)
                   : Color.FromArgb(17, 21, 26)))
        using (var border = new Pen(Color.FromArgb(42, 50, 60)))
        {
            g.FillPath(fill, path);
            g.DrawPath(border, path);
        }

        using (var pen = new Pen(Color.FromArgb(170, 180, 194), Px(1) + 0.5f))
        {
            var cx = plus.X + plus.Width / 2f;
            var cy = plus.Y + plus.Height / 2f;
            var len = Px(5);
            g.DrawLine(pen, cx - len, cy, cx + len, cy);
            g.DrawLine(pen, cx, cy - len, cx, cy + len);
        }
    }

    private void DrawLetterTile(Graphics g, Rectangle rect, TabStripItem item)
    {
        using var path = Rounded(rect, Px(5));
        using var fill = new SolidBrush(item.Accent);
        g.FillPath(fill, path);

        var letter = item.Title.Length > 0 ? item.Title.Substring(0, 1) : "·";
        using var font = new Font(Font.FontFamily, Px(8), FontStyle.Bold, GraphicsUnit.Pixel);
        TextRenderer.DrawText(g, letter, font, rect, Color.White,
            TextFormatFlags.HorizontalCenter | TextFormatFlags.VerticalCenter | TextFormatFlags.NoPrefix);
    }

    private static GraphicsPath Rounded(Rectangle rect, int radius)
    {
        var path = new GraphicsPath();
        if (radius <= 0)
        {
            path.AddRectangle(rect);
            return path;
        }

        var d = radius * 2;
        path.AddArc(rect.X, rect.Y, d, d, 180, 90);
        path.AddArc(rect.Right - d, rect.Y, d, d, 270, 90);
        path.AddArc(rect.Right - d, rect.Bottom - d, d, d, 0, 90);
        path.AddArc(rect.X, rect.Bottom - d, d, d, 90, 90);
        path.CloseFigure();
        return path;
    }

    private int HitTestTab(Point point)
    {
        for (var i = 0; i < _tabRects.Count; i++)
        {
            if (_tabRects[i].Contains(point)) return i;
        }
        return -1;
    }

    private bool PlusContains(Point point) =>
        new Rectangle(Width - Px(40), Px(10), Px(28), Px(28)).Contains(point);

    protected override void OnMouseMove(MouseEventArgs e)
    {
        base.OnMouseMove(e);
        var tab = HitTestTab(e.Location);
        var close = -1;
        if (tab >= 0 && !_closeRects[tab].IsEmpty && _closeRects[tab].Contains(e.Location))
        {
            close = tab;
        }

        var plus = PlusContains(e.Location);
        if (tab != _hoverTab || close != _hoverClose || plus != _hoverPlus)
        {
            _hoverTab = tab;
            _hoverClose = close;
            _hoverPlus = plus;
            Cursor = tab >= 0 || plus ? Cursors.Hand : Cursors.Default;
            Invalidate();
        }
    }

    protected override void OnMouseLeave(EventArgs e)
    {
        base.OnMouseLeave(e);
        _hoverTab = -1;
        _hoverClose = -1;
        _hoverPlus = false;
        Cursor = Cursors.Default;
        Invalidate();
    }

    protected override void OnMouseDown(MouseEventArgs e)
    {
        base.OnMouseDown(e);

        if (PlusContains(e.Location))
        {
            NewTabRequested?.Invoke();
            return;
        }

        var tab = HitTestTab(e.Location);
        if (tab < 0) return;

        var item = _items[tab];
        if (e.Button == MouseButtons.Middle && item.Closable)
        {
            TabCloseRequested?.Invoke(item.Id);
            return;
        }

        if (!_closeRects[tab].IsEmpty && _closeRects[tab].Contains(e.Location))
        {
            TabCloseRequested?.Invoke(item.Id);
            return;
        }

        TabSelected?.Invoke(item.Id);
    }

    protected override void OnMouseWheel(MouseEventArgs e)
    {
        base.OnMouseWheel(e);
        var total = _tabRects.Count == 0 ? 0 : _tabRects[_tabRects.Count - 1].Right;
        var viewport = Width - Px(44);
        var maxScroll = Math.Max(0, total - viewport);
        if (maxScroll == 0) return;

        _scrollX = Math.Max(0, Math.Min(maxScroll, _scrollX - e.Delta));
        Relayout();
        Invalidate();
    }

    protected override void OnResize(EventArgs e)
    {
        base.OnResize(e);
        Relayout();
    }
}
