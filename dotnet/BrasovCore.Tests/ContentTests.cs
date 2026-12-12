using System;
using System.Collections.Generic;
using System.Linq;
using Brasov;
using Brasov.Content;
using Brasov.Gfx;
using Brasov.Jobs;
using Brasov.Sim;
using Brasov.World;
using Xunit;

namespace Brasov.Tests
{
    /// <summary>The story's view of a save game, as the Unity StoryDirector provides it.</summary>
    sealed class SaveWorld : IStoryWorld
    {
        public SaveGame save;
        public V2 pos;
        public bool DarkContent => save.darkContent;
        public bool TryGetPlace(string id, out V2 p) => StoryCatalog.TryResolvePlace(id, null, out p);
        public bool HasItem(string id) => save.inventory.Has(id);
        public bool HasUnpaidBill(BillType t) => save.wallet.bills.Any(b => b.type == t && !b.paid);
        public V2 PlayerPosition => pos;
        public GameTime Now => save.time;
    }

    sealed class FakeHost : IDialogueHost
    {
        public bool dark;
        public long money;
        public readonly HashSet<string> flags = new HashSet<string>();
        public readonly HashSet<string> items = new HashSet<string>();
        public readonly Dictionary<string, int> rel = new Dictionary<string, int>();
        public readonly List<string> executed = new List<string>();
        public bool DarkContent => dark;
        public bool HasFlag(string f) => flags.Contains(f);
        public void SetFlag(string f, bool v) { if (v) flags.Add(f); else flags.Remove(f); }
        public long Money => money;
        public bool HasItem(string id, int count) => items.Contains(id);
        public int Relationship(string npc) => rel.TryGetValue(npc, out var v) ? v : 0;
        public void Execute(string a) => executed.Add(a);
    }

    public class StoryTests
    {
        static bool InMap(V2 p) => p.x >= BrasovMap.MinX && p.x <= BrasovMap.MaxX && p.y >= BrasovMap.MinY && p.y <= BrasovMap.MaxY;

        static IEnumerable<(DialogueTree tree, string action)> AllActions()
        {
            foreach (var t in StoryCatalog.Dialogues.Values)
                foreach (var n in t.nodes.Values)
                {
                    foreach (var a in n.actions) yield return (t, a);
                    foreach (var c in n.choices) foreach (var a in c.actions) yield return (t, a);
                }
            foreach (var ch in StoryCatalog.Chapters)
                foreach (var o in ch.objectives)
                    foreach (var a in o.onComplete) yield return (null, a);
        }

        static IEnumerable<string> ConditionFlags(string cond)
        {
            if (string.IsNullOrEmpty(cond)) yield break;
            foreach (var raw in cond.Split('&'))
            {
                var c = raw.Trim().TrimStart('!');
                if (c.StartsWith("flag:")) yield return c.Substring(5);
            }
        }

        [Fact]
        public void EveryDialogueIsUsedWellFormedAndReachable()
        {
            var used = StoryCatalog.ReferencedDialogues().ToList();
            Assert.Equal(used.Count, used.Distinct().Count());
            foreach (var id in used) Assert.True(StoryCatalog.Dialogue(id) != null, "missing dialogue " + id);
            foreach (var id in StoryCatalog.Dialogues.Keys) Assert.Contains(id, used);

            foreach (var t in StoryCatalog.Dialogues.Values)
            {
                Assert.Empty(t.BrokenLinks());
                var seen = new HashSet<string>();
                var stack = new Stack<string>();
                stack.Push(t.start);
                while (stack.Count > 0)
                {
                    var id = stack.Pop();
                    if (id == null || !seen.Add(id)) continue;
                    var n = t.Node(id);
                    if (n == null) continue;
                    stack.Push(n.next);
                    stack.Push(n.elseNext);
                    foreach (var c in n.choices) stack.Push(c.next);
                }
                var unreachable = t.nodes.Keys.Where(k => !seen.Contains(k)).ToList();
                Assert.True(unreachable.Count == 0, t.id + ": unreachable nodes " + string.Join(",", unreachable));
                foreach (var s in t.Speakers())
                    Assert.True(s == "player" || s == "narrator" || Cast.Get(s) != null, t.id + ": unknown speaker " + s);
                foreach (var n in t.nodes.Values)
                {
                    Assert.False(string.IsNullOrWhiteSpace(n.text.en), t.id + "/" + n.id + " has no English text");
                    Assert.False(string.IsNullOrWhiteSpace(n.text.ro), t.id + "/" + n.id + " has no Romanian text");
                    foreach (var c in n.choices)
                        Assert.False(string.IsNullOrWhiteSpace(c.text.en) || string.IsNullOrWhiteSpace(c.text.ro), t.id + "/" + n.id + " choice text");
                }
            }
        }

