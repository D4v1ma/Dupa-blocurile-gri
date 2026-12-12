using System;
using System.Collections.Generic;
using System.IO;
using System.Security.Cryptography;
using System.Text;
using Brasov.Jobs;
using Brasov.Sim;
using Brasov.World;

namespace Brasov.Net
{
    /// <summary>An online player's persistent state on the server.</summary>
    public sealed class PlayerProfile : IJsonWritable
    {
        public string name = "";
        public string salt = "";
        public string tokenHash = "";
        public long created, lastSeen;
        public int logins;
        /// <summary>The world login counter at this player's previous visit (for "what was built while you were away").</summary>
        public int lastWorldLogin = -1;
        public long cash = 500, bank = 2500;
        public JobProgress jobs = new JobProgress();
        public Inventory inventory = new Inventory();
        public List<string> qualifications = new List<string> { Qualifications.LicenseB };
        public bool hasPosition;
        public V3 position;
        public float yaw;
        public Appearance look = new Appearance();
        public List<SmsMsg> inbox = new List<SmsMsg>();
        public int wanted;
        public int arrests;
        public int lastArrestDay = -100000;
        public long earned;
        public int tasks;

        public long Total => cash + bank;

        public bool CleanRecord(int today) => today - lastArrestDay > 90;

        static string NewSalt()
        {
            var b = new byte[16];
            using (var rng = RandomNumberGenerator.Create()) rng.GetBytes(b);
            return Convert.ToBase64String(b);
        }

        static byte[] Hash(string salt, string token)
        {
            using (var sha = SHA256.Create()) return sha.ComputeHash(Encoding.UTF8.GetBytes(salt + "|" + (token ?? "")));
        }

        public void SetToken(string token)
        {
            salt = NewSalt();
            tokenHash = Convert.ToBase64String(Hash(salt, token));
        }

        public bool CheckToken(string token)
        {
            byte[] expected;
            try { expected = Convert.FromBase64String(tokenHash ?? ""); }
            catch (FormatException) { return false; }
            var actual = Hash(salt, token);
            if (expected.Length != actual.Length) return false;
            int diff = 0;
            for (int i = 0; i < actual.Length; i++) diff |= expected[i] ^ actual[i];
            return diff == 0;
        }

        /// <summary>Pays with cash first, then the card. False (and nothing paid) when there isn't enough.</summary>
        public bool Pay(long amount)
        {
            if (amount < 0 || Total < amount) return false;
            long c = Math.Min(cash, amount);
            cash -= c;
            bank -= amount - c;
            return true;
        }

        /// <summary>Takes up to <paramref name="amount"/> (fines); returns what was taken.</summary>
        public long Take(long amount)
        {
            long c = Math.Min(cash, Math.Max(0, amount));
            cash -= c;
            long b = Math.Min(bank, Math.Max(0, amount - c));
            bank -= b;
            return c + b;
        }

        public Dictionary<string, object> ToJson()
        {
            var quals = new List<object>();
            foreach (var q in qualifications) quals.Add(q);
            var inbox = new List<object>();
            foreach (var m in this.inbox) inbox.Add(m.ToJson());
            return new Dictionary<string, object>
            {
                { "name", name }, { "salt", salt }, { "token", tokenHash }, { "created", created }, { "seen", lastSeen }, { "logins", logins },
                { "worldLogin", lastWorldLogin }, { "cash", cash }, { "bank", bank }, { "jobs", jobs.ToJson() }, { "inventory", inventory.ToJson() },
                { "quals", quals }, { "hasPos", hasPosition }, { "pos", JsonObj.FromV3(position) }, { "yaw", yaw }, { "look", look.ToJson() },
                { "inbox", inbox }, { "wanted", wanted }, { "arrests", arrests }, { "lastArrest", lastArrestDay }, { "earned", earned }, { "tasks", tasks },
            };
        }

