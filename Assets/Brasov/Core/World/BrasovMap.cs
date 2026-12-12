using System.Collections.Generic;

namespace Brasov.World
{
    /// <summary>
    /// Hand-authored, compressed (~0.65 scale) map of Brașov.
    /// Coordinates are metres; origin = Piața Sfatului; +x east, +y north.
    /// Real district, street and landmark names; businesses and people are fictional.
    /// </summary>
    public static class BrasovMap
    {
        public const float MinX = -3072f, MaxX = 4096f, MinY = -4096f, MaxY = 3072f;
        public const float Size = 7168f;
        /// <summary>Altitude above sea level of world y = 0.</summary>
        public const float BaseAltitude = 580f;

        /// <summary>Old town grid: u runs along Tâmpa (heading 60°), v away from it (heading -30°).</summary>
        public static V2 OT(float u, float v) => new V2(0.8660254f * u - 0.5f * v, 0.5f * u + 0.8660254f * v);

        public const float OldTownGridHeading = 60f;

        static List<RoadDef> _roads;
        static List<DistrictDef> _districts;
        static List<LandmarkDef> _landmarks;
        static List<HillDef> _hills;
        static List<BusStopDef> _stops;
        static List<BusLineDef> _lines;
        static List<PoiDef> _pois;
        static readonly object _lock = new object();

        public static List<RoadDef> Roads { get { Ensure(); return _roads; } }
        public static List<DistrictDef> Districts { get { Ensure(); return _districts; } }
        public static List<LandmarkDef> Landmarks { get { Ensure(); return _landmarks; } }
        public static List<HillDef> Hills { get { Ensure(); return _hills; } }
        public static List<BusStopDef> BusStops { get { Ensure(); return _stops; } }
        public static List<BusLineDef> BusLines { get { Ensure(); return _lines; } }
        /// <summary>Authored points of interest (key workplaces, shops, services). The generator adds many more.</summary>
        public static List<PoiDef> AuthoredPois { get { Ensure(); return _pois; } }

        // Piața Sfatului (Council Square) in old-town grid coordinates.
        public const float SquareU0 = -78, SquareU1 = 78, SquareV0 = -46, SquareV1 = 50;

        public static List<V2> CouncilSquarePolygon() => new List<V2>
        {
            OT(SquareU0, SquareV0), OT(SquareU1, SquareV0), OT(SquareU1, SquareV1), OT(SquareU0, SquareV1)
        };

        static void Ensure()
        {
            if (_roads != null) return;
            lock (_lock)
            {
                if (_roads != null) return;
                var roads = BuildRoads();
                _districts = BuildDistricts();
                _landmarks = BuildLandmarks();
                _hills = BuildHills();
                _stops = BuildStops();
                _lines = BuildLines();
                _pois = BuildPois();
                _roads = roads;
            }
        }

        static V2 P(float x, float y) => new V2(x, y);

