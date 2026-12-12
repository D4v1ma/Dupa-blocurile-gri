using System.Collections.Generic;
using System.IO;
using Brasov.Game;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.SceneManagement;

namespace Brasov.EditorTools
{
    /// <summary>
    /// Brings a fresh checkout to a playable state, so the repository needs no binary settings files:
    /// linear colour, the startup scene in the build list, gamepad axes for the old Input Manager, and the
    /// asset that keeps post-processing and fallback shaders in player builds.
    /// Runs once per editor session after scripts compile; every step only writes when something is missing.
    /// Also available as Brasov ▸ Setup Project.
    /// </summary>
    [InitializeOnLoad]
    public static class ProjectSetup
    {
        public const string ScenePath = "Assets/Brasov/Scenes/Brasov.unity";
        public const string RenderAssetsPath = "Assets/Brasov/Resources/" + RenderAssets.ResourcePath + ".asset";
        const string KeepAliveFolder = "Assets/Brasov/Resources/KeepAlive";
        const string PostResourcesPath = "Packages/com.unity.postprocessing/PostProcessing/PostProcessResources.asset";
        const string SessionKey = "Brasov.ProjectSetup.Done";

        static ProjectSetup()
        {
            if (Application.isBatchMode) return; // builds call Run themselves
            EditorApplication.delayCall += () =>
            {
                if (SessionState.GetBool(SessionKey, false) || EditorApplication.isPlayingOrWillChangePlaymode) return;
                SessionState.SetBool(SessionKey, true);
                Run(false);
            };
        }

        [MenuItem("Brasov/Setup Project", priority = 0)]
        static void RunFromMenu()
        {
            var report = Run(true);
            EditorUtility.DisplayDialog("Brasov", report.Count == 0 ? "Everything was already set up." : "Done:\n• " + string.Join("\n• ", report), "OK");
        }

        /// <summary>Applies every step; returns what was changed.</summary>
        public static List<string> Run(bool fromMenu)
        {
            var done = new List<string>();
            try
            {
                Player(done);
                InputHandling(done, fromMenu);
                InputAxes(done);
                RenderAssetsAsset(done);
                AlwaysIncludedShaders(done);
                Scene(done, fromMenu);
                if (done.Count > 0)
                {
                    AssetDatabase.SaveAssets();
                    Debug.Log("[Brasov] Project setup: " + string.Join("; ", done));
                }
            }
            catch (System.Exception e)
            {
                Debug.LogError("[Brasov] Project setup failed: " + e);
            }
            return done;
        }

        // ------------------------------------------------------------------ player settings

        static void Player(List<string> done)
        {
            if (PlayerSettings.colorSpace != ColorSpace.Linear)
            {
                PlayerSettings.colorSpace = ColorSpace.Linear;
                done.Add("linear colour space");
            }
            if (!PlayerSettings.runInBackground)
            {
                // Online play and a hosted server must keep running while the window is in the background.
                PlayerSettings.runInBackground = true;
                done.Add("run in background");
            }
            if (PlayerSettings.productName != "Dupa Blocurile Gri" && (PlayerSettings.productName == "" || PlayerSettings.productName == "Dupa-blocurile-gri" || PlayerSettings.productName == "New Unity Project" || PlayerSettings.productName == "My project"))
            {
                PlayerSettings.productName = "Dupa Blocurile Gri";
                done.Add("product name");
            }
            if (PlayerSettings.companyName == "DefaultCompany")
            {
                PlayerSettings.companyName = "Brasov Indie";
                done.Add("company name");
            }
            if (PlayerSettings.fullScreenMode != FullScreenMode.FullScreenWindow)
            {
                PlayerSettings.fullScreenMode = FullScreenMode.FullScreenWindow;
                PlayerSettings.defaultIsNativeResolution = true;
                done.Add("borderless fullscreen by default");
            }
        }

        // ------------------------------------------------------------------ input handling

