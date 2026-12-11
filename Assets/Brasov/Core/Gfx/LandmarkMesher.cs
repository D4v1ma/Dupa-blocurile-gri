using System;
using System.Collections.Generic;
using Brasov.World;

namespace Brasov.Gfx
{
    /// <summary>
    /// Hand-modelled (in code) landmarks of Brașov: the Black Church, the Council House, the city gates and
    /// towers, the BRAȘOV letters on Tâmpa, stations, the mall, the stadium, the airport and more.
    /// Proportions follow the real buildings; details are simplified.
    /// </summary>
    public static class LandmarkMesher
    {
        struct F
        {
            public V3 o, r, f;
            public V3 P(float x, float y, float z) => o + r * x + V3.Up * y + f * z;
        }

        static F Frame(V2 pos, float yaw, float y, V3 origin)
        {
            var fw = V2.FromHeading(yaw);
            return new F { o = new V3(pos.x - origin.x, y - origin.y, pos.y - origin.z), f = new V3(fw.x, 0, fw.y), r = new V3(fw.y, 0, -fw.x) };
        }

        static void Box(MeshData m, int mat, F fr, float x, float y, float z, float sx, float sy, float sz, float uv = 2f, bool bottom = false)
            => BuildingMesher.LBox(m, mat, fr.P(x, y, z), fr.r, fr.f, sx, sy, sz, uv, bottom);

        /// <summary>Ground height used as the landmark's floor: the highest sample under its footprint.</summary>
        public static float BaseHeight(HeightField hf, V2 pos, float radius)
        {
            float h = hf.Sample(pos);
            for (int i = 0; i < 8; i++)
            {
                float a = i / 8f * Mathx.TAU;
                h = Math.Max(h, hf.Sample(pos + new V2(Mathx.Sin(a), Mathx.Cos(a)) * radius));
            }
            return h;
        }

        public static float FootprintRadius(LandmarkType t)
        {
            switch (t)
            {
                case LandmarkType.BlackChurch: return 40f;
                case LandmarkType.CouncilHouse: return 14f;
                case LandmarkType.Mall: return 80f;
                case LandmarkType.Stadium: return 70f;
                case LandmarkType.TrainStation: return 55f;
                case LandmarkType.Airport: return 60f;
                case LandmarkType.Hospital: return 45f;
                case LandmarkType.Citadel: return 0f;
                case LandmarkType.TampaSign: return 0f;
                default: return 12f;
            }
        }

        public static bool HasGeometry(LandmarkType t) =>
            t != LandmarkType.CouncilSquare && t != LandmarkType.RopeStreet && t != LandmarkType.Lake && t != LandmarkType.SkiSlope &&
            t != LandmarkType.Park && t != LandmarkType.PlayerHome && t != LandmarkType.SolomonsRocks && t != LandmarkType.ChristmasMarket;

        public static MeshData Build(LandmarkDef l, HeightField hf, V3 origin, SignAtlas signs)
        {
            var m = new MeshData(2048) { name = l.id };
            float y = BaseHeight(hf, l.position, FootprintRadius(l.type));
            var fr = Frame(l.position, l.yaw, y, origin);
            float below = hf.Sample(l.position) - y - 2f;
            switch (l.type)
            {
                case LandmarkType.BlackChurch: BlackChurch(m, fr, below); break;
                case LandmarkType.CouncilHouse: CouncilHouse(m, fr, below); break;
                case LandmarkType.WhiteTower: WhiteTower(m, fr, below); break;
                case LandmarkType.BlackTower: BlackTower(m, fr, below); break;
                case LandmarkType.CatherinesGate: CatherinesGate(m, fr, below); break;
                case LandmarkType.ScheiGate: ScheiGate(m, fr, below); break;
                case LandmarkType.WeaversBastion: Bastion(m, fr, below); break;
                case LandmarkType.StNicholasChurch: StNicholas(m, fr, below); break;
                case LandmarkType.StBartholomewChurch: Bartholomew(m, fr, below); break;
                case LandmarkType.Citadel: Citadel(m, l, hf, origin); break;
                case LandmarkType.TampaSign: TampaLetters(m, l, hf, origin); break;
                case LandmarkType.CableCarBase:
                case LandmarkType.CableCarTop:
                case LandmarkType.PoianaGondola:
                    CableStation(m, fr, below, l.type == LandmarkType.CableCarTop); break;
                case LandmarkType.TrainStation: TrainStation(m, fr, below, signs); break;
                case LandmarkType.Theatre: Theatre(m, fr, below); break;
                case LandmarkType.Mall: Mall(m, fr, below, signs); break;
                case LandmarkType.Stadium: Stadium(m, fr, below); break;
                case LandmarkType.Airport: Airport(m, fr, below, signs); break;
                case LandmarkType.AircraftHangar: Hangar(m, fr, below); break;
                case LandmarkType.Factory: Factory(m, fr, below, l, hf, origin); break;
                case LandmarkType.Market: MarketHall(m, fr, below); break;
                case LandmarkType.BusTerminal: BusTerminal(m, fr, below); break;
                case LandmarkType.FireStation: FireStation(m, fr, below, l, hf, origin, signs); break;
                case LandmarkType.GangGarages: GangGarages(m, l, hf, origin); break;
                case LandmarkType.Zoo: Zoo(m, fr, below); break;
                default: CivicBuilding(m, l, hf, origin, signs); break;
            }
            m.Compact();
            return m;
        }

        // ------------------------------------------------------------------ old town

