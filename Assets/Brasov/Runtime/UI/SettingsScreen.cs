using System;
using System.Collections.Generic;
using Brasov.Sim;
using UnityEngine;

namespace Brasov.Game
{
    /// <summary>
    /// Settings: game, graphics, controls, audio and online. Edits a copy; the copy is applied with Apply or when
    /// leaving. Volumes, language, brightness and field of view preview immediately.
    /// </summary>
    public sealed class SettingsScreen : UiScreen
    {
        enum Tab { Game, Graphics, Controls, Audio, Online }

        Tab _tab;
        GameSettings _edit;
        string _applied;
        bool _dirty;
        Vector2 _scroll;
        readonly List<Vector2Int> _resolutions = new List<Vector2Int>();
        string[] _resolutionNames = new string[0];
        string[] _mics = new string[0];

        static readonly int[] FpsLimits = { 0, 30, 60, 90, 120, 144, 165, 240 };
        static readonly FullScreenMode[] DisplayModes = { FullScreenMode.FullScreenWindow, FullScreenMode.ExclusiveFullScreen, FullScreenMode.Windowed };

        public override bool PausesGame => true;
        bool InMenu => Root.State != RootState.Playing;

        public override void OnOpen()
        {
            _edit = Root.Settings.Clone();
            _applied = Snapshot(_edit);
            BuildResolutions();
            try { _mics = Microphone.devices ?? new string[0]; }
            catch (Exception) { _mics = new string[0]; }
        }

        static string Snapshot(GameSettings s) => MiniJson.Serialize(s.ToJson());

        void BuildResolutions()
        {
            _resolutions.Clear();
            foreach (var r in Screen.resolutions)
            {
                var v = new Vector2Int(r.width, r.height);
                if (v.x >= 1024 && !_resolutions.Contains(v)) _resolutions.Add(v);
            }
            var current = new Vector2Int(_edit.width > 0 ? _edit.width : Screen.width, _edit.height > 0 ? _edit.height : Screen.height);
            if (!_resolutions.Contains(current)) _resolutions.Add(current);
            _resolutions.Sort((a, b) => b.x != a.x ? b.x.CompareTo(a.x) : b.y.CompareTo(a.y));
            _resolutionNames = new string[_resolutions.Count];
            for (int i = 0; i < _resolutions.Count; i++) _resolutionNames[i] = _resolutions[i].x + " × " + _resolutions[i].y;
        }

        public override void Draw()
        {
            Rect page;
            if (InMenu)
            {
                if (!MenuLayout.IsActivePage(this)) return;
                page = MenuLayout.Page(1000f);
                Ui.Panel(new Rect(page.x - 30, page.y - 20, page.width + 60, page.height + 30), 0.78f);
            }
            else
            {
                Ui.Shade(0.6f);
                page = Ui.Centered(1000f, Mathf.Min(Ui.H - 80f, 940f));
                Ui.Panel(new Rect(page.x - 30, page.y - 20, page.width + 60, page.height + 40));
            }

            Ui.Title(new Rect(page.x, page.y, page.width, 60), Loc.T("Settings", "Setări"));

            // Tabs.
            string[] names = { Loc.T("Game", "Joc"), Loc.T("Graphics", "Grafică"), Loc.T("Controls", "Control"), Loc.T("Audio", "Sunet"), Loc.T("Online", "Online") };
            float tw = (page.width - 4 * 8f) / names.Length;
            float y = page.y + 84f;
            for (int i = 0; i < names.Length; i++)
                if (Ui.Button(new Rect(page.x + i * (tw + 8f), y, tw, 46), names[i], (int)_tab == i, true, 19) && (int)_tab != i)
                {
                    _tab = (Tab)i;
                    _scroll = Vector2.zero;
                }
            y += 62f;

            var view = new Rect(page.x, y, page.width, page.yMax - 76f - y);
            float contentH = ContentHeight();
            Ui.KeepFocusVisible(ref _scroll, view.height);
            _scroll = GUI.BeginScrollView(view, _scroll, new Rect(0, 0, view.width - 24, contentH));
            float cy = 0f, w = view.width - 30f, h = 50f;
            switch (_tab)
            {
                case Tab.Game: DrawGame(w, h, ref cy); break;
                case Tab.Graphics: DrawGraphics(w, h, ref cy); break;
                case Tab.Controls: DrawControls(w, h, ref cy); break;
                case Tab.Audio: DrawAudio(w, h, ref cy); break;
                case Tab.Online: DrawOnline(w, h, ref cy); break;
            }
            GUI.EndScrollView();

            float by = page.yMax - 56f;
            if (Ui.Button(new Rect(page.x, by, 200, 52), "‹ " + Loc.T("Back", "Înapoi"))) OnBack();
            if (Ui.Button(new Rect(page.x + 210, by, 260, 52), Loc.T("Defaults for this tab", "Implicit pentru tab"), false, true, 18)) ResetTab();
            // Serializing is not free: compare once per frame, on the layout pass.
            if (Event.current.type == EventType.Layout) _dirty = Snapshot(_edit) != _applied;
            if (Ui.Button(new Rect(page.xMax - 220, by, 220, 52), Loc.T("Apply", "Aplică"), false, _dirty)) Apply();
        }

