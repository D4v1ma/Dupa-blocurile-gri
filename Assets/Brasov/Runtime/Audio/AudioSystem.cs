using System;
using System.Collections.Generic;
using Brasov.Gfx;
using UnityEngine;

namespace Brasov.Game
{
    /// <summary>
    /// All sound is synthesized at start-up, so the game ships without audio files: UI clicks, the phone ringtone,
    /// engine loops, rain, wind, the hum of the city, birds, footsteps, thunder, sirens, horns and a calm menu theme.
    /// </summary>
    public sealed class AudioSystem : MonoBehaviour
    {
        const int Rate = 44100;

        public AudioClip EngineClip { get; private set; }
        public AudioClip DieselClip { get; private set; }
        public AudioClip SirenClip { get; private set; }
        public AudioClip HornClip { get; private set; }

        AudioClip _click, _notify, _ring, _message, _cash, _error, _door, _camera, _success, _thunder, _thunderNear, _impact;
        AudioClip _rainLoop, _windLoop, _cityLoop, _birds, _menuMusic;
        readonly AudioClip[] _steps = new AudioClip[4];
        readonly AudioClip[] _snowSteps = new AudioClip[3];
        AudioSource _ui, _ringSource, _rain, _wind, _city, _birdSource, _musicSource;
        readonly List<AudioSource> _oneShots = new List<AudioSource>();
        GameSettings _s;
        float _birdTimer;
        System.Random _rng = new System.Random(7);

        public void Init(GameSettings s)
        {
            _s = s;
            _click = Make("click", 0.05f, (t, i) => Mathf.Sin(t * 2f * Mathf.PI * 1900f) * Env(t, 0.002f, 0.04f) * 0.35f);
            _notify = Make("notify", 0.5f, (t, i) => (Tone(t, 1318.5f) * Env(t, 0.005f, 0.22f) + Tone(t - 0.12f, 1760f) * Env(t - 0.12f, 0.005f, 0.3f)) * 0.3f);
            _message = Make("message", 0.45f, (t, i) => (Tone(t, 987.8f) * Env(t, 0.004f, 0.12f) + Tone(t - 0.09f, 1479.98f) * Env(t - 0.09f, 0.004f, 0.25f)) * 0.32f);
            _ring = MakeRingtone();
            _cash = Make("cash", 0.6f, (t, i) => (Tone(t, 2093f) * Env(t, 0.002f, 0.25f) + Tone(t - 0.06f, 2637f) * Env(t - 0.06f, 0.002f, 0.4f) + Noise() * Env(t, 0.001f, 0.03f) * 0.4f) * 0.28f);
            _error = Make("error", 0.35f, (t, i) => Square(t, 196f) * Env(t, 0.01f, 0.3f) * 0.12f);
            _success = Make("success", 0.9f, (t, i) => (Tone(t, 523.25f) * Env(t, 0.01f, 0.5f) + Tone(t - 0.1f, 659.25f) * Env(t - 0.1f, 0.01f, 0.5f) + Tone(t - 0.2f, 783.99f) * Env(t - 0.2f, 0.01f, 0.6f) + Tone(t - 0.3f, 1046.5f) * Env(t - 0.3f, 0.01f, 0.6f)) * 0.22f);
            _door = Make("door", 0.35f, (t, i) => (Noise() * 0.5f + Mathf.Sin(t * 2f * Mathf.PI * 90f)) * Env(t, 0.003f, 0.18f) * 0.4f);
            _impact = Make("impact", 0.7f, (t, i) => (Noise() * Env(t, 0.001f, 0.12f) * 0.8f + Mathf.Sin(t * 2f * Mathf.PI * (70f - t * 40f)) * Env(t, 0.002f, 0.35f)) * 0.6f, lowpass: 0.4f);
            _camera = Make("shutter", 0.18f, (t, i) => Noise() * (Env(t, 0.001f, 0.02f) + Env(t - 0.07f, 0.001f, 0.04f)) * 0.5f);
            _thunder = MakeThunder("thunder", 5.5f, 0.6f);
            _thunderNear = MakeThunder("thunderNear", 4f, 1f);
            for (int k = 0; k < _steps.Length; k++)
            {
                float f = 70f + k * 12f;
                _steps[k] = Make("step" + k, 0.16f, (t, i) => (Noise() * 0.6f + Mathf.Sin(t * 2f * Mathf.PI * f) * 0.8f) * Env(t, 0.002f, 0.06f) * 0.5f, lowpass: 0.25f);
            }
            for (int k = 0; k < _snowSteps.Length; k++) _snowSteps[k] = Make("snowstep" + k, 0.25f, (t, i) => Noise() * Env(t, 0.02f, 0.12f) * 0.35f, lowpass: 0.5f);
            EngineClip = MakeEngine("engine", 4, 34f);
            DieselClip = MakeEngine("diesel", 6, 22f);
            SirenClip = Make("siren", 4f, (t, i) => { float f = 760f + 420f * Mathf.Sin(t * Mathf.PI * 0.5f * 2f); return Saw(PhaseAcc(f)) * 0.22f; }, loop: true);
            HornClip = Make("horn", 0.6f, (t, i) => (Square(t, 415f) * 0.5f + Square(t, 523f) * 0.5f) * Env(t, 0.01f, 0.55f, true) * 0.25f, lowpass: 0.35f, loop: true);
            _rainLoop = Make("rain", 4f, (t, i) => Noise() * 0.45f + (_rng.NextDouble() < 0.0006 ? (float)_rng.NextDouble() : 0f), lowpass: 0.55f, loop: true);
            _windLoop = MakeWind();
            _cityLoop = MakeCity();
            _birds = MakeBirds();
            _menuMusic = MakeMusic();

            _ui = Source("UI", false);
            _ringSource = Source("Ring", false);
            _ringSource.clip = _ring;
            _ringSource.loop = true;
            _rain = Loop("Rain", _rainLoop);
            _wind = Loop("Wind", _windLoop);
            _city = Loop("City", _cityLoop);
            _birdSource = Source("Birds", false);
            _musicSource = Source("Music", false);
            _musicSource.loop = true;
            ApplySettings(s);
        }

