using System;
using System.Collections;
using System.Collections.Generic;
using Emberfront.Core;
using Emberfront.Gameplay;
using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.InputSystem.LowLevel;
using Pose = Emberfront.Trailer.CinematicCamera.Pose;

namespace Emberfront.Trailer
{
    /// <summary>
    /// Gameplay showcase takes for the README video (tools/gameplay_video): HUD, health bars, selection rings and real
    /// fog stay ON, no cinematic grade, the camera holds the RTS camera's pitch and only pans like a player would.
    /// G0 main menu, G1 economy, G2 placement + construction, G3 production queue, G4 army + formations, G5 fog scout,
    /// G6 age up + tech, G7 combat, G8 building burns, G9 Laya threat card, G10 Esc menu, G11 victory;
    /// GI1 / GI2 = the AI Commander takes (TrailerTakesAi I1 / I2) recorded into the gameplay folder.
    /// One Play session: G0 in MainMenu, then Tek Oyuncu, then G5 first (fog untouched), G1..G10, GI1, GI2, G11 last.
    /// </summary>
    public partial class TrailerDirector
    {
        /// <summary>Gameplay takes ("G*"): no cinematic look, HUD and world UI on, real fog.</summary>
        public bool Gameplay { get; private set; }

        void RegisterGameplayTakes()
        {
            void T(string id, ShotScript s) => _shots[id] = s;
            T("G0", G0_Menu); T("G1", G1_Economy); T("G2", G2_Build); T("G3", G3_Production); T("G4", G4_Army);
            T("G5", G5_Fog); T("G6", G6_AgeUp); T("G7", G7_Combat); T("G8", G8_Burn); T("G9", G9_Threat);
            T("G10", G10_EscMenu); T("G11", G11_Victory);
            T("GI1", I1_AskLaya); T("GI2", I2_Apply);
        }

        // ── helpers ──────────────────────────────────────────────────────────
        void GTake(float seconds)
        {
            RecordSeconds = seconds;
            HideHud = false; HideWorldUi = false; RevealMap = false; KeepPop = false; HideCursor = true;
            MuteMusic();
            SuppressThreat(true);
            TrailerStage.ClearSelection();
            PopRoom(40);   // staged spawns never trigger the "build a house" notice
        }

        /// <summary>The RTS camera's look at a ground point: pitch follows height like RTSCameraController (42..60 deg).</summary>
        static Pose Rts(Vector3 focus, float height = 28f, float yaw = 0f)
        {
            float pitch = Mathf.Lerp(42f, 60f, Mathf.InverseLerp(12f, 54f, height));
            var fwd = Quaternion.Euler(pitch, yaw, 0f) * Vector3.forward;
            float dist = height / Mathf.Sin(pitch * Mathf.Deg2Rad);
            return new Pose(focus - fwd * dist, focus, 0f);   // fov 0 = keep the game camera's own fov
        }

        void Pan(Vector3 a, Vector3 b, float h0, float h1, float seconds) =>
            Cam.Play(CinematicCamera.Dolly(Rts(a, h0), Rts(b, h1), CinematicCamera.Smooth), seconds);

        /// <summary>Follows a moving group at RTS pitch (critically damped).</summary>
        void FollowRts(Func<Vector3> c, float height, float seconds)
        {
            var p = Rts(Vector3.zero, height);
            Cam.Play(Cam.Follow(c, n => p.Position, n => Vector3.zero, n => 0f, 0.6f), seconds);
        }

        static void SuppressThreat(bool off)
        {
            var panel = UnityEngine.Object.FindAnyObjectByType<Emberfront.UI.AiCommander.AiCommanderPanel>();
            var trig = panel != null ? TrailerStage.GetField(panel, "_threatTrigger") : null;
            if (trig == null) return;
            TrailerStage.SetField(trig, "_lastFire", off ? 1e7f : float.NegativeInfinity);
            TrailerStage.SetField(trig, "_retryAt", float.NegativeInfinity);
        }