        float ContentHeight()
        {
            switch (_tab)
            {
                case Tab.Game: return 8 * 54f + 160f;
                case Tab.Graphics: return 20 * 54f + 40f;
                case Tab.Controls: return 4 * 54f + 60f + 19 * 34f;
                case Tab.Audio: return 5 * 54f + 20f;
                default: return 6 * 54f + 200f;
            }
        }

        // ------------------------------------------------------------------ tabs

        void DrawGame(float w, float h, ref float y)
        {
            int lang = Ui.Selector(new Rect(0, y, w, h), Loc.T("Language", "Limba"), (int)_edit.language, new[] { "English", "Română" });
            if (lang != (int)_edit.language)
            {
                _edit.language = (Language)lang;
                Loc.SetLanguage(_edit.language); // preview: the screen redraws in the new language
            }
            y += h + 4;

            bool dark = Ui.Toggle(new Rect(0, y, w, h), Loc.T("Optional 18+ content (gangs, drugs, crime)", "Conținut opțional 18+ (găști, droguri, infracțiuni)"), _edit.darkContent);
            if (dark != _edit.darkContent)
            {
                if (!dark) _edit.darkContent = false;
                else DarkContentGate.Ask(() => _edit.darkContent = true);
            }
            y += h + 2;
            Ui.Label(new Rect(8, y, w - 16, 48), Loc.T("Works as a master switch. Story and sandbox games also choose it when they are created; online, the server has to allow it too.",
                "Funcționează ca întrerupător general. Jocurile de poveste și sandbox îl aleg și la creare; online trebuie să-l permită și serverul."), 16, TextAnchor.UpperLeft, Ui.Dim);
            y += 54f;

            _edit.clock24h = Ui.Toggle(new Rect(0, y, w, h), Loc.T("24-hour clock", "Ceas de 24 de ore"), _edit.clock24h); y += h + 4;
            _edit.subtitles = Ui.Toggle(new Rect(0, y, w, h), Loc.T("Subtitles", "Subtitrări"), _edit.subtitles); y += h + 4;
            _edit.tutorialHints = Ui.Toggle(new Rect(0, y, w, h), Loc.T("Tutorial hints", "Sfaturi de început"), _edit.tutorialHints); y += h + 4;
            _edit.autosave = Ui.Toggle(new Rect(0, y, w, h), Loc.T("Autosave every 5 minutes", "Salvare automată la 5 minute"), _edit.autosave); y += h + 4;

            y += 10f;
            if (Ui.Button(new Rect(0, y, 320, 48), Loc.T("Open the saves folder", "Deschide folderul salvărilor"), false, true, 18))
                Application.OpenURL("file://" + SaveSystem.Folder.Replace('\\', '/'));
            y += 60f;
        }

