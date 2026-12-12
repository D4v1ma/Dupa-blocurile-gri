using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Net.Sockets;
using System.Security.Cryptography;
using System.Threading.Tasks;
using Brasov.Content;
using Brasov.Sim;
using Brasov.World;

namespace Brasov.Net
{
    public enum ClientStatus { Disconnected, Connecting, Handshaking, Connected, Rejected, Failed }

    public sealed class ConnectResult
    {
        public bool ok;
        /// <summary>Set when the server refused the login (null for network failures).</summary>
        public RejectReason? reject;
        public LocText message;
    }

    /// <summary>
    /// Another player as this client sees them. Keeps the last snapshots so the game can draw them a little in the past,
    /// between two known positions, which looks smooth even when packets arrive unevenly.
    /// Yaw is in degrees, clockwise from north (Unity's rotation around Y).
    /// </summary>
    public sealed class RemotePlayer
    {
        public const int BufferSize = 32;
        /// <summary>How far past the newest snapshot movement is extrapolated before the player just stops.</summary>
        public const double MaxExtrapolation = 0.25;
        /// <summary>Jumps longer than this between snapshots snap instead of gliding across town.</summary>
        public const float TeleportDistance = 60f;

        public readonly int id;
        public PlayerInfo info;
        public PlayerStateMsg latest;
        public bool hasState;
        public Emote lastEmote;
        /// <summary>Local time of the last emote (seconds, see <see cref="GameClient.LocalTime"/>), negative if none.</summary>
        public double emoteAt = -1;

        readonly double[] _t = new double[BufferSize];
        readonly PlayerStateMsg[] _s = new PlayerStateMsg[BufferSize];
        int _count, _head = -1;

        public RemotePlayer(PlayerInfo info)
        {
            this.info = info;
            id = info.id;
        }

        public string Name => info.name;
        public int SnapshotCount => _count;
        public double NewestTime => _count > 0 ? _t[_head] : double.NegativeInfinity;

        public void Push(double serverTime, PlayerStateMsg s)
        {
            if (_count > 0 && serverTime <= _t[_head]) return;
            _head = (_head + 1) % BufferSize;
            _t[_head] = serverTime;
            _s[_head] = s;
            if (_count < BufferSize) _count++;
            latest = s;
            hasState = true;
        }

        /// <summary>The state at server time <paramref name="t"/>: interpolated between snapshots, briefly extrapolated after the newest.</summary>
        public bool Sample(double t, out V3 pos, out float yaw, out float speed)
        {
            pos = default;
            yaw = speed = 0f;
            if (_count == 0) return false;
            int newest = _head;
            if (t >= _t[newest] || _count == 1)
            {
                var s = _s[newest];
                pos = s.pos;
                yaw = s.yaw;
                speed = s.speed;
                if (_count >= 2 && t > _t[newest])
                {
                    int prev = (newest - 1 + BufferSize) % BufferSize;
                    double span = _t[newest] - _t[prev];
                    var p0 = _s[prev].pos;
                    if (span > 1e-4 && span < 1.0 && DistSq(p0, s.pos) < TeleportDistance * TeleportDistance)
                    {
                        float k = (float)(Math.Min(t - _t[newest], MaxExtrapolation) / span);
                        pos = new V3(s.pos.x + (s.pos.x - p0.x) * k, s.pos.y + (s.pos.y - p0.y) * k, s.pos.z + (s.pos.z - p0.z) * k);
                    }
                }
                return true;
            }
            int b = newest;
            for (int i = 1; i < _count; i++)
            {
                int a = (b - 1 + BufferSize) % BufferSize;
                if (_t[a] <= t)
                {
                    var sa = _s[a];
                    var sb = _s[b];
                    float f = (float)((t - _t[a]) / Math.Max(1e-6, _t[b] - _t[a]));
                    if (DistSq(sa.pos, sb.pos) > TeleportDistance * TeleportDistance) f = 1f;
                    pos = new V3(Mathx.Lerp(sa.pos.x, sb.pos.x, f), Mathx.Lerp(sa.pos.y, sb.pos.y, f), Mathx.Lerp(sa.pos.z, sb.pos.z, f));
                    yaw = LerpAngle(sa.yaw, sb.yaw, f);
                    speed = Mathx.Lerp(sa.speed, sb.speed, f);
                    return true;
                }
                b = a;
            }
            var o = _s[b];
            pos = o.pos;
            yaw = o.yaw;
            speed = o.speed;
            return true;
        }

