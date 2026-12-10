using System.Runtime.InteropServices;

namespace LanChat.Contracts;

/// <summary>Прямі виклики функцій бібліотеки Winsock 2 (ws2_32.dll).</summary>
internal static unsafe class WinsockNative
{
    private const string Lib = "ws2_32.dll";

    public const int AF_INET = 2;
    public const int SOCK_STREAM = 1;
    public const int IPPROTO_TCP = 6;
    public const int TCP_NODELAY = 1;
    public const int SD_BOTH = 2;
    public const int SOCKET_ERROR = -1;
    public const int SockAddrSize = 16;
    public static readonly nuint InvalidSocket = nuint.MaxValue; // INVALID_SOCKET = (SOCKET)(~0)

    /// <summary>struct sockaddr_in (16 байтів).</summary>
    [StructLayout(LayoutKind.Sequential)]
    public struct SockAddrIn
    {
        public short Family;
        public ushort Port;   // у мережевому порядку байтів
        public uint Addr;     // IPv4 у мережевому порядку байтів
        public long Zero;
    }

    /// <summary>struct hostent.</summary>
    [StructLayout(LayoutKind.Sequential)]
    public struct HostEnt
    {
        public IntPtr Name;
        public IntPtr Aliases;
        public short AddrType;
        public short Length;
        public IntPtr AddrList;
    }

    [DllImport(Lib, SetLastError = true)] public static extern int WSAStartup(ushort versionRequested, IntPtr wsaData);
    [DllImport(Lib, SetLastError = true)] public static extern int WSACleanup();
    [DllImport(Lib, SetLastError = true)] public static extern nuint socket(int af, int type, int protocol);
    [DllImport(Lib, SetLastError = true)] public static extern int bind(nuint s, ref SockAddrIn name, int namelen);
    [DllImport(Lib, SetLastError = true)] public static extern int listen(nuint s, int backlog);
    [DllImport(Lib, SetLastError = true)] public static extern nuint accept(nuint s, out SockAddrIn addr, ref int addrlen);
    [DllImport(Lib, SetLastError = true)] public static extern int connect(nuint s, ref SockAddrIn name, int namelen);
    [DllImport(Lib, SetLastError = true)] public static extern int send(nuint s, byte* buf, int len, int flags);
    [DllImport(Lib, SetLastError = true)] public static extern int recv(nuint s, byte* buf, int len, int flags);
    [DllImport(Lib, SetLastError = true)] public static extern int shutdown(nuint s, int how);
    [DllImport(Lib, SetLastError = true)] public static extern int closesocket(nuint s);
    [DllImport(Lib, SetLastError = true)] public static extern int setsockopt(nuint s, int level, int optname, ref int optval, int optlen);
    [DllImport(Lib, SetLastError = true)] public static extern IntPtr gethostbyname([MarshalAs(UnmanagedType.LPStr)] string name);
}
