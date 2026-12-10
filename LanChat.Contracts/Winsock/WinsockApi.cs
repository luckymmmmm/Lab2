using System.Runtime.InteropServices;
using System.Text;

namespace LanChat.Contracts;

/// <summary>Ініціалізація бібліотеки Winsock (WSAStartup / WSACleanup) — один раз на процес.</summary>
public static unsafe class WinsockApi
{
    private static readonly object Gate = new();
    private static bool _started;

    /// <summary>Версія Winsock, яку повернув WSAStartup, наприклад «2.2».</summary>
    public static string Version { get; private set; } = "—";

    /// <summary>Опис реалізації Winsock із структури WSADATA.</summary>
    public static string Description { get; private set; } = "";

    public static string Summary => _started ? $"Winsock {Version}" : "Winsock не ініціалізовано";

    /// <summary>Викликає WSAStartup(MAKEWORD(2,2)). Безпечно викликати багаторазово.</summary>
    public static void Startup()
    {
        lock (Gate)
        {
            if (_started) return;
            // WSADATA має різний розклад у x86 та x64, тому беремо запас і читаємо лише потрібні поля.
            var buffer = new byte[1024];
            int result;
            fixed (byte* data = buffer) result = WinsockNative.WSAStartup(0x0202, (IntPtr)data);
            if (result != 0)
            {
                WinsockLog.Write("WSAStartup()", $"помилка {result}", result);
                throw new System.Net.Sockets.SocketException(result);
            }

            Version = $"{buffer[0]}.{buffer[1]}"; // wVersion: молодший байт — major, старший — minor
            var descriptionOffset = IntPtr.Size == 8 ? 16 : 4;
            var length = Array.IndexOf(buffer, (byte)0, descriptionOffset) - descriptionOffset;
            Description = length > 0 ? Encoding.ASCII.GetString(buffer, descriptionOffset, Math.Min(length, 256)) : "";
            _started = true;
            WinsockLog.Write("WSAStartup()", $"запитано 2.2, отримано {Version}" + (Description.Length > 0 ? $" — {Description}" : ""));
            AppDomain.CurrentDomain.ProcessExit += (_, _) => Cleanup();
        }
    }

    private static void Cleanup()
    {
        lock (Gate)
        {
            if (!_started) return;
            _started = false;
            WinsockNative.WSACleanup();
            WinsockLog.Write("WSACleanup()", "бібліотеку Winsock звільнено");
        }
    }
}
