using System;
using System.Collections.Generic;
using Brasov.Jobs;
using Brasov.Sim;

namespace Brasov.Content
{
    /// <summary>A named character (story NPC or phone contact). All of them are fictional.</summary>
    public sealed class NpcDef
    {
        public string id;
        public string name;
        public LocText role;
        public Appearance look;
        /// <summary>Voice pitch multiplier for the procedural voice (1 = average).</summary>
        public float voice = 1f;
        public bool darkOnly;
        /// <summary>Where the character usually is (story place, POI or landmark id).</summary>
        public string home;
    }

    public enum ContactKind { Family, Friend, Neighbour, Work, Service, Emergency, Police, Gang, Business, Player }

    public sealed class ContactDef
    {
        public string id;
        public string name;
        public LocText role;
        public string number;
        public ContactKind kind;
        public bool darkOnly;
        /// <summary>In the phone from the start of a new game.</summary>
        public bool knownAtStart;
        /// <summary>Linked NPC (for the portrait), may be null for services.</summary>
        public string npc;
        public LocText voicemail;
        /// <summary>What calling this number does when no story call is pending.</summary>
        public ServiceAction service;
    }

    /// <summary>Calling some numbers does something in the game.</summary>
    public enum ServiceAction { None, Talk, Taxi, FoodDelivery, Emergency, TowTruck, Bank, Doctor }

    public static class Cast
    {
        static Appearance A(int gender, int skin, int hair, int hairColor, int top, int bottom, int topStyle, float height) => new Appearance
        {
            gender = gender, skinTone = skin, hairStyle = hair, hairColor = hairColor, topColor = top, bottomColor = bottom, topStyle = topStyle, height = height,
        };

        public static readonly NpcDef[] All =
        {
            new NpcDef { id = "mama", name = "Mama", role = new LocText("Your mother", "Mama ta"), look = A(1, 1, 4, 5, 6, 1, 1, 0.95f), voice = 1.12f, home = "mama_home" },
            new NpcDef { id = "costel", name = "Nea Costel", role = new LocText("Neighbour, retired tram driver", "Vecin, vatman pensionar"), look = A(0, 2, 0, 6, 9, 2, 1, 0.97f), voice = 0.82f, home = "costel_bench" },
            new NpcDef { id = "viorica", name = "Doamna Viorica", role = new LocText("Block administrator", "Administratoarea blocului"), look = A(1, 1, 4, 4, 5, 1, 3, 0.93f), voice = 1.18f, home = "player_home" },
            new NpcDef { id = "radu", name = "Radu", role = new LocText("Old school friend, courier dispatcher", "Prieten din liceu, dispecer la curierat"), look = A(0, 2, 1, 1, 3, 1, 2, 1.02f), voice = 0.98f, home = "courier_depot" },
            new NpcDef { id = "ioana", name = "Ioana Marin", role = new LocText("Journalist at Ecoul Bârsei", "Jurnalistă la Ecoul Bârsei"), look = A(1, 2, 3, 2, 7, 1, 1, 1f), voice = 1.1f, home = "newsroom" },
            new NpcDef { id = "albu", name = "Domnul Albu", role = new LocText("Property developer", "Dezvoltator imobiliar"), look = A(0, 1, 1, 6, 0, 0, 3, 1.04f), voice = 0.9f, home = "albu_office" },
            new NpcDef { id = "gica", name = "Gică", role = new LocText("Mechanic at the Garages", "Mecanic la Garaje"), look = A(0, 3, 1, 0, 1, 1, 2, 1.01f), voice = 0.94f, home = "gang_garages" },
            new NpcDef { id = "pop", name = "Agent Pop", role = new LocText("Police officer", "Agent principal de poliție"), look = A(0, 2, 1, 1, 2, 2, 1, 1.05f), voice = 0.88f, home = "police_hq" },
            new NpcDef { id = "lili", name = "Doamna Lili", role = new LocText("Neighbour, 3rd floor", "Vecină, etajul 3"), look = A(1, 1, 4, 4, 8, 1, 1, 0.92f), voice = 1.2f, home = "player_home" },
            new NpcDef { id = "fanel", name = "Domnul Fănel", role = new LocText("Neighbour, owns three cars", "Vecin, are trei mașini"), look = A(0, 2, 0, 6, 4, 2, 0, 0.98f), voice = 0.86f, home = "player_home" },
            new NpcDef { id = "andreea", name = "Andreea Popescu", role = new LocText("Neighbour, young mother", "Vecină, mamă tânără"), look = A(1, 2, 2, 1, 10, 1, 2, 1f), voice = 1.14f, home = "player_home" },
            new NpcDef { id = "lupu", name = "Lupu", role = new LocText("Rides with the Pack", "Membru al Haitei"), look = A(0, 2, 0, 0, 0, 0, 1, 1.06f), voice = 0.8f, darkOnly = true, home = "nonstop_astra" },
            new NpcDef { id = "avocatul", name = "Avocatul", role = new LocText("\"Consultant\" for the Ravens", "„Consultant” al Corbilor"), look = A(0, 1, 1, 6, 0, 0, 3, 1f), voice = 0.92f, darkOnly = true, home = "betting_astra" },
        };

