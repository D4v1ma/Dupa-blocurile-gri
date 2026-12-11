using System;

namespace Brasov.Sim
{
    public enum WeatherKind { Clear, PartlyCloudy, Overcast, Fog, Drizzle, Rain, Thunderstorm, Snow, Blizzard }

    /// <summary>Continuous weather parameters used by rendering and gameplay.</summary>
    public struct WeatherState
    {
        public WeatherKind kind;
        public float cloudCover;   // 0..1
        public float rain;         // 0..1
        public float snow;         // 0..1
        public float fog;          // 0..1
        public float wind;         // 0..1
        public float temperature;  // °C
        public float lightning;    // 0..1 chance per second of a flash
        public float wetness;      // 0..1 surfaces wet
        public float snowCover;    // 0..1 ground covered in snow

        public static WeatherState Lerp(WeatherState a, WeatherState b, float t)
        {
            return new WeatherState
            {
                kind = t < 0.5f ? a.kind : b.kind,
                cloudCover = Mathx.Lerp(a.cloudCover, b.cloudCover, t),
                rain = Mathx.Lerp(a.rain, b.rain, t),
                snow = Mathx.Lerp(a.snow, b.snow, t),
                fog = Mathx.Lerp(a.fog, b.fog, t),
                wind = Mathx.Lerp(a.wind, b.wind, t),
                temperature = Mathx.Lerp(a.temperature, b.temperature, t),
                lightning = Mathx.Lerp(a.lightning, b.lightning, t),
                wetness = Mathx.Lerp(a.wetness, b.wetness, t),
                snowCover = Mathx.Lerp(a.snowCover, b.snowCover, t),
            };
        }
    }

    /// <summary>One day's forecast.</summary>
    public struct DayWeather
    {
        public int day;
        public WeatherKind morning, afternoon, evening;
        public float minTemp, maxTemp;
        public float snowCover;
    }

    /// <summary>
    /// Deterministic weather for Brașov: a function of (seed, day, hour) so every client and the server
    /// agree, and forecasts are honest. Based on Brașov's climate: cold snowy winters in a depression
    /// (frequent morning fog and inversions), warm summers with afternoon thunderstorms.
    /// </summary>
    public static class WeatherModel
    {
        // Mean daily min / max per month (°C), roughly Brașov's climate normals.
        static readonly float[] MinT = { -8f, -6f, -2f, 3f, 7f, 11f, 12f, 12f, 8f, 3f, -1f, -6f };
        static readonly float[] MaxT = { 1f, 3f, 9f, 15f, 20f, 23f, 25f, 25f, 21f, 15f, 8f, 2f };
        // Chance a day is wet, per month.
        static readonly float[] WetChance = { 0.28f, 0.27f, 0.3f, 0.38f, 0.45f, 0.48f, 0.42f, 0.36f, 0.3f, 0.3f, 0.3f, 0.3f };
        static readonly float[] FogChance = { 0.25f, 0.2f, 0.12f, 0.06f, 0.05f, 0.04f, 0.04f, 0.06f, 0.14f, 0.24f, 0.3f, 0.28f };

