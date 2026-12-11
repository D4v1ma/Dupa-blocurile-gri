using System;

namespace Brasov.Sim
{
    public enum Season { Winter, Spring, Summer, Autumn }

    /// <summary>
    /// Game time: an absolute day index (days since 2000-01-01) plus minutes into the day.
    /// One real second = <see cref="DefaultMinutesPerSecond"/> game minutes by default.
    /// </summary>
    [Serializable]
    public struct GameTime : IComparable<GameTime>
    {
        public static readonly DateTime Epoch = new DateTime(2000, 1, 1);
        public const float DefaultMinutesPerSecond = 0.5f;

        public int day;
        public float minute;

        public GameTime(int day, float minute) { this.day = day; this.minute = minute; Normalize(ref this.day, ref this.minute); }

        static void Normalize(ref int d, ref float m)
        {
            while (m >= 1440f) { m -= 1440f; d++; }
            while (m < 0f) { m += 1440f; d--; }
        }

        public static GameTime FromDate(int year, int month, int dayOfMonth, float hour = 8f)
        {
            int d = (int)(new DateTime(year, month, dayOfMonth) - Epoch).TotalDays;
            return new GameTime(d, hour * 60f);
        }

        public static GameTime FromDateTime(DateTime dt) => new GameTime((int)(dt.Date - Epoch).TotalDays, (float)dt.TimeOfDay.TotalMinutes);

        public DateTime Date => Epoch.AddDays(day);
        public int Year => Date.Year;
        public int Month => Date.Month;
        public int DayOfMonth => Date.Day;
        /// <summary>0 = Monday ... 6 = Sunday.</summary>
        public int Weekday => ((int)Date.DayOfWeek + 6) % 7;
        public bool IsWeekend => Weekday >= 5;
        public float Hour => minute / 60f;
        public int HourInt => (int)(minute / 60f);
        public int MinuteInt => (int)minute % 60;
        public int DayOfYear => Date.DayOfYear;
        public double TotalMinutes => day * 1440.0 + minute;

        public Season Season
        {
            get
            {
                int m = Month;
                if (m == 12 || m <= 2) return Season.Winter;
                if (m <= 5) return Season.Spring;
                if (m <= 8) return Season.Summer;
                return Season.Autumn;
            }
        }

        public GameTime AddMinutes(float m) => new GameTime(day, minute + m);
        public GameTime AddHours(float h) => AddMinutes(h * 60f);
        public GameTime AddDays(int d) => new GameTime(day + d, minute);

        public static double MinutesBetween(GameTime a, GameTime b) => b.TotalMinutes - a.TotalMinutes;

        public string Clock => $"{HourInt:00}:{MinuteInt:00}";
        public string DateString => Loc.Date(DayOfMonth, Month, Year);
        public string WeekdayName => Loc.DayName(Weekday);

        public int CompareTo(GameTime other) => TotalMinutes.CompareTo(other.TotalMinutes);
        public override string ToString() => $"{Date:yyyy-MM-dd} {Clock}";

        /// <summary>True between sunset and sunrise (approximate for Brașov, 45.65°N).</summary>
        public bool IsNight
        {
            get
            {
                Astronomy.SunriseSunset(DayOfYear, out float rise, out float set);
                return Hour < rise || Hour > set;
            }
        }

        public static GameTime Lerp(GameTime a, GameTime b, float t) => new GameTime(a.day, (float)(a.minute + MinutesBetween(a, b) * t));
    }

    /// <summary>Sun position and day length for Brașov.</summary>
    public static class Astronomy
    {
        public const float Latitude = 45.65f;
        public const float Longitude = 25.6f;

        /// <summary>Solar declination in radians.</summary>
        public static float Declination(int dayOfYear) => -23.44f * Mathx.Deg2Rad * Mathx.Cos(Mathx.TAU * (dayOfYear + 10) / 365f);

        /// <summary>
        /// Sun elevation and azimuth (radians; azimuth clockwise from north) for local solar time in hours.
        /// </summary>
        public static void SunPosition(int dayOfYear, float solarHour, out float elevation, out float azimuth)
        {
            float lat = Latitude * Mathx.Deg2Rad;
            float dec = Declination(dayOfYear);
            float ha = (solarHour - 12f) * 15f * Mathx.Deg2Rad;
            float sinEl = Mathx.Sin(lat) * Mathx.Sin(dec) + Mathx.Cos(lat) * Mathx.Cos(dec) * Mathx.Cos(ha);
            elevation = (float)Math.Asin(Mathx.Clamp(sinEl, -1f, 1f));
            float cosAz = (Mathx.Sin(dec) - Mathx.Sin(elevation) * Mathx.Sin(lat)) / (Mathx.Cos(elevation) * Mathx.Cos(lat) + 1e-6f);
            azimuth = (float)Math.Acos(Mathx.Clamp(cosAz, -1f, 1f));
            if (ha > 0) azimuth = Mathx.TAU - azimuth;
        }

        /// <summary>Approximate local clock hours of sunrise and sunset (with daylight saving in summer).</summary>
        public static void SunriseSunset(int dayOfYear, out float rise, out float set)
        {
            float lat = Latitude * Mathx.Deg2Rad;
            float dec = Declination(dayOfYear);
            float cosH = -Mathx.Tan(lat) * Mathx.Tan(dec);
            float h = (float)Math.Acos(Mathx.Clamp(cosH, -1f, 1f)) * Mathx.Rad2Deg / 15f;
            // Romania: UTC+2, solar noon at ~12:18 in winter; summer time adds one hour.
            bool dst = dayOfYear > 87 && dayOfYear < 300;
            float noon = 12.3f + (dst ? 1f : 0f);
            rise = noon - h;
            set = noon + h;
        }

        /// <summary>Converts local clock time to solar hour.</summary>
        public static float SolarHour(int dayOfYear, float clockHour)
        {
            bool dst = dayOfYear > 87 && dayOfYear < 300;
            return clockHour - 0.3f - (dst ? 1f : 0f);
        }

        /// <summary>Moon phase 0..1 (0 = new, 0.5 = full).</summary>
        public static float MoonPhase(int daySinceEpoch)
        {
            const double synodic = 29.530588853;
            double known = 6.2; // 2000-01-06 was a new moon
            double p = ((daySinceEpoch - known) / synodic) % 1.0;
            if (p < 0) p += 1.0;
            return (float)p;
        }
    }
}
