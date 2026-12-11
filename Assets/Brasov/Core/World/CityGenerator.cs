using System;
using System.Collections.Generic;

namespace Brasov.World
{
    /// <summary>Everything the world builder needs, produced deterministically from a seed.</summary>
    public sealed class CityLayout
    {
        public int seed;
        public TerrainModel terrain;
        public HeightField heights;
        public List<RoadPath> roads = new List<RoadPath>();
        public List<BuildingSpec> buildings = new List<BuildingSpec>();
        public List<PropSpec> props = new List<PropSpec>();
        public List<PoiSpec> pois = new List<PoiSpec>();
        public List<ConstructionPlot> plots = new List<ConstructionPlot>();
        public List<GroundArea> grounds = new List<GroundArea>();
        public List<V2> intersections = new List<V2>();
        public List<V2> trafficLightJunctions = new List<V2>();
        public float lakeLevel;

        public PoiSpec FindPoi(string id)
        {
            foreach (var p in pois) if (p.id == id) return p;
            return null;
        }

        public BuildingSpec Building(int id) => id >= 0 && id < buildings.Count ? buildings[id] : null;

        /// <summary>Closest road (centre line) to a point with the distance and the parameter along it.</summary>
        public RoadPath ClosestRoad(V2 p, out float distance, out V2 closest, bool carsOnly = false)
        {
            RoadPath best = null;
            distance = float.MaxValue;
            closest = p;
            foreach (var r in roads)
            {
                if (carsOnly && !r.AllowsCars) continue;
                for (int k = 0; k < r.pts.Count - 1; k++)
                {
                    float d = Mathx.DistancePointSegment(p, r.pts[k], r.pts[k + 1], out float t);
                    if (d < distance)
                    {
                        distance = d;
                        best = r;
                        closest = V2.Lerp(r.pts[k], r.pts[k + 1], t);
                    }
                }
            }
            return best;
        }
    }

    /// <summary>
    /// Generates the procedural parts of Brașov: smoothed roads, alleys inside housing estates,
    /// buildings by district style, props, generated shops and construction plots.
    /// </summary>
    public sealed class CityGenerator
    {
        public sealed class Options
        {
            public int seed = 1907;
            /// <summary>Fixed for everyone (not a quality setting) so that online players share the same city.</summary>
            public int heightmapResolution = 2049;
            public float treeDensity = 1f;
            public float buildingDensity = 1f;
            public bool generateForests = true;
        }

        readonly Options _o;
        readonly Rng _rng;
        CityLayout _city;
        SpatialHash<int> _bHash;
        SpatialHash<(int road, int seg)> _rHash;
        List<V2[]> _noBuild;
        List<(V2 c, float r)> _noBuildCircles;
        readonly V2[] _tmp4 = new V2[4];

        public Action<string, float> Progress;

        public CityGenerator(Options o)
        {
            _o = o;
            _rng = new Rng(o.seed);
        }

        void Report(string what, float t) => Progress?.Invoke(what, t);

        public CityLayout Generate()
        {
            _city = new CityLayout { seed = _o.seed };
            Report("terrain", 0.02f);
            _city.terrain = new TerrainModel(_o.seed);

            Report("roads", 0.12f);
            BuildRoads();
            BuildGroundAreas();
            BuildNoBuildZones();
            GenerateAlleys();
            IndexRoads();
            FindIntersections();

            Report("heightmap", 0.22f);
            foreach (var r in _city.roads) _city.terrain.ComputeRoadHeights(r);
            _city.heights = new HeightField(_o.heightmapResolution);
            _city.heights.Bake(_city.terrain, _city.roads);
            _city.lakeLevel = _city.heights.LakeWaterLevel();
            FlattenPlazas();

            Report("buildings", 0.45f);
            _bHash = new SpatialHash<int>(64f);
            PlaceBuildings();

            Report("plots", 0.62f);
            FindConstructionPlots();

            Report("pois", 0.68f);
            BuildPois();

            Report("ground", 0.72f);
            FinalizeBuildingHeights();

            Report("props", 0.80f);
            PlaceProps();
            if (_o.generateForests) PlaceForests();
            Report("done", 1f);
            return _city;
        }

        // ================================================================== roads

        void BuildRoads()
        {
            foreach (var def in BrasovMap.Roads)
            {
                RoadPath.Widths(def.cls, out float half, out float side);
                float step = def.cls == RoadClass.Trail ? 6f : 8f;
                var smooth = def.cls == RoadClass.Runway || def.cls == RoadClass.Narrow ? Mathx.SmoothPolyline(def.points, 6f) : Mathx.SmoothPolyline(def.points, step);
                var rp = new RoadPath { id = def.id, name = def.name, cls = def.cls, pts = smooth, halfWidth = half, sidewalk = side };
                var d = BrasovMap.DistrictAt(Mathx.PointAlong(smooth, Mathx.PolylineLength(smooth) * 0.5f, out _));
                rp.districtId = d?.id;
                _city.roads.Add(rp);
            }
        }

        void BuildGroundAreas()
        {
            _city.grounds.Add(new GroundArea
            {
                id = "piata_sfatului", name = new LocText("Council Square", "Piața Sfatului"), material = GroundMaterial.Cobblestone,
                polygon = BrasovMap.CouncilSquarePolygon()
            });
            _city.grounds.Add(new GroundArea
            {
                id = "black_church_yard", name = new LocText("Black Church yard", "Curtea Bisericii Negre"), material = GroundMaterial.Cobblestone,
                polygon = new List<V2> { BrasovMap.OT(-180, -110), BrasovMap.OT(-50, -110), BrasovMap.OT(-50, -20), BrasovMap.OT(-180, -20) }
            });
            _city.grounds.Add(new GroundArea
            {
                id = "centrul_civic", name = new LocText("Civic Centre", "Centrul Civic"), material = GroundMaterial.Pavers,
                polygon = Square(new V2(1350, 1250), 120, 90, 0)
            });
            _city.grounds.Add(new GroundArea
            {
                id = "gara_forecourt", name = new LocText("Station forecourt", "Piața Gării"), material = GroundMaterial.Pavers,
                polygon = Square(new V2(1150, 2575), 140, 45, 0)
            });
            _city.grounds.Add(new GroundArea
            {
                id = "piata_unirii", name = new LocText("Unirii Square", "Piața Unirii"), material = GroundMaterial.Cobblestone,
                polygon = Square(new V2(-570, -630), 70, 60, 20)
            });
            _city.grounds.Add(new GroundArea
            {
                id = "parcul_central", name = new LocText("Central Park", "Parcul Central"), material = GroundMaterial.Grass,
                polygon = new List<V2> { BrasovMap.OT(40, 404), BrasovMap.OT(330, 404), BrasovMap.OT(330, 560), BrasovMap.OT(40, 560) }
            });
            _city.grounds.Add(new GroundArea
            {
                id = "parc_noua", name = new LocText("Noua Park", "Parcul Noua"), material = GroundMaterial.Grass,
                polygon = Square(new V2(3330, -560), 420, 380, 0)
            });
            _city.grounds.Add(new GroundArea
            {
                id = "lacul_noua", name = new LocText("Noua Lake", "Lacul Noua"), material = GroundMaterial.Water,
                polygon = Circle(BrasovMap.LakeNoua, BrasovMap.LakeRadius * 0.98f, 28)
            });
            _city.grounds.Add(new GroundArea
            {
                id = "mall_parking", name = new LocText("Mall parking", "Parcarea mall-ului"), material = GroundMaterial.Concrete,
                polygon = Square(new V2(-860, 2060), 220, 60, 10)
            });
        }

        static List<V2> Square(V2 c, float w, float h, float yawDeg)
        {
            var o = new Obb2(c, w, h, yawDeg * Mathx.Deg2Rad);
            return new List<V2>(o.Corners());
        }

        static List<V2> Circle(V2 c, float r, int n)
        {
            var l = new List<V2>();
            for (int i = 0; i < n; i++)
            {
                float a = i * Mathx.TAU / n;
                l.Add(c + new V2(Mathx.Cos(a), Mathx.Sin(a)) * r);
            }
            return l;
        }

        void BuildNoBuildZones()
        {
            _noBuild = new List<V2[]>();
            _noBuildCircles = new List<(V2, float)>();
            foreach (var g in _city.grounds) _noBuild.Add(g.polygon.ToArray());
            foreach (var d in BrasovMap.Districts)
                if (d.style == DistrictStyle.Park) _noBuild.Add(d.polygon.ToArray());
            foreach (var l in BrasovMap.Landmarks)
                if (l.clearRadius > 0) _noBuildCircles.Add((l.position, l.clearRadius));
            foreach (var s in BrasovMap.BusStops) _noBuildCircles.Add((s.position, 7f));
        }

