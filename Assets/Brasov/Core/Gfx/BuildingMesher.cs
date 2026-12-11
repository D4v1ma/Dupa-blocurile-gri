using System;
using System.Collections.Generic;
using Brasov.World;

namespace Brasov.Gfx
{
    /// <summary>A shop sign or construction billboard: a rectangle in the sign atlas.</summary>
    public struct SignSpec
    {
        public bool has;
        public V2 uv0, uv1;
        public SignSpec(V2 uv0, V2 uv1) { has = true; this.uv0 = uv0; this.uv1 = uv1; }
    }

    /// <summary>
    /// Turns building specs into geometry. LOD0 has real window reveals, frames, sills, balconies, entrances,
    /// shop fronts with signs, roofs with chimneys and rooftop clutter. LOD1 is a textured box whose facade
    /// atlas lines up with the LOD0 windows. Vertices are relative to a chunk origin.
    /// </summary>
    public static class BuildingMesher
    {
        // ------------------------------------------------------------------ helpers

        struct Frame
        {
            public V3 c, r, f;
            public float hw, hd;
            public V3 P(float x, float y, float z) => c + r * x + V3.Up * y + f * z;
        }

        struct Side
        {
            public V3 s, dir, nrm;
            public float len, uOff;
            public int index; // 0 front, 1 right, 2 back, 3 left
            public V3 P(float along, float y, float depth = 0f) => s + dir * along + V3.Up * y - nrm * depth;
        }

        enum OpKind { Window, Door, Shop, Gate, BalconyDoor, Garage }

        struct Opening
        {
            public float a0, a1, y0, y1;
            public OpKind kind;
            public int bay;
        }

        sealed class Style
        {
            public float bayW = 3.2f, winWf = 0.45f, winHf = 0.5f, winYf = 0.28f, reveal = 0.18f;
            public int wall, frame, plinth, trim, roof, soffit, glass, door;
            public float plinthH = 0.5f;
            public bool cornice, balconies, shutters, drainpipes, blankGables, mullion = true, sills = true, glassRailings;
            public MatSlot facade = MatSlot.FacadePanel;
            public int facadeVariant;
            public TexId facadeTex = TexId.FacadePanel;
        }

        static Frame MakeFrame(BuildingSpec b, V3 origin)
        {
            var f2 = b.box.Forward;
            var r2 = b.box.Right;
            return new Frame
            {
                c = new V3(b.box.center.x - origin.x, b.baseY - origin.y, b.box.center.y - origin.z),
                r = new V3(r2.x, 0, r2.y),
                f = new V3(f2.x, 0, f2.y),
                hw = b.box.hw,
                hd = b.box.hd,
            };
        }

        static Side[] Sides(Frame fr)
        {
            float w = fr.hw * 2f, d = fr.hd * 2f;
            return new[]
            {
                new Side { s = fr.P(fr.hw, 0, fr.hd), dir = -fr.r, nrm = fr.f, len = w, uOff = 0, index = 0 },
                new Side { s = fr.P(fr.hw, 0, -fr.hd), dir = fr.f, nrm = fr.r, len = d, uOff = w, index = 1 },
                new Side { s = fr.P(-fr.hw, 0, -fr.hd), dir = fr.r, nrm = -fr.f, len = w, uOff = w + d, index = 2 },
                new Side { s = fr.P(-fr.hw, 0, fr.hd), dir = -fr.f, nrm = -fr.r, len = d, uOff = w * 2 + d, index = 3 },
            };
        }

        /// <summary>Quad that is guaranteed to face <paramref name="outward"/>, with UVs from a→b (u) and a→d (v).</summary>
        static void QuadFacing(MeshData m, int mat, V3 a, V3 b, V3 c, V3 d, V3 outward, float uvScale = 1f, float u0 = 0, float v0 = 0)
        {
            var nrm = MeshData.FaceNormal(a, b, d);
            if (V3.Dot(nrm, outward) < 0) m.QuadUV(mat, b, a, d, c, uvScale, u0, v0);
            else m.QuadUV(mat, a, b, c, d, uvScale, u0, v0);
        }

        static void TriFacing(MeshData m, int mat, V3 a, V3 b, V3 c, V3 outward, float uvScale = 1f)
        {
            var nrm = V3.Cross(b - a, c - a).Normalized;
            if (V3.Dot(nrm, outward) < 0) { var t = b; b = c; c = t; nrm = -nrm; }
            // UV: project on the plane using the outward normal's dominant axes.
            int i0 = m.Vert(a, nrm, MeshData.WorldUV(a, nrm, uvScale));
            int i1 = m.Vert(b, nrm, MeshData.WorldUV(b, nrm, uvScale));
            int i2 = m.Vert(c, nrm, MeshData.WorldUV(c, nrm, uvScale));
            m.Tri(mat, i0, i1, i2);
        }

        /// <summary>Box from a local frame: centre (bottom face centre), axes and full sizes.</summary>
        internal static void LBox(MeshData m, int mat, V3 bottomCenter, V3 right, V3 fwd, float sx, float sy, float sz, float uvScale = 1f, bool bottom = false)
        {
            float hx = sx * 0.5f, hz = sz * 0.5f;
            V3 P(float x, float y, float z) => bottomCenter + right * x + V3.Up * y + fwd * z;
            V3 p000 = P(-hx, 0, -hz), p100 = P(hx, 0, -hz), p110 = P(hx, sy, -hz), p010 = P(-hx, sy, -hz);
            V3 p001 = P(-hx, 0, hz), p101 = P(hx, 0, hz), p111 = P(hx, sy, hz), p011 = P(-hx, sy, hz);
            QuadFacing(m, mat, p000, p100, p110, p010, -fwd, uvScale);
            QuadFacing(m, mat, p101, p001, p011, p111, fwd, uvScale);
            QuadFacing(m, mat, p001, p000, p010, p011, -right, uvScale);
            QuadFacing(m, mat, p100, p101, p111, p110, right, uvScale);
            QuadFacing(m, mat, p010, p110, p111, p011, V3.Up, uvScale);
            if (bottom) QuadFacing(m, mat, p000, p100, p101, p001, -V3.Up, uvScale);
        }

        static void WallQuad(MeshData m, int mat, Side sd, float a0, float a1, float y0, float y1, float uvScale, float yBase)
        {
            if (a1 - a0 < 1e-3f || y1 - y0 < 1e-3f) return;
            m.Quad(mat, sd.P(a0, y0), sd.P(a1, y0), sd.P(a1, y1), sd.P(a0, y1),
                new V2((sd.uOff + a0) / uvScale, (yBase + y0) / uvScale), new V2((sd.uOff + a1) / uvScale, (yBase + y0) / uvScale),
                new V2((sd.uOff + a1) / uvScale, (yBase + y1) / uvScale), new V2((sd.uOff + a0) / uvScale, (yBase + y1) / uvScale));
        }

        static void WallWithOpenings(MeshData m, int mat, Side sd, float y0, float y1, List<Opening> ops, float uvScale, float yBase)
        {
            ops.Sort((p, q) => p.a0.CompareTo(q.a0));
            float cursor = 0;
            foreach (var op in ops)
            {
                if (op.a0 > cursor) WallQuad(m, mat, sd, cursor, op.a0, y0, y1, uvScale, yBase);
                WallQuad(m, mat, sd, op.a0, op.a1, y0, Math.Max(y0, op.y0), uvScale, yBase);
                WallQuad(m, mat, sd, op.a0, op.a1, Math.Min(y1, op.y1), y1, uvScale, yBase);
                cursor = Math.Max(cursor, op.a1);
            }
            if (cursor < sd.len) WallQuad(m, mat, sd, cursor, sd.len, y0, y1, uvScale, yBase);
        }

        static int Hash(BuildingSpec b, int a, int c = 0) => (int)(Rng.Hash(b.seed, a, c) & 0x7fffffff);
        static float Hash01(BuildingSpec b, int a, int c = 0) => Rng.Hash01(b.seed, a, c);

        // ------------------------------------------------------------------ styles