        static void Select(IReadOnlyList<Unit> units)
        {
            var sm = SelectionManager.Instance;
            if (sm == null) return;
            var l = new List<Selectable>();
            foreach (var u in units) { var s = u != null && !u.IsDead ? u.GetComponent<Selectable>() : null; if (s != null) l.Add(s); }
            sm.DeselectAll();
            sm.SelectMultiple(l);
        }

        static void SelectBuilding(Building b)
        {
            var sm = SelectionManager.Instance;
            var s = b != null ? b.GetComponent<Selectable>() : null;
            if (sm == null || s == null) return;
            sm.DeselectAll();
            sm.SelectUnit(s);
        }

        static Building Find(PlayerSlot owner, string id)
        {
            foreach (var b in Building.Active) if (b != null && !b.IsDead && b.Owner == owner && b.BuildingId == id) return b;
            return null;
        }

        static Vector3 Tc1 => Find(P1, "town_center") is Building b ? b.transform.position : G(175f, 41f);

        // a believable mid-game bank (the HUD top bar shows real numbers)
        static void Bank(int wood = 640, int food = 520, int gold = 310, int stone = 220) => SetBank(P1, wood, food, gold, stone);

        static void PopRoom(int free)
        {
            var ps = PlayerState.Get(P1);
            if (ps != null && ps.PopCap < ps.Population + free) ps.SetPopulation(ps.Population, ps.Population + free);
        }

        /// <summary>Workers on the nearest nodes of a type (spawned next to them so they are busy when the take starts).</summary>
        static List<Unit> Gatherers(ResourceType type, Vector3 near, int n, float range = 70f)
        {
            var l = new List<Unit>();
            var node = TrailerStage.NearestNode(near, type, range);
            if (node == null) return l;
            for (int i = 0; i < n; i++)
            {
                var spot = TrailerStage.ClearSpot(node.transform.position + new Vector3(UnityEngine.Random.Range(-3f, 3f), 0f, -3f), 0.8f, 8f);
                var w = TrailerStage.SpawnUnit("worker", P1, spot, 0f);
                if (w == null) continue;
                TrailerStage.Gather(w, TrailerStage.NearestNode(w.transform.position, type, 12f) ?? node);
                l.Add(w);
            }
            return l;
        }

        // virtual mouse for the build ghost (BuildingPlacementManager reads Mouse.current.position)
        Vector3? _ghostWorld;
        void PointAt(Vector3? world) => _ghostWorld = world;
        void PushMouse()
        {
            if (_ghostWorld == null || Mouse.current == null || Cam == null || Cam.Cam == null) return;
            var sp = Cam.Cam.WorldToScreenPoint(_ghostWorld.Value);
            InputState.Change(Mouse.current.position, new Vector2(sp.x, sp.y));
        }

        /// <summary>Real placement: ghost glides from a to b (RTS mouse), then ConfirmPlacement with the selected workers.</summary>
        IEnumerator PlaceGhost(string id, Vector3 a, Vector3 b, float glide)
        {
            var bpm = BuildingPlacementManager.Instance;
            if (bpm == null) { Note += " no bpm"; yield break; }
            PointAt(a);
            bpm.StartPlacement(id);
            float t0 = TimelineTime;
            while (TimelineTime < t0 + glide)
            {
                PointAt(Vector3.Lerp(a, b, CinematicCamera.Smooth((TimelineTime - t0) / glide)));
                yield return null;
            }
            PointAt(b);
            yield return null; yield return null;
            int before = Building.Active.Count;
            bpm.ConfirmPlacement(false);
            if (bpm.IsPlacing) bpm.CancelPlacement();
            PointAt(null);
            Note += $" {id}:{(Building.Active.Count > before ? "ok" : "fail")}";
        }

