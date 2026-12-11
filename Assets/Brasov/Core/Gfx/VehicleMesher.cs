using System;
using System.Collections.Generic;

namespace Brasov.Gfx
{
    public enum VehicleBody { Hatchback, Sedan, Estate, SUV, Van, Pickup, Bus, Truck, GarbageTruck, FireTruck }

    [Flags]
    public enum VehicleExtras { None = 0, TaxiSign = 1, PoliceBar = 2, AmbulanceBar = 4, CourierBox = 8 }

    /// <summary>Physical and visual description of a vehicle body (all generic, no real brands).</summary>
    public struct VehicleSpec
    {
        public VehicleBody body;
        public float length, width, height;
        public float wheelRadius, wheelWidth, wheelbase, track;
        public float mass, maxSpeedKmh, enginePower, clearance;
        public int seats;
        public V3 driverSeat;
        public V3 headlight, taillight;
        public LocText name;
    }

    /// <summary>
    /// Procedural vehicles: side-profile bodies with real wheel arches, a narrower glasshouse with pillars,
    /// bumpers, lights, mirrors and per-type equipment (bus doors, truck boxes, ladders, light bars).
    /// Local space: +z forward, +x right, y = 0 on the ground.
    /// </summary>
    public static class VehicleMesher
    {
        public const int BodyCount = 6; // parked-car variety: the passenger bodies

        public static VehicleSpec Spec(VehicleBody b)
        {
            var s = new VehicleSpec { body = b, wheelWidth = 0.21f, clearance = 0.17f, seats = 5 };
            switch (b)
            {
                case VehicleBody.Hatchback: s.length = 4.07f; s.width = 1.75f; s.height = 1.52f; s.wheelRadius = 0.31f; s.wheelbase = 2.59f; s.mass = 1100; s.maxSpeedKmh = 175; s.enginePower = 66; s.name = new LocText("Hatchback", "Hatchback"); break;
                case VehicleBody.Sedan: s.length = 4.36f; s.width = 1.74f; s.height = 1.5f; s.wheelRadius = 0.31f; s.wheelbase = 2.63f; s.mass = 1180; s.maxSpeedKmh = 180; s.enginePower = 74; s.name = new LocText("Sedan", "Sedan"); break;
                case VehicleBody.Estate: s.length = 4.5f; s.width = 1.76f; s.height = 1.55f; s.wheelRadius = 0.32f; s.wheelbase = 2.7f; s.mass = 1300; s.maxSpeedKmh = 190; s.enginePower = 90; s.name = new LocText("Estate", "Break"); break;
                case VehicleBody.SUV: s.length = 4.34f; s.width = 1.8f; s.height = 1.69f; s.wheelRadius = 0.35f; s.wheelbase = 2.67f; s.mass = 1350; s.maxSpeedKmh = 175; s.enginePower = 96; s.clearance = 0.21f; s.name = new LocText("SUV", "SUV"); break;
                case VehicleBody.Van: s.length = 5.3f; s.width = 2.0f; s.height = 2.35f; s.wheelRadius = 0.36f; s.wheelbase = 3.3f; s.mass = 2100; s.maxSpeedKmh = 150; s.enginePower = 96; s.seats = 3; s.name = new LocText("Van", "Dubă"); break;
                case VehicleBody.Pickup: s.length = 5.2f; s.width = 1.85f; s.height = 1.8f; s.wheelRadius = 0.37f; s.wheelbase = 3.1f; s.mass = 1900; s.maxSpeedKmh = 170; s.enginePower = 120; s.seats = 4; s.clearance = 0.23f; s.name = new LocText("Pickup", "Camionetă"); break;
                case VehicleBody.Bus: s.length = 12f; s.width = 2.55f; s.height = 3.1f; s.wheelRadius = 0.5f; s.wheelWidth = 0.3f; s.wheelbase = 6f; s.mass = 11000; s.maxSpeedKmh = 80; s.enginePower = 210; s.seats = 90; s.clearance = 0.3f; s.name = new LocText("City bus", "Autobuz"); break;
                case VehicleBody.Truck: s.length = 8f; s.width = 2.5f; s.height = 3.4f; s.wheelRadius = 0.5f; s.wheelWidth = 0.3f; s.wheelbase = 4.6f; s.mass = 7500; s.maxSpeedKmh = 95; s.enginePower = 180; s.seats = 2; s.clearance = 0.3f; s.name = new LocText("Box truck", "Camion"); break;
                case VehicleBody.GarbageTruck: s.length = 9f; s.width = 2.5f; s.height = 3.5f; s.wheelRadius = 0.5f; s.wheelWidth = 0.3f; s.wheelbase = 4.8f; s.mass = 12000; s.maxSpeedKmh = 80; s.enginePower = 220; s.seats = 3; s.clearance = 0.3f; s.name = new LocText("Garbage truck", "Autogunoieră"); break;
                default: s.length = 9f; s.width = 2.5f; s.height = 3.2f; s.wheelRadius = 0.5f; s.wheelWidth = 0.3f; s.wheelbase = 4.6f; s.mass = 13000; s.maxSpeedKmh = 110; s.enginePower = 260; s.seats = 6; s.clearance = 0.3f; s.name = new LocText("Fire engine", "Autospecială de pompieri"); break;
            }
            s.track = s.width - s.wheelWidth - 0.08f;
            bool big = b == VehicleBody.Bus || b == VehicleBody.Truck || b == VehicleBody.GarbageTruck || b == VehicleBody.FireTruck;
            s.driverSeat = big ? new V3(-s.width * 0.25f, 1.6f, s.length * 0.5f - 1.4f) : new V3(-0.38f, 0.55f, s.length * 0.06f);
            s.headlight = new V3(s.width * 0.5f - 0.3f, big ? 0.9f : 0.68f, s.length * 0.5f);
            s.taillight = new V3(s.width * 0.5f - 0.2f, big ? 0.9f : 0.85f, -s.length * 0.5f);
            return s;
        }

