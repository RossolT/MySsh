using System.Drawing.Drawing2D;
using System.Drawing.Text;

namespace MySsh.Controls;

/// <summary>Общие графические примитивы и иконки Segoe MDL2 для нового интерфейса.</summary>
internal static class Ui
{
    public const string GlyphFont = "Segoe MDL2 Assets";

    public const string GlyphAdd = "\uE710";
    public const string GlyphUp = "\uE74A";
    public const string GlyphDown = "\uE74B";
    public const string GlyphDelete = "\uE74D";
    public const string GlyphSettings = "\uE713";
    public const string GlyphRefresh = "\uE72C";
    public const string GlyphSun = "\uE706";
    public const string GlyphMoon = "\uE708";
    public const string GlyphChevronRight = "\uE76C";
    public const string GlyphTerminal = "\uE756";
    public const string GlyphFolder = "\uE8B7";
    public const string GlyphEdit = "\uE70F";
    public const string GlyphSwitch = "\uE8AB";
    public const string GlyphPlay = "\uE768";
    public const string GlyphMore = "\uE712";
    public const string GlyphClose = "\uE711";
    public const string GlyphGlobe = "\uE774";
    public const string GlyphSave = "\uE74E";
    public const string GlyphDownload = "\uE896";
    public const string GlyphUpload = "\uE898";

    private static readonly StringFormat CenterFormat = new()
    {
        Alignment = StringAlignment.Center,
        LineAlignment = StringAlignment.Center
    };

    private static readonly StringFormat LeftFormat = new()
    {
        Alignment = StringAlignment.Near,
        LineAlignment = StringAlignment.Center
    };

    private static readonly StringFormat RightFormat = new()
    {
        Alignment = StringAlignment.Far,
        LineAlignment = StringAlignment.Center
    };

    /// <summary>
    /// Логические пиксели (макет 96 DPI) в физические пиксели текущего монитора.
    /// При 100% (96 DPI) возвращает исходное значение без изменений.
    /// </summary>
    public static float ScaleFactor(Control control)
    {
        int dpi = control.DeviceDpi;
        return dpi <= 0 || dpi == 96 ? 1f : dpi / 96f;
    }

    public static int Scale(Control control, int logicalPx)
    {
        float factor = ScaleFactor(control);
        return factor == 1f ? logicalPx : (int)Math.Round(logicalPx * factor, MidpointRounding.AwayFromZero);
    }

    public static float Scale(Control control, float logicalPx)
    {
        float factor = ScaleFactor(control);
        return factor == 1f ? logicalPx : logicalPx * factor;
    }

    public static Padding Scale(Control control, Padding logicalPadding) =>
        new(
            Scale(control, logicalPadding.Left),
            Scale(control, logicalPadding.Top),
            Scale(control, logicalPadding.Right),
            Scale(control, logicalPadding.Bottom));

    public static GraphicsPath RoundedPath(RectangleF rect, float radius)
    {
        var path = new GraphicsPath();
        if (rect.Width <= 0 || rect.Height <= 0)
            return path;

        float r = Math.Min(radius, Math.Min(rect.Width, rect.Height) / 2f);
        if (r <= 0.5f)
        {
            path.AddRectangle(rect);
            return path;
        }

        float d = r * 2f;
        path.AddArc(rect.X, rect.Y, d, d, 180, 90);
        path.AddArc(rect.Right - d, rect.Y, d, d, 270, 90);
        path.AddArc(rect.Right - d, rect.Bottom - d, d, d, 0, 90);
        path.AddArc(rect.X, rect.Bottom - d, d, d, 90, 90);
        path.CloseFigure();
        return path;
    }

    public static void FillRounded(Graphics g, RectangleF rect, float radius, Color fill)
    {
        using var path = RoundedPath(rect, radius);
        using var brush = new SolidBrush(fill);
        g.FillPath(brush, path);
    }

    public static void DrawRounded(
        Graphics g,
        RectangleF rect,
        float radius,
        Color fill,
        Color border,
        float borderWidth = 1f)
    {
        using var path = RoundedPath(rect, radius);
        using var brush = new SolidBrush(fill);
        g.FillPath(brush, path);
        if (border.A > 0)
        {
            using var pen = new Pen(border, borderWidth);
            g.DrawPath(pen, path);
        }
    }

    public static void DrawGlyph(
        Graphics g,
        string glyph,
        float size,
        Color color,
        RectangleF bounds,
        StringAlignment horizontal = StringAlignment.Center)
    {
        if (string.IsNullOrEmpty(glyph))
            return;

        using var font = new Font(GlyphFont, size, FontStyle.Regular, GraphicsUnit.Point);
        using var brush = new SolidBrush(color);
        var format = horizontal == StringAlignment.Near
            ? LeftFormat
            : horizontal == StringAlignment.Far ? RightFormat : CenterFormat;
        g.TextRenderingHint = TextRenderingHint.AntiAliasGridFit;
        g.DrawString(glyph, font, brush, bounds, format);
    }

    public static void DrawText(
        Graphics g,
        string text,
        Font font,
        Color color,
        RectangleF bounds,
        StringAlignment horizontal = StringAlignment.Near,
        bool wrap = false)
    {
        using var brush = new SolidBrush(color);
        var format = horizontal == StringAlignment.Center
            ? CenterFormat
            : horizontal == StringAlignment.Far ? RightFormat : LeftFormat;
        if (wrap)
        {
            format.FormatFlags = StringFormatFlags.LineLimit;
            format.Trimming = StringTrimming.EllipsisCharacter;
        }
        else
        {
            format.Trimming = StringTrimming.EllipsisCharacter;
            format.FormatFlags = StringFormatFlags.NoWrap;
        }

        g.TextRenderingHint = TextRenderingHint.ClearTypeGridFit;
        g.DrawString(text, font, brush, bounds, format);
    }