        static void BlackChurch(MeshData m, F fr, float below)
        {
            // Hall church: nave 66 m x 38 m, walls ~21 m, steep roof; west tower 65 m; polygonal choir to the east.
            int stone = MatId.Make(MatSlot.BlackChurchStone), roof = MatId.Make(MatSlot.RoofTiles, 0), glass = MatId.Make(MatSlot.GlassLit, 2);
            float L = 60f, W = 37f, H = 21f;
            Box(m, stone, fr, 0, below, 0, W + 2f, -below + 1.2f, L + 2f, 3f);
            var nave = new F { o = fr.o, r = fr.r, f = fr.f };
            // Walls with tall pointed windows between buttresses.
            int bays = 8;
            foreach (float side in new[] { -1f, 1f })
            {
                V3 n = fr.r * side;
                for (int i = 0; i < bays; i++)
                {
                    float z0 = -L * 0.5f + i * L / bays, z1 = z0 + L / bays;
                    float zc = (z0 + z1) * 0.5f;
                    V3 Pw(float z, float yy, float d = 0) => nave.P(side * (W * 0.5f - d), yy, z);
                    // Wall around the window.
                    m.QuadFacing(stone, Pw(z0, 0), Pw(z1, 0), Pw(z1, 5f), Pw(z0, 5f), n, 3f);
                    m.QuadFacing(stone, Pw(z0, 17f), Pw(z1, 17f), Pw(z1, H), Pw(z0, H), n, 3f);
                    m.QuadFacing(stone, Pw(z0, 5f), Pw(zc - 1.6f, 5f), Pw(zc - 1.6f, 17f), Pw(z0, 17f), n, 3f);
                    m.QuadFacing(stone, Pw(zc + 1.6f, 5f), Pw(z1, 5f), Pw(z1, 17f), Pw(zc + 1.6f, 17f), n, 3f);
                    // Window reveal and glass with a pointed head.
                    m.QuadFacing(stone, Pw(zc - 1.6f, 5f, 0), Pw(zc - 1.6f, 5f, 0.8f), Pw(zc - 1.6f, 17f, 0.8f), Pw(zc - 1.6f, 17f, 0), fr.f, 2f);
                    m.QuadFacing(stone, Pw(zc + 1.6f, 5f, 0.8f), Pw(zc + 1.6f, 5f, 0), Pw(zc + 1.6f, 17f, 0), Pw(zc + 1.6f, 17f, 0.8f), -fr.f, 2f);
                    m.QuadFacing(glass, Pw(zc - 1.6f, 5f, 0.8f), Pw(zc + 1.6f, 5f, 0.8f), Pw(zc + 1.6f, 15.2f, 0.8f), Pw(zc - 1.6f, 15.2f, 0.8f), n, 2f);
                    m.TriFacing(glass, Pw(zc - 1.6f, 15.2f, 0.8f), Pw(zc + 1.6f, 15.2f, 0.8f), Pw(zc, 17f, 0.8f), n, 2f);
                    m.TriFacing(stone, Pw(zc - 1.6f, 15.2f, 0), Pw(zc - 1.6f, 17f, 0), Pw(zc, 17f, 0), n, 2f);
                    m.TriFacing(stone, Pw(zc + 1.6f, 15.2f, 0), Pw(zc, 17f, 0), Pw(zc + 1.6f, 17f, 0), n, 2f);
                    // Stepped buttress.
                    if (i > 0)
                    {
                        BuildingMesher.LBox(m, stone, nave.P(side * (W * 0.5f + 1.3f), 0, z0), fr.f, fr.r, 1.8f, 12f, 2.6f, 3f);
                        BuildingMesher.LBox(m, stone, nave.P(side * (W * 0.5f + 0.9f), 12f, z0), fr.f, fr.r, 1.5f, 6f, 1.8f, 3f);
                    }
                }
            }
            // Gable ends.
            m.QuadFacing(stone, fr.P(W * 0.5f, 0, L * 0.5f), fr.P(-W * 0.5f, 0, L * 0.5f), fr.P(-W * 0.5f, H, L * 0.5f), fr.P(W * 0.5f, H, L * 0.5f), fr.f, 3f);
            m.QuadFacing(stone, fr.P(-W * 0.5f, 0, -L * 0.5f), fr.P(W * 0.5f, 0, -L * 0.5f), fr.P(W * 0.5f, H, -L * 0.5f), fr.P(-W * 0.5f, H, -L * 0.5f), -fr.f, 3f);
            float rise = W * 0.5f * Mathx.Tan(56f * Mathx.Deg2Rad);
            foreach (float side in new[] { -1f, 1f })
            {
                m.QuadFacing(roof, fr.P(side * (W * 0.5f + 0.8f), H - 1.2f, -L * 0.5f - 0.5f), fr.P(side * (W * 0.5f + 0.8f), H - 1.2f, L * 0.5f + 0.5f), fr.P(0, H + rise, L * 0.5f + 0.5f), fr.P(0, H + rise, -L * 0.5f - 0.5f), (fr.r * side + V3.Up * 0.6f).Normalized, 3f);
                m.TriFacing(stone, fr.P(-W * 0.5f, H, side * L * 0.5f), fr.P(W * 0.5f, H, side * L * 0.5f), fr.P(0, H + rise, side * L * 0.5f), fr.f * side, 3f);
            }
            // East choir: narrower, with a polygonal apse and its own roof.
            float cw = 24f, cl = 18f, ch = 19f;
            Box(m, stone, fr, 0, 0, L * 0.5f + cl * 0.5f, cw, ch, cl, 3f);
            var apse = fr.P(0, 0, L * 0.5f + cl);
            m.Cylinder(stone, apse, cw * 0.5f, ch, 5, false, -1f, false, 3f);
            float crise = cw * 0.5f * Mathx.Tan(55f * Mathx.Deg2Rad);
            foreach (float side in new[] { -1f, 1f })
                m.QuadFacing(roof, fr.P(side * (cw * 0.5f + 0.6f), ch - 0.8f, L * 0.5f - 1f), fr.P(side * (cw * 0.5f + 0.6f), ch - 0.8f, L * 0.5f + cl), fr.P(0, ch + crise, L * 0.5f + cl), fr.P(0, ch + crise, L * 0.5f - 1f), (fr.r * side + V3.Up * 0.6f).Normalized, 3f);
            m.Cylinder(roof, apse + V3.Up * (ch - 0.8f), cw * 0.5f + 0.6f, crise + 0.8f, 5, false, 0f);
            // West tower: square, 65 m with a modest pyramid roof and corner pinnacles.
            float tw = 13f, th = 52f;
            V3 tc = fr.P(0, 0, -L * 0.5f - tw * 0.45f);
            BuildingMesher.LBox(m, stone, tc, fr.r, fr.f, tw, th, tw, 3f);
            BuildingMesher.LBox(m, stone, tc + V3.Up * 18f, fr.r, fr.f, tw + 1.2f, 1f, tw + 1.2f, 2f);
            BuildingMesher.LBox(m, stone, tc + V3.Up * 36f, fr.r, fr.f, tw + 1f, 1f, tw + 1f, 2f);
            foreach (var d in new[] { fr.f, -fr.f, fr.r, -fr.r })
            {
                // Belfry openings.
                V3 side = V3.Cross(V3.Up, d);
                V3 p = tc + d * (tw * 0.5f + 0.02f) + V3.Up * 42f;
                m.QuadFacing(MatId.Make(MatSlot.DarkMetal), p - side * 1.8f, p + side * 1.8f, p + side * 1.8f + V3.Up * 6f, p - side * 1.8f + V3.Up * 6f, d, 2f);
            }
            V3 top = tc + V3.Up * th;
            m.Cylinder(MatId.Make(MatSlot.RoofMetal, 5), top, tw * 0.72f, 11f, 4, false, 0.05f);
            m.Tube(MatId.Make(MatSlot.Gold), top + V3.Up * 10.5f, top + V3.Up * 14f, 0.12f, 0.08f, 6);
            foreach (float sx in new[] { -1f, 1f })
                foreach (float sz in new[] { -1f, 1f })
                {
                    V3 pc = top + fr.r * sx * (tw * 0.5f - 0.6f) + fr.f * sz * (tw * 0.5f - 0.6f);
                    m.Cylinder(stone, pc, 0.6f, 2f, 6, false);
                    m.Cylinder(MatId.Make(MatSlot.RoofMetal, 5), pc + V3.Up * 2f, 0.7f, 3f, 6, false, 0f);
                }
            // West portal.
            V3 portal = tc - fr.f * (tw * 0.5f + 0.03f);
            m.QuadFacing(MatId.Make(MatSlot.Wood), portal - fr.r * 2f, portal + fr.r * 2f, portal + fr.r * 2f + V3.Up * 6f, portal - fr.r * 2f + V3.Up * 6f, -fr.f, 2f);
        }

