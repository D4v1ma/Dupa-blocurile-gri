using System;
using System.Collections.Concurrent;
using System.Collections.Generic;
using System.Diagnostics;
using System.Net;
using System.Net.Sockets;
using System.Threading;
using System.Threading.Tasks;
using Brasov.Content;
using Brasov.Jobs;
using Brasov.Sim;
using Brasov.World;

namespace Brasov.Net
{
    public sealed class ServerConfig
    {
        public string name = "Server Brașov";
        public string motd = "Bine ați venit în Brașov! / Welcome to Brașov!";
        public int port = Protocol.DefaultPort;
        public int maxPlayers = 32;
        /// <summary>Allows the optional dark content (crime, gangs, wanted levels) for players who also enabled it.</summary>
        public bool darkContent;
        public string dataDir = "brasov-server-data";
        public int seed = 1907;
        public float timeScale = GameTime.DefaultMinutesPerSecond;
        public float tickRate = 15f;
        public float autosaveSeconds = 60f;
        /// <summary>A player login advances construction at most this often, so busy servers don't fill up with cranes.</summary>
        public float constructionCooldownSeconds = 600f;
        /// <summary>Board tasks finished faster than distance / this speed are rejected.</summary>
        public float maxTravelSpeed = 70f;
        /// <summary>Minimum seconds between locally generated (station/shift) tasks.</summary>
        public float localTaskSeconds = 12f;
        public float idleTimeoutSeconds = 30f;
        public float handshakeSeconds = 10f;
        public float ringSeconds = 30f;
        public int baseOffers = 6;
        public bool lanBeacon = true;
        public int discoveryPort = Protocol.DiscoveryPort;
        /// <summary>Where beacons go (broadcast when null).</summary>
        public IPAddress beaconTarget;
    }

    /// <summary>
    /// The online world. Network I/O runs on background tasks; all game state lives on one tick thread,
    /// fed through queues, so there are no locks around money or jobs.
    /// </summary>
    public sealed class GameServer : IDisposable
    {
        sealed class Conn
        {
            public readonly FramedConnection net;
            public int id;
            public bool authed;
            public PlayerProfile profile;
            public PlayerInfo info;
            public bool dark;
            public double connectedAt, lastHeard;
            public bool hasState;
            public PlayerStateMsg state;
            public int callId;
            public double lastLocalTask = -1e9, lastCrime = -1e9, lastEmote = -1e9;
            public float wantedTimer;
            public float chatTokens = 5f;
            public int voiceFrames;
            public double voiceWindow;

            public bool replaced;

            public Conn(FramedConnection net) { this.net = net; }
            /// <summary>True as soon as the connection is closing: it gets no more messages and is no longer "online".</summary>
            public bool Closed => net.Closing;
            public string Name => info?.name ?? net.Remote;
        }

        sealed class Call
        {
            public int id;
            public Conn caller, callee;
            public bool connected;
            public double started;
        }

        static readonly RouteStyle[] BoardRoutes = { RouteStyle.PickupDropoff, RouteStyle.Passengers, RouteStyle.Mail, RouteStyle.Showing };

        public readonly ServerConfig config;
        readonly ServerStore _store;
        readonly CityLayout _city;
        readonly ConcurrentQueue<Conn> _pending = new ConcurrentQueue<Conn>();
        readonly ConcurrentQueue<Action> _actions = new ConcurrentQueue<Action>();
        readonly List<Conn> _conns = new List<Conn>();
        readonly Dictionary<int, Call> _calls = new Dictionary<int, Call>();
        readonly List<JobOffer> _offers = new List<JobOffer>();
        readonly Dictionary<int, double> _claimedAt = new Dictionary<int, double>();
        readonly List<NewsItem> _news = new List<NewsItem>();
        readonly NetWriter _w = new NetWriter(8192);
        readonly Rng _rng = new Rng(Environment.TickCount);
        List<JobDef> _boardJobs;
        TcpListener _listener;
        Thread _thread;
        LanBeacon _beacon;
        WorldSave _world;
        volatile bool _running, _stopRequested;
        double _time;
        double _lastConstruction = double.NegativeInfinity;
        float _saveTimer, _worldTimer, _boardTimer;
        int _nextId = 1, _nextCall = 1, _nextOffer = 1, _newsCount;
        bool _boardDirty;
        volatile string[] _names = new string[0];
        volatile int _online;

        /// <summary>Log lines (raised on server threads).</summary>
        public event Action<string> Log;

        public int Port { get; private set; }
        public bool Running => _running;
        public string[] OnlinePlayers => _names;
        public int OnlineCount => _online;
        public GameTime WorldTime { get; private set; }
        public int WorldLogin => _world?.login ?? 0;
        public int OfferCount { get; private set; }

        public GameServer(ServerConfig config, CityLayout city = null, ServerStore store = null)
        {
            this.config = config ?? new ServerConfig();
            _city = city;
            _store = store ?? new ServerStore(this.config.dataDir);
            _store.log = Info;
        }

        void Info(string line)
        {
            try { Log?.Invoke(line); } catch (Exception) { }
        }

        static long Now() => DateTimeOffset.UtcNow.ToUnixTimeSeconds();
        static LocText L(string en, string ro) => new LocText(en, ro);

        // ------------------------------------------------------------------------------------------------
        // Lifecycle
        // ------------------------------------------------------------------------------------------------

        public void Start()
        {
            if (_running) return;
            _world = _store.LoadWorld(config.seed, DateTime.Now);
            if (_world.seed != config.seed) Info($"Warning: the saved world uses seed {_world.seed}, the server was started with {config.seed}.");
            WorldTime = new GameTime(_world.day, _world.minute);
            _listener = new TcpListener(IPAddress.Any, config.port);
            _listener.Start();
            Port = ((IPEndPoint)_listener.LocalEndpoint).Port;
            _running = true;
            _stopRequested = false;
            Task.Run(AcceptLoop);
            _thread = new Thread(Loop) { IsBackground = true, Name = "BrasovServer" };
            _thread.Start();
            if (config.lanBeacon)
            {
                try { _beacon = new LanBeacon(config.discoveryPort, () => LanPacket.Build(config.name, Port, _online, config.maxPlayers, config.darkContent), config.beaconTarget); }
                catch (Exception e) { Info("LAN announcements disabled: " + e.Message); }
            }
            Info($"\"{config.name}\" listening on port {Port} (max {config.maxPlayers} players, dark content {(config.darkContent ? "allowed" : "off")}).");
        }

