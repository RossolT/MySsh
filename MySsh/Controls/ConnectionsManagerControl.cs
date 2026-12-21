using System.IO.Ports;
using System.Text;
using System.Text.Json;
using System.Text.Json.Serialization;
using MySsh.Forms;
using MySsh.Services;
using MySsh.Storage;

namespace MySsh.Controls;

/// <summary>Содержимое вкладки №0: карточка с таблицей сохранённых подключений.</summary>
public sealed class ConnectionsManagerControl : UserControl, IThemeAware
{
    private static readonly JsonSerializerOptions ExportJsonOptions = new()
    {
        WriteIndented = true,
        Converters = { new JsonStringEnumConverter() }
    };

    private static readonly JsonSerializerOptions ImportJsonOptions = new()
    {
        Converters = { new JsonStringEnumConverter() }
    };

    private readonly MainForm _mainForm;
    private readonly ProfileStore _store = new();
    private List<ConnectionProfile> _profiles = [];

    private readonly RoundedPanel _card = new();
    private readonly ConnectionsGrid _grid = new();
    private readonly Panel _statusPanel = new();
    private readonly Label _status = new();

    public ConnectionsManagerControl(MainForm mainForm)
    {
        _mainForm = mainForm;
        AutoScaleMode = AutoScaleMode.None;
        Dock = DockStyle.Fill;
        BackColor = Theme.WindowBack;
        ForeColor = Theme.TextPrimary;
        Font = new Font("Segoe UI", 10f);
        Padding = new Padding(0);

        // --- Карточка с таблицей ---
        _card.Dock = DockStyle.Fill;
        _card.CornerRadius = 14;
        _card.BackColor = Theme.CardBack;
        _card.BorderColor = Theme.CardBorder;
        _card.Padding = new Padding(Ui.Scale(this, 1));

        _grid.Dock = DockStyle.Fill;
        _grid.ProfileActivated += (_, profile) =>
        {
            _grid.SelectProfileById(profile.Id);
            ConnectSelected();
        };
        _grid.MenuRequested += (_, profile) => ShowRowMenu(profile);

        _status.Dock = DockStyle.Fill;
        _status.ForeColor = Theme.TextMuted;
        _status.Font = new Font("Segoe UI", 9.5f, FontStyle.Regular);
        _status.TextAlign = ContentAlignment.MiddleLeft;
        _status.Padding = new Padding(Ui.Scale(this, 14), 0, Ui.Scale(this, 12), 0);
        _status.AutoEllipsis = true;

        _statusPanel.Dock = DockStyle.Bottom;
        _statusPanel.Height = Ui.Scale(this, 34);
        _statusPanel.BackColor = Theme.CardBack;
        _statusPanel.Controls.Add(_status);

        // В WinForms Dock.Fill добавляется в Controls первым, Dock.Bottom — после него.
        _card.Controls.Add(_grid);
        _card.Controls.Add(_statusPanel);
        Controls.Add(_card);

        _profiles = _store.Load();
        RefreshList();
    }

