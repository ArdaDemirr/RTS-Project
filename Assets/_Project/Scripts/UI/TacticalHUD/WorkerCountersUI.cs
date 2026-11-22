using System.Collections.Generic;
using Emberfront.Core;
using Emberfront.Gameplay;
using Emberfront.Network.Sync;
using TMPro;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.UI;
using Selectable = Emberfront.Gameplay.Selectable;

namespace Emberfront.UI.TacticalHUD
{
    public enum WorkerJob { Idle = 0, Food = 1, Wood = 2, Gold = 3, Busy = 4, Stone = 5 }

    /// <summary>Pure counting rules (no scene objects), so they can be tested with fake workers.</summary>
    public static class WorkerCounts
    {
        public const int JobCount = 6;

        /// <summary>Host / offline: the Gatherer knows exactly what the worker is doing.</summary>
        public static WorkerJob FromGatherer(GatherState state, bool hasNode, ResourceType nodeType,
            ResourceType carriedType, bool otherTaskBusy)
        {
            if (state != GatherState.Idle) return FromResource(hasNode ? nodeType : carriedType);
            return otherTaskBusy ? WorkerJob.Busy : WorkerJob.Idle;
        }

        /// <summary>Client: the worker's order replicated by the host (UnitNetSync.Job); build/repair count as busy.</summary>
        public static WorkerJob FromNetJob(NetWorkerJob job)
        {
            switch (job)
            {
                case NetWorkerJob.None: return WorkerJob.Idle;
                case NetWorkerJob.Food: return WorkerJob.Food;
                case NetWorkerJob.Wood: return WorkerJob.Wood;
                case NetWorkerJob.Gold: return WorkerJob.Gold;
                case NetWorkerJob.Stone: return WorkerJob.Stone;
                default: return WorkerJob.Busy;
            }
        }

        /// <summary>Client fallback before the host's first state: only the replicated animation activity (1 wood, 2 gold, 3 food, 4 build, 5 work, 6 stone) and speed exist.</summary>
        public static WorkerJob FromReplicated(byte activity, float speed)
        {
            switch (activity)
            {
                case 1: return WorkerJob.Wood;
                case 2: return WorkerJob.Gold;
                case 3: return WorkerJob.Food;
                case 6: return WorkerJob.Stone;
                case 0: return speed > 0.1f ? WorkerJob.Busy : WorkerJob.Idle;
                default: return WorkerJob.Busy;
            }
        }

        public static WorkerJob FromResource(ResourceType t)
        {
            switch (t)
            {
                case ResourceType.Food: return WorkerJob.Food;
                case ResourceType.Gold: return WorkerJob.Gold;
                case ResourceType.Stone: return WorkerJob.Stone;
                default: return WorkerJob.Wood;
            }
        }

        /// <summary>counts[(int)job] per job; returns the total.</summary>
        public static int Tally(IReadOnlyList<WorkerJob> jobs, int[] counts)
        {
            for (int i = 0; i < counts.Length; i++) counts[i] = 0;
            if (jobs == null) return 0;
            for (int i = 0; i < jobs.Count; i++) counts[(int)jobs[i]]++;
            return jobs.Count;
        }
    }

    /// <summary>
    /// Worker badges left of the top bar resource texts: how many workers gather food / wood / gold / stone, plus
    /// idle/total next to the population. Click a badge to cycle through those workers (camera focuses).
    /// Built at runtime (no scene edit); refreshed 4x per second. On a client the Gatherer is off, so the worker's
    /// job replicated by the host (UnitNetSync.Job) is used; the animation-activity estimate is only a fallback.
    /// </summary>
    public class WorkerCountersUI : MonoBehaviour
    {
        public const float RefreshInterval = 0.25f;

        private class Badge
        {
            public RectTransform Rect;
            public TextMeshProUGUI Text;
            public int CycleIndex = -1;
        }

