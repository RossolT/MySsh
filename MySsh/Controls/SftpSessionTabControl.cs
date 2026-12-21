using MySsh.Models;
using MySsh.Services;

namespace MySsh.Controls;

/// <summary>Вкладка двухпанельного SFTP: слева локальная ФС, справа удалённая.</summary>
public sealed class SftpSessionTabControl : UserControl, IDisposable, IThemeAware
{
    private const long MaxEditableFileBytes = 2 * 1024 * 1024;

    private readonly string _host;
    private readonly int _port;
    private readonly string _login;
    private readonly string _password;

    private readonly SftpService _sftp = new();
    private readonly CancellationTokenSource _cts = new();

    private readonly Panel _topBar = new();
    private readonly FlowLayoutPanel _actionsPanel = new();
    private readonly Label _lblStatus = new();
    private readonly ProgressBar _progress = new();
    private readonly FlatButton _btnDownload = new() { Text = "← Скачать" };
    private readonly FlatButton _btnUpload = new() { Text = "Загрузить →" };
    private readonly FlatButton _btnMkdir = new() { Text = "Новая папка" };
    private readonly FlatButton _btnDelete = new() { Text = "Удалить" };
    private readonly FlatButton _btnReconnect = new() { Text = "Повторить" };

    private readonly SplitContainer _split = new();
    private readonly FilePanelControl _localPanel;
    private readonly FilePanelControl _remotePanel;

    private readonly Action<TabPage>? _openTabAction;
    private readonly Action<TabPage>? _closeTabAction;

    private StatusTone _statusTone = StatusTone.Muted;
    private bool _busy;
    private bool _disposed;
    private bool _splitInitialized;
    private bool _localErrorShown;
    private int _localLoadVersion;
    private int _splitterLogical = 4;

    public event EventHandler<string>? StatusChanged;

    public SftpSessionTabControl(
        string host,
        int port,
        string login,
        string password,
        Action<TabPage>? openTabAction = null,
        Action<TabPage>? closeTabAction = null)
    {
        _host = host;
        _port = port;
        _login = login;
        _password = password;
        _openTabAction = openTabAction;
        _closeTabAction = closeTabAction;

        AutoScaleMode = AutoScaleMode.None;
        DoubleBuffered = true;
        Dock = DockStyle.Fill;
        BackColor = Theme.WindowBack;
        ForeColor = Theme.TextPrimary;
        Font = new Font("Segoe UI", 9.5f);

        _localPanel = new FilePanelControl("Локальный компьютер");
        _remotePanel = new FilePanelControl($"Сервер ({_login}@{_host}:{_port})");

        BuildLayout();
        ApplyDpiLayout();
        WireEvents();
        SyncActivePanel(remoteActive: false);

        Load += async (_, _) => await InitializeAsync();
    }

    private void ApplyDpiLayout()
    {
        _topBar.Height = Ui.Scale(this, 46);
        _topBar.Padding = new Padding(
            Ui.Scale(this, 10),
            Ui.Scale(this, 6),
            Ui.Scale(this, 10),
            Ui.Scale(this, 6));

        _progress.Width = Ui.Scale(this, 130);
        _progress.Height = Ui.Scale(this, 18);
        _progress.Margin = new Padding(0, Ui.Scale(this, 8), Ui.Scale(this, 8), 0);

        foreach (FlatButton btn in new[] { _btnDownload, _btnUpload, _btnMkdir, _btnDelete, _btnReconnect })
        {
            btn.Height = Ui.Scale(this, 34);
            btn.Margin = new Padding(0, 0, Ui.Scale(this, 6), 0);
            int textWidth = TextRenderer.MeasureText(btn.Text, btn.Font).Width;
            btn.Width = Math.Max(Ui.Scale(this, 96), textWidth + Ui.Scale(this, 62));
        }

        _split.SplitterWidth = Ui.Scale(this, _splitterLogical);
    }

