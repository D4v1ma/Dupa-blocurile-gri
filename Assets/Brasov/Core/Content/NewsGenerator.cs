using System;
using System.Collections.Generic;
using Brasov.Sim;
using Brasov.World;

namespace Brasov.Content
{
    public enum NewsCategory { City, Construction, Weather, Traffic, Transport, Events, Politics, Economy, Sport, Culture, Nature, Crime, Player, Online }

    [Serializable]
    public sealed class NewsItem : IJsonWritable
    {
        public string id;
        public int day;
        public float minute;
        public NewsCategory category;
        public LocText headline;
        public LocText body;
        /// <summary>0 = filler, 1 = normal, 2 = important, 3 = breaking.</summary>
        public int importance;
        public bool darkOnly;
        public bool hasLocation;
        public V2 location;
        public string source;
        public bool read;

        public Dictionary<string, object> ToJson()
        {
            var d = new Dictionary<string, object>
            {
                { "id", id }, { "d", day }, { "m", minute }, { "c", (int)category }, { "h", headline.ToJsonValue() }, { "b", body.ToJsonValue() },
                { "i", importance }, { "src", source ?? "" }, { "r", read },
            };
            if (darkOnly) d["dark"] = true;
            if (hasLocation) d["loc"] = JsonObj.FromV2(location);
            return d;
        }

        public static NewsItem FromJson(object o)
        {
            var j = new JsonObj(o);
            var n = new NewsItem
            {
                id = j.Str("id"), day = j.Int("d"), minute = j.Float("m"), category = (NewsCategory)j.Int("c"),
                headline = LocText.FromJsonValue(j.Raw.TryGetValue("h", out var h) ? h : null),
                body = LocText.FromJsonValue(j.Raw.TryGetValue("b", out var b) ? b : null),
                importance = j.Int("i"), source = j.Str("src"), read = j.Bool("r"), darkOnly = j.Bool("dark"),
            };
            if (j.Has("loc")) { n.hasLocation = true; n.location = j.Vec2("loc"); }
            return n;
        }
    }

    public enum PlayerEventKind { NewJob, Promotion, ShiftMilestone, Rescue, StoryChapter, BoughtHome, BoughtCar, Arrested, Hospitalized, Heroic, OnlineRecord }

    /// <summary>Something the player did that the local press might write about.</summary>
    public struct PlayerEvent
    {
        public PlayerEventKind kind;
        public LocText detail;
        public int amount;
        public bool hasWhere;
        public V2 where;
    }

    /// <summary>Input for the news generator.</summary>
    public sealed class NewsContext
    {
        public int seed;
        public GameTime now;
        public int loginNumber;
        public bool darkContent;
        public string playerName = "";
        public List<ConstructionEvent> construction = new List<ConstructionEvent>();
        public List<NewBuildingRecord> records = new List<NewBuildingRecord>();
        public List<PlayerEvent> playerEvents = new List<PlayerEvent>();
        public List<CrimeReport> playerCrimes = new List<CrimeReport>();
        public bool online;
        public int onlinePlayers;
        public string serverName = "";
    }

    /// <summary>The news app's content: newest first, capped, deduplicated by id.</summary>
    public sealed class NewsFeed : IJsonWritable
    {
        public const int MaxItems = 90;
        public List<NewsItem> items = new List<NewsItem>();
        public int lastDay = int.MinValue;
        public int lastLogin = -1;

        public event Action<NewsItem> Breaking;

        public void Add(IEnumerable<NewsItem> news)
        {
            var ids = new HashSet<string>();
            foreach (var i in items) ids.Add(i.id);
            foreach (var n in news)
            {
                if (n == null || ids.Contains(n.id)) continue;
                ids.Add(n.id);
                items.Add(n);
                if (n.importance >= 3) Breaking?.Invoke(n);
            }
            items.Sort((a, b) =>
            {
                int c = b.day.CompareTo(a.day);
                if (c != 0) return c;
                c = b.importance.CompareTo(a.importance);
                return c != 0 ? c : b.minute.CompareTo(a.minute);
            });
            if (items.Count > MaxItems) items.RemoveRange(MaxItems, items.Count - MaxItems);
        }

        /// <summary>Generates the day's news on a new day and the login news on a new login.</summary>
        public void Refresh(NewsContext ctx)
        {
            if (ctx.loginNumber != lastLogin)
            {
                lastLogin = ctx.loginNumber;
                Add(NewsGenerator.ForLogin(ctx));
            }
            if (ctx.now.day != lastDay)
            {
                // Catch up at most three missed days so a long sleep doesn't flood the feed.
                int from = lastDay == int.MinValue ? ctx.now.day : Math.Max(lastDay + 1, ctx.now.day - 2);
                for (int d = from; d <= ctx.now.day; d++)
                    Add(NewsGenerator.ForDay(ctx, d));
                lastDay = ctx.now.day;
            }
            if (ctx.playerEvents.Count > 0)
            {
                var list = new List<NewsItem>();
                foreach (var e in ctx.playerEvents) list.Add(NewsGenerator.FromPlayerEvent(e, ctx));
                ctx.playerEvents.Clear();
                Add(list);
            }
        }

        public IEnumerable<NewsItem> Visible(bool darkContent)
        {
            foreach (var i in items)
                if (darkContent || !i.darkOnly) yield return i;
        }

        public int Unread(bool darkContent)
        {
            int n = 0;
            foreach (var i in Visible(darkContent)) if (!i.read) n++;
            return n;
        }

        public Dictionary<string, object> ToJson()
        {
            var l = new List<object>();
            foreach (var i in items) l.Add(i.ToJson());
            return new Dictionary<string, object> { { "items", l }, { "lastDay", lastDay }, { "lastLogin", lastLogin } };
        }

        public static NewsFeed FromJson(object o)
        {
            var j = new JsonObj(o);
            var f = new NewsFeed { lastDay = j.Int("lastDay", int.MinValue), lastLogin = j.Int("lastLogin", -1) };
            foreach (var e in j.Arr("items")) f.items.Add(NewsItem.FromJson(e));
            return f;
        }
    }

    /// <summary>
    /// Writes the local news: construction on every login, the weather, traffic, city events,
    /// (fictional) politics and sport, nature, and — only with dark content on — crime.
    /// Everything is deterministic for a (seed, day) so all players on a server read the same paper.
    /// </summary>
    public static class NewsGenerator
    {
        public const string Paper = "Ecoul Bârsei";
        public const string Radio = "Radio Tâmpa";
        public const string Community = "Vocea Răcădăului";
        public const string OldTownBlog = "Gazeta de Șchei";

        static LocText L(string en, string ro) => new LocText(en, ro);

        static LocText Pick(Rng rng, params (string en, string ro)[] t)
        {
            var x = t[rng.Range(0, t.Length)];
            return new LocText(x.en, x.ro);
        }