        static Style StyleFor(BuildingSpec b)
        {
            var st = new Style
            {
                glass = MatId.Make(MatSlot.Glass),
                frame = MatId.Make(MatSlot.Frame, 0),
                plinth = MatId.Make(MatSlot.Concrete),
                trim = MatId.Make(MatSlot.Plaster, Palette.OldTownBase + 10),
                door = MatId.Make(MatSlot.Door, (b.seed >> 3) & 7),
                roof = MatId.Make(MatSlot.RoofFlat),
                soffit = MatId.Make(MatSlot.Plaster, Palette.OldTownBase + 10),
            };
            int wt = b.wallTint;
            switch (b.style)
            {
                case BuildingStyle.SaxonHouse:
                case BuildingStyle.BaroqueHouse:
                case BuildingStyle.Townhouse:
                {
                    int v = Palette.OldTownBase + ((wt * 3 + (b.seed & 7)) & 15);
                    st.wall = MatId.Make(MatSlot.Plaster, v);
                    st.facadeTex = b.style == BuildingStyle.SaxonHouse ? TexId.FacadeOld : TexId.FacadeBaroque;
                    st.facade = b.style == BuildingStyle.SaxonHouse ? MatSlot.FacadeOld : MatSlot.FacadeBaroque;
                    st.facadeVariant = v;
                    st.bayW = 3.3f; st.reveal = 0.3f;
                    st.frame = MatId.Make(MatSlot.Frame, b.style == BuildingStyle.SaxonHouse ? 1 : 0);
                    st.cornice = true; st.drainpipes = true;
                    st.shutters = b.style == BuildingStyle.SaxonHouse && Hash01(b, 1) > 0.4f;
                    st.plinth = MatId.Make(MatSlot.Stone); st.plinthH = 0.7f;
                    st.roof = MatId.Make(MatSlot.RoofTiles, Hash01(b, 2) > 0.8f ? 3 : (b.roofTint == 0 ? 0 : b.roofTint + 3));
                    st.soffit = MatId.Make(MatSlot.Wood);
                    break;
                }
                case BuildingStyle.ScheiHouse:
                {
                    int v = Palette.OldTownBase + ((wt * 5 + (b.seed & 3)) & 15);
                    st.wall = MatId.Make(MatSlot.Plaster, v);
                    st.facadeTex = TexId.FacadeOld; st.facade = MatSlot.FacadeOld; st.facadeVariant = v;
                    st.bayW = 2.8f; st.reveal = 0.26f;
                    st.frame = MatId.Make(MatSlot.Frame, 1);
                    st.plinth = MatId.Make(MatSlot.Stone); st.plinthH = 0.5f;
                    st.roof = MatId.Make(MatSlot.RoofTiles, b.roofTint == 2 ? 7 : 0);
                    st.soffit = MatId.Make(MatSlot.Wood);
                    st.drainpipes = true;
                    break;
                }
                case BuildingStyle.PanelBlock4:
                case BuildingStyle.PanelBlock10:
                case BuildingStyle.PointTower:
                {
                    int idx = BlockPaletteIndex(b);
                    bool bare = Palette.IsBarePanel(idx);
                    st.wall = bare ? MatId.Make(MatSlot.PanelConcrete, idx) : MatId.Make(MatSlot.Plaster, Palette.BlocksBase + idx);
                    st.facadeTex = TexId.FacadePanel; st.facade = MatSlot.FacadePanel; st.facadeVariant = Palette.BlocksBase + idx;
                    st.bayW = 3.0f; st.reveal = 0.14f;
                    st.balconies = true;
                    st.blankGables = b.style != BuildingStyle.PointTower;
                    st.plinthH = 0.9f;
                    st.roof = MatId.Make(MatSlot.RoofFlat);
                    break;
                }
                case BuildingStyle.ModernBlock:
                case BuildingStyle.Hotel:
                {
                    int idx = (wt + (b.seed & 7)) & 7;
                    st.wall = MatId.Make(MatSlot.ModernFacade, idx == 2 || idx == 5 ? 0 : idx);
                    st.facadeTex = b.style == BuildingStyle.Hotel ? TexId.FacadeHotel : TexId.FacadeModern;
                    st.facade = b.style == BuildingStyle.Hotel ? MatSlot.FacadeHotel : MatSlot.FacadeModern;
                    st.facadeVariant = Palette.ModernBase + (idx == 2 || idx == 5 ? 0 : idx);
                    st.bayW = 3.6f; st.reveal = 0.16f;
                    st.frame = MatId.Make(MatSlot.Frame, 2);
                    st.balconies = true; st.glassRailings = true;
                    st.plinthH = 0.35f;
                    break;
                }
                case BuildingStyle.OfficeGlass:
                    st.wall = MatId.Make(MatSlot.ModernFacade, 5);
                    st.facadeTex = TexId.FacadeOffice; st.facade = MatSlot.FacadeOffice; st.facadeVariant = 0;
                    st.bayW = 1.6f; st.reveal = 0.06f; st.mullion = false; st.sills = false;
                    st.frame = MatId.Make(MatSlot.Frame, 2);
                    st.plinthH = 0.25f;
                    break;
                case BuildingStyle.Villa:
                case BuildingStyle.Chalet:
                {
                    int v = Palette.VillaBase + ((wt + b.seed) & 7);
                    st.wall = MatId.Make(MatSlot.Plaster, v);
                    st.facadeTex = TexId.FacadeVilla; st.facade = MatSlot.FacadeVilla; st.facadeVariant = v;
                    st.bayW = 3.2f; st.reveal = 0.22f;
                    st.frame = MatId.Make(MatSlot.Frame, Hash01(b, 3) > 0.5f ? 0 : 1);
                    st.roof = b.roofTint == 1 ? MatId.Make(MatSlot.RoofMetal, 5) : MatId.Make(MatSlot.RoofTiles, b.roofTint == 2 ? 3 : 0);
                    st.soffit = MatId.Make(MatSlot.Wood);
                    st.plinthH = 0.45f; st.drainpipes = true;
                    break;
                }
                case BuildingStyle.IndustrialHall:
                case BuildingStyle.Warehouse:
                    st.wall = b.style == BuildingStyle.Warehouse ? MatId.Make(MatSlot.RoofMetal, 6) : MatId.Make(MatSlot.PanelConcrete, 2);
                    st.facadeTex = TexId.FacadeIndustrial; st.facade = MatSlot.FacadeIndustrial; st.facadeVariant = 0;
                    st.bayW = 6f; st.reveal = 0.1f; st.mullion = false; st.sills = false;
                    st.frame = MatId.Make(MatSlot.Frame, 2);
                    st.roof = MatId.Make(MatSlot.RoofMetal, 6);
                    st.plinthH = 0.3f;
                    break;
                case BuildingStyle.Kiosk:
                case BuildingStyle.ShopPavilion:
                    st.wall = MatId.Make(MatSlot.Plaster, Palette.ModernBase + 1);
                    st.facadeTex = TexId.FacadeShop; st.facade = MatSlot.FacadeShop; st.facadeVariant = 0;
                    st.bayW = 3f; st.reveal = 0.1f; st.sills = false; st.mullion = false;
                    st.frame = MatId.Make(MatSlot.Frame, 2);
                    st.plinthH = 0.2f;
                    break;
                default:
                    st.wall = MatId.Make(MatSlot.Plaster, Palette.OldTownBase + 10);
                    break;
            }
            var L = TextureSynth.FacadeLayout(st.facadeTex);
            st.winWf = L.winW; st.winHf = L.winH; st.winYf = L.winY;
            return st;
        }

        public static int BlockPaletteIndex(BuildingSpec b)
        {
            int wt = b.wallTint;
            if (wt < 4) return wt % 3;
            return 3 + (((wt - 4) * 2 + (b.seed & 1)) % 13);
        }

        static int Bays(float len, float bayW) => Math.Max(1, (int)Math.Round(len / bayW));

        // ------------------------------------------------------------------ public API

        /// <summary>Detailed geometry, appended to <paramref name="m"/>.</summary>
        public static void Lod0(BuildingSpec b, V3 origin, SignSpec sign, MeshData m)
        {
            if (b.isNew && b.stage < 3) { ConstructionSite(m, b, origin, true, sign); return; }
            switch (b.style)
            {
                case BuildingStyle.GarageRow: Garages(m, b, origin, true); return;
                case BuildingStyle.Church: Church(m, b, origin, true); return;
                case BuildingStyle.Kiosk: Kiosk(m, b, origin, sign); return;
            }
            Generic(m, b, origin, sign);
        }

        /// <summary>Far geometry: plinth, textured walls, roof. Appended to a chunk mesh.</summary>
        public static void Lod1(BuildingSpec b, V3 origin, MeshData m)
        {
            if (b.isNew && b.stage < 3) { ConstructionSite(m, b, origin, false, default); return; }
            switch (b.style)
            {
                case BuildingStyle.GarageRow: Garages(m, b, origin, false); return;
                case BuildingStyle.Church: Church(m, b, origin, false); return;
                case BuildingStyle.Kiosk: Kiosk(m, b, origin, default); return;
            }
            GenericLod1(m, b, origin);
        }

        // ------------------------------------------------------------------ generic building

        static void Plinth(MeshData m, Frame fr, BuildingSpec b, Style st)
        {
            float below = b.minY - b.baseY;
            LBox(m, st.plinth, fr.P(0, below, 0), fr.r, fr.f, fr.hw * 2f + 0.12f, st.plinthH - below, fr.hd * 2f + 0.12f, 2f);
        }

