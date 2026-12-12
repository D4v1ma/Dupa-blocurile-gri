using System;

namespace Brasov.Gfx
{
    public enum SurfaceBlend { Opaque, Cutout, Transparent }

    /// <summary>
    /// How the runtime should build the material for one <see cref="MatSlot"/>: which synthesized texture set to use
    /// and the physically based parameters. Colours per variant come from <see cref="Palette.ColorFor"/>.
    /// </summary>
    public struct MaterialInfo
    {
        public MatSlot slot;
        public bool textured;
        public TexId texture;
        /// <summary>Base colour for slots that are not tinted by the palette.</summary>
        public ColorF baseColor;
        public float metallic;
        public float smoothness;
        /// <summary>Smoothness when soaked by rain (roads and pavements turn into mirrors).</summary>
        public float wetSmoothness;
        public float normalScale;
        public SurfaceBlend blend;
        public float alpha;
        public bool doubleSided;
        /// <summary>Emissive intensity (HDR multiplier of <see cref="emissionColor"/>); 0 = none.</summary>
        public float emission;
        public ColorF emissionColor;
        /// <summary>Only glows at night (lit windows, street lamps).</summary>
        public bool emissiveAtNight;
        /// <summary>Upward faces get snow when the ground is covered.</summary>
        public bool receivesSnow;
        /// <summary>Colour is set per renderer from a character's appearance (skin, hair, clothes).</summary>
        public bool perInstanceTint;
        /// <summary>Uses the shop sign atlas instead of a synthesized texture.</summary>
        public bool signAtlas;
        /// <summary>Painted on top of another surface: draw with a small depth offset.</summary>
        public bool decal;
    }

    public static class MaterialTable
    {
        static MaterialInfo[] _table;

        public static MaterialInfo Get(MatSlot slot)
        {
            if (_table == null) _table = Build();
            int i = (int)slot;
            return i >= 0 && i < _table.Length ? _table[i] : _table[(int)MatSlot.Concrete];
        }

        /// <summary>The colour a mesh material id should be multiplied with.</summary>
        public static ColorF Tint(int matId)
        {
            var slot = MatId.Slot(matId);
            var info = Get(slot);
            var c = Palette.ColorFor(slot, MatId.Variant(matId));
            bool white = c.r == 1f && c.g == 1f && c.b == 1f;
            return white ? info.baseColor : c;
        }

        static MaterialInfo Tex(MatSlot s, TexId t, float smooth, float metal = 0f, bool snow = false, float wet = -1f)
            => new MaterialInfo
            {
                slot = s, textured = true, texture = t, baseColor = ColorF.White, smoothness = smooth, metallic = metal, normalScale = 1f,
                alpha = 1f, receivesSnow = snow, wetSmoothness = wet < 0f ? Math.Max(smooth, Math.Min(0.85f, smooth + 0.35f)) : Math.Max(smooth, wet),
            };

        static MaterialInfo Flat(MatSlot s, string hex, float smooth, float metal = 0f)
            => new MaterialInfo
            {
                slot = s, textured = false, baseColor = ColorF.FromHex(hex), smoothness = smooth, metallic = metal, normalScale = 1f,
                alpha = 1f, wetSmoothness = Math.Max(smooth, Math.Min(0.95f, smooth + 0.2f)),
            };

        static MaterialInfo Glow(MatSlot s, string hex, float intensity, bool nightOnly)
        {
            var m = Flat(s, hex, 0.5f);
            m.emission = intensity;
            m.emissionColor = ColorF.FromHex(hex);
            m.emissiveAtNight = nightOnly;
            return m;
        }

