using System;
using System.Collections.Generic;
using Brasov.Content;
using Brasov.Sim;
using Brasov.World;

namespace Brasov.Jobs
{
    public enum TaskStepKind
    {
        /// <summary>Walk or drive to a place.</summary>
        GoTo,
        /// <summary>Collect something or someone (parcel, passenger, bin).</summary>
        PickUp,
        /// <summary>Hand over at the destination.</summary>
        DropOff,
        /// <summary>A bus stop: stop the vehicle, wait for passengers.</summary>
        Stop,
        /// <summary>Play a minigame on the spot.</summary>
        Minigame,
    }

    public sealed class TaskStep
    {
        public TaskStepKind kind;
        public V2 pos;
        public string placeId;
        public LocText label;
        public Minigame minigame;
        public float radius = 6f;
        /// <summary>Seconds to stand still on the spot (loading, passengers boarding).</summary>
        public float waitSeconds;
        /// <summary>The vehicle must come to a stop inside the radius.</summary>
        public bool stopVehicle;
    }

    public sealed class JobTask
    {
        public string jobId;
        public int index;
        public LocText summary;
        public List<TaskStep> steps = new List<TaskStep>();
        /// <summary>Estimated route length in km (straight lines × 1.3).</summary>
        public float distanceKm;
        /// <summary>Real seconds before the customer is unhappy (0 = no limit).</summary>
        public float timeLimitSeconds;
    }

    public struct TaskResult
    {
        public int pay;
        public int tips;
        public int xp;
        public float quality;
        public bool late;
        public LocText message;
    }

    public struct ShiftSummary
    {
        public int tasks;
        public long earned;
        public long tips;
        public int bonus;
        public int xp;
        public bool promoted;
        public JobRank newRank;
    }

    [Serializable]
    public sealed class JobRecord
    {
        public string jobId;
        public int xp;
        public int shifts;
        public int tasks;
        public long earned;
        public int lastShiftDay = -1;
    }

    [Serializable]
    public sealed class ShiftState
    {
        public string jobId;
        public int day;
        public float minute;
        public int tasksDone;
        public int tasksTotal;
        public long earned;
        public long tips;
        public int xp;
    }

    /// <summary>Employment, experience and the active shift.</summary>
    public sealed class JobProgress : IJsonWritable
    {
        /// <summary>The job the player is hired for (null = unemployed). Gig jobs can be worked without being hired.</summary>
        public string employer;
        public Dictionary<string, JobRecord> records = new Dictionary<string, JobRecord>();
        public ShiftState shift;
        public int totalShifts;

        public event Action<JobDef, JobRank> Promoted;

        public JobRecord Record(string jobId)
        {
            if (!records.TryGetValue(jobId, out var r)) records[jobId] = r = new JobRecord { jobId = jobId };
            return r;
        }

        public static int RankIndex(JobDef job, int xp)
        {
            int idx = 0;
            for (int i = 0; i < job.ranks.Count; i++) if (xp >= job.ranks[i].xpNeeded) idx = i;
            return idx;
        }

        public JobRank Rank(JobDef job)
        {
            if (job.ranks.Count == 0) return new JobRank(job.title, 0, 1f);
            return job.ranks[RankIndex(job, records.TryGetValue(job.id, out var r) ? r.xp : 0)];
        }

        public bool Employed => employer != null;

        /// <summary>Employees work for their employer; gigs need a sign-up first (<see cref="Hire"/>, which checks the requirements).</summary>
        public bool CanWork(JobDef job) => job != null && (job.IsGig ? records.ContainsKey(job.id) : employer == job.id);

        public bool Hire(JobDef job, ICollection<string> qualifications, bool cleanRecord, bool darkContent, out LocText reason)
        {
            if (!JobRules.CanApply(job, qualifications, cleanRecord, darkContent, out reason)) return false;
            if (!job.IsGig) employer = job.id;
            Record(job.id);
            reason = new LocText($"You're hired: {job.title.en} at {job.employer.en}.", $"Te-ai angajat: {job.title.ro} la {job.employer.ro}.");
            return true;
        }

        public void Quit()
        {
            employer = null;
            shift = null;
        }

        public bool StartShift(JobDef job, GameTime t, out LocText reason)
        {
            if (shift != null) { reason = new LocText("You're already on a shift.", "Ești deja în tură."); return false; }
            if (!CanWork(job)) { reason = new LocText("You don't work here.", "Nu lucrezi aici."); return false; }
            if (!job.IsOpen(t)) { reason = new LocText($"Closed now. Hours: {job.Hours}", $"Închis acum. Program: {job.Hours}"); return false; }
            shift = new ShiftState { jobId = job.id, day = t.day, minute = t.minute, tasksTotal = Math.Max(1, job.tasksPerShift) };
            reason = new LocText($"Shift started: {job.tasksPerShift} tasks.", $"Tura a început: {job.tasksPerShift} sarcini.");
            return true;
        }

