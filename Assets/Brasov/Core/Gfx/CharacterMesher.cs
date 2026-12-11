using System;
using Brasov.Sim;

namespace Brasov.Gfx
{
    public enum BodyPart { Pelvis, Torso, Head, UpperArmL, ForearmL, UpperArmR, ForearmR, ThighL, ShinL, ThighR, ShinR }

    /// <summary>Joint layout for procedural animation: each part hangs from its parent at an offset.</summary>
    public sealed class Skeleton
    {
        public static readonly int Count = 11;
        public static readonly int[] Parent = { -1, 0, 1, 1, 3, 1, 5, 0, 7, 0, 9 };
        public readonly V3[] offset = new V3[11];
        public float scale = 1f;

        public static Skeleton For(Appearance a)
        {
            float s = a != null ? a.height : 1f;
            bool f = a != null && a.gender == 1;
            float sh = f ? 0.18f : 0.205f, hip = f ? 0.105f : 0.095f;
            var k = new Skeleton { scale = s };
            k.offset[(int)BodyPart.Pelvis] = new V3(0, 0.95f, 0) * s;
            k.offset[(int)BodyPart.Torso] = new V3(0, 0.08f, 0) * s;
            k.offset[(int)BodyPart.Head] = new V3(0, 0.52f, 0) * s;
            k.offset[(int)BodyPart.UpperArmL] = new V3(-sh, 0.44f, 0) * s;
            k.offset[(int)BodyPart.UpperArmR] = new V3(sh, 0.44f, 0) * s;
            k.offset[(int)BodyPart.ForearmL] = new V3(0, -0.29f, 0) * s;
            k.offset[(int)BodyPart.ForearmR] = new V3(0, -0.29f, 0) * s;
            k.offset[(int)BodyPart.ThighL] = new V3(-hip, -0.04f, 0) * s;
            k.offset[(int)BodyPart.ThighR] = new V3(hip, -0.04f, 0) * s;
            k.offset[(int)BodyPart.ShinL] = new V3(0, -0.45f, 0) * s;
            k.offset[(int)BodyPart.ShinR] = new V3(0, -0.45f, 0) * s;
            return k;
        }
    }

    /// <summary>
    /// Procedural people: separate meshes per body part (pivot at the joint) so the runtime can animate
    /// them without imported rigs. Material slots: Skin, Hair, Cloth 0 (top), 1 (bottom), 2 (shoes).
    /// Colours come from <see cref="Appearance"/> and are applied per renderer.
    /// </summary>
    public static class CharacterMesher
    {
        public static readonly int SkinMat = MatId.Make(MatSlot.Skin);
        public static readonly int HairMat = MatId.Make(MatSlot.Hair);
        public static readonly int TopMat = MatId.Make(MatSlot.Cloth, 0);
        public static readonly int BottomMat = MatId.Make(MatSlot.Cloth, 1);
        public static readonly int ShoeMat = MatId.Make(MatSlot.Cloth, 2);
        public static readonly int EyeMat = MatId.Make(MatSlot.DarkMetal, 2);

