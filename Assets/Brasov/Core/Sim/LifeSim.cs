using System;
using System.Collections.Generic;

namespace Brasov.Sim
{
    /// <summary>Hunger, energy, mood, health and hygiene on a 0..100 scale (100 = great).</summary>
    [Serializable]
    public class Needs : IJsonWritable
    {
        public float hunger = 80f, energy = 85f, mood = 70f, health = 100f, hygiene = 85f;
        public bool enabled = true;

        public const float HungerPerHour = 4.2f;      // empty in about a day
        public const float EnergyPerHour = 5.2f;      // tired after ~16 hours awake
        public const float HygienePerHour = 2.4f;

        /// <summary>Advance needs by game minutes. Activity 0 = resting, 1 = normal, 2 = hard work/running.</summary>
        public void Tick(float gameMinutes, float activity, float coldExposure)
        {
            if (!enabled) return;
            float h = gameMinutes / 60f;
            hunger -= HungerPerHour * h * (0.7f + 0.3f * activity);
            energy -= EnergyPerHour * h * (0.6f + 0.4f * activity);
            hygiene -= HygienePerHour * h * (0.6f + 0.4f * activity);
            // Mood drifts towards a target set by the other needs.
            float target = 60f + (hunger - 50f) * 0.25f + (energy - 50f) * 0.2f + (hygiene - 50f) * 0.1f - coldExposure * 15f;
            mood += (target - mood) * Math.Min(1f, h * 0.08f);
            if (hunger <= 0f || energy <= 0f) health -= 3.5f * h;
            if (coldExposure > 0.6f) health -= 1.5f * h * coldExposure;
            if (hunger > 40f && energy > 30f && health < 100f) health += 0.8f * h;
            Clamp();
        }

        public void Clamp()
        {
            hunger = Mathx.Clamp(hunger, 0f, 100f);
            energy = Mathx.Clamp(energy, 0f, 100f);
            mood = Mathx.Clamp(mood, 0f, 100f);
            health = Mathx.Clamp(health, 0f, 100f);
            hygiene = Mathx.Clamp(hygiene, 0f, 100f);
        }

        public void Apply(ItemDef item)
        {
            hunger += item.hunger; energy += item.energy; mood += item.mood; health += item.health;
            Clamp();
        }

        public void Sleep(float hours, float bedQuality = 1f)
        {
            energy += hours * 12.5f * bedQuality;
            hunger -= hours * 1.6f;
            mood += hours * 1.2f * bedQuality;
            health += hours * 1.5f;
            Clamp();
        }

        public void Shower() { hygiene = 100f; mood += 6f; Clamp(); }

        /// <summary>Movement speed multiplier from tiredness, hunger and injuries.</summary>
        public float SpeedFactor => !enabled ? 1f : Mathx.Clamp(0.65f + Math.Min(energy, 40f) / 40f * 0.25f + Math.Min(health, 50f) / 50f * 0.1f, 0.55f, 1f);

        /// <summary>Work pay multiplier: rested, fed workers do a better job.</summary>
        public float WorkFactor => !enabled ? 1f : Mathx.Clamp(0.7f + mood / 100f * 0.2f + Math.Min(energy, 50f) / 50f * 0.1f, 0.6f, 1.05f);

        public bool Exhausted => enabled && energy < 6f;
        public bool Starving => enabled && hunger < 6f;
        public bool Dead => enabled && health <= 0f;

        public Dictionary<string, object> ToJson() => new Dictionary<string, object>
        {
            { "hunger", hunger }, { "energy", energy }, { "mood", mood }, { "health", health }, { "hygiene", hygiene }, { "enabled", enabled },
        };

        public static Needs FromJson(object o)
        {
            var j = new JsonObj(o);
            return new Needs
            {
                hunger = j.Float("hunger", 80), energy = j.Float("energy", 85), mood = j.Float("mood", 70), health = j.Float("health", 100),
                hygiene = j.Float("hygiene", 85), enabled = j.Bool("enabled", true),
            };
        }
    }

    public enum MoneyCategory { Salary, Tips, Food, Transport, Housing, Bills, Shopping, Fines, Crime, Gift, Vehicle, Education, Other }

