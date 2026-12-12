using System;
using System.Collections.Generic;
using Brasov.Jobs;
using Brasov.Sim;
using Brasov.World;

namespace Brasov.Content
{
    // =====================================================================================
    // The optional dark side of the city. Everything in this file only matters when the
    // player has turned on "Dark content (18+)" in the settings; with it off, no crime job,
    // gang contact, crime news or illegal item is ever offered.
    // Gangs and people are fictional and not tied to any real group or community.
    // =====================================================================================

    public enum GangId { Garaje = 0, Haita = 1, Corbii = 2 }

    public sealed class GangDef
    {
        public GangId id;
        public string name;
        public LocText epithet;
        public LocText description;
        public LocText business;
        public string hqPoi;
        public string[] turf;
        /// <summary>Contact id of the person who hands out work.</summary>
        public string contact;
        public ColorF color;
        public CrimeType[] specialties;
    }

    public enum CrimeType { Pickpocket, CarTheft, KioskRobbery, Contraband, Dealing, Racket, StreetRace, Bribe, Burglary, Vandalism }

    public sealed class CrimeDef
    {
        public CrimeType type;
        public LocText name;
        public LocText description;
        public int payMin, payMax;
        /// <summary>Police attention added (0..100 scale).</summary>
        public float heat;
        /// <summary>Wanted stars when someone sees it happen.</summary>
        public int stars;
        /// <summary>Chance a passer-by sees it in the middle of the day with a normal crowd.</summary>
        public float witnessBase;
        public Minigame minigame;
        public int fine;
        public int jailHours;
        /// <summary>Gang that offers this kind of work (null = freelance).</summary>
        public GangId? gang;
        public int minRespect;
        public bool violent;
        public LocText headline;
        /// <summary>Base success chance before skill and preparation.</summary>
        public float difficulty = 0.25f;
    }

    /// <summary>What the newspapers and the police know about one crime.</summary>
    public sealed class CrimeReport : IJsonWritable
    {
        public int day;
        public CrimeType type;
        public string districtId;
        public V2 pos;
        public int gang = -1;
        public bool solved;
        public bool byPlayer;
        public int amount;

        public Dictionary<string, object> ToJson() => new Dictionary<string, object>
        {
            { "d", day }, { "t", (int)type }, { "dist", districtId ?? "" }, { "p", JsonObj.FromV2(pos) }, { "g", gang }, { "s", solved }, { "pl", byPlayer }, { "a", amount },
        };

        public static CrimeReport FromJson(object o)
        {
            var j = new JsonObj(o);
            return new CrimeReport
            {
                day = j.Int("d"), type = (CrimeType)j.Int("t"), districtId = j.Str("dist"), pos = j.Vec2("p"), gang = j.Int("g", -1),
                solved = j.Bool("s"), byPlayer = j.Bool("pl"), amount = j.Int("a"),
            };
        }
    }

    public struct CrimeOutcome
    {
        public bool success;
        public bool witnessed;
        public int payout;
        public float heatAdded;
        public int starsAdded;
        public LocText message;
    }

    public struct ArrestResult
    {
        public long fine;
        public int jailHours;
        public int confiscatedItems;
        public long confiscatedCash;
        public LocText message;
    }

