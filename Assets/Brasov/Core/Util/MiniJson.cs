using System;
using System.Collections;
using System.Collections.Generic;
using System.Globalization;
using System.Text;

namespace Brasov
{
    /// <summary>
    /// Tiny dependency-free JSON reader/writer used for saves, settings and server persistence.
    /// Objects become Dictionary&lt;string, object&gt;, arrays List&lt;object&gt;, numbers double/long.
    /// </summary>
    public static class MiniJson
    {
        /// <summary>
        /// Parses JSON. Malformed input throws <see cref="FormatException"/>, so a corrupt save is noticed
        /// (and kept aside) instead of being half-loaded and then overwritten.
        /// </summary>
        public static object Parse(string json)
        {
            if (string.IsNullOrEmpty(json)) return null;
            var p = new Parser(json);
            object v = p.ParseValue(0);
            p.SkipWs();
            if (!p.AtEnd) throw p.Error("unexpected text after the end");
            return v;
        }

        /// <summary>Like <see cref="Parse"/>, but returns false instead of throwing.</summary>
        public static bool TryParse(string json, out object value)
        {
            try
            {
                value = Parse(json);
                return true;
            }
            catch (FormatException)
            {
                value = null;
                return false;
            }
        }

        public static string Serialize(object value, bool pretty = false)
        {
            var sb = new StringBuilder(256);
            Write(sb, value, pretty, 0);
            return sb.ToString();
        }

        sealed class Parser
        {
            const int MaxDepth = 128;
            readonly string _s;
            int _i;
            public Parser(string s) { _s = s; }

            public bool AtEnd => _i >= _s.Length;

            public FormatException Error(string what) => new FormatException($"Bad JSON at character {_i}: {what}.");

            public void SkipWs()
            {
                while (_i < _s.Length && char.IsWhiteSpace(_s[_i])) _i++;
            }

            void Expect(char c)
            {
                SkipWs();
                if (_i >= _s.Length || _s[_i] != c) throw Error($"expected '{c}'");
                _i++;
            }

            void Literal(string word)
            {
                if (string.CompareOrdinal(_s, _i, word, 0, word.Length) != 0) throw Error("unknown word");
                _i += word.Length;
            }

            public object ParseValue(int depth)
            {
                if (depth > MaxDepth) throw Error("nested too deeply");
                SkipWs();
                if (_i >= _s.Length) throw Error("unexpected end");
                char c = _s[_i];
                switch (c)
                {
                    case '{': return ParseObject(depth);
                    case '[': return ParseArray(depth);
                    case '"': return ParseString();
                    case 't': Literal("true"); return true;
                    case 'f': Literal("false"); return false;
                    case 'n': Literal("null"); return null;
                    default:
                        if (c == '-' || (c >= '0' && c <= '9')) return ParseNumber();
                        throw Error($"unexpected '{c}'");
                }
            }

            Dictionary<string, object> ParseObject(int depth)
            {
                var d = new Dictionary<string, object>();
                _i++; // {
                SkipWs();
                if (_i < _s.Length && _s[_i] == '}') { _i++; return d; }
                while (true)
                {
                    SkipWs();
                    if (_i >= _s.Length || _s[_i] != '"') throw Error("expected a key");
                    string key = ParseString();
                    Expect(':');
                    d[key] = ParseValue(depth + 1);
                    SkipWs();
                    if (_i >= _s.Length) throw Error("unterminated object");
                    char c = _s[_i++];
                    if (c == '}') return d;
                    if (c != ',') throw Error("expected ',' or '}'");
                }
            }

            List<object> ParseArray(int depth)
            {
                var l = new List<object>();
                _i++; // [
                SkipWs();
                if (_i < _s.Length && _s[_i] == ']') { _i++; return l; }
                while (true)
                {
                    l.Add(ParseValue(depth + 1));
                    SkipWs();
                    if (_i >= _s.Length) throw Error("unterminated array");
                    char c = _s[_i++];
                    if (c == ']') return l;
                    if (c != ',') throw Error("expected ',' or ']'");
                }
            }

