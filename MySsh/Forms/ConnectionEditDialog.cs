using MySsh.Controls;
using MySsh.Storage;

namespace MySsh.Forms;

/// <summary>Диалог создания/редактирования профиля.</summary>
public sealed class ConnectionEditDialog : Form
{
    private readonly TextBox _name = new();
    private readonly TextBox _host = new();
    private readonly NumericUpDown _port = new();
    private readonly TextBox _login = new();
    private readonly TextBox _password = new();
    private readonly CheckBox _showPassword = new();
    private readonly RadioButton _kindSsh = new() { Text = "SSH (терминал)", AutoSize = true };
    private readonly RadioButton _kindSftp = new() { Text = "SFTP (файлы)", AutoSize = true };

    public ConnectionProfile Profile { get; }

    public ConnectionEditDialog(ConnectionProfile? existing = null)
    {
        Profile = existing?.Clone() ?? new ConnectionProfile();

        AutoScaleMode = AutoScaleMode.Font;
        Text = existing is null ? "Новое подключение" : "Изменение подключения";
        FormBorderStyle = FormBorderStyle.FixedDialog;
        StartPosition = FormStartPosition.CenterParent;
        MaximizeBox = false;
        MinimizeBox = false;
        BackColor = Theme.WindowBack;
        ForeColor = Theme.TextPrimary;
        Font = new Font("Segoe UI", 10f);

        const int padX = 16;
        const int fieldWidth = 408;
        int y = 14;

        AddLabel("Название подключения", padX, ref y);
        StyleInput(_name);
        _name.Text = Profile.Name;
        Place(_name, padX, fieldWidth, ref y);

        AddLabel("Хост", padX, ref y);
        StyleInput(_host);
        _host.Text = Profile.Host;
        Place(_host, padX, fieldWidth, ref y);

        AddLabel("Порт", padX, ref y);
        _port.Minimum = 1;
        _port.Maximum = 65535;
        _port.Value = Profile.Port <= 0 ? 22 : Profile.Port;
        _port.BackColor = Theme.InputBack;
        _port.ForeColor = Theme.TextPrimary;
        _port.BorderStyle = BorderStyle.FixedSingle;
        Place(_port, padX, fieldWidth, ref y);

        AddLabel("Логин", padX, ref y);
        StyleInput(_login);
        _login.Text = Profile.Login;
        Place(_login, padX, fieldWidth, ref y);

        AddLabel("Пароль", padX, ref y);
        StyleInput(_password);
        _password.UseSystemPasswordChar = true;
        _password.Text = SecretProtector.Unprotect(Profile.ProtectedPassword);
        Place(_password, padX, fieldWidth, ref y);

        _showPassword.Text = "Показать пароль";
        _showPassword.ForeColor = Theme.TextMuted;
        _showPassword.AutoSize = true;
        _showPassword.Location = new Point(padX, y);
        _showPassword.CheckedChanged += (_, _) =>
            _password.UseSystemPasswordChar = !_showPassword.Checked;
        Controls.Add(_showPassword);
        y += _showPassword.GetPreferredSize(Size.Empty).Height + 10;

        _kindSsh.ForeColor = Theme.TextPrimary;
        _kindSftp.ForeColor = Theme.TextPrimary;
        _kindSsh.Margin = new Padding(0, 0, 20, 0);
        _kindSftp.Margin = new Padding(0);
        _kindSsh.Checked = Profile.Kind != ConnectionKind.Sftp;
        _kindSftp.Checked = Profile.Kind == ConnectionKind.Sftp;

        int radioTop = Math.Max(22, _showPassword.Font.Height + 10);
        int radioHeight = Math.Max(
            _kindSsh.GetPreferredSize(Size.Empty).Height,
            _kindSftp.GetPreferredSize(Size.Empty).Height);
        int groupHeight = radioTop + radioHeight + 14;

        var kindGroup = new GroupBox
        {
            Text = "Тип подключения",
            ForeColor = Theme.TextMuted,
            Location = new Point(padX, y),
            Size = new Size(fieldWidth, groupHeight)
        };

        var kindFlow = new FlowLayoutPanel
        {
            Location = new Point(14, radioTop),
            Size = new Size(fieldWidth - 28, radioHeight + 4),
            FlowDirection = FlowDirection.LeftToRight,
            WrapContents = false,
            BackColor = Color.Transparent
        };
        kindFlow.Controls.Add(_kindSsh);
        kindFlow.Controls.Add(_kindSftp);

        kindGroup.Controls.Add(kindFlow);
        Controls.Add(kindGroup);
        y += groupHeight + 14;

        const int btnWidth = 132;
        const int cancelWidth = 104;
        const int btnGap = 8;
        int btnHeight = Math.Max(32, Font.Height + 12);
        int rightEdge = padX + fieldWidth;

        var cancel = new FlatButton
        {
            Text = "Отмена",
            Variant = ButtonVariant.Secondary,
            DialogResult = DialogResult.Cancel,
            Location = new Point(rightEdge - cancelWidth, y),
            Width = cancelWidth,
            Height = btnHeight
        };

        var ok = new FlatButton
        {
            Text = "Сохранить",
            Glyph = Ui.GlyphSave,
            Variant = ButtonVariant.Primary,
            BoldText = true,
            DialogResult = DialogResult.OK,
            Location = new Point(cancel.Left - btnGap - btnWidth, y),
            Width = btnWidth,
            Height = btnHeight
        };
        ok.Click += OnSaveClick;

        Controls.Add(ok);
        Controls.Add(cancel);
        AcceptButton = ok;
        CancelButton = cancel;

        ClientSize = new Size(padX * 2 + fieldWidth, y + btnHeight + 16);
    }

