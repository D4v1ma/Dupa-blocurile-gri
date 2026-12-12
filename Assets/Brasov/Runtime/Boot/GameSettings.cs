using System;
using System.Collections.Generic;
using System.IO;
using Brasov.Sim;
using UnityEngine;

namespace Brasov.Game
{
    public enum QualityPreset { Low = 0, Medium = 1, High = 2, Ultra = 3, Custom = 4 }
    public enum AntiAliasing { Off = 0, FXAA = 1, SMAA = 2, TAA = 3 }

    /// <summary>
    /// Everything the player can change in Settings, saved as JSON next to the save games.
    /// <see cref="Apply"/> pushes the values into Unity; systems that care (post effects, world streaming, audio)
    /// listen to <see cref="Changed"/>.
    /// </summary>
    public sealed class GameSettings
    {
        public const int Version = 1;

        // General
        public Language language = Language.Romanian;
        /// <summary>Optional 18+ content: gangs, drugs, crime. Off until the player confirms their age.</summary>
        public bool darkContent;
        public bool clock24h = true;
        public bool subtitles = true;
        public bool tutorialHints = true;
        public bool autosave = true;

        // Graphics
        public QualityPreset preset = QualityPreset.High;
        public int width, height;
        public FullScreenMode fullScreenMode = FullScreenMode.FullScreenWindow;
        public bool vSync = true;
        public int fpsLimit;
        public int shadows = 3;            // 0 off .. 4 ultra
        public float viewDistance = 2200f; // metres
        public float detail = 1f;          // props, trees and grass density 0.25..1
        public int textureQuality;         // 0 full, 1 half, 2 quarter
        public AntiAliasing antiAliasing = AntiAliasing.SMAA;
        public bool ambientOcclusion = true;
        public bool reflections = true;
        public bool bloom = true;
        public bool motionBlur = true;
        public bool autoExposure = true;
        public bool filmGrain;
        public float brightness;           // -1..1 exposure offset
        public float fieldOfView = 70f;
        public bool cameraShake = true;

        // Controls
        public float mouseSensitivity = 1f;
        public float gamepadSensitivity = 1f;
        public bool invertY;
        public bool vibration = true;

        // Audio (0..1)
        public float masterVolume = 0.9f;
        public float musicVolume = 0.6f;
        public float effectsVolume = 0.9f;
        public float ambientVolume = 0.8f;
        public float voiceVolume = 1f;

        // Online
        public string playerName = "";
        public string onlineToken = "";
        public string lastServer = "127.0.0.1";
        public int lastPort = Brasov.Net.Protocol.DefaultPort;
        public List<string> favoriteServers = new List<string>();
        public Appearance appearance = new Appearance();
        public bool voiceChat = true;
        public bool pushToTalk = true;
        public string microphone = "";
        public float micGain = 1f;

        /// <summary>Raised after <see cref="Apply"/>.</summary>
        public static event Action<GameSettings> Changed;

        public static string Folder
        {
            get
            {
                string dir = Path.Combine(Application.persistentDataPath, "DupaBlocurileGri");
                try { Directory.CreateDirectory(dir); } catch (Exception) { }
                return dir;
            }
        }

        static string FilePath => Path.Combine(Folder, "settings.json");

        /// <summary>Defaults for a first start: language from the system, resolution of the screen, preset from the GPU.</summary>
        public static GameSettings CreateDefault()
        {
            var s = new GameSettings
            {
                language = Application.systemLanguage == SystemLanguage.Romanian ? Language.Romanian : Language.English,
                width = Screen.currentResolution.width,
                height = Screen.currentResolution.height,
            };
            s.ApplyPreset(DetectPreset());
            s.onlineToken = Brasov.Net.GameClient.NewToken();
            return s;
        }

        /// <summary>A rough guess from video memory and shader level.</summary>
        public static QualityPreset DetectPreset()
        {
            int vram = SystemInfo.graphicsMemorySize;
            if (SystemInfo.graphicsShaderLevel < 45 || vram < 1500) return QualityPreset.Low;
            if (vram < 3500) return QualityPreset.Medium;
            if (vram < 7500) return QualityPreset.High;
            return QualityPreset.Ultra;
        }

        public void ApplyPreset(QualityPreset p)
        {
            preset = p;
            switch (p)
            {
                case QualityPreset.Low:
                    shadows = 1; viewDistance = 1100f; detail = 0.4f; textureQuality = 1; antiAliasing = AntiAliasing.FXAA;
                    ambientOcclusion = false; reflections = false; bloom = true; motionBlur = false; autoExposure = false;
                    break;
                case QualityPreset.Medium:
                    shadows = 2; viewDistance = 1600f; detail = 0.65f; textureQuality = 0; antiAliasing = AntiAliasing.FXAA;
                    ambientOcclusion = true; reflections = false; bloom = true; motionBlur = false; autoExposure = true;
                    break;
                case QualityPreset.High:
                    shadows = 3; viewDistance = 2200f; detail = 0.85f; textureQuality = 0; antiAliasing = AntiAliasing.SMAA;
                    ambientOcclusion = true; reflections = true; bloom = true; motionBlur = true; autoExposure = true;
                    break;
                case QualityPreset.Ultra:
                    shadows = 4; viewDistance = 3200f; detail = 1f; textureQuality = 0; antiAliasing = AntiAliasing.TAA;
                    ambientOcclusion = true; reflections = true; bloom = true; motionBlur = true; autoExposure = true;
                    break;
            }
        }