        static int Paint(int variant) => MatId.Make(MatSlot.CarPaint, variant < 0 ? 0 : variant);

        /// <summary>Builds the body (and optionally the wheels). paint &lt; 0 uses variant 0 so the runtime can recolour by material.</summary>
        public static void Body(MeshData m, VehicleBody body, int lod, int paint, bool includeWheels, VehicleExtras extras = VehicleExtras.None)
        {
            var s = Spec(body);
            int pm = Paint(paint);
            switch (body)
            {
                case VehicleBody.Bus: Bus(m, s, pm, lod); break;
                case VehicleBody.Truck:
                case VehicleBody.GarbageTruck:
                case VehicleBody.FireTruck:
                    Truck(m, s, pm, lod); break;
                default: Car(m, s, pm, lod); break;
            }
            Extras(m, s, extras, lod);
            if (includeWheels)
            {
                foreach (var w in WheelPositions(s))
                {
                    var wm = new MeshData(64);
                    Wheel(wm, s.wheelRadius, s.wheelWidth, lod);
                    m.Append(wm, new Xform(w, w.x < 0 ? Mathx.PI : 0f, 1f));
                }
            }
        }

        public static V3[] WheelPositions(VehicleSpec s)
        {
            float x = s.track * 0.5f, z = s.wheelbase * 0.5f, y = s.wheelRadius;
            float zOff = s.body == VehicleBody.Bus ? -0.6f : s.body == VehicleBody.Truck || s.body == VehicleBody.GarbageTruck || s.body == VehicleBody.FireTruck ? -0.9f : 0f;
            return new[] { new V3(-x, y, z + zOff), new V3(x, y, z + zOff), new V3(-x, y, -z + zOff), new V3(x, y, -z + zOff) };
        }

        /// <summary>A wheel centred at the origin, axle along x, outer face towards +x.</summary>
        public static void Wheel(MeshData m, float r, float w, int lod)
        {
            int seg = lod == 0 ? 16 : 8;
            m.Tube(MatId.Make(MatSlot.Tire), new V3(-w * 0.5f, 0, 0), new V3(w * 0.5f, 0, 0), r, r, seg, true, 0.5f);
            // Rim face slightly proud of the tyre.
            var rim = new MeshData(32);
            rim.Tube(MatId.Make(MatSlot.Chrome), new V3(w * 0.5f, 0, 0), new V3(w * 0.5f + 0.01f, 0, 0), r * 0.62f, r * 0.62f, seg, true);
            m.Append(rim);
            if (lod == 0)
                for (int i = 0; i < 5; i++)
                {
                    float a = i / 5f * Mathx.TAU;
                    var c = new V3(w * 0.5f + 0.015f, Mathx.Sin(a) * r * 0.36f, Mathx.Cos(a) * r * 0.36f);
                    m.Tube(MatId.Make(MatSlot.DarkMetal), c, c + new V3(0.005f, 0, 0), r * 0.13f, r * 0.13f, 6, true);
                }
        }

