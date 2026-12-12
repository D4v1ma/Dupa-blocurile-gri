using System;
using System.Collections.Generic;
using Brasov.Content;
using Brasov.Jobs;
using Brasov.Sim;
using Brasov.World;
using UnityEngine;

namespace Brasov.Game
{
    /// <summary>One line in a place's menu: an item to buy, a service, a job or a course.</summary>
    public sealed class PoiAction
    {
        public LocText section;
        public LocText label;
        public LocText detail;
        public long price;
        public bool enabled = true;
        /// <summary>Runs the action; returns true when the menu should close.</summary>
        public Func<bool> run;
    }

    /// <summary>
    /// "Press E" prompts: shop doors, bus stops, the cable car, home, people on the street, plus anything other
    /// systems register (story characters, job spots). Opens the menu of a place.
    /// </summary>
    public sealed class InteractionSystem
    {
        public sealed class Interactable
        {
            public Vector3 pos;
            public float radius;
            public LocText label;
            public Action action;
            public Func<bool> enabled;
            public object owner;
            public bool inVehicle;
            public int priority;
        }

        readonly GameSession _s;
        readonly List<Interactable> _custom = new List<Interactable>();
        float _scan;
        PoiSpec _poi;
        PedestrianSystem.Ped _ped;
        Interactable _target;
        readonly Dictionary<string, V2> _workplaces = new Dictionary<string, V2>();

        /// <summary>The prompt shown on the HUD, or null.</summary>
        public string Prompt { get; private set; }
        public Vector3 PromptPos { get; private set; }

        public InteractionSystem(GameSession s)
        {
            _s = s;
            foreach (var j in JobCatalog.All)
            {
                var p = JobTaskGenerator.Workplace(j, s.City);
                if (p.SqrLength > 1f) _workplaces[j.id] = p;
            }
        }

        public Interactable Register(Vector3 pos, float radius, LocText label, Action action, object owner = null, Func<bool> enabled = null, bool inVehicle = false, int priority = 0)
        {
            var i = new Interactable { pos = pos, radius = radius, label = label, action = action, owner = owner, enabled = enabled, inVehicle = inVehicle, priority = priority };
            _custom.Add(i);
            return i;
        }

        public void Unregister(Interactable i) { if (i != null) _custom.Remove(i); }

        public void UnregisterOwner(object owner) => _custom.RemoveAll(i => i.owner == owner);

        public void Tick(InputService input, bool controls)
        {
            _scan -= Time.unscaledDeltaTime;
            if (_scan <= 0f)
            {
                _scan = 0.12f;
                Scan();
            }
            if (!controls || Prompt == null || !input.InteractPressed) return;
            if (_target != null) _target.action?.Invoke();
            else if (_ped != null) TalkTo(_ped);
            else if (_poi != null) OpenPoi(_poi);
        }

        void Scan()
        {
            var player = _s.Player;
            var pos = player.Position;
            bool inCar = player.InVehicle;
            _target = null; _poi = null; _ped = null;
            Prompt = null;

            float best = float.MaxValue;
            int bestPriority = int.MinValue;
            foreach (var i in _custom)
            {
                if (inCar && !i.inVehicle) continue;
                if (i.enabled != null && !i.enabled()) continue;
                float d = (i.pos - pos).sqrMagnitude;
                if (d > i.radius * i.radius) continue;
                if (i.priority > bestPriority || i.priority == bestPriority && d < best) { best = d; bestPriority = i.priority; _target = i; }
            }
            if (_target != null)
            {
                Prompt = _target.label.Value;
                PromptPos = _target.pos;
                return;
            }
            if (inCar)
            {
                // Drive-through: gas stations and fast food can be used from the car.
                var drive = NearestPoi(pos, 9f, true);
                if (drive != null) { _poi = drive; Prompt = Loc.T("Drive-through: ", "Drive-in: ") + drive.name.Value; PromptPos = Flat(drive.pos, pos.y); }
                return;
            }
            var ped = _s.People.Nearest(pos + player.transform.forward * 0.8f, 1.8f);
            if (ped != null)
            {
                _ped = ped;
                Prompt = _s.Dark && player.Crouching ? Loc.T("Pick a pocket", "Buzunărește") : Loc.T("Talk", "Vorbește");
                PromptPos = ped.Position + Vector3.up * 1.9f;
                return;
            }
            var poi = NearestPoi(pos, 4.5f, false);
            if (poi != null)
            {
                _poi = poi;
                Prompt = poi.name.Value;
                PromptPos = Flat(poi.pos, pos.y + 1.5f);
            }
        }

