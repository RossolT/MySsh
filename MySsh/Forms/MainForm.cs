using MySsh.Controls;

namespace MySsh.Forms;

public sealed class MainForm : Form
{
    private sealed record TabEntry(TabPage Handle, Control Content, string Title, bool Closable, TabPage? ReturnTo);

    private const int SidebarAnimationMs = 260;
    private const int RightPanePaddingLeft = 16;

    private readonly SidebarControl _sidebar = new();
    private readonly System.Windows.Forms.Timer _sidebarTimer = new();
    private readonly TabBarControl _tabBar = new();
    private readonly Panel _rightPane = new();
    private readonly Panel _contentHost = new();
    private readonly ConnectionsManagerControl _manager;
    private readonly List<TabEntry> _entries = [];

    private int _currentIndex = -1;
    private bool _sidebarShown;
    private double _sidebarProgress;
    private double _sidebarAnimFrom;
    private double _sidebarAnimTo;
    private long _sidebarAnimStart;
    private bool _initialBoundsApplied;

    public MainForm()
    {
        AutoScaleMode = AutoScaleMode.None;
        Text = $"MySsh {GetAppVersion()} — SSH / SFTP клиент";
        StartPosition = FormStartPosition.CenterScreen;
        MinimumSize = new Size(Ui.Scale(this, 1024), Ui.Scale(this, 680));
        Size = new Size(Ui.Scale(this, 1240), Ui.Scale(this, 780));
        Font = new Font("Segoe UI", 10f);
        BackColor = Theme.WindowBack;
        ForeColor = Theme.TextPrimary;
        DoubleBuffered = true;

        var appIcon = Ui.LoadAppIcon();
        if (appIcon is not null)
            Icon = appIcon;

        // --- Рабочая область: всегда занимает всё окно, боковая панель
        // выезжает поверх неё как «шторка». Так во время анимации не нужно
        // пересчитывать разметку таблицы и содержимое не дёргается.
        _rightPane.Dock = DockStyle.Fill;
        _rightPane.BackColor = Theme.WindowBack;
        _rightPane.Padding = new Padding(
            Ui.Scale(this, RightPanePaddingLeft),
            Ui.Scale(this, 12),
            Ui.Scale(this, 16),
            Ui.Scale(this, 14));

        _contentHost.Dock = DockStyle.Fill;
        _contentHost.BackColor = Theme.WindowBack;

        _tabBar.Dock = DockStyle.Top;
        _tabBar.Height = Ui.Scale(this, 40);

        // В WinForms Dock.Fill добавляется в Controls первым, Dock.Top — после него.
        _rightPane.Controls.Add(_contentHost);
        _rightPane.Controls.Add(_tabBar);

        _sidebar.Dock = DockStyle.None;
        _sidebar.Visible = false;

        Controls.Add(_rightPane);
        Controls.Add(_sidebar);
        _sidebar.BringToFront();

        _sidebarTimer.Interval = 10;
        _sidebarTimer.Tick += (_, _) => OnSidebarAnimationTick();
        Resize += (_, _) => LayoutSidebar();

        // --- Вкладка №0: менеджер подключений ---
        _manager = new ConnectionsManagerControl(this)
        {
            Dock = DockStyle.Fill
        };
        _contentHost.Controls.Add(_manager);

        var managerHandle = new TabPage("Подключения");
        _entries.Add(new TabEntry(managerHandle, _manager, "Подключения", Closable: false, ReturnTo: null));
        RefreshTabBar(selectIndex: 0);
        ShowEntry(0);

        // --- Связи ---
        _sidebar.AddRequested += (_, _) => _manager.AddProfile();
        _sidebar.EditRequested += (_, _) => _manager.EditProfile();
        _sidebar.MoveUpRequested += (_, _) => _manager.MoveSelected(-1);
        _sidebar.MoveDownRequested += (_, _) => _manager.MoveSelected(1);
        _sidebar.DeleteRequested += (_, _) => _manager.RemoveProfile();
        _sidebar.ConnectRequested += (_, _) => _manager.ConnectSelected();
        _sidebar.SftpRequested += (_, _) => _manager.OpenSftpSelected();
        _sidebar.ExportImportRequested += (_, args) => ShowExportImportMenu(args.ScreenPoint);

        _tabBar.SelectedIndexChanged += (_, _) => ShowEntry(_tabBar.SelectedIndex);
        _tabBar.CloseRequested += (_, index) => CloseRequestedFromBar(index);

        Theme.Changed += OnThemeChanged;
        FormClosed += (_, _) =>
        {
            Theme.Changed -= OnThemeChanged;
            _sidebarTimer.Stop();
            _sidebarTimer.Dispose();
        };
    }

    protected override void OnHandleCreated(EventArgs e)
    {
        base.OnHandleCreated(e);
        if (!_initialBoundsApplied)
        {
            _initialBoundsApplied = true;
            ApplyInitialBounds();
        }
        ApplyDpiLayout();
    }

