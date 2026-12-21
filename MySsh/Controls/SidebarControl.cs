using System.Drawing.Drawing2D;

namespace MySsh.Controls;

/// <summary>Левая боковая панель вкладки «Подключения»: бренд, действия с профилями и сервисы.</summary>
public sealed class SidebarControl : UserControl, IThemeAware
{
    /// <summary>Полная ширина панели вместе с полями-отступами вокруг карточки.</summary>
    public const int SidebarWidth = 280;

    private const int CardMargin = 12;
    private const int CardRadius = 16;
    private const int CardWidth = SidebarWidth - CardMargin * 2;

    private readonly RoundedPanel _card = new();
    private readonly FlatButton _btnAdd = new();
    private readonly FlatButton _btnEdit = new();
    private readonly FlatButton _btnUp = new();
    private readonly FlatButton _btnDown = new();
    private readonly FlatButton _btnDelete = new();
    private readonly FlatButton _btnConnect = new();
    private readonly FlatButton _btnSftp = new();
    private readonly FlatButton _btnExchange = new();
    private readonly FlatButton _btnTheme = new();

    private readonly Font _brandTitleFont = new("Segoe UI", 14f, FontStyle.Bold);
    private readonly Font _brandSubFont = new("Segoe UI", 8.75f, FontStyle.Regular);
    private readonly Font _sectionFont = new("Segoe UI", 8f, FontStyle.Bold);

    private Image? _brandIcon;
    private int _brandIconSize;

    public event EventHandler? AddRequested;
    public event EventHandler? EditRequested;
    public event EventHandler? MoveUpRequested;
    public event EventHandler? MoveDownRequested;
    public event EventHandler? DeleteRequested;
    public event EventHandler? ConnectRequested;
    public event EventHandler? SftpRequested;
    public event EventHandler<MenuAnchorEventArgs>? ExportImportRequested;

    public SidebarControl()
    {
        AutoScaleMode = AutoScaleMode.None;
        SetStyle(
            ControlStyles.UserPaint |
            ControlStyles.AllPaintingInWmPaint |
            ControlStyles.OptimizedDoubleBuffer |
            ControlStyles.ResizeRedraw |
            ControlStyles.SupportsTransparentBackColor,
            true);

        BackColor = Theme.WindowBack;
        ForeColor = Theme.TextPrimary;
        Font = new Font("Segoe UI", 10f);
        Width = Ui.Scale(this, SidebarWidth);
        DoubleBuffered = true;

        // Карточка-«окно» панели с отступами от краёв основного окна.
        _card.CornerRadius = CardRadius;
        _card.BackColor = Theme.SidebarBack;
        _card.BorderColor = Theme.CardBorder;
        _card.Padding = new Padding(Ui.Scale(this, 1));
        _card.Paint += OnCardPaint;

        // --- Новое подключение и изменение профиля ---
        _btnAdd.Text = "Новое подключение";
        _btnAdd.Glyph = Ui.GlyphAdd;
        _btnAdd.Variant = ButtonVariant.Primary;
        _btnAdd.BoldText = true;
        _btnAdd.TextAlign = ContentAlignment.MiddleCenter;
        _btnAdd.CornerRadius = 9;
        _btnAdd.Click += (_, _) => AddRequested?.Invoke(this, EventArgs.Empty);

        ConfigureMenuButton(_btnEdit, "Изменить профиль", Ui.GlyphEdit, ButtonVariant.Secondary);
        _btnEdit.CornerRadius = 9;
        _btnEdit.Click += (_, _) => EditRequested?.Invoke(this, EventArgs.Empty);

        ConfigureSecondary(_btnUp, "Вверх", Ui.GlyphUp);
        _btnUp.Click += (_, _) => MoveUpRequested?.Invoke(this, EventArgs.Empty);

        ConfigureSecondary(_btnDown, "Вниз", Ui.GlyphDown);
        _btnDown.Click += (_, _) => MoveDownRequested?.Invoke(this, EventArgs.Empty);

        ConfigureMenuButton(_btnDelete, "Удалить", Ui.GlyphDelete, ButtonVariant.Danger);
        _btnDelete.Click += (_, _) => DeleteRequested?.Invoke(this, EventArgs.Empty);

        // --- Сервис ---
        ConfigureMenuButton(_btnConnect, "Подключиться", Ui.GlyphPlay, ButtonVariant.Ghost);
        _btnConnect.Click += (_, _) => ConnectRequested?.Invoke(this, EventArgs.Empty);

        ConfigureMenuButton(_btnSftp, "Открыть SFTP", Ui.GlyphFolder, ButtonVariant.Ghost);
        _btnSftp.Click += (_, _) => SftpRequested?.Invoke(this, EventArgs.Empty);

        ConfigureMenuButton(_btnExchange, "Экспорт / Импорт", Ui.GlyphSwitch, ButtonVariant.Ghost);
        _btnExchange.Click += (_, _) =>
        {
            var screenPoint = PointToScreen(new Point(
                _btnExchange.Left + Ui.Scale(this, 4),
                _btnExchange.Bottom + Ui.Scale(this, 2)));
            ExportImportRequested?.Invoke(this, new MenuAnchorEventArgs(screenPoint));
        };

        _btnTheme.Variant = ButtonVariant.Outline;
        _btnTheme.TextAlign = ContentAlignment.MiddleLeft;
        _btnTheme.Padding = new Padding(14, 0, 0, 0);
        _btnTheme.CornerRadius = 9;
        _btnTheme.Click += (_, _) => Theme.Toggle();

        _card.Controls.AddRange([
            _btnAdd, _btnEdit, _btnUp, _btnDown, _btnDelete,
            _btnConnect, _btnSftp, _btnExchange, _btnTheme
        ]);
        Controls.Add(_card);
        ApplyDpiLayout();
        UpdateThemeButton();
    }

