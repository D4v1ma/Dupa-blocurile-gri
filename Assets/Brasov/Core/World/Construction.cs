using System;
using System.Collections.Generic;

namespace Brasov.World
{
    /// <summary>A building that appeared through the "new construction every login" system.</summary>
    [Serializable]
    public class NewBuildingRecord : IJsonWritable
    {
        public int plotId;
        public int stage;
        public BuildingStyle style;
        public int floors;
        public int seed;
        public int wallTint;
        public int startedLogin;
        public int completedLogin = -1;
        public string developer;
        public string project;
        public int pricePerSqm;

        public bool Finished => stage >= 3;

        public Dictionary<string, object> ToJson() => new Dictionary<string, object>
        {
            { "plot", plotId }, { "stage", stage }, { "style", (int)style }, { "floors", floors }, { "seed", seed }, { "tint", wallTint },
            { "started", startedLogin }, { "completed", completedLogin }, { "dev", developer ?? "" }, { "project", project ?? "" }, { "price", pricePerSqm },
        };

        public static NewBuildingRecord FromJson(object o)
        {
            var j = new JsonObj(o);
            return new NewBuildingRecord
            {
                plotId = j.Int("plot"), stage = j.Int("stage"), style = (BuildingStyle)j.Int("style"), floors = j.Int("floors", 6), seed = j.Int("seed"),
                wallTint = j.Int("tint"), startedLogin = j.Int("started"), completedLogin = j.Int("completed", -1), developer = j.Str("dev"),
                project = j.Str("project"), pricePerSqm = j.Int("price", 2000),
            };
        }

        /// <summary>Turns the record into a building spec placed on its plot.</summary>
        public BuildingSpec ToSpec(ConstructionPlot plot, int id)
        {
            var b = new BuildingSpec
            {
                id = id, box = plot.box, style = style, floors = floors, seed = seed, wallTint = wallTint, districtId = plot.districtId,
                roof = style == BuildingStyle.Church ? RoofType.Gable : RoofType.Flat, roofPitchDeg = 40f, isNew = true, stage = stage,
                floorHeight = style == BuildingStyle.ShopPavilion ? 4.2f : 3.0f, entrances = Math.Max(1, (int)(plot.box.hw * 2f / 24f)),
                groundShops = style == BuildingStyle.ShopPavilion,
            };
            if (style == BuildingStyle.ShopPavilion)
            {
                // Small pavilions don't use the whole plot.
                b.box = new Obb2(plot.box.center, Math.Min(plot.box.hw * 2f, 26f), Math.Min(plot.box.hd * 2f, 14f), plot.box.yaw);
            }
            return b;
        }
    }

    public enum ConstructionEventKind { Started, Progressed, Completed, Demolished }

    public struct ConstructionEvent
    {
        public ConstructionEventKind kind;
        public NewBuildingRecord record;
        public ConstructionPlot plot;
    }

    /// <summary>
    /// The city keeps growing: every time the player logs in, developers start new projects in
    /// the least important places they can find, and existing sites move one stage forward.
    /// </summary>
    public static class ConstructionPlanner
    {
        static readonly string[] Projects =
        {
            "Carpathian Dream Residence", "Tâmpa View Residence", "Kronstadt Park Towers", "Green Garden Brașov", "Corona Luxury Apartments",
            "Coresi Smart Living", "Panorama Residence", "Forest Hills Brașov", "Silver Mountain Residence", "Belvedere Residence",
            "Bârsa Urban Homes", "Postăvarul Premium", "Royal Garden Kronstadt", "Sky Residence Brașov", "Mountain Breeze Apartments",
            "Golden Crown Residence", "Urban Nest Brașov", "Transilvania Heights", "Cetate Garden", "Luxury Garaje Residence",
        };

        static readonly string[] Developers =
        {
            "Corona Development SRL", "Bârsa Imobiliare SRL", "Carpathian Estates SA", "Dezvoltatorul Ardelean SRL", "Kronstadt Invest SRL", "Tâmpa Construct SRL",
        };

        static readonly string[] PavilionProjects =
        {
            "Pariuri Norocul", "Farmacia Sănătatea", "Shaormeria Express", "Spălătorie Auto Self-Service", "Market Non-Stop", "Casa de Amanet",
        };

