using System;
using Brasov.World;

namespace Brasov.Gfx
{
    /// <summary>
    /// Meshes for street furniture and vegetation. Each prop type is built once per LOD in local space
    /// (origin at the base, +z forward) and drawn with GPU instancing by the runtime.
    /// </summary>
    public static class PropMesher
    {
        public const int LodCount = 3;

        /// <summary>Distance (m) up to which each LOD is used. Trees get three LODs, small props two.</summary>
        public static float LodDistance(PropType t, int lod)
        {
            bool tree = t <= PropType.Bush;
            if (tree) return lod == 0 ? 90f : lod == 1 ? 420f : 2600f;
            switch (t)
            {
                case PropType.SkiLift:
                case PropType.PowerPole:
                case PropType.Billboard:
                case PropType.Statue:
                    return lod == 0 ? 300f : 1500f;
                case PropType.ParkedCar:
                    return lod == 0 ? 120f : 600f;
                default:
                    return lod == 0 ? 110f : 380f;
            }
        }

        public static int Lods(PropType t) => t <= PropType.Bush ? 3 : 2;

        /// <summary>Number of mesh variants per prop type (trees and cars vary shape).</summary>
        public static int Variants(PropType t)
        {
            switch (t)
            {
                case PropType.TreeSpruce:
                case PropType.TreeBeech:
                case PropType.TreeLinden:
                case PropType.TreeBirch:
                    return 3;
                case PropType.ParkedCar: return VehicleMesher.BodyCount;
                case PropType.Rock: return 3;
                default: return 1;
            }
        }

        public static MeshData Build(PropType t, int variant, int lod)
        {
            var m = new MeshData(512) { name = $"{t}_{variant}_{lod}" };
            switch (t)
            {
                case PropType.TreeSpruce: Spruce(m, variant, lod); break;
                case PropType.TreeBeech: Broadleaf(m, variant, lod, 1.0f, 0.55f, MatId.Make(MatSlot.Leaves, 0)); break;
                case PropType.TreeLinden: Broadleaf(m, variant + 10, lod, 0.85f, 0.7f, MatId.Make(MatSlot.Leaves, 1)); break;
                case PropType.TreeBirch: Birch(m, variant, lod); break;
                case PropType.Bush: m.Blob(MatId.Make(MatSlot.Leaves, 2), new V3(0, 0.6f, 0), new V3(1.1f, 0.75f, 1.1f), 5, 0.25f, 1.5f, lod == 0 ? 2 : 1); break;
                case PropType.LampModern: LampModern(m, lod); break;
                case PropType.LampOld: LampOld(m, lod); break;
                case PropType.Bench: Bench(m, lod); break;
                case PropType.Bin: Bin(m, lod); break;
                case PropType.BusStop: BusStop(m, lod); break;
                case PropType.TrafficLight: TrafficLight(m, lod); break;
                case PropType.Container: Container(m, lod); break;
                case PropType.Playground: Playground(m, lod); break;
                case PropType.ParkedCar: VehicleMesher.Body(m, (VehicleBody)(variant % VehicleMesher.BodyCount), lod, -1, true); break;
                case PropType.Fountain: Fountain(m, lod); break;
                case PropType.Rock: m.Blob(MatId.Make(MatSlot.Rock), new V3(0, 0.4f, 0), new V3(1.4f + variant * 0.3f, 0.9f, 1.1f), 11 + variant, 0.27f, 2f, lod == 0 ? 2 : 1); break;
                case PropType.Billboard: Billboard(m, lod); break;
                case PropType.Statue: Statue(m, lod); break;
                case PropType.SkiLift: SkiLiftPylon(m, lod); break;
                case PropType.PowerPole: PowerPole(m, lod); break;
            }
            m.Compact();
            return m;
        }

        // ------------------------------------------------------------------ trees

