using System;
using System.Collections.Generic;
using Brasov.Content;
using Brasov.Jobs;
using Brasov.World;

namespace Brasov.Sim
{
    public enum GameMode { Story = 0, Sandbox = 1, Online = 2 }

    /// <summary>Sandbox switches (also used by the online host for server rules).</summary>
    public sealed class SandboxSettings : IJsonWritable
    {
        public bool infiniteMoney;
        public bool needs = true;
        public bool police = true;
        public bool freezeTime;
        public float timeScale = 1f;
        /// <summary>-1 = real weather, otherwise a <see cref="WeatherKind"/>.</summary>
        public int weather = -1;
        public float traffic = 1f;
        public float pedestrians = 1f;
        public bool allJobsUnlocked;
        public bool allQualifications;
        public bool constructionEveryHour;

        public Dictionary<string, object> ToJson() => new Dictionary<string, object>
        {
            { "money", infiniteMoney }, { "needs", needs }, { "police", police }, { "freeze", freezeTime }, { "timeScale", timeScale }, { "weather", weather },
            { "traffic", traffic }, { "peds", pedestrians }, { "jobs", allJobsUnlocked }, { "quals", allQualifications }, { "buildHourly", constructionEveryHour },
        };

        public static SandboxSettings FromJson(object o)
        {
            var j = new JsonObj(o);
            return new SandboxSettings
            {
                infiniteMoney = j.Bool("money"), needs = j.Bool("needs", true), police = j.Bool("police", true), freezeTime = j.Bool("freeze"),
                timeScale = j.Float("timeScale", 1f), weather = j.Int("weather", -1), traffic = j.Float("traffic", 1f), pedestrians = j.Float("peds", 1f),
                allJobsUnlocked = j.Bool("jobs"), allQualifications = j.Bool("quals"), constructionEveryHour = j.Bool("buildHourly"),
            };
        }
    }

    /// <summary>
    /// One save slot. Serialized as JSON with a version number; older versions are migrated on load,
    /// unknown keys from newer versions are kept so a downgrade does not lose data.
    /// </summary>
    public sealed class SaveGame : IJsonWritable
    {
        public const int CurrentVersion = 2;

        public int version = CurrentVersion;
        public string slot = "slot1";
        public string playerName = "";
        public GameMode mode;
        public int seed = 1907;
        public bool darkContent;
        public long createdUnix, savedUnix;
        public double playSeconds;

        public GameTime time = GameTime.FromDate(2026, 12, 11, 9f);
        public V3 position;
        public float yaw;
        public string vehicle;
        public string home = "player_home";

        public Appearance appearance = new Appearance();
        public Needs needs = new Needs();
        public Wallet wallet = new Wallet();
        public Inventory inventory = new Inventory();
        public List<string> qualifications = new List<string>();
        public List<string> ownedVehicles = new List<string>();
        public JobProgress jobs = new JobProgress();
        public StoryState story = new StoryState();
        public PhoneState phone = PhoneState.NewGame();
        public NewsFeed news = new NewsFeed();
        public CrimeState crime = new CrimeState();
        public List<NewBuildingRecord> construction = new List<NewBuildingRecord>();
        public int loginNumber;
        public SandboxSettings sandbox = new SandboxSettings();

        /// <summary>Keys written by a newer version that this version does not understand.</summary>
        public Dictionary<string, object> unknown = new Dictionary<string, object>();

        static readonly HashSet<string> Known = new HashSet<string>
        {
            "version", "slot", "name", "mode", "seed", "dark", "created", "saved", "play", "time", "pos", "yaw", "vehicle", "home", "look", "needs", "wallet",
            "inventory", "quals", "vehicles", "jobs", "story", "phone", "news", "crime", "construction", "login", "sandbox",
        };

        public static SaveGame NewGame(GameMode mode, string playerName, Appearance look, int seed, bool darkContent, GameTime start, long nowUnix)
        {
            var s = new SaveGame
            {
                mode = mode, playerName = playerName ?? "", appearance = look ?? new Appearance(), seed = seed, darkContent = darkContent,
                time = start, createdUnix = nowUnix, savedUnix = nowUnix,
            };
            s.qualifications.Add(Qualifications.LicenseB);
            s.wallet.cash = mode == GameMode.Story ? 180 : 600;
            s.wallet.bank = mode == GameMode.Story ? 1250 : 3000;
            if (mode == GameMode.Sandbox)
            {
                s.sandbox.allJobsUnlocked = true;
                s.ownedVehicles.Add("dacia_logan");
            }
            if (mode == GameMode.Story)
            {
                // The story starts at the railway station with a suitcase.
                if (BrasovMap.Poi("train_station") is PoiDef st) s.position = new V3(st.position.x, 0f, st.position.y);
            }
            else if (BrasovMap.Landmark("player_home") is LandmarkDef home) s.position = new V3(home.position.x, 0f, home.position.y);
            return s;
        }

