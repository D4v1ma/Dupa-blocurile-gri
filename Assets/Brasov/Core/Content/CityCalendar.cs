using System;
using System.Collections.Generic;
using Brasov.World;

namespace Brasov.Content
{
    public enum CityEventKind { Holiday, Festival, Market, Tradition, Concert, Sport, Culture, Fair }

    /// <summary>Something happening in the city on a given day (crowds, stalls, closed streets, news).</summary>
    public sealed class CityEvent
    {
        public string id;
        public LocText name;
        public LocText description;
        public CityEventKind kind;
        /// <summary>Landmark id where it takes place (may be null for city-wide events).</summary>
        public string landmarkId;
        public int startHour = 10, endHour = 22;
        /// <summary>0..1 how many extra pedestrians gather there.</summary>
        public float crowd = 0.5f;
        public bool publicHoliday;
        /// <summary>Streets around the place are closed to cars.</summary>
        public bool closesStreets;

        public V2 Position
        {
            get
            {
                var l = landmarkId != null ? BrasovMap.Landmark(landmarkId) : null;
                return l != null ? l.position : V2.Zero;
            }
        }

        public bool ActiveAt(int hour) => startHour <= endHour ? hour >= startHour && hour < endHour : hour >= startHour || hour < endHour;
    }

    /// <summary>
    /// Romanian public holidays and Brașov's yearly events: the Christmas market in Piața Sfatului,
    /// the Junii parade on the Sunday after Orthodox Easter, Brașov Days, 1 May at Solomon's Rocks...
    /// </summary>
    public static class CityCalendar
    {
        /// <summary>Orthodox Easter (Gregorian date), valid 1900-2099.</summary>
        public static DateTime OrthodoxEaster(int year)
        {
            int a = year % 4, b = year % 7, c = year % 19;
            int d = (19 * c + 15) % 30;
            int e = (2 * a + 4 * b - d + 34) % 7;
            int month = (d + e + 114) / 31;
            int day = (d + e + 114) % 31 + 1;
            return new DateTime(year, month, day).AddDays(13);
        }

        /// <summary>The Junii of Brașov ride from Șchei to Solomon's Rocks on the first Sunday after Easter.</summary>
        public static DateTime JuniiParade(int year) => OrthodoxEaster(year).AddDays(7);

        /// <summary>Christmas market in Piața Sfatului: from 25 November to 6 January.</summary>
        public static bool ChristmasMarketOpen(DateTime d) =>
            d.Month == 12 || d.Month == 11 && d.Day >= 25 || d.Month == 1 && d.Day <= 6;

        public static bool IsPublicHoliday(DateTime d) => HolidayName(d, out _);

        public static bool HolidayName(DateTime d, out LocText name)
        {
            int m = d.Month, day = d.Day;
            name = default;
            if (m == 1 && (day == 1 || day == 2)) { name = new LocText("New Year", "Anul Nou"); return true; }
            if (m == 1 && day == 6) { name = new LocText("Epiphany (Boboteaza)", "Boboteaza"); return true; }
            if (m == 1 && day == 7) { name = new LocText("St. John's Day", "Sfântul Ioan"); return true; }
            if (m == 1 && day == 24) { name = new LocText("Union Day", "Ziua Unirii Principatelor"); return true; }
            if (m == 5 && day == 1) { name = new LocText("Labour Day", "Ziua Muncii"); return true; }
            if (m == 6 && day == 1) { name = new LocText("Children's Day", "Ziua Copilului"); return true; }
            if (m == 8 && day == 15) { name = new LocText("Assumption of Mary", "Adormirea Maicii Domnului"); return true; }
            if (m == 11 && day == 30) { name = new LocText("St. Andrew's Day", "Sfântul Andrei"); return true; }
            if (m == 12 && day == 1) { name = new LocText("National Day", "Ziua Națională"); return true; }
            if (m == 12 && (day == 25 || day == 26)) { name = new LocText("Christmas", "Crăciunul"); return true; }

            var easter = OrthodoxEaster(d.Year);
            int rel = (int)(d.Date - easter).TotalDays;
            if (rel == -2) { name = new LocText("Good Friday", "Vinerea Mare"); return true; }
            if (rel == 0 || rel == 1) { name = new LocText("Easter", "Paștele"); return true; }
            if (rel == 49 || rel == 50) { name = new LocText("Pentecost (Rusalii)", "Rusaliile"); return true; }
            return false;
        }

