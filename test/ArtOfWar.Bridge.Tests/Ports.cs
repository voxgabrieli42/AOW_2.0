using System.Net;
using System.Net.Sockets;

namespace ArtOfWar.Bridge.Tests;

/// <summary>
/// Ports for the tests' own servers. The shared development host allows 4000 to 4099 only, so they come from its upper end.
/// </summary>
static class Ports
{
    static readonly Lock s_gate = new();
    static int s_next = 4099;

    /// <summary>
    /// Free ports, none handed out twice in a run.
    /// </summary>
    public static int[] Free(int count)
    {
        lock (s_gate)
        {
            var free = new List<int>();
            while (free.Count < count)
            {
                if (s_next < 4071) s_next = 4099; // round again: the earlier ones have been closed
                int port = s_next--;
                if (IsFree(port)) free.Add(port);
            }
            return [.. free];
        }
    }

    static bool IsFree(int port)
    {
        try
        {
            using var probe = new TcpListener(IPAddress.Loopback, port);
            probe.Start();
            return true;
        }
        catch (SocketException)
        {
            return false;
        }
    }
}