        [Fact]
        public void StoryReferencesResolve()
        {
            var places = new List<string>();
            foreach (var ch in StoryCatalog.Chapters)
            {
                Assert.False(string.IsNullOrWhiteSpace(ch.title.ro));
                Assert.False(string.IsNullOrWhiteSpace(ch.intro.en));
                if (ch.spawn != null) places.Add(ch.spawn);
                foreach (var o in ch.objectives)
                {
                    Assert.False(string.IsNullOrWhiteSpace(o.text.en), o.id);
                    Assert.False(string.IsNullOrWhiteSpace(o.text.ro), o.id);
                    if (o.place != null) places.Add(o.place);
                    if (o.path == StoryPath.Dark) Assert.True(o.darkOnly, o.id + " is on the dark path but not dark-only");
                    switch (o.kind)
                    {
                        case ObjectiveKind.Reach: places.Add(o.target); break;
                        case ObjectiveKind.Talk:
                            Assert.True(Cast.Get(o.target) != null, o.id + ": unknown NPC " + o.target);
                            Assert.NotNull(o.place);
                            break;
                        case ObjectiveKind.ReceiveCall:
                        case ObjectiveKind.Call:
                            Assert.True(ContactBook.Get(o.target) != null, o.id + ": unknown contact " + o.target);
                            break;
                        case ObjectiveKind.Chase:
                            Assert.NotNull(Cast.Get(o.target));
                            Assert.NotNull(o.place);
                            Assert.True(o.timeLimit >= 120f, o.id + ": chase too short to drive");
                            break;
                        case ObjectiveKind.BuyItem: Assert.True(ItemCatalog.Get(o.target) != null, o.id + ": unknown item " + o.target); break;
                        case ObjectiveKind.Minigame: Assert.True(Enum.TryParse<Minigame>(o.target, out _), o.id); break;
                        case ObjectiveKind.Crime: Assert.True(Enum.TryParse<CrimeType>(o.target, out _) && o.darkOnly, o.id); break;
                        case ObjectiveKind.PayBill: Assert.True(Enum.TryParse<BillType>(o.target, out _), o.id); break;
                    }
                }
            }
            foreach (var p in places)
            {
                Assert.True(StoryCatalog.TryResolvePlace(p, null, out var pos), "unknown place " + p);
                Assert.True(InMap(pos), p + " is outside the map");
                Assert.False(string.IsNullOrWhiteSpace(StoryCatalog.PlaceName(p).ro));
            }

            var setFlags = new HashSet<string> { "path_legit", "path_dark" };
            foreach (var (t, a) in AllActions())
            {
                var parts = a.Split(':');
                string where = (t?.id ?? "objective") + ": " + a;
                switch (parts[0])
                {
                    case "set": setFlags.Add(parts[1]); break;
                    case "clear": break;
                    case "give":
                    case "take": Assert.True(ItemCatalog.Get(parts[1]) != null, where); break;
                    case "unlock": Assert.True(ContactBook.Get(parts[1]) != null, where); break;
                    case "rel": Assert.True(Cast.Get(parts[1]) != null && int.TryParse(parts[2].TrimStart('+'), out _), where); break;
                    case "offer": Assert.True(JobCatalog.Get(parts[1]) != null, where); break;
                    case "path": Assert.Contains(parts[1], new[] { "legit", "dark" }); break;
                    case "money": Assert.True(int.TryParse(parts[1].TrimStart('+'), out _), where); break;
                    case "bill": Assert.Equal(3, parts.Length); break;
                    case "respect": Assert.Contains(parts[1], new[] { "garaje", "haita", "corbii" }); break;
                    case "mark": break;
                    default: Assert.Fail("unknown action " + where); break;
                }
            }
            foreach (var t in StoryCatalog.Dialogues.Values)
                foreach (var n in t.nodes.Values)
                {
                    foreach (var f in ConditionFlags(n.condition)) Assert.True(setFlags.Contains(f), t.id + " tests flag " + f + " that nothing sets");
                    foreach (var c in n.choices)
                        foreach (var f in ConditionFlags(c.condition)) Assert.True(setFlags.Contains(f), t.id + " tests flag " + f + " that nothing sets");
                }
        }

        static int PickChoice(DialogueTree t, List<DialogueChoice> choices, bool wantDark, bool unite)
        {
            bool Dark(DialogueChoice c) => c.next == "dark1" || c.actions.Contains("path:dark");
            if (t.id == "ch5_meeting")
            {
                string[] prefer = unite ? new[] { "set:m_kids", "set:m_permit" } : new[] { "set:m_sold" };
                int arg = choices.FindIndex(c => c.actions.Any(prefer.Contains));
                return arg >= 0 ? arg : choices.FindIndex(c => c.next == "vote");
            }
            if (wantDark)
            {
                int d = choices.FindIndex(Dark);
                if (d >= 0) return d;
            }
            int legit = choices.FindIndex(c => !Dark(c));
            return legit >= 0 ? legit : 0;
        }

        static List<string> RunDialogue(string id, IDialogueHost host, bool wantDark, bool unite)
        {
            var tree = StoryCatalog.Dialogue(id);
            Assert.NotNull(tree);
            var r = new DialogueRunner(tree, host);
            r.Start();
            for (int guard = 0; !r.Finished; guard++)
            {
                Assert.True(guard < 200, id + " never ends");
                if (r.Choices.Count == 0) r.Continue();
                else
                {
                    int i = PickChoice(tree, r.Choices, wantDark, unite);
                    Assert.InRange(i, 0, r.Choices.Count - 1);
                    r.Choose(i);
                }
            }
            return r.Executed;
        }

        sealed class Run
        {
            public SaveGame save;
            public readonly List<string> started = new List<string>();
            public readonly List<string> forwarded = new List<string>();
            public int chaptersCompleted;
            public long startMoney;
            public bool reloaded;
        }