        void GenerateAlleys()
        {
            int id = 0;
            foreach (var d in BrasovMap.Districts)
                if (d.style == DistrictStyle.Schei) GenerateScheiLanes(d, ref id);
            foreach (var d in BrasovMap.Districts)
            {
                if (d.style != DistrictStyle.Blocks && d.style != DistrictStyle.ModernResidential && d.style != DistrictStyle.Industrial && d.style != DistrictStyle.Suburban && d.style != DistrictStyle.NewCenter)
                    continue;
                float spacingA = d.style == DistrictStyle.Industrial ? 230f : d.style == DistrictStyle.Suburban ? 150f : 125f;
                float spacingB = d.style == DistrictStyle.Industrial ? 200f : d.style == DistrictStyle.Suburban ? 120f : 105f;
                V2 axA = V2.FromHeading(d.gridHeading), axB = new V2(axA.y, -axA.x);
                Mathx.PolygonBounds(d.polygon, out V2 mn, out V2 mx);
                V2 center = (mn + mx) * 0.5f;
                float ext = V2.Distance(mn, mx) * 0.6f;
                var rng = new Rng(Rng.StableHash(d.id) ^ _o.seed);
                for (int pass = 0; pass < 2; pass++)
                {
                    V2 lineDir = pass == 0 ? axA : axB;
                    V2 stepDir = pass == 0 ? axB : axA;
                    float spacing = pass == 0 ? spacingA : spacingB;
                    float offset = rng.Range(0f, spacing);
                    for (float s = -ext + offset; s <= ext; s += spacing)
                    {
                        V2 o = center + stepDir * s;
                        V2 a = o - lineDir * ext, b = o + lineDir * ext;
                        foreach (var (p0, p1) in ClipSegmentToPolygon(a, b, d.polygon))
                        {
                            V2 q0 = V2.Lerp(p0, p1, 0f) + (p1 - p0).Normalized * 12f;
                            V2 q1 = p1 - (p1 - p0).Normalized * 12f;
                            if (V2.Distance(q0, q1) < 70f) continue;
                            if (TooCloseToParallelRoad(q0, q1, 32f)) continue;
                            var pts = new List<V2>();
                            int n = Math.Max(2, (int)(V2.Distance(q0, q1) / 10f));
                            for (int k = 0; k <= n; k++) pts.Add(V2.Lerp(q0, q1, k / (float)n));
                            var cls = d.style == DistrictStyle.Industrial || d.style == DistrictStyle.Suburban ? RoadClass.Street : RoadClass.Alley;
                            RoadPath.Widths(cls, out float half, out float side);
                            _city.roads.Add(new RoadPath
                            {
                                id = "aleea_" + d.id + "_" + (id++), name = AlleyName(d, rng), cls = cls, pts = pts,
                                halfWidth = half, sidewalk = side, procedural = true, districtId = d.id
                            });
                        }
                    }
                }
            }
        }

        /// <summary>Schei: narrow lanes winding up the valley between the hills.</summary>
        void GenerateScheiLanes(DistrictDef d, ref int id)
        {
            var rng = new Rng(Rng.StableHash(d.id + "lanes") ^ _o.seed);
            int next = id;
            V2 along = V2.FromHeading(d.gridHeading), across = new V2(along.y, -along.x);
            Mathx.PolygonBounds(d.polygon, out V2 mn, out V2 mx);
            V2 center = (mn + mx) * 0.5f;
            float ext = V2.Distance(mn, mx) * 0.6f;
            for (float s = -ext + rng.Range(10f, 40f); s <= ext; s += rng.Range(55f, 80f))
            {
                // A gently wandering line along the valley.
                var raw = new List<V2>();
                float wobble = rng.Range(-0.3f, 0.3f), phase = rng.Range(0f, 6.28f);
                for (float t = -ext; t <= ext; t += 12f)
                {
                    float off = s + Mathx.Sin(t / 90f + phase) * 9f + t * wobble * 0.08f;
                    raw.Add(center + along * t + across * off);
                }
                var inside = new List<V2>();
                void Flush()
                {
                    if (inside.Count >= 2 && Mathx.PolylineLength(inside) > 60f)
                    {
                        var pts = Mathx.SmoothPolyline(inside, 8f);
                        if (!TooCloseToParallelRoad(pts[0], pts[pts.Count - 1], 24f))
                        {
                            RoadPath.Widths(RoadClass.Alley, out float half, out float side);
                            _city.roads.Add(new RoadPath
                            {
                                id = "ulita_" + d.id + "_" + (next++), name = ScheiNames[rng.Range(0, ScheiNames.Length)], cls = RoadClass.Alley,
                                pts = pts, halfWidth = half * 0.85f, sidewalk = side * 0.8f, procedural = true, districtId = d.id
                            });
                        }
                    }
                    inside = new List<V2>();
                }
                foreach (var p in raw)
                {
                    if (d.Contains(p) && BrasovMap.InBounds(p, 30f)) inside.Add(p);
                    else Flush();
                }
                Flush();
            }
            id = next;
        }

        static readonly string[] ScheiNames =
        {
            "Strada Prundului", "Strada Pe Tocile", "Strada Constantin Brâncoveanu", "Strada Cetății", "Strada Ecaterina Teodoroiu",
            "Strada Curcanilor", "Strada Coastei", "Strada Măgurei", "Strada Pe Coastă", "Strada Valea Cetății",
        };

        static readonly string[] AlleyNames =
        {
            "Aleea Brazilor", "Aleea Teilor", "Aleea Fagului", "Aleea Mesteacănului", "Aleea Florilor", "Aleea Lalelelor",
            "Strada Toamnei", "Strada Primăverii", "Strada Zorilor", "Strada Liliacului", "Strada Castanilor", "Aleea Bujorilor",
            "Strada Muncii", "Strada Uzinei", "Strada Fabricii", "Aleea Constructorilor", "Strada Gemenilor", "Strada Cireșilor",
            "Aleea Narciselor", "Strada Plopilor", "Aleea Salcâmilor", "Strada Minerilor", "Strada Lânii", "Aleea Romanițelor",
        };

        static string AlleyName(DistrictDef d, Rng rng) => rng.Pick(AlleyNames);

        bool TooCloseToParallelRoad(V2 a, V2 b, float minDist)
        {
            V2 dir = (b - a).Normalized;
            int samples = 5;
            int close = 0;
            foreach (var r in _city.roads)
            {
                for (int k = 0; k < r.pts.Count - 1; k++)
                {
                    V2 rd = (r.pts[k + 1] - r.pts[k]).Normalized;
                    if (Math.Abs(V2.Dot(rd, dir)) < 0.85f) continue;
                    for (int s = 0; s <= samples; s++)
                    {
                        V2 p = V2.Lerp(a, b, s / (float)samples);
                        if (Mathx.DistancePointSegment(p, r.pts[k], r.pts[k + 1], out _) < minDist + r.OuterHalfWidth) { close++; break; }
                    }
                    if (close >= 2) return true;
                }
            }
            return false;
        }

        static List<(V2, V2)> ClipSegmentToPolygon(V2 a, V2 b, List<V2> poly)
        {
            var ts = new List<float>();
            for (int i = 0, j = poly.Count - 1; i < poly.Count; j = i++)
            {
                if (Mathx.SegmentsIntersect(a, b, poly[j], poly[i], out V2 hit))
                    ts.Add(V2.Distance(a, hit) / Math.Max(1e-3f, V2.Distance(a, b)));
            }
            ts.Sort();
            var res = new List<(V2, V2)>();
            bool inside = Mathx.PointInPolygon(a, poly);
            float prev = 0f;
            foreach (float t in ts)
            {
                if (inside) res.Add((V2.Lerp(a, b, prev), V2.Lerp(a, b, t)));
                inside = !inside;
                prev = t;
            }
            if (inside) res.Add((V2.Lerp(a, b, prev), b));
            return res;
        }