    protected override void OnHandleCreated(EventArgs e)
    {
        base.OnHandleCreated(e);
        ApplyDpiLayout();
    }

    protected override void OnDpiChangedAfterParent(EventArgs e)
    {
        base.OnDpiChangedAfterParent(e);
        ApplyDpiLayout();
        Invalidate(true);
    }

    private void BuildLayout()
    {
        _topBar.Dock = DockStyle.Top;
        _topBar.Height = 46;
        _topBar.BackColor = Theme.PanelBack;
        _topBar.Padding = new Padding(10, 6, 10, 6);

        ConfigureActionButton(_btnDownload, ButtonVariant.Primary, Ui.GlyphDownload, bold: true);
        ConfigureActionButton(_btnUpload, ButtonVariant.Secondary, Ui.GlyphUpload);
        ConfigureActionButton(_btnMkdir, ButtonVariant.Secondary, Ui.GlyphAdd);
        ConfigureActionButton(_btnDelete, ButtonVariant.Danger, Ui.GlyphDelete);
        ConfigureActionButton(_btnReconnect, ButtonVariant.Primary, Ui.GlyphRefresh, bold: true);
        _btnReconnect.Visible = false;

        _progress.Width = 130;
        _progress.Height = 18;
        _progress.Margin = new Padding(0, 8, 8, 0);
        _progress.Style = ProgressBarStyle.Continuous;
        _progress.BackColor = Theme.InputBack;
        _progress.ForeColor = Theme.Accent;
        _progress.Visible = false;

        _actionsPanel.Dock = DockStyle.Right;
        _actionsPanel.AutoSize = true;
        _actionsPanel.AutoSizeMode = AutoSizeMode.GrowAndShrink;
        _actionsPanel.WrapContents = false;
        _actionsPanel.FlowDirection = FlowDirection.LeftToRight;
        _actionsPanel.BackColor = Theme.PanelBack;
        _actionsPanel.Margin = Padding.Empty;
        _actionsPanel.Padding = Padding.Empty;

        _actionsPanel.Controls.Add(_progress);
        _actionsPanel.Controls.Add(_btnDownload);
        _actionsPanel.Controls.Add(_btnUpload);
        _actionsPanel.Controls.Add(_btnMkdir);
        _actionsPanel.Controls.Add(_btnDelete);
        _actionsPanel.Controls.Add(_btnReconnect);

        _lblStatus.Dock = DockStyle.Fill;
        _lblStatus.AutoEllipsis = true;
        _lblStatus.TextAlign = ContentAlignment.MiddleLeft;
        _lblStatus.ForeColor = Theme.TextMuted;
        _lblStatus.Text = $"Подключение SFTP к {_login}@{_host}:{_port}…";

        _topBar.Controls.Add(_lblStatus);
        _topBar.Controls.Add(_actionsPanel);

        _split.Dock = DockStyle.Fill;
        _split.BackColor = Theme.Border;
        _split.SplitterWidth = 4;
        _split.Panel1.BackColor = Theme.PanelBack;
        _split.Panel2.BackColor = Theme.PanelBack;
        _split.Panel1.Controls.Add(_localPanel);
        _split.Panel2.Controls.Add(_remotePanel);

        // В WinForms Dock.Fill добавляется в Controls первым, Dock.Top — после него.
        Controls.Add(_split);
        Controls.Add(_topBar);
    }

    private static void ConfigureActionButton(
        FlatButton btn,
        ButtonVariant variant,
        string glyph,
        bool bold = false)
    {
        btn.Variant = variant;
        btn.Glyph = glyph;
        btn.BoldText = bold;
        btn.CornerRadius = 8;
        btn.Font = new Font("Segoe UI", 9.25f);
    }

