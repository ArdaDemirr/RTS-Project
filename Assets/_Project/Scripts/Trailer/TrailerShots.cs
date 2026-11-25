using System;
using System.Collections;
using System.Collections.Generic;
using Emberfront.Core;
using Emberfront.Gameplay;
using UnityEngine;
using Pose = Emberfront.Trailer.CinematicCamera.Pose;

namespace Emberfront.Trailer
{
    /// <summary>
    /// Shot scripts S1..S8 (see .orchestrate/state.md "Trailer"). Each: setup (spawn + pre-roll) -> Cue() -> timeline.
    /// Map facts (map_childroom): terrain 384x384 at origin, P1 TC (175,41), P2 TC (103,337), open field ~(170,190).
    /// </summary>
    public partial class TrailerDirector
    {
        const PlayerSlot P1 = PlayerSlot.P1, P2 = PlayerSlot.P2;

        void RegisterShots()
        {
            _shots = new Dictionary<string, ShotScript>
            {
                { "scout", Scout },
                { "S1", S1_CavalryCharge },
                { "S2", S2_CraneReveal },
                { "S3", S3_Economy },
                { "S4", S4_Army },
                { "S5", S5_AiCommander },
                { "S6", S6_Battle },
                { "S7", S7_Wonder },
                { "S8", S8_BeautyPlate },
            };
        }

        /// <summary>The tree nearest pref that sits on a forest edge (open ground 8 m out on its open side).</summary>
        static ResourceNode EdgeTree(Vector3 pref, ResourceType type)
        {
            ResourceNode best = null; float bd = float.MaxValue;
            foreach (var n in ResourceNode.AllNodes)
            {
                if (n == null || n.ResourceType != type || n.IsDepleted || n.GetComponent<Unit>() != null) continue;
                var p = n.transform.position;
                float d = (p - pref).sqrMagnitude;
                if (d >= bd || d > 60f * 60f) continue;
                var open = TrailerStage.AwayFromForest(p);
                if (!TrailerStage.IsClear(p + open * 8f, 5f)) continue;
                best = n; bd = d;
            }
            return best;
        }

        static Vector3 G(float x, float z, float up = 0f) { var p = TrailerStage.Ground(new Vector3(x, 0f, z)); p.y += up; return p; }

        IEnumerator Scout()
        {
            RecordSeconds = 2f;
            Cam.Hold(new Pose(new Vector3(192f, 380f, -330f), new Vector3(192f, 0f, 192f), 40f));
            yield return Cue();
        }

        // ── common presentation ───────────────────────────────────────────
        void Cinematic(float lightYaw = 300f, float lightPitch = 26f)
        {
            HideHud = true; HideWorldUi = true; RevealMap = true;
            TrailerStage.GoldenLight(lightYaw, lightPitch);
            MuteMusic();
        }

        static void MuteMusic()
        {
            var ms = MusicService.Instance;
            if (ms == null) return;
            foreach (var a in ms.GetComponents<AudioSource>()) { a.Stop(); a.volume = 0f; }
            ms.enabled = false;
        }

        /// <summary>Drives a construction site's progress from a to b over seconds (visual stages follow).</summary>
        IEnumerator DriveSite(Building b, float a, float bTo, float seconds)
        {
            var site = b != null ? b.Site : null;
            if (site == null) yield break;
            TrailerStage.SetField(site, "buildTime", 1e6f);
            site.RequireWorkers = false;
            float t = 0f;
            while (t < seconds && site != null && !site.IsComplete)
            {
                t += CinematicCamera.Dt;
                TrailerStage.SetField(site, "currentProgress", Mathf.Lerp(a, bTo, Mathf.Clamp01(t / seconds)));
                yield return null;
            }
            if (site != null && !site.IsComplete && bTo >= 1f) site.InstantComplete();
        }

        static void SetProgress(Building b, float p)
        {
            var site = b != null ? b.Site : null;
            if (site == null) return;
            TrailerStage.SetField(site, "buildTime", 1e6f);
            site.RequireWorkers = false;
            TrailerStage.SetField(site, "currentProgress", p);
        }