        void IndexRoads()
        {
            _rHash = new SpatialHash<(int, int)>(48f);
            for (int r = 0; r < _city.roads.Count; r++)
            {
                var road = _city.roads[r];
                for (int k = 0; k < road.pts.Count - 1; k++)
                {
                    V2 a = road.pts[k], b = road.pts[k + 1];
                    float m = road.OuterHalfWidth + 2f;
                    _rHash.InsertBox(new V2(Math.Min(a.x, b.x) - m, Math.Min(a.y, b.y) - m), new V2(Math.Max(a.x, b.x) + m, Math.Max(a.y, b.y) + m), (r, k));
                }
            }
        }

        void FindIntersections()
        {
            var found = new List<V2>();
            for (int r1 = 0; r1 < _city.roads.Count; r1++)
            {
                var a = _city.roads[r1];
                if (a.cls == RoadClass.Trail || a.cls == RoadClass.Rail || a.cls == RoadClass.Runway) continue;
                for (int k = 0; k < a.pts.Count - 1; k++)
                {
                    foreach (var (r2, k2) in _rHash.Query(V2.Lerp(a.pts[k], a.pts[k + 1], 0.5f), 12f))
                    {
                        if (r2 <= r1) continue;
                        var b = _city.roads[r2];
                        if (b.cls == RoadClass.Trail || b.cls == RoadClass.Rail || b.cls == RoadClass.Runway) continue;
                        if (Mathx.SegmentsIntersect(a.pts[k], a.pts[k + 1], b.pts[k2], b.pts[k2 + 1], out V2 hit))
                            AddUnique(found, hit, 15f);
                    }
                }
                // Endpoints touching another road count as T junctions.
                foreach (V2 end in new[] { a.pts[0], a.pts[a.pts.Count - 1] })
                {
                    foreach (var (r2, k2) in _rHash.Query(end, 10f))
                    {
                        if (r2 == r1) continue;
                        var b = _city.roads[r2];
                        if (b.cls == RoadClass.Trail || b.cls == RoadClass.Rail || b.cls == RoadClass.Runway) continue;
                        if (Mathx.DistancePointSegment(end, b.pts[k2], b.pts[k2 + 1], out _) < b.halfWidth + 3f)
                            AddUnique(found, end, 15f);
                    }
                }
            }
            _city.intersections = found;
            foreach (var p in found)
            {
                int majors = 0;
                foreach (var (r, _) in _rHash.Query(p, 6f))
                    if (_city.roads[r].cls == RoadClass.Boulevard) majors++;
                if (majors >= 2) _city.trafficLightJunctions.Add(p);
            }
        }

        static void AddUnique(List<V2> list, V2 p, float tol)
        {
            foreach (var q in list) if (V2.Distance(p, q) < tol) return;
            list.Add(p);
        }

        void FlattenPlazas()
        {
            foreach (var g in _city.grounds)
            {
                if (g.material == GroundMaterial.Water || g.material == GroundMaterial.Grass) continue;
                Mathx.PolygonBounds(g.polygon, out V2 mn, out V2 mx);
                V2 c = (mn + mx) * 0.5f;
                float y = _city.heights.Sample(c);
                // Approximate polygon by its oriented bounding box (all plazas are quads).
                if (g.polygon.Count == 4)
                {
                    V2 e0 = g.polygon[1] - g.polygon[0], e1 = g.polygon[3] - g.polygon[0];
                    var box = new Obb2((g.polygon[0] + g.polygon[2]) * 0.5f, e0.Length, e1.Length, e1.Heading);
                    _city.heights.FlattenObb(box, y - 0.02f, 6f);
                    // Roads entering the plaza follow the flattened ground so their surfaces stay on top of it.
                    foreach (var road in _city.roads)
                    {
                        if (road.heights == null) continue;
                        for (int i = 0; i < road.pts.Count; i++)
                        {
                            float w = _city.heights.FlattenWeight(box, road.pts[i], 6f);
                            if (w > 0f) road.heights[i] = Mathx.Lerp(road.heights[i], y + 0.04f, w);
                        }
                    }
                }
            }
        }

        // ================================================================== buildings

        bool RoadClear(in Obb2 box, float clearance)
        {
            float rad = box.BoundingRadius + clearance + 12f;
            foreach (var (r, k) in _rHash.Query(box.center, rad))
            {
                var road = _city.roads[r];
                float need = road.OuterHalfWidth + clearance;
                if (road.cls == RoadClass.Trail) need = road.OuterHalfWidth + 0.5f;
                if (box.DistanceToSegment(road.pts[k], road.pts[k + 1]) < need) return false;
            }
            return true;
        }

        bool ZonesClear(in Obb2 box)
        {
            box.Corners(_tmp4);
            foreach (var poly in _noBuild)
            {
                if (Mathx.PointInPolygon(box.center, poly)) return false;
                for (int i = 0; i < 4; i++) if (Mathx.PointInPolygon(_tmp4[i], poly)) return false;
            }
            foreach (var (c, r) in _noBuildCircles)
                if (V2.Distance(c, box.center) < r + box.BoundingRadius * 0.7f) return false;
            return true;
        }

        bool BuildingsClear(in Obb2 box, float gap, List<int> ignore = null)
        {
            var test = box.Expanded(gap * 0.5f);
            foreach (int id in _bHash.Query(box.center, box.BoundingRadius + 80f))
            {
                if (ignore != null && ignore.Contains(id)) continue;
                var other = _city.buildings[id].box.Expanded(gap * 0.5f);
                if (Obb2.Overlap(test, other)) return false;
            }
            return true;
        }

        bool InsideMap(in Obb2 box)
        {
            box.Corners(_tmp4);
            for (int i = 0; i < 4; i++) if (!BrasovMap.InBounds(_tmp4[i], 40f)) return false;
            return true;
        }

        bool SlopeOk(in Obb2 box, float maxDiff)
        {
            box.Corners(_tmp4);
            float mn = float.MaxValue, mx = float.MinValue;
            for (int i = 0; i < 4; i++)
            {
                float h = _city.heights.Sample(_tmp4[i]);
                mn = Math.Min(mn, h); mx = Math.Max(mx, h);
            }
            return mx - mn <= maxDiff;
        }

        bool CanPlace(in Obb2 box, float roadClear, float gap, DistrictDef d, float maxSlope)
        {
            if (!InsideMap(box)) return false;
            if (d != null && !d.Contains(box.center)) return false;
            if (!ZonesClear(box)) return false;
            if (!RoadClear(box, roadClear)) return false;
            if (!BuildingsClear(box, gap)) return false;
            if (!SlopeOk(box, maxSlope)) return false;
            return true;
        }

        int Add(BuildingSpec b)
        {
            b.id = _city.buildings.Count;
            _city.buildings.Add(b);
            _bHash.Insert(b.box.center, b.box.BoundingRadius, b.id);
            return b.id;
        }

        void PlaceBuildings()
        {
            // Old town houses facing the square.
            PlaceSquareFrontage();
            // Frontage along roads, district by district.
            foreach (var road in _city.roads)
            {
                if (road.cls == RoadClass.Trail || road.cls == RoadClass.Rail || road.cls == RoadClass.Runway || road.cls == RoadClass.Narrow) continue;
                PlaceFrontage(road, +1);
                PlaceFrontage(road, -1);
            }
            // Infill inside estates.
            foreach (var d in BrasovMap.Districts) PlaceInfill(d);
            // Garages behind the blocks.
            foreach (var d in BrasovMap.Districts)
                if (d.style == DistrictStyle.Blocks || d.style == DistrictStyle.ModernResidential) PlaceGarages(d);
        }

        void PlaceSquareFrontage()
        {
            var d = BrasovMap.Districts[0];
            var rng = new Rng(_o.seed ^ 0x5151);
            // Each side of the square: (start, end, outward normal).
            float u0 = BrasovMap.SquareU0, u1 = BrasovMap.SquareU1, v0 = BrasovMap.SquareV0, v1 = BrasovMap.SquareV1;
            var sides = new (V2 a, V2 b)[]
            {
                (BrasovMap.OT(u0, v0 - 1), BrasovMap.OT(u1, v0 - 1)),
                (BrasovMap.OT(u1 + 1, v0), BrasovMap.OT(u1 + 1, v1)),
                (BrasovMap.OT(u1, v1 + 14), BrasovMap.OT(u0, v1 + 14)),
                (BrasovMap.OT(u0 - 1, v1), BrasovMap.OT(u0 - 1, v0)),
            };
            foreach (var (a, b) in sides)
            {
                V2 dir = (b - a).Normalized;
                V2 outward = new V2(dir.y, -dir.x); // right of travel direction = away from the square
                float len = V2.Distance(a, b);
                float s = 3f;
                while (s < len - 6f)
                {
                    float w = rng.Range(9f, 15f);
                    float depth = rng.Range(14f, 20f);
                    V2 c = a + dir * (s + w * 0.5f) + outward * (depth * 0.5f + 0.5f);
                    var box = new Obb2(c, w, depth, (-outward).Heading);
                    if (InsideMap(box) && ZonesClear(box) && RoadClear(box, 0.6f) && BuildingsClear(box, 0.1f))
                        Add(MakeOldTownHouse(box, d, rng, true));
                    s += w + 0.05f;
                }
            }
        }

