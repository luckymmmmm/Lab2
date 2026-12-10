namespace LanChat.Contracts;

/// <summary>Один запис журналу викликів Winsock.</summary>
public sealed record WinsockLogEntry(DateTime Time, string Function, string Details, int ErrorCode)
{
    public bool IsError => ErrorCode != 0;
    public override string ToString() => $"{Time:HH:mm:ss.fff}  {Function,-16}{Details}";
}

/// <summary>Журнал викликів функцій Winsock (socket, bind, listen, accept, connect, send, recv, closesocket…).</summary>
public static class WinsockLog
{
    public const int MaxEntries = 1500;
    private static readonly object Gate = new();
    private static readonly Queue<WinsockLogEntry> Entries = new();

    /// <summary>Спрацьовує з будь-якого потоку.</summary>
    public static event Action<WinsockLogEntry>? Logged;

    public static IReadOnlyList<WinsockLogEntry> Snapshot()
    {
        lock (Gate) return Entries.ToList();
    }

    public static void Clear()
    {
        lock (Gate) Entries.Clear();
    }

    internal static void Write(string function, string details, int errorCode = 0)
    {
        var entry = new WinsockLogEntry(DateTime.Now, function, details, errorCode);
        lock (Gate)
        {
            Entries.Enqueue(entry);
            while (Entries.Count > MaxEntries) Entries.Dequeue();
        }
        try { Logged?.Invoke(entry); }
        catch (Exception) { /* помилка в обробнику журналу не повинна ламати мережу */ }
    }
}
