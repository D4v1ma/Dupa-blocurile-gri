using System;
using System.Collections;
using System.Collections.Generic;
using System.Threading.Tasks;
using Brasov.Content;
using Brasov.Sim;
using Brasov.World;
using UnityEngine;

namespace Brasov.Game
{
    public enum RootState { Booting, Menu, Loading, Playing, Failed }

    /// <summary>
    /// The game's entry point. Created automatically after any scene loads (no prefabs or scene setup needed):
    /// loads the settings, generates Brașov on a worker thread, builds the world behind the loading screen,
    /// then runs the main menu flyover and the game sessions (story, sandbox, online).
    /// </summary>
    [DefaultExecutionOrder(-1000)]
    public sealed class GameRoot : MonoBehaviour
    {
        public const int CitySeed = 1907;

        public static GameRoot I { get; private set; }
        public static string Version => string.IsNullOrEmpty(Application.version) ? "1.0" : Application.version;

        public GameSettings Settings { get; private set; }
        public InputService Input { get; } = new InputService();
        public UiRoot Ui { get; } = new UiRoot();
        public MaterialLibrary Materials { get; private set; }
        public CityWorld World { get; private set; }
        public CameraRig Rig { get; private set; }
        public AudioSystem Audio { get; private set; }
        public GameSession Session { get; private set; }
        public CityLayout City { get; private set; }
        /// <summary>Streets for cars (GPS, traffic).</summary>
        public RoadGraph CarGraph { get; private set; }
        /// <summary>Streets, footpaths and trails (pedestrians, walking routes).</summary>
        public RoadGraph WalkGraph { get; private set; }
        public RootState State { get; private set; }
        public float Progress { get; private set; }
        public LocText Status { get; private set; }
        public string Error { get; private set; }
        /// <summary>The main menu shows today's real date at golden hour.</summary>
        public GameTime MenuTime { get; private set; }
        public WeatherState MenuWeather { get; private set; }
        public bool Paused => Session != null && Session.Paused;

        float _menuClock;
        bool _quitting;
        readonly List<Vector3> _menuShots = new List<Vector3>();