        static void Generic(MeshData m, BuildingSpec b, V3 origin, SignSpec sign)
        {
            var st = StyleFor(b);
            var fr = MakeFrame(b, origin);
            var sides = Sides(fr);
            float fh = b.floorHeight;
            float H = b.WallHeight;
            float yBase = b.baseY;
            Plinth(m, fr, b, st);
            var ops = new List<Opening>(32);
            bool isBlock = b.style == BuildingStyle.PanelBlock4 || b.style == BuildingStyle.PanelBlock10 || b.style == BuildingStyle.PointTower;
            bool oldTown = b.style == BuildingStyle.SaxonHouse || b.style == BuildingStyle.BaroqueHouse || b.style == BuildingStyle.Townhouse;
            bool shopsFront = b.groundShops || b.style == BuildingStyle.ShopPavilion;
            float parapet = b.roof == RoofType.Flat ? (isBlock ? 0.9f : 0.6f) : 0f;
            int glassLitSeed = b.seed;

            foreach (var sd in sides)
            {
                int nb = Bays(sd.len, st.bayW);
                float bw = sd.len / nb;
                bool front = sd.index == 0, back = sd.index == 2;
                bool gable = (sd.index == 1 || sd.index == 3) && st.blankGables && sd.len < 16f;
                for (int f = 0; f < b.floors; f++)
                {
                    float y0 = f * fh, y1 = y0 + fh;
                    ops.Clear();
                    if (!gable)
                    {
                        for (int bay = 0; bay < nb; bay++)
                        {
                            float cx = (bay + 0.5f) * bw;
                            var op = new Opening { bay = bay, kind = OpKind.Window };
                            if (f == 0 && front && shopsFront)
                            {
                                op.kind = OpKind.Shop;
                                op.a0 = bay * bw + 0.35f; op.a1 = (bay + 1) * bw - 0.35f;
                                op.y0 = st.plinthH + 0.1f; op.y1 = Math.Min(fh - 0.6f, 3.2f);
                                ops.Add(op);
                                continue;
                            }
                            if (f == 0 && front && isBlock && IsEntranceBay(bay, nb, b.entrances))
                            {
                                op.kind = OpKind.Door;
                                op.a0 = cx - 0.8f; op.a1 = cx + 0.8f; op.y0 = st.plinthH; op.y1 = st.plinthH + 2.3f;
                                ops.Add(op);
                                continue;
                            }
                            if (f == 0 && front && oldTown && nb >= 3 && bay == nb / 2 && Hash01(b, 10) > 0.35f)
                            {
                                op.kind = OpKind.Gate;
                                op.a0 = cx - 1.35f; op.a1 = cx + 1.35f; op.y0 = 0f; op.y1 = Math.Min(fh - 0.4f, 3.4f);
                                ops.Add(op);
                                continue;
                            }
                            if (f == 0 && (b.style == BuildingStyle.Villa || b.style == BuildingStyle.ScheiHouse || b.style == BuildingStyle.Chalet) && front && bay == nb / 2)
                            {
                                op.kind = OpKind.Door;
                                op.a0 = cx - 0.5f; op.a1 = cx + 0.5f; op.y0 = st.plinthH; op.y1 = st.plinthH + 2.15f;
                                ops.Add(op);
                                continue;
                            }
                            float ww = st.winWf * bw, wh = st.winHf * fh, wy = st.winYf * fh;
                            bool balcony = st.balconies && f >= 1 && (front || back) && (bay % 2 == (b.seed & 1)) && nb >= 2;
                            if (balcony)
                            {
                                op.kind = OpKind.BalconyDoor;
                                op.a0 = cx - ww * 0.5f; op.a1 = cx + ww * 0.5f; op.y0 = y0 + 0.05f; op.y1 = y0 + Math.Min(fh - 0.35f, wy + wh);
                            }
                            else
                            {
                                op.a0 = cx - ww * 0.5f; op.a1 = cx + ww * 0.5f; op.y0 = y0 + wy; op.y1 = y0 + wy + wh;
                                if (f == 0) { op.y0 = Math.Max(op.y0, st.plinthH + 0.5f); op.y1 = Math.Max(op.y1, op.y0 + 0.6f); }
                            }
                            ops.Add(op);
                        }
                    }
                    WallWithOpenings(m, st.wall, sd, y0, y1, ops, 3f, yBase);
                    foreach (var op in ops) FillOpening(m, b, st, sd, op, glassLitSeed + f * 131 + sd.index * 17);
                    // Balconies.
                    if (st.balconies)
                        foreach (var op in ops)
                            if (op.kind == OpKind.BalconyDoor) Balcony(m, b, st, sd, (op.a0 + op.a1) * 0.5f, bw, y0, fh, f == b.floors - 1);
                }
                // Parapet band above the top floor (walls continue up to hide the roof edge).
                if (parapet > 0) WallQuad(m, st.wall, sd, 0, sd.len, H, H + parapet, 3f, yBase);
                // Shop sign over the front ground floor.
                if (front && shopsFront)
                {
                    float sy = Math.Min(fh - 0.6f, 3.2f) + 0.15f;
                    if (sign.has) SignBoard(m, sd, sd.len * 0.5f, Math.Min(sd.len - 0.8f, 9f), sy, 0.75f, sign);
                    if (Hash01(b, 40) > 0.45f) Awning(m, sd, 0.4f, sd.len - 0.4f, sy - 0.1f, MatId.Make(MatSlot.Awning, Hash(b, 41) & 7));
                }
                // Entrance canopies and steps for blocks.
                if (front && isBlock)
                    for (int bay = 0; bay < nb; bay++)
                        if (IsEntranceBay(bay, nb, b.entrances))
                        {
                            float cx = (bay + 0.5f) * bw;
                            V3 cpos = sd.P(cx, st.plinthH + 2.55f, -0.7f);
                            LBox(m, MatId.Make(MatSlot.Concrete), cpos, sd.dir, sd.nrm, 2.6f, 0.14f, 1.4f, 2f, true);
                            for (int step = 0; step < 3; step++)
                            {
                                float sh = st.plinthH * (step + 1) / 3f;
                                float depth = 0.3f * (3 - step);
                                LBox(m, MatId.Make(MatSlot.Concrete), sd.P(cx, 0, -depth * 0.5f), sd.dir, sd.nrm, 2.2f, sh, depth, 2f);
                            }
                        }
                // Cornices on old town buildings.
                if (st.cornice)
                {
                    for (int f = 1; f < b.floors; f++) Ledge(m, st.trim, sd, f * fh - 0.1f, 0.2f, 0.09f);
                    Ledge(m, st.trim, sd, H - 0.35f, 0.35f, 0.3f);
                }
            }

            if (st.drainpipes)
            {
                var dp = MatId.Make(MatSlot.Metal);
                foreach (var sd in sides)
                {
                    V3 p = sd.s + sd.nrm * 0.1f + sd.dir * 0.12f;
                    m.Tube(dp, p + V3.Up * 0.1f, p + V3.Up * (H - 0.1f), 0.05f, 0.05f, 6);
                }
            }

            Roof(m, b, st, fr, H, parapet, true);
        }

        static bool IsEntranceBay(int bay, int nb, int entrances)
        {
            entrances = Math.Max(1, Math.Min(entrances, Math.Max(1, nb / 3)));
            for (int e = 0; e < entrances; e++)
            {
                int eb = (int)((e + 0.5f) * nb / entrances);
                if (eb == bay) return true;
            }
            return false;
        }

        static void FillOpening(MeshData m, BuildingSpec b, Style st, Side sd, Opening op, int seed)
        {
            float depth = op.kind == OpKind.Gate ? 0.45f : op.kind == OpKind.Shop ? 0.12f : st.reveal;
            int revealMat = op.kind == OpKind.Gate ? st.wall : (op.kind == OpKind.Shop ? MatId.Make(MatSlot.DarkMetal) : st.frame);
            V3 bl = sd.P(op.a0, op.y0), br = sd.P(op.a1, op.y0), tr = sd.P(op.a1, op.y1), tl = sd.P(op.a0, op.y1);
            V3 bli = sd.P(op.a0, op.y0, depth), bri = sd.P(op.a1, op.y0, depth), tri = sd.P(op.a1, op.y1, depth), tli = sd.P(op.a0, op.y1, depth);
            // Jambs, sill reveal and lintel reveal.
            m.QuadUV(revealMat, bl, bli, tli, tl, 1f);
            m.QuadUV(revealMat, bri, br, tr, tri, 1f);
            if (op.y0 > 0.01f) m.QuadUV(revealMat, bl, br, bri, bli, 1f);
            m.QuadUV(revealMat, tli, tri, tr, tl, 1f);

            switch (op.kind)
            {
                case OpKind.Door:
                case OpKind.Gate:
                {
                    int dm = op.kind == OpKind.Gate ? MatId.Make(MatSlot.Wood) : st.door;
                    m.Quad(dm, bli, bri, tri, tli, new V2(0, 0), new V2(1, 0), new V2(1, 1), new V2(0, 1));
                    if (op.kind == OpKind.Door && (b.style == BuildingStyle.PanelBlock4 || b.style == BuildingStyle.PanelBlock10 || b.style == BuildingStyle.PointTower))
                    {
                        // Glazed upper half of the block entrance door.
                        float gy0 = op.y0 + (op.y1 - op.y0) * 0.45f, gy1 = op.y1 - 0.12f;
                        m.QuadUV(st.glass, sd.P(op.a0 + 0.12f, gy0, depth - 0.01f), sd.P(op.a1 - 0.12f, gy0, depth - 0.01f), sd.P(op.a1 - 0.12f, gy1, depth - 0.01f), sd.P(op.a0 + 0.12f, gy1, depth - 0.01f), 1f);
                    }
                    break;
                }
                default:
                {
                    bool lit = Rng.Hash01(seed, (int)(op.a0 * 10f), 3) < (op.kind == OpKind.Shop ? 0.85f : 0.36f);
                    int gm = lit ? MatId.Make(MatSlot.GlassLit, Rng.Hash01(seed, 7, (int)op.a1) > 0.8f ? 1 : 0) : st.glass;
                    m.QuadUV(gm, bli, bri, tri, tli, 1f);
                    if (st.mullion && op.a1 - op.a0 > 1.0f)
                    {
                        float mx = (op.a0 + op.a1) * 0.5f;
                        m.QuadUV(st.frame, sd.P(mx - 0.035f, op.y0, depth - 0.03f), sd.P(mx + 0.035f, op.y0, depth - 0.03f), sd.P(mx + 0.035f, op.y1, depth - 0.03f), sd.P(mx - 0.035f, op.y1, depth - 0.03f), 1f);
                        if (op.kind == OpKind.Window && op.y1 - op.y0 > 1.4f)
                        {
                            float ty = op.y0 + (op.y1 - op.y0) * 0.68f;
                            m.QuadUV(st.frame, sd.P(op.a0, ty - 0.035f, depth - 0.03f), sd.P(op.a1, ty - 0.035f, depth - 0.03f), sd.P(op.a1, ty + 0.035f, depth - 0.03f), sd.P(op.a0, ty + 0.035f, depth - 0.03f), 1f);
                        }
                    }
                    if (st.sills && op.kind == OpKind.Window)
                    {
                        // Outer sill: top and front faces.
                        int sm = MatId.Make(MatSlot.Metal);
                        V3 s0 = sd.P(op.a0 - 0.05f, op.y0, -0.07f), s1 = sd.P(op.a1 + 0.05f, op.y0, -0.07f);
                        V3 s2 = sd.P(op.a1 + 0.05f, op.y0, 0.02f), s3 = sd.P(op.a0 - 0.05f, op.y0, 0.02f);
                        m.QuadUV(sm, s0, s1, s2, s3, 1f);
                        m.QuadUV(sm, s0 - V3.Up * 0.05f, s1 - V3.Up * 0.05f, s1, s0, 1f);
                    }
                    if (st.shutters && op.kind == OpKind.Window)
                    {
                        int shm = MatId.Make(MatSlot.Shutter, Hash(b, 50) & 7);
                        float w = (op.a1 - op.a0) * 0.5f;
                        m.QuadUV(shm, sd.P(op.a0 - w - 0.02f, op.y0, -0.04f), sd.P(op.a0 - 0.02f, op.y0, -0.04f), sd.P(op.a0 - 0.02f, op.y1, -0.04f), sd.P(op.a0 - w - 0.02f, op.y1, -0.04f), 1f);
                        m.QuadUV(shm, sd.P(op.a1 + 0.02f, op.y0, -0.04f), sd.P(op.a1 + w + 0.02f, op.y0, -0.04f), sd.P(op.a1 + w + 0.02f, op.y1, -0.04f), sd.P(op.a1 + 0.02f, op.y1, -0.04f), 1f);
                    }
                    break;
                }
            }
        }