        static readonly string[] MainStreets =
        {
            "calea_bucuresti", "bd_15nov", "bd_eroilor", "bd_victoriei", "str_lunga", "bd_saturn", "str_harmanului", "str_zizinului",
            "calea_feldioarei", "bd_garii", "str_turnului", "calea_fagarasului", "str_iuliu_maniu", "str_carpatilor", "bd_grivitei", "str_13dec", "bd_vlahuta",
        };

        static string Street(Rng rng)
        {
            string id = rng.Pick(MainStreets);
            foreach (var r in BrasovMap.Roads) if (r.id == id) return r.name;
            return "Calea București";
        }

        static string ResidentialDistrict(Rng rng) => rng.Pick("Răcădău", "Astra", "Noua", "Tractorul", "Florilor", "Gemenii", "Bartolomeu", "Valea Cetății", "Triaj", "Coresi", "Stupini", "Șchei");

        static string DistrictName(string id)
        {
            foreach (var d in BrasovMap.Districts) if (d.id == id) return d.name;
            return "Brașov";
        }

        static NewsItem Item(string id, int day, float minute, NewsCategory c, LocText h, LocText b, int imp, string source)
        {
            return new NewsItem { id = id, day = day, minute = minute, category = c, headline = h, body = b, importance = imp, source = source };
        }

        // ------------------------------------------------------------------------------------------------
        // Login news: the city changed while you were away.
        // ------------------------------------------------------------------------------------------------

        public static List<NewsItem> ForLogin(NewsContext ctx)
        {
            var list = new List<NewsItem>();
            int day = ctx.now.day;
            int progressed = 0;
            foreach (var e in ctx.construction)
            {
                if (e.record == null) continue;
                if (e.kind == ConstructionEventKind.Progressed) { progressed++; continue; }
                var n = ConstructionNews(e, ctx, day);
                if (n != null) list.Add(n);
            }
            if (progressed > 0)
            {
                var rng = new Rng((int)Rng.Hash(ctx.seed, ctx.loginNumber, 0x9C1));
                var h = progressed == 1
                    ? L("Works continue at a building site in the city", "Lucrările continuă pe un șantier din oraș")
                    : L($"Cranes everywhere: works continue at {progressed} sites", $"Macarale peste tot: lucrările continuă pe {progressed} șantiere");
                var b = Pick(rng,
                    ("Residents complain about dust and concrete mixers at 7 in the morning.", "Locuitorii se plâng de praf și de betoniere la 7 dimineața."),
                    ("Developers promise everything will be finished 'by the end of the year'. They did not say which year.", "Dezvoltatorii promit că totul va fi gata „până la sfârșitul anului”. N-au spus care an."),
                    ("Traffic is narrowed to one lane next to several sites.", "Traficul e restricționat pe o bandă lângă mai multe șantiere."));
                list.Add(Item($"cp{ctx.loginNumber}", day, 420f, NewsCategory.Construction, h, b, 0, Community));
            }

            // Real-estate prices follow what is being built.
            if (ctx.records != null && ctx.records.Count > 0 && ctx.loginNumber % 3 == 0)
            {
                long sum = 0;
                foreach (var r in ctx.records) sum += r.pricePerSqm;
                int avg = (int)(sum / ctx.records.Count);
                avg = (avg + 50) / 100 * 100;
                list.Add(Item($"re{ctx.loginNumber}", day, 600f, NewsCategory.Economy,
                    L($"New apartments now average {Loc.Euro(avg)} per square metre", $"Apartamentele noi au ajuns la {Loc.Euro(avg)} pe metru pătrat, în medie"),
                    L($"There are {ctx.records.Count} new residential projects in the city. Agents say demand from people working remotely and from returning emigrants is still strong.",
                      $"Sunt {ctx.records.Count} proiecte rezidențiale noi în oraș. Agenții spun că cererea celor care lucrează de acasă și a celor întorși din străinătate e încă mare."),
                    1, Paper));
            }

            if (ctx.online && ctx.onlinePlayers > 1)
                list.Add(Item($"on{ctx.loginNumber}", day, ctx.now.minute, NewsCategory.Online,
                    L($"{ctx.onlinePlayers} people are working in the city right now", $"{ctx.onlinePlayers} oameni lucrează acum în oraș"),
                    L($"Server \"{ctx.serverName}\": couriers, drivers and baristas are all online. Call someone!", $"Serverul „{ctx.serverName}”: curieri, șoferi și bariste sunt toți online. Sună pe cineva!"),
                    0, Radio));
            return list;
        }