        static List<RoadDef> BuildRoads()
        {
            var r = new List<RoadDef>
            {
                // ---------------- Old town (Centrul Istoric) ----------------
                new RoadDef("bd_eroilor", "Bulevardul Eroilor", RoadClass.Boulevard, OT(-520, 392), OT(-200, 392), OT(150, 392), OT(520, 392)),
                new RoadDef("str_republicii", "Strada Republicii", RoadClass.Pedestrian, OT(20, 52), OT(20, 200), OT(20, 386)),
                new RoadDef("str_muresenilor", "Strada Mureșenilor", RoadClass.OldTownStreet, OT(-112, 40), OT(-112, 200), OT(-112, 386)),
                new RoadDef("str_weiss", "Strada Michael Weiss", RoadClass.OldTownStreet, OT(150, 52), OT(150, 200), OT(150, 386)),
                new RoadDef("str_hirscher", "Strada Apollonia Hirscher", RoadClass.OldTownStreet, OT(-250, 62), OT(0, 62), OT(310, 62)),
                new RoadDef("str_balcescu", "Strada Nicolae Bălcescu", RoadClass.OldTownStreet, OT(-330, 250), OT(0, 250), OT(430, 250)),
                new RoadDef("str_castelului", "Strada Castelului", RoadClass.Street, OT(-400, -100), OT(-300, -172), OT(250, -172), OT(560, -150)),
                new RoadDef("str_postavarului", "Strada Postăvarului", RoadClass.OldTownStreet, OT(-78, -82), OT(150, -82), OT(330, -82)),
                new RoadDef("str_cerbului", "Strada Cerbului", RoadClass.OldTownStreet, OT(-330, -126), OT(-100, -126), OT(60, -126)),
                new RoadDef("str_sforii", "Strada Sforii", RoadClass.Narrow, OT(-205, -49), OT(-200, -86), OT(-195, -121)),
                new RoadDef("str_poarta_schei", "Strada Poarta Șchei", RoadClass.OldTownStreet, OT(-80, -32), OT(-250, -50), OT(-400, -100)),
                new RoadDef("aleea_brediceanu", "Aleea Tiberiu Brediceanu", RoadClass.Pedestrian, OT(-320, -238), OT(150, -252), OT(545, -232)),
                new RoadDef("str_dupa_ziduri", "Strada După Ziduri", RoadClass.Pedestrian, OT(-350, -88), OT(-352, 120), OT(-335, 335)),

                // ---------------- Centre, north and east ----------------
                new RoadDef("bd_15nov", "Bulevardul 15 Noiembrie", RoadClass.Boulevard, OT(520, 392), P(600, 820), P(1000, 1050), P(1350, 1250)),
                new RoadDef("bd_victoriei", "Bulevardul Victoriei", RoadClass.Boulevard, P(1350, 1250), P(1300, 1700), P(1220, 2150), P(1150, 2560)),
                new RoadDef("calea_bucuresti", "Calea București", RoadClass.Boulevard, P(1350, 1250), P(1750, 900), P(2300, 480), P(3000, 160), P(3600, 0), P(4090, -120)),
                new RoadDef("str_carpatilor", "Strada Carpaților", RoadClass.Street, P(1750, 900), P(1620, 450), P(1560, 0), P(1580, -400), P(1620, -800), P(1650, -1150)),
                new RoadDef("str_iuliu_maniu", "Strada Iuliu Maniu", RoadClass.Street, OT(560, -150), P(850, 250), P(1200, 200), P(1560, 0)),
                new RoadDef("bd_saturn", "Bulevardul Saturn", RoadClass.Boulevard, P(2300, 480), P(2450, 1000), P(2600, 1500), P(2700, 1800)),
                new RoadDef("bd_vlahuta", "Bulevardul Alexandru Vlahuță", RoadClass.Street, P(1300, 1700), P(1900, 1600), P(2600, 1500), P(3400, 1350)),
                new RoadDef("str_harmanului", "Strada Hărmanului", RoadClass.Street, P(2600, 1500), P(3200, 1800), P(3700, 2100), P(4090, 2350)),
                new RoadDef("str_zizinului", "Strada Zizinului", RoadClass.Street, P(3000, 160), P(3150, -250), P(3300, -720), P(3450, -1000)),
                new RoadDef("str_13dec", "Strada 13 Decembrie", RoadClass.Street, P(600, 820), P(650, 1300), P(500, 1800), P(400, 2380)),
                new RoadDef("bd_garii", "Bulevardul Gării", RoadClass.Boulevard, P(-1250, 1950), P(-700, 2020), P(-200, 2150), P(400, 2380), P(900, 2540), P(1150, 2560)),
                new RoadDef("str_turnului", "Strada Turnului", RoadClass.Street, P(-1450, 1700), P(-900, 1700), P(-350, 1650), P(250, 1500), P(650, 1300)),
                new RoadDef("calea_feldioarei", "Calea Feldioarei", RoadClass.Street, P(-200, 2150), P(-300, 2600), P(-350, 3068)),

                // ---------------- West: Bartolomeu, Tractorul, airport ----------------
                new RoadDef("str_lunga", "Strada Lungă", RoadClass.Street, OT(-520, 392), P(-850, 300), P(-1150, 560), P(-1450, 760), P(-1700, 880)),
                new RoadDef("calea_fagarasului", "Calea Făgărașului", RoadClass.Boulevard, P(-1700, 880), P(-2200, 950), P(-2700, 1000), P(-3068, 1020)),
                new RoadDef("bd_grivitei", "Bulevardul Grivitei", RoadClass.Boulevard, P(-1700, 880), P(-1620, 1300), P(-1450, 1700), P(-1250, 1950), P(-1150, 2400), P(-1100, 2900)),
                new RoadDef("str_lanii", "Strada Lânii", RoadClass.Street, P(-1620, 1300), P(-2000, 1450), P(-2280, 1620)),
                new RoadDef("drum_aeroport", "Drumul Aeroportului", RoadClass.Street, P(-2200, 950), P(-2330, 1400), P(-2470, 1760)),
                new RoadDef("pista", "Pista Aeroportului", RoadClass.Runway, P(-2930, 1700), P(-2480, 2880)),

                // ---------------- South-west: Șchei and the road to Poiana ----------------
                new RoadDef("str_prundului", "Strada Prundului", RoadClass.Street, OT(-400, -100), P(-430, -450), P(-560, -590)),
                new RoadDef("str_pe_tocile", "Strada Pe Tocile", RoadClass.Street, OT(-520, 392), P(-700, -150), P(-720, -400), P(-600, -600)),
                new RoadDef("str_bisericii_romane", "Strada Bisericii Române", RoadClass.OldTownStreet, P(-560, -590), P(-450, -700), P(-300, -770)),
                new RoadDef("drumul_poienii", "Drumul Poienii", RoadClass.MountainRoad,
                    P(-600, -600), P(-760, -800), P(-950, -1000), P(-1080, -1150), P(-1250, -1300), P(-1050, -1450),
                    P(-1350, -1600), P(-1100, -1780), P(-1400, -1950), P(-1150, -2120), P(-1450, -2300), P(-1300, -2500),
                    P(-1550, -2700), P(-1700, -2900), P(-1750, -3100)),
                new RoadDef("aleea_poienii", "Aleea Poienii", RoadClass.Street, P(-1750, -3100), P(-1950, -3250), P(-1850, -3520), P(-1520, -3480), P(-1450, -3200), P(-1600, -3020), P(-1750, -3100)),

                // ---------------- Trails ----------------
                new RoadDef("poteca_tampa", "Poteca Tâmpei", RoadClass.Trail,
                    OT(-100, -262), P(120, -330), P(60, -385), P(205, -420), P(150, -470), P(320, -472), P(430, -445), P(541, -438)),
                new RoadDef("cale_ferata", "Calea Ferată", RoadClass.Rail,
                    P(-3068, 2765), P(-1100, 2735), P(500, 2705), P(1150, 2700), P(2500, 2690), P(4090, 2650)),
                new RoadDef("poteca_postavaru", "Poteca spre Postăvarul", RoadClass.Trail,
                    P(-1600, -3480), P(-1450, -3650), P(-1300, -3800), P(-1150, -3950)),
            };
            return r;
        }