        /// <summary>Kicks everyone with a message, saves and stops. Safe to call more than once.</summary>
        public void Stop()
        {
            if (!_running) return;
            _stopRequested = true;
            if (_thread != null && Thread.CurrentThread != _thread) _thread.Join(5000);
            _running = false;
            try { _listener?.Stop(); } catch (Exception) { }
            _beacon?.Dispose();
            _beacon = null;
            while (_pending.TryDequeue(out var c)) c.net.Close("server stopped");
        }

        public void Dispose() => Stop();

        async Task AcceptLoop()
        {
            while (_running)
            {
                TcpClient tcp;
                try { tcp = await _listener.AcceptTcpClientAsync().ConfigureAwait(false); }
                catch (Exception)
                {
                    if (!_running) return;
                    await Task.Delay(50).ConfigureAwait(false);
                    continue;
                }
                try
                {
                    var c = new Conn(new FramedConnection(tcp, 2048) { maxIncoming = 2000 });
                    _pending.Enqueue(c);
                    c.net.Start();
                }
                catch (Exception)
                {
                    try { tcp.Close(); } catch (Exception) { }
                }
            }
        }

        void Loop()
        {
            var sw = Stopwatch.StartNew();
            double last = 0;
            double step = 1.0 / Math.Max(1f, config.tickRate);
            while (true)
            {
                double now = sw.Elapsed.TotalSeconds;
                double dt = now - last;
                if (dt < step && !_stopRequested)
                {
                    Thread.Sleep(Math.Max(1, (int)((step - dt) * 1000)));
                    continue;
                }
                last = now;
                try { Tick((float)Math.Min(dt, 0.5)); }
                catch (Exception e) { Info("Tick error: " + e); }
                if (_stopRequested)
                {
                    Shutdown();
                    return;
                }
            }
        }

        void Shutdown()
        {
            foreach (var c in _conns)
                if (!c.Closed) Kick(c, L("The server is shutting down. See you soon!", "Serverul se oprește. Pe curând!"), "server stopped");
            SaveAll();
            // Give the send loops a moment to deliver the goodbyes.
            var sw = Stopwatch.StartNew();
            while (sw.ElapsedMilliseconds < 1500)
            {
                bool open = false;
                foreach (var c in _conns) if (!c.net.Closed) open = true;
                if (!open) break;
                Thread.Sleep(20);
            }
            foreach (var c in _conns) c.net.Close("server stopped");
            Info("Server stopped, world saved.");
        }

        // ------------------------------------------------------------------------------------------------
        // Admin commands (thread-safe: they run on the tick thread)
        // ------------------------------------------------------------------------------------------------

        public void Enqueue(Action a) => _actions.Enqueue(a);

        public void Say(string text) => Enqueue(() => SystemChat("[Server] " + text, "[Server] " + text));

        public void KickPlayer(string name, string reason = null) => Enqueue(() =>
        {
            var c = Find(name);
            if (c == null) { Info("No player called " + name + " is online."); return; }
            Kick(c, L("Kicked by the admin" + (string.IsNullOrEmpty(reason) ? "." : ": " + reason), "Dat afară de admin" + (string.IsNullOrEmpty(reason) ? "." : ": " + reason)), "kicked");
        });

        public void BanPlayer(string name) => Enqueue(() =>
        {
            string key = name.Trim().ToLowerInvariant();
            if (!_world.bans.Contains(key)) _world.bans.Add(key);
            var c = Find(name);
            if (c != null) Kick(c, L("You are banned from this server.", "Ai interdicție pe acest server."), "banned");
            SaveAll();
            Info(name + " is banned.");
        });

        public void Unban(string name) => Enqueue(() =>
        {
            _world.bans.Remove(name.Trim().ToLowerInvariant());
            SaveAll();
            Info(name + " is no longer banned.");
        });

        public void SaveNow() => Enqueue(() => { SaveAll(); Info("World saved."); });

        /// <summary>Publishes a story in every player's newspaper (and to players who join later).</summary>
        public void PostNews(string headline, string body = null) => Enqueue(() =>
        {
            AddNews(NewsCategory.Online, L(headline, headline), L(body ?? "", body ?? ""), 3, false);
            Info("News posted.");
        });

        void AddNews(NewsCategory category, LocText headline, LocText body, int importance, bool darkOnly)
        {
            var item = new NewsItem
            {
                id = "srv-" + Now() + "-" + (++_newsCount), day = WorldTime.day, minute = WorldTime.minute, category = category, headline = headline, body = body,
                importance = importance, darkOnly = darkOnly, source = config.name,
            };
            _news.Add(item);
            if (_news.Count > 20) _news.RemoveAt(0);
            var m = new NewsMsg();
            m.items.Add(item);
            Broadcast(MsgType.News, m.Write, null, darkOnly ? (Func<Conn, bool>)(x => x.dark) : null);
        }

        // ------------------------------------------------------------------------------------------------
        // Tick
        // ------------------------------------------------------------------------------------------------

        void Tick(float dt)
        {
            _time += dt;
            while (_actions.TryDequeue(out var a))
            {
                try { a(); }
                catch (Exception e) { Info("Command failed: " + e.Message); }
            }
            while (_pending.TryDequeue(out var nc))
            {
                nc.connectedAt = nc.lastHeard = _time;
                _conns.Add(nc);
            }

            for (int i = 0; i < _conns.Count; i++)
            {
                var c = _conns[i];
                int budget = 256;
                while (budget-- > 0 && !c.Closed && c.net.Incoming.TryDequeue(out var m))
                {
                    c.lastHeard = _time;
                    try { Handle(c, m.type, m.payload); }
                    catch (NetFormatException e) { c.net.Close("protocol error: " + e.Message); }
                    catch (Exception e) { Info($"Error handling {m.type} from {c.Name}: {e}"); }
                }
                if (!c.authed && _time - c.connectedAt > config.handshakeSeconds) c.net.Close("no hello");
                else if (_time - c.lastHeard > config.idleTimeoutSeconds) c.net.Close("timed out");
            }
            for (int i = _conns.Count - 1; i >= 0; i--)
            {
                if (!_conns[i].Closed) continue;
                var c = _conns[i];
                _conns.RemoveAt(i);
                OnLeft(c);
            }

            _world.minute += dt * config.timeScale;
            while (_world.minute >= 1440f) { _world.minute -= 1440f; _world.day++; }
            WorldTime = new GameTime(_world.day, _world.minute);

            UpdateCalls();
            UpdatePlayers(dt);
            UpdateBoard(dt);
            BroadcastStates();
            _worldTimer += dt;
            if (_worldTimer >= 5f) { _worldTimer = 0f; BroadcastWorld(); }
            _saveTimer += dt;
            if (_saveTimer >= config.autosaveSeconds) { _saveTimer = 0f; SaveAll(); }

            var names = new List<string>();
            foreach (var c in _conns) if (c.authed) names.Add(c.info.name);
            _names = names.ToArray();
            _online = names.Count;
            OfferCount = _offers.Count;
        }

