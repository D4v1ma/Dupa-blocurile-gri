using UnityEngine;
#if BRASOV_PPV2
using UnityEngine.Rendering.PostProcessing;
#endif

namespace Brasov.Game
{
    /// <summary>
    /// Asset references that a player build cannot find by name. Created and filled by the editor setup
    /// (Brasov ▸ Setup Project) at Assets/Brasov/Resources/BrasovRenderAssets.asset.
    /// </summary>
    public sealed class RenderAssets : ScriptableObject
    {
        public const string ResourcePath = "BrasovRenderAssets";

#if BRASOV_PPV2
        public PostProcessResources postProcessResources;
#endif
        /// <summary>Materials that keep built-in shader variants in builds (terrain, standard transparent, skybox).</summary>
        public Material[] keepAlive;

        static RenderAssets _instance;
        static bool _searched;

        public static RenderAssets Instance
        {
            get
            {
                if (!_searched)
                {
                    _searched = true;
                    _instance = Resources.Load<RenderAssets>(ResourcePath);
                }
                return _instance;
            }
        }

#if BRASOV_PPV2
        public static PostProcessResources PostResources
        {
            get
            {
                var r = Instance != null ? Instance.postProcessResources : null;
#if UNITY_EDITOR
                if (r == null)
                    r = UnityEditor.AssetDatabase.LoadAssetAtPath<PostProcessResources>("Packages/com.unity.postprocessing/PostProcessing/PostProcessResources.asset");
#endif
                return r;
            }
        }
#endif
    }
}