        // ------------------------------------------------------------------ startup

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.AfterSceneLoad)]
        static void Bootstrap()
        {
            if (I != null) return;
            // Escape hatch for test scenes and tools: put an object with this name in the scene.
            if (GameObject.Find("NoBrasovBoot") != null) return;
            var go = new GameObject("GameRoot");
            DontDestroyOnLoad(go);
            go.AddComponent<GameRoot>();
        }

        void Awake()
        {
            if (I != null && I != this) { Destroy(gameObject); return; }
            I = this;
            Application.runInBackground = true; // online sessions keep their connection while alt-tabbed
            Settings = GameSettings.Load();
            Settings.Apply();
            DisableSceneObjects();
            Rig = CameraRig.Create(Settings);
            var audioGo = new GameObject("Audio");
            DontDestroyOnLoad(audioGo);
            Audio = audioGo.AddComponent<AudioSystem>();
            Audio.Init(Settings);
            GameSettings.Changed += OnSettingsChanged;
            State = RootState.Booting;
            Ui.Push(new LoadingScreen(true));
            StartCoroutine(Guard(Boot(), Fail));
        }

        void OnDestroy()
        {
            if (I != this) return;
            GameSettings.Changed -= OnSettingsChanged;
            I = null;
        }

        /// <summary>Scenes may contain a default camera, light or listener; the game brings its own.</summary>
        static void DisableSceneObjects()
        {
            foreach (var c in FindAll<Camera>()) c.gameObject.SetActive(false);
            foreach (var l in FindAll<Light>()) if (l.type == LightType.Directional) l.gameObject.SetActive(false);
            foreach (var a in FindAll<AudioListener>()) a.enabled = false;
        }

        static T[] FindAll<T>() where T : UnityEngine.Object
        {
#if UNITY_6000_4_OR_NEWER
            return FindObjectsByType<T>();
#elif UNITY_2023_1_OR_NEWER
            return FindObjectsByType<T>(FindObjectsSortMode.None);
#else
            return FindObjectsOfType<T>();
#endif
        }

        void SetStatus(float progress, LocText status)
        {
            Progress = Mathf.Clamp01(progress);
            Status = status;
        }

        IEnumerator Boot()
        {
            SetStatus(0f, new LocText("Waking up the city…", "Orașul se trezește…"));
            yield return null;

            // The city is generated on a worker thread while the textures are synthesized.
            float genProgress = 0f;
            var gen = new CityGenerator(new CityGenerator.Options { seed = CitySeed });
            gen.Progress = (what, t) => genProgress = t;
            var cityTask = Task.Run(() => gen.Generate());

            Materials = new MaterialLibrary();
            int texSize = Settings.textureQuality >= 2 ? 512 : 1024;
            var texStatus = new LocText("Mixing the paint: plaster, roof tiles, cobblestones…", "Se amestecă vopseaua: tencuială, țigle, pavele…");
            yield return Materials.Load(texSize, CitySeed, p => SetStatus(p * 0.3f, texStatus));

            var cityStatus = new LocText("Drawing the streets of Brașov…", "Se desenează străzile Brașovului…");
            while (!cityTask.IsCompleted)
            {
                SetStatus(0.3f + genProgress * 0.15f, cityStatus);
                yield return null;
            }
            if (cityTask.IsFaulted) throw cityTask.Exception.GetBaseException();
            City = cityTask.Result;
            var city = City;
            var graphTask = Task.Run(() => (RoadGraph.Build(city, true), RoadGraph.Build(city, false)));

            MenuTime = ComputeMenuTime();
            MenuWeather = WeatherModel.At(CitySeed, MenuTime);
            World = new GameObject("World").AddComponent<CityWorld>();
            DontDestroyOnLoad(World.gameObject);
            yield return World.Build(City, Materials, Settings, null, MenuTime, (p, what) => SetStatus(0.45f + p * 0.53f, what));

            while (!graphTask.IsCompleted) yield return null;
            if (graphTask.IsFaulted) throw graphTask.Exception.GetBaseException();
            (CarGraph, WalkGraph) = graphTask.Result;

            Rig.GroundAt = p => World.GroundHeight(p.x, p.z);
            SetStatus(1f, new LocText("Ready", "Gata"));
            Debug.Log("[Brasov] Render: " + RenderReport);
            EnterMenu();
            if (QualitySettings.activeColorSpace != ColorSpace.Linear)
                Ui.Toast(new LocText("Colours are off: the project is in Gamma colour space. Run Brasov ▸ Setup Project in the editor.",
                                     "Culorile nu sunt corecte: proiectul e în spațiul de culoare Gamma. Rulează Brasov ▸ Setup Project în editor."));
            if (World.Terrain.UsingFallbackGround)
                Ui.Toast(new LocText("The terrain could not be drawn on this computer; simple ground is used instead.",
                                     "Terenul nu a putut fi desenat pe acest calculator; se folosește un sol simplu."));
        }

        /// <summary>One line about how the game renders on this machine (log, F3 overlay).</summary>
        public string RenderReport
        {
            get
            {
                string pipeline = Materials == null ? "?" : Materials.pipeline.ToString();
                string shaders = Materials == null ? "?" : Materials.CustomShaders ? "Brasov/Lit" : "fallback Lit";
                string post = Rig != null && Rig.Post.Available ? "post on" : "post off";
                string ground = World != null ? World.Terrain.Status : "?";
                string quality = Settings != null ? Settings.preset.ToString() : "?";
                return $"{pipeline} · {QualitySettings.activeColorSpace} · {SystemInfo.graphicsDeviceType} · {shaders} · {post} · ground {ground} · {quality}";
            }
        }

        /// <summary>Today's date (real calendar) shortly before sunset, when Brașov looks its best.</summary>
        static GameTime ComputeMenuTime()
        {
            var now = DateTime.Now;
            var t = GameTime.FromDate(now.Year, now.Month, now.Day, 12f);
            Astronomy.SunriseSunset(t.DayOfYear, out _, out float set);
            return GameTime.FromDate(now.Year, now.Month, now.Day, Mathf.Clamp(set - 0.75f, 15.5f, 20.5f));
        }

        void BuildMenuShots()
        {
            _menuShots.Clear();
            foreach (var id in new[] { "council_square", "black_church", "tampa_sign", "schei_gate", "white_tower", "civic_center", "player_home" })
            {
                var lm = BrasovMap.Landmark(id);
                if (lm == null) continue;
                _menuShots.Add(new Vector3(lm.position.x, World.GroundHeight(lm.position.x, lm.position.y), lm.position.y));
            }
            if (_menuShots.Count == 0) _menuShots.Add(Vector3.zero);
        }

        void EnterMenu()
        {
            State = RootState.Menu;
            _menuClock = 0f;
            BuildMenuShots();
            Rig.SetMenuShots(_menuShots);
            World.UpdateSeasonal(MenuTime);
            Ui.Clear();
            Ui.Push(new MainMenuScreen());
            Audio.MenuMusic(true);
        }

        /// <summary>Back to the menu flyover after a menu page used the camera (the character creator).</summary>
        public void ResumeMenuCamera()
        {
            if (State == RootState.Menu && _menuShots.Count > 0) Rig.SetMenuShots(_menuShots);
        }

        void Fail(Exception e)
        {
            Debug.LogException(e);
            State = RootState.Failed;
            Error = e.GetType().Name + ": " + e.Message;
            Ui.Clear();
            Ui.Push(new ErrorScreen(Error));
        }

        /// <summary>
        /// Runs a coroutine (and the coroutines it yields) with exception handling, which plain Unity coroutines lack.
        /// </summary>
        public static IEnumerator Guard(IEnumerator root, Action<Exception> onError)
        {
            var stack = new Stack<IEnumerator>();
            stack.Push(root);
            while (stack.Count > 0)
            {
                var top = stack.Peek();
                object current;
                try
                {
                    if (!top.MoveNext()) { stack.Pop(); continue; }
                    current = top.Current;
                }
                catch (Exception e)
                {
                    onError?.Invoke(e);
                    yield break;
                }
                if (current is IEnumerator nested) { stack.Push(nested); continue; }
                yield return current;
            }
        }

        // ------------------------------------------------------------------ sessions

        /// <summary>Leaves the menu and starts a story, sandbox or online session behind the loading screen.</summary>
        public void StartSession(GameSession session)
        {
            if (State != RootState.Menu || session == null) return;
            StartCoroutine(Guard(RunSessionStart(session), e => SessionFailed(session, e)));
        }

        IEnumerator RunSessionStart(GameSession session)
        {
            State = RootState.Loading;
            Progress = 0f;
            Audio.MenuMusic(false);
            Ui.Clear();
            var loading = new LoadingScreen(false);
            Ui.Push(loading);
            yield return null;
            yield return session.Load((p, what) => SetStatus(p, what));
            if (session.LoadError != null)
            {
                // A refused online connection or a broken save: back to the menu with the reason.
                session.End();
                World.ClearConstruction();
                EnterMenu();
                Ui.Push(new MessageScreen(new LocText("Could not start", "Nu s-a putut porni"), session.LoadError.Value));
                yield break;
            }
            Session = session;
            State = RootState.Playing;
            Ui.Clear();
            session.Begin();
        }

        void SessionFailed(GameSession session, Exception e)
        {
            Debug.LogException(e);
            try { session.End(); } catch (Exception inner) { Debug.LogException(inner); }
            Session = null;
            World.ClearConstruction();
            EnterMenu();
            Ui.Push(new MessageScreen(new LocText("Something went wrong", "Ceva n-a mers bine"), new LocText(e.Message, e.Message)));
        }

        /// <summary>Ends the session (saving first when <paramref name="save"/>) and returns to the main menu.</summary>
        public void EndSession(bool save)
        {
            var s = Session;
            if (s == null) return;
            if (save && s.CanSave) s.SaveNow(false);
            Session = null;
            try { s.End(); } catch (Exception e) { Debug.LogException(e); }
            World.ClearConstruction();
            Time.timeScale = 1f;
            EnterMenu();
        }

        public void Quit()
        {
            if (_quitting) return;
            _quitting = true;
            if (Session != null && Session.CanSave) Session.SaveNow(false);
            Session?.End();
            HostedServer.Stop();
            Settings.Save();
#if UNITY_EDITOR
            UnityEditor.EditorApplication.isPlaying = false;
#else
            Application.Quit();
#endif
        }

        void OnApplicationQuit()
        {
            if (_quitting) return;
            _quitting = true;
            try
            {
                if (Session != null && Session.CanSave) Session.SaveNow(false);
                Session?.End();
                HostedServer.Stop();
                Settings?.Save();
            }
            catch (Exception e) { Debug.LogException(e); }
        }

        void OnApplicationPause(bool paused)
        {
            // Mobile / suspended laptops: keep the progress.
            if (paused && Session != null && Session.CanSave) Session.SaveNow(true);
        }

        // ------------------------------------------------------------------ settings

        /// <summary>Applies changed settings everywhere (called through <see cref="GameSettings.Changed"/>).</summary>
        void OnSettingsChanged(GameSettings s)
        {
            Settings = s;
            Rig?.ApplySettings(s);
            Audio?.ApplySettings(s);
            World?.ApplySettings(s);
            Session?.ApplySettings(s);
        }

        /// <summary>Replaces the settings with an edited copy, saves and applies them.</summary>
        public void UseSettings(GameSettings s)
        {
            Settings = s;
            s.Save();
            s.Apply();
        }

        // ------------------------------------------------------------------ frame

        void Update()
        {
            float dt = Time.unscaledDeltaTime;
            Input.CursorWanted = Ui.WantsCursor || State != RootState.Playing;
            Input.Update(Settings, dt);

            if (Input.ScreenshotPressed)
            {
                string path = CameraRig.Screenshot();
                Ui.Toast(new LocText("Screenshot saved: " + System.IO.Path.GetFileName(path), "Captură salvată: " + System.IO.Path.GetFileName(path)));
                Audio.Shutter();
            }

            if ((Input.PausePressed || Input.CancelPressed) && !Input.TextFocus)
            {
                if (Ui.Top != null) Ui.Top.OnBack();
                else if (State == RootState.Playing && Session != null) Session.OpenPause();
            }

            Ui.Update(dt);

            switch (State)
            {
                case RootState.Menu:
                case RootState.Booting:
                case RootState.Failed:
                    TickMenuWorld(dt);
                    break;
                case RootState.Loading:
                    TickMenuWorld(dt);
                    break;
                case RootState.Playing:
                    Session?.Tick(dt);
                    break;
            }
        }

        void LateUpdate()
        {
            if (State == RootState.Playing) Session?.LateTick(Time.unscaledDeltaTime);
        }

        void FixedUpdate()
        {
            if (State == RootState.Playing) Session?.FixedTick(Time.fixedDeltaTime);
        }

        /// <summary>The world behind the menu: the clock runs slowly so the light changes while the player browses.</summary>
        void TickMenuWorld(float dt)
        {
            if (World == null || !World.Ready) return;
            _menuClock += dt;
            var time = MenuTime.AddMinutes(_menuClock * 0.25f);
            var weather = MenuWeather;
            var cam = Rig.Cam;
            World.Atmosphere.Tick(time, weather, cam.transform.position, dt);
            World.Tick(cam.transform.position, cam, dt);
            Audio.SetAmbience(weather.rain, weather.wind, 0.6f, World.Atmosphere.Daylight, 0f, dt);
        }

        void OnGUI()
        {
            Brasov.Game.Ui.Begin(Input);
            if (State == RootState.Playing && Session != null && Ui.ShowHud) Session.DrawHud();
            if (State == RootState.Menu && Rig.MenuFade > 0.001f && Ui.Count > 0)
                Brasov.Game.Ui.Rect(new Rect(0, 0, Brasov.Game.Ui.W, Brasov.Game.Ui.H), new Color(0f, 0f, 0f, Rig.MenuFade * 0.85f));
            Ui.Draw();
            if (State == RootState.Playing && Session != null) Session.DrawOverlay();
        }
    }
}
