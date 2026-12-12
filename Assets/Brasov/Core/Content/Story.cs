using System;
using System.Collections.Generic;
using Brasov.Sim;
using Brasov.World;

namespace Brasov.Content
{
    /// <summary>The choice made in chapter 6. With dark content off the story always takes the legit path.</summary>
    public enum StoryPath { Undecided = 0, Legit = 1, Dark = 2 }

    public enum ObjectiveKind
    {
        /// <summary>Get within <c>radius</c> of the place <c>target</c>.</summary>
        Reach,
        /// <summary>Talk to NPC <c>target</c> waiting at <c>place</c>; done when <c>dialogue</c> ends.</summary>
        Talk,
        /// <summary>The phone rings (contact <c>target</c>) as soon as the objective starts; done when <c>dialogue</c> ends.</summary>
        ReceiveCall,
        /// <summary>The player has to call contact <c>target</c>; done when <c>dialogue</c> ends.</summary>
        Call,
        /// <summary>Get hired (any job when <c>target</c> is null).</summary>
        TakeJob,
        /// <summary>Complete <c>count</c> shifts (of job <c>target</c>, or any).</summary>
        Shifts,
        /// <summary>No unpaid bill of type <c>target</c> (a <see cref="BillType"/> name).</summary>
        PayBill,
        /// <summary>Take photos showing <c>count</c> distinct subjects matching <c>target</c> ("site" = any construction site).</summary>
        Photograph,
        /// <summary>Have item <c>target</c> in the inventory.</summary>
        BuyItem,
        /// <summary>Win minigame <c>target</c> (a <see cref="Jobs.Minigame"/> name) at <c>place</c>.</summary>
        Minigame,
        /// <summary>Sleep in a bed at home.</summary>
        Sleep,
        /// <summary>Chase NPC <c>target</c> and reach <c>place</c> within the time limit.</summary>
        Chase,
        /// <summary>Commit crime <c>target</c> (a <see cref="CrimeType"/> name). Dark content only.</summary>
        Crime,
        /// <summary>Generic event reported by the game, e.g. "cablecar".</summary>
        Event,
    }

    public sealed class ObjectiveDef
    {
        public string id;
        public ObjectiveKind kind;
        public LocText text;
        public string target;
        public string place;
        public string dialogue;
        public int count = 1;
        public float radius = 18f;
        /// <summary>Time window (clock hours, from inclusive, to exclusive); -1 = any time.</summary>
        public int hourFrom = -1, hourTo = -1;
        /// <summary>Undecided = on both paths.</summary>
        public StoryPath path = StoryPath.Undecided;
        public bool darkOnly;
        /// <summary>Game minutes to finish (0 = no limit). Failing restarts the objective.</summary>
        public float timeLimit;
        /// <summary>Host actions (see <see cref="GameHost"/>) run by the game when the objective is completed, e.g. "give:dosar_rosu".</summary>
        public string[] onComplete = new string[0];

        public bool HasWindow => hourFrom >= 0 && hourTo >= 0;

        public bool InWindow(GameTime t)
        {
            if (!HasWindow) return true;
            int h = t.HourInt;
            return hourFrom <= hourTo ? h >= hourFrom && h < hourTo : h >= hourFrom || h < hourTo;
        }
    }

    public sealed class ChapterDef
    {
        public int number;
        public string id;
        public LocText title;
        public LocText intro;
        public List<ObjectiveDef> objectives = new List<ObjectiveDef>();
        /// <summary>Weather forced while the chapter runs.</summary>
        public WeatherKind? weather;
        /// <summary>Where the player appears when the chapter starts (null = stays put).</summary>
        public string spawn;
        /// <summary>"junii" = jump the calendar to the next Junii parade morning.</summary>
        public string timeSkip;
        public int reward;
        public LocText headlineLegit, headlineDark;
    }

    public struct StoryPlace
    {
        public string id;
        public LocText name;
        public V2 pos;
        public StoryPlace(string id, LocText name, V2 pos) { this.id = id; this.name = name; this.pos = pos; }
    }

    public enum StoryEventKind { Arrived, DialogueEnded, JobTaken, ShiftCompleted, BillPaid, Photo, ItemBought, MinigameWon, Slept, ChaseWon, ChaseLost, CrimeDone, Custom }

    /// <summary>Something that happened in the game which may move the story forward.</summary>
    public struct StoryEvent
    {
        public StoryEventKind kind;
        public string target;
        public int amount;
        /// <summary>For photos: the subjects in frame, e.g. "site:12", "landmark:black_church", "place:story_playground".</summary>
        public List<string> tags;

        public static StoryEvent Of(StoryEventKind k, string target = null, int amount = 1) => new StoryEvent { kind = k, target = target, amount = amount };
    }