        private TopBarUI _topBar;
        private readonly Badge[] _badges = new Badge[5];   // 0 food, 1 wood, 2 gold, 3 workers (idle/total), 4 stone
        private readonly List<Unit>[] _units = new List<Unit>[WorkerCounts.JobCount];
        private readonly List<WorkerJob> _jobs = new List<WorkerJob>();
        private readonly int[] _counts = new int[WorkerCounts.JobCount];
        private int _total;
        private float _next;

        public int GetCount(WorkerJob job) => _counts[(int)job];
        public int Total => _total;

        public void Initialize(TopBarUI topBar)
        {
            _topBar = topBar;
            // compact strip just under the bar's left end (clear of the resource texts, the banners start at x=230)
            var self = (RectTransform)transform;
            self.anchorMin = self.anchorMax = new Vector2(0f, 0f);
            self.pivot = new Vector2(0f, 1f);
            self.anchoredPosition = new Vector2(6f, -3f);
            self.sizeDelta = new Vector2(222f, 20f);
            for (int i = 0; i < _units.Length; i++) _units[i] = new List<Unit>();
            if (_badges[0] != null) return;
            var font = topBar != null && topBar.FoodText != null ? topBar.FoodText.font : null;
            _badges[0] = BuildBadge("FoodWorkers", font, new Color(0.25f, 0.55f, 0.25f, 0.9f), 0, 36, () => Cycle(WorkerJob.Food, 0));
            _badges[1] = BuildBadge("WoodWorkers", font, new Color(0.55f, 0.38f, 0.18f, 0.9f), 39, 36, () => Cycle(WorkerJob.Wood, 1));
            _badges[2] = BuildBadge("GoldWorkers", font, new Color(0.65f, 0.55f, 0.12f, 0.9f), 78, 36, () => Cycle(WorkerJob.Gold, 2));
            _badges[4] = BuildBadge("StoneWorkers", font, new Color(0.45f, 0.45f, 0.5f, 0.9f), 117, 36, () => Cycle(WorkerJob.Stone, 4));
            _badges[3] = BuildBadge("IdleWorkers", font, new Color(0.2f, 0.35f, 0.55f, 0.9f), 156, 66, () => Cycle(WorkerJob.Idle, 3));
        }

        private Badge BuildBadge(string name, TMP_FontAsset font, Color bg, float x, float width, UnityEngine.Events.UnityAction onClick)
        {
            var go = new GameObject(name, typeof(RectTransform), typeof(Image), typeof(Button));
            go.transform.SetParent(transform, false);
            var rt = (RectTransform)go.transform;
            rt.anchorMin = rt.anchorMax = new Vector2(0f, 1f);
            rt.pivot = new Vector2(0f, 1f);
            rt.sizeDelta = new Vector2(width, 20f);
            rt.anchoredPosition = new Vector2(x, 0f);
            var img = go.GetComponent<Image>();
            img.color = bg;
            var btn = go.GetComponent<Button>();
            btn.targetGraphic = img;
            btn.onClick.AddListener(onClick);

            var tgo = new GameObject("Txt", typeof(RectTransform));
            tgo.transform.SetParent(go.transform, false);
            var trt = (RectTransform)tgo.transform;
            trt.anchorMin = Vector2.zero; trt.anchorMax = Vector2.one;
            trt.offsetMin = trt.offsetMax = Vector2.zero;
            var txt = tgo.AddComponent<TextMeshProUGUI>();
            if (font != null) txt.font = font;
            txt.fontSize = 13;
            txt.fontStyle = FontStyles.Bold;
            txt.alignment = TextAlignmentOptions.Center;
            txt.color = Color.white;
            txt.raycastTarget = false;
            txt.textWrappingMode = TextWrappingModes.NoWrap;
            txt.text = "0";
            return new Badge { Rect = rt, Text = txt };
        }

        private void Update()
        {
            if (Time.unscaledTime < _next) return;
            _next = Time.unscaledTime + RefreshInterval;
            Refresh();
        }