        static void CouncilHouse(MeshData m, F fr, float below)
        {
            // Casa Sfatului (1420): two floors with a tiled roof and the 58 m Trumpeter's Tower.
            int wall = MatId.Make(MatSlot.Plaster, Palette.OldTownBase + 1);
            var b = new BuildingSpec
            {
                box = new Obb2(new V2(fr.o.x, fr.o.z), 34f, 16f, (float)Math.Atan2(fr.f.x, fr.f.z)),
                style = BuildingStyle.BaroqueHouse, roof = RoofType.Hip, floors = 2, floorHeight = 4.8f, roofPitchDeg = 48f,
                wallTint = 0, roofTint = 0, seed = 1420, baseY = fr.o.y, minY = fr.o.y + below, entrances = 1,
            };
            BuildingMesher.Lod0(b, V3.Zero, default, m);
            // Tower rising through the roof.
            float tw = 7f, th = 38f;
            V3 tc = fr.P(-6f, 0, 0);
            BuildingMesher.LBox(m, wall, tc, fr.r, fr.f, tw, th, tw, 3f);
            BuildingMesher.LBox(m, MatId.Make(MatSlot.Plaster, Palette.OldTownBase + 10), tc + V3.Up * th, fr.r, fr.f, tw + 0.6f, 0.6f, tw + 0.6f, 2f);
            // Clock faces.
            foreach (var d in new[] { fr.f, -fr.f, fr.r, -fr.r })
            {
                V3 c = tc + d * (tw * 0.5f + 0.03f) + V3.Up * (th - 5f);
                m.Tube(MatId.Make(MatSlot.Plaster, Palette.OldTownBase + 10), c, c + d * 0.05f, 1.6f, 1.6f, 16, true);
                m.Tube(MatId.Make(MatSlot.DarkMetal), c + d * 0.06f, c + d * 0.07f + V3.Up * 1.2f, 0.08f, 0.06f, 4);
                m.Tube(MatId.Make(MatSlot.DarkMetal), c + d * 0.06f, c + d * 0.07f + V3.Cross(V3.Up, d) * 0.8f, 0.08f, 0.06f, 4);
                // Windows of the tower floors.
                for (int k = 0; k < 3; k++)
                {
                    V3 wpos = tc + d * (tw * 0.5f + 0.02f) + V3.Up * (14f + k * 7f);
                    V3 side = V3.Cross(V3.Up, d);
                    m.QuadFacing(MatId.Make(MatSlot.GlassLit, 0), wpos - side * 0.6f, wpos + side * 0.6f, wpos + side * 0.6f + V3.Up * 1.8f, wpos - side * 0.6f + V3.Up * 1.8f, d, 1f);
                }
            }
            // Baroque helm: drum, bulb, lantern and needle.
            V3 top = tc + V3.Up * (th + 0.6f);
            int copper = MatId.Make(MatSlot.RoofMetal, 5);
            m.Cylinder(copper, top, tw * 0.55f, 3f, 8, false, tw * 0.3f);
            m.Sphere(copper, top + V3.Up * 5f, new V3(2.4f, 2.6f, 2.4f), 6, 10);
            m.Cylinder(MatId.Make(MatSlot.Plaster, Palette.OldTownBase + 10), top + V3.Up * 7f, 1.0f, 2.5f, 8, false, 0.9f);
            m.Cylinder(copper, top + V3.Up * 9.5f, 1.2f, 5f, 8, false, 0.05f);
            m.Tube(MatId.Make(MatSlot.Gold), top + V3.Up * 14.4f, top + V3.Up * 17f, 0.08f, 0.05f, 6);
            m.Sphere(MatId.Make(MatSlot.Gold), top + V3.Up * 15.2f, new V3(0.35f, 0.35f, 0.35f), 4, 8);
        }

        static void WhiteTower(MeshData m, F fr, float below)
        {
            int stone = MatId.Make(MatSlot.Plaster, Palette.OldTownBase + 10);
            m.Cylinder(stone, fr.P(0, below, 0), 6.5f, 18.5f - below, 14, false, -1f, false, 3f);
            for (int i = 0; i < 14; i++)
            {
                float a = i / 14f * Mathx.TAU;
                if (i % 2 == 0) m.Box(stone, fr.P(Mathx.Sin(a) * 6f, 18.5f, Mathx.Cos(a) * 6f), new V3(1.5f, 1.2f, 1.2f), a, 2f);
            }
            m.Cylinder(MatId.Make(MatSlot.RoofTiles, 0), fr.P(0, 18.4f, 0), 5.6f, 5f, 14, false, 0.1f);
            // Arrow slits.
            for (int i = 0; i < 6; i++)
            {
                float a = i / 6f * Mathx.TAU;
                V3 d = (fr.r * Mathx.Sin(a) + fr.f * Mathx.Cos(a));
                V3 p = fr.P(0, 9f + (i % 2) * 4f, 0) + d * 6.52f;
                V3 side = V3.Cross(V3.Up, d);
                m.QuadFacing(MatId.Make(MatSlot.DarkMetal), p - side * 0.2f, p + side * 0.2f, p + side * 0.2f + V3.Up * 1.4f, p - side * 0.2f + V3.Up * 1.4f, d, 1f);
            }
        }

        static void BlackTower(MeshData m, F fr, float below)
        {
            int stone = MatId.Make(MatSlot.BlackChurchStone);
            Box(m, stone, fr, 0, below, 0, 9f, 11f - below, 9f, 3f);
            // The 1990s restoration added a glass pyramid roof.
            m.Cylinder(MatId.Make(MatSlot.CarGlass), fr.P(0, 11f, 0), 6.6f, 5f, 4, false, 0.05f);
        }

        static void CatherinesGate(MeshData m, F fr, float below)
        {
            // Poarta Ecaterinei (1559): square gate tower with four corner turrets and a central spire.
            int wall = MatId.Make(MatSlot.Plaster, Palette.OldTownBase + 5), roof = MatId.Make(MatSlot.RoofTiles, 0);
            Box(m, wall, fr, 0, below, 0, 8f, 16f - below, 8f, 3f);
            Box(m, MatId.Make(MatSlot.Stone), fr, 0, 16f, 0, 8.8f, 0.6f, 8.8f, 2f);
            m.Cylinder(roof, fr.P(0, 16.6f, 0), 4.2f, 14f, 8, false, 0.05f);
            foreach (float sx in new[] { -1f, 1f })
                foreach (float sz in new[] { -1f, 1f })
                {
                    var p = fr.P(sx * 4.2f, 12.5f, sz * 4.2f);
                    m.Cylinder(wall, p, 0.9f, 4.2f, 8, false);
                    m.Cylinder(roof, p + V3.Up * 4.2f, 1.1f, 5.5f, 8, false, 0.03f);
                }
            // Passage arch on both faces.
            foreach (float s in new[] { -1f, 1f })
            {
                V3 c = fr.P(0, 0, s * 4.02f);
                m.QuadFacing(MatId.Make(MatSlot.DarkMetal, 2), c - fr.r * 1.6f, c + fr.r * 1.6f, c + fr.r * 1.6f + V3.Up * 3.6f, c - fr.r * 1.6f + V3.Up * 3.6f, fr.f * s, 1f);
            }
        }

        static void ScheiGate(MeshData m, F fr, float below)
        {
            // Neoclassical gate (1828) with a large central arch and two side passages.
            int stone = MatId.Make(MatSlot.Plaster, Palette.OldTownBase + 10);
            Box(m, stone, fr, 0, below, 0, 22f, 9f - below, 5f, 3f);
            Box(m, stone, fr, 0, 9f, 0, 23f, 1.4f, 5.6f, 3f);
            foreach (float s in new[] { -1f, 1f })
                foreach (var (x, w, h) in new[] { (0f, 5f, 6f), (-7.5f, 2.6f, 3.8f), (7.5f, 2.6f, 3.8f) })
                {
                    V3 c = fr.P(x, 0, s * 2.52f);
                    m.QuadFacing(MatId.Make(MatSlot.DarkMetal, 2), c - fr.r * w * 0.5f, c + fr.r * w * 0.5f, c + fr.r * w * 0.5f + V3.Up * h, c - fr.r * w * 0.5f + V3.Up * h, fr.f * s, 1f);
                }
        }

        static void Bastion(MeshData m, F fr, float below)
        {
            int stone = MatId.Make(MatSlot.Stone);
            m.Cylinder(stone, fr.P(0, below, 0), 14f, 12f - below, 8, false, -1f, false, 3f);
            m.Cylinder(MatId.Make(MatSlot.RoofTiles, 0), fr.P(0, 12f, 0), 14.8f, 6f, 8, false, 6f);
            m.Cylinder(MatId.Make(MatSlot.Wood), fr.P(0, 12f, 0), 13.6f, 3f, 8, false);
        }