    public void ApplyTheme()
    {
        if (IsDisposed) return;

        BackColor = Theme.WindowBack;
        ForeColor = Theme.TextPrimary;
        _topBar.BackColor = Theme.PanelBack;
        _actionsPanel.BackColor = Theme.PanelBack;
        _progress.BackColor = Theme.InputBack;
        _progress.ForeColor = Theme.Accent;
        _lblStatus.ForeColor = Theme.StatusColor(_statusTone);
        _split.BackColor = Theme.Border;
        _split.Panel1.BackColor = Theme.PanelBack;
        _split.Panel2.BackColor = Theme.PanelBack;
        _splitterLogical = 6;
        _split.SplitterWidth = Ui.Scale(this, _splitterLogical);
        Invalidate(true);
    }

    private void WireEvents()
    {
        _split.SizeChanged += (_, _) =>
        {
            // Задаём 50/50 только один раз. Дальше SplitContainer сам
            // сохраняет пропорцию, а ручное пересчитывание на каждом
            // SizeChanged сбрасывало положение сплиттера и давало мигание.
            if (_splitInitialized || _split.Width <= 200) return;
            _split.SplitterDistance = _split.Width / 2;
            _splitInitialized = true;
        };

        _localPanel.PanelFocused += (_, _) => SyncActivePanel(remoteActive: false);
        _remotePanel.PanelFocused += (_, _) => SyncActivePanel(remoteActive: true);

        _localPanel.NavigateRequested += LoadLocalDirectoryAsync;
        _localPanel.RefreshRequested += async (_, _) => await LoadLocalDirectoryAsync(_localPanel.CurrentPath);
        _localPanel.FileActivated += async (_, entry) => await UploadSingleAsync(entry);

        _remotePanel.NavigateRequested += LoadRemoteDirectoryAsync;
        _remotePanel.RefreshRequested += async (_, _) => await LoadRemoteDirectoryAsync(_remotePanel.CurrentPath);
        _remotePanel.FileActivated += async (_, entry) => await OpenOrEditRemoteEntryAsync(entry);

        _btnDownload.Click += async (_, _) => await DownloadSelectedAsync();
        _btnUpload.Click += async (_, _) => await UploadSelectedAsync();
        _btnMkdir.Click += async (_, _) => await CreateRemoteDirectoryAsync();
        _btnDelete.Click += async (_, _) => await DeleteSelectedRemoteAsync();
        _btnReconnect.Click += async (_, _) => await InitializeAsync();
    }

    private void SyncActivePanel(bool remoteActive)
    {
        if (_disposed) return;
        _localPanel.SetActive(!remoteActive);
        _remotePanel.SetActive(remoteActive);
    }

    protected override bool ProcessCmdKey(ref Message msg, Keys keyData)
    {
        Keys key = keyData & Keys.KeyCode;
        bool hasModifiers = (keyData & (Keys.Control | Keys.Alt)) != Keys.None;

        if (!hasModifiers && key == Keys.Tab && !_busy && !_disposed)
        {
            if (_localPanel.ContainsFocus)
            {
                _remotePanel.FocusPanel();
                return true;
            }

            if (_remotePanel.ContainsFocus)
            {
                _localPanel.FocusPanel();
                return true;
            }
        }

        return base.ProcessCmdKey(ref msg, keyData);
    }