        /// <summary>Fast training: enqueue count units and shrink each item's train time.</summary>
        static void TrainFast(Building b, string unitId, int count, float secondsEach)
        {
            var q = b != null ? b.GetComponent<ProductionQueue>() : null;
            if (q == null) return;
            for (int i = 0; i < count; i++) q.Enqueue(unitId);
            foreach (var item in q.Queue) { item.TotalTime = secondsEach; item.RemainingTime = Mathf.Min(item.RemainingTime, secondsEach); }
        }

        // ══ S1 hook: low tracking shot of a cavalry charge into the enemy line ══════════════════════
        IEnumerator S1_CavalryCharge()
        {
            RecordSeconds = 8f;
            Cinematic(lightYaw: 250f, lightPitch: 22f);
            var riders = new List<Unit>();
            TrailerStage.SpawnBlock("cavalry", P1, G(170f, 146f), 0f, 3, 6, 2.6f, riders);
            var line = new List<Unit>();
            TrailerStage.SpawnBlock("spearman", P2, G(170f, 184f), 180f, 1, 10, 1.6f, line);
            TrailerStage.SpawnBlock("swordsman", P2, G(170f, 186.5f), 180f, 1, 10, 1.6f, line);
            TrailerStage.SpawnBlock("archer", P2, G(170f, 190f), 180f, 1, 8, 1.8f, line);
            TrailerStage.SetStance(line, UnitStance.StandGround);
            TrailerStage.SetStance(riders, UnitStance.Passive);   // no early auto-aggro before the charge order
            yield return Seconds(2f);

            Func<Vector3> center = () => TrailerStage.Centroid(riders, G(170f, 150f));
            Cam.SetDepthOfField(() => Cam.DistanceTo(center()), 2.8f, 50f);
            Cam.Play(Cam.Follow(center,
                n => Vector3.Lerp(new Vector3(-10f, 1.3f, 11f), new Vector3(-12.5f, 2.0f, 2.5f), CinematicCamera.Smooth(n)),
                n => Vector3.Lerp(new Vector3(0f, 1.2f, 3f), new Vector3(2f, 1.2f, 7f), CinematicCamera.Smooth(n)),
                n => Mathf.Lerp(48f, 42f, n), 0.25f), RecordSeconds + 2f);

            yield return Cue();
            TrailerStage.SetStance(riders, UnitStance.Aggressive);
            TrailerStage.AttackNearest(riders, line);
            yield return At(0.6f);
            TrailerStage.SetStance(line, UnitStance.Aggressive);
        }

        // ══ S2 reveal: crane up from one soldier to the whole tabletop in the room ══════════════════
        IEnumerator S2_CraneReveal()
        {
            RecordSeconds = 10f;
            Cinematic(lightYaw: 300f, lightPitch: 30f);
            var hero = TrailerStage.SpawnUnit("swordsman", P1, G(176f, 62f), 200f);
            var squad = new List<Unit>();
            TrailerStage.SpawnBlock("spearman", P1, G(168f, 66f), 200f, 2, 4, 1.8f, squad);
            TrailerStage.SpawnBlock("archer", P1, G(184f, 66f), 200f, 2, 3, 1.8f, squad);
            // workers busy in the background
            foreach (var w in Unit.Active)
                if (w != null && w.Owner == P1 && w.Role == UnitRole.Worker)
                    TrailerStage.Gather(w, TrailerStage.NearestNode(w.transform.position, ResourceType.Wood, 80f));
            yield return Seconds(2f);

            var h = hero.transform.position;
            var keys = new List<Pose>
            {
                new Pose(h + new Vector3(-0.9f, 1.3f, -2.6f), h + new Vector3(0f, 1.1f, 0f), 40f),
                new Pose(h + new Vector3(-5f, 6f, -12f), h + new Vector3(0f, 1f, 6f), 42f),
                new Pose(h + new Vector3(-20f, 45f, -95f), new Vector3(185f, 0f, 120f), 45f),
                new Pose(new Vector3(192f, 300f, -285f), new Vector3(192f, -20f, 175f), 45f),
            };
            Cam.SetDepthOfField(() => Mathf.Max(3f, Vector3.Distance(Cam.transform.position, Vector3.Lerp(h, new Vector3(192f, 0f, 180f), Cam.Progress * Cam.Progress))), 4f, 50f);
            Cam.Play(CinematicCamera.Spline(keys, n => CinematicCamera.EaseInOut(Mathf.Clamp01(n * 1.05f))), RecordSeconds);
            yield return Cue();
        }