        /// <summary>Plays story mode from start to finish, saving and loading in the middle.</summary>
        static Run Play(bool dark, bool wantDark, bool unite)
        {
            var run = new Run { save = SaveGame.NewGame(GameMode.Story, "Andrei", null, 1907, dark, GameTime.FromDate(2026, 12, 11, 9f), 0) };
            run.startMoney = run.save.wallet.Total;
            GameHost host = null;
            var world = new SaveWorld();

            void Attach(SaveGame s)
            {
                run.save = s;
                world.save = s;
                host = new GameHost(s);
                host.GameAction += run.forwarded.Add;
                var st = s.story;
                st.ObjectiveStarted += o => run.started.Add(o.id);
                st.ObjectiveCompleted += o => { foreach (var a in o.onComplete) host.Execute(a); };
                st.ChapterCompleted += c => run.chaptersCompleted++;
                st.ChapterStarted += c =>
                {
                    if (c.timeSkip == "junii") s.time = StoryCatalog.NextJuniiMorning(s.time);
                    if (c.spawn != null && StoryCatalog.TryResolvePlace(c.spawn, null, out var p)) world.pos = p;
                };
            }

            Attach(run.save);
            run.save.story.Start(dark, run.save.time);
            for (int guard = 0; ; guard++)
            {
                Assert.True(guard < 300, "story does not finish");
                var save = run.save;
                var st = save.story;
                var o = st.Current;
                if (o == null) break;

                if (!run.reloaded && st.chapter == 4 && st.objective == 0)
                {
                    // Save and load in the middle of the story: the playthrough continues from the loaded file.
                    string json = save.Serialize();
                    var loaded = SaveGame.Deserialize(json, out string err);
                    Assert.Null(err);
                    Assert.Equal(json, loaded.Serialize());
                    Assert.Equal(o.id, loaded.story.Current.id);
                    run.reloaded = true;
                    Attach(loaded);
                    continue;
                }

                for (int k = 0; k < 48 && !o.InWindow(save.time); k++) save.time = save.time.AddMinutes(30f);
                Assert.True(o.InWindow(save.time));
                var now = save.time;
                switch (o.kind)
                {
                    case ObjectiveKind.Reach:
                        Assert.True(StoryCatalog.TryResolvePlace(o.target, null, out var p));
                        world.pos = p + new V2(o.radius * 0.5f, 0f);
                        st.Update(world);
                        break;
                    case ObjectiveKind.Talk:
                    case ObjectiveKind.ReceiveCall:
                    case ObjectiveKind.Call:
                        RunDialogue(o.dialogue, host, wantDark, unite);
                        Assert.True(st.Notify(StoryEvent.Of(StoryEventKind.DialogueEnded, o.dialogue), dark, now));
                        break;
                    case ObjectiveKind.TakeJob:
                    {
                        var job = JobCatalog.Get("courier");
                        Assert.True(save.jobs.Hire(job, save.qualifications, save.crime.CleanRecord(now.day), dark, out _));
                        st.Notify(StoryEvent.Of(StoryEventKind.JobTaken, job.id), dark, now);
                        break;
                    }
                    case ObjectiveKind.Shifts: st.Notify(StoryEvent.Of(StoryEventKind.ShiftCompleted, "courier"), dark, now); break;
                    case ObjectiveKind.PayBill:
                        foreach (var b in save.wallet.bills.Where(b => !b.paid && b.type.ToString() == o.target).ToList())
                            Assert.True(save.wallet.PayBill(b, now), "cannot afford the bill");
                        st.Update(world);
                        break;
                    case ObjectiveKind.Photograph:
                    {
                        var tags = o.target == "site" ? Enumerable.Range(1, o.count).Select(i => "site:" + i).ToList() : new List<string> { o.target };
                        st.Notify(new StoryEvent { kind = StoryEventKind.Photo, tags = tags }, dark, now);
                        break;
                    }
                    case ObjectiveKind.BuyItem:
                        Assert.True(save.wallet.Pay(ItemCatalog.Get(o.target).price, ItemCatalog.Get(o.target).name, MoneyCategory.Shopping, now));
                        save.inventory.Add(o.target);
                        st.Update(world);
                        break;
                    case ObjectiveKind.Minigame: st.Notify(StoryEvent.Of(StoryEventKind.MinigameWon, o.target), dark, now); break;
                    case ObjectiveKind.Sleep: st.Notify(StoryEvent.Of(StoryEventKind.Slept), dark, now); break;
                    case ObjectiveKind.Chase: st.Notify(StoryEvent.Of(StoryEventKind.ChaseWon, o.target), dark, now); break;
                    case ObjectiveKind.Crime: st.Notify(StoryEvent.Of(StoryEventKind.CrimeDone, o.target), dark, now); break;
                    case ObjectiveKind.Event: st.Notify(StoryEvent.Of(StoryEventKind.Custom, o.target), dark, now); break;
                }
                Assert.True(!ReferenceEquals(st.Current, o) || st.finished, "objective " + o.id + " did not complete");
                save.time = save.time.AddMinutes(25f);
            }
            return run;
        }

        [Theory]
        [InlineData(false, false, true)]
        [InlineData(false, true, false)]   // wants the dark path, but dark content is off: stays legit
        [InlineData(true, false, false)]
        [InlineData(true, true, true)]
        public void StoryCanBePlayedToTheEnd(bool dark, bool wantDark, bool unite)
        {
            var run = Play(dark, wantDark, unite);
            var s = run.save;
            Assert.True(run.reloaded);
            Assert.True(s.story.finished);
            Assert.True(s.story.HasFlag("story_complete"));
            Assert.Equal(StoryCatalog.Chapters.Count, run.chaptersCompleted);
            Assert.True(s.story.HasFlag(unite ? "block_united" : "block_divided"));
            Assert.All(s.wallet.bills, b => Assert.True(b.paid));
            Assert.True(s.inventory.Has("cheie_casa"));
            Assert.False(s.inventory.Has("dosar_rosu"));
            Assert.True(s.time.Date >= CityCalendar.JuniiParade(2027), "the last chapter jumps to the Junii parade");
            Assert.All(run.forwarded, a => Assert.True(a.StartsWith("offer:") || a.StartsWith("mark:"), "unhandled action " + a));
            Assert.Contains("offer:courier", run.forwarded);

            bool darkPath = dark && wantDark;
            Assert.Equal(darkPath ? StoryPath.Dark : StoryPath.Legit, s.story.path);
            if (darkPath)
            {
                Assert.True(s.story.HasFlag("albu_gone"));
                Assert.False(s.story.HasFlag("albu_arrested"));
                Assert.Contains("c6_audi", run.started);
                Assert.Contains("c8_safe", run.started);
                Assert.DoesNotContain("c6_police", run.started);
                Assert.True(s.crime.respect[(int)GangId.Garaje] >= 45);
                Assert.True(s.inventory.Has("sperla"));
                Assert.True(s.wallet.Total > run.startMoney + 9000);
            }
            else
            {
                Assert.True(s.story.HasFlag("albu_arrested"));
                Assert.False(s.story.HasFlag("albu_gone"));
                Assert.Contains("c6_police", run.started);
                Assert.Contains("c8_archive", run.started);
                Assert.True(s.phone.Knows("pop"));
                foreach (var id in run.started)
                {
                    var o = StoryCatalog.Chapters.SelectMany(c => c.objectives).First(x => x.id == id);
                    Assert.False(o.darkOnly, "dark objective " + id + " started on the legit path");
                }
                Assert.All(s.crime.respect, r => Assert.Equal(0, r));
                Assert.False(s.inventory.Has("sperla"));
            }
            if (!dark)
            {
                Assert.False(s.phone.Knows("lupu"));
                Assert.False(s.phone.Knows("avocatul"));
            }
            foreach (var c in new[] { "costel", "viorica", "ioana", "albu", "gica" }) Assert.True(s.phone.Knows(c), "contact " + c + " was not unlocked");
        }