        static float DistSq(V3 a, V3 b)
        {
            float x = a.x - b.x, y = a.y - b.y, z = a.z - b.z;
            return x * x + y * y + z * z;
        }

        /// <summary>Interpolates angles in degrees the short way round.</summary>
        public static float LerpAngle(float a, float b, float t)
        {
            float d = ((b - a) % 360f + 540f) % 360f - 180f;
            float r = (a + d * t) % 360f;
            return r < 0f ? r + 360f : r;
        }
    }

    /// <summary>
    /// The online side of the game. Network I/O runs in the background; call <see cref="Poll"/> once per frame and
    /// every event is raised there, on the calling thread. Only <see cref="SendVoice"/> may be called from other threads.
    /// </summary>
    public sealed class GameClient : IDisposable
    {
        /// <summary>Other players are drawn this far in the past so there is a snapshot on both sides (2 server ticks).</summary>
        public const double InterpolationDelay = 0.13;

        public float connectTimeout = 8f;
        public float lostTimeout = 15f;
        public float pingInterval = 2f;

        FramedConnection _net;
        readonly Stopwatch _clock = Stopwatch.StartNew();
        readonly NetWriter _w = new NetWriter(2048);
        readonly object _sendLock = new object();
        double _lastHeard, _lastPing = double.NegativeInfinity, _lastState = double.NegativeInfinity;
        double _offset, _bestRtt = double.MaxValue, _worldAt;
        bool _haveOffset, _pongOffset, _callPending;
        WorldMsg _world;
        ushort _stateSeq;

        public ClientStatus Status { get; private set; }
        public WelcomeMsg Welcome { get; private set; }
        public int MyId => Welcome?.playerId ?? 0;
        public string MyName { get; private set; } = "";
        /// <summary>Dark content is on for this session (the server allows it and the player enabled it).</summary>
        public bool Dark => Welcome != null && Welcome.dark;
        public ProfileMsg Profile { get; private set; }
        public readonly Dictionary<int, RemotePlayer> Players = new Dictionary<int, RemotePlayer>();
        public readonly List<JobOffer> Offers = new List<JobOffer>();
        public readonly List<NewBuildingRecord> Construction = new List<NewBuildingRecord>();
        public readonly List<NewsItem> News = new List<NewsItem>();
        public int OnlineCount { get; private set; }
        public float PingMs { get; private set; }
        public LocText DisconnectReason { get; private set; }
        public bool IsConnected => Status == ClientStatus.Connected && _net != null && !_net.Closing;

        /// <summary>Seconds since this client was created.</summary>
        public double LocalTime => _clock.Elapsed.TotalSeconds;
        /// <summary>Estimated server clock (seconds since the server started).</summary>
        public double ServerTime => LocalTime + _offset;
        /// <summary>The time to sample <see cref="RemotePlayer"/>s at.</summary>
        public double RenderTime => ServerTime - InterpolationDelay;

        public int CallId { get; private set; }
        public string CallPeer { get; private set; } = "";
        public CallStatus CallState { get; private set; } = CallStatus.Ended;
        public CallIncomingMsg IncomingCall { get; private set; }
        public bool InCall => CallId != 0 && CallState == CallStatus.Connected;
        public bool Calling => _callPending || (CallId != 0 && CallState == CallStatus.Ringing && IncomingCall == null);

        public event Action<LocText> Disconnected;
        public event Action<RemotePlayer> PlayerJoined, PlayerLeft, PlayerInfoChanged;
        public event Action<ChatMsg> ChatReceived;
        public event Action<CallIncomingMsg> CallIncoming;
        public event Action<CallStatusMsg> CallStatusChanged;
        public event Action<VoiceMsg> VoiceReceived;
        public event Action<SmsMsg> SmsReceived;
        public event Action JobBoardChanged;
        public event Action<JobResultMsg> JobResult;
        public event Action<ProfileMsg> ProfileChanged;
        public event Action<NoticeMsg> NoticeReceived;
        public event Action<CrimeAlertMsg> CrimeAlert;
        public event Action<RemotePlayer, Emote> EmoteReceived;
        public event Action<NewsMsg> NewsReceived;
        public event Action<ConstructionMsg> ConstructionChanged;
        public event Action<WorldMsg> WorldChanged;

        static LocText L(string en, string ro) => new LocText(en, ro);

