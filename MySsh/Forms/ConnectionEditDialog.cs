using System.IO.Ports;
using MySsh.Controls;
using MySsh.Storage;

namespace MySsh.Forms;

/// <summary>Диалог создания/редактирования профиля (SSH, SFTP или COM-порт).</summary>
public sealed class ConnectionEditDialog : Form
{
    private static readonly string[] BaudRates =
    [
        "300", "600", "1200", "2400", "4800", "9600", "14400", "19200",
        "38400", "57600", "115200", "230400", "460800", "921600"
    ];

    private readonly Label _lblName = MakeLabel();
    private readonly TextBox _name = new();
    private readonly Label _lblHost = MakeLabel();
    private readonly TextBox _host = new();
    private readonly Label _lblPort = MakeLabel();
    private readonly NumericUpDown _port = new();
    private readonly Label _lblLogin = MakeLabel();
    private readonly TextBox _login = new();
    private readonly Label _lblPassword = MakeLabel();
    private readonly TextBox _password = new();
    private readonly CheckBox _showPassword = new();

    private readonly Label _lblSerialPort = MakeLabel();
    private readonly ComboBox _serialPort = new();
    private readonly Label _lblSerialBaud = MakeLabel();
    private readonly ComboBox _serialBaud = new();
    private readonly Label _lblSerialDataBits = MakeLabel();
    private readonly NumericUpDown _serialDataBits = new();
    private readonly Label _lblSerialParity = MakeLabel();
    private readonly ComboBox _serialParity = new();
    private readonly Label _lblSerialStopBits = MakeLabel();
    private readonly ComboBox _serialStopBits = new();
    private readonly Label _lblSerialHandshake = MakeLabel();
    private readonly ComboBox _serialHandshake = new();

    private readonly RadioButton _kindSsh = new() { Text = "SSH (терминал)", AutoSize = true };
    private readonly RadioButton _kindSftp = new() { Text = "SFTP (файлы)", AutoSize = true };
    private readonly RadioButton _kindSerial = new() { Text = "COM-порт (Serial)", AutoSize = true };
    private readonly GroupBox _kindGroup = new();
    private readonly FlowLayoutPanel _kindFlow = new();
    private readonly FlatButton _cancel;
    private readonly FlatButton _ok;

    public ConnectionProfile Profile { get; }

    public ConnectionEditDialog(ConnectionProfile? existing = null)
    {
        Profile = existing?.Clone() ?? new ConnectionProfile();

        AutoScaleMode = AutoScaleMode.None;
        Text = existing is null ? "Новое подключение" : "Изменение подключения";
        FormBorderStyle = FormBorderStyle.FixedDialog;
        StartPosition = FormStartPosition.CenterParent;
        MaximizeBox = false;
        MinimizeBox = false;
        BackColor = Theme.WindowBack;
        ForeColor = Theme.TextPrimary;
        Font = new Font("Segoe UI", 10f);

        int S(int logical) => Ui.Scale(this, logical);

        _lblName.Text = "Название подключения";
        StyleInput(_name);
        _name.Text = Profile.Name;

        _lblHost.Text = "Хост";
        StyleInput(_host);
        _host.Text = Profile.Host;

        _lblPort.Text = "Порт";
        _port.Minimum = 1;
        _port.Maximum = 65535;
        _port.Value = Profile.Port <= 0 ? 22 : Profile.Port;
        StyleNumeric(_port);

        _lblLogin.Text = "Логин";
        StyleInput(_login);
        _login.Text = Profile.Login;

        _lblPassword.Text = "Пароль";
        StyleInput(_password);
        _password.UseSystemPasswordChar = true;
        _password.Text = SecretProtector.Unprotect(Profile.ProtectedPassword);

        _showPassword.Text = "Показать пароль";
        _showPassword.ForeColor = Theme.TextMuted;
        _showPassword.AutoSize = true;
        _showPassword.CheckedChanged += (_, _) =>
            _password.UseSystemPasswordChar = !_showPassword.Checked;

        ConfigureSerialControls();

        _kindSsh.ForeColor = Theme.TextPrimary;
        _kindSftp.ForeColor = Theme.TextPrimary;
        _kindSerial.ForeColor = Theme.TextPrimary;
        _kindSsh.Margin = new Padding(0, 0, S(12), 0);
        _kindSftp.Margin = new Padding(0, 0, S(12), 0);
        _kindSerial.Margin = new Padding(0);

        _kindSsh.Checked = Profile.Kind == ConnectionKind.Ssh;
        _kindSftp.Checked = Profile.Kind == ConnectionKind.Sftp;
        _kindSerial.Checked = Profile.Kind == ConnectionKind.Serial;
        if (!_kindSsh.Checked && !_kindSftp.Checked && !_kindSerial.Checked)
            _kindSsh.Checked = true;

        _kindSsh.CheckedChanged += (_, _) => { if (_kindSsh.Checked) ApplyKindLayout(); };
        _kindSftp.CheckedChanged += (_, _) => { if (_kindSftp.Checked) ApplyKindLayout(); };
        _kindSerial.CheckedChanged += (_, _) => { if (_kindSerial.Checked) ApplyKindLayout(); };

        _kindGroup.Text = "Тип подключения";
        _kindGroup.ForeColor = Theme.TextMuted;

        _kindFlow.FlowDirection = FlowDirection.LeftToRight;
        _kindFlow.WrapContents = false;
        _kindFlow.BackColor = Color.Transparent;
        _kindFlow.Controls.Add(_kindSsh);
        _kindFlow.Controls.Add(_kindSftp);
        _kindFlow.Controls.Add(_kindSerial);
        _kindGroup.Controls.Add(_kindFlow);

        int btnWidth = S(132);
        int cancelWidth = S(104);
        int btnHeight = Math.Max(S(32), Font.Height + S(12));
        _cancel = new FlatButton
        {
            Text = "Отмена",
            Variant = ButtonVariant.Secondary,
            DialogResult = DialogResult.Cancel,
            Width = cancelWidth,
            Height = btnHeight
        };
        _ok = new FlatButton
        {
            Text = "Сохранить",
            Glyph = Ui.GlyphSave,
            Variant = ButtonVariant.Primary,
            BoldText = true,
            DialogResult = DialogResult.OK,
            Width = btnWidth,
            Height = btnHeight
        };
        _ok.Click += OnSaveClick;

        Controls.AddRange([
            _lblName, _name,
            _lblHost, _host,
            _lblPort, _port,
            _lblLogin, _login,
            _lblPassword, _password,
            _showPassword,
            _lblSerialPort, _serialPort,
            _lblSerialBaud, _serialBaud,
            _lblSerialDataBits, _serialDataBits,
            _lblSerialParity, _serialParity,
            _lblSerialStopBits, _serialStopBits,
            _lblSerialHandshake, _serialHandshake,
            _kindGroup,
            _ok, _cancel
        ]);
        AcceptButton = _ok;
        CancelButton = _cancel;

        ApplyKindLayout();
    }

