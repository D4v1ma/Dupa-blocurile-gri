using System.Collections.Generic;
using UnityEngine;
using UnityEngine.Rendering;

namespace Brasov.Game
{
    /// <summary>
    /// Street lamps at night. Every lamp in the city has a glowing bulb material; the nearest ones also get a real
    /// point light from a small pool, faded in and out with distance so nothing pops.
    /// </summary>
    public sealed class CityLights : MonoBehaviour
    {
        struct Lamp { public Vector3 pos; public bool old; }

        const float Cell = 64f;
        readonly Dictionary<long, List<int>> _grid = new Dictionary<long, List<int>>();
        readonly List<Lamp> _lamps = new List<Lamp>();
        readonly List<int> _near = new List<int>();
        readonly List<float> _nearDist = new List<float>();
        Light[] _pool = new Light[0];
        int[] _assigned = new int[0];
        float _radius = 140f, _timer;
        Vector3 _lastFocus = new Vector3(1e9f, 0, 0);

        static long Key(int x, int z) => ((long)x << 32) ^ (uint)z;

        public void Clear()
        {
            _grid.Clear();
            _lamps.Clear();
        }

        public void Add(Vector3 lightPos, bool oldStyle)
        {
            int i = _lamps.Count;
            _lamps.Add(new Lamp { pos = lightPos, old = oldStyle });
            long k = Key(Mathf.FloorToInt(lightPos.x / Cell), Mathf.FloorToInt(lightPos.z / Cell));
            if (!_grid.TryGetValue(k, out var list)) _grid[k] = list = new List<int>(16);
            list.Add(i);
        }

        public int Count => _lamps.Count;

        public void ApplySettings(GameSettings s)
        {
            int n = s == null ? 24 : s.preset == QualityPreset.Low ? 8 : s.preset == QualityPreset.Medium ? 16 : s.preset == QualityPreset.High ? 32 : 48;
            _radius = n <= 8 ? 90f : n <= 16 ? 120f : 160f;
            foreach (var l in _pool) if (l != null) Destroy(l.gameObject);
            _pool = new Light[n];
            _assigned = new int[n];
            for (int i = 0; i < n; i++)
            {
                var go = new GameObject("StreetLight");
                go.transform.SetParent(transform, false);
                var l = go.AddComponent<Light>();
                l.type = LightType.Point;
                l.range = 20f;
                l.shadows = LightShadows.None;
                l.renderMode = LightRenderMode.ForcePixel;
                l.enabled = false;
                _pool[i] = l;
                _assigned[i] = -1;
            }
            _lastFocus = new Vector3(1e9f, 0, 0);
        }

        /// <summary>Call every frame with the camera position and how dark it is (0 day .. 1 night).</summary>
        public void Tick(Vector3 focus, float night, float dt)
        {
            bool on = night > 0.25f;
            _timer -= dt;
            if (on && (_timer <= 0f || (focus - _lastFocus).sqrMagnitude > 400f))
            {
                _timer = 0.4f;
                _lastFocus = focus;
                Gather(focus);
            }
            for (int i = 0; i < _pool.Length; i++)
            {
                var l = _pool[i];
                int idx = _assigned[i];
                if (!on || idx < 0) { if (l.enabled) l.enabled = false; continue; }
                var lamp = _lamps[idx];
                float d = Vector3.Distance(focus, lamp.pos);
                float fade = 1f - Mathf.SmoothStep(0f, 1f, Mathf.Clamp01((d - _radius * 0.65f) / (_radius * 0.35f)));
                float target = (lamp.old ? 1.6f : 2.3f) * fade * Mathf.Clamp01((night - 0.25f) * 3f);
                l.intensity = Mathf.MoveTowards(l.intensity, target, dt * 4f);
                if (!l.enabled && l.intensity > 0.01f) l.enabled = true;
                else if (l.enabled && l.intensity <= 0.01f && target <= 0.01f) l.enabled = false;
            }
        }

        void Gather(Vector3 focus)
        {
            _near.Clear();
            _nearDist.Clear();
            int cx = Mathf.FloorToInt(focus.x / Cell), cz = Mathf.FloorToInt(focus.z / Cell);
            int r = Mathf.CeilToInt(_radius / Cell);
            float r2 = _radius * _radius;
            for (int x = cx - r; x <= cx + r; x++)
                for (int z = cz - r; z <= cz + r; z++)
                {
                    if (!_grid.TryGetValue(Key(x, z), out var list)) continue;
                    foreach (int i in list)
                    {
                        float d2 = (_lamps[i].pos - focus).sqrMagnitude;
                        if (d2 < r2) { _near.Add(i); _nearDist.Add(d2); }
                    }
                }
            // Keep the closest ones (simple selection; the lists are small).
            int n = Mathf.Min(_pool.Length, _near.Count);
            for (int a = 0; a < n; a++)
            {
                int best = a;
                for (int b = a + 1; b < _near.Count; b++) if (_nearDist[b] < _nearDist[best]) best = b;
                (_near[a], _near[best]) = (_near[best], _near[a]);
                (_nearDist[a], _nearDist[best]) = (_nearDist[best], _nearDist[a]);
            }
            // Keep lights that are still wanted on the same lamp to avoid flicker; give the rest new lamps.
            var wanted = new HashSet<int>();
            for (int a = 0; a < n; a++) wanted.Add(_near[a]);
            var free = new List<int>();
            for (int i = 0; i < _pool.Length; i++)
            {
                if (_assigned[i] >= 0 && wanted.Remove(_assigned[i])) continue;
                free.Add(i);
            }
            foreach (int lampIdx in wanted)
            {
                if (free.Count == 0) break;
                int li = free[free.Count - 1];
                free.RemoveAt(free.Count - 1);
                _assigned[li] = lampIdx;
                var lamp = _lamps[lampIdx];
                var l = _pool[li];
                l.transform.position = lamp.pos + Vector3.down * 0.3f;
                l.color = lamp.old ? new Color(1f, 0.72f, 0.42f) : new Color(1f, 0.9f, 0.78f);
                l.range = lamp.old ? 15f : 22f;
                l.intensity = 0f;
            }
            foreach (int li in free) _assigned[li] = -1;
        }
    }
}
