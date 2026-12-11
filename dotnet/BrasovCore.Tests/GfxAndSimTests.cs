using System;
using System.Collections.Generic;
using System.Linq;
using Brasov;
using Brasov.Gfx;
using Brasov.Jobs;
using Brasov.Sim;
using Brasov.World;
using Xunit;

namespace Brasov.Tests
{
    public class PrimitiveTests
    {
        static void Clean(MeshData m)
        {
            Assert.True(MeshCheck.IndicesValid(m));
            Assert.False(MeshCheck.HasNaN(m));
            Assert.Equal(0, MeshCheck.BadWinding(m, out int tris));
            Assert.True(tris > 0);
        }

        [Fact]
        public void PrimitivesFaceOutward()
        {
            var m = new MeshData();
            m.Box(0, new V3(1, 0, 2), new V3(2, 3, 4), 0.4f, 1f, true, true);
            m.Cylinder(0, new V3(5, 0, 0), 1f, 3f, 12, true, 0.6f, true);
            m.Sphere(0, new V3(-5, 2, 0), new V3(1, 1.5f, 1), 8, 12);
            m.Blob(0, new V3(0, 0, -6), new V3(1.2f, 0.8f, 1f), 3, 0.2f, 1f, 2);
            m.Tube(0, new V3(0, 0, 8), new V3(2, 3, 9), 0.3f, 0.2f, 8, true);
            m.Disc(0, new V3(9, 1, 9), 2f, 16, true);
            m.Disc(0, new V3(9, 0.5f, 9), 2f, 16, false);
            var poly = new List<V2> { new V2(0, 0), new V2(4, 0), new V2(4, 3), new V2(2, 5), new V2(0, 3) };
            m.Extrude(0, poly, 0f, 2f, true);
            m.Polygon(0, poly, 3f, true);
            m.Polygon(0, poly, -1f, false);
            var cw = new List<V2>(poly); cw.Reverse();
            m.Extrude(0, cw, 5f, 6f, true);
            Clean(m);
            var o = new MeshData();
            o.OrientedBox(0, new V3(1, 2, 3), new V3(0.8f, 0, -0.6f), V3.Up, new V3(0.6f, 0, 0.8f), 1f, 2f, 3f);
            o.QuadFacing(0, new V3(0, 0, 0), new V3(1, 0, 0), new V3(1, 1, 0), new V3(0, 1, 0), new V3(0, 0, 1));
            o.QuadFacing(0, new V3(0, 0, 0), new V3(1, 0, 0), new V3(1, 1, 0), new V3(0, 1, 0), new V3(0, 0, -1));
            Clean(o);
        }

        [Fact]
        public void TriangulateHandlesConcaveShapes()
        {
            var l = new List<V2> { new V2(0, 0), new V2(6, 0), new V2(6, 6), new V2(4, 6), new V2(4, 2), new V2(2, 2), new V2(2, 6), new V2(0, 6) };
            var idx = MeshData.Triangulate(l);
            Assert.Equal((l.Count - 2) * 3, idx.Count);
            float area = 0;
            for (int i = 0; i < idx.Count; i += 3)
            {
                V2 a = l[idx[i]], b = l[idx[i + 1]], c = l[idx[i + 2]];
                float cr = V2.Cross(b - a, c - a);
                Assert.True(cr < 0, "triangles must be clockwise seen from above");
                area += -cr * 0.5f;
            }
            Assert.Equal(Math.Abs(Mathx.PolygonArea(l)), area, 3);
        }

        [Fact]
        public void PropsVehiclesAndCharactersAreClean()
        {
            foreach (PropType t in Enum.GetValues(typeof(PropType)))
                for (int v = 0; v < PropMesher.Variants(t); v++)
                    for (int l = 0; l < PropMesher.Lods(t); l++)
                    {
                        var m = PropMesher.Build(t, v, l);
                        Assert.True(MeshCheck.IndicesValid(m), $"{t}");
                        Assert.False(MeshCheck.HasNaN(m), $"{t}");
                        Assert.True(MeshCheck.BadWinding(m, out _) <= 1, $"{t} v{v} l{l}");
                    }
            foreach (VehicleBody b in Enum.GetValues(typeof(VehicleBody)))
                for (int l = 0; l < 3; l++)
                {
                    var m = new MeshData();
                    VehicleMesher.Body(m, b, l, 2, true, VehicleExtras.TaxiSign);
                    Assert.Equal(0, MeshCheck.BadWinding(m, out _));
                    Assert.False(MeshCheck.HasNaN(m));
                }
            var ap = new Appearance();
            foreach (BodyPart p in Enum.GetValues(typeof(BodyPart)))
                for (int hair = 0; hair < 5; hair++)
                {
                    ap.hairStyle = hair;
                    var m = CharacterMesher.Part(p, ap, 0);
                    Assert.Equal(0, MeshCheck.BadWinding(m, out _));
                }
        }