        /// <summary>Speeds up every P1 construction site near c (the real builders keep hammering).</summary>
        IEnumerator FastSites(Vector3 c, float radius, float seconds)
        {
            var done = new HashSet<Building>();
            float end = TimelineTime + seconds;
            while (TimelineTime < end)
            {
                foreach (var b in Building.Active)
                {
                    if (b == null || b.Owner != P1 || done.Contains(b) || b.Site == null || b.Site.IsComplete) continue;
                    if ((b.transform.position - c).sqrMagnitude > radius * radius) continue;
                    done.Add(b);
                    Run(DriveSite(b, Mathf.Max(0.02f, b.Site.CurrentProgress), 1f, 5.5f));
                }
                yield return null;
            }
        }

        // ══ G0 main menu (MainMenu scene): Tek Oyuncu highlighted ══════════════════════════════
        IEnumerator G0_Menu()
        {
            RecordSeconds = 5f;
            HideHud = false; HideWorldUi = false; RevealMap = false; KeepPop = false; HideCursor = true;
            MuteMusic();
            yield return Cue();
            yield return At(2.2f);
            var btn = GameObject.Find("SinglePlayerBtn");
            var es = UnityEngine.EventSystems.EventSystem.current;
            if (btn != null && es != null) es.SetSelectedGameObject(btn);
        }

        /// <summary>Starts single player from the main menu (call after G0, outside a take).</summary>
        public static string StartSinglePlayer()
        {
            var mm = UnityEngine.Object.FindAnyObjectByType<Emberfront.UI.Menu.MainMenuController>();
            if (mm == null) return "no main menu";
            TrailerStage.Call(mm, "OnSinglePlayer");
            return "launching";
        }

        // ══ G1 economy: workers on wood, gold, stone and a farm, resources tick up ═════════════
        IEnumerator G1_Economy()
        {
            GTake(11f);
            var tc = Tc1;
            Bank(410, 360, 180, 120);
            PopRoom(12);
            var all = new List<Unit>();
            all.AddRange(Gatherers(ResourceType.Gold, tc + new Vector3(24f, 0f, -10f), 4, 40f));
            all.AddRange(Gatherers(ResourceType.Stone, tc + new Vector3(23f, 0f, 16f), 3, 45f));
            all.AddRange(Gatherers(ResourceType.Wood, tc + new Vector3(-12f, 0f, 8f), 5, 45f));
            var fp = TrailerStage.ClearSpot(tc + new Vector3(6f, 0f, -13f), 6f, 20f);
            var farmers = TrailerStage.SpawnBlock("worker", P1, fp + new Vector3(0f, 0f, -4f), 0f, 1, 2, 1.4f);
            var farm = TrailerStage.SpawnBuilding("farm", P1, fp, 0f);
            var field = farm != null ? farm.GetComponentInChildren<ResourceNode>() : null;
            foreach (var w in farmers) if (field != null) TrailerStage.Gather(w, field);
            all.AddRange(farmers);
            foreach (var u in Unit.Active)
                if (u != null && u.Owner == P1 && u.Role == UnitRole.Worker && !all.Contains(u))
                    TrailerStage.Gather(u, TrailerStage.NearestNode(u.transform.position, ResourceType.Food, 40f) ?? TrailerStage.NearestNode(u.transform.position, ResourceType.Wood, 60f));
            yield return Seconds(6f);   // pre-roll: everyone at work
            // stagger the loads (a full trip takes ~30 s) so drop-offs, and the top bar ticking, land inside the take
            int k = 0;
            foreach (var u in Unit.Active)
            {
                var g = u != null && u.Owner == P1 && u.Role == UnitRole.Worker ? u.GetComponent<Gatherer>() : null;
                if (g == null || !g.IsCarrying && g.CarriedAmount == 0 && k > 40) continue;
                g.SetCarriedResourcesForTest(g.CarriedType, 10 + (k++ % 5));
            }
            Pan(tc + new Vector3(10f, 0f, 0f), tc + new Vector3(-7f, 0f, 4f), 30f, 27f, RecordSeconds);
            yield return Cue();
            yield return At(5.5f);
            var sel = new List<Unit>(); foreach (var u in all) if (u != null && u.Role == UnitRole.Worker && sel.Count < 5 && all.IndexOf(u) >= 7) sel.Add(u);
            Select(sel);
        }