        static NewsItem ConstructionNews(ConstructionEvent e, NewsContext ctx, int day)
        {
            var r = e.record;
            var where = e.plot != null ? e.plot.where : L("somewhere in the city", "undeva în oraș");
            var rng = new Rng((int)Rng.Hash(ctx.seed, r.plotId, ctx.loginNumber * 4 + (int)e.kind));
            var args = new (string, LocText)[]
            {
                ("project", r.project ?? ""), ("dev", r.developer ?? ""), ("where", where), ("floors", r.floors.ToString()), ("price", Loc.Euro(r.pricePerSqm)),
            };
            LocText h, b;
            bool pavilion = r.style == BuildingStyle.ShopPavilion, church = r.style == BuildingStyle.Church;
            switch (e.kind)
            {
                case ConstructionEventKind.Started:
                    if (church)
                    {
                        h = L("A new church is being built {where}", "Se construiește o biserică nouă {where}");
                        b = L("Neighbours were surprised one morning by the foundation. The parish says donations are welcome.",
                              "Vecinii au fost surprinși într-o dimineață de fundație. Parohia spune că donațiile sunt binevenite.");
                    }
                    else if (pavilion)
                    {
                        h = L("\"{project}\" is moving in {where}", "„{project}” se mută {where}");
                        b = Pick(rng,
                            ("A single-storey pavilion is going up. Locals had hoped for a park.", "Se ridică un pavilion cu un singur nivel. Localnicii speraseră la un parc."),
                            ("The city approved the pavilion in a single afternoon.", "Primăria a aprobat pavilionul într-o singură după-amiază."));
                    }
                    else
                    {
                        h = Pick(rng,
                            ("Works begin on \"{project}\" {where}", "Au început lucrările la „{project}” {where}"),
                            ("{dev} breaks ground {where}", "{dev} a început un șantier {where}"),
                            ("Another block: \"{project}\" rises {where}", "Încă un bloc: „{project}” se ridică {where}"));
                        b = Pick(rng,
                            ("{dev} promises {floors} storeys of \"premium apartments\" from {price}/m². Neighbours are not impressed.",
                             "{dev} promite {floors} etaje de „apartamente premium” de la {price}/mp. Vecinii nu sunt impresionați."),
                            ("The {floors}-storey building comes with \"a view of Tâmpa\" — at least from the top floor. Prices start at {price}/m².",
                             "Blocul de {floors} etaje vine cu „vedere spre Tâmpa” — măcar de la ultimul etaj. Prețurile pornesc de la {price}/mp."),
                            ("Residents found out about the {floors}-storey project from the fence banner. The permit was issued last month.",
                             "Locatarii au aflat de proiectul de {floors} etaje de pe bannerul de pe gard. Autorizația a fost emisă luna trecută."));
                    }
                    return Item($"cs{ctx.loginNumber}_{r.plotId}", day, 480f + rng.Range(0, 200), NewsCategory.Construction, h.Format(args), b.Format(args), 1, rng.Chance(0.5f) ? Paper : Community)
                        .At(e.plot);

                case ConstructionEventKind.Completed:
                    if (pavilion)
                    {
                        h = L("\"{project}\" opens {where}", "S-a deschis „{project}” {where}");
                        b = L("Opening day brought a queue, balloons and a man selling covrigi outside.", "Ziua deschiderii a adus o coadă, baloane și un domn care vindea covrigi la intrare.");
                    }
                    else if (church)
                    {
                        h = L("New church consecrated {where}", "Biserica nouă a fost sfințită {where}");
                        b = L("Hundreds attended the consecration service.", "Sute de oameni au participat la slujba de sfințire.");
                    }
                    else
                    {
                        h = Pick(rng,
                            ("\"{project}\" is finished {where}", "„{project}” e gata {where}"),
                            ("First families move into \"{project}\"", "Primele familii s-au mutat în „{project}”"));
                        b = Pick(rng,
                            ("The {floors}-storey block by {dev} is complete. Apartments sold for around {price}/m²; parking spaces are extra.",
                             "Blocul de {floors} etaje construit de {dev} e gata. Apartamentele s-au vândut cu aproximativ {price}/mp; locurile de parcare se plătesc separat."),
                            ("{dev} says 90% of the apartments were sold before the facade was painted.",
                             "{dev} spune că 90% din apartamente s-au vândut înainte să fie vopsită fațada."));
                    }
                    return Item($"cc{ctx.loginNumber}_{r.plotId}", day, 540f + rng.Range(0, 200), NewsCategory.Construction, h.Format(args), b.Format(args), 2, Paper).At(e.plot);

                case ConstructionEventKind.Demolished:
                    h = L("Old garages demolished to make room for \"{project}\"", "Garajele vechi, demolate pentru „{project}”");
                    b = L("Owners of the metal garages received a notice last month. Some of them are still looking for their pickled cabbage barrels.",
                          "Proprietarii garajelor metalice au primit o notificare luna trecută. Unii încă își caută butoaiele cu varză murată.");
                    return Item($"cd{ctx.loginNumber}_{r.plotId}", day, 500f, NewsCategory.Construction, h.Format(args), b.Format(args), 1, Community).At(e.plot);
            }
            return null;
        }

        static NewsItem At(this NewsItem n, ConstructionPlot p)
        {
            if (n != null && p != null) { n.hasLocation = true; n.location = p.box.center; }
            return n;
        }

        // ------------------------------------------------------------------------------------------------
        // Daily news.
        // ------------------------------------------------------------------------------------------------

        public static List<NewsItem> ForDay(NewsContext ctx, int day)
        {
            var list = new List<NewsItem>();
            var date = GameTime.Epoch.AddDays(day);
            var rng = new Rng((int)Rng.Hash(ctx.seed, day, 0x4E55));

            list.Add(WeatherNews(ctx.seed, day, rng));

            foreach (var ev in CityCalendar.EventsOn(date))
            {
                if (ev.id == "holiday" || ev.id == "football") continue;
                int imp = ev.crowd >= 0.9f ? 2 : 1;
                var b = ev.description;
                if (ev.closesStreets) b = LocText.Concat(b, L(" Streets around it are closed to traffic.", " Străzile din jur sunt închise traficului."));
                list.Add(Item($"ev{day}_{ev.id}", day, 360f, NewsCategory.Events, ev.name, b, imp, Radio).WithPlace(ev));
            }
            var tomorrow = CityCalendar.EventsOn(date.AddDays(1));
            foreach (var ev in tomorrow)
                if (ev.crowd >= 0.9f && !ContainsEvent(CityCalendar.EventsOn(date), ev.id))
                    list.Add(Item($"evt{day}_{ev.id}", day, 1000f, NewsCategory.Events,
                        LocText.Concat(L("Tomorrow: ", "Mâine: "), ev.name), ev.description, 1, Radio).WithPlace(ev));

            if (CityCalendar.HolidayName(date, out var hol))
                list.Add(Item($"hol{day}", day, 300f, NewsCategory.City,
                    LocText.Concat(L("Public holiday: ", "Zi liberă: "), hol),
                    L("Banks and offices are closed. Shops in the malls are open; the bus runs on the Sunday timetable.",
                      "Băncile și birourile sunt închise. Magazinele din mall-uri sunt deschise; autobuzele circulă după programul de duminică."),
                    1, Radio));

            if (rng.Chance(0.85f)) list.Add(TrafficNews(day, date, rng));
            if (rng.Chance(0.4f)) list.Add(TransportNews(day, date, rng));
            int fillers = 2 + (rng.Chance(0.5f) ? 1 : 0);
            for (int i = 0; i < fillers; i++) list.Add(CityNews(day, date, rng, i));
            if (rng.Chance(0.5f)) list.Add(NatureNews(ctx.seed, day, date, rng));
            if (rng.Chance(0.35f)) list.Add(PoliticsNews(day, rng));
            if (rng.Chance(0.4f)) list.Add(EconomyNews(day, date, rng));
            var sport = SportNews(ctx.seed, day, date, rng);
            if (sport != null) list.Add(sport);
            if (rng.Chance(0.3f)) list.Add(CultureNews(day, date, rng));

            if (ctx.darkContent)
            {
                // Yesterday's crimes make today's paper.
                int k = 0;
                foreach (var r in GangWorld.DailyReports(ctx.seed, day - 1)) list.Add(CrimeNews(r, day, k++));
                foreach (var r in ctx.playerCrimes)
                    if (r.day == day - 1) list.Add(CrimeNews(r, day, k++));
            }
            list.RemoveAll(n => n == null);
            return list;
        }

        static bool ContainsEvent(List<CityEvent> evs, string id)
        {
            foreach (var e in evs) if (e.id == id) return true;
            return false;
        }

        static NewsItem WithPlace(this NewsItem n, CityEvent ev)
        {
            if (ev.landmarkId != null) { n.hasLocation = true; n.location = ev.Position; }
            return n;
        }