    public static class CrimeCatalog
    {
        public static readonly GangDef[] Gangs =
        {
            new GangDef
            {
                id = GangId.Garaje, name = "Băieții de la Garaje", hqPoi = "gang_garages", contact = "gica",
                epithet = new LocText("The Garage Boys", "Băieții de la Garaje"),
                description = new LocText("A crew that grew out of a row of rusty garages near Bartolomeu. Fast cars, cheap parts, no questions.",
                    "O gașcă crescută dintr-un șir de garaje ruginite de lângă Bartolomeu. Mașini rapide, piese ieftine, fără întrebări."),
                business = new LocText("Stolen cars, chop shop, street races", "Mașini furate, dezmembrări, curse ilegale"),
                turf = new[] { "bartolomeu", "zona_industriala", "tractorul" },
                color = ColorF.FromHex("E65100"),
                specialties = new[] { CrimeType.CarTheft, CrimeType.StreetRace, CrimeType.Burglary },
            },
            new GangDef
            {
                id = GangId.Haita, name = "Haita", hqPoi = "nonstop_astra", contact = "lupu",
                epithet = new LocText("The Pack", "Haita"),
                description = new LocText("Bikers who run cigarettes and fuel over the mountains and sell whatever else pays.",
                    "Motocicliști care trec țigări și motorină peste munți și vând orice altceva aduce bani."),
                business = new LocText("Smuggled cigarettes, dealing, racketeering", "Țigări de contrabandă, droguri, taxă de protecție"),
                turf = new[] { "noua", "triaj", "stupini", "gara", "astra" },
                color = ColorF.FromHex("37474F"),
                specialties = new[] { CrimeType.Contraband, CrimeType.Dealing, CrimeType.Racket },
            },
            new GangDef
            {
                id = GangId.Corbii, name = "Corbii", hqPoi = "betting_astra", contact = "avocatul",
                epithet = new LocText("The Ravens", "Corbii"),
                description = new LocText("Suits, not tracksuits: loan sharks, rigged permits and money washed through new residential projects.",
                    "Costume, nu treninguri: cămătari, autorizații aranjate și bani spălați prin ansambluri rezidențiale noi."),
                business = new LocText("Loan sharking, bribery, real-estate fraud", "Cămătărie, șpagă, fraude imobiliare"),
                turf = new[] { "centrul_nou", "centrul_istoric", "florilor" },
                color = ColorF.FromHex("4527A0"),
                specialties = new[] { CrimeType.Bribe, CrimeType.Racket, CrimeType.Pickpocket },
            },
        };