        /// <summary>The shared world clock, advanced locally between server updates.</summary>
        public GameTime WorldTime
        {
            get
            {
                if (_world == null) return Welcome != null ? Welcome.Time : default;
                return new GameTime(_world.day, (float)(_world.minute + (LocalTime - _worldAt) * _world.timeScale));
            }
        }

        public float TimeScale => _world?.timeScale ?? GameTime.DefaultMinutesPerSecond;
        public int WorldLogin => _world?.login ?? 0;

        /// <summary>A new random player key. Keep it with the player's settings: it proves the name is theirs on every server.</summary>
        public static string NewToken()
        {
            var b = new byte[18];
            using (var rng = RandomNumberGenerator.Create()) rng.GetBytes(b);
            return Convert.ToBase64String(b).Replace('+', '-').Replace('/', '_');
        }

        // ------------------------------------------------------------------------------------------------
        // Connecting
        // ------------------------------------------------------------------------------------------------

        public async Task<ConnectResult> ConnectAsync(string host, int port, HelloMsg hello)
        {
            if (Status == ClientStatus.Connecting || Status == ClientStatus.Handshaking || IsConnected)
                throw new InvalidOperationException("Already connected or connecting.");
            Reset();
            Status = ClientStatus.Connecting;
            MyName = hello.name;
            var tcp = new TcpClient();
            try
            {
                var connect = tcp.ConnectAsync(host, port);
                var finished = await Task.WhenAny(connect, Task.Delay(TimeSpan.FromSeconds(connectTimeout)));
                if (finished != connect)
                {
                    _ = connect.ContinueWith(t => { var ignored = t.Exception; }, TaskContinuationOptions.OnlyOnFaulted);
                    tcp.Close();
                    return Fail(L("The server does not answer.", "Serverul nu răspunde."));
                }
                await connect;
            }
            catch (Exception e)
            {
                tcp.Close();
                return Fail(L("Could not connect: " + e.Message, "Conectarea a eșuat: " + e.Message));
            }

            _net = new FramedConnection(tcp);
            _net.Start();
            Status = ClientStatus.Handshaking;
            Send(MsgType.Hello, hello.Write);
            double deadline = LocalTime + connectTimeout;
            while (LocalTime < deadline)
            {
                while (_net.Incoming.TryDequeue(out var m))
                {
                    try
                    {
                        var r = new NetReader(m.payload);
                        if (m.type == MsgType.Welcome)
                        {
                            OnWelcome(WelcomeMsg.Read(r));
                            return new ConnectResult { ok = true, message = L("Connected.", "Conectat.") };
                        }
                        if (m.type == MsgType.Reject)
                        {
                            var rej = RejectMsg.Read(r);
                            _net.Close("rejected");
                            Status = ClientStatus.Rejected;
                            DisconnectReason = rej.message;
                            return new ConnectResult { reject = rej.reason, message = rej.message };
                        }
                    }
                    catch (NetFormatException e)
                    {
                        _net.Close("bad data");
                        return Fail(L("Bad data from the server: " + e.Message, "Date greșite de la server: " + e.Message));
                    }
                }
                if (_net.Closed) return Fail(L("The server closed the connection.", "Serverul a închis conexiunea."));
                await Task.Delay(10);
            }
            _net.Close("handshake timeout");
            return Fail(L("The server did not reply in time.", "Serverul nu a răspuns la timp."));
        }

        ConnectResult Fail(LocText why)
        {
            Status = ClientStatus.Failed;
            DisconnectReason = why;
            return new ConnectResult { message = why };
        }

        void Reset()
        {
            _net = null;
            Welcome = null;
            Profile = null;
            _world = null;
            Players.Clear();
            Offers.Clear();
            Construction.Clear();
            News.Clear();
            _haveOffset = _pongOffset = _callPending = false;
            _bestRtt = double.MaxValue;
            _lastPing = _lastState = double.NegativeInfinity;
            ClearCall(CallStatus.Ended);
            DisconnectReason = default;
        }

        void OnWelcome(WelcomeMsg w)
        {
            Welcome = w;
            Profile = w.profile;
            foreach (var p in w.players)
                if (p.id != w.playerId) Players[p.id] = new RemotePlayer(p);
            _world = new WorldMsg { day = w.day, minute = w.minute, timeScale = w.timeScale, login = w.login, online = w.players.Count + 1 };
            _worldAt = LocalTime;
            OnlineCount = _world.online;
            _lastHeard = LocalTime;
            Status = ClientStatus.Connected;
        }

