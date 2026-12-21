using System.ComponentModel;
using MySsh.Models;
using MySsh.Services;

namespace MySsh.Controls;

/// <summary>Одна панель двухпанельного проводника (локальная или удалённая) с мягкой сеткой.</summary>
public sealed class FilePanelControl : UserControl, IThemeAware
{
    private readonly Label _titleLabel = new();
    private readonly TextBox _pathBox = new();
    private readonly FlatButton _btnUp = new() { Glyph = Ui.GlyphUp, Width = 32, Height = 26 };
    private readonly FlatButton _btnRefresh = new() { Glyph = Ui.GlyphRefresh, Width = 32, Height = 26 };
    private readonly Panel _header = new();
    private readonly Panel _navBar = new();
    private readonly Panel _navSpacer = new();
    private readonly DataGridView _grid = new BufferedDataGridView();

    private List<FileEntryItem> _items = [];
    private int _sortColumnIndex = -1;
    private ListSortDirection _sortDirection = ListSortDirection.Ascending;
    private bool _isActive;

    public string CurrentPath { get; private set; } = string.Empty;

    public event Func<string, Task>? NavigateRequested;
    public event EventHandler? RefreshRequested;
    public event EventHandler<FileEntryItem>? FileActivated;
    public event EventHandler? SelectionChanged;
    public event EventHandler? PanelFocused;

    public FilePanelControl(string title)
    {
        AutoScaleMode = AutoScaleMode.None;
        DoubleBuffered = true;
        Dock = DockStyle.Fill;
        BackColor = Theme.PanelBack;
        ForeColor = Theme.TextPrimary;
        Font = new Font("Segoe UI", 9.5f);
        Padding = new Padding(8, 6, 8, 8);

        _header.Dock = DockStyle.Top;
        _header.Height = 28;
        _header.BackColor = Theme.PanelBack;

        _titleLabel.Dock = DockStyle.Fill;
        _titleLabel.Text = title;
        _titleLabel.ForeColor = Theme.TextMuted;
        _titleLabel.Font = new Font("Segoe UI", 9.5f, FontStyle.Bold);
        _titleLabel.TextAlign = ContentAlignment.MiddleLeft;
        _header.Controls.Add(_titleLabel);

        _navBar.Dock = DockStyle.Top;
        _navBar.Height = 34;
        _navBar.BackColor = Theme.PanelBack;
        _navBar.Padding = new Padding(0, 4, 0, 4);

        foreach (var button in new[] { _btnUp, _btnRefresh })
        {
            button.Variant = ButtonVariant.Secondary;
            button.CornerRadius = 7;
            button.Height = 26;
            button.Width = 32;
            button.Font = new Font("Segoe UI", 8f);
        }

        _btnRefresh.Dock = DockStyle.Right;
        _btnRefresh.Click += (_, _) => RefreshRequested?.Invoke(this, EventArgs.Empty);

        _navSpacer.Dock = DockStyle.Right;
        _navSpacer.Width = 4;
        _navSpacer.BackColor = Theme.PanelBack;

        _btnUp.Dock = DockStyle.Right;
        _btnUp.Click += async (_, _) => await GoUpAsync();

        _pathBox.Dock = DockStyle.Fill;
        _pathBox.BackColor = Theme.InputBack;
        _pathBox.ForeColor = Theme.TextPrimary;
        _pathBox.BorderStyle = BorderStyle.FixedSingle;
        _pathBox.KeyDown += async (_, e) =>
        {
            if (e.KeyCode == Keys.Enter)
            {
                e.SuppressKeyPress = true;
                if (NavigateRequested is not null)
                    await NavigateRequested.Invoke(_pathBox.Text.Trim());
            }
        };

        _navBar.Controls.Add(_pathBox);
        _navBar.Controls.Add(_btnUp);
        _navBar.Controls.Add(_navSpacer);
        _navBar.Controls.Add(_btnRefresh);

        ConfigureGrid();
        ApplyDpiMetrics();
        ApplyTheme();

        // В WinForms Dock.Fill добавляется в Controls первым, Dock.Top — после него.
        Controls.Add(_grid);
        Controls.Add(_navBar);
        Controls.Add(_header);

        Enter += (_, _) => PanelFocused?.Invoke(this, EventArgs.Empty);
    }