        /// <summary>Pays a finished task. <paramref name="quality"/> 0..1 comes from the minigame and driving.</summary>
        public TaskResult CompleteTask(JobDef job, JobTask task, float quality, float meteredKm, bool late, GameTime t, WeatherState weather, Rng rng)
        {
            var rank = Rank(job);
            var r = JobRules.Pay(job, rank, quality, meteredKm, late, t, weather, rng);
            var rec = Record(job.id);
            int before = RankIndex(job, rec.xp);
            rec.xp += r.xp;
            rec.tasks++;
            rec.earned += r.pay + r.tips;
            if (shift != null && shift.jobId == job.id)
            {
                shift.tasksDone++;
                shift.earned += r.pay;
                shift.tips += r.tips;
                shift.xp += r.xp;
            }
            int after = RankIndex(job, rec.xp);
            if (after > before && job.ranks.Count > after) Promoted?.Invoke(job, job.ranks[after]);
            return r;
        }

        public bool ShiftComplete => shift != null && shift.tasksDone >= shift.tasksTotal;

        /// <summary>Ends the shift (finished or not). A complete shift earns a 10% bonus.</summary>
        public ShiftSummary EndShift(JobDef job, GameTime t)
        {
            var s = new ShiftSummary();
            if (shift == null) return s;
            var rec = Record(job.id);
            s.tasks = shift.tasksDone;
            s.earned = shift.earned;
            s.tips = shift.tips;
            s.xp = shift.xp;
            if (shift.tasksDone >= shift.tasksTotal)
            {
                s.bonus = (int)Math.Round(shift.earned * 0.1);
                int idxBefore = RankIndex(job, rec.xp);
                rec.xp += 15;
                s.xp += 15;
                int idxAfter = RankIndex(job, rec.xp);
                if (idxAfter > idxBefore && job.ranks.Count > idxAfter) Promoted?.Invoke(job, job.ranks[idxAfter]);
            }
            if (shift.tasksDone > 0)
            {
                rec.shifts++;
                totalShifts++;
                rec.lastShiftDay = t.day;
            }
            int startXp = rec.xp - s.xp;
            int beforeIdx = RankIndex(job, Math.Max(0, startXp));
            int afterIdx = RankIndex(job, rec.xp);
            if (afterIdx > beforeIdx && job.ranks.Count > afterIdx) { s.promoted = true; s.newRank = job.ranks[afterIdx]; }
            shift = null;
            return s;
        }

        public Dictionary<string, object> ToJson()
        {
            var recs = new List<object>();
            foreach (var r in records.Values)
                recs.Add(new Dictionary<string, object> { { "id", r.jobId }, { "xp", r.xp }, { "shifts", r.shifts }, { "tasks", r.tasks }, { "earned", r.earned }, { "last", r.lastShiftDay } });
            var d = new Dictionary<string, object> { { "employer", employer ?? "" }, { "records", recs }, { "total", totalShifts } };
            if (shift != null)
                d["shift"] = new Dictionary<string, object>
                {
                    { "id", shift.jobId }, { "day", shift.day }, { "min", shift.minute }, { "done", shift.tasksDone }, { "total", shift.tasksTotal },
                    { "earned", shift.earned }, { "tips", shift.tips }, { "xp", shift.xp },
                };
            return d;
        }

        public static JobProgress FromJson(object o)
        {
            var j = new JsonObj(o);
            var p = new JobProgress { employer = j.Str("employer"), totalShifts = j.Int("total") };
            if (p.employer == "") p.employer = null;
            foreach (var e in j.Arr("records"))
            {
                var r = new JsonObj(e);
                var rec = new JobRecord { jobId = r.Str("id"), xp = r.Int("xp"), shifts = r.Int("shifts"), tasks = r.Int("tasks"), earned = r.Long("earned"), lastShiftDay = r.Int("last", -1) };
                if (!string.IsNullOrEmpty(rec.jobId)) p.records[rec.jobId] = rec;
            }
            if (j.Has("shift"))
            {
                var s = j.Obj("shift");
                p.shift = new ShiftState
                {
                    jobId = s.Str("id"), day = s.Int("day"), minute = s.Float("min"), tasksDone = s.Int("done"), tasksTotal = s.Int("total", 1),
                    earned = s.Long("earned"), tips = s.Long("tips"), xp = s.Int("xp"),
                };
            }
            return p;
        }
    }

    public static class JobRules
    {
        public static bool CanApply(JobDef job, ICollection<string> qualifications, bool cleanRecord, bool darkContent, out LocText reason)
        {
            if (job.darkOnly && !darkContent) { reason = new LocText("Not available.", "Indisponibil."); return false; }
            foreach (var q in job.requires)
            {
                if (qualifications == null || !qualifications.Contains(q))
                {
                    var c = Qualifications.Get(q);
                    var name = c != null ? c.name : new LocText(q, q);
                    reason = LocText.Concat(new LocText("You need: ", "Ai nevoie de: "), name);
                    return false;
                }
            }
            if (job.needsCleanRecord && !cleanRecord)
            {
                reason = new LocText("This job needs a clean criminal record.", "Postul cere cazier curat.");
                return false;
            }
            reason = default;
            return true;
        }

        /// <summary>Night work (22:00–06:00) is paid 25% extra, as Romanian labour law requires.</summary>
        public static bool IsNightWork(GameTime t) => t.HourInt >= 22 || t.HourInt < 6;

