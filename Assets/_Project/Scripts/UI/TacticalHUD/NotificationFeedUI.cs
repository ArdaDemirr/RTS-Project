using System;
using System.Collections.Generic;
using System.Text;
using Emberfront.Core;
using Emberfront.Data;
using Emberfront.Gameplay;
using TMPro;
using UnityEngine;
using UnityEngine.UI;

namespace Emberfront.UI.TacticalHUD
{
    /// <summary>
    /// Pure queue of on-screen notifications: merge of repeats, drop-throttle per key, max visible lines, expiry.
    /// No Unity objects, so it is fully unit-testable.
    /// </summary>
    public sealed class NotificationFeedModel
    {
        public const int MaxVisible = 5;
        public const float Lifetime = 6f;
        public const float FadeTime = 1f;

        public sealed class Entry
        {
            public string Key;
            public string Text;
            public Color Color;
            public int Count;
            public float LastTime;
            public string Display => Count > 1 ? Text + " (x" + Count + ")" : Text;
        }

        private readonly List<Entry> _entries = new List<Entry>();
        private readonly Dictionary<string, float> _lastPosted = new Dictionary<string, float>();

        public IReadOnlyList<Entry> Entries => _entries;

        /// <summary>
        /// Adds a notification. A live entry with the same key is merged (count++, timer refreshed, moved to the newest slot).
        /// dropWithin &gt; 0: a repeat of the same key within that many seconds is dropped entirely (returns false).
        /// </summary>
        public bool Post(string key, string text, Color color, float now, float dropWithin = 0f)
        {
            if (string.IsNullOrEmpty(key) || string.IsNullOrEmpty(text)) return false;
            if (dropWithin > 0f && _lastPosted.TryGetValue(key, out float last) && now - last < dropWithin) return false;
            _lastPosted[key] = now;

            for (int i = 0; i < _entries.Count; i++)
            {
                var e = _entries[i];
                if (e.Key != key) continue;
                e.Count++;
                e.Text = text;
                e.Color = color;
                e.LastTime = now;
                _entries.RemoveAt(i);
                _entries.Add(e);
                return true;
            }

            _entries.Add(new Entry { Key = key, Text = text, Color = color, Count = 1, LastTime = now });
            while (_entries.Count > MaxVisible) _entries.RemoveAt(0);
            return true;
        }

        public void Tick(float now)
        {
            for (int i = _entries.Count - 1; i >= 0; i--)
                if (now - _entries[i].LastTime > Lifetime) _entries.RemoveAt(i);
        }

        public static float Alpha(Entry e, float now)
        {
            return Mathf.Clamp01((Lifetime - (now - e.LastTime)) / FadeTime);
        }

        public void Clear()
        {
            _entries.Clear();
            _lastPosted.Clear();
        }
    }

    /// <summary>
    /// Left-side system notification feed (TASKS 1.4): building completed, unit trained, population cap reached,
    /// age reached, not enough resources. Self-bootstrapping (no scene edit). Local player only.
    /// Client behaviour: buildings, units, population and age are detected from replicated state (Building.IsConstructed,
    /// Unit.Active, PlayerState snapshot events), so they work on a client too. Refusals come from CommandBus.OnResult: on a
    /// client only the rejections the host sends back (FusionCommandTransport ResultKey).
    /// </summary>
    public class NotificationFeedUI : MonoBehaviour
    {
        const float PollInterval = 0.4f;
        const float PopDropSeconds = 30f;

        static readonly Color White = new Color(0.95f, 0.95f, 0.92f);
        static readonly Color Green = new Color(0.55f, 0.95f, 0.55f);
        static readonly Color Gold = new Color(1f, 0.85f, 0.40f);
        static readonly Color Red = new Color(1f, 0.50f, 0.45f);

        static NotificationFeedUI _instance;
        public static NotificationFeedUI Instance => _instance;

        public readonly NotificationFeedModel Model = new NotificationFeedModel();

        /// <summary>Test hook: when set, replaces Time.unscaledTime.</summary>
        public float? NowOverride;
        float Now => NowOverride ?? Time.unscaledTime;

