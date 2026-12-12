using System;
using System.Collections.Generic;
using Brasov.Sim;

namespace Brasov.Jobs
{
    public enum JobCategory { Food, Retail, Transport, Delivery, Trades, Industry, Office, Tourism, Public, Health, Education, Nightlife, Outdoor, Creative }

    /// <summary>How the work is played.</summary>
    public enum JobTemplate
    {
        /// <summary>Drive or walk a sequence of waypoints (deliveries, taxi, bus, patrol).</summary>
        Route,
        /// <summary>Stand at a workstation and play minigames (barista, cashier, programmer).</summary>
        Station,
        /// <summary>Walk between task spots inside a workplace area, minigame at each.</summary>
        Shift,
    }

    public enum Minigame
    {
        None,
        Timing,     // stop the needle in the green zone
        Sequence,   // repeat a sequence of steps/keys (recipes)
        Typing,     // type the words
        Quiz,       // answer questions (Brașov facts, customer needs)
        Cashier,    // count change
        Wiring,     // match colours
        Repair,     // find the faulty part
        Hold,       // keep a marker inside a moving zone
        Sorting,    // sort items into bins
        Rhythm,     // hit the beat (DJ)
    }

    public enum RouteStyle
    {
        PickupDropoff,  // go to A, then B
        Passengers,     // taxi: passenger at A, destination B, fare by distance
        BusLine,        // follow the stops of a bus line
        Patrol,         // visit N random points
        Bins,           // many close stops along streets
        Tour,           // walk tourists between landmarks, quiz at each
        Emergency,      // drive fast to an incident, then minigame
        Mail,           // several mailboxes in one area
        Survey,         // visit points in nature (forest ranger, salvamont)
        Showing,        // real estate: show apartments in new buildings
    }

    public enum VehicleNeed { None, OnFoot, AnyVehicle, Car, Van, Taxi, Bus, Truck, GarbageTruck, Police, FireTruck, Ambulance, Scooter }

    [Serializable]
    public class JobRank
    {
        public LocText title;
        public int xpNeeded;
        public float payMultiplier;
        public JobRank(LocText title, int xp, float mult) { this.title = title; xpNeeded = xp; payMultiplier = mult; }
    }

    [Serializable]
    public class JobDef
    {
        public string id;
        public LocText title;
        public LocText employer;
        public LocText description;
        public JobCategory category;
        public JobTemplate template;
        public RouteStyle route;
        public Minigame minigame;
        public Minigame minigame2;
        public VehicleNeed vehicle;
        public string workplacePoi;
        /// <summary>Base pay per completed task, in lei (realistic for 2026 Brașov).</summary>
        public int payPerTask;
        public int tasksPerShift = 6;
        /// <summary>Work window in hours. start == end means any time (24-hour services and gig work).</summary>
        public int startHour, endHour;
        /// <summary>Freelance / app work: no employer, you sign up and work whenever you like.</summary>
        public bool gig;
        public bool weekendsOff;
        public string[] requires = new string[0];
        public bool needsCleanRecord;
        /// <summary>Months when the job is available (null = all year).</summary>
        public int[] months;
        public List<JobRank> ranks = new List<JobRank>();
        public bool tips;
        public bool darkOnly;
        /// <summary>Metered jobs (taxi) also earn this much per kilometre driven with a passenger.</summary>
        public float payPerKm;

        public bool IsGig => gig;
        public bool AnyTime => startHour == endHour;

        public bool IsOpen(GameTime t)
        {
            if (months != null && Array.IndexOf(months, t.Month) < 0) return false;
            if (weekendsOff && t.IsWeekend) return false;
            if (AnyTime) return true;
            int h = t.HourInt;
            return startHour < endHour ? h >= startHour && h < endHour : h >= startHour || h < endHour;
        }

        public string Hours => AnyTime ? Loc.T("Any time", "Oricând") : $"{startHour:00}:00 - {endHour:00}:00";
    }

    /// <summary>Realistic jobs in Brașov. Employers are fictional.</summary>
    public static class JobCatalog
    {
        static List<JobDef> _all;
        public static List<JobDef> All => _all ?? (_all = Build());

        public static JobDef Get(string id)
        {
            foreach (var j in All) if (j.id == id) return j;
            return null;
        }

        static List<JobRank> Ranks(params (string en, string ro, int xp, float mult)[] r)
        {
            var list = new List<JobRank>();
            foreach (var x in r) list.Add(new JobRank(new LocText(x.en, x.ro), x.xp, x.mult));
            return list;
        }

        static JobDef J(string id, string en, string ro, string empEn, string empRo, JobCategory cat, JobTemplate tpl, string poi, int pay, int start, int end)
        {
            return new JobDef
            {
                id = id, title = new LocText(en, ro), employer = new LocText(empEn, empRo), category = cat, template = tpl,
                workplacePoi = poi, payPerTask = pay, startHour = start, endHour = end,
            };
        }