        public static TaskResult Pay(JobDef job, JobRank rank, float quality, float meteredKm, bool late, GameTime t, WeatherState w, Rng rng)
        {
            quality = Mathx.Clamp01(quality);
            float mult = rank != null ? rank.payMultiplier : 1f;
            double pay = job.payPerTask * mult * (0.6 + 0.5 * quality) + job.payPerKm * Math.Max(0f, meteredKm);
            bool outdoorsDelivery = job.category == JobCategory.Delivery || job.id == "taxi";
            if (outdoorsDelivery)
            {
                if (w.snow > 0.3f) pay *= 1.25;
                else if (w.rain > 0.3f) pay *= 1.15;
            }
            if (IsNightWork(t)) pay *= 1.25;
            if (CityCalendar.IsPublicHoliday(t.Date)) pay *= 1.5;
            if (late) pay *= 0.7;

            var r = new TaskResult { quality = quality, late = late };
            r.pay = (int)Math.Max(1, Math.Round(pay));
            if (job.tips && !late && rng.Value < 0.45f + 0.4f * quality)
            {
                double tip = job.payPerTask * mult * rng.Range(0.05f, 0.25f) * (0.5f + quality);
                if (t.Month == 12) tip *= 1.3; // Christmas generosity
                r.tips = (int)Math.Max(1, Math.Round(tip));
            }
            r.xp = 10 + (int)Math.Round(10 * quality) - (late ? 4 : 0);
            r.message = quality >= 0.85f ? new LocText("Excellent work!", "Treabă excelentă!")
                : quality >= 0.55f ? new LocText("Good job.", "Bună treabă.")
                : new LocText("Done, but the customer wasn't impressed.", "Gata, dar clientul n-a fost impresionat.");
            if (late) r.message = new LocText("Late! The customer complained.", "Întârziere! Clientul s-a plâns.");
            return r;
        }
    }

    /// <summary>Generates the concrete tasks of a shift from the city: real addresses, POIs, bus lines and landmarks.</summary>
    public static class JobTaskGenerator
    {
        sealed class CityCache
        {
            public CityLayout city;
            public List<int> residential = new List<int>();
            public List<int> all = new List<int>();
            public List<V2> containers = new List<V2>();
            public List<(int road, int seg)> streetSegs = new List<(int, int)>();
            public List<V2> trailPts = new List<V2>();
        }

        static CityCache _cache;
        static readonly object _lock = new object();

        static CityCache Cache(CityLayout city)
        {
            lock (_lock)
            {
                if (_cache != null && _cache.city == city) return _cache;
                var c = new CityCache { city = city };
                if (city != null)
                {
                    for (int i = 0; i < city.buildings.Count; i++)
                    {
                        var b = city.buildings[i];
                        if (b.isNew && b.stage < 3) continue;
                        c.all.Add(i);
                        if (b.IsResidential) c.residential.Add(i);
                    }
                    foreach (var p in city.props) if (p.type == PropType.Container) c.containers.Add(p.pos);
                    for (int r = 0; r < city.roads.Count; r++)
                    {
                        var road = city.roads[r];
                        if (road.cls == RoadClass.Street || road.cls == RoadClass.OldTownStreet || road.cls == RoadClass.Boulevard || road.cls == RoadClass.Pedestrian)
                            for (int k = 0; k < road.pts.Count - 1; k++) c.streetSegs.Add((r, k));
                        if (road.cls == RoadClass.Trail || road.cls == RoadClass.MountainRoad)
                            foreach (var p in road.pts) c.trailPts.Add(p);
                    }
                }
                _cache = c;
                return c;
            }
        }

        public static V2 Workplace(JobDef job, CityLayout city)
        {
            if (TryPlace(job.workplacePoi ?? "player_home", city, out var p)) return p;
            return V2.Zero;
        }

        static bool TryPlace(string id, CityLayout city, out V2 pos) => StoryCatalog.TryResolvePlace(id, city, out pos);

        static float Km(V2 a, V2 b) => V2.Distance(a, b) * 1.3f / 1000f;

        static TaskStep Step(TaskStepKind k, V2 p, LocText label, float radius = 6f) => new TaskStep { kind = k, pos = p, label = label, radius = radius };

