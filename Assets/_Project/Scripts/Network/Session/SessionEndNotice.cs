using Emberfront.Network.Bootstrap;
using UnityEngine;

namespace Emberfront.Network.Session
{
    /// <summary>
    /// Task N7: modal window shown when the network session is lost (host left, connection dropped, room not found).
    /// Lives on its own GameObject because Fusion destroys the runner's GameObject (and the lobby panel with it) on shutdown.
    /// "Lobiye dön" reloads the match scene, where NetworkSessionInstaller puts a fresh runner + lobby panel back.
    /// </summary>
    public class SessionEndNotice : MonoBehaviour
    {
        static SessionEndNotice _current;

        string _title, _message;

        public static void Show(string title, string message)
        {
            if (_current != null) return;   // first reason wins (OnDisconnectedFromServer + OnShutdown both fire)
            var go = new GameObject("SessionEndNotice");
            _current = go.AddComponent<SessionEndNotice>();
            _current._title = title;
            _current._message = message;
        }

        void OnDestroy()
        {
            if (_current == this) _current = null;
        }

        void OnGUI()
        {
            GUI.depth = -100;   // above the result screen and the lobby panel
            const float w = 380, h = 200;
            var r = new Rect((Screen.width - w) / 2, (Screen.height - h) / 2, w, h);
            GUI.Box(r, GUIContent.none);
            GUI.Box(r, GUIContent.none);   // two layers: darker background, like the result screen

            var title = new GUIStyle(GUI.skin.label) { fontSize = 26, fontStyle = FontStyle.Bold, alignment = TextAnchor.MiddleCenter };
            title.normal.textColor = new Color(0.95f, 0.55f, 0.3f);
            GUI.Label(new Rect(r.x, r.y + 12, w, 36), _title, title);

            var body = new GUIStyle(GUI.skin.label) { fontSize = 14, alignment = TextAnchor.UpperCenter, wordWrap = true };
            GUI.Label(new Rect(r.x + 16, r.y + 60, w - 32, 80), _message, body);

            if (GUI.Button(new Rect(r.x + 30, r.y + h - 50, 150, 32), "Lobiye dön"))
                NetworkBootstrap.ReturnToLobby();
            if (GUI.Button(new Rect(r.x + w - 180, r.y + h - 50, 150, 32), "Oyundan çık"))
            {
#if UNITY_EDITOR
                UnityEditor.EditorApplication.isPlaying = false;
#else
                Application.Quit();
#endif
            }
        }
    }
}