        void SaveAll()
        {
            try
            {
                _store.SaveWorld(_world);
                foreach (var c in _conns) if (c.authed) _store.SavePlayer(c.profile);
            }
            catch (Exception e) { Info("Saving failed: " + e.Message); }
        }

        // ------------------------------------------------------------------------------------------------
        // Sending helpers
        // ------------------------------------------------------------------------------------------------

        byte[] Frame(MsgType t, Action<NetWriter> write)
        {
            _w.Clear();
            write?.Invoke(_w);
            return Protocol.Frame(t, _w);
        }

        void Send(Conn c, MsgType t, Action<NetWriter> write)
        {
            if (c.Closed) return;
            c.net.Send(Frame(t, write));
        }

        void Broadcast(MsgType t, Action<NetWriter> write, Conn except = null, Func<Conn, bool> filter = null)
        {
            byte[] frame = null;
            foreach (var c in _conns)
            {
                if (!c.authed || c.Closed || c == except || (filter != null && !filter(c))) continue;
                c.net.Send(frame ?? (frame = Frame(t, write)));
            }
        }

        void Notice(Conn c, NoticeLevel level, LocText text) => Send(c, MsgType.Notice, new NoticeMsg { level = level, text = text }.Write);
        void Notice(Conn c, NoticeLevel level, string en, string ro) => Notice(c, level, L(en, ro));

        void SystemChat(string en, string ro, Conn except = null, bool darkOnly = false) =>
            Broadcast(MsgType.ChatMsg, new ChatMsg { from = "Server", text = en, textRo = ro, system = true }.Write, except, darkOnly ? (Func<Conn, bool>)(x => x.dark) : null);

        void Reject(Conn c, RejectReason reason, string en, string ro)
        {
            c.net.SendAndClose(Frame(MsgType.Reject, new RejectMsg { reason = reason, message = L(en, ro) }.Write), "rejected: " + reason);
            Info($"Rejected {c.net.Remote}: {reason}");
        }

        void Kick(Conn c, LocText why, string log)
        {
            c.net.SendAndClose(Frame(MsgType.Kicked, w => w.Loc(why)), log);
        }

        ProfileMsg ProfileOf(PlayerProfile p, LocText reason)
        {
            return new ProfileMsg
            {
                cash = p.cash, bank = p.bank, jobsJson = MiniJson.Serialize(p.jobs.ToJson()), inventoryJson = MiniJson.Serialize(p.inventory.ToJson()),
                qualifications = new List<string>(p.qualifications), wanted = p.wanted, reason = reason,
            };
        }

        void SendProfile(Conn c, LocText reason) => Send(c, MsgType.Profile, ProfileOf(c.profile, reason).Write);

        Conn Find(string name)
        {
            if (string.IsNullOrEmpty(name)) return null;
            foreach (var c in _conns)
                if (c.authed && !c.Closed && string.Equals(c.info.name, name.Trim(), StringComparison.OrdinalIgnoreCase)) return c;
            return null;
        }

        Conn ById(int id)
        {
            foreach (var c in _conns) if (c.authed && !c.Closed && c.id == id) return c;
            return null;
        }

        int AuthedCount()
        {
            int n = 0;
            foreach (var c in _conns) if (c.authed && !c.Closed) n++;
            return n;
        }

        // ------------------------------------------------------------------------------------------------
        // Messages
        // ------------------------------------------------------------------------------------------------

        void Handle(Conn c, MsgType type, byte[] payload)
        {
            var r = new NetReader(payload);
            if (!c.authed)
            {
                if (type == MsgType.Hello) OnHello(c, HelloMsg.Read(r));
                else if (type == MsgType.Ping) OnPing(c, r);
                else c.net.Close("expected hello");
                return;
            }
            switch (type)
            {
                case MsgType.State: OnState(c, PlayerStateMsg.Read(r, false)); break;
                case MsgType.Chat: OnChat(c, r.Str(1024)); break;
                case MsgType.CallStart: OnCallStart(c, r.Str(Protocol.MaxNameBytes)); break;
                case MsgType.CallAnswer: OnCallAnswer(c, r.I32(), r.Bool()); break;
                case MsgType.CallHangup: OnHangup(c, r.I32()); break;
                case MsgType.Voice: OnVoice(c, VoiceMsg.Read(r)); break;
                case MsgType.Sms: OnSms(c, SmsMsg.Read(r)); break;
                case MsgType.JobClaim: OnClaim(c, r.I32()); break;
                case MsgType.JobDone: OnJobDone(c, JobDoneMsg.Read(r)); break;
                case MsgType.Hire: OnHire(c, r.Str(32)); break;
                case MsgType.Course: OnCourse(c, r.Str(64)); break;
                case MsgType.Purchase: OnPurchase(c, r.Str(64), r.I32()); break;
                case MsgType.Consume: OnConsume(c, r.Str(64)); break;
                case MsgType.Transfer: OnTransfer(c, TransferMsg.Read(r)); break;
                case MsgType.Crime: OnCrime(c, CrimeMsg.Read(r)); break;
                case MsgType.Arrest: OnArrest(c, r.I32()); break;
                case MsgType.Emote: OnEmote(c, r.U8()); break;
                case MsgType.Ping: OnPing(c, r); break;
                case MsgType.Bye: c.net.Close("left"); break;
                case MsgType.Hello: break;
                default: c.net.Close("unknown message " + (int)type); break;
            }
        }

        V3 SpawnPoint()
        {
            var st = BrasovMap.Poi("train_station");
            var p = st != null ? st.position : V2.Zero;
            var jitter = _rng.InsideCircle(6f);
            return new V3(p.x + jitter.x, 0f, p.y + jitter.y);
        }

