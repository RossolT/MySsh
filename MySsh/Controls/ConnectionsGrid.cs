using System.Drawing.Drawing2D;
using MySsh.Storage;

namespace MySsh.Controls;

/// <summary>Таблица подключений с полностью собственной отрисовкой в стиле макета.</summary>
public sealed class ConnectionsGrid : DataGridView, IThemeAware
{
    private const int ColIndex = 0;
    private const int ColName = 1;
    private const int ColHost = 2;
    private const int ColLogin = 3;
    private const int ColType = 4;
    private const int ColPassword = 5;
    private const int ColMenu = 6;

    private readonly List<ConnectionProfile> _profiles = [];
    private readonly Font _headerFont = new("Segoe UI", 8.5f, FontStyle.Bold);
    private readonly Font _cellFont = new("Segoe UI", 9.75f, FontStyle.Regular);
    private readonly Font _pillFont = new("Segoe UI", 9f, FontStyle.Regular);
    private readonly Font _emptyFont = new("Segoe UI", 10.5f, FontStyle.Regular);

    private int _hoverRow = -1;
    private int _hoverMenuRow = -1;
    private bool _suppressSelectionEvent;

    public event EventHandler? SelectedProfileChanged;
    public event EventHandler<ConnectionProfile>? ProfileActivated;
    public event EventHandler<ConnectionProfile>? MenuRequested;

    public ConnectionProfile? SelectedProfile =>
        SelectedRows.Count > 0 && SelectedRows[0].Tag is ConnectionProfile profile ? profile : null;

    public ConnectionsGrid()
    {
        DoubleBuffered = true;
        ConfigureGrid();
        ApplyTheme();
    }

    private void ConfigureGrid()
    {
        BackgroundColor = Theme.CardBack;
        BorderStyle = BorderStyle.None;
        CellBorderStyle = DataGridViewCellBorderStyle.None;
        ColumnHeadersBorderStyle = DataGridViewHeaderBorderStyle.None;
        EnableHeadersVisualStyles = false;
        RowHeadersVisible = false;
        AllowUserToAddRows = false;
        AllowUserToDeleteRows = false;
        AllowUserToResizeRows = false;
        AllowUserToResizeColumns = false;
        AllowUserToOrderColumns = false;
        MultiSelect = false;
        ReadOnly = true;
        SelectionMode = DataGridViewSelectionMode.FullRowSelect;
        AutoGenerateColumns = false;
        AutoSizeColumnsMode = DataGridViewAutoSizeColumnsMode.None;
        ScrollBars = ScrollBars.Vertical;
        ColumnHeadersHeight = 42;
        ColumnHeadersHeightSizeMode = DataGridViewColumnHeadersHeightSizeMode.DisableResizing;
        RowTemplate.Height = 42;
        ShowCellToolTips = true;

        Columns.Add(new DataGridViewTextBoxColumn
        {
            Name = "colIndex",
            HeaderText = "#",
            Width = 38,
            SortMode = DataGridViewColumnSortMode.NotSortable
        });
        Columns.Add(new DataGridViewTextBoxColumn
        {
            Name = "colName",
            HeaderText = "НАЗВАНИЕ",
            AutoSizeMode = DataGridViewAutoSizeColumnMode.Fill,
            MinimumWidth = 150,
            SortMode = DataGridViewColumnSortMode.NotSortable
        });
        Columns.Add(new DataGridViewTextBoxColumn
        {
            Name = "colHost",
            HeaderText = "ХОСТ",
            Width = 132,
            SortMode = DataGridViewColumnSortMode.NotSortable
        });
        Columns.Add(new DataGridViewTextBoxColumn
        {
            Name = "colLogin",
            HeaderText = "ЛОГИН",
            Width = 104,
            SortMode = DataGridViewColumnSortMode.NotSortable
        });
        Columns.Add(new DataGridViewTextBoxColumn
        {
            Name = "colType",
            HeaderText = "ТИП",
            Width = 98,
            SortMode = DataGridViewColumnSortMode.NotSortable
        });
        Columns.Add(new DataGridViewTextBoxColumn
        {
            Name = "colPassword",
            HeaderText = "ПАРОЛЬ",
            Width = 132,
            SortMode = DataGridViewColumnSortMode.NotSortable
        });
        Columns.Add(new DataGridViewTextBoxColumn
        {
            Name = "colMenu",
            HeaderText = "",
            Width = 42,
            SortMode = DataGridViewColumnSortMode.NotSortable
        });

        foreach (DataGridViewColumn column in Columns)
        {
            column.ReadOnly = true;
            column.Resizable = DataGridViewTriState.False;
        }
    }