    private void ApplyDpiLayout()
    {
        _card.Padding = new Padding(Ui.Scale(this, 1));
        _statusPanel.Height = Ui.Scale(this, 34);
        _status.Padding = new Padding(Ui.Scale(this, 14), 0, Ui.Scale(this, 12), 0);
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

    public void ApplyTheme()
    {
        BackColor = Theme.WindowBack;
        ForeColor = Theme.TextPrimary;
        _card.BackColor = Theme.CardBack;
        _card.BorderColor = Theme.CardBorder;
        _statusPanel.BackColor = Theme.CardBack;
        _status.ForeColor = Theme.TextMuted;
        _grid.ApplyTheme();
        Invalidate(true);
    }

    private ConnectionProfile? Selected => _grid.SelectedProfile;

    private void RefreshList(Guid? selectId = null)
    {
        Guid? keepId = selectId ?? Selected?.Id;
        _grid.SetProfiles(_profiles, keepId);

        int sshCount = _profiles.Count(p => p.Kind == ConnectionKind.Ssh);
        int sftpCount = _profiles.Count(p => p.Kind == ConnectionKind.Sftp);
        int serialCount = _profiles.Count(p => p.Kind == ConnectionKind.Serial);

        if (_profiles.Count == 0)
        {
            _status.Text = "Нет сохранённых подключений. Нажмите «Новое подключение» в боковой панели.";
        }
        else
        {
            string text = $"Всего подключений: {_profiles.Count}  ·  SSH: {sshCount}  ·  SFTP: {sftpCount}";
            if (serialCount > 0)
                text += $"  ·  COM: {serialCount}";
            _status.Text = text;
        }
    }

    private void ShowRowMenu(ConnectionProfile profile)
    {
        _grid.SelectProfileById(profile.Id);

        var menu = Ui.CreateMenu(this);
        menu.Items.Add(Ui.CreateMenuItem(this, "Подключиться", ConnectSelected));
        if (profile.Kind != ConnectionKind.Serial)
            menu.Items.Add(Ui.CreateMenuItem(this, "Открыть SFTP", OpenSftpSelected));
        menu.Items.Add(Ui.CreateMenuItem(this, "Изменить профиль…", EditProfile));
        menu.Items.Add(new ToolStripSeparator());
        menu.Items.Add(Ui.CreateMenuItem(this, "Удалить", RemoveProfile, danger: true));
        menu.Closed += (_, _) =>
        {
            if (!IsDisposed && IsHandleCreated)
                BeginInvoke(menu.Dispose);
            else
                menu.Dispose();
        };
        menu.Show(Cursor.Position);
    }

    public async Task ExportProfilesAsync()
    {
        if (_profiles.Count == 0)
        {
            MessageBox.Show(this, "Нет подключений для экспорта.", "MySsh",
                MessageBoxButtons.OK, MessageBoxIcon.Information);
            return;
        }

        bool verified = await WindowsHelloPrompt.VerifyIfEnabledAsync(
            this,
            "Подтвердите личность для экспорта подключений MySsh");

        if (!verified)
        {
            MessageBox.Show(this,
                "Подтверждение не пройдено. Экспорт отменён.",
                "MySsh", MessageBoxButtons.OK, MessageBoxIcon.Warning);
            return;
        }

        ExportProfiles();
    }

    private void ExportProfiles()
    {
        try
        {
            using var dlg = new SaveFileDialog
            {
                Title = "Экспорт подключений",
                Filter = "JSON файлы (*.json)|*.json|Все файлы (*.*)|*.*",
                DefaultExt = "json",
                FileName = $"myssh-connections-{DateTime.Now:yyyy-MM-dd}.json",
                AddExtension = true,
                OverwritePrompt = true
            };

            if (dlg.ShowDialog(this) != DialogResult.OK)
                return;

            string json = JsonSerializer.Serialize(_profiles, ExportJsonOptions);
            File.WriteAllText(dlg.FileName, json, new UTF8Encoding(encoderShouldEmitUTF8Identifier: false));
            _status.Text = $"Экспортировано подключений: {_profiles.Count} → {Path.GetFileName(dlg.FileName)}";
        }
        catch (Exception ex)
        {
            MessageBox.Show(this, "Не удалось экспортировать подключения:\n" + ex.Message,
                "MySsh", MessageBoxButtons.OK, MessageBoxIcon.Error);
        }
    }

    public void ImportProfiles()
    {
        using var dlg = new OpenFileDialog
        {
            Title = "Импорт подключений",
            Filter = "JSON файлы (*.json)|*.json|Все файлы (*.*)|*.*",
            CheckFileExists = true
        };

        if (dlg.ShowDialog(this) != DialogResult.OK)
            return;

        try
        {
            string json = File.ReadAllText(dlg.FileName, Encoding.UTF8);
            var imported = JsonSerializer.Deserialize<List<ConnectionProfile>>(json, ImportJsonOptions);
            if (imported is null || imported.Count == 0)
            {
                MessageBox.Show(this, "В файле не найдено подключений для импорта.", "MySsh",
                    MessageBoxButtons.OK, MessageBoxIcon.Information);
                return;
            }

            var existingIds = _profiles.Select(p => p.Id).ToHashSet();
            int addedCount = 0;

            foreach (var raw in imported)
            {
                if (raw.Kind == ConnectionKind.Serial)
                {
                    if (string.IsNullOrWhiteSpace(raw.Name) || string.IsNullOrWhiteSpace(raw.PortName))
                        continue;
                    raw.BaudRate = raw.BaudRate > 0 ? raw.BaudRate : 115200;
                    raw.DataBits = Math.Clamp(raw.DataBits, 5, 8);
                    if (!Enum.IsDefined(raw.Parity))
                        raw.Parity = Parity.None;
                    if (raw.StopBits is not (StopBits.One or StopBits.OnePointFive or StopBits.Two))
                        raw.StopBits = StopBits.One;
                    if (!Enum.IsDefined(raw.Handshake))
                        raw.Handshake = Handshake.None;
                }
                else if (string.IsNullOrWhiteSpace(raw.Name) || string.IsNullOrWhiteSpace(raw.Host))
                {
                    continue;
                }

                var profile = raw;
                if (profile.Id == Guid.Empty || existingIds.Contains(profile.Id))
                    profile.Id = Guid.NewGuid();

                existingIds.Add(profile.Id);
                _profiles.Add(profile);
                addedCount++;
            }

            if (addedCount == 0)
            {
                MessageBox.Show(this, "Не удалось найти корректные записи подключений (нужны название и хост или COM-порт).",
                    "MySsh", MessageBoxButtons.OK, MessageBoxIcon.Warning);
                return;
            }

            Persist();
            _status.Text = $"Импортировано подключений: {addedCount}";
        }
        catch (Exception ex)
        {
            MessageBox.Show(this, "Не удалось импортировать подключения:\n" + ex.Message,
                "MySsh", MessageBoxButtons.OK, MessageBoxIcon.Error);
        }
    }

    public void AddProfile()
    {
        using var dlg = new ConnectionEditDialog();
        if (dlg.ShowDialog(this) != DialogResult.OK)
            return;

        if (!dlg.Profile.IsValid())
        {
            bool serial = dlg.Profile.Kind == ConnectionKind.Serial;
            MessageBox.Show(this, serial ? "Укажите название и COM-порт." : "Укажите название и хост.", "MySsh",
                MessageBoxButtons.OK, MessageBoxIcon.Warning);
            return;
        }

        _profiles.Add(dlg.Profile);
        Persist(dlg.Profile.Id);
    }

    public void EditProfile()
    {
        var selected = Selected;
        if (selected is null)
        {
            NotifySelect();
            return;
        }

        using var dlg = new ConnectionEditDialog(selected);
        if (dlg.ShowDialog(this) != DialogResult.OK)
            return;

        int index = _profiles.FindIndex(p => p.Id == selected.Id);
        if (index >= 0)
            _profiles[index] = dlg.Profile;

        Persist(dlg.Profile.Id);
    }

    public void RemoveProfile()
    {
        var selected = Selected;
        if (selected is null)
        {
            NotifySelect();
            return;
        }

        var answer = MessageBox.Show(this,
            $"Удалить подключение «{selected.Name}»?", "MySsh",
            MessageBoxButtons.YesNo, MessageBoxIcon.Question);

        if (answer != DialogResult.Yes)
            return;

        int removedIndex = _profiles.FindIndex(p => p.Id == selected.Id);
        _profiles.RemoveAll(p => p.Id == selected.Id);

        Guid? nextSelection = null;
        if (_profiles.Count > 0)
            nextSelection = _profiles[Math.Clamp(removedIndex, 0, _profiles.Count - 1)].Id;

        Persist(nextSelection);
    }

    public void MoveSelected(int delta)
    {
        var selected = Selected;
        if (selected is null || delta == 0)
        {
            NotifySelect();
            return;
        }

        int index = _profiles.FindIndex(p => p.Id == selected.Id);
        int neighborIndex = index + delta;
        if (index < 0 || neighborIndex < 0 || neighborIndex >= _profiles.Count)
            return;

        (_profiles[index], _profiles[neighborIndex]) = (_profiles[neighborIndex], _profiles[index]);
        Persist(selected.Id);
    }

    private string? ResolvePassword(ConnectionProfile profile)
    {
        string password = SecretProtector.Unprotect(profile.ProtectedPassword);

        if (string.IsNullOrEmpty(password))
        {
            using var prompt = new PasswordPromptDialog(profile.Name);
            if (prompt.ShowDialog(this) != DialogResult.OK)
                return null;
            password = prompt.Password;
        }

        return password;
    }

    public void ConnectSelected()
    {
        var selected = Selected;
        if (selected is null)
        {
            NotifySelect();
            return;
        }

        if (selected.Kind == ConnectionKind.Serial)
        {
            OpenSerialTab(selected);
            return;
        }

        string? password = ResolvePassword(selected);
        if (password is null)
            return;

        if (selected.Kind == ConnectionKind.Ssh)
            OpenSshTab(selected, password);
        else
            OpenSftpTab(selected, password);
    }

    public void OpenSftpSelected()
    {
        var selected = Selected;
        if (selected is null)
        {
            NotifySelect();
            return;
        }

        if (selected.Kind == ConnectionKind.Serial)
        {
            MessageBox.Show(this, "Для COM-подключения SFTP недоступен.", "MySsh",
                MessageBoxButtons.OK, MessageBoxIcon.Information);
            return;
        }

        string? password = ResolvePassword(selected);
        if (password is null)
            return;

        OpenSftpTab(selected, password);
    }

    private void OpenSshTab(ConnectionProfile profile, string password)
    {
        var tab = new TabPage(profile.Name) { BackColor = Theme.WindowBack };

        var session = new SshSessionTabControl(profile.Host, profile.Port, profile.Login, password);
        session.Dock = DockStyle.Fill;

        session.StatusChanged += (_, status) =>
        {
            tab.ToolTipText = status;
        };

        tab.Controls.Add(session);
        _mainForm.AddSessionTab(tab);
    }

    private void OpenSerialTab(ConnectionProfile profile)
    {
        var tab = new TabPage($"[COM] {profile.Name}") { BackColor = Theme.WindowBack };

        var settings = new SerialSettings(
            profile.PortName,
            profile.BaudRate,
            profile.DataBits,
            profile.Parity,
            profile.StopBits,
            profile.Handshake);

        var session = new SerialSessionTabControl(settings);
        session.Dock = DockStyle.Fill;

        session.StatusChanged += (_, status) =>
        {
            tab.ToolTipText = status;
        };

        tab.Controls.Add(session);
        _mainForm.AddSessionTab(tab);
    }

    private void OpenSftpTab(ConnectionProfile profile, string password)
    {
        var tab = new TabPage($"[SFTP] {profile.Name}") { BackColor = Theme.WindowBack };

        var session = new SftpSessionTabControl(
            profile.Host,
            profile.Port,
            profile.Login,
            password,
            openTabAction: _mainForm.AddSessionTab,
            closeTabAction: _mainForm.CloseTabPage);
        session.Dock = DockStyle.Fill;

        session.StatusChanged += (_, status) =>
        {
            tab.ToolTipText = status;
        };

        tab.Controls.Add(session);
        _mainForm.AddSessionTab(tab);
    }

    private void Persist(Guid? selectId = null)
    {
        try
        {
            _store.Save(_profiles);
            RefreshList(selectId);
        }
        catch (IOException ex)
        {
            MessageBox.Show(this, "Не удалось сохранить подключения:\n" + ex.Message,
                "MySsh", MessageBoxButtons.OK, MessageBoxIcon.Error);
        }
    }

    private void NotifySelect() =>
        MessageBox.Show(this, "Сначала выберите подключение в списке.", "MySsh",
            MessageBoxButtons.OK, MessageBoxIcon.Information);
}
