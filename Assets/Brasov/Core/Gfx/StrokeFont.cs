using System;
using System.Collections.Generic;
using Brasov.World;

namespace Brasov.Gfx
{
    /// <summary>
    /// A small vector stroke font (A-Z, digits, punctuation and Romanian diacritics) rasterised with
    /// anti-aliasing into RGBA buffers. Used for shop signs, billboards, street signs and the city sign,
    /// so no font assets are needed.
    /// </summary>
    public static class StrokeFont
    {
        // Glyphs on a 4 x 6 grid (x right, y up). Strokes separated by '|', points by spaces.
        static readonly Dictionary<char, string> G = new Dictionary<char, string>
        {
            { 'A', "0,0 2,6 4,0|0.8,2.4 3.2,2.4" },
            { 'B', "0,0 0,6 3,6 4,5 4,4 3,3 0,3|3,3 4,2 4,1 3,0 0,0" },
            { 'C', "4,5 3,6 1,6 0,5 0,1 1,0 3,0 4,1" },
            { 'D', "0,0 0,6 2.5,6 4,4.5 4,1.5 2.5,0 0,0" },
            { 'E', "4,6 0,6 0,0 4,0|0,3 3,3" },
            { 'F', "4,6 0,6 0,0|0,3 3,3" },
            { 'G', "4,5 3,6 1,6 0,5 0,1 1,0 3,0 4,1 4,3 2.4,3" },
            { 'H', "0,0 0,6|4,0 4,6|0,3 4,3" },
            { 'I', "1,6 3,6|2,6 2,0|1,0 3,0" },
            { 'J', "4,6 4,1 3,0 1,0 0,1" },
            { 'K', "0,0 0,6|4,6 0,2.4|1.3,3.4 4,0" },
            { 'L', "0,6 0,0 4,0" },
            { 'M', "0,0 0,6 2,3 4,6 4,0" },
            { 'N', "0,0 0,6 4,0 4,6" },
            { 'O', "1,0 0,1 0,5 1,6 3,6 4,5 4,1 3,0 1,0" },
            { 'P', "0,0 0,6 3,6 4,5 4,4 3,3 0,3" },
            { 'Q', "1,0 0,1 0,5 1,6 3,6 4,5 4,1 3,0 1,0|2.6,1.4 4,-0.3" },
            { 'R', "0,0 0,6 3,6 4,5 4,4 3,3 0,3|2,3 4,0" },
            { 'S', "4,5 3,6 1,6 0,5 0,4 1,3 3,3 4,2 4,1 3,0 1,0 0,1" },
            { 'T', "0,6 4,6|2,6 2,0" },
            { 'U', "0,6 0,1 1,0 3,0 4,1 4,6" },
            { 'V', "0,6 2,0 4,6" },
            { 'W', "0,6 1,0 2,4 3,0 4,6" },
            { 'X', "0,0 4,6|0,6 4,0" },
            { 'Y', "0,6 2,3 4,6|2,3 2,0" },
            { 'Z', "0,6 4,6 0,0 4,0" },
            { '0', "1,0 0,1 0,5 1,6 3,6 4,5 4,1 3,0 1,0|0.6,1 3.4,5" },
            { '1', "1,5 2,6 2,0|1,0 3,0" },
            { '2', "0,5 1,6 3,6 4,5 4,4 0,0 4,0" },
            { '3', "0,5 1,6 3,6 4,5 4,4 3,3 1.5,3|3,3 4,2 4,1 3,0 1,0 0,1" },
            { '4', "3,0 3,6 0,2 4,2" },
            { '5', "4,6 0,6 0,3.5 3,3.5 4,2.5 4,1 3,0 1,0 0,1" },
            { '6', "4,5 3,6 1,6 0,5 0,1 1,0 3,0 4,1 4,2 3,3 0,3" },
            { '7', "0,6 4,6 1.5,0" },
            { '8', "1,3 0,4 0,5 1,6 3,6 4,5 4,4 3,3 1,3 0,2 0,1 1,0 3,0 4,1 4,2 3,3" },
            { '9', "4,3 1,3 0,4 0,5 1,6 3,6 4,5 4,1 3,0 1,0 0,1" },
            { '.', "1.8,0 2.2,0 2.2,0.4 1.8,0.4 1.8,0" },
            { ',', "2,0.4 2,0 1.5,-1" },
            { '-', "1,3 3,3" },
            { '!', "2,6 2,1.6|2,0.3 2,0" },
            { '?', "0,5 1,6 3,6 4,5 4,4 2,3 2,1.6|2,0.3 2,0" },
            { '\'', "2,6 2,4.6" },
            { '"', "1.4,6 1.4,4.6|2.6,6 2.6,4.6" },
            { '/', "0,0 4,6" },
            { ':', "2,4 2,3.6|2,0.4 2,0" },
            { '&', "4,0 1,4 1,5 2,6 3,5 3,4 0,2 0,1 1,0 2,0 4,2.5" },
            { '+', "2,1 2,5|0,3 4,3" },
            { '(', "3,6 2,5 1.5,3 2,1 3,0" },
            { ')', "1,6 2,5 2.5,3 2,1 1,0" },
            { '%', "0,0 4,6|0.4,5.6 1.2,5.6 1.2,4.8 0.4,4.8 0.4,5.6|2.8,1.2 3.6,1.2 3.6,0.4 2.8,0.4 2.8,1.2" },
            { '€', "4,5 3,6 1.5,6 0.8,5 0.8,1 1.5,0 3,0 4,1|0,3.6 2.8,3.6|0,2.4 2.8,2.4" },
            { '#', "1.2,0 1.6,6|2.6,0 3,6|0,2 4,2|0,4 4,4" },
        };