        static void StNicholas(MeshData m, F fr, float below)
        {
            // Biserica Sfântul Nicolae in Șchei: Gothic church with a slender main spire and corner turrets.
            int wall = MatId.Make(MatSlot.Plaster, Palette.OldTownBase + 10), roof = MatId.Make(MatSlot.RoofMetal, 5);
            Box(m, MatId.Make(MatSlot.Stone), fr, 0, below, 0, 16f, -below + 0.6f, 34f, 2f);
            Box(m, wall, fr, 0, 0, 0, 14f, 11f, 30f, 3f);
            foreach (float side in new[] { -1f, 1f })
                m.QuadFacing(roof, fr.P(side * 7.6f, 10.5f, -15.5f), fr.P(side * 7.6f, 10.5f, 15.5f), fr.P(0, 18f, 15.5f), fr.P(0, 18f, -15.5f), (fr.r * side + V3.Up).Normalized, 3f);
            foreach (float s in new[] { -1f, 1f }) m.TriFacing(wall, fr.P(-7f, 11f, s * 15f), fr.P(7f, 11f, s * 15f), fr.P(0, 18f, s * 15f), fr.f * s, 3f);
            V3 tc = fr.P(0, 0, 17.5f);
            BuildingMesher.LBox(m, wall, tc, fr.r, fr.f, 7f, 26f, 7f, 3f);
            m.Cylinder(roof, tc + V3.Up * 26f, 4.6f, 22f, 8, false, 0.05f);
            m.Tube(MatId.Make(MatSlot.Gold), tc + V3.Up * 47.5f, tc + V3.Up * 50f, 0.08f, 0.06f, 6);
            m.Tube(MatId.Make(MatSlot.Gold), tc + V3.Up * 49.2f - fr.r * 0.6f, tc + V3.Up * 49.2f + fr.r * 0.6f, 0.06f, 0.06f, 6);
            foreach (float sx in new[] { -1f, 1f })
                foreach (float sz in new[] { -1f, 1f })
                {
                    var p = tc + fr.r * sx * 3.6f + fr.f * sz * 3.6f + V3.Up * 22f;
                    m.Cylinder(wall, p, 0.7f, 4f, 8, false);
                    m.Cylinder(roof, p + V3.Up * 4f, 0.85f, 6f, 8, false, 0.02f);
                }
        }

        static void Bartholomew(MeshData m, F fr, float below)
        {
            int stone = MatId.Make(MatSlot.Stone), roof = MatId.Make(MatSlot.RoofTiles, 0);
            Box(m, stone, fr, 0, below, 0, 18f, 13f - below, 40f, 3f);
            foreach (float side in new[] { -1f, 1f })
                m.QuadFacing(roof, fr.P(side * 9.6f, 12.4f, -20.5f), fr.P(side * 9.6f, 12.4f, 20.5f), fr.P(0, 24f, 20.5f), fr.P(0, 24f, -20.5f), (fr.r * side + V3.Up).Normalized, 3f);
            foreach (float s in new[] { -1f, 1f }) m.TriFacing(stone, fr.P(-9f, 13f, s * 20f), fr.P(9f, 13f, s * 20f), fr.P(0, 24f, s * 20f), fr.f * s, 3f);
            V3 tc = fr.P(0, 0, -23f);
            BuildingMesher.LBox(m, stone, tc, fr.r, fr.f, 8f, 30f, 8f, 3f);
            m.Cylinder(roof, tc + V3.Up * 30f, 5.6f, 9f, 4, false, 0.1f);
        }

        static void Citadel(MeshData m, LandmarkDef l, HeightField hf, V3 origin)
        {
            // Cetățuia on Dealul Cetății: a polygonal ring of walls with corner bastions.
            int stone = MatId.Make(MatSlot.Stone);
            int n = 6;
            float r = 52f;
            var pts = new V2[n];
            for (int i = 0; i < n; i++)
            {
                float a = i / (float)n * Mathx.TAU + l.yaw;
                pts[i] = l.position + new V2(Mathx.Sin(a), Mathx.Cos(a)) * r;
            }
            for (int i = 0; i < n; i++)
            {
                V2 a = pts[i], b = pts[(i + 1) % n];
                int segs = 6;
                for (int k = 0; k < segs; k++)
                {
                    V2 p0 = V2.Lerp(a, b, k / (float)segs), p1 = V2.Lerp(a, b, (k + 1) / (float)segs);
                    V2 c = (p0 + p1) * 0.5f;
                    float gy = Math.Min(hf.Sample(p0), hf.Sample(p1));
                    var dir = (p1 - p0).Normalized;
                    float len = V2.Distance(p0, p1);
                    var pos = new V3(c.x - origin.x, gy - origin.y - 1f, c.y - origin.z);
                    BuildingMesher.LBox(m, stone, pos, new V3(dir.x, 0, dir.y), new V3(-dir.y, 0, dir.x), len + 0.5f, 9f, 2.2f, 3f);
                }
                float by = hf.Sample(a);
                m.Cylinder(stone, new V3(a.x - origin.x, by - origin.y - 1f, a.y - origin.z), 5f, 12f, 8, true);
                m.Cylinder(MatId.Make(MatSlot.RoofTiles, 0), new V3(a.x - origin.x, by - origin.y + 11f, a.y - origin.z), 5.6f, 5f, 8, false, 0.1f);
            }
            // Keep / restaurant building in the middle.
            float cy = hf.Sample(l.position);
            var fr = Frame(l.position, l.yaw, cy, origin);
            Box(m, MatId.Make(MatSlot.Plaster, Palette.OldTownBase + 3), fr, 0, -1f, 0, 24f, 9f, 14f, 3f);
            foreach (float side in new[] { -1f, 1f })
                m.QuadFacing(MatId.Make(MatSlot.RoofTiles, 0), fr.P(side * 12.6f, 7.6f, -7.6f), fr.P(side * 12.6f, 7.6f, 7.6f), fr.P(0, 13f, 7.6f), fr.P(0, 13f, -7.6f), (fr.r * side + V3.Up).Normalized, 3f);
            foreach (float s in new[] { -1f, 1f }) m.TriFacing(MatId.Make(MatSlot.Plaster, Palette.OldTownBase + 3), fr.P(-12f, 8f, s * 7f), fr.P(12f, 8f, s * 7f), fr.P(0, 13f, s * 7f), fr.f * s, 3f);
        }

        static void TampaLetters(MeshData m, LandmarkDef l, HeightField hf, V3 origin)
        {
            // The white "BRAȘOV" letters on the slope of Tâmpa, lit at night (Emissive variant 6).
            string text = "BRAȘOV";
            float unit = 1.9f; // 6 units tall -> ~11 m letters
            float width = StrokeFont.Measure(text) * unit;
            var fw = V2.FromHeading(l.yaw);
            var right = new V2(fw.y, -fw.x);
            int letterMat = MatId.Make(MatSlot.Emissive, 6), frame = MatId.Make(MatSlot.Metal);
            float pen = -width * 0.5f;
            foreach (char ch in text)
            {
                float adv = (ch == ' ' ? StrokeFont.SpaceAdvance : StrokeFont.Advance) * unit;
                V2 letterBase = l.position + right * -(pen + 2f * unit); // facing the city: reading left to right from the viewer
                float gy = hf.Sample(letterBase);
                // The letters stand on a frame tilted back against the slope.
                V3 basePos = new V3(letterBase.x - origin.x, gy - origin.y + 0.5f, letterBase.y - origin.z);
                V3 rx = new V3(-right.x, 0, -right.y);
                V3 up = (V3.Up * 0.94f - new V3(fw.x, 0, fw.y) * 0.34f).Normalized;
                V3 outv = V3.Cross(rx, up).Normalized;
                if (V3.Dot(outv, new V3(fw.x, 0, fw.y)) < 0) outv = -outv;
                foreach (var stroke in StrokeFont.Glyph(ch))
                    for (int i = 0; i + 1 < stroke.Length; i++)
                    {
                        V2 a = stroke[i], b = stroke[i + 1];
                        V3 pa = basePos + rx * ((a.x - 2f) * unit) + up * (a.y * unit);
                        V3 pb = basePos + rx * ((b.x - 2f) * unit) + up * (b.y * unit);
                        V3 dir = pb - pa;
                        float len = dir.Length;
                        if (len < 1e-3f) continue;
                        V3 d = dir / len;
                        V3 side = V3.Cross(outv, d).Normalized;
                        V3 cpos = (pa + pb) * 0.5f;
                        m.OrientedBox(letterMat, cpos, d, side, outv, len * 0.5f + 0.35f, 0.42f, 0.2f, 1f);
                    }
                // Support legs.
                m.Tube(frame, basePos + rx * (-1.5f * unit) - V3.Up * 0.5f, basePos + rx * (-1.5f * unit) + up * 5.5f * unit - new V3(fw.x, 0, fw.y) * 1.2f, 0.1f, 0.1f, 4);
                m.Tube(frame, basePos + rx * (1.5f * unit) - V3.Up * 0.5f, basePos + rx * (1.5f * unit) + up * 5.5f * unit - new V3(fw.x, 0, fw.y) * 1.2f, 0.1f, 0.1f, 4);
                pen += adv;
            }
        }