        void OnHello(Conn c, HelloMsg h)
        {
            if (h.version != Protocol.Version)
            {
                Reject(c, RejectReason.BadVersion, $"The server runs protocol {Protocol.Version}, your game {h.version}. Update the game.",
                    $"Serverul folosește protocolul {Protocol.Version}, jocul tău {h.version}. Actualizează jocul.");
                return;
            }
            string name = h.name ?? "";
            if (!Protocol.ValidName(name))
            {
                Reject(c, RejectReason.BadName, "Names need 3-16 letters, digits, spaces, '-', '_' or '.'.", "Numele trebuie să aibă 3-16 litere, cifre, spații, '-', '_' sau '.'.");
                return;
            }
            if (string.IsNullOrEmpty(h.token) || h.token.Length < 16)
            {
                Reject(c, RejectReason.BadToken, "Missing player key.", "Lipsește cheia jucătorului.");
                return;
            }
            if (_world.bans.Contains(name.ToLowerInvariant()))
            {
                Reject(c, RejectReason.Banned, "You are banned from this server.", "Ai interdicție pe acest server.");
                return;
            }
            PlayerProfile profile = null;
            var old = Find(name);
            if (old != null)
            {
                if (!old.profile.CheckToken(h.token))
                {
                    Reject(c, RejectReason.NameInUse, "Someone with this name is already playing.", "Cineva cu acest nume joacă deja.");
                    return;
                }
                // The same player again (e.g. after a dropped connection): the new login wins and keeps the live profile.
                old.replaced = true;
                Kick(old, L("You logged in from another place.", "Te-ai conectat din alt loc."), "replaced by a new login");
                profile = old.profile;
            }
            if (AuthedCount() >= config.maxPlayers)
            {
                Reject(c, RejectReason.ServerFull, "The server is full.", "Serverul este plin.");
                return;
            }
            if (profile == null) profile = _store.LoadPlayer(name);
            bool isNew = profile == null;
            if (isNew)
            {
                profile = new PlayerProfile { name = name, created = Now() };
                profile.SetToken(h.token);
            }
            else if (!profile.CheckToken(h.token))
            {
                Reject(c, RejectReason.BadToken, "This name belongs to another player.", "Numele acesta aparține altui jucător.");
                return;
            }

            c.authed = true;
            c.id = _nextId++;
            c.profile = profile;
            c.dark = h.dark && config.darkContent;
            profile.look = h.look ?? new Appearance();
            profile.logins++;
            profile.lastSeen = Now();
            if (!c.dark) profile.wanted = 0;
            c.info = new PlayerInfo { id = c.id, name = profile.name, look = profile.look, job = profile.jobs.employer ?? "" };

            var changed = AdvanceConstruction();

            var welcome = new WelcomeMsg
            {
                playerId = c.id, serverName = config.name, motd = config.motd, worldSeed = _world.seed, login = _world.login, day = WorldTime.day, minute = WorldTime.minute,
                timeScale = config.timeScale, dark = c.dark, maxPlayers = config.maxPlayers, newPlayer = isNew,
                position = profile.hasPosition ? profile.position : SpawnPoint(), yaw = profile.yaw, profile = ProfileOf(profile, default),
            };
            foreach (var o in _conns)
                if (o.authed && o != c && !o.Closed) welcome.players.Add(o.info);
            int since = isNew || profile.lastWorldLogin < 0 ? _world.login - 2 : profile.lastWorldLogin;
            for (int i = 0; i < _world.log.Count; i++)
            {
                var e = _world.log[i];
                if (e.login > since) welcome.events.Add((e.kind, e.plotId));
            }
            if (welcome.events.Count > 40) welcome.events.RemoveRange(0, welcome.events.Count - 40);
            profile.lastWorldLogin = _world.login;
            c.state = new PlayerStateMsg { id = c.id, pos = welcome.position, yaw = welcome.yaw, vehicle = "" };

            Send(c, MsgType.Welcome, welcome.Write);
            SendConstruction(c, _world.records, true);
            if (changed.Count > 0) Broadcast(MsgType.Construction, new ConstructionMsg { records = changed }.Write, c);
            Send(c, MsgType.JobBoard, BoardMsg().Write);
            var news = new NewsMsg();
            foreach (var n in _news) if (c.dark || !n.darkOnly) news.items.Add(n);
            if (news.items.Count > 0) Send(c, MsgType.News, news.Write);
            Broadcast(MsgType.PlayerJoined, c.info.Write, c);
            SystemChat($"{profile.name} joined the server.", $"{profile.name} a intrat pe server.", c);
            foreach (var sms in profile.inbox)
            {
                sms.offline = true;
                Send(c, MsgType.SmsMsg, sms.Write);
            }
            profile.inbox.Clear();
            _store.SavePlayer(profile);
            Info($"{profile.name} joined from {c.net.Remote}{(isNew ? " (new player)" : "")}. Online: {AuthedCount()}.");
        }

        List<NewBuildingRecord> AdvanceConstruction()
        {
            var changed = new List<NewBuildingRecord>();
            if (_city == null || _city.plots == null || _city.plots.Count == 0) return changed;
            if (_time - _lastConstruction < config.constructionCooldownSeconds) return changed;
            _lastConstruction = _time;
            _world.login++;
            var events = ConstructionPlanner.OnLogin(_world.records, _world.login, _city.plots, _world.seed);
            foreach (var e in events)
            {
                int plot = e.plot != null ? e.plot.id : e.record.plotId;
                _world.log.Add(new ConstructionLogEntry { login = _world.login, kind = e.kind, plotId = plot });
                if (e.record != null && !changed.Contains(e.record)) changed.Add(e.record);
            }
            if (_world.log.Count > WorldSave.MaxLog) _world.log.RemoveRange(0, _world.log.Count - WorldSave.MaxLog);
            if (events.Count > 0) Info($"Construction tick {_world.login}: {events.Count} changes.");
            return changed;
        }

        void SendConstruction(Conn c, List<NewBuildingRecord> records, bool reset)
        {
            int i = 0;
            do
            {
                var m = new ConstructionMsg { reset = reset && i == 0 };
                for (int k = 0; k < ConstructionMsg.MaxPerMessage && i < records.Count; k++, i++) m.records.Add(records[i]);
                Send(c, MsgType.Construction, m.Write);
            } while (i < records.Count);
        }

