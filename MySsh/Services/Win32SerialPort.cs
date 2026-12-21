using System.ComponentModel;
using System.IO.Ports;
using System.Runtime.InteropServices;
using Microsoft.Win32.SafeHandles;

namespace MySsh.Services;

/// <summary>
/// Минимальная обёртка над Win32 COM-портом. Не использует System.IO.Ports.SerialPort,
/// так как драйвер CH340 может возвращать ERROR_GEN_FAILURE (31) из SetCommState,
/// даже когда настройки фактически применяются.
/// </summary>
internal sealed class Win32SerialPort : IDisposable
{
    private const uint GenericRead = 0x80000000;
    private const uint GenericWrite = 0x40000000;
    private const uint OpenExisting = 3;

    private const uint PurgeTxClear = 0x0004;
    private const uint PurgeRxClear = 0x0008;

    private const int ErrorAccessDenied = 5;
    private const int ErrorFileNotFound = 2;
    private const int ErrorPathNotFound = 3;
    private const int ErrorSharingViolation = 32;
    private const int ErrorSemTimeout = 121;
    private const int ErrorOperationAborted = 995;

    private const uint DcbFlagBinary = 0x0001;
    private const uint DcbFlagParity = 0x0002;
    private const uint DcbFlagOutxCtsFlow = 0x0004;
    private const uint DcbDtrControlDisable = 0x0000;
    private const uint DcbFlagOutX = 0x0100;
    private const uint DcbFlagInX = 0x0200;
    private const uint DcbRtsControlHandshake = 0x2000;
    private const uint DcbFlagsMask = 0x7FFF;

    private SafeFileHandle? _handle;

    private Win32SerialPort(SafeFileHandle handle, string portName)
    {
        _handle = handle;
        PortName = portName;
    }

    public string PortName { get; }

    public bool IsOpen
    {
        get
        {
            var handle = _handle;
            return handle is not null && !handle.IsClosed && !handle.IsInvalid;
        }
    }