        public static readonly CrimeDef[] Crimes =
        {
            new CrimeDef
            {
                type = CrimeType.Pickpocket, name = new LocText("Pickpocketing", "Furt din buzunare"), minigame = Minigame.Timing,
                description = new LocText("Lift a wallet from a distracted tourist in a crowd.", "Iei portofelul unui turist distrat din mulțime."),
                payMin = 40, payMax = 260, heat = 6, stars = 1, witnessBase = 0.25f, fine = 500, jailHours = 6, difficulty = 0.2f,
                headline = new LocText("Pickpockets active around {place}", "Hoți de buzunare activi în zona {place}"),
            },
            new CrimeDef
            {
                type = CrimeType.CarTheft, name = new LocText("Car theft", "Furt de mașină"), minigame = Minigame.Wiring, gang = GangId.Garaje,
                description = new LocText("Take an ordered car to the Garages before the owner notices.", "Duci la Garaje o mașină „comandată”, înainte să observe proprietarul."),
                payMin = 900, payMax = 3200, heat = 18, stars = 2, witnessBase = 0.35f, fine = 4000, jailHours = 48, difficulty = 0.35f,
                headline = new LocText("Another car stolen in {district}", "Încă o mașină furată în {district}"),
            },
            new CrimeDef
            {
                type = CrimeType.KioskRobbery, name = new LocText("Kiosk robbery", "Jaf la chioșc"), minigame = Minigame.Hold, violent = true,
                description = new LocText("Empty the till of a non-stop at night. The cameras are real, even if the guard is asleep.",
                    "Golești casa unui non-stop noaptea. Camerele sunt reale, chiar dacă paznicul doarme."),
                payMin = 300, payMax = 1400, heat = 30, stars = 3, witnessBase = 0.6f, fine = 8000, jailHours = 96, difficulty = 0.3f,
                headline = new LocText("Non-stop shop robbed in {district}", "Jaf la un non-stop din {district}"),
            },
            new CrimeDef
            {
                type = CrimeType.Contraband, name = new LocText("Contraband run", "Transport de contrabandă"), minigame = Minigame.None, gang = GangId.Haita,
                description = new LocText("Drive a van of untaxed cigarettes from Dârste to a warehouse in Triaj.", "Duci o dubă cu țigări netimbrate din Dârste la un depozit din Triaj."),
                payMin = 700, payMax = 1800, heat = 10, stars = 2, witnessBase = 0.12f, fine = 6000, jailHours = 48, difficulty = 0.15f,
                headline = new LocText("Border police seize smuggled cigarettes near {district}", "Polițiștii de frontieră confiscă țigări de contrabandă lângă {district}"),
            },
            new CrimeDef
            {
                type = CrimeType.Dealing, name = new LocText("Dealing", "Vânzare de droguri"), minigame = Minigame.Cashier, gang = GangId.Haita, minRespect = 10,
                description = new LocText("Sell the Pack's product outside the clubs. Undercover cops look like everyone else.",
                    "Vinzi marfa Haitei în fața cluburilor. Polițiștii sub acoperire arată ca toată lumea."),
                payMin = 400, payMax = 1500, heat = 16, stars = 2, witnessBase = 0.2f, fine = 10000, jailHours = 120, difficulty = 0.2f,
                headline = new LocText("Drug dealers caught near {place}", "Traficanți de droguri prinși lângă {place}"),
            },
            new CrimeDef
            {
                type = CrimeType.Racket, name = new LocText("Protection money", "Taxă de protecție"), minigame = Minigame.Quiz, violent = true, minRespect = 25,
                description = new LocText("Collect the monthly 'fee' from shops on your gang's turf. Talk first.", "Strângi „taxa” lunară de la magazinele din teritoriu. Mai întâi vorbești."),
                payMin = 600, payMax = 2000, heat = 14, stars = 2, witnessBase = 0.3f, fine = 7000, jailHours = 72, difficulty = 0.25f,
                headline = new LocText("Shop owners in {district} complain of extortion", "Comercianții din {district} se plâng de șantaj"),
            },
            new CrimeDef
            {
                type = CrimeType.StreetRace, name = new LocText("Street race", "Cursă ilegală"), minigame = Minigame.None, gang = GangId.Garaje,
                description = new LocText("Night race from the Coresi roundabout to the airport road. Winner takes the pot.",
                    "Cursă de noapte de la sensul giratoriu de la Coresi până pe drumul aeroportului. Câștigătorul ia tot."),
                payMin = 500, payMax = 2500, heat = 12, stars = 2, witnessBase = 0.5f, fine = 3000, jailHours = 24, difficulty = 0.3f,
                headline = new LocText("Illegal street races keep {district} awake", "Cursele ilegale țin trează zona {district}"),
            },
            new CrimeDef
            {
                type = CrimeType.Bribe, name = new LocText("Bribe (șpagă)", "Șpagă"), minigame = Minigame.Quiz, gang = GangId.Corbii, minRespect = 15,
                description = new LocText("Deliver an envelope to a clerk so a permit 'gets approved faster'.", "Duci un plic unui funcționar ca o autorizație să „iasă mai repede”."),
                payMin = 500, payMax = 1600, heat = 8, stars = 1, witnessBase = 0.08f, fine = 9000, jailHours = 72, difficulty = 0.15f,
                headline = new LocText("Anti-corruption prosecutors search offices in {district}", "Procurorii anticorupție fac percheziții la birouri din {district}"),
            },
            new CrimeDef
            {
                type = CrimeType.Burglary, name = new LocText("Burglary", "Spargere"), minigame = Minigame.Repair, gang = GangId.Garaje, minRespect = 20,
                description = new LocText("Pick the lock of an empty villa while the owners ski in Poiana.", "Descui o vilă goală cât timp proprietarii schiază în Poiană."),
                payMin = 800, payMax = 3500, heat = 22, stars = 3, witnessBase = 0.2f, fine = 9000, jailHours = 120, difficulty = 0.35f,
                headline = new LocText("Villa burgled in {district}", "Vilă spartă în {district}"),
            },
            new CrimeDef
            {
                type = CrimeType.Vandalism, name = new LocText("Vandalism", "Vandalism"), minigame = Minigame.Timing,
                description = new LocText("Spray a tag on a new residential project. Someone paid for it.", "Faci un graffiti pe un bloc nou. Cineva a plătit pentru asta."),
                payMin = 60, payMax = 300, heat = 4, stars = 1, witnessBase = 0.3f, fine = 1500, jailHours = 0, difficulty = 0.1f,
                headline = new LocText("Graffiti on brand-new block in {district}", "Graffiti pe un bloc nou-nouț din {district}"),
            },
        };

        public static GangDef Gang(GangId id) => Gangs[(int)id];