        void OnLeft(Conn c)
        {
            if (!c.authed) return;
            foreach (var call in new List<Call>(_calls.Values))
                if (call.caller == c || call.callee == c) EndCall(call, CallStatus.Ended, CallStatus.Ended);
            foreach (var o in _offers)
                if (o.claimedBy == c.id) { o.claimedBy = -1; o.expires = 300f; _boardDirty = true; }
            c.profile.lastSeen = Now();
            try { _store.SavePlayer(c.profile); }
            catch (Exception e) { Info("Saving " + c.Name + " failed: " + e.Message); }
            Broadcast(MsgType.PlayerLeft, w => w.I32(c.id));
            if (!c.replaced) SystemChat($"{c.info.name} left the server.", $"{c.info.name} a ieșit de pe server.");
            Info($"{c.info.name} left ({c.net.CloseReason}). Online: {AuthedCount()}.");
        }

        void OnPing(Conn c, NetReader r)
        {
            float t = r.F32();
            Send(c, MsgType.Pong, w => w.F32(t).F64(_time));
        }

        void OnState(Conn c, PlayerStateMsg s)
        {
            if (!BrasovMap.InBounds(new V2(s.pos.x, s.pos.z), -200f)) return;
            s.id = c.id;
            s.vehicle = Protocol.CleanText(s.vehicle, 24);
            s.wanted = (byte)(c.dark ? c.profile.wanted : 0);
            c.state = s;
            c.hasState = true;
            c.profile.position = s.pos;
            c.profile.yaw = s.yaw;
            c.profile.hasPosition = true;
        }

        bool SpendToken(Conn c)
        {
            if (c.chatTokens < 1f)
            {
                Notice(c, NoticeLevel.Warning, "Slow down: you are sending messages too fast.", "Mai încet: trimiți mesaje prea repede.");
                return false;
            }
            c.chatTokens -= 1f;
            return true;
        }

        void OnChat(Conn c, string raw)
        {
            string text = Protocol.CleanText(raw, Protocol.MaxChatChars);
            if (text.Length == 0 || !SpendToken(c)) return;
            if (text[0] == '/') { ChatCommand(c, text); return; }
            Broadcast(MsgType.ChatMsg, new ChatMsg { fromId = c.id, from = c.info.name, text = text }.Write);
        }

        void ChatCommand(Conn c, string text)
        {
            var parts = text.Split(new[] { ' ' }, 3, StringSplitOptions.RemoveEmptyEntries);
            switch (parts[0].ToLowerInvariant())
            {
                case "/online":
                case "/who":
                    Notice(c, NoticeLevel.Info, "Online: " + string.Join(", ", _names), "Online: " + string.Join(", ", _names));
                    break;
                case "/me":
                    if (text.Length > 4) Broadcast(MsgType.ChatMsg, new ChatMsg { fromId = c.id, from = c.info.name, text = "* " + c.info.name + " " + text.Substring(4) }.Write);
                    break;
                case "/w":
                case "/msg":
                    if (parts.Length < 3) break;
                    var t = Find(parts[1]);
                    if (t == null) { Notice(c, NoticeLevel.Warning, parts[1] + " is not online.", parts[1] + " nu este online."); break; }
                    var whisper = new ChatMsg { fromId = c.id, from = c.info.name + " → " + t.info.name, text = parts[2] };
                    Send(t, MsgType.ChatMsg, whisper.Write);
                    Send(c, MsgType.ChatMsg, whisper.Write);
                    break;
                default:
                    Notice(c, NoticeLevel.Info, "Commands: /online, /me <action>, /w <name> <message>", "Comenzi: /online, /me <acțiune>, /w <nume> <mesaj>");
                    break;
            }
        }

        // ------------------------------------------------------------------ calls

        void CallStatusTo(Conn c, int callId, CallStatus status, string peer) =>
            Send(c, MsgType.CallStatus, new CallStatusMsg { callId = callId, status = status, peer = peer ?? "" }.Write);

        void OnCallStart(Conn c, string target)
        {
            if (c.callId != 0) { CallStatusTo(c, 0, CallStatus.Busy, target); return; }
            var t = Find(target);
            if (t == null || t == c)
            {
                bool exists = t == null && Protocol.ValidName(target) && _store.PlayerExists(target);
                CallStatusTo(c, 0, exists ? CallStatus.Offline : CallStatus.NotFound, target);
                return;
            }
            if (t.callId != 0) { CallStatusTo(c, 0, CallStatus.Busy, t.info.name); return; }
            var call = new Call { id = _nextCall++, caller = c, callee = t, started = _time };
            _calls[call.id] = call;
            c.callId = t.callId = call.id;
            Send(t, MsgType.CallIncoming, new CallIncomingMsg { callId = call.id, fromId = c.id, from = c.info.name }.Write);
            CallStatusTo(c, call.id, CallStatus.Ringing, t.info.name);
        }

        void OnCallAnswer(Conn c, int id, bool accept)
        {
            if (!_calls.TryGetValue(id, out var call) || call.callee != c || call.connected) return;
            if (!accept) { EndCall(call, CallStatus.Declined, CallStatus.Ended); return; }
            call.connected = true;
            call.started = _time;
            CallStatusTo(call.caller, id, CallStatus.Connected, c.info.name);
            CallStatusTo(c, id, CallStatus.Connected, call.caller.info.name);
        }

        void OnHangup(Conn c, int id)
        {
            if (!_calls.TryGetValue(id, out var call) || (call.caller != c && call.callee != c)) return;
            if (!call.connected && c == call.caller) EndCall(call, CallStatus.Ended, CallStatus.Missed);
            else EndCall(call, CallStatus.Ended, CallStatus.Ended);
        }

        void EndCall(Call call, CallStatus toCaller, CallStatus toCallee)
        {
            _calls.Remove(call.id);
            if (call.caller.callId == call.id) call.caller.callId = 0;
            if (call.callee.callId == call.id) call.callee.callId = 0;
            CallStatusTo(call.caller, call.id, toCaller, call.callee.info.name);
            CallStatusTo(call.callee, call.id, toCallee, call.caller.info.name);
        }

        void UpdateCalls()
        {
            if (_calls.Count == 0) return;
            foreach (var call in new List<Call>(_calls.Values))
                if (!call.connected && _time - call.started > config.ringSeconds) EndCall(call, CallStatus.Missed, CallStatus.Missed);
        }