        public static MeshData Part(BodyPart part, Appearance a, int lod)
        {
            float s = a != null ? a.height : 1f;
            bool female = a != null && a.gender == 1;
            int topStyle = a != null ? a.topStyle : 0;
            int seg = lod == 0 ? 10 : 6, rings = lod == 0 ? 7 : 4;
            var m = new MeshData(256) { name = part.ToString() };
            switch (part)
            {
                case BodyPart.Pelvis:
                    m.Sphere(BottomMat, new V3(0, -0.01f, 0) * s, new V3(female ? 0.175f : 0.16f, 0.12f, 0.11f) * s, rings, seg);
                    break;
                case BodyPart.Torso:
                {
                    float shoulders = female ? 0.18f : 0.21f;
                    // Waist to chest, then shoulders.
                    m.Sphere(TopMat, new V3(0, 0.14f, 0) * s, new V3(female ? 0.15f : 0.16f, 0.17f, 0.105f) * s, rings, seg);
                    m.Sphere(TopMat, new V3(0, 0.33f, 0) * s, new V3(shoulders, 0.15f, female ? 0.12f : 0.125f) * s, rings, seg);
                    if (topStyle == 1 || topStyle == 2)
                    {
                        // Jacket / hoodie: a bit bulkier, with a collar or hood.
                        m.Sphere(TopMat, new V3(0, 0.42f, -0.02f) * s, new V3(0.12f, 0.06f, 0.1f) * s, 4, seg);
                        if (topStyle == 2) m.Sphere(TopMat, new V3(0, 0.44f, -0.1f) * s, new V3(0.1f, 0.08f, 0.06f) * s, 4, seg);
                    }
                    m.Tube(SkinMat, new V3(0, 0.42f, 0) * s, new V3(0, 0.53f, 0) * s, 0.048f * s, 0.044f * s, seg);
                    break;
                }
                case BodyPart.Head:
                    Head(m, a, s, lod, seg, rings);
                    break;
                case BodyPart.UpperArmL:
                case BodyPart.UpperArmR:
                {
                    bool shortSleeve = topStyle == 0;
                    float r0 = (female ? 0.045f : 0.052f) * s, r1 = 0.042f * s;
                    m.Sphere(TopMat, V3.Zero, new V3(0.062f, 0.062f, 0.062f) * s, 4, seg);
                    if (shortSleeve)
                    {
                        m.Tube(TopMat, V3.Zero, new V3(0, -0.13f, 0) * s, r0 + 0.01f * s, r0 + 0.008f * s, seg);
                        m.Tube(SkinMat, new V3(0, -0.12f, 0) * s, new V3(0, -0.29f, 0) * s, r0, r1, seg);
                    }
                    else m.Tube(TopMat, V3.Zero, new V3(0, -0.29f, 0) * s, r0 + 0.008f * s, r1 + 0.006f * s, seg);
                    m.Sphere(shortSleeve ? SkinMat : TopMat, new V3(0, -0.29f, 0) * s, new V3(r1, r1, r1) * 1.05f, 3, seg);
                    break;
                }
                case BodyPart.ForearmL:
                case BodyPart.ForearmR:
                {
                    bool shortSleeve = topStyle == 0;
                    int mat = shortSleeve ? SkinMat : TopMat;
                    m.Tube(mat, V3.Zero, new V3(0, -0.25f, 0) * s, 0.04f * s, 0.032f * s, seg);
                    // Hand.
                    m.Sphere(SkinMat, new V3(0, -0.31f, 0.005f) * s, new V3(0.035f, 0.07f, 0.022f) * s, 4, seg);
                    if (lod == 0) m.Tube(SkinMat, new V3(part == BodyPart.ForearmL ? 0.025f : -0.025f, -0.27f, 0.015f) * s, new V3(part == BodyPart.ForearmL ? 0.035f : -0.035f, -0.32f, 0.03f) * s, 0.012f * s, 0.01f * s, 5);
                    break;
                }
                case BodyPart.ThighL:
                case BodyPart.ThighR:
                    m.Sphere(BottomMat, V3.Zero, new V3(0.08f, 0.08f, 0.08f) * s, 4, seg);
                    m.Tube(BottomMat, V3.Zero, new V3(0, -0.45f, 0) * s, (female ? 0.078f : 0.075f) * s, 0.055f * s, seg);
                    break;
                case BodyPart.ShinL:
                case BodyPart.ShinR:
                    m.Sphere(BottomMat, V3.Zero, new V3(0.056f, 0.056f, 0.056f) * s, 4, seg);
                    m.Tube(BottomMat, V3.Zero, new V3(0, -0.42f, 0) * s, 0.052f * s, 0.042f * s, seg);
                    // Shoe.
                    m.Box(ShoeMat, new V3(0, -0.5f, 0.045f) * s, new V3(0.1f, 0.075f, 0.27f) * s, 0f, 1f, true);
                    m.Sphere(ShoeMat, new V3(0, -0.465f, 0.16f) * s, new V3(0.05f, 0.04f, 0.05f) * s, 3, 6);
                    break;
            }
            m.Compact();
            return m;
        }