        static Vector3 Flat(V2 p, float y) => new Vector3(p.x, y, p.y);

        PoiSpec NearestPoi(Vector3 pos, float radius, bool driveThrough)
        {
            PoiSpec best = null;
            float bd = radius * radius;
            var p = new V2(pos.x, pos.z);
            foreach (var poi in _s.City.pois)
            {
                if (driveThrough && poi.type != PoiType.GasStation && poi.type != PoiType.FastFood) continue;
                if (poi.type == PoiType.ConstructionSite) continue;
                float d = V2.SqrDistance(poi.pos, p);
                if (d < bd) { bd = d; best = poi; }
            }
            return best;
        }

        void TalkTo(PedestrianSystem.Ped ped)
        {
            if (_s.Dark && _s.Player.Crouching && _s.Crime != null)
            {
                _s.Crime.Pickpocket(ped);
                return;
            }
            var look = ped.go.transform;
            look.rotation = Quaternion.LookRotation(Vector3.ProjectOnPlane(_s.Player.Position - ped.Position, Vector3.up));
            ped.wait = 6f;
            _s.StartDialogue(_s.People.SmallTalk(ped), ped.Position + Vector3.up * 1.6f, () => ped.wait = 1f);
        }

        // ------------------------------------------------------------------ places

        public void OpenPoi(PoiSpec poi)
        {
            if (poi.type == PoiType.Home && poi.id != _s.Save.home && poi.id != "player_home" && poi.id != "home")
            {
                _s.Toast(new LocText("Someone else lives here.", "Aici locuiește altcineva."));
                return;
            }
            _s.ReportStory(StoryEvent.Of(StoryEventKind.Arrived, poi.id));
            GameRoot.I.Ui.Push(new PoiScreen(_s, poi.name, Subtitle(poi), () => Actions(poi)));
            GameRoot.I.Audio.Door();
        }

        LocText Subtitle(PoiSpec poi)
        {
            string district = BrasovMap.DistrictNameAt(poi.pos);
            return new LocText(TypeName(poi.type).en + " · " + district, TypeName(poi.type).ro + " · " + district);
        }

        public static LocText TypeName(PoiType t)
        {
            switch (t)
            {
                case PoiType.Home: return new LocText("Home", "Acasă");
                case PoiType.Shop: return new LocText("Corner shop", "Magazin de cartier");
                case PoiType.Supermarket: return new LocText("Supermarket", "Supermarket");
                case PoiType.NonStop: return new LocText("Non-stop", "Non-stop");
                case PoiType.Cafe: return new LocText("Café", "Cafenea");
                case PoiType.Restaurant: return new LocText("Restaurant", "Restaurant");
                case PoiType.FastFood: return new LocText("Fast food", "Fast-food");
                case PoiType.Bar: return new LocText("Bar", "Bar");
                case PoiType.Club: return new LocText("Club", "Club");
                case PoiType.Bank: return new LocText("Bank", "Bancă");
                case PoiType.Pharmacy: return new LocText("Pharmacy", "Farmacie");
                case PoiType.Hospital: return new LocText("Hospital", "Spital");
                case PoiType.Clinic: return new LocText("Clinic", "Clinică");
                case PoiType.Police: return new LocText("Police", "Poliție");
                case PoiType.BusStop: return new LocText("Bus stop", "Stație de autobuz");
                case PoiType.CarDealer: return new LocText("Car dealer", "Dealer auto");
                case PoiType.RealEstate: return new LocText("Real estate agency", "Agenție imobiliară");
                case PoiType.Gym: return new LocText("Gym", "Sală de sport");
                case PoiType.GasStation: return new LocText("Gas station", "Benzinărie");
                case PoiType.PostOffice: return new LocText("Post office", "Oficiu poștal");
                case PoiType.Market: return new LocText("Market", "Piață");
                case PoiType.Mall: return new LocText("Mall", "Mall");
                case PoiType.CableCarBase: case PoiType.CableCarTop: return new LocText("Cable car", "Telecabină");
                case PoiType.Church: return new LocText("Church", "Biserică");
                case PoiType.Museum: return new LocText("Museum", "Muzeu");
                case PoiType.DrivingSchool: return new LocText("Driving school", "Școală de șoferi");
                case PoiType.PhoneShop: return new LocText("Phone shop", "Magazin GSM");
                case PoiType.ClothesShop: return new LocText("Clothes shop", "Magazin de haine");
                case PoiType.Bakery: return new LocText("Bakery", "Brutărie");
                case PoiType.BettingShop: return new LocText("Betting shop", "Agenție de pariuri");
                case PoiType.Hotel: return new LocText("Hotel", "Hotel");
                case PoiType.University: return new LocText("University", "Universitate");
                case PoiType.School: return new LocText("School", "Școală");
                case PoiType.TrainStation: return new LocText("Train station", "Gară");
                case PoiType.ChopShop: return new LocText("Garage", "Garaj");
                default: return new LocText(t.ToString(), t.ToString());
            }
        }