    private void ApplyDpiMetrics()
    {
        Padding = Ui.Scale(this, new Padding(8, 6, 8, 8));
        _header.Height = Ui.Scale(this, 28);
        _navBar.Height = Ui.Scale(this, 34);
        _navBar.Padding = new Padding(0, Ui.Scale(this, 4), 0, Ui.Scale(this, 4));

        int buttonWidth = Ui.Scale(this, 32);
        int buttonHeight = Ui.Scale(this, 26);
        _btnUp.Width = buttonWidth;
        _btnUp.Height = buttonHeight;
        _btnRefresh.Width = buttonWidth;
        _btnRefresh.Height = buttonHeight;
        _navSpacer.Width = Ui.Scale(this, 4);

        int rowHeight = Ui.Scale(this, 28);
        _grid.RowTemplate.Height = rowHeight;
        _grid.ColumnHeadersHeight = Ui.Scale(this, 32);
        if (_grid.Columns.Count >= 4)
        {
            _grid.Columns[1].Width = Ui.Scale(this, 75);
            _grid.Columns[2].Width = Ui.Scale(this, 95);
            _grid.Columns[3].Width = Ui.Scale(this, 130);
        }

        foreach (DataGridViewRow row in _grid.Rows)
        {
            if (!row.IsNewRow && row.Height != rowHeight)
                row.Height = rowHeight;
        }
    }

    protected override void OnHandleCreated(EventArgs e)
    {
        base.OnHandleCreated(e);
        ApplyDpiMetrics();
    }

    protected override void OnDpiChangedAfterParent(EventArgs e)
    {
        base.OnDpiChangedAfterParent(e);
        ApplyDpiMetrics();
        ApplyTheme();
        Invalidate(true);
    }

    public void ApplyTheme()
    {
        if (IsDisposed) return;

        BackColor = Theme.PanelBack;
        ForeColor = Theme.TextPrimary;
        _header.BackColor = Theme.PanelBack;
        _navBar.BackColor = Theme.PanelBack;
        _navSpacer.BackColor = Theme.PanelBack;
        _titleLabel.ForeColor = _isActive ? Theme.TextPrimary : Theme.TextMuted;
        _pathBox.BackColor = Theme.InputBack;
        _pathBox.ForeColor = Theme.TextPrimary;

        _grid.BackgroundColor = Theme.WindowBack;
        _grid.GridColor = Theme.BorderSoft;

        _grid.ColumnHeadersDefaultCellStyle = new DataGridViewCellStyle
        {
            BackColor = Theme.PanelBack,
            ForeColor = Theme.TextMuted,
            SelectionBackColor = Theme.PanelBack,
            SelectionForeColor = Theme.TextMuted,
            Font = new Font("Segoe UI", 9f, FontStyle.Bold),
            Padding = new Padding(Ui.Scale(this, 6), 0, Ui.Scale(this, 6), 0)
        };

        var defaultStyle = new DataGridViewCellStyle
        {
            BackColor = Theme.WindowBack,
            ForeColor = Theme.TextPrimary,
            SelectionBackColor = _isActive ? Theme.SelectionBack : Theme.InactiveSelectionBack,
            SelectionForeColor = Theme.TextPrimary,
            Padding = new Padding(Ui.Scale(this, 6), 0, Ui.Scale(this, 6), 0)
        };
        _grid.DefaultCellStyle = defaultStyle;

        var alternateStyle = defaultStyle.Clone();
        alternateStyle.BackColor = Theme.SidebarCard;
        _grid.AlternatingRowsDefaultCellStyle = alternateStyle;

        ApplyRowColors();
        _grid.Invalidate();
    }

