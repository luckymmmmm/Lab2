using System.Net;
using System.Net.Sockets;
using System.Runtime.InteropServices;
using static LanChat.Contracts.WinsockNative;

namespace LanChat.Contracts;

/// <summary>
/// Тонка обгортка над дескриптором SOCKET: кожен метод — це виклик відповідної функції Winsock
/// (socket, bind, listen, accept, connect, send, recv, shutdown, closesocket, setsockopt, gethostbyname).
/// </summary>
public sealed unsafe class WinsockSocket : IDisposable
{
    private readonly nuint _handle;
    private int _closed;

    private WinsockSocket(nuint handle) => _handle = handle;

    public bool IsClosed => Volatile.Read(ref _closed) == 1;

    /// <summary>Адреса віддаленого вузла (для сокетів, створених через accept()).</summary>
    public string RemoteAddress { get; private set; } = "";

    public string Id => $"SOCKET {(ulong)_handle}";

    /// <summary>socket(AF_INET, SOCK_STREAM, IPPROTO_TCP)</summary>
    public static WinsockSocket Create()
    {
        WinsockApi.Startup();
        var handle = socket(AF_INET, SOCK_STREAM, IPPROTO_TCP);
        if (handle == InvalidSocket) throw Fail("socket()");
        WinsockLog.Write("socket()", $"AF_INET, SOCK_STREAM, IPPROTO_TCP → SOCKET {(ulong)handle}");
        return new WinsockSocket(handle);
    }

    /// <summary>bind() до всіх мережних інтерфейсів (INADDR_ANY) на вказаному порту.</summary>
    public void Bind(int port)
    {
        var address = new SockAddrIn { Family = AF_INET, Port = HostToNetwork(port), Addr = 0 };
        if (bind(_handle, ref address, SockAddrSize) != 0) throw Fail("bind()");
        WinsockLog.Write("bind()", $"{Id} → 0.0.0.0:{port}");
    }

    public void Listen(int backlog = 128)
    {
        if (listen(_handle, backlog) != 0) throw Fail("listen()");
        WinsockLog.Write("listen()", $"{Id}, backlog = {backlog}");
    }

    /// <summary>accept() — блокує потік, доки не підключиться клієнт.</summary>
    public WinsockSocket Accept()
    {
        var length = SockAddrSize;
        var handle = accept(_handle, out var address, ref length);

        if (handle == InvalidSocket)
        {
            if (IsClosed)
            {
                WinsockLog.Write("accept()", $"{Id}: очікування перервано закриттям сокета");
                throw new ObjectDisposedException(nameof(WinsockSocket));
            }
            throw Fail("accept()");
        }

        var remote = $"{new IPAddress(BitConverter.GetBytes(address.Addr))}:{NetworkToHost(address.Port)}";
        WinsockLog.Write("accept()", $"з’єднання від {remote} → SOCKET {(ulong)handle}");
        return new WinsockSocket(handle) { RemoteAddress = remote };
    }

    /// <summary>connect() — IP-адреса або ім’я вузла (для імені викликається gethostbyname()).</summary>
    public void Connect(string host, int port)
    {
        var ip = ResolveIPv4(host);
        var address = new SockAddrIn { Family = AF_INET, Port = HostToNetwork(port), Addr = BitConverter.ToUInt32(ip.GetAddressBytes(), 0) };
        WinsockLog.Write("connect()", $"{Id} → {ip}:{port}");

        if (connect(_handle, ref address, SockAddrSize) != 0)
        {
            if (IsClosed) // сокет закрито з іншого потоку (таймаут або скасування) — connect() перервано нами
            {
                WinsockLog.Write("connect()", $"{Id}: спробу перервано (таймаут або скасування)");
                throw new OperationCanceledException();
            }
            throw Fail("connect()");
        }

        RemoteAddress = $"{ip}:{port}";
        WinsockLog.Write("connect()", $"{Id}: з’єднання встановлено");
    }

