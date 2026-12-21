using System.ComponentModel;
using System.Drawing.Drawing2D;

namespace MySsh.Controls;

public enum ButtonVariant
{
    Primary,
    Secondary,
    Outline,
    Danger,
    Ghost
}

/// <summary>Кнопка нового интерфейса: скруглённая, с вариантами оформления и иконкой.</summary>
public sealed class FlatButton : Button, IThemeAware
{
    private bool _hover;
    private bool _pressed;

    [DesignerSerializationVisibility(DesignerSerializationVisibility.Hidden)]
    public ButtonVariant Variant { get; set; } = ButtonVariant.Secondary;

    [DesignerSerializationVisibility(DesignerSerializationVisibility.Hidden)]
    public string Glyph { get; set; } = string.Empty;

    [DesignerSerializationVisibility(DesignerSerializationVisibility.Hidden)]
    public int CornerRadius { get; set; } = 9;

    [DesignerSerializationVisibility(DesignerSerializationVisibility.Hidden)]
    public bool BoldText { get; set; }

    public FlatButton()
    {
        SetStyle(
            ControlStyles.UserPaint |
            ControlStyles.AllPaintingInWmPaint |
            ControlStyles.OptimizedDoubleBuffer |
            ControlStyles.ResizeRedraw |
            ControlStyles.Selectable |
            ControlStyles.Opaque,
            true);

        DoubleBuffered = true;
        FlatStyle = FlatStyle.Flat;
        FlatAppearance.BorderSize = 0;
        BackColor = Theme.WindowBack;
        ForeColor = Theme.TextPrimary;
        Cursor = Cursors.Hand;
        Height = 36;
        UseVisualStyleBackColor = false;
        Font = new Font("Segoe UI", 10f);
        Padding = new Padding(0);
    }

    public void ApplyTheme()
    {
        ForeColor = Theme.TextPrimary;
        Invalidate();
    }

    /// <summary>Цвет поверхности под кнопкой (родительская панель), чтобы кнопка была полностью непрозрачной.</summary>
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

    protected override void OnMouseEnter(EventArgs e)
    {
        _hover = true;
        Invalidate();
        base.OnMouseEnter(e);
    }

    protected override void OnMouseLeave(EventArgs e)
    {
        _hover = false;
        _pressed = false;
        Invalidate();
        base.OnMouseLeave(e);
    }

    protected override void OnMouseDown(MouseEventArgs mevent)
    {
        if (mevent.Button == MouseButtons.Left)
        {
            _pressed = true;
            Invalidate();
        }
        base.OnMouseDown(mevent);
    }

    protected override void OnMouseUp(MouseEventArgs mevent)
    {
        _pressed = false;
        Invalidate();
        base.OnMouseUp(mevent);
    }

    protected override void OnEnabledChanged(EventArgs e)
    {
        if (!Enabled)
        {
            _hover = false;
            _pressed = false;
        }
        Invalidate();
        base.OnEnabledChanged(e);
    }

    protected override void OnGotFocus(EventArgs e)
    {
        Invalidate();
        base.OnGotFocus(e);
    }

    protected override void OnLostFocus(EventArgs e)
    {
        Invalidate();
        base.OnLostFocus(e);
    }