        public void ApplySettings(GameSettings s)
        {
            _s = s;
            AudioListener.volume = s != null ? s.masterVolume : 1f;
        }

        float Fx => _s != null ? _s.effectsVolume : 1f;
        float Amb => _s != null ? _s.ambientVolume : 1f;
        float Mus => _s != null ? _s.musicVolume : 1f;

        AudioSource Source(string name, bool spatial)
        {
            var go = new GameObject("Audio_" + name);
            go.transform.SetParent(transform, false);
            var a = go.AddComponent<AudioSource>();
            a.playOnAwake = false;
            a.spatialBlend = spatial ? 1f : 0f;
            return a;
        }

        AudioSource Loop(string name, AudioClip clip)
        {
            var a = Source(name, false);
            a.clip = clip;
            a.loop = true;
            a.volume = 0f;
            a.Play();
            return a;
        }

        // ------------------------------------------------------------------ synthesis helpers

        static float Env(float t, float attack, float decay, bool sustain = false)
        {
            if (t < 0f) return 0f;
            if (t < attack) return t / attack;
            if (sustain) return 1f;
            return Mathf.Exp(-(t - attack) / Mathf.Max(0.0001f, decay));
        }

        static float Tone(float t, float f) => t < 0f ? 0f : Mathf.Sin(t * 2f * Mathf.PI * f) + 0.3f * Mathf.Sin(t * 4f * Mathf.PI * f) * Mathf.Exp(-t * 8f);
        static float Square(float t, float f) => Mathf.Sin(t * 2f * Mathf.PI * f) >= 0f ? 1f : -1f;
        static float Saw(float phase) => (phase - Mathf.Floor(phase)) * 2f - 1f;
        float Noise() => (float)_rng.NextDouble() * 2f - 1f;

        double _phase;
        float PhaseAcc(float freq)
        {
            _phase += freq / Rate;
            if (_phase > 1e6) _phase -= 1e6;
            return (float)_phase;
        }

        AudioClip Make(string name, float seconds, Func<float, int, float> f, float lowpass = 1f, bool loop = false)
        {
            int n = Mathf.CeilToInt(seconds * Rate);
            var data = new float[n];
            float lp = 0f;
            _phase = 0;
            for (int i = 0; i < n; i++)
            {
                float v = f(i / (float)Rate, i);
                lp += (v - lp) * lowpass;
                data[i] = lp;
            }
            if (loop) { data = Crossfade(data, Mathf.Min(n / 4, 2048)); n = data.Length; }
            var clip = AudioClip.Create(name, n, 1, Rate, false);
            clip.SetData(data, 0);
            return clip;
        }