        /// <summary>
        /// Unity 6.7 deprecates the old Input Manager and ships the Input System as a core package. The game reads
        /// input through either, so switch to the Input System when it is there. The editor must restart to apply it:
        /// ask once per project (always switch in batch builds, where the player scripts are compiled afresh).
        /// </summary>
        static void InputHandling(List<string> done, bool fromMenu)
        {
#if UNITY_6000_7_OR_NEWER
            if (System.Type.GetType("UnityEngine.InputSystem.InputSystem, Unity.InputSystem") == null) return; // no package: keep the old manager
            var assets = AssetDatabase.LoadAllAssetsAtPath("ProjectSettings/ProjectSettings.asset");
            if (assets == null || assets.Length == 0 || assets[0] == null) return;
            var so = new SerializedObject(assets[0]);
            var handler = so.FindProperty("activeInputHandler"); // 0 Input Manager (old), 1 Input System, 2 both
            if (handler == null || handler.intValue == 1) return;
            bool batch = Application.isBatchMode;
            string askedKey = "Brasov.InputHandlingAsked." + Application.dataPath;
            if (!batch)
            {
                if (!fromMenu && EditorPrefs.GetBool(askedKey, false)) return;
                EditorPrefs.SetBool(askedKey, true);
                if (!EditorUtility.DisplayDialog("Brasov",
                        "Unity 6.7 deprecates the old Input Manager. Switch this project to the Input System package?\n\nThe game supports both; Unity restarts to apply the change.",
                        "Switch and restart", "Not now"))
                    return;
            }
            handler.intValue = 1;
            so.ApplyModifiedPropertiesWithoutUndo();
            AssetDatabase.SaveAssets();
            done.Add("input handling set to the Input System package");
            if (!batch) EditorApplication.delayCall += () => EditorApplication.OpenProject(Directory.GetCurrentDirectory());
#endif
        }

        // ------------------------------------------------------------------ old Input Manager axes

        /// <summary>
        /// The right stick and triggers for players on the old Input Manager (Xbox layout on Windows).
        /// The Input System package path does not need them.
        /// </summary>
        static void InputAxes(List<string> done)
        {
            var assets = AssetDatabase.LoadAllAssetsAtPath("ProjectSettings/InputManager.asset");
            if (assets == null || assets.Length == 0 || assets[0] == null) return;
            var so = new SerializedObject(assets[0]);
            var axes = so.FindProperty("m_Axes");
            if (axes == null || !axes.isArray) return;
            bool changed = false;
            changed |= AddJoystickAxis(axes, "Look X", 3, false);   // 4th axis: right stick horizontal
            changed |= AddJoystickAxis(axes, "Look Y", 4, true);    // 5th axis: right stick vertical, up positive
            changed |= AddJoystickAxis(axes, "Triggers", 2, true);  // 3rd axis: right trigger positive, left negative
            if (changed)
            {
                so.ApplyModifiedPropertiesWithoutUndo();
                done.Add("gamepad axes (Look X, Look Y, Triggers)");
            }
        }

        static bool AddJoystickAxis(SerializedProperty axes, string name, int axis, bool invert)
        {
            for (int i = 0; i < axes.arraySize; i++)
            {
                var n = axes.GetArrayElementAtIndex(i).FindPropertyRelative("m_Name");
                if (n != null && n.stringValue == name) return false;
            }
            axes.arraySize++;
            var a = axes.GetArrayElementAtIndex(axes.arraySize - 1);
            SetString(a, "m_Name", name);
            SetString(a, "descriptiveName", name);
            SetString(a, "descriptiveNegativeName", "");
            SetString(a, "negativeButton", "");
            SetString(a, "positiveButton", "");
            SetString(a, "altNegativeButton", "");
            SetString(a, "altPositiveButton", "");
            SetFloat(a, "gravity", 0f);
            SetFloat(a, "dead", 0.19f);
            SetFloat(a, "sensitivity", 1f);
            SetBool(a, "snap", false);
            SetBool(a, "invert", invert);
            SetInt(a, "type", 2);   // joystick axis
            SetInt(a, "axis", axis);
            SetInt(a, "joyNum", 0); // any controller
            return true;
        }

        static void SetString(SerializedProperty p, string name, string v) { var c = p.FindPropertyRelative(name); if (c != null) c.stringValue = v; }
        static void SetFloat(SerializedProperty p, string name, float v) { var c = p.FindPropertyRelative(name); if (c != null) c.floatValue = v; }
        static void SetBool(SerializedProperty p, string name, bool v) { var c = p.FindPropertyRelative(name); if (c != null) c.boolValue = v; }
        static void SetInt(SerializedProperty p, string name, int v) { var c = p.FindPropertyRelative(name); if (c != null) c.intValue = v; }