    protected override void OnPaint(PaintEventArgs e)
    {
        var g = e.Graphics;
        g.SmoothingMode = SmoothingMode.AntiAlias;
        g.PixelOffsetMode = PixelOffsetMode.HighQuality;

        // Полностью перерисовываем фон кнопки цветом родительской панели:
        // это исключает артефакты и «призраки» соседних кнопок при перерисовке.
        using (var surface = new SolidBrush(ResolveSurfaceColor()))
            g.FillRectangle(surface, ClientRectangle);

        var (fill, border, textColor) = ResolveColors();
        var rect = new RectangleF(0.5f, 0.5f, Width - 1f, Height - 1f);
        using (var path = Ui.RoundedPath(rect, CornerRadius))
        {
            if (fill.A > 0)
            {
                using var brush = new SolidBrush(fill);
                g.FillPath(brush, path);
            }

            if (border.A > 0)
            {
                using var pen = new Pen(border, 1f);
                g.DrawPath(pen, path);
            }
        }

        if (Focused && ShowFocusCues && Enabled)
        {
            var focusRect = new RectangleF(2.5f, 2.5f, Width - 5f, Height - 5f);
            using var focusPath = Ui.RoundedPath(focusRect, Math.Max(2f, CornerRadius - 2f));
            using var focusPen = new Pen(Theme.Blend(Theme.Accent, Theme.CardBack, 0.35f), 1f);
            g.DrawPath(focusPen, focusPath);
        }

        using var textFont = BoldText && Font.Style != FontStyle.Bold
            ? new Font(Font, FontStyle.Bold)
            : null;
        Font font = textFont ?? Font;

        const int glyphBox = 22;
        const int glyphGap = 6;
        bool hasGlyph = !string.IsNullOrEmpty(Glyph);
        bool leftAligned = TextAlign is ContentAlignment.MiddleLeft or ContentAlignment.TopLeft or ContentAlignment.BottomLeft;

        Size textSize = TextRenderer.MeasureText(Text, font);
        int textWidth = Math.Min(textSize.Width, Math.Max(0, Width - 12));
        int totalWidth = (hasGlyph ? glyphBox + glyphGap : 0) + textWidth;
        float glyphFontSize = Math.Clamp(Height * 0.26f, 8f, 11f);

        if (leftAligned)
        {
            float x = Math.Max(12, Padding.Left);
            if (hasGlyph)
            {
                var glyphBounds = new RectangleF(x, (Height - glyphBox) / 2f, glyphBox, glyphBox);
                Ui.DrawGlyph(g, Glyph, glyphFontSize, textColor, glyphBounds, StringAlignment.Center);
                x += glyphBox + glyphGap;
            }

            var textBounds = new RectangleF(x, 0, Math.Max(0, Width - x - 8), Height);
            TextRenderer.DrawText(
                g, Text, font, Rectangle.Round(textBounds), textColor,
                TextFormatFlags.Left | TextFormatFlags.VerticalCenter | TextFormatFlags.EndEllipsis | TextFormatFlags.NoPrefix);
        }
        else
        {
            float startX = (Width - totalWidth) / 2f;
            if (hasGlyph)
            {
                var glyphBounds = new RectangleF(startX, (Height - glyphBox) / 2f, glyphBox, glyphBox);
                Ui.DrawGlyph(g, Glyph, glyphFontSize, textColor, glyphBounds, StringAlignment.Center);
                startX += glyphBox + glyphGap;
            }

            var textBounds = new RectangleF(startX, 0, Math.Max(0, Width - startX - 6), Height);
            TextRenderer.DrawText(
                g, Text, font, Rectangle.Round(textBounds), textColor,
                TextFormatFlags.Left | TextFormatFlags.VerticalCenter | TextFormatFlags.EndEllipsis | TextFormatFlags.NoPrefix);
        }
    }

    private (Color Fill, Color Border, Color Text) ResolveColors()
    {
        if (!Enabled)
        {
            return Variant switch
            {
                ButtonVariant.Primary => (
                    Theme.Blend(Theme.Accent, Theme.WindowBack, 0.55f),
                    Color.Transparent,
                    Theme.Blend(Theme.AccentText, Theme.WindowBack, 0.45f)),
                ButtonVariant.Danger => (
                    Color.Transparent,
                    Theme.WithAlpha(Theme.DangerBorder, 90),
                    Theme.Blend(Theme.DangerText, Theme.WindowBack, 0.55f)),
                _ => (
                    Color.Transparent,
                    Theme.WithAlpha(Theme.Border, 110),
                    Theme.TextFaint)
            };
        }

        bool hover = _hover;
        bool pressed = _pressed;

        return Variant switch
        {
            ButtonVariant.Primary => (
                pressed ? Theme.AccentPressed : hover ? Theme.AccentHover : Theme.Accent,
                Color.Transparent,
                Theme.AccentText),

            ButtonVariant.Secondary => (
                pressed ? Theme.SelectionBack : hover ? Theme.RowHover : Theme.InputBack,
                hover ? Theme.Accent : Theme.Border,
                Theme.TextPrimary),

            ButtonVariant.Outline => (
                pressed ? Theme.SelectionBack : hover ? Theme.RowHover : Color.Transparent,
                hover ? Theme.Accent : Theme.Border,
                Theme.TextPrimary),

            ButtonVariant.Danger => (
                pressed ? Theme.Blend(Theme.DangerBack, Theme.Danger, 0.28f)
                    : hover ? Theme.Blend(Theme.DangerBack, Theme.Danger, 0.16f)
                    : Theme.DangerBack,
                Theme.DangerBorder,
                Theme.DangerText),

            ButtonVariant.Ghost => (
                pressed ? Theme.SelectionBack : hover ? Theme.RowHover : Color.Transparent,
                Color.Transparent,
                Theme.TextPrimary),

            _ => (Color.Transparent, Theme.Border, Theme.TextPrimary)
        };
    }
}