        static void Spruce(MeshData m, int variant, int lod)
        {
            // Carpathian spruce (molid): tall, narrow, drooping tiers.
            var rng = new Rng(4100 + variant);
            float height = 22f + variant * 3f;
            int bark = MatId.Make(MatSlot.Bark), needles = MatId.Make(MatSlot.Needles);
            if (lod == 2)
            {
                m.Cylinder(bark, V3.Zero, 0.35f, 2.5f, 4, false);
                m.Cylinder(needles, new V3(0, 2f, 0), 3.0f, height - 2f, 6, false, 0f);
                return;
            }
            m.Cylinder(bark, V3.Zero, 0.42f, height * 0.85f, lod == 0 ? 8 : 5, false, 0.08f, false, 1.5f);
            int tiers = lod == 0 ? 9 : 4;
            float bottom = 2.2f;
            for (int i = 0; i < tiers; i++)
            {
                float t = i / (float)tiers;
                float y0 = bottom + (height - bottom) * t * 0.92f;
                float tierH = (height - bottom) / tiers * 1.7f;
                float r = Mathx.Lerp(3.4f, 0.6f, Mathx.Pow(t, 0.9f)) * rng.Range(0.88f, 1.1f);
                int seg = lod == 0 ? 9 : 6;
                // Drooping skirt: a cone that hangs below its attachment point.
                m.Cylinder(needles, new V3(rng.Range(-0.1f, 0.1f), y0 - tierH * 0.15f, rng.Range(-0.1f, 0.1f)), r, tierH, seg, false, r * 0.12f, true, 1.5f);
            }
            m.Cylinder(needles, new V3(0, height - 2.5f, 0), 0.7f, 3f, 6, false, 0f);
        }

        static void Broadleaf(MeshData m, int variant, int lod, float shape, float spread, int leafMat)
        {
            // Beech and lime trees: a trunk splitting into limbs that carry clustered crowns.
            var rng = new Rng(5200 + variant * 7);
            int bark = MatId.Make(MatSlot.Bark);
            float h = 15f + (variant % 3) * 3f;
            float crownR = h * 0.32f * (0.8f + spread * 0.4f);
            if (lod == 2)
            {
                m.Cylinder(bark, V3.Zero, 0.4f, h * 0.45f, 4, false);
                m.Blob(leafMat, new V3(0, h * 0.62f, 0), new V3(crownR, h * 0.35f * shape, crownR), variant, 0.15f, 3f, 0);
                return;
            }
            float trunkTop = h * 0.4f;
            m.Tube(bark, V3.Zero, new V3(0, trunkTop, 0), 0.45f, 0.32f, lod == 0 ? 8 : 5);
            int limbs = lod == 0 ? 5 : 3;
            for (int i = 0; i < limbs; i++)
            {
                float a = i / (float)limbs * Mathx.TAU + rng.Range(-0.4f, 0.4f);
                var dir = new V3(Mathx.Sin(a) * spread, 1f, Mathx.Cos(a) * spread).Normalized;
                var start = new V3(0, trunkTop * rng.Range(0.85f, 1f), 0);
                var end = start + dir * h * rng.Range(0.32f, 0.42f);
                m.Tube(bark, start, end, 0.22f, 0.08f, lod == 0 ? 6 : 4);
                int clusters = lod == 0 ? 2 : 1;
                for (int k = 0; k < clusters; k++)
                {
                    var c = V3.Lerp(start, end, 0.75f + k * 0.25f) + new V3(rng.Range(-1f, 1f), rng.Range(0f, 1.2f), rng.Range(-1f, 1f));
                    float r = crownR * rng.Range(0.45f, 0.62f);
                    m.Blob(leafMat, c, new V3(r, r * 0.8f * shape, r), variant * 31 + i * 7 + k, 0.28f, 2f, lod == 0 ? 2 : 1);
                }
            }
            m.Blob(leafMat, new V3(0, h * 0.72f, 0), new V3(crownR * 0.7f, crownR * 0.6f * shape, crownR * 0.7f), variant + 99, 0.25f, 2f, lod == 0 ? 2 : 1);
        }

        static void Birch(MeshData m, int variant, int lod)
        {
            var rng = new Rng(6300 + variant);
            int bark = MatId.Make(MatSlot.Plaster, Palette.OldTownBase + 10); // white bark
            int leaves = MatId.Make(MatSlot.Leaves, 3);
            float h = 13f + variant * 2f;
            if (lod == 2)
            {
                m.Cylinder(bark, V3.Zero, 0.2f, h * 0.5f, 4, false);
                m.Blob(leaves, new V3(0, h * 0.68f, 0), new V3(2.2f, h * 0.3f, 2.2f), variant, 0.2f, 2f, 0);
                return;
            }
            var lean = new V3(rng.Range(-0.6f, 0.6f), h * 0.9f, rng.Range(-0.6f, 0.6f));
            m.Tube(bark, V3.Zero, lean, 0.2f, 0.06f, lod == 0 ? 7 : 4);
            int clusters = lod == 0 ? 5 : 3;
            for (int i = 0; i < clusters; i++)
            {
                float t = 0.45f + i / (float)clusters * 0.5f;
                var c = lean * t + new V3(rng.Range(-1.3f, 1.3f), 0, rng.Range(-1.3f, 1.3f));
                m.Blob(leaves, c, new V3(1.7f, 2.3f, 1.7f) * rng.Range(0.75f, 1.1f), variant * 13 + i, 0.3f, 2f, lod == 0 ? 2 : 1);
            }
        }