        // runtime tracking
        TacticalHUDController _hud;
        RectTransform _container;
        TextMeshProUGUI[] _lines;
        Image[] _bgs;
        TMP_FontAsset _font;
        float _nextPoll;
        int _lastAge = 1;
        bool _popBlocked;
        int _popCeiling = 50;

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
        static void ResetStatics() => _instance = null;

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.AfterSceneLoad)]
        static void Init()
        {
            if (_instance != null) return;
            var go = new GameObject("NotificationFeedBootstrap");
            DontDestroyOnLoad(go);
            _instance = go.AddComponent<NotificationFeedUI>();
        }

        void OnEnable()
        {
            if (_instance == null) _instance = this;
            PlayerState.OnPopulationChanged += HandlePopulation;
            PlayerState.OnAgeChanged += HandleAge;
            CommandBus.OnResult += HandleCommandResult;
            ProductionQueue.AnyUnitProduced += HandleUnitProduced;
            ConstructionSite.AnyConstructionCompleted += HandleSiteCompleted;
        }

        void OnDisable()
        {
            PlayerState.OnPopulationChanged -= HandlePopulation;
            PlayerState.OnAgeChanged -= HandleAge;
            CommandBus.OnResult -= HandleCommandResult;
            ProductionQueue.AnyUnitProduced -= HandleUnitProduced;
            ConstructionSite.AnyConstructionCompleted -= HandleSiteCompleted;
            if (_instance == this) _instance = null;
        }

        void OnDestroy()
        {
            if (_container != null) Destroy(_container.gameObject);
        }

        // ── update / ui ────────────────────────────────────────────────────

        void Update()
        {
            var hud = TacticalHUDController.Instance;
            if (hud == null) return;
            if (_container == null || _hud != hud) BuildUi(hud);

            float now = Now;
            if (now >= _nextPoll)
            {
                _nextPoll = now + PollInterval;
                PollWorld(now);
            }

            Model.Tick(now);
            Render(now);
        }

        void BuildUi(TacticalHUDController hud)
        {
            if (_container != null) Destroy(_container.gameObject);
            _hud = hud;
            Model.Clear();
            _lastAge = 1;
            _popBlocked = false;

            var anyText = hud.GetComponentInChildren<TMP_Text>(true);
            _font = anyText != null ? anyText.font : TMP_Settings.defaultFontAsset;

            var canvas = hud.GetComponentInParent<Canvas>();
            Transform parent = canvas != null ? canvas.rootCanvas.transform : hud.transform;
            var go = new GameObject("NotificationFeed", typeof(RectTransform));
            go.transform.SetParent(parent, false);
            _container = (RectTransform)go.transform;
            ApplyLayout(_container);

            _lines = new TextMeshProUGUI[NotificationFeedModel.MaxVisible];
            _bgs = new Image[NotificationFeedModel.MaxVisible];
            for (int i = 0; i < _lines.Length; i++)
            {
                var row = new GameObject("Line" + i, typeof(RectTransform), typeof(Image));
                row.transform.SetParent(_container, false);
                var rt = (RectTransform)row.transform;
                rt.anchorMin = rt.anchorMax = rt.pivot = new Vector2(0f, 1f);
                rt.sizeDelta = new Vector2(LineWidth, LineHeight);
                rt.anchoredPosition = LinePosition(i);
                var bg = row.GetComponent<Image>();
                bg.color = new Color(0.05f, 0.04f, 0.03f, 0.6f);
                bg.raycastTarget = false;
                _bgs[i] = bg;

                var tgo = new GameObject("Text", typeof(RectTransform));
                tgo.transform.SetParent(row.transform, false);
                var t = tgo.AddComponent<TextMeshProUGUI>();
                if (_font != null) t.font = _font;
                t.fontSize = 15;
                t.richText = true;
                t.raycastTarget = false;
                t.alignment = TextAlignmentOptions.MidlineLeft;
                t.textWrappingMode = TextWrappingModes.NoWrap;
                t.overflowMode = TextOverflowModes.Truncate;
                var trt = t.rectTransform;
                trt.anchorMin = Vector2.zero; trt.anchorMax = Vector2.one;
                trt.offsetMin = new Vector2(8f, 0f); trt.offsetMax = new Vector2(-6f, 0f);
                _lines[i] = t;
                row.SetActive(false);
            }
        }

        // Layout (canvas units, top-left): sits cleanly below ChatPanel (top -196, height 240 -> bottom -436)
        // with a 12px gap at -448 so notifications NEVER overlap ChatPanel at any resolution/aspect ratio.
        public const float LineWidth = 450f;
        public const float LineHeight = 28f;
        public const float LineSpacing = 3f;
        public const float FeedTopY = 44f;          // kept for layout invariant compatibility
        public const float FeedTopFromTopEdge = -448f;
        public const float FeedLeftX = 12f;

        public static float FeedHeight(int lines) => lines * (LineHeight + LineSpacing);
        public static Vector2 LinePosition(int index) => new Vector2(0f, -index * (LineHeight + LineSpacing));

        static void ApplyLayout(RectTransform rt)
        {
            rt.anchorMin = rt.anchorMax = new Vector2(0f, 1f);
            rt.pivot = new Vector2(0f, 1f);
            rt.anchoredPosition = new Vector2(FeedLeftX, FeedTopFromTopEdge);
            rt.sizeDelta = new Vector2(LineWidth, FeedHeight(NotificationFeedModel.MaxVisible));
        }

        void Render(float now)
        {
            var entries = Model.Entries;
            for (int i = 0; i < _lines.Length; i++)
            {
                bool has = i < entries.Count;
                var row = _bgs[i].gameObject;
                if (row.activeSelf != has) row.SetActive(has);
                if (!has) continue;
                var e = entries[i];
                float a = NotificationFeedModel.Alpha(e, now);
                var c = e.Color; c.a = a;
                _lines[i].color = c;
                _lines[i].text = e.Display;
                _bgs[i].color = new Color(0.06f, 0.055f, 0.05f, 0.84f * a);
            }
        }

        // ── detection: static gameplay events (host and client; see ProductionQueue.ReportClientUnitAppeared) ──

        void HandleSiteCompleted(ConstructionSite site)
        {
            if (site == null || !site.TryGetComponent(out Building b)) return;
            var local = GameAuthority.LocalSlot;
            if (b.Owner != local) return;
            OnBuildingCompleted(b.CanonicalBuildingId, b.BuildingName);
        }

        void HandleUnitProduced(Building producer, Unit u)
        {
            if (u == null || u.Owner != GameAuthority.LocalSlot || u.Role == UnitRole.Animal) return;
            OnUnitTrained(u.UnitId, u.UnitName);
        }

        // only the pop ceiling still needs a light poll (no event for the age-based max population)
        void PollWorld(float now)
        {
            var local = GameAuthority.LocalSlot;
            if (local != PlayerSlot.P1 && local != PlayerSlot.P2) return;
            var ps = PlayerState.Get(local);
            if (ps != null) _popCeiling = Mathf.Max(1, ps.MaxPopulation);
        }

        // ── event handlers (public so tests can feed them) ─────────────────

        public void HandlePopulation(PlayerSlot slot, int pop, int cap)
        {
            if (slot != GameAuthority.LocalSlot) return;
            bool blocked = cap > 0 && pop >= cap && cap < _popCeiling;
            if (blocked && !_popBlocked) PostPopCap();
            _popBlocked = blocked;
        }

        public void HandleAge(PlayerSlot slot, int age)
        {
            if (slot != GameAuthority.LocalSlot) return;
            if (age <= _lastAge) { _lastAge = Mathf.Max(_lastAge, age); return; }
            _lastAge = age;
            string text = AgeText(age);
            Model.Post("age", text, Gold, Now);
            ToChat(text);
        }

        public void HandleCommandResult(GameCommand cmd, CommandResult result)
        {
            if (cmd == null || result.Ok || cmd.Issuer != GameAuthority.LocalSlot) return;
            if (result.Code == ErrorCodes.PopCapExceeded) { PostPopCap(); return; }
            if (result.Code != ErrorCodes.InsufficientResources)
            {
                // other refusals the local pre-checks cannot foresee (spot taken, fog, full queue, lost prerequisite)
                string rej = RejectionText(cmd, result.Code);
                if (rej != null) Model.Post("rej:" + result.Code, rej, Red, Now, 1f);
                return;
            }

            var ps = PlayerState.Get(GameAuthority.LocalSlot);
            if (ps == null) return;
            if (cmd is TrainCommand t)
            {
                if (GameDatabase.TryGetUnit(t.UnitDefId, out var ud))
                    NotifyShortage(t.UnitDefId, ud.CostBag, ps.Resources, false); // resources are already net of the accepted part: report the shortfall for the first rejected unit
            }
            else if (cmd is BuildCommand b)
            {
                if (GameDatabase.TryGetBuilding(b.BuildingDefId, out var bd))
                    NotifyShortage(b.BuildingDefId, bd.CostBag, ps.Resources, true);
            }
        }

        public void OnBuildingCompleted(string buildingId, string fallbackName)
        {
            string name = NameOf(buildingId, fallbackName);
            string text = name + " inşası tamamlandı.";
            // Completion notifications appear cleanly in the bottom notification banner (with x2/x4 count merging); chat output cancelled to prevent clutter
            Model.Post("bld:" + buildingId, text, Green, Now);
        }

        public void OnUnitTrained(string unitId, string fallbackName)
        {
            string name = NameOf(unitId, fallbackName);
            Model.Post("unit:" + unitId, name + " eğitildi.", White, Now);
        }

        public void PostPopCap()
        {
            const string text = "Daha fazla birim için Ev inşa edin!";
            if (Model.Post("popcap", text, Red, Now, PopDropSeconds)) ToChat(text);
        }

        /// <summary>Public so other local UI (e.g. a button that refuses a click) can raise the same message on a client.</summary>
        public void NotifyShortage(string defId, ResourceBag cost, ResourceBag have, bool building)
        {
            bool tech = !building && !GameDatabase.TryGetUnit(defId, out _);
            string text = ShortageText(NameOf(defId, defId), cost, have, building, tech);
            if (text != null) Model.Post("short:" + defId, text, Red, Now);
        }

        void ToChat(string text)
        {
            // Intentionally disabled (7.31): ChatUI is reserved strictly for player/team chat,
            // never system notifications (those live exclusively in NotificationFeedUI).
        }

        // ── pure helpers ───────────────────────────────────────────────────

        /// <summary>"X inşa etmek / eğitmek / araştırmak için ek ... gerekiyor."</summary>
        public static string ShortageText(string displayName, ResourceBag cost, ResourceBag have, bool building, bool tech = false)
        {
            int w = Mathf.Max(0, cost.Wood - have.Wood);
            int f = Mathf.Max(0, cost.Food - have.Food);
            int g = Mathf.Max(0, cost.Gold - have.Gold);
            int s = Mathf.Max(0, cost.Stone - have.Stone);
            if (w + f + g + s == 0) return null;
            var parts = new List<string>();
            if (f > 0) parts.Add(f + " <color=#E8806A>Gıda</color>");
            if (w > 0) parts.Add(w + " <color=#C9A26B>Odun</color>");
            if (g > 0) parts.Add(g + " <color=#FFD84A>Altın</color>");
            if (s > 0) parts.Add(s + " <color=#C8C8D2>Taş</color>");
            var sb = new StringBuilder(displayName);
            sb.Append(building ? " inşa etmek için ek " : tech ? " araştırmak için ek " : " eğitmek için ek ");
            sb.Append(string.Join(", ", parts)).Append(" gerekiyor.");
            return sb.ToString();
        }

        /// <summary>
        /// Turkish line for a refused build/train/research order, or null when the refusal is not worth a message
        /// (unit orders on dead/hidden targets happen all the time in fights and stay silent).
        /// </summary>
        public static string RejectionText(GameCommand cmd, string code)
        {
            bool build = cmd is BuildCommand || cmd is BuildLineCommand || cmd is ConvertToGateCommand;
            bool queue = cmd is TrainCommand || cmd is ResearchCommand;
            if (!build && !queue) return null;
            switch (code)
            {
                case ErrorCodes.InvalidPosition: return build ? "Buraya inşa edilemez: alan dolu." : null;
                case ErrorCodes.TargetNotVisible: return build ? "Keşfedilmemiş alana inşa edilemez." : null;
                case ErrorCodes.QueueFull: return queue ? "Üretim kuyruğu dolu." : null;
                case ErrorCodes.MissingBuilding:
                case ErrorCodes.MissingPrerequisite:
                case ErrorCodes.AgeTooLow:
                    return "Gereksinimler karşılanmıyor.";
                default: return null;
            }
        }

        public static string AgeText(int age) => UiNames.AgeName(age) + " başladı!";

        /// <summary>Turkish building/unit name from the single source (UiNames); fallback when the id is unknown.</summary>
        public static string NameOf(string id, string fallback)
        {
            if (!string.IsNullOrEmpty(id) && UiNames.TryName(id, out var tr)) return tr;
            return string.IsNullOrEmpty(fallback) ? (id ?? "?") : fallback;
        }
    }
}
