using System;
using System.Globalization;

namespace Brasov
{
    public enum Language { English = 0, Romanian = 1 }

    /// <summary>
    /// A piece of player facing text in both supported languages. Content is authored side by side
    /// ("English", "Română") so the game reads naturally in either language.
    /// </summary>
    [Serializable]
    public struct LocText
    {
        public string en;
        public string ro;

        public LocText(string en, string ro) { this.en = en; this.ro = ro ?? en; }

        public string Get(Language lang) => lang == Language.Romanian ? (string.IsNullOrEmpty(ro) ? en : ro) : en;
        public string Value => Get(Loc.Current);
        public bool IsEmpty => string.IsNullOrEmpty(en) && string.IsNullOrEmpty(ro);
        public override string ToString() => Value ?? "";

        /// <summary>Replaces {key} tokens in both languages.</summary>
        public LocText Format(params (string key, LocText value)[] args)
        {
            string e = en ?? "", r = ro ?? en ?? "";
            foreach (var a in args)
            {
                e = e.Replace("{" + a.key + "}", a.value.en ?? "");
                r = r.Replace("{" + a.key + "}", a.value.ro ?? a.value.en ?? "");
            }
            return new LocText(e, r);
        }

        public LocText Format(string key, string value) => Format((key, new LocText(value, value)));

        public static implicit operator LocText(string same) => new LocText(same, same);

        /// <summary>JSON form: [en, ro], or just "en" when both are the same.</summary>
        public object ToJsonValue() => en == ro || string.IsNullOrEmpty(ro) ? (object)(en ?? "") : new System.Collections.Generic.List<object> { en ?? "", ro };

        public static LocText FromJsonValue(object o)
        {
            if (o is string s) return new LocText(s, s);
            if (o is System.Collections.Generic.List<object> l && l.Count > 0)
                return new LocText(l[0]?.ToString() ?? "", l.Count > 1 ? l[1]?.ToString() : null);
            return new LocText("", "");
        }

        /// <summary>Joins texts language by language.</summary>
        public static LocText Concat(params LocText[] parts)
        {
            var e = new System.Text.StringBuilder();
            var r = new System.Text.StringBuilder();
            foreach (var p in parts) { e.Append(p.en ?? ""); r.Append(p.ro ?? p.en ?? ""); }
            return new LocText(e.ToString(), r.ToString());
        }
    }

    public static class Loc
    {
        public static Language Current = Language.English;

        public static event Action LanguageChanged;

        public static void SetLanguage(Language lang)
        {
            if (Current == lang) return;
            Current = lang;
            LanguageChanged?.Invoke();
        }

        /// <summary>Inline bilingual string: Loc.T("Play", "Joacă").</summary>
        public static string T(string en, string ro) => Current == Language.Romanian ? ro : en;

        public static LocText L(string en, string ro) => new LocText(en, ro);

        public static readonly CultureInfo RoCulture = CreateRo();

        static CultureInfo CreateRo()
        {
            try { return CultureInfo.GetCultureInfo("ro-RO"); }
            catch { return CultureInfo.InvariantCulture; }
        }

        /// <summary>Formats an amount of Romanian lei, e.g. "1.250 lei".</summary>
        public static string Lei(double amount)
        {
            long v = (long)Math.Round(amount);
            string s = Math.Abs(v).ToString("#,0", CultureInfo.InvariantCulture).Replace(",", ".");
            return (v < 0 ? "-" : "") + s + " lei";
        }

        public static string Euro(double amount)
        {
            long v = (long)Math.Round(amount);
            return Math.Abs(v).ToString("#,0", CultureInfo.InvariantCulture).Replace(",", ".") + " €";
        }

        static readonly string[] MonthsEn = { "January", "February", "March", "April", "May", "June", "July", "August", "September", "October", "November", "December" };
        static readonly string[] MonthsRo = { "ianuarie", "februarie", "martie", "aprilie", "mai", "iunie", "iulie", "august", "septembrie", "octombrie", "noiembrie", "decembrie" };
        static readonly string[] DaysEn = { "Monday", "Tuesday", "Wednesday", "Thursday", "Friday", "Saturday", "Sunday" };
        static readonly string[] DaysRo = { "Luni", "Marți", "Miercuri", "Joi", "Vineri", "Sâmbătă", "Duminică" };

        public static string MonthName(int month1to12) =>
            Current == Language.Romanian ? MonthsRo[(month1to12 - 1 + 12) % 12] : MonthsEn[(month1to12 - 1 + 12) % 12];

        /// <summary>Day name where 0 = Monday.</summary>
        public static string DayName(int dayOfWeekMonday0) =>
            Current == Language.Romanian ? DaysRo[(dayOfWeekMonday0 % 7 + 7) % 7] : DaysEn[(dayOfWeekMonday0 % 7 + 7) % 7];

        public static string Date(int day, int month, int year) =>
            Current == Language.Romanian ? $"{day} {MonthName(month)} {year}" : $"{MonthName(month)} {day}, {year}";
    }
}