        /// <summary>
        /// Builds task number <paramref name="index"/> of a shift. <paramref name="from"/> is where the player is now.
        /// <paramref name="newBuildings"/> are finished buildings from the construction system (for real-estate showings).
        /// </summary>
        public static JobTask Generate(JobDef job, CityLayout city, V2 from, int seed, int index, IList<BuildingSpec> newBuildings = null)
        {
            var rng = new Rng((int)Rng.Hash(seed, index, Rng.StableHash(job.id)));
            var cache = Cache(city);
            var work = Workplace(job, city);
            var t = new JobTask { jobId = job.id, index = index };

            if (job.template == JobTemplate.Station || job.template == JobTemplate.Shift)
            {
                V2 spot = job.template == JobTemplate.Shift ? work + rng.InsideCircle(16f) : work;
                t.steps.Add(Step(TaskStepKind.GoTo, spot, new LocText("Go to your workstation", "Mergi la postul de lucru"), job.template == JobTemplate.Shift ? 3f : 4f));
                var m = job.minigame2 != Minigame.None && rng.Chance(0.4f) ? job.minigame2 : job.minigame;
                if (m != Minigame.None)
                    t.steps.Add(new TaskStep { kind = TaskStepKind.Minigame, pos = spot, minigame = m, radius = 4f, label = MinigameLabel(job, m) });
                t.summary = StationSummary(job, rng);
                t.distanceKm = Km(from, spot);
                return t;
            }

            switch (job.route)
            {
                case RouteStyle.PickupDropoff: PickupDropoff(job, t, cache, work, from, rng, index); break;
                case RouteStyle.Passengers: Passengers(job, t, cache, from, rng); break;
                case RouteStyle.BusLine: BusLine(t, index); break;
                case RouteStyle.Patrol: Patrol(job, t, cache, work, rng); break;
                case RouteStyle.Bins: Bins(t, cache, from, rng); break;
                case RouteStyle.Tour: Tour(job, t, rng, index); break;
                case RouteStyle.Emergency: Emergency(job, t, cache, work, rng); break;
                case RouteStyle.Mail: Mail(t, cache, work, from, rng); break;
                case RouteStyle.Survey: Survey(job, t, cache, work, rng); break;
                case RouteStyle.Showing: Showing(job, t, cache, from, rng, newBuildings); break;
            }

            // Route length estimate.
            V2 prev = from;
            float km = 0f;
            foreach (var s in t.steps) { km += Km(prev, s.pos); prev = s.pos; }
            t.distanceKm = km;
            if (job.route == RouteStyle.PickupDropoff && (job.id == "food_delivery" || job.id == "courier"))
                t.timeLimitSeconds = 75f + km * 1000f / 7.5f;
            if (job.route == RouteStyle.Emergency)
                t.timeLimitSeconds = 60f + km * 1000f / 11f;
            return t;
        }

        static LocText MinigameLabel(JobDef job, Minigame m)
        {
            switch (m)
            {
                case Minigame.Sequence: return new LocText("Prepare the order", "Pregătește comanda");
                case Minigame.Timing: return new LocText("Get the timing right", "Prinde momentul potrivit");
                case Minigame.Typing: return new LocText("Type it up", "Scrie textul");
                case Minigame.Quiz: return new LocText("Answer the customer", "Răspunde clientului");
                case Minigame.Cashier: return new LocText("Give the right change", "Dă restul corect");
                case Minigame.Wiring: return new LocText("Connect the wires", "Conectează firele");
                case Minigame.Repair: return new LocText("Find the fault", "Găsește defectul");
                case Minigame.Hold: return new LocText("Keep it steady", "Ține-l stabil");
                case Minigame.Sorting: return new LocText("Sort the items", "Sortează obiectele");
                case Minigame.Rhythm: return new LocText("Keep the beat", "Ține ritmul");
                default: return job.title;
            }
        }

        static readonly (string en, string ro)[] Customers =
        {
            ("A tourist couple", "Un cuplu de turiști"), ("A student in a hurry", "Un student grăbit"), ("A grandmother with a shopping trolley", "O bunică cu un cărucior de cumpărături"),
            ("A man in a suit on the phone", "Un domn la costum care vorbește la telefon"), ("A family with two kids", "O familie cu doi copii"), ("A regular", "Un client fidel"),
            ("A skier in full gear", "Un schior echipat complet"), ("A group of colleagues", "Un grup de colegi"),
        };

        static LocText StationSummary(JobDef job, Rng rng)
        {
            var c = rng.Pick(Customers);
            return new LocText($"{c.en} — {job.title.en}", $"{c.ro} — {job.title.ro}");
        }

        // ------------------------------------------------------------------ addresses

        /// <summary>A realistic Romanian address for a building: street, number, block and staircase.</summary>
        public static LocText Address(CityLayout city, BuildingSpec b)
        {
            string street = "Calea București";
            if (city != null)
            {
                var road = city.ClosestRoad(b.box.center, out _, out _, true);
                if (road != null && !string.IsNullOrEmpty(road.name)) street = road.name;
            }
            int nr = 1 + (b.id * 7 % 97);
            bool block = b.style == BuildingStyle.PanelBlock4 || b.style == BuildingStyle.PanelBlock10 || b.style == BuildingStyle.PointTower || b.style == BuildingStyle.ModernBlock;
            if (!block) return new LocText($"{street} no. {nr}", $"{street} nr. {nr}");
            int bl = 1 + b.id % 48;
            char sc = (char)('A' + b.id % Math.Max(1, Math.Min(4, b.entrances)));
            int ap = 1 + (b.id * 13) % Math.Max(8, b.floors * 4 * Math.Max(1, b.entrances));
            return new LocText($"{street} no. {nr}, block {bl}, entr. {sc}, flat {ap}", $"{street} nr. {nr}, bl. {bl}, sc. {sc}, ap. {ap}");
        }

        static V2 Door(BuildingSpec b, Rng rng)
        {
            int n = Math.Max(1, b.entrances);
            int e = rng.Range(0, n);
            float x = n == 1 ? 0f : -b.box.hw + (e + 0.5f) * (2f * b.box.hw / n);
            return b.box.ToWorld(new V2(x, b.box.hd + 1.6f));
        }