        /// <summary>Blends the tail into the head and drops the tail, so the loop point is seamless.</summary>
        static float[] Crossfade(float[] d, int len)
        {
            int n = d.Length;
            var o = new float[n - len];
            for (int i = 0; i < o.Length; i++) o[i] = d[i];
            for (int i = 0; i < len; i++)
            {
                float t = i / (float)len;
                o[i] = d[i] * t + d[n - len + i] * (1f - t);
            }
            return o;
        }

        AudioClip MakeRingtone()
        {
            // A cheerful little phrase, repeated with a pause (the clip loops while ringing).
            float[] notes = { 1318.5f, 1174.7f, 739.99f, 830.61f, 1108.7f, 987.77f, 587.33f, 659.25f, 987.77f, 880f, 554.37f, 659.25f, 880f };
            float[] lens = { 0.125f, 0.125f, 0.25f, 0.25f, 0.125f, 0.125f, 0.25f, 0.25f, 0.125f, 0.125f, 0.25f, 0.25f, 0.6f };
            float total = 0f;
            foreach (var l in lens) total += l;
            float seconds = total + 1.2f;
            return Make("ringtone", seconds, (t, i) =>
            {
                float acc = 0f;
                for (int k = 0; k < notes.Length; k++)
                {
                    if (t >= acc && t < acc + lens[k])
                    {
                        float lt = t - acc;
                        return (Mathf.Sin(lt * 2f * Mathf.PI * notes[k]) * 0.7f + Square(lt, notes[k]) * 0.12f) * Env(lt, 0.004f, lens[k] * 0.9f) * 0.3f;
                    }
                    acc += lens[k];
                }
                return 0f;
            }, 0.6f);
        }

        AudioClip MakeThunder(string name, float seconds, float strength)
        {
            float lp = 0f, lp2 = 0f;
            return Make(name, seconds, (t, i) =>
            {
                float crack = Env(t, 0.005f, 0.15f) * Noise() * strength;
                float rumble = Noise();
                lp += (rumble - lp) * 0.02f;
                lp2 += (lp - lp2) * 0.05f;
                float roll = (0.6f + 0.4f * Mathf.Sin(t * 3.1f) * Mathf.Sin(t * 1.3f + 1f)) * Env(t, 0.08f, seconds * 0.35f);
                return (crack * 0.5f + lp2 * 9f * roll) * 0.8f;
            });
        }

        AudioClip MakeEngine(string name, int cylinders, float baseFreq)
        {
            // Pulse train of the firing order plus mechanical noise; pitch is varied at run time for RPM.
            float lp = 0f;
            return Make(name, 2f, (t, i) =>
            {
                float f = baseFreq;
                float ph = PhaseAcc(f * cylinders / 2f);
                float frac = ph - Mathf.Floor(ph);
                float pulse = Mathf.Exp(-frac * 9f) * 2f - 0.6f;
                float rumble = Mathf.Sin(t * 2f * Mathf.PI * f * 0.5f) * 0.4f;
                lp += (Noise() - lp) * 0.08f;
                return (pulse * 0.55f + rumble + lp * 0.35f) * 0.3f;
            }, 0.35f, loop: true);
        }

        AudioClip MakeWind()
        {
            float lp = 0f, band = 0f;
            return Make("wind", 6f, (t, i) =>
            {
                lp += (Noise() - lp) * 0.012f;
                band += (lp - band) * 0.3f;
                float gust = 0.5f + 0.5f * Mathf.Sin(t * 0.9f) * Mathf.Sin(t * 0.37f + 2f);
                return (lp - band * 0.5f) * 6f * (0.4f + gust * 0.6f);
            }, loop: true);
        }

        AudioClip MakeCity()
        {
            // Distant traffic: low rumble, passing swells, the odd far horn.
            float lp = 0f;
            return Make("city", 8f, (t, i) =>
            {
                lp += (Noise() - lp) * 0.006f;
                float swell = 0.6f + 0.4f * Mathf.Sin(t * 0.8f + Mathf.Sin(t * 0.21f) * 3f);
                float horn = (t > 5.1f && t < 5.4f) ? Square(t, 440f) * 0.02f * Env(t - 5.1f, 0.02f, 0.2f) : 0f;
                return lp * 7f * swell + horn;
            }, 0.5f, loop: true);
        }