    private async Task OpenOrEditRemoteEntryAsync(FileEntryItem remoteEntry)
    {
        if (!_sftp.IsConnected || _busy) return;

        if (remoteEntry.IsDirectory || remoteEntry.IsParentLink)
        {
            await LoadRemoteDirectoryAsync(remoteEntry.FullPath);
            return;
        }

        if (remoteEntry.Size > MaxEditableFileBytes)
        {
            var choice = MessageBox.Show(this,
                $"Файл «{remoteEntry.Name}» слишком большой для встроенного редактора (> 2 МБ).\n" +
                "Скачать его на локальный компьютер?",
                "MySsh", MessageBoxButtons.YesNo, MessageBoxIcon.Question);

            if (choice == DialogResult.Yes)
                await DownloadSingleAsync(remoteEntry);
            return;
        }

        _busy = true;
        SetControlsEnabled(false);
        SetStatus($"Открытие «{remoteEntry.Name}» в редакторе…", StatusTone.Muted);

        var readRes = await _sftp.ReadTextFileAsync(remoteEntry.FullPath, remoteEntry.Size, _cts.Token);

        _busy = false;
        SetControlsEnabled(true);

        if (_disposed) return;

        if (!readRes.Ok)
        {
            SetStatus("Ошибка чтения файла: " + (readRes.Error ?? "неизвестная ошибка"), StatusTone.Danger);
            MessageBox.Show(this, "Не удалось открыть файл:\n" + readRes.Error,
                "MySsh", MessageBoxButtons.OK, MessageBoxIcon.Error);
            return;
        }

        var tab = new TabPage($"[Редактор] {remoteEntry.Name}") { BackColor = Theme.WindowBack };

        var editorTab = new TextFileEditorTabControl(
            remoteEntry.FullPath,
            readRes.Content,
            async (text, token) =>
            {
                using var linked = CancellationTokenSource.CreateLinkedTokenSource(_cts.Token, token);
                return await _sftp.WriteTextFileAsync(remoteEntry.FullPath, text, linked.Token);
            },
            closeTabAction: _ => _closeTabAction?.Invoke(tab));

        editorTab.Dock = DockStyle.Fill;
        editorTab.StatusChanged += (_, status) => tab.ToolTipText = status;
        editorTab.FileSaved += async (_, _) =>
        {
            if (!_disposed && _sftp.IsConnected)
                await LoadRemoteDirectoryAsync(_remotePanel.CurrentPath);
        };

        tab.Controls.Add(editorTab);

        if (_openTabAction is not null)
        {
            _openTabAction(tab);
            SetStatus($"Открыт в редакторе: «{remoteEntry.Name}»", StatusTone.Normal);
        }
        else
        {
            using var fallbackForm = new Form
            {
                AutoScaleMode = AutoScaleMode.None,
                Text = $"Редактор — {remoteEntry.Name}",
                Size = new Size(Ui.Scale(this, 920), Ui.Scale(this, 620)),
                StartPosition = FormStartPosition.CenterParent,
                BackColor = Theme.WindowBack
            };
            var standalone = new TextFileEditorTabControl(
                remoteEntry.FullPath,
                readRes.Content,
                async (text, token) =>
                {
                    using var linked = CancellationTokenSource.CreateLinkedTokenSource(_cts.Token, token);
                    return await _sftp.WriteTextFileAsync(remoteEntry.FullPath, text, linked.Token);
                },
                closeTabAction: _ => fallbackForm.Close())
            {
                Dock = DockStyle.Fill
            };
            fallbackForm.Controls.Add(standalone);
            fallbackForm.ShowDialog(this);
        }
    }

    private async Task InitializeAsync()
    {
        if (_disposed || _busy) return;
        _busy = true;
        SetControlsEnabled(false);
        _btnReconnect.Visible = false;
        SetStatus($"Подключение SFTP к {_login}@{_host}:{_port}…", StatusTone.Muted);

        string startLocal = Environment.GetFolderPath(Environment.SpecialFolder.UserProfile);
        if (string.IsNullOrWhiteSpace(startLocal) || !Directory.Exists(startLocal))
            startLocal = Path.GetPathRoot(Environment.SystemDirectory) ?? "C:\\";

        await LoadLocalDirectoryAsync(startLocal);
        if (_disposed) return;

        var connectResult = await _sftp.ConnectAsync(_host, _port, _login, _password, _cts.Token);
        if (_disposed) return;

        if (!connectResult.Success)
        {
            _busy = false;
            SetControlsEnabled(true);
            _btnReconnect.Visible = true;
            SetStatus("Ошибка SFTP: " + (connectResult.ErrorMessage ?? "Не удалось подключиться."), StatusTone.Danger);
            return;
        }

        await LoadRemoteDirectoryAsync(".");
        _busy = false;
        SetControlsEnabled(true);
        _btnReconnect.Visible = false;
        SetStatus($"SFTP подключено: {_login}@{_host}:{_port}", StatusTone.Normal);
        _remotePanel.FocusPanel();
        SyncActivePanel(remoteActive: true);
    }

