using System;
using System.Collections.Generic;
using System.Text;
using Brasov.Content;
using Brasov.Jobs;
using Brasov.Sim;
using Brasov.World;

namespace Brasov.Net
{
    /// <summary>
    /// Online protocol: TCP, every frame is a 4-byte little-endian length, a 1-byte <see cref="MsgType"/> and the payload.
    /// The server is authoritative for money, jobs, the clock and construction; clients own their movement.
    /// </summary>
    public static class Protocol
    {
        public const int Version = 1;
        public const int DefaultPort = 7777;
        public const int DiscoveryPort = 7778;
        public const int MaxFrame = 64 * 1024;
        public const int MaxNameBytes = 48;
        public const int MaxChatChars = 200;
        public const int MaxSmsChars = 320;
        public const float StateRate = 15f;
        /// <summary>Voice: G.711 µ-law, 8 kHz mono, 20 ms frames.</summary>
        public const int VoiceRate = 8000, VoiceFrameSamples = 160;

        static readonly HashSet<string> Reserved = new HashSet<string> { "server", "admin", "system", "server brașov", "moderator", "112", "ro-alert" };

        /// <summary>3–16 characters: letters (diacritics too), digits, spaces, '-', '_', '.'.</summary>
        public static bool ValidName(string name)
        {
            if (string.IsNullOrEmpty(name)) return false;
            if (name.Length < 3 || name.Length > 16 || name.Trim() != name) return false;
            if (Reserved.Contains(name.ToLowerInvariant())) return false;
            bool letter = false;
            foreach (char c in name)
            {
                if (char.IsLetter(c)) letter = true;
                else if (!(char.IsDigit(c) || c == ' ' || c == '-' || c == '_' || c == '.')) return false;
            }
            return letter && !name.Contains("  ");
        }

        /// <summary>Removes control characters and trims chat / SMS text from players.</summary>
        public static string CleanText(string s, int maxChars)
        {
            if (string.IsNullOrEmpty(s)) return "";
            var sb = new StringBuilder(Math.Min(s.Length, maxChars));
            foreach (char c in s)
            {
                if (sb.Length >= maxChars) break;
                if (char.IsControl(c)) { if (c == '\n' || c == '\t') sb.Append(' '); continue; }
                if (c == '‮' || c == '‭' || c == '​') continue; // direction overrides, zero-width space
                sb.Append(c);
            }
            if (sb.Length > 0 && char.IsHighSurrogate(sb[sb.Length - 1])) sb.Length--;
            return sb.ToString().Trim();
        }

        public static void WriteLook(NetWriter w, Appearance a)
        {
            a = a ?? new Appearance();
            w.U8((byte)a.gender).U8((byte)a.skinTone).U8((byte)a.hairStyle).U8((byte)a.hairColor).U8((byte)a.topColor).U8((byte)a.bottomColor)
             .U8((byte)a.shoeColor).U8((byte)a.topStyle).F32(a.height);
        }

        public static Appearance ReadLook(NetReader r)
        {
            var a = new Appearance
            {
                gender = Math.Min((int)r.U8(), 1), skinTone = Math.Min((int)r.U8(), 5), hairStyle = Math.Min((int)r.U8(), 4), hairColor = Math.Min((int)r.U8(), 6),
                topColor = Math.Min((int)r.U8(), 11), bottomColor = Math.Min((int)r.U8(), 11), shoeColor = Math.Min((int)r.U8(), 11), topStyle = Math.Min((int)r.U8(), 3),
            };
            a.height = Mathx.Clamp(r.F32(10f), 0.85f, 1.15f);
            return a;
        }

        /// <summary>Builds one frame: 4-byte length (type + payload), type, payload.</summary>
        public static byte[] Frame(MsgType type, NetWriter payload) => Frame(type, payload?.Data, 0, payload?.Length ?? 0);