        AudioClip MakeBirds()
        {
            return Make("birds", 3f, (t, i) =>
            {
                float v = 0f;
                for (int k = 0; k < 4; k++)
                {
                    float start = 0.2f + k * 0.55f;
                    float lt = t - start;
                    if (lt < 0f || lt > 0.35f) continue;
                    float f = 3200f + 900f * Mathf.Sin(lt * 40f + k) + k * 300f;
                    v += Mathf.Sin(PhaseAcc(f) * 2f * Mathf.PI) * Env(lt, 0.01f, 0.08f) * (0.6f + 0.4f * Mathf.Sin(lt * 90f));
                }
                return v * 0.18f;
            });
        }

        AudioClip MakeMusic()
        {
            // A slow, wistful progression (Am - F - C - G) with soft pads and a bell arpeggio: late afternoon in the old town.
            float[][] chords =
            {
                new[] { 220f, 261.63f, 329.63f }, new[] { 174.61f, 220f, 261.63f },
                new[] { 130.81f, 196f, 261.63f }, new[] { 196f, 246.94f, 293.66f },
            };
            const float chordLen = 4f;
            float lp = 0f;
            return Make("menuMusic", chordLen * 8f, (t, i) =>
            {
                int ci = (int)(t / chordLen) % 4;
                float lt = t - Mathf.Floor(t / chordLen) * chordLen;
                var c = chords[ci];
                float pad = 0f;
                foreach (var f in c) pad += Mathf.Sin(t * 2f * Mathf.PI * f) + 0.35f * Mathf.Sin(t * 2f * Mathf.PI * f * 2.003f);
                pad *= 0.06f * Mathf.Clamp01(lt / 0.8f) * Mathf.Clamp01((chordLen - lt) / 0.6f + 0.3f);
                float step = 0.5f;
                int ni = (int)(lt / step);
                float nt = lt - ni * step;
                float bellF = c[ni % 3] * (ni % 4 == 3 ? 4f : 2f);
                float bell = Mathf.Sin(nt * 2f * Mathf.PI * bellF) * Env(nt, 0.003f, 0.35f) * 0.07f;
                float bass = Mathf.Sin(t * 2f * Mathf.PI * c[0] * 0.5f) * 0.08f;
                float v = pad + bell + bass;
                lp += (v - lp) * 0.4f;
                return lp;
            }, loop: true);
        }

        // ------------------------------------------------------------------ playback

        void PlayUi(AudioClip c, float volume = 1f)
        {
            if (c == null || _ui == null) return;
            _ui.PlayOneShot(c, volume * Fx);
        }

        public void Click() => PlayUi(_click, 0.6f);
        public void Notify() => PlayUi(_notify);
        public void Message() => PlayUi(_message);
        public void Cash() => PlayUi(_cash, 0.9f);
        public void Error() => PlayUi(_error);
        public void Success() => PlayUi(_success);
        public void Shutter() => PlayUi(_camera);

        /// <summary>A crash or a hard knock at a point in the world (strength 0..1).</summary>
        public void Impact(Vector3 pos, float strength)
        {
            if (strength <= 0.02f) return;
            PlayAt(_impact, pos, Mathf.Clamp01(0.25f + strength), Mathf.Lerp(1.15f, 0.8f, strength), 90f);
        }
        public void Door() => PlayUi(_door, 0.7f);

        public void Ringing(bool on)
        {
            if (_ringSource == null) return;
            _ringSource.volume = Fx * 0.8f;
            if (on && !_ringSource.isPlaying) _ringSource.Play();
            else if (!on && _ringSource.isPlaying) _ringSource.Stop();
        }

        /// <summary>A 3D one-shot at a point.</summary>
        public void PlayAt(AudioClip clip, Vector3 pos, float volume = 1f, float pitch = 1f, float maxDistance = 120f)
        {
            if (clip == null) return;
            AudioSource src = null;
            foreach (var s in _oneShots) if (!s.isPlaying) { src = s; break; }
            if (src == null)
            {
                if (_oneShots.Count >= 24) return;
                src = Source("OneShot", true);
                src.rolloffMode = AudioRolloffMode.Linear;
                src.dopplerLevel = 0f;
                _oneShots.Add(src);
            }
            src.transform.position = pos;
            src.maxDistance = maxDistance;
            src.minDistance = 2f;
            src.pitch = pitch;
            src.volume = volume * Fx;
            src.clip = clip;
            src.Play();
        }