        /// <summary>Recounts the local player's workers and updates the badges.</summary>
        public void Refresh()
        {
            Collect();
            if (_badges[0] == null) return;

            _badges[0].Text.text = _counts[(int)WorkerJob.Food].ToString();
            _badges[1].Text.text = _counts[(int)WorkerJob.Wood].ToString();
            _badges[2].Text.text = _counts[(int)WorkerJob.Gold].ToString();
            _badges[4].Text.text = _counts[(int)WorkerJob.Stone].ToString();
            _badges[3].Text.text = $"Boşta {_counts[(int)WorkerJob.Idle]}/{_total}";

            if (_topBar == null) return;
        }

        /// <summary>Fills the per-job lists and counts from the live units (host: Gatherer, client: replicated job).</summary>
        public void Collect()
        {
            for (int i = 0; i < _units.Length; i++) { if (_units[i] == null) _units[i] = new List<Unit>(); _units[i].Clear(); }
            _jobs.Clear();
            var slot = GameAuthority.LocalSlot;
            var all = Unit.Active;
            for (int i = 0; i < all.Count; i++)
            {
                var u = all[i];
                if (u == null || u.IsDead || u.Role != UnitRole.Worker || u.Owner != slot) continue;
                var job = Classify(u);
                _jobs.Add(job);
                _units[(int)job].Add(u);
            }
            _total = WorkerCounts.Tally(_jobs, _counts);
        }

        private static WorkerJob Classify(Unit u)
        {
            var g = u.GetComponent<Gatherer>();
            if (g != null && g.enabled)
            {
                var b = u.GetComponent<WorkerBuilder>();
                bool busy = b != null && (b.IsActivelyBuilding || b.IsActivelyRepairing || b.State != WorkerBuildState.Idle);
                var node = g.TargetNode;
                return WorkerCounts.FromGatherer(g.State, node != null, node != null ? node.ResourceType : ResourceType.Wood,
                    g.CarriedType, busy);
            }
            if (u.TryGetComponent<WorkerJobReplica>(out var replica) && replica.HasValue) return WorkerCounts.FromNetJob(replica.Job);
            var anim = u.Animator;
            if (anim == null) return WorkerJob.Idle;
            return WorkerCounts.FromReplicated(anim.ActivityCode, anim.RemoteSpeed);
        }

        private void Cycle(WorkerJob job, int badgeIdx)
        {
            Collect();
            var list = _units[(int)job];
            if (list.Count == 0) return;
            var badge = _badges[badgeIdx];
            badge.CycleIndex = (badge.CycleIndex + 1) % list.Count;
            var u = list[badge.CycleIndex];
            var sel = u != null ? u.GetComponent<Selectable>() : null;
            var mgr = SelectionManager.Instance != null ? SelectionManager.Instance : FindAnyObjectByType<SelectionManager>();
            if (sel != null && mgr != null) mgr.SelectMultiple(new List<Selectable> { sel });
            var cam = FindAnyObjectByType<RTSCameraController>();
            if (cam != null && u != null) cam.FocusOn(u.transform.position);
        }
    }

    /// <summary>Adds the worker badges under the top bar once the HUD exists (no scene edit).</summary>
    public class WorkerCountersBootstrap : MonoBehaviour
    {
        private static WorkerCountersBootstrap _instance;
        private WorkerCountersUI _ui;
        private float _nextCheck;

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
        private static void ResetStatics() => _instance = null;

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.AfterSceneLoad)]
        private static void Init()
        {
            if (_instance != null) return;
            var go = new GameObject("WorkerCountersBootstrap");
            DontDestroyOnLoad(go);
            _instance = go.AddComponent<WorkerCountersBootstrap>();
        }

        private void Update()
        {
            if (Time.unscaledTime < _nextCheck) return;
            _nextCheck = Time.unscaledTime + 0.5f;
            if (_ui != null) return;
            var hud = TacticalHUDController.Instance;
            var bar = hud != null ? hud.TopBar : null;
            if (bar == null || bar.FoodText == null) return;
            var go = new GameObject("WorkerCounters", typeof(RectTransform));
            go.transform.SetParent(bar.transform, false);
            _ui = go.AddComponent<WorkerCountersUI>();
            _ui.Initialize(bar);
        }
    }
}