    private async Task LoadLocalDirectoryAsync(string path)
    {
        string target = string.IsNullOrWhiteSpace(path)
            ? Environment.GetFolderPath(Environment.SpecialFolder.UserProfile)
            : path;

        if (string.IsNullOrWhiteSpace(target))
            target = Path.GetPathRoot(Environment.SystemDirectory) ?? "C:\\";

        int version = ++_localLoadVersion;
        string? selectName = GetChildNameIfParent(_localPanel.CurrentPath, target, '\\', '/');

        LocalListResult result;
        try
        {
            // Перечисление файлов — потенциально долгая операция (большие
            // каталоги, сетевые диски), поэтому не блокируем UI-поток.
            result = await Task.Run(
                () => EnumerateLocalDirectory(target, _cts.Token),
                _cts.Token);
        }
        catch (OperationCanceledException)
        {
            return;
        }
        catch (Exception ex)
        {
            if (!_disposed)
            {
                _localErrorShown = true;
                SetStatus("Ошибка локальной ФС: " + ex.Message, StatusTone.Danger);
            }
            return;
        }

        // Пока читали папку, пользователь мог перейти в другую — результат устарел.
        if (_disposed || version != _localLoadVersion)
            return;

        if (!result.Ok)
        {
            _localErrorShown = true;
            SetStatus("Ошибка локальной ФС: " + (result.Error ?? "не удалось прочитать папку"), StatusTone.Danger);
            return;
        }

        _localPanel.SetEntries(target, result.Items, selectName);

        if (result.Skipped > 0)
        {
            _localErrorShown = true;
            SetStatus(
                $"Прочитано не всё: пропущено элементов без доступа — {result.Skipped} («{target}»).",
                StatusTone.Muted);
        }
        else if (_localErrorShown)
        {
            // Убираем залипшую ошибку после успешного перехода в другую папку.
            _localErrorShown = false;
            SetStatus($"Локальная папка: {target}", StatusTone.Muted);
        }
    }

    private static LocalListResult EnumerateLocalDirectory(string target, CancellationToken cancellationToken)
    {
        var items = new List<FileEntryItem>();
        int skipped = 0;

        try
        {
            var dir = new DirectoryInfo(target);
            if (!dir.Exists)
                return new LocalListResult(false, [], 0, "папка не найдена");

            var parent = dir.Parent;
            if (parent is not null)
            {
                items.Add(new FileEntryItem
                {
                    Name = "..",
                    FullPath = parent.FullName,
                    IsDirectory = true,
                    IsParentLink = true
                });
            }

            var options = new EnumerationOptions
            {
                // Отдельные недоступные элементы пропускаем через try/catch ниже,
                // а недоступная корневая папка должна дать видимую ошибку.
                IgnoreInaccessible = false,
                RecurseSubdirectories = false,
                ReturnSpecialDirectories = false,
                AttributesToSkip = 0
            };

            foreach (FileSystemInfo info in dir.EnumerateFileSystemInfos("*", options))
            {
                cancellationToken.ThrowIfCancellationRequested();

                try
                {
                    if (info is DirectoryInfo directory)
                    {
                        items.Add(new FileEntryItem
                        {
                            Name = directory.Name,
                            FullPath = directory.FullName,
                            IsDirectory = true,
                            IsParentLink = false,
                            LastWriteTime = directory.LastWriteTimeUtc
                        });
                    }
                    else if (info is FileInfo file)
                    {
                        items.Add(new FileEntryItem
                        {
                            Name = file.Name,
                            FullPath = file.FullName,
                            IsDirectory = false,
                            IsParentLink = false,
                            Size = file.Length,
                            LastWriteTime = file.LastWriteTimeUtc
                        });
                    }
                }
                catch (UnauthorizedAccessException) { skipped++; }
                catch (IOException) { skipped++; }
            }

            var sorted = items
                .OrderBy(x => x.IsParentLink ? 0 : (x.IsDirectory ? 1 : 2))
                .ThenBy(x => x.Name, StringComparer.OrdinalIgnoreCase)
                .ToList();

            return new LocalListResult(true, sorted, skipped, null);
        }
        catch (OperationCanceledException)
        {
            throw;
        }
        catch (UnauthorizedAccessException)
        {
            return new LocalListResult(false, [], skipped, $"нет доступа к папке «{target}»");
        }
        catch (DirectoryNotFoundException)
        {
            return new LocalListResult(false, [], skipped, "папка не найдена");
        }
        catch (IOException ex)
        {
            return new LocalListResult(false, [], skipped, ex.Message);
        }
        catch (Exception ex)
        {
            return new LocalListResult(false, [], skipped, ex.Message);
        }
    }