        public static NpcDef Get(string id)
        {
            foreach (var n in All) if (n.id == id) return n;
            return null;
        }

        public static string NameOf(string speaker, string playerName)
        {
            if (speaker == "player") return string.IsNullOrEmpty(playerName) ? Loc.T("You", "Tu") : playerName;
            if (speaker == "narrator") return "";
            var n = Get(speaker);
            if (n != null) return n.name;
            var c = ContactBook.Get(speaker);
            return c != null ? c.name : speaker;
        }
    }

    public static class ContactBook
    {
        public static readonly ContactDef[] All =
        {
            new ContactDef { id = "mama", name = "Mama", npc = "mama", kind = ContactKind.Family, number = "0700 100 101", knownAtStart = true, service = ServiceAction.Talk,
                role = new LocText("Mum", "Mama"), voicemail = new LocText("Mum doesn't know how voicemail works.", "Mama nu știe cum funcționează mesageria vocală.") },
            new ContactDef { id = "costel", name = "Nea Costel", npc = "costel", kind = ContactKind.Neighbour, number = "0700 100 202", service = ServiceAction.Talk,
                role = new LocText("Neighbour", "Vecin"), voicemail = new LocText("The number you called is busy. Nea Costel is probably on the bench.", "Numărul apelat este ocupat. Nea Costel e probabil pe bancă.") },
            new ContactDef { id = "viorica", name = "Doamna Viorica (Admin)", npc = "viorica", kind = ContactKind.Neighbour, number = "0700 100 303", service = ServiceAction.Talk,
                role = new LocText("Block administrator", "Administratoare bloc"), voicemail = new LocText("\"Leave a message after the beep. Office hours: Tuesday 18-19.\"", "„Lăsați un mesaj după semnal. Program: marți 18-19.”") },
            new ContactDef { id = "radu", name = "Radu", npc = "radu", kind = ContactKind.Friend, number = "0700 100 404", knownAtStart = true, service = ServiceAction.Talk,
                role = new LocText("Friend", "Prieten"), voicemail = new LocText("\"Radu here, I'm driving, text me!\"", "„Sunt Radu, conduc, dă-mi mesaj!”") },
            new ContactDef { id = "ioana", name = "Ioana (Ecoul Bârsei)", npc = "ioana", kind = ContactKind.Work, number = "0700 100 505", service = ServiceAction.Talk,
                role = new LocText("Journalist", "Jurnalistă"), voicemail = new LocText("\"Ioana Marin, Ecoul Bârsei. If it's a tip, send it by message.\"", "„Ioana Marin, Ecoul Bârsei. Dacă e un pont, trimite-l prin mesaj.”") },
            new ContactDef { id = "albu", name = "Albu Imobiliare", npc = "albu", kind = ContactKind.Business, number = "0268 100 600", service = ServiceAction.Talk,
                role = new LocText("Property developer", "Dezvoltator imobiliar"), voicemail = new LocText("\"Albu Imobiliare — building the future of Brașov. Our office is closed.\"", "„Albu Imobiliare — construim viitorul Brașovului. Biroul nostru este închis.”") },
            new ContactDef { id = "gica", name = "Gică", npc = "gica", kind = ContactKind.Friend, number = "0700 100 707", service = ServiceAction.Talk,
                role = new LocText("Mechanic", "Mecanic"), voicemail = new LocText("\"If it's about a car, come to the Garages.\"", "„Dacă e de mașină, vino la Garaje.”") },
            new ContactDef { id = "pop", name = "Agent Pop", npc = "pop", kind = ContactKind.Police, number = "0268 100 808", service = ServiceAction.Talk,
                role = new LocText("Police officer", "Agent de poliție"), voicemail = new LocText("\"Agent Pop. For emergencies, call 112.\"", "„Agent Pop. Pentru urgențe sunați la 112.”") },
            new ContactDef { id = "lupu", name = "Lupu", npc = "lupu", kind = ContactKind.Gang, number = "0700 666 101", darkOnly = true, service = ServiceAction.Talk,
                role = new LocText("The Pack", "Haita"), voicemail = new LocText("Nobody answers. Nobody ever answers.", "Nu răspunde nimeni. Nu răspunde niciodată nimeni.") },
            new ContactDef { id = "avocatul", name = "Avocatul", npc = "avocatul", kind = ContactKind.Gang, number = "0700 666 202", darkOnly = true, service = ServiceAction.Talk,
                role = new LocText("The Ravens", "Corbii"), voicemail = new LocText("\"The consultant is in a meeting.\"", "„Consultantul este în ședință.”") },

            new ContactDef { id = "s_112", name = "112", kind = ContactKind.Emergency, number = "112", knownAtStart = true, service = ServiceAction.Emergency,
                role = new LocText("Emergency (ambulance, police, fire)", "Urgențe (ambulanță, poliție, pompieri)") },
            new ContactDef { id = "s_taxi", name = "Taxi Cerbul Galben", kind = ContactKind.Service, number = "0268 100 900", knownAtStart = true, service = ServiceAction.Taxi,
                role = new LocText("Taxi dispatch", "Dispecerat taxi") },
            new ContactDef { id = "s_food", name = "FoameApp", kind = ContactKind.Service, number = "0268 100 901", knownAtStart = true, service = ServiceAction.FoodDelivery,
                role = new LocText("Food delivery", "Livrare mâncare") },
            new ContactDef { id = "s_tow", name = "Tractări Non-Stop", kind = ContactKind.Service, number = "0700 100 902", knownAtStart = true, service = ServiceAction.TowTruck,
                role = new LocText("Tow truck", "Tractări auto") },
            new ContactDef { id = "s_bank", name = "Banca Bârsei", kind = ContactKind.Service, number = "0268 100 903", knownAtStart = true, service = ServiceAction.Bank,
                role = new LocText("Bank helpline", "Linia bancii") },
            new ContactDef { id = "s_doctor", name = "Dr. Ionescu", kind = ContactKind.Service, number = "0268 100 904", knownAtStart = true, service = ServiceAction.Doctor,
                role = new LocText("Family doctor", "Medic de familie") },
        };