        // ------------------------------------------------------------------ street furniture

        static void LampModern(MeshData m, int lod)
        {
            int pole = MatId.Make(MatSlot.DarkMetal);
            int seg = lod == 0 ? 8 : 4;
            m.Cylinder(pole, V3.Zero, 0.12f, 0.6f, seg, false);
            m.Tube(pole, new V3(0, 0.5f, 0), new V3(0, 8.6f, 0), 0.09f, 0.06f, seg);
            m.Tube(pole, new V3(0, 8.5f, 0), new V3(0, 8.9f, 1.6f), 0.05f, 0.05f, seg);
            m.Box(pole, new V3(0, 8.75f, 1.9f), new V3(0.35f, 0.16f, 0.8f), 0f, 1f, true);
            m.Box(MatId.Make(MatSlot.LampGlow), new V3(0, 8.72f, 1.9f), new V3(0.3f, 0.03f, 0.7f), 0f, 1f, true, false);
        }

        /// <summary>Height of the light source in local space (for the runtime's street light pool).</summary>
        public static V3 LampLightOffset(PropType t) => t == PropType.LampOld ? new V3(0, 3.7f, 0) : new V3(0, 8.6f, 1.9f);

        static void LampOld(MeshData m, int lod)
        {
            // Historic cast-iron lantern of the old town.
            int iron = MatId.Make(MatSlot.DarkMetal);
            int seg = lod == 0 ? 8 : 5;
            m.Cylinder(iron, V3.Zero, 0.2f, 0.5f, seg, true, 0.12f);
            m.Tube(iron, new V3(0, 0.5f, 0), new V3(0, 3.3f, 0), 0.07f, 0.05f, seg);
            m.Cylinder(iron, new V3(0, 3.3f, 0), 0.12f, 0.12f, seg, true, 0.18f);
            m.Cylinder(MatId.Make(MatSlot.LampGlow), new V3(0, 3.42f, 0), 0.18f, 0.55f, 6, false, 0.24f);
            m.Cylinder(iron, new V3(0, 3.97f, 0), 0.28f, 0.25f, 6, true, 0.02f);
        }

        static void Bench(MeshData m, int lod)
        {
            int wood = MatId.Make(MatSlot.Wood), iron = MatId.Make(MatSlot.DarkMetal);
            for (int i = 0; i < (lod == 0 ? 3 : 1); i++)
                m.Box(wood, new V3(0, 0.44f, -0.15f + i * 0.15f), new V3(1.8f, 0.04f, lod == 0 ? 0.12f : 0.45f), 0, 1f, true);
            for (int i = 0; i < (lod == 0 ? 2 : 1); i++)
                m.OrientedBox(wood, new V3(0, 0.72f + i * 0.17f, -0.3f - i * 0.03f), V3.Right, new V3(0, 0.97f, -0.24f).Normalized, new V3(0, 0.24f, 0.97f).Normalized, 0.9f, 0.06f, 0.02f);
            foreach (float x in new[] { -0.75f, 0.75f })
            {
                m.Box(iron, new V3(x, 0, 0), new V3(0.06f, 0.44f, 0.5f), 0, 1f);
                m.OrientedBox(iron, new V3(x, 0.7f, -0.3f), V3.Right, new V3(0, 0.97f, -0.24f).Normalized, new V3(0, 0.24f, 0.97f).Normalized, 0.03f, 0.3f, 0.03f);
            }
        }

        static void Bin(MeshData m, int lod)
        {
            int metal = MatId.Make(MatSlot.DarkMetal);
            m.Cylinder(metal, V3.Zero, 0.04f, 0.9f, 4, false);
            m.Cylinder(MatId.Make(MatSlot.Plastic), new V3(0, 0.35f, 0.2f), 0.2f, 0.55f, lod == 0 ? 10 : 6, true, 0.22f);
        }