        public static DayWeather ForDay(int seed, int day)
        {
            var date = GameTime.Epoch.AddDays(day);
            int m = date.Month - 1;
            var rng = new Rng((int)Rng.Hash(seed, day, 0x77E1));
            // Temperature anomaly persists over a few days (smooth noise over day index).
            float anomaly = SmoothDayNoise(seed, day, 5f) * 5f + SmoothDayNoise(seed + 9, day, 1.5f) * 2f;
            float mn = MinT[m] + anomaly + rng.Range(-1.5f, 1.5f);
            float mx = Math.Max(mn + 4f, MaxT[m] + anomaly + rng.Range(-2f, 2f));

            bool wet = rng.Value < WetChance[m] + SmoothDayNoise(seed + 3, day, 3f) * 0.15f;
            bool fogMorning = rng.Value < FogChance[m];
            bool summer = m >= 4 && m <= 8;
            float avgTemp = (mn + mx) * 0.5f;

            WeatherKind Precip(bool heavy) =>
                avgTemp < 0.5f ? (heavy && rng.Chance(0.25f) ? WeatherKind.Blizzard : WeatherKind.Snow)
                : summer ? (heavy ? WeatherKind.Thunderstorm : WeatherKind.Rain)
                : (heavy ? WeatherKind.Rain : WeatherKind.Drizzle);

            var dw = new DayWeather { day = day, minTemp = mn, maxTemp = mx };
            float cloudiness = rng.Value;
            WeatherKind dry = cloudiness < 0.35f ? WeatherKind.Clear : cloudiness < 0.7f ? WeatherKind.PartlyCloudy : WeatherKind.Overcast;
            if (wet)
            {
                if (summer)
                {
                    dw.morning = rng.Chance(0.6f) ? WeatherKind.PartlyCloudy : WeatherKind.Clear;
                    dw.afternoon = Precip(rng.Chance(0.6f));
                    dw.evening = rng.Chance(0.5f) ? WeatherKind.Overcast : WeatherKind.PartlyCloudy;
                }
                else
                {
                    dw.morning = rng.Chance(0.5f) ? Precip(false) : WeatherKind.Overcast;
                    dw.afternoon = Precip(rng.Chance(0.35f));
                    dw.evening = rng.Chance(0.6f) ? Precip(false) : WeatherKind.Overcast;
                }
            }
            else
            {
                dw.morning = fogMorning ? WeatherKind.Fog : dry;
                dw.afternoon = dry == WeatherKind.Overcast && rng.Chance(0.5f) ? WeatherKind.PartlyCloudy : dry;
                dw.evening = rng.Chance(0.3f) ? WeatherKind.PartlyCloudy : dw.afternoon;
            }
            dw.snowCover = SnowCover(seed, day);
            return dw;
        }

        /// <summary>Snow on the ground accumulates over cold days and melts over warm ones.</summary>
        public static float SnowCover(int seed, int day)
        {
            float cover = 0f;
            for (int d = day - 20; d <= day; d++)
            {
                var date = GameTime.Epoch.AddDays(d);
                int m = date.Month - 1;
                var rng = new Rng((int)Rng.Hash(seed, d, 0x77E1));
                float anomaly = SmoothDayNoise(seed, d, 5f) * 5f;
                float avg = (MinT[m] + MaxT[m]) * 0.5f + anomaly;
                bool wet = rng.Value < WetChance[m];
                if (wet && avg < 0.5f) cover = Math.Min(1f, cover + 0.45f);
                if (avg > 2f) cover = Math.Max(0f, cover - 0.08f * (avg - 1f));
                else if (avg > 0f) cover = Math.Max(0f, cover - 0.03f);
            }
            return cover;
        }

        static float SmoothDayNoise(int seed, int day, float period)
        {
            float t = day / period;
            int i = (int)Math.Floor(t);
            float f = t - i;
            float a = Rng.Hash01(seed, i, 913) * 2f - 1f, b = Rng.Hash01(seed, i + 1, 913) * 2f - 1f;
            f = f * f * (3f - 2f * f);
            return Mathx.Lerp(a, b, f);
        }

        public static WeatherState StateOf(WeatherKind k, float temperature)
        {
            var s = new WeatherState { kind = k, temperature = temperature };
            switch (k)
            {
                case WeatherKind.Clear: s.cloudCover = 0.08f; s.wind = 0.15f; break;
                case WeatherKind.PartlyCloudy: s.cloudCover = 0.42f; s.wind = 0.25f; break;
                case WeatherKind.Overcast: s.cloudCover = 0.9f; s.wind = 0.3f; break;
                case WeatherKind.Fog: s.cloudCover = 0.7f; s.fog = 0.85f; s.wind = 0.05f; break;
                case WeatherKind.Drizzle: s.cloudCover = 0.9f; s.rain = 0.3f; s.fog = 0.25f; s.wind = 0.3f; s.wetness = 0.7f; break;
                case WeatherKind.Rain: s.cloudCover = 0.95f; s.rain = 0.7f; s.fog = 0.2f; s.wind = 0.45f; s.wetness = 1f; break;
                case WeatherKind.Thunderstorm: s.cloudCover = 1f; s.rain = 1f; s.fog = 0.15f; s.wind = 0.8f; s.lightning = 0.08f; s.wetness = 1f; break;
                case WeatherKind.Snow: s.cloudCover = 0.95f; s.snow = 0.6f; s.fog = 0.3f; s.wind = 0.25f; break;
                case WeatherKind.Blizzard: s.cloudCover = 1f; s.snow = 1f; s.fog = 0.6f; s.wind = 0.95f; break;
            }
            return s;
        }