        BuildingSpec MakeOldTownHouse(Obb2 box, DistrictDef d, Rng rng, bool onSquare)
        {
            bool baroque = rng.Chance(onSquare ? 0.55f : 0.3f);
            return new BuildingSpec
            {
                box = box,
                style = baroque ? BuildingStyle.BaroqueHouse : BuildingStyle.SaxonHouse,
                roof = rng.Chance(0.75f) ? RoofType.Gable : RoofType.Hip,
                floors = onSquare ? rng.Range(2, 4) : rng.Range(1, 4),
                floorHeight = rng.Range(3.4f, 3.9f),
                roofPitchDeg = rng.Range(44f, 56f),
                wallTint = rng.Range(0, 10),
                roofTint = rng.Range(0, 3),
                variant = rng.Range(0, 4),
                seed = rng.NextSeed(),
                groundShops = onSquare || rng.Chance(0.55f),
                districtId = d.id,
            };
        }

        void PlaceFrontage(RoadPath road, int side)
        {
            var rng = new Rng(Rng.StableHash(road.id) * 7 + side * 131 + _o.seed);
            float total = Mathx.PolylineLength(road.pts);
            float s = rng.Range(2f, 12f);
            while (s < total - 4f)
            {
                V2 p = Mathx.PointAlong(road.pts, s, out V2 dir);
                V2 normal = side > 0 ? new V2(dir.y, -dir.x) : new V2(-dir.y, dir.x);
                var d = BrasovMap.DistrictAt(p + normal * (road.OuterHalfWidth + 8f));
                if (!LotParams(d, road, rng, out float w, out float depth, out float setback, out float gap, out float advance))
                {
                    s += 25f;
                    continue;
                }
                if (d != null && rng.Value > d.density * _o.buildingDensity) { s += w + gap; continue; }
                V2 c = p + dir * (w * 0.5f) + normal * (road.OuterHalfWidth + setback + depth * 0.5f);
                var box = new Obb2(c, w, depth, (-normal).Heading);
                // Never ask for more clearance than the setback itself (old town facades stand right behind the sidewalk).
                float roadClear = Math.Min(setback * 0.6f + 0.3f, Math.Max(0.05f, setback - 0.15f));
                float maxSlope = d == null ? 3f : d.style == DistrictStyle.Schei ? 7f : d.style == DistrictStyle.Resort ? 6f : 4.5f;
                float bgap = d != null && d.style == DistrictStyle.OldTown ? 0.1f : Math.Max(1f, gap * 0.8f);
                if (CanPlace(box, roadClear, bgap, d, maxSlope))
                {
                    Add(MakeBuilding(d, box, rng, road));
                    s += w + gap;
                }
                else s += advance;
            }
        }

        /// <summary>Lot sizes per district style. Returns false where nothing should be built.</summary>
        bool LotParams(DistrictDef d, RoadPath road, Rng rng, out float w, out float depth, out float setback, out float gap, out float advance)
        {
            w = depth = setback = gap = 0; advance = 6f;
            if (d == null)
            {
                // Outside districts: sparse farm houses along roads on the plain.
                if (road.cls != RoadClass.Street && road.cls != RoadClass.Boulevard) return false;
                if (!rng.Chance(0.25f)) { advance = 40f; return false; }
                w = rng.Range(9f, 14f); depth = rng.Range(9f, 13f); setback = rng.Range(6f, 14f); gap = rng.Range(20f, 60f);
                return true;
            }
            switch (d.style)
            {
                case DistrictStyle.OldTown:
                    w = rng.Range(8f, 15f); depth = rng.Range(13f, 21f); setback = 0.4f; gap = 0.05f; advance = 2f; return true;
                case DistrictStyle.Schei:
                    w = rng.Range(9f, 14f); depth = rng.Range(10f, 16f); setback = rng.Range(0.5f, 3f); gap = rng.Range(1.5f, 6f); advance = 3f; return true;
                case DistrictStyle.NewCenter:
                    if (road.cls == RoadClass.Boulevard || rng.Chance(0.5f)) { w = rng.Range(36f, 70f); depth = rng.Range(12f, 15f); }
                    else { w = rng.Range(20f, 34f); depth = rng.Range(14f, 22f); }
                    setback = rng.Range(3f, 9f); gap = rng.Range(6f, 18f); advance = 8f; return true;
                case DistrictStyle.Blocks:
                    w = rng.Chance(0.25f) ? rng.Range(20f, 24f) : rng.Range(36f, 78f); depth = rng.Range(11f, 13.5f);
                    setback = rng.Range(7f, 16f); gap = rng.Range(14f, 30f); advance = 10f; return true;
                case DistrictStyle.ModernResidential:
                    w = rng.Range(28f, 60f); depth = rng.Range(14f, 18f); setback = rng.Range(6f, 12f); gap = rng.Range(12f, 22f); advance = 10f; return true;
                case DistrictStyle.Industrial:
                    w = rng.Range(40f, 110f); depth = rng.Range(30f, 60f); setback = rng.Range(10f, 25f); gap = rng.Range(15f, 40f); advance = 15f; return true;
                case DistrictStyle.Suburban:
                    if (road.cls == RoadClass.Boulevard && rng.Chance(0.4f)) { w = rng.Range(30f, 50f); depth = 12f; setback = 10f; gap = 20f; }
                    else { w = rng.Range(9f, 15f); depth = rng.Range(9f, 14f); setback = rng.Range(4f, 9f); gap = rng.Range(4f, 14f); }
                    advance = 5f; return true;
                case DistrictStyle.Resort:
                    if (rng.Chance(0.25f)) { w = rng.Range(36f, 60f); depth = rng.Range(14f, 18f); }
                    else { w = rng.Range(12f, 20f); depth = rng.Range(10f, 15f); }
                    setback = rng.Range(6f, 15f); gap = rng.Range(10f, 30f); advance = 8f; return true;
                case DistrictStyle.Airport:
                    return false;
                default:
                    return false;
            }
        }