    [Serializable]
    public class Transaction
    {
        public int day;
        public float minute;
        public long amount;
        public LocText what;
        public MoneyCategory category;
    }

    public enum BillType { Rent, Maintenance, Utilities, Phone, Fine, Hospital, Loan }

    [Serializable]
    public class Bill
    {
        public string id;
        public BillType type;
        public long amount;
        public int dueDay;
        public LocText description;
        public bool paid;

        public int DaysOverdue(int today) => paid ? 0 : Math.Max(0, today - dueDay);
    }

    /// <summary>Cash, bank account, bills and transaction history. Amounts are whole lei (RON).</summary>
    [Serializable]
    public class Wallet : IJsonWritable
    {
        public long cash = 300;
        public long bank = 0;
        public List<Transaction> history = new List<Transaction>();
        public List<Bill> bills = new List<Bill>();
        public int lastBillMonth = -1;

        public long Total => cash + bank;

        public event Action<long> Changed;

        void Log(long amount, LocText what, MoneyCategory cat, GameTime t)
        {
            history.Add(new Transaction { day = t.day, minute = t.minute, amount = amount, what = what, category = cat });
            if (history.Count > 200) history.RemoveRange(0, history.Count - 200);
            Changed?.Invoke(amount);
        }

        public void Earn(long amount, LocText what, MoneyCategory cat, GameTime t, bool toBank = false)
        {
            if (amount <= 0) return;
            if (toBank) bank += amount; else cash += amount;
            Log(amount, what, cat, t);
        }

        /// <summary>Pays using cash first, then the bank card. Returns false when there isn't enough money.</summary>
        public bool Pay(long amount, LocText what, MoneyCategory cat, GameTime t, bool preferCard = false)
        {
            if (amount <= 0) return true;
            if (Total < amount) return false;
            if (preferCard)
            {
                long fromBank = Math.Min(bank, amount);
                bank -= fromBank;
                cash -= amount - fromBank;
            }
            else
            {
                long fromCash = Math.Min(cash, amount);
                cash -= fromCash;
                bank -= amount - fromCash;
            }
            Log(-amount, what, cat, t);
            return true;
        }

        /// <summary>Forced loss (fines on arrest, robbery). Can't go below zero.</summary>
        public long Lose(long amount, LocText what, MoneyCategory cat, GameTime t)
        {
            long taken = Math.Min(amount, cash);
            cash -= taken;
            long rest = Math.Min(amount - taken, bank);
            bank -= rest;
            Log(-(taken + rest), what, cat, t);
            return taken + rest;
        }

        public void Deposit(long amount, GameTime t)
        {
            amount = Math.Min(amount, cash);
            cash -= amount; bank += amount;
            Changed?.Invoke(0);
        }

        public void Withdraw(long amount, GameTime t)
        {
            amount = Math.Min(amount, bank);
            bank -= amount; cash += amount;
            Changed?.Invoke(0);
        }

        public bool PayBill(Bill b, GameTime t)
        {
            if (b.paid) return true;
            long penalty = b.DaysOverdue(t.day) > 0 ? (long)(b.amount * 0.002 * b.DaysOverdue(t.day)) : 0; // "penalități de întârziere"
            if (!Pay(b.amount + penalty, b.description, MoneyCategory.Bills, t, true)) return false;
            b.paid = true;
            return true;
        }

        public long UnpaidTotal(int today)
        {
            long s = 0;
            foreach (var b in bills) if (!b.paid) s += b.amount;
            return s;
        }