    /// <summary>What the story needs to know about the world each update.</summary>
    public interface IStoryWorld
    {
        bool DarkContent { get; }
        bool TryGetPlace(string id, out V2 pos);
        bool HasItem(string id);
        bool HasUnpaidBill(BillType type);
        V2 PlayerPosition { get; }
        GameTime Now { get; }
    }

    /// <summary>The player's progress through story mode. Pure logic: the game reports events and reads the current objective.</summary>
    public sealed class StoryState : IJsonWritable
    {
        public int chapter;
        public int objective = -1;
        public int progress;
        public StoryPath path;
        public bool started, finished;
        public double objectiveStart;
        public HashSet<string> flags = new HashSet<string>();
        public Dictionary<string, int> relationships = new Dictionary<string, int>();
        public List<string> completed = new List<string>();
        /// <summary>Subjects already counted for the current Photograph objective.</summary>
        public List<string> counted = new List<string>();

        public event Action<ChapterDef> ChapterStarted;
        public event Action<ChapterDef> ChapterCompleted;
        public event Action<ObjectiveDef> ObjectiveStarted;
        public event Action<ObjectiveDef> ObjectiveCompleted;
        public event Action<ObjectiveDef> ObjectiveFailed;
        public event Action StoryFinished;

        public ChapterDef Chapter => chapter >= 0 && chapter < StoryCatalog.Chapters.Count ? StoryCatalog.Chapters[chapter] : null;

        public ObjectiveDef Current
        {
            get
            {
                if (!started || finished) return null;
                var ch = Chapter;
                return ch != null && objective >= 0 && objective < ch.objectives.Count ? ch.objectives[objective] : null;
            }
        }

        public bool HasFlag(string f) => flags.Contains(f);

        public void SetFlag(string f, bool on)
        {
            if (on) flags.Add(f); else flags.Remove(f);
        }

        public int Relationship(string npc) => relationships.TryGetValue(npc, out int v) ? v : 0;

        public void AdjustRelationship(string npc, int delta) => relationships[npc] = Math.Max(-100, Math.Min(100, Relationship(npc) + delta));

        public void SetPath(StoryPath p, bool darkContent)
        {
            if (p == StoryPath.Dark && !darkContent) p = StoryPath.Legit;
            path = p;
            SetFlag("path_legit", p == StoryPath.Legit);
            SetFlag("path_dark", p == StoryPath.Dark);
        }

        public static bool Applies(ObjectiveDef o, StoryPath path, bool dark)
        {
            if (o.darkOnly && !dark) return false;
            if (o.path == StoryPath.Undecided) return true;
            var effective = !dark && path == StoryPath.Dark ? StoryPath.Legit : path;
            return o.path == effective;
        }

        public void Start(bool dark, GameTime now)
        {
            started = true;
            finished = false;
            chapter = 0;
            objective = -1;
            ChapterStarted?.Invoke(Chapter);
            Advance(dark, now);
        }

        /// <summary>Skips the current chapter (debug / sandbox "chapter select").</summary>
        public void JumpToChapter(int index, bool dark, GameTime now)
        {
            started = true;
            finished = false;
            chapter = Math.Max(0, Math.Min(StoryCatalog.Chapters.Count - 1, index));
            objective = -1;
            if (chapter >= 5 && path == StoryPath.Undecided) SetPath(StoryPath.Legit, dark);
            ChapterStarted?.Invoke(Chapter);
            Advance(dark, now);
        }

        void Advance(bool dark, GameTime now)
        {
            while (true)
            {
                objective++;
                progress = 0;
                counted.Clear();
                var ch = Chapter;
                if (ch == null) { Finish(); return; }
                if (objective >= ch.objectives.Count)
                {
                    ChapterCompleted?.Invoke(ch);
                    chapter++;
                    objective = -1;
                    if (Chapter == null) { Finish(); return; }
                    ChapterStarted?.Invoke(Chapter);
                    continue;
                }
                var o = ch.objectives[objective];
                if (!Applies(o, path, dark)) continue;
                objectiveStart = now.TotalMinutes;
                ObjectiveStarted?.Invoke(o);
                return;
            }
        }

        void Finish()
        {
            if (finished) return;
            finished = true;
            chapter = StoryCatalog.Chapters.Count - 1;
            StoryFinished?.Invoke();
        }

        void Complete(ObjectiveDef o, bool dark, GameTime now)
        {
            completed.Add(o.id);
            ObjectiveCompleted?.Invoke(o);
            Advance(dark, now);
        }