        public static byte[] Frame(MsgType type, byte[] payload, int offset, int count)
        {
            if (count < 0 || count + 1 > MaxFrame) throw new ArgumentException("message too large");
            int len = count + 1;
            var f = new byte[4 + len];
            f[0] = (byte)len;
            f[1] = (byte)(len >> 8);
            f[2] = (byte)(len >> 16);
            f[3] = (byte)(len >> 24);
            f[4] = (byte)type;
            if (count > 0) Buffer.BlockCopy(payload, offset, f, 5, count);
            return f;
        }
    }

    public enum MsgType : byte
    {
        // client -> server
        Hello = 1, State = 2, Chat = 3, CallStart = 4, CallAnswer = 5, CallHangup = 6, Voice = 7, Sms = 8, JobClaim = 9, JobDone = 10,
        Hire = 11, Course = 12, Purchase = 13, Consume = 14, Transfer = 15, Crime = 16, Arrest = 17, Emote = 18, Ping = 19, Bye = 20,

        // server -> client
        Welcome = 64, Reject = 65, PlayerJoined = 66, PlayerLeft = 67, PlayerStates = 68, ChatMsg = 69, CallIncoming = 70, CallStatus = 71,
        VoiceRelay = 72, SmsMsg = 73, JobBoard = 74, JobResult = 75, World = 76, Pong = 77, Profile = 78, News = 79, Notice = 80, Kicked = 81,
        CrimeAlert = 82, EmoteRelay = 83, PlayerInfo = 84, Construction = 85,
    }

    /// <summary>Reassembles frames from a TCP byte stream, which arrives in arbitrary chunks.</summary>
    public sealed class FrameReader
    {
        byte[] _buf = new byte[8192];
        int _start, _end;
        readonly int _max;

        public FrameReader(int maxFrame = Protocol.MaxFrame) { _max = maxFrame; }

        public int Buffered => _end - _start;

        public void Push(byte[] data, int offset, int count)
        {
            if (count <= 0) return;
            if (Buffered + count > 2 * (_max + 5)) throw new NetFormatException("receive buffer overflow");
            if (_end + count > _buf.Length)
            {
                // Compact first, grow if still needed.
                if (_start > 0)
                {
                    Buffer.BlockCopy(_buf, _start, _buf, 0, Buffered);
                    _end -= _start;
                    _start = 0;
                }
                if (_end + count > _buf.Length)
                {
                    int size = _buf.Length;
                    while (size < _end + count) size *= 2;
                    Array.Resize(ref _buf, size);
                }
            }
            Buffer.BlockCopy(data, offset, _buf, _end, count);
            _end += count;
        }

        /// <summary>The next complete frame, or false. Throws on an impossible length (the peer is broken or hostile).</summary>
        public bool TryRead(out MsgType type, out byte[] payload)
        {
            type = 0;
            payload = null;
            if (Buffered < 4) return false;
            int len = _buf[_start] | (_buf[_start + 1] << 8) | (_buf[_start + 2] << 16) | (_buf[_start + 3] << 24);
            if (len < 1 || len > _max) throw new NetFormatException("bad frame length " + len);
            if (Buffered < 4 + len) return false;
            type = (MsgType)_buf[_start + 4];
            payload = new byte[len - 1];
            Buffer.BlockCopy(_buf, _start + 5, payload, 0, len - 1);
            _start += 4 + len;
            if (_start == _end) _start = _end = 0;
            return true;
        }
    }

    // ------------------------------------------------------------------------------------------------
    // Messages
    // ------------------------------------------------------------------------------------------------

    public enum RejectReason : byte { BadVersion = 1, ServerFull, NameInUse, BadToken, BadName, Banned, Timeout, ServerStopping }

    public sealed class HelloMsg
    {
        public int version = Protocol.Version;
        public string name = "";
        /// <summary>A random secret the client keeps; the first login claims the name with it.</summary>
        public string token = "";
        public string gameVersion = "";
        public bool dark;
        public bool romanian = true;
        public Appearance look = new Appearance();

