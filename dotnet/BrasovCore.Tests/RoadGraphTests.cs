using System;
using System.Collections.Generic;
using System.Linq;
using Brasov;
using Brasov.World;
using Xunit;

namespace Brasov.Tests
{
    /// <summary>The graphs are built once from the shared city (generating the city is the slow part).</summary>
    sealed class RoadGraphs
    {
        public CityLayout City;
        public RoadGraph Cars, Walk;
        static RoadGraphs _cached;
        static readonly object Lock = new object();

        public static RoadGraphs For(CityLayout city)
        {
            lock (Lock)
            {
                if (_cached == null || _cached.City != city)
                    _cached = new RoadGraphs { City = city, Cars = RoadGraph.Build(city, true), Walk = RoadGraph.Build(city, false) };
                return _cached;
            }
        }
    }

    [Collection("city")]
    public class RoadGraphTests
    {
        readonly RoadGraphs _f;
        public RoadGraphTests(CityFixture f) { _f = RoadGraphs.For(f.City); }

        static List<int> LargestComponent(RoadGraph g)
        {
            var seen = new bool[g.Count];
            List<int> best = new List<int>();
            var queue = new Queue<int>();
            for (int s = 0; s < g.Count; s++)
            {
                if (seen[s]) continue;
                var comp = new List<int>();
                seen[s] = true;
                queue.Enqueue(s);
                while (queue.Count > 0)
                {
                    int n = queue.Dequeue();
                    comp.Add(n);
                    for (int k = 0; k < g.Degree(n); k++)
                    {
                        int nb = g.Neighbour(n, k);
                        if (!seen[nb]) { seen[nb] = true; queue.Enqueue(nb); }
                    }
                }
                if (comp.Count > best.Count) best = comp;
            }
            return best;
        }

        [Fact]
        public void CarNetworkIsMostlyConnected()
        {
            var g = _f.Cars;
            Assert.True(g.Count > 5000, $"only {g.Count} nodes");
            int linked = Enumerable.Range(0, g.Count).Count(n => g.Degree(n) > 0);
            Assert.True(linked >= g.Count * 0.99, $"{g.Count - linked} isolated nodes");
            var main = LargestComponent(g);
            Assert.True(main.Count >= g.Count * 0.9, $"largest component has {main.Count} of {g.Count} nodes");
        }

        [Fact]
        public void LinksAreSymmetric()
        {
            var g = _f.Cars;
            for (int n = 0; n < g.Count; n += 7)
                for (int k = 0; k < g.Degree(n); k++)
                {
                    int nb = g.Neighbour(n, k);
                    bool back = false;
                    for (int j = 0; j < g.Degree(nb); j++) if (g.Neighbour(nb, j) == n) back = true;
                    Assert.True(back, $"link {n}->{nb} has no way back");
                }
        }

        [Fact]
        public void CarsStayOffFootpathsAndPeopleOffHighways()
        {
            foreach (int ri in _f.Cars.road.Distinct())
            {
                var cls = _f.City.roads[ri].cls;
                Assert.NotEqual(RoadClass.Pedestrian, cls);
                Assert.NotEqual(RoadClass.Trail, cls);
                Assert.NotEqual(RoadClass.Rail, cls);
            }
            foreach (int ri in _f.Walk.road.Distinct())
            {
                var cls = _f.City.roads[ri].cls;
                Assert.NotEqual(RoadClass.Highway, cls);
                Assert.NotEqual(RoadClass.Rail, cls);
                Assert.NotEqual(RoadClass.Runway, cls);
            }
            Assert.Contains(_f.Walk.road, ri => _f.City.roads[ri].cls == RoadClass.Pedestrian);
        }

        [Theory]
        [InlineData("council_square", "civic_center")]
        [InlineData("player_home", "black_church")]
        [InlineData("schei_gate", "civic_center")]
        public void RoutesBetweenLandmarksAreSensible(string a, string b)
        {
            var la = BrasovMap.Landmark(a);
            var lb = BrasovMap.Landmark(b);
            Assert.NotNull(la);
            Assert.NotNull(lb);
            var line = new List<V2>();
            Assert.True(_f.Cars.Route(la.position, lb.position, line), $"no car route {a} -> {b}");
            float length = 0f;
            for (int i = 1; i < line.Count; i++) length += V2.Distance(line[i - 1], line[i]);
            float direct = V2.Distance(la.position, lb.position);
            Assert.True(length >= direct * 0.99f, "a route cannot be shorter than the straight line");
            Assert.True(length <= direct * 3.5f + 600f, $"route {a} -> {b} is {length:0} m for {direct:0} m as the crow flies");
            // Consecutive road nodes are never far apart (no teleporting through blocks).
            for (int i = 2; i < line.Count - 1; i++)
                Assert.True(V2.Distance(line[i - 1], line[i]) < 60f, $"gap of {V2.Distance(line[i - 1], line[i]):0} m in the route");
        }

        [Fact]
        public void WanderingAvoidsUTurns()
        {
            var g = _f.Cars;
            var rng = new Rng(42);
            int start = g.Nearest(BrasovMap.Landmark("civic_center").position);
            Assert.True(start >= 0);
            int prev = -1, node = start, uTurns = 0, steps = 0;
            for (; steps < 3000; steps++)
            {
                int next = g.Next(node, prev, rng);
                if (next < 0) break;
                if (next == prev && g.Degree(node) > 1) uTurns++;
                prev = node;
                node = next;
            }
            Assert.True(steps > 500, $"stuck after {steps} steps");
            Assert.Equal(0, uTurns);
        }

        [Fact]
        public void LanesAreOnTheRightAndSidewalksOutsideTheRoad()
        {
            var g = _f.Cars;
            int checkedNodes = 0;
            for (int n = 0; n < g.Count && checkedNodes < 400; n += 13)
            {
                if (g.Degree(n) == 0) continue;
                int nb = g.Neighbour(n, 0);
                if (g.road[nb] != g.road[n]) continue;
                V2 dir = (g.pos[nb] - g.pos[n]).Normalized;
                V2 lane = g.LanePoint(n, dir);
                // Right of the travel direction: negative cross product (dir × offset) in a y-up map.
                Assert.True(V2.Cross(dir, lane - g.pos[n]) < 0f, "lane is not on the right");
                var r = g.RoadOf(n);
                Assert.True(V2.Distance(lane, g.pos[n]) <= r.halfWidth + 0.01f, "lane outside the road");
                checkedNodes++;
            }
            Assert.True(checkedNodes > 100);

            var w = _f.Walk;
            int walkChecked = 0;
            for (int n = 0; n < w.Count && walkChecked < 300; n += 17)
            {
                var r = w.RoadOf(n);
                if (r.cls == RoadClass.Pedestrian || r.cls == RoadClass.Trail || r.cls == RoadClass.Narrow || w.Degree(n) == 0) continue;
                int nb = w.Neighbour(n, 0);
                V2 dir = (w.pos[nb] - w.pos[n]).Normalized;
                if (dir.SqrLength < 0.5f) continue;
                V2 side = w.SidewalkPoint(n, dir, true);
                Assert.True(V2.Distance(side, w.pos[n]) > r.halfWidth, "sidewalk point is on the carriageway");
                walkChecked++;
            }
            Assert.True(walkChecked > 50);
        }
    }
}