        BuildingSpec MakeBuilding(DistrictDef d, Obb2 box, Rng rng, RoadPath road)
        {
            var b = new BuildingSpec { box = box, seed = rng.NextSeed(), districtId = d?.id, variant = rng.Range(0, 4), wallTint = rng.Range(0, 10), roofTint = rng.Range(0, 3) };
            float w = box.hw * 2f;
            DistrictStyle style = d?.style ?? DistrictStyle.Fields;
            switch (style)
            {
                case DistrictStyle.OldTown:
                    return MakeOldTownHouse(box, d, rng, false);
                case DistrictStyle.Schei:
                    b.style = BuildingStyle.ScheiHouse; b.roof = rng.Chance(0.6f) ? RoofType.Gable : RoofType.Hip;
                    b.floors = rng.Chance(0.7f) ? 1 : 2; b.floorHeight = 3.2f; b.roofPitchDeg = rng.Range(38f, 50f);
                    break;
                case DistrictStyle.NewCenter:
                    if (w > 34f)
                    {
                        b.style = rng.Chance(0.6f) ? BuildingStyle.PanelBlock4 : BuildingStyle.PanelBlock10;
                        b.floors = b.style == BuildingStyle.PanelBlock4 ? 5 : rng.Range(8, 11); b.roof = RoofType.Flat; b.floorHeight = 2.75f;
                        b.groundShops = road != null && (road.cls == RoadClass.Boulevard || rng.Chance(0.35f));
                        b.entrances = Math.Max(1, (int)(w / 22f));
                    }
                    else if (rng.Chance(0.35f))
                    {
                        b.style = BuildingStyle.OfficeGlass; b.floors = rng.Range(4, 9); b.roof = RoofType.Flat; b.floorHeight = 3.4f;
                    }
                    else
                    {
                        b.style = BuildingStyle.BaroqueHouse; b.floors = rng.Range(2, 4); b.roof = RoofType.Mansard; b.floorHeight = 3.8f;
                        b.roofPitchDeg = 55f; b.groundShops = rng.Chance(0.6f);
                    }
                    break;
                case DistrictStyle.Blocks:
                    if (w < 26f) { b.style = BuildingStyle.PointTower; b.floors = 11; }
                    else if (rng.Chance(0.55f)) { b.style = BuildingStyle.PanelBlock4; b.floors = 5; }
                    else { b.style = BuildingStyle.PanelBlock10; b.floors = rng.Chance(0.8f) ? 11 : 9; }
                    b.roof = RoofType.Flat; b.floorHeight = 2.72f;
                    b.groundShops = road != null && road.cls != RoadClass.Alley && rng.Chance(0.3f);
                    b.entrances = Math.Max(1, (int)(w / 20f));
                    break;
                case DistrictStyle.ModernResidential:
                    b.style = rng.Chance(0.85f) ? BuildingStyle.ModernBlock : BuildingStyle.Townhouse;
                    b.floors = b.style == BuildingStyle.ModernBlock ? rng.Range(5, 13) : 3; b.roof = RoofType.Flat; b.floorHeight = 3.0f;
                    b.groundShops = rng.Chance(0.25f); b.entrances = Math.Max(1, (int)(w / 25f));
                    break;
                case DistrictStyle.Industrial:
                    b.style = rng.Chance(0.6f) ? BuildingStyle.IndustrialHall : BuildingStyle.Warehouse;
                    b.floors = 1; b.floorHeight = rng.Range(8f, 14f); b.roof = b.style == BuildingStyle.IndustrialHall && rng.Chance(0.6f) ? RoofType.Sawtooth : RoofType.Flat;
                    break;
                case DistrictStyle.Suburban:
                    if (w > 26f) { b.style = BuildingStyle.PanelBlock4; b.floors = 5; b.roof = RoofType.Flat; b.floorHeight = 2.72f; b.entrances = 2; }
                    else { b.style = BuildingStyle.Villa; b.floors = rng.Chance(0.6f) ? 1 : 2; b.floorHeight = 3.1f; b.roof = rng.Chance(0.6f) ? RoofType.Hip : RoofType.Gable; b.roofPitchDeg = rng.Range(28f, 40f); }
                    break;
                case DistrictStyle.Resort:
                    if (w > 30f) { b.style = BuildingStyle.Hotel; b.floors = rng.Range(4, 9); b.roof = RoofType.Gable; b.roofPitchDeg = 32f; b.floorHeight = 3.1f; }
                    else { b.style = BuildingStyle.Chalet; b.floors = 2; b.roof = RoofType.Gable; b.roofPitchDeg = rng.Range(40f, 50f); b.floorHeight = 3f; }
                    break;
                default:
                    b.style = BuildingStyle.Villa; b.floors = 1; b.floorHeight = 3f; b.roof = RoofType.Gable; b.roofPitchDeg = 35f;
                    break;
            }
            return b;
        }

        void PlaceInfill(DistrictDef d)
        {
            if (d.style != DistrictStyle.Blocks && d.style != DistrictStyle.ModernResidential && d.style != DistrictStyle.NewCenter && d.style != DistrictStyle.Industrial)
                return;
            var rng = new Rng(Rng.StableHash(d.id + "infill") ^ _o.seed);
            V2 ax = V2.FromHeading(d.gridHeading), ac = new V2(ax.y, -ax.x);
            Mathx.PolygonBounds(d.polygon, out V2 mn, out V2 mx);
            V2 center = (mn + mx) * 0.5f;
            float ext = V2.Distance(mn, mx) * 0.6f;
            float stepA = d.style == DistrictStyle.Industrial ? 90f : 30f;
            float stepB = d.style == DistrictStyle.Industrial ? 80f : 54f;
            for (float a = -ext; a <= ext; a += stepA)
            {
                for (float b = -ext; b <= ext; b += stepB)
                {
                    if (rng.Value > d.density * _o.buildingDensity) continue;
                    V2 c = center + ax * a + ac * b + new V2(rng.Range(-4f, 4f), rng.Range(-4f, 4f));
                    if (!d.Contains(c)) continue;
                    float w, depth;
                    if (d.style == DistrictStyle.Industrial) { w = rng.Range(40f, 90f); depth = rng.Range(25f, 50f); }
                    else if (rng.Chance(0.2f)) { w = rng.Range(20f, 23f); depth = rng.Range(18f, 21f); }
                    else { w = rng.Range(38f, 66f); depth = rng.Range(11f, 13.5f); }
                    bool flip = rng.Chance(0.3f);
                    float yaw = (flip ? ax : ac).Heading + (rng.Chance(0.5f) ? Mathx.PI : 0f);
                    var box = new Obb2(c, w, depth, yaw);
                    float gap = d.style == DistrictStyle.Industrial ? 14f : 13f;
                    if (CanPlace(box, 5f, gap, d, 4.5f)) Add(MakeBuilding(d, box, rng, null));
                }
            }
        }

        void PlaceGarages(DistrictDef d)
        {
            var rng = new Rng(Rng.StableHash(d.id + "garages") ^ _o.seed);
            V2 ax = V2.FromHeading(d.gridHeading);
            int count = 0, target = Math.Max(3, (int)(Mathx.PolygonArea(d.polygon) / 90000f));
            for (int attempt = 0; attempt < 600 && count < target; attempt++)
            {
                Mathx.PolygonBounds(d.polygon, out V2 mn, out V2 mx);
                V2 c = new V2(rng.Range(mn.x, mx.x), rng.Range(mn.y, mx.y));
                if (!d.Contains(c)) continue;
                float w = rng.Range(18f, 48f);
                float yaw = ax.Heading + (rng.Chance(0.5f) ? Mathx.PI * 0.5f : 0f) + (rng.Chance(0.5f) ? Mathx.PI : 0f);
                var box = new Obb2(c, w, 6.2f, yaw);
                if (!CanPlace(box, 2.5f, 6f, d, 2.5f)) continue;
                Add(new BuildingSpec
                {
                    box = box, style = BuildingStyle.GarageRow, roof = RoofType.Flat, floors = 1, floorHeight = 2.6f,
                    seed = rng.NextSeed(), districtId = d.id, replaceable = true, variant = rng.Range(0, 4),
                });
                count++;
            }
        }

        // ================================================================== construction plots

        void FindConstructionPlots()
        {
            var rng = new Rng(_o.seed ^ 0xC0FFEE);
            int id = 0;
            // 1) Every garage row is a candidate (demolish the garages, build a block - very Brașov).
            foreach (var b in _city.buildings)
            {
                if (b.style != BuildingStyle.GarageRow) continue;
                var box = new Obb2(b.box.center, Math.Max(b.box.hw * 2f, 34f), 13f, b.box.yaw);
                var ignore = new List<int> { b.id };
                if (!InsideMap(box) || !RoadClear(box, 3f) || !BuildingsClear(box, 8f, ignore) || !ZonesClear(box)) continue;
                _city.plots.Add(new ConstructionPlot { id = id++, box = box, districtId = b.districtId, replacesBuilding = b.id, where = DescribePlot(box.center, b.districtId, true, rng) });
            }
            // 2) Leftover land in and around the estates.
            int attempts = 0;
            while (_city.plots.Count < 260 && attempts++ < 9000)
            {
                V2 p = new V2(rng.Range(-2800f, 3900f), rng.Range(-1300f, 2950f));
                var d = BrasovMap.DistrictAt(p);
                if (d != null && (d.style == DistrictStyle.OldTown || d.style == DistrictStyle.Park || d.style == DistrictStyle.Airport || d.style == DistrictStyle.Resort)) continue;
                if (d == null)
                {
                    // Only right at the edge of the city ("in the field past the last block").
                    bool nearCity = false;
                    foreach (var dd in BrasovMap.Districts)
                        if (dd.style != DistrictStyle.Park && Mathx.SignedDistanceToPolygon(p, dd.polygon) < 160f) { nearCity = true; break; }
                    if (!nearCity) continue;
                    if (BrasovMap.MountainFront(p.x) - p.y > -120f) continue;
                }
                float yaw = (d != null ? d.gridHeading : rng.Range(0f, Mathx.TAU)) + (rng.Chance(0.5f) ? Mathx.PI * 0.5f : 0f);
                bool tower = rng.Chance(0.25f);
                var box = new Obb2(p, tower ? 22f : rng.Range(32f, 60f), tower ? 20f : 13.5f, yaw);
                if (!InsideMap(box) || !ZonesClear(box) || !RoadClear(box, 5f) || !BuildingsClear(box, 10f) || !SlopeOk(box, 3.5f)) continue;
                bool overlapsPlot = false;
                foreach (var other in _city.plots)
                    if (Obb2.Overlap(other.box.Expanded(6f), box)) { overlapsPlot = true; break; }
                if (overlapsPlot) continue;
                _city.plots.Add(new ConstructionPlot { id = id++, box = box, districtId = d?.id, where = DescribePlot(p, d?.id, false, rng) });
            }
        }