        /// <summary>Reports a game event. Returns true when it counted for the current objective.</summary>
        public bool Notify(StoryEvent e, bool dark, GameTime now)
        {
            var o = Current;
            if (o == null) return false;
            if (e.kind == StoryEventKind.ChaseLost && o.kind == ObjectiveKind.Chase && e.target == o.target)
            {
                Fail(o, now);
                return true;
            }
            int add = Matches(o, e, now);
            if (add <= 0) return false;
            progress += add;
            if (progress >= o.count) Complete(o, dark, now);
            return true;
        }

        int Matches(ObjectiveDef o, StoryEvent e, GameTime now)
        {
            switch (o.kind)
            {
                case ObjectiveKind.Reach:
                    return e.kind == StoryEventKind.Arrived && e.target == o.target && o.InWindow(now) ? 1 : 0;
                case ObjectiveKind.Talk:
                case ObjectiveKind.ReceiveCall:
                case ObjectiveKind.Call:
                    return e.kind == StoryEventKind.DialogueEnded && e.target == o.dialogue ? o.count : 0;
                case ObjectiveKind.TakeJob:
                    return e.kind == StoryEventKind.JobTaken && (o.target == null || o.target == e.target) ? 1 : 0;
                case ObjectiveKind.Shifts:
                    return e.kind == StoryEventKind.ShiftCompleted && (o.target == null || o.target == e.target) ? Math.Max(1, e.amount) : 0;
                case ObjectiveKind.PayBill:
                    return e.kind == StoryEventKind.BillPaid && e.target == o.target ? o.count : 0;
                case ObjectiveKind.BuyItem:
                    return e.kind == StoryEventKind.ItemBought && e.target == o.target ? Math.Max(1, e.amount) : 0;
                case ObjectiveKind.Minigame:
                    return e.kind == StoryEventKind.MinigameWon && e.target == o.target ? 1 : 0;
                case ObjectiveKind.Sleep:
                    return e.kind == StoryEventKind.Slept ? 1 : 0;
                case ObjectiveKind.Chase:
                    return e.kind == StoryEventKind.ChaseWon && e.target == o.target ? 1 : 0;
                case ObjectiveKind.Crime:
                    return e.kind == StoryEventKind.CrimeDone && e.target == o.target ? 1 : 0;
                case ObjectiveKind.Event:
                    return e.kind == StoryEventKind.Custom && e.target == o.target ? 1 : 0;
                case ObjectiveKind.Photograph:
                    if (e.kind != StoryEventKind.Photo || e.tags == null) return 0;
                    int n = 0;
                    foreach (var tag in e.tags)
                    {
                        bool match = o.target == "site" ? tag.StartsWith("site:", StringComparison.Ordinal) : tag == o.target;
                        if (match && !counted.Contains(tag)) { counted.Add(tag); n++; }
                    }
                    return n;
            }
            return 0;
        }

        void Fail(ObjectiveDef o, GameTime now)
        {
            progress = 0;
            counted.Clear();
            objectiveStart = now.TotalMinutes;
            ObjectiveFailed?.Invoke(o);
        }

        /// <summary>
        /// Checks objectives the world can answer by itself: arriving somewhere, owning an item,
        /// a paid bill, time limits. Call a few times per second.
        /// </summary>
        public void Update(IStoryWorld w)
        {
            var o = Current;
            if (o == null) return;
            var now = w.Now;
            bool dark = w.DarkContent;
            if (!Applies(o, path, dark)) { objective--; Advance(dark, now); return; }
            if (o.timeLimit > 0f && now.TotalMinutes - objectiveStart > o.timeLimit) { Fail(o, now); return; }
            switch (o.kind)
            {
                case ObjectiveKind.Reach:
                    if (o.InWindow(now) && w.TryGetPlace(o.target, out var p) && V2.Distance(p, w.PlayerPosition) <= o.radius)
                        Notify(StoryEvent.Of(StoryEventKind.Arrived, o.target), dark, now);
                    break;
                case ObjectiveKind.BuyItem:
                    if (w.HasItem(o.target)) { progress = o.count; Complete(o, dark, now); }
                    break;
                case ObjectiveKind.PayBill:
                    if (Enum.TryParse(o.target, out BillType bt) && !w.HasUnpaidBill(bt)) Complete(o, dark, now);
                    break;
            }
        }

        /// <summary>Text for the HUD, e.g. "Photograph 3 construction sites (1/3)".</summary>
        public LocText ObjectiveText
        {
            get
            {
                var o = Current;
                if (o == null) return default;
                if (o.count > 1) return LocText.Concat(o.text, new LocText($" ({progress}/{o.count})", $" ({progress}/{o.count})"));
                return o.text;
            }
        }