        // ══ S3 economy montage: 4 takes x 4 s (chopping, farm stages, construction finishing, market) ═
        IEnumerator S3_Economy()
        {
            RecordSeconds = 16f;
            Cinematic(lightYaw: 290f, lightPitch: 28f);

            // a) lumberjacks at an edge tree of the forest east of the P1 town centre (camera on the open side)
            var lumber = new List<Unit>();
            var wood = EdgeTree(G(196f, 50f), ResourceType.Wood);
            Vector3 woodPos = wood != null ? wood.transform.position : G(196f, 50f);
            Vector3 open = TrailerStage.AwayFromForest(woodPos);
            Vector3 side = Vector3.Cross(Vector3.up, open);
            for (int i = 0; i < 5; i++)
            {
                var w = TrailerStage.SpawnUnit("worker", P1, woodPos + open * 3f + side * (-3f + i * 1.5f), 0f);
                lumber.Add(w);
                TrailerStage.Gather(w, TrailerStage.NearestNode(w.transform.position, ResourceType.Wood, 12f));
            }

            // b) a farm site with builders (stages driven over 4 s)
            var farmPos = TrailerStage.ClearSpot(G(150f, 78f), 7f);
            var farmers = TrailerStage.SpawnBlock("worker", P1, farmPos + new Vector3(0f, 0f, -4.5f), 0f, 1, 3, 1.6f);
            Building farm = null;

            // c) barracks + house sites already well along, finishing on camera
            var barPos = TrailerStage.ClearSpot(G(140f, 60f), 13f);
            var builders = TrailerStage.SpawnBlock("worker", P1, barPos + new Vector3(0f, 0f, -4.5f), 0f, 1, 4, 1.4f);
            var barracks = TrailerStage.SpawnSite("barracks", P1, barPos, 180f, builders);
            var hb = TrailerStage.SpawnBlock("worker", P1, barPos + new Vector3(10f, 0f, -3f), 0f, 1, 2, 1.4f);
            var house = TrailerStage.SpawnSite("house", P1, barPos + new Vector3(10f, 0f, 1f), 180f, hb);
            SetProgress(barracks, 0.35f);
            SetProgress(house, 0.5f);

            // d) market with traffic
            var mPos = TrailerStage.ClearSpot(G(205f, 22f), 7f);
            var market = TrailerStage.SpawnBuilding("market", P1, mPos, 200f);
            var walkers = TrailerStage.SpawnBlock("worker", P1, mPos + new Vector3(-9f, 0f, -6f), 90f, 2, 2, 1.5f);

            yield return Seconds(5f);   // lumberjacks walk in and start chopping

            Vector3 wf = woodPos + open * 2.5f;
            Pose A0 = new Pose(wf + open * 11f + side * 3f + Vector3.up * 4.5f, wf + Vector3.up * 1.0f, 40f);
            Pose A1 = new Pose(wf + open * 8.5f + side * 1.5f + Vector3.up * 3.6f, wf + Vector3.up * 1.1f, 38f);
            Cam.SetDepthOfField(() => Cam.DistanceTo(wf), 4f, 50f);
            Cam.Play(CinematicCamera.Dolly(A0, A1, CinematicCamera.Smooth), 4f);
            yield return Cue();

            // farm site appears just before the cut
            yield return At(3.0f);
            farm = TrailerStage.SpawnSite("farm", P1, farmPos, 0f, farmers);
            SetProgress(farm, 0.02f);
            yield return At(4.0f);
            Cam.SetDepthOfField(() => Cam.DistanceTo(farmPos), 4f, 45f);
            Cam.Play(CinematicCamera.Orbit(() => farmPos, -150f, -120f, 13f, 11f, 8f, 7f, 40f, new Vector3(0f, 0.5f, 0f), CinematicCamera.Smooth), 4f);
            Run(DriveSite(farm, 0.05f, 1f, 3.6f));

            yield return At(8.0f);
            var bc = barPos + new Vector3(5f, 0f, 0f);
            Cam.SetDepthOfField(() => Cam.DistanceTo(bc), 4f, 45f);
            Cam.Play(CinematicCamera.Dolly(new Pose(bc + new Vector3(-14f, 6f, 16f), bc + new Vector3(0f, 1.5f, 0f), 42f),
                                           new Pose(bc + new Vector3(-9f, 5f, 13f), bc + new Vector3(0f, 1.8f, 0f), 42f), CinematicCamera.Smooth), 4f);
            Run(DriveSite(barracks, 0.55f, 1f, 2.6f));
            Run(DriveSite(house, 0.6f, 1f, 2.0f));

            yield return At(12.0f);
            Cam.SetDepthOfField(() => Cam.DistanceTo(mPos), 4f, 45f);
            Cam.Play(CinematicCamera.Orbit(() => mPos, 160f, 205f, 17f, 15f, 7f, 6f, 40f, new Vector3(0f, 2f, 0f), CinematicCamera.Smooth), 4.5f);
            TrailerStage.MoveEach(walkers, new Vector3(18f, 0f, 10f));
        }