    private readonly record struct LocalListResult(
        bool Ok,
        List<FileEntryItem> Items,
        int Skipped,
        string? Error);

    private async Task LoadRemoteDirectoryAsync(string path)
    {
        if (!_sftp.IsConnected) return;

        string previousPath = _remotePanel.CurrentPath;
        var res = await _sftp.ListDirectoryAsync(path, _cts.Token);
        if (_disposed) return;

        if (!res.Ok)
        {
            SetStatus("Ошибка каталога сервера: " + (res.Error ?? "неизвестная ошибка"), StatusTone.Danger);
            return;
        }

        string? selectName = GetChildNameIfParent(previousPath, res.Path, '/');
        _remotePanel.SetEntries(res.Path, res.Items, selectName);
    }

    private static string? GetChildNameIfParent(
        string? previousPath,
        string newPath,
        params char[] separators)
    {
        if (string.IsNullOrWhiteSpace(previousPath) || string.IsNullOrWhiteSpace(newPath))
            return null;

        string prevTrimmed = previousPath.TrimEnd(separators);
        string newTrimmed = newPath.TrimEnd(separators);

        if (string.IsNullOrEmpty(prevTrimmed) ||
            string.Equals(prevTrimmed, newTrimmed, StringComparison.OrdinalIgnoreCase))
            return null;

        int lastSep = prevTrimmed.LastIndexOfAny(separators);
        string parentOfPrev = lastSep <= 0
            ? (prevTrimmed.StartsWith('/') ? "/" : prevTrimmed[..(lastSep + 1)])
            : prevTrimmed[..lastSep];

        string normalizedParent = parentOfPrev.TrimEnd(separators);
        string normalizedNew = newTrimmed.TrimEnd(separators);

        if (string.IsNullOrEmpty(normalizedParent) && newPath == "/")
            return prevTrimmed.TrimStart(separators);

        if (string.Equals(normalizedParent, normalizedNew, StringComparison.OrdinalIgnoreCase))
            return lastSep < 0 ? prevTrimmed : prevTrimmed[(lastSep + 1)..];

        return null;
    }

    private async Task DownloadSelectedAsync()
    {
        var selected = _remotePanel.SelectedEntries.Where(x => !x.IsDirectory).ToList();
        if (selected.Count == 0)
        {
            MessageBox.Show(this, "Выберите файл на удалённой панели справа для скачивания.",
                "MySsh", MessageBoxButtons.OK, MessageBoxIcon.Information);
            return;
        }

        foreach (var entry in selected)
            await DownloadSingleAsync(entry);
    }