        // ------------------------------------------------------------------ cars

        /// <summary>Side profile (z, y) of the lower body including wheel arches. Counter-clockwise.</summary>
        static List<V2> LowerProfile(VehicleSpec s, float noseTop, float tailTop, float beltF, float beltC, float beltR, float cabinFront, float cabinRear, float frontOverhangRound)
        {
            float L = s.length * 0.5f, clr = s.clearance + 0.12f;
            var wheels = WheelPositions(s);
            float zf = wheels[0].z, zr = wheels[2].z, r = s.wheelRadius, ra = r + 0.06f;
            var p = new List<V2>();
            p.Add(new V2(-L, clr));
            Arch(p, zr, r, ra, clr);
            Arch(p, zf, r, ra, clr);
            p.Add(new V2(L, clr));
            p.Add(new V2(L + 0.02f, noseTop - frontOverhangRound));
            p.Add(new V2(L - 0.1f, noseTop));
            p.Add(new V2(L - 0.25f, beltF));
            p.Add(new V2(cabinFront, beltC));
            p.Add(new V2(cabinRear, beltC));
            p.Add(new V2(-L + 0.12f, beltR));
            p.Add(new V2(-L, tailTop));
            return p;
        }

        static void Arch(List<V2> p, float zc, float r, float ra, float clr)
        {
            // From rear of the arch to its front, over the top of the wheel.
            int steps = 7;
            float h = Math.Max(0f, clr - r);
            float a0 = (float)Math.Asin(Mathx.Clamp(h / ra, -1f, 1f));
            for (int i = 0; i <= steps; i++)
            {
                float t = Mathx.Lerp(Mathx.PI - a0, a0, i / (float)steps);
                p.Add(new V2(zc + Mathx.Cos(t) * ra, r + Mathx.Sin(t) * ra));
            }
        }

        /// <summary>Extrudes a side profile (z, y) symmetrically across the width.</summary>
        static void ExtrudeProfile(MeshData m, List<V2> prof, float halfW, int sideMat, int rimMat, float uvScale = 1f)
        {
            // Sides.
            m.PlanarPolygon(sideMat, prof, new V3(halfW, 0, 0), new V3(0, 0, 1), V3.Up, V3.Right, uvScale);
            m.PlanarPolygon(sideMat, prof, new V3(-halfW, 0, 0), new V3(0, 0, 1), V3.Up, -V3.Right, uvScale);
            // Rim around the profile.
            bool ccw = Mathx.PolygonArea(prof) > 0;
            for (int i = 0; i < prof.Count; i++)
            {
                V2 a = prof[i], b = prof[(i + 1) % prof.Count];
                V2 e = b - a;
                V2 outward2 = ccw ? new V2(e.y, -e.x) : new V2(-e.y, e.x);
                var outward = new V3(0, outward2.y, outward2.x).Normalized;
                m.QuadFacing(rimMat, new V3(-halfW, a.y, a.x), new V3(halfW, a.y, a.x), new V3(halfW, b.y, b.x), new V3(-halfW, b.y, b.x), outward, uvScale);
            }
        }

        static V2 Inset(V2 p, V2 centroid, float amount)
        {
            var d = centroid - p;
            float len = d.Length;
            return len < 1e-4f ? p : p + d / len * Math.Min(amount, len * 0.5f);
        }