        // ══ S4 army: wall rising + gate opening for a column, barracks producing, formation march ═══
        IEnumerator S4_Army()
        {
            RecordSeconds = 14f;
            Cinematic(lightYaw: 285f, lightPitch: 27f);

            // a) wall line across x at z=118, gate in the middle (x=200). Wall pieces rise in sequence.
            var wc = TrailerStage.ClearSpot(G(200f, 118f), 18f, 50f);
            float wx = wc.x, wz = wc.z;
            var gate = TrailerStage.SpawnBuilding("wall_door", P1, G(wx, wz), 0f);
            var walls = new List<Building>();
            foreach (float dx in new[] { -7f, 7f, -13f, 13f, -19f, 19f, -25f, 25f })
            {
                var w = TrailerStage.SpawnSite("wall", P1, G(wx + dx, wz), 0f, new List<Unit>());
                SetProgress(w, 0.0f);
                walls.Add(w);
            }
            var column = new List<Unit>();
            TrailerStage.SpawnBlock("spearman", P1, G(wx, wz - 14f), 0f, 4, 2, 1.7f, column);
            TrailerStage.SpawnBlock("cavalry", P1, G(wx, wz - 22f), 0f, 2, 2, 2.4f, column);
            // make sure no stray builder gets pulled in
            foreach (var w in walls) if (w != null && w.Site != null) w.Site.RequireWorkers = false;

            // b) barracks producing, rally to the side
            var bPos = TrailerStage.ClearSpot(G(150f, 120f), 16f, 60f);
            var barracks = TrailerStage.SpawnBuilding("barracks", P1, bPos, 180f);
            var rp = barracks != null ? barracks.GetComponent<RallyPoint>() : null;
            if (rp != null) rp.SetRallyPoint(bPos + new Vector3(0f, 0f, -14f));

            // c) mixed army for the formation march
            var army = new List<Unit>();
            var aStart = TrailerStage.ClearSpot(G(215f, 175f), 24f, 60f);
            TrailerStage.SpawnBlock("cavalry", P1, aStart + new Vector3(0f, 0f, 9f), 0f, 1, 8, 2.4f, army);
            TrailerStage.SpawnBlock("swordsman", P1, aStart + new Vector3(0f, 0f, 5f), 0f, 2, 10, 1.6f, army);
            TrailerStage.SpawnBlock("spearman", P1, aStart + new Vector3(0f, 0f, 1f), 0f, 2, 10, 1.6f, army);
            TrailerStage.SpawnBlock("archer", P1, aStart + new Vector3(0f, 0f, -3f), 0f, 2, 10, 1.6f, army);
            yield return Seconds(1.5f);

            var gp = G(wx, wz);
            Cam.SetDepthOfField(() => Cam.DistanceTo(gp), 5f, 45f);
            Cam.Play(CinematicCamera.Dolly(new Pose(gp + new Vector3(-24f, 11f, -24f), gp + new Vector3(0f, 1f, 0f), 42f),
                                           new Pose(gp + new Vector3(-13f, 4.5f, -15f), gp + new Vector3(0f, 1.8f, 2f), 42f)), 5f);
            yield return Cue();
            for (int i = 0; i < walls.Count; i++) Run(DriveSite(walls[i], 0f, 1f, 0.9f + i * 0.12f));
            yield return At(1.2f);
            TrailerStage.MoveFormation(P1, column, G(wx, wz + 20f), 0f, MilitaryFormation.Line);

            // b) 5-9 s barracks pumping out units
            yield return At(4.7f);
            TrailerStage.MoveFormation(P1, army, aStart + new Vector3(0f, 0f, 45f), 0f, MilitaryFormation.Default);
            TrainFast(barracks, "spearman", 6, 0.65f);
            yield return At(5.0f);
            var bc = bPos + new Vector3(0f, 0f, -6f);
            Cam.SetDepthOfField(() => Cam.DistanceTo(bc), 5f, 45f);
            Cam.Play(CinematicCamera.Orbit(() => bc, 175f, 150f, 17f, 15f, 6f, 5f, 42f, new Vector3(0f, 1.5f, 0f), CinematicCamera.Smooth), 4f);

            // c) 9-14 s formation march, camera tracking in front-diagonal
            yield return At(9.0f);
            Func<Vector3> ac = () => TrailerStage.Centroid(army, aStart);
            Cam.SetDepthOfField(() => Cam.DistanceTo(ac()), 5f, 45f);
            Cam.Play(Cam.Follow(ac,
                n => Vector3.Lerp(new Vector3(13f, 3.5f, 15f), new Vector3(5f, 2.6f, 16f), n),
                n => new Vector3(-1f, 0.8f, 3f), n => 46f, 0.4f), 5.5f);
        }