    private async Task DownloadSingleAsync(FileEntryItem remoteEntry)
    {
        if (remoteEntry.IsDirectory || !_sftp.IsConnected || _busy) return;
        if (string.IsNullOrWhiteSpace(_localPanel.CurrentPath)) return;

        string localTarget = Path.Combine(_localPanel.CurrentPath, remoteEntry.Name);
        await RunTransferAsync($"Скачивание «{remoteEntry.Name}»…", async prog =>
            await _sftp.DownloadFileAsync(remoteEntry.FullPath, localTarget, remoteEntry.Size, prog, _cts.Token));

        await LoadLocalDirectoryAsync(_localPanel.CurrentPath);
    }

    private async Task UploadSelectedAsync()
    {
        var selected = _localPanel.SelectedEntries.Where(x => !x.IsDirectory).ToList();
        if (selected.Count == 0)
        {
            MessageBox.Show(this, "Выберите файл на локальной панели слева для загрузки.",
                "MySsh", MessageBoxButtons.OK, MessageBoxIcon.Information);
            return;
        }

        foreach (var entry in selected)
            await UploadSingleAsync(entry);
    }

    private async Task UploadSingleAsync(FileEntryItem localEntry)
    {
        if (localEntry.IsDirectory || !_sftp.IsConnected || _busy) return;
        if (string.IsNullOrWhiteSpace(_remotePanel.CurrentPath)) return;

        string remoteTarget = SftpService.CombineRemotePath(_remotePanel.CurrentPath, localEntry.Name);
        await RunTransferAsync($"Загрузка «{localEntry.Name}»…", async prog =>
            await _sftp.UploadFileAsync(localEntry.FullPath, remoteTarget, prog, _cts.Token));

        await LoadRemoteDirectoryAsync(_remotePanel.CurrentPath);
    }

    private async Task RunTransferAsync(string label, Func<IProgress<double>, Task<SftpOperationResult>> action)
    {
        _busy = true;
        SetControlsEnabled(false);
        _progress.Value = 0;
        _progress.Visible = true;
        SetStatus(label, StatusTone.Muted);

        var progress = new Progress<double>(pct =>
        {
            if (!_disposed && !IsDisposed)
                _progress.Value = Math.Clamp((int)Math.Round(pct), 0, 100);
        });

        var result = await action(progress);

        _progress.Visible = false;
        _busy = false;
        SetControlsEnabled(true);

        if (result.Success)
            SetStatus("Передача завершена.", StatusTone.Normal);
        else
            SetStatus("Ошибка передачи: " + (result.ErrorMessage ?? "неизвестная ошибка"), StatusTone.Danger);
    }

    private async Task CreateRemoteDirectoryAsync()
    {
        if (!_sftp.IsConnected || _busy) return;

        string? name = PromptText("Новая папка на сервере", "Имя папки:", "new_folder");
        if (string.IsNullOrWhiteSpace(name)) return;

        string targetPath = SftpService.CombineRemotePath(_remotePanel.CurrentPath, name.Trim());
        var res = await _sftp.CreateDirectoryAsync(targetPath);
        if (res.Success)
        {
            await LoadRemoteDirectoryAsync(_remotePanel.CurrentPath);
            SetStatus($"Создана папка «{name.Trim()}».", StatusTone.Normal);
        }
        else
        {
            SetStatus("Не удалось создать папку: " + res.ErrorMessage, StatusTone.Danger);
        }
    }