        // ══ G2 placement + construction: house, barracks, farm placed with the real ghost ══════
        IEnumerator G2_Build()
        {
            GTake(12f);
            var tc = Tc1;
            Bank(820, 640, 260, 200);
            var site = TrailerStage.ClearSpot(tc + new Vector3(-6f, 0f, 16f), 11f, 30f);
            var builders = TrailerStage.SpawnLoose("worker", P1, site + new Vector3(-8f, 0f, -10f), 0f, 1, 4, 1.5f, 0.2f);
            yield return Seconds(1f);
            Pan(site + new Vector3(-3f, 0f, -2f), site + new Vector3(0f, 0f, 0f), 25f, 23f, RecordSeconds);
            Select(builders);
            yield return Cue();
            yield return At(0.4f);
            yield return PlaceGhost("house", site + new Vector3(-14f, 0f, 4f), site + new Vector3(-9f, 0f, 4f), 1.1f);
            yield return At(2.4f);
            yield return PlaceGhost("barracks", site + new Vector3(-2f, 0f, 10f), site + new Vector3(2f, 0f, 6f), 1.2f);
            yield return At(4.6f);
            yield return PlaceGhost("farm", site + new Vector3(-20f, 0f, -2f), site + new Vector3(-15f, 0f, -5f), 1.1f);
            Run(FastSites(site, 26f, 6f));
        }

        // ══ G3 production: barracks selected, queue filled, units walk to the rally point ════════
        IEnumerator G3_Production()
        {
            GTake(9f);
            var tc = Tc1;
            Bank(560, 900, 420, 200);
            PopRoom(14);
            var barracks = Find(P1, "barracks");
            if (barracks == null) barracks = TrailerStage.SpawnBuilding("barracks", P1, TrailerStage.ClearSpot(tc + new Vector3(-8f, 0f, 22f), 8f, 30f), 180f);
            if (barracks != null && barracks.Site != null && !barracks.Site.IsComplete) barracks.Site.InstantComplete();
            var bp = barracks != null ? barracks.transform.position : tc;
            var rp = barracks != null ? barracks.GetComponent<RallyPoint>() : null;
            Vector3 spawn = rp != null ? rp.GetDefaultSpawnPosition() : bp + new Vector3(0f, 0f, -7f);
            if (rp != null) rp.SetRallyPoint(spawn + new Vector3(-10f, 0f, -6f));
            yield return Seconds(0.8f);
            Pan(bp + new Vector3(-2f, 0f, -6f), bp + new Vector3(-4f, 0f, -7f), 26f, 25f, RecordSeconds);
            SelectBuilding(barracks);
            yield return Cue();
            var q = barracks != null ? barracks.GetComponent<ProductionQueue>() : null;
            string[] order = { "spearman", "spearman", "swordsman", "archer", "spearman", "swordsman" };
            for (int i = 0; i < order.Length; i++)
            {
                yield return At(0.6f + i * 0.35f);
                if (q != null) q.Enqueue(order[i]);
            }
            float tEnd = RecordSeconds;
            while (TimelineTime < tEnd)
            {
                if (q != null) foreach (var item in q.Queue) if (item.TotalTime > 1.3f) { item.TotalTime = 1.3f; item.RemainingTime = Mathf.Min(item.RemainingTime, 1.3f); }
                yield return null;
            }
        }

