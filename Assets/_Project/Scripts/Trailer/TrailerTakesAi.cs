using System.Collections;
using System.Collections.Generic;
using System.Threading;
using System.Threading.Tasks;
using Emberfront.AI.Gateway;
using Emberfront.AI.Snapshot;
using Emberfront.Core;
using Emberfront.Gameplay;
using Emberfront.UI.AiCommander;
using UnityEngine;
using Pose = Emberfront.Trailer.CinematicCamera.Pose;

namespace Emberfront.Trailer
{
    /// <summary>
    /// AI segment (HUD on): I1 = K panel, a Turkish question typed visibly, the instant Laya card (confident) and the
    /// LLM detail; I2 = UYGULA, the army obeys (camera back to the world); I3 = T teach panel, ÖĞRET -> "Laya öğrendi".
    /// Record I1, I2, I3 in ONE Play session: I1 stages the world (a red army destroyed by the blue one ->
    /// ENEMY_ARMY_DESTROYED) and checks Laya's confidence through /v1/laya BEFORE it cues (no LLM call is spent when
    /// Laya is unsure: the take then never becomes Ready and Note says why). Needs the gateway on 127.0.0.1:8765.
    /// </summary>
    public partial class TrailerDirector
    {
        static readonly List<Unit> _aiArmy = new List<Unit>();
        static bool _aiStaged;
        static Vector3 _aiFocus;
        public static string LayaCheck = "";

        const string AiQuestion = "Düşman ordusu yok edildi. Şimdi ne yapmalıyım?";

        void AiPresentation()
        {
            TrailerStage.GoldenLight(292f, 30f, 2.2f, new Color(1f, 0.84f, 0.66f));
            MuteMusic();
            HideHud = false; HideWorldUi = !Gameplay; RevealMap = !Gameplay; KeepPop = false;
            if (Gameplay) { SuppressThreat(true); return; }   // GI1/GI2: plain game look, health bars on
            CinematicLook.Apply(exposure: 0f, warmth: 0.35f, contrast: 10f, saturation: 4f, vignette: 0.18f);
            CinematicLook.Grain.intensity.value = 0f;
            CinematicLook.Chroma.intensity.value = 0f;
            CinematicLook.SetDof(0f);
        }

        static AiCommanderPanel Panel() => Object.FindAnyObjectByType<AiCommanderPanel>();