        /// <summary>What a type of place sells.</summary>
        public static string[] Stock(PoiType t, bool dark)
        {
            switch (t)
            {
                case PoiType.Shop: return new[] { "paine", "salam", "branza_burduf", "conserva", "ciocolata", "apa", "suc", "bere", "cafea", "covrig_seminte", "bilet_autobuz" };
                case PoiType.Supermarket: return new[] { "paine", "salam", "branza_burduf", "conserva", "ciocolata", "apa", "suc", "bere", "cafea", "ceai", "vitamine", "bandaj", "lanterna", "flori" };
                case PoiType.NonStop: return new[] { "covrig_seminte", "ciocolata", "apa", "suc", "bere", "energizant", "cafea_take", "conserva", "bilet_autobuz" };
                case PoiType.Cafe: return new[] { "cafea", "cafea_take", "ceai", "kurtos", "papanasi", "placinta", "apa" };
                case PoiType.Restaurant: return new[] { "meniul_zilei", "ciorba_burta", "sarmale", "tochitura", "mici", "papanasi", "vin_fiert", "bere", "apa" };
                case PoiType.FastFood: return new[] { "shaorma", "pizza", "langos", "mici", "suc", "apa", "cafea_take" };
                case PoiType.Bar: return new[] { "bere", "vin_fiert", "suc", "apa", "covrig_seminte" };
                case PoiType.Club: return new[] { "bere", "energizant", "suc", "apa" };
                case PoiType.Pharmacy: return new[] { "paracetamol", "bandaj", "trusa", "vitamine", "apa" };
                case PoiType.Bakery: return new[] { "covrig", "covrig_seminte", "placinta", "paine", "kurtos", "cafea_take" };
                case PoiType.GasStation: return new[] { "cafea_take", "energizant", "covrig", "ciocolata", "apa", "suc", "lanterna", "trusa_scule" };
                case PoiType.Market: return new[] { "paine", "branza_burduf", "salam", "langos", "mici", "flori", "ceai" };
                case PoiType.Mall: return new[] { "geaca", "ochelari_soare", "pizza", "shaorma", "cafea_take", "suc", "flori" };
                case PoiType.ClothesShop: return new[] { "geaca", "ochelari_soare" };
                case PoiType.PhoneShop: return new string[0];
                case PoiType.CableCarBase: case PoiType.CableCarTop: return new[] { "bilet_telecabina", "vin_fiert", "ceai", "kurtos" };
                case PoiType.TrainStation: return new[] { "covrig", "cafea_take", "apa", "bilet_autobuz", "abonament" };
                case PoiType.BusStop: return new string[0];
                case PoiType.Hotel: return new[] { "cafea", "apa", "vin_fiert" };
                case PoiType.Museum: return new string[0];
                case PoiType.ChopShop: return dark ? new[] { "trusa_scule", "sperla" } : new string[0];
                default: return new string[0];
            }
        }