        static List<DistrictDef> BuildDistricts()
        {
            var d = new List<DistrictDef>
            {
                new DistrictDef("centrul_istoric", "Centrul Istoric", DistrictStyle.OldTown, 0.95f, OldTownGridHeading,
                    OT(-430, -255), OT(530, -255), OT(530, 385), OT(-430, 385)),
                new DistrictDef("schei", "Șchei", DistrictStyle.Schei, 0.7f, 30f,
                    OT(-430, -255), OT(-150, -300), P(-200, -700), P(-650, -1050), P(-1000, -1180), P(-1150, -1050), P(-850, -700), P(-760, -300), P(-560, -60)),
                new DistrictDef("centrul_nou", "Centrul Nou", DistrictStyle.NewCenter, 0.75f, 35f,
                    OT(-330, 402), OT(540, 402), P(980, 180), P(1500, 320), P(1700, 900), P(1700, 1550), P(1000, 1650), P(500, 1250), P(0, 960), P(-330, 960)),
                new DistrictDef("dealul_cetatii", "Dealul Cetății", DistrictStyle.Park, 0f, 0f,
                    P(-880, 520), P(-640, 440), P(-420, 560), P(-400, 860), P(-640, 960), P(-900, 860)),
                new DistrictDef("racadau", "Răcădău", DistrictStyle.Blocks, 0.85f, 15f,
                    P(1180, -470), P(1720, -380), P(2050, -620), P(2000, -1150), P(1700, -1300), P(1300, -1050)),
                new DistrictDef("florilor", "Florilor - Calea București", DistrictStyle.Blocks, 0.8f, 40f,
                    P(1000, 190), P(1500, 320), P(1760, 960), P(2350, 760), P(2600, 320), P(2150, -260), P(1720, -380), P(1180, -180)),
                new DistrictDef("astra", "Astra", DistrictStyle.Blocks, 0.85f, 15f,
                    P(1760, 960), P(2350, 760), P(3500, 900), P(3550, 1300), P(2700, 1700), P(1800, 1580)),
                new DistrictDef("noua", "Noua - Dârste", DistrictStyle.Blocks, 0.6f, 25f,
                    P(2600, 320), P(3850, 120), P(3900, -700), P(3350, -1000), P(2650, -820), P(2400, -300)),
                new DistrictDef("tractorul", "Tractorul - Coresi", DistrictStyle.ModernResidential, 0.85f, 10f,
                    P(-1700, 1420), P(-330, 1320), P(-300, 2580), P(-700, 2620), P(-1700, 2520)),
                new DistrictDef("gara", "Gemenii - Gară", DistrictStyle.Blocks, 0.8f, 20f,
                    P(0, 980), P(500, 1270), P(1000, 1670), P(1700, 1580), P(2300, 1800), P(2300, 2620), P(-240, 2620), P(-260, 1330)),
                new DistrictDef("bartolomeu", "Bartolomeu", DistrictStyle.Suburban, 0.6f, 15f,
                    P(-2800, 160), P(-1300, -60), P(-900, 380), P(-920, 1360), P(-1700, 1410), P(-2800, 1300)),
                new DistrictDef("zona_industriala", "Zona Industrială Vest", DistrictStyle.Industrial, 0.7f, 22f,
                    P(-2290, 1420), P(-1720, 1420), P(-1720, 2500), P(-2290, 2500)),
                new DistrictDef("triaj", "Triaj", DistrictStyle.Industrial, 0.65f, 0f,
                    P(2320, 1820), P(3900, 1750), P(3900, 2650), P(2320, 2650)),
                new DistrictDef("aeroport", "Aeroportul Brașov-Ghimbav", DistrictStyle.Airport, 0.2f, 22f,
                    P(-3060, 1480), P(-2320, 1480), P(-2320, 3000), P(-3060, 3000)),
                new DistrictDef("stupini", "Stupini", DistrictStyle.Suburban, 0.45f, 0f,
                    P(-200, 2800), P(2300, 2800), P(2300, 3060), P(-200, 3060)),
                new DistrictDef("poiana", "Poiana Brașov", DistrictStyle.Resort, 0.5f, 30f,
                    P(-2350, -2820), P(-1150, -2700), P(-1050, -3480), P(-1800, -3820), P(-2420, -3520)),
            };
            d[0].description = new LocText("Medieval Kronstadt: colourful Saxon houses, the Black Church and Piața Sfatului.", "Kronstadtul medieval: case săsești colorate, Biserica Neagră și Piața Sfatului.");
            d[1].description = new LocText("The historic Romanian quarter, climbing the valley under Tâmpa.", "Cartierul istoric românesc, urcând valea de sub Tâmpa.");
            d[2].description = new LocText("Boulevards, offices, the theatre and the communist-era civic centre.", "Bulevarde, birouri, teatrul și centrul civic din epoca comunistă.");
            d[3].description = new LocText("A wooded hill crowned by the old citadel.", "Un deal împădurit, încoronat de vechea cetățuie.");
            d[4].description = new LocText("Grey panel blocks in a valley; bears sometimes visit the bins.", "Blocuri gri într-o vale; urșii mai trec pe la tomberoane.");
            d[5].description = new LocText("Dense housing estates along Calea București.", "Cartiere dense de blocuri de-a lungul Căii București.");
            d[6].description = new LocText("Working-class estate named after the old Astra factory.", "Cartier muncitoresc numit după fosta fabrică Astra.");
            d[7].description = new LocText("Blocks, houses, the lake and the zoo at the edge of the forest.", "Blocuri, case, lacul și grădina zoologică la marginea pădurii.");
            d[8].description = new LocText("Former tractor factory turned into the city's biggest new-build boom.", "Fosta fabrică de tractoare, transformată în cel mai mare boom imobiliar din oraș.");
            d[9].description = new LocText("Estates between the centre and the railway station.", "Cartiere între centru și gară.");
            d[10].description = new LocText("Old church, family houses and industrial yards to the west.", "Biserică veche, case și curți industriale spre vest.");
            d[11].description = new LocText("Factories, warehouses and logistics.", "Fabrici, depozite și logistică.");
            d[12].description = new LocText("Railway yards and warehouses.", "Triaj feroviar și depozite.");
            d[13].description = new LocText("Brașov-Ghimbav International Airport.", "Aeroportul Internațional Brașov-Ghimbav.");
            d[14].description = new LocText("Quiet houses north of the railway.", "Case liniștite la nord de calea ferată.");
            d[15].description = new LocText("Mountain resort with ski slopes, chalets and hotels.", "Stațiune montană cu pârtii, cabane și hoteluri.");
            return d;
        }