    private static Label MakeLabel() => new()
    {
        ForeColor = Theme.TextMuted,
        AutoSize = true
    };

    private static void StyleInput(TextBox t)
    {
        t.BackColor = Theme.InputBack;
        t.ForeColor = Theme.TextPrimary;
        t.BorderStyle = BorderStyle.FixedSingle;
    }

    private static void StyleNumeric(NumericUpDown n)
    {
        n.BackColor = Theme.InputBack;
        n.ForeColor = Theme.TextPrimary;
        n.BorderStyle = BorderStyle.FixedSingle;
    }

    private static void StyleCombo(ComboBox c, ComboBoxStyle style)
    {
        c.DropDownStyle = style;
        c.FlatStyle = FlatStyle.Flat;
        c.BackColor = Theme.InputBack;
        c.ForeColor = Theme.TextPrimary;
    }

    private void ConfigureSerialControls()
    {
        _lblSerialPort.Text = "COM-порт";
        StyleCombo(_serialPort, ComboBoxStyle.DropDown);
        _serialPort.DropDown += (_, _) => RefreshSerialPorts();
        RefreshSerialPorts();
        if (!string.IsNullOrWhiteSpace(Profile.PortName))
            _serialPort.Text = Profile.PortName;

        _lblSerialBaud.Text = "Скорость (бит/с)";
        StyleCombo(_serialBaud, ComboBoxStyle.DropDown);
        _serialBaud.Items.AddRange(BaudRates);
        _serialBaud.Text = Profile.BaudRate > 0 ? Profile.BaudRate.ToString() : "115200";

        _lblSerialDataBits.Text = "Биты данных";
        _serialDataBits.Minimum = 5;
        _serialDataBits.Maximum = 8;
        _serialDataBits.Value = Math.Clamp(Profile.DataBits, 5, 8);
        StyleNumeric(_serialDataBits);

        _lblSerialParity.Text = "Чётность";
        StyleCombo(_serialParity, ComboBoxStyle.DropDownList);
        _serialParity.Items.AddRange(["Нет", "Нечётная", "Чётная", "Mark (1)", "Space (0)"]);
        _serialParity.SelectedIndex = Profile.Parity switch
        {
            Parity.Odd => 1,
            Parity.Even => 2,
            Parity.Mark => 3,
            Parity.Space => 4,
            _ => 0
        };

        _lblSerialStopBits.Text = "Стоп-биты";
        StyleCombo(_serialStopBits, ComboBoxStyle.DropDownList);
        _serialStopBits.Items.AddRange(["1", "1.5", "2"]);
        _serialStopBits.SelectedIndex = Profile.StopBits switch
        {
            StopBits.OnePointFive => 1,
            StopBits.Two => 2,
            _ => 0
        };

        _lblSerialHandshake.Text = "Управление потоком";
        StyleCombo(_serialHandshake, ComboBoxStyle.DropDownList);
        _serialHandshake.Items.AddRange(["Нет", "XON/XOFF", "RTS/CTS", "RTS/CTS + XON/XOFF"]);
        _serialHandshake.SelectedIndex = Profile.Handshake switch
        {
            Handshake.XOnXOff => 1,
            Handshake.RequestToSend => 2,
            Handshake.RequestToSendXOnXOff => 3,
            _ => 0
        };
    }

