namespace MySsh.Services;

/// <summary>Общий интерфейс интерактивной терминальной сессии (SSH или COM-порт).</summary>
public interface ITerminalSession : IDisposable
{
    event EventHandler<DataReceivedEventArgs>? DataReceived;
    event EventHandler<string>? Disconnected;

    bool IsConnected { get; }

    void Send(byte[] data);
    void Resize(uint cols, uint rows);
}