        static readonly Dictionary<string, PoiType[]> CourseProviders = new Dictionary<string, PoiType[]>
        {
            { Brasov.Sim.Qualifications.LicenseB, new[] { PoiType.DrivingSchool } },
            { Brasov.Sim.Qualifications.LicenseCD, new[] { PoiType.DrivingSchool } },
            { Brasov.Sim.Qualifications.DegreeIT, new[] { PoiType.University } },
            { Brasov.Sim.Qualifications.DegreeTeaching, new[] { PoiType.University } },
            { Brasov.Sim.Qualifications.DegreeMedical, new[] { PoiType.School, PoiType.Clinic } },
            { Brasov.Sim.Qualifications.CertPharmacy, new[] { PoiType.School, PoiType.Pharmacy } },
            { Brasov.Sim.Qualifications.CertElectric, new[] { PoiType.School, PoiType.Factory } },
            { Brasov.Sim.Qualifications.CertCrane, new[] { PoiType.School, PoiType.ConstructionSite } },
            { Brasov.Sim.Qualifications.CertFirstAid, new[] { PoiType.Hospital, PoiType.Clinic } },
            { Brasov.Sim.Qualifications.CertSki, new[] { PoiType.SkiSchool } },
            { Brasov.Sim.Qualifications.CertGuide, new[] { PoiType.TourOffice, PoiType.Museum } },
            { Brasov.Sim.Qualifications.PoliceAcademy, new[] { PoiType.Police } },
        };

        static readonly LocText SecBuy = new LocText("Buy", "Cumpără");
        static readonly LocText SecServices = new LocText("Services", "Servicii");
        static readonly LocText SecJobs = new LocText("Jobs", "Locuri de muncă");
        static readonly LocText SecCourses = new LocText("Courses", "Cursuri");
        static readonly LocText SecTravel = new LocText("Travel", "Călătorie");