    /// <summary>Вимикає алгоритм Нейгла (TCP_NODELAY) — повідомлення йдуть без затримки.</summary>
    public void SetNoDelay()
    {
        var on = 1;
        if (setsockopt(_handle, IPPROTO_TCP, TCP_NODELAY, ref on, sizeof(int)) != SOCKET_ERROR)
            WinsockLog.Write("setsockopt()", $"{Id}: IPPROTO_TCP, TCP_NODELAY = 1");
    }

    /// <summary>send() у циклі, доки не буде надіслано всі байти.</summary>
    public void Send(ReadOnlySpan<byte> data)
    {
        if (data.Length == 0) return;
        fixed (byte* pointer = data)
        {
            var offset = 0;
            while (offset < data.Length)
            {
                var sent = send(_handle, pointer + offset, data.Length - offset, 0);
                if (sent == SOCKET_ERROR) throw Fail("send()");
                offset += sent;
            }
        }
        WinsockLog.Write("send()", $"{Id}: надіслано {data.Length} байт");
    }

    /// <summary>recv() — блокує потік, доки не надійдуть дані. 0 означає, що співрозмовник закрив з’єднання.</summary>
    public int Receive(Span<byte> buffer)
    {
        if (buffer.Length == 0) return 0;
        fixed (byte* pointer = buffer)
        {
            var received = recv(_handle, pointer, buffer.Length, 0);

            if (received == SOCKET_ERROR)
            {
                if (IsClosed) return 0; // сокет закрито нами — вважаємо кінцем потоку
                throw Fail("recv()");
            }

            WinsockLog.Write("recv()", received == 0 ? $"{Id}: з’єднання закрито співрозмовником" : $"{Id}: отримано {received} байт");
            return received;
        }
    }

    /// <summary>shutdown(SD_BOTH) + closesocket(). Також розблоковує accept()/recv() в інших потоках.</summary>
    public void Dispose()
    {
        if (Interlocked.Exchange(ref _closed, 1) == 1) return;
        shutdown(_handle, SD_BOTH);
        closesocket(_handle);
        WinsockLog.Write("closesocket()", $"{Id} закрито");
    }

    // ---------- допоміжне ----------

    /// <summary>Читає код помилки Winsock (WSAGetLastError) одразу після невдалого виклику.</summary>
    private static SocketException Fail(string function)
    {
        var code = Marshal.GetLastPInvokeError();
        WinsockLog.Write(function, $"помилка WSA {code}: {new SocketException(code).Message}", code);
        return new SocketException(code);
    }

    private static ushort HostToNetwork(int port) => (ushort)(((port & 0xFF) << 8) | ((port >> 8) & 0xFF));
    private static int NetworkToHost(ushort port) => ((port & 0xFF) << 8) | (port >> 8);

    private static IPAddress ResolveIPv4(string host)
    {
        if (IPAddress.TryParse(host, out var parsed))
        {
            if (parsed.AddressFamily == AddressFamily.InterNetwork) return parsed;
            throw new SocketException(10047); // WSAEAFNOSUPPORT: підтримується лише IPv4
        }

        var entry = gethostbyname(host);
        if (entry == IntPtr.Zero) throw Fail("gethostbyname()");
        var hostEnt = Marshal.PtrToStructure<HostEnt>(entry);
        if (hostEnt.AddrType != AF_INET || hostEnt.Length != 4 || hostEnt.AddrList == IntPtr.Zero) throw new SocketException(11001); // WSAHOST_NOT_FOUND
        var first = Marshal.ReadIntPtr(hostEnt.AddrList);
        if (first == IntPtr.Zero) throw new SocketException(11001);
        var bytes = new byte[4];
        Marshal.Copy(first, bytes, 0, 4);
        var resolved = new IPAddress(bytes);
        WinsockLog.Write("gethostbyname()", $"{host} → {resolved}");
        return resolved;
    }
}