        [Fact]
        public void ChaseFailsWhenTimeRunsOutAndCanBeRetried()
        {
            var save = SaveGame.NewGame(GameMode.Story, "", null, 1, false, GameTime.FromDate(2027, 5, 9, 8f), 0);
            var st = save.story;
            var world = new SaveWorld { save = save };
            int failed = 0;
            st.ObjectiveFailed += o => failed++;
            st.JumpToChapter(8, false, save.time);
            Assert.Equal(StoryPath.Legit, st.path);
            while (st.Current.kind != ObjectiveKind.Chase)
            {
                var o = st.Current;
                if (o.kind == ObjectiveKind.Reach) { StoryCatalog.TryResolvePlace(o.target, null, out world.pos); st.Update(world); }
                else st.Notify(StoryEvent.Of(StoryEventKind.DialogueEnded, o.dialogue), false, save.time);
            }
            var chase = st.Current;
            Assert.Equal("c9_chase", chase.id);
            save.time = save.time.AddMinutes(chase.timeLimit + 1f);
            st.Update(world);
            Assert.Equal(1, failed);
            Assert.Same(chase, st.Current);
            st.Notify(StoryEvent.Of(StoryEventKind.ChaseLost, "albu"), false, save.time);
            Assert.Equal(2, failed);
            Assert.True(st.Notify(StoryEvent.Of(StoryEventKind.ChaseWon, "albu"), false, save.time));
            Assert.Equal("c9_arrest", st.Current.id);
        }

        [Fact]
        public void DarkPathNeedsDarkContent()
        {
            var st = new StoryState();
            st.SetPath(StoryPath.Dark, false);
            Assert.Equal(StoryPath.Legit, st.path);
            Assert.True(st.HasFlag("path_legit"));
            var darkObjective = StoryCatalog.Chapters[5].objectives.First(o => o.path == StoryPath.Dark);
            Assert.False(StoryState.Applies(darkObjective, StoryPath.Dark, false));
            Assert.True(StoryState.Applies(darkObjective, StoryPath.Dark, true));
            Assert.False(StoryState.Applies(darkObjective, StoryPath.Legit, true));
        }

        [Fact]
        public void TheSummitPhotoShowsThePlayground()
        {
            Assert.True(StoryCatalog.TryResolvePlace("cablecar_top", null, out var top));
            var target = StoryCatalog.Places["story_playground"].pos;
            var d = target - top;
            float yaw = (float)Math.Atan2(d.x, d.y);
            var tags = PhotoSubjects.Compute(top, yaw, 50f, null, null);
            Assert.Contains("place:story_playground", tags);
            var away = PhotoSubjects.Compute(top, yaw + (float)Math.PI, 50f, null, null);
            Assert.DoesNotContain("place:story_playground", away);
        }
    }

    public class DialogueTests
    {
        static DialogueTree Tree() => new DialogueBuilder("test")
            .Line("a", "Hello", "Salut").Do("set:greeted")
            .Then("rich", "a", "You are rich", "Ești bogat").If("money>=1000", "poor").Goto("ask")
            .Node("poor", "a", "You are poor", "Ești sărac").Goto("ask")
            .Node("ask", "a", "Choose", "Alege")
            .Opt("A", "A", "x", "give:thing")
            .OptIf("dark", "B", "B", "y")
            .OptIf("rel:ioana>=10&!flag:greeted", "C", "C", "y")
            .Node("x", "a", "X", "X").Do("clear:greeted").End()
            .Node("y", "a", "Y", "Y").End()
            .Build();

        [Fact]
        public void ConditionsElseBranchesAndActions()
        {
            var host = new FakeHost { money = 500 };
            var r = new DialogueRunner(Tree(), host);
            var shown = new List<string>();
            bool ended = false;
            r.NodeShown += n => shown.Add(n.id);
            r.Ended += () => ended = true;
            r.Start();
            Assert.True(host.HasFlag("greeted"));
            r.Continue();
            Assert.Equal("poor", r.Current.id);
            r.Continue();
            Assert.Equal("ask", r.Current.id);
            Assert.Single(r.Choices);
            r.Choose(0);
            Assert.Equal(new[] { "give:thing" }, host.executed);
            Assert.False(host.HasFlag("greeted"));
            r.Continue();
            Assert.True(r.Finished && ended);
            Assert.Equal(new[] { "n0", "poor", "ask", "x" }, shown);
            Assert.Equal(new[] { "set:greeted", "give:thing", "clear:greeted" }, r.Executed);

            var rich = new FakeHost { money = 2000, dark = true };
            rich.rel["ioana"] = 20;
            var r2 = new DialogueRunner(Tree(), rich);
            r2.Start();
            r2.Continue();
            Assert.Equal("rich", r2.Current.id);
            r2.Continue();
            Assert.Equal(2, r2.Choices.Count); // C is hidden: the greeting flag is set
            rich.flags.Remove("greeted");
            Assert.True(r2.Check("rel:ioana>=10&!flag:greeted&dark&money>=2000"));
            Assert.False(r2.Check("rel:ioana>=21"));
            Assert.False(r2.Check("!dark"));
            Assert.True(r2.Check("item:none") == false && r2.Check("!item:none"));
        }

        [Fact]
        public void ConditionLoopsCannotHang()
        {
            var t = new DialogueBuilder("loop")
                .Line("a", "a", "a").If("flag:never", "b")
                .Node("b", "a", "b", "b").If("flag:never", "n0")
                .Build();
            var r = new DialogueRunner(t, new FakeHost());
            r.Start();
            Assert.True(r.Finished);
        }

        [Fact]
        public void BuilderRejectsDuplicateNodes()
        {
            Assert.Throws<InvalidOperationException>(() => new DialogueBuilder("dup").Node("x", "a", "1", "1").Node("x", "a", "2", "2"));
        }

        [Fact]
        public void AmbientAndServiceCallsAreWellFormed()
        {
            var save = SaveGame.NewGame(GameMode.Sandbox, "", null, 1, true, GameTime.FromDate(2026, 12, 12, 12f), 0);
            var host = new GameHost(save);
            foreach (var c in ContactBook.All)
            {
                if (c.service == ServiceAction.Talk)
                {
                    for (int seed = 0; seed < 5; seed++)
                    {
                        var t = CallScripts.Ambient(c.id, seed, save.time.AddDays(seed), host);
                        Assert.NotNull(t);
                        Assert.Empty(t.BrokenLinks());
                        var r = new DialogueRunner(t, host);
                        r.Start();
                        for (int g = 0; !r.Finished; g++) { Assert.True(g < 100); if (r.Choices.Count > 0) r.Choose(0); else r.Continue(); }
                    }
                }
                else if (c.service != ServiceAction.None)
                {
                    var t = CallScripts.Service(c.service);
                    Assert.NotNull(t);
                    Assert.Empty(t.BrokenLinks());
                }
            }
        }
    }