        /// <summary>Everything that can be done at a place right now.</summary>
        public List<PoiAction> Actions(PoiSpec poi)
        {
            var list = new List<PoiAction>();
            var s = _s;
            var t = poi.type;

            // Shop shelves.
            foreach (var id in Stock(t, s.Dark))
            {
                var item = ItemCatalog.Get(id);
                if (item == null || !item.legal && !s.Dark) continue;
                long price = PriceAt(item, t);
                list.Add(new PoiAction
                {
                    section = SecBuy, label = item.name, detail = item.description, price = price,
                    enabled = s.Money >= price || s.InfiniteMoney,
                    run = () => { s.BuyItem(item); return false; },
                });
            }

            switch (t)
            {
                case PoiType.Home: HomeActions(list); break;
                case PoiType.Hotel:
                    list.Add(Service(new LocText("Room for the night", "Cameră pentru o noapte"), new LocText("Sleep 8 hours in a clean bed.", "Dormi 8 ore într-un pat curat."), 240,
                        () => { if (s.Spend(240, new LocText("Hotel room", "Cameră de hotel"), MoneyCategory.Housing)) { s.Rest(8f, 1.1f, new LocText("Good morning!", "Bună dimineața!")); return true; } return false; }));
                    break;
                case PoiType.BusStop: BusActions(poi, list); break;
                case PoiType.CableCarBase: case PoiType.CableCarTop: CableCarActions(poi, list); break;
                case PoiType.Bank: BankActions(list); break;
                case PoiType.PostOffice: BillActions(list, BillType.Utilities, BillType.Phone, BillType.Rent, BillType.Maintenance); break;
                case PoiType.Police:
                    BillActions(list, BillType.Fine);
                    if (s.Crime != null && s.Crime.Wanted > 0)
                        list.Add(Service(new LocText("Turn yourself in", "Predă-te"), new LocText("Lower fine than getting caught.", "Amendă mai mică decât dacă ești prins(ă)."), 0, () => { s.Crime.Surrender(); return true; }));
                    break;
                case PoiType.Hospital: case PoiType.Clinic:
                    list.Add(Service(new LocText("See a doctor", "Consult medical"), new LocText("Free with health insurance. Takes an hour.", "Gratuit cu asigurare. Durează o oră."), 0,
                        () => { s.Save.needs.health = Mathf.Min(100f, s.Save.needs.health + 45f); s.SkipTime(60f); s.Toast(new LocText("The doctor patched you up.", "Doctorul te-a pus pe picioare."), Ui.Good); return false; },
                        s.Save.needs.health < 95f));
                    break;
                case PoiType.Gym:
                    list.Add(Service(new LocText("Workout", "Antrenament"), new LocText("An hour of exercise: better mood, more tired.", "O oră de sport: dispoziție mai bună, mai multă oboseală."), 30,
                        () => { if (s.Spend(30, new LocText("Gym", "Sală"), MoneyCategory.Other)) { var n = s.Save.needs; n.mood += 9f; n.energy -= 10f; n.hygiene -= 25f; n.health = Mathf.Min(100f, n.health + 3f); s.SkipTime(60f); } return false; }));
                    list.Add(Service(new LocText("Shower", "Duș"), null, 0, () => { s.Save.needs.Shower(); s.Toast(new LocText("Fresh!", "Proaspăt!")); return false; }));
                    break;
                case PoiType.Church:
                    list.Add(Service(new LocText("Light a candle", "Aprinde o lumânare"), new LocText("A quiet moment.", "Un moment de liniște."), 2,
                        () => { if (s.Spend(2, new LocText("Candle", "Lumânare"), MoneyCategory.Other, false)) s.Save.needs.mood += 5f; return false; }));
                    break;
                case PoiType.Museum:
                    list.Add(Service(new LocText("Visit the exhibition", "Vizitează expoziția"), new LocText("An hour among old Brașov photographs.", "O oră printre fotografii vechi ale Brașovului."), 20,
                        () => { if (s.Spend(20, new LocText("Museum ticket", "Bilet muzeu"), MoneyCategory.Other)) { s.Save.needs.mood += 12f; s.SkipTime(60f); } return false; }));
                    break;
                case PoiType.Club: case PoiType.Bar:
                    list.Add(Service(new LocText("Dance", "Dansează"), null, t == PoiType.Club ? 40 : 0,
                        () => { if (t == PoiType.Bar || s.Spend(40, new LocText("Club entry", "Intrare club"), MoneyCategory.Other)) { s.Save.needs.mood += 10f; s.Save.needs.energy -= 8f; s.SkipTime(60f); s.Player.Puppet.PlayEmote(Brasov.Net.Emote.Dance, 4f); return true; } return false; }));
                    break;
                case PoiType.PhoneShop:
                    list.Add(Service(new LocText("Charge the phone", "Încarcă telefonul"), null, 5,
                        () => { if (s.Spend(5, new LocText("Charging", "Încărcare"), MoneyCategory.Other, false)) s.Save.phone.battery = 1f; return false; }, s.Save.phone.battery < 0.99f));
                    BillActions(list, BillType.Phone);
                    break;
                case PoiType.ClothesShop: case PoiType.Mall:
                    list.Add(Service(new LocText("New outfit", "Ținută nouă"), new LocText("Let the shop assistant pick something for you.", "Lasă vânzătoarea să aleagă ceva pentru tine."), 180,
                        () => { if (s.Spend(180, new LocText("Clothes", "Haine"), MoneyCategory.Shopping)) s.NewOutfit(); return false; }));
                    break;
                case PoiType.CarDealer: DealerActions(poi, list); break;
                case PoiType.RealEstate: RealEstateActions(list); break;
                case PoiType.BettingShop:
                    if (s.Dark && !s.Online)
                        foreach (int stake in new[] { 20, 100, 500 })
                        {
                            int st = stake;
                            list.Add(Service(new LocText($"Bet {st} lei on FC Brașov", $"Pariază {st} lei pe FC Brașov"), new LocText("Odds 2.30", "Cotă 2,30"), st, () => { s.Bet(st, 2.3f, 0.4f); return false; }));
                        }
                    else list.Add(Service(new LocText("Closed for renovation", "Închis pentru renovare"), null, 0, () => false, false));
                    break;
                case PoiType.ChopShop:
                    if (s.Dark && s.Crime != null) s.Crime.ChopShopActions(list);
                    break;
            }

            // Courses.
            foreach (var c in Brasov.Sim.Qualifications.Courses)
            {
                if (!CourseProviders.TryGetValue(c.id, out var types) || Array.IndexOf(types, t) < 0) continue;
                var course = c;
                bool has = s.Qualifications.Contains(c.id);
                list.Add(new PoiAction
                {
                    section = SecCourses, label = c.name,
                    detail = has ? new LocText("Completed", "Absolvit") : new LocText($"{c.hours} h · {c.provider.en}", $"{c.hours} ore · {c.provider.ro}"),
                    price = c.cost, enabled = !has,
                    run = () =>
                    {
                        bool ok = s.TakeCourse(course, out var reason);
                        s.Toast(reason, ok ? Ui.Good : Ui.Bad);
                        return false;
                    },
                });
            }

            // Jobs based here.
            foreach (var j in JobCatalog.All)
            {
                if (j.darkOnly && !s.Dark) continue;
                if (!(j.workplacePoi == poi.id || _workplaces.TryGetValue(j.id, out var w) && V2.Distance(w, poi.pos) < 30f)) continue;
                list.Add(JobAction(j));
            }
            return list;
        }