        public static ContactDef Get(string id)
        {
            foreach (var c in All) if (c.id == id) return c;
            return null;
        }

        public static ContactDef ByNumber(string number)
        {
            string n = Digits(number);
            foreach (var c in All) if (Digits(c.number) == n) return c;
            return null;
        }

        static string Digits(string s)
        {
            if (s == null) return "";
            var b = new System.Text.StringBuilder();
            foreach (char ch in s) if (char.IsDigit(ch)) b.Append(ch);
            return b.ToString();
        }

        public static List<ContactDef> StartingContacts()
        {
            var l = new List<ContactDef>();
            foreach (var c in All) if (c.knownAtStart) l.Add(c);
            return l;
        }

        /// <summary>Contact for the boss of a job (created when the player is hired).</summary>
        public static ContactDef Boss(JobDef job) => new ContactDef
        {
            id = "boss_" + job.id, name = Loc.T("Boss", "Șeful") + " — " + job.employer.Value, kind = ContactKind.Work, service = ServiceAction.Talk,
            number = "0268 2" + (Rng.StableHash(job.id) & 0xFFFF).ToString("00000").Substring(0, 2) + " " + (Rng.StableHash(job.id + "x") & 0x3FF).ToString("000"),
            role = job.employer,
        };

        /// <summary>Another online player.</summary>
        public static ContactDef Player(string playerId, string name) => new ContactDef
        {
            id = "player:" + playerId, name = name, kind = ContactKind.Player, service = ServiceAction.Talk, number = "online",
            role = new LocText("Online player", "Jucător online"),
        };
    }