        /// <summary>Leaves politely. No <see cref="Disconnected"/> event is raised.</summary>
        public void Disconnect()
        {
            if (_net != null && !_net.Closing)
            {
                lock (_sendLock)
                {
                    _w.Clear();
                    _net.SendAndClose(Protocol.Frame(MsgType.Bye, _w), "left");
                }
            }
            if (Status == ClientStatus.Connected || Status == ClientStatus.Handshaking || Status == ClientStatus.Connecting) Status = ClientStatus.Disconnected;
            ClearCall(CallStatus.Ended);
        }

        public void Dispose() => Disconnect();

        void Drop(LocText why)
        {
            if (Status != ClientStatus.Connected) return;
            Status = ClientStatus.Disconnected;
            DisconnectReason = why;
            _net?.Close("dropped");
            ClearCall(CallStatus.Ended);
            Disconnected?.Invoke(why);
        }

        // ------------------------------------------------------------------------------------------------
        // Receiving
        // ------------------------------------------------------------------------------------------------

        /// <summary>Handles everything that arrived. Call once per frame.</summary>
        public void Poll()
        {
            if (_net == null || Status != ClientStatus.Connected) return;
            int budget = 4000;
            while (budget-- > 0 && _net.Incoming.TryDequeue(out var m))
            {
                _lastHeard = LocalTime;
                try { Handle(m.type, new NetReader(m.payload)); }
                catch (NetFormatException e)
                {
                    Drop(L("Bad data from the server: " + e.Message, "Date greșite de la server: " + e.Message));
                    return;
                }
                if (Status != ClientStatus.Connected) return;
            }
            if (_net.Closed && _net.Incoming.IsEmpty)
            {
                Drop(L("The connection to the server was lost.", "Conexiunea cu serverul s-a pierdut."));
                return;
            }
            if (LocalTime - _lastHeard > lostTimeout)
            {
                Drop(L("The server stopped responding.", "Serverul nu mai răspunde."));
                return;
            }
            if (LocalTime - _lastPing >= pingInterval)
            {
                _lastPing = LocalTime;
                float now = (float)LocalTime;
                Send(MsgType.Ping, w => w.F32(now));
            }
        }

        void Handle(MsgType type, NetReader r)
        {
            switch (type)
            {
                case MsgType.PlayerJoined:
                {
                    var info = PlayerInfo.Read(r);
                    if (info.id == MyId) break;
                    var p = new RemotePlayer(info);
                    Players[info.id] = p;
                    PlayerJoined?.Invoke(p);
                    break;
                }
                case MsgType.PlayerLeft:
                {
                    int id = r.I32();
                    if (Players.TryGetValue(id, out var p))
                    {
                        Players.Remove(id);
                        PlayerLeft?.Invoke(p);
                    }
                    break;
                }
                case MsgType.PlayerInfo:
                {
                    var info = PlayerInfo.Read(r);
                    if (Players.TryGetValue(info.id, out var p))
                    {
                        p.info = info;
                        PlayerInfoChanged?.Invoke(p);
                    }
                    break;
                }
                case MsgType.PlayerStates: OnStates(StatesMsg.Read(r)); break;
                case MsgType.ChatMsg: ChatReceived?.Invoke(ChatMsg.Read(r)); break;
                case MsgType.CallIncoming:
                {
                    var m = CallIncomingMsg.Read(r);
                    IncomingCall = m;
                    CallId = m.callId;
                    CallPeer = m.from;
                    CallState = CallStatus.Ringing;
                    CallIncoming?.Invoke(m);
                    break;
                }
                case MsgType.CallStatus: OnCallStatus(CallStatusMsg.Read(r)); break;
                case MsgType.VoiceRelay:
                {
                    var v = VoiceMsg.Read(r);
                    if (InCall && v.callId == CallId) VoiceReceived?.Invoke(v);
                    break;
                }
                case MsgType.SmsMsg: SmsReceived?.Invoke(SmsMsg.Read(r)); break;
                case MsgType.JobBoard:
                {
                    var m = JobBoardMsg.Read(r);
                    Offers.Clear();
                    Offers.AddRange(m.offers);
                    JobBoardChanged?.Invoke();
                    break;
                }
                case MsgType.JobResult: JobResult?.Invoke(JobResultMsg.Read(r)); break;
                case MsgType.Profile:
                    Profile = ProfileMsg.Read(r);
                    ProfileChanged?.Invoke(Profile);
                    break;
                case MsgType.World:
                    _world = WorldMsg.Read(r);
                    _worldAt = LocalTime;
                    OnlineCount = _world.online;
                    WorldChanged?.Invoke(_world);
                    break;
                case MsgType.Pong: OnPong(r.F32(), r.F64()); break;
                case MsgType.Notice: NoticeReceived?.Invoke(NoticeMsg.Read(r)); break;
                case MsgType.Kicked: Drop(r.Loc()); break;
                case MsgType.CrimeAlert: CrimeAlert?.Invoke(CrimeAlertMsg.Read(r)); break;
                case MsgType.EmoteRelay:
                {
                    int id = r.I32();
                    var e = (Emote)Math.Min((int)r.U8(), (int)Emote.Cheer);
                    if (Players.TryGetValue(id, out var p))
                    {
                        p.lastEmote = e;
                        p.emoteAt = LocalTime;
                        EmoteReceived?.Invoke(p, e);
                    }
                    break;
                }
                case MsgType.News:
                {
                    var m = NewsMsg.Read(r);
                    foreach (var n in m.items)
                    {
                        News.RemoveAll(x => x.id == n.id);
                        News.Add(n);
                    }
                    if (News.Count > 50) News.RemoveRange(0, News.Count - 50);
                    NewsReceived?.Invoke(m);
                    break;
                }
                case MsgType.Construction:
                {
                    var m = ConstructionMsg.Read(r);
                    m.ApplyTo(Construction);
                    ConstructionChanged?.Invoke(m);
                    break;
                }
                // Messages from newer servers are skipped.
            }
        }

