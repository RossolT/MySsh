using MySsh.Services;

namespace MySsh.Controls;

/// <summary>Вкладка SSH-сессии: общий терминал + SSH-соединение.</summary>
public sealed class SshSessionTabControl : TerminalSessionTabControl
{
    private readonly string _host;
    private readonly int _port;
    private readonly string _login;
    private readonly string _password;

    public SshSessionTabControl(string host, int port, string login, string password)
        : base(
            "SSH",
            $"Подключение к {login}@{host}:{port}…",
            $"Подключено: {login}@{host}:{port}")
    {
        _host = host;
        _port = port;
        _login = login;
        _password = password;
    }

    protected override ITerminalSession CreateSession() => new SshSessionService();

    protected override async Task<TerminalConnectResult> ConnectSessionAsync(
        ITerminalSession session,
        CancellationToken token)
    {
        var result = await ((SshSessionService)session).ConnectAsync(
            _host, _port, _login, _password, token);

        return result.Success
            ? TerminalConnectResult.Ok()
            : TerminalConnectResult.Fail(result.ErrorMessage ?? "Не удалось установить соединение.");
    }
}