        static BuildingSpec PickBuilding(CityCache c, List<int> pool, V2 near, float minD, float maxD, Rng rng)
        {
            if (c.city == null || pool.Count == 0) return null;
            BuildingSpec best = null;
            float bestErr = float.MaxValue;
            for (int i = 0; i < 48; i++)
            {
                var b = c.city.buildings[pool[rng.Range(0, pool.Count)]];
                float d = V2.Distance(b.box.center, near);
                if (d >= minD && d <= maxD) return b;
                float err = d < minD ? minD - d : d - maxD;
                if (err < bestErr) { bestErr = err; best = b; }
            }
            return best;
        }

        static (V2 pos, LocText label) Destination(CityCache c, V2 near, float minD, float maxD, Rng rng, bool residential = true)
        {
            var b = PickBuilding(c, residential ? c.residential : c.all, near, minD, maxD, rng);
            if (b != null) return (Door(b, rng), Address(c.city, b));
            // No city (tests): somewhere on a ring.
            var dir = V2.FromHeading(rng.Range(0f, Mathx.TAU));
            var p = near + dir * rng.Range(minD, maxD);
            return (p, new LocText("Customer address", "Adresa clientului"));
        }

        static (V2 pos, LocText name) RandomPoi(CityLayout city, Rng rng, V2 near, float maxD, params PoiType[] types)
        {
            var list = new List<PoiSpec>();
            if (city != null)
                foreach (var p in city.pois)
                    if (Array.IndexOf(types, p.type) >= 0 && V2.Distance(p.pos, near) <= maxD) list.Add(p);
            if (list.Count == 0 && city != null)
                foreach (var p in city.pois) if (Array.IndexOf(types, p.type) >= 0) list.Add(p);
            if (list.Count == 0)
            {
                foreach (var p in BrasovMap.AuthoredPois)
                    if (Array.IndexOf(types, p.type) >= 0) return (p.position, p.name);
                return (near + rng.InsideCircle(maxD * 0.5f), new LocText("Pickup point", "Punct de ridicare"));
            }
            var pick = list[rng.Range(0, list.Count)];
            return (pick.pos, pick.name);
        }

        // ------------------------------------------------------------------ route styles

        static void PickupDropoff(JobDef job, JobTask t, CityCache c, V2 work, V2 from, Rng rng, int index)
        {
            switch (job.id)
            {
                case "food_delivery":
                {
                    var shop = RandomPoi(c.city, rng, from, 1500f, PoiType.Restaurant, PoiType.FastFood, PoiType.Cafe, PoiType.Bakery);
                    t.steps.Add(new TaskStep { kind = TaskStepKind.PickUp, pos = shop.pos, label = LocText.Concat(new LocText("Pick up the order at ", "Ridică comanda de la "), shop.name), waitSeconds = 4f, radius = 7f });
                    var dst = Destination(c, shop.pos, 500f, 2500f, rng);
                    t.steps.Add(new TaskStep { kind = TaskStepKind.DropOff, pos = dst.pos, label = dst.label, waitSeconds = 3f });
                    t.summary = LocText.Concat(new LocText("Order from ", "Comandă de la "), shop.name);
                    break;
                }
                case "truck":
                {
                    t.steps.Add(new TaskStep { kind = TaskStepKind.PickUp, pos = work, label = new LocText("Load the trailer at the depot", "Încarcă remorca la depozit"), waitSeconds = 8f, radius = 12f, stopVehicle = true });
                    var dst = RandomPoi(c.city, rng, work, 9000f, PoiType.Supermarket, PoiType.Mall, PoiType.Factory, PoiType.Warehouse, PoiType.Market);
                    t.steps.Add(new TaskStep { kind = TaskStepKind.DropOff, pos = dst.pos, label = LocText.Concat(new LocText("Deliver to ", "Livrează la "), dst.name), waitSeconds = 8f, radius = 12f, stopVehicle = true });
                    t.summary = LocText.Concat(new LocText("Freight to ", "Marfă pentru "), dst.name);
                    break;
                }
                case "dark_runner":
                {
                    t.steps.Add(new TaskStep { kind = TaskStepKind.PickUp, pos = work, label = new LocText("Collect the package at the Garages", "Ia pachetul de la Garaje"), waitSeconds = 3f, radius = 8f });
                    var dst = Destination(c, work, 1500f, 5000f, rng, false);
                    t.steps.Add(new TaskStep { kind = TaskStepKind.DropOff, pos = dst.pos, label = new LocText("Hand it over. Don't open it.", "Predă-l. Nu-l deschide."), waitSeconds = 3f });
                    t.summary = new LocText("A package for a \"friend\"", "Un pachet pentru un „prieten”");
                    break;
                }
                case "journalist":
                {
                    var lms = BrasovMap.Landmarks;
                    var lm = lms[rng.Range(0, lms.Count)];
                    t.steps.Add(new TaskStep { kind = TaskStepKind.GoTo, pos = lm.position, label = LocText.Concat(new LocText("Cover a story at ", "Fă un reportaj la "), lm.name), radius = 20f });
                    t.steps.Add(new TaskStep { kind = TaskStepKind.Minigame, pos = lm.position, minigame = Minigame.Typing, label = new LocText("Write the article", "Scrie articolul"), radius = 20f });
                    t.summary = LocText.Concat(new LocText("Report: ", "Reportaj: "), lm.name);
                    break;
                }
                default:
                {
                    // Couriers load at the depot once per shift; tradespeople go straight to the customer.
                    bool courier = job.id == "courier";
                    if (courier && index == 0)
                        t.steps.Add(new TaskStep { kind = TaskStepKind.PickUp, pos = work, label = new LocText("Load the van at the depot", "Încarcă duba la depozit"), waitSeconds = 6f, radius = 10f, stopVehicle = true });
                    var dst = Destination(c, courier ? from : work, courier ? 400f : 600f, courier ? 2200f : 4000f, rng);
                    t.steps.Add(new TaskStep { kind = courier ? TaskStepKind.DropOff : TaskStepKind.GoTo, pos = dst.pos, label = dst.label, waitSeconds = courier ? 4f : 0f });
                    if (job.minigame != Minigame.None)
                        t.steps.Add(new TaskStep { kind = TaskStepKind.Minigame, pos = dst.pos, minigame = job.minigame, label = MinigameLabel(job, job.minigame) });
                    t.summary = courier ? LocText.Concat(new LocText("Parcel for ", "Colet pentru "), dst.label) : LocText.Concat(new LocText("Call-out: ", "Intervenție: "), dst.label);
                    break;
                }
            }
        }