    public static Win32SerialPort Open(SerialSettings settings)
    {
        string path = settings.PortName.StartsWith(@"\\.\", StringComparison.Ordinal)
            ? settings.PortName
            : @"\\.\" + settings.PortName;

        SafeFileHandle handle = CreateFileW(
            path,
            GenericRead | GenericWrite,
            0,
            IntPtr.Zero,
            OpenExisting,
            0,
            IntPtr.Zero);

        if (handle.IsInvalid)
        {
            int error = Marshal.GetLastWin32Error();
            handle.Dispose();
            throw CreateOpenException(error, settings.PortName);
        }

        try
        {
            Configure(handle, settings);
            ConfigureTimeouts(handle);
            PurgeComm(handle, PurgeRxClear | PurgeTxClear);
            return new Win32SerialPort(handle, settings.PortName);
        }
        catch
        {
            handle.Dispose();
            throw;
        }
    }

    private static void Configure(SafeFileHandle handle, SerialSettings settings)
    {
        var current = new Dcb { DCBlength = (uint)Marshal.SizeOf<Dcb>() };
        if (!GetCommState(handle, ref current))
            throw CreateWin32Exception(Marshal.GetLastWin32Error());

        Dcb desired = BuildDcb(current, settings);

        if (StateMatches(current, desired))
            return;

        if (SetCommState(handle, ref desired))
            return;

        int lastError = Marshal.GetLastWin32Error();
        if (TryReadState(handle, out Dcb after) && StateMatches(after, desired))
            return;

        // Драйвер CH340 может вернуть ERROR_GEN_FAILURE, если скорость не меняется.
        // Меняем скорость на промежуточную, затем применяем нужные настройки повторно.
        var temp = desired;
        temp.BaudRate = SelectTemporaryBaud(current.BaudRate, desired.BaudRate);
        SetCommState(handle, ref temp);

        if (SetCommState(handle, ref desired))
            return;

        lastError = Marshal.GetLastWin32Error();
        if (TryReadState(handle, out after) && StateMatches(after, desired))
            return;

        throw CreateWin32Exception(lastError);
    }

    private static Dcb BuildDcb(in Dcb current, SerialSettings settings)
    {
        uint flags = DcbFlagBinary;

        if (settings.Parity != Parity.None)
            flags |= DcbFlagParity;

        bool rtsHandshake = settings.Handshake is Handshake.RequestToSend or Handshake.RequestToSendXOnXOff;
        bool xonXOff = settings.Handshake is Handshake.XOnXOff or Handshake.RequestToSendXOnXOff;

        if (rtsHandshake)
            flags |= DcbFlagOutxCtsFlow | DcbRtsControlHandshake;

        if (xonXOff)
            flags |= DcbFlagOutX | DcbFlagInX;

        return new Dcb
        {
            DCBlength = (uint)Marshal.SizeOf<Dcb>(),
            BaudRate = (uint)settings.BaudRate,
            Flags = (current.Flags & ~DcbFlagsMask) | flags,
            wReserved = 0,
            XonLim = 2048,
            XoffLim = 512,
            ByteSize = (byte)settings.DataBits,
            Parity = settings.Parity switch
            {
                Parity.Odd => 1,
                Parity.Even => 2,
                Parity.Mark => 3,
                Parity.Space => 4,
                _ => 0
            },
            StopBits = settings.StopBits switch
            {
                StopBits.OnePointFive => 1,
                StopBits.Two => 2,
                _ => 0
            },
            XonChar = 0x11,
            XoffChar = 0x13,
            ErrorChar = 0,
            EofChar = 0x1A,
            EvtChar = 0,
            wReserved1 = 0
        };
    }

    private static bool StateMatches(in Dcb a, in Dcb b) =>
        a.BaudRate == b.BaudRate &&
        a.ByteSize == b.ByteSize &&
        a.Parity == b.Parity &&
        a.StopBits == b.StopBits &&
        (a.Flags & DcbFlagsMask) == (b.Flags & DcbFlagsMask);

    private static bool TryReadState(SafeFileHandle handle, out Dcb state)
    {
        state = new Dcb { DCBlength = (uint)Marshal.SizeOf<Dcb>() };
        return GetCommState(handle, ref state);
    }

    private static uint SelectTemporaryBaud(uint current, uint desired)
    {
        foreach (uint candidate in new[] { 115200u, 9600u, 19200u })
        {
            if (candidate != current && candidate != desired)
                return candidate;
        }

        return desired == 9600 ? 115200u : 9600u;
    }

    private static void ConfigureTimeouts(SafeFileHandle handle)
    {
        var timeouts = new CommTimeouts
        {
            ReadIntervalTimeout = 30,
            ReadTotalTimeoutMultiplier = 0,
            ReadTotalTimeoutConstant = 100,
            WriteTotalTimeoutMultiplier = 0,
            WriteTotalTimeoutConstant = 2000
        };

        if (!SetCommTimeouts(handle, ref timeouts))
            throw CreateWin32Exception(Marshal.GetLastWin32Error());
    }

    public int Read(byte[] buffer, int count)
    {
        var handle = _handle ?? throw new ObjectDisposedException(nameof(Win32SerialPort));

        if (!ReadFile(handle, buffer, count, out int read, IntPtr.Zero))
        {
            int error = Marshal.GetLastWin32Error();
            if (error == ErrorOperationAborted)
                throw new OperationCanceledException();

            throw CreateWin32Exception(error);
        }

        return read;
    }

    public void Write(byte[] data, int count)
    {
        var handle = _handle ?? throw new ObjectDisposedException(nameof(Win32SerialPort));
        int offset = 0;

        while (offset < count)
        {
            byte[] chunk;
            if (offset == 0)
            {
                chunk = data;
            }
            else
            {
                chunk = new byte[count - offset];
                Buffer.BlockCopy(data, offset, chunk, 0, chunk.Length);
            }

            if (!WriteFile(handle, chunk, chunk.Length, out int written, IntPtr.Zero))
            {
                int error = Marshal.GetLastWin32Error();
                if (error == ErrorSemTimeout)
                    throw new TimeoutException("Таймаут записи в COM-порт.");

                throw CreateWin32Exception(error);
            }

            if (written <= 0)
                throw new TimeoutException("Таймаут записи в COM-порт.");

            offset += written;
        }
    }

    public void Dispose()
    {
        var handle = Interlocked.Exchange(ref _handle, null);
        handle?.Dispose();
    }

    private static Exception CreateOpenException(int error, string portName)
    {
        return error switch
        {
            ErrorAccessDenied or ErrorSharingViolation =>
                new UnauthorizedAccessException(new Win32Exception(error).Message),
            ErrorFileNotFound or ErrorPathNotFound =>
                new IOException("Порт не найден."),
            _ => CreateWin32Exception(error)
        };
    }

    private static IOException CreateWin32Exception(int error) =>
        new(new Win32Exception(error).Message);

    [StructLayout(LayoutKind.Sequential)]
    private struct Dcb
    {
        public uint DCBlength;
        public uint BaudRate;
        public uint Flags;
        public ushort wReserved;
        public ushort XonLim;
        public ushort XoffLim;
        public byte ByteSize;
        public byte Parity;
        public byte StopBits;
        public sbyte XonChar;
        public sbyte XoffChar;
        public sbyte ErrorChar;
        public sbyte EofChar;
        public sbyte EvtChar;
        public ushort wReserved1;
    }

    [StructLayout(LayoutKind.Sequential)]
    private struct CommTimeouts
    {
        public uint ReadIntervalTimeout;
        public uint ReadTotalTimeoutMultiplier;
        public uint ReadTotalTimeoutConstant;
        public uint WriteTotalTimeoutMultiplier;
        public uint WriteTotalTimeoutConstant;
    }

    [DllImport("kernel32.dll", EntryPoint = "CreateFileW", CharSet = CharSet.Unicode, SetLastError = true)]
    private static extern SafeFileHandle CreateFileW(
        string lpFileName,
        uint dwDesiredAccess,
        uint dwShareMode,
        IntPtr lpSecurityAttributes,
        uint dwCreationDisposition,
        uint dwFlagsAndAttributes,
        IntPtr hTemplateFile);

    [DllImport("kernel32.dll", SetLastError = true)]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static extern bool GetCommState(SafeFileHandle hFile, ref Dcb lpDcb);

    [DllImport("kernel32.dll", SetLastError = true)]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static extern bool SetCommState(SafeFileHandle hFile, ref Dcb lpDcb);

    [DllImport("kernel32.dll", SetLastError = true)]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static extern bool SetCommTimeouts(SafeFileHandle hFile, ref CommTimeouts lpCommTimeouts);

    [DllImport("kernel32.dll", SetLastError = true)]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static extern bool PurgeComm(SafeFileHandle hFile, uint dwFlags);

    [DllImport("kernel32.dll", SetLastError = true)]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static extern bool ReadFile(
        SafeFileHandle hFile,
        [Out] byte[] lpBuffer,
        int nNumberOfBytesToRead,
        out int lpNumberOfBytesRead,
        IntPtr lpOverlapped);

    [DllImport("kernel32.dll", SetLastError = true)]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static extern bool WriteFile(
        SafeFileHandle hFile,
        byte[] lpBuffer,
        int nNumberOfBytesToWrite,
        out int lpNumberOfBytesWritten,
        IntPtr lpOverlapped);
}