    private void ApplyDpiLayout()
    {
        Width = Ui.Scale(this, SidebarWidth);
        _card.Padding = new Padding(Ui.Scale(this, 1));
        EnsureBrandIcon();

        Rectangle R(int x, int y, int width, int height) =>
            new(Ui.Scale(this, x), Ui.Scale(this, y), Ui.Scale(this, width), Ui.Scale(this, height));

        _btnAdd.Bounds = R(14, 98, CardWidth - 28, 38);
        _btnEdit.Bounds = R(14, 142, CardWidth - 28, 36);
        _btnUp.Bounds = R(14, 186, 110, 34);
        _btnDown.Bounds = R(132, 186, 110, 34);
        _btnDelete.Bounds = R(14, 226, CardWidth - 28, 36);
        _btnConnect.Bounds = R(8, 298, CardWidth - 16, 34);
        _btnSftp.Bounds = R(8, 336, CardWidth - 16, 34);
        _btnExchange.Bounds = R(8, 374, CardWidth - 16, 34);
        _btnTheme.Bounds = R(14, 420, CardWidth - 28, 38);

        LayoutCard();
    }

    private void EnsureBrandIcon()
    {
        int size = Ui.Scale(this, 64);
        if (_brandIconSize == size && (_brandIcon is not null || size == 0))
            return;

        _brandIcon?.Dispose();
        using var appIcon = Ui.LoadAppIcon(size);
        _brandIcon = appIcon?.ToBitmap();
        _brandIconSize = size;
    }

    protected override void OnHandleCreated(EventArgs e)
    {
        base.OnHandleCreated(e);
        ApplyDpiLayout();
        Invalidate(true);
    }

    protected override void OnDpiChangedAfterParent(EventArgs e)
    {
        base.OnDpiChangedAfterParent(e);
        ApplyDpiLayout();
        _card.Invalidate(true);
        Invalidate(true);
    }

    private static void ConfigureSecondary(FlatButton button, string text, string glyph)
    {
        button.Text = text;
        button.Glyph = glyph;
        button.Variant = ButtonVariant.Secondary;
        button.CornerRadius = 8;
    }

    private static void ConfigureMenuButton(FlatButton button, string text, string glyph, ButtonVariant variant)
    {
        button.Text = text;
        button.Glyph = glyph;
        button.Variant = variant;
        button.TextAlign = ContentAlignment.MiddleLeft;
        button.Padding = new Padding(14, 0, 0, 0);
        button.CornerRadius = 8;
    }

    public void ApplyTheme()
    {
        BackColor = Theme.WindowBack;
        ForeColor = Theme.TextPrimary;
        _card.BackColor = Theme.SidebarBack;
        _card.BorderColor = Theme.CardBorder;
        UpdateThemeButton();
        _card.Invalidate(true);
        Invalidate(true);
    }

