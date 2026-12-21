using System.IO.Ports;

namespace MySsh.Services;

/// <summary>Параметры открытия COM-порта.</summary>
public readonly record struct SerialSettings(
    string PortName,
    int BaudRate,
    int DataBits,
    Parity Parity,
    StopBits StopBits,
    Handshake Handshake)
{
    public static string ParityShort(Parity parity) => parity switch
    {
        Parity.Odd => "O",
        Parity.Even => "E",
        Parity.Mark => "M",
        Parity.Space => "S",
        _ => "N"
    };

    public static string StopShort(StopBits stopBits) => stopBits switch
    {
        StopBits.OnePointFive => "1.5",
        StopBits.Two => "2",
        _ => "1"
    };

    public static string FormatFrame(int dataBits, Parity parity, StopBits stopBits) =>
        $"{dataBits}-{ParityShort(parity)}-{StopShort(stopBits)}";

    public string Frame => FormatFrame(DataBits, Parity, StopBits);

    public string Describe() => $"{PortName} · {BaudRate} {Frame}";
}

/// <summary>Результат попытки открыть COM-порт.</summary>
public readonly record struct SerialConnectResult(bool Success, string? ErrorMessage)
{
    public static SerialConnectResult Ok() => new(true, null);
    public static SerialConnectResult Fail(string message) => new(false, message);
}

/// <summary>Активная сессия COM-порта: чтение/запись сырых байтов.</summary>
public sealed class SerialSessionService : ITerminalSession
{
    private readonly object _writeSync = new();
    private readonly object _stateSync = new();
    private volatile Win32SerialPort? _port;
    private CancellationTokenSource? _cts;
    private Task? _readLoop;
    private volatile bool _disposed;
    private int _disconnectRaised;

    public event EventHandler<DataReceivedEventArgs>? DataReceived;
    public event EventHandler<string>? Disconnected;

    public bool IsConnected => !_disposed && _port is { IsOpen: true };

    public async Task<SerialConnectResult> ConnectAsync(
        SerialSettings settings,
        CancellationToken externalToken = default)
    {
        if (_disposed)
            return SerialConnectResult.Fail("Сессия уже закрыта.");

        string? validationError = Validate(settings);
        if (validationError is not null)
            return SerialConnectResult.Fail(validationError);

        if (externalToken.IsCancellationRequested)
            return SerialConnectResult.Fail("Подключение отменено.");

        _disconnectRaised = 0;

        try
        {
            var port = await Task.Run(() =>
            {
                if (_disposed || externalToken.IsCancellationRequested)
                    return null;

                return Win32SerialPort.Open(settings);
            }, externalToken).ConfigureAwait(false);

            if (port is null)
                return SerialConnectResult.Fail("Подключение отменено.");

            lock (_stateSync)
            {
                if (_disposed || externalToken.IsCancellationRequested)
                {
                    try { port.Dispose(); } catch { /* ignore */ }
                    return SerialConnectResult.Fail("Подключение отменено.");
                }

                var cts = new CancellationTokenSource();
                _port = port;
                _cts = cts;
                _readLoop = Task.Factory.StartNew(
                    () => ReadLoop(port, cts.Token),
                    CancellationToken.None,
                    TaskCreationOptions.LongRunning,
                    TaskScheduler.Default);
            }

            return SerialConnectResult.Ok();
        }
        catch (OperationCanceledException)
        {
            return SerialConnectResult.Fail("Подключение отменено.");
        }
        catch (Exception ex)
        {
            return SerialConnectResult.Fail(FormatFriendlyError(ex, settings.PortName));
        }
    }

    private static string? Validate(SerialSettings settings)
    {
        if (string.IsNullOrWhiteSpace(settings.PortName))
            return "Не указан COM-порт.";

        if (settings.BaudRate <= 0)
            return "Некорректная скорость COM-порта.";

        if (settings.DataBits is < 5 or > 8)
            return "Биты данных должны быть от 5 до 8.";

        if (!Enum.IsDefined(settings.Parity))
            return "Некорректная чётность COM-порта.";

        if (settings.StopBits is not (StopBits.One or StopBits.OnePointFive or StopBits.Two))
            return "Некорректное число стоп-битов.";

        if (!Enum.IsDefined(settings.Handshake))
            return "Некорректный режим управления потоком.";

        return null;
    }

    private void ReadLoop(Win32SerialPort port, CancellationToken token)
    {
        var buffer = new byte[4096];

        try
        {
            while (!token.IsCancellationRequested && port.IsOpen)
            {
                int read = port.Read(buffer, buffer.Length);
                if (token.IsCancellationRequested)
                    return;
                if (read <= 0)
                    continue;

                var chunk = new byte[read];
                Buffer.BlockCopy(buffer, 0, chunk, 0, read);
                DataReceived?.Invoke(this, new DataReceivedEventArgs { Data = chunk });
            }
        }
        catch (OperationCanceledException)
        {
            return;
        }
        catch (ObjectDisposedException)
        {
            return;
        }
        catch (Exception ex)
        {
            if (!_disposed && !token.IsCancellationRequested)
                RaiseDisconnected(FormatFriendlyError(ex, port.PortName));
            return;
        }

        if (!_disposed && !token.IsCancellationRequested)
            RaiseDisconnected("Порт закрыт.");
    }

    public void Send(byte[] data)
    {
        if (_disposed || data.Length == 0)
            return;

        var port = _port;
        if (port is null || !port.IsOpen)
            return;

        try
        {
            lock (_writeSync)
            {
                if (port.IsOpen)
                    port.Write(data, data.Length);
            }
        }
        catch (ObjectDisposedException)
        {
        }
        catch (InvalidOperationException)
        {
        }
        catch (TimeoutException)
        {
            if (!_disposed)
                RaiseDisconnected("Таймаут записи в COM-порт.");
        }
        catch (Exception ex)
        {
            if (!_disposed)
                RaiseDisconnected(FormatFriendlyError(ex, port.PortName));
        }
    }

    /// <summary>Для COM-порта размер терминала не передаётся устройству.</summary>
    public void Resize(uint cols, uint rows)
    {
    }

    private void RaiseDisconnected(string reason)
    {
        if (Interlocked.Exchange(ref _disconnectRaised, 1) == 0)
            Disconnected?.Invoke(this, reason);
    }

    public static string FormatFriendlyError(Exception ex, string? portName = null)
    {
        Exception root = ex;
        while (root.InnerException is not null)
            root = root.InnerException;

        string port = string.IsNullOrWhiteSpace(portName) ? "COM-порт" : portName;

        return root switch
        {
            UnauthorizedAccessException =>
                $"Нет доступа к порту {port}. Возможно, он уже открыт другим приложением.",
            ArgumentException =>
                $"Некорректные параметры COM-порта {port}: {root.Message}",
            IOException =>
                $"Не удалось открыть порт {port}: {root.Message}",
            InvalidOperationException =>
                $"Порт {port} уже открыт или недоступен: {root.Message}",
            _ => root.Message
        };
    }

    public void Dispose()
    {
        Win32SerialPort? port;
        CancellationTokenSource? cts;
        Task? readLoop;

        lock (_stateSync)
        {
            if (_disposed)
                return;
            _disposed = true;

            port = _port;
            _port = null;
            cts = _cts;
            _cts = null;
            readLoop = _readLoop;
            _readLoop = null;
        }

        try { cts?.Cancel(); } catch { /* ignore */ }
        try { readLoop?.Wait(TimeSpan.FromSeconds(1)); } catch { /* ignore */ }
        try { port?.Dispose(); } catch { /* ignore */ }
        cts?.Dispose();
    }
}