        // ══ S5 AI Commander: HUD, K panel, Turkish question, Laya instant card, LLM detail, T teach ══
        IEnumerator S5_AiCommander()
        {
            RecordSeconds = 18f;
            TrailerStage.GoldenLight(295f, 30f);
            MuteMusic();
            HideHud = false; HideWorldUi = false; RevealMap = true;

            // a believable mid-game base: buildings + army at home, enemy army gone
            TrailerStage.SpawnBuilding("barracks", P1, G(155f, 58f), 180f);
            TrailerStage.SpawnBuilding("house", P1, G(160f, 25f), 180f);
            TrailerStage.SpawnBuilding("house", P1, G(152f, 30f), 180f);
            TrailerStage.SpawnBuilding("market", P1, G(196f, 24f), 200f);
            var army = new List<Unit>();
            TrailerStage.SpawnBlock("swordsman", P1, G(180f, 66f), 180f, 2, 6, 1.6f, army);
            TrailerStage.SpawnBlock("archer", P1, G(180f, 70f), 180f, 1, 6, 1.6f, army);
            foreach (var w in Unit.Active)
                if (w != null && w.Owner == P1 && w.Role == UnitRole.Worker)
                    TrailerStage.Gather(w, TrailerStage.NearestNode(w.transform.position, ResourceType.Wood, 80f));
            yield return Seconds(1.5f);

            var focus = G(176f, 52f);
            Cam.SetDepthOfField(null);
            Cam.Play(CinematicCamera.Dolly(new Pose(focus + new Vector3(0f, 30f, -24f), focus, 55f),
                                           new Pose(focus + new Vector3(2f, 28f, -22f), focus, 55f), CinematicCamera.Smooth), RecordSeconds);

            var panel = UnityEngine.Object.FindAnyObjectByType<Emberfront.UI.AiCommander.AiCommanderPanel>();
            if (panel == null) Note = "no AI panel";
            yield return Cue();
            if (panel == null) yield break;

            yield return At(0.6f);
            TrailerStage.Call(panel, "Toggle");
            var input = TrailerStage.GetField(panel, "_input") as TMPro.TMP_InputField;
            const string q = "Düşman ordusu yok oldu, şimdi ne yapmalıyım?";
            yield return At(1.2f);
            for (int i = 1; i <= q.Length; i++)
            {
                if (input != null) { input.text = q.Substring(0, i); input.caretPosition = i; }
                yield return At(1.2f + i * 0.045f);
            }
            yield return At(3.4f);
            TrailerStage.Call(panel, "OnSend");
            yield return At(10.6f);
            TrailerStage.Call(panel, "ToggleTeach");
            yield return At(12.6f);
            TrailerStage.Call(panel, "CycleHead", 2);
            yield return At(13.6f);
            TrailerStage.Call(panel, "CycleHead", 0);
        }