    /// <summary>Загрузить фирменную иконку приложения из ресурса или файла рядом с exe.</summary>
    public static Icon? LoadAppIcon(int size = 0)
    {
        try
        {
            var assembly = typeof(Ui).Assembly;
            string? resourceName = assembly
                .GetManifestResourceNames()
                .FirstOrDefault(name => name.EndsWith("icon.ico", StringComparison.OrdinalIgnoreCase));

            if (resourceName is not null)
            {
                using Stream? stream = assembly.GetManifestResourceStream(resourceName);
                if (stream is not null)
                    return size > 0 ? new Icon(stream, size, size) : new Icon(stream);
            }

            string filePath = Path.Combine(AppContext.BaseDirectory, "icon.ico");
            if (File.Exists(filePath))
                return size > 0 ? new Icon(filePath, size, size) : new Icon(filePath);
        }
        catch
        {
            // Если иконка недоступна, приложение работает без неё.
        }

        return null;
    }

    public static ContextMenuStrip CreateMenu(Control owner)
    {
        var menu = new ContextMenuStrip
        {
            BackColor = Theme.CardBack,
            ForeColor = Theme.TextPrimary,
            Font = new Font("Segoe UI", 9.5f),
            ShowImageMargin = false,
            Padding = Scale(owner, new Padding(4, 5, 4, 5)),
            Renderer = new FlatMenuRenderer()
        };
        return menu;
    }

    public static ToolStripMenuItem CreateMenuItem(
        Control owner,
        string text,
        Action onClick,
        bool danger = false,
        bool enabled = true)
    {
        var item = new ToolStripMenuItem(text)
        {
            ForeColor = danger ? Theme.DangerText : Theme.TextPrimary,
            Enabled = enabled,
            Padding = Scale(owner, new Padding(8, 4, 18, 4)),
            Tag = danger ? "danger" : null
        };
        item.Click += (_, _) => onClick();
        return item;
    }

    private sealed class ThemeColorTable : ProfessionalColorTable
    {
        public override Color ToolStripDropDownBackground => Theme.CardBack;
        public override Color ImageMarginGradientBegin => Theme.CardBack;
        public override Color ImageMarginGradientMiddle => Theme.CardBack;
        public override Color ImageMarginGradientEnd => Theme.CardBack;
        public override Color MenuBorder => Theme.Border;
        public override Color MenuItemBorder => Color.Transparent;
        public override Color MenuItemSelected => Theme.RowHover;
        public override Color MenuItemSelectedGradientBegin => Theme.RowHover;
        public override Color MenuItemSelectedGradientEnd => Theme.RowHover;
        public override Color MenuItemPressedGradientBegin => Theme.AccentSoft;
        public override Color MenuItemPressedGradientEnd => Theme.AccentSoft;
        public override Color SeparatorDark => Theme.BorderSoft;
        public override Color SeparatorLight => Theme.BorderSoft;
        public override Color CheckBackground => Theme.Accent;
        public override Color CheckSelectedBackground => Theme.AccentHover;
        public override Color CheckPressedBackground => Theme.AccentPressed;
    }

    private sealed class FlatMenuRenderer : ToolStripProfessionalRenderer
    {
        public FlatMenuRenderer() : base(new ThemeColorTable())
        {
            RoundedEdges = false;
        }

        protected override void OnRenderToolStripBackground(ToolStripRenderEventArgs e)
        {
            using var brush = new SolidBrush(Theme.CardBack);
            e.Graphics.FillRectangle(brush, e.AffectedBounds);
        }

        protected override void OnRenderToolStripBorder(ToolStripRenderEventArgs e)
        {
            using var pen = new Pen(Theme.Border);
            var r = new Rectangle(0, 0, e.ToolStrip.Width - 1, e.ToolStrip.Height - 1);
            e.Graphics.DrawRectangle(pen, r);
        }

        protected override void OnRenderMenuItemBackground(ToolStripItemRenderEventArgs e)
        {
            if (!e.Item.Selected || !e.Item.Enabled)
                return;

            var g = e.Graphics;
            g.SmoothingMode = SmoothingMode.AntiAlias;
            if (e.ToolStrip is not { } strip)
                return;
            var rect = new RectangleF(
                Scale(strip, 3f),
                Scale(strip, 1f),
                e.Item.Width - Scale(strip, 6f),
                e.Item.Height - Scale(strip, 2f));
            FillRounded(g, rect, Scale(strip, 6f), Theme.IsDark ? Theme.RowHover : Theme.AccentSoft);
        }

        protected override void OnRenderSeparator(ToolStripSeparatorRenderEventArgs e)
        {
            using var pen = new Pen(Theme.BorderSoft);
            int y = e.Item.Height / 2;
            int inset = e.ToolStrip is { } strip ? Scale(strip, 10) : 10;
            e.Graphics.DrawLine(pen, inset, y, e.Item.Width - inset, y);
        }

        protected override void OnRenderItemText(ToolStripItemTextRenderEventArgs e)
        {
            bool danger = Equals(e.Item.Tag, "danger");
            e.TextColor = !e.Item.Enabled
                ? Theme.TextFaint
                : danger ? Theme.DangerText : Theme.TextPrimary;
            base.OnRenderItemText(e);
        }
    }
}
