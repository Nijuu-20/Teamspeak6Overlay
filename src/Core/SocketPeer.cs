using System.Buffers.Binary;
using System.Net;
using System.Net.Sockets;
using System.Runtime.InteropServices;

namespace Teamspeak6Overlay.Core;

internal static class SocketPeer
{
    // Match the server end of this exact loopback connection before sending a stored key.
    // TCP_TABLE_OWNER_PID_CONNECTIONS, AF_INET, MIB_TCPROW_OWNER_PID (6 DWORDs).
    [DllImport("iphlpapi.dll")]
    private static extern uint GetExtendedTcpTable(nint table, ref int size, bool sort, int family, int tableClass, int reserved);

    public static async ValueTask<Stream> Connect(SocketsHttpConnectionContext context, CancellationToken token)
    {
        if (context.DnsEndPoint.Host != "127.0.0.1") throw new UnauthorizedAccessException();
        var socket = new Socket(AddressFamily.InterNetwork, SocketType.Stream, ProtocolType.Tcp) { NoDelay = true };
        try
        {
            await socket.ConnectAsync(IPAddress.Loopback, context.DnsEndPoint.Port, token).ConfigureAwait(false);
            var client = (IPEndPoint)socket.LocalEndPoint!;
            var server = (IPEndPoint)socket.RemoteEndPoint!;
            if (!TeamSpeakProcess.IsClientId(Owner(server.Port, client.Port)))
                throw new UnauthorizedAccessException("The local endpoint does not belong to TeamSpeak.");
            return new NetworkStream(socket, ownsSocket: true);
        }
        catch { socket.Dispose(); throw; }
    }

    private static int Owner(int serverPort, int clientPort)
    {
        int size = 0;
        GetExtendedTcpTable(0, ref size, false, 2, 4, 0);
        for (int attempt = 0; attempt < 3 && size is >= 4 and < 67108864; attempt++)
        {
            var ptr = Marshal.AllocHGlobal(size);
            try
            {
                uint code = GetExtendedTcpTable(ptr, ref size, false, 2, 4, 0);
                if (code == 122) continue;
                if (code != 0) break;
                int rows = Math.Min(Marshal.ReadInt32(ptr), (size - 4) / 24);
                for (int i = 0; i < rows; i++)
                {
                    var row = ptr + 4 + 24 * i;
                    if (Marshal.ReadInt32(row) == 5 &&
                        Marshal.ReadInt32(row, 4) == 0x0100007f && Marshal.ReadInt32(row, 12) == 0x0100007f &&
                        BinaryPrimitives.ReverseEndianness((ushort)Marshal.ReadInt16(row, 8)) == serverPort &&
                        BinaryPrimitives.ReverseEndianness((ushort)Marshal.ReadInt16(row, 16)) == clientPort)
                        return Marshal.ReadInt32(row, 20);
                }
            }
            finally { Marshal.FreeHGlobal(ptr); }
        }
        return -1;
    }
}