        IEnumerator I1_AskLaya()
        {
            RecordSeconds = 11f;
            AiPresentation();
            _aiStaged = false; _aiArmy.Clear(); LayaCheck = "";
            var panel = Panel();
            if (panel == null) { Note = "no AI panel"; yield break; }

            // a lived-in base and a home army; a red raiding party walks in and is wiped out
            var tc = Gameplay ? Tc1 : G(175f, 41f);   // GI1: the real base
            TrailerStage.SpawnBuilding("barracks", P1, TrailerStage.ClearSpot(tc + new Vector3(-20f, 0f, 14f), 6f, 14f), 160f);
            TrailerStage.SpawnBuilding("house", P1, TrailerStage.ClearSpot(tc + new Vector3(-14f, 0f, -8f), 3f, 10f), 180f);
            TrailerStage.SpawnBuilding("house", P1, TrailerStage.ClearSpot(tc + new Vector3(-19f, 0f, -2f), 3f, 10f), 170f);
            TrailerStage.SpawnBuilding("stable", P1, TrailerStage.ClearSpot(tc + new Vector3(18f, 0f, 10f), 5f, 14f), 210f);
            TrailerStage.SpawnBuilding("market", P1, TrailerStage.ClearSpot(tc + new Vector3(16f, 0f, -12f), 4f, 12f), 200f);
            var home = TrailerStage.ClearSpot(tc + new Vector3(2f, 0f, 24f), 10f, 20f);
            TrailerStage.SpawnLoose("swordsman", P1, home, 20f, 2, 7, 1.6f, 0.2f, _aiArmy);
            TrailerStage.SpawnLoose("archer", P1, home + new Vector3(0f, 0f, -3.5f), 20f, 1, 7, 1.6f, 0.2f, _aiArmy);
            TrailerStage.SpawnLoose("cavalry", P1, home + new Vector3(-12f, 0f, 2f), 20f, 2, 3, 2.4f, 0.2f, _aiArmy);
            TrailerStage.SpawnLoose("worker", P1, tc + new Vector3(12f, 0f, 6f), 90f, 2, AiExtraWorkers / 2, 1.5f, 0.3f);
            foreach (var w in Unit.Active)
                if (w != null && w.Owner == P1 && w.Role == UnitRole.Worker)
                    TrailerStage.Gather(w, TrailerStage.NearestNode(w.transform.position, ResourceType.Wood, 80f));
            var red = new List<Unit>();
            TrailerStage.SpawnLoose("swordsman", P2, home + new Vector3(4f, 0f, 13f), 200f, 1, 5, 1.6f, 0.3f, red);
            TrailerStage.SpawnLoose("spearman", P2, home + new Vector3(-4f, 0f, 14f), 200f, 1, 3, 1.6f, 0.3f, red);
            TrailerStage.SetStance(_aiArmy, UnitStance.Aggressive);
            TrailerStage.SetStance(red, UnitStance.Aggressive);
            TrailerStage.AttackNearest(_aiArmy, red);
            TrailerStage.AttackNearest(red, _aiArmy);
            float t0 = Time.time;
            while (Time.time - t0 < 30f)
            {
                bool any = false;
                foreach (var u in red) if (u != null && !u.IsDead) { any = true; break; }
                if (!any) break;
                yield return null;
            }
            yield return Seconds(2.5f);
            // regroup at home; a believable economy for the snapshot (food clearly lowest, 10 free pop: Laya conf ~0.74 in tests)
            TrailerStage.MoveFormation(P1, _aiArmy, home, 20f, MilitaryFormation.Default);
            KeepPop = false;
            SetBank(P1, wood: 450, food: AiFood, gold: 300, stone: 300);
            var ps = PlayerState.Get(P1);
            if (ps != null) ps.SetPopulation(ps.Population, ps.Population + AiPopRoom);
            yield return Seconds(2f);

            // Laya confidence check (local kNN, no LLM call)
            var client = new AiGatewayClient();
            string snap = AiSnapshotBuilder.BuildJson(GameAuthority.LocalSlot, AiCommanderStats.MatchId);
            var task = client.AskLaya(AiQuestion, snap, AiCommanderStats.MatchId, CancellationToken.None);
            while (!task.IsCompleted) yield return null;
            var lr = task.IsFaulted ? null : task.Result;
            if (lr == null || !lr.Ok) { LayaCheck = Note = "laya failed " + (lr != null ? lr.ErrorCode + " " + lr.Message : task.Exception?.GetBaseException().Message); yield break; }
            var r = lr.Response;
            LayaCheck = $"laya conf={r.Confidence:0.00} nov={r.Novelty:0.00} confident={r.Confident} heads={r.Production}/{r.Workers}/{r.Army} actions={(r.HasActions ? r.Plan.actions.Count : 0)}";
            Note = LayaCheck;
            if (!r.Confident && !Gameplay) yield break;   // never cue (and never spend an LLM call) when Laya is unsure (GI1: the LLM answer is the point)

            _aiFocus = home;
            _aiStaged = true;
            var look = home + new Vector3(10f, 1f, -6f);
            Cam.Play(CinematicCamera.Dolly(new Pose(look + new Vector3(-26f, 17f, -26f), look, 44f),
                                           new Pose(look + new Vector3(-23f, 15f, -23f), look, 43f), CinematicCamera.Smooth), RecordSeconds);
            yield return Cue();

            yield return At(0.5f);
            TrailerStage.Call(panel, "Toggle");
            var input = TrailerStage.GetField(panel, "_input") as TMPro.TMP_InputField;
            yield return At(1.2f);
            if (input != null) { input.ActivateInputField(); }
            for (int i = 1; i <= AiQuestion.Length; i++)
            {
                if (input != null) { input.text = AiQuestion.Substring(0, i); input.caretPosition = i; }
                yield return At(1.2f + i * 0.05f);
            }
            yield return At(1.2f + AiQuestion.Length * 0.05f + 0.45f);
            TrailerStage.Call(panel, "OnSend");
        }