            string ParseString()
            {
                _i++; // opening quote
                var sb = new StringBuilder();
                while (true)
                {
                    if (_i >= _s.Length) throw Error("unterminated string");
                    char c = _s[_i++];
                    if (c == '"') return sb.ToString();
                    if (c != '\\') { sb.Append(c); continue; }
                    if (_i >= _s.Length) throw Error("unterminated string");
                    char e = _s[_i++];
                    switch (e)
                    {
                        case 'n': sb.Append('\n'); break;
                        case 'r': sb.Append('\r'); break;
                        case 't': sb.Append('\t'); break;
                        case 'b': sb.Append('\b'); break;
                        case 'f': sb.Append('\f'); break;
                        case 'u':
                            if (_i + 4 > _s.Length || !int.TryParse(_s.Substring(_i, 4), NumberStyles.HexNumber, CultureInfo.InvariantCulture, out int code))
                                throw Error("bad \\u escape");
                            sb.Append((char)code);
                            _i += 4;
                            break;
                        default: sb.Append(e); break;
                    }
                }
            }

            object ParseNumber()
            {
                int start = _i;
                bool isFloat = false;
                while (_i < _s.Length)
                {
                    char c = _s[_i];
                    if (c == '.' || c == 'e' || c == 'E') isFloat = true;
                    if ((c >= '0' && c <= '9') || c == '-' || c == '+' || c == '.' || c == 'e' || c == 'E') _i++;
                    else break;
                }
                string num = _s.Substring(start, _i - start);
                if (!isFloat && long.TryParse(num, NumberStyles.Integer, CultureInfo.InvariantCulture, out long l)) return l;
                if (double.TryParse(num, NumberStyles.Float, CultureInfo.InvariantCulture, out double d)) return d;
                throw Error("bad number");
            }
        }

        static void Indent(StringBuilder sb, bool pretty, int level)
        {
            if (!pretty) return;
            sb.Append('\n');
            sb.Append(' ', level * 2);
        }

        static void Write(StringBuilder sb, object v, bool pretty, int level)
        {
            switch (v)
            {
                case null: sb.Append("null"); break;
                case string s: WriteString(sb, s); break;
                case bool b: sb.Append(b ? "true" : "false"); break;
                case float f: sb.Append(float.IsNaN(f) || float.IsInfinity(f) ? "0" : f.ToString("R", CultureInfo.InvariantCulture)); break;
                case double d: sb.Append(double.IsNaN(d) || double.IsInfinity(d) ? "0" : d.ToString("R", CultureInfo.InvariantCulture)); break;
                case int i: sb.Append(i.ToString(CultureInfo.InvariantCulture)); break;
                case long l: sb.Append(l.ToString(CultureInfo.InvariantCulture)); break;
                case uint ui: sb.Append(ui.ToString(CultureInfo.InvariantCulture)); break;
                case short sh: sb.Append(sh.ToString(CultureInfo.InvariantCulture)); break;
                case byte by: sb.Append(by.ToString(CultureInfo.InvariantCulture)); break;
                case IDictionary dict:
                {
                    sb.Append('{');
                    bool first = true;
                    foreach (DictionaryEntry e in dict)
                    {
                        if (!first) sb.Append(',');
                        first = false;
                        Indent(sb, pretty, level + 1);
                        WriteString(sb, e.Key.ToString());
                        sb.Append(pretty ? ": " : ":");
                        Write(sb, e.Value, pretty, level + 1);
                    }
                    if (!first) Indent(sb, pretty, level);
                    sb.Append('}');
                    break;
                }
                case IEnumerable list:
                {
                    sb.Append('[');
                    bool first = true;
                    foreach (object o in list)
                    {
                        if (!first) sb.Append(',');
                        first = false;
                        Indent(sb, pretty, level + 1);
                        Write(sb, o, pretty, level + 1);
                    }
                    if (!first) Indent(sb, pretty, level);
                    sb.Append(']');
                    break;
                }
                case IJsonWritable w: Write(sb, w.ToJson(), pretty, level); break;
                default:
                    if (v is Enum) sb.Append(Convert.ToInt32(v).ToString(CultureInfo.InvariantCulture));
                    else WriteString(sb, v.ToString());
                    break;
            }
        }

