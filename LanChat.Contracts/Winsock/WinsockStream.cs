using System.Net.Sockets;
using System.Threading.Channels;

namespace LanChat.Contracts;

/// <summary>
/// Потік поверх з’єднаного сокета Winsock. Читання — виклики recv() в окремому потоці (дані потрапляють у чергу),
/// запис — виклики send(). Завдяки цьому решта програми (Framing, ChatServer, NetworkClient) працює зі звичайним Stream.
/// </summary>
public sealed class WinsockStream : Stream
{
    private readonly WinsockSocket _socket;
    private readonly Channel<byte[]> _incoming = Channel.CreateUnbounded<byte[]>(
        new UnboundedChannelOptions { SingleReader = true, SingleWriter = true });
    private byte[] _current = [];
    private int _offset;

    internal WinsockStream(WinsockSocket socket)
    {
        _socket = socket;
        new Thread(ReceiveLoop) { IsBackground = true, Name = "winsock-recv " + socket.Id }.Start();
    }

    public string RemoteAddress => _socket.RemoteAddress;

    /// <summary>socket() + connect(). Скасування токена закриває сокет і перериває connect().</summary>
    public static async Task<WinsockStream> ConnectAsync(string host, int port, CancellationToken cancellationToken = default)
    {
        cancellationToken.ThrowIfCancellationRequested();
        var socket = WinsockSocket.Create();
        using var registration = cancellationToken.Register(static state => ((WinsockSocket)state!).Dispose(), socket);
        try
        {
            await Task.Run(() => socket.Connect(host, port), CancellationToken.None).ConfigureAwait(false);
            socket.SetNoDelay();
        }
        catch (Exception)
        {
            socket.Dispose();
            cancellationToken.ThrowIfCancellationRequested(); // таймаут/скасування важливіші за помилку закритого сокета
            throw;
        }
        if (cancellationToken.IsCancellationRequested)
        {
            socket.Dispose();
            throw new OperationCanceledException(cancellationToken);
        }
        return new WinsockStream(socket);
    }

    private void ReceiveLoop()
    {
        Exception? error = null;
        var buffer = new byte[16 * 1024];
        try
        {
            while (true)
            {
                var count = _socket.Receive(buffer);
                if (count <= 0) break; // співрозмовник коректно закрив з’єднання
                _incoming.Writer.TryWrite(buffer.AsSpan(0, count).ToArray());
            }
        }
        catch (SocketException ex) when (!_socket.IsClosed) { error = ex; }
        catch (Exception) { /* сокет закрито нами — це не помилка */ }
        _incoming.Writer.TryComplete(error);
    }

    public override async ValueTask<int> ReadAsync(Memory<byte> buffer, CancellationToken cancellationToken = default)
    {
        if (buffer.Length == 0) return 0;
        while (_offset >= _current.Length)
        {
            try
            {
                if (!await _incoming.Reader.WaitToReadAsync(cancellationToken).ConfigureAwait(false)) return 0;
            }
            catch (ChannelClosedException ex)
            {
                throw new IOException(ex.InnerException?.Message ?? "З’єднання закрито.", ex.InnerException ?? ex);
            }
            if (_incoming.Reader.TryRead(out var chunk))
            {
                _current = chunk;
                _offset = 0;
            }
        }
        var count = Math.Min(buffer.Length, _current.Length - _offset);
        _current.AsMemory(_offset, count).CopyTo(buffer);
        _offset += count;
        return count;
    }

    public override Task<int> ReadAsync(byte[] buffer, int offset, int count, CancellationToken cancellationToken) =>
        ReadAsync(buffer.AsMemory(offset, count), cancellationToken).AsTask();

    public override int Read(byte[] buffer, int offset, int count) =>
        ReadAsync(buffer.AsMemory(offset, count)).AsTask().GetAwaiter().GetResult();

    public override ValueTask WriteAsync(ReadOnlyMemory<byte> buffer, CancellationToken cancellationToken = default)
    {
        cancellationToken.ThrowIfCancellationRequested();
        if (buffer.Length <= 32 * 1024)
        {
            _socket.Send(buffer.Span); // малі пакети — одразу, без переходу в інший потік
            return ValueTask.CompletedTask;
        }
        return new ValueTask(Task.Run(() => _socket.Send(buffer.Span), CancellationToken.None));
    }

    public override Task WriteAsync(byte[] buffer, int offset, int count, CancellationToken cancellationToken) =>
        WriteAsync(buffer.AsMemory(offset, count), cancellationToken).AsTask();

    public override void Write(byte[] buffer, int offset, int count) => _socket.Send(buffer.AsSpan(offset, count));

    public override void Flush() { }
    public override Task FlushAsync(CancellationToken cancellationToken) => Task.CompletedTask;

    public override bool CanRead => true;
    public override bool CanWrite => true;
    public override bool CanSeek => false;
    public override long Length => throw new NotSupportedException();
    public override long Position { get => throw new NotSupportedException(); set => throw new NotSupportedException(); }
    public override long Seek(long offset, SeekOrigin origin) => throw new NotSupportedException();
    public override void SetLength(long value) => throw new NotSupportedException();

    protected override void Dispose(bool disposing)
    {
        if (disposing)
        {
            _socket.Dispose();
            _incoming.Writer.TryComplete();
        }
        base.Dispose(disposing);
    }
}