        /// <summary>Issues the monthly bills: rent, "întreținere" (block maintenance, higher in winter), phone.</summary>
        public List<Bill> IssueMonthlyBills(GameTime t, long rent, bool ownsHome)
        {
            var issued = new List<Bill>();
            int monthKey = t.Year * 12 + t.Month;
            if (monthKey == lastBillMonth) return issued;
            lastBillMonth = monthKey;
            bool winter = t.Month >= 11 || t.Month <= 3;
            if (!ownsHome && rent > 0)
                issued.Add(new Bill { id = "rent_" + monthKey, type = BillType.Rent, amount = rent, dueDay = t.day + 5, description = new LocText("Rent", "Chirie") });
            issued.Add(new Bill
            {
                id = "intretinere_" + monthKey, type = BillType.Maintenance, amount = winter ? 520 : 240, dueDay = t.day + 15,
                description = new LocText("Block maintenance (întreținere)", "Întreținere bloc")
            });
            issued.Add(new Bill { id = "phone_" + monthKey, type = BillType.Phone, amount = 39, dueDay = t.day + 20, description = new LocText("Phone subscription", "Abonament telefon") });
            issued.Add(new Bill { id = "utils_" + monthKey, type = BillType.Utilities, amount = winter ? 310 : 160, dueDay = t.day + 20, description = new LocText("Electricity & gas", "Curent și gaze") });
            bills.AddRange(issued);
            if (bills.Count > 60) bills.RemoveAll(b => b.paid && b.dueDay < t.day - 60);
            return issued;
        }

        public Dictionary<string, object> ToJson()
        {
            var hist = new List<object>();
            int start = Math.Max(0, history.Count - 60);
            for (int i = start; i < history.Count; i++)
            {
                var h = history[i];
                hist.Add(new Dictionary<string, object> { { "d", h.day }, { "m", h.minute }, { "a", h.amount }, { "en", h.what.en }, { "ro", h.what.ro }, { "c", (int)h.category } });
            }
            var bl = new List<object>();
            foreach (var b in bills)
                bl.Add(new Dictionary<string, object> { { "id", b.id }, { "t", (int)b.type }, { "a", b.amount }, { "due", b.dueDay }, { "en", b.description.en }, { "ro", b.description.ro }, { "paid", b.paid } });
            return new Dictionary<string, object> { { "cash", cash }, { "bank", bank }, { "history", hist }, { "bills", bl }, { "lastBillMonth", lastBillMonth } };
        }

        public static Wallet FromJson(object o)
        {
            var j = new JsonObj(o);
            var w = new Wallet { cash = j.Long("cash", 300), bank = j.Long("bank"), lastBillMonth = j.Int("lastBillMonth", -1) };
            foreach (var e in j.Arr("history"))
            {
                var h = new JsonObj(e);
                w.history.Add(new Transaction { day = h.Int("d"), minute = h.Float("m"), amount = h.Long("a"), what = new LocText(h.Str("en"), h.Str("ro")), category = (MoneyCategory)h.Int("c") });
            }
            foreach (var e in j.Arr("bills"))
            {
                var b = new JsonObj(e);
                w.bills.Add(new Bill { id = b.Str("id"), type = (BillType)b.Int("t"), amount = b.Long("a"), dueDay = b.Int("due"), description = new LocText(b.Str("en"), b.Str("ro")), paid = b.Bool("paid") });
            }
            return w;
        }
    }

    public enum ItemCategory { Food, Drink, Medicine, Tool, Document, Contraband, Gift, Clothing }

    [Serializable]
    public class ItemDef
    {
        public string id;
        public LocText name;
        public LocText description;
        public ItemCategory category;
        public int price;
        public float hunger, energy, mood, health;
        public bool legal = true;

        public ItemDef(string id, LocText name, ItemCategory cat, int price, float hunger = 0, float energy = 0, float mood = 0, float health = 0, LocText description = default)
        {
            this.id = id; this.name = name; category = cat; this.price = price;
            this.hunger = hunger; this.energy = energy; this.mood = mood; this.health = health;
            this.description = description;
        }
    }