        void OnStates(StatesMsg m)
        {
            if (!_haveOffset)
            {
                _offset = m.serverTime - LocalTime;
                _haveOffset = true;
            }
            foreach (var s in m.states)
            {
                if (s.id == MyId) continue;
                if (Players.TryGetValue(s.id, out var p)) p.Push(m.serverTime, s);
            }
        }

        void OnPong(float sentAt, double serverTime)
        {
            double rtt = Math.Max(0.0, LocalTime - sentAt);
            PingMs = PingMs <= 0f ? (float)(rtt * 1000.0) : Mathx.Lerp(PingMs, (float)(rtt * 1000.0), 0.3f);
            double sample = serverTime + rtt * 0.5 - LocalTime;
            if (!_pongOffset)
            {
                _offset = sample;
                _pongOffset = _haveOffset = true;
            }
            else if (rtt <= _bestRtt * 1.5 + 0.005)
            {
                // Replies that took longer than usual say little about the clock: trust the quick ones.
                _offset += (sample - _offset) * 0.25;
            }
            _bestRtt = Math.Min(_bestRtt, rtt);
        }

        void OnCallStatus(CallStatusMsg m)
        {
            _callPending = false;
            switch (m.status)
            {
                case CallStatus.Ringing:
                    CallId = m.callId;
                    CallPeer = m.peer;
                    CallState = CallStatus.Ringing;
                    IncomingCall = null;
                    break;
                case CallStatus.Connected:
                    CallId = m.callId;
                    CallPeer = m.peer;
                    CallState = CallStatus.Connected;
                    IncomingCall = null;
                    break;
                default:
                    // Ended, declined, busy, offline...: a reply to a call that never started has id 0.
                    if (m.callId == CallId || CallId == 0)
                    {
                        CallId = 0;
                        CallState = m.status;
                        IncomingCall = null;
                    }
                    break;
            }
            CallStatusChanged?.Invoke(m);
        }

        void ClearCall(CallStatus state)
        {
            CallId = 0;
            CallState = state;
            IncomingCall = null;
            _callPending = false;
        }

        // ------------------------------------------------------------------------------------------------
        // Sending
        // ------------------------------------------------------------------------------------------------

        void Send(MsgType type, Action<NetWriter> write)
        {
            var net = _net;
            if (net == null || net.Closing) return;
            lock (_sendLock)
            {
                _w.Clear();
                write?.Invoke(_w);
                net.Send(Protocol.Frame(type, _w));
            }
        }

