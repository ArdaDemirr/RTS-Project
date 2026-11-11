using System;
using System.IO;
using System.Linq;
using Emberfront.AI.Execution;
using Emberfront.AI.Gateway;
using Emberfront.AI.Snapshot;
using Emberfront.AI.Validation;
using Emberfront.Core;
using Newtonsoft.Json;
using Newtonsoft.Json.Linq;
using UnityEditor;
using UnityEngine;

namespace Emberfront.Editor.AI
{
    /// <summary>
    /// Demo window for the AI plan validator: replays fixture/pasted plans through AiPlanValidator (valid and rejected ones
    /// without needing the LLM), executes approved plans in Play mode, simulates a stale snapshot against the gateway and
    /// previews the fog-filtered snapshot.
    /// </summary>
    public class PlanReplayWindow : EditorWindow
    {
        const string MatchId = "editor-demo";
        static readonly Color Good = new Color(0.35f, 0.85f, 0.4f);
        static readonly Color Bad = new Color(0.95f, 0.35f, 0.35f);
        static readonly Color Warn = new Color(0.95f, 0.75f, 0.25f);

        [MenuItem("Emberfront/AI/Plan Replay")]
        static void Open() => GetWindow<PlanReplayWindow>("AI Plan Replay").Show();

        string[] _files = new string[0];
        int _fileIndex = -1;
        string _json = "";
        PlayerSlot _slot = PlayerSlot.None;   // None = not chosen, resolved to GameAuthority.LocalSlot
        PlanValidationReport _report;
        string _validateError;
        PlanExecutionReport _exec;

        string _question = "How should I defend my base?";
        float _age = 15f;
        bool _asking;
        AskResult _askResult;
        string _snapshotText;

        Vector2 _scroll, _jsonScroll, _snapScroll;
        GUIStyle _wrap;

        static string PlansDir => Path.GetFullPath(Path.Combine(Application.dataPath, "..", "ai", "fixtures", "plans"));

        void OnEnable() => RefreshFiles();

        void RefreshFiles()
        {
            try { _files = Directory.Exists(PlansDir) ? Directory.GetFiles(PlansDir, "*.json").OrderBy(f => f).ToArray() : new string[0]; }
            catch (Exception) { _files = new string[0]; }
        }

        PlayerSlot Slot => _slot == PlayerSlot.None ? GameAuthority.LocalSlot : _slot;

        void OnGUI()
        {
            if (_wrap == null) _wrap = new GUIStyle(EditorStyles.label) { wordWrap = true, richText = false };
            _scroll = EditorGUILayout.BeginScrollView(_scroll);

            DrawPlanSection();
            EditorGUILayout.Space(10);
            DrawStaleSection();
            EditorGUILayout.Space(10);
            DrawSnapshotSection();

            EditorGUILayout.EndScrollView();
        }

        // ---- plan replay ----

        void DrawPlanSection()
        {
            EditorGUILayout.LabelField("Plan replay", EditorStyles.boldLabel);

            EditorGUILayout.BeginHorizontal();
            var names = _files.Select(f => Path.GetFileName(f)).ToArray();
            int pick = EditorGUILayout.Popup("Fixture", _fileIndex, names.Length == 0 ? new[] { "(none in ai/fixtures/plans)" } : names);
            if (pick != _fileIndex && names.Length > 0) { _fileIndex = pick; LoadFixture(); }
            if (GUILayout.Button("Reload list", GUILayout.Width(90))) RefreshFiles();
            EditorGUILayout.EndHorizontal();

            _slot = (PlayerSlot)EditorGUILayout.EnumPopup("Slot (None = local)", _slot);
            EditorGUILayout.LabelField("Using slot: " + Slot, EditorStyles.miniLabel);

            EditorGUILayout.LabelField("Plan JSON (edit or paste)");
            _jsonScroll = EditorGUILayout.BeginScrollView(_jsonScroll, GUILayout.Height(150));
            _json = EditorGUILayout.TextArea(_json, GUILayout.ExpandHeight(true));
            EditorGUILayout.EndScrollView();

            EditorGUILayout.BeginHorizontal();
            if (GUILayout.Button("Validate", GUILayout.Height(24))) Validate();
            using (new EditorGUI.DisabledScope(!Application.isPlaying || _report == null || !_report.IsValid))
            {
                if (GUILayout.Button("Execute (approve)", GUILayout.Height(24))) Execute();
            }
            EditorGUILayout.EndHorizontal();
            if (!Application.isPlaying)
                EditorGUILayout.HelpBox("Edit mode: schema check works; game-state checks may report missing buildings/units. Execute needs Play mode.", MessageType.Info);

            if (_validateError != null) Line(_validateError, Bad);
            if (_report != null) DrawReport(_report);
            if (_exec != null) DrawExecution(_exec);
        }