        static void Balcony(MeshData m, BuildingSpec b, Style st, Side sd, float cx, float bw, float y0, float fh, bool topFloor)
        {
            float w = bw - 0.25f, d = st.glassRailings ? 1.5f : 1.15f;
            int slab = MatId.Make(MatSlot.Concrete);
            V3 right = sd.dir, outw = sd.nrm;
            // Slab.
            LBox(m, slab, sd.P(cx, y0 - 0.16f, -d * 0.5f), right, outw, w, 0.16f, d, 2f, true);
            if (st.glassRailings)
            {
                int g = MatId.Make(MatSlot.CarGlass);
                V3 f0 = sd.P(cx - w * 0.5f, y0, -d), f1 = sd.P(cx + w * 0.5f, y0, -d);
                QuadFacing(m, g, f0, f1, f1 + V3.Up * 1.05f, f0 + V3.Up * 1.05f, outw, 1f);
                QuadFacing(m, g, f1, f0, f0 + V3.Up * 1.05f, f1 + V3.Up * 1.05f, -outw, 1f);
                LBox(m, MatId.Make(MatSlot.DarkMetal), sd.P(cx, y0 + 1.05f, -d), right, outw, w, 0.05f, 0.06f, 1f);
                return;
            }
            bool closed = Rng.Hash01(b.seed, (int)(cx * 10), (int)(y0 * 10)) > 0.45f;
            int par = Rng.Hash01(b.seed, (int)(cx * 7), (int)(y0 * 3)) > 0.75f ? MatId.Make(MatSlot.Metal) : st.wall;
            float ph = 1.0f;
            // Parapet: front and two sides as thin boxes.
            LBox(m, par, sd.P(cx, y0, -d + 0.04f), right, outw, w, ph, 0.08f, 2f);
            LBox(m, par, sd.P(cx - w * 0.5f + 0.04f, y0, -d * 0.5f), right, outw, 0.08f, ph, d, 2f);
            LBox(m, par, sd.P(cx + w * 0.5f - 0.04f, y0, -d * 0.5f), right, outw, 0.08f, ph, d, 2f);
            if (closed)
            {
                // Closed balcony: PVC glazing above the parapet (the Romanian "balcon închis").
                float gy0 = y0 + ph, gy1 = y0 + fh - 0.2f;
                int g = Rng.Hash01(b.seed, (int)(cx * 3), (int)(y0 * 5)) > 0.7f ? MatId.Make(MatSlot.GlassLit, 0) : st.glass;
                V3 a = sd.P(cx - w * 0.5f, gy0, -d + 0.04f), bb = sd.P(cx + w * 0.5f, gy0, -d + 0.04f);
                m.QuadUV(g, a, bb, bb + V3.Up * (gy1 - gy0), a + V3.Up * (gy1 - gy0), 1f);
                int fm = MatId.Make(MatSlot.Frame, 0);
                LBox(m, fm, sd.P(cx, gy1, -d * 0.5f), right, outw, w, 0.2f, d, 1f);
                for (int k = 1; k < 3; k++)
                {
                    float mx = cx - w * 0.5f + w * k / 3f;
                    m.QuadUV(fm, sd.P(mx - 0.04f, gy0, -d + 0.02f), sd.P(mx + 0.04f, gy0, -d + 0.02f), sd.P(mx + 0.04f, gy1, -d + 0.02f), sd.P(mx - 0.04f, gy1, -d + 0.02f), 1f);
                }
                // Side glazing.
                QuadFacing(m, g, sd.P(cx - w * 0.5f, gy0, 0), sd.P(cx - w * 0.5f, gy0, -d), sd.P(cx - w * 0.5f, gy1, -d), sd.P(cx - w * 0.5f, gy1, 0), -right, 1f);
                QuadFacing(m, g, sd.P(cx + w * 0.5f, gy0, -d), sd.P(cx + w * 0.5f, gy0, 0), sd.P(cx + w * 0.5f, gy1, 0), sd.P(cx + w * 0.5f, gy1, -d), right, 1f);
            }
            else if (Rng.Hash01(b.seed, (int)(cx * 11), (int)(y0 * 13)) > 0.6f)
            {
                // Laundry line - a little life on the facade.
                int cloth = MatId.Make(MatSlot.Awning, (int)(Rng.Hash(b.seed, (int)cx) & 7));
                V3 c0 = sd.P(cx - w * 0.3f, y0 + 1.2f, -d * 0.6f);
                m.QuadDouble(cloth, c0, c0 + right * 0.5f, c0 + right * 0.5f + V3.Up * 0.6f, c0 + V3.Up * 0.6f, 1f);
            }
            if (topFloor) LBox(m, slab, sd.P(cx, y0 + fh - 0.1f, -d * 0.5f), right, outw, w, 0.1f, d, 2f, true);
        }

        static void Ledge(MeshData m, int mat, Side sd, float y, float height, float depth)
        {
            V3 a = sd.P(-depth, y, -depth), b = sd.P(sd.len + depth, y, -depth);
            V3 up = V3.Up * height;
            m.QuadUV(mat, a, b, b + up, a + up, 1f);
            V3 ai = sd.P(-depth, y + height, 0), bi = sd.P(sd.len + depth, y + height, 0);
            m.QuadUV(mat, a + up, b + up, bi, ai, 1f);
            V3 al = sd.P(-depth, y, 0), bl = sd.P(sd.len + depth, y, 0);
            m.QuadUV(mat, al, bl, b, a, 1f);
        }

        static void SignBoard(MeshData m, Side sd, float cx, float width, float y, float height, SignSpec sign)
        {
            int dm = MatId.Make(MatSlot.DarkMetal);
            float d = 0.12f;
            V3 a = sd.P(cx - width * 0.5f, y, -d), b = sd.P(cx + width * 0.5f, y, -d), c = sd.P(cx + width * 0.5f, y + height, -d), dd = sd.P(cx - width * 0.5f, y + height, -d);
            m.Quad(MatId.Make(MatSlot.Sign), a, b, c, dd, sign.uv0, new V2(sign.uv1.x, sign.uv0.y), sign.uv1, new V2(sign.uv0.x, sign.uv1.y));
            V3 ai = sd.P(cx - width * 0.5f, y, 0), bi = sd.P(cx + width * 0.5f, y, 0);
            m.QuadUV(dm, dd, c, sd.P(cx + width * 0.5f, y + height, 0), sd.P(cx - width * 0.5f, y + height, 0), 1f);
            m.QuadUV(dm, ai, bi, b, a, 1f);
            m.QuadUV(dm, ai, a, dd, sd.P(cx - width * 0.5f, y + height, 0), 1f);
            m.QuadUV(dm, b, bi, sd.P(cx + width * 0.5f, y + height, 0), c, 1f);
        }

        static void Awning(MeshData m, Side sd, float a0, float a1, float y, int mat)
        {
            float d = 1.3f, drop = 0.55f;
            V3 t0 = sd.P(a0, y, 0), t1 = sd.P(a1, y, 0);
            V3 o0 = sd.P(a0, y - drop, -d), o1 = sd.P(a1, y - drop, -d);
            QuadFacing(m, mat, o0, o1, t1, t0, V3.Up + sd.nrm, 1.5f);
            QuadFacing(m, mat, o1, o0, t0, t1, -V3.Up - sd.nrm, 1.5f);
            // Valance.
            QuadFacing(m, mat, o0 - V3.Up * 0.25f, o1 - V3.Up * 0.25f, o1, o0, sd.nrm, 1.5f);
        }