        static void Passengers(JobDef job, JobTask t, CityCache c, V2 from, Rng rng)
        {
            var pick = Destination(c, from, 250f, 1100f, rng, false);
            t.steps.Add(new TaskStep { kind = TaskStepKind.PickUp, pos = pick.pos, label = new LocText("Pick up the passenger", "Ia clientul"), waitSeconds = 3f, radius = 9f, stopVehicle = true });
            (V2 pos, LocText name) dst;
            float r = rng.Value;
            if (r < 0.35f)
            {
                var lms = BrasovMap.Landmarks;
                var lm = lms[rng.Range(0, lms.Count)];
                dst = (lm.position, lm.name);
            }
            else if (r < 0.55f) dst = RandomPoi(c.city, rng, pick.pos, 6000f, PoiType.TrainStation, PoiType.Airport, PoiType.Mall, PoiType.Hospital, PoiType.Hotel);
            else
            {
                var a = Destination(c, pick.pos, 1000f, 6000f, rng);
                dst = (a.pos, a.label);
            }
            t.steps.Add(new TaskStep { kind = TaskStepKind.DropOff, pos = dst.pos, label = dst.name, waitSeconds = 3f, radius = 10f, stopVehicle = true });
            t.summary = LocText.Concat(new LocText("Fare to ", "Cursă spre "), dst.name);
        }

        static void BusLine(JobTask t, int index)
        {
            var lines = BrasovMap.BusLines;
            if (lines.Count == 0) return;
            var line = lines[index % lines.Count];
            foreach (var sid in line.stopIds)
            {
                var s = BrasovMap.Stop(sid);
                if (s == null) continue;
                t.steps.Add(new TaskStep { kind = TaskStepKind.Stop, pos = s.position, placeId = "stop_" + s.id, label = new LocText(s.name, s.name), waitSeconds = 6f, radius = 12f, stopVehicle = true });
            }
            t.summary = line.name;
        }

        static V2 RandomStreetPoint(CityCache c, V2 near, float maxD, Rng rng)
        {
            if (c.city != null && c.streetSegs.Count > 0)
            {
                for (int i = 0; i < 64; i++)
                {
                    var (ri, k) = c.streetSegs[rng.Range(0, c.streetSegs.Count)];
                    var road = c.city.roads[ri];
                    var p = V2.Lerp(road.pts[k], road.pts[k + 1], rng.Value);
                    if (V2.Distance(p, near) <= maxD)
                    {
                        // Stand on the sidewalk edge, not in the middle of the road.
                        var dir = (road.pts[k + 1] - road.pts[k]).Normalized;
                        return p + dir.Perp * (road.halfWidth + Math.Max(0.8f, road.sidewalk * 0.5f)) * (rng.Chance(0.5f) ? 1f : -1f);
                    }
                }
            }
            return near + rng.InsideCircle(maxD);
        }

        static void Patrol(JobDef job, JobTask t, CityCache c, V2 work, Rng rng)
        {
            bool parking = job.id == "parking";
            for (int i = 0; i < 3; i++)
            {
                var p = RandomStreetPoint(c, work, 1200f, rng);
                t.steps.Add(new TaskStep
                {
                    kind = parking ? TaskStepKind.Minigame : TaskStepKind.GoTo, pos = p, radius = 5f,
                    minigame = parking ? Minigame.Quiz : Minigame.None,
                    label = parking ? new LocText("Check the parked cars", "Verifică mașinile parcate") : new LocText("Sweep this stretch", "Mătură porțiunea asta"),
                    waitSeconds = parking ? 0f : 5f,
                });
            }
            t.summary = parking ? new LocText("Parking patrol", "Patrulă de parcare") : new LocText("Street cleaning round", "Tură de curățenie stradală");
        }