        long PriceAt(ItemDef item, PoiType t)
        {
            float f = 1f;
            if (t == PoiType.NonStop || t == PoiType.GasStation) f = 1.25f;
            else if (t == PoiType.Supermarket || t == PoiType.Market) f = 0.9f;
            else if (t == PoiType.CableCarTop || t == PoiType.Hotel) f = 1.4f;
            return Math.Max(1, (long)Mathf.Round(item.price * f));
        }

        PoiAction JobAction(JobDef j)
        {
            var s = _s;
            bool works = s.JobState.CanWork(j);
            bool onShift = s.JobState.shift != null;
            LocText label = works ? LocText.Concat(new LocText("Start shift: ", "Începe tura: "), j.title) : LocText.Concat(new LocText("Apply: ", "Aplică: "), j.title);
            var detail = new LocText($"{j.employer.en} · {j.Hours} · {j.payPerTask} lei/task", $"{j.employer.ro} · {j.Hours} · {j.payPerTask} lei/sarcină");
            return new PoiAction
            {
                section = SecJobs, label = label, detail = detail, enabled = !onShift || !works,
                run = () =>
                {
                    if (works) return s.Jobs.StartShift(j);
                    bool ok = s.Hire(j, out var reason);
                    s.Toast(reason, ok ? Ui.Good : Ui.Bad);
                    return false;
                },
            };
        }

        static PoiAction Service(LocText label, LocText? detail, long price, Func<bool> run, bool enabled = true) => new PoiAction
        {
            section = SecServices, label = label, detail = detail ?? default(LocText), price = price, run = run, enabled = enabled,
        };