        void DrawGraphics(float w, float h, ref float y)
        {
            int preset = Ui.Selector(new Rect(0, y, w, h), Loc.T("Quality", "Calitate"), (int)_edit.preset,
                new[] { Loc.T("Low", "Scăzută"), Loc.T("Medium", "Medie"), Loc.T("High", "Ridicată"), Loc.T("Ultra", "Ultra"), Loc.T("Custom", "Personalizată") });
            if (preset != (int)_edit.preset)
            {
                if (preset == (int)QualityPreset.Custom) _edit.preset = QualityPreset.Custom;
                else _edit.ApplyPreset((QualityPreset)preset);
                PreviewCamera();
            }
            y += h + 4;

            int res = Mathf.Max(0, _resolutions.IndexOf(new Vector2Int(_edit.width, _edit.height)));
            if (_resolutionNames.Length > 0)
            {
                int nr = Ui.Selector(new Rect(0, y, w, h), Loc.T("Resolution", "Rezoluție"), res, _resolutionNames);
                if (nr != res || _edit.width <= 0) { _edit.width = _resolutions[nr].x; _edit.height = _resolutions[nr].y; }
                y += h + 4;
            }
            int mode = Mathf.Max(0, Array.IndexOf(DisplayModes, _edit.fullScreenMode));
            mode = Ui.Selector(new Rect(0, y, w, h), Loc.T("Display", "Afișare"), mode,
                new[] { Loc.T("Borderless fullscreen", "Ecran complet fără margini"), Loc.T("Exclusive fullscreen", "Ecran complet exclusiv"), Loc.T("Window", "Fereastră") });
            _edit.fullScreenMode = DisplayModes[mode];
            y += h + 4;
            _edit.vSync = Ui.Toggle(new Rect(0, y, w, h), Loc.T("Vertical sync", "Sincronizare verticală"), _edit.vSync); y += h + 4;
            if (!_edit.vSync)
            {
                var fpsNames = new string[FpsLimits.Length];
                for (int i = 0; i < FpsLimits.Length; i++) fpsNames[i] = FpsLimits[i] == 0 ? Loc.T("Unlimited", "Nelimitat") : FpsLimits[i].ToString();
                int fi = Mathf.Max(0, Array.IndexOf(FpsLimits, _edit.fpsLimit));
                _edit.fpsLimit = FpsLimits[Ui.Selector(new Rect(0, y, w, h), Loc.T("Frame rate limit", "Limită de cadre"), fi, fpsNames)];
                y += h + 4;
            }

            int before = DetailHash(_edit);
            _edit.shadows = Ui.Selector(new Rect(0, y, w, h), Loc.T("Shadows", "Umbre"), Mathf.Clamp(_edit.shadows, 0, 4),
                new[] { Loc.T("Off", "Oprite"), Loc.T("Low", "Scăzute"), Loc.T("Medium", "Medii"), Loc.T("High", "Ridicate"), Loc.T("Ultra", "Ultra") }); y += h + 4;
            _edit.viewDistance = Mathf.Round(Ui.Slider(new Rect(0, y, w, h), Loc.T("View distance", "Distanța vizibilă"), _edit.viewDistance, 800f, 4000f,
                (_edit.viewDistance / 1000f).ToString("0.0") + " km") / 50f) * 50f; y += h + 4;
            _edit.detail = Ui.Slider(new Rect(0, y, w, h), Loc.T("Trees, grass and props", "Copaci, iarbă și obiecte"), _edit.detail, 0.25f, 1f, Mathf.RoundToInt(_edit.detail * 100f) + "%"); y += h + 4;
            _edit.textureQuality = Ui.Selector(new Rect(0, y, w, h), Loc.T("Textures", "Texturi"), Mathf.Clamp(_edit.textureQuality, 0, 2),
                new[] { Loc.T("Full", "Complete"), Loc.T("Half", "Jumătate"), Loc.T("Quarter", "Sfert") }); y += h + 4;
            _edit.antiAliasing = (AntiAliasing)Ui.Selector(new Rect(0, y, w, h), Loc.T("Anti-aliasing", "Anti-aliasing"), (int)_edit.antiAliasing, new[] { Loc.T("Off", "Oprit"), "FXAA", "SMAA", "TAA" }); y += h + 4;
            _edit.ambientOcclusion = Ui.Toggle(new Rect(0, y, w, h), Loc.T("Ambient occlusion", "Ocluzie ambientală"), _edit.ambientOcclusion); y += h + 4;
            _edit.reflections = Ui.Toggle(new Rect(0, y, w, h), Loc.T("Reflections", "Reflexii"), _edit.reflections); y += h + 4;
            _edit.bloom = Ui.Toggle(new Rect(0, y, w, h), Loc.T("Bloom", "Strălucire (bloom)"), _edit.bloom); y += h + 4;
            _edit.motionBlur = Ui.Toggle(new Rect(0, y, w, h), Loc.T("Motion blur", "Neclaritate de mișcare"), _edit.motionBlur); y += h + 4;
            _edit.autoExposure = Ui.Toggle(new Rect(0, y, w, h), Loc.T("Eye adaptation", "Adaptarea ochiului"), _edit.autoExposure); y += h + 4;
            if (DetailHash(_edit) != before)
            {
                _edit.preset = QualityPreset.Custom;
                PreviewCamera();
            }

            bool grain = _edit.filmGrain;
            float bright = _edit.brightness, fov = _edit.fieldOfView;
            _edit.filmGrain = Ui.Toggle(new Rect(0, y, w, h), Loc.T("Film grain", "Granulație de film"), _edit.filmGrain); y += h + 4;
            _edit.brightness = Ui.Slider(new Rect(0, y, w, h), Loc.T("Brightness", "Luminozitate"), _edit.brightness, -1f, 1f, (_edit.brightness >= 0 ? "+" : "") + _edit.brightness.ToString("0.0")); y += h + 4;
            _edit.fieldOfView = Mathf.Round(Ui.Slider(new Rect(0, y, w, h), Loc.T("Field of view", "Câmp vizual"), _edit.fieldOfView, 55f, 100f, Mathf.RoundToInt(_edit.fieldOfView) + "°")); y += h + 4;
            _edit.cameraShake = Ui.Toggle(new Rect(0, y, w, h), Loc.T("Camera shake", "Tremuratul camerei"), _edit.cameraShake); y += h + 4;
            if (grain != _edit.filmGrain || !Mathf.Approximately(bright, _edit.brightness) || !Mathf.Approximately(fov, _edit.fieldOfView)) PreviewCamera();
        }

