using MySsh.Services;

namespace MySsh.Controls;

/// <summary>Вкладка Serial-сессии: общий терминал + COM-порт.</summary>
public sealed class SerialSessionTabControl : TerminalSessionTabControl
{
    private readonly SerialSettings _settings;

    public SerialSessionTabControl(SerialSettings settings)
        : base(
            "COM",
            $"Открытие {settings.PortName} ({settings.BaudRate} {settings.Frame})…",
            $"Подключено: {settings.Describe()}")
    {
        _settings = settings;
    }

    protected override ITerminalSession CreateSession() => new SerialSessionService();

    protected override async Task<TerminalConnectResult> ConnectSessionAsync(
        ITerminalSession session,
        CancellationToken token)
    {
        var result = await ((SerialSessionService)session).ConnectAsync(_settings, token);

        return result.Success
            ? TerminalConnectResult.Ok()
            : TerminalConnectResult.Fail(result.ErrorMessage ?? "Не удалось открыть COM-порт.");
    }
}