        void OnVoice(Conn c, VoiceMsg v)
        {
            if (!_calls.TryGetValue(v.callId, out var call) || !call.connected || (call.caller != c && call.callee != c)) return;
            if (_time - c.voiceWindow > 1.0) { c.voiceWindow = _time; c.voiceFrames = 0; }
            if (++c.voiceFrames > 75) return;
            v.fromId = c.id;
            Send(call.caller == c ? call.callee : call.caller, MsgType.VoiceRelay, v.Write);
        }

        // ------------------------------------------------------------------ messages between players

        void OnSms(Conn c, SmsMsg m)
        {
            string text = Protocol.CleanText(m.text, Protocol.MaxSmsChars);
            if (text.Length == 0 || !SpendToken(c)) return;
            var sms = new SmsMsg { from = c.info.name, to = m.to, text = text, day = WorldTime.day, minute = WorldTime.minute };
            var t = Find(m.to);
            if (t == c) return;
            if (t != null)
            {
                sms.to = t.info.name;
                Send(t, MsgType.SmsMsg, sms.Write);
                return;
            }
            var p = Protocol.ValidName(m.to) ? _store.LoadPlayer(m.to) : null;
            if (p == null) { Notice(c, NoticeLevel.Warning, "This number does not exist.", "Numărul apelat nu există."); return; }
            sms.to = p.name;
            sms.offline = true;
            if (p.inbox.Count >= 50) p.inbox.RemoveAt(0);
            p.inbox.Add(sms);
            _store.SavePlayer(p);
            Notice(c, NoticeLevel.Info, $"{p.name} is offline. The message will be delivered later.", $"{p.name} nu este online. Mesajul va fi livrat mai târziu.");
        }

        void OnTransfer(Conn c, TransferMsg m)
        {
            if (m.amount <= 0 || m.amount > 1000000) return;
            var t = Find(m.to);
            if (t == c) return;
            var target = t != null ? t.profile : (Protocol.ValidName(m.to) ? _store.LoadPlayer(m.to) : null);
            if (target == null) { Notice(c, NoticeLevel.Warning, "There is no account with this name.", "Nu există niciun cont cu acest nume."); return; }
            if (c.profile.bank < m.amount) { Notice(c, NoticeLevel.Warning, "Not enough money in your account.", "Fonduri insuficiente în cont."); return; }
            string note = Protocol.CleanText(m.note, 80);
            c.profile.bank -= m.amount;
            target.bank += m.amount;
            string lei = Loc.Lei(m.amount);
            SendProfile(c, L($"You sent {lei} to {target.name}.", $"Ai trimis {lei} către {target.name}."));
            string en = $"{c.info.name} sent you {lei}" + (note.Length > 0 ? ": " + note : ".");
            string ro = $"{c.info.name} ți-a trimis {lei}" + (note.Length > 0 ? ": " + note : ".");
            if (t != null) SendProfile(t, L(en, ro));
            else
            {
                target.inbox.Add(new SmsMsg { from = "Banca Bârsei", to = target.name, text = ro + " / " + en, day = WorldTime.day, minute = WorldTime.minute, offline = true });
            }
            _store.SavePlayer(target);
            _store.SavePlayer(c.profile);
        }

        void OnEmote(Conn c, byte e)
        {
            if (_time - c.lastEmote < 1.0 || e > (byte)Emote.Cheer) return;
            c.lastEmote = _time;
            Broadcast(MsgType.EmoteRelay, w => w.I32(c.id).U8(e), c);
        }

        // ------------------------------------------------------------------ jobs and money

        JobBoardMsg BoardMsg() => new JobBoardMsg { offers = _offers };

        void UpdateBoard(float dt)
        {
            if (_city == null) return;
            if (_boardJobs == null)
            {
                _boardJobs = new List<JobDef>();
                foreach (var j in JobCatalog.All)
                    if (j.template == JobTemplate.Route && !j.darkOnly && Array.IndexOf(BoardRoutes, j.route) >= 0) _boardJobs.Add(j);
            }
            for (int i = _offers.Count - 1; i >= 0; i--)
            {
                var o = _offers[i];
                o.expires -= dt;
                if (o.expires > 0f) continue;
                if (o.claimedBy >= 0)
                {
                    var holder = ById(o.claimedBy);
                    if (holder != null) Notice(holder, NoticeLevel.Warning, "Too slow: the job went to someone else.", "Prea încet: jobul a fost dat altcuiva.");
                }
                _claimedAt.Remove(o.id);
                _offers.RemoveAt(i);
                _boardDirty = true;
            }
            int target = Math.Min(30, config.baseOffers + 2 * AuthedCount());
            for (int added = 0; _offers.Count < target && added < 3; added++)
            {
                var o = NewOffer();
                if (o == null) break;
                _offers.Add(o);
                _boardDirty = true;
            }
            _boardTimer += dt;
            if (_boardDirty && _boardTimer >= 1f)
            {
                _boardTimer = 0f;
                _boardDirty = false;
                Broadcast(MsgType.JobBoard, BoardMsg().Write);
            }
        }

        JobOffer NewOffer()
        {
            if (_boardJobs.Count == 0) return null;
            JobDef job = null;
            for (int tries = 0; tries < 8 && job == null; tries++)
            {
                var pick = _boardJobs[_rng.Range(0, _boardJobs.Count)];
                if (pick.IsOpen(WorldTime)) job = pick;
            }
            if (job == null) return null;
            int seed = _rng.NextSeed() & 0x7FFFFFFF, index = _rng.Range(0, 10000);
            var task = JobTaskGenerator.Generate(job, _city, JobTaskGenerator.Workplace(job, _city), seed, index);
            if (task == null || task.steps.Count == 0) return null;
            var rank = job.ranks.Count > 0 ? job.ranks[0] : null;
            int pay = JobRules.Pay(job, rank, 0.8f, task.distanceKm, false, WorldTime, WeatherModel.At(_world.seed, WorldTime), new Rng(seed)).pay;
            return new JobOffer
            {
                id = _nextOffer++, jobId = job.id, seed = seed, index = index, from = task.steps[0].pos, to = task.steps[task.steps.Count - 1].pos,
                distanceKm = task.distanceKm, pay = pay, expires = 300f,
            };
        }

