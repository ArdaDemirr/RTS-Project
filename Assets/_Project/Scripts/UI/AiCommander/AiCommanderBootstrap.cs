using Emberfront.UI.TacticalHUD;
using UnityEngine;

namespace Emberfront.UI.AiCommander
{
    /// <summary>Adds itself at runtime (no scene edit) and creates the AI Commander panel under the TacticalHUD canvas.</summary>
    public class AiCommanderBootstrap : MonoBehaviour
    {
        static AiCommanderBootstrap _instance;
        AiCommanderPanel _panel;
        float _nextCheck;

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
        static void ResetStatics() => _instance = null;

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.AfterSceneLoad)]
        static void Init()
        {
            if (_instance != null) return;
            var go = new GameObject("AiCommanderBootstrap");
            DontDestroyOnLoad(go);
            _instance = go.AddComponent<AiCommanderBootstrap>();
        }

        void Update()
        {
            if (Time.unscaledTime < _nextCheck) return;
            _nextCheck = Time.unscaledTime + 0.5f;
            if (_panel != null) return;   // still alive
            var hud = TacticalHUDController.Instance;
            if (hud == null) return;
            AiCommanderStats.ResetMatch();   // new HUD = new match
            var canvas = hud.GetComponentInParent<Canvas>();
            var parent = canvas != null ? canvas.rootCanvas.transform : hud.transform;
            var go = new GameObject("AiCommanderPanel", typeof(RectTransform));
            go.transform.SetParent(parent, false);
            _panel = go.AddComponent<AiCommanderPanel>();
        }
    }
}