        static void Car(MeshData m, VehicleSpec s, int paint, int lod)
        {
            float L = s.length * 0.5f, W = s.width * 0.5f, H = s.height;
            bool van = s.body == VehicleBody.Van, pickup = s.body == VehicleBody.Pickup, suv = s.body == VehicleBody.SUV;
            float belt = van ? 1.15f : suv ? 1.0f : 0.92f;
            float noseTop = van ? 0.95f : 0.72f;
            float cabinFront, cabinRear, roofFront, roofRear;
            switch (s.body)
            {
                case VehicleBody.Hatchback: cabinFront = L * 0.3f; cabinRear = -L + 0.15f; roofFront = -L * 0.05f; roofRear = -L * 0.82f; break;
                case VehicleBody.Sedan: cabinFront = L * 0.32f; cabinRear = -L * 0.55f; roofFront = 0f; roofRear = -L * 0.32f; break;
                case VehicleBody.Estate: cabinFront = L * 0.32f; cabinRear = -L + 0.12f; roofFront = 0f; roofRear = -L * 0.92f; break;
                case VehicleBody.SUV: cabinFront = L * 0.3f; cabinRear = -L + 0.15f; roofFront = -L * 0.02f; roofRear = -L * 0.88f; break;
                case VehicleBody.Van: cabinFront = L * 0.62f; cabinRear = -L + 0.05f; roofFront = L * 0.35f; roofRear = -L + 0.08f; break;
                default: cabinFront = L * 0.32f; cabinRear = -L * 0.08f; roofFront = L * 0.06f; roofRear = -L * 0.06f; break; // pickup: short cab
            }
            float beltR = s.body == VehicleBody.Sedan ? belt - 0.02f : belt;
            var lower = LowerProfile(s, noseTop, belt - 0.1f, belt - 0.12f, belt, belt, cabinFront, cabinRear, 0.12f);
            ExtrudeProfile(m, lower, W, paint, paint, 1f);
            // Glasshouse: narrower (tumblehome) and wrapped in glass with painted pillars.
            float gw = W - 0.12f, roofY = H;
            var g = new List<V2> { new V2(cabinRear, belt), new V2(cabinFront, belt), new V2(roofFront, roofY), new V2(roofRear, roofY) };
            int glass = MatId.Make(MatSlot.CarGlass);
            // Roof.
            m.QuadFacing(paint, new V3(-gw + 0.06f, roofY, roofRear), new V3(gw - 0.06f, roofY, roofRear), new V3(gw - 0.06f, roofY, roofFront), new V3(-gw + 0.06f, roofY, roofFront), V3.Up, 1f);
            // Windscreen and rear window (slanted), framed by paint.
            m.QuadFacing(glass, new V3(-W + 0.02f, belt, cabinFront), new V3(W - 0.02f, belt, cabinFront), new V3(gw - 0.06f, roofY, roofFront), new V3(-gw + 0.06f, roofY, roofFront), new V3(0, cabinFront - roofFront, roofY - belt).Normalized, 1f);
            m.QuadFacing(glass, new V3(-W + 0.02f, beltR, cabinRear), new V3(W - 0.02f, beltR, cabinRear), new V3(gw - 0.06f, roofY, roofRear), new V3(-gw + 0.06f, roofY, roofRear), new V3(0, roofRear - cabinRear, -(roofY - beltR)).Normalized, 1f);
            // Side windows with pillars: paint polygon then inset glass slightly outside it.
            foreach (float side in new[] { -1f, 1f })
            {
                V3 Pt(V2 q, float lift) => new V3(side * (Mathx.Lerp(W - 0.02f, gw - 0.06f, (q.y - belt) / (roofY - belt)) + lift), q.y, q.x);
                var outward = new V3(side, 0.25f, 0).Normalized;
                // Painted frame (A to C pillars).
                m.QuadFacing(paint, Pt(g[0], 0), Pt(g[1], 0), Pt(g[2], 0), Pt(g[3], 0), outward, 1f);
                V2 centroid = (g[0] + g[1] + g[2] + g[3]) / 4f;
                var gi = new[] { Inset(g[0], centroid, 0.07f), Inset(g[1], centroid, 0.07f), Inset(g[2], centroid, 0.07f), Inset(g[3], centroid, 0.07f) };
                if (lod == 0 && !van)
                {
                    // Split with a B-pillar.
                    float bz = Mathx.Lerp(cabinRear, cabinFront, s.body == VehicleBody.Sedan ? 0.52f : 0.58f);
                    float t0 = Mathx.InverseLerp(gi[0].x, gi[1].x, bz);
                    var b0 = new V2(bz - 0.05f, gi[0].y);
                    var b1 = new V2(bz + 0.05f, gi[0].y);
                    var top0 = V2.Lerp(gi[3], gi[2], Mathx.InverseLerp(gi[3].x, gi[2].x, bz - 0.05f));
                    var top1 = V2.Lerp(gi[3], gi[2], Mathx.InverseLerp(gi[3].x, gi[2].x, bz + 0.05f));
                    m.QuadFacing(glass, Pt(gi[0], 0.005f), Pt(b0, 0.005f), Pt(top0, 0.005f), Pt(gi[3], 0.005f), outward, 1f);
                    m.QuadFacing(glass, Pt(b1, 0.005f), Pt(gi[1], 0.005f), Pt(gi[2], 0.005f), Pt(top1, 0.005f), outward, 1f);
                    _ = t0;
                }
                else m.QuadFacing(glass, Pt(gi[0], 0.005f), Pt(gi[1], 0.005f), Pt(gi[2], 0.005f), Pt(gi[3], 0.005f), outward, 1f);
            }
            if (pickup)
            {
                // Open load bed.
                float bedFront = cabinRear - 0.05f, bedRear = -L + 0.05f;
                m.Box(MatId.Make(MatSlot.DarkMetal), new V3(0, belt - 0.35f, (bedFront + bedRear) * 0.5f), new V3(W * 2f - 0.14f, 0.02f, bedFront - bedRear - 0.1f), 0, 1f);
            }
            Trim(m, s, lod, noseTop, belt);
        }