        static List<LandmarkDef> BuildLandmarks()
        {
            return new List<LandmarkDef>
            {
                new LandmarkDef("black_church", new LocText("The Black Church", "Biserica Neagră"), LandmarkType.BlackChurch, OT(-112, -60), 60, 75,
                    new LocText("The largest Gothic church between Vienna and Istanbul. Its walls were blackened by the Great Fire of 1689, which gave it its name.",
                                "Cea mai mare biserică gotică dintre Viena și Istanbul. Zidurile i-au fost înnegrite de Marele Incendiu din 1689, de unde îi vine numele."), true),
                new LandmarkDef("council_house", new LocText("The Council House", "Casa Sfatului"), LandmarkType.CouncilHouse, OT(0, 0), 60, 30,
                    new LocText("The old town hall in the middle of the square. From its Trumpeters' Tower guards watched over the city.",
                                "Vechea primărie din mijlocul pieței. Din Turnul Trompeților străjerii vegheau orașul."), true),
                new LandmarkDef("council_square", new LocText("Council Square", "Piața Sfatului"), LandmarkType.CouncilSquare, OT(0, 0), 60, 0,
                    new LocText("The heart of medieval Kronstadt, once the market square where merchants from all over Europe met.",
                                "Inima Kronstadtului medieval, fosta piață unde se întâlneau negustori din toată Europa."), true),
                new LandmarkDef("white_tower", new LocText("The White Tower", "Turnul Alb"), LandmarkType.WhiteTower, P(-505, -95), 0, 25,
                    new LocText("A 15th century tower on the hill above the walls, linked to the citadel by a bridge.",
                                "Turn din secolul al XV-lea, pe dealul de deasupra zidurilor, legat de cetate printr-un pod."), true),
                new LandmarkDef("black_tower", new LocText("The Black Tower", "Turnul Negru"), LandmarkType.BlackTower, P(-372, -140), 0, 18,
                    new LocText("It was never really black: its name comes from a lightning strike that burned its roof in 1559.",
                                "Nu a fost niciodată negru: numele vine de la un trăsnet care i-a ars acoperișul în 1559."), true),
                new LandmarkDef("catherines_gate", new LocText("Catherine's Gate", "Poarta Ecaterinei"), LandmarkType.CatherinesGate, OT(-372, -66), -30, 16,
                    new LocText("The only original medieval gate of the city, built in 1559. Its four little turrets showed that Brașov could judge and punish on its own.",
                                "Singura poartă medievală originală a orașului, ridicată în 1559. Cele patru turnulețe arătau că Brașovul avea dreptul de a judeca singur."), true),
                new LandmarkDef("schei_gate", new LocText("Șchei Gate", "Poarta Șchei"), LandmarkType.ScheiGate, OT(-405, -106), 30, 14,
                    new LocText("A classical gate built in 1827-1828 between the walled city and the Șchei quarter.",
                                "Poartă în stil clasic construită în 1827-1828 între cetate și cartierul Șchei."), true),
                new LandmarkDef("weavers_bastion", new LocText("The Weavers' Bastion", "Bastionul Țesătorilor"), LandmarkType.WeaversBastion, OT(-170, -250), 60, 26,
                    new LocText("Built and defended by the weavers' guild; inside there is a model of 17th century Brașov.",
                                "Construit și apărat de breasla țesătorilor; înăuntru se află o machetă a Brașovului din secolul al XVII-lea."), true),
                new LandmarkDef("rope_street", new LocText("Rope Street", "Strada Sforii"), LandmarkType.RopeStreet, OT(-200, -86), 60, 0,
                    new LocText("One of the narrowest streets in Europe, barely 1.3 metres wide at its tightest point.",
                                "Una dintre cele mai înguste străzi din Europa, de doar 1,3 metri în punctul cel mai strâmt."), true),
                new LandmarkDef("st_nicholas", new LocText("St. Nicholas Church", "Biserica Sfântul Nicolae"), LandmarkType.StNicholasChurch, P(-585, -640), 20, 40,
                    new LocText("The Orthodox church of Șchei, rebuilt in stone at the end of the 15th century.",
                                "Biserica ortodoxă a Șcheiului, reconstruită din piatră la sfârșitul secolului al XV-lea."), true),
                new LandmarkDef("first_school", new LocText("The First Romanian School", "Prima Școală Românească"), LandmarkType.FirstRomanianSchool, P(-540, -690), 20, 18,
                    new LocText("Deacon Coresi printed some of the first books in the Romanian language here in Brașov in the 16th century.",
                                "Diaconul Coresi a tipărit aici, la Brașov, unele dintre primele cărți în limba română, în secolul al XVI-lea."), true),
                new LandmarkDef("citadel", new LocText("The Citadel", "Cetățuia de pe Strajă"), LandmarkType.Citadel, P(-650, 700), 0, 70,
                    new LocText("A star-shaped fortress on Straja hill that once watched over the city's northern side.",
                                "O fortăreață în formă de stea pe dealul Straja, care păzea odinioară latura de nord a orașului."), true),
                new LandmarkDef("tampa_sign", new LocText("The BRAȘOV letters on Tâmpa", "Literele BRAȘOV de pe Tâmpa"), LandmarkType.TampaSign, P(522, -318), -30, 30,
                    new LocText("The giant letters on Tâmpa can be seen from almost anywhere in the city and glow at night.",
                                "Literele uriașe de pe Tâmpa se văd din aproape orice colț al orașului și se aprind noaptea."), true),
                new LandmarkDef("cablecar_base", new LocText("Tâmpa Cable Car (lower station)", "Telecabina Tâmpa (stația de jos)"), LandmarkType.CableCarBase, OT(150, -272), -30, 20,
                    new LocText("The cable car takes you to the top of Tâmpa, 960 m above sea level, in about three minutes.",
                                "Telecabina te duce pe vârful Tâmpei, la 960 m altitudine, în aproximativ trei minute."), true),
                new LandmarkDef("cablecar_top", new LocText("Tâmpa Cable Car (upper station)", "Telecabina Tâmpa (stația de sus)"), LandmarkType.CableCarTop, P(470, -390), 150, 22,
                    new LocText("From the top of Tâmpa you can see the whole Bârsa Land.", "De pe Tâmpa se vede toată Țara Bârsei."), false),
                new LandmarkDef("train_station", new LocText("Brașov Railway Station", "Gara Brașov"), LandmarkType.TrainStation, P(1150, 2625), 0, 90,
                    new LocText("The city's main railway station, the gateway to Transylvania.", "Gara principală a orașului, poarta Transilvaniei."), false),
                new LandmarkDef("civic_center", new LocText("Civic Centre", "Centrul Civic"), LandmarkType.CivicCenter, P(1350, 1250), 0, 70,
                    new LocText("The communist-era civic centre, with the theatre and the big department store.", "Centrul civic din epoca comunistă, cu teatrul și marele magazin universal."), false),
                new LandmarkDef("theatre", new LocText("Sică Alexandrescu Theatre", "Teatrul Sică Alexandrescu"), LandmarkType.Theatre, P(1230, 1150), 30, 40,
                    new LocText("The city's drama theatre.", "Teatrul dramatic al orașului."), false),
                new LandmarkDef("city_hall", new LocText("City Hall", "Primăria Municipiului Brașov"), LandmarkType.CityHall, OT(-40, 440), 150, 35,
                    new LocText("The municipal administration of Brașov.", "Administrația municipală a Brașovului."), false),
                new LandmarkDef("university", new LocText("Transilvania University", "Universitatea Transilvania"), LandmarkType.University, OT(-260, 450), 150, 40,
                    new LocText("Founded as a university in 1971, today one of the largest in Romania.", "Înființată ca universitate în 1971, azi una dintre cele mai mari din România."), false),
                new LandmarkDef("hospital", new LocText("County Emergency Hospital", "Spitalul Clinic Județean de Urgență"), LandmarkType.Hospital, P(1980, 640), 40, 70,
                    new LocText("The main hospital of the county.", "Principalul spital al județului."), false),
                new LandmarkDef("police_hq", new LocText("Municipal Police", "Poliția Municipiului Brașov"), LandmarkType.PoliceHQ, P(820, 960), 30, 35,
                    new LocText("Headquarters of the city police.", "Sediul poliției municipale."), false),
                new LandmarkDef("fire_station", new LocText("Fire Station", "Detașamentul de Pompieri"), LandmarkType.FireStation, P(1520, 760), 40, 35,
                    new LocText("The emergency response unit for the city.", "Unitatea de intervenție pentru situații de urgență."), false),
                new LandmarkDef("mall_coresi", new LocText("Coresi Mall", "Mall Coresi"), LandmarkType.Mall, P(-860, 2190), 10, 110,
                    new LocText("Built where the old Tractorul factory used to be.", "Construit pe locul fostei fabrici Tractorul."), false),
                new LandmarkDef("stadium", new LocText("Municipal Stadium", "Stadionul Municipal"), LandmarkType.Stadium, P(-560, 1720), 10, 90,
                    new LocText("Home of the city's football team.", "Casa echipei de fotbal a orașului."), false),
                new LandmarkDef("airport", new LocText("Brașov-Ghimbav International Airport", "Aeroportul Internațional Brașov-Ghimbav"), LandmarkType.Airport, P(-2560, 1830), 22, 120,
                    new LocText("Opened in 2023, it connects Brașov directly to cities across Europe.", "Deschis în 2023, leagă Brașovul direct de orașe din toată Europa."), false),
                new LandmarkDef("lake_noua", new LocText("Noua Lake", "Lacul Noua"), LandmarkType.Lake, P(3300, -560), 0, 150,
                    new LocText("A favourite spot for boating and summer walks.", "Un loc preferat pentru plimbări cu barca și vara."), false),
                new LandmarkDef("zoo", new LocText("Brașov Zoo", "Grădina Zoologică Brașov"), LandmarkType.Zoo, P(3560, -720), 0, 80,
                    new LocText("The city zoo, at the edge of the Noua forest.", "Grădina zoologică a orașului, la marginea pădurii Noua."), false),
                new LandmarkDef("solomon_rocks", new LocText("Solomon's Rocks", "Pietrele lui Solomon"), LandmarkType.SolomonsRocks, P(-1110, -1210), 0, 60,
                    new LocText("Legend says King Solomon of Hungary hid among these rocks while fleeing his enemies.", "Legenda spune că regele Solomon al Ungariei s-a ascuns printre aceste stânci când fugea de dușmani."), true),
                new LandmarkDef("st_bartholomew", new LocText("St. Bartholomew Church", "Biserica Sfântul Bartolomeu"), LandmarkType.StBartholomewChurch, P(-1640, 800), 60, 45,
                    new LocText("The oldest building in Brașov, raised in the 13th century.", "Cea mai veche clădire din Brașov, ridicată în secolul al XIII-lea."), false),
                new LandmarkDef("poiana_gondola", new LocText("Poiana Gondola", "Telegondola Poiana"), LandmarkType.PoianaGondola, P(-1560, -3420), 150, 30,
                    new LocText("Climbs from Poiana Brașov towards the Postăvarul summit.", "Urcă din Poiana Brașov spre vârful Postăvarul."), false),
                new LandmarkDef("ski_bradul", new LocText("Bradul Slope", "Pârtia Bradul"), LandmarkType.SkiSlope, P(-1400, -3680), 150, 0,
                    new LocText("A friendly slope for beginners.", "O pârtie prietenoasă pentru începători."), false),
                new LandmarkDef("central_park", new LocText("Central Park", "Parcul Central"), LandmarkType.Park, OT(170, 480), 60, 0,
                    new LocText("The city's central park, next to the boulevard.", "Parcul central al orașului, lângă bulevard."), false),
                new LandmarkDef("market_star", new LocText("Star Market", "Piața Star"), LandmarkType.Market, P(1470, 1380), 0, 40,
                    new LocText("Fresh vegetables, cheese from the mountains and loud bargaining.", "Legume proaspete, brânză de la munte și negocieri zgomotoase."), false),
                new LandmarkDef("livada_postei", new LocText("Livada Poștei", "Livada Poștei"), LandmarkType.BusTerminal, P(-600, 100), 0, 25,
                    new LocText("Bus terminal where line 20 leaves for Poiana Brașov.", "Capătul de linie de unde pleacă autobuzul 20 spre Poiana Brașov."), false),
                new LandmarkDef("player_home", new LocText("Block 12, Răcădău", "Blocul 12, Răcădău"), LandmarkType.PlayerHome, P(1520, -780), 15, 0,
                    new LocText("Grandma's old flat, 4th floor, staircase B.", "Apartamentul bunicii, etajul 4, scara B."), false),
                new LandmarkDef("gang_garages", new LocText("The Garages", "Garajele"), LandmarkType.GangGarages, P(-1580, 2380), 10, 40,
                    new LocText("A maze of rusty garages behind the blocks. Nobody asks questions here.", "Un labirint de garaje ruginite în spatele blocurilor. Aici nimeni nu pune întrebări."), false),
                new LandmarkDef("bearing_factory", new LocText("Bearing Factory", "Fabrica de Rulmenți"), LandmarkType.Factory, P(-2000, 1950), 22, 110,
                    new LocText("One of the factories that made Brașov an industrial city.", "Una dintre fabricile care au făcut din Brașov un oraș industrial."), false),
                new LandmarkDef("aero_hangar", new LocText("Aero Hangar", "Hangarul Aero Ghimbav"), LandmarkType.AircraftHangar, P(-2420, 2300), 22, 70,
                    new LocText("Aircraft maintenance next to the airport.", "Întreținere de aeronave lângă aeroport."), false),
                new LandmarkDef("hotel_carpati", new LocText("Hotel Carpați", "Hotel Carpați"), LandmarkType.Hotel, OT(300, 455), 150, 35,
                    new LocText("A grand hotel on the boulevard.", "Un hotel impunător pe bulevard."), false),
            };
        }