        static void CableStation(MeshData m, F fr, float below, bool top)
        {
            int wall = MatId.Make(MatSlot.Plaster, Palette.ModernBase + 4), conc = MatId.Make(MatSlot.Concrete);
            Box(m, conc, fr, 0, below, 0, 15f, -below + 0.4f, 12f, 2f);
            Box(m, wall, fr, 0, 0, 0, 14f, 6.5f, 11f, 3f);
            Box(m, MatId.Make(MatSlot.RoofFlat), fr, 0, 6.5f, 0, 15f, 0.4f, 12f, 3f, true);
            // Glazed platform opening facing the line.
            m.QuadFacing(MatId.Make(MatSlot.GlassLit, 0), fr.P(-5f, 1f, 5.52f), fr.P(5f, 1f, 5.52f), fr.P(5f, 5.5f, 5.52f), fr.P(-5f, 5.5f, 5.52f), fr.f, 2f);
            // Bull wheel housing.
            m.Cylinder(MatId.Make(MatSlot.Metal), fr.P(0, 6.9f, 2f), 3.2f, 0.8f, 16, true);
            if (top)
                for (int i = 0; i < 3; i++) Box(m, MatId.Make(MatSlot.Wood), fr, -9f + i * 0.1f, 0, -4f + i * 2.5f, 4f, 0.1f, 2f, 1f);
        }

        /// <summary>Two cables between stations, sagging between them (positions relative to origin).</summary>
        public static void Cables(MeshData m, V3 a, V3 b, float sag)
        {
            int metal = MatId.Make(MatSlot.DarkMetal);
            V3 dir = (b - a);
            V3 side = V3.Cross(V3.Up, dir).Normalized;
            foreach (float s in new[] { -1.6f, 1.6f })
            {
                V3 prev = a + side * s;
                for (int i = 1; i <= 24; i++)
                {
                    float t = i / 24f;
                    V3 p = V3.Lerp(a, b, t) + side * s - V3.Up * (4f * sag * t * (1f - t));
                    m.Tube(metal, prev, p, 0.04f, 0.04f, 3);
                    prev = p;
                }
            }
        }

        // ------------------------------------------------------------------ new town

        static void TrainStation(MeshData m, F fr, float below, SignAtlas signs)
        {
            // The 1962 modernist station: long two-storey hall, glazed front, platforms with canopies behind.
            int wall = MatId.Make(MatSlot.Concrete), glass = MatId.Make(MatSlot.GlassLit, 0);
            Box(m, wall, fr, 0, below, 0, 122f, -below + 0.6f, 24f, 3f);
            Box(m, wall, fr, 0, 0, 0, 120f, 13f, 22f, 4f);
            Box(m, MatId.Make(MatSlot.RoofFlat), fr, 0, 13f, 0, 124f, 0.8f, 26f, 4f, true);
            m.QuadFacing(glass, fr.P(-40f, 1f, -11.02f), fr.P(40f, 1f, -11.02f), fr.P(40f, 11.5f, -11.02f), fr.P(-40f, 11.5f, -11.02f), -fr.f, 3f);
            for (int i = 0; i <= 16; i++)
            {
                float x = -40f + i * 5f;
                Box(m, MatId.Make(MatSlot.DarkMetal), fr, x, 1f, -11.06f, 0.2f, 10.5f, 0.12f, 1f);
            }
            if (signs != null)
            {
                var s = signs.Add("BRAȘOV", new SignStyle { bg = ColorF.FromHex("1F2937"), fg = ColorF.FromHex("F9FAFB") }, "GARA");
                if (s.has)
                {
                    V3 a = fr.P(12f, 13.2f, -13.1f), b = fr.P(-12f, 13.2f, -13.1f);
                    m.Quad(MatId.Make(MatSlot.Sign), b, a, a + V3.Up * 5f, b + V3.Up * 5f, s.uv0, new V2(s.uv1.x, s.uv0.y), s.uv1, new V2(s.uv0.x, s.uv1.y));
                }
            }
            // Platforms north of the building with canopies.
            for (int p = 0; p < 3; p++)
            {
                float z = 30f + p * 16f;
                Box(m, wall, fr, 0, 0, z, 220f, 0.9f, 6f, 3f);
                for (int k = -5; k <= 5; k++) m.Tube(MatId.Make(MatSlot.DarkMetal), fr.P(k * 18f, 0.9f, z), fr.P(k * 18f, 5f, z), 0.12f, 0.12f, 6);
                Box(m, MatId.Make(MatSlot.RoofMetal, 6), fr, 0, 5f, z, 200f, 0.25f, 7f, 3f, true);
            }
        }

        static void Theatre(MeshData m, F fr, float below)
        {
            int wall = MatId.Make(MatSlot.Plaster, Palette.OldTownBase + 5), stone = MatId.Make(MatSlot.Stone);
            Box(m, stone, fr, 0, below, 0, 42f, -below + 1.2f, 32f, 3f);
            Box(m, wall, fr, 0, 1.2f, 0, 40f, 15f, 30f, 3f);
            Box(m, wall, fr, 0, 16f, -4f, 26f, 8f, 18f, 3f);
            // Columned portico.
            for (int i = 0; i < 8; i++)
                m.Cylinder(stone, fr.P(-14f + i * 4f, 1.2f, 18f), 0.7f, 11f, 12, false, 0.6f);
            Box(m, stone, fr, 0, 12.2f, 17f, 34f, 2f, 5f, 2f, true);
            m.TriFacing(stone, fr.P(-17f, 14.2f, 19.5f), fr.P(17f, 14.2f, 19.5f), fr.P(0, 19f, 19.5f), fr.f, 2f);
            m.QuadFacing(MatId.Make(MatSlot.RoofMetal, 5), fr.P(-17f, 14.2f, 19.5f), fr.P(-17f, 14.2f, 14.5f), fr.P(0, 19f, 14.5f), fr.P(0, 19f, 19.5f), (-fr.r + V3.Up).Normalized, 2f);
            m.QuadFacing(MatId.Make(MatSlot.RoofMetal, 5), fr.P(17f, 14.2f, 14.5f), fr.P(17f, 14.2f, 19.5f), fr.P(0, 19f, 19.5f), fr.P(0, 19f, 14.5f), (fr.r + V3.Up).Normalized, 2f);
            Box(m, MatId.Make(MatSlot.RoofFlat), fr, 0, 16.2f, 0, 40.5f, 0.3f, 30.5f, 4f, true);
            m.QuadFacing(MatId.Make(MatSlot.GlassLit, 0), fr.P(-10f, 2f, 15.02f), fr.P(10f, 2f, 15.02f), fr.P(10f, 9f, 15.02f), fr.P(-10f, 9f, 15.02f), fr.f, 2f);
        }