    /// <summary>Small talk when the player calls someone and the story has nothing to say.</summary>
    public static class CallScripts
    {
        public static DialogueTree Ambient(string contactId, int seed, GameTime t, IDialogueHost host)
        {
            var rng = new Rng((int)Rng.Hash(seed, t.day * 24 + t.HourInt, Rng.StableHash(contactId)));
            var b = new DialogueBuilder("ambient_" + contactId, true);
            bool late = t.HourInt >= 23 || t.HourInt < 7;
            switch (contactId)
            {
                case "mama":
                    if (late)
                    {
                        b.Line("mama", "It's the middle of the night! Did something happen?", "E miezul nopții! S-a întâmplat ceva?")
                         .Line("player", "No, no, I just wanted to hear you.", "Nu, nu, voiam doar să te aud.")
                         .Line("mama", "Go to sleep, you have work tomorrow. I love you.", "Du-te la culcare, mâine ai serviciu. Te iubesc.").End();
                        break;
                    }
                    switch (rng.Range(0, 4))
                    {
                        case 0:
                            b.Line("mama", "Have you eaten? Don't tell me you had shaorma again.", "Ai mâncat? Nu-mi spune că iar ai mâncat shaorma.")
                             .Line("player", "I ate, Mum.", "Am mâncat, mamă.")
                             .Line("mama", "I made sarmale. Come by on Sunday, I'll pack you some.", "Am făcut sarmale. Treci duminică, îți pun la pachet.").End();
                            break;
                        case 1:
                            b.Line("mama", "Did you pay the maintenance? Viorica called me.", "Ai plătit întreținerea? M-a sunat Viorica.")
                             .Line("player", "She called you?!", "Te-a sunat pe tine?!")
                             .Line("mama", "We went to school together. Pay it, don't embarrass me.", "Am fost colege de școală. Plătește, nu mă face de râs.").End();
                            break;
                        case 2:
                            b.Line("mama", "Put on a hat, it's cold. The radio said minus ten.", "Pune-ți căciulă, e frig. Au zis la radio minus zece.")
                             .Line("player", "Mum, it's not even winter.", "Mamă, nici nu e iarnă.")
                             .Line("mama", "In Brașov it's always almost winter.", "La Brașov e mereu aproape iarnă.").End();
                            break;
                        default:
                            b.Line("mama", "Your cousin got married. When is it your turn?", "Vărul tău s-a însurat. Când vine rândul tău?")
                             .Line("player", "I have to go, Mum, my bus is here!", "Trebuie să închid, mamă, a venit autobuzul!")
                             .Line("mama", "Always the bus...", "Mereu autobuzul...").End();
                            break;
                    }
                    break;
                case "radu":
                    b.Line("radu", "Hey! I'm between two deliveries, talk fast.", "Salut! Sunt între două livrări, zi repede.")
                     .Line("player", "Any work going?", "E ceva de muncă?")
                     .Line("radu", "Always. The Jobs app on your phone has everything — couriers, the bakery, the call centre. Weekend shifts pay better.",
                           "Mereu. Aplicația Joburi de pe telefon are tot — curierat, covrigărie, call-center. Turele de weekend se plătesc mai bine.")
                     .Line("radu", "And if it snows, take food deliveries. Everybody orders, nobody wants to ride.", "Și dacă ninge, ia livrări de mâncare. Toată lumea comandă, nimeni nu vrea să meargă.").End();
                    break;
                case "costel":
                    switch (rng.Range(0, 3))
                    {
                        case 0:
                            b.Line("costel", "Did you know there were trams in Brașov until 2006? I drove line 101 for thirty years.", "Știai că la Brașov au fost tramvaie până în 2006? Am condus pe 101 treizeci de ani.")
                             .Line("player", "You told me, Nea Costel.", "Mi-ai mai zis, nea Costel.")
                             .Line("costel", "Then I'll tell you again. Good things should be said twice.", "Atunci îți mai zic o dată. Lucrurile bune trebuie zise de două ori.").End();
                            break;
                        case 1:
                            b.Line("costel", "Somebody parked on the grass again. A black SUV. I wrote down the number.", "Iar a parcat unul pe iarbă. Un SUV negru. I-am notat numărul.")
                             .Line("costel", "Not that the police care. But I care.", "Nu că i-ar păsa poliției. Dar îmi pasă mie.").End();
                            break;
                        default:
                            b.Line("costel", "Come down to the bench. I have plum brandy and stories.", "Coboară la bancă. Am țuică și povești.")
                             .Line("player", "Maybe later.", "Poate mai târziu.")
                             .Line("costel", "Later I'll have only the stories.", "Mai târziu o să am doar poveștile.").End();
                            break;
                    }
                    break;
                case "viorica":
                    b.Line("viorica", "Yes? Is it about the maintenance or about the lift?", "Da? E pentru întreținere sau pentru lift?")
                     .Opt("The maintenance.", "Pentru întreținere.", "pay")
                     .Opt("The lift.", "Pentru lift.", "lift")
                     .Node("pay", "viorica", "You can pay at the bank or in person on Tuesdays. Cash only, I don't trust apps.", "Poți plăti la bancă sau la mine marțea. Doar numerar, nu am încredere în aplicații.").End()
                     .Node("lift", "viorica", "The repairman comes Monday. Or the Monday after. Take the stairs, it's healthy.", "Vine reparatorul luni. Sau lunea viitoare. Urcă pe scări, e sănătos.").End();
                    break;
                case "ioana":
                    b.Line("ioana", "Ioana. I'm on a deadline — anything new?", "Ioana. Am deadline — ceva nou?")
                     .Line("player", "Just checking in.", "Doar voiam să te salut.")
                     .Line("ioana", "Then send me photos of every new building site you pass. I pay for good ones.", "Atunci trimite-mi poze cu fiecare șantier nou pe lângă care treci. Plătesc pentru cele bune.").End();
                    break;
                case "gica":
                    b.Line("gica", "Garages, Gică speaking. Car trouble?", "Garaje, Gică la telefon. Probleme cu mașina?")
                     .Line("player", "Just saying hi.", "Doar te salut.")
                     .Line("gica", "Then come with beer. And not the cheap kind.", "Atunci vino cu bere. Și nu din aia ieftină.")
                     .Line("gica", "If you ever want real money, you know where I am.", "Dacă vrei vreodată bani adevărați, știi unde mă găsești.").If("dark").End();
                    break;
                case "pop":
                    b.Line("pop", "Agent Pop. Is this an emergency?", "Agent Pop. E o urgență?")
                     .Line("player", "No, sir.", "Nu, domnule.")
                     .Line("pop", "Then don't use this number for small talk.", "Atunci nu folosi numărul ăsta pentru conversații.").End();
                    break;
                case "albu":
                    b.Line("albu", "Albu. Have you reconsidered my offer? Everyone has a price.", "Albu. V-ați gândit la oferta mea? Toată lumea are un preț.")
                     .Line("player", "Not everyone.", "Nu toată lumea.")
                     .Line("albu", "Then you haven't heard the right number yet.", "Atunci încă n-ați auzit cifra potrivită.").End();
                    break;
                case "lupu":
                    b.Line("lupu", "Don't call this number. I call you.", "Nu suna la numărul ăsta. Te sun eu.").End();
                    break;
                case "avocatul":
                    b.Line("avocatul", "My clients value discretion. So should you.", "Clienții mei prețuiesc discreția. Și tu ar trebui.").End();
                    break;
                default:
                    var c = ContactBook.Get(contactId);
                    if (c != null && c.voicemail.en != null && !c.voicemail.IsEmpty) b.Line("narrator", c.voicemail.en, c.voicemail.ro).End();
                    else b.Line("narrator", "No answer.", "Nu răspunde nimeni.").End();
                    break;
            }
            return b.Build();
        }