    public void ApplyTheme()
    {
        BackgroundColor = Theme.CardBack;
        GridColor = Theme.BorderSoft;
        DefaultCellStyle = new DataGridViewCellStyle
        {
            BackColor = Theme.CardBack,
            ForeColor = Theme.TextPrimary,
            SelectionBackColor = Theme.SelectionBack,
            SelectionForeColor = Theme.TextPrimary,
            Font = _cellFont
        };
        ColumnHeadersDefaultCellStyle = new DataGridViewCellStyle
        {
            BackColor = Theme.CardBack,
            ForeColor = Theme.TextMuted,
            SelectionBackColor = Theme.CardBack,
            SelectionForeColor = Theme.TextMuted,
            Font = _headerFont
        };
        Invalidate();
    }

    public void SetProfiles(IEnumerable<ConnectionProfile> profiles, Guid? selectId = null)
    {
        _profiles.Clear();
        _profiles.AddRange(profiles);

        _suppressSelectionEvent = true;
        try
        {
            SuspendLayout();
            Rows.Clear();
            foreach (var profile in _profiles)
            {
                int index = Rows.Add(
                    (Rows.Count + 1).ToString(),
                    profile.Name,
                    profile.Host,
                    profile.Login,
                    profile.Kind == ConnectionKind.Sftp ? "SFTP" : "SSH",
                    "Сохранён",
                    string.Empty);

                var row = Rows[index];
                row.Tag = profile;
                row.Height = 42;
            }
            ResumeLayout();

            ClearSelection();
            int targetRow = -1;
            if (selectId is { } id)
            {
                for (int i = 0; i < Rows.Count; i++)
                {
                    if (Rows[i].Tag is ConnectionProfile p && p.Id == id)
                    {
                        targetRow = i;
                        break;
                    }
                }
            }
            if (targetRow < 0 && Rows.Count > 0)
                targetRow = 0;

            if (targetRow >= 0)
            {
                Rows[targetRow].Selected = true;
                CurrentCell = Rows[targetRow].Cells[ColName];
            }
        }
        finally
        {
            _suppressSelectionEvent = false;
        }

        _hoverRow = -1;
        _hoverMenuRow = -1;
        Invalidate();
        SelectedProfileChanged?.Invoke(this, EventArgs.Empty);
    }

    public void SelectProfileById(Guid id)
    {
        for (int i = 0; i < Rows.Count; i++)
        {
            if (Rows[i].Tag is ConnectionProfile p && p.Id == id)
            {
                ClearSelection();
                Rows[i].Selected = true;
                CurrentCell = Rows[i].Cells[ColName];
                Invalidate();
                return;
            }
        }
    }

    protected override void OnSelectionChanged(EventArgs e)
    {
        base.OnSelectionChanged(e);
        Invalidate();
        if (!_suppressSelectionEvent)
            SelectedProfileChanged?.Invoke(this, EventArgs.Empty);
    }