        public void Write(NetWriter w)
        {
            w.I32(version).Str(name, Protocol.MaxNameBytes).Str(token, 128).Str(gameVersion, 32).Bool(dark).Bool(romanian);
            Protocol.WriteLook(w, look);
        }

        public static HelloMsg Read(NetReader r)
        {
            var m = new HelloMsg { version = r.I32() };
            m.name = r.Str(Protocol.MaxNameBytes);
            m.token = r.Str(128);
            m.gameVersion = r.Str(32);
            m.dark = r.Bool();
            m.romanian = r.Bool();
            m.look = Protocol.ReadLook(r);
            return m;
        }
    }

    public sealed class RejectMsg
    {
        public RejectReason reason;
        public LocText message;

        public void Write(NetWriter w) { w.U8((byte)reason).Loc(message); }
        public static RejectMsg Read(NetReader r) => new RejectMsg { reason = (RejectReason)r.U8(), message = r.Loc() };
    }

    public sealed class PlayerInfo
    {
        public int id;
        public string name = "";
        public Appearance look = new Appearance();
        /// <summary>Current employer job id ("" = none). Police officers can arrest wanted players.</summary>
        public string job = "";

        public void Write(NetWriter w)
        {
            w.I32(id).Str(name, Protocol.MaxNameBytes);
            Protocol.WriteLook(w, look);
            w.Str(job, 32);
        }

        public static PlayerInfo Read(NetReader r)
        {
            var p = new PlayerInfo { id = r.I32(), name = r.Str(Protocol.MaxNameBytes) };
            p.look = Protocol.ReadLook(r);
            p.job = r.Str(32);
            return p;
        }
    }

    /// <summary>The player's server-side money, jobs, items and qualifications.</summary>
    public sealed class ProfileMsg
    {
        public long cash, bank;
        public string jobsJson = "{}";
        public string inventoryJson = "{}";
        public List<string> qualifications = new List<string>();
        public int wanted;
        public LocText reason;

        public void Write(NetWriter w)
        {
            w.I64(cash).I64(bank).Str(jobsJson, 32000).Str(inventoryJson, 8000).U8((byte)Math.Min(qualifications.Count, 255));
            for (int i = 0; i < qualifications.Count && i < 255; i++) w.Str(qualifications[i], 64);
            w.U8((byte)wanted).Loc(reason);
        }

        public static ProfileMsg Read(NetReader r)
        {
            var p = new ProfileMsg { cash = r.I64(), bank = r.I64(), jobsJson = r.Str(32000), inventoryJson = r.Str(8000) };
            int n = r.U8();
            for (int i = 0; i < n; i++) p.qualifications.Add(r.Str(64));
            p.wanted = r.U8();
            p.reason = r.Loc();
            // Parse now so that broken data fails here (and drops the connection) instead of later in the game.
            try
            {
                p._jobs = JobProgress.FromJson(MiniJson.Parse(p.jobsJson));
                p._items = Inventory.FromJson(MiniJson.Parse(p.inventoryJson));
            }
            catch (Exception e)
            {
                throw new NetFormatException("bad profile data: " + e.Message);
            }
            return p;
        }

        JobProgress _jobs;
        Inventory _items;

        /// <summary>The jobs and items as objects (parsed once; treat them as read-only).</summary>
        public JobProgress Jobs() => _jobs ?? (_jobs = JobProgress.FromJson(MiniJson.Parse(jobsJson)));
        public Inventory Items() => _items ?? (_items = Inventory.FromJson(MiniJson.Parse(inventoryJson)));
    }