    public class CalendarNewsCrimeTests
    {
        [Theory]
        [InlineData(2024, 5, 5)]
        [InlineData(2025, 4, 20)]
        [InlineData(2026, 4, 12)]
        [InlineData(2027, 5, 2)]
        [InlineData(2028, 4, 16)]
        public void OrthodoxEaster(int y, int m, int d)
        {
            Assert.Equal(new DateTime(y, m, d), CityCalendar.OrthodoxEaster(y));
            Assert.Equal(new DateTime(y, m, d).AddDays(7), CityCalendar.JuniiParade(y));
        }

        [Fact]
        public void RomanianPublicHolidays()
        {
            foreach (var d in new[] { "2026-01-01", "2026-01-06", "2026-01-24", "2026-04-10", "2026-04-12", "2026-04-13", "2026-05-01", "2026-06-01", "2026-05-31", "2026-08-15", "2026-11-30", "2026-12-01", "2026-12-25" })
                Assert.True(CityCalendar.IsPublicHoliday(DateTime.Parse(d)), d);
            foreach (var d in new[] { "2026-12-12", "2026-03-10", "2026-04-11", "2026-10-15" })
                Assert.False(CityCalendar.IsPublicHoliday(DateTime.Parse(d)), d);
        }

        [Fact]
        public void CityEventsFollowTheCalendar()
        {
            Assert.Contains(CityCalendar.EventsOn(new DateTime(2026, 12, 12)), e => e.id == "christmas_market");
            Assert.Contains(CityCalendar.EventsOn(new DateTime(2026, 12, 1)), e => e.id == "national_day");
            Assert.Contains(CityCalendar.EventsOn(CityCalendar.JuniiParade(2027)), e => e.id == "junii");
            Assert.DoesNotContain(CityCalendar.EventsOn(new DateTime(2027, 2, 10)), e => e.id == "christmas_market");
            foreach (var e in Enumerable.Range(0, 366).SelectMany(i => CityCalendar.EventsOn(new DateTime(2026, 1, 1).AddDays(i))))
            {
                Assert.False(string.IsNullOrWhiteSpace(e.name.en) || string.IsNullOrWhiteSpace(e.name.ro), e.id);
                Assert.True(e.endHour > e.startHour || e.endHour < e.startHour, e.id);
            }
        }

        static NewsContext Ctx(bool dark, int login = 3) => new NewsContext
        {
            seed = 1907, now = GameTime.FromDate(2026, 12, 12, 9f), loginNumber = login, darkContent = dark, playerName = "Andrei",
        };

        [Fact]
        public void NewsIsDeterministicBilingualAndGatesDarkStories()
        {
            var day = Ctx(false).now.day;
            var a = NewsGenerator.ForDay(Ctx(false), day).Select(n => n.id + "|" + n.headline.en).ToList();
            var b = NewsGenerator.ForDay(Ctx(false), day).Select(n => n.id + "|" + n.headline.en).ToList();
            Assert.Equal(a, b);
            Assert.True(a.Count >= 5, "a day needs several stories");
            int darkStories = 0;
            for (int d = 0; d < 40; d++)
            {
                foreach (var n in NewsGenerator.ForDay(Ctx(false), day + d))
                {
                    Assert.False(n.darkOnly, n.id);
                    Assert.False(string.IsNullOrWhiteSpace(n.headline.en) || string.IsNullOrWhiteSpace(n.headline.ro), n.id);
                    Assert.False(string.IsNullOrWhiteSpace(n.body.en) || string.IsNullOrWhiteSpace(n.body.ro), n.id);
                    Assert.DoesNotContain("{", n.headline.en + n.body.en + n.headline.ro + n.body.ro);
                }
                darkStories += NewsGenerator.ForDay(Ctx(true), day + d).Count(n => n.darkOnly);
            }
            Assert.True(darkStories > 0, "dark content should add crime stories");
        }

        [Fact]
        public void FeedRefreshesOncePerLoginAndRoundTrips()
        {
            var feed = new NewsFeed();
            feed.Refresh(Ctx(true, 1));
            int n = feed.items.Count;
            Assert.True(n > 0);
            feed.Refresh(Ctx(true, 1));
            Assert.Equal(n, feed.items.Count);
            Assert.True(feed.items.Count <= NewsFeed.MaxItems);
            Assert.DoesNotContain(feed.Visible(false), i => i.darkOnly);
            Assert.Equal(feed.items.Count, feed.items.Select(i => i.id).Distinct().Count());
            var back = NewsFeed.FromJson(MiniJson.Parse(MiniJson.Serialize(feed.ToJson())));
            Assert.Equal(feed.items.Select(i => i.id + i.headline.ro), back.items.Select(i => i.id + i.headline.ro));
            Assert.Equal(feed.Unread(true), back.Unread(true));
        }

        [Fact]
        public void CrimeIsOnlyAvailableWithDarkContent()
        {
            var s = new CrimeState();
            Assert.Empty(CrimeCatalog.Available(false, s));
            Assert.NotEmpty(CrimeCatalog.Available(true, s));
            foreach (var c in CrimeCatalog.Crimes) Assert.True(c.payMax >= c.payMin, c.type.ToString());
        }

        [Fact]
        public void WantedLevelEscapeAndArrest()
        {
            var s = new CrimeState();
            var def = CrimeCatalog.Get(CrimeType.KioskRobbery);
            var t = GameTime.FromDate(2026, 12, 12, 14f);
            var rng = new Rng(3);
            for (int i = 0; i < 200 && s.wanted == 0; i++) s.Commit(def, t, new V2(300, 400), 0.3f, 1f, rng);
            Assert.True(s.wanted > 0);
            Assert.True(s.heat > 0f);
            int stars = s.wanted;
            s.Tick(CrimeState.EscapeSeconds(stars) * 0.5f, 1f, false);
            s.Tick(1f, 0.5f, true);                       // spotted: the timer starts again
            s.Tick(CrimeState.EscapeSeconds(stars) * 0.6f, 1f, false);
            Assert.Equal(stars, s.wanted);
            s.Tick(CrimeState.EscapeSeconds(stars) * 0.5f, 1f, false);
            Assert.Equal(stars - 1, s.wanted);

            var w = new Wallet { cash = 1000, bank = 500 };
            var inv = new Inventory();
            inv.Add("marfa_iarba", 3);
            inv.Add("sperla");
            inv.Add("paine");
            s.wanted = 3;
            var r = s.Arrest(w, inv, t);
            Assert.Equal(0, s.wanted);
            Assert.Equal(24, r.jailHours);
            Assert.Equal(4, r.confiscatedItems);
            Assert.True(inv.Has("paine"));
            Assert.False(inv.Has("marfa_iarba") || inv.Has("sperla"));
            Assert.Equal(500, w.cash);
            Assert.Contains(w.bills, b => b.type == BillType.Fine && b.amount == r.fine && !b.paid);
            Assert.False(s.CleanRecord(t.day + 30));
            Assert.True(s.CleanRecord(t.day + 91));

            var back = CrimeState.FromJson(MiniJson.Parse(MiniJson.Serialize(s.ToJson())));
            Assert.Equal(s.arrests, back.arrests);
            Assert.Equal(s.lastArrestDay, back.lastArrestDay);
            Assert.Equal(s.reports.Count, back.reports.Count);
            Assert.Equal(s.respect, back.respect);
        }

