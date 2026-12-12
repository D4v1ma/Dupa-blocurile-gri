using System;
using System.Collections.Generic;
using System.Linq;
using Brasov;
using Brasov.Gfx;
using Brasov.World;
using Xunit;

namespace Brasov.Tests
{
    public sealed class CityFixture
    {
        public readonly CityLayout City = new CityGenerator(new CityGenerator.Options()).Generate();
    }

    [CollectionDefinition("city")]
    public sealed class CityCollection : ICollectionFixture<CityFixture> { }

    [Collection("city")]
    public class CityTests
    {
        readonly CityLayout _c;
        public CityTests(CityFixture f) { _c = f.City; }

        [Fact]
        public void GeneratesAFullCity()
        {
            Assert.InRange(_c.buildings.Count, 3500, 30000);
            Assert.True(_c.roads.Count > 150);
            Assert.True(_c.pois.Count > 150);
            Assert.True(_c.plots.Count > 50, "construction needs plots");
            Assert.True(_c.props.Count(p => p.IsTree) > 50000);
        }

        [Fact]
        public void HistoricCentreIsDenselyBuilt()
        {
            Assert.True(_c.buildings.Count(b => b.districtId == "centrul_istoric") > 300);
            Assert.True(_c.buildings.Count(b => b.districtId == "schei") > 150);
        }

        [Fact]
        public void BuildingsKeepClearOfRoads()
        {
            int violations = 0;
            foreach (var b in _c.buildings.Where((b, i) => i % 5 == 0))
            {
                foreach (var r in _c.roads)
                {
                    if (r.cls == RoadClass.Trail) continue;
                    for (int k = 0; k < r.pts.Count - 1; k++)
                    {
                        V2 a = r.pts[k], e = r.pts[k + 1];
                        if (Math.Abs(a.x - b.box.center.x) > 200 || Math.Abs(a.y - b.box.center.y) > 200) continue;
                        if (b.box.DistanceToSegment(a, e) < r.OuterHalfWidth - 0.3f) { violations++; goto next; }
                    }
                }
                next:;
            }
            Assert.True(violations < 5, $"{violations} buildings overlap a road");
        }

        [Fact]
        public void RoadSurfacesSitAboveTheTerrain()
        {
            int below = 0, total = 0;
            foreach (var r in _c.roads)
            {
                if (r.cls == RoadClass.Trail || r.heights == null) continue;
                for (int i = 0; i < r.pts.Count; i += 3)
                {
                    total++;
                    if (_c.heights.Sample(r.pts[i]) > r.heights[i] + 0.02f) below++;
                }
            }
            Assert.True(below < total / 50, $"{below}/{total} road points are under the ground");
        }

        [Fact]
        public void RoadMeshesAreClean()
        {
            var res = RoadMesher.Build(_c);
            Assert.True(res.chunks.Count > 100);
            Assert.InRange(res.vertexCount, 100000, 1500000);
            Assert.True(res.crosswalks.Count > 50);
            foreach (var ch in res.chunks.Values)
            {
                Assert.True(MeshCheck.IndicesValid(ch.surface) && MeshCheck.IndicesValid(ch.detail));
                Assert.False(MeshCheck.HasNaN(ch.surface) || MeshCheck.HasNaN(ch.detail));
                Assert.Equal(0, MeshCheck.BadWinding(ch.surface, out _));
                Assert.Equal(0, MeshCheck.BadWinding(ch.detail, out _));
                // Vertices are relative to the chunk origin.
                ch.surface.Bounds(out V3 mn, out V3 mx);
                Assert.InRange(mn.x, -300f, ChunkGrid.Size + 300f);
                Assert.InRange(mx.z, -300f, ChunkGrid.Size + 300f);
            }
        }

        [Fact]
        public void BuildingMeshesFaceOutward()
        {
            int bad = 0;
            foreach (var b in _c.buildings.Where((b, i) => i % 11 == 0))
            {
                var origin = new V3(b.box.center.x, 0, b.box.center.y);
                var m0 = new MeshData();
                BuildingMesher.Lod0(b, origin, default, m0);
                var m1 = new MeshData();
                BuildingMesher.Lod1(b, origin, m1);
                bad += MeshCheck.BadWinding(m0, out _) + MeshCheck.BadWinding(m1, out _);
                Assert.False(MeshCheck.HasNaN(m0));
            }
            Assert.Equal(0, bad);
        }

        [Fact]
        public void LandmarksMeshCleanly()
        {
            var atlas = new SignAtlas();
            foreach (var l in BrasovMap.Landmarks)
            {
                if (!LandmarkMesher.HasGeometry(l.type)) continue;
                var m = LandmarkMesher.Build(l, _c.heights, new V3(l.position.x, 0, l.position.y), atlas);
                Assert.True(m.v.Count > 0, l.id);
                Assert.Equal(0, MeshCheck.BadWinding(m, out _));
                Assert.False(MeshCheck.HasNaN(m), l.id);
            }
        }

