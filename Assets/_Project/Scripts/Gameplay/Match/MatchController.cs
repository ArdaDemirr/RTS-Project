using System.Collections.Generic;
using Emberfront.Core;
using UnityEngine;
using UnityEngine.SceneManagement;

namespace Emberfront.Gameplay
{
    /// <summary>
    /// Local match flow (plan §7.8, Task C10): watches both Town Centers, ends the match, collects MatchStats
    /// and shows a simple result screen. Online only the host judges; clients get the result via ApplyNetworkResult (N6).
    /// </summary>
    public class MatchController : MonoBehaviour
    {
        const float CheckInterval = 0.5f;

        public static MatchController Instance { get; private set; }
        public static bool SuppressLegacyOnGui = false;
        public static bool NativeResultUiHosted = false;
        public PlayerSlot LocalAtEnd => _localAtEnd;

        public bool IsOver { get; private set; }
        public PlayerSlot Winner { get; private set; } = PlayerSlot.None;
        public string EndReason { get; private set; } = "";
        public MatchStats Stats { get; } = new MatchStats();
        /// <summary>Seconds since the match started on this machine (the host's value is replicated, see NetworkElapsed).</summary>
        public float Elapsed => IsOver ? Stats.DurationSeconds : Time.time - _startTime;
        /// <summary>Host match clock replicated to a client (set by PlayerStateNet each Render); negative = none received.</summary>
        public float NetworkElapsed { get; set; } = -1f;

        /// <summary>Wonder victory: owner of the leading running countdown (None = no countdown) and its seconds left. Host computes, client receives via PlayerStateNet.</summary>
        public PlayerSlot WonderOwner { get; private set; } = PlayerSlot.None;
        public float WonderRemaining { get; private set; }
        public WonderCountdown Wonder => _wonder;
        WonderCountdown _wonder;

        readonly bool[] _hadTownCenter = new bool[2];
        readonly HashSet<Unit> _knownUnits = new HashSet<Unit>();
        readonly HashSet<Unit> _deadUnits = new HashSet<Unit>();
        float _startTime, _nextCheck, _surrenderArmedUntil;
        bool _halted;                                  // session lost mid-match (N7): stop judging, the network notice takes over
        PlayerSlot _localAtEnd = PlayerSlot.P1;        // the slot we played as; GameAuthority resets to P1 once the session closes

        void Awake() { Instance = this; }

        void Start()
        {
            _startTime = Time.time;
            foreach (var u in Unit.Active) if (u != null) _knownUnits.Add(u);   // starting units are not "produced"
            Gatherer.ResourceDeposited += OnResourceDeposited;
        }

        void OnDestroy()
        {
            Gatherer.ResourceDeposited -= OnResourceDeposited;
            if (Instance == this) Instance = null;
            Time.timeScale = 1f;   // never leave the editor/next scene frozen
        }

        void Update()
        {
            if (IsOver || _halted || Time.time < _nextCheck) return;
            _nextCheck = Time.time + CheckInterval;

            TrackUnits();

            bool p1 = HasTownCenter(PlayerSlot.P1), p2 = HasTownCenter(PlayerSlot.P2);
            _hadTownCenter[0] |= p1;
            _hadTownCenter[1] |= p2;
            if (GameAuthority.IsAuthority) TickWonder(Time.time);

            // only judge once both bases existed: town centers may spawn after this component starts
            if (GameAuthority.IsAuthority && _hadTownCenter[0] && _hadTownCenter[1] && MatchRules.IsOver(p1, p2))
                EndMatch(MatchRules.Winner(p1, p2), "town_center_destroyed");
        }

        /// <summary>Host: advances the Wonder countdown and ends the match when one runs out (AoE style Wonder victory).</summary>
        public void TickWonder(float now)
        {
            if (IsOver) return;
            _wonder ??= new WonderCountdown(WonderCountdown.ConfiguredDuration());
            var winner = _wonder.Update(now, HasWonder(PlayerSlot.P1), HasWonder(PlayerSlot.P2), out _, out _);
            WonderOwner = _wonder.Leader(now);
            WonderRemaining = WonderOwner == PlayerSlot.None ? 0f : _wonder.Remaining(WonderOwner, now);
            if (winner != PlayerSlot.None) EndMatch(winner, "wonder");
        }