        public Dictionary<string, object> ToJson()
        {
            var fl = new List<object>();
            foreach (var f in flags) fl.Add(f);
            var rel = new Dictionary<string, object>();
            foreach (var kv in relationships) rel[kv.Key] = kv.Value;
            var done = new List<object>();
            foreach (var c in completed) done.Add(c);
            var cnt = new List<object>();
            foreach (var c in counted) cnt.Add(c);
            return new Dictionary<string, object>
            {
                { "chapter", chapter }, { "objective", objective }, { "progress", progress }, { "path", (int)path }, { "started", started }, { "finished", finished },
                { "objStart", objectiveStart }, { "flags", fl }, { "rel", rel }, { "done", done }, { "counted", cnt },
            };
        }

        public static StoryState FromJson(object o)
        {
            var j = new JsonObj(o);
            var s = new StoryState
            {
                chapter = j.Int("chapter"), objective = j.Int("objective", -1), progress = j.Int("progress"), path = (StoryPath)j.Int("path"),
                started = j.Bool("started"), finished = j.Bool("finished"), objectiveStart = j.Num("objStart"),
            };
            foreach (var f in j.StrList("flags")) s.flags.Add(f);
            foreach (var kv in j.Obj("rel").Raw) s.relationships[kv.Key] = (int)JsonObj.ToF(kv.Value);
            s.completed.AddRange(j.StrList("done"));
            s.counted.AddRange(j.StrList("counted"));
            return s;
        }
    }

    /// <summary>The story of "După Blocurile Gri": nine chapters, from the return to Brașov to the Junii parade.</summary>
    public static class StoryCatalog
    {
        /// <summary>Places used only by the story (others resolve to POIs, landmarks and bus stops).</summary>
        public static readonly Dictionary<string, StoryPlace> Places = new Dictionary<string, StoryPlace>
        {
            { "costel_bench", new StoryPlace("costel_bench", new LocText("Nea Costel's bench", "Banca lui nea Costel"), new V2(1500, -766)) },
            { "story_meeting", new StoryPlace("story_meeting", new LocText("In front of entrance B, Block 12", "În fața scării B, Blocul 12"), new V2(1530, -772)) },
            { "story_playground", new StoryPlace("story_playground", new LocText("The playground behind Block 12", "Locul de joacă din spatele Blocului 12"), new V2(1585, -836)) },
            { "story_parking", new StoryPlace("story_parking", new LocText("The parking lot by Block 12", "Parcarea de lângă Blocul 12"), new V2(1548, -802)) },
            { "mama_home", new StoryPlace("mama_home", new LocText("Mum's flat in Astra", "Apartamentul mamei din Astra"), new V2(2520, 1262)) },
            { "albu_office", new StoryPlace("albu_office", new LocText("Albu Imobiliare office", "Biroul Albu Imobiliare"), new V2(430, 1010)) },
        };

        public static bool TryResolvePlace(string id, CityLayout city, out V2 pos)
        {
            pos = V2.Zero;
            if (string.IsNullOrEmpty(id)) return false;
            if (Places.TryGetValue(id, out var sp)) { pos = sp.pos; return true; }
            var poi = city?.FindPoi(id);
            if (poi != null) { pos = poi.pos; return true; }
            var authored = BrasovMap.Poi(id);
            if (authored != null) { pos = authored.position; return true; }
            var lm = BrasovMap.Landmark(id);
            if (lm != null) { pos = lm.position; return true; }
            var stop = BrasovMap.Stop(id);
            if (stop != null) { pos = stop.position; return true; }
            return false;
        }

        public static LocText PlaceName(string id)
        {
            if (id == null) return default;
            if (Places.TryGetValue(id, out var sp)) return sp.name;
            var poi = BrasovMap.Poi(id);
            if (poi != null) return poi.name;
            var lm = BrasovMap.Landmark(id);
            if (lm != null) return lm.name;
            var stop = BrasovMap.Stop(id);
            return stop != null ? new LocText(stop.name, stop.name) : new LocText(id, id);
        }

        /// <summary>The next Junii parade morning on or after <paramref name="from"/>.</summary>
        public static GameTime NextJuniiMorning(GameTime from)
        {
            var d = CityCalendar.JuniiParade(from.Year);
            if (d.Date < from.Date) d = CityCalendar.JuniiParade(from.Year + 1);
            return GameTime.FromDate(d.Year, d.Month, d.Day, 8f);
        }

        static List<ChapterDef> _chapters;
        public static List<ChapterDef> Chapters => _chapters ?? (_chapters = Build());

        static ObjectiveDef O(string id, ObjectiveKind k, string en, string ro, string target = null, string place = null, string dialogue = null)
            => new ObjectiveDef { id = id, kind = k, text = new LocText(en, ro), target = target, place = place, dialogue = dialogue };