        // ------------------------------------------------------------------ roofs

        static void Roof(MeshData m, BuildingSpec b, Style st, Frame fr, float H, float parapet, bool detail)
        {
            switch (b.roof)
            {
                case RoofType.Flat:
                    FlatRoof(m, b, st, fr, H, parapet, detail);
                    break;
                case RoofType.Gable:
                    GableRoof(m, b, st, fr, H, detail);
                    break;
                case RoofType.Sawtooth:
                    Sawtooth(m, b, st, fr, H);
                    break;
                case RoofType.Mansard:
                    MansardRoof(m, b, st, fr, H, detail);
                    break;
                default:
                    HipRoof(m, b, st, fr, H, b.roof == RoofType.Pyramid, detail, 0.5f, b.roofPitchDeg);
                    break;
            }
        }

        static void FlatRoof(MeshData m, BuildingSpec b, Style st, Frame fr, float H, float parapet, bool detail)
        {
            float t = 0.25f;
            V3 a = fr.P(-fr.hw + t, H + 0.05f, -fr.hd + t), bb = fr.P(fr.hw - t, H + 0.05f, -fr.hd + t), c = fr.P(fr.hw - t, H + 0.05f, fr.hd - t), d = fr.P(-fr.hw + t, H + 0.05f, fr.hd - t);
            QuadFacing(m, st.roof, a, bb, c, d, V3.Up, 4f);
            if (parapet > 0)
            {
                // Inner faces and cap of the parapet.
                float top = H + parapet;
                int cap = MatId.Make(MatSlot.Concrete);
                V3[] outer = { fr.P(-fr.hw, top, -fr.hd), fr.P(fr.hw, top, -fr.hd), fr.P(fr.hw, top, fr.hd), fr.P(-fr.hw, top, fr.hd) };
                V3[] inner = { fr.P(-fr.hw + t, top, -fr.hd + t), fr.P(fr.hw - t, top, -fr.hd + t), fr.P(fr.hw - t, top, fr.hd - t), fr.P(-fr.hw + t, top, fr.hd - t) };
                for (int i = 0; i < 4; i++)
                {
                    int j = (i + 1) % 4;
                    QuadFacing(m, cap, outer[i], outer[j], inner[j], inner[i], V3.Up, 2f);
                    V3 inDir = (fr.c + V3.Up * top - (inner[i] + inner[j]) * 0.5f);
                    inDir.y = 0;
                    QuadFacing(m, st.wall, inner[i] - V3.Up * (parapet - 0.05f), inner[j] - V3.Up * (parapet - 0.05f), inner[j], inner[i], inDir.Normalized, 3f);
                }
            }
            if (!detail) return;
            var rng = new Rng(b.seed ^ 0x5151);
            bool isBlock = b.style == BuildingStyle.PanelBlock4 || b.style == BuildingStyle.PanelBlock10 || b.style == BuildingStyle.PointTower;
            if (b.style == BuildingStyle.PanelBlock10 || b.style == BuildingStyle.PointTower || (b.style == BuildingStyle.ModernBlock && b.floors > 6) || b.style == BuildingStyle.Hotel || b.style == BuildingStyle.OfficeGlass)
            {
                // Elevator machine rooms, one per staircase.
                int n = Math.Max(1, Math.Min(b.entrances, 4));
                for (int i = 0; i < n; i++)
                {
                    float x = -fr.hw + fr.hw * 2f * (i + 0.5f) / n;
                    LBox(m, st.wall, fr.P(x, H, fr.hd * 0.1f), fr.r, fr.f, 3.2f, 2.6f, 4f, 3f);
                    LBox(m, MatId.Make(MatSlot.RoofFlat), fr.P(x, H + 2.6f, fr.hd * 0.1f), fr.r, fr.f, 3.5f, 0.12f, 4.3f, 3f);
                }
            }
            if (isBlock)
            {
                // TV antennas and satellite dishes.
                int dishes = rng.Range(2, 7);
                for (int i = 0; i < dishes; i++)
                {
                    var p = fr.P(rng.Range(-fr.hw + 1f, fr.hw - 1f), H, rng.Range(-fr.hd + 1f, fr.hd - 1f));
                    m.Tube(MatId.Make(MatSlot.Metal), p, p + V3.Up * 1.1f, 0.03f, 0.03f, 4);
                    var dirV = new V3(rng.Range(-1f, 1f), 0.6f, rng.Range(-1f, 1f)).Normalized;
                    m.Tube(MatId.Make(MatSlot.Plastic), p + V3.Up * 1.1f, p + V3.Up * 1.1f + dirV * 0.12f, 0.35f, 0.42f, 10, true);
                }
                int ant = rng.Range(1, 4);
                for (int i = 0; i < ant; i++)
                {
                    var p = fr.P(rng.Range(-fr.hw + 1f, fr.hw - 1f), H, rng.Range(-fr.hd + 1f, fr.hd - 1f));
                    m.Tube(MatId.Make(MatSlot.Metal), p, p + V3.Up * 3f, 0.025f, 0.02f, 4);
                    for (int k = 0; k < 4; k++)
                        m.Tube(MatId.Make(MatSlot.Metal), p + V3.Up * (2f + k * 0.25f) - fr.r * 0.6f, p + V3.Up * (2f + k * 0.25f) + fr.r * 0.6f, 0.012f, 0.012f, 3);
                }
            }
            if (b.style == BuildingStyle.OfficeGlass || b.style == BuildingStyle.ModernBlock || b.style == BuildingStyle.ShopPavilion || b.style == BuildingStyle.IndustrialHall)
            {
                int ac = rng.Range(1, 5);
                for (int i = 0; i < ac; i++)
                    LBox(m, MatId.Make(MatSlot.Metal), fr.P(rng.Range(-fr.hw + 1.5f, fr.hw - 1.5f), H, rng.Range(-fr.hd + 1.5f, fr.hd - 1.5f)), fr.r, fr.f, 1.6f, 1.1f, 1.2f, 1f);
            }
        }

        static void GableRoof(MeshData m, BuildingSpec b, Style st, Frame fr, float H, bool detail)
        {
            bool alongRight = fr.hw >= fr.hd;
            if (b.style == BuildingStyle.ScheiHouse) alongRight = false; // gable faces the street
            V3 ax = alongRight ? fr.r : fr.f, cx = alongRight ? fr.f : fr.r;
            float a = alongRight ? fr.hw : fr.hd, w = alongRight ? fr.hd : fr.hw;
            float tan = Mathx.Tan(b.roofPitchDeg * Mathx.Deg2Rad);
            float rise = w * tan, ov = 0.55f, gov = 0.35f, th = 0.18f;
            V3 C = fr.c + V3.Up * H;
            V3 E(float al, float ac, float y) => C + ax * al + cx * ac + V3.Up * y;
            float ridgeY = rise, eaveY = -ov * tan;
            // Two slopes (top and underside).
            foreach (float s in new[] { -1f, 1f })
            {
                V3 e0 = E(-(a + gov), s * (w + ov), eaveY), e1 = E(a + gov, s * (w + ov), eaveY);
                V3 r0 = E(-(a + gov), 0, ridgeY), r1 = E(a + gov, 0, ridgeY);
                V3 outward = (cx * s * rise + V3.Up * w).Normalized;
                QuadFacing(m, st.roof, e0, e1, r1, r0, outward, 3f);
                QuadFacing(m, st.soffit, e0 - V3.Up * th, e1 - V3.Up * th, r1 - V3.Up * th, r0 - V3.Up * th, -outward, 3f);
                // Fascia board along the eave.
                QuadFacing(m, st.soffit, e0 - V3.Up * th, e1 - V3.Up * th, e1, e0, cx * s, 1f);
            }
            // Gable walls.
            foreach (float s in new[] { -1f, 1f })
            {
                TriFacing(m, st.wall, E(s * a, -w, 0), E(s * a, w, 0), E(s * a, 0, ridgeY), ax * s, 3f);
                // Barge boards (roof edge thickness at the gable).
                V3 g0 = E(s * (a + gov), -(w + ov), eaveY), g1 = E(s * (a + gov), 0, ridgeY), g2 = E(s * (a + gov), w + ov, eaveY);
                QuadFacing(m, st.soffit, g0 - V3.Up * th, g1 - V3.Up * th, g1, g0, ax * s, 1f);
                QuadFacing(m, st.soffit, g1 - V3.Up * th, g2 - V3.Up * th, g2, g1, ax * s, 1f);
            }
            if (detail) Chimneys(m, b, C, ax, cx, a, ridgeY);
        }

