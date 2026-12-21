using MySsh.Controls;

namespace MySsh.Forms;

/// <summary>Запрос пароля, если он не сохранён в профиле.</summary>
public sealed class PasswordPromptDialog : Form
{
    private readonly TextBox _password = new();
    public string Password => _password.Text;

    public PasswordPromptDialog(string connectionName)
    {
        int S(int logical) => Ui.Scale(this, logical);

        AutoScaleMode = AutoScaleMode.None;
        Text = "Пароль — " + connectionName;
        FormBorderStyle = FormBorderStyle.FixedDialog;
        StartPosition = FormStartPosition.CenterParent;
        MaximizeBox = false; MinimizeBox = false;
        ClientSize = new Size(S(380), S(150));
        BackColor = Theme.WindowBack;
        ForeColor = Theme.TextPrimary;
        Font = new Font("Segoe UI", 10f);

        Controls.Add(new Label
        {
            Text = "Пароль не сохранён. Введите пароль:",
            ForeColor = Theme.TextMuted,
            Location = new Point(S(16), S(16)),
            AutoSize = true
        });

        _password.Location = new Point(S(16), S(44));
        _password.Width = ClientSize.Width - S(32);
        _password.UseSystemPasswordChar = true;
        _password.BackColor = Theme.InputBack;
        _password.ForeColor = Theme.TextPrimary;
        _password.BorderStyle = BorderStyle.FixedSingle;
        Controls.Add(_password);

        int buttonHeight = S(36);
        var ok = new FlatButton
        {
            Text = "Подключиться",
            Variant = ButtonVariant.Primary,
            BoldText = true,
            CornerRadius = 8,
            DialogResult = DialogResult.OK,
            Location = new Point(ClientSize.Width - S(220), S(90)),
            Width = S(130),
            Height = buttonHeight
        };

        var cancel = new FlatButton
        {
            Text = "Отмена",
            Variant = ButtonVariant.Secondary,
            CornerRadius = 8,
            DialogResult = DialogResult.Cancel,
            Location = new Point(ClientSize.Width - S(82), S(90)),
            Width = S(66),
            Height = buttonHeight
        };

        Controls.Add(ok);
        Controls.Add(cancel);
        AcceptButton = ok;
        CancelButton = cancel;
    }
}