    protected override void OnDpiChanged(DpiChangedEventArgs e)
    {
        base.OnDpiChanged(e);
        ApplyDpiLayout();
        _tabBar.Invalidate();
    }

    private void ApplyInitialBounds()
    {
        Rectangle area = Screen.PrimaryScreen?.WorkingArea ?? Rectangle.Empty;
        int minWidth = Ui.Scale(this, 1024);
        int minHeight = Ui.Scale(this, 680);
        int width = Ui.Scale(this, 1240);
        int height = Ui.Scale(this, 780);
        if (area.Width > 0 && area.Height > 0)
        {
            minWidth = Math.Min(minWidth, area.Width);
            minHeight = Math.Min(minHeight, area.Height);
            width = Math.Min(width, area.Width);
            height = Math.Min(height, area.Height);
        }
        MinimumSize = new Size(minWidth, minHeight);
        Size = new Size(width, height);
    }

    private void ApplyDpiLayout()
    {
        Rectangle area = Screen.FromControl(this).WorkingArea;
        MinimumSize = new Size(
            Math.Min(Ui.Scale(this, 1024), area.Width),
            Math.Min(Ui.Scale(this, 680), area.Height));
        _tabBar.Height = Ui.Scale(this, 40);
        UpdateRightPanePadding(showSidebar: _currentIndex == 0);
        LayoutSidebar();
    }

    private void UpdateRightPanePadding(bool showSidebar)
    {
        int left = Ui.Scale(
            this,
            showSidebar ? RightPanePaddingLeft + SidebarControl.SidebarWidth : RightPanePaddingLeft);
        var padding = new Padding(
            left,
            Ui.Scale(this, 12),
            Ui.Scale(this, 16),
            Ui.Scale(this, 14));
        if (_rightPane.Padding != padding)
            _rightPane.Padding = padding;
    }

    private static string GetAppVersion()
    {
        // Версия берётся из сборки MySsh, а не из входной сборки процесса,
        // чтобы заголовок не зависел от того, кто запустил окно.
        var assembly = typeof(MainForm).Assembly;
        string version =
            assembly.GetCustomAttributes(typeof(System.Reflection.AssemblyInformationalVersionAttribute), false)
                .OfType<System.Reflection.AssemblyInformationalVersionAttribute>()
                .FirstOrDefault()?.InformationalVersion
            ?? assembly.GetName().Version?.ToString(3)
            ?? "?";
        int plus = version.IndexOf('+');
        if (plus >= 0)
            version = version[..plus];
        return version;
    }

    private void ShowExportImportMenu(Point screenPoint)
    {
        var menu = Ui.CreateMenu(this);
        menu.Items.Add(Ui.CreateMenuItem(this, "Экспорт подключений…", () => _ = _manager.ExportProfilesAsync()));
        menu.Items.Add(Ui.CreateMenuItem(this, "Импорт подключений…", () => _manager.ImportProfiles()));
        menu.Closed += (_, _) =>
        {
            if (!IsDisposed && IsHandleCreated)
                BeginInvoke(menu.Dispose);
            else
                menu.Dispose();
        };
        menu.Show(screenPoint);
    }

    private void OnThemeChanged(object? sender, EventArgs e)
    {
        SuspendLayout();
        try
        {
            Theme.ApplyTo(this);
            BackColor = Theme.WindowBack;
            ForeColor = Theme.TextPrimary;
            _rightPane.BackColor = Theme.WindowBack;
            _contentHost.BackColor = Theme.WindowBack;
        }
        finally
        {
            ResumeLayout(true);
        }
        Invalidate(true);
    }

    /// <summary>Первая вкладка (менеджер подключений) не закрывается.</summary>
    public bool IsManagerTab(int index) => index == 0;

    /// <summary>Открыть вкладку сессии или редактора.</summary>
    public void AddSessionTab(TabPage page)
    {
        if (page.Controls.Count == 0)
            return;

        Control content = page.Controls[0];
        page.Controls.Remove(content);
        content.Dock = DockStyle.Fill;
        content.Visible = false;
        _contentHost.Controls.Add(content);
        if (content is IThemeAware themed)
            themed.ApplyTheme();

        TabPage? returnTo = page.Tag as TabPage ?? (_currentIndex >= 0 ? _entries[_currentIndex].Handle : null);
        string title = string.IsNullOrWhiteSpace(page.Text) ? "Сессия" : page.Text;
        _entries.Add(new TabEntry(page, content, title, Closable: true, ReturnTo: returnTo));

        int index = _entries.Count - 1;
        RefreshTabBar(selectIndex: index);
        ShowEntry(index);
    }

    /// <summary>Закрыть вкладку по её handles (вызывается из редактора/SFTP).</summary>
    public void CloseTabPage(TabPage page)
    {
        for (int i = 1; i < _entries.Count; i++)
        {
            if (ReferenceEquals(_entries[i].Handle, page))
            {
                CloseEntry(i);
                return;
            }
        }
    }