        public static PlayerProfile FromJson(object o)
        {
            var j = new JsonObj(o);
            var raw = j.Raw;
            var p = new PlayerProfile
            {
                name = j.Str("name"), salt = j.Str("salt"), tokenHash = j.Str("token"), created = j.Long("created"), lastSeen = j.Long("seen"), logins = j.Int("logins"),
                lastWorldLogin = j.Int("worldLogin", -1), cash = j.Long("cash"), bank = j.Long("bank"), hasPosition = j.Bool("hasPos"), position = j.Vec3("pos"),
                yaw = j.Float("yaw"), wanted = j.Int("wanted"), arrests = j.Int("arrests"), lastArrestDay = j.Int("lastArrest", -100000), earned = j.Long("earned"),
                tasks = j.Int("tasks"),
            };
            if (raw.TryGetValue("jobs", out var jobs)) p.jobs = JobProgress.FromJson(jobs);
            if (raw.TryGetValue("inventory", out var inv)) p.inventory = Inventory.FromJson(inv);
            if (raw.TryGetValue("look", out var look)) p.look = Appearance.FromJson(look);
            p.qualifications = j.StrList("quals");
            foreach (var m in j.Arr("inbox")) p.inbox.Add(SmsMsg.FromJson(m));
            return p;
        }
    }

    public struct ConstructionLogEntry
    {
        public int login;
        public ConstructionEventKind kind;
        public int plotId;
    }

    /// <summary>The shared online world: its clock, what has been built, bans.</summary>
    public sealed class WorldSave : IJsonWritable
    {
        public int seed = 1907;
        public int login;
        public int day;
        public float minute;
        public long created;
        public long jobsDone;
        public List<NewBuildingRecord> records = new List<NewBuildingRecord>();
        public List<ConstructionLogEntry> log = new List<ConstructionLogEntry>();
        public List<string> bans = new List<string>();

        public const int MaxLog = 300;

        public Dictionary<string, object> ToJson()
        {
            var recs = new List<object>();
            foreach (var r in records) recs.Add(r.ToJson());
            var log = new List<object>();
            foreach (var e in this.log) log.Add(new List<object> { e.login, (int)e.kind, e.plotId });
            var bans = new List<object>();
            foreach (var b in this.bans) bans.Add(b);
            return new Dictionary<string, object>
            {
                { "seed", seed }, { "login", login }, { "day", day }, { "minute", minute }, { "created", created }, { "jobs", jobsDone },
                { "records", recs }, { "log", log }, { "bans", bans },
            };
        }

        public static WorldSave FromJson(object o)
        {
            var j = new JsonObj(o);
            var w = new WorldSave
            {
                seed = j.Int("seed", 1907), login = j.Int("login"), day = j.Int("day"), minute = j.Float("minute"), created = j.Long("created"), jobsDone = j.Long("jobs"),
            };
            foreach (var r in j.Arr("records")) w.records.Add(NewBuildingRecord.FromJson(r));
            foreach (var e in j.Arr("log"))
                if (e is List<object> l && l.Count >= 3)
                    w.log.Add(new ConstructionLogEntry { login = (int)JsonObj.ToF(l[0]), kind = (ConstructionEventKind)(int)JsonObj.ToF(l[1]), plotId = (int)JsonObj.ToF(l[2]) });
            w.bans = j.StrList("bans");
            return w;
        }
    }

    /// <summary>Saves the world and player profiles as JSON files (or in memory when no directory is given).</summary>
    public sealed class ServerStore
    {
        readonly string _dir;
        readonly Dictionary<string, string> _memory = new Dictionary<string, string>();
        readonly object _lock = new object();
        /// <summary>Problems worth telling the admin about (corrupt files).</summary>
        public Action<string> log;

        public ServerStore(string directory)
        {
            _dir = directory;
            if (_dir != null) Directory.CreateDirectory(Path.Combine(_dir, "players"));
        }

        public static ServerStore InMemory() => new ServerStore(null);

        public string RootDirectory => _dir;

        string WorldKey => _dir == null ? "world" : Path.Combine(_dir, "world.json");
        string PlayerKey(string name) => _dir == null ? "p:" + FileKey(name) : Path.Combine(_dir, "players", FileKey(name) + ".json");