        static void HipRoof(MeshData m, BuildingSpec b, Style st, Frame fr, float H, bool pyramid, bool detail, float ov, float pitchDeg)
        {
            bool alongRight = fr.hw >= fr.hd;
            V3 ax = alongRight ? fr.r : fr.f, cx = alongRight ? fr.f : fr.r;
            float a = (alongRight ? fr.hw : fr.hd) + ov, w = (alongRight ? fr.hd : fr.hw) + ov;
            float tan = Mathx.Tan(pitchDeg * Mathx.Deg2Rad);
            float rise = w * tan;
            float ridgeHalf = pyramid ? 0f : Math.Max(0f, a - w);
            V3 C = fr.c + V3.Up * (H - ov * tan);
            V3 E(float al, float ac, float y) => C + ax * al + cx * ac + V3.Up * y;
            V3 c00 = E(-a, -w, 0), c10 = E(a, -w, 0), c11 = E(a, w, 0), c01 = E(-a, w, 0);
            V3 r0 = E(-ridgeHalf, 0, rise), r1 = E(ridgeHalf, 0, rise);
            float th = 0.16f;
            // Long sides (trapezoids).
            QuadFacing(m, st.roof, c00, c10, r1, r0, (V3.Up * w - cx * rise).Normalized, 3f);
            QuadFacing(m, st.roof, c11, c01, r0, r1, (V3.Up * w + cx * rise).Normalized, 3f);
            // Ends (triangles).
            TriFacing(m, st.roof, c01, c00, r0, (V3.Up * w - ax * rise).Normalized, 3f);
            TriFacing(m, st.roof, c10, c11, r1, (V3.Up * w + ax * rise).Normalized, 3f);
            // Soffit (flat underside of the overhang) and fascia.
            QuadFacing(m, st.soffit, c00 - V3.Up * th, c10 - V3.Up * th, c11 - V3.Up * th, c01 - V3.Up * th, -V3.Up, 3f);
            V3[] ring = { c00, c10, c11, c01 };
            for (int i = 0; i < 4; i++)
            {
                V3 p = ring[i], q = ring[(i + 1) % 4];
                V3 mid = (p + q) * 0.5f - C;
                mid.y = 0;
                QuadFacing(m, st.soffit, p - V3.Up * th, q - V3.Up * th, q, p, mid.Normalized, 1f);
            }
            if (detail && !pyramid) Chimneys(m, b, C, ax, cx, Math.Max(ridgeHalf, 1f), rise);
        }

        static void MansardRoof(MeshData m, BuildingSpec b, Style st, Frame fr, float H, bool detail)
        {
            float inset = Math.Min(fr.hw, fr.hd) * 0.28f;
            float lowerRise = inset * Mathx.Tan(68f * Mathx.Deg2Rad);
            V3 C = fr.c + V3.Up * H;
            V3 P(float x, float z, float y) => C + fr.r * x + fr.f * z + V3.Up * y;
            float o = 0.25f;
            V3[] lo = { P(-fr.hw - o, -fr.hd - o, 0), P(fr.hw + o, -fr.hd - o, 0), P(fr.hw + o, fr.hd + o, 0), P(-fr.hw - o, fr.hd + o, 0) };
            V3[] hi = { P(-fr.hw + inset, -fr.hd + inset, lowerRise), P(fr.hw - inset, -fr.hd + inset, lowerRise), P(fr.hw - inset, fr.hd - inset, lowerRise), P(-fr.hw + inset, fr.hd - inset, lowerRise) };
            for (int i = 0; i < 4; i++)
            {
                int j = (i + 1) % 4;
                V3 mid = (lo[i] + lo[j]) * 0.5f - C;
                mid.y = 0;
                QuadFacing(m, st.roof, lo[i], lo[j], hi[j], hi[i], (mid.Normalized + V3.Up * 0.4f).Normalized, 3f);
            }
            // Upper shallow hip on the inset rectangle.
            var upper = new Frame { c = fr.c, r = fr.r, f = fr.f, hw = fr.hw - inset, hd = fr.hd - inset };
            HipRoof(m, b, st, upper, H + lowerRise, false, false, 0f, 18f);
            // Dormers on the lower slope of the front.
            if (detail)
            {
                int n = Math.Max(1, (int)(fr.hw * 2f / 4f));
                for (int i = 0; i < n; i++)
                {
                    float x = -fr.hw + fr.hw * 2f * (i + 0.5f) / n;
                    V3 basePos = P(x, fr.hd - inset * 0.6f, lowerRise * 0.25f);
                    LBox(m, st.wall, basePos, fr.r, fr.f, 1.1f, 1.4f, 0.8f, 2f);
                    V3 gp = basePos + fr.f * 0.41f;
                    QuadFacing(m, st.glass, gp - fr.r * 0.35f + V3.Up * 0.25f, gp + fr.r * 0.35f + V3.Up * 0.25f, gp + fr.r * 0.35f + V3.Up * 1.15f, gp - fr.r * 0.35f + V3.Up * 1.15f, fr.f, 1f);
                    HipRoof(m, b, st, new Frame { c = basePos + V3.Up * 1.4f - V3.Up * H, r = fr.r, f = fr.f, hw = 0.55f, hd = 0.4f }, H, true, false, 0.1f, 40f);
                }
            }
        }

        static void Sawtooth(MeshData m, BuildingSpec b, Style st, Frame fr, float H)
        {
            int n = Math.Max(2, (int)Math.Round(fr.hd * 2f / 9f));
            float tooth = fr.hd * 2f / n, rise = 2.6f;
            V3 C = fr.c + V3.Up * H;
            V3 P(float x, float z, float y) => C + fr.r * x + fr.f * z + V3.Up * y;
            for (int k = 0; k < n; k++)
            {
                float z0 = -fr.hd + k * tooth, z1 = z0 + tooth;
                V3 a = P(-fr.hw, z0, 0), bb = P(fr.hw, z0, 0), c = P(fr.hw, z1, rise), d = P(-fr.hw, z1, rise);
                QuadFacing(m, st.roof, a, bb, c, d, (V3.Up * tooth - fr.f * rise).Normalized, 3f);
                // North-light glazing on the vertical face.
                QuadFacing(m, st.glass, P(-fr.hw, z1, 0.3f), P(fr.hw, z1, 0.3f), P(fr.hw, z1, rise - 0.2f), P(-fr.hw, z1, rise - 0.2f), fr.f, 2f);
                QuadFacing(m, st.wall, P(-fr.hw, z1, 0), P(fr.hw, z1, 0), P(fr.hw, z1, 0.3f), P(-fr.hw, z1, 0.3f), fr.f, 2f);
                TriFacing(m, st.wall, P(-fr.hw, z0, 0), P(-fr.hw, z1, 0), P(-fr.hw, z1, rise), -fr.r, 3f);
                TriFacing(m, st.wall, P(fr.hw, z0, 0), P(fr.hw, z1, 0), P(fr.hw, z1, rise), fr.r, 3f);
            }
        }

        static void Chimneys(MeshData m, BuildingSpec b, V3 C, V3 ax, V3 cx, float a, float ridgeY)
        {
            int n = 1 + (b.seed & 1);
            int brick = MatId.Make(MatSlot.Brick);
            for (int i = 0; i < n; i++)
            {
                float al = (n == 1 ? 0.3f : (i == 0 ? -0.5f : 0.5f)) * a;
                float ac = ((b.seed >> (4 + i)) & 1) == 0 ? -0.6f : 0.6f;
                V3 p = C + ax * al + cx * ac;
                LBox(m, brick, p, ax, cx, 0.6f, ridgeY + 0.9f, 0.6f, 1f);
                LBox(m, MatId.Make(MatSlot.Concrete), p + V3.Up * (ridgeY + 0.9f), ax, cx, 0.75f, 0.08f, 0.75f, 1f);
            }
        }

        // ------------------------------------------------------------------ far LOD

        static void GenericLod1(MeshData m, BuildingSpec b, V3 origin)
        {
            var st = StyleFor(b);
            var fr = MakeFrame(b, origin);
            var sides = Sides(fr);
            float fh = b.floorHeight, H = b.WallHeight;
            Plinth(m, fr, b, st);
            bool shopsFront = b.groundShops || b.style == BuildingStyle.ShopPavilion;
            float parapet = b.roof == RoofType.Flat ? 0.8f : 0f;
            int facadeMat = MatId.Make(st.facade, st.facadeVariant);
            int shopMat = MatId.Make(MatSlot.FacadeShop);
            foreach (var sd in sides)
            {
                int nb = Bays(sd.len, st.bayW);
                bool gable = (sd.index == 1 || sd.index == 3) && st.blankGables && sd.len < 16f;
                if (gable)
                {
                    WallQuad(m, st.wall, sd, 0, sd.len, 0, H + parapet, 3f, b.baseY);
                    continue;
                }
                float u1 = nb / 4f;
                float startY = 0;
                if (sd.index == 0 && shopsFront)
                {
                    m.Quad(shopMat, sd.P(0, 0), sd.P(sd.len, 0), sd.P(sd.len, fh), sd.P(0, fh), new V2(0, 0), new V2(u1, 0), new V2(u1, 0.25f), new V2(0, 0.25f));
                    startY = fh;
                }
                if (H > startY)
                {
                    float v0 = startY / fh / 4f, v1 = H / fh / 4f;
                    m.Quad(facadeMat, sd.P(0, startY), sd.P(sd.len, startY), sd.P(sd.len, H), sd.P(0, H), new V2(0, v0), new V2(u1, v0), new V2(u1, v1), new V2(0, v1));
                }
                if (parapet > 0) WallQuad(m, st.wall, sd, 0, sd.len, H, H + parapet, 3f, b.baseY);
            }
            if (b.roof == RoofType.Flat)
            {
                V3 a = fr.P(-fr.hw, H + parapet - 0.3f, -fr.hd), bb = fr.P(fr.hw, H + parapet - 0.3f, -fr.hd), c = fr.P(fr.hw, H + parapet - 0.3f, fr.hd), d = fr.P(-fr.hw, H + parapet - 0.3f, fr.hd);
                QuadFacing(m, st.roof, a, bb, c, d, V3.Up, 4f);
            }
            else Roof(m, b, st, fr, H, 0f, false);
        }