        static int DetailHash(GameSettings s)
        {
            unchecked
            {
                int hsh = s.shadows;
                hsh = hsh * 31 + Mathf.RoundToInt(s.viewDistance);
                hsh = hsh * 31 + Mathf.RoundToInt(s.detail * 1000f);
                hsh = hsh * 31 + s.textureQuality;
                hsh = hsh * 31 + (int)s.antiAliasing;
                hsh = hsh * 31 + (s.ambientOcclusion ? 1 : 0);
                hsh = hsh * 31 + (s.reflections ? 1 : 0);
                hsh = hsh * 31 + (s.bloom ? 1 : 0);
                hsh = hsh * 31 + (s.motionBlur ? 1 : 0);
                hsh = hsh * 31 + (s.autoExposure ? 1 : 0);
                return hsh;
            }
        }

        void DrawControls(float w, float h, ref float y)
        {
            _edit.mouseSensitivity = Ui.Slider(new Rect(0, y, w, h), Loc.T("Mouse sensitivity", "Sensibilitate mouse"), _edit.mouseSensitivity, 0.2f, 3f, _edit.mouseSensitivity.ToString("0.00")); y += h + 4;
            _edit.gamepadSensitivity = Ui.Slider(new Rect(0, y, w, h), Loc.T("Controller sensitivity", "Sensibilitate controller"), _edit.gamepadSensitivity, 0.2f, 3f, _edit.gamepadSensitivity.ToString("0.00")); y += h + 4;
            _edit.invertY = Ui.Toggle(new Rect(0, y, w, h), Loc.T("Invert vertical look", "Inversează privirea verticală"), _edit.invertY); y += h + 4;
            _edit.vibration = Ui.Toggle(new Rect(0, y, w, h), Loc.T("Controller vibration", "Vibrația controllerului"), _edit.vibration); y += h + 4;

            y += 16f;
            Ui.Label(new Rect(8, y, w * 0.4f, 30), Loc.T("Action", "Acțiune"), 18, TextAnchor.MiddleLeft, Ui.Dim, true);
            Ui.Label(new Rect(w * 0.42f, y, w * 0.3f, 30), Loc.T("Keyboard and mouse", "Tastatură și mouse"), 18, TextAnchor.MiddleLeft, Ui.Dim, true);
            Ui.Label(new Rect(w * 0.72f, y, w * 0.28f, 30), Loc.T("Controller", "Controller"), 18, TextAnchor.MiddleLeft, Ui.Dim, true);
            y += 36f;
            foreach (var b in Bindings())
            {
                Ui.Rect(new Rect(0, y + 32, w, 1), new Color(1f, 1f, 1f, 0.06f));
                Ui.Label(new Rect(8, y, w * 0.4f, 32), b[0], 18, TextAnchor.MiddleLeft, Ui.Text, false, false);
                Ui.Label(new Rect(w * 0.42f, y, w * 0.3f, 32), b[1], 18, TextAnchor.MiddleLeft, Ui.Accent, true, false);
                Ui.Label(new Rect(w * 0.72f, y, w * 0.28f, 32), b[2], 18, TextAnchor.MiddleLeft, Ui.Accent, true, false);
                y += 34f;
            }
        }