    private void OnSaveClick(object? sender, EventArgs e)
    {
        string name = _name.Text.Trim();
        string host = _host.Text.Trim();
        string login = _login.Text.Trim();

        if (string.IsNullOrWhiteSpace(name))
        {
            MessageBox.Show(this, "Укажите название подключения.", "MySsh",
                MessageBoxButtons.OK, MessageBoxIcon.Warning);
            DialogResult = DialogResult.None;
            _name.Focus();
            return;
        }

        if (string.IsNullOrWhiteSpace(host))
        {
            MessageBox.Show(this, "Укажите адрес хоста.", "MySsh",
                MessageBoxButtons.OK, MessageBoxIcon.Warning);
            DialogResult = DialogResult.None;
            _host.Focus();
            return;
        }

        if (string.IsNullOrWhiteSpace(login))
        {
            MessageBox.Show(this, "Укажите логин.", "MySsh",
                MessageBoxButtons.OK, MessageBoxIcon.Warning);
            DialogResult = DialogResult.None;
            _login.Focus();
            return;
        }

        Profile.Name = name;
        Profile.Host = host;
        Profile.Port = (int)_port.Value;
        Profile.Login = login;
        Profile.Kind = _kindSftp.Checked ? ConnectionKind.Sftp : ConnectionKind.Ssh;
        Profile.ProtectedPassword = SecretProtector.Protect(_password.Text);
    }

    private void AddLabel(string text, int x, ref int y)
    {
        var label = new Label
        {
            Text = text,
            ForeColor = Theme.TextMuted,
            Location = new Point(x, y),
            AutoSize = true
        };
        Controls.Add(label);
        y += label.PreferredHeight + 4;
    }

    private void Place(Control c, int x, int width, ref int y)
    {
        c.Location = new Point(x, y);
        c.Width = width;
        Controls.Add(c);
        y += c.Height + 10;
    }

    private static void StyleInput(TextBox t)
    {
        t.BackColor = Theme.InputBack;
        t.ForeColor = Theme.TextPrimary;
        t.BorderStyle = BorderStyle.FixedSingle;
    }
}