        static List<HillDef> BuildHills()
        {
            var tampa = new HillDef("Tâmpa", P(541, -438), 720, 330, 60, 365) { steepSide = -30f * Mathx.Deg2Rad };
            return new List<HillDef>
            {
                tampa,
                new HillDef("Dealul Cetății", P(-650, 700), 230, 200, 0, 75),
                new HillDef("Dealul Straja", P(-505, -110), 150, 110, 10, 40),
                new HillDef("Dealul Melcilor", P(1050, -150), 300, 220, 30, 70),
                new HillDef("Dealul Sprenghi", P(2250, -450), 320, 220, 20, 105),
                new HillDef("Pădurea Șcheiului", P(-1150, -450), 600, 300, 20, 170),
                new HillDef("Postăvarul", P(-1150, -3950), 420, 420, 0, 150),
                new HillDef("Dealul Noua", P(3800, -350), 300, 250, 0, 90),
            };
        }

        static List<BusStopDef> BuildStops() => new List<BusStopDef>
        {
            new BusStopDef("livada_postei", "Livada Poștei", P(-612, 112)),
            new BusStopDef("parc_central", "Parcul Central", OT(120, 404)),
            new BusStopDef("centrul_civic", "Centrul Civic", P(1318, 1236)),
            new BusStopDef("victoriei", "Bd. Victoriei", P(1276, 1950)),
            new BusStopDef("gara", "Gara Brașov", P(1120, 2540)),
            new BusStopDef("spital", "Spitalul Județean", P(1960, 742)),
            new BusStopDef("saturn", "Saturn", P(2330, 520)),
            new BusStopDef("noua", "Noua", P(3040, 165)),
            new BusStopDef("zizinului", "Zizinului", P(3175, -420)),
            new BusStopDef("racadau_jos", "Răcădău Jos", P(1590, -360)),
            new BusStopDef("racadau_sus", "Răcădău Sus", P(1630, -990)),
            new BusStopDef("piata_unirii", "Piața Unirii", P(-588, -575)),
            new BusStopDef("solomon", "Pietrele lui Solomon", P(-1060, -1120)),
            new BusStopDef("poiana", "Poiana Brașov", P(-1712, -2965)),
            new BusStopDef("coresi", "Coresi", P(-860, 2010)),
            new BusStopDef("bartolomeu", "Bartolomeu", P(-1690, 915)),
            new BusStopDef("grivitei", "Grivitei", P(-1470, 1620)),
            new BusStopDef("astra", "Astra", P(2590, 1470)),
            new BusStopDef("aeroport", "Aeroport", P(-2450, 1740)),
            new BusStopDef("iuliu_maniu", "Iuliu Maniu", P(880, 240)),
        };