    protected override void OnCellPainting(DataGridViewCellPaintingEventArgs e)
    {
        if (e.ColumnIndex < 0 || e.RowIndex < -1 || e.Graphics is null)
            return;

        e.Handled = true;
        var g = e.Graphics;

        // DataGridView рисует часть рамок/фона после обработчика ячейки,
        // используя тот же Graphics. Возвращаем режим сглаживания, иначе
        // его 1-пиксельные линии превращаются в тёмную полупрозрачную кайму.
        var previousSmoothing = g.SmoothingMode;
        var previousPixelOffset = g.PixelOffsetMode;
        g.SmoothingMode = SmoothingMode.AntiAlias;
        g.PixelOffsetMode = PixelOffsetMode.HighQuality;
        try
        {
            PaintCell(g, e);
        }
        finally
        {
            g.SmoothingMode = previousSmoothing;
            g.PixelOffsetMode = previousPixelOffset;
        }
    }

    private void PaintCell(Graphics g, DataGridViewCellPaintingEventArgs e)
    {
        var bounds = e.CellBounds;

        if (e.RowIndex == -1)
        {
            PaintHeader(g, e.ColumnIndex, bounds);
            return;
        }

        if (e.RowIndex >= Rows.Count)
            return;

        var row = Rows[e.RowIndex];
        var profile = row.Tag as ConnectionProfile;
        bool selected = row.Selected;
        bool hover = e.RowIndex == _hoverRow;

        Color background = selected ? Theme.SelectionBack : hover ? Theme.RowHover : Theme.CardBack;
        using (var brush = new SolidBrush(background))
            g.FillRectangle(brush, bounds);

        using (var separator = new Pen(Theme.BorderSoft))
            g.DrawLine(separator, bounds.Left, bounds.Bottom - 0.5f, bounds.Right, bounds.Bottom - 0.5f);

        if (profile is null)
            return;

        switch (e.ColumnIndex)
        {
            case ColIndex:
                TextRenderer.DrawText(
                    g, (e.RowIndex + 1).ToString(), _cellFont, bounds, Theme.TextMuted,
                    TextFormatFlags.HorizontalCenter | TextFormatFlags.VerticalCenter | TextFormatFlags.NoPrefix);
                break;

            case ColName:
                DrawCellText(g, bounds, profile.Name, Theme.TextPrimary, _cellFont);
                break;

            case ColHost:
                DrawCellText(g, bounds, profile.Host, Theme.TextPrimary, _cellFont);
                break;

            case ColLogin:
                DrawCellText(g, bounds, profile.Login, Theme.TextMuted, _cellFont);
                break;

            case ColType:
                PaintType(g, bounds, profile.Kind);
                break;

            case ColPassword:
                PaintPassword(g, bounds, profile.HasPassword);
                break;

            case ColMenu:
                PaintMenu(g, bounds, e.RowIndex);
                break;
        }
    }

    private void PaintHeader(Graphics g, int columnIndex, Rectangle bounds)
    {
        using (var back = new SolidBrush(Theme.CardBack))
            g.FillRectangle(back, bounds);

        if (columnIndex < 0 || columnIndex >= Columns.Count)
            return;

        string text = Columns[columnIndex].HeaderText;
        if (columnIndex == ColIndex)
        {
            TextRenderer.DrawText(
                g, text, _headerFont, bounds, Theme.TextMuted,
                TextFormatFlags.HorizontalCenter | TextFormatFlags.VerticalCenter | TextFormatFlags.NoPrefix);
        }
        else if (columnIndex != ColMenu)
        {
            var textRect = new Rectangle(bounds.X + 12, bounds.Y, bounds.Width - 18, bounds.Height);
            TextRenderer.DrawText(
                g, text, _headerFont, textRect, Theme.TextMuted,
                TextFormatFlags.Left | TextFormatFlags.VerticalCenter | TextFormatFlags.NoPrefix);
        }

        // Короткие вертикальные разделители, как в макете.
        if (columnIndex < ColMenu)
        {
            using var pen = new Pen(Theme.BorderSoft);
            g.DrawLine(pen, bounds.Right - 0.5f, bounds.Top + 13, bounds.Right - 0.5f, bounds.Bottom - 14);
        }

        using (var bottom = new Pen(Theme.Border))
            g.DrawLine(bottom, bounds.Left, bounds.Bottom - 0.5f, bounds.Right, bounds.Bottom - 0.5f);
    }

