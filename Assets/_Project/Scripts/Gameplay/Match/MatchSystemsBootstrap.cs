using UnityEngine;
using UnityEngine.SceneManagement;

namespace Emberfront.Gameplay
{
    /// <summary>
    /// Adds VisibilityService (fog) and MatchController to every gameplay scene at load time,
    /// so the shared scene file does not need editing (avoids YAML merge conflicts, plan §5.7).
    /// A gameplay scene = one that has a Terrain; menus/lobby are skipped.
    /// </summary>
    public static class MatchSystemsBootstrap
    {
        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.AfterSceneLoad)]
        static void Init()
        {
            // the first scene is already loaded here; later loads (e.g. "Play again") come through sceneLoaded
            SceneManager.sceneLoaded -= OnSceneLoaded;
            SceneManager.sceneLoaded += OnSceneLoaded;
            Ensure();
        }

        static void OnSceneLoaded(Scene scene, LoadSceneMode mode) => Ensure();

        static void Ensure()
        {
            if (Object.FindAnyObjectByType<Terrain>() == null) return;
            if (Object.FindAnyObjectByType<VisibilityService>() == null) new GameObject("FogOfWar").AddComponent<VisibilityService>();
            if (Object.FindAnyObjectByType<MatchController>() == null) new GameObject("MatchController").AddComponent<MatchController>();
        }
    }
}