    private void ApplyRowColors()
    {
        foreach (DataGridViewRow row in _grid.Rows)
        {
            bool isFolder = row.DataBoundItem is FileEntryItem item && (item.IsDirectory || item.IsParentLink);
            row.DefaultCellStyle.ForeColor = isFolder ? Theme.FolderText : Theme.TextPrimary;
        }
    }

    public void SetActive(bool active)
    {
        if (IsDisposed) return;

        _isActive = active;
        _titleLabel.ForeColor = active ? Theme.TextPrimary : Theme.TextMuted;

        // DefaultCellStyle может вернуть копию стиля, поэтому меняем цвет
        // у клона и назначаем стиль сетке заново.
        Color targetSelection = active ? Theme.SelectionBack : Theme.InactiveSelectionBack;
        if (_grid.DefaultCellStyle.SelectionBackColor != targetSelection)
        {
            var style = _grid.DefaultCellStyle.Clone();
            style.SelectionBackColor = targetSelection;
            _grid.DefaultCellStyle = style;
            var alternate = style.Clone();
            alternate.BackColor = Theme.SidebarCard;
            _grid.AlternatingRowsDefaultCellStyle = alternate;
            _grid.Invalidate();
        }
    }

    public void FocusPanel()
    {
        if (IsDisposed || !Visible) return;

        if (_grid.CanFocus)
        {
            _grid.Focus();
            if (_grid.CurrentCell is null && _grid.Rows.Count > 0)
            {
                var firstCol = _grid.Columns.GetFirstColumn(DataGridViewElementStates.Visible);
                if (firstCol is not null)
                    _grid.CurrentCell = _grid.Rows[0].Cells[firstCol.Index];
            }
            if (_grid.SelectedRows.Count == 0 && _grid.CurrentRow is not null)
            {
                _grid.CurrentRow.Selected = true;
            }
        }
        else if (_pathBox.CanFocus)
        {
            _pathBox.Focus();
        }

        PanelFocused?.Invoke(this, EventArgs.Empty);
    }