        static readonly Dictionary<char, char> Fold = new Dictionary<char, char>
        {
            { 'ă', 'a' }, { 'â', 'a' }, { 'î', 'i' }, { 'ș', 's' }, { 'ş', 's' }, { 'ț', 't' }, { 'ţ', 't' }, { 'é', 'e' }, { 'á', 'a' }, { 'ö', 'o' }, { 'ü', 'u' }, { 'ő', 'o' },
        };

        /// <summary>A safe, unique file name for a player name (case-insensitive).</summary>
        public static string FileKey(string name)
        {
            string lower = (name ?? "").Trim().ToLowerInvariant();
            var sb = new StringBuilder();
            foreach (char ch in lower)
            {
                char c = Fold.TryGetValue(ch, out var f) ? f : ch;
                sb.Append((c >= 'a' && c <= 'z') || (c >= '0' && c <= '9') ? c : '_');
            }
            return sb + "_" + ((uint)Rng.StableHash(lower)).ToString("x8");
        }

        string Read(string key)
        {
            lock (_lock)
            {
                if (_dir == null) return _memory.TryGetValue(key, out var s) ? s : null;
                return File.Exists(key) ? File.ReadAllText(key, Encoding.UTF8) : null;
            }
        }

        void Write(string key, string text)
        {
            lock (_lock)
            {
                if (_dir == null) { _memory[key] = text; return; }
                string tmp = key + ".tmp";
                File.WriteAllText(tmp, text, new UTF8Encoding(false));
                if (File.Exists(key))
                {
                    try { File.Replace(tmp, key, null); return; }
                    catch (PlatformNotSupportedException) { }
                    catch (IOException) { }
                    File.Copy(tmp, key, true);
                    File.Delete(tmp);
                }
                else File.Move(tmp, key);
            }
        }

        public WorldSave LoadWorld(int seed, DateTime now)
        {
            string text = Read(WorldKey);
            if (text != null)
            {
                try
                {
                    if (!(MiniJson.Parse(text) is Dictionary<string, object> d) || !d.ContainsKey("seed")) throw new FormatException("not a world file");
                    return WorldSave.FromJson(d);
                }
                catch (Exception e)
                {
                    // Start a new world, but keep the broken file for the admin.
                    KeepBroken(WorldKey);
                    log?.Invoke($"The world file is damaged ({e.Message}); a new world was started and the old file kept as world.json.broken.");
                }
            }
            // A new online world starts on today's date, at the current hour.
            var t = GameTime.FromDateTime(now);
            return new WorldSave { seed = seed, day = t.day, minute = t.minute, created = new DateTimeOffset(now).ToUnixTimeSeconds() };
        }

        public void SaveWorld(WorldSave w) => Write(WorldKey, MiniJson.Serialize(w.ToJson(), true));

        public bool PlayerExists(string name) => Read(PlayerKey(name)) != null;

        public PlayerProfile LoadPlayer(string name)
        {
            string key = PlayerKey(name);
            string text = Read(key);
            if (text == null) return null;
            try
            {
                if (!(MiniJson.Parse(text) is Dictionary<string, object> d) || !d.ContainsKey("name")) throw new FormatException("not a player file");
                return PlayerProfile.FromJson(d);
            }
            catch (Exception e)
            {
                // Treated as a new player; the damaged file is kept so an admin can restore it by hand.
                KeepBroken(key);
                log?.Invoke($"The file of player {name} is damaged ({e.Message}); kept as {Path.GetFileName(key)}.broken.");
                return null;
            }
        }

        void KeepBroken(string key)
        {
            lock (_lock)
            {
                if (_dir == null) { _memory.Remove(key); return; }
                try { File.Copy(key, key + ".broken", true); }
                catch (Exception) { }
            }
        }

        public void SavePlayer(PlayerProfile p) => Write(PlayerKey(p.name), MiniJson.Serialize(p.ToJson(), true));
    }
}
