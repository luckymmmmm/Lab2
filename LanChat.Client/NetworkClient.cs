using System.Collections.Concurrent;
using System.IO;
using LanChat.Contracts;

namespace LanChat.Client;

public sealed class NetworkClient : IAsyncDisposable
{
    private readonly SemaphoreSlim _writeGate = new(1, 1);
    private readonly ConcurrentDictionary<string, TaskCompletionSource<Packet>> _pending = new();
    private CancellationTokenSource? _lifetime;
    private WinsockStream? _stream;
    private volatile bool _disposed;

    public event Action<Packet>? EventReceived;
    public bool IsConnected => _stream is not null && !_disposed;

    public async Task ConnectAsync(string host, int port, CancellationToken ct = default)
    {
        // Winsock: socket() + connect()
        _stream = await WinsockStream.ConnectAsync(host, port, ct);
        _lifetime = new CancellationTokenSource();
        _ = ReceiveLoopAsync(_lifetime.Token);
    }

    public async Task<T> RequestAsync<T>(string type, object payload, string expectedType, CancellationToken ct = default)
    {
        var stream = _stream ?? throw new InvalidOperationException("Немає підключення до сервера.");
        var packet = Packet.Create(type, payload);
        var completion = new TaskCompletionSource<Packet>(TaskCreationOptions.RunContinuationsAsynchronously);
        _pending[packet.Id] = completion;
        try
        {
            await Framing.WriteAsync(stream, packet, _writeGate, ct);
            using var linked = CancellationTokenSource.CreateLinkedTokenSource(ct);
            linked.CancelAfter(TimeSpan.FromSeconds(20));
            Packet response;
            try { response = await completion.Task.WaitAsync(linked.Token); }
            catch (OperationCanceledException) when (!ct.IsCancellationRequested)
            {
                throw new TimeoutException("Сервер не відповів вчасно.");
            }
            if (response.Type == "Error") throw new InvalidOperationException(response.Read<ServerError>()?.Message ?? "Помилка сервера.");
            if (response.Type != expectedType) throw new InvalidDataException($"Неочікувана відповідь сервера: {response.Type}.");
            return response.Read<T>() ?? throw new InvalidDataException("Сервер повернув порожню відповідь.");
        }
        finally { _pending.TryRemove(packet.Id, out _); }
    }

    private async Task ReceiveLoopAsync(CancellationToken ct)
    {
        try
        {
            while (_stream is not null && await Framing.ReadAsync(_stream, ct) is { } packet)
            {
                if (!string.IsNullOrEmpty(packet.Id) && _pending.TryGetValue(packet.Id, out var pending)) pending.TrySetResult(packet);
                else EventReceived?.Invoke(packet);
            }
        }
        catch (Exception)
        {
            // Будь-яка помилка читання означає, що з’єднання більше непридатне.
        }
        foreach (var pending in _pending.Values) pending.TrySetException(new IOException("З’єднання із сервером втрачено."));
        // Подія розриву — і при обриві, і коли сервер закрив з’єднання штатно; але не коли ми самі відключаємось.
        if (!_disposed) EventReceived?.Invoke(Packet.Create("Disconnected", new ServerError("З’єднання із сервером втрачено.")));
    }

    public ValueTask DisposeAsync()
    {
        _disposed = true;
        _lifetime?.Cancel();
        _stream?.Dispose(); // shutdown() + closesocket()
        _lifetime?.Dispose();
        _writeGate.Dispose();
        return ValueTask.CompletedTask;
    }
}