        static List<BusLineDef> BuildLines() => new List<BusLineDef>
        {
            new BusLineDef("4", new LocText("Line 4: Livada Poștei - Railway Station", "Linia 4: Livada Poștei - Gară"), ColorF.FromHex("1E88E5"),
                "livada_postei", "parc_central", "centrul_civic", "victoriei", "gara"),
            new BusLineDef("5", new LocText("Line 5: Railway Station - Noua", "Linia 5: Gară - Noua"), ColorF.FromHex("43A047"),
                "gara", "victoriei", "centrul_civic", "spital", "saturn", "noua", "zizinului"),
            new BusLineDef("20", new LocText("Line 20: Livada Poștei - Poiana Brașov", "Linia 20: Livada Poștei - Poiana Brașov"), ColorF.FromHex("E53935"),
                "livada_postei", "piata_unirii", "solomon", "poiana"),
            new BusLineDef("17", new LocText("Line 17: Bartolomeu - Railway Station", "Linia 17: Bartolomeu - Gară"), ColorF.FromHex("8E24AA"),
                "bartolomeu", "grivitei", "coresi", "gara"),
            new BusLineDef("2", new LocText("Line 2: Răcădău - Civic Centre", "Linia 2: Răcădău - Centrul Civic"), ColorF.FromHex("FB8C00"),
                "racadau_sus", "racadau_jos", "iuliu_maniu", "spital", "centrul_civic"),
            new BusLineDef("A1", new LocText("Line A1: Railway Station - Airport", "Linia A1: Gară - Aeroport"), ColorF.FromHex("00ACC1"),
                "gara", "coresi", "grivitei", "bartolomeu", "aeroport"),
            new BusLineDef("16", new LocText("Line 16: Astra - Livada Poștei", "Linia 16: Astra - Livada Poștei"), ColorF.FromHex("6D4C41"),
                "astra", "centrul_civic", "parc_central", "livada_postei"),
        };