        /// <summary>Calls to services: the game performs the action after the call.</summary>
        public static DialogueTree Service(ServiceAction a)
        {
            var b = new DialogueBuilder("service_" + a, true);
            switch (a)
            {
                case ServiceAction.Taxi:
                    b.Line("narrator", "Taxi Cerbul Galben, good evening. Where are you?", "Taxi Cerbul Galben, bună seara. Unde sunteți?")
                     .Line("player", "I'll send you my location.", "Vă trimit locația.")
                     .Line("narrator", "A car is on its way. Four minutes. Fare 3.5 lei per km.", "O mașină e pe drum. Patru minute. Tariful e 3,5 lei pe km.").Do("taxi:call").End();
                    break;
                case ServiceAction.FoodDelivery:
                    b.Line("narrator", "FoameApp. Usual order? Shaorma with everything, 34 lei plus delivery.", "FoameApp. Comanda obișnuită? Shaorma cu de toate, 34 lei plus livrarea.")
                     .Opt("Yes, please.", "Da, vă rog.", "ok")
                     .Opt("Never mind.", "Lăsați.", null)
                     .Node("ok", "narrator", "A rider is on the way. About 25 minutes.", "Un curier e pe drum. Cam 25 de minute.").Do("food:order").End();
                    break;
                case ServiceAction.Emergency:
                    b.Line("narrator", "112, what is your emergency?", "112, care este urgența?")
                     .Opt("I need an ambulance.", "Am nevoie de o ambulanță.", "amb", "emergency:ambulance")
                     .Opt("I need the police.", "Am nevoie de poliție.", "pol", "emergency:police")
                     .Opt("There's a fire!", "E un incendiu!", "fire", "emergency:fire")
                     .Opt("A bear is near the bins!", "E un urs lângă tomberoane!", "bear", "emergency:bear")
                     .Opt("Sorry, wrong number.", "Scuzați, am greșit.", "prank")
                     .Node("amb", "narrator", "An ambulance is on its way. Stay where you are.", "O ambulanță este pe drum. Rămâneți pe loc.").End()
                     .Node("pol", "narrator", "A patrol car is on its way.", "Un echipaj de poliție este pe drum.").End()
                     .Node("fire", "narrator", "Firefighters are on their way. Get out of the building.", "Pompierii sunt pe drum. Ieșiți din clădire.").End()
                     .Node("bear", "narrator", "We're sending the intervention team. Stay inside and keep away from the bear.", "Trimitem echipa de intervenție. Rămâneți în casă și stați departe de urs.").End()
                     .Node("prank", "narrator", "Calling 112 without an emergency is an offence. Have a good day.", "Apelarea nejustificată a 112 este contravenție. O zi bună.").End();
                    break;
                case ServiceAction.TowTruck:
                    b.Line("narrator", "Tractări Non-Stop. Broken down? 250 lei anywhere in the city.", "Tractări Non-Stop. V-ați stricat? 250 de lei oriunde în oraș.")
                     .Opt("Send the truck.", "Trimiteți platforma.", "ok", "tow:call")
                     .Opt("I'll manage.", "Mă descurc.", null)
                     .Node("ok", "narrator", "Twenty minutes. Don't leave the car.", "Douăzeci de minute. Nu lăsați mașina.").End();
                    break;
                case ServiceAction.Bank:
                    b.Line("narrator", "Banca Bârsei. Your balance has been sent by message. For fraud, press 1.", "Banca Bârsei. Soldul v-a fost trimis prin mesaj. Pentru fraude, tastați 1.")
                     .Do("bank:balance").End();
                    break;
                case ServiceAction.Doctor:
                    b.Line("narrator", "Dr. Ionescu's office. The doctor can see you today between 14 and 18. Bring your ID card.", "Cabinetul doctorului Ionescu. Doctorul vă poate primi azi între 14 și 18. Aduceți buletinul.")
                     .Do("doctor:appointment").End();
                    break;
                default:
                    b.Line("narrator", "No answer.", "Nu răspunde nimeni.").End();
                    break;
            }
            return b.Build();
        }
    }