    private async Task DeleteSelectedRemoteAsync()
    {
        if (!_sftp.IsConnected || _busy) return;
        var selected = _remotePanel.SelectedEntries;
        if (selected.Count == 0)
        {
            MessageBox.Show(this, "Выберите элемент на удалённой панели для удаления.",
                "MySsh", MessageBoxButtons.OK, MessageBoxIcon.Information);
            return;
        }

        string desc = selected.Count == 1
            ? $"Удалить «{selected[0].Name}» на сервере?"
            : $"Удалить выбранные элементы ({selected.Count}) на сервере?";

        if (MessageBox.Show(this, desc, "Подтверждение", MessageBoxButtons.YesNo, MessageBoxIcon.Warning) != DialogResult.Yes)
            return;

        foreach (var item in selected)
        {
            var res = item.IsDirectory
                ? await _sftp.DeleteEmptyDirectoryAsync(item.FullPath)
                : await _sftp.DeleteFileAsync(item.FullPath);

            if (!res.Success)
            {
                SetStatus($"Ошибка удаления «{item.Name}»: {res.ErrorMessage}", StatusTone.Danger);
                break;
            }
        }

        await LoadRemoteDirectoryAsync(_remotePanel.CurrentPath);
    }

    private string? PromptText(string title, string prompt, string defaultValue)
    {
        using var dlg = new Form
        {
            AutoScaleMode = AutoScaleMode.None,
            Text = title,
            FormBorderStyle = FormBorderStyle.FixedDialog,
            StartPosition = FormStartPosition.CenterParent,
            MaximizeBox = false,
            MinimizeBox = false,
            ClientSize = new Size(Ui.Scale(this, 360), Ui.Scale(this, 145)),
            BackColor = Theme.WindowBack,
            ForeColor = Theme.TextPrimary,
            Font = new Font("Segoe UI", 10f)
        };

        var lbl = new Label
        {
            Text = prompt,
            Location = new Point(Ui.Scale(this, 14), Ui.Scale(this, 14)),
            AutoSize = true,
            ForeColor = Theme.TextMuted
        };
        var tb = new TextBox
        {
            Text = defaultValue,
            Location = new Point(Ui.Scale(this, 14), Ui.Scale(this, 42)),
            Width = Ui.Scale(this, 332),
            BackColor = Theme.InputBack,
            ForeColor = Theme.TextPrimary,
            BorderStyle = BorderStyle.FixedSingle
        };
        var ok = new FlatButton
        {
            Text = "ОК",
            Variant = ButtonVariant.Primary,
            DialogResult = DialogResult.OK,
            Location = new Point(Ui.Scale(this, 166), Ui.Scale(this, 90)),
            Width = Ui.Scale(this, 86),
            Height = Ui.Scale(this, 34)
        };
        var cancel = new FlatButton
        {
            Text = "Отмена",
            Variant = ButtonVariant.Secondary,
            DialogResult = DialogResult.Cancel,
            Location = new Point(Ui.Scale(this, 260), Ui.Scale(this, 90)),
            Width = Ui.Scale(this, 86),
            Height = Ui.Scale(this, 34)
        };

        dlg.Controls.AddRange([lbl, tb, ok, cancel]);
        dlg.AcceptButton = ok;
        dlg.CancelButton = cancel;

        return dlg.ShowDialog() == DialogResult.OK ? tb.Text : null;
    }

    private void SetControlsEnabled(bool enabled)
    {
        _btnDownload.Enabled = enabled;
        _btnUpload.Enabled = enabled;
        _btnMkdir.Enabled = enabled;
        _btnDelete.Enabled = enabled;
        _localPanel.Enabled = enabled;
        _remotePanel.Enabled = enabled;
    }

    private void SetStatus(string text, StatusTone tone)
    {
        if (_disposed || IsDisposed) return;
        if (InvokeRequired)
        {
            BeginInvoke(() => SetStatus(text, tone));
            return;
        }

        _statusTone = tone;
        _lblStatus.Text = text;
        _lblStatus.ForeColor = Theme.StatusColor(tone);
        StatusChanged?.Invoke(this, text);
    }

    protected override void Dispose(bool disposing)
    {
        if (disposing && !_disposed)
        {
            _disposed = true;
            try { _cts.Cancel(); } catch { /* ignore */ }
            _cts.Dispose();
            _sftp.Dispose();
        }
        base.Dispose(disposing);
    }
}