    /// <summary>Things you can buy and carry, priced in 2026 lei.</summary>
    public static class ItemCatalog
    {
        public static readonly List<ItemDef> All = new List<ItemDef>
        {
            // Street food & bakery
            new ItemDef("covrig", new LocText("Pretzel (covrig)", "Covrig"), ItemCategory.Food, 4, hunger: 9, mood: 2),
            new ItemDef("covrig_seminte", new LocText("Seed pretzel", "Covrig cu semințe"), ItemCategory.Food, 5, hunger: 11, mood: 3),
            new ItemDef("kurtos", new LocText("Chimney cake (kürtős)", "Kürtős kalács"), ItemCategory.Food, 24, hunger: 22, mood: 10),
            new ItemDef("langos", new LocText("Lángos with cheese", "Langoș cu brânză"), ItemCategory.Food, 18, hunger: 26, mood: 6),
            new ItemDef("placinta", new LocText("Cheese pie (plăcintă)", "Plăcintă cu brânză"), ItemCategory.Food, 9, hunger: 15, mood: 4),
            new ItemDef("shaorma", new LocText("Shawarma (shaorma)", "Shaorma cu de toate"), ItemCategory.Food, 34, hunger: 45, mood: 8, health: -1),
            new ItemDef("mici", new LocText("Mici with mustard (x5)", "5 mici cu muștar"), ItemCategory.Food, 28, hunger: 40, mood: 10, health: -1),
            new ItemDef("pizza", new LocText("Pizza slice", "Felie de pizza"), ItemCategory.Food, 14, hunger: 20, mood: 4),
            // Restaurant
            new ItemDef("ciorba_burta", new LocText("Tripe soup (ciorbă de burtă)", "Ciorbă de burtă"), ItemCategory.Food, 29, hunger: 35, mood: 8, health: 2),
            new ItemDef("sarmale", new LocText("Cabbage rolls (sarmale)", "Sarmale cu mămăligă"), ItemCategory.Food, 45, hunger: 60, mood: 12),
            new ItemDef("papanasi", new LocText("Papanași with jam", "Papanași cu dulceață"), ItemCategory.Food, 32, hunger: 30, mood: 15),
            new ItemDef("meniul_zilei", new LocText("Menu of the day", "Meniul zilei"), ItemCategory.Food, 39, hunger: 65, mood: 6, health: 2),
            new ItemDef("tochitura", new LocText("Tochitură with polenta", "Tochitură cu mămăligă"), ItemCategory.Food, 52, hunger: 70, mood: 12),
            // Supermarket
            new ItemDef("paine", new LocText("Bread", "Pâine"), ItemCategory.Food, 5, hunger: 12),
            new ItemDef("branza_burduf", new LocText("Burduf cheese", "Brânză de burduf"), ItemCategory.Food, 22, hunger: 18, mood: 6),
            new ItemDef("salam", new LocText("Salami", "Salam"), ItemCategory.Food, 19, hunger: 20, mood: 3),
            new ItemDef("ciocolata", new LocText("Chocolate bar", "Ciocolată"), ItemCategory.Food, 7, hunger: 6, energy: 3, mood: 7),
            new ItemDef("conserva", new LocText("Canned beans", "Conservă de fasole"), ItemCategory.Food, 8, hunger: 22),
            new ItemDef("mancare_gatita", new LocText("Groceries for a cooked meal", "Cumpărături pentru o masă gătită"), ItemCategory.Food, 35, hunger: 55, mood: 8, health: 3),
            // Drinks
            new ItemDef("apa", new LocText("Mineral water", "Apă minerală"), ItemCategory.Drink, 4, hunger: 2, health: 1),
            new ItemDef("cafea", new LocText("Coffee", "Cafea"), ItemCategory.Drink, 12, energy: 14, mood: 4),
            new ItemDef("cafea_take", new LocText("Coffee to go", "Cafea la pahar"), ItemCategory.Drink, 9, energy: 11, mood: 3),
            new ItemDef("energizant", new LocText("Energy drink", "Băutură energizantă"), ItemCategory.Drink, 8, energy: 20, health: -2),
            new ItemDef("bere", new LocText("Beer", "Bere"), ItemCategory.Drink, 14, mood: 9, energy: -3),
            new ItemDef("suc", new LocText("Soft drink", "Suc"), ItemCategory.Drink, 7, mood: 3),
            new ItemDef("ceai", new LocText("Mountain tea", "Ceai de munte"), ItemCategory.Drink, 10, mood: 5, health: 2),
            new ItemDef("vin_fiert", new LocText("Mulled wine", "Vin fiert"), ItemCategory.Drink, 18, mood: 12, energy: -2),
            // Pharmacy
            new ItemDef("paracetamol", new LocText("Painkillers", "Analgezice"), ItemCategory.Medicine, 14, health: 15),
            new ItemDef("bandaj", new LocText("Bandage", "Bandaj"), ItemCategory.Medicine, 12, health: 10),
            new ItemDef("trusa", new LocText("First-aid kit", "Trusă de prim ajutor"), ItemCategory.Medicine, 65, health: 45),
            new ItemDef("vitamine", new LocText("Vitamins", "Vitamine"), ItemCategory.Medicine, 30, health: 5, energy: 4),
            // Gifts & tools
            new ItemDef("flori", new LocText("Flowers", "Flori"), ItemCategory.Gift, 45, mood: 3),
            new ItemDef("bilet_autobuz", new LocText("Bus ticket", "Bilet de autobuz"), ItemCategory.Document, 4),
            new ItemDef("abonament", new LocText("Monthly bus pass", "Abonament lunar"), ItemCategory.Document, 110),
            new ItemDef("bilet_telecabina", new LocText("Cable car ticket", "Bilet telecabină"), ItemCategory.Document, 25),
            new ItemDef("trusa_scule", new LocText("Toolbox", "Trusă de scule"), ItemCategory.Tool, 180),
            new ItemDef("lanterna", new LocText("Flashlight", "Lanternă"), ItemCategory.Tool, 35),
            new ItemDef("geaca", new LocText("Winter jacket", "Geacă de iarnă"), ItemCategory.Clothing, 350),
            new ItemDef("ochelari_soare", new LocText("Sunglasses", "Ochelari de soare"), ItemCategory.Clothing, 60, mood: 2),
            // Story items
            new ItemDef("cheie_casa", new LocText("Flat keys (Block 12, ap. 14)", "Cheile apartamentului (Blocul 12, ap. 14)"), ItemCategory.Document, 0),
            new ItemDef("acte_arhiva", new LocText("Copies from the City Hall archive", "Copii din arhiva Primăriei"), ItemCategory.Document, 0),
            new ItemDef("dosar_rosu", new LocText("The red folder", "Dosarul roșu"), ItemCategory.Document, 0),
            // Optional dark side (only obtainable with dark content enabled)
            new ItemDef("sperla", new LocText("Lock pick", "Șperaclu"), ItemCategory.Tool, 120) { legal = false },
            new ItemDef("marfa_iarba", new LocText("Weed", "Iarbă"), ItemCategory.Contraband, 60) { legal = false },
            new ItemDef("marfa_pastile", new LocText("Pills", "Pastile"), ItemCategory.Contraband, 90) { legal = false },
            new ItemDef("marfa_praf", new LocText("Powder", "Praf"), ItemCategory.Contraband, 200) { legal = false },
            new ItemDef("tigari_contrabanda", new LocText("Smuggled cigarettes", "Țigări de contrabandă"), ItemCategory.Contraband, 25) { legal = false },
        };