        static readonly Dictionary<char, (char baseChar, string mark)> Marks = new Dictionary<char, (char, string)>
        {
            { 'Ă', ('A', "1,7.4 1.4,6.8 2.6,6.8 3,7.4") },
            { 'Â', ('A', "1,6.8 2,7.6 3,6.8") },
            { 'Î', ('I', "1,6.8 2,7.6 3,6.8") },
            { 'Ș', ('S', "2,-0.6 1.6,-1.5") },
            { 'Ş', ('S', "2,-0.6 1.6,-1.5") },
            { 'Ț', ('T', "2,-0.6 1.6,-1.5") },
            { 'Ţ', ('T', "2,-0.6 1.6,-1.5") },
            { 'É', ('E', "1.6,6.8 2.6,7.6") },
            { 'Ö', ('O', "1.3,7 1.3,7.4|2.7,7 2.7,7.4") },
            { 'Ü', ('U', "1.3,7 1.3,7.4|2.7,7 2.7,7.4") },
            { 'Ő', ('O', "1.2,6.8 1.8,7.6|2.4,6.8 3,7.6") },
        };

        static readonly Dictionary<char, List<V2[]>> Cache = new Dictionary<char, List<V2[]>>();
        static readonly object Lock = new object();

        public const float Advance = 5.2f;
        public const float SpaceAdvance = 3.2f;

        static List<V2[]> Parse(string def)
        {
            var strokes = new List<V2[]>();
            foreach (var stroke in def.Split('|'))
            {
                var pts = new List<V2>();
                foreach (var tok in stroke.Split(new[] { ' ' }, StringSplitOptions.RemoveEmptyEntries))
                {
                    var xy = tok.Split(',');
                    pts.Add(new V2(float.Parse(xy[0], System.Globalization.CultureInfo.InvariantCulture), float.Parse(xy[1], System.Globalization.CultureInfo.InvariantCulture)));
                }
                if (pts.Count > 0) strokes.Add(pts.ToArray());
            }
            return strokes;
        }

        public static List<V2[]> Glyph(char ch)
        {
            ch = char.ToUpperInvariant(ch);
            lock (Lock)
            {
                if (Cache.TryGetValue(ch, out var g)) return g;
                List<V2[]> strokes;
                if (Marks.TryGetValue(ch, out var mk))
                {
                    strokes = new List<V2[]>(Glyph(mk.baseChar));
                    strokes.AddRange(Parse(mk.mark));
                }
                else if (G.TryGetValue(ch, out var def)) strokes = Parse(def);
                else strokes = new List<V2[]>();
                Cache[ch] = strokes;
                return strokes;
            }
        }

        public static float Measure(string text)
        {
            float w = 0;
            foreach (char c in text) w += c == ' ' ? SpaceAdvance : Advance;
            return Math.Max(0f, w - (Advance - 4f));
        }