    public sealed class WelcomeMsg
    {
        public int playerId;
        public string serverName = "";
        public string motd = "";
        public int worldSeed;
        public int login;
        public int day;
        public float minute;
        public float timeScale;
        public bool dark;
        public int maxPlayers;
        public bool newPlayer;
        public V3 position;
        public float yaw;
        public ProfileMsg profile = new ProfileMsg();
        public List<PlayerInfo> players = new List<PlayerInfo>();
        /// <summary>Construction events since this player's previous login, for the news. The records follow in <see cref="MsgType.Construction"/>.</summary>
        public List<(ConstructionEventKind kind, int plotId)> events = new List<(ConstructionEventKind, int)>();

        public GameTime Time => new GameTime(day, minute);

        public void Write(NetWriter w)
        {
            w.I32(playerId).Str(serverName, 64).Str(motd, 512).I32(worldSeed).I32(login).I32(day).F32(minute).F32(timeScale).Bool(dark).U16((ushort)maxPlayers)
             .Bool(newPlayer).Vec3(position).F32(yaw);
            profile.Write(w);
            w.U16((ushort)players.Count);
            foreach (var p in players) p.Write(w);
            w.U16((ushort)events.Count);
            foreach (var e in events) w.U8((byte)e.kind).I32(e.plotId);
        }

        public static WelcomeMsg Read(NetReader r)
        {
            var m = new WelcomeMsg
            {
                playerId = r.I32(), serverName = r.Str(64), motd = r.Str(512), worldSeed = r.I32(), login = r.I32(), day = r.I32(), minute = r.F32(1440f),
                timeScale = r.F32(1000f), dark = r.Bool(), maxPlayers = r.U16(), newPlayer = r.Bool(), position = r.Vec3(), yaw = r.F32(1000f),
            };
            m.profile = ProfileMsg.Read(r);
            int n = r.U16();
            for (int i = 0; i < n; i++) m.players.Add(PlayerInfo.Read(r));
            int e = r.U16();
            for (int i = 0; i < e; i++) m.events.Add(((ConstructionEventKind)r.U8(), r.I32()));
            return m;
        }
    }

    /// <summary>Construction records of the shared world. The first message after Welcome has <c>reset</c> set; later ones update by plot.</summary>
    public sealed class ConstructionMsg
    {
        public const int MaxPerMessage = 400;
        public bool reset;
        public List<NewBuildingRecord> records = new List<NewBuildingRecord>();

        public void Write(NetWriter w)
        {
            w.Bool(reset).U16((ushort)records.Count);
            foreach (var r in records)
                w.I32(r.plotId).U8((byte)r.stage).U8((byte)r.style).U8((byte)r.floors).I32(r.seed).U8((byte)r.wallTint).I32(r.startedLogin).I32(r.completedLogin)
                 .Str(r.developer, 96).Str(r.project, 96).I32(r.pricePerSqm);
        }

        public static ConstructionMsg Read(NetReader r)
        {
            var m = new ConstructionMsg { reset = r.Bool() };
            int n = r.U16();
            for (int i = 0; i < n; i++)
            {
                var rec = new NewBuildingRecord
                {
                    plotId = r.I32(), stage = r.U8(), style = (BuildingStyle)r.U8(), floors = r.U8(), seed = r.I32(), wallTint = r.U8(), startedLogin = r.I32(),
                    completedLogin = r.I32(), developer = r.Str(96), project = r.Str(96), pricePerSqm = r.I32(),
                };
                m.records.Add(rec);
            }
            return m;
        }

        /// <summary>Applies the message to a local list (replacing records of the same plot).</summary>
        public void ApplyTo(List<NewBuildingRecord> list)
        {
            if (reset) list.Clear();
            foreach (var rec in records)
            {
                int i = list.FindIndex(x => x.plotId == rec.plotId);
                if (i >= 0) list[i] = rec; else list.Add(rec);
            }
        }
    }

    public enum PlayerAnim : byte { Idle, Walk, Run, Drive, Sit, Phone, Work, Swim }

    [Flags]
    public enum PlayerFlags : byte { None = 0, InVehicle = 1, Lights = 2, Horn = 4, Siren = 8, Braking = 16, OnPhone = 32, Working = 64, Hazard = 128 }