        /// <summary>Sends the local player's state, at most <see cref="Protocol.StateRate"/> times a second. Returns true if it went out.</summary>
        public bool SendState(PlayerStateMsg s, bool force = false)
        {
            if (!IsConnected) return false;
            double now = LocalTime;
            if (!force && now - _lastState < 1.0 / Protocol.StateRate - 0.002) return false;
            _lastState = now;
            s.seq = _stateSeq++;
            Send(MsgType.State, w => s.Write(w, false));
            return true;
        }

        public void SendChat(string text)
        {
            text = Protocol.CleanText(text, Protocol.MaxChatChars);
            if (text.Length > 0) Send(MsgType.Chat, w => w.Str(text, 1024));
        }

        /// <summary>Calls another player by name. False if a call is already going on.</summary>
        public bool Call(string name)
        {
            if (!IsConnected || CallId != 0 || _callPending || string.IsNullOrWhiteSpace(name)) return false;
            _callPending = true;
            CallPeer = name.Trim();
            CallState = CallStatus.Ringing;
            Send(MsgType.CallStart, w => w.Str(name.Trim(), Protocol.MaxNameBytes));
            return true;
        }

        public void AnswerCall(bool accept)
        {
            var call = IncomingCall;
            if (call == null) return;
            Send(MsgType.CallAnswer, w => w.I32(call.callId).Bool(accept));
            if (!accept) ClearCall(CallStatus.Declined);
        }

        public void HangUp()
        {
            if (CallId == 0) { _callPending = false; return; }
            int id = CallId;
            Send(MsgType.CallHangup, w => w.I32(id));
            ClearCall(CallStatus.Ended);
        }

        /// <summary>Sends one 20 ms voice frame (µ-law). Safe to call from the microphone or audio thread.</summary>
        public void SendVoice(ushort seq, byte[] mulaw)
        {
            var net = _net;
            int call = CallId;
            if (net == null || net.Closing || call == 0 || CallState != CallStatus.Connected || mulaw == null) return;
            var w = new NetWriter(mulaw.Length + 16);
            new VoiceMsg { callId = call, seq = seq, codec = 0, data = mulaw }.Write(w);
            net.Send(Protocol.Frame(MsgType.Voice, w));
        }

        public void SendSms(string to, string text)
        {
            text = Protocol.CleanText(text, Protocol.MaxSmsChars);
            if (text.Length == 0 || string.IsNullOrWhiteSpace(to)) return;
            var m = new SmsMsg { from = MyName, to = to.Trim(), text = text };
            Send(MsgType.Sms, m.Write);
        }

        public void ClaimJob(int offerId) => Send(MsgType.JobClaim, w => w.I32(offerId));

        /// <summary>Reports a finished task: a board offer (offerId) or a task of the player's own job (offerId 0, jobId set).</summary>
        public void FinishJob(int offerId, string jobId, float quality, float km, bool late)
        {
            var m = new JobDoneMsg { offerId = offerId, jobId = jobId ?? "", quality = quality, km = km, late = late };
            Send(MsgType.JobDone, m.Write);
        }

        public void Hire(string jobId) => Send(MsgType.Hire, w => w.Str(jobId ?? "", 32));
        public void QuitJob() => Send(MsgType.Hire, w => w.Str("", 32));
        public void TakeCourse(string courseId) => Send(MsgType.Course, w => w.Str(courseId, 64));
        public void Buy(string itemId, int count = 1) => Send(MsgType.Purchase, w => w.Str(itemId, 64).I32(count));
        public void Consume(string itemId) => Send(MsgType.Consume, w => w.Str(itemId, 64));

        public void Transfer(string to, long amount, string note = "")
        {
            var m = new TransferMsg { to = to, amount = amount, note = note ?? "" };
            Send(MsgType.Transfer, m.Write);
        }

        /// <summary>Optional dark content: the server ignores this unless both sides enabled it.</summary>
        public void ReportCrime(CrimeMsg m)
        {
            if (Dark) Send(MsgType.Crime, m.Write);
        }

        public void Arrest(int playerId)
        {
            if (Dark) Send(MsgType.Arrest, w => w.I32(playerId));
        }

        public void SendEmote(Emote e) => Send(MsgType.Emote, w => w.U8((byte)e));

        public RemotePlayer FindPlayer(string name)
        {
            foreach (var p in Players.Values)
                if (string.Equals(p.Name, name, StringComparison.OrdinalIgnoreCase)) return p;
            return null;
        }

        public JobOffer MyOffer()
        {
            foreach (var o in Offers) if (o.claimedBy == MyId && MyId != 0) return o;
            return null;
        }
    }
}