        /// <summary>Every event on a date. Deterministic.</summary>
        public static List<CityEvent> EventsOn(DateTime d)
        {
            var list = new List<CityEvent>();
            int m = d.Month, day = d.Day;
            var easter = OrthodoxEaster(d.Year);
            int rel = (int)(d.Date - easter).TotalDays;

            if (HolidayName(d, out var hn))
                list.Add(new CityEvent { id = "holiday", name = hn, kind = CityEventKind.Holiday, publicHoliday = true, crowd = 0.3f, landmarkId = "council_square",
                    description = new LocText("Public holiday: offices are closed, the old town is full of families.", "Zi liberă legală: birourile sunt închise, centrul vechi e plin de familii.") });

            if (ChristmasMarketOpen(d))
                list.Add(new CityEvent
                {
                    id = "christmas_market", kind = CityEventKind.Market, landmarkId = "council_square", startHour = 10, endHour = 23, crowd = 0.9f,
                    name = new LocText("Christmas Market", "Târgul de Crăciun"),
                    description = new LocText("Wooden stalls, mulled wine, kürtős and a giant tree in front of the Council House.",
                        "Căsuțe de lemn, vin fiert, kürtős și un brad uriaș în fața Casei Sfatului."),
                });

            if (m == 12 && day == 31)
                list.Add(new CityEvent
                {
                    id = "new_year_eve", kind = CityEventKind.Concert, landmarkId = "council_square", startHour = 20, endHour = 3, crowd = 1f, closesStreets = true,
                    name = new LocText("New Year's Eve concert", "Revelionul în Piața Sfatului"),
                    description = new LocText("Open-air concert and fireworks over Tâmpa at midnight.", "Concert în aer liber și artificii deasupra Tâmpei la miezul nopții."),
                });

            if (m == 12 && day == 1)
                list.Add(new CityEvent
                {
                    id = "national_day", kind = CityEventKind.Tradition, landmarkId = "civic_center", startHour = 10, endHour = 14, crowd = 0.7f, closesStreets = true,
                    name = new LocText("National Day parade", "Parada de Ziua Națională"),
                    description = new LocText("Military parade, bean soup and flags everywhere.", "Paradă militară, fasole cu cârnați și steaguri peste tot."),
                });

            if (m == 1 && day == 6)
                list.Add(new CityEvent
                {
                    id = "boboteaza", kind = CityEventKind.Tradition, landmarkId = "st_nicholas", startHour = 8, endHour = 13, crowd = 0.6f,
                    name = new LocText("Blessing of the waters", "Sfințirea apelor"),
                    description = new LocText("Priests bless the water; people queue with bottles at St. Nicholas Church.", "Preoții sfințesc apa; lumea stă la coadă cu sticle la Biserica Sfântul Nicolae."),
                });

            if (m == 1 && day == 24)
                list.Add(new CityEvent
                {
                    id = "hora_unirii", kind = CityEventKind.Tradition, landmarkId = "council_square", startHour = 11, endHour = 14, crowd = 0.6f,
                    name = new LocText("Union Hora", "Hora Unirii"),
                    description = new LocText("A huge hora dance in Piața Sfatului.", "O horă uriașă în Piața Sfatului."),
                });

            if (m == 3 && day <= 8)
                list.Add(new CityEvent
                {
                    id = "martisor_fair", kind = CityEventKind.Fair, landmarkId = "council_square", startHour = 9, endHour = 20, crowd = 0.5f,
                    name = new LocText("Mărțișor fair", "Târgul de Mărțișor"),
                    description = new LocText("Stalls selling red-and-white charms and snowdrops for the first days of spring.", "Tarabe cu mărțișoare și ghiocei pentru primele zile de primăvară."),
                });

            if (rel >= -6 && rel <= 1)
                list.Add(new CityEvent
                {
                    id = "easter_fair", kind = CityEventKind.Fair, landmarkId = "council_square", startHour = 9, endHour = 21, crowd = 0.6f,
                    name = new LocText("Easter fair", "Târgul de Paști"),
                    description = new LocText("Painted eggs, cozonac and lamb at every corner.", "Ouă încondeiate, cozonac și miel la fiecare colț."),
                });

            if (rel == 7)
                list.Add(new CityEvent
                {
                    id = "junii", kind = CityEventKind.Tradition, landmarkId = "schei_gate", startHour = 8, endHour = 18, crowd = 1f, closesStreets = true,
                    name = new LocText("Parade of the Junii of Brașov", "Parada Junilor Brașovului"),
                    description = new LocText("Hundreds of riders in traditional costume ride from Șchei through the old town to Solomon's Rocks.",
                        "Sute de călăreți în costume tradiționale pleacă din Șchei, trec prin centrul vechi și urcă la Pietrele lui Solomon."),
                });

            if (m == 4 && day >= 20 && day <= 25)
                list.Add(new CityEvent
                {
                    id = "zilele_brasovului", kind = CityEventKind.Festival, landmarkId = "council_square", startHour = 12, endHour = 23, crowd = 0.9f,
                    name = new LocText("Brașov Days", "Zilele Brașovului"),
                    description = new LocText("The city's birthday: concerts, food stalls and fireworks.", "Ziua orașului: concerte, mâncare la tarabe și artificii."),
                });

            if (m == 5 && day == 1)
                list.Add(new CityEvent
                {
                    id = "mici_solomon", kind = CityEventKind.Tradition, landmarkId = "solomon_rocks", startHour = 10, endHour = 20, crowd = 0.9f,
                    name = new LocText("1 May at Solomon's Rocks", "1 Mai la Pietrele lui Solomon"),
                    description = new LocText("Half the city grills mici and drinks beer at Solomon's Rocks.", "Jumătate de oraș face mici și bea bere la Pietrele lui Solomon."),
                });

            if (m == 5 && d.DayOfWeek == DayOfWeek.Saturday && day >= 14 && day <= 20)
                list.Add(new CityEvent
                {
                    id = "museum_night", kind = CityEventKind.Culture, landmarkId = "first_school", startHour = 18, endHour = 24, crowd = 0.6f,
                    name = new LocText("Night of the Museums", "Noaptea Muzeelor"),
                    description = new LocText("Museums stay open until midnight, entry is free.", "Muzeele sunt deschise până la miezul nopții, cu intrare liberă."),
                });

            if (m == 6 && day == 1)
                list.Add(new CityEvent
                {
                    id = "childrens_day", kind = CityEventKind.Festival, landmarkId = "central_park", startHour = 10, endHour = 19, crowd = 0.7f,
                    name = new LocText("Children's Day in the park", "Ziua Copilului în parc"),
                    description = new LocText("Face painting, bouncy castles and ice cream queues in Central Park.", "Pictură pe față, castele gonflabile și cozi la înghețată în Parcul Central."),
                });

            if ((m == 7 || m == 8) && (d.DayOfWeek == DayOfWeek.Friday || d.DayOfWeek == DayOfWeek.Saturday))
                list.Add(new CityEvent
                {
                    id = "summer_concerts", kind = CityEventKind.Concert, landmarkId = "council_square", startHour = 19, endHour = 23, crowd = 0.8f,
                    name = new LocText("Summer evenings in Piața Sfatului", "Serile de vară din Piața Sfatului"),
                    description = new LocText("Free concerts on a stage in front of the Council House.", "Concerte gratuite pe scena din fața Casei Sfatului."),
                });

            if ((m == 7 || m == 8) && d.DayOfWeek == DayOfWeek.Thursday)
                list.Add(new CityEvent
                {
                    id = "organ_concert", kind = CityEventKind.Culture, landmarkId = "black_church", startHour = 18, endHour = 20, crowd = 0.3f,
                    name = new LocText("Organ concert at the Black Church", "Concert de orgă la Biserica Neagră"),
                    description = new LocText("The great Buchholz organ plays for an hour.", "Marea orgă Buchholz cântă timp de o oră."),
                });

            if (m == 8 && day >= 20 && day <= 24)
                list.Add(new CityEvent
                {
                    id = "medieval_fair", kind = CityEventKind.Festival, landmarkId = "weavers_bastion", startHour = 11, endHour = 22, crowd = 0.6f,
                    name = new LocText("Medieval fair", "Festivalul medieval"),
                    description = new LocText("Knights, archers and blacksmiths along the old city walls.", "Cavaleri, arcași și fierari de-a lungul zidurilor cetății."),
                });

            if (m == 9 && day >= 10 && day <= 20)
                list.Add(new CityEvent
                {
                    id = "beer_festival", kind = CityEventKind.Festival, landmarkId = "mall_coresi", startHour = 16, endHour = 24, crowd = 0.8f,
                    name = new LocText("Beer festival at Coresi", "Festivalul berii de la Coresi"),
                    description = new LocText("Big tents, brass bands and sausages next to the mall.", "Corturi mari, fanfare și cârnați lângă mall."),
                });

            if (m == 10 && d.DayOfWeek == DayOfWeek.Saturday && day <= 14)
                list.Add(new CityEvent
                {
                    id = "harvest_fair", kind = CityEventKind.Fair, landmarkId = "market_star", startHour = 7, endHour = 15, crowd = 0.6f,
                    name = new LocText("Harvest fair", "Târgul de toamnă"),
                    description = new LocText("Farmers from all of Țara Bârsei sell potatoes, cabbage and must.", "Țărani din toată Țara Bârsei vând cartofi, varză și must."),
                });

            if (m == 12 && day == 6)
                list.Add(new CityEvent
                {
                    id = "mos_nicolae", kind = CityEventKind.Tradition, landmarkId = "council_square", startHour = 16, endHour = 20, crowd = 0.6f,
                    name = new LocText("St. Nicholas Eve", "Moș Nicolae"),
                    description = new LocText("Children polish their boots; St. Nicholas hands out sweets at the market.", "Copiii își lustruiesc ghetuțele; Moș Nicolae împarte dulciuri la târg."),
                });

            if (m == 12 && day >= 20 && day <= 24)
                list.Add(new CityEvent
                {
                    id = "carols", kind = CityEventKind.Tradition, landmarkId = "council_square", startHour = 17, endHour = 22, crowd = 0.5f,
                    name = new LocText("Carol singers", "Colindătorii"),
                    description = new LocText("Groups of carollers go from block to block.", "Cete de colindători merg din bloc în bloc."),
                });

            // Home matches of the (fictional) local teams.
            if (d.DayOfWeek == DayOfWeek.Saturday && Rng.Hash01(d.Year, d.DayOfYear, 0x5A1) < 0.45f && m != 7 && m != 1)
                list.Add(new CityEvent
                {
                    id = "football", kind = CityEventKind.Sport, landmarkId = "stadium", startHour = 17, endHour = 21, crowd = 0.8f,
                    name = new LocText("FC Bârsa home match", "Meci FC Bârsa pe teren propriu"),
                    description = new LocText("Traffic around the stadium is busy before and after the match.", "Trafic aglomerat în jurul stadionului înainte și după meci."),
                });

            return list;
        }

        /// <summary>True when the ski slopes in Poiana Brașov are open (season and enough snow).</summary>
        public static bool SkiSeason(DateTime d, float snowCover) =>
            (d.Month == 12 && d.Day >= 10 || d.Month <= 3) && snowCover > 0.35f;
    }
}