        // ------------------------------------------------------------------ special types

        static void Garages(MeshData m, BuildingSpec b, V3 origin, bool detail)
        {
            var fr = MakeFrame(b, origin);
            var sides = Sides(fr);
            float H = 2.6f;
            int wall = MatId.Make(MatSlot.PanelConcrete, 1);
            LBox(m, MatId.Make(MatSlot.Concrete), fr.P(0, b.minY - b.baseY, 0), fr.r, fr.f, fr.hw * 2f + 0.1f, 0.25f - (b.minY - b.baseY), fr.hd * 2f + 0.1f, 2f);
            var front = sides[0];
            int n = Math.Max(1, (int)Math.Round(front.len / 3.1f));
            float gw = front.len / n;
            var ops = new List<Opening>();
            for (int i = 0; i < n; i++) ops.Add(new Opening { a0 = i * gw + 0.3f, a1 = (i + 1) * gw - 0.3f, y0 = 0.25f, y1 = 2.25f, kind = OpKind.Garage, bay = i });
            WallWithOpenings(m, wall, front, 0, H, ops, 3f, b.baseY);
            foreach (var op in ops)
            {
                int dm = MatId.Make(MatSlot.Door, (int)(Rng.Hash(b.seed, op.bay) & 7));
                V3 bl = front.P(op.a0, op.y0, 0.08f), br = front.P(op.a1, op.y0, 0.08f), tr = front.P(op.a1, op.y1, 0.08f), tl = front.P(op.a0, op.y1, 0.08f);
                m.Quad(dm, bl, br, tr, tl, new V2(0, 0), new V2(1, 0), new V2(1, 1), new V2(0, 1));
                if (detail)
                {
                    m.QuadUV(wall, front.P(op.a0, op.y0), front.P(op.a0, op.y0, 0.08f), front.P(op.a0, op.y1, 0.08f), front.P(op.a0, op.y1), 1f);
                    m.QuadUV(wall, front.P(op.a1, op.y0, 0.08f), front.P(op.a1, op.y0), front.P(op.a1, op.y1), front.P(op.a1, op.y1, 0.08f), 1f);
                    m.QuadUV(wall, front.P(op.a0, op.y1, 0.08f), front.P(op.a1, op.y1, 0.08f), front.P(op.a1, op.y1), front.P(op.a0, op.y1), 1f);
                }
            }
            for (int i = 1; i < 4; i++) WallQuad(m, wall, sides[i], 0, sides[i].len, 0, H, 3f, b.baseY);
            // Overhanging tar roof slab.
            LBox(m, MatId.Make(MatSlot.RoofFlat), fr.P(0, H, 0.2f), fr.r, fr.f, fr.hw * 2f + 0.3f, 0.18f, fr.hd * 2f + 0.5f, 4f, true);
        }

        static void Kiosk(MeshData m, BuildingSpec b, V3 origin, SignSpec sign)
        {
            var fr = MakeFrame(b, origin);
            var sides = Sides(fr);
            float H = 2.7f;
            int body = MatId.Make(MatSlot.PaintedWood, b.seed & 7);
            LBox(m, MatId.Make(MatSlot.Concrete), fr.P(0, b.minY - b.baseY, 0), fr.r, fr.f, fr.hw * 2f + 0.2f, 0.15f - (b.minY - b.baseY), fr.hd * 2f + 0.2f, 2f);
            foreach (var sd in sides)
            {
                WallQuad(m, body, sd, 0, sd.len, 0, 0.9f, 1f, b.baseY);
                WallQuad(m, body, sd, 0, sd.len, 2.2f, H, 1f, b.baseY);
                m.QuadUV(MatId.Make(MatSlot.GlassLit, 0), sd.P(0, 0.9f, 0.02f), sd.P(sd.len, 0.9f, 0.02f), sd.P(sd.len, 2.2f, 0.02f), sd.P(0, 2.2f, 0.02f), 1f);
            }
            LBox(m, body, fr.P(0, H, 0), fr.r, fr.f, fr.hw * 2f + 0.4f, 0.15f, fr.hd * 2f + 0.4f, 1f, true);
            if (sign.has) SignBoard(m, sides[0], sides[0].len * 0.5f, sides[0].len, H - 0.45f, 0.4f, sign);
            Awning(m, sides[0], 0f, sides[0].len, 2.25f, MatId.Make(MatSlot.Awning, b.seed & 7));
        }

        static void Church(MeshData m, BuildingSpec b, V3 origin, bool detail)
        {
            var fr = MakeFrame(b, origin);
            int wall = MatId.Make(MatSlot.Plaster, Palette.OldTownBase + 10);
            int roof = MatId.Make(MatSlot.RoofMetal, 3);
            float nh = 9f;
            float nw = fr.hw * 0.8f;
            // Nave.
            var nave = new BuildingSpec { box = new Obb2(b.box.center, nw * 2f, b.box.hd * 2f * 0.8f, b.box.yaw), floors = 1, floorHeight = nh, baseY = b.baseY, minY = b.minY, roof = RoofType.Gable, roofPitchDeg = 45f, seed = b.seed, style = BuildingStyle.Church };
            var nf = MakeFrame(nave, origin);
            var st = new Style { wall = wall, roof = roof, soffit = wall, plinth = MatId.Make(MatSlot.Stone), plinthH = 0.6f, glass = MatId.Make(MatSlot.GlassLit, 0) };
            Plinth(m, nf, nave, st);
            foreach (var sd in Sides(nf))
            {
                var ops = new List<Opening>();
                if (detail && (sd.index == 1 || sd.index == 3))
                {
                    int n = Math.Max(2, (int)(sd.len / 4.5f));
                    for (int i = 0; i < n; i++)
                    {
                        float c = (i + 0.5f) * sd.len / n;
                        ops.Add(new Opening { a0 = c - 0.55f, a1 = c + 0.55f, y0 = 3f, y1 = 7f, kind = OpKind.Window });
                    }
                }
                WallWithOpenings(m, wall, sd, 0, nh, ops, 3f, b.baseY);
                foreach (var op in ops)
                {
                    m.QuadUV(wall, sd.P(op.a0, op.y0), sd.P(op.a0, op.y0, 0.4f), sd.P(op.a0, op.y1, 0.4f), sd.P(op.a0, op.y1), 1f);
                    m.QuadUV(wall, sd.P(op.a1, op.y0, 0.4f), sd.P(op.a1, op.y0), sd.P(op.a1, op.y1), sd.P(op.a1, op.y1, 0.4f), 1f);
                    m.QuadUV(st.glass, sd.P(op.a0, op.y0, 0.4f), sd.P(op.a1, op.y0, 0.4f), sd.P(op.a1, op.y1, 0.4f), sd.P(op.a0, op.y1, 0.4f), 1f);
                }
            }
            GableRoof(m, nave, st, nf, nh, false);
            // Apse at the back: a low cylinder with a cone roof.
            V3 apse = nf.P(0, 0, -nf.hd);
            m.Cylinder(wall, apse, nw * 0.9f, nh * 0.85f, 12, false);
            m.Cylinder(roof, apse + V3.Up * nh * 0.85f, nw * 1.0f, nw * 0.9f, 12, false, 0f);
            // Bell tower at the front with a spire and cross.
            float tw = Math.Min(nw * 1.1f, 5f), th = nh + 13f;
            V3 tb = nf.P(0, 0, nf.hd + tw * 0.4f);
            LBox(m, wall, tb, nf.r, nf.f, tw, th, tw, 3f);
            if (detail)
            {
                foreach (var dir in new[] { nf.f, -nf.f, nf.r, -nf.r })
                {
                    V3 side = V3.Cross(V3.Up, dir);
                    V3 p = tb + dir * (tw * 0.5f + 0.01f) + V3.Up * (th - 4f);
                    QuadFacing(m, MatId.Make(MatSlot.DarkMetal), p - side * 0.5f, p + side * 0.5f, p + side * 0.5f + V3.Up * 2.2f, p - side * 0.5f + V3.Up * 2.2f, dir, 1f);
                }
            }
            V3 sp = tb + V3.Up * th;
            int seg = 8;
            m.Cylinder(roof, sp, tw * 0.62f, tw * 2.2f, seg, false, 0.05f);
            V3 top = sp + V3.Up * tw * 2.2f;
            int gold = MatId.Make(MatSlot.Gold);
            m.Tube(gold, top, top + V3.Up * 2.2f, 0.07f, 0.07f, 6);
            m.Tube(gold, top + V3.Up * 1.5f - nf.r * 0.6f, top + V3.Up * 1.5f + nf.r * 0.6f, 0.06f, 0.06f, 6);
        }

        // ------------------------------------------------------------------ construction sites

