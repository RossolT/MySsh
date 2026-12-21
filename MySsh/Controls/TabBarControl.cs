using System.ComponentModel;
using System.Drawing.Drawing2D;

namespace MySsh.Controls;

/// <summary>Горизонтальная полоса вкладок в виде скруглённых чипов.</summary>
public sealed class TabBarControl : Control, IThemeAware
{
    private sealed record TabItem(string Title, bool Closable);

    private readonly List<TabItem> _items = [];
    private readonly List<Rectangle> _tabRects = [];
    private readonly Font _font = new("Segoe UI", 9.75f, FontStyle.Regular);
    private readonly Font _activeFont = new("Segoe UI", 9.75f, FontStyle.Bold);

    private int _selectedIndex = -1;
    private int _hoverIndex = -1;
    private int _closeHoverIndex = -1;

    public event EventHandler? SelectedIndexChanged;
    public event EventHandler<int>? CloseRequested;

    [DesignerSerializationVisibility(DesignerSerializationVisibility.Hidden)]
    public int SelectedIndex
    {
        get => _selectedIndex;
        set
        {
            if (value < 0 || value >= _items.Count || value == _selectedIndex)
                return;
            _selectedIndex = value;
            Invalidate();
        }
    }

    public TabBarControl()
    {
        SetStyle(
            ControlStyles.UserPaint |
            ControlStyles.AllPaintingInWmPaint |
            ControlStyles.OptimizedDoubleBuffer |
            ControlStyles.ResizeRedraw |
            ControlStyles.SupportsTransparentBackColor,
            true);
        BackColor = Theme.WindowBack;
        Height = Ui.Scale(this, 38);
        Cursor = Cursors.Default;
    }

    protected override void OnHandleCreated(EventArgs e)
    {
        base.OnHandleCreated(e);
        RecalculateRects();
    }

    protected override void OnDpiChangedAfterParent(EventArgs e)
    {
        base.OnDpiChangedAfterParent(e);
        RecalculateRects();
        Invalidate();
    }

    public void ApplyTheme()
    {
        BackColor = Theme.WindowBack;
        Invalidate();
    }

    public void SetItems(IReadOnlyList<(string Title, bool Closable)> items, int selectedIndex)
    {
        _items.Clear();
        foreach (var (title, closable) in items)
            _items.Add(new TabItem(title, closable));

        _selectedIndex = selectedIndex >= 0 && selectedIndex < _items.Count ? selectedIndex : (_items.Count > 0 ? 0 : -1);
        _hoverIndex = -1;
        _closeHoverIndex = -1;
        RecalculateRects();
        Invalidate();
    }

    protected override void OnResize(EventArgs e)
    {
        base.OnResize(e);
        RecalculateRects();
    }

    private void RecalculateRects()
    {
        _tabRects.Clear();
        if (_items.Count == 0 || Width <= 0)
            return;

        var desired = new List<int>(_items.Count);
        foreach (var item in _items)
        {
            Size textSize = TextRenderer.MeasureText(item.Title, _activeFont);
            int width = textSize.Width + Ui.Scale(this, item.Closable ? 56 : 34);
            width = Math.Clamp(width, Ui.Scale(this, 96), Ui.Scale(this, 210));
            desired.Add(width);
        }

        int gap = Ui.Scale(this, 6);
        int available = Math.Max(Ui.Scale(this, 80), Width - gap * (_items.Count - 1));
        int totalDesired = desired.Sum();
        if (totalDesired > available)
        {
            double scale = (double)available / totalDesired;
            int minWidth = Ui.Scale(this, 64);
            for (int i = 0; i < desired.Count; i++)
                desired[i] = Math.Max(minWidth, (int)Math.Floor(desired[i] * scale));
        }

        int x = 0;
        int verticalInset = Ui.Scale(this, 2);
        for (int i = 0; i < _items.Count; i++)
        {
            int w = desired[i];
            if (x + w > Width)
                w = Math.Max(0, Width - x);
            _tabRects.Add(new Rectangle(x, verticalInset, w, Math.Max(0, Height - verticalInset * 2)));
            x += w + gap;
        }
    }

    private Rectangle CloseRect(Rectangle tab)
    {
        int size = Ui.Scale(this, 20);
        return new(tab.Right - Ui.Scale(this, 28), tab.Top + (tab.Height - size) / 2, size, size);
    }

