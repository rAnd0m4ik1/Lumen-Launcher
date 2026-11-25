using System.Net;
using System.Net.Sockets;
using System.Text;

namespace CraftDeck.Services;

public readonly record struct LanWorld(string Motd, IPAddress Address, int Port);

/// <summary>
/// Minecraft hosts running "Open to LAN" repeat an announcement to multicast 224.0.2.60:4445
/// every 1.5 s, so listening there lists those worlds without typing any address.
/// Same wire format as XMCL's lan.ts: [MOTD]name[/MOTD][AD]port[/AD].
/// </summary>
public static class LanWorlds
{
    private static readonly TimeSpan Fresh = TimeSpan.FromSeconds(10);

    private static readonly object Gate = new();
    private static readonly Dictionary<(IPAddress, int), (string Motd, DateTime Seen)> Found = new();
    private static List<LanWorld> _worlds = new();
    private static Socket? _sock;
    private static CancellationTokenSource? _cts;

    public static IReadOnlyList<LanWorld> Worlds => _worlds;

    public static void Start()
    {
        lock (Gate)
        {
            if (_sock != null) return;
            var sock = new Socket(AddressFamily.InterNetwork, SocketType.Dgram, ProtocolType.Udp);
            try
            {
                sock.SetSocketOption(SocketOptionLevel.Socket, SocketOptionName.ReuseAddress, true);
                sock.Bind(new IPEndPoint(IPAddress.Any, 4445));
                sock.SetSocketOption(SocketOptionLevel.IP, SocketOptionName.AddMembership,
                                     new MulticastOption(IPAddress.Parse("224.0.2.60")));
            }
            catch
            {
                sock.Dispose();
                return;
            }
            _sock = sock;
            _cts = new CancellationTokenSource();
            _ = Task.Run(() => ReceiveLoop(sock, _cts.Token));
            _ = Task.Run(() => PruneLoop(_cts.Token));
        }
    }

    public static void Stop()
    {
        lock (Gate)
        {
            _cts?.Cancel();
            _sock?.Dispose();
            _sock = null;
            _cts = null;
            Found.Clear();
            _worlds = new();
        }
    }

    private static async Task ReceiveLoop(Socket sock, CancellationToken ct)
    {
        var buf = new byte[1024];
        EndPoint remote = new IPEndPoint(IPAddress.Any, 0);
        while (!ct.IsCancellationRequested)
        {
            int n;
            IPEndPoint from;
            try
            {
                var got = await sock.ReceiveFromAsync(buf, remote, ct).ConfigureAwait(false);
                n = got.ReceivedBytes;
                from = (IPEndPoint)got.RemoteEndPoint;
            }
            catch (OperationCanceledException)
            {
                return;
            }
            catch (ObjectDisposedException)
            {
                return;
            }
            catch (SocketException)
            {
                continue;
            }

            if (!TryRead(Encoding.UTF8.GetString(buf, 0, n), out var motd, out var port)) continue;
            var ip = from.Address;
            lock (Gate) Found[(ip, port)] = (motd, DateTime.UtcNow);
            Rebuild();
        }
    }

    private static bool TryRead(string text, out string motd, out int port)
    {
        motd = "";
        port = 0;
        var a = text.IndexOf("[MOTD]", StringComparison.Ordinal);
        var b = text.IndexOf("[/MOTD]", StringComparison.Ordinal);
        var c = text.IndexOf("[AD]", StringComparison.Ordinal);
        var d = text.IndexOf("[/AD]", StringComparison.Ordinal);
        if (a < 0 || b <= a || c < 0 || d <= c) return false;
        motd = text[(a + 6)..b];
        return int.TryParse(text[(c + 4)..d], out port) && port > 0 && port < 65536;
    }

    private static async Task PruneLoop(CancellationToken ct)
    {
        while (!ct.IsCancellationRequested)
        {
            try { await Task.Delay(2000, ct).ConfigureAwait(false); }
            catch { return; }
            PruneStale();
        }
    }

    private static void PruneStale()
    {
        var changed = false;
        lock (Gate)
        {
            foreach (var (key, (_, seen)) in Found.ToList())
            {
                if (DateTime.UtcNow - seen > Fresh)
                {
                    Found.Remove(key);
                    changed = true;
                }
            }
        }
        if (changed) Rebuild();
    }

    private static void Rebuild()
    {
        lock (Gate)
        {
            _worlds = Found.Select(kv => new LanWorld(kv.Value.Motd, kv.Key.Item1, kv.Key.Item2))
                           .OrderBy(w => w.Motd, StringComparer.OrdinalIgnoreCase)
                           .ToList();
        }
    }
}