        /// <summary>
        /// Draws text into an RGBA32 buffer (rows bottom-up). (x, y) is the left baseline in pixels,
        /// <paramref name="unit"/> pixels per font unit, stroke width in font units.
        /// </summary>
        public static void Draw(byte[] rgba, int width, int height, string text, float x, float y, float unit, float strokeWidth, ColorF color)
        {
            float pen = x;
            float half = strokeWidth * unit * 0.5f;
            foreach (char c in text)
            {
                if (c == ' ') { pen += SpaceAdvance * unit; continue; }
                foreach (var stroke in Glyph(c))
                {
                    if (stroke.Length == 1) DrawSegment(rgba, width, height, Map(stroke[0], pen, y, unit), Map(stroke[0], pen, y, unit), half, color);
                    for (int i = 0; i + 1 < stroke.Length; i++)
                        DrawSegment(rgba, width, height, Map(stroke[i], pen, y, unit), Map(stroke[i + 1], pen, y, unit), half, color);
                }
                pen += Advance * unit;
            }
        }

        static V2 Map(V2 p, float pen, float baseY, float unit) => new V2(pen + p.x * unit, baseY + p.y * unit);

        static void DrawSegment(byte[] rgba, int w, int h, V2 a, V2 b, float half, ColorF color)
        {
            int x0 = Math.Max(0, (int)Math.Floor(Math.Min(a.x, b.x) - half - 1)), x1 = Math.Min(w - 1, (int)Math.Ceiling(Math.Max(a.x, b.x) + half + 1));
            int y0 = Math.Max(0, (int)Math.Floor(Math.Min(a.y, b.y) - half - 1)), y1 = Math.Min(h - 1, (int)Math.Ceiling(Math.Max(a.y, b.y) + half + 1));
            for (int yy = y0; yy <= y1; yy++)
                for (int xx = x0; xx <= x1; xx++)
                {
                    float d = Mathx.DistancePointSegment(new V2(xx + 0.5f, yy + 0.5f), a, b, out _);
                    float cov = Mathx.Clamp01(half + 0.5f - d);
                    if (cov <= 0) continue;
                    int o = (yy * w + xx) * 4;
                    float inv = 1f - cov * color.a;
                    rgba[o] = (byte)(rgba[o] * inv + color.r * 255f * cov * color.a);
                    rgba[o + 1] = (byte)(rgba[o + 1] * inv + color.g * 255f * cov * color.a);
                    rgba[o + 2] = (byte)(rgba[o + 2] * inv + color.b * 255f * cov * color.a);
                    rgba[o + 3] = 255;
                }
        }

        public static void FillRect(byte[] rgba, int w, int h, int x0, int y0, int x1, int y1, ColorF c)
        {
            x0 = Math.Max(0, x0); y0 = Math.Max(0, y0); x1 = Math.Min(w, x1); y1 = Math.Min(h, y1);
            byte r = (byte)(Mathx.Clamp01(c.r) * 255), g = (byte)(Mathx.Clamp01(c.g) * 255), b = (byte)(Mathx.Clamp01(c.b) * 255);
            for (int y = y0; y < y1; y++)
                for (int x = x0; x < x1; x++)
                {
                    int o = (y * w + x) * 4;
                    rgba[o] = r; rgba[o + 1] = g; rgba[o + 2] = b; rgba[o + 3] = 255;
                }
        }
    }

    /// <summary>Style of a sign: background, text colour, optional stripe or symbol.</summary>
    public struct SignStyle
    {
        public ColorF bg, fg;
        public bool cross;   // pharmacy green cross
        public bool stripe;  // accent band at the bottom
        public ColorF accent;
    }

    /// <summary>
    /// Packs many signs into one texture atlas (shop names, construction billboards, bus stop plates).
    /// Each cell is 256 x 64 pixels; texts are fitted to the cell.
    /// </summary>
    public sealed class SignAtlas
    {
        public readonly int size;
        public readonly int cellW, cellH;
        public readonly byte[] rgba;
        readonly int cols, rows;
        int next;
        readonly Dictionary<string, int> _index = new Dictionary<string, int>();

        public SignAtlas(int size = 2048, int cellW = 256, int cellH = 64)
        {
            this.size = size; this.cellW = cellW; this.cellH = cellH;
            cols = size / cellW; rows = size / cellH;
            rgba = new byte[size * size * 4];
        }

        public int Capacity => cols * rows;
        public bool Full => next >= Capacity;

        /// <summary>Adds (or reuses) a sign and returns its UV rectangle.</summary>
        public SignSpec Add(string text, SignStyle style, string subtitle = null)
        {
            string key = text + "|" + subtitle + "|" + style.bg.r + style.fg.r + style.cross;
            if (!_index.TryGetValue(key, out int cell))
            {
                if (Full) return default;
                cell = next++;
                Render(cell, text, subtitle, style);
                _index[key] = cell;
            }
            return CellUV(cell);
        }