    /// <summary>A text message waiting to arrive at a given time.</summary>
    public struct ScheduledMessage
    {
        public float minute;
        public string from;
        public LocText text;
        public bool darkOnly;
        /// <summary>Tag for the game: "scam" messages offer a link that loses money if opened.</summary>
        public string tag;
    }

    public sealed class PhoneEventContext
    {
        public int seed;
        public int day;
        public bool darkContent;
        public bool employed;
        public long unpaidBills;
        public int storyChapter = -1;
        public float snowCover;
        public bool bearAlertToday;
    }

    /// <summary>Messages the phone receives during a day. Deterministic per (seed, day) with the given context.</summary>
    public static class PhoneEvents
    {
        public static List<ScheduledMessage> ForDay(PhoneEventContext c)
        {
            var list = new List<ScheduledMessage>();
            var date = GameTime.Epoch.AddDays(c.day);
            var rng = new Rng((int)Rng.Hash(c.seed, c.day, 0x5A5));

            if (date.Day == 1)
                list.Add(Msg(560f, "viorica", "Good morning! The maintenance list is on the board at entrance B. Deadline: the 25th. Thank you, Viorica",
                    "Bună dimineața! Lista de întreținere e afișată la scara B. Termen: 25. Mulțumesc, Viorica"));
            if (c.unpaidBills > 0 && (date.Day == 20 || date.Day == 26))
                list.Add(Msg(610f, "viorica", $"Reminder: you owe {Loc.Lei(c.unpaidBills)}. After the 25th there are penalties. Viorica",
                    $"Vă reamintesc: aveți de plată {Loc.Lei(c.unpaidBills)}. După data de 25 se aplică penalități. Viorica"));
            if (date.DayOfWeek == DayOfWeek.Sunday && rng.Chance(0.6f))
                list.Add(Msg(600f + rng.Range(0, 120), "mama", "Come for lunch? I made ciorbă. Bring nothing, I have everything.",
                    "Vii la masă? Am făcut ciorbă. Nu aduce nimic, am de toate."));
            if (!c.employed && rng.Chance(0.5f))
                list.Add(Msg(540f + rng.Range(0, 300), "radu", "They're hiring couriers at RapidColet. Tell them I sent you!",
                    "Se angajează curieri la RapidColet. Spune-le că te-am trimis eu!"));
            if (c.bearAlertToday)
                list.Add(new ScheduledMessage
                {
                    minute = 390f, from = "RO-ALERT", tag = "alert",
                    text = new LocText("RO-ALERT: A bear has been reported in a residential area. Stay indoors, keep away, call 112.",
                        "RO-ALERT: A fost semnalată prezența unui urs într-o zonă locuită. Rămâneți în casă, păstrați distanța, sunați la 112."),
                });
            var w = WeatherModel.ForDay(c.seed, c.day);
            if (w.morning == WeatherKind.Blizzard || w.afternoon == WeatherKind.Blizzard)
                list.Add(new ScheduledMessage
                {
                    minute = 360f, from = "RO-ALERT", tag = "alert",
                    text = new LocText("RO-ALERT: ORANGE WARNING for heavy snow and blizzard. Avoid travel if possible.",
                        "RO-ALERT: COD PORTOCALIU de ninsori abundente și viscol. Evitați deplasările."),
                });

            // Classic scam messages. Opening the link in the phone costs money; ignoring it is the right call.
            if (rng.Chance(0.12f))
                list.Add(new ScheduledMessage
                {
                    minute = 700f + rng.Range(0, 400), from = "+40 7xx", tag = "scam",
                    text = rng.Chance(0.5f)
                        ? new LocText("Your parcel is held at customs. Pay the 2.99 lei fee here: http://colet-vama.example", "Coletul dvs. este reținut în vamă. Achitați taxa de 2,99 lei aici: http://colet-vama.example")
                        : new LocText("Banca Bârsei: your card has been blocked. Confirm your details: http://banca-barsei.example", "Banca Bârsei: cardul dvs. a fost blocat. Confirmați datele: http://banca-barsei.example"),
                });

            if (rng.Chance(0.2f))
                list.Add(Msg(1000f + rng.Range(0, 200), "costel", "There's a free parking space in front of the block. I'm guarding it for you. Hurry.",
                    "S-a eliberat un loc de parcare în fața blocului. Ți-l păzesc eu. Grăbește-te."));

            if (c.darkContent && rng.Chance(0.25f))
                list.Add(new ScheduledMessage
                {
                    minute = 1260f + rng.Range(0, 120), from = rng.Chance(0.5f) ? "lupu" : "gica", darkOnly = true, tag = "gang",
                    text = rng.Chance(0.5f)
                        ? new LocText("Got a delivery tonight. Good money, no questions. Interested?", "Am o livrare la noapte. Bani buni, fără întrebări. Te interesează?")
                        : new LocText("Race tonight at Coresi, after midnight. Bring a fast car.", "Cursă la noapte la Coresi, după miezul nopții. Vino cu o mașină rapidă."),
                });

            list.Sort((a, b) => a.minute.CompareTo(b.minute));
            return list;
        }

        static ScheduledMessage Msg(float minute, string from, string en, string ro) =>
            new ScheduledMessage { minute = minute, from = from, text = new LocText(en, ro) };
    }
}
