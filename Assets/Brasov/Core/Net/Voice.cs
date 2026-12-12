using System;
using System.Collections.Generic;

namespace Brasov.Net
{
    /// <summary>ITU-T G.711 µ-law: 16-bit PCM to 8-bit and back. Phone quality, which is exactly the point.</summary>
    public static class MuLaw
    {
        const int Bias = 0x84, Clip = 32635;
        static readonly byte[] ExpLut = BuildLut();
        static readonly short[] DecodeLut = BuildDecode();

        static byte[] BuildLut()
        {
            var t = new byte[256];
            for (int i = 0; i < 256; i++)
            {
                int e = 0, v = i;
                while (v > 1) { v >>= 1; e++; }
                t[i] = (byte)e;
            }
            return t;
        }

        static short[] BuildDecode()
        {
            var t = new short[256];
            for (int i = 0; i < 256; i++)
            {
                int u = ~i & 0xFF;
                int sign = u & 0x80, exponent = (u >> 4) & 0x07, mantissa = u & 0x0F;
                int sample = (((mantissa << 3) + Bias) << exponent) - Bias;
                t[i] = (short)(sign != 0 ? -sample : sample);
            }
            return t;
        }

        public static byte Encode(short pcm)
        {
            int sign = (pcm >> 8) & 0x80;
            int sample = sign != 0 ? -pcm : pcm;
            if (sample > Clip) sample = Clip;
            sample += Bias;
            int exponent = ExpLut[(sample >> 7) & 0xFF];
            int mantissa = (sample >> (exponent + 3)) & 0x0F;
            return (byte)~(sign | (exponent << 4) | mantissa);
        }

        public static short Decode(byte u) => DecodeLut[u];

        /// <summary>Encodes float samples (-1..1).</summary>
        public static void Encode(float[] src, int offset, int count, byte[] dst, int dstOffset = 0)
        {
            for (int i = 0; i < count; i++)
            {
                float f = src[offset + i];
                if (f > 1f) f = 1f; else if (f < -1f) f = -1f;
                dst[dstOffset + i] = Encode((short)(f * 32767f));
            }
        }

        public static void Decode(byte[] src, int count, short[] dst)
        {
            int n = Math.Min(count, dst.Length);
            for (int i = 0; i < n; i++) dst[i] = DecodeLut[src[i]];
            for (int i = n; i < dst.Length; i++) dst[i] = 0;
        }
    }

    /// <summary>
    /// Streaming sample-rate converter (linear interpolation). When reducing the rate a one-pole low-pass
    /// removes most of what would alias. Keeps its state between calls, so chunks can be any size.
    /// </summary>
    public sealed class VoiceResampler
    {
        readonly double _step;
        readonly float _alpha;
        double _pos;
        float _prev, _lp;
        float[] _tmp = new float[0];

        public readonly int InRate, OutRate;

        public VoiceResampler(int inRate, int outRate)
        {
            if (inRate <= 0 || outRate <= 0) throw new ArgumentOutOfRangeException(nameof(inRate));
            InRate = inRate;
            OutRate = outRate;
            _step = (double)inRate / outRate;
            _alpha = outRate < inRate ? 1f - (float)Math.Exp(-2.0 * Math.PI * (outRate * 0.42) / inRate) : 1f;
        }

        public void Process(float[] input, int offset, int count, List<float> output)
        {
            if (count <= 0) return;
            if (_tmp.Length < count) _tmp = new float[count];
            for (int i = 0; i < count; i++)
            {
                _lp += _alpha * (input[offset + i] - _lp);
                _tmp[i] = _lp;
            }
            double p = _pos;
            while (p < count - 1)
            {
                int i = (int)Math.Floor(p);
                float frac = (float)(p - i);
                float a = i < 0 ? _prev : _tmp[i];
                float b = _tmp[i + 1];
                output.Add(a + frac * (b - a));
                p += _step;
            }
            _pos = p - count;
            _prev = _tmp[count - 1];
        }
    }