        static IEnumerable<string[]> Bindings()
        {
            yield return new[] { Loc.T("Move / drive", "Mers / condus"), "W A S D", Loc.T("Left stick, RT / LT", "Stick stâng, RT / LT") };
            yield return new[] { Loc.T("Look", "Privire"), "Mouse", Loc.T("Right stick", "Stick drept") };
            yield return new[] { Loc.T("Run", "Alergare"), "Shift", "LB / L3" };
            yield return new[] { Loc.T("Jump · handbrake", "Săritură · frână de mână"), Loc.T("Space", "Spațiu"), "A" };
            yield return new[] { Loc.T("Crouch", "Ghemuire"), "Ctrl", "—" };
            yield return new[] { Loc.T("Interact · talk", "Interacțiune · vorbește"), "E", "X" };
            yield return new[] { Loc.T("Get in / out of a car", "Urcă / coboară din mașină"), "F", "Y" };
            yield return new[] { Loc.T("Phone", "Telefon"), "Tab", Loc.T("D-pad up", "Cruce sus") };
            yield return new[] { Loc.T("Map", "Hartă"), "M", "View / Back" };
            yield return new[] { Loc.T("Inventory", "Inventar"), "I", "—" };
            yield return new[] { Loc.T("Horn", "Claxon"), "H", "L3" };
            yield return new[] { Loc.T("Headlights", "Faruri"), "L", Loc.T("D-pad right", "Cruce dreapta") };
            yield return new[] { Loc.T("Siren (service vehicles)", "Sirenă (vehicule de serviciu)"), "Q", "RB" };
            yield return new[] { Loc.T("Camera view", "Unghi cameră"), "C", "R3" };
            yield return new[] { Loc.T("Emotes", "Gesturi"), "B", Loc.T("D-pad down", "Cruce jos") };
            yield return new[] { Loc.T("Chat (online)", "Chat (online)"), "T", "—" };
            yield return new[] { Loc.T("Talk on voice (online)", "Vorbește (online)"), "V", Loc.T("D-pad left", "Cruce stânga") };
            yield return new[] { Loc.T("Quick save · screenshot", "Salvare rapidă · captură"), "F5 · F12", "—" };
            yield return new[] { Loc.T("Pause", "Pauză"), "Esc", "Start / Menu" };
        }

        void DrawAudio(float w, float h, ref float y)
        {
            float a = _edit.masterVolume, b = _edit.musicVolume, c = _edit.effectsVolume, d = _edit.ambientVolume, e = _edit.voiceVolume;
            _edit.masterVolume = Ui.Slider(new Rect(0, y, w, h), Loc.T("Master", "General"), _edit.masterVolume, 0f, 1f, Pct(_edit.masterVolume)); y += h + 4;
            _edit.musicVolume = Ui.Slider(new Rect(0, y, w, h), Loc.T("Music and radio", "Muzică și radio"), _edit.musicVolume, 0f, 1f, Pct(_edit.musicVolume)); y += h + 4;
            _edit.effectsVolume = Ui.Slider(new Rect(0, y, w, h), Loc.T("Effects", "Efecte"), _edit.effectsVolume, 0f, 1f, Pct(_edit.effectsVolume)); y += h + 4;
            _edit.ambientVolume = Ui.Slider(new Rect(0, y, w, h), Loc.T("City and nature", "Oraș și natură"), _edit.ambientVolume, 0f, 1f, Pct(_edit.ambientVolume)); y += h + 4;
            _edit.voiceVolume = Ui.Slider(new Rect(0, y, w, h), Loc.T("Voices and calls", "Voci și apeluri"), _edit.voiceVolume, 0f, 1f, Pct(_edit.voiceVolume)); y += h + 4;
            bool changed = a != _edit.masterVolume || b != _edit.musicVolume || c != _edit.effectsVolume || d != _edit.ambientVolume || e != _edit.voiceVolume;
            if (changed) Root.Audio.ApplySettings(_edit); // hear it while dragging
        }