        /// <summary>
        /// Runs one login tick. Returns what happened so the news can report it.
        /// The very first login seeds a few already finished projects so the effect is visible immediately.
        /// </summary>
        public static List<ConstructionEvent> OnLogin(List<NewBuildingRecord> records, int loginNumber, IList<ConstructionPlot> plots, int seed, int maxNewPerLogin = 3)
        {
            var events = new List<ConstructionEvent>();
            if (plots == null || plots.Count == 0) return events;
            var rng = new Rng(seed * 7919 + loginNumber * 104729);
            var byId = new Dictionary<int, ConstructionPlot>();
            foreach (var p in plots) byId[p.id] = p;

            // 1) Progress existing sites.
            foreach (var r in records)
            {
                if (r.Finished) continue;
                int advance = rng.Chance(0.3f) ? 2 : 1;
                r.stage = Math.Min(3, r.stage + advance);
                byId.TryGetValue(r.plotId, out var plot);
                if (r.Finished)
                {
                    r.completedLogin = loginNumber;
                    events.Add(new ConstructionEvent { kind = ConstructionEventKind.Completed, record = r, plot = plot });
                }
                else events.Add(new ConstructionEvent { kind = ConstructionEventKind.Progressed, record = r, plot = plot });
            }

            // 2) Start new sites on free plots, preferring the unimportant ones.
            var used = new HashSet<int>();
            foreach (var r in records) used.Add(r.plotId);
            var free = new List<ConstructionPlot>();
            foreach (var p in plots) if (!used.Contains(p.id)) free.Add(p);
            if (free.Count == 0) return events;

            int count = 1 + (rng.Chance(0.6f) ? 1 : 0) + (rng.Chance(0.25f) ? 1 : 0);
            if (loginNumber <= 1) count = 9;
            count = Math.Min(count, Math.Min(maxNewPerLogin + (loginNumber <= 1 ? 6 : 0), free.Count));

            for (int i = 0; i < count; i++)
            {
                int idx = rng.Range(0, free.Count);
                var plot = free[idx];
                free.RemoveAt(idx);
                var rec = NewRecord(plot, rng, loginNumber);
                if (loginNumber <= 1 && i < 6)
                {
                    rec.stage = 3;
                    rec.completedLogin = loginNumber;
                }
                records.Add(rec);
                events.Add(new ConstructionEvent { kind = ConstructionEventKind.Started, record = rec, plot = plot });
                if (plot.replacesBuilding >= 0)
                    events.Add(new ConstructionEvent { kind = ConstructionEventKind.Demolished, record = rec, plot = plot });
            }
            return events;
        }

        static NewBuildingRecord NewRecord(ConstructionPlot plot, Rng rng, int login)
        {
            float w = plot.box.hw * 2f, d = plot.box.hd * 2f;
            BuildingStyle style;
            int floors;
            if (w < 26f && d > 16f) { style = BuildingStyle.PointTower; floors = rng.Range(8, 13); }
            else if (rng.Chance(0.12f)) { style = BuildingStyle.ShopPavilion; floors = 1; }
            else if (rng.Chance(0.05f)) { style = BuildingStyle.Church; floors = 1; }
            else { style = BuildingStyle.ModernBlock; floors = rng.Range(4, 11); }

            var rec = new NewBuildingRecord
            {
                plotId = plot.id, stage = 0, style = style, floors = floors, seed = rng.NextSeed(), wallTint = rng.Range(0, 10), startedLogin = login,
                developer = rng.Pick(Developers), pricePerSqm = rng.Range(1750, 2900),
            };
            rec.project = style == BuildingStyle.ShopPavilion ? rng.Pick(PavilionProjects)
                : style == BuildingStyle.Church ? "Biserica Nouă"
                : rng.Pick(Projects);
            return rec;
        }

        /// <summary>Plots demolished/occupied by records (used to hide the old garages).</summary>
        public static HashSet<int> ReplacedBuildings(List<NewBuildingRecord> records, IList<ConstructionPlot> plots)
        {
            var res = new HashSet<int>();
            var byId = new Dictionary<int, ConstructionPlot>();
            foreach (var p in plots) byId[p.id] = p;
            foreach (var r in records)
                if (byId.TryGetValue(r.plotId, out var p) && p.replacesBuilding >= 0) res.Add(p.replacesBuilding);
            return res;
        }

        public static ConstructionPlot FindPlot(IList<ConstructionPlot> plots, int id)
        {
            foreach (var p in plots) if (p.id == id) return p;
            return null;
        }
    }
}