        LocText DescribePlot(V2 p, string districtId, bool garages, Rng rng)
        {
            var d = districtId != null ? FindDistrict(districtId) : null;
            string dn = d != null ? d.name : BrasovMap.DistrictNameAt(p);
            var road = _city.ClosestRoad(p, out float dist, out _, true);
            string street = road != null ? road.name : "Calea București";
            float rail = DistanceToRoad("cale_ferata", p);

            if (garages)
            {
                return rng.Pick(
                    new LocText($"behind the old garages on {street}, {dn}", $"în spatele garajelor de pe {street}, {dn}"),
                    new LocText($"where the rusty garages of {dn} used to be", $"pe locul garajelor ruginite din {dn}"),
                    new LocText($"on the garage lot next to {street}", $"pe terenul garajelor de lângă {street}"));
            }
            if (rail < 180f)
                return rng.Pick(
                    new LocText($"right next to the railway, near {street}", $"chiar lângă calea ferată, aproape de {street}"),
                    new LocText($"on a strip of land squeezed between the railway and {street}", $"pe o fâșie de teren strânsă între calea ferată și {street}"));
            if (d == null)
                return rng.Pick(
                    new LocText($"in the field past the last block of {dn}", $"pe câmpul de după ultimul bloc din {dn}"),
                    new LocText($"on former farmland at the edge of {dn}", $"pe un fost teren agricol de la marginea cartierului {dn}"),
                    new LocText($"in the middle of nowhere off {street}", $"în mijlocul câmpului, la ieșire pe {street}"));
            if (d.style == DistrictStyle.Industrial)
                return rng.Pick(
                    new LocText($"in an old factory yard on {street}", $"în curtea unei foste fabrici de pe {street}"),
                    new LocText($"between two warehouses in {dn}", $"între două depozite din {dn}"));
            return rng.Pick(
                new LocText($"on the vacant lot by {street}, {dn}", $"pe terenul viran de lângă {street}, {dn}"),
                new LocText($"on the little green space between the blocks of {dn}", $"pe spațiul verde dintre blocurile din {dn}"),
                new LocText($"in place of the old playground on {street}", $"în locul vechiului loc de joacă de pe {street}"),
                new LocText($"in the parking lot behind {street}", $"în parcarea din spatele străzii {street}"),
                new LocText($"next to the gas station on {street}", $"lângă benzinăria de pe {street}"),
                new LocText($"on a plot nobody noticed in {dn}", $"pe un teren pe care nu-l observase nimeni, în {dn}"));
        }

        static DistrictDef FindDistrict(string id)
        {
            foreach (var d in BrasovMap.Districts) if (d.id == id) return d;
            return null;
        }

        float DistanceToRoad(string id, V2 p)
        {
            foreach (var r in _city.roads)
            {
                if (r.id != id) continue;
                float best = float.MaxValue;
                for (int k = 0; k < r.pts.Count - 1; k++) best = Math.Min(best, Mathx.DistancePointSegment(p, r.pts[k], r.pts[k + 1], out _));
                return best;
            }
            return float.MaxValue;
        }

        // ================================================================== POIs

        static readonly string[] NameParts =
        {
            "Coroana", "Tâmpa", "Bârsa", "Kronstadt", "Carpați", "Postăvarul", "Ciucaș", "Piatra Mare", "Aurora", "Transilvania",
            "Prietenia", "Bucegi", "Cerbul", "Corona", "Brădet", "Sânziana", "Lăcrămioara", "Diana", "Mioara", "Junii", "Strajă",
            "Șchei", "Cetate", "Hirscher", "Timpa", "Rozmarin", "Floare de Colț", "Ursul", "Vulturul", "Castanul",
        };

        void BuildPois()
        {
            foreach (var a in BrasovMap.AuthoredPois)
            {
                var spec = new PoiSpec { id = a.id, name = a.name, type = a.type, pos = a.position, yaw = a.yaw, authored = true };
                spec.districtId = BrasovMap.DistrictAt(a.position)?.id;
                spec.buildingId = NearestBuilding(a.position, 25f);
                _city.pois.Add(spec);
            }
            foreach (var s in BrasovMap.BusStops)
                _city.pois.Add(new PoiSpec { id = "stop_" + s.id, name = new LocText(s.name, s.name), type = PoiType.BusStop, pos = s.position, authored = true, districtId = BrasovMap.DistrictAt(s.position)?.id });

            var rng = new Rng(_o.seed ^ 0x9071);
            int n = 0;
            foreach (var b in _city.buildings)
            {
                if (!b.groundShops) continue;
                if (!rng.Chance(0.75f)) continue;
                PoiType t = PickShopType(b, rng);
                V2 front = b.box.ToWorld(new V2(rng.Range(-b.box.hw * 0.5f, b.box.hw * 0.5f), b.box.hd + 1.2f));
                var poi = new PoiSpec
                {
                    id = "gen_" + (n++), name = ShopName(t, rng), type = t, pos = front, yaw = b.box.yaw, districtId = b.districtId, buildingId = b.id,
                };
                b.poiIndex = _city.pois.Count;
                _city.pois.Add(poi);
            }
            // Every estate gets non-stops and a supermarket near a main road.
            foreach (var d in BrasovMap.Districts)
            {
                if (d.style != DistrictStyle.Blocks && d.style != DistrictStyle.ModernResidential) continue;
                int shops = 0;
                foreach (var b in _city.buildings)
                {
                    if (b.districtId != d.id || b.style != BuildingStyle.PanelBlock4 && b.style != BuildingStyle.PanelBlock10 && b.style != BuildingStyle.ModernBlock) continue;
                    if (b.poiIndex >= 0 || !rng.Chance(0.12f)) continue;
                    var t = shops % 4 == 0 ? PoiType.NonStop : shops % 4 == 1 ? PoiType.Supermarket : shops % 4 == 2 ? PoiType.Pharmacy : PoiType.FastFood;
                    b.groundShops = true;
                    b.poiIndex = _city.pois.Count;
                    _city.pois.Add(new PoiSpec
                    {
                        id = "gen_" + (n++), name = ShopName(t, rng), type = t, pos = b.box.ToWorld(new V2(0, b.box.hd + 1.2f)), yaw = b.box.yaw, districtId = d.id, buildingId = b.id,
                    });
                    if (++shops >= 8) break;
                }
            }
        }

        int NearestBuilding(V2 p, float maxDist)
        {
            int best = -1; float bd = maxDist;
            foreach (int id in _bHash.Query(p, maxDist + 40f))
            {
                var b = _city.buildings[id];
                float d = Math.Max(0f, V2.Distance(b.box.center, p) - Math.Min(b.box.hw, b.box.hd));
                if (d < bd) { bd = d; best = id; }
            }
            return best;
        }

        static PoiType PickShopType(BuildingSpec b, Rng rng)
        {
            bool oldTown = b.style == BuildingStyle.SaxonHouse || b.style == BuildingStyle.BaroqueHouse;
            var types = oldTown
                ? new[] { PoiType.Cafe, PoiType.Restaurant, PoiType.Shop, PoiType.ClothesShop, PoiType.Bar, PoiType.Pharmacy, PoiType.Bakery, PoiType.FastFood, PoiType.Bank }
                : new[] { PoiType.Shop, PoiType.Pharmacy, PoiType.BettingShop, PoiType.FastFood, PoiType.Cafe, PoiType.Bank, PoiType.PhoneShop, PoiType.Bakery, PoiType.NonStop };
            var weights = oldTown ? new[] { 4f, 3f, 2f, 2f, 2f, 1f, 1f, 1f, 0.6f } : new[] { 3f, 2f, 2f, 2f, 1.5f, 1f, 1f, 1f, 2f };
            return types[rng.PickWeighted(weights)];
        }