        static void BusStop(MeshData m, int lod)
        {
            // Glass shelter with a timetable and an advertising panel, like the RAT Brașov stops.
            int metal = MatId.Make(MatSlot.DarkMetal), glass = MatId.Make(MatSlot.CarGlass);
            float w = 4.2f, d = 1.6f, h = 2.5f;
            foreach (float x in new[] { -w * 0.5f, w * 0.5f })
                foreach (float z in new[] { -d * 0.5f, d * 0.5f })
                    m.Box(metal, new V3(x, 0, z), new V3(0.08f, h, 0.08f), 0, 1f);
            m.Box(metal, new V3(0, h, 0), new V3(w + 0.3f, 0.12f, d + 0.3f), 0, 1f, true);
            m.QuadDouble(glass, new V3(-w * 0.5f, 0.15f, -d * 0.5f), new V3(w * 0.5f, 0.15f, -d * 0.5f), new V3(w * 0.5f, h - 0.1f, -d * 0.5f), new V3(-w * 0.5f, h - 0.1f, -d * 0.5f), 1f);
            m.Box(MatId.Make(MatSlot.BillboardAd), new V3(w * 0.5f, 0.2f, 0), new V3(0.12f, 1.8f, d * 0.9f), 0, 1f, false);
            m.Box(MatId.Make(MatSlot.Wood), new V3(0, 0.45f, -d * 0.3f), new V3(w * 0.7f, 0.05f, 0.4f), 0, 1f, true);
            m.Tube(metal, new V3(-w * 0.5f - 0.6f, 0, d * 0.5f), new V3(-w * 0.5f - 0.6f, 2.6f, d * 0.5f), 0.04f, 0.04f, 6);
            m.Box(MatId.Make(MatSlot.Sign), new V3(-w * 0.5f - 0.6f, 2.3f, d * 0.5f), new V3(0.04f, 0.45f, 0.45f), 0, 1f, true);
        }

        static void TrafficLight(MeshData m, int lod)
        {
            int metal = MatId.Make(MatSlot.DarkMetal);
            m.Tube(metal, V3.Zero, new V3(0, 3.6f, 0), 0.07f, 0.06f, lod == 0 ? 8 : 4);
            m.Box(metal, new V3(0, 2.5f, 0.12f), new V3(0.32f, 0.95f, 0.22f), 0, 1f, true);
            if (lod == 0)
            {
                // Lens discs: red, amber, green (the runtime swaps emission per phase via material variants).
                for (int i = 0; i < 3; i++)
                {
                    var c = new V3(0, 3.27f - i * 0.3f, 0.235f);
                    m.Tube(MatId.Make(MatSlot.Emissive, 10 + i), c, c + new V3(0, 0, 0.01f), 0.1f, 0.1f, 10, true);
                }
            }
        }

        public static V3 TrafficLampOffset(int phase) => new V3(0, 3.27f - phase * 0.3f, 0.245f);

        static void Container(MeshData m, int lod)
        {
            // 1.1 m³ wheeled waste container behind the blocks.
            int body = MatId.Make(MatSlot.Plastic, 1);
            m.Box(body, new V3(0, 0.25f, 0), new V3(1.37f, 1.0f, 1.1f), 0, 1f, true);
            m.Box(body, new V3(0, 1.25f, 0.02f), new V3(1.42f, 0.08f, 1.16f), 0, 1f, true);
            if (lod == 0)
                foreach (float x in new[] { -0.55f, 0.55f })
                    foreach (float z in new[] { -0.42f, 0.42f })
                        m.Cylinder(MatId.Make(MatSlot.Tire), new V3(x, 0, z), 0.12f, 0.25f, 6, true);
        }