        [Fact]
        public void SplatWeightsAreNormalised()
        {
            var splat = SplatMap.Build(_c, 256);
            var dst = new float[64, 64, SplatMap.Layers];
            for (int t = 0; t < 16; t++)
            {
                splat.FillTile(t % 4, t / 4, 4, 0.3f, 300f, dst);
                for (int r = 0; r < 64; r += 7)
                    for (int c = 0; c < 64; c += 7)
                    {
                        float s = 0;
                        for (int k = 0; k < SplatMap.Layers; k++) s += dst[r, c, k];
                        Assert.InRange(s, 0.97f, 1.03f);
                    }
            }
        }

        [Fact]
        public void GrassStaysOffRoadsPavingWaterAndBuildings()
        {
            var splat = SplatMap.Build(_c, 2048);
            // Road centre lines of drivable roads.
            int onRoad = 0, roadSamples = 0;
            foreach (var r in _c.roads)
            {
                if (!r.AllowsCars || r.pts.Count < 2) continue;
                for (int k = 0; k < r.pts.Count - 1; k += 3)
                {
                    var p = V2.Lerp(r.pts[k], r.pts[k + 1], 0.5f);
                    roadSamples++;
                    if (splat.GrassAt(p.x, p.y) > 0.05f) onRoad++;
                }
            }
            Assert.True(roadSamples > 500);
            Assert.True(onRoad < roadSamples / 100, $"grass on {onRoad} of {roadSamples} road samples");
            // Building centres and paved squares.
            int inBuildings = _c.buildings.Count(b => splat.GrassAt(b.box.center.x, b.box.center.y) > 0.01f);
            Assert.True(inBuildings < _c.buildings.Count / 200, $"grass in {inBuildings} buildings");
            foreach (var g in _c.grounds.Where(g => g.material != GroundMaterial.Grass && g.polygon.Count >= 3))
            {
                var centre = V2.Zero;
                foreach (var v in g.polygon) centre += v;
                centre = centre * (1f / g.polygon.Count);
                if (Mathx.PointInPolygon(centre, g.polygon)) Assert.True(splat.GrassAt(centre.x, centre.y) < 0.01f, $"grass on {g.id}");
            }
            Assert.True(splat.GrassAt(BrasovMap.LakeNoua.x, BrasovMap.LakeNoua.y) < 0.01f, "grass in the lake");
            // But plenty of it in the meadows.
            int grassy = 0, n = 0;
            for (float y = BrasovMap.MinY + 50; y < BrasovMap.MaxY; y += 97)
                for (float x = BrasovMap.MinX + 50; x < BrasovMap.MaxX; x += 97, n++)
                    if (splat.GrassAt(x, y) > 0.3f) grassy++;
            Assert.True(grassy > n / 8, $"only {grassy} of {n} samples grassy");
            // Detail layers: snow hides it, and counts stay in range.
            var cells = new int[128, 128];
            splat.FillGrassTile(1, 1, 4, 128, 0f, 99999f, 6f, cells);
            int total = 0;
            foreach (int v in cells) { Assert.InRange(v, 0, 7); total += v; }
            Assert.True(total > 0);
            splat.FillGrassTile(1, 1, 4, 128, 1f, 99999f, 6f, cells);
            int snowy = 0;
            foreach (int v in cells) snowy += v;
            Assert.True(snowy < total / 4, "grass should hide under deep snow");
        }

        [Fact]
        public void MapRendersOpaque()
        {
            var rgba = MapRenderer.Render(_c, SplatMap.Build(_c, 128), 128);
            Assert.Equal(128 * 128 * 4, rgba.Length);
            for (int i = 3; i < rgba.Length; i += 4) Assert.Equal(255, rgba[i]);
            var uv = MapRenderer.WorldToUv(new V2(100, -200));
            var back = MapRenderer.UvToWorld(uv);
            Assert.True(V2.Distance(back, new V2(100, -200)) < 0.01f);
        }

        [Fact]
        public void ConstructionHappensOnLogin()
        {
            var a = new List<NewBuildingRecord>();
            var b = new List<NewBuildingRecord>();
            int events = 0;
            for (int login = 1; login <= 5; login++)
            {
                var ea = ConstructionPlanner.OnLogin(a, login, _c.plots, 1907);
                var eb = ConstructionPlanner.OnLogin(b, login, _c.plots, 1907);
                Assert.Equal(ea.Count, eb.Count);
                events += ea.Count;
            }
            Assert.True(events >= 5, "every login should change something");
            Assert.True(a.All(r => _c.plots.Any(p => p.id == r.plotId)));
        }
    }

    public class DeterminismTests
    {
        [Fact]
        public void SameSeedGivesTheSameCity()
        {
            var a = new CityGenerator(new CityGenerator.Options { seed = 77, heightmapResolution = 513 }).Generate();
            var b = new CityGenerator(new CityGenerator.Options { seed = 77, heightmapResolution = 513 }).Generate();
            Assert.Equal(a.buildings.Count, b.buildings.Count);
            Assert.Equal(a.roads.Count, b.roads.Count);
            for (int i = 0; i < a.buildings.Count; i += 97)
            {
                Assert.Equal(a.buildings[i].box.center, b.buildings[i].box.center);
                Assert.Equal(a.buildings[i].style, b.buildings[i].style);
            }
            Assert.Equal(a.heights.Sample(250f, -300f), b.heights.Sample(250f, -300f));
        }
    }
}