        // ------------------------------------------------------------------------------------------------
        // Persistence
        // ------------------------------------------------------------------------------------------------

        public static GameSettings Load()
        {
            try
            {
                if (File.Exists(FilePath))
                {
                    var s = FromJson(MiniJson.Parse(File.ReadAllText(FilePath)) as Dictionary<string, object>);
                    if (s != null) return s;
                }
            }
            catch (Exception e)
            {
                Debug.LogWarning("Settings could not be read, using defaults: " + e.Message);
                try { File.Copy(FilePath, FilePath + ".broken", true); } catch (Exception) { }
            }
            var d = CreateDefault();
            d.Save();
            return d;
        }

        public void Save()
        {
            try
            {
                string tmp = FilePath + ".tmp";
                File.WriteAllText(tmp, MiniJson.Serialize(ToJson(), true));
                if (File.Exists(FilePath)) File.Delete(FilePath);
                File.Move(tmp, FilePath);
            }
            catch (Exception e)
            {
                Debug.LogWarning("Settings could not be saved: " + e.Message);
            }
        }

        public GameSettings Clone() => FromJson(ToJson());

        public Dictionary<string, object> ToJson()
        {
            var fav = new List<object>();
            foreach (var f in favoriteServers) fav.Add(f);
            return new Dictionary<string, object>
            {
                { "version", Version }, { "language", (int)language }, { "dark", darkContent }, { "clock24", clock24h }, { "subtitles", subtitles }, { "hints", tutorialHints }, { "autosave", autosave },
                { "preset", (int)preset }, { "width", width }, { "height", height }, { "fullscreen", (int)fullScreenMode }, { "vsync", vSync }, { "fps", fpsLimit },
                { "shadows", shadows }, { "view", viewDistance }, { "detail", detail }, { "textures", textureQuality }, { "aa", (int)antiAliasing },
                { "ao", ambientOcclusion }, { "ssr", reflections }, { "bloom", bloom }, { "motionBlur", motionBlur }, { "exposure", autoExposure }, { "grain", filmGrain },
                { "brightness", brightness }, { "fov", fieldOfView }, { "shake", cameraShake },
                { "mouse", mouseSensitivity }, { "pad", gamepadSensitivity }, { "invertY", invertY }, { "vibration", vibration },
                { "vMaster", masterVolume }, { "vMusic", musicVolume }, { "vFx", effectsVolume }, { "vAmbient", ambientVolume }, { "vVoice", voiceVolume },
                { "name", playerName }, { "token", onlineToken }, { "server", lastServer }, { "port", lastPort }, { "favorites", fav }, { "look", appearance.ToJson() },
                { "voice", voiceChat }, { "ptt", pushToTalk }, { "mic", microphone }, { "micGain", micGain },
            };
        }