        static LocText ShopName(PoiType t, Rng rng)
        {
            string n = rng.Pick(NameParts);
            switch (t)
            {
                case PoiType.Cafe: return new LocText($"{n} Café", $"Cafeneaua {n}");
                case PoiType.Restaurant: return new LocText($"{n} Restaurant", $"Restaurantul {n}");
                case PoiType.Bar: return new LocText($"{n} Pub", $"Berăria {n}");
                case PoiType.Pharmacy: return new LocText($"{n} Pharmacy", $"Farmacia {n}");
                case PoiType.Bakery: return new LocText($"{n} Bakery", $"Patiseria {n}");
                case PoiType.FastFood: return rng.Chance(0.5f) ? new LocText($"{n} Shawarma", $"Shaormeria {n}") : new LocText($"{n} Grill", $"Mici & Grătar {n}");
                case PoiType.ClothesShop: return new LocText($"{n} Boutique", $"Butic {n}");
                case PoiType.Bank: return new LocText($"{n} Bank", $"Banca {n}");
                case PoiType.BettingShop: return new LocText($"{n} Bets", $"Pariuri {n}");
                case PoiType.PhoneShop: return new LocText($"{n} Phones", $"Telefoane {n}");
                case PoiType.NonStop: return new LocText($"Non-Stop {n}", $"Non-Stop {n}");
                case PoiType.Supermarket: return new LocText($"{n} Market", $"Market {n}");
                default: return new LocText($"{n} Shop", $"Magazinul {n}");
            }
        }

        // ================================================================== final heights

        void FinalizeBuildingHeights()
        {
            var hf = _city.heights;
            foreach (var b in _city.buildings) ComputeBase(hf, b);
            foreach (var b in _city.buildings) hf.CarveFootprint(b.box, b.baseY, 0.4f);
            foreach (var p in _city.pois) p.y = hf.Sample(p.pos);
        }

        public static void ComputeBase(HeightField hf, BuildingSpec b)
        {
            var c = b.box.Corners();
            float mx = hf.Sample(b.box.center), mn = mx;
            for (int i = 0; i < 4; i++)
            {
                float h = hf.Sample(c[i]);
                float hm = hf.Sample(V2.Lerp(c[i], c[(i + 1) % 4], 0.5f));
                mx = Math.Max(mx, Math.Max(h, hm));
                mn = Math.Min(mn, Math.Min(h, hm));
            }
            b.baseY = mx + 0.08f;
            b.minY = mn - 1.2f;
        }

        // ================================================================== props

        void PlaceProps()
        {
            var rng = new Rng(_o.seed ^ 0x7070);
            var hf = _city.heights;
            var propHash = new SpatialHash<int>(32f);

            bool FreeSpot(V2 p, float radius)
            {
                foreach (int id in _bHash.Query(p, radius + 60f))
                    if (_city.buildings[id].box.Expanded(radius).Contains(p)) return false;
                foreach (var (c, r) in _noBuildCircles)
                    if (V2.Distance(c, p) < Math.Min(r, 20f) * 0.5f) return false;
                return true;
            }

            void AddProp(PropSpec s)
            {
                s.y = hf.Sample(s.pos);
                propHash.Insert(s.pos, 1f, _city.props.Count);
                _city.props.Add(s);
            }

            foreach (var road in _city.roads)
            {
                if (road.cls == RoadClass.Trail || road.cls == RoadClass.Rail || road.cls == RoadClass.Narrow) continue;
                bool oldTown = road.cls == RoadClass.OldTownStreet || road.cls == RoadClass.Pedestrian;
                float lampStep = road.cls == RoadClass.Boulevard ? 30f : oldTown ? 24f : road.cls == RoadClass.Alley ? 42f : road.cls == RoadClass.MountainRoad ? 0f : road.cls == RoadClass.Runway ? 60f : 34f;
                float total = Mathx.PolylineLength(road.pts);
                if (lampStep > 0)
                {
                    int i = 0;
                    for (float s = lampStep * 0.5f; s < total; s += lampStep, i++)
                    {
                        V2 p = Mathx.PointAlong(road.pts, s, out V2 dir);
                        V2 n = new V2(dir.y, -dir.x);
                        bool both = road.cls == RoadClass.Boulevard || road.cls == RoadClass.Runway;
                        for (int side = -1; side <= 1; side += 2)
                        {
                            if (!both && side != (i % 2 == 0 ? 1 : -1)) continue;
                            float off = road.cls == RoadClass.Pedestrian ? road.halfWidth - 0.6f : road.halfWidth + road.sidewalk * 0.75f + 0.2f;
                            V2 lp = p + n * (off * side);
                            if (!FreeSpot(lp, 0.6f)) continue;
                            AddProp(new PropSpec(oldTown ? PropType.LampOld : PropType.LampModern, lp, (-n * side).Heading, 1f, road.cls == RoadClass.Boulevard ? 1 : 0));
                        }
                    }
                }
                // Street trees along boulevards.
                if (road.cls == RoadClass.Boulevard)
                {
                    for (float s = 7f; s < total; s += 14f)
                    {
                        V2 p = Mathx.PointAlong(road.pts, s, out V2 dir);
                        V2 n = new V2(dir.y, -dir.x);
                        for (int side = -1; side <= 1; side += 2)
                        {
                            V2 tp = p + n * ((road.halfWidth + road.sidewalk * 0.35f) * side);
                            if (FreeSpot(tp, 2f)) AddProp(new PropSpec(rng.Chance(0.7f) ? PropType.TreeLinden : PropType.TreeBirch, tp, rng.Range(0, Mathx.TAU), rng.Range(0.85f, 1.15f)));
                        }
                    }
                }
                // Benches and bins on pedestrian streets.
                if (road.cls == RoadClass.Pedestrian)
                {
                    for (float s = 12f; s < total; s += 26f)
                    {
                        V2 p = Mathx.PointAlong(road.pts, s, out V2 dir);
                        V2 n = new V2(dir.y, -dir.x);
                        AddProp(new PropSpec(PropType.Bench, p + n * (road.halfWidth - 1.2f), (-n).Heading));
                        AddProp(new PropSpec(PropType.Bin, p + n * (-road.halfWidth + 0.8f) + dir * 3f, n.Heading));
                    }
                }
                // Parked cars along alleys and streets in the estates.
                if (road.cls == RoadClass.Alley || (road.cls == RoadClass.Street && road.procedural))
                {
                    for (float s = 8f; s < total - 8f; s += rng.Range(5.2f, 9f))
                    {
                        if (!rng.Chance(0.55f)) { s += rng.Range(4f, 20f); continue; }
                        V2 p = Mathx.PointAlong(road.pts, s, out V2 dir);
                        V2 n = new V2(dir.y, -dir.x);
                        int side = rng.Chance(0.5f) ? 1 : -1;
                        V2 cp = p + n * ((road.halfWidth + 1.25f) * side);
                        if (!FreeSpot(cp, 1.6f)) continue;
                        AddProp(new PropSpec(PropType.ParkedCar, cp, (side > 0 ? dir : -dir).Heading, 1f, rng.Range(0, 64)));
                    }
                }
            }

            foreach (var s in BrasovMap.BusStops)
            {
                var road = _city.ClosestRoad(s.position, out float dist, out V2 closest, true);
                V2 n = (s.position - closest).Normalized;
                if (n.SqrLength < 0.1f) n = V2.Up;
                AddProp(new PropSpec(PropType.BusStop, s.position, (-n).Heading));
            }

            foreach (var j in _city.trafficLightJunctions)
            {
                for (int k = 0; k < 4; k++)
                {
                    V2 off = V2.FromHeading(k * Mathx.PI * 0.5f + Mathx.PI * 0.25f) * 11.5f;
                    AddProp(new PropSpec(PropType.TrafficLight, j + off, (-off).Heading + Mathx.PI * 0.25f, 1f, k));
                }
            }

            // Containers and playgrounds around the blocks (bears love the containers).
            foreach (var b in _city.buildings)
            {
                if (b.style != BuildingStyle.PanelBlock4 && b.style != BuildingStyle.PanelBlock10 && b.style != BuildingStyle.PointTower && b.style != BuildingStyle.ModernBlock) continue;
                V2 cp = b.box.ToWorld(new V2(b.box.hw + 3.5f, b.box.hd - 2f));
                if (FreeSpot(cp, 1.5f)) AddProp(new PropSpec(PropType.Container, cp, b.box.yaw, 1f, rng.Range(0, 3)));
                if (rng.Chance(0.12f))
                {
                    V2 pp = b.box.ToWorld(new V2(0, -b.box.hd - 14f));
                    if (FreeSpot(pp, 7f) && RoadClear(new Obb2(pp, 12, 10, b.box.yaw), 1f)) AddProp(new PropSpec(PropType.Playground, pp, b.box.yaw, 1f, rng.Range(0, 3)));
                }
                // A few trees in the courtyards.
                for (int t = 0; t < 3; t++)
                {
                    V2 tp = b.box.ToWorld(new V2(rng.Range(-b.box.hw, b.box.hw), -b.box.hd - rng.Range(5f, 13f)));
                    if (FreeSpot(tp, 2.5f) && RoadClear(new Obb2(tp, 2, 2, 0), 1.5f)) AddProp(new PropSpec(rng.Pick(PropType.TreeLinden, PropType.TreeBirch, PropType.TreeBeech, PropType.TreeSpruce), tp, rng.Range(0, Mathx.TAU), rng.Range(0.8f, 1.2f)));
                }
            }

            // Parks: trees, benches, a fountain in Central Park.
            foreach (var g in _city.grounds)
            {
                if (g.material != GroundMaterial.Grass) continue;
                Mathx.PolygonBounds(g.polygon, out V2 mn, out V2 mx);
                float area = (mx.x - mn.x) * (mx.y - mn.y);
                int n = (int)(area / 260f);
                for (int i = 0; i < n; i++)
                {
                    V2 p = new V2(rng.Range(mn.x, mx.x), rng.Range(mn.y, mx.y));
                    if (!Mathx.PointInPolygon(p, g.polygon)) continue;
                    if (V2.Distance(p, BrasovMap.LakeNoua) < BrasovMap.LakeRadius + 8f) continue;
                    if (!RoadClear(new Obb2(p, 2, 2, 0), 1f)) continue;
                    AddProp(new PropSpec(rng.Pick(PropType.TreeLinden, PropType.TreeBeech, PropType.TreeBirch, PropType.TreeSpruce, PropType.Bush), p, rng.Range(0, Mathx.TAU), rng.Range(0.8f, 1.3f)));
                }
                for (int i = 0; i < n / 8; i++)
                {
                    V2 p = new V2(rng.Range(mn.x, mx.x), rng.Range(mn.y, mx.y));
                    if (Mathx.PointInPolygon(p, g.polygon) && V2.Distance(p, BrasovMap.LakeNoua) > BrasovMap.LakeRadius + 4f)
                        AddProp(new PropSpec(PropType.Bench, p, rng.Range(0, Mathx.TAU)));
                }
            }
            AddProp(new PropSpec(PropType.Fountain, BrasovMap.OT(40, 10), 0, 1f));
            AddProp(new PropSpec(PropType.Fountain, BrasovMap.OT(170, 480), 0, 1.2f));
            AddProp(new PropSpec(PropType.Statue, new V2(-578, -610), 0, 1f, 0));

            // Rocks at Solomon's Rocks.
            var sr = BrasovMap.Landmark("solomon_rocks").position;
            for (int i = 0; i < 26; i++)
                AddProp(new PropSpec(PropType.Rock, sr + rng.InsideCircle(55f), rng.Range(0, Mathx.TAU), rng.Range(2f, 7f), rng.Range(0, 4)));

            // Ski lift pylons along the slopes.
            foreach (var slope in TerrainModel.SkiSlopes)
            {
                for (int k = 0; k < slope.Length - 1; k++)
                {
                    V2 dir = (slope[k + 1] - slope[k]).Normalized;
                    float len = V2.Distance(slope[k], slope[k + 1]);
                    for (float s = 0; s < len; s += 70f)
                        AddProp(new PropSpec(PropType.SkiLift, slope[k] + dir * s + new V2(dir.y, -dir.x) * 30f, dir.Heading));
                }
            }
        }