        static MaterialInfo[] Build()
        {
            var t = new MaterialInfo[(int)MatSlot.Count];
            void Set(MaterialInfo m) => t[(int)m.slot] = m;

            // Walls
            Set(Tex(MatSlot.Plaster, TexId.Plaster, 0.12f));
            Set(Tex(MatSlot.PanelConcrete, TexId.PanelConcrete, 0.15f));
            Set(Tex(MatSlot.Brick, TexId.Brick, 0.1f));
            Set(Tex(MatSlot.Stone, TexId.Stone, 0.16f));
            Set(Tex(MatSlot.Concrete, TexId.Concrete, 0.16f, 0f, true));
            Set(Tex(MatSlot.ModernFacade, TexId.ModernPanel, 0.32f));
            Set(Tex(MatSlot.BlackChurchStone, TexId.BlackChurch, 0.14f));
            Set(Tex(MatSlot.FacadeOld, TexId.FacadeOld, 0.2f));
            Set(Tex(MatSlot.FacadeBaroque, TexId.FacadeBaroque, 0.2f));
            Set(Tex(MatSlot.FacadePanel, TexId.FacadePanel, 0.22f));
            Set(Tex(MatSlot.FacadeModern, TexId.FacadeModern, 0.35f));
            Set(Tex(MatSlot.FacadeOffice, TexId.FacadeOffice, 0.6f, 0.2f));
            Set(Tex(MatSlot.FacadeVilla, TexId.FacadeVilla, 0.2f));
            Set(Tex(MatSlot.FacadeIndustrial, TexId.FacadeIndustrial, 0.25f, 0.1f));
            Set(Tex(MatSlot.FacadeShop, TexId.FacadeShop, 0.35f));
            Set(Tex(MatSlot.FacadeHotel, TexId.FacadeHotel, 0.3f));

            // Metals, wood, roofs
            var metal = Tex(MatSlot.Metal, TexId.Metal, 0.55f, 0.85f); metal.baseColor = ColorF.FromHex("C0C3C7"); Set(metal);
            var dark = Tex(MatSlot.DarkMetal, TexId.Metal, 0.45f, 0.8f); dark.baseColor = ColorF.FromHex("2E3033"); Set(dark);
            Set(Tex(MatSlot.Wood, TexId.Wood, 0.25f));
            Set(Tex(MatSlot.PaintedWood, TexId.Wood, 0.32f));
            Set(Tex(MatSlot.RoofTiles, TexId.RoofTiles, 0.22f, 0f, true));
            Set(Tex(MatSlot.RoofMetal, TexId.RoofMetal, 0.42f, 0.6f, true));
            Set(Tex(MatSlot.RoofFlat, TexId.RoofFlat, 0.1f, 0f, true));
            Set(Tex(MatSlot.Door, TexId.Wood, 0.35f));
            Set(Tex(MatSlot.Shutter, TexId.Metal, 0.35f, 0.3f));
            var awning = Tex(MatSlot.Awning, TexId.Fabric, 0.15f); awning.doubleSided = true; Set(awning);
            var fabric = Tex(MatSlot.Fabric, TexId.Fabric, 0.15f); fabric.doubleSided = true; Set(fabric);
            Set(Flat(MatSlot.Frame, "FFFFFF", 0.4f, 0.1f));
            Set(Flat(MatSlot.Gold, "D4AF37", 0.75f, 1f));

            // Glass
            Set(Flat(MatSlot.Glass, "2A3540", 0.94f, 0.2f));
            Set(Glow(MatSlot.GlassLit, "FFD9A0", 1.6f, true));
            var sign = Flat(MatSlot.Sign, "FFFFFF", 0.4f); sign.signAtlas = true; sign.emission = 0.8f; sign.emissionColor = ColorF.White; sign.emissiveAtNight = true; Set(sign);
            var ad = Flat(MatSlot.BillboardAd, "FFFFFF", 0.3f); ad.signAtlas = true; ad.emission = 0.6f; ad.emissionColor = ColorF.White; ad.emissiveAtNight = true; Set(ad);

            // Ground
            Set(Tex(MatSlot.Asphalt, TexId.Asphalt, 0.18f, 0f, true, 0.82f));
            Set(Tex(MatSlot.Sidewalk, TexId.Sidewalk, 0.16f, 0f, true, 0.7f));
            Set(Tex(MatSlot.Curb, TexId.Concrete, 0.2f, 0f, true));
            Set(Tex(MatSlot.Cobble, TexId.Cobble, 0.22f, 0f, true, 0.8f));
            Set(Tex(MatSlot.Pavers, TexId.Pavers, 0.2f, 0f, true, 0.75f));
            var paint = Flat(MatSlot.LaneMarking, "F2F2EE", 0.35f); paint.decal = true; paint.receivesSnow = true; Set(paint);
            Set(Tex(MatSlot.Gravel, TexId.Gravel, 0.14f, 0f, true));
            var rail = Tex(MatSlot.RailSteel, TexId.Metal, 0.65f, 0.95f); rail.baseColor = ColorF.FromHex("8A8D91"); Set(rail);
            Set(Tex(MatSlot.Sleepers, TexId.Sleepers, 0.18f, 0f, true));
            var water = Tex(MatSlot.Water, TexId.Water, 0.95f); water.baseColor = ColorF.FromHex("3B5A63"); water.blend = SurfaceBlend.Transparent; water.alpha = 0.82f; Set(water);
            Set(Tex(MatSlot.Grass, TexId.Grass, 0.1f, 0f, true));
            Set(Tex(MatSlot.Rock, TexId.Rock, 0.2f, 0f, true));
            Set(Tex(MatSlot.Snow, TexId.Snow, 0.38f));
            Set(Tex(MatSlot.Dirt, TexId.Dirt, 0.12f, 0f, true));

            // Vegetation
            Set(Tex(MatSlot.Bark, TexId.Bark, 0.12f, 0f, true));
            var leaves = Tex(MatSlot.Leaves, TexId.Leaves, 0.25f, 0f, true); leaves.blend = SurfaceBlend.Cutout; leaves.doubleSided = true; Set(leaves);
            var needles = Tex(MatSlot.Needles, TexId.Needles, 0.2f, 0f, true); needles.blend = SurfaceBlend.Cutout; needles.doubleSided = true; Set(needles);

            // Vehicles
            Set(Flat(MatSlot.CarPaint, "FFFFFF", 0.86f, 0.45f));
            var carGlass = Flat(MatSlot.CarGlass, "141A20", 0.95f); carGlass.blend = SurfaceBlend.Transparent; carGlass.alpha = 0.65f; Set(carGlass);
            Set(Flat(MatSlot.Chrome, "E8E8E8", 0.92f, 1f));
            var tire = Tex(MatSlot.Tire, TexId.Tire, 0.25f); tire.baseColor = ColorF.FromHex("FFFFFF"); Set(tire);
            Set(Flat(MatSlot.Plastic, "26282B", 0.35f));
            Set(Flat(MatSlot.Rubber, "1C1C1C", 0.2f));
            Set(Flat(MatSlot.Interior, "2B2B2E", 0.2f));
            Set(Glow(MatSlot.HeadLight, "FFF6E0", 2.5f, false));
            Set(Glow(MatSlot.TailLight, "C81010", 1.5f, false));

            // Lights and people
            Set(Glow(MatSlot.Emissive, "FFFFFF", 3f, false));
            Set(Glow(MatSlot.LampGlow, "FFC27A", 4f, true));
            var skin = Flat(MatSlot.Skin, "E8BFA0", 0.35f); skin.perInstanceTint = true; Set(skin);
            var hair = Flat(MatSlot.Hair, "3B2A1E", 0.3f); hair.perInstanceTint = true; Set(hair);
            var cloth = Tex(MatSlot.Cloth, TexId.Fabric, 0.15f); cloth.perInstanceTint = true; Set(cloth);

            // Construction sites
            var scaffold = Tex(MatSlot.Scaffold, TexId.Metal, 0.4f, 0.7f); scaffold.baseColor = ColorF.FromHex("9DA3A8"); Set(scaffold);
            var net = Flat(MatSlot.SafetyNet, "2E7D32", 0.1f); net.blend = SurfaceBlend.Transparent; net.alpha = 0.55f; net.doubleSided = true; Set(net);
            var fence = Tex(MatSlot.Fence, TexId.Metal, 0.35f, 0.6f); fence.blend = SurfaceBlend.Cutout; fence.doubleSided = true; fence.baseColor = ColorF.FromHex("B0B4B8"); Set(fence);
            var tarp = Tex(MatSlot.Tarp, TexId.Fabric, 0.2f); tarp.baseColor = ColorF.FromHex("1F5FA8"); tarp.doubleSided = true; Set(tarp);

            // Anything left unset falls back to concrete.
            for (int i = 0; i < t.Length; i++)
                if (!t[i].textured && t[i].baseColor.a == 0f && t[i].alpha == 0f)
                {
                    var m = Tex((MatSlot)i, TexId.Concrete, 0.2f);
                    t[i] = m;
                }
            return t;
        }
    }
}