        public static CrimeDef Get(CrimeType t)
        {
            foreach (var c in Crimes) if (c.type == t) return c;
            return null;
        }

        /// <summary>The gang that controls a district by default (null = nobody).</summary>
        public static GangDef GangOfDistrict(string districtId)
        {
            if (districtId == null) return null;
            foreach (var g in Gangs)
                foreach (var t in g.turf)
                    if (t == districtId) return g;
            return null;
        }

        /// <summary>Crimes a player can be offered. Empty when dark content is off.</summary>
        public static List<CrimeDef> Available(bool darkContent, CrimeState state)
        {
            var res = new List<CrimeDef>();
            if (!darkContent) return res;
            foreach (var c in Crimes)
            {
                if (c.gang.HasValue && state != null && state.Respect(c.gang.Value) < c.minRespect) continue;
                res.Add(c);
            }
            return res;
        }
    }

    /// <summary>The player's standing with the police and the gangs.</summary>
    public sealed class CrimeState : IJsonWritable
    {
        public const int MaxStars = 5;

        /// <summary>Police attention 0..100. Decays by a few points per game hour.</summary>
        public float heat;
        /// <summary>Active pursuit level 0..5.</summary>
        public int wanted;
        /// <summary>Real seconds since a police officer last saw the player while wanted.</summary>
        public float unseenSeconds;
        public int[] respect = new int[3];
        /// <summary>Gang the player joined, -1 = none.</summary>
        public int member = -1;
        public int arrests;
        public int lastArrestDay = -100000;
        public int crimes;
        public long earned;
        public List<CrimeReport> reports = new List<CrimeReport>();

        public int Respect(GangId g) => respect[(int)g];

        public void AddRespect(GangId g, int amount)
        {
            int i = (int)g;
            respect[i] = Math.Max(-100, Math.Min(100, respect[i] + amount));
            // Working for one crew annoys its rivals a little.
            if (amount > 0)
                for (int k = 0; k < respect.Length; k++)
                    if (k != i) respect[k] = Math.Max(-100, respect[k] - amount / 4);
        }

        /// <summary>Jobs such as police officer need a record without arrests in the last 90 days.</summary>
        public bool CleanRecord(int today) => today - lastArrestDay > 90;

        /// <summary>Seconds a wanted player must stay out of sight for the level to drop by one.</summary>
        public static float EscapeSeconds(int stars) => 20f + stars * 12f;

        /// <summary>
        /// Resolves an attempt. <paramref name="skill"/> 0..1 comes from the minigame,
        /// <paramref name="crowd"/> 0..1 from the number of people around, <paramref name="night"/> lowers the witness chance.
        /// </summary>
        public CrimeOutcome Commit(CrimeDef def, GameTime t, V2 pos, float skill, float crowd, Rng rng)
        {
            bool night = t.IsNight;
            float successChance = Mathx.Clamp(1f - def.difficulty + (skill - 0.5f) * 0.6f, 0.05f, 0.97f);
            bool success = rng.Value < successChance;
            float witness = def.witnessBase * (0.4f + crowd * 1.2f) * (night ? 0.5f : 1f) * (success ? 1f : 1.8f);
            bool witnessed = rng.Value < Mathx.Clamp01(witness);

            var o = new CrimeOutcome { success = success, witnessed = witnessed };
            o.heatAdded = def.heat * (witnessed ? 1.5f : 1f) * (success ? 1f : 0.6f);
            heat = Math.Min(100f, heat + o.heatAdded);
            if (witnessed)
            {
                o.starsAdded = def.stars;
                wanted = Math.Min(MaxStars, Math.Max(wanted, 0) + def.stars);
                unseenSeconds = 0f;
            }
            if (success)
            {
                float k = 0.6f + skill * 0.5f;
                o.payout = (int)Math.Round(rng.Range(def.payMin, def.payMax) * k / 10f) * 10;
                earned += o.payout;
                if (def.gang.HasValue) AddRespect(def.gang.Value, 3 + def.stars * 2);
            }
            else if (def.gang.HasValue) AddRespect(def.gang.Value, -2);
            crimes++;

            reports.Add(new CrimeReport
            {
                day = t.day, type = def.type, pos = pos, districtId = BrasovMap.DistrictAt(pos)?.id, byPlayer = true, amount = o.payout,
                gang = def.gang.HasValue ? (int)def.gang.Value : -1,
            });
            if (reports.Count > 40) reports.RemoveRange(0, reports.Count - 40);

            o.message = !success
                ? (witnessed ? new LocText("It went wrong, and someone saw you!", "N-a mers, și cineva te-a văzut!") : new LocText("It went wrong. Get out of here.", "N-a mers. Pleacă de aici."))
                : (witnessed ? new LocText("Done, but there was a witness. The police are coming.", "Gata, dar a fost un martor. Vine poliția.") : new LocText("Clean job. Nobody saw a thing.", "Treabă curată. N-a văzut nimeni nimic."));
            return o;
        }