        static NewsItem WeatherNews(int seed, int day, Rng rng)
        {
            var w = WeatherModel.ForDay(seed, day);
            int mn = (int)Math.Round(w.minTemp), mx = (int)Math.Round(w.maxTemp);
            var main = Worst(w.morning, w.afternoon, w.evening);
            int imp = 1;
            LocText h, b;
            switch (main)
            {
                case WeatherKind.Blizzard:
                    h = L("Orange warning: blizzard over Brașov", "Cod portocaliu: viscol la Brașov");
                    b = L($"Heavy snow and strong wind, {mn}…{mx} °C. The road to Poiana Brașov may close; snow ploughs are out all night.",
                          $"Ninsori abundente și vânt puternic, între {mn} și {mx} °C. Drumul spre Poiana Brașov s-ar putea închide; utilajele de deszăpezire ies toată noaptea.");
                    imp = 3; break;
                case WeatherKind.Snow:
                    h = L("Snow in Brașov today", "Ninge la Brașov");
                    b = L($"Snowfall expected, temperatures between {mn} and {mx} °C. Drive carefully on the hills of Răcădău and Valea Cetății.",
                          $"Sunt așteptate ninsori, temperaturi între {mn} și {mx} °C. Atenție pe pantele din Răcădău și Valea Cetății.");
                    imp = 2; break;
                case WeatherKind.Thunderstorm:
                    h = L("Yellow warning: thunderstorms this afternoon", "Cod galben: furtuni în această după-amiază");
                    b = L($"Up to {mx} °C, then hail and strong gusts. Hikers on Tâmpa and Postăvarul should come down before 2 PM.",
                          $"Până la {mx} °C, apoi grindină și rafale puternice. Turiștii de pe Tâmpa și Postăvarul ar trebui să coboare înainte de ora 14.");
                    imp = 2; break;
                case WeatherKind.Rain:
                    h = L("A rainy day ahead", "O zi ploioasă");
                    b = L($"Rain for most of the day, {mn}…{mx} °C. Take an umbrella and expect slower traffic.",
                          $"Plouă aproape toată ziua, între {mn} și {mx} °C. Luați umbrela și așteptați-vă la trafic lent.");
                    break;
                case WeatherKind.Drizzle:
                    h = L("Grey and drizzly", "Cenușiu și burniță");
                    b = L($"Light drizzle on and off, {mn}…{mx} °C.", $"Burniță din când în când, între {mn} și {mx} °C.");
                    break;
                case WeatherKind.Fog:
                    h = L("Fog in the Bârsa depression", "Ceață în Depresiunea Bârsei");
                    b = L($"Thick fog in the morning, typical of the temperature inversion over the city. Flights at Ghimbav may be delayed. {mn}…{mx} °C.",
                          $"Ceață densă dimineața, tipică inversiunii termice de deasupra orașului. Zborurile de la Ghimbav pot avea întârzieri. Între {mn} și {mx} °C.");
                    break;
                default:
                    if (mx >= 31)
                    {
                        h = L($"Heat wave: {mx} °C in Brașov", $"Caniculă: {mx} °C la Brașov");
                        b = L("Yellow heat warning. Locals escape to Poiana Brașov and the shade of Tâmpa.", "Cod galben de caniculă. Brașovenii fug în Poiana Brașov și la umbra Tâmpei.");
                        imp = 2;
                    }
                    else if (mn <= -15)
                    {
                        h = L($"Freezing night: {mn} °C", $"Ger de crapă pietrele: {mn} °C");
                        b = L("Brașov is once again one of the coldest cities in the country this morning.", "Brașovul e din nou printre cele mai reci orașe din țară în această dimineață.");
                        imp = 2;
                    }
                    else
                    {
                        h = main == WeatherKind.Clear ? L("Sunny day in Brașov", "Zi însorită la Brașov") : L("Mild weather today", "Vreme blândă astăzi");
                        b = L($"Between {mn} and {mx} °C. " + (main == WeatherKind.Clear ? "Perfect for a walk up Tâmpa." : "Clouds come and go over Postăvarul."),
                              $"Între {mn} și {mx} °C. " + (main == WeatherKind.Clear ? "Perfect pentru o plimbare pe Tâmpa." : "Norii vin și pleacă peste Postăvarul."));
                    }
                    break;
            }
            float cover = WeatherModel.SnowCover(seed, day);
            if (CityCalendar.SkiSeason(GameTime.Epoch.AddDays(day), cover))
                b = LocText.Concat(b, L(" All slopes in Poiana Brașov are open.", " Toate pârtiile din Poiana Brașov sunt deschise."));
            return Item($"w{day}", day, 330f, NewsCategory.Weather, h, b, imp, Radio);
        }

        static WeatherKind Worst(params WeatherKind[] k)
        {
            int Rank(WeatherKind w) => w switch
            {
                WeatherKind.Blizzard => 9, WeatherKind.Thunderstorm => 8, WeatherKind.Snow => 7, WeatherKind.Rain => 6, WeatherKind.Fog => 5,
                WeatherKind.Drizzle => 4, WeatherKind.Overcast => 2, WeatherKind.PartlyCloudy => 1, _ => 0,
            };
            var best = k[0];
            foreach (var w in k) if (Rank(w) > Rank(best)) best = w;
            return best;
        }