    private void ConfigureGrid()
    {
        _grid.Dock = DockStyle.Fill;
        _grid.ReadOnly = true;
        _grid.AllowUserToAddRows = false;
        _grid.AllowUserToDeleteRows = false;
        _grid.AllowUserToResizeRows = false;
        _grid.MultiSelect = true;
        _grid.SelectionMode = DataGridViewSelectionMode.FullRowSelect;
        _grid.AutoGenerateColumns = false;
        _grid.RowHeadersVisible = false;
        _grid.BackgroundColor = Theme.WindowBack;
        _grid.GridColor = Theme.BorderSoft;
        _grid.CellBorderStyle = DataGridViewCellBorderStyle.Single;
        _grid.BorderStyle = BorderStyle.FixedSingle;
        _grid.EnableHeadersVisualStyles = false;
        _grid.RowTemplate.Height = 28;
        _grid.ShowCellToolTips = false;

        _grid.ColumnHeadersDefaultCellStyle = new DataGridViewCellStyle
        {
            BackColor = Theme.PanelBack,
            ForeColor = Theme.TextMuted,
            SelectionBackColor = Theme.PanelBack,
            SelectionForeColor = Theme.TextMuted,
            Font = new Font("Segoe UI", 9f, FontStyle.Bold),
            Padding = new Padding(Ui.Scale(this, 6), 0, Ui.Scale(this, 6), 0)
        };
        _grid.ColumnHeadersHeight = 32;

        _grid.Columns.Add(new DataGridViewTextBoxColumn
        {
            HeaderText = "Имя",
            DataPropertyName = nameof(FileEntryItem.Name),
            AutoSizeMode = DataGridViewAutoSizeColumnMode.Fill,
            SortMode = DataGridViewColumnSortMode.Programmatic
        });
        _grid.Columns.Add(new DataGridViewTextBoxColumn
        {
            HeaderText = "Тип",
            DataPropertyName = nameof(FileEntryItem.TypeText),
            Width = 75,
            SortMode = DataGridViewColumnSortMode.Programmatic
        });
        _grid.Columns.Add(new DataGridViewTextBoxColumn
        {
            HeaderText = "Размер",
            DataPropertyName = nameof(FileEntryItem.SizeText),
            Width = 95,
            SortMode = DataGridViewColumnSortMode.Programmatic,
            DefaultCellStyle = new DataGridViewCellStyle { Alignment = DataGridViewContentAlignment.MiddleRight }
        });
        _grid.Columns.Add(new DataGridViewTextBoxColumn
        {
            HeaderText = "Изменён",
            DataPropertyName = nameof(FileEntryItem.ModifiedText),
            Width = 130,
            SortMode = DataGridViewColumnSortMode.Programmatic
        });

        _grid.Enter += (_, _) => PanelFocused?.Invoke(this, EventArgs.Empty);
        _grid.SelectionChanged += (_, _) => SelectionChanged?.Invoke(this, EventArgs.Empty);
        _grid.ColumnHeaderMouseClick += (_, e) => OnColumnHeaderClick(e.ColumnIndex);
        _grid.CellDoubleClick += async (_, e) =>
        {
            if (e.RowIndex >= 0)
                await ActivateRowAsync(e.RowIndex);
        };
        _grid.KeyDown += async (_, e) =>
        {
            if (e.KeyCode == Keys.Enter)
            {
                e.SuppressKeyPress = true;
                if (_grid.CurrentRow is { Index: >= 0 } row)
                    await ActivateRowAsync(row.Index);
            }
            else if (e.KeyCode == Keys.Back)
            {
                e.SuppressKeyPress = true;
                await GoUpAsync();
            }
        };
    }

    public void SetEntries(string path, IEnumerable<FileEntryItem> entries, string? selectEntryName = null)
    {
        // Запоминаем выделение и прокрутку, чтобы обновление списка
        // не «прыгало» в начало и не выглядело как мигание.
        var previousSelection = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        int previousFirstDisplayed = -1;

        if (_grid.Rows.Count > 0)
        {
            try { previousFirstDisplayed = _grid.FirstDisplayedScrollingRowIndex; }
            catch (InvalidOperationException) { /* сетка ещё не отображена */ }

            foreach (DataGridViewRow row in _grid.SelectedRows)
            {
                if (row.DataBoundItem is FileEntryItem item && !item.IsParentLink)
                    previousSelection.Add(item.Name);
            }
        }

        CurrentPath = path;
        _pathBox.Text = path;
        _items = entries.ToList();
        ApplyCurrentSort();
        BindItems();
        UpdateSortGlyphs();

        if (!string.IsNullOrEmpty(selectEntryName))
        {
            SelectEntryByName(selectEntryName);
        }
        else if (previousSelection.Count > 0)
        {
            RestoreSelection(previousSelection);
            RestoreScrollPosition(previousFirstDisplayed);
        }
        else if (previousFirstDisplayed > 0)
        {
            RestoreScrollPosition(previousFirstDisplayed);
        }
        else if (_grid.Rows.Count > 0)
        {
            // Как и раньше, при первом заполнении выделяем первую строку.
            var firstVisibleCol = _grid.Columns.GetFirstColumn(DataGridViewElementStates.Visible);
            if (firstVisibleCol is not null)
                _grid.CurrentCell = _grid.Rows[0].Cells[firstVisibleCol.Index];
        }

        SelectionChanged?.Invoke(this, EventArgs.Empty);
    }