        void HomeActions(List<PoiAction> list)
        {
            var s = _s;
            list.Add(Service(new LocText("Sleep until morning", "Dormi până dimineață"), new LocText("Wake up at 7:00.", "Te trezești la 7:00."), 0, () =>
            {
                float h = s.Time.Hour;
                float hours = h < 7f ? 7f - h : 31f - h;
                s.Rest(Mathf.Clamp(hours, 1f, 12f), 1f, new LocText("Good morning!", "Bună dimineața!"));
                return true;
            }));
            list.Add(Service(new LocText("Take a nap (2 h)", "Trage un pui de somn (2 ore)"), null, 0, () => { s.Rest(2f, 0.9f, new LocText("That helped.", "Asta a ajutat.")); return true; }));
            list.Add(Service(new LocText("Shower", "Duș"), null, 0, () => { s.Save.needs.Shower(); s.Toast(new LocText("Fresh and clean.", "Curat și proaspăt."), Ui.Good); return false; }));
            if (s.Items.Has("paine") && (s.Items.Has("salam") || s.Items.Has("branza_burduf")))
                list.Add(Service(new LocText("Cook a meal", "Gătește ceva"), new LocText("Bread and whatever is in the fridge.", "Pâine și ce mai e prin frigider."), 0, () =>
                {
                    s.Items.Remove("paine");
                    if (!s.Items.Remove("salam")) s.Items.Remove("branza_burduf");
                    s.Items.Add("mancare_gatita", 2);
                    s.SkipTime(40f);
                    s.Toast(new LocText("Cooked two portions.", "Ai gătit două porții."), Ui.Good);
                    return false;
                }));
            if (s.CanSave) list.Add(Service(new LocText("Save the game", "Salvează jocul"), null, 0, () => { s.SaveNow(false); return false; }));
            list.Add(Service(new LocText("Charge the phone", "Încarcă telefonul"), null, 0, () => { s.Save.phone.battery = 1f; return false; }, s.Save.phone.battery < 0.99f));
        }

        void BusActions(PoiSpec poi, List<PoiAction> list)
        {
            var s = _s;
            var here = NearestStop(poi.pos);
            if (here == null) return;
            var reachable = new List<BusStopDef>();
            var lines = new Dictionary<string, string>();
            foreach (var line in BrasovMap.BusLines)
            {
                if (!line.stopIds.Contains(here.id)) continue;
                foreach (var id in line.stopIds)
                {
                    if (id == here.id) continue;
                    var st = BrasovMap.Stop(id);
                    if (st == null || lines.ContainsKey(id)) continue;
                    lines[id] = line.name.Value;
                    reachable.Add(st);
                }
            }
            reachable.Sort((a, b) => V2.Distance(here.position, a.position).CompareTo(V2.Distance(here.position, b.position)));
            bool pass = s.Items.Has("abonament");
            foreach (var st in reachable)
            {
                var stop = st;
                float km = V2.Distance(here.position, st.position) * 1.35f / 1000f;
                float minutes = 6f + km / 18f * 60f;
                list.Add(new PoiAction
                {
                    section = SecTravel,
                    label = new LocText(st.name, st.name),
                    detail = new LocText($"{lines[st.id]} · ~{Mathf.RoundToInt(minutes)} min", $"{lines[st.id]} · ~{Mathf.RoundToInt(minutes)} min"),
                    price = pass ? 0 : 4,
                    run = () =>
                    {
                        if (!pass)
                        {
                            if (s.Items.Has("bilet_autobuz")) s.Items.Remove("bilet_autobuz");
                            else if (!s.Spend(4, new LocText("Bus ticket", "Bilet de autobuz"), MoneyCategory.Transport)) return false;
                        }
                        s.Travel(stop.position, minutes, new LocText(stop.name, stop.name));
                        return true;
                    },
                });
            }
        }

        static BusStopDef NearestStop(V2 p)
        {
            BusStopDef best = null;
            float bd = 60f;
            foreach (var st in BrasovMap.BusStops)
            {
                float d = V2.Distance(st.position, p);
                if (d < bd) { bd = d; best = st; }
            }
            return best;
        }

        void CableCarActions(PoiSpec poi, List<PoiAction> list)
        {
            var s = _s;
            bool up = poi.type == PoiType.CableCarBase;
            var dest = BrasovMap.Landmark(up ? "cablecar_top" : "cablecar_base");
            if (dest == null) return;
            list.Add(new PoiAction
            {
                section = SecTravel,
                label = up ? new LocText("Ride up to Tâmpa", "Urcă pe Tâmpa") : new LocText("Ride down to the city", "Coboară în oraș"),
                detail = new LocText("About 3 minutes, great view.", "Cam 3 minute, priveliște superbă."),
                price = s.Items.Has("bilet_telecabina") ? 0 : 25,
                run = () =>
                {
                    if (s.Items.Has("bilet_telecabina")) s.Items.Remove("bilet_telecabina");
                    else if (!s.Spend(25, new LocText("Cable car", "Telecabină"), MoneyCategory.Transport)) return false;
                    s.Save.needs.mood += 4f;
                    s.Travel(dest.position, 4f, up ? new LocText("Tâmpa, 960 m", "Tâmpa, 960 m") : new LocText("Brașov", "Brașov"));
                    return true;
                },
            });
        }

