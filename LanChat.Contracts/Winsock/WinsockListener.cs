namespace LanChat.Contracts;

/// <summary>Серверний (слухаючий) сокет: socket() → bind() → listen() → accept().</summary>
public sealed class WinsockListener : IDisposable
{
    private readonly WinsockSocket _socket;

    private WinsockListener(WinsockSocket socket, int port)
    {
        _socket = socket;
        Port = port;
    }

    public int Port { get; }

    /// <summary>Створює слухаючий сокет. SocketException (WSAEADDRINUSE = 10048), якщо порт зайнятий.</summary>
    public static WinsockListener Start(int port)
    {
        var socket = WinsockSocket.Create();
        try
        {
            socket.Bind(port);
            socket.Listen();
        }
        catch (Exception)
        {
            socket.Dispose();
            throw;
        }
        return new WinsockListener(socket, port);
    }

    /// <summary>accept(): блокує потік до підключення клієнта. Dispose() з іншого потоку перериває очікування.</summary>
    public WinsockStream Accept()
    {
        var client = _socket.Accept();
        client.SetNoDelay();
        return new WinsockStream(client);
    }

    public void Dispose() => _socket.Dispose();
}