        /// <summary>Client: the host's Wonder countdown state (for the HUD only; the host judges the result).</summary>
        public void ApplyNetworkWonder(PlayerSlot owner, float remaining)
        {
            if (IsOver) return;
            WonderOwner = owner;
            WonderRemaining = owner == PlayerSlot.None ? 0f : remaining;
        }

        static bool HasWonder(PlayerSlot slot)
        {
            foreach (var b in Building.Active)
                if (b != null && b.Owner == slot && b.IsConstructed && !b.IsDead && b.CanonicalBuildingId == "wonder") return true;
            return false;
        }

        static bool HasTownCenter(PlayerSlot slot)
        {
            foreach (var b in Building.Active)
                if (b != null && b.Owner == slot && !b.IsDead && b.CanonicalBuildingId == "town_center") return true;
            return false;
        }

        public void Surrender(PlayerSlot slot)
        {
            if (!IsOver) EndMatch(MatchRules.Opponent(slot), "surrender");
        }

        /// <summary>Host side (N7): the other player left the session, so the one still here wins by forfeit.</summary>
        public void OpponentLeft(PlayerSlot leaver)
        {
            if (!IsOver && !_halted) EndMatch(MatchRules.Opponent(leaver), "opponent_left");
        }

        /// <summary>Client side (N7): the session is gone mid-match; the world is no longer trustworthy, so stop judging it.</summary>
        public void Halt()
        {
            if (IsOver) return;
            _halted = true;
            Time.timeScale = 0f;
        }

        public void EndMatch(PlayerSlot winner, string reason)
        {
            if (IsOver || _halted) return;
            IsOver = true;
            _localAtEnd = GameAuthority.LocalSlot;
            Winner = winner;
            EndReason = reason;
            WonderOwner = PlayerSlot.None;
            Stats.DurationSeconds = Time.time - _startTime;
            Time.timeScale = 0f;   // freeze the battlefield behind the result screen
            GameServices.Events?.Publish(new GameEvent(GameEventType.MatchEnded, winner, null, reason, Time.time));
            Debug.Log($"[MATCH] Ended: winner={winner} reason={reason} duration={Stats.DurationSeconds:F0}s");
        }

        /// <summary>Client side: the host's result and stats, so both screens show the same outcome and numbers.</summary>
        public void ApplyNetworkResult(PlayerSlot winner, string reason, float duration, int[] produced, int[] lost, int[] gathered)
        {
            if (IsOver) return;
            for (int i = 0; i < 2; i++)
            {
                Stats.UnitsProduced[i] = produced[i];
                Stats.UnitsLost[i] = lost[i];
                Stats.ResourcesGathered[i] = gathered[i];
            }
            EndMatch(winner, reason);
            Stats.DurationSeconds = duration;
        }

        void TrackUnits()
        {
            foreach (var u in Unit.Active)
            {
                if (u == null || !IsPlayer(u.Owner)) continue;
                var id = u;   // object reference as key (GetInstanceID is an error in Unity 6.6)
                if (_knownUnits.Add(id)) Stats.UnitsProduced[(int)u.Owner]++;
                if (u.IsDead && _deadUnits.Add(id)) Stats.UnitsLost[(int)u.Owner]++;
            }
        }

        // Only real deposits count: refunds, rewards and spending never touch this.
        void OnResourceDeposited(PlayerSlot slot, ResourceType type, int amount)
        {
            if (IsOver || amount <= 0 || !IsPlayer(slot)) return;
            Stats.ResourcesGathered[(int)slot] += amount;
        }

        static bool IsPlayer(PlayerSlot s) => s == PlayerSlot.P1 || s == PlayerSlot.P2;

        // ── UI (simple IMGUI, like ResourceHUD; real ResultsScreen is V7) ─────