        static NewsItem TrafficNews(int day, DateTime date, Rng rng)
        {
            string st = Street(rng);
            var a = new (string, LocText)[] { ("street", st), ("district", ResidentialDistrict(rng)) };
            LocText h, b;
            bool weekendRush = date.DayOfWeek == DayOfWeek.Friday || date.DayOfWeek == DayOfWeek.Sunday;
            if (weekendRush && rng.Chance(0.5f))
            {
                h = date.DayOfWeek == DayOfWeek.Friday
                    ? L("Bucharest weekenders queue on DN1 into Brașov", "Bucureștenii stau la coadă pe DN1 spre Brașov")
                    : L("Long queues on DN1 as weekenders head back to Bucharest", "Cozi lungi pe DN1, bucureștenii se întorc acasă");
                b = L("Expect a crawl on Calea București from the city exit to Timiș-Triaj. Locals: take the bus.",
                      "Se circulă bară la bară pe Calea București, de la ieșirea din oraș până la Timiș-Triaj. Brașovenii: luați autobuzul.");
                return Item($"t{day}", day, 450f, NewsCategory.Traffic, h, b, 1, Radio);
            }
            int k = rng.Range(0, 8);
            switch (k)
            {
                case 0:
                    h = L("Road works on {street}: one lane closed", "Lucrări pe {street}: o bandă închisă");
                    b = L("The water company is replacing pipes. Works are scheduled to last two weeks.", "Compania de apă schimbă conductele. Lucrările ar trebui să dureze două săptămâni."); break;
                case 1:
                    h = L("{street} repaved — again", "{street}, asfaltată din nou");
                    b = L("The asphalt laid last autumn is being replaced. Drivers have questions.", "Asfaltul turnat toamna trecută e înlocuit. Șoferii au întrebări."); break;
                case 2:
                    h = L("Fender bender blocks {street} at rush hour", "Tamponare pe {street} la ora de vârf");
                    b = L("No one was hurt, but traffic backed up for half an hour.", "Nimeni n-a fost rănit, dar traficul s-a blocat o jumătate de oră."); break;
                case 3:
                    h = L("Speed checks on {street} this week", "Radar pe {street} săptămâna aceasta");
                    b = L("Traffic police will be measuring speed day and night.", "Poliția rutieră va măsura viteza zi și noapte."); break;
                case 4:
                    h = L("New traffic lights on {street}", "Semafoare noi pe {street}");
                    b = L("The 'smart' lights will adapt to traffic, the city says. Drivers will judge.", "Semafoarele „inteligente” se vor adapta traficului, spune primăria. Șoferii vor judeca."); break;
                case 5:
                    h = L("Parking war in {district}: residents ask for more spaces", "Război pe locurile de parcare în {district}");
                    b = L("There are three cars for every parking space between the blocks, a residents' association says.", "Sunt trei mașini pentru fiecare loc de parcare dintre blocuri, spune o asociație de proprietari."); break;
                case 6:
                    h = L("Potholes multiply on {street}", "Gropile se înmulțesc pe {street}");
                    b = L("After the frost, readers sent us photos of craters 'deep enough to keep fish in'.", "După îngheț, cititorii ne-au trimis poze cu cratere „în care poți ține pești”."); break;
                default:
                    h = L("Traffic is flowing normally across the city", "Trafic normal în tot orașul");
                    b = L("No major incidents reported. Busiest spot: the Coresi roundabout.", "Nu sunt raportate incidente majore. Cel mai aglomerat punct: sensul giratoriu de la Coresi."); break;
            }
            return Item($"t{day}", day, 450f, NewsCategory.Traffic, h.Format(a), b.Format(a), 1, Radio);
        }

        static NewsItem TransportNews(int day, DateTime date, Rng rng)
        {
            int k = rng.Range(0, 7);
            LocText h, b;
            switch (k)
            {
                case 0:
                    h = L("More electric buses arrive at the depot", "Încă autobuze electrice au ajuns la autobază");
                    b = L("The new buses will run first on line 4, Livada Poștei – Railway Station.", "Autobuzele noi vor circula mai întâi pe linia 4, Livada Poștei – Gară."); break;
                case 1:
                    h = L("Tâmpa cable car closed for maintenance", "Telecabina de pe Tâmpa, închisă pentru revizie");
                    b = L("The cabins are inspected twice a year. Hikers can still take the serpentine path.", "Cabinele sunt verificate de două ori pe an. Turiștii pot urca în continuare pe serpentine."); break;
                case 2:
                    h = L("New flight route from Brașov-Ghimbav airport", "Rută aeriană nouă de pe Aeroportul Brașov-Ghimbav");
                    b = L("Passenger numbers keep growing at the young airport west of the city.", "Numărul pasagerilor continuă să crească pe tânărul aeroport din vestul orașului."); break;
                case 3:
                    h = L("Trains to Bucharest delayed by up to 40 minutes", "Trenurile spre București, cu întârzieri de până la 40 de minute");
                    b = L("Works on the line in the Prahova Valley. Check the board at the station.", "Lucrări pe linie în Valea Prahovei. Verificați tabela din gară."); break;
                case 4:
                    h = L("Line 20 to Poiana Brașov runs more often", "Linia 20 spre Poiana Brașov circulă mai des");
                    b = date.Month == 12 || date.Month <= 3
                        ? L("Ski season timetable: a bus every 15 minutes at weekends.", "Program de sezon de schi: un autobuz la 15 minute în weekend.")
                        : L("Summer timetable for hikers and cyclists.", "Program de vară pentru drumeți și bicicliști."); break;
                case 5:
                    h = L("Public transport ticket goes digital", "Biletul de autobuz devine digital");
                    b = L("Passengers can now pay by card or phone at the validators.", "Călătorii pot plăti acum cu cardul sau cu telefonul la validatoare."); break;
                default:
                    h = L("Bike lane extended along the old city walls", "Pista de biciclete, prelungită pe lângă zidurile cetății");
                    b = L("Cyclists can now ride from Livada Poștei to Răcădău without leaving the lane. Almost.", "Bicicliștii pot merge acum de la Livada Poștei la Răcădău fără să iasă de pe pistă. Aproape."); break;
            }
            return Item($"tr{day}", day, 500f, NewsCategory.Transport, h, b, 0, Paper);
        }