        // ══ S6 epic battle: clash, archer volleys, tower fire, burning + collapsing house, worker raid ═
        IEnumerator S6_Battle()
        {
            RecordSeconds = 22f;
            Cinematic(lightYaw: 255f, lightPitch: 24f);
            var bc0 = TrailerStage.ClearSpot(G(170f, 190f), 30f, 50f);
            float cx = bc0.x, cz = bc0.z;

            var blue = new List<Unit>(); var blueArchers = new List<Unit>(); var blueCav = new List<Unit>();
            TrailerStage.SpawnBlock("swordsman", P1, G(cx, cz - 15f), 0f, 2, 12, 1.6f, blue);
            TrailerStage.SpawnBlock("spearman", P1, G(cx, cz - 18.5f), 0f, 1, 12, 1.6f, blue);
            TrailerStage.SpawnBlock("archer", P1, G(cx, cz - 23f), 0f, 2, 12, 1.6f, blueArchers);
            TrailerStage.SpawnBlock("cavalry", P1, G(cx - 24f, cz - 15f), 20f, 2, 4, 2.4f, blueCav);

            var red = new List<Unit>(); var redArchers = new List<Unit>();
            TrailerStage.SpawnBlock("swordsman", P2, G(cx, cz + 15f), 180f, 2, 12, 1.6f, red);
            TrailerStage.SpawnBlock("spearman", P2, G(cx, cz + 18.5f), 180f, 1, 12, 1.6f, red);
            TrailerStage.SpawnBlock("archer", P2, G(cx, cz + 23f), 180f, 2, 12, 1.6f, redArchers);

            // red tower near the front + a red house that will burn; red workers chopping off to the east (raid target)
            var tower = TrailerStage.SpawnBuilding("watch_tower", P2, G(cx - 2f, cz + 27f), 180f);
            var house = TrailerStage.SpawnBuilding("house", P2, G(cx - 13f, cz + 22f), 120f);
            var redWorkers = new List<Unit>();
            var raidSpot = G(cx + 62f, cz + 8f);
            var tree = TrailerStage.NearestNode(raidSpot, ResourceType.Wood, 40f);
            if (tree != null) raidSpot = tree.transform.position;
            for (int i = 0; i < 6; i++)
            {
                var w = TrailerStage.SpawnUnit("worker", P2, raidSpot + new Vector3(-6f + i * 1.4f, 0f, -6f), 0f);
                redWorkers.Add(w);
                TrailerStage.Gather(w, TrailerStage.NearestNode(w.transform.position, ResourceType.Wood, 30f));
            }
            var raiders = new List<Unit>();
            TrailerStage.SpawnBlock("horse_archer", P1, raidSpot + new Vector3(-10f, 0f, -34f), 20f, 2, 3, 2.4f, raiders);

            var all = new List<Unit>(); all.AddRange(blue); all.AddRange(blueArchers); all.AddRange(blueCav); all.AddRange(red); all.AddRange(redArchers); all.AddRange(raiders);
            TrailerStage.SetStance(all, UnitStance.StandGround);
            yield return Seconds(3f);

            // a) 0-7.5 s: wide low crane over the blue line as both armies charge
            var mid = G(cx, cz);
            Cam.SetDepthOfField(() => Cam.DistanceTo(mid) * 0.8f, 5.6f, 40f);
            Cam.Play(CinematicCamera.Spline(new List<Pose>
            {
                new Pose(G(cx - 14f, cz - 38f, 2.2f), G(cx, cz - 10f, 1f), 50f),
                new Pose(G(cx - 18f, cz - 30f, 9f), G(cx, cz, 1f), 48f),
                new Pose(G(cx - 30f, cz - 22f, 22f), G(cx + 2f, cz + 4f, 0f), 46f),
            }, CinematicCamera.Smooth), 7.5f);
            yield return Cue();
            TrailerStage.SetStance(all, UnitStance.Aggressive);
            TrailerStage.SetStance(raiders, UnitStance.StandGround);
            TrailerStage.MoveFormation(P1, blue, G(cx, cz - 2f), 0f, MilitaryFormation.Line);
            TrailerStage.MoveFormation(P2, red, G(cx, cz + 2f), 180f, MilitaryFormation.Line);
            yield return At(1.2f);
            TrailerStage.AttackNearest(blueArchers, red);
            TrailerStage.AttackNearest(redArchers, blue);
            yield return At(3.0f);
            TrailerStage.AttackNearest(blue, red);
            TrailerStage.AttackNearest(red, blue);
            TrailerStage.AttackNearest(blueCav, redArchers);

            // b) 7.5-14.5 s: tower fires at the blue flank, the house catches fire
            yield return At(7.5f);
            TrailerStage.AttackBuilding(blueCav, house);
            if (house != null) house.TakeDamage(Mathf.RoundToInt(house.MaxHp * 0.55f), P1);
            var hp = house != null ? house.transform.position : mid;
            var tp = tower != null ? tower.transform.position : mid;
            var bm = Vector3.Lerp(hp, tp, 0.5f);
            Cam.SetDepthOfField(() => Cam.DistanceTo(hp), 5.6f, 40f);
            Cam.Play(CinematicCamera.Dolly(new Pose(hp + new Vector3(-17f, 5f, -5f), Vector3.Lerp(hp, tp, 0.3f) + new Vector3(0f, 2f, 0f), 46f),
                                           new Pose(hp + new Vector3(-14f, 3.5f, 5f), Vector3.Lerp(hp, tp, 0.45f) + new Vector3(0f, 2.5f, 0f), 46f)), 7f);
            yield return At(10.5f);
            if (house != null && !house.IsDead) house.TakeDamage(Mathf.RoundToInt(house.MaxHp * 0.2f), P1);

            // c) 14.5-22 s: house collapses in the background while horse archers raid the woodcutters
            yield return At(12.0f);
            TrailerStage.SetStance(raiders, UnitStance.Aggressive);
            TrailerStage.AttackNearest(raiders, redWorkers);
            yield return At(13.6f);
            if (house != null && !house.IsDead) house.TakeDamage(house.CurrentHp + 10, P1);
            yield return At(14.5f);
            Func<Vector3> rc = () => TrailerStage.Centroid(raiders, raidSpot);
            Cam.SetDepthOfField(() => Cam.DistanceTo(rc()), 4f, 45f);
            Cam.Play(Cam.Follow(rc, n => Vector3.Lerp(new Vector3(-12f, 3f, -4f), new Vector3(-11f, 4f, 8f), n),
                                n => new Vector3(4f, 0.8f, 6f), n => 45f, 0.4f), 7.5f);
        }