        // ------------------------------------------------------------------ assets for builds

        /// <summary>
        /// Resources/BrasovRenderAssets: the post-processing resources (a build cannot find them by name) and
        /// materials that keep the fallback shader variants (Standard, terrain, sky, particles) from being stripped.
        /// </summary>
        static void RenderAssetsAsset(List<string> done)
        {
            var ra = AssetDatabase.LoadAssetAtPath<RenderAssets>(RenderAssetsPath);
            if (ra == null)
            {
                EnsureFolder(Path.GetDirectoryName(RenderAssetsPath).Replace('\\', '/'));
                ra = ScriptableObject.CreateInstance<RenderAssets>();
                AssetDatabase.CreateAsset(ra, RenderAssetsPath);
                done.Add("render assets");
            }

            var so = new SerializedObject(ra);
            bool changed = false;
            var post = so.FindProperty("postProcessResources"); // only exists with the post-processing package
            if (post != null && post.objectReferenceValue == null)
            {
                var res = AssetDatabase.LoadMainAssetAtPath(PostResourcesPath);
                if (res != null)
                {
                    post.objectReferenceValue = res;
                    changed = true;
                    done.Add("post-processing resources");
                }
            }

            var keep = so.FindProperty("keepAlive");
            if (keep != null)
            {
                // Rebuilt whenever a newer version of the game wants more of them.
                var mats = KeepAliveMaterials();
                bool same = keep.arraySize == mats.Count;
                for (int i = 0; same && i < mats.Count; i++) same = keep.GetArrayElementAtIndex(i).objectReferenceValue == mats[i];
                if (!same)
                {
                    keep.arraySize = mats.Count;
                    for (int i = 0; i < mats.Count; i++) keep.GetArrayElementAtIndex(i).objectReferenceValue = mats[i];
                    changed = true;
                    done.Add(mats.Count + " shader keep-alive materials");
                }
            }
            if (changed)
            {
                so.ApplyModifiedPropertiesWithoutUndo();
                EditorUtility.SetDirty(ra);
            }
        }

        static List<Material> KeepAliveMaterials()
        {
            EnsureFolder(KeepAliveFolder);
            var list = new List<Material>();
            // The keyword sets MaterialLibrary uses when the Brasov shaders cannot run (and for the terrain and sky).
            Add(list, "Standard_Opaque", "Standard", "_NORMALMAP", "_METALLICGLOSSMAP", "_EMISSION");
            Add(list, "Standard_Plain", "Standard");
            Add(list, "Standard_Cutout", "Standard", "_NORMALMAP", "_METALLICGLOSSMAP", "_ALPHATEST_ON");
            Add(list, "Standard_Fade", "Standard", "_NORMALMAP", "_METALLICGLOSSMAP", "_ALPHABLEND_ON");
            Add(list, "Standard_Glass", "Standard", "_ALPHAPREMULTIPLY_ON");
            Add(list, "Terrain_Standard", "Nature/Terrain/Standard", "_NORMALMAP");
            Add(list, "Terrain_Plain", "Nature/Terrain/Standard");
            Add(list, "Terrain_Diffuse", "Nature/Terrain/Diffuse");
            Add(list, "Sky_Procedural", "Skybox/Procedural");
            Add(list, "Particles_Alpha", "Legacy Shaders/Particles/Alpha Blended");
            return list;
        }

        static void Add(List<Material> list, string name, string shaderName, params string[] keywords)
        {
            string path = KeepAliveFolder + "/" + name + ".mat";
            var m = AssetDatabase.LoadAssetAtPath<Material>(path);
            if (m == null)
            {
                var shader = Shader.Find(shaderName);
                if (shader == null) return;
                m = new Material(shader) { name = name };
                foreach (var k in keywords) m.EnableKeyword(k);
                if (System.Array.IndexOf(keywords, "_ALPHABLEND_ON") >= 0 || System.Array.IndexOf(keywords, "_ALPHAPREMULTIPLY_ON") >= 0)
                {
                    m.SetOverrideTag("RenderType", "Transparent");
                    m.renderQueue = (int)RenderQueue.Transparent;
                }
                AssetDatabase.CreateAsset(m, path);
            }
            list.Add(m);
        }

