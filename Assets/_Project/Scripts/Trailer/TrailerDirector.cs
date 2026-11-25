using System;
using System.Collections;
using System.Collections.Generic;
using Emberfront.Gameplay;
using UnityEngine;

namespace Emberfront.Trailer
{
    /// <summary>
    /// Stages one trailer shot at runtime (editor-only assembly, never part of a build or normal play: it exists only
    /// after <see cref="Begin"/> is called from the editor tooling). A shot = setup (spawn, orders, camera) -> Ready ->
    /// waits for <see cref="Go"/> (the recorder starts) -> timeline for <see cref="RecordSeconds"/>.
    /// Deterministic: Random seeded per shot; the recorder runs the game at a constant 60 fps.
    /// </summary>
    public partial class TrailerDirector : MonoBehaviour
    {
        public static TrailerDirector Instance { get; private set; }

        public string Shot { get; private set; }
        public bool Ready { get; private set; }
        public bool Started { get; private set; }
        public float RecordSeconds { get; protected set; } = 8f;
        public float TimelineTime { get; private set; }
        public string Note { get; set; } = "";

        // per-shot presentation switches (applied every frame)
        public bool RevealMap = true;
        public bool HideHud = true;
        public bool HideWorldUi = true;
        public bool HideCursor = true;
        /// <summary>Keeps population room for mass spawns (off for the AI takes: the HUD and the AI snapshot show real numbers).</summary>
        public bool KeepPop = true;

        protected CinematicCamera Cam;
        bool _go;

        delegate IEnumerator ShotScript();
        Dictionary<string, ShotScript> _shots;

        public static TrailerDirector Begin(string shot)
        {
            if (Instance != null) Destroy(Instance.gameObject);
            var go = new GameObject("TrailerDirector_" + shot);
            var d = go.AddComponent<TrailerDirector>();
            d.Shot = shot;
            Instance = d;
            return d;
        }

        public void Go() => _go = true;

        void OnDestroy()
        {
            if (Instance == this) Instance = null;
            Time.timeScale = 1f;
            CinematicLook.Restore();
            TrailerStage.RestoreOverlayCanvases();
        }

        /// <summary>v2 takes use the cinematic look volume and switch the X-ray silhouettes off.</summary>
        public bool V2 { get; private set; }

        /// <summary>Real slow motion (game time) while the camera keeps its unscaled pace; restored on destroy / take end.</summary>
        protected void SlowMo(float scale) => Time.timeScale = Mathf.Clamp(scale, 0.05f, 20f);

        IEnumerator Start()
        {
            RegisterShots();
            RegisterTakes();
            if (!_shots.TryGetValue(Shot, out var script)) { Note = "unknown shot " + Shot; Debug.LogWarning("[TRAILER] " + Note); yield break; }
            V2 = !Shot.StartsWith("S") && Shot != "scout";
            int seed = 1377; foreach (char ch in Shot) seed = seed * 31 + ch;
            UnityEngine.Random.InitState(seed);
            TrailerStage.Spawned.Clear();
            TrailerStage.HideDebugOverlays();
            TrailerStage.ClearSelection();
            if (V2) { CinematicLook.Apply(); CinematicLook.SilhouettesOff(); }
            bool hudTake = Shot == "S5" || Shot == "S7" || Shot == "I1" || Shot == "I2" || Shot == "I3" || Shot == "V2";
            int bank = hudTake ? 850 : 20000;   // HUD shots show believable numbers
            if (Shot == "I1" || Shot == "I2" || Shot == "I3")
            {
                // AI takes: real HUD numbers that stay consistent across I1 -> I2 -> I3 (I1 sets the economy itself)
                KeepPop = false;   // before the first ApplyPresentation, or the HUD cap jumps to pop+200
                var ps1 = PlayerState.Get(Emberfront.Core.PlayerSlot.P1);
                if (ps1 != null && ps1.Age < 2) ps1.SetAge(2);
            }
            else
            {
                TrailerStage.GiveResources(Emberfront.Core.PlayerSlot.P1, bank);
                TrailerStage.GiveResources(Emberfront.Core.PlayerSlot.P2, bank);
            }
            Cam = CinematicCamera.Attach();
            ApplyPresentation();
            yield return script();
        }

        /// <summary>Called by a shot script at the end of its setup: marks Ready, waits for the recorder, resets the clock.</summary>
        protected IEnumerator Cue()
        {
            ApplyPresentation();
            Ready = true;
            while (!_go) yield return null;
            Started = true;
            TimelineTime = 0f;
        }

        void Update() { if (Started) TimelineTime += CinematicCamera.Dt; }

        void LateUpdate() => ApplyPresentation();

        void ApplyPresentation()
        {
            if (RevealMap) TrailerStage.RevealAll();
            if (V2) TrailerStage.SetAllOverlaysVisible(!HideHud);
            else TrailerStage.SetHudVisible(!HideHud);
            if (HideWorldUi) TrailerStage.HideWorldUi();
            if (V2 && HideWorldUi) TrailerStage.ClearSelection();
            MatchController.SuppressLegacyOnGui = true;
            if (KeepPop)
            {
                KeepPopRoom(Emberfront.Core.PlayerSlot.P1);
                KeepPopRoom(Emberfront.Core.PlayerSlot.P2);
            }
            if (HideCursor) Cursor.visible = false;
        }

        static void KeepPopRoom(Emberfront.Core.PlayerSlot slot)
        {
            var ps = PlayerState.Get(slot);
            if (ps != null && ps.PopCap < ps.Population + 50) ps.SetPopulation(ps.Population, ps.Population + 200);
        }

        /// <summary>Waits until the timeline clock reaches t seconds.</summary>
        protected IEnumerator At(float t) { while (TimelineTime < t) yield return null; }

        protected IEnumerator Seconds(float s) { float end = Time.time + s; while (Time.time < end) yield return null; }

        /// <summary>Runs a coroutine body without blocking the caller.</summary>
        protected void Run(IEnumerator e) => StartCoroutine(e);
    }
}