    private void BindItems()
    {
        _grid.SuspendLayout();
        try
        {
            // Не сбрасываем DataSource в null — это даёт лишнюю полную
            // перерисовку и заметное мигание при каждом обновлении.
            _grid.DataSource = _items;
        }
        finally
        {
            _grid.ResumeLayout();
        }

        // Папки подсвечиваем акцентным цветом, файлы — обычным.
        ApplyRowColors();
    }

    private void OnColumnHeaderClick(int columnIndex)
    {
        if (columnIndex < 0 || columnIndex >= _grid.Columns.Count)
            return;

        if (_sortColumnIndex == columnIndex)
        {
            _sortDirection = _sortDirection == ListSortDirection.Ascending
                ? ListSortDirection.Descending
                : ListSortDirection.Ascending;
        }
        else
        {
            _sortColumnIndex = columnIndex;
            _sortDirection = ListSortDirection.Ascending;
        }

        // Перепривязка списка сбрасывает выделение и глиф сортировки,
        // поэтому запоминаем выделение, а глиф обновляем после неё.
        var selectedNames = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        foreach (DataGridViewRow row in _grid.SelectedRows)
        {
            if (row.DataBoundItem is FileEntryItem item && !item.IsParentLink)
                selectedNames.Add(item.Name);
        }

        int firstDisplayed = -1;
        try { firstDisplayed = _grid.FirstDisplayedScrollingRowIndex; }
        catch (InvalidOperationException) { /* сетка ещё не отображена */ }

        ApplyCurrentSort();
        BindItems();
        UpdateSortGlyphs();

        if (selectedNames.Count > 0)
        {
            RestoreSelection(selectedNames);
            RestoreScrollPosition(firstDisplayed);
        }
        else if (_grid.Rows.Count > 0)
        {
            var firstVisibleCol = _grid.Columns.GetFirstColumn(DataGridViewElementStates.Visible);
            if (firstVisibleCol is not null)
                _grid.CurrentCell = _grid.Rows[0].Cells[firstVisibleCol.Index];
        }
    }

    private void UpdateSortGlyphs()
    {
        for (int i = 0; i < _grid.Columns.Count; i++)
        {
            _grid.Columns[i].HeaderCell.SortGlyphDirection = i == _sortColumnIndex
                ? (_sortDirection == ListSortDirection.Ascending
                    ? SortOrder.Ascending
                    : SortOrder.Descending)
                : SortOrder.None;
        }
    }

    private void ApplyCurrentSort()
    {
        if (_sortColumnIndex < 0 || _sortColumnIndex >= _grid.Columns.Count)
            return;

        string property = _grid.Columns[_sortColumnIndex].DataPropertyName;
        Comparison<FileEntryItem> comparison = property switch
        {
            nameof(FileEntryItem.Name) =>
                (a, b) => string.Compare(a.Name, b.Name, StringComparison.CurrentCultureIgnoreCase),
            nameof(FileEntryItem.TypeText) =>
                (a, b) => string.Compare(a.TypeText, b.TypeText, StringComparison.CurrentCultureIgnoreCase),
            nameof(FileEntryItem.SizeText) =>
                (a, b) => a.Size.CompareTo(b.Size),
            nameof(FileEntryItem.ModifiedText) =>
                (a, b) => Nullable.Compare(a.LastWriteTime, b.LastWriteTime),
            _ => (_, _) => 0
        };

        bool descending = _sortDirection == ListSortDirection.Descending;
        var comparer = Comparer<FileEntryItem>.Create((a, b) =>
        {
            int result = comparison(a, b);
            return descending ? -result : result;
        });

        // «..» всегда сверху, папки идут перед файлами.
        _items = _items
            .OrderBy(item => item.IsParentLink ? 0 : item.IsDirectory ? 1 : 2)
            .ThenBy(item => item, comparer)
            .ToList();
    }