        static void WriteString(StringBuilder sb, string s)
        {
            sb.Append('"');
            foreach (char c in s)
            {
                switch (c)
                {
                    case '"': sb.Append("\\\""); break;
                    case '\\': sb.Append("\\\\"); break;
                    case '\n': sb.Append("\\n"); break;
                    case '\r': sb.Append("\\r"); break;
                    case '\t': sb.Append("\\t"); break;
                    default:
                        if (c < 0x20) sb.Append("\\u").Append(((int)c).ToString("x4"));
                        else sb.Append(c);
                        break;
                }
            }
            sb.Append('"');
        }
    }

    /// <summary>Objects that can turn themselves into JSON-friendly dictionaries.</summary>
    public interface IJsonWritable
    {
        Dictionary<string, object> ToJson();
    }

    /// <summary>Typed accessors over a parsed JSON object, tolerant to missing keys and type changes.</summary>
    public readonly struct JsonObj
    {
        public readonly Dictionary<string, object> Raw;
        public JsonObj(object o) { Raw = o as Dictionary<string, object> ?? new Dictionary<string, object>(); }

        public bool Has(string k) => Raw.ContainsKey(k);

        public string Str(string k, string def = "") => Raw.TryGetValue(k, out var v) && v != null ? v.ToString() : def;

        public double Num(string k, double def = 0)
        {
            if (!Raw.TryGetValue(k, out var v) || v == null) return def;
            switch (v)
            {
                case double d: return d;
                case long l: return l;
                case int i: return i;
                case float f: return f;
                case bool b: return b ? 1 : 0;
                case string s: return double.TryParse(s, NumberStyles.Float, CultureInfo.InvariantCulture, out var r) ? r : def;
                default: return def;
            }
        }

        public int Int(string k, int def = 0) => (int)Math.Round(Num(k, def));
        public long Long(string k, long def = 0) => (long)Math.Round(Num(k, def));
        public float Float(string k, float def = 0) => (float)Num(k, def);

        public bool Bool(string k, bool def = false)
        {
            if (!Raw.TryGetValue(k, out var v) || v == null) return def;
            if (v is bool b) return b;
            if (v is string s) return s == "true" || s == "1";
            return Num(k) != 0;
        }

        public JsonObj Obj(string k) => new JsonObj(Raw.TryGetValue(k, out var v) ? v : null);

        public List<object> Arr(string k) => Raw.TryGetValue(k, out var v) && v is List<object> l ? l : new List<object>();

        public List<string> StrList(string k)
        {
            var res = new List<string>();
            foreach (var o in Arr(k)) if (o != null) res.Add(o.ToString());
            return res;
        }

        public V2 Vec2(string k)
        {
            var a = Arr(k);
            if (a.Count < 2) return V2.Zero;
            return new V2(ToF(a[0]), ToF(a[1]));
        }

        public V3 Vec3(string k)
        {
            var a = Arr(k);
            if (a.Count < 3) return V3.Zero;
            return new V3(ToF(a[0]), ToF(a[1]), ToF(a[2]));
        }

        public static float ToF(object o)
        {
            switch (o)
            {
                case double d: return (float)d;
                case long l: return l;
                case int i: return i;
                case float f: return f;
                default: return 0f;
            }
        }

        public static List<object> FromV2(V2 v) => new List<object> { v.x, v.y };
        public static List<object> FromV3(V3 v) => new List<object> { v.x, v.y, v.z };
    }
}