        static void Playground(MeshData m, int lod)
        {
            int metal = MatId.Make(MatSlot.Metal), wood = MatId.Make(MatSlot.PaintedWood, 3), plastic = MatId.Make(MatSlot.Plastic, 2);
            // Swing set.
            m.Tube(metal, new V3(-2f, 0, -0.8f), new V3(-2f, 2.4f, 0), 0.05f, 0.05f, 6);
            m.Tube(metal, new V3(-2f, 0, 0.8f), new V3(-2f, 2.4f, 0), 0.05f, 0.05f, 6);
            m.Tube(metal, new V3(2f, 0, -0.8f), new V3(2f, 2.4f, 0), 0.05f, 0.05f, 6);
            m.Tube(metal, new V3(2f, 0, 0.8f), new V3(2f, 2.4f, 0), 0.05f, 0.05f, 6);
            m.Tube(metal, new V3(-2f, 2.4f, 0), new V3(2f, 2.4f, 0), 0.05f, 0.05f, 6);
            foreach (float x in new[] { -0.9f, 0.9f })
            {
                if (lod == 0)
                {
                    m.Tube(metal, new V3(x - 0.25f, 2.4f, 0), new V3(x - 0.25f, 0.55f, 0), 0.01f, 0.01f, 3);
                    m.Tube(metal, new V3(x + 0.25f, 2.4f, 0), new V3(x + 0.25f, 0.55f, 0), 0.01f, 0.01f, 3);
                }
                m.Box(wood, new V3(x, 0.5f, 0), new V3(0.6f, 0.05f, 0.25f), 0, 1f, true);
            }
            // Slide tower.
            m.Box(wood, new V3(4.5f, 0, 0), new V3(1.4f, 1.5f, 1.4f), 0, 1f);
            m.Box(plastic, new V3(4.5f, 1.5f, 0), new V3(1.5f, 0.08f, 1.5f), 0, 1f, true);
            m.OrientedBox(plastic, new V3(4.5f, 0.8f, 1.9f), V3.Right, new V3(0, 0.6f, 0.8f).Normalized, new V3(0, -0.8f, 0.6f).Normalized, 0.4f, 1.6f, 0.05f);
            if (lod == 0) m.Box(MatId.Make(MatSlot.Gravel), new V3(1.2f, 0, 0), new V3(9f, 0.06f, 4f), 0, 2f);
        }

        static void Fountain(MeshData m, int lod)
        {
            int stone = MatId.Make(MatSlot.Stone);
            int seg = lod == 0 ? 24 : 12;
            m.Cylinder(stone, V3.Zero, 5f, 0.6f, seg, false);
            m.Cylinder(stone, V3.Zero, 4.6f, 0.6f, seg, false);
            m.Disc(MatId.Make(MatSlot.Water), new V3(0, 0.45f, 0), 4.6f, seg, true, 3f);
            m.Cylinder(stone, new V3(0, 0, 0), 0.6f, 1.6f, seg / 2, true, 0.4f);
            m.Cylinder(stone, new V3(0, 1.6f, 0), 1.3f, 0.25f, seg / 2, true, 1.4f);
        }

        static void Billboard(MeshData m, int lod)
        {
            int metal = MatId.Make(MatSlot.DarkMetal);
            m.Tube(metal, V3.Zero, new V3(0, 6f, 0), 0.3f, 0.25f, lod == 0 ? 10 : 6);
            m.Box(metal, new V3(0, 6f, 0), new V3(12.2f, 4.2f, 0.5f), 0, 1f, true);
            m.Quad(MatId.Make(MatSlot.BillboardAd), new V3(-6f, 6.1f, 0.26f), new V3(6f, 6.1f, 0.26f), new V3(6f, 10.1f, 0.26f), new V3(-6f, 10.1f, 0.26f), new V2(1, 0), new V2(0, 0), new V2(0, 1), new V2(1, 1));
        }

        static void Statue(MeshData m, int lod)
        {
            // A plinth with a bronze figure (generic monument; see the landmark builder for named statues).
            int stone = MatId.Make(MatSlot.Stone), bronze = MatId.Make(MatSlot.DarkMetal, 1);
            m.Box(stone, V3.Zero, new V3(2.4f, 2.6f, 2.4f), 0, 2f, false);
            m.Box(stone, new V3(0, 2.6f, 0), new V3(2.8f, 0.3f, 2.8f), 0, 2f);
            CharacterMesher.StatueFigure(m, new V3(0, 2.9f, 0), 1.25f, bronze, lod);
        }

        static void SkiLiftPylon(MeshData m, int lod)
        {
            int metal = MatId.Make(MatSlot.Metal);
            m.Tube(metal, V3.Zero, new V3(0, 11f, 0), 0.35f, 0.28f, lod == 0 ? 10 : 6);
            m.Box(metal, new V3(0, 11f, 0), new V3(5.4f, 0.35f, 0.4f), 0, 1f, true);
            foreach (float x in new[] { -2.5f, 2.5f })
                m.Box(MatId.Make(MatSlot.DarkMetal), new V3(x, 10.6f, 0), new V3(0.3f, 0.4f, 1.6f), 0, 1f, true);
        }

        static void PowerPole(MeshData m, int lod)
        {
            int conc = MatId.Make(MatSlot.Concrete);
            m.Cylinder(conc, V3.Zero, 0.2f, 10f, lod == 0 ? 8 : 4, true, 0.12f);
            m.Box(MatId.Make(MatSlot.DarkMetal), new V3(0, 9.4f, 0), new V3(1.8f, 0.12f, 0.12f), 0, 1f, true);
        }
    }
}