    public enum Emote : byte { Wave, Dance, Laugh, Shrug, Point, Clap, Facepalm, Cheer }

    public struct PlayerStateMsg
    {
        public int id;
        public ushort seq;
        public V3 pos;
        public float yaw;
        public float speed;
        /// <summary>Vehicle model id ("" = on foot).</summary>
        public string vehicle;
        public PlayerAnim anim;
        public PlayerFlags flags;
        public byte wanted;

        public void Write(NetWriter w, bool withId)
        {
            if (withId) w.I32(id);
            w.U16(seq).Vec3(pos).F32(yaw).F32(speed).Str(vehicle ?? "", 32).U8((byte)anim).U8((byte)flags).U8(wanted);
        }

        public static PlayerStateMsg Read(NetReader r, bool withId)
        {
            var s = new PlayerStateMsg();
            if (withId) s.id = r.I32();
            s.seq = r.U16();
            s.pos = r.Vec3(20000f);
            s.yaw = r.F32(1000f);
            s.speed = r.F32(1000f);
            s.vehicle = r.Str(32);
            s.anim = (PlayerAnim)Math.Min((int)r.U8(), (int)PlayerAnim.Swim);
            s.flags = (PlayerFlags)r.U8();
            s.wanted = (byte)Math.Min((int)r.U8(), CrimeState.MaxStars);
            return s;
        }
    }

    public sealed class StatesMsg
    {
        /// <summary>Seconds since the server started (double: servers run for weeks).</summary>
        public double serverTime;
        public List<PlayerStateMsg> states = new List<PlayerStateMsg>();

        public void Write(NetWriter w)
        {
            w.F64(serverTime).U16((ushort)states.Count);
            foreach (var s in states) s.Write(w, true);
        }

        public static StatesMsg Read(NetReader r)
        {
            double t = r.F64();
            if (double.IsNaN(t) || double.IsInfinity(t)) throw new NetFormatException("bad server time");
            var m = new StatesMsg { serverTime = t };
            int n = r.U16();
            for (int i = 0; i < n; i++) m.states.Add(PlayerStateMsg.Read(r, true));
            return m;
        }
    }

    public sealed class ChatMsg
    {
        public int fromId;
        public string from = "";
        public string text = "";
        /// <summary>System messages come in both languages; players' messages only use <see cref="text"/>.</summary>
        public string textRo = "";
        public bool system;

        public string Display(bool romanian) => romanian && !string.IsNullOrEmpty(textRo) ? textRo : text;

        public void Write(NetWriter w) { w.I32(fromId).Str(from, Protocol.MaxNameBytes).Str(text, 1024).Str(textRo, 1024).Bool(system); }

        public static ChatMsg Read(NetReader r) => new ChatMsg
        {
            fromId = r.I32(), from = r.Str(Protocol.MaxNameBytes), text = r.Str(1024), textRo = r.Str(1024), system = r.Bool(),
        };
    }

    public enum CallStatus : byte { Ringing, Connected, Declined, Busy, Offline, NotFound, Ended, Missed }

    public sealed class CallStatusMsg
    {
        public int callId;
        public CallStatus status;
        public string peer = "";

        public void Write(NetWriter w) { w.I32(callId).U8((byte)status).Str(peer, Protocol.MaxNameBytes); }
        public static CallStatusMsg Read(NetReader r) => new CallStatusMsg { callId = r.I32(), status = (CallStatus)r.U8(), peer = r.Str(Protocol.MaxNameBytes) };
    }

    public sealed class CallIncomingMsg
    {
        public int callId;
        public int fromId;
        public string from = "";

        public void Write(NetWriter w) { w.I32(callId).I32(fromId).Str(from, Protocol.MaxNameBytes); }
        public static CallIncomingMsg Read(NetReader r) => new CallIncomingMsg { callId = r.I32(), fromId = r.I32(), from = r.Str(Protocol.MaxNameBytes) };
    }