        static NewsItem CityNews(int day, DateTime date, Rng rng, int slot)
        {
            var a = new (string, LocText)[] { ("district", ResidentialDistrict(rng)), ("street", Street(rng)) };
            bool winter = date.Month == 12 || date.Month <= 2;
            bool summer = date.Month >= 6 && date.Month <= 8;
            var pool = new List<(string en, string ro, string ben, string bro)>
            {
                ("No hot water in part of {district} until Thursday", "Fără apă caldă într-o parte din {district} până joi",
                 "The district heating company is repairing a pipe. Residents are boiling water on the stove, like in the old days.",
                 "Compania de termoficare repară o conductă. Locatarii încălzesc apa pe aragaz, ca pe vremuri."),
                ("Rope Street tourists set a new selfie record", "Turiștii de pe Strada Sforii au stabilit un nou record de selfie-uri",
                 "The narrowest street in the city saw a queue of 200 people on Saturday.", "Cea mai îngustă stradă din oraș a avut sâmbătă o coadă de 200 de oameni."),
                ("City plants 300 linden trees", "Primăria plantează 300 de tei",
                 "The new trees go along {street} and in the parks of {district}.", "Copacii noi vor fi plantați pe {street} și în parcurile din {district}."),
                ("Residents' association elects a new administrator after a four-hour meeting", "Asociația de proprietari și-a ales un nou administrator după o ședință de patru ore",
                 "The main topic was, as always, who pays for the lift.", "Subiectul principal a fost, ca de obicei, cine plătește liftul."),
                ("The BRAȘOV letters on Tâmpa get new lights", "Literele BRAȘOV de pe Tâmpa primesc lumini noi",
                 "The LEDs will be visible from every part of the city.", "Becurile LED vor putea fi văzute din orice colț al orașului."),
                ("Stray dog shelter looks for volunteers", "Adăpostul de câini caută voluntari",
                 "Walking a dog on Saturday morning counts as volunteering.", "O plimbare cu un câine sâmbătă dimineața contează ca voluntariat."),
                ("Old playground in {district} gets new swings", "Locul de joacă vechi din {district} primește leagăne noi",
                 "Parents say it was about time; the old ones were installed in 1984.", "Părinții spun că era și timpul; cele vechi fuseseră montate în 1984."),
                ("Recycling bins arrive in every block courtyard", "Pubele de reciclare în fiecare curte de bloc",
                 "Yellow for plastic, blue for paper, green for glass. Grandparents are already explaining it to everyone.",
                 "Galben pentru plastic, albastru pentru hârtie, verde pentru sticlă. Bunicii le explică deja tuturor."),
                ("Tourists from all over the world in the old town", "Turiști din toată lumea în centrul vechi",
                 "Hotels in the old town report almost full occupancy.", "Hotelurile din centrul vechi raportează un grad de ocupare aproape complet."),
                ("Free medical checks at the Civic Centre this weekend", "Consultații medicale gratuite la Centrul Civic în acest weekend",
                 "Blood pressure, blood sugar and advice from volunteer doctors.", "Tensiune, glicemie și sfaturi de la medici voluntari."),
                ("Lift in a ten-storey block on {street} stuck for a week", "Liftul unui bloc cu zece etaje de pe {street}, blocat de o săptămână",
                 "Residents of the tenth floor are getting very fit.", "Locatarii de la etajul zece sunt într-o formă fizică excelentă."),
            };
            if (winter)
            {
                pool.Add(("Snow ploughs work through the night", "Plugurile de zăpadă au lucrat toată noaptea",
                    "Residents of {district} say their street was forgotten again.", "Locuitorii din {district} spun că strada lor a fost uitată din nou."));
                pool.Add(("Christmas lights switched on in the city centre", "S-au aprins luminițele de Crăciun în centru",
                    "Over two kilometres of lights hang between the old town and the Civic Centre.", "Peste doi kilometri de instalații luminoase atârnă între centrul vechi și Centrul Civic."));
                pool.Add(("Ice rink opens in the old town", "S-a deschis patinoarul din centrul vechi",
                    "Skates can be rented at the entrance.", "Patinele se pot închiria la intrare."));
            }
            if (summer)
            {
                pool.Add(("Fountains switched on in the Civic Centre", "Fântânile din Centrul Civic au pornit",
                    "Children and dogs approve.", "Copiii și câinii aprobă."));
                pool.Add(("Open-air cinema in the old town", "Cinema în aer liber în centrul vechi",
                    "Films every evening at 21:30, bring a blanket.", "Filme în fiecare seară la 21:30, aduceți o pătură."));
            }
            var t = pool[rng.Range(0, pool.Count)];
            return Item($"c{day}_{slot}", day, 540f + slot * 70f, NewsCategory.City, L(t.en, t.ro).Format(a), L(t.ben, t.bro).Format(a), 0,
                slot == 0 ? Paper : rng.Chance(0.5f) ? Community : OldTownBlog);
        }

        static NewsItem NatureNews(int seed, int day, DateTime date, Rng rng)
        {
            string district = rng.Pick("Răcădău", "Valea Cetății", "Noua", "Dârste", "Șchei", "Poiana Brașov", "Tâmpa");
            bool bearSeason = date.Month >= 3 && date.Month <= 11;
            if (bearSeason && rng.Chance(0.6f))
                return Item($"n{day}", day, 380f, NewsCategory.Nature,
                    L($"RO-ALERT: bear spotted in {district}", $"RO-ALERT: urs semnalat în {district}"),
                    L("A brown bear was seen going through the rubbish bins at night. Keep your distance, do not feed it, call 112.",
                      "Un urs brun a fost văzut răscolind tomberoanele noaptea. Păstrați distanța, nu-l hrăniți, sunați la 112."),
                    2, Radio).AtPos(BearPlace(district));
            int k = rng.Range(0, 4);
            switch (k)
            {
                case 0:
                    return Item($"n{day}", day, 380f, NewsCategory.Nature,
                        L("Salvamont: keep to marked trails on Postăvarul", "Salvamont: rămâneți pe traseele marcate pe Postăvarul"),
                        L("Rescuers brought down two lost hikers last night.", "Salvamontiștii au coborât aseară doi turiști rătăciți."), 1, Radio);
                case 1:
                    return Item($"n{day}", day, 380f, NewsCategory.Nature,
                        date.Month >= 8 && date.Month <= 10 ? L("Mushroom season in the forests around Brașov", "Sezonul ciupercilor în pădurile din jurul Brașovului")
                                                             : L("Wild boar seen near the Noua lake", "Mistreți văzuți lângă lacul Noua"),
                        L("Foresters remind everyone that the forest is their home first.", "Pădurarii le amintesc tuturor că pădurea e mai întâi casa lor."), 0, Paper);
                case 2:
                    return Item($"n{day}", day, 380f, NewsCategory.Nature,
                        L("Air quality is good today", "Calitatea aerului e bună azi"),
                        L("The mountains around the city keep the air clean — except during morning inversions.", "Munții din jur țin aerul curat — mai puțin în diminețile cu inversiune termică."), 0, Paper);
                default:
                    return Item($"n{day}", day, 380f, NewsCategory.Nature,
                        L("Chamois seen on the cliffs of Tâmpa", "Capre negre văzute pe stâncile Tâmpei"),
                        L("Rare visitors on the city's own mountain.", "Oaspeți rari pe muntele orașului."), 0, OldTownBlog);
            }
        }

        static V2 BearPlace(string name)
        {
            switch (name)
            {
                case "Răcădău": return new V2(1600, -900);
                case "Valea Cetății": return new V2(2000, -500);
                case "Noua": case "Dârste": return new V2(3200, -300);
                case "Șchei": return new V2(-700, -800);
                case "Poiana Brașov": return new V2(-1700, -3100);
                default: return new V2(450, -350);
            }
        }

        static NewsItem AtPos(this NewsItem n, V2 p) { n.hasLocation = true; n.location = p; return n; }

        static readonly (string en, string ro)[] Councillors =
        {
            ("councillor Marin Dobre", "consilierul local Marin Dobre"), ("councillor Elena Mureșan", "consiliera locală Elena Mureșan"),
            ("councillor Tudor Bratu", "consilierul local Tudor Bratu"), ("councillor Ana Szabo", "consiliera locală Ana Szabo"),
        };