        static List<JobDef> Build()
        {
            var l = new List<JobDef>();
            JobDef j;

            // ---------------------------------------------------------------- Food & drink
            j = J("barista", "Barista", "Barista", "Coroana Café", "Cafeneaua Coroana", JobCategory.Food, JobTemplate.Station, "cafe_coroana", 42, 7, 16);
            j.minigame = Minigame.Sequence; j.minigame2 = Minigame.Timing; j.tips = true;
            j.description = new LocText("Espresso, flat whites and the occasional tourist asking for 'a coffee like in Vienna' in Piața Sfatului.",
                                        "Espresso, flat white și câte un turist care cere „o cafea ca la Viena”, în Piața Sfatului.");
            j.ranks = Ranks(("Trainee barista", "Barista stagiar", 0, 1f), ("Barista", "Barista", 120, 1.15f), ("Head barista", "Barista șef", 400, 1.35f), ("Café manager", "Manager de cafenea", 1000, 1.7f));
            l.Add(j);

            j = J("waiter", "Waiter", "Ospătar", "Sub Tâmpa Restaurant", "Restaurantul Sub Tâmpa", JobCategory.Food, JobTemplate.Shift, "rest_sub_tampa", 38, 11, 23);
            j.minigame = Minigame.Sequence; j.tips = true;
            j.description = new LocText("Take orders on the terrace of Strada Republicii and keep the ciorbă hot.", "Iei comenzi pe terasa de pe Strada Republicii și ai grijă ca ciorba să ajungă fierbinte.");
            j.ranks = Ranks(("Waiter", "Ospătar", 0, 1f), ("Senior waiter", "Ospătar senior", 150, 1.15f), ("Maître d'", "Șef de sală", 500, 1.4f));
            l.Add(j);

            j = J("cook", "Cook", "Bucătar", "Șchei Bistro", "Bistro Șcheiul", JobCategory.Food, JobTemplate.Station, "bistro_schei", 55, 10, 22);
            j.minigame = Minigame.Sequence; j.minigame2 = Minigame.Timing;
            j.description = new LocText("Sarmale, papanași and tochitură for hungry hikers coming down from Tâmpa.", "Sarmale, papanași și tochitură pentru drumeții flămânzi care coboară de pe Tâmpa.");
            j.ranks = Ranks(("Kitchen helper", "Ajutor de bucătar", 0, 0.85f), ("Cook", "Bucătar", 120, 1f), ("Chef de partie", "Chef de partie", 400, 1.3f), ("Head chef", "Bucătar șef", 1100, 1.75f));
            l.Add(j);

            j = J("baker", "Pretzel baker", "Brutar de covrigi", "Strada Lungă Pretzel Bakery", "Covrigăria de pe Lungă", JobCategory.Food, JobTemplate.Station, "covrigaria", 36, 4, 12);
            j.minigame = Minigame.Timing; j.minigame2 = Minigame.Sequence;
            j.description = new LocText("Start before dawn: knead, shape, seed and bake hundreds of hot covrigi.", "Începi înainte de răsărit: frămânți, modelezi, presari semințe și coci sute de covrigi calzi.");
            j.ranks = Ranks(("Baker's helper", "Ajutor brutar", 0, 1f), ("Baker", "Brutar", 150, 1.2f), ("Master baker", "Maistru brutar", 500, 1.5f));
            l.Add(j);

            j = J("kurtos", "Chimney cake vendor", "Vânzător de kürtős", "Christmas Market Stand", "Chioșcul din Târgul de Crăciun", JobCategory.Food, JobTemplate.Station, "kurtos_stand", 34, 10, 22);
            j.minigame = Minigame.Cashier; j.minigame2 = Minigame.Timing; j.months = new[] { 11, 12, 1 }; j.tips = true;
            j.description = new LocText("Seasonal: roast kürtős over charcoal at the Christmas market in Piața Sfatului.", "Sezonier: coci kürtős pe jar la Târgul de Crăciun din Piața Sfatului.");
            j.ranks = Ranks(("Seasonal vendor", "Vânzător sezonier", 0, 1f), ("Stand chief", "Șef de stand", 200, 1.3f));
            l.Add(j);

            j = J("bartender", "Bartender", "Barman", "Club Kronstadt", "Club Kronstadt", JobCategory.Nightlife, JobTemplate.Station, "club_kronstadt", 46, 20, 4);
            j.minigame = Minigame.Sequence; j.tips = true;
            j.description = new LocText("Cocktails and cold Romanian beer until the sun rises over Tâmpa.", "Cocktailuri și bere rece până răsare soarele peste Tâmpa.");
            j.ranks = Ranks(("Barback", "Ajutor barman", 0, 0.85f), ("Bartender", "Barman", 120, 1f), ("Head bartender", "Barman șef", 450, 1.4f));
            l.Add(j);

            j = J("dj", "DJ", "DJ", "Club Kronstadt", "Club Kronstadt", JobCategory.Nightlife, JobTemplate.Station, "club_kronstadt", 95, 22, 4);
            j.minigame = Minigame.Rhythm; j.weekendsOff = false;
            j.description = new LocText("Keep the dance floor of the old town's busiest club moving.", "Ții ringul de dans în mișcare în cel mai aglomerat club din centrul vechi.");
            j.ranks = Ranks(("Warm-up DJ", "DJ de deschidere", 0, 1f), ("Resident DJ", "DJ rezident", 300, 1.5f), ("Headliner", "Headliner", 900, 2.2f));
            l.Add(j);

            // ---------------------------------------------------------------- Retail
            j = J("cashier", "Cashier", "Casier", "Prețul Bun Supermarket", "Supermarket Prețul Bun", JobCategory.Retail, JobTemplate.Station, "supermarket_astra", 34, 7, 22);
            j.minigame = Minigame.Cashier; j.minigame2 = Minigame.Sorting;
            j.description = new LocText("Scan, count change, and smile at the pensioner paying in 10-ban coins.", "Scanezi, dai rest și zâmbești pensionarului care plătește în monede de 10 bani.");
            j.ranks = Ranks(("Cashier", "Casier", 0, 1f), ("Senior cashier", "Casier principal", 150, 1.15f), ("Shift supervisor", "Șef de tură", 450, 1.4f), ("Store manager", "Manager de magazin", 1100, 1.9f));
            l.Add(j);

            j = J("market", "Market vendor", "Vânzător la piață", "Star Market", "Piața Star", JobCategory.Retail, JobTemplate.Station, "market_star", 30, 6, 14);
            j.minigame = Minigame.Cashier; j.tips = false;
            j.description = new LocText("Sell burduf cheese and mountain vegetables; haggling is part of the job.", "Vinzi brânză de burduf și legume de munte; negocierea face parte din meserie.");
            j.ranks = Ranks(("Helper", "Ajutor", 0, 1f), ("Stall keeper", "Tarabagiu", 150, 1.25f), ("Market trader", "Comerciant", 500, 1.6f));
            l.Add(j);

            j = J("pharmacist", "Pharmacy assistant", "Asistent de farmacie", "Coroana Pharmacy", "Farmacia Coroana", JobCategory.Health, JobTemplate.Station, "pharmacy_coroana", 62, 8, 20);
            j.minigame = Minigame.Quiz; j.minigame2 = Minigame.Cashier; j.requires = new[] { Qualifications.CertPharmacy };
            j.description = new LocText("Match prescriptions, give advice, never run out of vitamin C in winter.", "Potrivești rețete, dai sfaturi și nu rămâi niciodată fără vitamina C iarna.");
            j.ranks = Ranks(("Assistant", "Asistent", 0, 1f), ("Senior assistant", "Asistent principal", 200, 1.2f), ("Pharmacy manager", "Farmacist șef", 700, 1.6f));
            l.Add(j);

            // ---------------------------------------------------------------- Delivery & transport
            j = J("courier", "Parcel courier", "Curier", "RapidColet", "RapidColet", JobCategory.Delivery, JobTemplate.Route, "courier_depot", 58, 8, 19);
            j.route = RouteStyle.PickupDropoff; j.vehicle = VehicleNeed.Van; j.requires = new[] { Qualifications.LicenseB }; j.tasksPerShift = 5; j.weekendsOff = true;
            j.description = new LocText("Deliver parcels all over the city. Nobody is ever home on the 4th floor without an elevator.", "Livrezi colete în tot orașul. La etajul 4 fără lift nu e niciodată nimeni acasă.");
            j.ranks = Ranks(("Courier", "Curier", 0, 1f), ("Senior courier", "Curier senior", 150, 1.2f), ("Route planner", "Coordonator de rute", 500, 1.5f));
            l.Add(j);

            j = J("food_delivery", "Food delivery rider", "Livrator de mâncare", "FoameApp", "FoameApp", JobCategory.Delivery, JobTemplate.Route, "foame_hub", 24, 0, 0);
            j.route = RouteStyle.PickupDropoff; j.vehicle = VehicleNeed.AnyVehicle; j.tips = true; j.tasksPerShift = 4; j.gig = true;
            j.description = new LocText("Gig work: pick up shaorma and pizza, deliver it hot. Rain means bigger tips.", "Lucru la comandă: ridici shaorma și pizza și le duci calde. Ploaia înseamnă bacșișuri mai mari.");
            j.ranks = Ranks(("Rider", "Livrator", 0, 1f), ("Top rider", "Livrator de top", 200, 1.25f), ("Fleet captain", "Coordonator flotă", 600, 1.5f));
            l.Add(j);

            j = J("mail", "Postman", "Poștaș", "Post Office no. 1", "Oficiul Poștal nr. 1", JobCategory.Delivery, JobTemplate.Route, "post_office", 36, 8, 15);
            j.route = RouteStyle.Mail; j.vehicle = VehicleNeed.OnFoot; j.weekendsOff = true; j.tasksPerShift = 8;
            j.description = new LocText("Letters, pensions and bills for the old town and Șchei.", "Scrisori, pensii și facturi pentru centrul vechi și Șchei.");
            j.ranks = Ranks(("Postman", "Factor poștal", 0, 1f), ("Senior postman", "Factor poștal principal", 200, 1.2f), ("Office head", "Șef de oficiu", 600, 1.5f));
            l.Add(j);

            j = J("taxi", "Taxi driver", "Taximetrist", "Taxi Cerbul Galben", "Taxi Cerbul Galben", JobCategory.Transport, JobTemplate.Route, "taxi_corona", 4, 0, 0);
            j.payPerKm = 3.5f;
            j.route = RouteStyle.Passengers; j.vehicle = VehicleNeed.Taxi; j.requires = new[] { Qualifications.LicenseB }; j.tips = true; j.tasksPerShift = 5;
            j.description = new LocText("3.5 lei per kilometre. Passengers from the station, the airport and Poiana.", "3,5 lei pe kilometru. Clienți de la gară, de la aeroport și din Poiana.");
            j.ranks = Ranks(("Driver", "Șofer", 0, 1f), ("Experienced driver", "Șofer cu experiență", 200, 1.15f), ("Own licence", "Licență proprie", 700, 1.5f));
            l.Add(j);

            j = J("bus", "Bus driver", "Șofer de autobuz", "Public Transport", "Transportul Public Brașov", JobCategory.Transport, JobTemplate.Route, "bus_depot", 68, 5, 23);
            j.route = RouteStyle.BusLine; j.vehicle = VehicleNeed.Bus; j.requires = new[] { Qualifications.LicenseCD }; j.tasksPerShift = 4;
            j.description = new LocText("Drive the city lines: 4, 5, 20 to Poiana and the airport express.", "Conduci liniile orașului: 4, 5, 20 spre Poiana și expresul de aeroport.");
            j.ranks = Ranks(("Driver", "Conducător auto", 0, 1f), ("Senior driver", "Conducător auto principal", 250, 1.2f), ("Dispatcher", "Dispecer", 800, 1.5f));
            l.Add(j);

            j = J("truck", "Truck driver", "Șofer de camion", "Bârsa Logistics", "Logistica Bârsei", JobCategory.Transport, JobTemplate.Route, "logistics", 115, 6, 20);
            j.route = RouteStyle.PickupDropoff; j.vehicle = VehicleNeed.Truck; j.requires = new[] { Qualifications.LicenseCD }; j.tasksPerShift = 3;
            j.description = new LocText("Haul containers between the railway yards, the airport and the industrial parks.", "Transporți containere între triaj, aeroport și parcurile industriale.");
            j.ranks = Ranks(("Driver", "Șofer", 0, 1f), ("Long-haul driver", "Șofer de cursă lungă", 250, 1.3f), ("Fleet manager", "Manager de flotă", 900, 1.7f));
            l.Add(j);

            // ---------------------------------------------------------------- City services
            j = J("garbage", "Waste collector", "Lucrător salubritate", "City Sanitation", "Salubritatea Brașov", JobCategory.Public, JobTemplate.Route, "salubritate", 44, 5, 13);
            j.route = RouteStyle.Bins; j.vehicle = VehicleNeed.GarbageTruck; j.tasksPerShift = 10;
            j.description = new LocText("Empty the containers behind the blocks before the bears do.", "Golești tomberoanele din spatele blocurilor înaintea urșilor.");
            j.ranks = Ranks(("Collector", "Lucrător", 0, 1f), ("Truck driver", "Șofer autogunoieră", 200, 1.25f), ("Team leader", "Șef de echipă", 600, 1.5f));
            l.Add(j);

            j = J("sweeper", "Street sweeper", "Măturător stradal", "City Sanitation", "Salubritatea Brașov", JobCategory.Public, JobTemplate.Route, "salubritate", 28, 5, 12);
            j.route = RouteStyle.Patrol; j.vehicle = VehicleNeed.OnFoot; j.tasksPerShift = 8;
            j.description = new LocText("Keep the old town spotless for the tourists. Autumn leaves are your nemesis.", "Ții centrul vechi curat pentru turiști. Frunzele de toamnă sunt dușmanul tău.");
            j.ranks = Ranks(("Sweeper", "Măturător", 0, 1f), ("Team leader", "Șef de echipă", 250, 1.3f));
            l.Add(j);

            j = J("parking", "Parking warden", "Agent de parcări", "Parking Company", "Compania de Parcări", JobCategory.Public, JobTemplate.Route, "parking_office", 32, 8, 18);
            j.route = RouteStyle.Patrol; j.vehicle = VehicleNeed.OnFoot; j.weekendsOff = true; j.tasksPerShift = 8;
            j.description = new LocText("Check parking tickets around the centre. Prepare to be loved by everyone.", "Verifici tichetele de parcare din centru. Pregătește-te să fii iubit de toată lumea.");
            j.ranks = Ranks(("Warden", "Agent", 0, 1f), ("Senior warden", "Agent principal", 250, 1.25f));
            l.Add(j);

            j = J("police", "Police officer", "Agent de poliție", "Municipal Police", "Poliția Municipiului Brașov", JobCategory.Public, JobTemplate.Route, "police_hq", 72, 0, 0);
            j.route = RouteStyle.Emergency; j.minigame = Minigame.Quiz; j.vehicle = VehicleNeed.Police; j.requires = new[] { Qualifications.PoliceAcademy, Qualifications.LicenseB }; j.needsCleanRecord = true; j.tasksPerShift = 4;
            j.description = new LocText("Patrol the city, answer calls, catch the bad guys (including other players online).", "Patrulezi orașul, răspunzi la apeluri, prinzi infractorii (inclusiv alți jucători online).");
            j.ranks = Ranks(("Agent", "Agent", 0, 1f), ("Chief agent", "Agent șef", 300, 1.25f), ("Inspector", "Inspector", 900, 1.6f), ("Commissioner", "Comisar", 2000, 2.1f));
            l.Add(j);

            j = J("firefighter", "Firefighter", "Pompier", "Fire Station", "Detașamentul de Pompieri", JobCategory.Public, JobTemplate.Route, "fire_station", 78, 0, 0);
            j.route = RouteStyle.Emergency; j.minigame = Minigame.Hold; j.vehicle = VehicleNeed.FireTruck; j.requires = new[] { Qualifications.CertFirstAid, Qualifications.LicenseB }; j.needsCleanRecord = true; j.tasksPerShift = 3;
            j.description = new LocText("Respond to fires, car crashes and cats stuck in the linden trees.", "Intervii la incendii, accidente și pisici blocate în tei.");
            j.ranks = Ranks(("Firefighter", "Pompier", 0, 1f), ("Crew leader", "Șef de echipaj", 300, 1.3f), ("Station chief", "Șef de detașament", 1000, 1.7f));
            l.Add(j);

            j = J("paramedic", "Paramedic", "Paramedic", "Ambulance Service", "Serviciul de Ambulanță", JobCategory.Health, JobTemplate.Route, "hospital", 74, 0, 0);
            j.route = RouteStyle.Emergency; j.minigame = Minigame.Sequence; j.vehicle = VehicleNeed.Ambulance; j.requires = new[] { Qualifications.DegreeMedical, Qualifications.LicenseB }; j.tasksPerShift = 3;
            j.description = new LocText("Reach patients fast and bring them to the County Hospital.", "Ajungi rapid la pacienți și îi aduci la Spitalul Județean.");
            j.ranks = Ranks(("Paramedic", "Paramedic", 0, 1f), ("Senior paramedic", "Paramedic principal", 300, 1.3f), ("Crew chief", "Șef de echipaj", 900, 1.6f));
            l.Add(j);

            j = J("nurse", "Nurse", "Asistent medical", "County Hospital", "Spitalul Județean", JobCategory.Health, JobTemplate.Shift, "hospital", 60, 7, 19);
            j.minigame = Minigame.Quiz; j.minigame2 = Minigame.Sequence; j.requires = new[] { Qualifications.DegreeMedical };
            j.description = new LocText("Rounds through the wards: medication, dressings and a kind word.", "Ture prin saloane: tratamente, pansamente și o vorbă bună.");
            j.ranks = Ranks(("Nurse", "Asistent", 0, 1f), ("Senior nurse", "Asistent principal", 300, 1.25f), ("Head nurse", "Asistent șef", 900, 1.6f));
            l.Add(j);

            j = J("salvamont", "Mountain rescuer", "Salvamontist", "Salvamont Brașov", "Salvamont Brașov", JobCategory.Outdoor, JobTemplate.Route, "salvamont", 85, 0, 0);
            j.route = RouteStyle.Survey; j.minigame = Minigame.Sequence; j.vehicle = VehicleNeed.OnFoot; j.requires = new[] { Qualifications.CertFirstAid }; j.tasksPerShift = 3;
            j.description = new LocText("Find lost hikers on Tâmpa and injured skiers on Postăvarul.", "Găsești drumeți rătăciți pe Tâmpa și schiori accidentați pe Postăvarul.");
            j.ranks = Ranks(("Volunteer", "Voluntar", 0, 0.8f), ("Rescuer", "Salvamontist", 200, 1f), ("Team leader", "Șef de echipă", 700, 1.4f));
            l.Add(j);

            j = J("forester", "Forest ranger", "Pădurar", "Brașov Forestry Office", "Ocolul Silvic Brașov", JobCategory.Outdoor, JobTemplate.Route, "forest_ranger", 52, 7, 17);
            j.route = RouteStyle.Survey; j.vehicle = VehicleNeed.OnFoot; j.tasksPerShift = 5;
            j.description = new LocText("Check the forest on Tâmpa, count the bears from a safe distance, stop illegal logging.", "Verifici pădurea de pe Tâmpa, numeri urșii de la distanță și oprești tăierile ilegale.");
            j.ranks = Ranks(("Ranger", "Pădurar", 0, 1f), ("Senior ranger", "Pădurar principal", 250, 1.25f), ("District head", "Șef de district", 800, 1.6f));
            l.Add(j);

            // ---------------------------------------------------------------- Trades & construction
            j = J("construction", "Construction worker", "Muncitor în construcții", "Ardelean Construction", "Constructorul Ardelean", JobCategory.Trades, JobTemplate.Shift, "construct_ardelean", 52, 7, 17);
            j.minigame = Minigame.Timing; j.minigame2 = Minigame.Hold; j.weekendsOff = true;
            j.description = new LocText("Build the new blocks that keep popping up in every corner of the city.", "Construiești blocurile noi care răsar în fiecare colț al orașului.");
            j.ranks = Ranks(("Unskilled worker", "Necalificat", 0, 0.9f), ("Bricklayer", "Zidar", 150, 1.15f), ("Foreman", "Maistru", 600, 1.6f), ("Site manager", "Șef de șantier", 1500, 2.2f));
            l.Add(j);

            j = J("crane", "Crane operator", "Macaragiu", "Ardelean Construction", "Constructorul Ardelean", JobCategory.Trades, JobTemplate.Station, "construct_ardelean", 82, 7, 17);
            j.minigame = Minigame.Hold; j.requires = new[] { Qualifications.CertCrane }; j.weekendsOff = true;
            j.description = new LocText("Lift panels to the 10th floor of the newest residence with a 'view of Tâmpa'.", "Ridici panouri la etajul 10 al celui mai nou ansamblu „cu vedere spre Tâmpa”.");
            j.ranks = Ranks(("Operator", "Macaragiu", 0, 1f), ("Senior operator", "Macaragiu principal", 300, 1.3f));
            l.Add(j);

            j = J("electrician", "Electrician", "Electrician", "Electro Bârsa", "Electro Bârsa", JobCategory.Trades, JobTemplate.Route, "electro_barsa", 70, 8, 18);
            j.route = RouteStyle.PickupDropoff; j.minigame = Minigame.Wiring; j.vehicle = VehicleNeed.AnyVehicle; j.requires = new[] { Qualifications.CertElectric }; j.tasksPerShift = 4;
            j.description = new LocText("Fix the wiring in flats that haven't been touched since 1978.", "Repari instalații electrice neatinse din 1978.");
            j.ranks = Ranks(("Electrician", "Electrician", 0, 1f), ("Master electrician", "Electrician principal", 300, 1.3f), ("Own company", "Firmă proprie", 900, 1.8f));
            l.Add(j);

            j = J("plumber", "Plumber", "Instalator", "Instal Rapid", "Instal Rapid", JobCategory.Trades, JobTemplate.Route, "instal_rapid", 68, 8, 18);
            j.route = RouteStyle.PickupDropoff; j.minigame = Minigame.Repair; j.vehicle = VehicleNeed.AnyVehicle; j.tasksPerShift = 4;
            j.description = new LocText("Leaks, radiators and the eternal question: 'whose pipe is it, ours or the neighbour's?'", "Scurgeri, calorifere și eterna întrebare: „a cui e țeava, a noastră sau a vecinului?”");
            j.ranks = Ranks(("Apprentice", "Ucenic", 0, 0.85f), ("Plumber", "Instalator", 150, 1f), ("Master plumber", "Instalator autorizat", 500, 1.4f));
            l.Add(j);

            j = J("painter", "Painter & decorator", "Zugrav", "Instal Rapid", "Instal Rapid", JobCategory.Trades, JobTemplate.Route, "instal_rapid", 48, 8, 18);
            j.route = RouteStyle.PickupDropoff; j.minigame = Minigame.Hold; j.vehicle = VehicleNeed.AnyVehicle; j.tasksPerShift = 4;
            j.description = new LocText("Freshen up flats before they're rented to students.", "Zugrăvești apartamente înainte să fie închiriate studenților.");
            j.ranks = Ranks(("Painter", "Zugrav", 0, 1f), ("Decorator", "Decorator", 200, 1.25f));
            l.Add(j);

            j = J("mechanic", "Car mechanic", "Mecanic auto", "Bartolomeu Car Service", "Service Auto Bartolomeu", JobCategory.Trades, JobTemplate.Station, "service_auto", 62, 8, 18);
            j.minigame = Minigame.Repair; j.minigame2 = Minigame.Sequence; j.weekendsOff = true;
            j.description = new LocText("Diagnose, repair, and explain why the 2009 Logan still needs a new clutch.", "Diagnostichezi, repari și explici de ce Loganul din 2009 tot are nevoie de ambreiaj nou.");
            j.ranks = Ranks(("Apprentice", "Ucenic", 0, 0.85f), ("Mechanic", "Mecanic", 150, 1f), ("Master mechanic", "Mecanic șef", 500, 1.4f), ("Workshop owner", "Patron de service", 1300, 2f));
            l.Add(j);

            // ---------------------------------------------------------------- Industry
            j = J("factory", "Factory worker", "Muncitor la fabrică", "Bearing Factory", "Fabrica de Rulmenți", JobCategory.Industry, JobTemplate.Station, "bearing_factory", 48, 6, 14);
            j.minigame = Minigame.Timing; j.minigame2 = Minigame.Sorting; j.weekendsOff = true;
            j.description = new LocText("Machine bearings on a CNC line in one of Brașov's historic factories.", "Prelucrezi rulmenți pe o linie CNC într-una dintre fabricile istorice ale Brașovului.");
            j.ranks = Ranks(("Operator", "Operator", 0, 1f), ("CNC operator", "Operator CNC", 150, 1.2f), ("Team leader", "Șef de echipă", 500, 1.45f), ("Production engineer", "Inginer de producție", 1300, 1.9f));
            l.Add(j);

            j = J("aero", "Aircraft technician", "Tehnician aeronautic", "Aero Ghimbav Hangar", "Hangarul Aero Ghimbav", JobCategory.Industry, JobTemplate.Station, "aero_hangar", 108, 7, 16);
            j.minigame = Minigame.Repair; j.minigame2 = Minigame.Sequence; j.requires = new[] { Qualifications.DegreeIT }; j.weekendsOff = true;
            j.description = new LocText("Maintain helicopters and aircraft in the hangars next to the airport.", "Întreții elicoptere și avioane în hangarele de lângă aeroport.");
            j.ranks = Ranks(("Technician", "Tehnician", 0, 1f), ("Licensed technician", "Tehnician licențiat", 300, 1.3f), ("Chief engineer", "Inginer șef", 1000, 1.8f));
            l.Add(j);

            // ---------------------------------------------------------------- Office
            j = J("it", "Software developer", "Programator", "Carpathian Code SRL", "Carpathian Code SRL", JobCategory.Office, JobTemplate.Station, "carpathian_code", 120, 9, 18);
            j.minigame = Minigame.Typing; j.minigame2 = Minigame.Quiz; j.requires = new[] { Qualifications.DegreeIT }; j.weekendsOff = true;
            j.description = new LocText("Write code for clients in Germany from an office in Tractorul. Standups at 10.", "Scrii cod pentru clienți din Germania dintr-un birou din Tractorul. Standup la 10.");
            j.ranks = Ranks(("Junior developer", "Programator junior", 0, 1f), ("Developer", "Programator", 200, 1.35f), ("Senior developer", "Programator senior", 700, 1.8f), ("Tech lead", "Tech lead", 1600, 2.4f));
            l.Add(j);

            j = J("call_center", "Customer support agent", "Operator call center", "Bârsa Support", "Bârsa Support", JobCategory.Office, JobTemplate.Station, "barsa_support", 40, 8, 20);
            j.minigame = Minigame.Quiz; j.minigame2 = Minigame.Typing;
            j.description = new LocText("Answer customers in English, German and French for a multinational.", "Răspunzi clienților în engleză, germană și franceză pentru o multinațională.");
            j.ranks = Ranks(("Agent", "Agent", 0, 1f), ("Senior agent", "Agent senior", 200, 1.2f), ("Team leader", "Team leader", 600, 1.55f));
            l.Add(j);

            j = J("journalist", "Journalist", "Jurnalist", "Ecoul Bârsei (newspaper)", "Ziarul Ecoul Bârsei", JobCategory.Creative, JobTemplate.Route, "newsroom", 58, 9, 19);
            j.route = RouteStyle.PickupDropoff; j.minigame = Minigame.Typing; j.vehicle = VehicleNeed.AnyVehicle; j.tasksPerShift = 3;
            j.description = new LocText("Chase stories around the city and write the headline yourself. Your articles appear in the News app.", "Urmărești subiecte prin oraș și scrii chiar tu titlul. Articolele tale apar în aplicația de Știri.");
            j.ranks = Ranks(("Intern", "Stagiar", 0, 0.8f), ("Reporter", "Reporter", 150, 1f), ("Editor", "Editor", 500, 1.4f), ("Editor-in-chief", "Redactor-șef", 1300, 1.9f));
            l.Add(j);

            j = J("real_estate", "Real estate agent", "Agent imobiliar", "Bârsa Real Estate", "Imobiliare Bârsa", JobCategory.Office, JobTemplate.Route, "imobiliare_barsa", 45, 9, 19);
            j.route = RouteStyle.Showing; j.minigame = Minigame.Quiz; j.vehicle = VehicleNeed.AnyVehicle; j.tasksPerShift = 3;
            j.description = new LocText("Show clients the brand new flats on the vacant lots of the city. Commission on every sale.", "Le arăți clienților apartamentele noi de pe terenurile virane ale orașului. Comision la fiecare vânzare.");
            j.ranks = Ranks(("Agent", "Agent", 0, 1f), ("Senior agent", "Agent senior", 200, 1.35f), ("Agency owner", "Patron de agenție", 800, 2f));
            l.Add(j);

            j = J("hotel", "Hotel receptionist", "Recepționer", "Hotel Carpați", "Hotel Carpați", JobCategory.Tourism, JobTemplate.Station, "hotel_carpati", 46, 7, 23);
            j.minigame = Minigame.Quiz; j.minigame2 = Minigame.Typing;
            j.description = new LocText("Check in tourists and answer 'where is Dracula's castle?' 50 times a day (Bran, 30 km away).", "Cazezi turiști și răspunzi de 50 de ori pe zi la „unde e castelul lui Dracula?” (la Bran, 30 km).");
            j.ranks = Ranks(("Receptionist", "Recepționer", 0, 1f), ("Front office supervisor", "Șef de recepție", 250, 1.3f), ("Hotel manager", "Manager de hotel", 900, 1.9f));
            l.Add(j);

            j = J("security", "Security guard", "Agent de pază", "Străjerii Bârsei Security", "Paza Străjerii Bârsei", JobCategory.Public, JobTemplate.Shift, "paza_corona", 38, 20, 6);
            j.minigame = Minigame.Timing;
            j.description = new LocText("Night patrol around Coresi Mall. Mostly quiet. Mostly.", "Patrulare de noapte în jurul Mall-ului Coresi. De obicei liniște. De obicei.");
            j.ranks = Ranks(("Guard", "Agent", 0, 1f), ("Shift leader", "Șef de tură", 200, 1.25f), ("Security manager", "Manager de securitate", 700, 1.6f));
            l.Add(j);

            // ---------------------------------------------------------------- Tourism & education
            j = J("guide", "Tour guide", "Ghid turistic", "Kronstadt Tours", "Tururi Kronstadt", JobCategory.Tourism, JobTemplate.Route, "tours_kronstadt", 65, 9, 19);
            j.route = RouteStyle.Tour; j.minigame = Minigame.Quiz; j.vehicle = VehicleNeed.OnFoot; j.tips = true; j.tasksPerShift = 4; j.requires = new[] { Qualifications.CertGuide };
            j.description = new LocText("Walk tourists through the old town: the Black Church, Rope Street, Catherine's Gate.", "Plimbi turiști prin centrul vechi: Biserica Neagră, Strada Sforii, Poarta Ecaterinei.");
            j.ranks = Ranks(("Guide", "Ghid", 0, 1f), ("Senior guide", "Ghid principal", 200, 1.3f), ("Tour company owner", "Patron de agenție", 800, 1.9f));
            l.Add(j);

            j = J("cablecar", "Cable car operator", "Operator telecabină", "Tâmpa Cable Car", "Telecabina Tâmpa", JobCategory.Tourism, JobTemplate.Station, "cablecar_base", 46, 9, 18);
            j.minigame = Minigame.Timing; j.minigame2 = Minigame.Hold;
            j.description = new LocText("Run the Tâmpa cable car: stop the cabin softly at the platform every time.", "Operezi telecabina de pe Tâmpa: oprești cabina lin la peron de fiecare dată.");
            j.ranks = Ranks(("Operator", "Operator", 0, 1f), ("Senior operator", "Operator principal", 250, 1.25f));
            l.Add(j);

            j = J("ski_instructor", "Ski instructor", "Instructor de schi", "Poiana Ski School", "Școala de Schi Poiana", JobCategory.Outdoor, JobTemplate.Route, "ski_school", 92, 9, 16);
            j.route = RouteStyle.Survey; j.minigame = Minigame.Quiz; j.vehicle = VehicleNeed.OnFoot; j.requires = new[] { Qualifications.CertSki }; j.months = new[] { 12, 1, 2, 3 }; j.tips = true; j.tasksPerShift = 4;
            j.description = new LocText("Winter only: teach beginners on the Bradul slope in Poiana Brașov.", "Doar iarna: îi înveți pe începători pe pârtia Bradul din Poiana Brașov.");
            j.ranks = Ranks(("Instructor", "Instructor", 0, 1f), ("Senior instructor", "Instructor principal", 250, 1.3f), ("Ski school director", "Director școală de schi", 900, 1.8f));
            l.Add(j);

            j = J("teacher", "Teacher", "Profesor", "National College", "Colegiul Național", JobCategory.Education, JobTemplate.Station, "school_saguna", 64, 8, 14);
            j.minigame = Minigame.Quiz; j.requires = new[] { Qualifications.DegreeTeaching }; j.needsCleanRecord = true; j.weekendsOff = true; j.months = new[] { 1, 2, 3, 4, 5, 6, 9, 10, 11, 12 };
            j.description = new LocText("Teach history and geography: the Saxons, the Junii, the first Romanian books.", "Predai istorie și geografie: sașii, Junii, primele cărți românești.");
            j.ranks = Ranks(("Substitute teacher", "Profesor suplinitor", 0, 0.9f), ("Teacher", "Profesor titular", 300, 1.15f), ("Head of department", "Șef de catedră", 800, 1.35f), ("Principal", "Director", 1800, 1.8f));
            l.Add(j);

            j = J("gym", "Fitness trainer", "Antrenor de fitness", "Forța Gym", "Sala Forța", JobCategory.Outdoor, JobTemplate.Station, "gym_forta", 50, 7, 22);
            j.minigame = Minigame.Rhythm; j.minigame2 = Minigame.Timing;
            j.description = new LocText("Personal training sessions; summer is coming, everyone panics in May.", "Antrenamente personale; vine vara, toată lumea intră în panică în mai.");
            j.ranks = Ranks(("Trainer", "Antrenor", 0, 1f), ("Personal trainer", "Antrenor personal", 250, 1.4f), ("Gym owner", "Patron de sală", 1000, 2f));
            l.Add(j);

            j = J("photographer", "Photographer", "Fotograf", "Freelance", "Liber profesionist", JobCategory.Creative, JobTemplate.Route, "tours_kronstadt", 44, 0, 0);
            j.route = RouteStyle.Tour; j.minigame = Minigame.Timing; j.vehicle = VehicleNeed.OnFoot; j.tips = true; j.tasksPerShift = 4; j.gig = true;
            j.description = new LocText("Wedding shoots at the Black Church, tourist portraits under the Tâmpa letters.", "Ședințe foto de nuntă la Biserica Neagră, portrete de turiști sub literele de pe Tâmpa.");
            j.ranks = Ranks(("Photographer", "Fotograf", 0, 1f), ("Pro photographer", "Fotograf profesionist", 300, 1.5f));
            l.Add(j);

            j = J("streamer", "Content creator", "Creator de conținut", "Your own channel", "Canalul tău", JobCategory.Creative, JobTemplate.Station, null, 30, 0, 0);
            j.minigame = Minigame.Quiz; j.minigame2 = Minigame.Rhythm; j.gig = true;
            j.description = new LocText("Stream from home: 'Living behind the grey blocks, day 47'. Income depends on your mood.", "Faci live de acasă: „Viața după blocurile gri, ziua 47”. Venitul depinde de cheful tău.");
            j.ranks = Ranks(("Small creator", "Creator mic", 0, 1f), ("Local influencer", "Influencer local", 300, 1.8f), ("Famous", "Celebru", 1200, 3.5f));
            l.Add(j);

            // ---------------------------------------------------------------- Optional dark side (only with mature content on)
            j = J("dark_runner", "Runner for the Garages crew", "Curier pentru Băieții de la Garaje", "The Garages crew", "Băieții de la Garaje", JobCategory.Delivery, JobTemplate.Route, "gang_garages", 160, 20, 4);
            j.route = RouteStyle.PickupDropoff; j.vehicle = VehicleNeed.AnyVehicle; j.darkOnly = true; j.tasksPerShift = 3;
            j.description = new LocText("Move 'merchandise' across the city at night. Don't look in the bag. Don't get stopped.", "Muți „marfă” prin oraș noaptea. Nu te uita în geantă. Nu te lăsa oprit.");
            j.ranks = Ranks(("Runner", "Curier", 0, 1f), ("Trusted runner", "Om de încredere", 200, 1.4f), ("Lieutenant", "Locotenent", 700, 2f));
            l.Add(j);

            return l;
        }
    }
}