        [Fact]
        public void PhoneEventsRespectSettings()
        {
            for (int d = 0; d < 60; d++)
            {
                int day = GameTime.FromDate(2026, 12, 1).day + d;
                var off = PhoneEvents.ForDay(new PhoneEventContext { seed = 7, day = day, darkContent = false });
                Assert.DoesNotContain(off, m => m.darkOnly);
                foreach (var m in off)
                {
                    Assert.InRange(m.minute, 0f, 1440f);
                    Assert.False(string.IsNullOrWhiteSpace(m.text.en) || string.IsNullOrWhiteSpace(m.text.ro));
                }
            }
            var first = PhoneEvents.ForDay(new PhoneEventContext { seed = 7, day = GameTime.FromDate(2027, 1, 1).day });
            Assert.Contains(first, m => m.from == "viorica");
        }
    }

    [Collection("city")]
    public class JobTests
    {
        readonly CityLayout _c;
        public JobTests(CityFixture f) { _c = f.City; }

        static bool InMap(V2 p) => p.x >= BrasovMap.MinX && p.x <= BrasovMap.MaxX && p.y >= BrasovMap.MinY && p.y <= BrasovMap.MaxY;

        [Fact]
        public void EveryJobGeneratesPlayableTasks()
        {
            Assert.True(StoryCatalog.TryResolvePlace("player_home", _c, out var home));
            foreach (var job in JobCatalog.All)
            {
                Assert.True(job.workplacePoi == null || StoryCatalog.TryResolvePlace(job.workplacePoi, _c, out _), job.id + ": unknown workplace " + job.workplacePoi);
                for (int i = 0; i < 6; i++)
                {
                    var t = JobTaskGenerator.Generate(job, _c, home, 1907, i);
                    Assert.Equal(job.id, t.jobId);
                    Assert.NotEmpty(t.steps);
                    Assert.False(string.IsNullOrWhiteSpace(t.summary.en) || string.IsNullOrWhiteSpace(t.summary.ro), job.id + " summary");
                    foreach (var s in t.steps)
                    {
                        Assert.False(float.IsNaN(s.pos.x) || float.IsNaN(s.pos.y), job.id);
                        Assert.True(InMap(s.pos), $"{job.id} step {s.kind} at {s.pos.x:0},{s.pos.y:0}");
                        Assert.True(s.radius > 0f);
                        Assert.False(string.IsNullOrWhiteSpace(s.label.en) || string.IsNullOrWhiteSpace(s.label.ro), job.id + " step label");
                        if (s.kind == TaskStepKind.Minigame) Assert.NotEqual(Minigame.None, s.minigame);
                    }
                    Assert.InRange(t.distanceKm, 0f, 60f);
                    if (t.timeLimitSeconds > 0f) Assert.True(t.timeLimitSeconds >= 60f, job.id + " time limit");

                    var again = JobTaskGenerator.Generate(job, _c, home, 1907, i);
                    Assert.Equal(t.steps.Select(s => s.pos.x + s.pos.y), again.steps.Select(s => s.pos.x + s.pos.y));
                }
            }
        }

        [Fact]
        public void AddressesLookRomanian()
        {
            var block = _c.buildings.First(b => b.style == BuildingStyle.PanelBlock10);
            var a = JobTaskGenerator.Address(_c, block);
            Assert.Contains("bl.", a.ro);
            Assert.Contains("sc.", a.ro);
            Assert.Contains("nr.", a.ro);
        }

        [Fact]
        public void PayFollowsTheRules()
        {
            var job = JobCatalog.Get("food_delivery");
            var rank = job.ranks.Count > 0 ? job.ranks[0] : null;
            var weekday = GameTime.FromDate(2026, 12, 9, 12f);
            var clear = new WeatherState();
            int Pay(GameTime t, WeatherState w, bool late = false) => JobRules.Pay(job, rank, 1f, 0f, late, t, w, new Rng(1)).pay;
            double basePay = job.payPerTask * (rank != null ? rank.payMultiplier : 1f) * 1.1;
            Assert.InRange(Pay(weekday, clear), basePay - 1, basePay + 1);
            Assert.InRange(Pay(GameTime.FromDate(2026, 12, 9, 23f), clear), basePay * 1.25 - 1, basePay * 1.25 + 1);
            Assert.InRange(Pay(GameTime.FromDate(2026, 12, 1, 12f), clear), basePay * 1.5 - 1, basePay * 1.5 + 1);
            Assert.InRange(Pay(weekday, new WeatherState { snow = 0.8f }), basePay * 1.25 - 1, basePay * 1.25 + 1);
            Assert.InRange(Pay(weekday, clear, true), basePay * 0.7 - 1, basePay * 0.7 + 1);
            Assert.Equal(20, JobRules.Pay(job, rank, 1f, 0f, false, weekday, clear, new Rng(1)).xp);
            Assert.Equal(6, JobRules.Pay(job, rank, 0f, 0f, true, weekday, clear, new Rng(1)).xp);

            var office = JobCatalog.Get("call_center");
            Assert.Equal(JobRules.Pay(office, null, 1f, 0f, false, weekday, clear, new Rng(1)).pay,
                         JobRules.Pay(office, null, 1f, 0f, false, weekday, new WeatherState { snow = 1f }, new Rng(1)).pay);
        }