        public Dictionary<string, object> ToJson()
        {
            var d = new Dictionary<string, object>();
            foreach (var kv in unknown) d[kv.Key] = kv.Value;
            var quals = new List<object>();
            foreach (var q in qualifications) quals.Add(q);
            var veh = new List<object>();
            foreach (var v in ownedVehicles) veh.Add(v);
            var cons = new List<object>();
            foreach (var c in construction) cons.Add(c.ToJson());
            d["version"] = CurrentVersion;
            d["slot"] = slot;
            d["name"] = playerName;
            d["mode"] = (int)mode;
            d["seed"] = seed;
            d["dark"] = darkContent;
            d["created"] = createdUnix;
            d["saved"] = savedUnix;
            d["play"] = playSeconds;
            d["time"] = new List<object> { time.day, time.minute };
            d["pos"] = JsonObj.FromV3(position);
            d["yaw"] = yaw;
            d["vehicle"] = vehicle ?? "";
            d["home"] = home ?? "player_home";
            d["look"] = appearance.ToJson();
            d["needs"] = needs.ToJson();
            d["wallet"] = wallet.ToJson();
            d["inventory"] = inventory.ToJson();
            d["quals"] = quals;
            d["vehicles"] = veh;
            d["jobs"] = jobs.ToJson();
            d["story"] = story.ToJson();
            d["phone"] = phone.ToJson();
            d["news"] = news.ToJson();
            d["crime"] = crime.ToJson();
            d["construction"] = cons;
            d["login"] = loginNumber;
            d["sandbox"] = sandbox.ToJson();
            return d;
        }

        public string Serialize(bool pretty = false) => MiniJson.Serialize(ToJson(), pretty);

        /// <summary>Parses a save. Returns null (with an error message) when the file is not a save.</summary>
        public static SaveGame Deserialize(string json, out string error)
        {
            error = null;
            object root;
            try { root = MiniJson.Parse(json); }
            catch (Exception e) { error = "Invalid JSON: " + e.Message; return null; }
            if (!(root is Dictionary<string, object> raw) || !raw.ContainsKey("version")) { error = "Not a save file."; return null; }
            Migrate(raw);
            var j = new JsonObj(raw);
            var s = new SaveGame
            {
                version = j.Int("version"), slot = j.Str("slot", "slot1"), playerName = j.Str("name"), mode = (GameMode)j.Int("mode"), seed = j.Int("seed", 1907),
                darkContent = j.Bool("dark"), createdUnix = j.Long("created"), savedUnix = j.Long("saved"), playSeconds = j.Num("play"),
                yaw = j.Float("yaw"), vehicle = j.Str("vehicle"), home = j.Str("home", "player_home"), loginNumber = j.Int("login"),
            };
            if (s.vehicle == "") s.vehicle = null;
            var t = j.Arr("time");
            if (t.Count >= 2) s.time = new GameTime((int)JsonObj.ToF(t[0]), JsonObj.ToF(t[1]));
            s.position = j.Vec3("pos");
            if (j.Has("look")) s.appearance = Appearance.FromJson(raw["look"]);
            if (j.Has("needs")) s.needs = Needs.FromJson(raw["needs"]);
            if (j.Has("wallet")) s.wallet = Wallet.FromJson(raw["wallet"]);
            if (j.Has("inventory")) s.inventory = Inventory.FromJson(raw["inventory"]);
            s.qualifications = j.StrList("quals");
            s.ownedVehicles = j.StrList("vehicles");
            if (j.Has("jobs")) s.jobs = JobProgress.FromJson(raw["jobs"]);
            if (j.Has("story")) s.story = StoryState.FromJson(raw["story"]);
            if (j.Has("phone")) s.phone = PhoneState.FromJson(raw["phone"]);
            if (j.Has("news")) s.news = NewsFeed.FromJson(raw["news"]);
            if (j.Has("crime")) s.crime = CrimeState.FromJson(raw["crime"]);
            foreach (var c in j.Arr("construction")) s.construction.Add(NewBuildingRecord.FromJson(c));
            if (j.Has("sandbox")) s.sandbox = SandboxSettings.FromJson(raw["sandbox"]);
            foreach (var kv in raw) if (!Known.Contains(kv.Key)) s.unknown[kv.Key] = kv.Value;
            s.version = CurrentVersion;
            return s;
        }

        /// <summary>Upgrades older save layouts in place.</summary>
        static void Migrate(Dictionary<string, object> raw)
        {
            int v = new JsonObj(raw).Int("version");
            if (v < 2)
            {
                // Version 1 stored the phone contacts as a top-level "contacts" array and had no crime state.
                if (raw.TryGetValue("contacts", out var contacts) && !raw.ContainsKey("phone"))
                {
                    var phone = PhoneState.NewGame().ToJson();
                    phone["contacts"] = contacts;
                    raw["phone"] = phone;
                    raw.Remove("contacts");
                }
                if (!raw.ContainsKey("crime")) raw["crime"] = new CrimeState().ToJson();
                raw["version"] = 2;
            }
        }

        /// <summary>One line for the load menu, e.g. "Story · Chapter 3 · 1.430 lei · 12 December 2026".</summary>
        public string Summary
        {
            get
            {
                string m = mode == GameMode.Story ? Loc.T("Story", "Poveste") : mode == GameMode.Sandbox ? Loc.T("Sandbox", "Sandbox") : Loc.T("Online", "Online");
                string ch = "";
                if (mode == GameMode.Story && story.started)
                    ch = story.finished ? " · " + Loc.T("Completed", "Terminat") : " · " + Loc.T("Chapter", "Capitolul") + " " + (story.chapter + 1);
                return $"{m}{ch} · {Loc.Lei(wallet.Total)} · {time.DateString}";
            }
        }
    }
}