        static void Mall(MeshData m, F fr, float below, SignAtlas signs)
        {
            int clad = MatId.Make(MatSlot.ModernFacade, 1), glass = MatId.Make(MatSlot.GlassLit, 0);
            Box(m, MatId.Make(MatSlot.Concrete), fr, 0, below, 0, 182f, -below + 0.3f, 112f, 4f);
            Box(m, clad, fr, 0, 0, 0, 180f, 17f, 110f, 4f);
            Box(m, MatId.Make(MatSlot.RoofFlat), fr, 0, 17f, 0, 180.5f, 0.5f, 110.5f, 6f, true);
            // Glazed entrance hall.
            Box(m, MatId.Make(MatSlot.CarGlass), fr, 0, 0, 57f, 40f, 20f, 8f, 3f);
            m.QuadFacing(glass, fr.P(-20f, 0.3f, 61.02f), fr.P(20f, 0.3f, 61.02f), fr.P(20f, 19.5f, 61.02f), fr.P(-20f, 19.5f, 61.02f), fr.f, 3f);
            if (signs != null)
            {
                var s = signs.Add("CORESI", new SignStyle { bg = ColorF.FromHex("0B1F3A"), fg = ColorF.FromHex("FFFFFF"), stripe = true, accent = ColorF.FromHex("E4002B") }, "SHOPPING RESORT");
                if (s.has)
                {
                    V3 a = fr.P(-14f, 20.5f, 61.2f), b = fr.P(14f, 20.5f, 61.2f);
                    m.Quad(MatId.Make(MatSlot.Sign), a, b, b + V3.Up * 7f, a + V3.Up * 7f, s.uv0, new V2(s.uv1.x, s.uv0.y), s.uv1, new V2(s.uv0.x, s.uv1.y));
                }
            }
            // Rooftop plant.
            for (int i = 0; i < 6; i++) Box(m, MatId.Make(MatSlot.Metal), fr, -70f + i * 28f, 17.5f, -20f, 8f, 3f, 5f, 2f);
        }

        static void Stadium(MeshData m, F fr, float below)
        {
            int conc = MatId.Make(MatSlot.Concrete), seats = MatId.Make(MatSlot.Plastic, 3);
            Box(m, conc, fr, 0, below, 0, 150f, -below + 0.2f, 115f, 4f);
            m.QuadFacing(MatId.Make(MatSlot.Grass), fr.P(-34f, 0.25f, -52.5f), fr.P(34f, 0.25f, -52.5f), fr.P(34f, 0.25f, 52.5f), fr.P(-34f, 0.25f, 52.5f), V3.Up, 4f);
            // Pitch lines.
            int line = MatId.Make(MatSlot.LaneMarking);
            m.QuadFacing(line, fr.P(-34f, 0.27f, -0.06f), fr.P(34f, 0.27f, -0.06f), fr.P(34f, 0.27f, 0.06f), fr.P(-34f, 0.27f, 0.06f), V3.Up, 1f);
            foreach (float sx in new[] { -1f, 1f })
                m.QuadFacing(line, fr.P(sx * 34f - 0.06f, 0.27f, -52.5f), fr.P(sx * 34f + 0.06f, 0.27f, -52.5f), fr.P(sx * 34f + 0.06f, 0.27f, 52.5f), fr.P(sx * 34f - 0.06f, 0.27f, 52.5f), V3.Up, 1f);
            // Four stands, stepped.
            for (int k = 0; k < 8; k++)
            {
                float h = 1.2f + k * 1.1f, off = 4f + k * 1.6f;
                Box(m, seats, fr, -(37f + off), 0, 0, 1.6f, h, 108f, 2f);
                Box(m, seats, fr, 37f + off, 0, 0, 1.6f, h, 108f, 2f);
                Box(m, seats, fr, 0, 0, -(55.5f + off), 72f, h * 0.8f, 1.6f, 2f);
                Box(m, seats, fr, 0, 0, 55.5f + off, 72f, h * 0.8f, 1.6f, 2f);
            }
            Box(m, MatId.Make(MatSlot.RoofMetal, 6), fr, -(37f + 18f), 14f, 0, 18f, 0.4f, 110f, 3f, true);
            // Floodlight masts.
            foreach (float sx in new[] { -1f, 1f })
                foreach (float sz in new[] { -1f, 1f })
                {
                    var p = fr.P(sx * 62f, 0, sz * 70f);
                    m.Tube(MatId.Make(MatSlot.Metal), p, p + V3.Up * 34f, 0.6f, 0.4f, 8);
                    BuildingMesher.LBox(m, MatId.Make(MatSlot.LampGlow), p + V3.Up * 34f, fr.r, fr.f, 6f, 3f, 0.6f, 1f);
                }
        }

        static void Airport(MeshData m, F fr, float below, SignAtlas signs)
        {
            int clad = MatId.Make(MatSlot.ModernFacade, 0);
            Box(m, MatId.Make(MatSlot.Concrete), fr, 0, below, 0, 122f, -below + 0.3f, 42f, 4f);
            Box(m, clad, fr, 0, 0, 0, 120f, 14f, 40f, 4f);
            m.QuadFacing(MatId.Make(MatSlot.GlassLit, 0), fr.P(-55f, 0.3f, -20.02f), fr.P(55f, 0.3f, -20.02f), fr.P(55f, 12f, -20.02f), fr.P(-55f, 12f, -20.02f), -fr.f, 3f);
            m.QuadFacing(MatId.Make(MatSlot.CarGlass), fr.P(55f, 0.3f, 20.02f), fr.P(-55f, 0.3f, 20.02f), fr.P(-55f, 12f, 20.02f), fr.P(55f, 12f, 20.02f), fr.f, 3f);
            Box(m, MatId.Make(MatSlot.RoofMetal, 6), fr, 0, 14f, 0, 126f, 0.6f, 48f, 4f, true);
            if (signs != null)
            {
                var s = signs.Add("AEROPORTUL BRAȘOV", new SignStyle { bg = ColorF.FromHex("FFFFFF"), fg = ColorF.FromHex("0B3D91") }, "BRAȘOV INTERNATIONAL AIRPORT");
                if (s.has)
                {
                    V3 a = fr.P(18f, 14.8f, -22.5f), b = fr.P(-18f, 14.8f, -22.5f);
                    m.Quad(MatId.Make(MatSlot.Sign), b, a, a + V3.Up * 6f, b + V3.Up * 6f, s.uv0, new V2(s.uv1.x, s.uv0.y), s.uv1, new V2(s.uv0.x, s.uv1.y));
                }
            }
            // Control tower.
            var t = fr.P(80f, 0, 30f);
            m.Cylinder(MatId.Make(MatSlot.Concrete), t, 3.2f, 30f, 12, false, 2.8f);
            m.Cylinder(MatId.Make(MatSlot.CarGlass), t + V3.Up * 30f, 5.2f, 4.5f, 12, false, 5.8f);
            m.Cylinder(MatId.Make(MatSlot.DarkMetal), t + V3.Up * 34.5f, 6.2f, 1f, 12, true, 4f);
            // Apron.
            m.QuadFacing(MatId.Make(MatSlot.Concrete), fr.P(-90f, 0.06f, 22f), fr.P(90f, 0.06f, 22f), fr.P(90f, 0.06f, 140f), fr.P(-90f, 0.06f, 140f), V3.Up, 8f);
        }

        static void Hangar(MeshData m, F fr, float below)
        {
            // Barrel-vaulted aircraft hangar.
            int metal = MatId.Make(MatSlot.RoofMetal, 6);
            Box(m, MatId.Make(MatSlot.Concrete), fr, 0, below, 0, 62f, -below + 0.3f, 82f, 4f);
            float r = 30f, len = 80f;
            int segs = 14;
            for (int i = 0; i < segs; i++)
            {
                float a0 = Mathx.PI * i / segs, a1 = Mathx.PI * (i + 1) / segs;
                float x0 = -Mathx.Cos(a0) * r, y0 = Mathx.Sin(a0) * r * 0.55f + 4f, x1 = -Mathx.Cos(a1) * r, y1 = Mathx.Sin(a1) * r * 0.55f + 4f;
                var outward = (fr.r * ((x0 + x1) * 0.5f) + V3.Up * ((y0 + y1) * 0.5f - 4f)).Normalized;
                m.QuadFacing(metal, fr.P(x0, y0, -len * 0.5f), fr.P(x1, y1, -len * 0.5f), fr.P(x1, y1, len * 0.5f), fr.P(x0, y0, len * 0.5f), outward, 4f);
            }
            Box(m, metal, fr, -r + 0.2f, 0, 0, 0.4f, 4f, len, 3f);
            Box(m, metal, fr, r - 0.2f, 0, 0, 0.4f, 4f, len, 3f);
            // End walls with big doors.
            foreach (float s in new[] { -1f, 1f })
            {
                var poly = new List<V2>();
                for (int i = 0; i <= segs; i++) { float a = Mathx.PI * i / segs; poly.Add(new V2(-Mathx.Cos(a) * r, Mathx.Sin(a) * r * 0.55f + 4f)); }
                poly.Add(new V2(r, 0)); poly.Add(new V2(-r, 0));
                poly.Reverse();
                m.PlanarPolygon(MatId.Make(MatSlot.PanelConcrete, 2), poly, fr.P(0, 0, s * len * 0.5f), fr.r, V3.Up, fr.f * s, 4f);
                m.QuadFacing(MatId.Make(MatSlot.Door, 2), fr.P(-22f, 0, s * (len * 0.5f + 0.05f)), fr.P(22f, 0, s * (len * 0.5f + 0.05f)), fr.P(22f, 11f, s * (len * 0.5f + 0.05f)), fr.P(-22f, 11f, s * (len * 0.5f + 0.05f)), fr.f * s, 3f);
            }
        }