    private void CloseRequestedFromBar(int index)
    {
        if (index <= 0 || index >= _entries.Count)
            return;

        if (_entries[index].Content is TextFileEditorTabControl editor)
        {
            // Редактор сам покажет запрос при несохранённых изменениях и закроет вкладку через коллбэк.
            editor.RequestClose();
            return;
        }

        CloseEntry(index);
    }

    private void CloseEntry(int index)
    {
        if (index <= 0 || index >= _entries.Count)
            return;

        var entry = _entries[index];
        _entries.RemoveAt(index);

        _contentHost.Controls.Remove(entry.Content);
        if (entry.Content is IDisposable disposable)
            disposable.Dispose();
        entry.Handle.Dispose();

        int nextIndex = 0;
        if (entry.ReturnTo is not null)
        {
            int returnIndex = _entries.FindIndex(e => ReferenceEquals(e.Handle, entry.ReturnTo));
            if (returnIndex >= 0)
                nextIndex = returnIndex;
        }
        if (nextIndex == 0 && index - 1 > 0 && index - 1 < _entries.Count)
            nextIndex = index - 1;

        nextIndex = Math.Clamp(nextIndex, 0, _entries.Count - 1);
        RefreshTabBar(selectIndex: nextIndex);
        ShowEntry(nextIndex);
    }

    private void RefreshTabBar(int selectIndex)
    {
        var items = _entries.Select(e => (e.Title, e.Closable)).ToList();
        _tabBar.SetItems(items, selectIndex);
    }

    private void ShowEntry(int index)
    {
        if (index < 0 || index >= _entries.Count)
            return;

        _currentIndex = index;

        // Боковая панель относится только к вкладке «Подключения».
        // Содержимое сразу занимает финальную ширину, а панель плавно
        // выезжает/уезжает поверх него, не перестраивая таблицу каждый кадр.
        bool showSidebar = index == 0;
        UpdateRightPanePadding(showSidebar);
        SetSidebarVisible(showSidebar, animate: IsHandleCreated);

        for (int i = 0; i < _entries.Count; i++)
        {
            bool visible = i == index;
            if (_entries[i].Content.Visible != visible)
                _entries[i].Content.Visible = visible;
        }

        _entries[index].Content.BringToFront();
        if (_entries[index].Content is TerminalSessionTabControl terminal && IsHandleCreated && !IsDisposed)
            BeginInvoke(terminal.FocusTerminal);
        if (_tabBar.SelectedIndex != index)
            _tabBar.SelectedIndex = index;
    }

    private void SetSidebarVisible(bool show, bool animate)
    {
        if (_sidebarShown == show)
            return;

        _sidebarShown = show;
        double target = show ? 1d : 0d;

        if (!animate || !IsHandleCreated)
        {
            _sidebarTimer.Stop();
            _sidebarProgress = target;
            ApplySidebarLayout();
            return;
        }

        _sidebarAnimFrom = _sidebarProgress;
        _sidebarAnimTo = target;
        _sidebarAnimStart = Environment.TickCount64;
        if (!_sidebar.Visible && target > 0d)
        {
            _sidebar.Visible = true;
            LayoutSidebar();
        }
        _sidebarTimer.Start();
    }

    private void OnSidebarAnimationTick()
    {
        double t = (Environment.TickCount64 - _sidebarAnimStart) / (double)SidebarAnimationMs;
        if (t >= 1d)
        {
            _sidebarTimer.Stop();
            _sidebarProgress = _sidebarAnimTo;
            ApplySidebarLayout();
            return;
        }

        if (t < 0d)
            t = 0d;

        // Плавное ускорение и мягкое торможение в конце (smoothstep):
        // максимальный шаг за кадр небольшой, панель не «прыгает».
        double eased = t * t * (3d - 2d * t);
        _sidebarProgress = _sidebarAnimFrom + (_sidebarAnimTo - _sidebarAnimFrom) * eased;
        ApplySidebarLayout();
    }

    private void ApplySidebarLayout()
    {
        if (_sidebarProgress <= 0.0001d)
        {
            _sidebarProgress = 0d;
            if (_sidebar.Visible)
                _sidebar.Visible = false;
            return;
        }

        if (!_sidebar.Visible)
            _sidebar.Visible = true;
        LayoutSidebar();
        if (_sidebarProgress >= 0.9999d)
        {
            _sidebarProgress = 1d;
            _sidebar.BringToFront();
        }
    }

    private void LayoutSidebar()
    {
        if (_sidebar.IsDisposed)
            return;

        double progress = Math.Clamp(_sidebarProgress, 0d, 1d);
        int sidebarWidth = Ui.Scale(this, SidebarControl.SidebarWidth);
        int x = (int)Math.Round(-sidebarWidth * (1d - progress));
        int height = Math.Max(1, ClientSize.Height);
        var bounds = new Rectangle(x, 0, sidebarWidth, height);
        if (_sidebar.Bounds != bounds)
            _sidebar.SetBounds(bounds.X, bounds.Y, bounds.Width, bounds.Height);
    }
}