        void LoadFixture()
        {
            try
            {
                _json = File.ReadAllText(_files[_fileIndex]);
                _report = null; _exec = null; _validateError = null;
                GUI.FocusControl(null);
            }
            catch (Exception e) { _validateError = "Could not read file: " + e.Message; }
        }

        void Validate()
        {
            _exec = null; _validateError = null; _report = null;
            try { _report = AiPlanValidator.ValidateJson(_json, Slot); }
            catch (Exception e) { _validateError = "Validator threw " + e.GetType().Name + ": " + e.Message; }
        }

        void Execute()
        {
            Validate();   // state may have changed since the last click; the executor validates once more itself
            if (_report == null || !_report.IsValid) return;
            try { _exec = AiPlanExecutor.Execute(_report.Plan, Slot); }
            catch (Exception e) { _validateError = "Executor threw " + e.GetType().Name + ": " + e.Message; }
        }

        void DrawReport(PlanValidationReport r)
        {
            EditorGUILayout.Space(4);
            Line(r.IsValid ? "VALID plan (" + r.Actions.Count + " action(s))" : "REJECTED plan", r.IsValid ? Good : Bad, true);
            Line("Schema: " + (r.SchemaOk ? "OK" : "FAILED"), r.SchemaOk ? Good : Bad);
            foreach (var issue in r.PlanIssues) Line("Plan issue: " + issue.Code + " - " + issue.Message, Bad);
            foreach (var a in r.Actions)
                Line((a.Ok ? "✓ " : "✗ ") + "#" + a.Index + " " + SafeAction(a.Action) +
                     (a.Ok ? "" : "   [" + a.ErrorCode + "] " + a.Message), a.Ok ? Good : Bad);
        }

        void DrawExecution(PlanExecutionReport e)
        {
            EditorGUILayout.Space(4);
            Line("Execution: " + e.SubmittedCount + "/" + e.Actions.Count + " action(s) submitted", e.SubmittedCount > 0 ? Good : Warn, true);
            foreach (var a in e.Actions)
            {
                Color c = !a.Submitted ? Bad : (a.HostAccepted == false ? Warn : Good);
                string text;
                if (a.Submitted)
                    text = "#" + a.Index + " " + SafeAction(a.Action) + " sent (" + a.Commands.Count + " cmd)" +
                           (a.HostAccepted == true ? ", host accepted"
                            : a.HostAccepted == false ? ", host rejected: " + a.ErrorCode + " " + a.Message
                            : ", host answer pending");
                else
                    text = "#" + a.Index + " " + SafeAction(a.Action) + " skipped: " + a.ErrorCode + " " + a.Message;
                Line(text, c);
            }
        }

        static string SafeAction(AiAction a) { return a == null ? "<null>" : a.ToString(); }

        // ---- stale state ----