        void OnClaim(Conn c, int offerId)
        {
            var res = new JobResultMsg { offerId = offerId };
            var o = _offers.Find(x => x.id == offerId);
            if (o == null || o.claimedBy >= 0) res.message = L("Someone was faster.", "Cineva a fost mai rapid.");
            else if (_offers.Exists(x => x.claimedBy == c.id)) res.message = L("Finish your current job first.", "Termină întâi jobul curent.");
            else
            {
                var job = JobCatalog.Get(o.jobId);
                if (!JobRules.CanApply(job, c.profile.qualifications, c.profile.CleanRecord(WorldTime.day), c.dark, out var why)) res.message = why;
                else if (!job.IsGig && c.profile.jobs.employer != job.id)
                    res.message = L($"Only {job.employer.en} employees can take this job.", $"Doar angajații {job.employer.ro} pot lua acest job.");
                else
                {
                    o.claimedBy = c.id;
                    o.expires = Math.Max(600f, o.distanceKm * 1000f / 8f + 300f);
                    _claimedAt[o.id] = _time;
                    _boardDirty = true;
                    _boardTimer = 1f;
                    res.ok = true;
                    res.message = L("Job accepted. The route is on your map.", "Job acceptat. Traseul e pe hartă.");
                }
            }
            Send(c, MsgType.JobResult, res.Write);
        }

        void OnJobDone(Conn c, JobDoneMsg m)
        {
            var res = new JobResultMsg { offerId = m.offerId };
            JobDef job;
            JobTask task;
            float maxKm;
            if (m.offerId != 0)
            {
                var o = _offers.Find(x => x.id == m.offerId);
                if (o == null || o.claimedBy != c.id)
                {
                    res.message = L("This job is no longer yours.", "Jobul acesta nu mai este al tău.");
                    Send(c, MsgType.JobResult, res.Write);
                    return;
                }
                double elapsed = _time - (_claimedAt.TryGetValue(o.id, out var t0) ? t0 : _time);
                double minSeconds = o.distanceKm * 1000.0 / Math.Max(1f, config.maxTravelSpeed);
                _offers.Remove(o);
                _claimedAt.Remove(o.id);
                _boardDirty = true;
                if (elapsed < minSeconds)
                {
                    res.message = L("That was impossibly fast. The job was cancelled.", "Imposibil de rapid. Jobul a fost anulat.");
                    Send(c, MsgType.JobResult, res.Write);
                    Info($"{c.Name} finished offer {o.id} in {elapsed:0.0}s (minimum {minSeconds:0.0}s).");
                    return;
                }
                job = JobCatalog.Get(o.jobId);
                task = o.Task(_city) ?? new JobTask { jobId = o.jobId };
                maxKm = o.distanceKm * 1.6f + 0.3f;
            }
            else
            {
                job = JobCatalog.Get(m.jobId);
                if (job == null || !c.profile.jobs.CanWork(job))
                {
                    res.message = L("You don't work here.", "Nu lucrezi aici.");
                    Send(c, MsgType.JobResult, res.Write);
                    return;
                }
                float gap = job.template == JobTemplate.Route ? config.localTaskSeconds * 3f : config.localTaskSeconds;
                if (_time - c.lastLocalTask < gap)
                {
                    res.message = L("Not so fast: do the job properly.", "Nu așa repede: fă treaba ca lumea.");
                    Send(c, MsgType.JobResult, res.Write);
                    return;
                }
                c.lastLocalTask = _time;
                task = new JobTask { jobId = job.id };
                maxKm = job.template == JobTemplate.Route ? 8f : 0.5f;
            }

            var rec = c.profile.jobs.Record(job.id);
            int rankBefore = JobProgress.RankIndex(job, rec.xp);
            var r = c.profile.jobs.CompleteTask(job, task, Mathx.Clamp01(m.quality), Mathx.Clamp(m.km, 0f, maxKm), m.late, WorldTime, WeatherModel.At(_world.seed, WorldTime), _rng);
            c.profile.bank += r.pay + r.tips;
            c.profile.earned += r.pay + r.tips;
            c.profile.tasks++;
            _world.jobsDone++;
            res.ok = true;
            res.pay = r.pay;
            res.tips = r.tips;
            res.xp = r.xp;
            res.message = r.message;
            Send(c, MsgType.JobResult, res.Write);
            SendProfile(c, L("Payment received: " + Loc.Lei(r.pay + r.tips), "Plată primită: " + Loc.Lei(r.pay + r.tips)));
            int rankAfter = JobProgress.RankIndex(job, rec.xp);
            if (job.ranks.Count > 0 && rankAfter > rankBefore)
            {
                var rank = job.ranks[rankAfter];
                Notice(c, NoticeLevel.Info, $"Promotion! You are now: {rank.title.en}.", $"Promovare! Acum ești: {rank.title.ro}.");
                SystemChat($"{c.info.name} was promoted: {rank.title.en}.", $"{c.info.name} a primit o promovare: {rank.title.ro}.", c);
                AddNews(NewsCategory.Player, L($"Promotion at {job.employer.en}: {c.info.name}", $"Promovare la {job.employer.ro}: {c.info.name}"),
                    L($"{c.info.name} is now {rank.title.en}. Colleagues say the coffee machine played a big part.",
                      $"{c.info.name} este acum {rank.title.ro}. Colegii spun că automatul de cafea a avut un rol important."), 1, false);
            }
        }

        void OnHire(Conn c, string jobId)
        {
            if (string.IsNullOrEmpty(jobId))
            {
                if (c.profile.jobs.employer == null) return;
                c.profile.jobs.Quit();
                foreach (var o in _offers) if (o.claimedBy == c.id) { o.claimedBy = -1; _boardDirty = true; }
                SendProfile(c, L("You quit your job.", "Ți-ai dat demisia."));
            }
            else
            {
                var job = JobCatalog.Get(jobId);
                if (job == null) return;
                if (!c.profile.jobs.Hire(job, c.profile.qualifications, c.profile.CleanRecord(WorldTime.day), c.dark, out var reason))
                {
                    Notice(c, NoticeLevel.Warning, reason);
                    return;
                }
                SendProfile(c, reason);
            }
            c.info.job = c.profile.jobs.employer ?? "";
            Broadcast(MsgType.PlayerInfo, c.info.Write, c);
        }

