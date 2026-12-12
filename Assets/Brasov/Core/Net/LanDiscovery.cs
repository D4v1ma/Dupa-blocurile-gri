using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Net;
using System.Net.Sockets;
using System.Threading;

namespace Brasov.Net
{
    /// <summary>A server found on the local network.</summary>
    public sealed class LanServerInfo
    {
        public string name = "";
        public string address = "";
        public int port;
        public int players, maxPlayers;
        public bool dark;
        public int version;
        public double lastSeen;

        public bool Compatible => version == Protocol.Version;
        public string Key => address + ":" + port;
    }

    /// <summary>The UDP beacon packet: "DBG1", protocol version, port, players, capacity, dark flag, name.</summary>
    public static class LanPacket
    {
        static readonly byte[] Magic = { (byte)'D', (byte)'B', (byte)'G', (byte)'1' };

        public static byte[] Build(string name, int port, int players, int maxPlayers, bool dark)
        {
            var w = new NetWriter(96);
            foreach (var b in Magic) w.U8(b);
            w.I32(Protocol.Version).U16((ushort)port).U16((ushort)players).U16((ushort)maxPlayers).Bool(dark).Str(name, 64);
            return w.ToArray();
        }

        public static bool TryParse(byte[] data, int length, string fromAddress, out LanServerInfo info)
        {
            info = null;
            if (data == null || length < Magic.Length + 11) return false;
            for (int i = 0; i < Magic.Length; i++) if (data[i] != Magic[i]) return false;
            try
            {
                var r = new NetReader(data, Magic.Length, length - Magic.Length);
                info = new LanServerInfo
                {
                    version = r.I32(), port = r.U16(), players = r.U16(), maxPlayers = r.U16(), dark = r.Bool(), name = Protocol.CleanText(r.Str(64), 40),
                    address = fromAddress,
                };
                return info.port > 0;
            }
            catch (NetFormatException)
            {
                return false;
            }
        }
    }

    /// <summary>Announces a server on the LAN every two seconds.</summary>
    public sealed class LanBeacon : IDisposable
    {
        readonly UdpClient _udp;
        readonly IPEndPoint _target;
        readonly Func<byte[]> _packet;
        readonly Thread _thread;
        volatile bool _running = true;
        public float intervalSeconds = 2f;

        /// <param name="target">Broadcast address by default; tests use loopback.</param>
        public LanBeacon(int discoveryPort, Func<byte[]> packet, IPAddress target = null)
        {
            _packet = packet;
            _target = new IPEndPoint(target ?? IPAddress.Broadcast, discoveryPort);
            _udp = new UdpClient();
            _udp.EnableBroadcast = true;
            _thread = new Thread(Run) { IsBackground = true, Name = "LanBeacon" };
            _thread.Start();
        }

        void Run()
        {
            while (_running)
            {
                try
                {
                    var p = _packet();
                    _udp.Send(p, p.Length, _target);
                }
                catch (Exception)
                {
                    // No network: keep trying quietly.
                }
                for (int i = 0; i < (int)(intervalSeconds * 10) && _running; i++) Thread.Sleep(100);
            }
        }

        public void Dispose()
        {
            _running = false;
            try { _udp.Close(); } catch (Exception) { }
        }
    }

    /// <summary>Listens for beacons and keeps the list of servers seen in the last few seconds.</summary>
    public sealed class LanDiscovery : IDisposable
    {
        readonly UdpClient _udp;
        readonly Thread _thread;
        readonly Dictionary<string, LanServerInfo> _servers = new Dictionary<string, LanServerInfo>();
        readonly Stopwatch _clock = Stopwatch.StartNew();
        volatile bool _running = true;

        public int Port { get; }

        public LanDiscovery(int port = Protocol.DiscoveryPort)
        {
            _udp = new UdpClient();
            _udp.ExclusiveAddressUse = false;
            _udp.Client.SetSocketOption(SocketOptionLevel.Socket, SocketOptionName.ReuseAddress, true);
            _udp.Client.Bind(new IPEndPoint(IPAddress.Any, port));
            _udp.Client.ReceiveTimeout = 500;
            Port = ((IPEndPoint)_udp.Client.LocalEndPoint).Port;
            _thread = new Thread(Run) { IsBackground = true, Name = "LanDiscovery" };
            _thread.Start();
        }

        void Run()
        {
            var any = new IPEndPoint(IPAddress.Any, 0);
            while (_running)
            {
                try
                {
                    var data = _udp.Receive(ref any);
                    if (LanPacket.TryParse(data, data.Length, any.Address.ToString(), out var info))
                    {
                        info.lastSeen = _clock.Elapsed.TotalSeconds;
                        lock (_servers) _servers[info.Key] = info;
                    }
                }
                catch (SocketException)
                {
                    // Timeout: loop to check _running.
                }
                catch (ObjectDisposedException)
                {
                    break;
                }
            }
        }

        /// <summary>Servers heard from in the last <paramref name="maxAgeSeconds"/>, by name.</summary>
        public List<LanServerInfo> Servers(double maxAgeSeconds = 6)
        {
            double now = _clock.Elapsed.TotalSeconds;
            var list = new List<LanServerInfo>();
            lock (_servers)
                foreach (var s in _servers.Values)
                    if (now - s.lastSeen <= maxAgeSeconds) list.Add(s);
            list.Sort((a, b) => string.Compare(a.name, b.name, StringComparison.OrdinalIgnoreCase));
            return list;
        }

        public void Dispose()
        {
            _running = false;
            try { _udp.Close(); } catch (Exception) { }
        }
    }
}