        void PlaceForests()
        {
            var hf = _city.heights;
            var t = _city.terrain;
            float spacing = 9.5f / Mathx.Sqrt(Math.Max(0.15f, _o.treeDensity));
            int nx = (int)(BrasovMap.Size / spacing), ny = nx;
            var results = new List<PropSpec>[ny];
            System.Threading.Tasks.Parallel.For(0, ny, j =>
            {
                var local = new List<PropSpec>();
                for (int i = 0; i < nx; i++)
                {
                    float jx = Rng.Hash01(i, j, 11) - 0.5f, jy = Rng.Hash01(i, j, 23) - 0.5f;
                    float x = BrasovMap.MinX + (i + 0.5f + jx * 0.9f) * spacing;
                    float y = BrasovMap.MinY + (j + 0.5f + jy * 0.9f) * spacing;
                    float h = hf.Sample(x, y);
                    float f = t.ForestDensity(x, y, h);
                    float r = Rng.Hash01(i, j, 37);
                    // Scattered single trees on the plain.
                    if (f < 0.05f && r > 0.004f) continue;
                    if (f >= 0.05f && r > f) continue;
                    float slope = hf.Slope(x, y);
                    if (slope > 1.4f) continue;
                    if (h < _city.lakeLevel + 0.6f && V2.Distance(new V2(x, y), BrasovMap.LakeNoua) < BrasovMap.LakeRadius * 1.3f) continue;
                    // Spruce higher up, beech lower down.
                    float spruceChance = Mathx.SmoothStep(120f, 520f, h) * 0.85f + 0.12f;
                    PropType type = Rng.Hash01(i, j, 51) < spruceChance ? PropType.TreeSpruce : (Rng.Hash01(i, j, 53) < 0.2f ? PropType.TreeBirch : PropType.TreeBeech);
                    float scale = 0.75f + Rng.Hash01(i, j, 61) * 0.6f;
                    local.Add(new PropSpec(type, new V2(x, y), Rng.Hash01(i, j, 71) * Mathx.TAU, scale) { y = h });
                }
                results[j] = local;
            });

            // Remove trees standing on roads or in buildings (sequential, uses the hashes).
            foreach (var list in results)
            {
                foreach (var p in list)
                {
                    bool blocked = false;
                    foreach (var (r, k) in _rHash.Query(p.pos, 6f))
                    {
                        var road = _city.roads[r];
                        if (Mathx.DistancePointSegment(p.pos, road.pts[k], road.pts[k + 1], out _) < road.OuterHalfWidth + 2.5f) { blocked = true; break; }
                    }
                    if (blocked) continue;
                    foreach (int id in _bHash.Query(p.pos, 60f))
                        if (_city.buildings[id].box.Expanded(3f).Contains(p.pos)) { blocked = true; break; }
                    if (blocked) continue;
                    foreach (var poly in _noBuild)
                        if (Mathx.PointInPolygon(p.pos, poly)) { blocked = true; break; }
                    if (!blocked) _city.props.Add(p);
                }
            }
        }
    }

    /// <summary>Simple uniform grid spatial hash.</summary>
    public sealed class SpatialHash<T>
    {
        readonly float _cell;
        readonly Dictionary<long, List<T>> _cells = new Dictionary<long, List<T>>();

        public SpatialHash(float cell) { _cell = cell; }

        static long Key(int x, int y) => ((long)x << 32) ^ (uint)y;

        public void Insert(V2 p, float radius, T item) => InsertBox(new V2(p.x - radius, p.y - radius), new V2(p.x + radius, p.y + radius), item);

        public void InsertBox(V2 min, V2 max, T item)
        {
            int x0 = (int)Math.Floor(min.x / _cell), x1 = (int)Math.Floor(max.x / _cell);
            int y0 = (int)Math.Floor(min.y / _cell), y1 = (int)Math.Floor(max.y / _cell);
            for (int y = y0; y <= y1; y++)
                for (int x = x0; x <= x1; x++)
                {
                    long k = Key(x, y);
                    if (!_cells.TryGetValue(k, out var l)) { l = new List<T>(4); _cells[k] = l; }
                    l.Add(item);
                }
        }

        /// <summary>Items whose cells overlap the query square. May contain duplicates' de-duplicated set.</summary>
        public IEnumerable<T> Query(V2 p, float radius)
        {
            int x0 = (int)Math.Floor((p.x - radius) / _cell), x1 = (int)Math.Floor((p.x + radius) / _cell);
            int y0 = (int)Math.Floor((p.y - radius) / _cell), y1 = (int)Math.Floor((p.y + radius) / _cell);
            var seen = new HashSet<T>();
            for (int y = y0; y <= y1; y++)
                for (int x = x0; x <= x1; x++)
                    if (_cells.TryGetValue(Key(x, y), out var l))
                        foreach (var item in l)
                            if (seen.Add(item)) yield return item;
        }
    }
}