        static void Factory(MeshData m, F fr, float below, LandmarkDef l, HeightField hf, V3 origin)
        {
            int[] floorsByHall = { 1, 1, 1 };
            for (int i = 0; i < 3; i++)
            {
                var b = new BuildingSpec
                {
                    box = new Obb2(l.position + V2.FromHeading(l.yaw + Mathx.PI * 0.5f) * ((i - 1) * 62f), 56f, 120f, l.yaw),
                    style = BuildingStyle.IndustrialHall, roof = RoofType.Sawtooth, floors = floorsByHall[i], floorHeight = 9f, roofPitchDeg = 20f,
                    seed = 9000 + i, wallTint = 2,
                };
                CityGenerator.ComputeBase(hf, b);
                BuildingMesher.Lod0(b, origin, default, m);
            }
            // Brick chimneys.
            for (int i = 0; i < 2; i++)
            {
                var p = fr.P(-80f + i * 12f, below, -50f);
                m.Cylinder(MatId.Make(MatSlot.Brick), p, 2.6f, 48f - below, 12, true, 1.6f);
            }
            // Water tower.
            var wt = fr.P(85f, 0, 40f);
            m.Cylinder(MatId.Make(MatSlot.Concrete), wt, 1.8f, 24f, 10, false);
            m.Cylinder(MatId.Make(MatSlot.Concrete), wt + V3.Up * 24f, 5.5f, 7f, 14, true, 6f);
        }

        static void MarketHall(MeshData m, F fr, float below)
        {
            int metal = MatId.Make(MatSlot.DarkMetal);
            Box(m, MatId.Make(MatSlot.Concrete), fr, 0, below, 0, 62f, -below + 0.2f, 32f, 4f);
            for (int i = 0; i <= 10; i++)
                foreach (float z in new[] { -14f, 0f, 14f })
                    m.Tube(metal, fr.P(-30f + i * 6f, 0.2f, z), fr.P(-30f + i * 6f, 6.5f, z), 0.15f, 0.15f, 6);
            foreach (float side in new[] { -1f, 1f })
                m.QuadFacing(MatId.Make(MatSlot.RoofMetal, 2), fr.P(-31f, 6f, side * 16f), fr.P(31f, 6f, side * 16f), fr.P(31f, 8f, 0), fr.P(-31f, 8f, 0), (V3.Up + fr.f * side * 0.2f).Normalized, 3f);
            // Stalls.
            var rng = new Rng(1470);
            for (int i = 0; i < 12; i++)
            {
                float x = -26f + (i % 6) * 10f, z = i < 6 ? -7f : 7f;
                Box(m, MatId.Make(MatSlot.Wood), fr, x, 0.2f, z, 6f, 0.9f, 2f, 1f, false);
                Box(m, MatId.Make(MatSlot.Awning, rng.Range(0, 8)), fr, x, 3.2f, z, 6.4f, 0.06f, 2.6f, 1f, true);
            }
        }

        static void BusTerminal(MeshData m, F fr, float below)
        {
            for (int i = 0; i < 4; i++)
            {
                Box(m, MatId.Make(MatSlot.Concrete), fr, -18f + i * 12f, 0, 0, 10f, 0.25f, 3f, 2f);
                m.Tube(MatId.Make(MatSlot.DarkMetal), fr.P(-18f + i * 12f, 0, -1f), fr.P(-18f + i * 12f, 3.2f, -1f), 0.1f, 0.1f, 6);
                Box(m, MatId.Make(MatSlot.CarGlass), fr, -18f + i * 12f, 3.2f, 0, 10f, 0.12f, 4f, 2f, true);
            }
        }

        static void FireStation(MeshData m, F fr, float below, LandmarkDef l, HeightField hf, V3 origin, SignAtlas signs)
        {
            var b = new BuildingSpec { box = new Obb2(l.position, 44f, 20f, l.yaw), style = BuildingStyle.ModernBlock, roof = RoofType.Flat, floors = 2, floorHeight = 4.5f, seed = 112, wallTint = 1 };
            CityGenerator.ComputeBase(hf, b);
            BuildingMesher.Lod0(b, origin, default, m);
            // Bay doors and the hose-drying tower.
            for (int i = 0; i < 4; i++)
            {
                var p = fr.P(-15f + i * 10f, 0, 10.06f);
                m.QuadFacing(MatId.Make(MatSlot.Door, 4), p - fr.r * 3.5f, p + fr.r * 3.5f, p + fr.r * 3.5f + V3.Up * 4.2f, p - fr.r * 3.5f + V3.Up * 4.2f, fr.f, 3f);
            }
            Box(m, MatId.Make(MatSlot.Brick), fr, 26f, 0, -4f, 5f, 22f, 5f, 2f);
            Box(m, MatId.Make(MatSlot.RoofFlat), fr, 26f, 22f, -4f, 5.6f, 0.4f, 5.6f, 2f, true);
            if (signs != null)
            {
                var s = signs.Add("POMPIERI", new SignStyle { bg = ColorF.FromHex("B3121B"), fg = ColorF.FromHex("FFFFFF") }, "ISU BRAȘOV");
                if (s.has)
                {
                    V3 a = fr.P(10f, 9.4f, 10.2f), c = fr.P(-10f, 9.4f, 10.2f);
                    m.Quad(MatId.Make(MatSlot.Sign), a, c, c + V3.Up * 3f, a + V3.Up * 3f, s.uv0, new V2(s.uv1.x, s.uv0.y), s.uv1, new V2(s.uv0.x, s.uv1.y));
                }
            }
        }

        static void GangGarages(MeshData m, LandmarkDef l, HeightField hf, V3 origin)
        {
            // Rows of rusty garages where the "Băieții de la Garaje" keep their business.
            var right = V2.FromHeading(l.yaw + Mathx.PI * 0.5f);
            var fwd = V2.FromHeading(l.yaw);
            for (int row = 0; row < 3; row++)
            {
                var c = l.position + fwd * ((row - 1) * 16f);
                var b = new BuildingSpec { box = new Obb2(c, 48f, 6f, l.yaw + (row == 1 ? Mathx.PI : 0f)), style = BuildingStyle.GarageRow, floors = 1, floorHeight = 2.6f, seed = 4400 + row, roof = RoofType.Flat };
                CityGenerator.ComputeBase(hf, b);
                BuildingMesher.Lod0(b, origin, default, m);
            }
            // A burnt-out car shell and an oil drum.
            var p = l.position + right * 30f;
            float y = hf.Sample(p);
            var car = new MeshData(256);
            VehicleMesher.Body(car, VehicleBody.Sedan, 1, 11, false);
            m.Append(car, new Xform(new V3(p.x - origin.x, y - origin.y + 0.2f, p.y - origin.z), l.yaw + 0.4f, 1f));
            m.Cylinder(MatId.Make(MatSlot.Metal), new V3(p.x - origin.x + 3f, y - origin.y, p.y - origin.z + 2f), 0.3f, 0.9f, 10, true);
        }