    private void RefreshSerialPorts()
    {
        string current = _serialPort.Text.Trim();
        string[] ports;
        try
        {
            ports = SerialPort.GetPortNames()
                .Distinct(StringComparer.OrdinalIgnoreCase)
                .OrderBy(p => p.Length)
                .ThenBy(p => p, StringComparer.OrdinalIgnoreCase)
                .ToArray();
        }
        catch
        {
            ports = [];
        }

        _serialPort.BeginUpdate();
        try
        {
            _serialPort.Items.Clear();
            foreach (string port in ports)
                _serialPort.Items.Add(port);
        }
        finally
        {
            _serialPort.EndUpdate();
        }

        _serialPort.Text = !string.IsNullOrWhiteSpace(current)
            ? current
            : ports.Length > 0 ? ports[0] : string.Empty;
    }

    private void ApplyKindLayout()
    {
        int S(int logical) => Ui.Scale(this, logical);

        bool serial = _kindSerial.Checked;

        _lblHost.Visible = !serial;
        _host.Visible = !serial;
        _lblPort.Visible = !serial;
        _port.Visible = !serial;
        _lblLogin.Visible = !serial;
        _login.Visible = !serial;
        _lblPassword.Visible = !serial;
        _password.Visible = !serial;
        _showPassword.Visible = !serial;

        _lblSerialPort.Visible = serial;
        _serialPort.Visible = serial;
        _lblSerialBaud.Visible = serial;
        _serialBaud.Visible = serial;
        _lblSerialDataBits.Visible = serial;
        _serialDataBits.Visible = serial;
        _lblSerialParity.Visible = serial;
        _serialParity.Visible = serial;
        _lblSerialStopBits.Visible = serial;
        _serialStopBits.Visible = serial;
        _lblSerialHandshake.Visible = serial;
        _serialHandshake.Visible = serial;

        if (serial && string.IsNullOrWhiteSpace(_serialPort.Text))
            RefreshSerialPorts();

        int padX = S(16);
        int fieldWidth = S(440);
        int y = S(14);

        _lblName.Location = new Point(padX, y);
        y += _lblName.PreferredHeight + S(4);
        Place(_name, padX, fieldWidth, ref y);

        if (serial)
        {
            _lblSerialPort.Location = new Point(padX, y);
            y += _lblSerialPort.PreferredHeight + S(4);
            Place(_serialPort, padX, fieldWidth, ref y);

            _lblSerialBaud.Location = new Point(padX, y);
            y += _lblSerialBaud.PreferredHeight + S(4);
            Place(_serialBaud, padX, fieldWidth, ref y);

            int gap = S(12);
            int half = (fieldWidth - gap) / 2;
            int rightX = padX + fieldWidth - half;

            PlaceSerialPair(
                _lblSerialDataBits, _serialDataBits,
                _lblSerialParity, _serialParity,
                padX, rightX, half, ref y);

            PlaceSerialPair(
                _lblSerialStopBits, _serialStopBits,
                _lblSerialHandshake, _serialHandshake,
                padX, rightX, half, ref y);
        }
        else
        {
            _lblHost.Location = new Point(padX, y);
            y += _lblHost.PreferredHeight + S(4);
            Place(_host, padX, fieldWidth, ref y);

            _lblPort.Location = new Point(padX, y);
            y += _lblPort.PreferredHeight + S(4);
            Place(_port, padX, fieldWidth, ref y);

            _lblLogin.Location = new Point(padX, y);
            y += _lblLogin.PreferredHeight + S(4);
            Place(_login, padX, fieldWidth, ref y);

            _lblPassword.Location = new Point(padX, y);
            y += _lblPassword.PreferredHeight + S(4);
            Place(_password, padX, fieldWidth, ref y);

            _showPassword.Location = new Point(padX, y);
            y += _showPassword.GetPreferredSize(Size.Empty).Height + S(10);
        }

        int radioTop = Math.Max(S(22), _showPassword.Font.Height + S(10));
        int radioHeight = Math.Max(
            Math.Max(_kindSsh.GetPreferredSize(Size.Empty).Height, _kindSftp.GetPreferredSize(Size.Empty).Height),
            _kindSerial.GetPreferredSize(Size.Empty).Height);
        int groupHeight = radioTop + radioHeight + S(14);

        _kindGroup.Location = new Point(padX, y);
        _kindGroup.Size = new Size(fieldWidth, groupHeight);
        _kindFlow.Location = new Point(S(14), radioTop);
        _kindFlow.Size = new Size(fieldWidth - S(28), radioHeight + S(4));
        y += groupHeight + S(14);

        int btnWidth = S(132);
        int cancelWidth = S(104);
        int btnGap = S(8);
        int btnHeight = Math.Max(S(32), Font.Height + S(12));
        int rightEdge = padX + fieldWidth;

        _cancel.Location = new Point(rightEdge - cancelWidth, y);
        _cancel.Width = cancelWidth;
        _cancel.Height = btnHeight;
        _ok.Location = new Point(_cancel.Left - btnGap - btnWidth, y);
        _ok.Width = btnWidth;
        _ok.Height = btnHeight;

        ClientSize = new Size(padX * 2 + fieldWidth, y + btnHeight + S(16));
    }