        void DrawOnline(float w, float h, ref float y)
        {
            Ui.Label(new Rect(8, y, w, 26), Loc.T("Your name online", "Numele tău online"), 18, TextAnchor.UpperLeft, Ui.Dim);
            _edit.playerName = Ui.Field(new Rect(0, y + 28, w * 0.6f, 46), _edit.playerName, 20, "settings_name");
            y += 90f;
            _edit.voiceChat = Ui.Toggle(new Rect(0, y, w, h), Loc.T("Voice chat and calls", "Chat vocal și apeluri"), _edit.voiceChat); y += h + 4;
            _edit.pushToTalk = Ui.Toggle(new Rect(0, y, w, h), Loc.T("Push to talk (V / D-pad left)", "Apasă ca să vorbești (V / cruce stânga)"), _edit.pushToTalk); y += h + 4;

            var mics = new string[_mics.Length + 1];
            mics[0] = Loc.T("Default microphone", "Microfonul implicit");
            for (int i = 0; i < _mics.Length; i++) mics[i + 1] = _mics[i];
            int mi = string.IsNullOrEmpty(_edit.microphone) ? 0 : Array.IndexOf(_mics, _edit.microphone) + 1;
            mi = Ui.Selector(new Rect(0, y, w, h), Loc.T("Microphone", "Microfon"), Mathf.Max(0, mi), mics);
            _edit.microphone = mi == 0 ? "" : _mics[mi - 1];
            y += h + 4;
            _edit.micGain = Ui.Slider(new Rect(0, y, w, h), Loc.T("Microphone level", "Nivelul microfonului"), _edit.micGain, 0.2f, 3f, Pct(_edit.micGain)); y += h + 4;
            y += 8f;
            Ui.Label(new Rect(8, y, w - 16, 90), Loc.T("Calls to other players go through the server. Nobody hears you unless you are in a call with them or talking while holding the key.",
                "Apelurile către alți jucători trec prin server. Nu te aude nimeni decât dacă ești în apel cu ei sau vorbești ținând tasta apăsată."), 16, TextAnchor.UpperLeft, Ui.Dim);
            y += 96f;
        }

        static string Pct(float v) => Mathf.RoundToInt(v * 100f) + "%";

        // ------------------------------------------------------------------ apply

        void PreviewCamera()
        {
            if (Root.Rig != null) Root.Rig.ApplySettings(_edit);
        }

        void ResetTab()
        {
            var d = GameSettings.CreateDefault();
            switch (_tab)
            {
                case Tab.Game:
                    _edit.language = d.language; _edit.clock24h = d.clock24h; _edit.subtitles = d.subtitles; _edit.tutorialHints = d.tutorialHints; _edit.autosave = d.autosave;
                    _edit.darkContent = false;
                    Loc.SetLanguage(_edit.language);
                    break;
                case Tab.Graphics:
                    _edit.ApplyPreset(d.preset);
                    _edit.width = d.width; _edit.height = d.height; _edit.fullScreenMode = d.fullScreenMode; _edit.vSync = d.vSync; _edit.fpsLimit = d.fpsLimit;
                    _edit.filmGrain = d.filmGrain; _edit.brightness = d.brightness; _edit.fieldOfView = d.fieldOfView; _edit.cameraShake = d.cameraShake;
                    PreviewCamera();
                    break;
                case Tab.Controls:
                    _edit.mouseSensitivity = d.mouseSensitivity; _edit.gamepadSensitivity = d.gamepadSensitivity; _edit.invertY = d.invertY; _edit.vibration = d.vibration;
                    break;
                case Tab.Audio:
                    _edit.masterVolume = d.masterVolume; _edit.musicVolume = d.musicVolume; _edit.effectsVolume = d.effectsVolume; _edit.ambientVolume = d.ambientVolume; _edit.voiceVolume = d.voiceVolume;
                    Root.Audio.ApplySettings(_edit);
                    break;
                case Tab.Online:
                    // The name and the online identity stay.
                    _edit.voiceChat = d.voiceChat; _edit.pushToTalk = d.pushToTalk; _edit.microphone = d.microphone; _edit.micGain = d.micGain;
                    break;
            }
        }

        void Apply()
        {
            _edit.playerName = (_edit.playerName ?? "").Trim();
            Root.UseSettings(_edit.Clone());
            _applied = Snapshot(_edit);
        }

        public override void OnBack()
        {
            if (Snapshot(_edit) != _applied) Apply();
            Root.Ui.Remove(this);
        }
    }
}