    private void RestoreSelection(HashSet<string> names)
    {
        _grid.ClearSelection();

        DataGridViewRow? firstSelected = null;
        foreach (DataGridViewRow row in _grid.Rows)
        {
            if (row.DataBoundItem is FileEntryItem item && names.Contains(item.Name))
            {
                row.Selected = true;
                firstSelected ??= row;
            }
        }

        // Если прежних элементов в папке больше нет, оставляем первую строку.
        if (firstSelected is null && _grid.Rows.Count > 0)
        {
            _grid.Rows[0].Selected = true;
            firstSelected = _grid.Rows[0];
        }

        if (firstSelected is not null)
        {
            var firstVisibleCol = _grid.Columns.GetFirstColumn(DataGridViewElementStates.Visible);
            if (firstVisibleCol is not null)
                _grid.CurrentCell = firstSelected.Cells[firstVisibleCol.Index];
        }
    }

    private void RestoreScrollPosition(int rowIndex)
    {
        if (rowIndex <= 0 || rowIndex >= _grid.Rows.Count)
            return;

        try { _grid.FirstDisplayedScrollingRowIndex = rowIndex; }
        catch (InvalidOperationException) { /* список уже перестроен */ }
    }

    private void SelectEntryByName(string entryName)
    {
        int targetIndex = -1;
        for (int i = 0; i < _items.Count; i++)
        {
            if (!_items[i].IsParentLink &&
                string.Equals(_items[i].Name, entryName, StringComparison.OrdinalIgnoreCase))
            {
                targetIndex = i;
                if (_items[i].IsDirectory)
                    break;
            }
        }

        if (targetIndex < 0 || targetIndex >= _grid.Rows.Count)
            return;

        _grid.ClearSelection();
        _grid.Rows[targetIndex].Selected = true;

        var firstVisibleCol = _grid.Columns.GetFirstColumn(DataGridViewElementStates.Visible);
        if (firstVisibleCol is not null)
            _grid.CurrentCell = _grid.Rows[targetIndex].Cells[firstVisibleCol.Index];

        int displayedCount = _grid.DisplayedRowCount(false);
        if (displayedCount > 0)
        {
            int firstDisplayed = _grid.FirstDisplayedScrollingRowIndex;
            if (targetIndex < firstDisplayed || targetIndex >= firstDisplayed + displayedCount)
            {
                _grid.FirstDisplayedScrollingRowIndex = Math.Max(0, targetIndex - displayedCount / 2);
            }
        }
    }

    public IReadOnlyList<FileEntryItem> SelectedEntries =>
        _grid.SelectedRows
            .Cast<DataGridViewRow>()
            .Select(r => r.DataBoundItem as FileEntryItem)
            .Where(x => x is not null && !x.IsParentLink)
            .Cast<FileEntryItem>()
            .ToList();

    private async Task GoUpAsync()
    {
        if (string.IsNullOrEmpty(CurrentPath) || NavigateRequested is null)
            return;

        if (CurrentPath.Contains('/'))
        {
            string parent = SftpService.GetRemoteParent(CurrentPath);
            await NavigateRequested.Invoke(parent);
        }
        else
        {
            var dirInfo = Directory.GetParent(CurrentPath);
            if (dirInfo is not null)
                await NavigateRequested.Invoke(dirInfo.FullName);
        }
    }

    private async Task ActivateRowAsync(int rowIndex)
    {
        if (rowIndex < 0 || rowIndex >= _items.Count)
            return;

        FileEntryItem entry = _items[rowIndex];
        if (entry.IsDirectory || entry.IsParentLink)
        {
            if (NavigateRequested is not null)
                await NavigateRequested.Invoke(entry.FullPath);
        }
        else
        {
            FileActivated?.Invoke(this, entry);
        }
    }

    /// <summary>DataGridView с двойной буферизацией — убирает мерцание при обновлении.</summary>
    private sealed class BufferedDataGridView : DataGridView
    {
        public BufferedDataGridView()
        {
            DoubleBuffered = true;
        }
    }
}