        public void Footstep(Vector3 pos, GroundLayer ground, float volume = 0.5f)
        {
            var c = ground == GroundLayer.Snow ? _snowSteps[_rng.Next(_snowSteps.Length)] : _steps[_rng.Next(_steps.Length)];
            PlayAt(c, pos, volume, 0.9f + (float)_rng.NextDouble() * 0.2f, 25f);
        }

        public void Thunder(float delay, Vector3 listener)
        {
            StartCoroutine(ThunderLater(delay, listener));
        }

        System.Collections.IEnumerator ThunderLater(float delay, Vector3 listener)
        {
            yield return new WaitForSeconds(delay);
            PlayUi(delay < 2f ? _thunderNear : _thunder, Mathf.Lerp(1f, 0.55f, delay / 6f) * Amb / Mathf.Max(0.01f, Fx));
        }

        /// <summary>A looping 3D source for a vehicle engine (pitch/volume driven by the vehicle).</summary>
        public AudioSource CreateLoop(Transform parent, AudioClip clip, float maxDistance = 80f)
        {
            var go = new GameObject("Loop_" + (clip != null ? clip.name : "none"));
            go.transform.SetParent(parent, false);
            var a = go.AddComponent<AudioSource>();
            a.clip = clip;
            a.loop = true;
            a.spatialBlend = 1f;
            a.rolloffMode = AudioRolloffMode.Linear;
            a.minDistance = 3f;
            a.maxDistance = maxDistance;
            a.dopplerLevel = 0.4f;
            a.volume = 0f;
            a.playOnAwake = false;
            if (clip != null) a.Play();
            return a;
        }

        public float EffectsVolume => Fx;

        /// <summary>Background layers: rain, wind, city hum and birds in the day; quieter indoors and in cars.</summary>
        public void SetAmbience(float rain, float wind, float city, float daylight, float muffle, float dt)
        {
            float k = Mathf.Clamp01(dt * 1.5f);
            float m = 1f - Mathf.Clamp01(muffle) * 0.65f;
            if (_rain != null) _rain.volume = Mathf.Lerp(_rain.volume, Mathf.Clamp01(rain) * 0.5f * Amb * m, k);
            if (_wind != null) _wind.volume = Mathf.Lerp(_wind.volume, (0.05f + Mathf.Clamp01(wind) * 0.4f) * Amb * m, k);
            if (_city != null) _city.volume = Mathf.Lerp(_city.volume, Mathf.Clamp01(city) * 0.35f * Amb * m, k);
            _birdTimer -= dt;
            if (_birdTimer <= 0f)
            {
                _birdTimer = 4f + (float)_rng.NextDouble() * 9f;
                if (daylight > 0.5f && rain < 0.1f && _birdSource != null)
                {
                    _birdSource.pitch = 0.85f + (float)_rng.NextDouble() * 0.3f;
                    _birdSource.PlayOneShot(_birds, 0.35f * Amb * m * (1f - Mathf.Clamp01(city - 0.5f)));
                }
            }
        }

        bool _menuMusicOn;

        /// <summary>Fades the menu theme in or out; the fade runs on its own (call once).</summary>
        public void MenuMusic(bool on)
        {
            _menuMusicOn = on;
            if (on && _musicSource != null && _menuMusic != null)
            {
                if (_musicSource.clip != _menuMusic) { _musicSource.clip = _menuMusic; _musicSource.volume = 0f; }
                if (!_musicSource.isPlaying) _musicSource.Play();
            }
        }

        void Update()
        {
            if (_musicSource == null || _musicSource.clip == null) return;
            float target = _menuMusicOn ? 0.5f * Mus : 0f;
            _musicSource.volume = Mathf.MoveTowards(_musicSource.volume, target, Time.unscaledDeltaTime * 0.25f);
            if (!_menuMusicOn && _musicSource.volume <= 0.001f && _musicSource.isPlaying) _musicSource.Pause();
        }
    }
}