        static List<PoiDef> BuildPois()
        {
            var p = new List<PoiDef>
            {
                // Workplaces and services used by jobs and the story.
                new PoiDef("cafe_coroana", new LocText("Coroana Café", "Cafeneaua Coroana"), PoiType.Cafe, OT(-40, 54), 150),
                new PoiDef("rest_sub_tampa", new LocText("Sub Tâmpa Restaurant", "Restaurantul Sub Tâmpa"), PoiType.Restaurant, OT(8, 140), 60),
                new PoiDef("bistro_schei", new LocText("Șchei Bistro", "Bistro Șcheiul"), PoiType.Restaurant, P(-470, -500), 120),
                new PoiDef("covrigaria", new LocText("Strada Lungă Pretzel Bakery", "Covrigăria de pe Lungă"), PoiType.Bakery, P(-900, 330), 130),
                new PoiDef("kurtos_stand", new LocText("Chimney Cake Stand", "Chioșcul cu Kürtős"), PoiType.FastFood, OT(-50, 30), 60),
                new PoiDef("supermarket_astra", new LocText("Prețul Bun Supermarket", "Supermarket Prețul Bun"), PoiType.Supermarket, P(2480, 1180), 100),
                new PoiDef("market_star", new LocText("Star Market", "Piața Star"), PoiType.Market, P(1470, 1380), 0, "market_star"),
                new PoiDef("courier_depot", new LocText("RapidColet Depot", "Depozitul RapidColet"), PoiType.Warehouse, P(2700, 2050), 0),
                new PoiDef("foame_hub", new LocText("FoameApp Riders Hub", "Hub-ul FoameApp"), PoiType.Office, OT(200, 300), 150),
                new PoiDef("post_office", new LocText("Post Office no. 1", "Oficiul Poștal nr. 1"), PoiType.PostOffice, OT(-200, 330), 150),
                new PoiDef("taxi_corona", new LocText("Cerbul Galben Taxi Dispatch", "Dispecerat Taxi Cerbul Galben"), PoiType.Office, P(1240, 2480), 0),
                new PoiDef("bus_depot", new LocText("Public Transport Depot", "Autobaza Transportului Public"), PoiType.Garage, P(3100, 2250), 0),
                new PoiDef("logistics", new LocText("Bârsa Logistics", "Logistica Bârsei"), PoiType.Warehouse, P(3400, 2350), 0),
                new PoiDef("salubritate", new LocText("City Sanitation", "Salubritatea Brașov"), PoiType.Garage, P(2900, 2450), 0),
                new PoiDef("construct_ardelean", new LocText("Ardelean Construction", "Constructorul Ardelean"), PoiType.Office, P(-600, 1900), 0),
                new PoiDef("electro_barsa", new LocText("Electro Bârsa", "Electro Bârsa"), PoiType.Office, P(2050, 1250), 0),
                new PoiDef("instal_rapid", new LocText("Instal Rapid", "Instal Rapid"), PoiType.Office, P(1650, 400), 0),
                new PoiDef("service_auto", new LocText("Bartolomeu Car Service", "Service Auto Bartolomeu"), PoiType.Garage, P(-1900, 1000), 0),
                new PoiDef("bearing_factory", new LocText("Bearing Factory", "Fabrica de Rulmenți"), PoiType.Factory, P(-2000, 1830), 22, "bearing_factory"),
                new PoiDef("aero_hangar", new LocText("Aero Ghimbav Hangar", "Hangarul Aero Ghimbav"), PoiType.Factory, P(-2420, 2210), 22, "aero_hangar"),
                new PoiDef("carpathian_code", new LocText("Carpathian Code (IT)", "Carpathian Code SRL"), PoiType.Office, P(-420, 1520), 0),
                new PoiDef("barsa_support", new LocText("Bârsa Support Call Centre", "Call Center Bârsa Support"), PoiType.CallCenter, P(950, 1450), 0),
                new PoiDef("newsroom", new LocText("Ecoul Bârsei Newsroom", "Redacția Ecoul Bârsei"), PoiType.Newsroom, P(700, 1050), 0),
                new PoiDef("tours_kronstadt", new LocText("Kronstadt Tours", "Tururi Kronstadt"), PoiType.TourOffice, OT(70, -40), 330),
                new PoiDef("cablecar_base", new LocText("Tâmpa Cable Car", "Telecabina Tâmpa"), PoiType.CableCarBase, OT(150, -262), 150, "cablecar_base"),
                new PoiDef("cablecar_top", new LocText("Tâmpa Summit Station", "Stația de pe Tâmpa"), PoiType.CableCarTop, P(470, -390), 150, "cablecar_top"),
                new PoiDef("ski_school", new LocText("Poiana Ski School", "Școala de Schi Poiana"), PoiType.SkiSchool, P(-1640, -3330), 0),
                new PoiDef("hotel_carpati", new LocText("Hotel Carpați", "Hotel Carpați"), PoiType.Hotel, OT(300, 440), 150, "hotel_carpati"),
                new PoiDef("paza_corona", new LocText("Străjerii Bârsei Security", "Paza Străjerii Bârsei"), PoiType.Office, P(-760, 2060), 0),
                new PoiDef("police_hq", new LocText("Municipal Police", "Poliția Municipiului"), PoiType.Police, P(820, 935), 30, "police_hq"),
                new PoiDef("fire_station", new LocText("Fire Station", "Detașamentul de Pompieri"), PoiType.FireStation, P(1520, 735), 40, "fire_station"),
                new PoiDef("hospital", new LocText("County Hospital", "Spitalul Județean"), PoiType.Hospital, P(1980, 600), 40, "hospital"),
                new PoiDef("school_saguna", new LocText("National College", "Colegiul Național"), PoiType.School, OT(330, 200), 150),
                new PoiDef("salvamont", new LocText("Salvamont Base", "Baza Salvamont"), PoiType.Salvamont, P(-1820, -3150), 0),
                new PoiDef("imobiliare_barsa", new LocText("Bârsa Real Estate", "Imobiliare Bârsa"), PoiType.RealEstate, P(300, 950), 0),
                new PoiDef("gym_forta", new LocText("Forța Gym", "Sala Forța"), PoiType.Gym, P(1700, 1450), 0),
                new PoiDef("club_kronstadt", new LocText("Club Kronstadt", "Club Kronstadt"), PoiType.Club, OT(240, -60), 330),
                new PoiDef("pharmacy_coroana", new LocText("Coroana Pharmacy", "Farmacia Coroana"), PoiType.Pharmacy, OT(-112, 160), 60),
                new PoiDef("forest_ranger", new LocText("Brașov Forestry Office", "Ocolul Silvic Brașov"), PoiType.ForestRanger, P(-760, -820), 0),
                new PoiDef("parking_office", new LocText("Parking Company", "Compania de Parcări"), PoiType.Office, OT(-300, 380), 150),
                new PoiDef("train_station", new LocText("Brașov Railway Station", "Gara Brașov"), PoiType.TrainStation, P(1150, 2585), 180, "train_station"),
                new PoiDef("airport", new LocText("Brașov-Ghimbav Airport", "Aeroportul Brașov-Ghimbav"), PoiType.Airport, P(-2510, 1780), 22, "airport"),
                new PoiDef("mall_coresi", new LocText("Coresi Mall", "Mall Coresi"), PoiType.Mall, P(-860, 2120), 190, "mall_coresi"),
                new PoiDef("bank_transilvania", new LocText("Bârsa Bank", "Banca Bârsei"), PoiType.Bank, OT(120, 380), 150),
                new PoiDef("driving_school", new LocText("Volan Driving School", "Școala de Șoferi Volan"), PoiType.DrivingSchool, P(1450, 1650), 0),
                new PoiDef("car_dealer", new LocText("Bârsa Used Cars", "Parc Auto Bârsa"), PoiType.CarDealer, P(-2350, 1060), 0),
                new PoiDef("phone_shop", new LocText("Carpați Mobile Shop", "Magazin Carpați Mobil"), PoiType.PhoneShop, P(-760, 2190), 0),
                new PoiDef("university", new LocText("Transilvania University", "Universitatea Transilvania"), PoiType.University, OT(-260, 425), 150, "university"),
                new PoiDef("nonstop_racadau", new LocText("Non-Stop Răcădău", "Non-Stop Răcădău"), PoiType.NonStop, P(1640, -560), 0),
                new PoiDef("nonstop_astra", new LocText("Non-Stop Astra", "Non-Stop Astra"), PoiType.NonStop, P(2650, 1250), 0),
                new PoiDef("nonstop_bartolomeu", new LocText("Non-Stop Bartolomeu", "Non-Stop Bartolomeu"), PoiType.NonStop, P(-1750, 960), 0),
                new PoiDef("shaorma_gara", new LocText("Shaorma at the Station", "Shaormeria de la Gară"), PoiType.FastFood, P(1060, 2470), 0),
                new PoiDef("gas_station", new LocText("Fuel Station", "Benzinărie"), PoiType.GasStation, P(2150, 600), 0),
                new PoiDef("gang_garages", new LocText("The Garages", "Garajele"), PoiType.ChopShop, P(-1580, 2380), 0, "gang_garages"),
                new PoiDef("clinic_racadau", new LocText("Răcădău Clinic", "Policlinica Răcădău"), PoiType.Clinic, P(1500, -620), 0),
                new PoiDef("betting_astra", new LocText("Lucky Bet", "Pariuri Norocul"), PoiType.BettingShop, P(2380, 1300), 0),
                new PoiDef("church_st_nicholas", new LocText("St. Nicholas Church", "Biserica Sf. Nicolae"), PoiType.Church, P(-585, -615), 0, "st_nicholas"),
                new PoiDef("museum_first_school", new LocText("First Romanian School Museum", "Muzeul Primei Școli Românești"), PoiType.Museum, P(-540, -690), 0, "first_school"),
            };
            return p;
        }

