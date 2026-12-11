using System;
using System.Collections.Generic;

namespace Brasov.World
{
    public enum RoadClass
    {
        Highway = 0,
        Boulevard = 1,
        Street = 2,
        OldTownStreet = 3,
        Pedestrian = 4,
        Alley = 5,
        MountainRoad = 6,
        Trail = 7,
        Narrow = 8,
        Runway = 9,
        Rail = 10,
    }

    public enum DistrictStyle
    {
        OldTown,
        Schei,
        NewCenter,
        Blocks,
        ModernResidential,
        Industrial,
        Suburban,
        Resort,
        Park,
        Forest,
        Fields,
        Airport,
        Water,
    }

    public enum LandmarkType
    {
        BlackChurch,
        CouncilHouse,
        CouncilSquare,
        WhiteTower,
        BlackTower,
        CatherinesGate,
        ScheiGate,
        WeaversBastion,
        RopeStreet,
        StNicholasChurch,
        FirstRomanianSchool,
        Citadel,
        TampaSign,
        CableCarBase,
        CableCarTop,
        TrainStation,
        CivicCenter,
        Theatre,
        CityHall,
        University,
        Hospital,
        PoliceHQ,
        FireStation,
        Mall,
        Stadium,
        Airport,
        Lake,
        Zoo,
        SolomonsRocks,
        StBartholomewChurch,
        PoianaGondola,
        SkiSlope,
        Hotel,
        Factory,
        AircraftHangar,
        Park,
        Market,
        BusTerminal,
        PlayerHome,
        ChristmasMarket,
        GangGarages,
    }

    public enum PoiType
    {
        Home,
        Shop,
        Supermarket,
        NonStop,
        Cafe,
        Restaurant,
        FastFood,
        Bar,
        Club,
        Bank,
        Pharmacy,
        Hospital,
        Police,
        FireStation,
        BusStop,
        Office,
        Factory,
        Hotel,
        School,
        University,
        CarDealer,
        RealEstate,
        Gym,
        ChopShop,
        GasStation,
        PostOffice,
        Market,
        Mall,
        CableCarBase,
        CableCarTop,
        TrainStation,
        Airport,
        Church,
        Museum,
        DrivingSchool,
        PhoneShop,
        ClothesShop,
        Bakery,
        BettingShop,
        ConstructionSite,
        Newsroom,
        Warehouse,
        Garage,
        SkiSchool,
        TourOffice,
        CallCenter,
        Salvamont,
        ForestRanger,
        Clinic,
    }

    [Serializable]
    public class RoadDef
    {
        public string id;
        public string name;
        public RoadClass cls;
        public List<V2> points = new List<V2>();
        public bool oneWay;

        public RoadDef(string id, string name, RoadClass cls, params V2[] pts)
        {
            this.id = id;
            this.name = name;
            this.cls = cls;
            points.AddRange(pts);
        }
    }

    [Serializable]
    public class DistrictDef
    {
        public string id;
        public string name;
        public DistrictStyle style;
        public List<V2> polygon = new List<V2>();
        /// <summary>0..1 how much of the available space gets built on.</summary>
        public float density = 0.8f;
        /// <summary>Main orientation of the street grid (heading, radians).</summary>
        public float gridHeading;
        public LocText description;

        public DistrictDef(string id, string name, DistrictStyle style, float density, float gridHeadingDeg, params V2[] poly)
        {
            this.id = id;
            this.name = name;
            this.style = style;
            this.density = density;
            gridHeading = gridHeadingDeg * Mathx.Deg2Rad;
            polygon.AddRange(poly);
        }

        public bool Contains(V2 p) => Mathx.PointInPolygon(p, polygon);
    }

    [Serializable]
    public class LandmarkDef
    {
        public string id;
        public LocText name;
        public LandmarkType type;
        public V2 position;
        /// <summary>Heading in radians the landmark faces.</summary>
        public float yaw;
        /// <summary>Radius kept free of procedural buildings.</summary>
        public float clearRadius;
        public LocText fact;
        public bool tourStop;

        public LandmarkDef(string id, LocText name, LandmarkType type, V2 pos, float yawDeg, float clearRadius, LocText fact, bool tourStop = false)
        {
            this.id = id;
            this.name = name;
            this.type = type;
            position = pos;
            yaw = yawDeg * Mathx.Deg2Rad;
            this.clearRadius = clearRadius;
            this.fact = fact;
            this.tourStop = tourStop;
        }
    }

    /// <summary>Hill or mountain used by the terrain model.</summary>
    [Serializable]
    public class HillDef
    {
        public string name;
        public V2 center;
        public float radiusAlong, radiusAcross;
        /// <summary>Heading of the long axis, radians.</summary>
        public float axis;
        public float height;
        /// <summary>Extra steepness on the side facing this heading (radians); used for Tâmpa's cliff.</summary>
        public float steepSide = float.NaN;
        public float forest = 1f;

        public HillDef(string name, V2 c, float along, float across, float axisDeg, float height, float forest = 1f)
        {
            this.name = name;
            center = c;
            radiusAlong = along;
            radiusAcross = across;
            axis = axisDeg * Mathx.Deg2Rad;
            this.height = height;
            this.forest = forest;
        }
    }

    [Serializable]
    public class PoiDef
    {
        public string id;
        public LocText name;
        public PoiType type;
        public V2 position;
        public float yaw;
        public string districtId;
        public int buildingId = -1;
        /// <summary>Optional landmark this POI belongs to.</summary>
        public string landmarkId;

        public PoiDef(string id, LocText name, PoiType type, V2 pos, float yawDeg = 0, string landmarkId = null)
        {
            this.id = id;
            this.name = name;
            this.type = type;
            position = pos;
            yaw = yawDeg * Mathx.Deg2Rad;
            this.landmarkId = landmarkId;
        }
    }

    [Serializable]
    public class BusLineDef
    {
        public string id;
        public LocText name;
        /// <summary>Ordered list of road ids (with direction) the bus drives along.</summary>
        public List<string> stopIds = new List<string>();
        public ColorF color;

        public BusLineDef(string id, LocText name, ColorF color, params string[] stops)
        {
            this.id = id;
            this.name = name;
            this.color = color;
            stopIds.AddRange(stops);
        }
    }

    [Serializable]
    public class BusStopDef
    {
        public string id;
        public string name;
        public V2 position;
        public BusStopDef(string id, string name, V2 pos) { this.id = id; this.name = name; position = pos; }
    }
}
