using System.ComponentModel;
using System.Drawing.Drawing2D;

namespace MySsh.Controls;

/// <summary>Панель-карточка со скруглёнными углами и тонкой рамкой.</summary>
public sealed class RoundedPanel : Panel, IThemeAware
{
    private readonly record struct ClipStamp(Rectangle Bounds, Size PanelSize, float Radius, Padding Padding);

    private sealed class ChildClip(Region region, ClipStamp stamp)
    {
        public Region Region { get; } = region;
        public ClipStamp Stamp { get; set; } = stamp;
    }

    private readonly Dictionary<Control, ChildClip> _childClips = [];
    private Color _borderColor = Theme.CardBorder;
    private int _cornerRadius = 14;

    [DesignerSerializationVisibility(DesignerSerializationVisibility.Hidden)]
    public int CornerRadius
    {
        get => _cornerRadius;
        set
        {
            value = Math.Max(0, value);
            if (_cornerRadius == value)
                return;
            _cornerRadius = value;
            UpdateChildClips();
            Invalidate();
        }
    }

    [DesignerSerializationVisibility(DesignerSerializationVisibility.Hidden)]
    public Color BorderColor
    {
        get => _borderColor;
        set
        {
            _borderColor = value;
            Invalidate();
        }
    }

    public RoundedPanel()
    {
        SetStyle(
            ControlStyles.UserPaint |
            ControlStyles.AllPaintingInWmPaint |
            ControlStyles.OptimizedDoubleBuffer |
            ControlStyles.ResizeRedraw,
            true);

        BackColor = Theme.CardBack;
        Padding = new Padding(Ui.Scale(this, 1));
    }

    public void ApplyTheme()
    {
        BackColor = Theme.CardBack;
        _borderColor = Theme.CardBorder;
        Invalidate(true);
    }

    protected override void OnHandleCreated(EventArgs e)
    {
        base.OnHandleCreated(e);
        UpdateChildClips();
    }

    protected override void OnDpiChangedAfterParent(EventArgs e)
    {
        base.OnDpiChangedAfterParent(e);
        UpdateChildClips();
        Invalidate();
    }

    protected override void OnLayout(LayoutEventArgs levent)
    {
        base.OnLayout(levent);
        UpdateChildClips();
    }

    protected override void OnResize(EventArgs e)
    {
        base.OnResize(e);
        UpdateChildClips();
        Invalidate();
    }

    protected override void OnControlAdded(ControlEventArgs e)
    {
        base.OnControlAdded(e);
        UpdateChildClips();
    }

    protected override void OnControlRemoved(ControlEventArgs e)
    {
        if (_childClips.Remove(e.Control, out var clip))
            clip.Region.Dispose();
        base.OnControlRemoved(e);
    }

    protected override void Dispose(bool disposing)
    {
        if (disposing)
        {
            foreach (var clip in _childClips.Values)
                clip.Region.Dispose();
            _childClips.Clear();
        }
        base.Dispose(disposing);
    }

    /// <summary>Цвет фона родителя, на котором лежит карточка (виден в скруглённых углах).</summary>
    private Color ResolveSurfaceColor()
    {
        Control? parent = Parent;
        while (parent is not null)
        {
            Color color = parent.BackColor;
            if (color.A == 255)
                return color;
            parent = parent.Parent;
        }
        return Theme.WindowBack;
    }

    private float InnerInset => Padding.Left;

    private float ScaledCornerRadius => Ui.Scale(this, CornerRadius);

    private GraphicsPath CreateInnerPath(out RectangleF innerRect)
    {
        float inset = InnerInset;
        innerRect = new RectangleF(
            inset,
            inset,
            Math.Max(0f, Width - inset * 2f),
            Math.Max(0f, Height - inset * 2f));
        float radius = Math.Max(0f, ScaledCornerRadius - inset);
        return Ui.RoundedPath(innerRect, radius);
    }

    /// <summary>
    /// Обрезает дочерние контролы по скруглённой внутренней форме карточки.
    /// Так таблица и строка состояния не закрывают углы квадратами, и это не
    /// зависит от порядка перерисовки окон (в отличие от угловых накладок).
    /// </summary>
    private void UpdateChildClips()
    {
        if (Width <= 0 || Height <= 0 || IsDisposed)
            return;

        using var innerPath = CreateInnerPath(out var innerRect);
        float scaledCorner = ScaledCornerRadius;
        float radius = Math.Max(0f, scaledCorner - InnerInset);
        var panelSize = new Size(Width, Height);

        using var innerRegion = radius > 0f ? new Region(innerPath) : null;
        var cornerZone = RadiusZones(innerRect, radius);

        foreach (Control child in Controls)
        {
            if (child.IsDisposed)
                continue;

            Rectangle bounds = child.Bounds;
            bool touchesCorner = radius > 0f && cornerZone.Any(zone => zone.IntersectsWith(bounds));

            if (!touchesCorner)
            {
                if (_childClips.Remove(child, out var existing))
                {
                    child.Region = null;
                    existing.Region.Dispose();
                }
                continue;
            }

            var stamp = new ClipStamp(bounds, panelSize, scaledCorner, Padding);
            if (_childClips.TryGetValue(child, out var current) && current.Stamp == stamp)
                continue;

            var newRegion = innerRegion!.Clone();
            newRegion.Intersect(bounds);
            newRegion.Translate(-bounds.X, -bounds.Y);
            child.Region = newRegion;

            if (current is not null)
                current.Region.Dispose();

            _childClips[child] = new ChildClip(newRegion, stamp);
        }
    }

    private static Rectangle[] RadiusZones(RectangleF innerRect, float radius)
    {
        if (radius <= 0f)
            return [];

        float left = innerRect.Left;
        float top = innerRect.Top;
        float right = innerRect.Right;
        float bottom = innerRect.Bottom;
        return
        [
            Rectangle.Round(new RectangleF(left, top, radius, radius)),
            Rectangle.Round(new RectangleF(right - radius, top, radius, radius)),
            Rectangle.Round(new RectangleF(left, bottom - radius, radius, radius)),
            Rectangle.Round(new RectangleF(right - radius, bottom - radius, radius, radius))
        ];
    }

    protected override void OnPaintBackground(PaintEventArgs e)
    {
        var g = e.Graphics;
        g.SmoothingMode = SmoothingMode.AntiAlias;
        g.PixelOffsetMode = PixelOffsetMode.HighQuality;

        // Сначала фон родителя (виднеется в скруглённых углах), затем сама карточка.
        using (var surface = new SolidBrush(ResolveSurfaceColor()))
            g.FillRectangle(surface, ClientRectangle);

        if (Width <= 0 || Height <= 0)
            return;

        using var path = Ui.RoundedPath(new RectangleF(0f, 0f, Width, Height), ScaledCornerRadius);
        using var fill = new SolidBrush(BackColor);
        g.FillPath(fill, path);
    }

    protected override void OnPaint(PaintEventArgs e)
    {
        var g = e.Graphics;
        g.SmoothingMode = SmoothingMode.AntiAlias;
        g.PixelOffsetMode = PixelOffsetMode.HighQuality;

        var rect = new RectangleF(0.5f, 0.5f, Width - 1f, Height - 1f);
        using var path = Ui.RoundedPath(rect, ScaledCornerRadius);
        using var pen = new Pen(_borderColor, 1f);
        g.DrawPath(pen, path);
        base.OnPaint(e);
    }
}