        void OnCourse(Conn c, string id)
        {
            var course = Qualifications.Get(id);
            if (course == null) return;
            if (c.profile.qualifications.Contains(id)) { Notice(c, NoticeLevel.Info, "You already have this qualification.", "Ai deja această calificare."); return; }
            if (!string.IsNullOrEmpty(course.requires) && !c.profile.qualifications.Contains(course.requires))
            {
                var req = Qualifications.Get(course.requires);
                Notice(c, NoticeLevel.Warning, LocText.Concat(L("First you need: ", "Întâi ai nevoie de: "), req != null ? req.name : L(course.requires, course.requires)));
                return;
            }
            if (!c.profile.Pay(course.cost))
            {
                Notice(c, NoticeLevel.Warning, $"Not enough money ({Loc.Lei(course.cost)}).", $"Nu ai destui bani ({Loc.Lei(course.cost)}).");
                return;
            }
            c.profile.qualifications.Add(id);
            SendProfile(c, LocText.Concat(L("New qualification: ", "Calificare nouă: "), course.name));
        }

        void OnPurchase(Conn c, string itemId, int count)
        {
            var item = ItemCatalog.Get(itemId);
            if (item == null || count < 1 || count > 20 || item.price <= 0) return;
            if (!item.legal && !c.dark) return;
            if (!c.profile.Pay((long)item.price * count)) { Notice(c, NoticeLevel.Warning, "Not enough money.", "Nu ai destui bani."); return; }
            c.profile.inventory.Add(itemId, count);
            SendProfile(c, LocText.Concat(L("Bought: ", "Ai cumpărat: "), item.name));
        }

        void OnConsume(Conn c, string itemId)
        {
            if (c.profile.inventory.Remove(itemId, 1)) SendProfile(c, default);
        }

        // ------------------------------------------------------------------ optional dark content

        void OnCrime(Conn c, CrimeMsg m)
        {
            if (!c.dark)
            {
                Notice(c, NoticeLevel.Warning, "Dark content is off.", "Conținutul întunecat este dezactivat.");
                return;
            }
            if (_time - c.lastCrime < 20.0) return;
            c.lastCrime = _time;
            var def = CrimeCatalog.Get(m.type);
            if (def == null) return;
            int payout = m.success ? Math.Max(0, Math.Min(m.payout, def.payMax)) : 0;
            c.profile.cash += payout;
            if (m.witnessed)
            {
                c.profile.wanted = Math.Min(CrimeState.MaxStars, c.profile.wanted + Math.Max(1, def.stars));
                c.wantedTimer = 0f;
                Broadcast(MsgType.CrimeAlert, new CrimeAlertMsg { type = m.type, pos = m.pos, playerId = c.id, stars = (byte)c.profile.wanted }.Write, c, x => x.dark);
            }
            SendProfile(c, payout > 0 ? L("+" + Loc.Lei(payout), "+" + Loc.Lei(payout)) : default);
        }

        void OnArrest(Conn c, int targetId)
        {
            if (!c.dark || c.profile.jobs.employer != "police") return;
            var t = ById(targetId);
            if (t == null || t == c || !t.dark || t.profile.wanted <= 0) return;
            var d = new V3(c.state.pos.x - t.state.pos.x, c.state.pos.y - t.state.pos.y, c.state.pos.z - t.state.pos.z);
            if (!c.hasState || !t.hasState || d.x * d.x + d.y * d.y + d.z * d.z > 64f)
            {
                Notice(c, NoticeLevel.Warning, "Get closer to make the arrest.", "Apropie-te ca să faci arestarea.");
                return;
            }
            int stars = t.profile.wanted;
            long taken = t.profile.Take(500L * stars * stars);
            t.profile.wanted = 0;
            t.profile.arrests++;
            t.profile.lastArrestDay = WorldTime.day;
            Notice(t, NoticeLevel.Arrested, $"Arrested by {c.info.name}. Fine: {Loc.Lei(taken)}.", $"Arestare făcută de {c.info.name}. Amendă: {Loc.Lei(taken)}.");
            SendProfile(t, default);
            long bounty = 150L * stars;
            c.profile.bank += bounty;
            SendProfile(c, L("Arrest bonus: " + Loc.Lei(bounty), "Primă pentru arestare: " + Loc.Lei(bounty)));
            SystemChat($"Police: {t.info.name} was arrested by {c.info.name}.", $"Poliția: {t.info.name} a fost reținut(ă) de {c.info.name}.", null, true);
            AddNews(NewsCategory.Crime, L($"Arrest in Brașov: {t.info.name} caught by officer {c.info.name}", $"Reținere în Brașov: {t.info.name}, prins(ă) de agentul {c.info.name}"),
                L($"The suspect was wanted with {stars} stars and paid a fine of {Loc.Lei(taken)}.", $"Persoana era căutată cu {stars} stele și a plătit o amendă de {Loc.Lei(taken)}."), 2, true);
        }

        void UpdatePlayers(float dt)
        {
            foreach (var c in _conns)
            {
                if (!c.authed || c.Closed) continue;
                c.chatTokens = Math.Min(5f, c.chatTokens + dt * 0.5f);
                if (c.profile.wanted <= 0) continue;
                c.wantedTimer += dt;
                if (c.wantedTimer < 90f) continue;
                c.wantedTimer = 0f;
                c.profile.wanted--;
                SendProfile(c, c.profile.wanted == 0 ? L("The police lost your trail.", "Poliția ți-a pierdut urma.") : default);
            }
        }

        // ------------------------------------------------------------------ broadcasts

        void BroadcastStates()
        {
            int stateful = 0, authed = 0;
            foreach (var c in _conns)
            {
                if (!c.authed || c.Closed) continue;
                authed++;
                if (c.hasState) stateful++;
            }
            if (stateful == 0 || authed < 2) return;
            byte[] withWanted = null, clean = null;
            foreach (var c in _conns)
            {
                if (!c.authed || c.Closed) continue;
                if (c.dark) c.net.Send(withWanted ?? (withWanted = StatesFrame(true)));
                else c.net.Send(clean ?? (clean = StatesFrame(false)));
            }
        }

        byte[] StatesFrame(bool wanted)
        {
            var m = new StatesMsg { serverTime = _time };
            foreach (var c in _conns)
            {
                if (!c.authed || c.Closed || !c.hasState) continue;
                var s = c.state;
                if (!wanted) s.wanted = 0;
                m.states.Add(s);
            }
            return Frame(MsgType.PlayerStates, m.Write);
        }

        void BroadcastWorld()
        {
            var m = new WorldMsg { day = WorldTime.day, minute = WorldTime.minute, timeScale = config.timeScale, login = _world.login, online = AuthedCount() };
            Broadcast(MsgType.World, m.Write);
        }
    }
}