        void BankActions(List<PoiAction> list)
        {
            var s = _s;
            list.Add(Service(new LocText("Deposit all cash", "Depune tot numerarul"), null, 0, () => { s.Deposit(s.Cash); return false; }, s.Cash > 0));
            foreach (int amount in new[] { 100, 500 })
            {
                int a = amount;
                list.Add(Service(new LocText($"Withdraw {a} lei", $"Retrage {a} lei"), null, 0, () => { s.Withdraw(a); return false; }, s.Bank >= a));
            }
            BillActions(list, BillType.Rent, BillType.Maintenance, BillType.Utilities, BillType.Phone, BillType.Fine, BillType.Hospital, BillType.Loan);
        }

        void BillActions(List<PoiAction> list, params BillType[] types)
        {
            var s = _s;
            foreach (var b in s.Save.wallet.bills)
            {
                if (b.paid || Array.IndexOf(types, b.type) < 0) continue;
                var bill = b;
                bool overdue = s.Time.day > b.dueDay;
                list.Add(new PoiAction
                {
                    section = new LocText("Bills", "Facturi"),
                    label = b.description,
                    detail = overdue ? new LocText("Overdue!", "Restantă!") : new LocText($"Due in {b.dueDay - s.Time.day} days", $"Scadentă în {b.dueDay - s.Time.day} zile"),
                    price = b.amount,
                    run = () => { s.PayBill(bill); return false; },
                });
            }
        }

        void DealerActions(PoiSpec poi, List<PoiAction> list)
        {
            var s = _s;
            foreach (var m in VehicleCatalog.All)
            {
                if (!m.forSale) continue;
                var model = m;
                bool owned = s.Save.ownedVehicles.Contains(m.id);
                list.Add(new PoiAction
                {
                    section = new LocText("Cars", "Mașini"),
                    label = m.name,
                    detail = owned ? new LocText("Owned: deliver it here", "Deținută: adu-o aici") : new LocText($"{m.Spec.enginePower:0} kW · {m.Spec.maxSpeedKmh:0} km/h · {m.Spec.seats} seats", $"{m.Spec.enginePower:0} kW · {m.Spec.maxSpeedKmh:0} km/h · {m.Spec.seats} locuri"),
                    price = owned ? 0 : m.price,
                    run = () => { s.BuyVehicle(model, poi.pos); return true; },
                });
            }
        }

        void RealEstateActions(List<PoiAction> list)
        {
            var s = _s;
            foreach (var r in s.Save.construction)
            {
                if (!r.Finished) continue;
                var rec = r;
                long price = (long)r.pricePerSqm * 52;
                bool mine = s.Save.home == "plot:" + r.plotId;
                var plot = ConstructionPlanner.FindPlot(s.City.plots, r.plotId);
                string where = plot != null ? plot.where.Value : BrasovMap.DistrictNameAt(V2.Zero);
                list.Add(new PoiAction
                {
                    section = new LocText("New apartments", "Apartamente noi"),
                    label = new LocText($"{r.project} · 2 rooms, 52 m²", $"{r.project} · 2 camere, 52 m²"),
                    detail = mine ? new LocText("Your home", "Casa ta") : new LocText($"{where} · {r.developer} · {r.pricePerSqm} lei/m²", $"{where} · {r.developer} · {r.pricePerSqm} lei/m²"),
                    price = mine ? 0 : price, enabled = !mine && !s.Online,
                    run = () => { s.BuyHome(rec, price); return false; },
                });
            }
            if (list.Count == 0 || list[list.Count - 1].section.en != "New apartments")
                list.Add(Service(new LocText("No new apartments on the market yet", "Încă nu sunt apartamente noi pe piață"), new LocText("Check again after the next blocks are finished.", "Revino după ce se termină blocurile noi."), 0, () => false, false));
        }
    }
}