        static void Bins(JobTask t, CityCache c, V2 from, Rng rng)
        {
            V2 p;
            if (c.containers.Count > 0)
            {
                // One of the eight closest containers.
                var best = new List<(float d, V2 p)>();
                foreach (var cp in c.containers)
                {
                    float d = V2.Distance(cp, from);
                    if (d < 15f) continue;
                    best.Add((d, cp));
                }
                best.Sort((a, b) => a.d.CompareTo(b.d));
                p = best.Count > 0 ? best[rng.Range(0, Math.Min(8, best.Count))].p : from;
            }
            else p = from + rng.InsideCircle(400f);
            t.steps.Add(new TaskStep { kind = TaskStepKind.PickUp, pos = p, label = new LocText("Empty the bins", "Golește pubelele"), waitSeconds = 5f, radius = 8f, stopVehicle = true });
            t.summary = new LocText("Collection point", "Punct de colectare");
        }

        static void Tour(JobDef job, JobTask t, Rng rng, int index)
        {
            var stops = new List<LandmarkDef>();
            foreach (var l in BrasovMap.Landmarks) if (l.tourStop) stops.Add(l);
            if (stops.Count == 0) stops.AddRange(BrasovMap.Landmarks);
            var lm = stops[(index * 7 + rng.Range(0, 3)) % stops.Count];
            t.steps.Add(new TaskStep { kind = TaskStepKind.GoTo, pos = lm.position, label = lm.name, radius = 18f });
            var m = job.minigame == Minigame.None ? Minigame.Quiz : job.minigame;
            t.steps.Add(new TaskStep
            {
                kind = TaskStepKind.Minigame, pos = lm.position, minigame = m, radius = 18f,
                label = m == Minigame.Timing ? new LocText("Take the perfect photo", "Fă poza perfectă") : new LocText("Tell the group about it", "Povestește-le turiștilor"),
            });
            t.summary = lm.name;
        }

        static void Emergency(JobDef job, JobTask t, CityCache c, V2 work, Rng rng)
        {
            switch (job.id)
            {
                case "police":
                {
                    var p = RandomPoi(c.city, rng, work, 3500f, PoiType.Bar, PoiType.Club, PoiType.NonStop, PoiType.BettingShop, PoiType.Shop, PoiType.Bank);
                    var what = rng.Pick(
                        new LocText("Noisy argument reported at ", "Scandal semnalat la "),
                        new LocText("Shoplifter held at ", "Hoț de magazin reținut la "),
                        new LocText("Car parked across the entrance of ", "Mașină parcată în fața intrării la "));
                    t.steps.Add(new TaskStep { kind = TaskStepKind.GoTo, pos = p.pos, label = LocText.Concat(what, p.name), radius = 12f, stopVehicle = true });
                    t.steps.Add(new TaskStep { kind = TaskStepKind.Minigame, pos = p.pos, minigame = Minigame.Quiz, label = new LocText("Calm the situation down", "Calmează situația"), radius = 12f });
                    t.summary = LocText.Concat(what, p.name);
                    break;
                }
                case "firefighter":
                {
                    var b = PickBuilding(c, c.all, work, 300f, 4000f, rng);
                    var pos = b != null ? Door(b, rng) : work + rng.InsideCircle(2000f);
                    var label = b != null ? Address(c.city, b) : new LocText("Fire reported", "Incendiu semnalat");
                    t.steps.Add(new TaskStep { kind = TaskStepKind.GoTo, pos = pos, label = LocText.Concat(new LocText("Fire: ", "Incendiu: "), label), radius = 15f, stopVehicle = true });
                    t.steps.Add(new TaskStep { kind = TaskStepKind.Minigame, pos = pos, minigame = Minigame.Hold, label = new LocText("Aim the hose", "Ține furtunul pe foc"), radius = 15f });
                    t.summary = LocText.Concat(new LocText("Fire at ", "Incendiu la "), label);
                    break;
                }
                default:
                {
                    var dst = Destination(c, work, 400f, 4500f, rng);
                    t.steps.Add(new TaskStep { kind = TaskStepKind.GoTo, pos = dst.pos, label = LocText.Concat(new LocText("Patient at ", "Pacient la "), dst.label), radius = 12f, stopVehicle = true });
                    t.steps.Add(new TaskStep { kind = TaskStepKind.Minigame, pos = dst.pos, minigame = job.minigame == Minigame.None ? Minigame.Sequence : job.minigame, label = new LocText("Stabilise the patient", "Stabilizează pacientul"), radius = 12f });
                    t.steps.Add(new TaskStep { kind = TaskStepKind.DropOff, pos = work, label = new LocText("Take the patient to the emergency room", "Du pacientul la Urgențe"), radius = 15f, stopVehicle = true, waitSeconds = 4f });
                    t.summary = LocText.Concat(new LocText("Emergency: ", "Urgență: "), dst.label);
                    break;
                }
            }
        }