        static void Trim(MeshData m, VehicleSpec s, int lod, float noseTop, float belt)
        {
            float L = s.length * 0.5f, W = s.width * 0.5f;
            int plastic = MatId.Make(MatSlot.Plastic);
            int head = MatId.Make(MatSlot.HeadLight), tail = MatId.Make(MatSlot.TailLight);
            float clr = s.clearance + 0.12f;
            // Bumpers.
            m.Box(plastic, new V3(0, clr - 0.05f, L - 0.08f), new V3(W * 2f + 0.02f, 0.28f, 0.2f), 0, 1f, true);
            m.Box(plastic, new V3(0, clr - 0.05f, -L + 0.08f), new V3(W * 2f + 0.02f, 0.28f, 0.2f), 0, 1f, true);
            // Lights.
            foreach (float side in new[] { -1f, 1f })
            {
                float x = side * (W - 0.3f);
                m.QuadFacing(head, new V3(x - 0.2f, noseTop - 0.2f, L + 0.025f), new V3(x + 0.2f, noseTop - 0.2f, L + 0.025f), new V3(x + 0.2f, noseTop - 0.05f, L + 0.005f), new V3(x - 0.2f, noseTop - 0.05f, L + 0.005f), V3.Forward, 1f);
                m.QuadFacing(tail, new V3(x - 0.18f, belt - 0.32f, -L - 0.005f), new V3(x + 0.18f, belt - 0.32f, -L - 0.005f), new V3(x + 0.18f, belt - 0.12f, -L - 0.005f), new V3(x - 0.18f, belt - 0.12f, -L - 0.005f), -V3.Forward, 1f);
                if (lod == 0)
                {
                    // Mirrors.
                    m.Box(MatId.Make(MatSlot.Plastic), new V3(side * (W + 0.08f), belt + 0.05f, L * 0.28f), new V3(0.18f, 0.12f, 0.08f), 0, 1f, true);
                }
            }
            // Grille and number plates.
            m.QuadFacing(MatId.Make(MatSlot.DarkMetal), new V3(-0.45f, noseTop - 0.32f, L + 0.012f), new V3(0.45f, noseTop - 0.32f, L + 0.012f), new V3(0.45f, noseTop - 0.12f, L + 0.012f), new V3(-0.45f, noseTop - 0.12f, L + 0.012f), V3.Forward, 1f);
            if (lod == 0)
            {
                int plate = MatId.Make(MatSlot.Plaster, Palette.OldTownBase + 10);
                m.QuadFacing(plate, new V3(-0.26f, clr - 0.02f, L + 0.04f), new V3(0.26f, clr - 0.02f, L + 0.04f), new V3(0.26f, clr + 0.09f, L + 0.04f), new V3(-0.26f, clr + 0.09f, L + 0.04f), V3.Forward, 1f);
                m.QuadFacing(plate, new V3(-0.26f, clr + 0.25f, -L - 0.02f), new V3(0.26f, clr + 0.25f, -L - 0.02f), new V3(0.26f, clr + 0.36f, -L - 0.02f), new V3(-0.26f, clr + 0.36f, -L - 0.02f), -V3.Forward, 1f);
            }
            // Dark underbody so the gap above the road reads as shadow.
            m.QuadFacing(MatId.Make(MatSlot.DarkMetal), new V3(-W + 0.1f, clr, -L + 0.2f), new V3(W - 0.1f, clr, -L + 0.2f), new V3(W - 0.1f, clr, L - 0.2f), new V3(-W + 0.1f, clr, L - 0.2f), -V3.Up, 1f);
        }