    private int PlaceSerialPair(
        Label leftLabel, Control leftControl,
        Label rightLabel, Control rightControl,
        int x1, int x2, int width, ref int y)
    {
        int S(int logical) => Ui.Scale(this, logical);

        leftLabel.Location = new Point(x1, y);
        rightLabel.Location = new Point(x2, y);
        int labelHeight = Math.Max(leftLabel.PreferredHeight, rightLabel.PreferredHeight) + S(4);

        int rowY = y + labelHeight;
        leftControl.Location = new Point(x1, rowY);
        leftControl.Width = width;
        rightControl.Location = new Point(x2, rowY);
        rightControl.Width = width;

        int rowHeight = Math.Max(leftControl.Height, rightControl.Height);
        y = rowY + rowHeight + S(10);
        return rowHeight;
    }

    private void Place(Control c, int x, int width, ref int y)
    {
        c.Location = new Point(x, y);
        c.Width = width;
        y += c.Height + Ui.Scale(this, 10);
    }

    private void OnSaveClick(object? sender, EventArgs e)
    {
        string name = _name.Text.Trim();

        if (string.IsNullOrWhiteSpace(name))
        {
            MessageBox.Show(this, "Укажите название подключения.", "MySsh",
                MessageBoxButtons.OK, MessageBoxIcon.Warning);
            DialogResult = DialogResult.None;
            _name.Focus();
            return;
        }

        if (_kindSerial.Checked)
        {
            SaveSerialProfile(name);
            return;
        }

        string host = _host.Text.Trim();
        string login = _login.Text.Trim();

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

    private void SaveSerialProfile(string name)
    {
        string portName = _serialPort.Text.Trim();
        if (string.IsNullOrWhiteSpace(portName))
        {
            MessageBox.Show(this, "Укажите COM-порт (например, COM3).", "MySsh",
                MessageBoxButtons.OK, MessageBoxIcon.Warning);
            DialogResult = DialogResult.None;
            _serialPort.Focus();
            return;
        }

        if (!int.TryParse(_serialBaud.Text.Trim(), out int baudRate) || baudRate is < 50 or > 4_000_000)
        {
            MessageBox.Show(this, "Укажите корректную скорость COM-порта (например, 115200).", "MySsh",
                MessageBoxButtons.OK, MessageBoxIcon.Warning);
            DialogResult = DialogResult.None;
            _serialBaud.Focus();
            return;
        }

        Profile.Name = name;
        Profile.Kind = ConnectionKind.Serial;
        Profile.PortName = portName.ToUpperInvariant();
        Profile.BaudRate = baudRate;
        Profile.DataBits = (int)_serialDataBits.Value;
        Profile.Parity = _serialParity.SelectedIndex switch
        {
            1 => Parity.Odd,
            2 => Parity.Even,
            3 => Parity.Mark,
            4 => Parity.Space,
            _ => Parity.None
        };
        Profile.StopBits = _serialStopBits.SelectedIndex switch
        {
            1 => StopBits.OnePointFive,
            2 => StopBits.Two,
            _ => StopBits.One
        };
        Profile.Handshake = _serialHandshake.SelectedIndex switch
        {
            1 => Handshake.XOnXOff,
            2 => Handshake.RequestToSend,
            3 => Handshake.RequestToSendXOnXOff,
            _ => Handshake.None
        };

        Profile.Host = string.Empty;
        Profile.Port = 22;
        Profile.Login = string.Empty;
        Profile.ProtectedPassword = string.Empty;
    }
}