    public sealed class VoiceMsg
    {
        public int callId;
        public int fromId;
        public ushort seq;
        /// <summary>0 = G.711 µ-law 8 kHz.</summary>
        public byte codec;
        public byte[] data = new byte[0];

        public void Write(NetWriter w) { w.I32(callId).I32(fromId).U16(seq).U8(codec).Bytes(data); }
        public static VoiceMsg Read(NetReader r) => new VoiceMsg { callId = r.I32(), fromId = r.I32(), seq = r.U16(), codec = r.U8(), data = r.Bytes(1024) };
    }

    public sealed class SmsMsg
    {
        public string from = "";
        public string to = "";
        public string text = "";
        public int day;
        public float minute;
        /// <summary>Stored by the server while the receiver was offline.</summary>
        public bool offline;

        public void Write(NetWriter w) { w.Str(from, Protocol.MaxNameBytes).Str(to, Protocol.MaxNameBytes).Str(text, 2048).I32(day).F32(minute).Bool(offline); }

        public static SmsMsg Read(NetReader r) => new SmsMsg
        {
            from = r.Str(Protocol.MaxNameBytes), to = r.Str(Protocol.MaxNameBytes), text = r.Str(2048), day = r.I32(), minute = r.F32(1440f), offline = r.Bool(),
        };

        public Dictionary<string, object> ToJson() => new Dictionary<string, object> { { "f", from }, { "t", to }, { "x", text }, { "d", day }, { "m", minute } };

        public static SmsMsg FromJson(object o)
        {
            var j = new JsonObj(o);
            return new SmsMsg { from = j.Str("f"), to = j.Str("t"), text = j.Str("x"), day = j.Int("d"), minute = j.Float("m"), offline = true };
        }
    }

    /// <summary>A shared task on the server's job board: first come, first served.</summary>
    public sealed class JobOffer
    {
        public int id;
        public string jobId = "";
        public int seed;
        public int index;
        public V2 from, to;
        public float distanceKm;
        public int pay;
        /// <summary>Seconds left before the offer disappears.</summary>
        public float expires;
        public int claimedBy = -1;

        public void Write(NetWriter w) { w.I32(id).Str(jobId, 32).I32(seed).I32(index).Vec2(from).Vec2(to).F32(distanceKm).I32(pay).F32(expires).I32(claimedBy); }

        /// <summary>The concrete task: server and clients generate it the same way, starting from the workplace.</summary>
        public JobTask Task(CityLayout city)
        {
            var job = JobCatalog.Get(jobId);
            return job == null ? null : JobTaskGenerator.Generate(job, city, JobTaskGenerator.Workplace(job, city), seed, index);
        }

        public static JobOffer Read(NetReader r) => new JobOffer
        {
            id = r.I32(), jobId = r.Str(32), seed = r.I32(), index = r.I32(), from = r.Vec2(), to = r.Vec2(), distanceKm = r.F32(1000f), pay = r.I32(),
            expires = r.F32(1e6f), claimedBy = r.I32(),
        };
    }

    public sealed class JobBoardMsg
    {
        public List<JobOffer> offers = new List<JobOffer>();

        public void Write(NetWriter w)
        {
            w.U16((ushort)offers.Count);
            foreach (var o in offers) o.Write(w);
        }

        public static JobBoardMsg Read(NetReader r)
        {
            var m = new JobBoardMsg();
            int n = r.U16();
            for (int i = 0; i < n; i++) m.offers.Add(JobOffer.Read(r));
            return m;
        }
    }

    public sealed class JobDoneMsg
    {
        /// <summary>Board offer, or 0 for a task generated locally (station and shift jobs).</summary>
        public int offerId;
        public string jobId = "";
        public float quality;
        public float km;
        public bool late;