        static Dictionary<string, ItemDef> _byId;

        public static ItemDef Get(string id)
        {
            if (_byId == null)
            {
                var d = new Dictionary<string, ItemDef>();
                foreach (var i in All) d[i.id] = i;
                _byId = d;
            }
            return id != null && _byId.TryGetValue(id, out var item) ? item : null;
        }
    }

    [Serializable]
    public class Inventory : IJsonWritable
    {
        public Dictionary<string, int> items = new Dictionary<string, int>();

        public int Count(string id) => items.TryGetValue(id, out int c) ? c : 0;
        public bool Has(string id, int n = 1) => Count(id) >= n;

        public void Add(string id, int n = 1)
        {
            if (n <= 0) return;
            items[id] = Count(id) + n;
        }

        public bool Remove(string id, int n = 1)
        {
            int c = Count(id);
            if (c < n) return false;
            if (c == n) items.Remove(id); else items[id] = c - n;
            return true;
        }

        public int CountCategory(ItemCategory cat)
        {
            int s = 0;
            foreach (var kv in items) { var d = ItemCatalog.Get(kv.Key); if (d != null && d.category == cat) s += kv.Value; }
            return s;
        }

        public int RemoveCategory(ItemCategory cat)
        {
            var remove = new List<string>();
            int n = 0;
            foreach (var kv in items) { var d = ItemCatalog.Get(kv.Key); if (d != null && d.category == cat) { remove.Add(kv.Key); n += kv.Value; } }
            foreach (var r in remove) items.Remove(r);
            return n;
        }