        /// <summary>Called every frame (real seconds). Wanted stars drop while no officer can see the player.</summary>
        public void Tick(float realSeconds, float gameMinutes, bool seenByPolice)
        {
            heat = Math.Max(0f, heat - gameMinutes / 60f * (wanted > 0 ? 0.5f : 2.5f));
            if (wanted <= 0) { unseenSeconds = 0f; return; }
            if (seenByPolice) { unseenSeconds = 0f; return; }
            unseenSeconds += realSeconds;
            if (unseenSeconds >= EscapeSeconds(wanted))
            {
                wanted--;
                unseenSeconds = 0f;
            }
        }

        /// <summary>Offering a bribe ("șpagă") to the officer who stopped the player.</summary>
        public bool TryBribe(long offer, Rng rng, out LocText reply)
        {
            if (wanted >= 3)
            {
                reply = new LocText("\"Are you trying to bribe me? Hands where I can see them!\"", "„Încerci să-mi dai șpagă? Mâinile la vedere!”");
                wanted = Math.Min(MaxStars, wanted + 1);
                return false;
            }
            long wanting = 200 + wanted * 400 + (long)(heat * 10f);
            float chance = Mathx.Clamp01((float)offer / wanting) * 0.85f;
            if (rng.Value < chance)
            {
                reply = new LocText("\"I didn't see anything. Drive carefully.\"", "„Eu n-am văzut nimic. Mergeți cu grijă.”");
                wanted = 0;
                heat = Math.Max(0f, heat - 15f);
                return true;
            }
            reply = new LocText("\"That's an offence too. You're coming with me.\"", "„Și asta e infracțiune. Veniți cu mine.”");
            wanted = Math.Min(MaxStars, wanted + 1);
            return false;
        }

        /// <summary>Applies an arrest: fine, confiscation, jail time. Clears the wanted level.</summary>
        public ArrestResult Arrest(Wallet wallet, Inventory inv, GameTime t)
        {
            var r = new ArrestResult();
            int stars = Math.Max(1, wanted);
            r.fine = 500L * stars * stars + (long)(heat * 20f);
            r.jailHours = stars >= 3 ? 24 * (stars - 2) : 0;
            r.confiscatedItems = inv != null ? inv.RemoveCategory(ItemCategory.Contraband) : 0;
            if (inv != null && inv.Has("sperla")) { int n = inv.Count("sperla"); inv.Remove("sperla", n); r.confiscatedItems += n; }
            if (wallet != null)
            {
                // Cash that looks like proceeds is seized, the rest goes to the fine.
                r.confiscatedCash = Math.Min(wallet.cash, (long)(wallet.cash * 0.5f));
                if (r.confiscatedCash > 0) wallet.Lose(r.confiscatedCash, new LocText("Seized by the police", "Confiscat de poliție"), MoneyCategory.Fines, t);
                wallet.bills.Add(new Bill
                {
                    id = "fine_" + t.day + "_" + arrests, type = BillType.Fine, amount = r.fine, dueDay = t.day + 15,
                    description = new LocText("Court fine", "Amendă penală"),
                });
            }
            arrests++;
            lastArrestDay = t.day;
            wanted = 0;
            unseenSeconds = 0f;
            heat *= 0.3f;
            r.message = r.jailHours > 0
                ? new LocText($"Arrested. {r.jailHours} hours in custody and a fine of {Loc.Lei(r.fine)}.", $"Arestat. {r.jailHours} ore în arest și o amendă de {Loc.Lei(r.fine)}.")
                : new LocText($"Arrested and released with a fine of {Loc.Lei(r.fine)}.", $"Arestat și eliberat cu o amendă de {Loc.Lei(r.fine)}.");
            return r;
        }