        // ------------------------------------------------------------------ bus and trucks

        static void Bus(MeshData m, VehicleSpec s, int paint, int lod)
        {
            float L = s.length * 0.5f, W = s.width * 0.5f, H = s.height;
            float belt = 1.15f;
            var lower = LowerProfile(s, belt, belt, belt, belt, belt, L - 0.1f, -L + 0.02f, 0.2f);
            ExtrudeProfile(m, lower, W, paint, paint, 1f);
            int glass = MatId.Make(MatSlot.CarGlass);
            int white = MatId.Make(MatSlot.CarPaint, Palette.CarAmbulance);
            // Window band and roof.
            m.Box(white, new V3(0, H - 0.35f, -0.02f), new V3(W * 2f, 0.35f, L * 2f - 0.06f), 0, 1f, true);
            foreach (float side in new[] { -1f, 1f })
            {
                var outward = new V3(side, 0, 0);
                int panes = lod == 0 ? 6 : 1;
                float z0 = -L + 0.3f, z1 = L - 0.9f;
                for (int i = 0; i < panes; i++)
                {
                    float a = Mathx.Lerp(z0, z1, i / (float)panes) + 0.04f, b = Mathx.Lerp(z0, z1, (i + 1) / (float)panes) - 0.04f;
                    m.QuadFacing(glass, new V3(side * W, belt, a), new V3(side * W, belt, b), new V3(side * W, H - 0.35f, b), new V3(side * W, H - 0.35f, a), outward, 1f);
                }
                if (lod == 0)
                    for (int i = 0; i < panes + 1; i++)
                    {
                        float z = Mathx.Lerp(z0, z1, i / (float)panes);
                        m.QuadFacing(white, new V3(side * (W + 0.002f), belt, z - 0.04f), new V3(side * (W + 0.002f), belt, z + 0.04f), new V3(side * (W + 0.002f), H - 0.35f, z + 0.04f), new V3(side * (W + 0.002f), H - 0.35f, z - 0.04f), outward, 1f);
                    }
            }
            // Front: large windscreen, destination display.
            m.QuadFacing(glass, new V3(-W + 0.05f, belt - 0.2f, L + 0.001f), new V3(W - 0.05f, belt - 0.2f, L + 0.001f), new V3(W - 0.05f, H - 0.45f, L + 0.001f), new V3(-W + 0.05f, H - 0.45f, L + 0.001f), V3.Forward, 1f);
            m.QuadFacing(MatId.Make(MatSlot.Emissive, 2), new V3(-W + 0.25f, H - 0.4f, L + 0.003f), new V3(W - 0.25f, H - 0.4f, L + 0.003f), new V3(W - 0.25f, H - 0.12f, L + 0.003f), new V3(-W + 0.25f, H - 0.12f, L + 0.003f), V3.Forward, 1f);
            m.QuadFacing(MatId.Make(MatSlot.DarkMetal), new V3(-W + 0.05f, H - 0.45f, L - 0.05f), new V3(W - 0.05f, H - 0.45f, L - 0.05f), new V3(W - 0.05f, H, L - 0.05f), new V3(-W + 0.05f, H, L - 0.05f), V3.Forward, 1f);
            m.QuadFacing(glass, new V3(-W + 0.1f, belt, -L - 0.001f), new V3(W - 0.1f, belt, -L - 0.001f), new V3(W - 0.1f, H - 0.4f, -L - 0.001f), new V3(-W + 0.1f, H - 0.4f, -L - 0.001f), -V3.Forward, 1f);
            // Doors on the right side.
            foreach (float dz in new[] { L - 1.2f, 0.4f, -L + 2.4f })
                m.QuadFacing(MatId.Make(MatSlot.CarGlass), new V3(W + 0.004f, 0.35f, dz - 0.6f), new V3(W + 0.004f, 0.35f, dz + 0.6f), new V3(W + 0.004f, H - 0.4f, dz + 0.6f), new V3(W + 0.004f, H - 0.4f, dz - 0.6f), V3.Right, 1f);
            Trim(m, s, lod, belt, belt + 0.1f);
        }

