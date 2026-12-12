using System;
using System.Text;

namespace Brasov.Net
{
    /// <summary>Thrown when a message from the network is malformed. The connection that sent it is dropped.</summary>
    public sealed class NetFormatException : Exception
    {
        public NetFormatException(string message) : base(message) { }
    }

    /// <summary>Little-endian binary writer for network messages. Reuse one per thread and call <see cref="Clear"/>.</summary>
    public sealed class NetWriter
    {
        byte[] _buf;
        int _len;

        public NetWriter(int capacity = 256) { _buf = new byte[Math.Max(16, capacity)]; }

        public int Length => _len;
        public byte[] Data => _buf;
        public void Clear() => _len = 0;

        void Ensure(int n)
        {
            if (_len + n <= _buf.Length) return;
            int size = _buf.Length * 2;
            while (size < _len + n) size *= 2;
            Array.Resize(ref _buf, size);
        }

        public NetWriter U8(byte v) { Ensure(1); _buf[_len++] = v; return this; }
        public NetWriter Bool(bool v) => U8(v ? (byte)1 : (byte)0);

        public NetWriter U16(ushort v)
        {
            Ensure(2);
            _buf[_len++] = (byte)v;
            _buf[_len++] = (byte)(v >> 8);
            return this;
        }

        public NetWriter I16(short v) => U16((ushort)v);

        public NetWriter I32(int v)
        {
            Ensure(4);
            _buf[_len++] = (byte)v;
            _buf[_len++] = (byte)(v >> 8);
            _buf[_len++] = (byte)(v >> 16);
            _buf[_len++] = (byte)(v >> 24);
            return this;
        }

        public NetWriter I64(long v) { I32((int)v); return I32((int)(v >> 32)); }
        public NetWriter F32(float v) => I32(BitConverter.SingleToInt32Bits(v));
        public NetWriter F64(double v) => I64(BitConverter.DoubleToInt64Bits(v));

        /// <summary>UTF-8 with a 16-bit length. Longer strings are cut at a character boundary.</summary>
        public NetWriter Str(string s, int maxBytes = 4096)
        {
            if (string.IsNullOrEmpty(s)) return U16(0);
            maxBytes = Math.Min(maxBytes, ushort.MaxValue);
            int n = Encoding.UTF8.GetByteCount(s);
            if (n > maxBytes)
            {
                s = Truncate(s, maxBytes);
                n = Encoding.UTF8.GetByteCount(s);
            }
            Ensure(2 + n);
            U16((ushort)n);
            Encoding.UTF8.GetBytes(s, 0, s.Length, _buf, _len);
            _len += n;
            return this;
        }

        static string Truncate(string s, int maxBytes)
        {
            int bytes = 0, i = 0;
            while (i < s.Length)
            {
                int step = char.IsHighSurrogate(s[i]) && i + 1 < s.Length ? 2 : 1;
                int b = Encoding.UTF8.GetByteCount(s.ToCharArray(i, step));
                if (bytes + b > maxBytes) break;
                bytes += b;
                i += step;
            }
            return s.Substring(0, i);
        }

        public NetWriter Bytes(byte[] b, int offset, int count)
        {
            if (count < 0 || count > ushort.MaxValue) throw new ArgumentOutOfRangeException(nameof(count));
            Ensure(2 + count);
            U16((ushort)count);
            if (count > 0) Buffer.BlockCopy(b, offset, _buf, _len, count);
            _len += count;
            return this;
        }

        public NetWriter Bytes(byte[] b) => b == null ? U16(0) : Bytes(b, 0, b.Length);
        public NetWriter Vec2(V2 v) { F32(v.x); return F32(v.y); }
        public NetWriter Vec3(V3 v) { F32(v.x); F32(v.y); return F32(v.z); }

        /// <summary>Both languages; the Romanian text is left empty when it equals the English one.</summary>
        public NetWriter Loc(LocText t)
        {
            Str(t.en);
            return Str(t.ro == t.en ? "" : t.ro);
        }

        public byte[] ToArray()
        {
            var a = new byte[_len];
            Buffer.BlockCopy(_buf, 0, a, 0, _len);
            return a;
        }
    }

    /// <summary>Reads what <see cref="NetWriter"/> wrote. Every read is bounds-checked: the data comes from strangers.</summary>
    public sealed class NetReader
    {
        readonly byte[] _b;
        int _pos;
        readonly int _end;

        public NetReader(byte[] b) : this(b, 0, b?.Length ?? 0) { }

        public NetReader(byte[] b, int offset, int count)
        {
            if (b == null || offset < 0 || count < 0 || offset + count > b.Length) throw new ArgumentException("bad buffer range");
            _b = b;
            _pos = offset;
            _end = offset + count;
        }

        public int Remaining => _end - _pos;
        public bool AtEnd => _pos >= _end;

        void Need(int n)
        {
            if (n < 0 || _end - _pos < n) throw new NetFormatException("message truncated");
        }

        public byte U8() { Need(1); return _b[_pos++]; }
        public bool Bool() => U8() != 0;

        public ushort U16()
        {
            Need(2);
            int v = _b[_pos] | (_b[_pos + 1] << 8);
            _pos += 2;
            return (ushort)v;
        }

        public short I16() => (short)U16();

        public int I32()
        {
            Need(4);
            int v = _b[_pos] | (_b[_pos + 1] << 8) | (_b[_pos + 2] << 16) | (_b[_pos + 3] << 24);
            _pos += 4;
            return v;
        }

        public long I64()
        {
            uint lo = (uint)I32();
            long hi = I32();
            return (hi << 32) | lo;
        }

        public float F32() => BitConverter.Int32BitsToSingle(I32());

        /// <summary>A float that must be finite and within ±<paramref name="limit"/>.</summary>
        public float F32(float limit)
        {
            float v = F32();
            if (float.IsNaN(v) || float.IsInfinity(v) || Math.Abs(v) > limit) throw new NetFormatException("number out of range");
            return v;
        }

        public double F64() => BitConverter.Int64BitsToDouble(I64());

        public string Str(int maxBytes = 4096)
        {
            int n = U16();
            if (n > maxBytes) throw new NetFormatException("string too long");
            Need(n);
            string s = n == 0 ? "" : Encoding.UTF8.GetString(_b, _pos, n);
            _pos += n;
            return s;
        }

        public byte[] Bytes(int maxLen = ushort.MaxValue)
        {
            int n = U16();
            if (n > maxLen) throw new NetFormatException("byte block too long");
            Need(n);
            var a = new byte[n];
            if (n > 0) Buffer.BlockCopy(_b, _pos, a, 0, n);
            _pos += n;
            return a;
        }

        public V2 Vec2(float limit = 1e6f) => new V2(F32(limit), F32(limit));
        public V3 Vec3(float limit = 1e6f) => new V3(F32(limit), F32(limit), F32(limit));

        public LocText Loc(int maxBytes = 4096)
        {
            string en = Str(maxBytes);
            string ro = Str(maxBytes);
            return new LocText(en, string.IsNullOrEmpty(ro) ? en : ro);
        }
    }
}