    protected override void OnPaint(PaintEventArgs e)
    {
        var g = e.Graphics;
        g.SmoothingMode = SmoothingMode.AntiAlias;
        using var backBrush = new SolidBrush(BackColor);
        g.FillRectangle(backBrush, ClientRectangle);

        for (int i = 0; i < _items.Count && i < _tabRects.Count; i++)
        {
            var tab = _tabRects[i];
            if (tab.Width <= 2)
                continue;

            bool selected = i == _selectedIndex;
            bool hovered = i == _hoverIndex;
            var rectF = new RectangleF(tab.X + 0.5f, tab.Y + 0.5f, tab.Width - 1f, tab.Height - 1f);
            float tabRadius = Ui.Scale(this, 10f);

            if (selected)
            {
                Ui.DrawRounded(g, rectF, tabRadius, Theme.TabActive, Theme.Border);
                // Акцентная полоска активной вкладки.
                var bar = new RectangleF(
                    tab.X + Ui.Scale(this, 18f),
                    tab.Bottom - Ui.Scale(this, 4.5f),
                    Math.Min(Ui.Scale(this, 34f), tab.Width - Ui.Scale(this, 36f)),
                    Ui.Scale(this, 2.5f));
                if (bar.Width > Ui.Scale(this, 4f))
                    Ui.FillRounded(g, bar, Ui.Scale(this, 2f), Theme.Accent);
            }
            else if (hovered)
            {
                Ui.FillRounded(g, rectF, tabRadius, Theme.RowHover);
            }

            var item = _items[i];
            Color textColor = selected ? Theme.TextPrimary : hovered ? Theme.TextPrimary : Theme.TextMuted;
            int textRight = item.Closable ? tab.Right - Ui.Scale(this, 30) : tab.Right - Ui.Scale(this, 10);
            float textLeft = tab.Left + Ui.Scale(this, 14);
            var textRect = new RectangleF(textLeft, tab.Top, Math.Max(0, textRight - textLeft), tab.Height);

            TextRenderer.DrawText(
                g, item.Title, selected ? _activeFont : _font, Rectangle.Round(textRect), textColor,
                TextFormatFlags.Left | TextFormatFlags.VerticalCenter | TextFormatFlags.EndEllipsis | TextFormatFlags.NoPrefix);

            if (item.Closable)
            {
                bool closeHover = i == _closeHoverIndex;
                var closeRect = CloseRect(tab);
                if (closeHover)
                    Ui.FillRounded(
                        g,
                        new RectangleF(closeRect.X + 0.5f, closeRect.Y + 0.5f, closeRect.Width - 1, closeRect.Height - 1),
                        Ui.Scale(this, 6f),
                        Theme.RowHover);
                Ui.DrawGlyph(g, Ui.GlyphClose, 7.5f, closeHover ? Theme.Danger : Theme.TextMuted,
                    new RectangleF(closeRect.X, closeRect.Y, closeRect.Width, closeRect.Height));
            }
        }
    }

    private int HitIndex(Point p)
    {
        for (int i = 0; i < _tabRects.Count; i++)
        {
            if (_tabRects[i].Contains(p))
                return i;
        }
        return -1;
    }

    protected override void OnMouseMove(MouseEventArgs e)
    {
        int index = HitIndex(e.Location);
        int closeHover = -1;
        if (index >= 0 && _items[index].Closable && CloseRect(_tabRects[index]).Contains(e.Location))
            closeHover = index;

        if (index != _hoverIndex || closeHover != _closeHoverIndex)
        {
            _hoverIndex = index;
            _closeHoverIndex = closeHover;
            Invalidate();
        }

        Cursor = closeHover >= 0 || index >= 0 ? Cursors.Hand : Cursors.Default;
        base.OnMouseMove(e);
    }

    protected override void OnMouseLeave(EventArgs e)
    {
        if (_hoverIndex != -1 || _closeHoverIndex != -1)
        {
            _hoverIndex = -1;
            _closeHoverIndex = -1;
            Invalidate();
        }
        base.OnMouseLeave(e);
    }

    protected override void OnMouseDown(MouseEventArgs e)
    {
        int index = HitIndex(e.Location);
        if (index >= 0)
        {
            if (e.Button == MouseButtons.Middle && _items[index].Closable)
            {
                CloseRequested?.Invoke(this, index);
                return;
            }

            if (e.Button == MouseButtons.Left)
            {
                if (_items[index].Closable && CloseRect(_tabRects[index]).Contains(e.Location))
                {
                    CloseRequested?.Invoke(this, index);
                    return;
                }

                if (index != _selectedIndex)
                {
                    _selectedIndex = index;
                    Invalidate();
                    SelectedIndexChanged?.Invoke(this, EventArgs.Empty);
                }
            }
        }
        base.OnMouseDown(e);
    }
}