    /// <summary>Decides when the microphone hears speech, so silence is not sent. Adapts to background noise.</summary>
    public sealed class VoiceActivityDetector
    {
        public float threshold = 2.8f;
        public float minRms = 0.006f;
        public float hangoverSeconds = 0.4f;
        float _noise = 0.004f;
        float _hang;

        public float NoiseFloor => _noise;
        public float LastRms { get; private set; }

        public bool Process(float[] frame, int offset, int count, float frameSeconds)
        {
            double sum = 0;
            for (int i = 0; i < count; i++) { float s = frame[offset + i]; sum += s * s; }
            float rms = count > 0 ? (float)Math.Sqrt(sum / count) : 0f;
            LastRms = rms;
            bool speech = rms > Math.Max(minRms, _noise * threshold);
            if (speech) _hang = hangoverSeconds;
            else
            {
                _hang -= frameSeconds;
                // The noise floor follows quiet frames quickly and loud ones slowly.
                _noise += (rms - _noise) * (rms < _noise ? 0.2f : 0.03f);
            }
            return speech || _hang > 0f;
        }
    }

    /// <summary>
    /// Smooths out network timing: holds a few frames before playing, reorders, drops late duplicates
    /// and hides lost frames by fading the last one out.
    /// </summary>
    public sealed class VoiceJitterBuffer
    {
        public int targetDepth = 3;
        public int maxDepth = 15;
        readonly Dictionary<int, byte[]> _frames = new Dictionary<int, byte[]>();
        readonly short[] _last = new short[Protocol.VoiceFrameSamples];
        bool _hasRef, _playing;
        ushort _refRaw;
        int _refSeq, _next, _concealed;

        public int Buffered => _frames.Count;
        public bool Playing => _playing;
        public int Played { get; private set; }
        public int Lost { get; private set; }

        int Unwrap(ushort seq)
        {
            if (!_hasRef) { _hasRef = true; _refRaw = seq; _refSeq = seq; return seq; }
            int diff = (short)(ushort)(seq - _refRaw);
            int s = _refSeq + diff;
            if (diff > 0) { _refRaw = seq; _refSeq = s; }
            return s;
        }

        int MinKey()
        {
            int m = int.MaxValue;
            foreach (var k in _frames.Keys) if (k < m) m = k;
            return m;
        }

        public void Push(ushort seq, byte[] payload)
        {
            if (payload == null) return;
            int s = Unwrap(seq);
            if (_playing && s < _next) return;
            if (_frames.ContainsKey(s)) return;
            _frames[s] = payload;
            if (_frames.Count > maxDepth)
            {
                // Too much delay piled up (e.g. after a hiccup): jump forward.
                while (_frames.Count > targetDepth) _frames.Remove(MinKey());
                if (_playing) _next = MinKey();
            }
        }

        /// <summary>Fills one 20 ms frame. Returns false when it is silence or concealment.</summary>
        public bool Pop(short[] dst)
        {
            if (!_playing)
            {
                if (_frames.Count < targetDepth) { Conceal(dst); return false; }
                _playing = true;
                _next = MinKey();
            }
            if (_frames.TryGetValue(_next, out var data))
            {
                _frames.Remove(_next);
                _next++;
                MuLaw.Decode(data, data.Length, dst);
                Array.Copy(dst, _last, Math.Min(dst.Length, _last.Length));
                _concealed = 0;
                Played++;
                return true;
            }
            _next++;
            Lost++;
            if (_frames.Count == 0) _playing = false;
            else
            {
                int min = MinKey();
                if (min > _next + maxDepth) _next = min;
            }
            Conceal(dst);
            return false;
        }

        void Conceal(short[] dst)
        {
            float g = _concealed < 3 ? (float)Math.Pow(0.5, _concealed + 1) : 0f;
            _concealed++;
            for (int i = 0; i < dst.Length; i++) dst[i] = i < _last.Length ? (short)(_last[i] * g) : (short)0;
        }