    private static void DrawCellText(Graphics g, Rectangle bounds, string text, Color color, Font font)
    {
        var rect = new Rectangle(bounds.X + 12, bounds.Y, Math.Max(0, bounds.Width - 20), bounds.Height);
        TextRenderer.DrawText(
            g, text, font, rect, color,
            TextFormatFlags.Left | TextFormatFlags.VerticalCenter | TextFormatFlags.EndEllipsis | TextFormatFlags.NoPrefix);
    }

    private void PaintType(Graphics g, Rectangle bounds, ConnectionKind kind)
    {
        float iconSize = 9.5f;
        var iconRect = new RectangleF(bounds.X + 10, bounds.Y + (bounds.Height - 22) / 2f, 22, 22);
        string glyph = kind == ConnectionKind.Sftp ? Ui.GlyphFolder : Ui.GlyphTerminal;
        Ui.DrawGlyph(g, glyph, iconSize, Theme.TextMuted, iconRect);

        string label = kind == ConnectionKind.Sftp ? "SFTP" : "SSH";
        var textRect = new Rectangle(bounds.X + 36, bounds.Y, Math.Max(0, bounds.Width - 40), bounds.Height);
        TextRenderer.DrawText(
            g, label, _cellFont, textRect, Theme.TextPrimary,
            TextFormatFlags.Left | TextFormatFlags.VerticalCenter | TextFormatFlags.EndEllipsis | TextFormatFlags.NoPrefix);
    }

    private void PaintPassword(Graphics g, Rectangle bounds, bool saved)
    {
        string text = saved ? "Сохранён" : "Не сохранён";
        const int pillHeight = 22;
        int textWidth = TextRenderer.MeasureText(text, _pillFont).Width;
        int pillWidth = Math.Min(bounds.Width - 16, textWidth + 30);
        var pill = new RectangleF(bounds.X + 10.5f, bounds.Y + (bounds.Height - pillHeight) / 2f + 0.5f, pillWidth, pillHeight);

        Color fill = saved ? Theme.SuccessBack : Theme.Blend(Theme.CardBack, Theme.TextMuted, 0.10f);
        Color border = saved ? Theme.SuccessBorder : Theme.BorderSoft;
        Color foreground = saved ? Theme.Success : Theme.TextMuted;
        Color dotColor = saved ? Theme.Success : Theme.TextFaint;

        Ui.DrawRounded(g, pill, 11f, fill, border);

        using (var dot = new SolidBrush(dotColor))
            g.FillEllipse(dot, pill.X + 9f, pill.Y + (pill.Height - 6.5f) / 2f, 6.5f, 6.5f);

        var textRect = new Rectangle((int)pill.X + 19, (int)pill.Y, (int)pill.Width - 22, (int)pill.Height);
        TextRenderer.DrawText(
            g, text, _pillFont, textRect, foreground,
            TextFormatFlags.Left | TextFormatFlags.VerticalCenter | TextFormatFlags.NoPrefix);
    }

    private void PaintMenu(Graphics g, Rectangle bounds, int rowIndex)
    {
        bool hot = _hoverMenuRow == rowIndex;
        if (hot)
        {
            var bg = new RectangleF(bounds.X + (bounds.Width - 26) / 2f, bounds.Y + (bounds.Height - 26) / 2f, 26f, 26f);
            Ui.FillRounded(g, bg, 7f, Theme.RowHover);
        }

        float cx = bounds.X + bounds.Width / 2f;
        float cy = bounds.Y + bounds.Height / 2f;
        using var dot = new SolidBrush(hot ? Theme.TextPrimary : Theme.TextMuted);
        for (int i = -1; i <= 1; i++)
            g.FillEllipse(dot, cx - 1.5f, cy + i * 5.5f - 1.5f, 3f, 3f);
    }