        public Dictionary<string, object> ToJson()
        {
            var d = new Dictionary<string, object>();
            foreach (var kv in items) d[kv.Key] = kv.Value;
            return d;
        }

        public static Inventory FromJson(object o)
        {
            var inv = new Inventory();
            if (o is Dictionary<string, object> d)
                foreach (var kv in d) inv.items[kv.Key] = (int)JsonObj.ToF(kv.Value);
            return inv;
        }
    }

    /// <summary>How the player character looks; also sent to other players online.</summary>
    [Serializable]
    public class Appearance : IJsonWritable
    {
        public int gender;         // 0 = male, 1 = female
        public int skinTone = 2;   // index into palette
        public int hairStyle = 1;  // 0 bald, 1 short, 2 medium, 3 long, 4 bun
        public int hairColor = 1;
        public int topColor = 3;
        public int bottomColor = 1;
        public int shoeColor = 0;
        public int topStyle;       // 0 t-shirt, 1 jacket, 2 hoodie, 3 shirt
        public float height = 1f;

        public static readonly ColorF[] SkinTones =
        {
            ColorF.FromHex("F3D7C3"), ColorF.FromHex("E8BFA0"), ColorF.FromHex("D9A47E"), ColorF.FromHex("C08660"), ColorF.FromHex("8E5A3C"), ColorF.FromHex("5E3B27"),
        };
        public static readonly ColorF[] HairColors =
        {
            ColorF.FromHex("1C1410"), ColorF.FromHex("3B2A1E"), ColorF.FromHex("6B4A2F"), ColorF.FromHex("A7804F"), ColorF.FromHex("D8B878"), ColorF.FromHex("8C2F1C"), ColorF.FromHex("9A9A9A"),
        };
        public static readonly ColorF[] ClothColors =
        {
            ColorF.FromHex("1F1F24"), ColorF.FromHex("2E3A59"), ColorF.FromHex("5A6B7D"), ColorF.FromHex("8E1E2C"), ColorF.FromHex("2F5D3A"), ColorF.FromHex("C9A227"),
            ColorF.FromHex("E8E4DA"), ColorF.FromHex("6A4B3A"), ColorF.FromHex("D35F2A"), ColorF.FromHex("3A7CA5"), ColorF.FromHex("7B4F9D"), ColorF.FromHex("A3A3A3"),
        };

        public Appearance Clone() => (Appearance)MemberwiseClone();

        public static Appearance Random(Rng rng)
        {
            return new Appearance
            {
                gender = rng.Range(0, 2), skinTone = rng.Range(0, 4), hairStyle = rng.Range(0, 5), hairColor = rng.Range(0, HairColors.Length),
                topColor = rng.Range(0, ClothColors.Length), bottomColor = rng.Range(0, 3), shoeColor = rng.Range(0, ClothColors.Length),
                topStyle = rng.Range(0, 4), height = rng.Range(0.93f, 1.07f),
            };
        }

        public Dictionary<string, object> ToJson() => new Dictionary<string, object>
        {
            { "g", gender }, { "skin", skinTone }, { "hs", hairStyle }, { "hc", hairColor }, { "top", topColor }, { "bot", bottomColor },
            { "shoe", shoeColor }, { "ts", topStyle }, { "h", height },
        };

        public static Appearance FromJson(object o)
        {
            var j = new JsonObj(o);
            return new Appearance
            {
                gender = j.Int("g"), skinTone = j.Int("skin", 2), hairStyle = j.Int("hs", 1), hairColor = j.Int("hc", 1), topColor = j.Int("top", 3),
                bottomColor = j.Int("bot", 1), shoeColor = j.Int("shoe"), topStyle = j.Int("ts"), height = j.Float("h", 1f),
            };
        }

        /// <summary>Compact encoding for the network.</summary>
        public int Pack() => (gender & 1) | (skinTone & 7) << 1 | (hairStyle & 7) << 4 | (hairColor & 15) << 7 | (topColor & 15) << 11 |
                             (bottomColor & 15) << 15 | (shoeColor & 15) << 19 | (topStyle & 3) << 23 | (Mathx.Clamp((int)((height - 0.85f) * 100f), 0, 31) << 25);