        void OnGUI()
        {
            var local = IsOver ? _localAtEnd : GameAuthority.LocalSlot;
            if (!IsOver)
            {
                if (SuppressLegacyOnGui || _halted) return;   // new HUD has its own surrender button
                bool armed = Time.unscaledTime < _surrenderArmedUntil;
                if (GUI.Button(new Rect(Screen.width - 130, 10, 120, 28), armed ? "Emin misin? Tekrar tıkla" : "Teslim Ol"))
                {
                    if (armed) CommandBus.Submit(new SurrenderCommand());   // same command path as every other order
                    else _surrenderArmedUntil = Time.unscaledTime + 3f;
                }
                return;
            }
            if (NativeResultUiHosted) return;

            const float w = 360, h = 250;
            var r = new Rect((Screen.width - w) / 2, (Screen.height - h) / 2, w, h);
            // explicit colours (not the IMGUI skin): the client screen drew a black box when GUI.color/skin differed
            var prevColor = GUI.color; var prevBg = GUI.backgroundColor; var prevContent = GUI.contentColor;
            GUI.backgroundColor = Color.white; GUI.contentColor = Color.white;
            GUI.color = new Color(0f, 0f, 0f, 0.45f);
            GUI.DrawTexture(new Rect(0, 0, Screen.width, Screen.height), Texture2D.whiteTexture);
            GUI.color = new Color(0.13f, 0.13f, 0.16f, 0.94f);
            GUI.DrawTexture(r, Texture2D.whiteTexture);
            GUI.color = Color.white;
            var title = new GUIStyle(GUI.skin.label) { fontSize = 30, fontStyle = FontStyle.Bold, alignment = TextAnchor.MiddleCenter };
            string headline = Winner == PlayerSlot.None ? "BERABERE" : Winner == local ? "ZAFER" : "YENİLGİ";
            title.normal.textColor = Winner == local ? new Color(1f, 0.85f, 0.3f) : Winner == PlayerSlot.None ? Color.white : new Color(0.9f, 0.3f, 0.3f);
            GUI.Label(new Rect(r.x, r.y + 12, w, 40), headline, title);

            var body = new GUIStyle(GUI.skin.label) { fontSize = 14, alignment = TextAnchor.UpperCenter };
            body.normal.textColor = Color.white;
            int me = (int)local, them = 1 - me;
            string reason = EndReason == "opponent_left" ? (Winner == local ? "Rakip oyundan ayrıldı" : "Oyundan ayrıldın")
                : EndReason == "surrender" ? (Winner == local ? "Rakip teslim oldu" : "Teslim oldun")
                : EndReason == "wonder" ? (Winner == local ? "Harikan ayakta kaldı" : "Düşman Harikası ayakta kaldı")
                : EndReason == "town_center_destroyed" ? (Winner == local ? "Düşman Ana Bina yıkıldı" : "Ana Binan yıkıldı") : "Maç sona erdi";
            GUI.Label(new Rect(r.x, r.y + 60, w, 120),
                $"{reason}\nSüre: {Mathf.FloorToInt(Stats.DurationSeconds / 60)}:{Mathf.FloorToInt(Stats.DurationSeconds % 60):00}\n" +
                $"Üretilen birim: {Stats.UnitsProduced[me]}  (düşman {Stats.UnitsProduced[them]})\n" +
                $"Kaybedilen birim: {Stats.UnitsLost[me]}  (düşman {Stats.UnitsLost[them]})\n" +
                $"Toplanan kaynak: {Stats.ResourcesGathered[me]}", body);

            // online a scene reload would drop the session: offer Quit only
            if (!GameAuthority.IsOnline && GUI.Button(new Rect(r.x + 30, r.y + h - 50, 140, 32), "Tekrar oyna"))
            {
                Time.timeScale = 1f;
                SceneManager.LoadScene(SceneManager.GetActiveScene().name);
            }
            if (GUI.Button(new Rect(r.x + w - 170, r.y + h - 50, 140, 32), "Çık"))
            {
#if UNITY_EDITOR
                UnityEditor.EditorApplication.isPlaying = false;
#else
                Application.Quit();
#endif
            }
            GUI.color = prevColor; GUI.backgroundColor = prevBg; GUI.contentColor = prevContent;
        }
    }

    /// <summary>Numbers for the result screen and the report (plan §7.8). Index = (int)PlayerSlot.</summary>
    public class MatchStats
    {
        public float DurationSeconds;
        public readonly int[] UnitsProduced = new int[2];
        public readonly int[] UnitsLost = new int[2];
        public readonly int[] ResourcesGathered = new int[2];
    }
}