        public static GameSettings FromJson(Dictionary<string, object> d)
        {
            if (d == null) return null;
            var j = new JsonObj(d);
            var s = new GameSettings();
            s.language = (Language)j.Int("language", (int)s.language);
            s.darkContent = j.Bool("dark", false);
            s.clock24h = j.Bool("clock24", true);
            s.subtitles = j.Bool("subtitles", true);
            s.tutorialHints = j.Bool("hints", true);
            s.autosave = j.Bool("autosave", true);
            s.preset = (QualityPreset)Mathx.Clamp(j.Int("preset", 2), 0, 4);
            s.width = j.Int("width", Screen.currentResolution.width);
            s.height = j.Int("height", Screen.currentResolution.height);
            s.fullScreenMode = (FullScreenMode)Mathx.Clamp(j.Int("fullscreen", 1), 0, 3);
            s.vSync = j.Bool("vsync", true);
            s.fpsLimit = j.Int("fps", 0);
            s.shadows = Mathx.Clamp(j.Int("shadows", 3), 0, 4);
            s.viewDistance = Mathx.Clamp(j.Float("view", 2200f), 600f, 4500f);
            s.detail = Mathx.Clamp(j.Float("detail", 1f), 0.25f, 1f);
            s.textureQuality = Mathx.Clamp(j.Int("textures", 0), 0, 2);
            s.antiAliasing = (AntiAliasing)Mathx.Clamp(j.Int("aa", 2), 0, 3);
            s.ambientOcclusion = j.Bool("ao", true);
            s.reflections = j.Bool("ssr", true);
            s.bloom = j.Bool("bloom", true);
            s.motionBlur = j.Bool("motionBlur", true);
            s.autoExposure = j.Bool("exposure", true);
            s.filmGrain = j.Bool("grain", false);
            s.brightness = Mathx.Clamp(j.Float("brightness", 0f), -1f, 1f);
            s.fieldOfView = Mathx.Clamp(j.Float("fov", 70f), 50f, 100f);
            s.cameraShake = j.Bool("shake", true);
            s.mouseSensitivity = Mathx.Clamp(j.Float("mouse", 1f), 0.1f, 5f);
            s.gamepadSensitivity = Mathx.Clamp(j.Float("pad", 1f), 0.1f, 5f);
            s.invertY = j.Bool("invertY", false);
            s.vibration = j.Bool("vibration", true);
            s.masterVolume = Mathx.Clamp01(j.Float("vMaster", 0.9f));
            s.musicVolume = Mathx.Clamp01(j.Float("vMusic", 0.6f));
            s.effectsVolume = Mathx.Clamp01(j.Float("vFx", 0.9f));
            s.ambientVolume = Mathx.Clamp01(j.Float("vAmbient", 0.8f));
            s.voiceVolume = Mathx.Clamp01(j.Float("vVoice", 1f));
            s.playerName = j.Str("name", "");
            s.onlineToken = j.Str("token", "");
            if (string.IsNullOrEmpty(s.onlineToken) || s.onlineToken.Length < 16) s.onlineToken = Brasov.Net.GameClient.NewToken();
            s.lastServer = j.Str("server", "127.0.0.1");
            s.lastPort = Mathx.Clamp(j.Int("port", Brasov.Net.Protocol.DefaultPort), 1, 65535);
            foreach (var f in j.StrList("favorites")) if (f.Length > 0 && s.favoriteServers.Count < 20) s.favoriteServers.Add(f);
            if (d.TryGetValue("look", out var look)) s.appearance = Appearance.FromJson(look) ?? new Appearance();
            s.voiceChat = j.Bool("voice", true);
            s.pushToTalk = j.Bool("ptt", true);
            s.microphone = j.Str("mic", "");
            s.micGain = Mathx.Clamp(j.Float("micGain", 1f), 0.1f, 4f);
            return s;
        }

        // ------------------------------------------------------------------------------------------------
        // Applying
        // ------------------------------------------------------------------------------------------------

        /// <summary>Pushes the settings into Unity. Cheap to call; the screen mode only changes when it differs.</summary>
        public void Apply()
        {
            Loc.SetLanguage(language);

            if (width > 0 && height > 0 && (Screen.width != width || Screen.height != height || Screen.fullScreenMode != fullScreenMode) && !Application.isEditor)
                Screen.SetResolution(width, height, fullScreenMode);

            QualitySettings.vSyncCount = vSync ? 1 : 0;
            Application.targetFrameRate = vSync ? -1 : (fpsLimit > 0 ? fpsLimit : -1);
#if UNITY_2022_2_OR_NEWER
            QualitySettings.globalTextureMipmapLimit = textureQuality;
#else
            QualitySettings.masterTextureLimit = textureQuality;
#endif
            QualitySettings.anisotropicFiltering = preset >= QualityPreset.High ? AnisotropicFiltering.ForceEnable : AnisotropicFiltering.Enable;
            QualitySettings.antiAliasing = 0; // deferred rendering: anti-aliasing is a post effect
            QualitySettings.softParticles = preset >= QualityPreset.Medium;
            QualitySettings.realtimeReflectionProbes = preset >= QualityPreset.Medium;
            QualitySettings.lodBias = 0.6f + detail;
            QualitySettings.pixelLightCount = 4 + shadows * 2;

            switch (shadows)
            {
                case 0:
                    QualitySettings.shadows = ShadowQuality.Disable;
                    break;
                case 1:
                    QualitySettings.shadows = ShadowQuality.HardOnly;
                    QualitySettings.shadowResolution = ShadowResolution.Medium;
                    QualitySettings.shadowDistance = 90f;
                    QualitySettings.shadowCascades = 2;
                    break;
                case 2:
                    QualitySettings.shadows = ShadowQuality.All;
                    QualitySettings.shadowResolution = ShadowResolution.High;
                    QualitySettings.shadowDistance = 160f;
                    QualitySettings.shadowCascades = 2;
                    break;
                case 3:
                    QualitySettings.shadows = ShadowQuality.All;
                    QualitySettings.shadowResolution = ShadowResolution.High;
                    QualitySettings.shadowDistance = 260f;
                    QualitySettings.shadowCascades = 4;
                    break;
                default:
                    QualitySettings.shadows = ShadowQuality.All;
                    QualitySettings.shadowResolution = ShadowResolution.VeryHigh;
                    QualitySettings.shadowDistance = 420f;
                    QualitySettings.shadowCascades = 4;
                    break;
            }
            QualitySettings.shadowProjection = ShadowProjection.StableFit;
            QualitySettings.shadowCascade4Split = new Vector3(0.05f, 0.16f, 0.42f);
            QualitySettings.shadowCascade2Split = 0.22f;

            AudioListener.volume = masterVolume;
            Changed?.Invoke(this);
        }
    }
}
