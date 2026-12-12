using System.Collections.Generic;
using Brasov.Gfx;
using Brasov.Jobs;
using UnityEngine;

namespace Brasov.Game
{
    /// <summary>A car model the player can own, steal or get from work. Brands are fictional ("Bârsa" after Țara Bârsei).</summary>
    public sealed class VehicleModel
    {
        public string id;
        public LocText name;
        public VehicleBody body;
        public VehicleExtras extras;
        /// <summary>Fixed paint, or null for a random palette colour.</summary>
        public Color? paint;
        public int price;
        public bool forSale;
        /// <summary>The job vehicle role (taxi, police...) or None for private cars.</summary>
        public VehicleNeed role;
        public bool siren;
        public float powerFactor = 1f;

        public VehicleSpec Spec => VehicleMesher.Spec(body);
    }

    public static class VehicleCatalog
    {
        static Color Hex(string h) { ColorUtility.TryParseHtmlString("#" + h, out var c); return c; }

        public static readonly List<VehicleModel> All = new List<VehicleModel>
        {
            // Private cars (realistic 2026 Romanian prices in lei, new).
            new VehicleModel { id = "barsa_compact", name = new LocText("Bârsa Compact", "Bârsa Compact"), body = VehicleBody.Hatchback, price = 72000, forSale = true },
            new VehicleModel { id = "dacia_logan", name = new LocText("Bârsa Berlina", "Bârsa Berlina"), body = VehicleBody.Sedan, price = 84000, forSale = true },
            new VehicleModel { id = "barsa_break", name = new LocText("Bârsa Break", "Bârsa Break"), body = VehicleBody.Estate, price = 98000, forSale = true },
            new VehicleModel { id = "barsa_teren", name = new LocText("Bârsa Teren 4x4", "Bârsa Teren 4x4"), body = VehicleBody.SUV, price = 118000, forSale = true, powerFactor = 1.1f },
            new VehicleModel { id = "barsa_papuc", name = new LocText("Bârsa Papuc pickup", "Bârsa Papuc"), body = VehicleBody.Pickup, price = 109000, forSale = true },
            new VehicleModel { id = "furgon", name = new LocText("Furgon utility van", "Furgon utilitar"), body = VehicleBody.Van, price = 145000, forSale = true },
            new VehicleModel { id = "rabla", name = new LocText("Old Bârsa 1300 (second hand)", "Bârsa 1300 veche (second hand)"), body = VehicleBody.Sedan, price = 9500, forSale = true, powerFactor = 0.7f, paint = Hex("C8B27A") },

            // Work vehicles.
            new VehicleModel { id = "taxi", name = new LocText("Taxi", "Taxi"), body = VehicleBody.Sedan, extras = VehicleExtras.TaxiSign, paint = Hex("F2C200"), role = VehicleNeed.Taxi },
            new VehicleModel { id = "police", name = new LocText("Police car", "Mașină de poliție"), body = VehicleBody.Sedan, extras = VehicleExtras.PoliceBar, paint = Hex("E8ECF2"), role = VehicleNeed.Police, siren = true, powerFactor = 1.35f },
            new VehicleModel { id = "ambulance", name = new LocText("Ambulance", "Ambulanță"), body = VehicleBody.Van, extras = VehicleExtras.AmbulanceBar, paint = Hex("F4F4F0"), role = VehicleNeed.Ambulance, siren = true, powerFactor = 1.2f },
            new VehicleModel { id = "courier_van", name = new LocText("Courier van", "Dubă de curierat"), body = VehicleBody.Van, extras = VehicleExtras.CourierBox, paint = Hex("D84315"), role = VehicleNeed.Van },
            new VehicleModel { id = "delivery_car", name = new LocText("Delivery car", "Mașină de livrări"), body = VehicleBody.Hatchback, extras = VehicleExtras.CourierBox, paint = Hex("2E7D32"), role = VehicleNeed.Car },
            new VehicleModel { id = "bus", name = new LocText("City bus", "Autobuz"), body = VehicleBody.Bus, paint = Hex("1565C0"), role = VehicleNeed.Bus },
            new VehicleModel { id = "truck", name = new LocText("Box truck", "Camion"), body = VehicleBody.Truck, paint = Hex("ECEFF1"), role = VehicleNeed.Truck },
            new VehicleModel { id = "garbage", name = new LocText("Garbage truck", "Autogunoieră"), body = VehicleBody.GarbageTruck, paint = Hex("EF6C00"), role = VehicleNeed.GarbageTruck },
            new VehicleModel { id = "fire", name = new LocText("Fire engine", "Autospecială"), body = VehicleBody.FireTruck, paint = Hex("B71C1C"), role = VehicleNeed.FireTruck, siren = true },
        };

        public static VehicleModel Get(string id)
        {
            if (string.IsNullOrEmpty(id)) return null;
            foreach (var m in All) if (m.id == id) return m;
            return null;
        }

        /// <summary>The vehicle a job hands out, or null when the player uses their own (or walks).</summary>
        public static VehicleModel ForNeed(VehicleNeed need)
        {
            switch (need)
            {
                case VehicleNeed.Taxi: return Get("taxi");
                case VehicleNeed.Police: return Get("police");
                case VehicleNeed.Ambulance: return Get("ambulance");
                case VehicleNeed.Van: return Get("courier_van");
                case VehicleNeed.Car: case VehicleNeed.Scooter: return Get("delivery_car");
                case VehicleNeed.Bus: return Get("bus");
                case VehicleNeed.Truck: return Get("truck");
                case VehicleNeed.GarbageTruck: return Get("garbage");
                case VehicleNeed.FireTruck: return Get("fire");
                default: return null;
            }
        }

        /// <summary>A plain private car of a body type (traffic, parked cars turned real).</summary>
        public static VehicleModel ForBody(VehicleBody body)
        {
            foreach (var m in All) if (m.body == body && m.role == VehicleNeed.None && m.forSale && m.id != "rabla") return m;
            return Get("dacia_logan");
        }

        public static Color RandomPaint(System.Random rng) => Palette.Car(rng.Next(16)).ToUnity();
    }
}
