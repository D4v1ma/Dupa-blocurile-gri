using System;
using System.Collections.Generic;

namespace Brasov.World
{
    /// <summary>Oriented rectangle on the ground plane. "Forward" is the facade/front direction.</summary>
    [Serializable]
    public struct Obb2
    {
        public V2 center;
        /// <summary>Half extent along Right (width / 2).</summary>
        public float hw;
        /// <summary>Half extent along Forward (depth / 2).</summary>
        public float hd;
        /// <summary>Heading of Forward in radians (clockwise from north).</summary>
        public float yaw;

        public Obb2(V2 c, float width, float depth, float yaw)
        {
            center = c; hw = width * 0.5f; hd = depth * 0.5f; this.yaw = yaw;
        }

        public V2 Forward => V2.FromHeading(yaw);
        public V2 Right { get { var f = Forward; return new V2(f.y, -f.x); } }

        public void Corners(V2[] dst)
        {
            V2 f = Forward, r = new V2(f.y, -f.x);
            dst[0] = center - r * hw - f * hd;
            dst[1] = center + r * hw - f * hd;
            dst[2] = center + r * hw + f * hd;
            dst[3] = center - r * hw + f * hd;
        }

        public V2[] Corners()
        {
            var c = new V2[4];
            Corners(c);
            return c;
        }

        public float BoundingRadius => Mathx.Sqrt(hw * hw + hd * hd);

        public Obb2 Expanded(float m) => new Obb2(center, (hw + m) * 2f, (hd + m) * 2f, yaw);

        public bool Contains(V2 p)
        {
            V2 d = p - center;
            V2 f = Forward, r = new V2(f.y, -f.x);
            return Math.Abs(V2.Dot(d, r)) <= hw && Math.Abs(V2.Dot(d, f)) <= hd;
        }

        /// <summary>Local coordinates: x along Right, y along Forward.</summary>
        public V2 ToLocal(V2 p)
        {
            V2 d = p - center;
            V2 f = Forward, r = new V2(f.y, -f.x);
            return new V2(V2.Dot(d, r), V2.Dot(d, f));
        }

        public V2 ToWorld(V2 local)
        {
            V2 f = Forward, r = new V2(f.y, -f.x);
            return center + r * local.x + f * local.y;
        }

        public static bool Overlap(in Obb2 a, in Obb2 b)
        {
            float dist = V2.Distance(a.center, b.center);
            if (dist > a.BoundingRadius + b.BoundingRadius) return false;
            V2 af = a.Forward, ar = new V2(af.y, -af.x);
            V2 bf = b.Forward, br = new V2(bf.y, -bf.x);
            V2 d = b.center - a.center;
            return !Separated(ar, d, a, ar, af, b, br, bf) && !Separated(af, d, a, ar, af, b, br, bf)
                && !Separated(br, d, a, ar, af, b, br, bf) && !Separated(bf, d, a, ar, af, b, br, bf);
        }

        static bool Separated(V2 axis, V2 d, in Obb2 a, V2 ar, V2 af, in Obb2 b, V2 br, V2 bf)
        {
            float ra = a.hw * Math.Abs(V2.Dot(ar, axis)) + a.hd * Math.Abs(V2.Dot(af, axis));
            float rb = b.hw * Math.Abs(V2.Dot(br, axis)) + b.hd * Math.Abs(V2.Dot(bf, axis));
            return Math.Abs(V2.Dot(d, axis)) > ra + rb;
        }