        public void Write(NetWriter w) { w.I32(offerId).Str(jobId, 32).F32(quality).F32(km).Bool(late); }
        public static JobDoneMsg Read(NetReader r) => new JobDoneMsg { offerId = r.I32(), jobId = r.Str(32), quality = r.F32(10f), km = r.F32(1000f), late = r.Bool() };
    }

    public sealed class JobResultMsg
    {
        public int offerId;
        public bool ok;
        public int pay, tips, xp;
        public LocText message;

        public void Write(NetWriter w) { w.I32(offerId).Bool(ok).I32(pay).I32(tips).I32(xp).Loc(message); }
        public static JobResultMsg Read(NetReader r) => new JobResultMsg { offerId = r.I32(), ok = r.Bool(), pay = r.I32(), tips = r.I32(), xp = r.I32(), message = r.Loc() };
    }

    public sealed class WorldMsg
    {
        public int day;
        public float minute;
        public float timeScale;
        public int login;
        public int online;

        public void Write(NetWriter w) { w.I32(day).F32(minute).F32(timeScale).I32(login).U16((ushort)online); }
        public static WorldMsg Read(NetReader r) => new WorldMsg { day = r.I32(), minute = r.F32(1440f), timeScale = r.F32(1000f), login = r.I32(), online = r.U16() };
    }

    public enum NoticeLevel : byte { Info, Warning, Error, Arrested }

    public sealed class NoticeMsg
    {
        public NoticeLevel level;
        public LocText text;

        public void Write(NetWriter w) { w.U8((byte)level).Loc(text); }
        public static NoticeMsg Read(NetReader r) => new NoticeMsg { level = (NoticeLevel)r.U8(), text = r.Loc() };
    }

    public sealed class TransferMsg
    {
        public string to = "";
        public long amount;
        public string note = "";

        public void Write(NetWriter w) { w.Str(to, Protocol.MaxNameBytes).I64(amount).Str(note, 256); }
        public static TransferMsg Read(NetReader r) => new TransferMsg { to = r.Str(Protocol.MaxNameBytes), amount = r.I64(), note = r.Str(256) };
    }

    public sealed class CrimeMsg
    {
        public CrimeType type;
        public V2 pos;
        public bool success;
        public bool witnessed;
        public int payout;

        public void Write(NetWriter w) { w.U8((byte)type).Vec2(pos).Bool(success).Bool(witnessed).I32(payout); }

        public static CrimeMsg Read(NetReader r)
        {
            var m = new CrimeMsg { type = (CrimeType)r.U8(), pos = r.Vec2(20000f), success = r.Bool(), witnessed = r.Bool(), payout = r.I32() };
            if (!Enum.IsDefined(typeof(CrimeType), m.type)) throw new NetFormatException("unknown crime");
            return m;
        }
    }

    public sealed class CrimeAlertMsg
    {
        public CrimeType type;
        public V2 pos;
        public int playerId;
        public byte stars;

        public void Write(NetWriter w) { w.U8((byte)type).Vec2(pos).I32(playerId).U8(stars); }
        public static CrimeAlertMsg Read(NetReader r) => new CrimeAlertMsg { type = (CrimeType)r.U8(), pos = r.Vec2(20000f), playerId = r.I32(), stars = r.U8() };
    }

    public sealed class NewsMsg
    {
        public List<NewsItem> items = new List<NewsItem>();

        public void Write(NetWriter w)
        {
            w.U8((byte)Math.Min(items.Count, 32));
            for (int i = 0; i < items.Count && i < 32; i++) w.Str(MiniJson.Serialize(items[i].ToJson()), 4096);
        }

        public static NewsMsg Read(NetReader r)
        {
            var m = new NewsMsg();
            int n = r.U8();
            for (int i = 0; i < n; i++)
            {
                string json = r.Str(4096);
                try { m.items.Add(NewsItem.FromJson(MiniJson.Parse(json))); }
                catch (Exception e) { throw new NetFormatException("bad news item: " + e.Message); }
            }
            return m;
        }
    }
}