        // ══ S7 wonder: completed Wonder, countdown in the HUD, fast-forward to the ZAFER screen ═══════
        IEnumerator S7_Wonder()
        {
            RecordSeconds = 10f;
            TrailerStage.GoldenLight(280f, 24f);
            MuteMusic();
            HideHud = false; HideWorldUi = true; RevealMap = true;
            var wp = TrailerStage.ClearSpot(G(140f, 75f), 12f, 50f);
            var wonder = TrailerStage.SpawnBuilding("wonder", P1, wp, 200f);
            if (wonder == null) Note = "no wonder";
            TrailerStage.SpawnBlock("spearman", P1, wp + new Vector3(0f, 0f, -11f), 180f, 1, 8, 1.6f);
            yield return Seconds(1.5f);
            Cam.SetDepthOfField(() => Cam.DistanceTo(wp), 6f, 40f);
            Cam.Play(CinematicCamera.Orbit(() => wp, 160f, 215f, 34f, 28f, 14f, 11f, 44f, new Vector3(0f, 5f, 0f), CinematicCamera.Smooth), 6.5f);
            yield return Cue();
            yield return At(2.2f);
            // fast-forward the remaining countdown (~57 s) into ~4 s of screen time
            float ff = 0f;
            while (MatchController.Instance != null && !MatchController.Instance.IsOver && TimelineTime < 9.5f)
            {
                ff = Mathf.Min(16f, ff + CinematicCamera.Dt * 10f);
                Time.timeScale = Mathf.Max(1f, ff);
                yield return null;
            }
            Note = MatchController.Instance != null ? "over=" + MatchController.Instance.IsOver + " winner=" + MatchController.Instance.Winner : "no match";
        }