        [Fact]
        public void ChunkGridRoundTrips()
        {
            for (int key = 0; key < ChunkGrid.Total; key += 37)
            {
                V2 c = ChunkGrid.Center(key);
                Assert.Equal(key, ChunkGrid.KeyAt(c));
                Assert.Equal(0f, ChunkGrid.Distance(key, c));
            }
            Assert.Equal(BrasovMap.Size, ChunkGrid.Count * ChunkGrid.Size);
        }

        [Fact]
        public void SignAtlasHandlesDiacritics()
        {
            var atlas = new SignAtlas();
            var s = atlas.Add("FARMACIA ȘTEFĂNIȚĂ", SignAtlas.StyleFor(PoiType.Pharmacy, 3), "Brașov");
            Assert.True(s.has);
            Assert.True(StrokeFont.Glyph('Ș').Count > StrokeFont.Glyph('S').Count);
            Assert.True(StrokeFont.Measure("BRAȘOV") > 0);
        }

        [Fact]
        public void TexturesAreTileable()
        {
            foreach (var id in new[] { TexId.Asphalt, TexId.Grass, TexId.Plaster, TexId.FacadePanel })
            {
                var t = TextureSynth.Generate(id, 64, 7);
                Assert.Equal(64 * 64 * 4, t.albedo.Length);
                Assert.Equal(64 * 64 * 4, t.normal.Length);
                // Left and right columns should be similar for a tiling texture.
                double diff = 0;
                for (int y = 0; y < 64; y++)
                    for (int ch = 0; ch < 3; ch++)
                        diff += Math.Abs(t.albedo[(y * 64) * 4 + ch] - t.albedo[(y * 64 + 63) * 4 + ch]);
                Assert.True(diff / (64 * 3) < 40, $"{id} seam {diff / (64 * 3):0.0}");
            }
        }
    }

    public class SimTests
    {
        [Fact]
        public void WeatherIsDeterministicAndSeasonal()
        {
            var dec = GameTime.FromDate(2026, 12, 11, 9f);
            var a = WeatherModel.At(1907, dec);
            var b = WeatherModel.At(1907, dec);
            Assert.Equal(a.kind, b.kind);
            Assert.Equal(a.temperature, b.temperature);
            float winter = 0, summer = 0;
            for (int d = 0; d < 20; d++)
            {
                winter += WeatherModel.At(5, GameTime.FromDate(2027, 1, 5 + d, 14f)).temperature;
                summer += WeatherModel.At(5, GameTime.FromDate(2027, 7, 5 + d, 14f)).temperature;
            }
            Assert.True(summer / 20 > winter / 20 + 12f);
            Assert.InRange(winter / 20, -20f, 8f);
            Assert.InRange(summer / 20, 15f, 36f);
        }

        [Fact]
        public void CalendarKnowsTheDate()
        {
            var t = GameTime.FromDate(2026, 12, 11, 9.5f);
            Assert.Equal(2026, t.Year);
            Assert.Equal(12, t.Month);
            Assert.Equal(11, t.DayOfMonth);
            Assert.Equal(9, t.HourInt);
            Assert.Equal(30, t.MinuteInt);
            Assert.Equal(4, t.Weekday); // a Friday (Monday = 0)
            Assert.Equal(t.day + 1, t.AddHours(20f).day);
        }

        [Fact]
        public void JobCatalogIsConsistent()
        {
            var all = JobCatalog.All;
            Assert.True(all.Count >= 45);
            Assert.Equal(all.Count, all.Select(j => j.id).Distinct().Count());
            foreach (var j in all)
            {
                Assert.False(string.IsNullOrEmpty(j.title.en), j.id);
                Assert.False(string.IsNullOrEmpty(j.title.ro), j.id);
                Assert.NotEmpty(j.ranks);
                Assert.InRange(j.startHour, 0, 24);
                Assert.InRange(j.endHour, 0, 24);
                Assert.True(j.payPerTask > 0, j.id);
            }
            Assert.Contains(all, j => j.darkOnly);
            Assert.True(all.Count(j => !j.darkOnly) >= 45);
        }

        [Fact]
        public void JsonRoundTrips()
        {
            var obj = new Dictionary<string, object>
            {
                ["name"] = "Brașov „Coroana”",
                ["n"] = 3.5,
                ["list"] = new List<object> { 1L, "x", true, null },
                ["nested"] = new Dictionary<string, object> { ["a"] = -2L },
            };
            string s = MiniJson.Serialize(obj);
            var back = (Dictionary<string, object>)MiniJson.Parse(s);
            Assert.Equal("Brașov „Coroana”", back["name"]);
            Assert.Equal(s, MiniJson.Serialize(back));
        }
    }
}