        /// <summary>Continuous weather at a moment, blending between the day's periods.</summary>
        public static WeatherState At(int seed, GameTime t)
        {
            var today = ForDay(seed, t.day);
            float h = t.Hour;
            // Diurnal temperature: min at ~6:00, max at ~15:00.
            float diurnal;
            if (h < 6f) diurnal = Mathx.Lerp(0.25f, 0f, h / 6f);
            else if (h < 15f) diurnal = Mathx.SmoothStep(6f, 15f, h);
            else diurnal = Mathx.Lerp(1f, 0.25f, Mathx.Clamp01((h - 15f) / 9f));
            float temp = Mathx.Lerp(today.minTemp, today.maxTemp, diurnal);

            WeatherKind a, b;
            float tBlend;
            if (h < 10f) { a = today.morning; b = today.morning; tBlend = 0; if (h > 8.5f) { b = today.afternoon; tBlend = Mathx.SmoothStep(8.5f, 10f, h); } }
            else if (h < 17f) { a = today.afternoon; b = today.afternoon; tBlend = 0; if (h > 15.5f) { b = today.evening; tBlend = Mathx.SmoothStep(15.5f, 17f, h); } }
            else
            {
                a = today.evening; b = today.evening; tBlend = 0;
                if (h > 22.5f) { b = ForDay(seed, t.day + 1).morning; tBlend = Mathx.SmoothStep(22.5f, 24f, h); }
            }
            var s = WeatherState.Lerp(StateOf(a, temp), StateOf(b, temp), tBlend);
            // Wetness lingers after rain; snow cover follows the day's value.
            if (today.afternoon == WeatherKind.Rain || today.afternoon == WeatherKind.Thunderstorm || today.morning == WeatherKind.Drizzle)
                s.wetness = Math.Max(s.wetness, 0.5f);
            s.snowCover = today.snowCover;
            if (s.snow > 0.3f) s.snowCover = Math.Max(s.snowCover, 0.5f);
            return s;
        }

        public static LocText Describe(WeatherKind k)
        {
            switch (k)
            {
                case WeatherKind.Clear: return new LocText("Clear", "Senin");
                case WeatherKind.PartlyCloudy: return new LocText("Partly cloudy", "Parțial noros");
                case WeatherKind.Overcast: return new LocText("Overcast", "Înnorat");
                case WeatherKind.Fog: return new LocText("Fog", "Ceață");
                case WeatherKind.Drizzle: return new LocText("Drizzle", "Burniță");
                case WeatherKind.Rain: return new LocText("Rain", "Ploaie");
                case WeatherKind.Thunderstorm: return new LocText("Thunderstorm", "Furtună");
                case WeatherKind.Snow: return new LocText("Snow", "Ninsoare");
                case WeatherKind.Blizzard: return new LocText("Blizzard", "Viscol");
                default: return new LocText("?", "?");
            }
        }

        public static string Icon(WeatherKind k)
        {
            switch (k)
            {
                case WeatherKind.Clear: return "sun";
                case WeatherKind.PartlyCloudy: return "partly";
                case WeatherKind.Overcast: return "cloud";
                case WeatherKind.Fog: return "fog";
                case WeatherKind.Drizzle:
                case WeatherKind.Rain: return "rain";
                case WeatherKind.Thunderstorm: return "storm";
                case WeatherKind.Snow:
                case WeatherKind.Blizzard: return "snow";
                default: return "cloud";
            }
        }
    }
}