        // ══ G4 army: select all, change formation, move order across the minimap ═══════════════
        IEnumerator G4_Army()
        {
            GTake(11f);
            var tc = Tc1;
            Bank(480, 700, 520, 260);
            var c = TrailerStage.ClearSpot(tc + new Vector3(-34f, 0f, -2f), 14f, 40f);
            var army = new List<Unit>();
            TrailerStage.SpawnLoose("spearman", P1, c + new Vector3(-6f, 0f, 0f), 270f, 2, 5, 1.6f, 0.4f, army);
            TrailerStage.SpawnLoose("swordsman", P1, c + new Vector3(6f, 0f, 1f), 270f, 2, 4, 1.6f, 0.4f, army);
            TrailerStage.SpawnLoose("archer", P1, c + new Vector3(0f, 0f, -5f), 270f, 1, 6, 1.6f, 0.4f, army);
            TrailerStage.SpawnLoose("cavalry", P1, c + new Vector3(0f, 0f, 6f), 270f, 2, 2, 2.4f, 0.3f, army);
            yield return Seconds(0.8f);
            Pan(c + new Vector3(0f, 0f, -2f), c + new Vector3(0f, 0f, 0f), 30f, 30f, 1.5f);
            yield return Cue();
            yield return At(0.7f);
            Select(army);
            yield return At(1.8f);
            var sm = SelectionManager.Instance;
            if (sm != null) sm.ToggleFormation(MilitaryFormation.Line);
            var target = c + new Vector3(-24f, 0f, -22f);
            if (sm != null) sm.IssueMoveOrderTo(TrailerStage.Ground(target));
            else TrailerStage.MoveFormation(P1, army, target, 225f, MilitaryFormation.Line);
            Func<Vector3> ac = () => TrailerStage.Centroid(army, c);
            FollowRts(() => ac() + new Vector3(-3f, 0f, -3f), 30f, RecordSeconds);
        }

        // ══ G5 fog of war: a cavalry scout rides out and the black fog opens (record first!) ═══
        IEnumerator G5_Fog()
        {
            GTake(10f);
            var tc = Tc1;
            var start = TrailerStage.ClearSpot(tc + new Vector3(-24f, 0f, 2f), 4f, 20f);
            var scouts = new List<Unit>();
            TrailerStage.SpawnLoose("cavalry", P1, start, 280f, 1, 3, 2.2f, 0.3f, scouts);
            yield return Seconds(0.6f);
            Select(scouts);
            Func<Vector3> sc = () => TrailerStage.Centroid(scouts, start);
            FollowRts(() => sc() + new Vector3(-6f, 0f, 4f), 36f, RecordSeconds);
            yield return Cue();
            yield return At(0.5f);
            TrailerStage.MoveFormation(P1, scouts, start + new Vector3(-80f, 0f, 30f), 290f);
        }

        // ══ G6 age up: Town Center research, Age II -> III -> IV, then a technology ════════════
        IEnumerator G6_AgeUp()
        {
            GTake(12f);
            var ps = PlayerState.Get(P1);
            if (ps != null && ps.Age > 1) Note = "age already " + ps.Age;
            Bank(900, 3200, 1600, 300);
            var tcB = Find(P1, "town_center");
            var tc = Tc1;
            yield return Seconds(0.5f);
            Pan(tc + new Vector3(-2f, 0f, -3f), tc + new Vector3(2f, 0f, 0f), 27f, 24f, RecordSeconds);
            SelectBuilding(tcB);
            yield return Cue();
            var q = tcB != null ? tcB.GetComponent<ProductionQueue>() : null;
            string[] steps = { "age_2", "age_3", "age_4", "wheelbarrow" };
            float[] at = { 0.6f, 3.4f, 6.2f, 9.0f };
            for (int i = 0; i < steps.Length; i++)
            {
                yield return At(at[i]);
                bool ok = q != null && q.EnqueueResearch(steps[i]);
                Note += $" {steps[i]}:{ok}";
                float t0 = TimelineTime;
                while (TimelineTime < t0 + 2.4f)
                {
                    if (q != null) foreach (var item in q.Queue) if (item.TotalTime > 2.0f) { item.TotalTime = 2.0f; item.RemainingTime = Mathf.Min(item.RemainingTime, 2.0f); }
                    yield return null;
                }
            }
        }