        public Dictionary<string, object> ToJson()
        {
            var rep = new List<object>();
            foreach (var r in reports) rep.Add(r.ToJson());
            return new Dictionary<string, object>
            {
                { "heat", heat }, { "wanted", wanted }, { "respect", new List<object> { respect[0], respect[1], respect[2] } }, { "member", member },
                { "arrests", arrests }, { "lastArrest", lastArrestDay }, { "crimes", crimes }, { "earned", earned }, { "reports", rep },
            };
        }

        public static CrimeState FromJson(object o)
        {
            var j = new JsonObj(o);
            var s = new CrimeState
            {
                heat = j.Float("heat"), wanted = j.Int("wanted"), member = j.Int("member", -1), arrests = j.Int("arrests"),
                lastArrestDay = j.Int("lastArrest", -100000), crimes = j.Int("crimes"), earned = j.Long("earned"),
            };
            var r = j.Arr("respect");
            for (int i = 0; i < 3 && i < r.Count; i++) s.respect[i] = (int)JsonObj.ToF(r[i]);
            foreach (var e in j.Arr("reports")) s.reports.Add(CrimeReport.FromJson(e));
            return s;
        }
    }

    /// <summary>
    /// Background gang activity: which crew controls which district and what happens there each day.
    /// Deterministic per (seed, day) so the server and every client agree.
    /// </summary>
    public static class GangWorld
    {
        /// <summary>Influence 0..1 of each gang in a district, drifting slowly over the days.</summary>
        public static float Influence(int seed, int day, GangId g, string districtId)
        {
            var owner = CrimeCatalog.GangOfDistrict(districtId);
            float baseInf = owner != null && owner.id == g ? 0.65f : 0.12f;
            int dh = Rng.StableHash(districtId ?? "");
            float drift = Noise1(seed + (int)g * 97 + dh, day / 9f) * 0.25f;
            return Mathx.Clamp01(baseInf + drift);
        }

        static float Noise1(int seed, float x)
        {
            int i = (int)Math.Floor(x);
            float f = x - i;
            float a = Rng.Hash01(seed, i) * 2f - 1f, b = Rng.Hash01(seed, i + 1) * 2f - 1f;
            float s = f * f * (3f - 2f * f);
            return a + (b - a) * s;
        }

        /// <summary>Crimes committed by NPCs on a day (only used for dark-mode news and police patrol density).</summary>
        public static List<CrimeReport> DailyReports(int seed, int day)
        {
            var list = new List<CrimeReport>();
            var rng = new Rng((int)Rng.Hash(seed, day, 0xC21E));
            int n = rng.Range(1, 4);
            var districts = BrasovMap.Districts;
            for (int i = 0; i < n; i++)
            {
                var d = districts[rng.Range(0, districts.Count)];
                if (d.style == DistrictStyle.Park || d.style == DistrictStyle.Airport) continue;
                var owner = CrimeCatalog.GangOfDistrict(d.id);
                CrimeDef def;
                if (owner != null && rng.Chance(0.7f)) def = CrimeCatalog.Get(rng.Pick(owner.specialties));
                else def = CrimeCatalog.Crimes[rng.Range(0, CrimeCatalog.Crimes.Length)];
                if (def.type == CrimeType.Bribe && !rng.Chance(0.3f)) continue;
                list.Add(new CrimeReport
                {
                    day = day, type = def.type, districtId = d.id, pos = Centroid(d), gang = owner != null ? (int)owner.id : -1,
                    solved = rng.Chance(0.35f), amount = rng.Range(def.payMin, def.payMax),
                });
            }
            return list;
        }

        static V2 Centroid(DistrictDef d)
        {
            var c = V2.Zero;
            foreach (var p in d.polygon) c += p;
            return d.polygon.Count > 0 ? c / d.polygon.Count : c;
        }
    }
}