        static NewsItem PoliticsNews(int day, Rng rng)
        {
            var c = rng.Pick(Councillors);
            var a = new (string, LocText)[] { ("who", L(c.en, c.ro)), ("district", ResidentialDistrict(rng)) };
            var t = rng.Pick(new[]
            {
                ("City council approves budget for the ring road, again", "Consiliul local aprobă din nou bugetul pentru centură",
                 "Construction is expected to start 'soon'. {who} called it 'a historic day', as he did last year.",
                 "Construcția ar urma să înceapă „în curând”. {who} a numit-o „o zi istorică”, la fel ca anul trecut."),
                ("Heated debate over new buildings on green spaces", "Dezbatere aprinsă despre blocurile noi de pe spațiile verzi",
                 "{who} asked for a moratorium on construction in {district}. The proposal was postponed.",
                 "{who} a cerut un moratoriu pe construcțiile din {district}. Propunerea a fost amânată."),
                ("Council votes for underground parking near the old town", "Consiliul votează o parcare subterană lângă centrul vechi",
                 "The project would add 500 spaces. Archaeologists expect to find medieval walls.",
                 "Proiectul ar adăuga 500 de locuri. Arheologii se așteaptă să găsească ziduri medievale."),
                ("Public consultation on the new urban plan", "Consultare publică pe noul plan urbanistic",
                 "Residents can send suggestions until the end of the month. Last time, 14 people did.",
                 "Locuitorii pot trimite propuneri până la sfârșitul lunii. Data trecută au făcut-o 14 oameni."),
                ("Mayor's office promises new parking spaces in {district}", "Primăria promite locuri de parcare noi în {district}",
                 "The spaces will be drawn on a former green area. {who} voted against.",
                 "Locurile vor fi trasate pe un fost spațiu verde. {who} a votat împotrivă."),
            });
            return Item($"p{day}", day, 720f, NewsCategory.Politics, L(t.Item1, t.Item2).Format(a), L(t.Item3, t.Item4).Format(a), 1, Paper);
        }

        static NewsItem EconomyNews(int day, DateTime date, Rng rng)
        {
            int k = rng.Range(0, 6);
            LocText h, b;
            switch (k)
            {
                case 0:
                    h = L("Bearing factory hires 120 workers", "Fabrica de rulmenți angajează 120 de muncitori");
                    b = L("Three shifts, transport included. Apply at the factory gate in the western industrial area.", "Trei schimburi, cu transport asigurat. Înscrieri la poarta fabricii din zona industrială de vest."); break;
                case 1:
                    h = L("Aircraft hangar at Ghimbav looks for technicians", "Hangarul de avioane de la Ghimbav caută tehnicieni");
                    b = L("Training is provided for electricians and mechanics.", "Electricienii și mecanicii pot fi calificați la locul de muncă."); break;
                case 2:
                    h = L("IT salaries in Brașov keep rising", "Salariile din IT continuă să crească la Brașov");
                    b = L("Companies in Coresi say they can't find enough developers.", "Firmele din Coresi spun că nu găsesc destui programatori."); break;
                case 3:
                    h = L("Fuel prices up again", "Carburanții s-au scumpit din nou");
                    b = L("Diesel passed the psychological threshold this week.", "Motorina a depășit pragul psihologic săptămâna aceasta."); break;
                case 4:
                    h = L("Job fair at the Civic Centre", "Târg de joburi la Centrul Civic");
                    b = L("Over 60 employers, from couriers to call centres, are recruiting.", "Peste 60 de angajatori, de la firme de curierat la call-centere, recrutează."); break;
                default:
                    h = date.Month >= 6 && date.Month <= 8 ? L("Record tourist season", "Sezon turistic record") : L("Rents rise in the student districts", "Chiriile cresc în cartierele studențești");
                    b = date.Month >= 6 && date.Month <= 8
                        ? L("Guesthouses in Șchei and Poiana are fully booked.", "Pensiunile din Șchei și Poiana sunt pline.")
                        : L("A two-room flat near the university now rents for about 450 € a month.", "Un apartament cu două camere lângă universitate se închiriază acum cu aproximativ 450 € pe lună."); break;
            }
            return Item($"e{day}", day, 780f, NewsCategory.Economy, h, b, 0, Paper);
        }

        static readonly string[] Opponents = { "CS Olt Râmnic", "FC Siret Bacău", "ACS Mureș Târgu", "AS Carpați Sinaia", "Viitorul Dunării", "CS Someș Dej", "FC Prut Huși", "Unirea Bărăgan" };

        static NewsItem SportNews(int seed, int day, DateTime date, Rng rng)
        {
            // The day after a home match: the result.
            var yesterday = date.AddDays(-1);
            foreach (var ev in CityCalendar.EventsOn(yesterday))
            {
                if (ev.id != "football") continue;
                var r = new Rng((int)Rng.Hash(seed, day - 1, 0xF00));
                int home = r.Range(0, 4), away = r.Range(0, 3);
                string opp = r.Pick(Opponents);
                LocText h = home > away ? L($"FC Bârsa beats {opp} {home}-{away}", $"FC Bârsa a învins {opp} cu {home}-{away}")
                    : home == away ? L($"FC Bârsa draws {home}-{away} with {opp}", $"FC Bârsa, egal {home}-{away} cu {opp}")
                    : L($"FC Bârsa loses {home}-{away} to {opp}", $"FC Bârsa a pierdut cu {home}-{away} în fața lui {opp}");
                LocText b = home > away ? L("The stands sang until the last minute.", "Tribunele au cântat până în ultimul minut.")
                    : L("The coach blamed the pitch, the referee and the weather.", "Antrenorul a dat vina pe gazon, pe arbitru și pe vreme.");
                return Item($"s{day}", day, 600f, NewsCategory.Sport, h, b, 1, Radio);
            }
            if (!rng.Chance(0.35f)) return null;
            bool winter = date.Month == 12 || date.Month <= 3;
            if (winter)
                return Item($"s{day}", day, 640f, NewsCategory.Sport,
                    rng.Chance(0.5f) ? L("Ski competition in Poiana Brașov this weekend", "Concurs de schi în Poiana Brașov în acest weekend")
                                     : L("Hockey: Urșii Brașov win at home", "Hochei: Urșii Brașov câștigă acasă"),
                    L("Young athletes from the city's sports clubs are on the podium.", "Tinerii sportivi ai cluburilor din oraș urcă pe podium."), 0, Radio);
            return Item($"s{day}", day, 640f, NewsCategory.Sport,
                rng.Chance(0.5f) ? L("Mountain marathon: 800 runners on the trails of Postăvarul", "Maraton montan: 800 de alergători pe traseele Postăvarului")
                                 : L("Cyclists race up the road to Poiana", "Cicliștii au urcat în viteză drumul spre Poiană"),
                L("The fastest time beat last year's record by two minutes.", "Cel mai bun timp a doborât recordul de anul trecut cu două minute."), 0, Radio);
        }