        // ══ G7 combat: blue spearmen + archers hold against red cavalry + swordsmen ═════════════
        IEnumerator G7_Combat()
        {
            GTake(12f);
            var m = TrailerStage.ClearSpot(G(215f, 100f), 22f, 50f);
            var blue = new List<Unit>(); var red = new List<Unit>();
            TrailerStage.SpawnLoose("spearman", P1, m + new Vector3(0f, 0f, -6f), 0f, 2, 7, 1.6f, 0.3f, blue);
            TrailerStage.SpawnLoose("archer", P1, m + new Vector3(0f, 0f, -11f), 0f, 1, 7, 1.6f, 0.3f, blue);
            TrailerStage.SpawnLoose("swordsman", P1, m + new Vector3(9f, 0f, -7f), 0f, 2, 3, 1.6f, 0.3f, blue);
            TrailerStage.SpawnLoose("cavalry", P2, m + new Vector3(-3f, 0f, 11f), 180f, 2, 4, 2.4f, 0.3f, red);
            TrailerStage.SpawnLoose("swordsman", P2, m + new Vector3(6f, 0f, 13f), 180f, 2, 5, 1.6f, 0.3f, red);
            var all = new List<Unit>(blue); all.AddRange(red);
            TrailerStage.SetStance(all, UnitStance.StandGround);
            yield return Seconds(1f);
            Pan(m + new Vector3(-1f, 0f, 2f), m + new Vector3(1f, 0f, 3f), 20f, 17.5f, RecordSeconds);
            yield return Cue();
            yield return At(0.3f);
            Select(blue);
            TrailerStage.SetStance(all, UnitStance.Aggressive);
            TrailerStage.AttackNearest(red, blue);
            yield return At(1.2f);
            TrailerStage.AttackNearest(blue, red);
        }

        // ══ G8 a red house under attack: burns, then collapses ═════════════════════════════════
        IEnumerator G8_Burn()
        {
            GTake(9f);
            var hp = TrailerStage.ClearSpot(G(235f, 130f), 9f, 50f);
            var house = TrailerStage.SpawnBuilding("house", P2, hp, 160f);
            var house2 = TrailerStage.SpawnBuilding("house", P2, TrailerStage.ClearSpot(hp + new Vector3(9f, 0f, 3f), 4f, 10f), 200f);
            var att = new List<Unit>();
            TrailerStage.SpawnLoose("swordsman", P1, hp + new Vector3(-2f, 0f, -9f), 0f, 2, 4, 1.5f, 0.3f, att);
            TrailerStage.SpawnLoose("cavalry", P1, hp + new Vector3(8f, 0f, -9f), 0f, 1, 3, 2.4f, 0.3f, att);
            if (house != null) house.TakeDamage(Mathf.RoundToInt(house.MaxHp * 0.55f), P1);
            if (house2 != null) house2.TakeDamage(Mathf.RoundToInt(house2.MaxHp * 0.35f), P1);
            TrailerStage.AttackBuilding(att, house);
            yield return Seconds(2.5f);
            Pan(hp + new Vector3(2f, 0f, -3f), hp + new Vector3(3f, 0f, -1f), 19f, 16.5f, RecordSeconds);
            yield return Cue();
            yield return At(0.5f);
            Select(att);
            yield return At(4.2f);
            if (house != null && !house.IsDead) house.TakeDamage(house.CurrentHp + 10, P1);
            yield return At(4.8f);
            if (house2 != null) TrailerStage.AttackBuilding(att, house2);
        }