        /// <summary>The terrain and its grass are created at runtime, so their hidden helper shaders are referenced by nothing in a build.</summary>
        static void AlwaysIncludedShaders(List<string> done)
        {
            var assets = AssetDatabase.LoadAllAssetsAtPath("ProjectSettings/GraphicsSettings.asset");
            if (assets == null || assets.Length == 0 || assets[0] == null) return;
            var so = new SerializedObject(assets[0]);
            var list = so.FindProperty("m_AlwaysIncludedShaders");
            if (list == null || !list.isArray) return;
            var wanted = new[]
            {
                "Hidden/TerrainEngine/Splatmap/Standard-AddPass",
                "Hidden/TerrainEngine/Splatmap/Standard-Base",
                "Hidden/TerrainEngine/Splatmap/Standard-BaseGen",
                "Hidden/TerrainEngine/Details/BillboardWavingDoublePass",
                "Hidden/TerrainEngine/Details/WavingDoublePass",
                "Hidden/TerrainEngine/Details/Vertexlit",
            };
            bool changed = false;
            foreach (var name in wanted)
            {
                var shader = Shader.Find(name);
                if (shader == null) continue;
                bool present = false;
                for (int i = 0; i < list.arraySize; i++)
                    if (list.GetArrayElementAtIndex(i).objectReferenceValue == shader) { present = true; break; }
                if (present) continue;
                list.arraySize++;
                list.GetArrayElementAtIndex(list.arraySize - 1).objectReferenceValue = shader;
                changed = true;
            }
            if (changed)
            {
                so.ApplyModifiedPropertiesWithoutUndo();
                done.Add("terrain and grass shaders always included");
            }
        }

        // ------------------------------------------------------------------ scene

        /// <summary>
        /// The game builds itself from code (GameRoot starts after any scene loads), so the startup scene is empty.
        /// It only has to exist and be first in the build list.
        /// </summary>
        static void Scene(List<string> done, bool fromMenu)
        {
            if (AssetDatabase.LoadAssetAtPath<SceneAsset>(ScenePath) == null)
            {
                var active = SceneManager.GetActiveScene();
                bool untitledAndClean = string.IsNullOrEmpty(active.path) && !active.isDirty;
                EnsureFolder(Path.GetDirectoryName(ScenePath).Replace('\\', '/'));
                if (untitledAndClean && SceneManager.sceneCount == 1)
                {
                    // The usual first start: replace the empty untitled scene and keep the new one open.
                    var scene = EditorSceneManager.NewScene(NewSceneSetup.EmptyScene, NewSceneMode.Single);
                    EditorSceneManager.SaveScene(scene, ScenePath);
                    done.Add("startup scene");
                }
                else if (!string.IsNullOrEmpty(active.path))
                {
                    var scene = EditorSceneManager.NewScene(NewSceneSetup.EmptyScene, NewSceneMode.Additive);
                    EditorSceneManager.SaveScene(scene, ScenePath);
                    EditorSceneManager.CloseScene(scene, true);
                    done.Add("startup scene");
                }
                else
                {
                    if (fromMenu) EditorUtility.DisplayDialog("Brasov", "Save or close the open untitled scene first, then run Brasov ▸ Setup Project again.", "OK");
                    else Debug.Log("[Brasov] The startup scene will be created by Brasov ▸ Setup Project once the open untitled scene is saved or closed.");
                    return;
                }
            }

            var scenes = new List<EditorBuildSettingsScene>(EditorBuildSettings.scenes);
            int index = scenes.FindIndex(s => s.path == ScenePath);
            if (index == 0 && scenes[0].enabled) return;
            if (index >= 0) scenes.RemoveAt(index);
            scenes.Insert(0, new EditorBuildSettingsScene(ScenePath, true));
            EditorBuildSettings.scenes = scenes.ToArray();
            done.Add("startup scene first in the build list");
        }

        static void EnsureFolder(string path)
        {
            if (AssetDatabase.IsValidFolder(path)) return;
            string parent = Path.GetDirectoryName(path).Replace('\\', '/');
            if (!AssetDatabase.IsValidFolder(parent)) EnsureFolder(parent);
            AssetDatabase.CreateFolder(parent, Path.GetFileName(path));
        }
    }
}