        static void Head(MeshData m, Appearance a, float s, int lod, int seg, int rings)
        {
            int hairStyle = a != null ? a.hairStyle : 1;
            bool female = a != null && a.gender == 1;
            V3 c = new V3(0, 0.12f, 0.01f) * s;
            m.Sphere(SkinMat, c, new V3(0.088f, 0.115f, 0.1f) * s, rings + 1, seg + 2);
            // Jaw and nose.
            m.Sphere(SkinMat, c + new V3(0, -0.05f, 0.03f) * s, new V3(0.07f, 0.06f, 0.07f) * s, 4, seg);
            m.Sphere(SkinMat, c + new V3(0, -0.005f, 0.1f) * s, new V3(0.016f, 0.026f, 0.022f) * s, 3, 6);
            if (lod == 0)
            {
                foreach (float x in new[] { -0.034f, 0.034f })
                {
                    m.Sphere(EyeMat, c + new V3(x, 0.02f, 0.088f) * s, new V3(0.012f, 0.009f, 0.006f) * s, 3, 6);
                    m.Sphere(SkinMat, c + new V3(x * 2.55f, 0f, 0f) * s, new V3(0.014f, 0.026f, 0.02f) * s, 3, 5); // ears
                }
            }
            switch (hairStyle)
            {
                case 0: break; // bald
                case 1: // short
                    m.Sphere(HairMat, c + new V3(0, 0.025f, -0.01f) * s, new V3(0.094f, 0.1f, 0.104f) * s, rings, seg, d => d.y < -0.25f ? 0.86f : (d.z > 0.55f && d.y < 0.3f ? 0.9f : 1f));
                    break;
                case 2: // medium
                    m.Sphere(HairMat, c + new V3(0, 0.015f, -0.015f) * s, new V3(0.1f, 0.115f, 0.11f) * s, rings, seg, d => d.z > 0.5f && d.y < 0.35f ? 0.88f : 1f);
                    break;
                case 3: // long
                    m.Sphere(HairMat, c + new V3(0, 0.015f, -0.015f) * s, new V3(0.1f, 0.118f, 0.112f) * s, rings, seg, d => d.z > 0.5f && d.y < 0.35f ? 0.88f : 1f);
                    m.Box(HairMat, c + new V3(0, -0.25f, -0.06f) * s, new V3(0.19f, 0.26f, 0.07f) * s, 0f, 1f, true);
                    break;
                default: // bun
                    m.Sphere(HairMat, c + new V3(0, 0.02f, -0.012f) * s, new V3(0.095f, 0.105f, 0.106f) * s, rings, seg, d => d.z > 0.55f && d.y < 0.35f ? 0.88f : 1f);
                    m.Sphere(HairMat, c + new V3(0, 0.1f, -0.08f) * s, new V3(0.045f, 0.045f, 0.045f) * s, 4, seg);
                    break;
            }
            if (!female && a != null && (a.hairColor + a.skinTone) % 4 == 0 && lod == 0)
            {
                // Beard or moustache for some men.
                m.Sphere(HairMat, c + new V3(0, -0.065f, 0.045f) * s, new V3(0.072f, 0.05f, 0.06f) * s, 4, seg);
            }
        }

        /// <summary>A whole figure in a fixed pose (statues and far crowds) baked into one mesh.</summary>
        public static void StatueFigure(MeshData m, V3 pos, float scale, int mat, int lod)
        {
            var a = new Appearance { gender = 0, hairStyle = 1, topStyle = 1, height = scale };
            var sk = Skeleton.For(a);
            var world = new V3[Skeleton.Count];
            var yaw = new float[Skeleton.Count];
            for (int i = 0; i < Skeleton.Count; i++)
            {
                int p = Skeleton.Parent[i];
                world[i] = (p < 0 ? pos : world[p]) + sk.offset[i];
            }
            for (int i = 0; i < Skeleton.Count; i++)
            {
                var part = Part((BodyPart)i, a, lod);
                foreach (var key in new System.Collections.Generic.List<int>(part.sub.Keys)) part.RemapMaterial(key, mat);
                m.Append(part, new Xform(world[i], yaw[i], 1f));
            }
        }
    }
}