        static void Truck(MeshData m, VehicleSpec s, int paint, int lod)
        {
            float L = s.length * 0.5f, W = s.width * 0.5f, H = s.height;
            float cabLen = 2.1f, cabH = 2.9f, cabFront = L, cabRear = L - cabLen;
            int glass = MatId.Make(MatSlot.CarGlass);
            int chassis = MatId.Make(MatSlot.DarkMetal);
            // Chassis rails.
            m.Box(chassis, new V3(0, 0.55f, 0), new V3(1.1f, 0.3f, L * 2f - 0.3f), 0, 1f, true);
            // Cab.
            int cabPaint = s.body == VehicleBody.FireTruck ? paint : MatId.Make(MatSlot.CarPaint, s.body == VehicleBody.GarbageTruck ? Palette.CarGarbage : 0);
            m.Box(cabPaint, new V3(0, 0.75f, cabRear + cabLen * 0.5f), new V3(W * 2f, cabH - 0.75f, cabLen), 0, 1f, true);
            m.QuadFacing(glass, new V3(-W + 0.08f, 1.75f, cabFront + 0.002f), new V3(W - 0.08f, 1.75f, cabFront + 0.002f), new V3(W - 0.08f, cabH - 0.15f, cabFront + 0.002f), new V3(-W + 0.08f, cabH - 0.15f, cabFront + 0.002f), V3.Forward, 1f);
            foreach (float side in new[] { -1f, 1f })
                m.QuadFacing(glass, new V3(side * (W + 0.002f), 1.6f, cabRear + 0.4f), new V3(side * (W + 0.002f), 1.6f, cabFront - 0.15f), new V3(side * (W + 0.002f), cabH - 0.2f, cabFront - 0.15f), new V3(side * (W + 0.002f), cabH - 0.2f, cabRear + 0.4f), new V3(side, 0, 0), 1f);
            float bodyFront = cabRear - 0.15f, bodyRear = -L;
            switch (s.body)
            {
                case VehicleBody.Truck:
                    m.Box(MatId.Make(MatSlot.Plaster, Palette.OldTownBase + 10), new V3(0, 0.95f, (bodyFront + bodyRear) * 0.5f), new V3(W * 2f, H - 0.95f, bodyFront - bodyRear), 0, 2f, true);
                    break;
                case VehicleBody.GarbageTruck:
                    m.Box(paint, new V3(0, 0.95f, (bodyFront + bodyRear) * 0.5f + 0.4f), new V3(W * 2f - 0.1f, H - 1.05f, bodyFront - bodyRear - 0.8f), 0, 2f, true);
                    m.Box(MatId.Make(MatSlot.DarkMetal), new V3(0, 0.8f, bodyRear + 0.5f), new V3(W * 2f, H - 1.0f, 1.0f), 0, 1f, true);
                    break;
                default:
                    m.Box(paint, new V3(0, 0.95f, (bodyFront + bodyRear) * 0.5f), new V3(W * 2f, 1.9f, bodyFront - bodyRear), 0, 2f, true);
                    // Roller shutters for equipment lockers.
                    foreach (float side in new[] { -1f, 1f })
                        for (int i = 0; i < 3; i++)
                        {
                            float z0 = bodyRear + 0.3f + i * (bodyFront - bodyRear - 0.4f) / 3f, z1 = z0 + (bodyFront - bodyRear - 0.4f) / 3f - 0.15f;
                            m.QuadFacing(MatId.Make(MatSlot.RoofMetal, 6), new V3(side * (W + 0.003f), 1.05f, z0), new V3(side * (W + 0.003f), 1.05f, z1), new V3(side * (W + 0.003f), 2.7f, z1), new V3(side * (W + 0.003f), 2.7f, z0), new V3(side, 0, 0), 1f);
                        }
                    // Ladder on the roof.
                    int metal = MatId.Make(MatSlot.Metal);
                    foreach (float x in new[] { -0.35f, 0.35f })
                        m.Tube(metal, new V3(x, 3.0f, bodyRear + 0.2f), new V3(x, 3.05f, cabFront - 0.5f), 0.04f, 0.04f, 4);
                    if (lod == 0)
                        for (float z = bodyRear + 0.4f; z < cabFront - 0.6f; z += 0.4f)
                            m.Tube(metal, new V3(-0.35f, 3.02f, z), new V3(0.35f, 3.02f, z), 0.02f, 0.02f, 3);
                    break;
            }
            float clr = s.clearance + 0.12f;
            m.Box(MatId.Make(MatSlot.Plastic), new V3(0, clr - 0.05f, L - 0.1f), new V3(W * 2f, 0.4f, 0.2f), 0, 1f, true);
            foreach (float side in new[] { -1f, 1f })
            {
                float x = side * (W - 0.3f);
                m.QuadFacing(MatId.Make(MatSlot.HeadLight), new V3(x - 0.18f, 0.75f, L + 0.003f), new V3(x + 0.18f, 0.75f, L + 0.003f), new V3(x + 0.18f, 0.95f, L + 0.003f), new V3(x - 0.18f, 0.95f, L + 0.003f), V3.Forward, 1f);
                m.QuadFacing(MatId.Make(MatSlot.TailLight), new V3(x - 0.15f, 0.7f, -L - 0.003f), new V3(x + 0.15f, 0.7f, -L - 0.003f), new V3(x + 0.15f, 0.9f, -L - 0.003f), new V3(x - 0.15f, 0.9f, -L - 0.003f), -V3.Forward, 1f);
                // Mud guards over the wheels.
            }
        }