    private void UpdateThemeButton()
    {
        _btnTheme.Glyph = Theme.IsDark ? Ui.GlyphSun : Ui.GlyphMoon;
        _btnTheme.Text = Theme.IsDark ? "Светлая тема" : "Тёмная тема";
        _btnTheme.Invalidate();
    }

    protected override void OnResize(EventArgs e)
    {
        base.OnResize(e);
        LayoutCard();
    }

    private void LayoutCard()
    {
        int margin = Ui.Scale(this, CardMargin);
        int w = Math.Max(1, Width - margin * 2);
        int h = Math.Max(1, Height - margin * 2);
        var bounds = new Rectangle(margin, margin, w, h);
        if (_card.Bounds != bounds)
            _card.Bounds = bounds;
    }

    private void OnCardPaint(object? sender, PaintEventArgs e)
    {
        var g = e.Graphics;
        g.SmoothingMode = SmoothingMode.AntiAlias;

        DrawBrand(g);
        DrawSection(g, "ПОДКЛЮЧЕНИЯ", 78);
        DrawSection(g, "СЕРВИС", 280);
    }

    private void DrawBrand(Graphics g)
    {
        float S(float value) => Ui.Scale(this, value);

        // Чуть отступаем от угла, чтобы не попадать под скругление карточки.
        var tile = new RectangleF(S(18f), S(18f), S(44f), S(44f));
        if (_brandIcon is not null)
        {
            var oldInterp = g.InterpolationMode;
            g.InterpolationMode = InterpolationMode.HighQualityBicubic;
            g.PixelOffsetMode = PixelOffsetMode.HighQuality;
            g.DrawImage(_brandIcon, tile);
            g.InterpolationMode = oldInterp;
        }
        else
        {
            Ui.FillRounded(g, tile, S(12f), Theme.Accent);
            using var pen = new Pen(Color.White, S(2.4f)) { LineJoin = LineJoin.Round, StartCap = LineCap.Round, EndCap = LineCap.Round };
            var pts = new[]
            {
                new PointF(tile.X + S(8f), tile.Y + S(23f)),
                new PointF(tile.X + S(14f), tile.Y + S(23f)),
                new PointF(tile.X + S(18f), tile.Y + S(13f)),
                new PointF(tile.X + S(23f), tile.Y + S(30f)),
                new PointF(tile.X + S(27f), tile.Y + S(23f)),
                new PointF(tile.X + S(34f), tile.Y + S(23f))
            };
            g.DrawLines(pen, pts);
        }

        TextRenderer.DrawText(
            g, "MySsh", _brandTitleFont,
            new Rectangle(Ui.Scale(this, 72), Ui.Scale(this, 19), Ui.Scale(this, 170), Ui.Scale(this, 26)),
            Theme.TextPrimary,
            TextFormatFlags.Left | TextFormatFlags.VerticalCenter | TextFormatFlags.NoPrefix);
        TextRenderer.DrawText(
            g, "SSH / SFTP клиент", _brandSubFont,
            new Rectangle(Ui.Scale(this, 72), Ui.Scale(this, 43), Ui.Scale(this, 170), Ui.Scale(this, 20)),
            Theme.TextMuted,
            TextFormatFlags.Left | TextFormatFlags.VerticalCenter | TextFormatFlags.NoPrefix);
    }

    private void DrawSection(Graphics g, string title, int y)
    {
        TextRenderer.DrawText(
            g, title, _sectionFont,
            new Rectangle(Ui.Scale(this, 18), Ui.Scale(this, y), _card.Width - Ui.Scale(this, 36), Ui.Scale(this, 16)),
            Theme.TextFaint,
            TextFormatFlags.Left | TextFormatFlags.VerticalCenter | TextFormatFlags.NoPrefix);
    }

    protected override void Dispose(bool disposing)
    {
        if (disposing)
        {
            _brandIcon?.Dispose();
            _brandTitleFont.Dispose();
            _brandSubFont.Dispose();
            _sectionFont.Dispose();
        }
        base.Dispose(disposing);
    }
}

/// <summary>Аргументы события с экранной точкой для открытия меню.</summary>
public sealed class MenuAnchorEventArgs : EventArgs
{
    public Point ScreenPoint { get; }
    public MenuAnchorEventArgs(Point screenPoint) => ScreenPoint = screenPoint;
}