        static ObjectiveDef Legit(ObjectiveDef o) { o.path = StoryPath.Legit; return o; }
        static ObjectiveDef Dark(ObjectiveDef o) { o.path = StoryPath.Dark; o.darkOnly = true; return o; }
        static ObjectiveDef Window(ObjectiveDef o, int from, int to) { o.hourFrom = from; o.hourTo = to; return o; }
        static ObjectiveDef Count(ObjectiveDef o, int n) { o.count = n; return o; }
        static ObjectiveDef Radius(ObjectiveDef o, float r) { o.radius = r; return o; }
        static ObjectiveDef Limit(ObjectiveDef o, float minutes) { o.timeLimit = minutes; return o; }
        static ObjectiveDef Reward(ObjectiveDef o, params string[] actions) { o.onComplete = actions; return o; }

        static List<ChapterDef> Build()
        {
            var list = new List<ChapterDef>();

            list.Add(new ChapterDef
            {
                number = 1, id = "intoarcerea", spawn = "train_station",
                title = new LocText("The Return", "Întoarcerea"),
                intro = new LocText(
                    "After eight years of building other people's houses in Spain, you are back in Brașov. Grandma left you her flat in Block 12, Răcădău. From the train window the city looks the same. It isn't.",
                    "După opt ani în care ai construit casele altora în Spania, te-ai întors la Brașov. Bunica ți-a lăsat apartamentul ei din Blocul 12, Răcădău. De la geamul trenului, orașul arată la fel. Dar nu e."),
                objectives =
                {
                    O("c1_call", ObjectiveKind.ReceiveCall, "Answer Mum's call", "Răspunde la telefon: Mama", "mama", null, "ch1_mama_arrival"),
                    Radius(O("c1_home", ObjectiveKind.Reach, "Get to Block 12 in Răcădău (bus 4, then 2 — or a taxi, or on foot)", "Ajungi la Blocul 12 din Răcădău (autobuzul 4, apoi 2 — sau taxi, sau pe jos)", "player_home"), 30f),
                    O("c1_costel", ObjectiveKind.Talk, "Talk to Nea Costel on the bench", "Vorbește cu nea Costel de pe bancă", "costel", "costel_bench", "ch1_costel"),
                    O("c1_keys", ObjectiveKind.Talk, "Get the keys from Doamna Viorica", "Ia cheile de la doamna Viorica", "viorica", "story_meeting", "ch1_viorica"),
                    O("c1_sleep", ObjectiveKind.Sleep, "Sleep in your new home", "Dormi în noua ta casă"),
                },
            });

            list.Add(new ChapterDef
            {
                number = 2, id = "primul_job", reward = 0,
                title = new LocText("The First Job", "Primul job"),
                intro = new LocText(
                    "Your savings won't last. The maintenance bill is due and the fridge is empty. Radu, your old desk mate, says the city is full of work for anyone who isn't picky.",
                    "Economiile nu țin mult. Întreținerea trebuie plătită, iar frigiderul e gol. Radu, colegul tău de bancă, zice că orașul e plin de muncă pentru cine nu stă să aleagă."),
                objectives =
                {
                    O("c2_radu", ObjectiveKind.ReceiveCall, "Answer Radu's call", "Răspunde la telefon: Radu", "radu", null, "ch2_radu_call"),
                    O("c2_job", ObjectiveKind.TakeJob, "Get a job (Jobs app on your phone, or visit a workplace)", "Găsește-ți un job (aplicația Joburi sau mergi la un loc de muncă)"),
                    O("c2_shift", ObjectiveKind.Shifts, "Finish your first shift", "Termină prima tură"),
                    O("c2_bill", ObjectiveKind.PayBill, "Pay the maintenance (Bank app or Doamna Viorica)", "Plătește întreținerea (aplicația Bancă sau la doamna Viorica)", "Maintenance"),
                    O("c2_mama", ObjectiveKind.Call, "Call Mum with the good news", "Sun-o pe mama cu vestea cea bună", "mama", null, "ch2_mama_job"),
                },
            });

            list.Add(new ChapterDef
            {
                number = 3, id = "orasul_s_a_schimbat",
                title = new LocText("The City Has Changed", "Orașul s-a schimbat"),
                intro = new LocText(
                    "Every time you look away, a new block appears. On the bench in front of Block 12, Nea Costel counts cranes the way other people count sheep.",
                    "De fiecare dată când te uiți în altă parte, apare un bloc nou. Pe banca din fața Blocului 12, nea Costel numără macaralele cum numără alții oile."),
                headlineLegit = new LocText("Who is building on our green spaces? An investigation", "Cine construiește pe spațiile noastre verzi? O anchetă"),
                objectives =
                {
                    O("c3_costel", ObjectiveKind.Talk, "Sit with Nea Costel", "Stai puțin cu nea Costel", "costel", "costel_bench", "ch3_costel"),
                    O("c3_ioana", ObjectiveKind.ReceiveCall, "Answer the unknown number", "Răspunde la numărul necunoscut", "ioana", null, "ch3_ioana_call"),
                    Count(O("c3_photos", ObjectiveKind.Photograph, "Photograph construction sites with the phone camera", "Fotografiază șantiere cu camera telefonului", "site"), 3),
                    Radius(O("c3_newsroom", ObjectiveKind.Reach, "Bring the photos to the Ecoul Bârsei newsroom", "Du pozele la redacția Ecoul Bârsei", "newsroom"), 20f),
                    O("c3_talk", ObjectiveKind.Talk, "Show the photos to Ioana", "Arată-i pozele Ioanei", "ioana", "newsroom", "ch3_ioana_newsroom"),
                },
            });

            list.Add(new ChapterDef
            {
                number = 4, id = "tampa",
                title = new LocText("Tâmpa", "Tâmpa"),
                intro = new LocText(
                    "From the top of Tâmpa you can see the whole city: the old town, the grey blocks, the new glass towers. Ioana wants to check something from up there.",
                    "De pe Tâmpa se vede tot orașul: centrul vechi, blocurile gri, turnurile noi de sticlă. Ioana vrea să verifice ceva de acolo, de sus."),
                objectives =
                {
                    O("c4_call", ObjectiveKind.ReceiveCall, "Answer Ioana's call", "Răspunde la telefon: Ioana", "ioana", null, "ch4_ioana_call"),
                    Window(O("c4_base", ObjectiveKind.Talk, "Meet Ioana at the Tâmpa cable car (08:00–18:00)", "Întâlnește-te cu Ioana la telecabina de pe Tâmpa (08:00–18:00)", "ioana", "cablecar_base", "ch4_ioana_base"), 8, 18),
                    Radius(O("c4_top", ObjectiveKind.Reach, "Get to the top of Tâmpa (cable car or the serpentine trail)", "Urcă pe Tâmpa (cu telecabina sau pe serpentine)", "cablecar_top"), 45f),
                    O("c4_photo", ObjectiveKind.Photograph, "Photograph the playground behind Block 12 from the summit", "Fotografiază locul de joacă din spatele Blocului 12 de pe vârf", "place:story_playground"),
                    O("c4_summit", ObjectiveKind.Talk, "Talk to Ioana at the summit", "Vorbește cu Ioana pe vârf", "ioana", "cablecar_top", "ch4_ioana_summit"),
                },
            });

            list.Add(new ChapterDef
            {
                number = 5, id = "sedinta_de_bloc",
                title = new LocText("The Block Meeting", "Ședința de bloc"),
                intro = new LocText(
                    "A note is taped inside the lift: \"URGENT block meeting, today at 19:00 in front of entrance B. Attendance compulsory. — The Administrator\".",
                    "Un bilet e lipit în lift: „Ședință de bloc URGENTĂ, azi la ora 19:00, în fața scării B. Prezența obligatorie. — Administratorul”."),
                headlineLegit = new LocText("Răcădău residents vote on a ten-storey project behind their block", "Locatarii din Răcădău au votat un proiect de zece etaje din spatele blocului"),
                objectives =
                {
                    O("c5_call", ObjectiveKind.ReceiveCall, "Answer Doamna Viorica's call", "Răspunde la telefon: doamna Viorica", "viorica", null, "ch5_viorica_call"),
                    Window(O("c5_meeting", ObjectiveKind.Talk, "Attend the block meeting in front of entrance B (19:00–22:00)", "Mergi la ședința de bloc din fața scării B (19:00–22:00)", "albu", "story_meeting", "ch5_meeting"), 19, 22),
                    O("c5_costel", ObjectiveKind.Talk, "Talk to Nea Costel after the meeting", "Vorbește cu nea Costel după ședință", "costel", "costel_bench", "ch5_costel_after"),
                },
            });

            list.Add(new ChapterDef
            {
                number = 6, id = "gica",
                title = new LocText("Gică", "Gică"),
                intro = new LocText(
                    "The Garages: a row of rusty metal boxes, a Dacia up on bricks and music from a phone speaker. Gică was the kid who could start any car with a screwdriver. Some things never change.",
                    "Garajele: un șir de cutii de tablă ruginite, o Dacie pe cărămizi și muzică dintr-un telefon. Gică era copilul care pornea orice mașină cu o șurubelniță. Unele lucruri nu se schimbă niciodată."),
                objectives =
                {
                    Radius(O("c6_find", ObjectiveKind.Reach, "Find Gică at the Garages near Bartolomeu", "Găsește-l pe Gică la Garaje, lângă Bartolomeu", "gang_garages"), 35f),
                    O("c6_gica", ObjectiveKind.Talk, "Talk to Gică", "Vorbește cu Gică", "gica", "gang_garages", "ch6_gica"),
                    Legit(Radius(O("c6_police", ObjectiveKind.Reach, "Go to the Municipal Police", "Mergi la Poliția Municipiului", "police_hq"), 25f)),
                    Legit(O("c6_pop", ObjectiveKind.Talk, "Tell Agent Pop what you know", "Spune-i agentului Pop ce știi", "pop", "police_hq", "ch6_pop_legit")),
                    Dark(O("c6_audi", ObjectiveKind.Crime, "Bring the black Audi from Coresi to the Garages", "Adu Audi-ul negru din Coresi la Garaje", nameof(CrimeType.CarTheft))),
                    Dark(O("c6_after", ObjectiveKind.ReceiveCall, "Answer Gică's call", "Răspunde la telefon: Gică", "gica", null, "ch6_gica_after")),
                },
            });

            list.Add(new ChapterDef
            {
                number = 7, id = "iarna", weather = WeatherKind.Snow,
                title = new LocText("Winter", "Iarna"),
                intro = new LocText(
                    "The first real snow covers Brașov overnight. The city slows down, Poiana fills with skiers, and Mum's voice on the phone sounds tired.",
                    "Prima zăpadă adevărată acoperă Brașovul peste noapte. Orașul încetinește, Poiana se umple de schiori, iar vocea mamei la telefon sună obosită."),
                headlineLegit = new LocText("Snow storm: Brașov digs itself out", "Furtună de zăpadă: Brașovul iese de sub nămeți"),
                headlineDark = new LocText("Snow storm: Brașov digs itself out", "Furtună de zăpadă: Brașovul iese de sub nămeți"),
                objectives =
                {
                    O("c7_call", ObjectiveKind.ReceiveCall, "Answer Mum's call", "Răspunde la telefon: Mama", "mama", null, "ch7_mama_sick"),
                    O("c7_pills", ObjectiveKind.BuyItem, "Buy painkillers at a pharmacy", "Cumpără analgezice de la o farmacie", "paracetamol"),
                    O("c7_tea", ObjectiveKind.BuyItem, "Buy mountain tea", "Cumpără ceai de munte", "ceai"),
                    O("c7_mama", ObjectiveKind.Talk, "Take the medicine to Mum in Astra", "Du-i medicamentele mamei, în Astra", "mama", "mama_home", "ch7_mama_home"),
                    O("c7_costel", ObjectiveKind.Talk, "Nea Costel needs help in the parking lot", "Nea Costel are nevoie de ajutor în parcare", "costel", "story_parking", "ch7_costel_snow"),
                    O("c7_dig", ObjectiveKind.Minigame, "Dig Nea Costel's car out of the snow", "Scoate mașina lui nea Costel din zăpadă", nameof(Jobs.Minigame.Hold), "story_parking"),
                    O("c7_ioana", ObjectiveKind.ReceiveCall, "Answer Ioana's call", "Răspunde la telefon: Ioana", "ioana", null, "ch7_ioana_call"),
                },
            });

            list.Add(new ChapterDef
            {
                number = 8, id = "dovada",
                title = new LocText("The Evidence", "Dovada"),
                intro = new LocText(
                    "A permit is just a piece of paper. Unless it's the wrong piece of paper.",
                    "O autorizație e doar o bucată de hârtie. Doar dacă nu e bucata greșită de hârtie."),
                headlineLegit = new LocText("Police open a corruption file at City Hall", "Poliția deschide un dosar de corupție la Primărie"),
                headlineDark = new LocText("Break-in at a developer's office in the new centre", "Spargere la biroul unui dezvoltator din Centrul Nou"),
                objectives =
                {
                    Legit(Window(Radius(O("c8_cityhall", ObjectiveKind.Reach, "Go to the City Hall archive (open 09:00–16:00)", "Mergi la arhiva Primăriei (deschisă 09:00–16:00)", "city_hall"), 30f), 9, 16)),
                    Legit(O("c8_archive", ObjectiveKind.Minigame, "Search the approvals file", "Cercetează dosarul de avizare", nameof(Jobs.Minigame.Typing), "city_hall")),
                    Legit(O("c8_ioana", ObjectiveKind.Talk, "Show Ioana what you found", "Arată-i Ioanei ce ai găsit", "ioana", "newsroom", "ch8_ioana_legit")),
                    Legit(O("c8_pop", ObjectiveKind.Talk, "Take the documents to Agent Pop", "Du documentele agentului Pop", "pop", "police_hq", "ch8_pop")),
                    Dark(O("c8_gcall", ObjectiveKind.ReceiveCall, "Answer Gică's call", "Răspunde la telefon: Gică", "gica", null, "ch8_gica_call")),
                    Dark(Window(Radius(O("c8_office", ObjectiveKind.Reach, "Meet Gică at Albu's office between 01:00 and 04:00", "Întâlnește-te cu Gică la biroul lui Albu între 01:00 și 04:00", "albu_office"), 20f), 1, 4)),
                    Dark(Reward(O("c8_safe", ObjectiveKind.Minigame, "Open the safe", "Deschide seiful", nameof(Jobs.Minigame.Repair), "albu_office"), "give:dosar_rosu")),
                    Dark(O("c8_folder", ObjectiveKind.Talk, "Look at the red folder with Gică", "Uită-te în dosarul roșu cu Gică", "gica", "albu_office", "ch8_gica_folder")),
                    O("c8_threat", ObjectiveKind.ReceiveCall, "Answer the unknown number", "Răspunde la numărul necunoscut", "albu", null, "ch8_albu_threat"),
                },
            });

            list.Add(new ChapterDef
            {
                number = 9, id = "junii", timeSkip = "junii",
                title = new LocText("The Junii of Brașov", "Junii Brașovului"),
                intro = new LocText(
                    "On the Sunday after Easter the Junii ride through Șchei in their old costumes, as they have for centuries. This year the whole city is in the streets — and so is Albu.",
                    "În duminica de după Paști, Junii călăresc prin Șchei în costumele lor vechi, ca de secole. Anul acesta tot orașul e pe străzi — inclusiv Albu."),
                headlineLegit = new LocText("Developer detained at Ghimbav airport; Răcădău playground saved", "Dezvoltator reținut pe aeroportul Ghimbav; locul de joacă din Răcădău, salvat"),
                headlineDark = new LocText("Developer Albu vanishes; his company has new owners", "Dezvoltatorul Albu a dispărut; firma lui are noi proprietari"),
                objectives =
                {
                    Radius(O("c9_parade", ObjectiveKind.Reach, "Go to the Junii parade at Șchei Gate", "Mergi la parada Junilor de la Poarta Șchei", "schei_gate"), 30f),
                    O("c9_costel", ObjectiveKind.Talk, "Find Nea Costel among the riders", "Găsește-l pe nea Costel printre călăreți", "costel", "schei_gate", "ch9_costel_junii"),
                    Legit(O("c9_pcall", ObjectiveKind.ReceiveCall, "Answer Agent Pop's call", "Răspunde la telefon: agentul Pop", "pop", null, "ch9_pop_call")),
                    Legit(Limit(O("c9_chase", ObjectiveKind.Chase, "Stop Albu before he reaches the airport", "Oprește-l pe Albu înainte să ajungă la aeroport", "albu", "airport"), 240f)),
                    Legit(O("c9_arrest", ObjectiveKind.Talk, "Meet Agent Pop at the check-in desks", "Întâlnește-te cu agentul Pop la ghișeele de check-in", "pop", "airport", "ch9_pop_arrest")),
                    Dark(O("c9_gcall", ObjectiveKind.ReceiveCall, "Answer Gică's call", "Răspunde la telefon: Gică", "gica", null, "ch9_gica_call")),
                    Dark(Limit(O("c9_gchase", ObjectiveKind.Chase, "Catch Albu and bring him to the Garages", "Prinde-l pe Albu și du-l la Garaje", "albu", "gang_garages"), 240f)),
                    Dark(O("c9_gend", ObjectiveKind.Talk, "Talk to Gică at the Garages", "Vorbește cu Gică la Garaje", "gica", "gang_garages", "ch9_gica_end")),
                    O("c9_finale", ObjectiveKind.Talk, "Join the celebration at Solomon's Rocks", "Mergi la sărbătoarea de la Pietrele lui Solomon", "mama", "solomon_rocks", "ch9_finale"),
                },
            });

            return list;
        }

        // ------------------------------------------------------------------------------------------------
        // Dialogue registry (story trees are in StoryDialogues.cs).
        // ------------------------------------------------------------------------------------------------

        static Dictionary<string, DialogueTree> _dialogues;

        public static Dictionary<string, DialogueTree> Dialogues => _dialogues ?? (_dialogues = StoryDialogues.Build());

        public static DialogueTree Dialogue(string id) => id != null && Dialogues.TryGetValue(id, out var t) ? t : null;

        /// <summary>Every dialogue id an objective refers to (for tests and preloading).</summary>
        public static IEnumerable<string> ReferencedDialogues()
        {
            foreach (var c in Chapters)
                foreach (var o in c.objectives)
                    if (o.dialogue != null) yield return o.dialogue;
        }
    }
}