        // ══ S8 plate: slow beauty orbit of the P1 base at sunset (background for the end card) ══════
        IEnumerator S8_BeautyPlate()
        {
            RecordSeconds = 7f;
            Cinematic(lightYaw: 275f, lightPitch: 12f);
            TrailerStage.GoldenLight(275f, 12f, 2.6f, new Color(1f, 0.62f, 0.38f));
            var tc = G(175f, 41f);
            void B(string id, float dx, float dz, float yaw, float r) => TrailerStage.SpawnBuilding(id, P1, TrailerStage.ClearSpot(tc + new Vector3(dx, 0f, dz), r, 14f), yaw);
            B("barracks", -15f, 12f, 160f, 5f);
            B("house", -12f, -6f, 180f, 3f);
            B("house", -18f, -1f, 170f, 3f);
            B("house", -9f, -13f, 190f, 3f);
            B("market", 14f, -10f, 210f, 4f);
            B("watch_tower", 10f, 13f, 180f, 2.5f);
            B("farm", -4f, 17f, 0f, 4f);
            B("farm", 4f, 21f, 0f, 4f);
            B("lumber_camp", 16f, 6f, 220f, 4f);
            TrailerStage.SpawnBlock("spearman", P1, TrailerStage.ClearSpot(tc + new Vector3(3f, 0f, -12f), 6f, 12f), 180f, 2, 6, 1.6f);
            TrailerStage.SpawnBlock("cavalry", P1, TrailerStage.ClearSpot(tc + new Vector3(-6f, 0f, -18f), 5f, 12f), 160f, 1, 4, 2.4f);
            foreach (var w in Unit.Active)
                if (w != null && w.Owner == P1 && w.Role == UnitRole.Worker)
                    TrailerStage.Gather(w, TrailerStage.NearestNode(w.transform.position, ResourceType.Wood, 80f));
            yield return Seconds(2f);
            Cam.SetDepthOfField(() => Cam.DistanceTo(tc), 8f, 35f);
            Cam.Play(CinematicCamera.Orbit(() => tc, 150f, 182f, 40f, 37f, 17f, 15f, 44f, new Vector3(0f, 2f, 0f), n => n), 7f);
            yield return Cue();
        }
    }
}