        static void Extras(MeshData m, VehicleSpec s, VehicleExtras e, int lod)
        {
            float roofZ = s.body == VehicleBody.Van ? s.length * 0.2f : -s.length * 0.08f;
            if ((e & VehicleExtras.TaxiSign) != 0)
            {
                m.Box(MatId.Make(MatSlot.Emissive, 3), new V3(0, s.height, roofZ), new V3(0.55f, 0.17f, 0.18f), 0, 1f, false);
            }
            if ((e & (VehicleExtras.PoliceBar | VehicleExtras.AmbulanceBar)) != 0)
            {
                bool police = (e & VehicleExtras.PoliceBar) != 0;
                float y = s.body == VehicleBody.Van || s.body == VehicleBody.FireTruck ? s.height - (s.body == VehicleBody.FireTruck ? 0.3f : 0f) : s.height;
                float z = s.body == VehicleBody.FireTruck ? s.length * 0.5f - 1.1f : roofZ + 0.2f;
                m.Box(MatId.Make(MatSlot.Emissive, police ? 4 : 5), new V3(-0.35f, y, z), new V3(0.62f, 0.12f, 0.22f), 0, 1f, false);
                m.Box(MatId.Make(MatSlot.Emissive, police ? 5 : 5), new V3(0.35f, y, z), new V3(0.62f, 0.12f, 0.22f), 0, 1f, false);
            }
            if ((e & VehicleExtras.CourierBox) != 0)
            {
                m.Box(MatId.Make(MatSlot.CarPaint, Palette.CarCourier), new V3(0, s.height * 0.35f, -s.length * 0.2f), new V3(s.width - 0.1f, s.height * 0.65f, s.length * 0.5f), 0, 1f, true);
            }
        }

        /// <summary>Light positions for the runtime (local space).</summary>
        public static V3[] BeaconPositions(VehicleSpec s)
        {
            float roofZ = s.body == VehicleBody.Van ? s.length * 0.2f : -s.length * 0.08f;
            float y = s.height + 0.08f;
            float z = s.body == VehicleBody.FireTruck ? s.length * 0.5f - 1.1f : roofZ + 0.2f;
            if (s.body == VehicleBody.FireTruck) y = s.height - 0.2f;
            return new[] { new V3(-0.35f, y, z), new V3(0.35f, y, z) };
        }
    }
}