        static void Zoo(MeshData m, F fr, float below)
        {
            for (int i = 0; i < 4; i++)
            {
                Box(m, MatId.Make(MatSlot.Wood), fr, -30f + i * 20f, 0, -10f, 10f, 3.5f, 8f, 2f);
                m.Cylinder(MatId.Make(MatSlot.RoofTiles, 0), fr.P(-30f + i * 20f, 3.5f, -10f), 7f, 2.5f, 4, false, 0.1f);
            }
            for (int i = 0; i < 24; i++)
            {
                float a = i / 24f * Mathx.TAU;
                m.Tube(MatId.Make(MatSlot.Wood), fr.P(Mathx.Sin(a) * 60f, 0, Mathx.Cos(a) * 60f), fr.P(Mathx.Sin(a) * 60f, 1.6f, Mathx.Cos(a) * 60f), 0.1f, 0.1f, 4);
            }
        }

        static void CivicBuilding(MeshData m, LandmarkDef l, HeightField hf, V3 origin, SignAtlas signs)
        {
            BuildingStyle style = BuildingStyle.ModernBlock;
            float w = 40f, d = 22f;
            int floors = 4;
            float fh = 3.6f;
            RoofType roof = RoofType.Flat;
            string sign = null;
            switch (l.type)
            {
                case LandmarkType.CityHall: style = BuildingStyle.BaroqueHouse; w = 60f; d = 22f; floors = 4; fh = 4.4f; roof = RoofType.Mansard; break;
                case LandmarkType.University: style = BuildingStyle.BaroqueHouse; w = 70f; d = 24f; floors = 4; fh = 4.2f; roof = RoofType.Hip; sign = "UNIVERSITATEA TRANSILVANIA"; break;
                case LandmarkType.Hospital: style = BuildingStyle.ModernBlock; w = 90f; d = 22f; floors = 9; sign = "SPITALUL JUDEȚEAN"; break;
                case LandmarkType.PoliceHQ: style = BuildingStyle.ModernBlock; w = 46f; d = 20f; floors = 5; sign = "POLIȚIA"; break;
                case LandmarkType.CivicCenter: style = BuildingStyle.OfficeGlass; w = 70f; d = 30f; floors = 8; break;
                case LandmarkType.Hotel: style = BuildingStyle.Hotel; w = 50f; d = 18f; floors = 9; sign = "HOTEL CARPAȚI"; break;
                case LandmarkType.FirstRomanianSchool: style = BuildingStyle.SaxonHouse; w = 18f; d = 12f; floors = 2; fh = 3.6f; roof = RoofType.Gable; break;
                case LandmarkType.CableCarBase: break;
                default: break;
            }
            var b = new BuildingSpec
            {
                box = new Obb2(l.position, w, d, l.yaw), style = style, roof = roof, floors = floors, floorHeight = fh, roofPitchDeg = 42f,
                seed = Rng.StableHash(l.id), wallTint = 3, entrances = 2, groundShops = false,
            };
            CityGenerator.ComputeBase(hf, b);
            SignSpec s = default;
            if (sign != null && signs != null) s = signs.Add(sign, new SignStyle { bg = ColorF.FromHex("0F2A4A"), fg = ColorF.FromHex("FFFFFF") });
            if (s.has) b.groundShops = true;
            BuildingMesher.Lod0(b, origin, s, m);
            if (l.type == LandmarkType.Hospital)
            {
                // Second wing and a rooftop helipad.
                var wing = b.Clone();
                wing.box = new Obb2(l.position - V2.FromHeading(l.yaw) * 36f + V2.FromHeading(l.yaw + Mathx.PI * 0.5f) * 34f, 22f, 50f, l.yaw);
                wing.floors = 6; wing.groundShops = false;
                CityGenerator.ComputeBase(hf, wing);
                BuildingMesher.Lod0(wing, origin, default, m);
                var top = new V3(l.position.x - origin.x, b.baseY + b.WallHeight + 1.1f - origin.y, l.position.y - origin.z);
                m.Disc(MatId.Make(MatSlot.Concrete), top, 8f, 16, true);
                m.Disc(MatId.Make(MatSlot.LaneMarking), top + V3.Up * 0.02f, 5f, 16, true);
            }
        }

        // ------------------------------------------------------------------ seasonal

        /// <summary>The Christmas market in Piața Sfatului: wooden huts, a big tree and an ice rink.</summary>
        public static MeshData ChristmasMarket(V2 center, float yaw, HeightField hf, V3 origin)
        {
            var m = new MeshData(2048) { name = "christmas_market" };
            float y = hf.Sample(center);
            var fr = Frame(center, yaw, y, origin);
            var rng = new Rng(2412);
            for (int i = 0; i < 18; i++)
            {
                float a = i / 18f * Mathx.TAU;
                float rx = 52f, rz = 30f;
                var p = new V2(Mathx.Sin(a) * rx, Mathx.Cos(a) * rz);
                if (Math.Abs(p.x) < 18f && Math.Abs(p.y) < 12f) continue;
                float hy = (float)Math.Atan2(-p.x, -p.y);
                var pos = fr.P(p.x, 0, p.y);
                var hut = new MeshData(128);
                hut.Box(MatId.Make(MatSlot.Wood), new V3(0, 0, 0), new V3(3f, 2.4f, 2.4f), 0, 1.5f);
                hut.QuadFacing(MatId.Make(MatSlot.GlassLit, 0), new V3(-1.2f, 0.9f, 1.21f), new V3(1.2f, 0.9f, 1.21f), new V3(1.2f, 2f, 1.21f), new V3(-1.2f, 2f, 1.21f), V3.Forward, 1f);
                foreach (float s in new[] { -1f, 1f })
                    hut.QuadFacing(MatId.Make(MatSlot.RoofTiles, 3), new V3(-1.8f, 2.3f, s * 1.6f), new V3(1.8f, 2.3f, s * 1.6f), new V3(1.8f, 3.4f, 0), new V3(-1.8f, 3.4f, 0), (V3.Up + V3.Forward * s).Normalized, 1.5f);
                hut.TriFacing(MatId.Make(MatSlot.Wood), new V3(-1.5f, 2.4f, -1.2f), new V3(-1.5f, 2.4f, 1.2f), new V3(-1.5f, 3.3f, 0), -V3.Right, 1f);
                hut.TriFacing(MatId.Make(MatSlot.Wood), new V3(1.5f, 2.4f, -1.2f), new V3(1.5f, 2.4f, 1.2f), new V3(1.5f, 3.3f, 0), V3.Right, 1f);
                m.Append(hut, new Xform(pos, hy + yaw + (rng.Value - 0.5f) * 0.1f, 1f));
            }
            // The tree with lights.
            var tc = fr.P(0, 0, -18f);
            m.Cylinder(MatId.Make(MatSlot.Bark), tc, 0.5f, 3f, 8, false);
            for (int i = 0; i < 6; i++)
                m.Cylinder(MatId.Make(MatSlot.Needles), tc + V3.Up * (2f + i * 2.6f), 5.5f - i * 0.85f, 4f, 12, false, 0.4f, true);
            for (int i = 0; i < 60; i++)
            {
                float t = i / 60f, a = i * 2.4f;
                float r = Mathx.Lerp(5.2f, 0.5f, t);
                var p = tc + V3.Up * (2.5f + t * 15f) + new V3(Mathx.Sin(a) * r, 0, Mathx.Cos(a) * r);
                m.Sphere(MatId.Make(MatSlot.Emissive, 7 + (i % 3)), p, new V3(0.18f, 0.18f, 0.18f), 3, 6);
            }
            m.Sphere(MatId.Make(MatSlot.Emissive, 7), tc + V3.Up * 18.5f, new V3(0.7f, 0.7f, 0.7f), 4, 8);
            // Ice rink.
            m.QuadFacing(MatId.Make(MatSlot.Snow), fr.P(-14f, 0.12f, 6f), fr.P(14f, 0.12f, 6f), fr.P(14f, 0.12f, 22f), fr.P(-14f, 0.12f, 22f), V3.Up, 4f);
            return m;
        }
    }
}