        static void Mail(JobTask t, CityCache c, V2 work, V2 from, Rng rng)
        {
            var first = PickBuilding(c, c.residential, from, 80f, 900f, rng);
            if (first == null)
            {
                for (int i = 0; i < 3; i++)
                {
                    var d = Destination(c, from, 80f, 600f, rng);
                    t.steps.Add(new TaskStep { kind = TaskStepKind.DropOff, pos = d.pos, label = d.label, waitSeconds = 2f, radius = 4f });
                }
            }
            else
            {
                // The building plus its two nearest residential neighbours.
                var near = new List<(float d, BuildingSpec b)>();
                foreach (int id in c.residential)
                {
                    var b = c.city.buildings[id];
                    if (b == first) continue;
                    float d = V2.Distance(b.box.center, first.box.center);
                    if (d < 160f) near.Add((d, b));
                }
                near.Sort((a, b) => a.d.CompareTo(b.d));
                var list = new List<BuildingSpec> { first };
                for (int i = 0; i < near.Count && list.Count < 3; i++) list.Add(near[i].b);
                foreach (var b in list)
                    t.steps.Add(new TaskStep { kind = TaskStepKind.DropOff, pos = Door(b, rng), label = Address(c.city, b), waitSeconds = 2f, radius = 4f });
            }
            t.summary = new LocText("Letters and bills for the neighbourhood", "Scrisori și facturi pentru cartier");
        }

        static void Survey(JobDef job, JobTask t, CityCache c, V2 work, Rng rng)
        {
            V2 Nature(float maxD)
            {
                if (c.trailPts.Count > 0)
                    for (int i = 0; i < 64; i++)
                    {
                        var p = c.trailPts[rng.Range(0, c.trailPts.Count)];
                        if (V2.Distance(p, work) <= maxD) return p;
                    }
                return work + rng.InsideCircle(maxD * 0.6f);
            }

            switch (job.id)
            {
                case "ski_instructor":
                {
                    var slope = BrasovMap.Landmark("ski_bradul");
                    var p = (slope != null ? slope.position : work) + rng.InsideCircle(220f);
                    t.steps.Add(new TaskStep { kind = TaskStepKind.GoTo, pos = p, label = new LocText("Meet your students on the slope", "Întâlnește-te cu elevii pe pârtie"), radius = 15f });
                    t.steps.Add(new TaskStep { kind = TaskStepKind.Minigame, pos = p, minigame = Minigame.Quiz, label = new LocText("Teach the snowplough turn", "Învață-i virajul în plug"), radius = 15f });
                    t.summary = new LocText("Ski lesson", "Lecție de schi");
                    break;
                }
                case "salvamont":
                {
                    var p = Nature(2500f);
                    t.steps.Add(new TaskStep { kind = TaskStepKind.GoTo, pos = p, label = new LocText("Find the injured hiker", "Găsește turistul accidentat"), radius = 12f });
                    t.steps.Add(new TaskStep { kind = TaskStepKind.Minigame, pos = p, minigame = Minigame.Sequence, label = new LocText("First aid", "Prim ajutor"), radius = 12f });
                    t.steps.Add(new TaskStep { kind = TaskStepKind.DropOff, pos = work, label = new LocText("Bring the hiker down to the base", "Coboară turistul la bază"), radius = 15f });
                    t.summary = new LocText("Rescue on the mountain", "Intervenție pe munte");
                    break;
                }
                default:
                {
                    var p = Nature(3000f);
                    t.steps.Add(new TaskStep { kind = TaskStepKind.GoTo, pos = p, label = new LocText("Check the forest plot", "Verifică parcela de pădure"), radius = 15f, waitSeconds = 6f });
                    if (job.minigame != Minigame.None)
                        t.steps.Add(new TaskStep { kind = TaskStepKind.Minigame, pos = p, minigame = job.minigame, label = MinigameLabel(job, job.minigame), radius = 15f });
                    t.summary = new LocText("Forest survey", "Inspecție în pădure");
                    break;
                }
            }
        }

        static void Showing(JobDef job, JobTask t, CityCache c, V2 from, Rng rng, IList<BuildingSpec> newBuildings)
        {
            BuildingSpec b = null;
            if (newBuildings != null && newBuildings.Count > 0)
            {
                var done = new List<BuildingSpec>();
                foreach (var nb in newBuildings) if (nb.stage >= 3 && nb.IsResidential) done.Add(nb);
                if (done.Count > 0) b = done[rng.Range(0, done.Count)];
            }
            if (b == null && c.city != null)
            {
                var modern = new List<int>();
                foreach (int id in c.residential) if (c.city.buildings[id].style == BuildingStyle.ModernBlock) modern.Add(id);
                b = PickBuilding(c, modern.Count > 0 ? modern : c.residential, from, 300f, 5000f, rng);
            }
            V2 pos = b != null ? Door(b, rng) : from + rng.InsideCircle(1500f);
            var label = b != null ? Address(c.city, b) : new LocText("New apartment", "Apartament nou");
            t.steps.Add(new TaskStep { kind = TaskStepKind.GoTo, pos = pos, label = LocText.Concat(new LocText("Show the flat at ", "Prezintă apartamentul de la "), label), radius = 8f });
            t.steps.Add(new TaskStep { kind = TaskStepKind.Minigame, pos = pos, minigame = job.minigame == Minigame.None ? Minigame.Quiz : job.minigame, label = new LocText("Answer the buyers' questions", "Răspunde la întrebările cumpărătorilor"), radius = 8f });
            t.summary = new LocText("Apartment viewing", "Vizionare apartament");
        }
    }
}