        IEnumerator I2_Apply()
        {
            RecordSeconds = 8f;
            AiPresentation();
            var panel = Panel();
            if (!_aiStaged || panel == null) { Note = "record I1 first (same Play session)"; yield break; }
            var laya = TrailerStage.GetField(panel, "_laya") as LayaResponse;
            bool layaPending = TrailerStage.GetField(panel, "_layaPending") is bool b && b;
            bool planPending = TrailerStage.GetField(panel, "_planPending") is bool p && p;
            Note = $"layaPending={layaPending} planPending={planPending} conf={(laya != null ? laya.Confidence : -1):0.00}";
            var home = _aiFocus;
            var look = home + new Vector3(10f, 1f, -6f);
            Cam.Play(CinematicCamera.Dolly(new Pose(look + new Vector3(-23f, 15f, -23f), look, 43f),
                                           new Pose(look + new Vector3(-22f, 14.5f, -22f), look, 43f), CinematicCamera.Smooth), 2f);
            yield return Cue();
            yield return At(0.8f);
            if (layaPending) TrailerStage.Call(panel, "OnLayaApply");
            else if (planPending) TrailerStage.Call(panel, "OnApprove");
            yield return At(2.4f);
            TrailerStage.Call(panel, "Toggle");   // panel slides out, back to the world
            // follow whatever moved: the centroid of the home army units that left their spot
            System.Func<Vector3> mc = () =>
            {
                Vector3 s = Vector3.zero; int n = 0;
                foreach (var u in _aiArmy) if (u != null && !u.IsDead && (u.transform.position - home).sqrMagnitude > 64f) { s += u.transform.position; n++; }
                return n > 0 ? s / n : TrailerStage.Centroid(_aiArmy, home);
            };
            var start = Cam.LastPose;
            Cam.Play(n =>
            {
                float e = CinematicCamera.EaseInOut(Mathf.Clamp01(n * 1.6f));
                var c = mc();
                var want = new Pose(c + new Vector3(-9f, 4.5f, -11f), c + new Vector3(0f, 1.2f, 4f), 40f);
                return new Pose(Vector3.Lerp(start.Position, want.Position, e), Vector3.Lerp(start.LookAt, want.LookAt, e), Mathf.Lerp(start.Fov, want.Fov, e));
            }, 5.8f);
            Cam.SetDepthOfField(() => Cam.DistanceTo(mc()), 4f, 50f);
        }

        IEnumerator I3_Teach()
        {
            RecordSeconds = 8f;
            AiPresentation();
            var panel = Panel();
            if (panel == null) { Note = "no AI panel"; yield break; }
            var home = _aiStaged ? _aiFocus : G(177f, 65f);
            var look = home + new Vector3(10f, 1f, -6f);
            Cam.Play(CinematicCamera.Dolly(new Pose(look + new Vector3(-24f, 16f, -24f), look, 44f),
                                           new Pose(look + new Vector3(-22f, 14.5f, -22f), look, 43f), CinematicCamera.Smooth), RecordSeconds);
            bool open = TrailerStage.GetField(panel, "_open") is bool o && o;
            if (!open) TrailerStage.Call(panel, "Toggle");
            yield return Seconds(0.5f);
            yield return Cue();
            yield return At(0.6f);
            TrailerStage.Call(panel, "OpenTeach");
            yield return At(1.8f);
            // click the army head until it reads HOLD ("Bekle"): legal in every phase (others can be refused)
            var idx = TrailerStage.GetField(panel, "_teachIdx") as int[];
            var opts = LayaHeads.Options(LayaHeads.Army);
            int hold = System.Array.IndexOf(opts, TeachArmy);
            for (int k = 0; k < opts.Length && idx != null && hold >= 0 && idx[2] != hold; k++)
            {
                TrailerStage.Call(panel, "CycleHead", 2);
                yield return At(TimelineTime + 0.22f);
            }
            yield return At(2.6f);
            var note = TrailerStage.GetField(panel, "_teachNote") as TMPro.TMP_InputField;
            const string txt = "Önce köylülerine baskın yap.";
            for (int i = 1; i <= txt.Length; i++)
            {
                if (note != null) { note.text = txt.Substring(0, i); note.caretPosition = i; }
                yield return At(2.6f + i * 0.05f);
            }
            yield return At(4.4f);
            TrailerStage.Call(panel, "OnTeachSend");
            float t1 = TimelineTime;
            while (TimelineTime < t1 + 3f)
            {
                var st = TrailerStage.GetField(panel, "_teachStatus") as TMPro.TextMeshProUGUI;
                if (st != null && !string.IsNullOrEmpty(st.text) && st.text != "Öğretiliyor...") { Note = "teach: " + st.text; break; }
                yield return null;
            }
        }

        public static int AiFood = 80, AiPopRoom = 10, AiExtraWorkers = 10;

        static void SetBank(PlayerSlot slot, int wood, int food, int gold, int stone)
        {
            var ps = PlayerState.Get(slot);
            if (ps == null) return;
            int cw = ps.GetResource(ResourceType.Wood), cf = ps.GetResource(ResourceType.Food), cg = ps.GetResource(ResourceType.Gold), cs = ps.GetResource(ResourceType.Stone);
            ps.TrySpendResources(new ResourceBag(Mathf.Max(0, cw - wood), Mathf.Max(0, cf - food), Mathf.Max(0, cg - gold), Mathf.Max(0, cs - stone)));
            ps.AddResources(new ResourceBag(Mathf.Max(0, wood - cw), Mathf.Max(0, food - cf), Mathf.Max(0, gold - cg), Mathf.Max(0, stone - cs)));
        }

        /// <summary>Which head I3 cycles once (0 production, 1 workers, 2 army); settable from eval for a retake.</summary>
        public static int TeachHead = 2;
        public static string TeachArmy = "HOLD";
    }
}
