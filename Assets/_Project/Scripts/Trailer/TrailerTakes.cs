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
    /// Trailer v2 takes (storyboard_v2.md): C1-C2 cold open, E1-E6 economy, A1-A5 armies, W1-W4 walls/siege,
    /// I1-I3 AI commander (TrailerTakesAi.cs), B1-B9 battle, V1-V3 wonder, P1 end plate. Every take: cinematic look
    /// volume (ACES, bloom, warm grade, vignette, grain, Bokeh DoF), X-ray silhouettes off, no HUD / world UI / fog.
    /// Map (map_childroom): flat terrain 384x384 at origin, P1 TC (175,41), P2 TC (103,337), field ~(170,190).
    /// </summary>
    public partial class TrailerDirector
    {
        void RegisterTakes()
        {
            void T(string id, ShotScript s) => _shots[id] = s;
            T("C1", C1_LoneSoldier); T("C2", C2_RedHorizon);
            T("E1", E1_Woodcutters); T("E2", E2_Miners); T("E3", E3_FarmTimelapse); T("E4", E4_TownRising); T("E5", E5_Market); T("E6", E6_Hunt);
            T("A1", A1_BarracksStream); T("A2", A2_StableGallop); T("A3", A3_ArmyMarch); T("A4", A4_ArcherRows); T("A5", A5_CavalryColumn);
            T("W1", W1_WallsRising); T("W2", W2_GatePass); T("W3", W3_Tension); T("W4", W4_Garrison);
            T("I1", I1_AskLaya); T("I2", I2_Apply); T("I3", I3_Teach);
            T("B1", B1_Clash); T("B2", B2_CavalryImpact); T("B3", B3_Volley); T("B4", B4_TowerFire); T("B5", B5_HouseCollapse);
            T("B6", B6_Raid); T("B7", B7_Melee); T("B8", B8_TcSiege); T("B9", B9_ScaleReveal);
            T("V1", V1_WonderFinish); T("V2", V2_Victory); T("V3", V3_Cheer); T("P1", P1_Plate);
        }

        // ── v2 helpers ──────────────────────────────────────────────────────
        void Take(float seconds, float lightYaw, float lightPitch, float intensity = 2.7f, Color? tint = null)
        {
            RecordSeconds = seconds;
            HideHud = true; HideWorldUi = true; RevealMap = true;
            TrailerStage.GoldenLight(lightYaw, lightPitch, intensity, tint);
            MuteMusic();
        }

        void Focus(Func<Vector3> subject, float aperture, float focal) => Cam.SetDepthOfField(() => Cam.DistanceTo(subject()), aperture, focal);
        void FocusAt(Vector3 subject, float aperture, float focal) => Focus(() => subject, aperture, focal);

        static Func<Vector3> Fix(Vector3 p) => () => p;

        static Vector3 Flat(Vector3 v) { v.y = 0f; return v.sqrMagnitude > 1e-6f ? v.normalized : Vector3.forward; }

        /// <summary>The nearest live unit in the list to p (fallback null).</summary>
        static Unit Nearest(IReadOnlyList<Unit> list, Vector3 p)
        {
            Unit best = null; float bd = float.MaxValue;
            foreach (var u in list) { if (u == null || u.IsDead) continue; float d = (u.transform.position - p).sqrMagnitude; if (d < bd) { bd = d; best = u; } }
            return best;
        }

        static Vector3 PosOr(Unit u, Vector3 fallback) => u != null && !u.IsDead ? u.transform.position : fallback;

        /// <summary>Units of id/owner that appeared since the snapshot (production output).</summary>
        static HashSet<Unit> SnapshotUnits() { var s = new HashSet<Unit>(); foreach (var u in Unit.Active) if (u != null) s.Add(u); return s; }

        static void CollectNew(HashSet<Unit> before, PlayerSlot owner, List<Unit> into)
        {
            foreach (var u in Unit.Active)
                if (u != null && u.Owner == owner && !before.Contains(u)) { before.Add(u); into.Add(u); }
        }

        IEnumerator Collect(HashSet<Unit> before, PlayerSlot owner, List<Unit> into)
        {
            while (this != null) { CollectNew(before, owner, into); yield return null; }
        }

        static List<Unit> Animals(string id, Vector3 c, float r)
        {
            var l = new List<Unit>();
            foreach (var u in Unit.Active)
                if (u != null && !u.IsDead && u.UnitId == id && (u.transform.position - c).sqrMagnitude < r * r) l.Add(u);
            return l;
        }

        static List<ResourceNode> TreesNear(Vector3 p, float r, int max)
        {
            var l = new List<ResourceNode>();
            foreach (var n in ResourceNode.AllNodes)
                if (n != null && n.ResourceType == ResourceType.Wood && !n.IsDepleted && n.GetComponent<Unit>() == null && (n.transform.position - p).sqrMagnitude < r * r) l.Add(n);
            l.Sort((a, b) => (a.transform.position - p).sqrMagnitude.CompareTo((b.transform.position - p).sqrMagnitude));
            if (l.Count > max) l.RemoveRange(max, l.Count - max);
            return l;
        }

        /// <summary>Soft floating dust motes (additive dots) in a box around c: the cold-open atmosphere.</summary>
        static GameObject DustMotes(Vector3 c, Vector3 size, int count, Color color)
        {
            var go = new GameObject("TrailerDust");
            go.transform.position = c;
            var ps = go.AddComponent<ParticleSystem>();
            ps.Stop(true, ParticleSystemStopBehavior.StopEmittingAndClear);
            var main = ps.main;
            main.loop = true; main.prewarm = true; main.duration = 10f;
            main.startLifetime = new ParticleSystem.MinMaxCurve(7f, 11f);
            main.startSpeed = 0f;
            main.startSize = new ParticleSystem.MinMaxCurve(0.035f, 0.1f);
            main.startColor = color;
            main.maxParticles = count;
            main.simulationSpace = ParticleSystemSimulationSpace.World;
            main.useUnscaledTime = true;
            var em = ps.emission; em.rateOverTime = count / 9f;
            var sh = ps.shape; sh.shapeType = ParticleSystemShapeType.Box; sh.scale = size;
            var noise = ps.noise; noise.enabled = true; noise.strength = 0.08f; noise.frequency = 0.25f; noise.scrollSpeed = 0.05f;
            var vel = ps.velocityOverLifetime; vel.enabled = true; vel.space = ParticleSystemSimulationSpace.World;
            vel.x = new ParticleSystem.MinMaxCurve(-0.03f, 0.03f); vel.y = new ParticleSystem.MinMaxCurve(-0.02f, 0.035f); vel.z = new ParticleSystem.MinMaxCurve(-0.03f, 0.03f);
            var col = ps.colorOverLifetime; col.enabled = true;
            var g = new Gradient();
            g.SetKeys(new[] { new GradientColorKey(Color.white, 0f), new GradientColorKey(Color.white, 1f) },
                      new[] { new GradientAlphaKey(0f, 0f), new GradientAlphaKey(1f, 0.25f), new GradientAlphaKey(1f, 0.75f), new GradientAlphaKey(0f, 1f) });
            col.color = g;
            var r = go.GetComponent<ParticleSystemRenderer>();
            var tex = new Texture2D(32, 32, TextureFormat.RGBA32, false);
            for (int y = 0; y < 32; y++) for (int x = 0; x < 32; x++)
            {
                float d = Vector2.Distance(new Vector2(x, y), new Vector2(15.5f, 15.5f)) / 15.5f;
                float a = Mathf.Clamp01(1f - d); a *= a;
                tex.SetPixel(x, y, new Color(1f, 1f, 1f, a));
            }
            tex.Apply();
            var sh2 = Shader.Find("Sprites/Default");
            var mat = new Material(sh2) { mainTexture = tex };
            r.sharedMaterial = mat;
            r.renderMode = ParticleSystemRenderMode.Billboard;
            ps.Play();
            return go;
        }

        // ══ C1 cold open: a lone blue soldier at the table edge, dust in the backlight ═══════════
        IEnumerator C1_LoneSoldier()
        {
            Take(9f, lightYaw: 8f, lightPitch: 9f, intensity: 1.6f, tint: new Color(1f, 0.72f, 0.48f));
            CinematicLook.Apply(exposure: -0.6f, warmth: 0.35f, contrast: 22f, saturation: -10f, vignette: 0.45f);
            var p = G(176f, 3.5f);
            var hero = TrailerStage.SpawnUnit("swordsman", P1, p, 185f);
            TrailerStage.SetStance(new List<Unit> { hero }, UnitStance.Passive);
            DustMotes(p + new Vector3(-1f, 1.6f, 2f), new Vector3(7f, 3.2f, 7f), 380, new Color(1f, 0.85f, 0.62f, 0.85f));
            yield return Seconds(1.5f);
            var head = p + new Vector3(0f, 1.45f, 0f);
            FocusAt(head, 1.6f, 100f);
            Cam.ShakeDeg = 0.05f; Cam.ShakeFreq = 0.4f;
            Cam.Play(CinematicCamera.Dolly(new Pose(p + new Vector3(-3.6f, 1.2f, 6.6f), head + new Vector3(0.3f, 0.0f, -0.5f), 28f),
                                           new Pose(p + new Vector3(-2.0f, 1.35f, 3.1f), head + new Vector3(0.2f, 0f, -0.4f), 26f), CinematicCamera.Smooth), RecordSeconds);
            yield return Cue();
        }

        // ══ C2 a red army on the horizon, backlit, marching slowly towards us ═══════════════════
        IEnumerator C2_RedHorizon()
        {
            Take(8f, lightYaw: 178f, lightPitch: 7f, intensity: 2.6f, tint: new Color(1f, 0.6f, 0.36f));
            CinematicLook.Apply(exposure: 0.9f, warmth: 0.8f, contrast: 22f, saturation: 0f, vignette: 0.4f);
            CinematicLook.Bloom.intensity.value = 0.9f; CinematicLook.Bloom.threshold.value = 0.8f;
            var c = TrailerStage.ClearSpot(G(160f, 300f), 18f, 40f);
            var army = new List<Unit>();
            TrailerStage.SpawnLoose("spearman", P2, c, 180f, 2, 16, 1.7f, 0.25f, army);
            TrailerStage.SpawnLoose("swordsman", P2, c + new Vector3(0f, 0f, 3.4f), 180f, 2, 16, 1.7f, 0.25f, army);
            TrailerStage.SpawnLoose("cavalry", P2, c + new Vector3(-17f, 0f, 2f), 180f, 2, 3, 2.6f, 0.3f, army);
            TrailerStage.SpawnLoose("cavalry", P2, c + new Vector3(17f, 0f, 2f), 180f, 2, 3, 2.6f, 0.3f, army);
            TrailerStage.SetStance(army, UnitStance.Passive);
            yield return Seconds(1.5f);
            var cam0 = c + new Vector3(4f, 0.8f, -78f);
            TrailerStage.ClearUnits(cam0 + new Vector3(0f, 0f, 30f), 40f, includeAnimals: true);
            FocusAt(c + Vector3.up, 4f, 140f);
            Cam.SetDepthOfField(() => Cam.DistanceTo(TrailerStage.Centroid(army, c)), 4f, 140f);
            Cam.Play(CinematicCamera.Dolly(new Pose(cam0, c + new Vector3(0f, 2.6f, 0f), 13f),
                                           new Pose(cam0 + new Vector3(-3f, 0.1f, 3f), c + new Vector3(0f, 2.3f, -6f), 12f), CinematicCamera.Smooth), RecordSeconds);
            Cam.ShakeDeg = 0.04f; Cam.ShakeFreq = 0.3f;
            yield return Cue();
            TrailerStage.MoveFormation(P2, army, c + new Vector3(0f, 0f, -45f), 180f, MilitaryFormation.Line);
            Run(SlowWalk(army, 0.45f));
        }

        /// <summary>Holds units to a slower walk (agent speed scaled) for a menacing advance.</summary>
        IEnumerator SlowWalk(List<Unit> units, float factor)
        {
            yield return null;
            foreach (var u in units)
            {
                var a = u != null ? u.GetComponent<UnityEngine.AI.NavMeshAgent>() : null;
                if (a != null) a.speed *= factor;
            }
        }

        // ══ E1 woodcutters along a forest edge, low lateral dolly ══════════════════════════════════
        IEnumerator E1_Woodcutters()
        {
            Take(8f, lightYaw: 290f, lightPitch: 24f);
            var edge = EdgeTree(G(198f, 52f), ResourceType.Wood);
            Vector3 ep = edge != null ? edge.transform.position : G(198f, 52f);
            Vector3 open = TrailerStage.AwayFromForest(ep);
            Vector3 side = Vector3.Cross(Vector3.up, open).normalized;
            // only trees on the forest edge (open ground in front of them), so the workers stand in the light
            var trees = new List<ResourceNode>();
            foreach (var t in TreesNear(ep, 14f, 30))
                if (TrailerStage.IsClear(t.transform.position + open * 3.5f, 2.2f) && trees.Count < 4) trees.Add(t);
            var workers = new List<Unit>();
            foreach (var t in trees)
            {
                var w = TrailerStage.SpawnUnit("worker", P1, t.transform.position + open * 1.6f, Quaternion.LookRotation(-open).eulerAngles.y);
                if (w == null) continue;
                workers.Add(w);
                TrailerStage.Gather(w, t);
            }
            yield return Seconds(2.2f);
            Vector3 mid = TrailerStage.Centroid(workers, ep + open * 1.5f);
            Func<Vector3> subj = () => { var u = Nearest(workers, Cam.transform.position); return PosOr(u, mid) + Vector3.up; };
            Focus(subj, 2.4f, 85f);
            Cam.ShakeDeg = 0.08f; Cam.ShakeFreq = 0.5f;
            CinematicLook.Apply(exposure: 0.8f);
            Cam.Play(CinematicCamera.Dolly(new Pose(mid + open * 5f - side * 9f + Vector3.up * 1.1f, mid + side * 1f + Vector3.up * 1.3f, 32f),
                                           new Pose(mid + open * 6.5f - side * 5f + Vector3.up * 1.4f, mid + side * 1.5f + Vector3.up * 1.3f, 32f), CinematicCamera.Smooth), RecordSeconds);
            yield return Cue();
        }

        // ══ E2 miners at the gold pile by the town centre, close orbit ═════════════════════════════
        IEnumerator E2_Miners()
        {
            Take(8f, lightYaw: 300f, lightPitch: 26f);
            var gold = TrailerStage.NearestNode(G(151f, 32f), ResourceType.Gold, 20f);
            Vector3 gp = gold != null ? gold.transform.position : G(151f, 32f);
            var miners = new List<Unit>();
            for (int i = 0; i < 5; i++)
            {
                float a = i * 72f * Mathf.Deg2Rad;
                var w = TrailerStage.SpawnUnit("worker", P1, gp + new Vector3(Mathf.Sin(a), 0f, Mathf.Cos(a)) * 3f, 0f);
                if (w == null) continue;
                miners.Add(w);
                TrailerStage.Gather(w, TrailerStage.NearestNode(w.transform.position, ResourceType.Gold, 8f) ?? gold);
            }
            yield return Seconds(5f);
            FocusAt(gp + Vector3.up * 0.8f, 2.4f, 75f);
            Cam.Play(CinematicCamera.Orbit(() => gp, 120f, 175f, 7.5f, 6.5f, 2.6f, 1.9f, 36f, new Vector3(0f, 0.9f, 0f), CinematicCamera.Smooth), RecordSeconds);
            yield return Cue();
        }

        // ══ E3 farm site: build stages in time-lapse, then the farmer at work, top-down rotate ═════
        IEnumerator E3_FarmTimelapse()
        {
            Take(9f, lightYaw: 285f, lightPitch: 32f);
            var fp = TrailerStage.ClearSpot(G(140f, 84f), 8f, 40f);
            var builders = TrailerStage.SpawnBlock("worker", P1, fp + new Vector3(0f, 0f, -5f), 0f, 1, 3, 1.6f);
            var farm = TrailerStage.SpawnSite("farm", P1, fp, 0f, builders);
            SetProgress(farm, 0.01f);
            yield return Seconds(2.5f);
            FocusAt(fp, 4f, 50f);
            Cam.Play(CinematicCamera.Orbit(() => fp, 195f, 240f, 13f, 11f, 11f, 9f, 40f, new Vector3(0f, 0.3f, 0f), n => n), RecordSeconds);
            yield return Cue();
            Run(DriveSite(farm, 0.02f, 1f, 4.2f));
            yield return At(4.2f);
            // after completion the builders farm it (builder auto-farms); add two farmers walking in
            var extra = TrailerStage.SpawnBlock("worker", P1, fp + new Vector3(-8f, 0f, 2f), 90f, 1, 2, 1.4f);
            var field = farm != null ? farm.GetComponentInChildren<ResourceNode>() : null;
            foreach (var w in extra) TrailerStage.Gather(w, field);
            foreach (var w in builders) if (w != null && field != null) TrailerStage.Gather(w, field);
        }

        // ══ E4 a new town centre and houses rising around it, crane up ═══════════════════════════
        IEnumerator E4_TownRising()
        {
            Take(9f, lightYaw: 295f, lightPitch: 26f);
            var c = TrailerStage.ClearSpot(G(232f, 92f), 22f, 60f);
            var builders = TrailerStage.SpawnLoose("worker", P1, c + new Vector3(0f, 0f, -9f), 0f, 1, 6, 1.6f, 0.3f);
            var tc = TrailerStage.SpawnSite("town_center", P1, c, 180f, builders);
            var houses = new List<Building>();
            foreach (var off in new[] { new Vector3(-13f, 0f, 3f), new Vector3(13f, 0f, 2f), new Vector3(-11f, 0f, -10f), new Vector3(12f, 0f, -11f), new Vector3(0f, 0f, 14f) })
            {
                var hb = TrailerStage.SpawnLoose("worker", P1, c + off + new Vector3(0f, 0f, -3.5f), 0f, 1, 2, 1.4f, 0.2f);
                var h = TrailerStage.SpawnSite("house", P1, c + off, 180f + UnityEngine.Random.Range(-15f, 15f), hb);
                houses.Add(h);
                SetProgress(h, 0.02f);
            }
            SetProgress(tc, 0.05f);
            yield return Seconds(2.5f);
            Func<Vector3> look = () => c + Vector3.up * Mathf.Lerp(1.5f, 0f, Cam.Progress);
            Focus(look, 4f, 50f);
            Cam.Play(CinematicCamera.Spline(new List<Pose>
            {
                new Pose(c + new Vector3(-6f, 1.4f, -22f), c + new Vector3(0f, 2.2f, 0f), 40f),
                new Pose(c + new Vector3(-10f, 8f, -26f), c + new Vector3(0f, 1.5f, 0f), 42f),
                new Pose(c + new Vector3(-14f, 22f, -30f), c + new Vector3(0f, 0f, 2f), 44f),
            }, CinematicCamera.Smooth), RecordSeconds);
            yield return Cue();
            Run(DriveSite(tc, 0.05f, 1f, 7.5f));
            for (int i = 0; i < houses.Count; i++) Run(DelayedSite(houses[i], 0.3f + i * 0.55f, 3.2f));
        }

        IEnumerator DelayedSite(Building b, float delay, float seconds)
        {
            float t0 = TimelineTime + delay;
            while (TimelineTime < t0) yield return null;
            yield return DriveSite(b, 0.02f, 1f, seconds);
        }

        // ══ E5 market: workers passing, slow push ══════════════════════════════════════════════════
        IEnumerator E5_Market()
        {
            Take(8f, lightYaw: 285f, lightPitch: 22f);
            var m = TrailerStage.ClearSpot(G(214f, 30f), 9f, 40f);
            TrailerStage.SpawnBuilding("market", P1, m, 200f);
            TrailerStage.SpawnBuilding("house", P1, TrailerStage.ClearSpot(m + new Vector3(-11f, 0f, 6f), 3.5f, 10f), 160f);
            TrailerStage.SpawnBuilding("house", P1, TrailerStage.ClearSpot(m + new Vector3(10f, 0f, 8f), 3.5f, 10f), 230f);
            var w1 = TrailerStage.SpawnLoose("worker", P1, m + new Vector3(-14f, 0f, -6f), 90f, 1, 3, 1.5f, 0.4f);
            var w2 = TrailerStage.SpawnLoose("worker", P1, m + new Vector3(14f, 0f, -8f), 270f, 1, 3, 1.5f, 0.4f);
            yield return Seconds(1.5f);
            var look = m + new Vector3(0f, 2.2f, 0f);
            FocusAt(m + new Vector3(0f, 1f, -5f), 2.8f, 70f);
            Cam.Play(CinematicCamera.Dolly(new Pose(m + new Vector3(-3f, 2.6f, -19f), look, 36f),
                                           new Pose(m + new Vector3(-1.5f, 2.0f, -12.5f), look + new Vector3(0f, 0.3f, 0f), 34f), CinematicCamera.Smooth), RecordSeconds);
            yield return Cue();
            TrailerStage.MoveEach(w1, new Vector3(28f, 0f, -1f));
            yield return At(1.2f);
            TrailerStage.MoveEach(w2, new Vector3(-28f, 0f, 2f));
        }

        // ══ E6 villagers hunting cows, tracking ═════════════════════════════════════════════════════
        IEnumerator E6_Hunt()
        {
            Take(8f, lightYaw: 280f, lightPitch: 22f);
            var cows = Animals("cow", G(166f, 74f), 14f);
            var herd = TrailerStage.Centroid(cows, G(166f, 74f));
            var hunters = TrailerStage.SpawnLoose("worker", P1, herd + new Vector3(-9f, 0f, -4f), 70f, 2, 3, 1.4f, 0.4f);
            yield return Seconds(1f);
            Func<Vector3> hc = () => TrailerStage.Centroid(hunters, herd);
            Focus(() => hc() + Vector3.up, 2.8f, 70f);
            Cam.ShakeDeg = 0.12f; Cam.ShakeFreq = 0.8f;
            Cam.Play(Cam.Follow(hc, n => Vector3.Lerp(new Vector3(-3f, 1.3f, -9f), new Vector3(3f, 1.6f, -8.5f), CinematicCamera.Smooth(n)),
                                n => new Vector3(3f, 0.9f, 1.5f), n => 38f, 0.45f), RecordSeconds);
            yield return Cue();
            TrailerStage.AttackNearest(hunters, cows);
        }

        // ══ A1 barracks: a stream of spearmen and swordsmen walking past a low camera ═════════════
        IEnumerator A1_BarracksStream()
        {
            Take(9f, lightYaw: 290f, lightPitch: 22f);
            var bp = TrailerStage.ClearSpot(G(140f, 120f), 16f, 60f);
            var barracks = TrailerStage.SpawnBuilding("barracks", P1, bp, 180f);
            var rp = barracks != null ? barracks.GetComponent<RallyPoint>() : null;
            Vector3 spawn = rp != null ? rp.GetDefaultSpawnPosition() : bp + new Vector3(0f, 0f, -7f);
            Vector3 outDir = Flat(spawn - bp);
            Vector3 side = Vector3.Cross(Vector3.up, outDir);
            var rally = spawn + outDir * 22f + side * 2f;
            if (rp != null) rp.SetRallyPoint(rally);
            // a few already out in front so the first frame is alive
            var first = TrailerStage.SpawnLoose("spearman", P1, spawn + outDir * 4f, Quaternion.LookRotation(outDir).eulerAngles.y, 2, 2, 1.5f, 0.2f);
            yield return Seconds(1f);
            var camPos = spawn + outDir * 11f + side * 5.2f + Vector3.up * 0.75f;
            FocusAt(spawn + outDir * 5f + Vector3.up, 2.2f, 70f);
            Cam.Play(CinematicCamera.Dolly(new Pose(camPos, spawn + Vector3.up * 1.6f, 38f),
                                           new Pose(camPos + side * 0.6f, spawn + outDir * 3f + Vector3.up * 1.4f, 38f), CinematicCamera.Smooth), RecordSeconds);
            Cam.SetDepthOfField(() => { var u = Nearest(first, camPos); float d = u != null ? Cam.DistanceTo(u.transform.position + Vector3.up) : 6f; return Mathf.Clamp(d, 2.5f, 9f); }, 2.2f, 70f);
            yield return Cue();
            TrailerStage.MoveFormation(P1, first, rally, Quaternion.LookRotation(outDir).eulerAngles.y);
            var before = SnapshotUnits();
            Run(Collect(before, P1, first));
            Run(KeepTraining(barracks, new[] { "spearman", "swordsman" }, 0.5f, RecordSeconds - 1.5f));
        }

        /// <summary>Keeps a production queue topped up (fast items) until timeline second `until`: a steady stream of units.</summary>
        IEnumerator KeepTraining(Building b, string[] ids, float each, float until)
        {
            var q = b != null ? b.GetComponent<ProductionQueue>() : null;
            int k = 0;
            while (q != null && TimelineTime < until)
            {
                if (q.Queue.Count < 2) { TrainFast(b, ids[k % ids.Length], 1, each); k++; }
                yield return null;
            }
        }

        // ══ A2 stable: cavalry burst out and gallop, low tracking alongside (hero) ═════════════════
        IEnumerator A2_StableGallop()
        {
            Take(8f, lightYaw: 250f, lightPitch: 18f);
            var sp = TrailerStage.ClearSpot(G(240f, 130f), 14f, 60f);
            var stable = TrailerStage.SpawnBuilding("stable", P1, sp, 0f);
            var rp = stable != null ? stable.GetComponent<RallyPoint>() : null;
            Vector3 spawn = rp != null ? rp.GetDefaultSpawnPosition() : sp + new Vector3(0f, 0f, 7f);
            Vector3 outDir = Flat(spawn - sp);
            Vector3 side = Vector3.Cross(Vector3.up, outDir);
            float yaw = Quaternion.LookRotation(outDir).eulerAngles.y;
            var riders = new List<Unit>();
            TrailerStage.SpawnLoose("cavalry", P1, spawn + outDir * 1.5f, yaw, 3, 2, 2.6f, 0.2f, riders);
            TrailerStage.SetStance(riders, UnitStance.Passive);
            var target = spawn + outDir * 70f;
            if (rp != null) rp.SetRallyPoint(target + side * 4f);
            yield return Seconds(0.8f);
            Func<Vector3> rc = () => TrailerStage.Centroid(riders, spawn);
            Focus(() => rc() + Vector3.up * 1.4f, 2.4f, 70f);
            Cam.ShakeDeg = 0.25f; Cam.ShakeFreq = 1.4f;
            Cam.Play(Cam.Follow(rc,
                n => side * Mathf.Lerp(-11f, -9.5f, n) + outDir * Mathf.Lerp(2f, 4.5f, CinematicCamera.Smooth(n)) + Vector3.up * Mathf.Lerp(1.1f, 1.3f, n),
                n => outDir * 2.5f + Vector3.up * 1.4f, n => Mathf.Lerp(32f, 30f, n), 0.3f), RecordSeconds);
            yield return Cue();
            TrailerStage.MoveFormation(P1, riders, target, yaw, MilitaryFormation.Default);
        }

        // ══ A3 ~80-unit army marching in formation: high side tracking, then crane ══════════════════
        IEnumerator A3_ArmyMarch()
        {
            Take(9f, lightYaw: 270f, lightPitch: 24f);
            var a0 = TrailerStage.ClearSpot(G(215f, 165f), 26f, 60f);
            TrailerStage.ClearUnits(a0 + new Vector3(0f, 0f, 30f), 60f, includeAnimals: true);
            var army = new List<Unit>();
            TrailerStage.SpawnLoose("cavalry", P1, a0 + new Vector3(0f, 0f, 10f), 0f, 1, 10, 2.4f, 0.1f, army);
            TrailerStage.SpawnLoose("swordsman", P1, a0 + new Vector3(0f, 0f, 5.5f), 0f, 2, 12, 1.6f, 0.1f, army);
            TrailerStage.SpawnLoose("spearman", P1, a0 + new Vector3(0f, 0f, 1f), 0f, 2, 12, 1.6f, 0.1f, army);
            TrailerStage.SpawnLoose("archer", P1, a0 + new Vector3(0f, 0f, -3.5f), 0f, 2, 12, 1.6f, 0.1f, army);
            TrailerStage.SetStance(army, UnitStance.Passive);
            TrailerStage.MoveFormation(P1, army, a0 + new Vector3(0f, 0f, 60f), 0f, MilitaryFormation.Default);
            yield return Seconds(1.6f);
            Func<Vector3> ac = () => TrailerStage.Centroid(army, a0);
            Focus(() => ac(), 5.6f, 50f);
            Cam.Play(Cam.Follow(ac,
                n => { float e = CinematicCamera.EaseInOut(n); return new Vector3(Mathf.Lerp(24f, 20f, e), Mathf.Lerp(7f, 26f, e), Mathf.Lerp(4f, -16f, e)); },
                n => new Vector3(0f, 0.5f, Mathf.Lerp(3f, 8f, n)), n => Mathf.Lerp(40f, 46f, n), 0.5f), RecordSeconds);
            yield return Cue();
        }

        // ══ A4 archer rows firing a volley at a target house, close with shallow focus ═════════════
        IEnumerator A4_ArcherRows()
        {
            Take(8f, lightYaw: 255f, lightPitch: 20f);
            var c = TrailerStage.ClearSpot(G(120f, 150f), 22f, 60f);
            var archers = new List<Unit>();
            TrailerStage.SpawnLoose("archer", P1, c, 0f, 2, 8, 1.5f, 0.08f, archers);
            var target = TrailerStage.SpawnBuilding("house", P2, c + new Vector3(-2f, 0f, 10f), 180f);
            TrailerStage.SetStance(archers, UnitStance.StandGround);
            yield return Seconds(0.8f);
            // camera at the end of the front row looking along it
            var end = c + new Vector3(7f, 0f, 1.2f);
            FocusAt(end + new Vector3(-2f, 1.4f, 0f), 2.0f, 90f);
            Cam.Play(CinematicCamera.Dolly(new Pose(end + new Vector3(3.2f, 1.25f, 2.2f), end + new Vector3(-6f, 1.4f, 0.5f), 34f),
                                           new Pose(end + new Vector3(2.4f, 1.1f, 3.4f), end + new Vector3(-6f, 1.7f, 2.5f), 33f), CinematicCamera.Smooth), RecordSeconds);
            yield return Cue();
            yield return At(0.5f);
            TrailerStage.AttackBuilding(archers, target);
        }

        // ══ A5 cavalry column at a gallop through a field: ground level, slight dutch (hero) ═══════
        IEnumerator A5_CavalryColumn()
        {
            Take(8f, lightYaw: 240f, lightPitch: 16f);
            var c = TrailerStage.ClearSpot(G(250f, 200f), 20f, 60f);
            var riders = new List<Unit>();
            TrailerStage.SpawnLoose("cavalry", P1, c + new Vector3(0f, 0f, -34f), 0f, 6, 2, 2.6f, 0.25f, riders);
            TrailerStage.SetStance(riders, UnitStance.Passive);
            yield return Seconds(0.5f);
            TrailerStage.MoveFormation(P1, riders, c + new Vector3(0f, 0f, 50f), 0f, MilitaryFormation.Default);
            yield return Seconds(0.8f);
            var camPos = c + new Vector3(4.2f, 0.35f, -4f);
            Func<Vector3> lead = () => { Vector3 best = c; float bz = -1e9f; foreach (var u in riders) if (u != null && u.transform.position.z > bz) { bz = u.transform.position.z; best = u.transform.position; } return best; };
            Func<Vector3> rc = () => TrailerStage.Centroid(riders, c);
            Focus(() => lead() + Vector3.up, 2.0f, 60f);
            Cam.Roll = n => Mathf.Lerp(-7f, -4f, n);
            Cam.ShakeDeg = 0.3f; Cam.ShakeFreq = 2.2f;
            Cam.Play(Cam.Follow(() => camPos, n => Vector3.zero, n => (Vector3.Lerp(rc(), lead(), 0.5f) + Vector3.up * 1.3f) - camPos, n => 36f, 0.18f), RecordSeconds);
            yield return Cue();
        }

        // ══ W1 wall segments rising in sequence, top orbit ══════════════════════════════════════════
        IEnumerator W1_WallsRising()
        {
            Take(8f, lightYaw: 285f, lightPitch: 28f);
            var wc = TrailerStage.ClearSpot(G(200f, 118f), 22f, 60f);
            var gate = TrailerStage.SpawnSite("wall_door", P1, wc, 0f, new List<Unit>());
            SetProgress(gate, 0.02f);
            var walls = new List<Building>();
            foreach (float dx in new[] { -6f, 6f, -12f, 12f, -18f, 18f, -24f, 24f, -30f, 30f })
            {
                var w = TrailerStage.SpawnSite("wall", P1, G(wc.x + dx, wc.z), 0f, new List<Unit>());
                SetProgress(w, 0.0f);
                walls.Add(w);
            }
            var builders = TrailerStage.SpawnLoose("worker", P1, wc + new Vector3(0f, 0f, -6f), 0f, 1, 6, 3f, 0.4f);
            yield return Seconds(1f);
            FocusAt(wc, 5.6f, 45f);
            Cam.Play(CinematicCamera.Orbit(() => wc, 205f, 150f, 30f, 26f, 24f, 17f, 44f, new Vector3(0f, 1f, 0f), CinematicCamera.Smooth), RecordSeconds);
            yield return Cue();
            Run(DriveSite(gate, 0.02f, 1f, 1.6f));
            for (int i = 0; i < walls.Count; i++) Run(DelayedSite(walls[i], 0.4f + (i / 2) * 0.7f, 1.1f));
        }

        // ══ W2 gate opens, a column passes through, the gate closes; low static ════════════════════
        IEnumerator W2_GatePass()
        {
            Take(9f, lightYaw: 300f, lightPitch: 22f);
            var wc = TrailerStage.ClearSpot(G(120f, 110f), 22f, 60f);
            var gate = TrailerStage.SpawnBuilding("wall_door", P1, wc, 0f);
            foreach (float dx in new[] { -6f, 6f, -12f, 12f, -18f, 18f, -24f, 24f })
                TrailerStage.SpawnBuilding("wall", P1, G(wc.x + dx, wc.z), 0f);
            var column = new List<Unit>();
            TrailerStage.SpawnLoose("cavalry", P1, wc + new Vector3(0f, 0f, 12f), 180f, 2, 2, 2.4f, 0.1f, column);
            TrailerStage.SpawnLoose("spearman", P1, wc + new Vector3(0f, 0f, 19f), 180f, 4, 3, 1.5f, 0.1f, column);
            TrailerStage.SetStance(column, UnitStance.Passive);
            yield return Seconds(2f);
            var camPos = wc + new Vector3(5.5f, 1.0f, -11f);
            FocusAt(wc + Vector3.up * 1.5f, 3.2f, 60f);
            Cam.Play(CinematicCamera.Dolly(new Pose(camPos, wc + new Vector3(0f, 2.2f, 0f), 40f),
                                           new Pose(camPos + new Vector3(-0.6f, 0.1f, 0.5f), wc + new Vector3(-0.8f, 2.0f, -2f), 40f), CinematicCamera.Smooth), RecordSeconds);
            Cam.SetDepthOfField(() => { var u = Nearest(column, camPos); float d = u != null ? Cam.DistanceTo(u.transform.position + Vector3.up) : 11f; return Mathf.Clamp(d, 4f, 13f); }, 3.2f, 60f);
            yield return Cue();
            yield return At(0.6f);
            TrailerStage.MoveFormation(P1, column, wc + new Vector3(-7f, 0f, -26f), 200f, MilitaryFormation.Box);
        }

        // ══ W3 tension: tower and castle in the foreground, the red army on the horizon; long lens push ═
        IEnumerator W3_Tension()
        {
            Take(8f, lightYaw: 160f, lightPitch: 9f, intensity: 2.5f, tint: new Color(1f, 0.6f, 0.38f));
            CinematicLook.Apply(exposure: 0.55f, warmth: 0.75f, contrast: 22f, saturation: 0f, vignette: 0.4f);
            var c = TrailerStage.ClearSpot(G(160f, 120f), 16f, 50f);
            TrailerStage.SpawnBuilding("castle", P1, c, 180f);
            TrailerStage.SpawnBuilding("watch_tower", P1, TrailerStage.ClearSpot(c + new Vector3(-14f, 0f, 6f), 3f, 10f), 180f);
            var red = new List<Unit>();
            var rc = TrailerStage.ClearSpot(c + new Vector3(0f, 0f, 55f), 20f, 30f);
            TrailerStage.SpawnLoose("swordsman", P2, rc, 180f, 2, 18, 1.7f, 0.3f, red);
            TrailerStage.SpawnLoose("spearman", P2, rc + new Vector3(0f, 0f, 3.5f), 180f, 2, 18, 1.7f, 0.3f, red);
            TrailerStage.SetStance(red, UnitStance.Passive);
            yield return Seconds(1f);
            TrailerStage.MoveFormation(P2, red, c + new Vector3(0f, 0f, 40f), 180f, MilitaryFormation.Line);
            Run(SlowWalk(red, 0.5f));
            yield return Seconds(0.5f);
            var camPos = c + new Vector3(-7f, 2.2f, -38f);
            var look0 = c + new Vector3(-4f, 5f, 30f);
            FocusAt(rc, 3.2f, 120f);
            Cam.SetDepthOfField(() => Cam.DistanceTo(TrailerStage.Centroid(red, rc)), 3.5f, 120f);
            Cam.Play(CinematicCamera.Dolly(new Pose(camPos, look0, 24f), new Pose(camPos + new Vector3(0.5f, 0.3f, 5f), look0 + new Vector3(0f, -1.2f, 0f), 17f), CinematicCamera.Smooth), RecordSeconds);
            yield return Cue();
        }

        // ══ W4 defenders garrison into the town centre, close ═══════════════════════════════════════
        IEnumerator W4_Garrison()
        {
            Take(8f, lightYaw: 300f, lightPitch: 24f);
            Building tc = null;
            foreach (var b in Building.Active) if (b != null && b.Owner == P1 && b.BuildingId == "town_center") { tc = b; break; }
            Vector3 tp = tc != null ? tc.transform.position : G(175f, 41f);
            var dir = new Vector3(0.35f, 0f, 1f).normalized;   // the TC's open north side
            var side = Vector3.Cross(Vector3.up, dir);
            var runners = new List<Unit>();
            TrailerStage.SpawnLoose("worker", P1, tp + dir * 20f + side * -6f, 200f, 2, 3, 1.4f, 0.5f, runners);
            TrailerStage.SpawnLoose("archer", P1, tp + dir * 22f + side * 5f, 200f, 2, 3, 1.4f, 0.5f, runners);
            yield return Seconds(0.8f);
            var camPos = tp + dir * 14f + side * 9f + Vector3.up * 1.7f;
            Focus(() => { var u = Nearest(runners, tp); return PosOr(u, tp) + Vector3.up; }, 2.8f, 60f);
            Cam.ShakeDeg = 0.15f; Cam.ShakeFreq = 0.9f;
            Cam.Play(CinematicCamera.Dolly(new Pose(camPos, tp + dir * 9f + Vector3.up * 2f, 40f),
                                           new Pose(camPos - side * 3f - dir * 2f, tp + dir * 4f + Vector3.up * 2.6f, 38f), CinematicCamera.Smooth), RecordSeconds);
            yield return Cue();
            if (tc != null) TrailerStage.SubmitAs(P1, new GarrisonCommand { Units = TrailerStage.Ids(runners), Building = EntityRegistry.IdOf(tc) });
            else TrailerStage.MoveEach(runners, -dir * 18f);
        }

        // ══ B1 two big armies collide head on: high crane down into the clash (drop hero) ══════════
        IEnumerator B1_Clash()
        {
            Take(9f, lightYaw: 255f, lightPitch: 22f);
            var m = TrailerStage.ClearSpot(G(170f, 190f), 30f, 50f);
            var blue = new List<Unit>(); var red = new List<Unit>();
            TrailerStage.SpawnLoose("swordsman", P1, m + new Vector3(0f, 0f, -16f), 0f, 2, 14, 1.6f, 0.2f, blue);
            TrailerStage.SpawnLoose("spearman", P1, m + new Vector3(0f, 0f, -19.5f), 0f, 2, 14, 1.6f, 0.2f, blue);
            TrailerStage.SpawnLoose("cavalry", P1, m + new Vector3(-26f, 0f, -14f), 25f, 2, 4, 2.4f, 0.2f, blue);
            TrailerStage.SpawnLoose("swordsman", P2, m + new Vector3(0f, 0f, 16f), 180f, 2, 14, 1.6f, 0.2f, red);
            TrailerStage.SpawnLoose("spearman", P2, m + new Vector3(0f, 0f, 19.5f), 180f, 2, 14, 1.6f, 0.2f, red);
            TrailerStage.SpawnLoose("cavalry", P2, m + new Vector3(26f, 0f, 14f), 205f, 2, 4, 2.4f, 0.2f, red);
            var all = new List<Unit>(blue); all.AddRange(red);
            TrailerStage.SetStance(all, UnitStance.StandGround);
            yield return Seconds(1.5f);
            Cam.SetDepthOfField(() => Cam.DistanceTo(m) * 0.95f, 4.5f, 45f);
            Cam.Play(CinematicCamera.Spline(new List<Pose>
            {
                new Pose(m + new Vector3(-30f, 34f, -38f), m + new Vector3(0f, 0f, 2f), 46f),
                new Pose(m + new Vector3(-22f, 14f, -24f), m + new Vector3(0f, 0.5f, 0f), 44f),
                new Pose(m + new Vector3(-11f, 3.2f, -11f), m + new Vector3(0f, 1.4f, 0f), 40f),
                new Pose(m + new Vector3(-8f, 2.1f, -6.5f), m + new Vector3(1f, 1.5f, 1f), 38f),
            }, n => CinematicCamera.EaseInOut(n)), RecordSeconds);
            yield return Cue();
            TrailerStage.SetStance(all, UnitStance.Aggressive);
            TrailerStage.AttackNearest(blue, red);
            TrailerStage.AttackNearest(red, blue);
            yield return At(4.6f);
            Cam.ShakeDeg = 0.25f; Cam.ShakeFreq = 1.6f; Cam.Kick(1.2f);
        }

        // ══ B2 cavalry charge hits the spear line, low tracking, slow motion 0.4 (hero) ════════════
        IEnumerator B2_CavalryImpact()
        {
            Take(9f, lightYaw: 245f, lightPitch: 18f);
            var c = TrailerStage.ClearSpot(G(140f, 230f), 22f, 60f);
            var riders = new List<Unit>();
            TrailerStage.SpawnLoose("cavalry", P1, c + new Vector3(0f, 0f, -20f), 0f, 3, 5, 2.5f, 0.3f, riders);
            var line = new List<Unit>();
            TrailerStage.SpawnLoose("spearman", P2, c + new Vector3(0f, 0f, 4f), 180f, 2, 10, 1.6f, 0.1f, line);
            TrailerStage.SpawnLoose("swordsman", P2, c + new Vector3(0f, 0f, 7.5f), 180f, 1, 10, 1.6f, 0.1f, line);
            TrailerStage.SetStance(line, UnitStance.StandGround);
            TrailerStage.SetStance(riders, UnitStance.Passive);
            yield return Seconds(1.2f);
            Func<Vector3> rc = () => TrailerStage.Centroid(riders, c);
            Focus(() => rc() + Vector3.up * 1.3f, 2.2f, 65f);
            Cam.ShakeDeg = 0.3f; Cam.ShakeFreq = 1.5f;
            Cam.Play(Cam.Follow(rc,
                n => Vector3.Lerp(new Vector3(-8f, 0.9f, 3.5f), new Vector3(-8.5f, 1.3f, -1.5f), CinematicCamera.Smooth(n)),
                n => Vector3.Lerp(new Vector3(0f, 1.3f, 4f), new Vector3(1.5f, 1.2f, 5f), CinematicCamera.Smooth(n)),
                n => Mathf.Lerp(42f, 36f, n), 0.25f), RecordSeconds);
            yield return Cue();
            TrailerStage.SetStance(riders, UnitStance.Aggressive);
            TrailerStage.AttackNearest(riders, line);
            yield return At(0.4f);
            TrailerStage.SetStance(line, UnitStance.Aggressive);
            // ramp into slow motion just before the impact
            float d0 = float.MaxValue;
            while (TimelineTime < 4f)
            {
                var r = TrailerStage.Centroid(riders, c);
                d0 = Mathf.Abs(r.z - (c.z + 4f));
                if (d0 < 7.5f) break;
                yield return null;
            }
            float t0 = TimelineTime;
            while (TimelineTime < t0 + 0.5f) { SlowMo(Mathf.Lerp(1f, 0.4f, (TimelineTime - t0) / 0.5f)); yield return null; }
            SlowMo(0.4f);
            Cam.Kick(0.9f);
        }

        // ══ B3 archer volley arcing over the field, camera rides with the arrows, slow motion 0.5 ══
        IEnumerator B3_Volley()
        {
            Take(8f, lightYaw: 250f, lightPitch: 20f);
            var c = TrailerStage.ClearSpot(G(205f, 245f), 26f, 60f);
            var archers = new List<Unit>();
            TrailerStage.SpawnLoose("archer", P1, c + new Vector3(0f, 0f, -14f), 0f, 3, 10, 1.6f, 0.15f, archers);
            var red = new List<Unit>();
            TrailerStage.SpawnLoose("swordsman", P2, c + new Vector3(0f, 0f, -5f), 180f, 2, 10, 1.6f, 0.2f, red);
            TrailerStage.SetStance(archers, UnitStance.StandGround);
            TrailerStage.SetStance(red, UnitStance.StandGround);
            yield return Seconds(0.6f);
            TrailerStage.AttackNearest(archers, red);   // the first volley is already in the air when the take starts
            yield return Seconds(0.9f);
            var a = c + new Vector3(0f, 0f, -14f);
            Cam.SetDepthOfField(() => Mathf.Lerp(6f, 18f, Cam.Progress), 4f, 50f);
            Cam.Play(CinematicCamera.Spline(new List<Pose>
            {
                new Pose(a + new Vector3(-4f, 1.3f, -5f), a + new Vector3(0f, 3.5f, 6f), 40f),
                new Pose(a + new Vector3(-5f, 4.5f, 1f), a + new Vector3(0f, 5f, 10f), 42f),
                new Pose(a + new Vector3(-6f, 5.5f, 5f), c + new Vector3(0f, 0.8f, -5f), 42f),
                new Pose(a + new Vector3(-6.5f, 3f, 8f), c + new Vector3(0f, 1f, -5f), 40f),
            }, n => CinematicCamera.EaseInOut(n)), RecordSeconds);
            SlowMo(0.5f);
            yield return Cue();
        }

        // ══ B4 a watch tower firing at attackers, close orbit ══════════════════════════════════════
        IEnumerator B4_TowerFire()
        {
            Take(8f, lightYaw: 260f, lightPitch: 22f);
            var tp = TrailerStage.ClearSpot(G(110f, 260f), 10f, 50f);
            var tower = TrailerStage.SpawnBuilding("watch_tower", P2, tp, 180f);
            var att = new List<Unit>();
            TrailerStage.SpawnLoose("swordsman", P1, tp + new Vector3(-4f, 0f, -16f), 15f, 2, 5, 1.5f, 0.4f, att);
            TrailerStage.SpawnLoose("spearman", P1, tp + new Vector3(6f, 0f, -18f), -10f, 1, 5, 1.5f, 0.4f, att);
            yield return Seconds(0.5f);
            TrailerStage.AttackBuilding(att, tower);
            yield return Seconds(1.2f);
            FocusAt(tp + Vector3.up * 4f, 3.2f, 55f);
            Cam.Play(CinematicCamera.Orbit(() => tp, 210f, 160f, 13f, 11f, 2.0f, 3.2f, 42f, new Vector3(0f, 4.2f, 0f), CinematicCamera.Smooth), RecordSeconds);
            yield return Cue();
        }

        // ══ B5 a burning house collapses: slow push, then the hit shakes the frame; slow motion 0.5 ═
        IEnumerator B5_HouseCollapse()
        {
            Take(8f, lightYaw: 250f, lightPitch: 16f);
            CinematicLook.Apply(exposure: -0.15f, warmth: 0.7f, contrast: 18f, saturation: 4f, vignette: 0.38f);
            CinematicLook.Bloom.intensity.value = 0.55f;
            var hp = TrailerStage.ClearSpot(G(95f, 240f), 10f, 50f);
            var house = TrailerStage.SpawnBuilding("house", P2, hp, 150f);
            var cav = new List<Unit>();
            TrailerStage.SpawnLoose("cavalry", P1, hp + new Vector3(8f, 0f, -6f), 300f, 1, 3, 2.4f, 0.3f, cav);
            if (house != null) house.TakeDamage(Mathf.RoundToInt(house.MaxHp * 0.6f), P1);
            yield return Seconds(2.5f);
            FocusAt(hp + Vector3.up * 2f, 2.8f, 60f);
            Cam.Play(CinematicCamera.Dolly(new Pose(hp + new Vector3(-6f, 1.4f, -13f), hp + new Vector3(0f, 2.6f, 0f), 38f),
                                           new Pose(hp + new Vector3(-4f, 1.2f, -8.5f), hp + new Vector3(0f, 2.3f, 0f), 36f), CinematicCamera.Smooth), RecordSeconds);
            SlowMo(0.5f);
            yield return Cue();
            TrailerStage.AttackBuilding(cav, house);
            yield return At(2.6f);
            if (house != null && !house.IsDead) house.TakeDamage(house.CurrentHp + 10, P1);
            Cam.ShakeDeg = 0.2f; Cam.ShakeFreq = 1.4f; Cam.Kick(1.4f);
        }

        // ══ B6 horse archers raid woodcutters: fast tracking (hero cavalry) ═════════════════════════
        IEnumerator B6_Raid()
        {
            Take(8f, lightYaw: 250f, lightPitch: 20f);
            var edge = EdgeTree(G(230f, 250f), ResourceType.Wood);
            Vector3 ep = edge != null ? edge.transform.position : G(230f, 250f);
            Vector3 open = TrailerStage.AwayFromForest(ep);
            Vector3 side = Vector3.Cross(Vector3.up, open);
            var workers = new List<Unit>();
            foreach (var t in TreesNear(ep, 10f, 6))
            {
                var w = TrailerStage.SpawnUnit("worker", P2, t.transform.position + open * 2f, 0f);
                if (w == null) continue;
                workers.Add(w); TrailerStage.Gather(w, t);
            }
            var raiders = new List<Unit>();
            var start = ep + open * 9f - side * 30f;
            TrailerStage.SpawnLoose("horse_archer", P1, start, Quaternion.LookRotation(side).eulerAngles.y, 2, 3, 2.4f, 0.3f, raiders);
            TrailerStage.SetStance(raiders, UnitStance.Passive);
            yield return Seconds(4f);
            Func<Vector3> rc = () => TrailerStage.Centroid(raiders, start);
            Focus(() => rc() + Vector3.up * 1.3f, 2.4f, 60f);
            Cam.ShakeDeg = 0.35f; Cam.ShakeFreq = 1.8f;
            Cam.Play(Cam.Follow(rc, n => open * Mathf.Lerp(6.5f, 5.5f, n) - side * Mathf.Lerp(2f, 4f, n) + Vector3.up * 1.2f,
                                n => side * 4f - open * 2f + Vector3.up * 1.1f, n => 40f, 0.22f), RecordSeconds);
            yield return Cue();
            TrailerStage.SetStance(raiders, UnitStance.Aggressive);
            TrailerStage.AttackNearest(raiders, workers);
        }

        // ══ B7 swordsmen melee close-ups: handheld, shallow focus, three angles ═══════════════════
        IEnumerator B7_Melee()
        {
            Take(9f, lightYaw: 255f, lightPitch: 22f);
            var c = TrailerStage.ClearSpot(G(130f, 190f), 16f, 60f);
            var blue = new List<Unit>(); var red = new List<Unit>();
            TrailerStage.SpawnLoose("swordsman", P1, c + new Vector3(0f, 0f, -3f), 0f, 2, 7, 1.4f, 0.3f, blue);
            TrailerStage.SpawnLoose("swordsman", P2, c + new Vector3(0f, 0f, 3f), 180f, 2, 7, 1.4f, 0.3f, red);
            var all = new List<Unit>(blue); all.AddRange(red);
            TrailerStage.SetStance(all, UnitStance.Aggressive);
            TrailerStage.AttackNearest(blue, red); TrailerStage.AttackNearest(red, blue);
            yield return Seconds(1.6f);
            Func<Vector3> mc = () => TrailerStage.Centroid(all, c);
            Cam.ShakeDeg = 0.55f; Cam.ShakeFreq = 1.3f;
            Focus(() => { var u = Nearest(all, Cam.transform.position + Cam.transform.forward * 4f); return PosOr(u, mc()) + Vector3.up * 1.2f; }, 1.8f, 75f);
            Cam.Play(Cam.Follow(mc, n => new Vector3(-4.5f, 1.2f, -2.5f), n => new Vector3(0f, 1.1f, 0f), n => 34f, 0.4f), 3f);
            yield return Cue();
            yield return At(3f);
            Cam.Play(Cam.Follow(mc, n => new Vector3(3.8f, 0.7f, 2.8f), n => new Vector3(-0.5f, 1.3f, 0f), n => 32f, 0.4f), 3f);
            yield return At(6f);
            Cam.Play(Cam.Follow(mc, n => new Vector3(Mathf.Lerp(-1.5f, 1.5f, n), 2.1f, -4.2f), n => new Vector3(0f, 1.0f, 0.5f), n => 34f, 0.4f), 3.5f);
        }

        // ══ B8 whip pan from the charge into the burning enemy town centre ════════════════════════
        IEnumerator B8_TcSiege()
        {
            Take(8f, lightYaw: 235f, lightPitch: 20f);
            Building tc = null;
            foreach (var b in Building.Active) if (b != null && b.Owner == P2 && b.BuildingId == "town_center") { tc = b; break; }
            Vector3 tp = tc != null ? tc.transform.position : G(103f, 337f);
            TrailerStage.ClearUnits(tp, 20f);
            if (tc != null) tc.TakeDamage(Mathf.RoundToInt(tc.MaxHp * 0.62f), P1);
            var att = new List<Unit>();
            var from = tp + new Vector3(24f, 0f, -24f);
            TrailerStage.SpawnLoose("swordsman", P1, from, 315f, 3, 6, 1.5f, 0.4f, att);
            TrailerStage.SpawnLoose("cavalry", P1, from + new Vector3(6f, 0f, -6f), 315f, 2, 3, 2.4f, 0.4f, att);
            var siege = new List<Unit>();
            TrailerStage.SpawnLoose("spearman", P1, tp + new Vector3(-4f, 0f, -13f), 0f, 1, 8, 1.5f, 0.3f, siege);
            TrailerStage.AttackBuilding(siege, tc);
            yield return Seconds(2.5f);
            Func<Vector3> ac = () => TrailerStage.Centroid(att, from);
            var camA = from + new Vector3(-6f, 1.5f, -12f);
            var camB = tp + new Vector3(10f, 2.5f, -19f);
            Cam.SetDepthOfField(() => Cam.Progress < 0.35f ? Cam.DistanceTo(ac()) : Cam.DistanceTo(tp), 3.2f, 55f);
            Cam.ShakeDeg = 0.3f; Cam.ShakeFreq = 1.4f;
            Cam.Play(CinematicCamera.Whip(n => new Pose(camA + new Vector3(0f, 0f, n * 3f), ac() + Vector3.up * 1.2f, 40f),
                                          n => new Pose(Vector3.Lerp(camB, camB + new Vector3(-3f, -0.5f, 4f), n), tp + Vector3.up * 3.2f, 40f), 0.3f, 0.09f), RecordSeconds);
            Run(WhipBlur(0.3f * RecordSeconds, 0.09f * RecordSeconds));
            yield return Cue();
            TrailerStage.AttackBuilding(att, tc);
            yield return At(4f);
            if (tc != null && !tc.IsDead) tc.TakeDamage(Mathf.RoundToInt(tc.MaxHp * 0.15f), P1);
        }

        IEnumerator WhipBlur(float at, float len)
        {
            while (!Started || TimelineTime < at - len) yield return null;
            CinematicLook.SetMotionBlur(0.9f);
            while (TimelineTime < at + len) yield return null;
            CinematicLook.SetMotionBlur(0f);
        }

        // ══ B9 the whole battle on the tabletop, crane out to the room (scale reveal) ═════════════
        IEnumerator B9_ScaleReveal()
        {
            Take(10f, lightYaw: 290f, lightPitch: 30f);
            var m = TrailerStage.ClearSpot(G(180f, 190f), 30f, 50f);
            var blue = new List<Unit>(); var red = new List<Unit>();
            TrailerStage.SpawnLoose("swordsman", P1, m + new Vector3(0f, 0f, -12f), 0f, 3, 16, 1.6f, 0.3f, blue);
            TrailerStage.SpawnLoose("archer", P1, m + new Vector3(0f, 0f, -20f), 0f, 2, 16, 1.6f, 0.3f, blue);
            TrailerStage.SpawnLoose("cavalry", P1, m + new Vector3(-30f, 0f, -6f), 60f, 2, 6, 2.4f, 0.3f, blue);
            TrailerStage.SpawnLoose("swordsman", P2, m + new Vector3(0f, 0f, 12f), 180f, 3, 16, 1.6f, 0.3f, red);
            TrailerStage.SpawnLoose("archer", P2, m + new Vector3(0f, 0f, 20f), 180f, 2, 16, 1.6f, 0.3f, red);
            TrailerStage.SpawnLoose("cavalry", P2, m + new Vector3(30f, 0f, 6f), 240f, 2, 6, 2.4f, 0.3f, red);
            var all = new List<Unit>(blue); all.AddRange(red);
            TrailerStage.SetStance(all, UnitStance.Aggressive);
            TrailerStage.AttackNearest(blue, red); TrailerStage.AttackNearest(red, blue);
            yield return Seconds(4f);
            Cam.SetDepthOfField(() => Cam.DistanceTo(m), 5.6f, 40f);
            Cam.Play(CinematicCamera.Spline(new List<Pose>
            {
                new Pose(m + new Vector3(-6f, 9f, -18f), m + new Vector3(0f, 0.5f, 0f), 42f),
                new Pose(m + new Vector3(-12f, 30f, -55f), m + new Vector3(0f, 0f, 4f), 44f),
                new Pose(new Vector3(185f, 130f, -60f), new Vector3(186f, 0f, 170f), 46f),
                new Pose(new Vector3(192f, 290f, -260f), new Vector3(192f, -30f, 170f), 48f),
            }, n => CinematicCamera.EaseInOut(n)), RecordSeconds);
            yield return Cue();
        }

        // ══ V1 the Wonder finishing construction in golden light, slow orbit ══════════════════════
        IEnumerator V1_WonderFinish()
        {
            Take(9f, lightYaw: 275f, lightPitch: 14f, intensity: 2.6f, tint: new Color(1f, 0.7f, 0.45f));
            CinematicLook.Apply(exposure: 0.05f, warmth: 0.85f, contrast: 16f, saturation: 6f, vignette: 0.35f);
            CinematicLook.Bloom.intensity.value = 0.55f;
            var wp = TrailerStage.ClearSpot(G(140f, 80f), 13f, 50f);
            var builders = TrailerStage.SpawnLoose("worker", P1, wp + new Vector3(0f, 0f, -12f), 0f, 2, 6, 1.6f, 0.4f);
            var wonder = TrailerStage.SpawnSite("wonder", P1, wp, 200f, builders);
            SetProgress(wonder, 0.55f);
            yield return Seconds(2f);
            FocusAt(wp + Vector3.up * 5f, 5.6f, 45f);
            Cam.Play(CinematicCamera.Orbit(() => wp, 150f, 200f, 32f, 27f, 6f, 9f, 42f, new Vector3(0f, 6f, 0f), CinematicCamera.Smooth), RecordSeconds);
            yield return Cue();
            Run(DriveSite(wonder, 0.55f, 1f, 5.5f));
        }

        // ══ V2 Wonder countdown in the HUD, fast-forward to the ZAFER screen (HUD on) ═════════════
        IEnumerator V2_Victory()
        {
            RecordSeconds = 10f;
            TrailerStage.GoldenLight(280f, 20f, 2.4f, new Color(1f, 0.74f, 0.5f));
            MuteMusic();
            HideHud = false; HideWorldUi = true; RevealMap = true; KeepPop = false;
            var wp = TrailerStage.ClearSpot(G(140f, 75f), 12f, 50f);
            var wonder = TrailerStage.SpawnBuilding("wonder", P1, wp, 200f);
            if (wonder == null) Note = "no wonder";
            TrailerStage.SpawnLoose("spearman", P1, wp + new Vector3(0f, 0f, -12f), 180f, 2, 8, 1.6f, 0.2f);
            var vps = PlayerState.Get(P1);
            if (vps != null) vps.SetPopulation(vps.Population, vps.Population + 14);
            yield return Seconds(1.5f);
            Cam.SetDepthOfField(null);
            CinematicLook.SetDof(0f);
            Cam.Play(CinematicCamera.Orbit(() => wp, 165f, 205f, 34f, 30f, 15f, 12f, 44f, new Vector3(0f, 5f, 0f), CinematicCamera.Smooth), 7f);
            yield return Cue();
            yield return At(2.0f);
            float ff = 0f;
            while (MatchController.Instance != null && !MatchController.Instance.IsOver && TimelineTime < 9.5f)
            {
                ff = Mathf.Min(16f, ff + CinematicCamera.Dt * 10f);
                SlowMo(Mathf.Max(1f, ff));
                yield return null;
            }
            SlowMo(1f);
            Note = MatchController.Instance != null ? "over=" + MatchController.Instance.IsOver + " winner=" + MatchController.Instance.Winner : "no match";
        }

        // ══ V3 the army around the Wonder at sunset, raising weapons, low push-in ═════════════════
        IEnumerator V3_Cheer()
        {
            Take(9f, lightYaw: 265f, lightPitch: 7f, intensity: 2.8f, tint: new Color(1f, 0.58f, 0.34f));
            CinematicLook.Apply(exposure: -0.1f, warmth: 1f, contrast: 20f, saturation: 4f, vignette: 0.4f);
            CinematicLook.Bloom.intensity.value = 0.6f;
            var wp = TrailerStage.ClearSpot(G(140f, 80f), 13f, 50f);
            TrailerStage.SpawnBuilding("wonder", P1, wp, 200f);
            var crowd = new List<Unit>();
            var front = wp + new Vector3(0f, 0f, -14f);
            TrailerStage.SpawnLoose("swordsman", P1, front, 0f, 2, 9, 1.5f, 0.5f, crowd);
            TrailerStage.SpawnLoose("spearman", P1, front + new Vector3(0f, 0f, -3.2f), 0f, 2, 9, 1.5f, 0.5f, crowd);
            TrailerStage.SpawnLoose("cavalry", P1, front + new Vector3(-12f, 0f, 1f), 30f, 1, 3, 2.4f, 0.4f, crowd);
            TrailerStage.SpawnLoose("archer", P1, front + new Vector3(12f, 0f, 1f), -30f, 2, 3, 1.5f, 0.4f, crowd);
            TrailerStage.SetStance(crowd, UnitStance.Passive);
            yield return Seconds(1.2f);
            var back = front + new Vector3(0f, 0f, -9f);
            FocusAt(front + new Vector3(0f, 1.2f, -3f), 2.4f, 60f);
            Cam.Play(CinematicCamera.Dolly(new Pose(back + new Vector3(-2f, 0.8f, -4f), wp + new Vector3(0f, 6f, 0f), 40f),
                                           new Pose(back + new Vector3(-1f, 1.1f, 1.5f), wp + new Vector3(0f, 7.5f, 0f), 38f), CinematicCamera.Smooth), RecordSeconds);
            yield return Cue();
            Run(Cheers(crowd));
        }

        IEnumerator Cheers(List<Unit> crowd)
        {
            var next = new Dictionary<Unit, float>();
            foreach (var u in crowd) if (u != null) next[u] = UnityEngine.Random.Range(0f, 1.2f);
            while (this != null && TimelineTime < RecordSeconds + 1f)
            {
                foreach (var u in crowd)
                {
                    if (u == null || u.IsDead) continue;
                    if (TimelineTime < next[u]) continue;
                    var an = u.GetComponentInChildren<UnitAnimator>();
                    if (an != null) an.PlayAttack();
                    next[u] = TimelineTime + UnityEngine.Random.Range(1.1f, 2.4f);
                }
                yield return null;
            }
        }

        // ══ P1 end plate: slow sunset orbit of the base ═════════════════════════════════════════════
        IEnumerator P1_Plate()
        {
            Take(9f, lightYaw: 275f, lightPitch: 11f, intensity: 2.9f, tint: new Color(1f, 0.6f, 0.37f));
            CinematicLook.Apply(exposure: 0.35f, warmth: 0.9f, contrast: 18f, saturation: 4f, vignette: 0.42f);
            CinematicLook.Bloom.intensity.value = 0.55f;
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
            B("stable", 18f, 6f, 220f, 4f);
            TrailerStage.SpawnLoose("spearman", P1, TrailerStage.ClearSpot(tc + new Vector3(3f, 0f, -12f), 6f, 12f), 180f, 2, 6, 1.6f, 0.2f);
            TrailerStage.SpawnLoose("cavalry", P1, TrailerStage.ClearSpot(tc + new Vector3(-6f, 0f, -18f), 5f, 12f), 160f, 1, 4, 2.4f, 0.2f);
            foreach (var w in Unit.Active)
                if (w != null && w.Owner == P1 && w.Role == UnitRole.Worker)
                    TrailerStage.Gather(w, TrailerStage.NearestNode(w.transform.position, ResourceType.Wood, 80f));
            yield return Seconds(2f);
            Cam.SetDepthOfField(() => Cam.DistanceTo(tc), 6f, 35f);
            Cam.Play(CinematicCamera.Orbit(() => tc, 148f, 186f, 42f, 38f, 16f, 14f, 42f, new Vector3(0f, 2f, 0f), n => n), RecordSeconds);
            yield return Cue();
        }
    }
}