        static NewsItem CultureNews(int day, DateTime date, Rng rng)
        {
            var t = rng.Pick(new[]
            {
                ("Premiere at the Sică Alexandrescu Theatre", "Premieră la Teatrul Sică Alexandrescu", "Tickets for the first week sold out in two hours.", "Biletele pentru prima săptămână s-au vândut în două ore."),
                ("New exhibition at the Art Museum", "Expoziție nouă la Muzeul de Artă", "Paintings of old Brașov, from the Council House to the long-gone city gates.", "Picturi cu Brașovul de altădată, de la Casa Sfatului la porțile dispărute ale cetății."),
                ("The First Romanian School museum gets restored books", "Muzeul Primei Școli Românești primește cărți restaurate", "Among them, prints made by Deacon Coresi in the 16th century.", "Printre ele, tipărituri ale diaconului Coresi din secolul al XVI-lea."),
                ("Philharmonic concert in the Black Church", "Concert al Filarmonicii în Biserica Neagră", "Bach and Mozart under the Gothic vaults.", "Bach și Mozart sub bolțile gotice."),
                ("Street art festival paints the walls of Tractorul", "Festivalul de artă stradală pictează zidurile din Tractorul", "Old factory walls become huge murals.", "Zidurile vechilor fabrici devin picturi murale uriașe."),
            });
            return Item($"cu{day}", day, 820f, NewsCategory.Culture, L(t.Item1, t.Item2), L(t.Item3, t.Item4), 0, OldTownBlog);
        }

        // ------------------------------------------------------------------------------------------------
        // Crime (dark content only).
        // ------------------------------------------------------------------------------------------------

        public static NewsItem CrimeNews(CrimeReport r, int day, int k)
        {
            var def = CrimeCatalog.Get(r.type);
            if (def == null) return null;
            string dn = DistrictName(r.districtId);
            string place = r.type == CrimeType.Dealing ? "Club Kronstadt" : r.type == CrimeType.Pickpocket ? "Piața Sfatului" : dn;
            var a = new (string, LocText)[] { ("district", dn), ("place", place) };
            LocText body;
            if (r.solved)
                body = L("Police say the suspects have been identified and detained for 24 hours.", "Poliția spune că suspecții au fost identificați și reținuți pentru 24 de ore.");
            else if (r.gang >= 0)
            {
                var g = CrimeCatalog.Gangs[r.gang];
                body = new LocText($"Investigators suspect a group known as \"{g.name}\". The police ask witnesses to come forward.",
                    $"Anchetatorii suspectează o grupare cunoscută drept „{g.name}”. Poliția face apel la martori.");
            }
            else body = L("The police ask anyone who saw something to call 112.", "Poliția roagă pe oricine a văzut ceva să sune la 112.");
            if (r.byPlayer)
                body = LocText.Concat(body, L(" A witness described the suspect as \"someone who looked like they had just moved back to town\".",
                    " Un martor l-a descris pe suspect drept „cineva care părea că abia s-a întors în oraș”."));
            var n = Item($"cr{day}_{k}_{(int)r.type}", day, 660f + k * 30f, NewsCategory.Crime, def.headline.Format(a), body, r.byPlayer ? 2 : 1, Paper);
            n.darkOnly = true;
            n.hasLocation = true;
            n.location = r.pos;
            return n;
        }

        // ------------------------------------------------------------------------------------------------
        // The player in the news.
        // ------------------------------------------------------------------------------------------------

        public static NewsItem FromPlayerEvent(PlayerEvent e, NewsContext ctx)
        {
            string who = string.IsNullOrEmpty(ctx.playerName) ? Loc.T("A local resident", "Un localnic") : ctx.playerName;
            var a = new (string, LocText)[] { ("who", who), ("detail", e.detail), ("n", e.amount.ToString()) };
            LocText h, b;
            int imp = 1;
            bool dark = false;
            NewsCategory cat = NewsCategory.Player;
            switch (e.kind)
            {
                case PlayerEventKind.NewJob:
                    h = L("{who} starts a new job: {detail}", "{who} are un job nou: {detail}");
                    b = L("\"Everyone has to start somewhere,\" says the newest worker in town.", "„Toată lumea trebuie să înceapă de undeva”, spune cel mai nou angajat din oraș.");
                    imp = 0; break;
                case PlayerEventKind.Promotion:
                    h = L("{who} promoted to {detail}", "{who} a fost promovat: {detail}");
                    b = L("Colleagues say the promotion was well deserved.", "Colegii spun că promovarea a fost meritată."); break;
                case PlayerEventKind.ShiftMilestone:
                    h = L("{who} completes {n} shifts", "{who} a terminat {n} ture");
                    b = L("Hard work is still noticed in Brașov.", "Munca grea încă se vede la Brașov."); imp = 0; break;
                case PlayerEventKind.Rescue:
                    h = L("{who} helps rescue a lost hiker", "{who} a ajutat la salvarea unui turist rătăcit");
                    b = L("The hiker was found cold but unharmed.", "Turistul a fost găsit înfrigurat, dar nevătămat."); imp = 2; break;
                case PlayerEventKind.StoryChapter:
                    h = e.detail; b = L("Read more in the city section.", "Mai multe în secțiunea Oraș."); cat = NewsCategory.City; imp = 2; break;
                case PlayerEventKind.BoughtHome:
                    h = L("{who} buys an apartment: {detail}", "{who} își cumpără apartament: {detail}");
                    b = L("Another family settles in the city.", "Încă o familie se stabilește în oraș."); imp = 0; break;
                case PlayerEventKind.BoughtCar:
                    h = L("{who} drives home a {detail}", "{who} și-a luat o {detail}");
                    b = L("The neighbours have already noticed the parking space is taken.", "Vecinii au observat deja că locul de parcare e ocupat."); imp = 0; break;
                case PlayerEventKind.Arrested:
                    h = L("Suspect detained after police chase", "Suspect reținut după o urmărire");
                    b = L("The chase went through several districts before ending peacefully.", "Urmărirea a trecut prin mai multe cartiere înainte să se termine pașnic.");
                    dark = true; cat = NewsCategory.Crime; break;
                case PlayerEventKind.Hospitalized:
                    h = L("Resident taken to the County Hospital", "Un localnic a fost dus la Spitalul Județean");
                    b = L("Paramedics say exhaustion and skipped meals were to blame.", "Paramedicii spun că de vină au fost oboseala și mesele sărite."); imp = 0; break;
                case PlayerEventKind.Heroic:
                    h = L("{who}: {detail}", "{who}: {detail}");
                    b = L("The city thanks you.", "Orașul îți mulțumește."); imp = 2; break;
                default:
                    h = L("{who} sets a server record: {detail}", "{who} a stabilit un record pe server: {detail}");
                    b = L("Other players are invited to try to beat it.", "Ceilalți jucători sunt invitați să-l bată."); cat = NewsCategory.Online; break;
            }
            var n = Item($"pl{ctx.now.day}_{(int)e.kind}_{Rng.StableHash(e.detail.en ?? "") & 0xffff}_{e.amount}", ctx.now.day, ctx.now.minute, cat, h.Format(a), b.Format(a), imp, Paper);
            n.darkOnly = dark;
            if (e.hasWhere) { n.hasLocation = true; n.location = e.where; }
            return n;
        }
    }
}