        // ---------------- Helpers ----------------

        public static DistrictDef DistrictAt(V2 p)
        {
            foreach (var d in Districts)
                if (d.Contains(p)) return d;
            return null;
        }

        public static string DistrictNameAt(V2 p)
        {
            var d = DistrictAt(p);
            if (d != null) return d.name;
            return p.y < -1300 ? Loc.T("Postăvarul Mountains", "Munții Postăvarul") : Loc.T("Bârsa Land", "Țara Bârsei");
        }

        public static LandmarkDef Landmark(string id)
        {
            foreach (var l in Landmarks) if (l.id == id) return l;
            return null;
        }

        public static BusStopDef Stop(string id)
        {
            foreach (var s in BusStops) if (s.id == id) return s;
            return null;
        }

        public static PoiDef Poi(string id)
        {
            foreach (var s in AuthoredPois) if (s.id == id) return s;
            return null;
        }

        public static RoadDef Road(string id)
        {
            foreach (var r in Roads) if (r.id == id) return r;
            return null;
        }

        public static bool InBounds(V2 p, float margin = 0) =>
            p.x > MinX + margin && p.x < MaxX - margin && p.y > MinY + margin && p.y < MaxY - margin;

        /// <summary>The y coordinate where the southern massif begins, as a function of x.</summary>
        static readonly float[] FrontXs = { -3072, -2200, -1300, -700, 0, 600, 1200, 1600, 2200, 3000, 4096 };
        static readonly float[] FrontZs = { -1750, -1550, -1430, -1300, -1250, -1200, -1250, -1380, -1150, -1000, -950 };

        public static float MountainFront(float x)
        {
            float[] xs = FrontXs, zs = FrontZs;
            if (x <= xs[0]) return zs[0];
            for (int i = 1; i < xs.Length; i++)
            {
                if (x <= xs[i])
                {
                    float t = (x - xs[i - 1]) / (xs[i] - xs[i - 1]);
                    return Mathx.Lerp(zs[i - 1], zs[i], Mathx.SmoothStep(0, 1, t));
                }
            }
            return zs[zs.Length - 1];
        }

        public static readonly V2 PoianaCenter = new V2(-1700, -3200);
        public const float PoianaHeight = 440f;
        public const float PoianaRadius = 620f;
        public static readonly V2 LakeNoua = new V2(3300, -560);
        public const float LakeRadius = 135f;
    }
}