    protected override void OnPaint(PaintEventArgs e)
    {
        base.OnPaint(e);
        if (RowCount == 0 && ClientSize.Width > 40)
        {
            var area = new Rectangle(16, ColumnHeadersHeight + 10, ClientSize.Width - 32,
                Math.Max(20, ClientSize.Height - ColumnHeadersHeight - 20));
            TextRenderer.DrawText(
                e.Graphics,
                "Пока нет подключений. Нажмите «Новое подключение», чтобы добавить первое.",
                _emptyFont, area, Theme.TextMuted,
                TextFormatFlags.HorizontalCenter | TextFormatFlags.VerticalCenter | TextFormatFlags.WordBreak | TextFormatFlags.NoPrefix);
        }
    }

    private (int Row, int Column) HitCell(Point location)
    {
        var hit = HitTest(location.X, location.Y);
        return (hit.RowIndex, hit.ColumnIndex);
    }

    protected override void OnMouseMove(MouseEventArgs e)
    {
        var (row, col) = HitCell(e.Location);
        int newHover = row >= 0 && row < Rows.Count ? row : -1;
        int newMenu = newHover >= 0 && col == ColMenu ? newHover : -1;

        if (newHover != _hoverRow || newMenu != _hoverMenuRow)
        {
            _hoverRow = newHover;
            _hoverMenuRow = newMenu;

            // Перерисовываем всю таблицу целиком, а не отдельные строки:
            // при точечном InvalidateRow у DataGridView с собственной
            // отрисовкой на частичном обновлении «плывут» глифы шрифта
            // (особенно заметно при движении мыши снизу вверх).
            Invalidate();
        }

        Cursor = newMenu >= 0 ? Cursors.Hand : Cursors.Default;
        base.OnMouseMove(e);
    }

    protected override void OnMouseLeave(EventArgs e)
    {
        if (_hoverRow >= 0 || _hoverMenuRow >= 0)
        {
            _hoverRow = -1;
            _hoverMenuRow = -1;
            Invalidate();
        }
        Cursor = Cursors.Default;
        base.OnMouseLeave(e);
    }

    protected override void OnCellMouseClick(DataGridViewCellMouseEventArgs e)
    {
        base.OnCellMouseClick(e);
        if (e.Button == MouseButtons.Left && e.RowIndex >= 0 && e.ColumnIndex == ColMenu &&
            Rows[e.RowIndex].Tag is ConnectionProfile profile)
        {
            MenuRequested?.Invoke(this, profile);
        }
    }

    protected override void OnCellMouseDown(DataGridViewCellMouseEventArgs e)
    {
        base.OnCellMouseDown(e);
        if (e.Button == MouseButtons.Right && e.RowIndex >= 0 && e.RowIndex < Rows.Count &&
            Rows[e.RowIndex].Tag is ConnectionProfile profile)
        {
            if (!Rows[e.RowIndex].Selected)
            {
                ClearSelection();
                Rows[e.RowIndex].Selected = true;
                CurrentCell = Rows[e.RowIndex].Cells[Math.Max(0, e.ColumnIndex)];
            }
            MenuRequested?.Invoke(this, profile);
        }
    }

    protected override void OnCellDoubleClick(DataGridViewCellEventArgs e)
    {
        base.OnCellDoubleClick(e);
        if (e.RowIndex >= 0 && e.RowIndex < Rows.Count && e.ColumnIndex != ColMenu &&
            Rows[e.RowIndex].Tag is ConnectionProfile profile)
        {
            ProfileActivated?.Invoke(this, profile);
        }
    }

    protected override void OnKeyDown(KeyEventArgs e)
    {
        if (e.KeyCode == Keys.Enter && SelectedProfile is { } profile)
        {
            e.Handled = true;
            e.SuppressKeyPress = true;
            ProfileActivated?.Invoke(this, profile);
            return;
        }
        base.OnKeyDown(e);
    }

    protected override void Dispose(bool disposing)
    {
        if (disposing)
        {
            _headerFont.Dispose();
            _cellFont.Dispose();
            _pillFont.Dispose();
            _emptyFont.Dispose();
        }
        base.Dispose(disposing);
    }
}
