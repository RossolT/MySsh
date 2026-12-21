using System.IO.Ports;

namespace MySsh.Storage;

/// <summary>Тип подключения профиля.</summary>
public enum ConnectionKind
{
    Ssh = 0,
    Sftp = 1,
    Serial = 2
}

/// <summary>Сохранённый профиль подключения (пароль хранится только в защищённом виде).</summary>
public sealed class ConnectionProfile
{
    /// <summary>Стабильный идентификатор профиля.</summary>
    public Guid Id { get; set; } = Guid.NewGuid();

    /// <summary>Понятное имя подключения.</summary>
    public string Name { get; set; } = string.Empty;

    public string Host { get; set; } = string.Empty;

    public int Port { get; set; } = 22;

    public string Login { get; set; } = string.Empty;

    public ConnectionKind Kind { get; set; } = ConnectionKind.Ssh;

    /// <summary>Пароль, зашифрованный DPAPI и закодированный в Base64. Пусто — пароль не сохранён.</summary>
    public string ProtectedPassword { get; set; } = string.Empty;

    // --- Параметры COM-порта (используются при Kind == Serial) ---

    public string PortName { get; set; } = string.Empty;

    public int BaudRate { get; set; } = 115200;

    public int DataBits { get; set; } = 8;

    public Parity Parity { get; set; } = Parity.None;

    public StopBits StopBits { get; set; } = StopBits.One;

    public Handshake Handshake { get; set; } = Handshake.None;

    public bool HasPassword => !string.IsNullOrEmpty(ProtectedPassword);

    public bool IsValid()
    {
        if (string.IsNullOrWhiteSpace(Name))
            return false;

        if (Kind == ConnectionKind.Serial)
        {
            return !string.IsNullOrWhiteSpace(PortName)
                   && BaudRate > 0
                   && DataBits is >= 5 and <= 8
                   && Enum.IsDefined(Parity)
                   && StopBits is StopBits.One or StopBits.OnePointFive or StopBits.Two
                   && Enum.IsDefined(Handshake);
        }

        return !string.IsNullOrWhiteSpace(Host);
    }

    public ConnectionProfile Clone() => new()
    {
        Id = Id,
        Name = Name,
        Host = Host,
        Port = Port,
        Login = Login,
        Kind = Kind,
        ProtectedPassword = ProtectedPassword,
        PortName = PortName,
        BaudRate = BaudRate,
        DataBits = DataBits,
        Parity = Parity,
        StopBits = StopBits,
        Handshake = Handshake
    };
}