        [Fact]
        public void HiringShiftsPromotionAndSaving()
        {
            var job = JobCatalog.Get("courier");
            var p = new JobProgress();
            Assert.False(p.Hire(job, new List<string>(), true, false, out var why));
            Assert.False(string.IsNullOrEmpty(why.ro));
            Assert.True(p.Hire(job, new List<string> { Qualifications.LicenseB }, true, false, out var hired));
            Assert.StartsWith("Te-ai angajat", hired.ro);
            Assert.Equal("courier", p.employer);
            Assert.False(p.Hire(JobCatalog.Get("police"), new List<string> { Qualifications.LicenseB, Qualifications.PoliceAcademy }, false, false, out _));

            var t = GameTime.FromDate(2026, 12, 9, 10f);
            Assert.True(p.StartShift(job, t, out _));
            Assert.False(p.StartShift(job, t, out _));
            var rng = new Rng(5);
            for (int i = 0; i < job.tasksPerShift; i++)
                p.CompleteTask(job, JobTaskGenerator.Generate(job, _c, V2.Zero, 1, i), 1f, 3f, false, t, new WeatherState(), rng);
            Assert.True(p.ShiftComplete);
            var s = p.EndShift(job, t);
            Assert.Equal(job.tasksPerShift, s.tasks);
            Assert.Equal((int)Math.Round(s.earned * 0.1), s.bonus);
            Assert.Equal(job.tasksPerShift * 20 + 15, s.xp);
            Assert.Equal(1, p.Record(job.id).shifts);
            Assert.Null(p.shift);

            int next = job.ranks.FindIndex(r => r.xpNeeded > p.Record(job.id).xp);
            Assert.True(next > 0, "the courier job needs ranks to climb");
            var promoted = new List<JobRank>();
            p.Promoted += (j, r) => promoted.Add(r);
            p.Record(job.id).xp = job.ranks[next].xpNeeded - 5;
            p.CompleteTask(job, new JobTask { jobId = job.id }, 1f, 0f, false, t, new WeatherState(), rng);
            Assert.Single(promoted);
            Assert.Same(job.ranks[next], p.Rank(job));

            p.StartShift(job, t.AddDays(1), out _);
            var back = JobProgress.FromJson(MiniJson.Parse(MiniJson.Serialize(p.ToJson())));
            Assert.Equal(p.employer, back.employer);
            Assert.Equal(p.Record(job.id).xp, back.Record(job.id).xp);
            Assert.Equal(p.totalShifts, back.totalShifts);
            Assert.NotNull(back.shift);
            Assert.Equal(job.id, back.shift.jobId);
        }
    }

    public class PhoneSaveMaterialTests
    {
        [Fact]
        public void PhoneKeepsMessagesCallsPhotosAndBattery()
        {
            var t = GameTime.FromDate(2026, 12, 12, 10f);
            var p = PhoneState.NewGame();
            Assert.True(p.Knows("mama") && p.Knows("s_112"));
            Assert.False(p.Knows("ioana") || p.Knows("lupu"));
            Assert.True(p.AddContact("ioana"));
            Assert.False(p.AddContact("ioana"));
            int notified = 0;
            p.Notified += n => notified++;
            p.Receive("mama", new LocText("Did you eat?", "Ai mâncat?"), t);
            p.Send("mama", new LocText("Yes", "Da"), t.AddMinutes(1));
            p.Receive("radu", new LocText("Beer?", "Bere?"), t.AddMinutes(2));
            p.LogCall("costel", true, true, 0f, t.AddMinutes(3));
            Assert.Equal(new[] { "radu", "mama" }, p.Threads());
            Assert.Equal(2, p.Conversation("mama").Count);
            Assert.Equal(2, p.UnreadMessages);
            Assert.Equal(1, p.Unread(PhoneApp.Calls));
            Assert.Equal(3, notified);
            p.MarkRead(PhoneApp.Messages);
            Assert.Equal(0, p.UnreadMessages);
            p.TakePhoto(new V2(1, 2), 0.5f, new List<string> { "site:3", "landmark:black_church" }, t);
            for (int i = 0; i < PhoneState.MaxMessages + 20; i++) p.Receive("s_bank", new LocText("Ad", "Reclamă"), t);
            Assert.Equal(PhoneState.MaxMessages, p.messages.Count);
            Assert.True(p.notifications.Count <= PhoneState.MaxNotifications);

            bool died = false;
            p.BatteryDied += () => died = true;
            p.TickBattery(60f * 24f, true, false, false);
            Assert.True(p.Dead && died);
            p.TickBattery(60f, false, false, true);
            Assert.InRange(p.battery, 0.49f, 0.51f);

            var back = PhoneState.FromJson(MiniJson.Parse(MiniJson.Serialize(p.ToJson())));
            Assert.Equal(p.contacts, back.contacts);
            Assert.Equal(p.messages.Count, back.messages.Count);
            Assert.Equal(p.messages.Last().text.ro, back.messages.Last().text.ro);
            Assert.Equal(p.photos[0].tags, back.photos[0].tags);
            Assert.Equal(p.calls[0].missed, back.calls[0].missed);
            Assert.Equal(p.nextId, back.nextId);
            Assert.Equal(MiniJson.Serialize(p.ToJson()), MiniJson.Serialize(back.ToJson()));
        }

        [Fact]
        public void GameHostAppliesActionsAndRespectsDarkContent()
        {
            var t = GameTime.FromDate(2026, 12, 11, 9f);
            var save = SaveGame.NewGame(GameMode.Story, "Ana", null, 1, false, t, 0);
            var host = new GameHost(save);
            var forwarded = new List<string>();
            host.GameAction += forwarded.Add;
            long bank = save.wallet.bank;
            host.Execute("money:+200");
            Assert.Equal(bank + 200, save.wallet.bank);
            host.Execute("money:-50");
            Assert.Equal(bank + 150, save.wallet.bank);
            host.Execute("give:geaca");
            Assert.True(save.inventory.Has("geaca"));
            host.Execute("take:geaca");
            Assert.False(save.inventory.Has("geaca"));
            host.Execute("give:sperla");
            Assert.False(save.inventory.Has("sperla"));
            host.Execute("unlock:lupu");
            Assert.False(save.phone.Knows("lupu"));
            host.Execute("unlock:ioana");
            Assert.True(save.phone.Knows("ioana"));
            host.Execute("rel:ioana:+12");
            Assert.Equal(12, host.Relationship("ioana"));
            host.Execute("path:dark");
            Assert.Equal(StoryPath.Legit, save.story.path);
            host.Execute("bill:maintenance:340");
            Assert.Contains(save.wallet.bills, b => b.type == BillType.Maintenance && b.amount == 340 && b.dueDay == t.day + 14);
            host.Execute("respect:garaje:+10");
            Assert.Equal(0, save.crime.respect[(int)GangId.Garaje]);
            host.Execute("offer:courier");
            Assert.Equal(new[] { "offer:courier" }, forwarded);

            var darkSave = SaveGame.NewGame(GameMode.Story, "Ana", null, 1, true, t, 0);
            var darkHost = new GameHost(darkSave);
            darkHost.Execute("give:sperla");
            darkHost.Execute("respect:corbii:+20");
            darkHost.Execute("path:dark");
            Assert.True(darkSave.inventory.Has("sperla"));
            Assert.Equal(20, darkSave.crime.respect[(int)GangId.Corbii]);
            Assert.Equal(StoryPath.Dark, darkSave.story.path);
        }

