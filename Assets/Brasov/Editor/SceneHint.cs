using UnityEditor;
using UnityEngine;
using UnityEngine.SceneManagement;

namespace Brasov.EditorTools
{
    /// <summary>
    /// The game builds Brașov from code when it starts, so the startup scene is empty in the editor. Without a hint that
    /// looks like a broken project with no ground: say so in the Scene view until Play is pressed.
    /// </summary>
    [InitializeOnLoad]
    static class SceneHint
    {
        static GUIStyle _title, _body;

        static SceneHint()
        {
            SceneView.duringSceneGui += OnSceneGui;
        }

        static void OnSceneGui(SceneView view)
        {
            if (EditorApplication.isPlayingOrWillChangePlaymode) return;
            var scene = SceneManager.GetActiveScene();
            if (scene.path != ProjectSetup.ScenePath || scene.rootCount > 0) return;

            if (_title == null)
            {
                _title = new GUIStyle(EditorStyles.boldLabel) { fontSize = 22, alignment = TextAnchor.MiddleCenter, wordWrap = true };
                _title.normal.textColor = Color.white;
                _body = new GUIStyle(EditorStyles.label) { fontSize = 13, alignment = TextAnchor.MiddleCenter, wordWrap = true };
                _body.normal.textColor = new Color(0.85f, 0.85f, 0.85f);
            }
            Handles.BeginGUI();
            float w = Mathf.Min(560f, view.position.width - 40f);
            var box = new Rect((view.position.width - w) * 0.5f, view.position.height * 0.5f - 70f, w, 120f);
            EditorGUI.DrawRect(box, new Color(0.08f, 0.09f, 0.11f, 0.88f));
            GUI.Label(new Rect(box.x + 16, box.y + 14, box.width - 32, 36), "Press ▶ Play to enter Brașov", _title);
            GUI.Label(new Rect(box.x + 16, box.y + 54, box.width - 32, 56),
                "The terrain, streets, buildings, people and weather are generated when the game starts, " +
                "so this scene is empty on purpose. Look at the Game view while playing.", _body);
            Handles.EndGUI();
        }
    }
}