        public static Appearance Unpack(int v) => new Appearance
        {
            gender = v & 1, skinTone = (v >> 1) & 7, hairStyle = (v >> 4) & 7, hairColor = (v >> 7) & 15, topColor = (v >> 11) & 15,
            bottomColor = (v >> 15) & 15, shoeColor = (v >> 19) & 15, topStyle = (v >> 23) & 3, height = 0.85f + ((v >> 25) & 31) / 100f,
        };
    }

    /// <summary>Licences, diplomas and certificates that unlock jobs.</summary>
    public static class Qualifications
    {
        public const string LicenseB = "license_b";
        public const string LicenseCD = "license_cd";
        public const string DegreeIT = "degree_it";
        public const string DegreeMedical = "degree_medical";
        public const string DegreeTeaching = "degree_teaching";
        public const string CertElectric = "cert_electric";
        public const string CertFirstAid = "cert_first_aid";
        public const string CertSki = "cert_ski";
        public const string CertCrane = "cert_crane";
        public const string CertGuide = "cert_guide";
        public const string CertPharmacy = "cert_pharmacy";
        public const string PoliceAcademy = "police_academy";

        public sealed class Course
        {
            public string id;
            public LocText name;
            public LocText provider;
            public int cost;
            public int hours;
            public string requires;
        }

        public static readonly List<Course> Courses = new List<Course>
        {
            new Course { id = LicenseB, name = new LocText("Driving licence (cat. B)", "Permis de conducere categoria B"), provider = new LocText("Volan Driving School", "Școala de Șoferi Volan"), cost = 2600, hours = 30 },
            new Course { id = LicenseCD, name = new LocText("Professional licence (C+D)", "Permis profesional C+D"), provider = new LocText("Volan Driving School", "Școala de Șoferi Volan"), cost = 5200, hours = 60, requires = LicenseB },
            new Course { id = DegreeIT, name = new LocText("Programming bootcamp", "Curs intensiv de programare"), provider = new LocText("Transilvania University", "Universitatea Transilvania"), cost = 4500, hours = 120 },
            new Course { id = DegreeMedical, name = new LocText("Nursing school", "Școala postliceală sanitară"), provider = new LocText("Sanitary College", "Școala Sanitară"), cost = 3800, hours = 140 },
            new Course { id = DegreeTeaching, name = new LocText("Teaching certification", "Modulul psihopedagogic"), provider = new LocText("Transilvania University", "Universitatea Transilvania"), cost = 2200, hours = 80 },
            new Course { id = CertElectric, name = new LocText("Licensed electrician (ANRE)", "Electrician autorizat ANRE"), provider = new LocText("Training Centre", "Centrul de formare"), cost = 1800, hours = 50 },
            new Course { id = CertFirstAid, name = new LocText("First aid", "Prim ajutor"), provider = new LocText("Red Cross", "Crucea Roșie"), cost = 350, hours = 8 },
            new Course { id = CertSki, name = new LocText("Ski instructor", "Instructor de schi"), provider = new LocText("Poiana Ski School", "Școala de Schi Poiana"), cost = 2900, hours = 60 },
            new Course { id = CertCrane, name = new LocText("Crane operator (ISCIR)", "Macaragiu autorizat ISCIR"), provider = new LocText("Training Centre", "Centrul de formare"), cost = 2400, hours = 40 },
            new Course { id = CertGuide, name = new LocText("Tour guide licence", "Atestat de ghid turistic"), provider = new LocText("Tourism school", "Școala de turism"), cost = 1500, hours = 30 },
            new Course { id = CertPharmacy, name = new LocText("Pharmacy assistant", "Asistent de farmacie"), provider = new LocText("Sanitary College", "Școala Sanitară"), cost = 3500, hours = 120 },
            new Course { id = PoliceAcademy, name = new LocText("Police agent school", "Școala de agenți de poliție"), provider = new LocText("Police school", "Școala de poliție"), cost = 0, hours = 160 },
        };

        public static Course Get(string id)
        {
            foreach (var c in Courses) if (c.id == id) return c;
            return null;
        }
    }
}