        /// <summary>Construction stages: 0 excavation and fence, 1 concrete skeleton, 2 shell with scaffolding.</summary>
        static void ConstructionSite(MeshData m, BuildingSpec b, V3 origin, bool detail, SignSpec sign)
        {
            var fr = MakeFrame(b, origin);
            var sides = Sides(fr);
            float fh = b.floorHeight;
            int fence = MatId.Make(MatSlot.Tarp);
            int conc = MatId.Make(MatSlot.Concrete);
            // Site ground and hoarding around the plot.
            float m2 = 2.5f;
            var big = new Frame { c = fr.c, r = fr.r, f = fr.f, hw = fr.hw + m2, hd = fr.hd + m2 };
            QuadFacing(m, MatId.Make(MatSlot.Dirt), big.P(-big.hw, 0.04f, -big.hd), big.P(big.hw, 0.04f, -big.hd), big.P(big.hw, 0.04f, big.hd), big.P(-big.hw, 0.04f, big.hd), V3.Up, 6f);
            foreach (var sd in Sides(big))
            {
                if (sd.index == 0)
                {
                    // Gate gap in the middle of the front.
                    float g0 = sd.len * 0.5f - 3f, g1 = sd.len * 0.5f + 3f;
                    FencePanel(m, fence, sd, 0, g0);
                    FencePanel(m, fence, sd, g1, sd.len);
                    if (sign.has)
                    {
                        float bw = Math.Min(g0 - 1f, 9f);
                        if (bw > 2f) SignBoard(m, sd, g0 * 0.5f, bw, 0.3f, bw * 0.28f, sign);
                    }
                }
                else FencePanel(m, fence, sd, 0, sd.len);
            }
            if (!detail && b.stage == 0) return;

            int floorsBuilt = b.stage == 0 ? 0 : b.stage == 1 ? Math.Max(2, (int)(b.floors * 0.45f)) : b.floors;
            float H = floorsBuilt * fh;
            if (b.stage == 0)
            {
                // Excavation pit edges and a site container.
                LBox(m, MatId.Make(MatSlot.Dirt), fr.P(fr.hw * 0.6f, 0, -fr.hd - 1.5f), fr.r, fr.f, 6f, 1.6f, 2f, 3f);
                LBox(m, MatId.Make(MatSlot.Metal), big.P(-big.hw + 4f, 0, big.hd - 2f), fr.r, fr.f, 6f, 2.6f, 2.4f, 2f);
            }
            else
            {
                // Slabs and columns.
                for (int f = 1; f <= floorsBuilt; f++)
                    LBox(m, conc, fr.P(0, f * fh - 0.25f, 0), fr.r, fr.f, fr.hw * 2f, 0.25f, fr.hd * 2f, 3f, true);
                if (b.stage == 1)
                {
                    int nx = Math.Max(2, (int)(fr.hw * 2f / 6f)), nz = Math.Max(2, (int)(fr.hd * 2f / 6f));
                    for (int f = 0; f < floorsBuilt; f++)
                        for (int i = 0; i <= nx; i++)
                            for (int k = 0; k <= nz; k++)
                            {
                                if (!detail && (i % nx != 0 || k % nz != 0)) continue;
                                float x = -fr.hw + 0.25f + (fr.hw * 2f - 0.5f) * i / nx, z = -fr.hd + 0.25f + (fr.hd * 2f - 0.5f) * k / nz;
                                LBox(m, conc, fr.P(x, f * fh, z), fr.r, fr.f, 0.4f, fh - 0.25f, 0.4f, 2f);
                            }
                    // Staircase core.
                    LBox(m, conc, fr.P(0, 0, 0), fr.r, fr.f, 3f, H + 2f, 5f, 3f);
                }
                else
                {
                    // Masonry shell (aerated concrete blocks) with empty window openings.
                    int shell = MatId.Make(MatSlot.Concrete, 1);
                    var ops = new List<Opening>();
                    foreach (var sd in sides)
                    {
                        int nb = Bays(sd.len, 3.2f);
                        float bw = sd.len / nb;
                        for (int f = 0; f < floorsBuilt; f++)
                        {
                            ops.Clear();
                            for (int bay = 0; bay < nb; bay++)
                            {
                                float cx = (bay + 0.5f) * bw;
                                ops.Add(new Opening { a0 = cx - 0.8f, a1 = cx + 0.8f, y0 = f * fh + 0.9f, y1 = f * fh + 2.4f, kind = OpKind.Window });
                            }
                            if (detail) WallWithOpenings(m, shell, sd, f * fh, (f + 1) * fh, ops, 3f, b.baseY);
                            else WallQuad(m, shell, sd, 0, sd.len, f * fh, (f + 1) * fh, 3f, b.baseY);
                            if (detail)
                                foreach (var op in ops)
                                    m.QuadUV(MatId.Make(MatSlot.Interior), sd.P(op.a0, op.y0, 0.25f), sd.P(op.a1, op.y0, 0.25f), sd.P(op.a1, op.y1, 0.25f), sd.P(op.a0, op.y1, 0.25f), 1f);
                        }
                    }
                    // Scaffolding with safety netting on the front and one side.
                    for (int si = 0; si < 2; si++)
                    {
                        var sd = sides[si];
                        float off = 0.9f;
                        int pipe = MatId.Make(MatSlot.Scaffold);
                        int net = MatId.Make(MatSlot.SafetyNet);
                        V3 n0 = sd.P(-0.5f, 0, -off - 0.1f), n1 = sd.P(sd.len + 0.5f, 0, -off - 0.1f);
                        float nh = H + 1f;
                        m.QuadUV(net, n0, n1, n1 + V3.Up * nh, n0 + V3.Up * nh, 3f);
                        QuadFacing(m, net, n1, n0, n0 + V3.Up * nh, n1 + V3.Up * nh, -sd.nrm, 3f);
                        if (detail)
                        {
                            int cols = Math.Max(2, (int)(sd.len / 2.5f));
                            for (int i = 0; i <= cols; i++)
                            {
                                V3 p = sd.P(-0.5f + (sd.len + 1f) * i / cols, 0, -off);
                                m.Tube(pipe, p, p + V3.Up * nh, 0.03f, 0.03f, 4);
                            }
                        }
                    }
                }
            }
            if (detail || b.stage > 0) TowerCrane(m, b, big, H + 12f);
        }

        static void FencePanel(MeshData m, int mat, Side sd, float a0, float a1)
        {
            if (a1 - a0 < 0.2f) return;
            V3 a = sd.P(a0, 0), b = sd.P(a1, 0);
            m.QuadUV(mat, a, b, b + V3.Up * 2.2f, a + V3.Up * 2.2f, 2.2f);
            m.QuadUV(mat, b - sd.nrm * 0.03f, a - sd.nrm * 0.03f, a - sd.nrm * 0.03f + V3.Up * 2.2f, b - sd.nrm * 0.03f + V3.Up * 2.2f, 2.2f);
        }

        static void TowerCrane(MeshData m, BuildingSpec b, Frame site, float height)
        {
            int yellow = MatId.Make(MatSlot.Scaffold);
            V3 basePos = site.P(-site.hw + 1.5f, 0, -site.hd + 1.5f);
            // Mast: four chords with cross bracing every few metres - reads as a lattice from the street.
            float s = 0.8f;
            V3 r = site.r, f = site.f;
            V3[] chords = { basePos - r * s - f * s, basePos + r * s - f * s, basePos + r * s + f * s, basePos - r * s + f * s };
            foreach (var c in chords) m.Tube(yellow, c, c + V3.Up * height, 0.07f, 0.07f, 4);
            for (float y = 0; y < height - 1f; y += 3f)
                for (int i = 0; i < 4; i++)
                {
                    V3 p = chords[i] + V3.Up * y, q = chords[(i + 1) % 4] + V3.Up * (y + 3f);
                    m.Tube(yellow, p, q, 0.035f, 0.035f, 3);
                }
            // Slewing unit, jib and counter-jib at a random angle.
            float yaw = Rng.Hash01(b.seed, 77) * Mathx.TAU;
            V3 dir = new V3(Mathx.Sin(yaw), 0, Mathx.Cos(yaw));
            V3 side = new V3(dir.z, 0, -dir.x);
            V3 top = basePos + V3.Up * height;
            LBox(m, yellow, top, side, dir, 2.2f, 1.6f, 2.2f, 1f);
            LBox(m, MatId.Make(MatSlot.Plastic), top + dir * 1.6f + side * 0.9f, side, dir, 1.4f, 1.8f, 1.6f, 1f);
            float jib = Math.Max(30f, site.hw * 2f + 12f), counter = 11f;
            V3 j0 = top + V3.Up * 1.6f;
            m.Tube(yellow, j0 - dir * counter, j0 + dir * jib, 0.45f, 0.35f, 4);
            m.Tube(yellow, j0 + V3.Up * 6f, j0 + dir * jib * 0.6f, 0.05f, 0.05f, 3);
            m.Tube(yellow, j0 + V3.Up * 6f, j0 - dir * counter, 0.05f, 0.05f, 3);
            m.Tube(yellow, j0, j0 + V3.Up * 6f, 0.25f, 0.15f, 4);
            LBox(m, MatId.Make(MatSlot.Concrete), j0 - dir * (counter - 1.5f) - V3.Up * 1.5f, side, dir, 2.2f, 1.8f, 2.6f, 1f);
            // Trolley and hook hanging down.
            V3 hookTop = j0 + dir * (jib * (0.35f + Rng.Hash01(b.seed, 78) * 0.5f));
            float drop = height * (0.3f + Rng.Hash01(b.seed, 79) * 0.5f);
            m.Tube(MatId.Make(MatSlot.DarkMetal), hookTop, hookTop - V3.Up * drop, 0.02f, 0.02f, 3);
            LBox(m, MatId.Make(MatSlot.DarkMetal), hookTop - V3.Up * (drop + 0.6f), side, dir, 0.5f, 0.6f, 0.3f, 1f);
        }
    }
}