        void DrawStaleSection()
        {
            EditorGUILayout.LabelField("Stale-state simulator (Play mode + gateway)", EditorStyles.boldLabel);
            _question = EditorGUILayout.TextField("Question", _question);
            _age = EditorGUILayout.Slider("Snapshot age (s)", _age, 0f, 30f);
            if (_age > 10f) Line("Above 10 s: the gateway should add a 'Snapshot is N s old' warning.", Warn);

            using (new EditorGUI.DisabledScope(!Application.isPlaying || _asking))
            {
                if (GUILayout.Button(_asking ? "Asking..." : "Ask gateway", GUILayout.Height(24))) AskGateway();
            }
            if (!Application.isPlaying) EditorGUILayout.HelpBox("Enter Play mode to build a snapshot.", MessageType.Info);

            if (_askResult == null) return;
            if (!_askResult.Ok)
            {
                Line("Gateway: " + _askResult.ErrorCode + " - " + _askResult.Message, Bad);
                return;
            }
            var env = _askResult.Envelope;
            Line("Answer received (route " + env.route + ", llm " + env.llm + ", " + env.latency_ms.ToString("0") + " ms)", Good, true);
            if (env.warnings == null || env.warnings.Count == 0) Line("Warnings: none", Good);
            else foreach (var w in env.warnings) Line("Warning: " + w, Warn);
            if (env.plan != null)
            {
                string conf = env.plan.confidence.HasValue ? env.plan.confidence.Value.ToString("0.##") : "n/a";
                Line("Confidence: " + conf + "   Actions: " + (env.plan.actions != null ? env.plan.actions.Count : 0), null);
            }
            if (!string.IsNullOrEmpty(env.explanation)) Line("Explanation: " + env.explanation, null);
            if (!string.IsNullOrEmpty(env.RawPlanJson) && GUILayout.Button("Load this plan into the replay box"))
            {
                try { _json = JToken.Parse(env.RawPlanJson).ToString(Formatting.Indented); }
                catch (Exception) { _json = env.RawPlanJson; }
                _report = null; _exec = null;
            }
        }

        async void AskGateway()
        {
            _asking = true; _askResult = null;
            Repaint();
            try
            {
                string snap = AiSnapshotBuilder.BuildJson(GameAuthority.LocalSlot, MatchId);
                var client = new AiGatewayClient();
                _askResult = await client.Ask(_question, snap, MatchId, default, _age);
            }
            catch (Exception e)
            {
                _askResult = AskResult.Fail(GatewayErrors.Offline, "Failed: " + e.GetType().Name + " " + e.Message);
            }
            _asking = false;
            Repaint();
        }

        // ---- snapshot preview ----

        void DrawSnapshotSection()
        {
            EditorGUILayout.LabelField("Snapshot preview (Play mode)", EditorStyles.boldLabel);
            using (new EditorGUI.DisabledScope(!Application.isPlaying))
            {
                if (GUILayout.Button("Snapshot preview", GUILayout.Height(24)))
                {
                    try
                    {
                        string raw = AiSnapshotBuilder.BuildJson(GameAuthority.LocalSlot, MatchId);
                        _snapshotText = JToken.Parse(raw).ToString(Formatting.Indented);
                    }
                    catch (Exception e) { _snapshotText = "Could not build snapshot: " + e.GetType().Name + " " + e.Message; }
                }
            }
            if (string.IsNullOrEmpty(_snapshotText)) return;
            EditorGUILayout.LabelField("Local slot " + GameAuthority.LocalSlot + " view only (hidden enemies must be absent).", EditorStyles.miniLabel);
            _snapScroll = EditorGUILayout.BeginScrollView(_snapScroll, GUILayout.Height(260));
            EditorGUILayout.TextArea(_snapshotText, GUILayout.ExpandHeight(true));
            EditorGUILayout.EndScrollView();
        }

        // ---- helpers ----

        void Line(string text, Color? color, bool bold = false)
        {
            var old = GUI.contentColor;
            if (color.HasValue) GUI.contentColor = color.Value;
            var style = new GUIStyle(_wrap) { fontStyle = bold ? FontStyle.Bold : FontStyle.Normal };
            EditorGUILayout.LabelField(text, style);
            GUI.contentColor = old;
        }
    }
}