        public void Clear()
        {
            _frames.Clear();
            _playing = false;
            _hasRef = false;
            _concealed = 3;
            Array.Clear(_last, 0, _last.Length);
        }
    }

    /// <summary>Microphone to network: resample to 8 kHz, cut into 20 ms frames, skip silence, µ-law encode.</summary>
    public sealed class VoiceEncoder
    {
        readonly VoiceResampler _resampler;
        readonly List<float> _pending = new List<float>();
        readonly float[] _frame = new float[Protocol.VoiceFrameSamples];
        public readonly VoiceActivityDetector vad = new VoiceActivityDetector();
        /// <summary>When true every frame is sent (push-to-talk held), otherwise only speech.</summary>
        public bool sendAll;
        public float gain = 1f;
        ushort _seq;

        public VoiceEncoder(int micRate) { _resampler = new VoiceResampler(micRate, Protocol.VoiceRate); }

        /// <summary>Feeds microphone samples; <paramref name="send"/> receives (sequence, 160 µ-law bytes) for each frame worth sending.</summary>
        public void Feed(float[] samples, int offset, int count, Action<ushort, byte[]> send)
        {
            _resampler.Process(samples, offset, count, _pending);
            int n = Protocol.VoiceFrameSamples;
            int used = 0;
            while (_pending.Count - used >= n)
            {
                for (int i = 0; i < n; i++) _frame[i] = _pending[used + i] * gain;
                used += n;
                bool voice = vad.Process(_frame, 0, n, n / (float)Protocol.VoiceRate);
                ushort seq = _seq++;
                if (!voice && !sendAll) continue;
                var bytes = new byte[n];
                MuLaw.Encode(_frame, 0, n, bytes);
                send(seq, bytes);
            }
            if (used > 0) _pending.RemoveRange(0, used);
        }
    }

    /// <summary>
    /// Network to speaker: a jitter buffer and an upsampler to the output rate. <see cref="Read"/> is called from the
    /// audio thread, <see cref="Push"/> from the game thread, so both lock.
    /// </summary>
    public sealed class VoicePlayback
    {
        readonly object _lock = new object();
        readonly VoiceJitterBuffer _jitter = new VoiceJitterBuffer();
        readonly VoiceResampler _resampler;
        readonly short[] _pcm = new short[Protocol.VoiceFrameSamples];
        readonly float[] _f = new float[Protocol.VoiceFrameSamples];
        readonly List<float> _out = new List<float>();
        int _outPos;
        public float volume = 1f;

        public VoicePlayback(int outputRate) { _resampler = new VoiceResampler(Protocol.VoiceRate, outputRate); }

        public int Buffered { get { lock (_lock) return _jitter.Buffered; } }

        public void Push(ushort seq, byte[] mulaw)
        {
            lock (_lock) _jitter.Push(seq, mulaw);
        }

        /// <summary>Fills <paramref name="dst"/> with mono samples at the output rate.</summary>
        public void Read(float[] dst, int offset, int count)
        {
            lock (_lock)
            {
                for (int i = 0; i < count; i++)
                {
                    if (_outPos >= _out.Count)
                    {
                        _out.Clear();
                        _outPos = 0;
                        _jitter.Pop(_pcm);
                        for (int k = 0; k < _pcm.Length; k++) _f[k] = _pcm[k] / 32768f;
                        _resampler.Process(_f, 0, _f.Length, _out);
                        if (_out.Count == 0) { dst[offset + i] = 0f; continue; }
                    }
                    dst[offset + i] = _out[_outPos++] * volume;
                }
            }
        }

        public void Clear()
        {
            lock (_lock)
            {
                _jitter.Clear();
                _out.Clear();
                _outPos = 0;
            }
        }
    }
}