        /// <summary>Minimum distance between the rectangle and a segment (0 when they touch).</summary>
        public float DistanceToSegment(V2 s0, V2 s1)
        {
            // Work in local space so the box is axis aligned.
            V2 a = ToLocal(s0), b = ToLocal(s1);
            if (SegmentIntersectsBox(a, b, hw, hd)) return 0f;
            float best = Math.Min(PointBoxDistance(a, hw, hd), PointBoxDistance(b, hw, hd));
            V2 c0 = new V2(-hw, -hd), c1 = new V2(hw, -hd), c2 = new V2(hw, hd), c3 = new V2(-hw, hd);
            best = Math.Min(best, Mathx.DistancePointSegment(c0, a, b, out _));
            best = Math.Min(best, Mathx.DistancePointSegment(c1, a, b, out _));
            best = Math.Min(best, Mathx.DistancePointSegment(c2, a, b, out _));
            best = Math.Min(best, Mathx.DistancePointSegment(c3, a, b, out _));
            return best;
        }

        static float PointBoxDistance(V2 p, float hx, float hy)
        {
            float dx = Math.Max(Math.Abs(p.x) - hx, 0f), dy = Math.Max(Math.Abs(p.y) - hy, 0f);
            return Mathx.Sqrt(dx * dx + dy * dy);
        }

        static bool SegmentIntersectsBox(V2 a, V2 b, float hx, float hy)
        {
            // Liang-Barsky clipping.
            float t0 = 0, t1 = 1;
            float dx = b.x - a.x, dy = b.y - a.y;
            if (!Clip(-dx, a.x + hx, ref t0, ref t1)) return false;
            if (!Clip(dx, hx - a.x, ref t0, ref t1)) return false;
            if (!Clip(-dy, a.y + hy, ref t0, ref t1)) return false;
            if (!Clip(dy, hy - a.y, ref t0, ref t1)) return false;
            return true;
        }

        static bool Clip(float p, float q, ref float t0, ref float t1)
        {
            if (Math.Abs(p) < 1e-9f) return q >= 0;
            float r = q / p;
            if (p < 0) { if (r > t1) return false; if (r > t0) t0 = r; }
            else { if (r < t0) return false; if (r < t1) t1 = r; }
            return true;
        }
    }

    public enum BuildingStyle
    {
        SaxonHouse,
        BaroqueHouse,
        ScheiHouse,
        PanelBlock4,
        PanelBlock10,
        PointTower,
        ModernBlock,
        OfficeGlass,
        Villa,
        IndustrialHall,
        Warehouse,
        Chalet,
        Hotel,
        Kiosk,
        GarageRow,
        Church,
        ShopPavilion,
        Townhouse,
    }

    public enum RoofType { Flat, Gable, Hip, Mansard, Sawtooth, Pyramid }

    [Serializable]
    public class BuildingSpec
    {
        public int id;
        public Obb2 box;
        public BuildingStyle style;
        public RoofType roof;
        public int floors;
        public float floorHeight;
        public float roofPitchDeg;
        public int wallTint;
        public int roofTint;
        public int variant;
        public int seed;
        public bool groundShops;
        public string districtId;
        public float baseY;
        public float minY;
        public int poiIndex = -1;
        /// <summary>Garages and similar can be demolished by the construction planner.</summary>
        public bool replaceable;
        /// <summary>Number of staircases / entrances on the front facade.</summary>
        public int entrances = 1;
        /// <summary>True for buildings spawned by the new-construction system (rendered individually).</summary>
        public bool isNew;
        /// <summary>Construction stage 0..3 (3 = finished). Only meaningful when isNew.</summary>
        public int stage = 3;

        public float Height => floors * floorHeight + (roof == RoofType.Flat ? 1.2f : Math.Min(box.hw, box.hd) * (float)Math.Tan(roofPitchDeg * Mathx.Deg2Rad));
        public float WallHeight => floors * floorHeight;
        public bool IsResidential =>
            style == BuildingStyle.PanelBlock4 || style == BuildingStyle.PanelBlock10 || style == BuildingStyle.PointTower ||
            style == BuildingStyle.ModernBlock || style == BuildingStyle.Villa || style == BuildingStyle.SaxonHouse ||
            style == BuildingStyle.BaroqueHouse || style == BuildingStyle.ScheiHouse || style == BuildingStyle.Townhouse ||
            style == BuildingStyle.Chalet;