        // ══ G9 a red raid walks at the base: Laya's threat card pops up (needs the gateway) ═════
        IEnumerator G9_Threat()
        {
            GTake(18f);
            var tc = Tc1;
            Bank(520, 380, 260, 180);
            var from = tc + new Vector3(-46f, 0f, 22f);
            var red = new List<Unit>();
            TrailerStage.SpawnLoose("swordsman", P2, from, 100f, 2, 4, 1.6f, 0.3f, red);
            TrailerStage.SpawnLoose("spearman", P2, from + new Vector3(-4f, 0f, 3f), 100f, 1, 4, 1.6f, 0.3f, red);
            TrailerStage.SetStance(red, UnitStance.Passive);
            yield return Seconds(0.5f);
            Pan(tc + new Vector3(-12f, 0f, 6f), tc + new Vector3(-18f, 0f, 9f), 32f, 32f, RecordSeconds);
            yield return Cue();
            SuppressThreat(false);
            TrailerStage.MoveFormation(P2, red, tc + new Vector3(-12f, 0f, 8f), 100f);
            float t0 = TimelineTime;
            var panel = UnityEngine.Object.FindAnyObjectByType<Emberfront.UI.AiCommander.AiCommanderPanel>();
            while (TimelineTime < RecordSeconds)
            {
                if (panel != null && TrailerStage.GetField(panel, "_threatHeader") is string h) { Note = "threat: " + h + " t=" + TimelineTime.ToString("0.0"); break; }
                yield return null;
            }
            yield return At(TimelineTime + 1.3f);
            if (panel != null && !(TrailerStage.GetField(panel, "_open") is bool o && o)) TrailerStage.Call(panel, "Toggle");
        }

        // ══ G10 Esc: in-game menu over the paused match ════════════════════════════════════════
        IEnumerator G10_EscMenu()
        {
            GTake(5f);
            var tc = Tc1;
            Cam.Hold(Rts(tc + new Vector3(0f, 0f, 4f), 30f));
            yield return Cue();
            yield return At(1.0f);
            var menu = UnityEngine.Object.FindAnyObjectByType<Emberfront.UI.Menu.InGameMenu>();
            if (menu != null) TrailerStage.Call(menu, "Open"); else Note = "no in-game menu";
        }

        /// <summary>Closes the Esc menu after G10 (call outside a take).</summary>
        public static string CloseEscMenu()
        {
            var menu = UnityEngine.Object.FindAnyObjectByType<Emberfront.UI.Menu.InGameMenu>();
            if (menu != null) TrailerStage.Call(menu, "Close");
            Time.timeScale = 1f;
            return "closed";
        }

        // ══ G11 victory: the red Town Center falls, ZAFER screen ═══════════════════════════════
        IEnumerator G11_Victory()
        {
            GTake(11f);
            var tcB = Find(P2, "town_center");
            Vector3 tp = tcB != null ? tcB.transform.position : G(103f, 337f);
            TrailerStage.ClearUnits(tp, 22f);
            if (tcB != null) tcB.TakeDamage(Mathf.RoundToInt(tcB.MaxHp * 0.8f), P1);
            var att = new List<Unit>();
            TrailerStage.SpawnLoose("swordsman", P1, tp + new Vector3(10f, 0f, -14f), 330f, 2, 6, 1.5f, 0.3f, att);
            TrailerStage.SpawnLoose("cavalry", P1, tp + new Vector3(-10f, 0f, -14f), 20f, 1, 4, 2.4f, 0.3f, att);
            TrailerStage.AttackBuilding(att, tcB);
            yield return Seconds(2f);
            Pan(tp + new Vector3(0f, 0f, -2f), tp + new Vector3(1f, 0f, 0f), 25f, 23f, RecordSeconds);
            Select(att);
            yield return Cue();
            yield return At(4.6f);
            if (tcB != null && !tcB.IsDead) tcB.TakeDamage(tcB.CurrentHp + 10, P1);
            yield return At(5.4f);
            var mc = MatchController.Instance;
            Note = mc != null ? $"over={mc.IsOver} winner={mc.Winner} reason={mc.EndReason}" : "no match";
        }
    }
}