        public SignSpec CellUV(int cell)
        {
            int cx = cell % cols, cy = cell / cols;
            float inset = 1f / size;
            var uv0 = new V2(cx * cellW / (float)size + inset, cy * cellH / (float)size + inset);
            var uv1 = new V2((cx + 1) * cellW / (float)size - inset, (cy + 1) * cellH / (float)size - inset);
            return new SignSpec(uv0, uv1);
        }

        void Render(int cell, string text, string subtitle, SignStyle st)
        {
            int ox = (cell % cols) * cellW, oy = (cell / cols) * cellH;
            StrokeFont.FillRect(rgba, size, size, ox, oy, ox + cellW, oy + cellH, st.bg);
            if (st.stripe) StrokeFont.FillRect(rgba, size, size, ox, oy, ox + cellW, oy + cellH / 8, st.accent);
            float left = ox + 8, right = ox + cellW - 8;
            if (st.cross)
            {
                // Green pharmacy cross on the left.
                int cxp = ox + cellH / 2, cyp = oy + cellH / 2, a = cellH / 3, t = cellH / 9;
                StrokeFont.FillRect(rgba, size, size, cxp - a, cyp - t, cxp + a, cyp + t, st.fg);
                StrokeFont.FillRect(rgba, size, size, cxp - t, cyp - a, cxp + t, cyp + a, st.fg);
                left = ox + cellH + 4;
            }
            text = text.ToUpperInvariant();
            bool hasSub = !string.IsNullOrEmpty(subtitle);
            float avail = right - left;
            float mainH = hasSub ? cellH * 0.5f : cellH * 0.62f;
            float unit = Math.Min(mainH / 6f, avail / Math.Max(1f, StrokeFont.Measure(text)));
            float tw = StrokeFont.Measure(text) * unit;
            float baseY = hasSub ? oy + cellH * 0.42f : oy + (cellH - 6f * unit) * 0.5f;
            StrokeFont.Draw(rgba, size, size, text, left + (avail - tw) * 0.5f, baseY, unit, 0.85f, st.fg);
            if (hasSub)
            {
                subtitle = subtitle.ToUpperInvariant();
                float su = Math.Min(cellH * 0.22f / 6f, avail / Math.Max(1f, StrokeFont.Measure(subtitle)));
                float sw = StrokeFont.Measure(subtitle) * su;
                StrokeFont.Draw(rgba, size, size, subtitle, left + (avail - sw) * 0.5f, oy + cellH * 0.1f, su, 0.8f, st.fg);
            }
        }

        public static SignStyle StyleFor(PoiType t, int seed)
        {
            var rng = new Rng(seed);
            switch (t)
            {
                case PoiType.Pharmacy: return new SignStyle { bg = ColorF.FromHex("F4F4F2"), fg = ColorF.FromHex("1E8C45"), cross = true };
                case PoiType.Bank: return new SignStyle { bg = ColorF.FromHex("1B3A6B"), fg = ColorF.FromHex("F2F2F2"), stripe = true, accent = ColorF.FromHex("F2C300") };
                case PoiType.FastFood: return new SignStyle { bg = ColorF.FromHex("F2C300"), fg = ColorF.FromHex("B3121B") };
                case PoiType.Supermarket: return new SignStyle { bg = ColorF.FromHex("C8102E"), fg = ColorF.FromHex("FFFFFF"), stripe = true, accent = ColorF.FromHex("F2C300") };
                case PoiType.BettingShop: return new SignStyle { bg = ColorF.FromHex("0E5E2B"), fg = ColorF.FromHex("FFD400") };
                case PoiType.Cafe: return new SignStyle { bg = ColorF.FromHex("2B1E16"), fg = ColorF.FromHex("E9D8B4") };
                case PoiType.Restaurant: return new SignStyle { bg = ColorF.FromHex("5A1E1E"), fg = ColorF.FromHex("F2E6C8") };
                case PoiType.Bar:
                case PoiType.Club: return new SignStyle { bg = ColorF.FromHex("15151A"), fg = ColorF.FromHex("FF4FA3") };
                default:
                {
                    var bgs = new[] { "1F2937", "F3F4F6", "7C2D12", "14532D", "1E3A8A", "FDE68A", "312E81", "831843" };
                    string bg = bgs[rng.Range(0, bgs.Length)];
                    bool light = bg == "F3F4F6" || bg == "FDE68A";
                    return new SignStyle { bg = ColorF.FromHex(bg), fg = light ? ColorF.FromHex("111827") : ColorF.FromHex("F9FAFB") };
                }
            }
        }
    }
}