        public BuildingSpec Clone() => (BuildingSpec)MemberwiseClone();
    }

    public enum PropType
    {
        TreeSpruce,
        TreeBeech,
        TreeLinden,
        TreeBirch,
        Bush,
        LampModern,
        LampOld,
        Bench,
        Bin,
        BusStop,
        TrafficLight,
        Container,
        Playground,
        ParkedCar,
        Fountain,
        Rock,
        Billboard,
        Statue,
        SkiLift,
        PowerPole,
    }

    [Serializable]
    public struct PropSpec
    {
        public PropType type;
        public V2 pos;
        public float yaw;
        public float scale;
        public int variant;
        public float y;

        public PropSpec(PropType t, V2 p, float yaw, float scale = 1f, int variant = 0)
        {
            type = t; pos = p; this.yaw = yaw; this.scale = scale; this.variant = variant; y = 0;
        }

        public bool IsTree => type <= PropType.Bush;
    }

    /// <summary>A road ready for meshing: smoothed centre line + widths.</summary>
    [Serializable]
    public class RoadPath
    {
        public string id;
        public string name;
        public RoadClass cls;
        public List<V2> pts = new List<V2>();
        public float[] heights;
        /// <summary>Half width of the drivable/paved surface.</summary>
        public float halfWidth;
        /// <summary>Sidewalk width on each side (0 = none).</summary>
        public float sidewalk;
        public bool procedural;
        public string districtId;

        public float OuterHalfWidth => halfWidth + sidewalk;
        public bool AllowsCars => cls != RoadClass.Pedestrian && cls != RoadClass.Trail && cls != RoadClass.Narrow && cls != RoadClass.Rail && cls != RoadClass.Runway;
        public int LanesPerDirection => cls == RoadClass.Boulevard || cls == RoadClass.Highway ? 2 : 1;

        public static void Widths(RoadClass c, out float half, out float sidewalk)
        {
            switch (c)
            {
                case RoadClass.Highway: half = 7.5f; sidewalk = 0f; break;
                case RoadClass.Boulevard: half = 7f; sidewalk = 4f; break;
                case RoadClass.Street: half = 3.6f; sidewalk = 2.4f; break;
                case RoadClass.OldTownStreet: half = 3f; sidewalk = 1.6f; break;
                case RoadClass.Pedestrian: half = 5f; sidewalk = 0f; break;
                case RoadClass.Alley: half = 2.8f; sidewalk = 1f; break;
                case RoadClass.MountainRoad: half = 3.5f; sidewalk = 0.8f; break;
                case RoadClass.Trail: half = 1.1f; sidewalk = 0f; break;
                case RoadClass.Narrow: half = 0.7f; sidewalk = 0f; break;
                case RoadClass.Runway: half = 22f; sidewalk = 4f; break;
                case RoadClass.Rail: half = 3f; sidewalk = 1.5f; break;
                default: half = 3.5f; sidewalk = 2f; break;
            }
        }
    }

    public enum GroundMaterial { Cobblestone, Pavers, Concrete, Grass, Gravel, Water }

    [Serializable]
    public class GroundArea
    {
        public string id;
        public LocText name;
        public GroundMaterial material;
        public List<V2> polygon = new List<V2>();
        public float lift = 0.06f;
    }

    /// <summary>A place where the construction planner may put a new building.</summary>
    [Serializable]
    public class ConstructionPlot
    {
        public int id;
        public Obb2 box;
        public string districtId;
        public LocText where;
        public int replacesBuilding = -1;
        public bool unimportant = true;
    }

    [Serializable]
    public class PoiSpec
    {
        public string id;
        public LocText name;
        public PoiType type;
        public V2 pos;
        public float yaw;
        public string districtId;
        public int buildingId = -1;
        public bool authored;
        public float y;
    }
}