        [Fact]
        public void SaveGameRoundTripsExactly()
        {
            var t = GameTime.FromDate(2026, 12, 12, 18.5f);
            var s = SaveGame.NewGame(GameMode.Sandbox, "Ioana Pop", new Appearance { gender = 1, hairStyle = 2 }, 42, true, t, 1765500000);
            Assert.True(s.sandbox.allJobsUnlocked);
            Assert.Contains("dacia_logan", s.ownedVehicles);
            Assert.Contains(Qualifications.LicenseB, s.qualifications);
            s.wallet.Earn(1234, new LocText("Salary", "Salariu"), MoneyCategory.Salary, t, true);
            s.inventory.Add("covrig", 3);
            s.phone.Receive("mama", new LocText("Call me", "Sună-mă"), t);
            s.story.Start(true, t);
            s.story.SetFlag("test_flag", true);
            s.story.AdjustRelationship("ioana", 15);
            s.news.Refresh(new NewsContext { seed = 42, now = t, loginNumber = 2, darkContent = true });
            s.crime.AddRespect(GangId.Haita, 12);
            s.jobs.Hire(JobCatalog.Get("courier"), s.qualifications, true, true, out _);
            s.position = new V3(123.5f, 601.25f, -77.125f);
            s.yaw = 1.25f;
            s.playSeconds = 3600.5;
            s.loginNumber = 2;
            s.unknown["future_feature"] = new Dictionary<string, object> { { "x", 1L } };

            string json = s.Serialize(true);
            var back = SaveGame.Deserialize(json, out string err);
            Assert.Null(err);
            Assert.Equal(json, back.Serialize(true));
            Assert.Equal("Ioana Pop", back.playerName);
            Assert.Equal(GameMode.Sandbox, back.mode);
            Assert.Equal(s.wallet.Total, back.wallet.Total);
            Assert.Equal(3, back.inventory.Count("covrig"));
            Assert.Equal(t.day, back.time.day);
            Assert.Equal(t.minute, back.time.minute);
            Assert.True(back.story.HasFlag("test_flag"));
            Assert.Equal(15, back.story.Relationship("ioana"));
            Assert.Equal(s.news.items.Count, back.news.items.Count);
            Assert.Equal(12, back.crime.respect[(int)GangId.Haita]);
            Assert.Equal("courier", back.jobs.employer);
            Assert.True(back.unknown.ContainsKey("future_feature"));
            Assert.Contains("·", back.Summary);
        }

        [Fact]
        public void OldSavesAreMigratedAndGarbageIsRejected()
        {
            string v1 = "{\"version\":1,\"name\":\"Old\",\"mode\":0,\"seed\":5,\"contacts\":[\"mama\",\"radu\",\"ioana\"],\"time\":[9840,600]}";
            var s = SaveGame.Deserialize(v1, out string err);
            Assert.Null(err);
            Assert.Equal(SaveGame.CurrentVersion, s.version);
            Assert.True(s.phone.Knows("ioana"));
            Assert.Equal(9840, s.time.day);
            Assert.NotNull(s.crime);
            Assert.False(s.unknown.ContainsKey("contacts"));

            Assert.Null(SaveGame.Deserialize("not json", out err));
            Assert.NotNull(err);
            Assert.Null(SaveGame.Deserialize("[1,2,3]", out err));
            Assert.NotNull(err);
        }

        [Fact]
        public void MaterialTableCoversEverySlot()
        {
            for (int i = 0; i < (int)MatSlot.Count; i++)
            {
                var slot = (MatSlot)i;
                var m = MaterialTable.Get(slot);
                Assert.Equal(slot, m.slot);
                Assert.InRange(m.alpha, 0.05f, 1f);
                Assert.InRange(m.smoothness, 0f, 1f);
                Assert.InRange(m.metallic, 0f, 1f);
                Assert.InRange(m.wetSmoothness, m.smoothness - 0.001f, 1f);
                if (m.textured) Assert.True(m.texture < TexId.Count, slot.ToString());
                if (m.blend == SurfaceBlend.Transparent) Assert.True(m.alpha < 1f, slot + " is transparent but opaque");
                var tint = MaterialTable.Tint(MatId.Make(slot, 3));
                Assert.True(tint.a > 0f, slot.ToString());
            }
            Assert.True(MaterialTable.Get(MatSlot.GlassLit).emissiveAtNight);
            Assert.True(MaterialTable.Get(MatSlot.Skin).perInstanceTint);
            Assert.Equal(TexId.Sleepers, MaterialTable.Get(MatSlot.Sleepers).texture);
        }

        [Fact]
        public void SleeperTextureLooksLikeTrack()
        {
            var tex = TextureSynth.Generate(TexId.Sleepers, 128);
            Assert.Equal(128 * 128 * 4, tex.albedo.Length);
            Assert.Equal(128 * 128 * 4, tex.normal.Length);
            Assert.Equal(128 * 128 * 4, tex.mask.Length);
            Assert.Equal(2.4f, tex.tileMeters, 3);
            // Concrete sleepers are lighter than the ballast between them: brightness varies along v.
            double Row(int y) { double sum = 0; for (int x = 0; x < 128; x++) { int k = (y * 128 + x) * 4; sum += tex.albedo[k] + tex.albedo[k + 1] + tex.albedo[k + 2]; } return sum / 128; }
            var rows = Enumerable.Range(0, 128).Select(Row).ToList();
            Assert.True(rows.Max() - rows.Min() > 40, "sleepers and ballast should differ in brightness");
            var again = TextureSynth.Generate(TexId.Sleepers, 128);
            Assert.Equal(tex.albedo, again.albedo);
        }
    }
}
