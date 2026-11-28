using System;
using System.Collections.Generic;
using System.Globalization;
using System.Text;
using System.Threading;
using Emberfront.AI.Execution;
using Emberfront.AI.Gateway;
using Emberfront.AI.Snapshot;
using Emberfront.AI.Validation;
using Emberfront.Core;
using Emberfront.Gameplay;
using Emberfront.UI.TacticalHUD;
using TMPro;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.InputSystem;
using UnityEngine.UI;

namespace Emberfront.UI.AiCommander
{
    /// <summary>
    /// In-game AI Commander (key K): ask a question, see the answer, the tool trace, the plan with its live validation,
    /// and approve / reject / ask why. Built entirely in code under the TacticalHUD canvas.
    /// Only a schema-valid, validator-approved, player-approved plan is ever executed (all-or-nothing in the MVP).
    /// </summary>
    public class AiCommanderPanel : MonoBehaviour
    {
        const float Width = 620f;
        const float TopMargin = 60f;      // flush below 60px TopBar
        const float BottomMargin = 462f;  // extends slightly down while staying safely above GlobalQueueUI (top @ 456px)
        const float PortraitWidth = 176f;
        const float PortraitHeight = 132f;
        const float HeaderLeft = PortraitWidth + 18f; // 8px margin + 176px portrait + 10px gap

        static readonly Color BgColor = new Color(0.08f, 0.07f, 0.06f, 0.96f);
        static readonly Color Gold = new Color(0.90f, 0.70f, 0.30f);
        static readonly Color Green = new Color(0.45f, 0.90f, 0.45f);
        static readonly Color Red = new Color(1f, 0.40f, 0.35f);
        static readonly Color Yellow = new Color(1f, 0.85f, 0.25f);
        static readonly Color Dim = new Color(0.70f, 0.68f, 0.62f);

        // set from the input field's select/deselect events; ChatUI uses it so Enter in our field does not open chat
        static bool _inputFocused;
        static int _inputFocusFrame = -10;
        public static bool InputFocused => _inputFocused || Time.frameCount - _inputFocusFrame <= 1;

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
        static void ResetStatics() { _inputFocused = false; _inputFocusFrame = -10; }

        RectTransform _rt;
        TMP_FontAsset _font;
        Sprite _panelBgSprite;
        Sprite _buttonSprite;
        Sprite _barSprite;
        TMP_InputField _input;
        Button _sendBtn, _cancelBtn, _toggleTabBtn;
        TextMeshProUGUI _statusTxt, _hintTxt, _toggleTabArrow;
        RawImage _portraitView;
        RectTransform _content;
        ScrollRect _scroll;

        AiGatewayClient _client;
        CancellationTokenSource _cts;
        bool _busy;
        float _askStart;

        bool _open;
        float _slide;   // 0 = hidden, 1 = shown

        // state shown in the scroll area
        AiEnvelope _env;
        bool _planPending;
        PlanValidationReport _report;
        string _reportSig = "";
        float _nextRevalidate;
        float _nextLayaRevalidate;
        readonly List<(string text, Color color)> _resultLines = new List<(string, Color)>();
        string _notice;
        Color _noticeColor = Dim;
        string _whyText;       // explanation of the CURRENT plan, shown inside the plan card (the card itself is kept)
        bool _whyAsking;

        // Laya (instant decision layer) answer, shown above the slower LLM answer
        LayaResponse _laya;
        bool _layaPending;
        PlanValidationReport _layaReport;
        string _layaSig = "";
        bool _llmWaiting;
        readonly List<(string text, Color color)> _layaResultLines = new List<(string, Color)>();

        // proactive threat suggestion: Laya only (never the LLM on its own), shown as the Laya card with a threat header
        const float ThreatScanInterval = 0.5f;
        const float ThreatAutoDismiss = 20f;
        const int ThreatLayaTimeoutMs = 3000;
        readonly ThreatTrigger _threatTrigger = new ThreatTrigger();
        readonly ThreatSensor _threatSensor = new ThreatSensor();
        float _nextThreatScan;
        bool _threatInFlight;
        CancellationTokenSource _threatCts;
        string _threatHeader;      // non-null while the current Laya card is a threat suggestion
        float _threatShownAt;
        bool _threatTouched;
        Button _threatToast;

        // teach panel (key T)
        GameObject _teachRoot;
        bool _teachOpen;
        bool _teachBusy;
        float _teachCloseAt = -1f;
        readonly int[] _teachIdx = new int[3];
        readonly Button[] _teachBtns = new Button[3];
        TMP_InputField _teachNote;
        Button _teachSend;
        TextMeshProUGUI _teachStatus;
        CancellationTokenSource _teachCts;
        static readonly string[] HeadKeys = { LayaHeads.Production, LayaHeads.Workers, LayaHeads.Army };

        void Awake()
        {
            _rt = (RectTransform)transform;
            var hud = TacticalHUDController.Instance;
            var anyText = hud != null ? hud.GetComponentInChildren<TMP_Text>(true) : null;
            _font = HudTypography.DefaultFont != null ? HudTypography.DefaultFont : (anyText != null ? anyText.font : TMP_Settings.defaultFontAsset);
            ResolveHudSprites(hud);
            _client = new AiGatewayClient();
            CommandBus.OnResult += OnHostResult;
            BuildUi();
            // [AI: K] TopBar hint text removed per UI polish request; K shortcut remains active in Update().
            BuildTeachPanel();
            BuildThreatToast();
            _slide = 0f;
            Apply();
            RebuildContent();
        }

        void ResolveHudSprites(TacticalHUDController hud)
        {
            if (hud != null)
            {
                var imgs = hud.GetComponentsInChildren<Image>(true);
                for (int i = 0; i < imgs.Length; i++)
                {
                    var sp = imgs[i].sprite;
                    if (sp == null) continue;
                    if (_panelBgSprite == null && sp.name == "mid_background") _panelBgSprite = sp;
                    else if (_buttonSprite == null && sp.name == "button2") _buttonSprite = sp;
                    else if (_barSprite == null && sp.name == "name_bar2") _barSprite = sp;
                    if (_panelBgSprite != null && _buttonSprite != null && _barSprite != null) break;
                }
            }
#if UNITY_EDITOR
            if (_panelBgSprite == null) _panelBgSprite = UnityEditor.AssetDatabase.LoadAssetAtPath<Sprite>("Assets/_Project/Art/UI/Gui_parts/mid_background.png");
            if (_buttonSprite == null) _buttonSprite = UnityEditor.AssetDatabase.LoadAssetAtPath<Sprite>("Assets/_Project/Art/UI/Gui_parts/button2.png");
            if (_barSprite == null) _barSprite = UnityEditor.AssetDatabase.LoadAssetAtPath<Sprite>("Assets/_Project/Art/UI/Gui_parts/name_bar2.png");
#endif
        }

        void StylePanelPlate(Image img)
        {
            if (img == null) return;
            if (_panelBgSprite != null)
            {
                img.sprite = _panelBgSprite;
                img.type = Image.Type.Sliced;
                img.pixelsPerUnitMultiplier = 2.0f;
                img.color = Color.white;
            }
            else
            {
                img.color = BgColor;
            }
        }

        // online client: actions sent but not yet answered; the host only sends rejections back (CommandBus.OnResult)
        readonly List<(ActionExecution exec, List<(string text, Color color)> lines, int index, float sentAt)> _awaitHost =
            new List<(ActionExecution, List<(string, Color)>, int, float)>();

        // the host only answers rejections: quiet for this long means accepted
        const float HostAckSeconds = 2.5f;

        void ResolveAwaitedAsOk()
        {
            bool changed = false;
            for (int i = _awaitHost.Count - 1; i >= 0; i--)
            {
                var e = _awaitHost[i];
                if (Time.unscaledTime - e.sentAt < HostAckSeconds) continue;
                _awaitHost.RemoveAt(i);
                if (e.index < e.lines.Count && e.lines[e.index].text.StartsWith("[..]"))
                {
                    string what = e.exec.Action != null ? e.exec.Action.ToString() : "?";
                    e.lines[e.index] = ($"[OK] {what}", Green);
                    changed = true;
                }
            }
            if (changed) RebuildContent();
        }

        void OnHostResult(GameCommand cmd, CommandResult result)
        {
            if (result.Ok || cmd == null || _awaitHost.Count == 0) return;
            int hit = -1;
            for (int i = 0; i < _awaitHost.Count && hit < 0; i++)
                if (_awaitHost[i].exec.Commands.Contains(cmd)) hit = i;
            // only commands of this AI plan match (never the player's own orders); a rejected split part is a copy and is not matched
            if (hit < 0) return;
            var e = _awaitHost[hit];
            _awaitHost.RemoveAt(hit);
            if (e.index < e.lines.Count && e.lines[e.index].text.StartsWith("[..]"))
            {
                string what = e.exec.Action != null ? e.exec.Action.ToString() : "?";
                e.lines[e.index] = ($"[X] {what}: {TrReason(result.Code, result.Message)}", Red);
                RebuildContent();
            }
        }

        void OnDestroy()
        {
            CommandBus.OnResult -= OnHostResult;
            try { _cts?.Cancel(); } catch { /* ignore */ }
            try { _teachCts?.Cancel(); } catch { /* ignore */ }
            try { _threatCts?.Cancel(); } catch { /* ignore */ }
            if (_threatToast != null) Destroy(_threatToast.gameObject);
            if (_hintTxt != null) Destroy(_hintTxt.gameObject);
            if (_teachRoot != null) Destroy(_teachRoot);
        }

        // ── input / animation ──────────────────────────────────────────────

        void Update()
        {
            if (_awaitHost.Count > 0) ResolveAwaitedAsOk();
            bool fieldFocused = (_input != null && _input.isFocused) || (_teachNote != null && _teachNote.isFocused);
            if (_inputFocused && !fieldFocused && Time.frameCount - _inputFocusFrame > 2) _inputFocused = false;   // a hidden field never sends onDeselect
            if (fieldFocused) { _inputFocusFrame = Time.frameCount; TextInputFocus.MarkTyping(); }
            ReleaseIdleFieldSelection();

            var kb = Keyboard.current;
            if (kb != null && kb.kKey.wasPressedThisFrame && !IsTypingSomewhere()) Toggle();
            if (kb != null && kb.tKey.wasPressedThisFrame && !IsTypingSomewhere()) ToggleTeach();
            if (_teachOpen && _teachCloseAt > 0f && Time.unscaledTime >= _teachCloseAt) CloseTeach();

            float target = _open ? 1f : 0f;
            if (!Mathf.Approximately(_slide, target))
            {
                _slide = Mathf.MoveTowards(_slide, target, Time.unscaledDeltaTime * 5f);
                Apply();
            }

            if (_busy)
            {
                _statusTxt.color = Yellow;
                _statusTxt.text = $"Düşünüyor... {(int)(Time.unscaledTime - _askStart)} sn";
            }

            if (_open && _planPending && Time.unscaledTime >= _nextRevalidate)
            {
                _nextRevalidate = Time.unscaledTime + 0.5f;
                var fresh = Validate(_env);
                string sig = Signature(fresh);
                _report = fresh;
                if (sig != _reportSig) { _reportSig = sig; RebuildContent(); }
            }

            if (_open && _layaPending && _laya != null && Time.unscaledTime >= _nextLayaRevalidate)
            {
                _nextLayaRevalidate = Time.unscaledTime + 0.5f;
                var fresh = ValidatePlan(_laya.Plan, _laya.RawPlanJson);
                string sig = Signature(fresh);
                _layaReport = fresh;
                if (sig != _layaSig) { _layaSig = sig; RebuildContent(); }
            }

            if (_hintTxt != null) _hintTxt.color = _open ? Gold : Dim;
            SyncSoldierPortrait();

            if (Time.unscaledTime >= _nextThreatScan)
            {
                _nextThreatScan = Time.unscaledTime + ThreatScanInterval;
                TickThreat();
            }
            UpdateThreatCard();
        }

        GameObject _selTracked;
        int _selSinceFrame;

        // An unfocused AI/teach field that is still the EventSystem selection would be re-focused by the next Esc
        // (TMP OnCancel), e.g. the Esc that cancels a building ghost. Drop the selection once the field is idle.
        void ReleaseIdleFieldSelection()
        {
            var es = EventSystem.current;
            var sel = es != null ? es.currentSelectedGameObject : null;
            if (sel != _selTracked) { _selTracked = sel; _selSinceFrame = Time.frameCount; }
            bool ours = sel != null && ((_input != null && sel == _input.gameObject) || (_teachNote != null && sel == _teachNote.gameObject));
            if (!ours) return;
            int idle = Time.frameCount - Math.Max(_selSinceFrame, _inputFocusFrame);
            if (TextInputFocus.ShouldReleaseIdleField(sel, idle)) es.SetSelectedGameObject(null);
        }

        // ── proactive threat suggestion ────────────────────────────────────

        static bool MatchIsOver() => MatchController.Instance != null && MatchController.Instance.IsOver;

        void TickThreat()
        {
            var slot = GameAuthority.LocalSlot;
            bool isPlayer = slot == PlayerSlot.P1 || slot == PlayerSlot.P2;
            ThreatScan scan = default;
            try { if (isPlayer) scan = _threatSensor.Scan(slot); }
            catch (Exception e) { Debug.LogWarning("[AI] threat scan failed: " + e.Message); return; }

            var input = new ThreatInput
            {
                Now = Time.unscaledTime,
                Enabled = AiThreatSettings.Enabled,
                IsLocalPlayer = isPlayer,
                MatchOver = MatchIsOver(),
                RequestInFlight = _busy || _threatInFlight || _teachBusy || _layaPending || _planPending,
                Typing = InputFocused || IsTypingSomewhere() || Emberfront.UI.Menu.InGameMenu.IsOpen,
                UnderAttack = scan.UnderAttack,
                NearEnemyMilitary = scan.NearMilitary,
            };
            var reason = _threatTrigger.Tick(input);
            if (reason != ThreatReason.None) AskThreatAsync(reason, scan);
        }

        async void AskThreatAsync(ThreatReason reason, ThreatScan scan)
        {
            var slot = GameAuthority.LocalSlot;
            string header = ThreatText.Header(reason, scan);
            string question = ThreatText.Question(reason, scan);
            string snapshot;
            try { snapshot = AiSnapshotBuilder.BuildJson(slot, AiCommanderStats.MatchId); }
            catch (Exception e) { Debug.LogWarning("[AI] threat snapshot failed: " + e.Message); _threatTrigger.Skipped(Time.unscaledTime); return; }

            _threatInFlight = true;
            var cts = new CancellationTokenSource(ThreatLayaTimeoutMs);
            _threatCts = cts;
            LayaResult lr;
            try { lr = await _client.AskLaya(question, snapshot, AiCommanderStats.MatchId, cts.Token); }
            catch (Exception e) { lr = LayaResult.From(AskResult.Fail(GatewayErrors.BadResponse, e.GetType().Name)); }
            if (this == null) return;
            _threatInFlight = false;
            if (_threatCts == cts) _threatCts = null;
            cts.Dispose();

            var r = lr != null ? lr.Response : null;
            if (lr == null || !lr.Ok || r == null || !r.IsGameRoute || !r.Confident || !r.HasActions)
            {
                string why = lr == null ? "null" : !lr.Ok ? (lr.ErrorCode ?? "error") : r == null ? "no response" : !r.IsGameRoute ? "not a game route" : !r.Confident ? "not confident" : "no actions";
                // the episode stays open: retry soon (a gateway error waits a full cooldown so a dead gateway is not hammered)
                bool gatewayError = lr == null || !lr.Ok || r == null;
                _threatTrigger.Skipped(Time.unscaledTime, gatewayError ? _threatTrigger.Cooldown : -1f);
                Debug.Log($"[AI] threat suggestion skipped ({why}), retry later: {question}");
                return;
            }
            // the player started something meanwhile, or the match ended: keep their screen as it is
            if (_busy || _layaPending || _planPending || MatchIsOver())
            {
                _threatTrigger.Skipped(Time.unscaledTime);
                Debug.Log("[AI] threat suggestion dropped (panel busy)");
                return;
            }
            _threatTrigger.Shown(Time.unscaledTime);

            _env = null; _planPending = false; _report = null; _resultLines.Clear(); _notice = null; _whyText = null;
            _threatHeader = header;
            _threatShownAt = Time.unscaledTime;
            _threatTouched = _open;   // panel already open: the player sees the card, so no auto-dismiss
            Debug.Log($"[AI] threat suggestion shown: {header} | {question} | {r.Production}/{r.Workers}/{r.Army} conf={r.Confidence:0.00}");
            ShowLaya(r);
            PostToMcp("Tehdit: " + header);
        }

        void UpdateThreatCard()
        {
            if (_threatHeader != null && _laya == null) _threatHeader = null;
            bool pending = _threatHeader != null && _layaPending;
            if (pending && !_threatTouched && !_whyAsking && Time.unscaledTime - _threatShownAt >= ThreatAutoDismiss)
            {
                Debug.Log("[AI] threat suggestion auto-dismissed (untouched)");
                DismissThreat(null);
                pending = false;
            }
            if (_threatToast != null)
            {
                bool show = pending && !_open;
                if (_threatToast.gameObject.activeSelf != show)
                {
                    _threatToast.gameObject.SetActive(show);
                    if (show) _threatToast.transform.SetAsLastSibling();
                }
            }
        }

        /// <summary>Removes the threat card. No game state changes; only UI fields are cleared.</summary>
        void DismissThreat(string resultLine)
        {
            _laya = null; _layaPending = false; _layaReport = null; _layaResultLines.Clear();
            _threatHeader = null; _whyText = null;
            if (resultLine != null) { _resultLines.Clear(); _resultLines.Add((resultLine, Dim)); }
            RebuildContent();
        }

        void OnThreatReject()
        {
            if (_threatHeader == null) return;
            AiCommanderStats.Rejected++;
            Debug.Log("[AI] threat suggestion rejected by player");
            DismissThreat("Öneri reddedildi. Hiçbir şey değişmedi.");
        }

        void OnThreatWhy()
        {
            if (_busy || _laya == null || !_layaPending || _threatHeader == null) return;
            _threatTouched = true;
            var l = _laya;
            string q = $"Tehdit: {_threatHeader}. Önerin: Üretim {LayaHeads.Label(l.Production)}, İşçiler {LayaHeads.Label(l.Workers)}, Ordu {LayaHeads.Label(l.Army)}. Bu planı neden öneriyorsun? Kısaca açıkla.";
            q = q.Replace("\n", " ");
            if (q.Length > AiGatewayClient.MaxQuestionLength) q = q.Substring(0, AiGatewayClient.MaxQuestionLength - 3) + "...";
            AskAsync(q, true);
        }

        void BuildThreatToast()
        {
            if (_rt.parent == null) return;
            _threatToast = MakeButton(_rt.parent, "AI önerisi var — K", new Color(0.55f, 0.16f, 0.14f));
            _threatToast.gameObject.name = "AiThreatToast";
            var trt = (RectTransform)_threatToast.transform;
            trt.anchorMin = trt.anchorMax = trt.pivot = new Vector2(1f, 1f);
            trt.anchoredPosition = new Vector2(-44f, -(TopMargin + 12f));
            trt.sizeDelta = new Vector2(220f, 38f);
            _threatToast.onClick.AddListener(() => { if (!_open) Toggle(); });
            _threatToast.gameObject.SetActive(false);
        }

        void SyncSoldierPortrait()
        {
            var hud = TacticalHUDController.Instance;
            var mcp = hud != null ? hud.McpViewport : null;
            if (mcp == null) return;

            bool needsRender = _open || _slide > 0.01f;
            mcp.ExternalPortraitRequested = needsRender;
            if (needsRender && _portraitView != null && _portraitView.texture != mcp.PortraitRenderTexture && mcp.PortraitRenderTexture != null)
            {
                _portraitView.texture = mcp.PortraitRenderTexture;
                _portraitView.color = Color.white;
            }
        }

        static bool IsTypingSomewhere() => TextInputFocus.IsTyping;

        void Toggle()
        {
            _open = !_open;
            if (_open && _threatHeader != null) _threatTouched = true;   // the player looks at the suggestion: no auto-dismiss
            if (_open) _rt.SetAsLastSibling();
            else if (_input != null) { _input.DeactivateInputField(); _inputFocused = false; }
            UpdateToggleArrowGlyph();
        }

        void UpdateToggleArrowGlyph()
        {
            if (_toggleTabArrow != null)
            {
                _toggleTabArrow.text = _open ? ">" : "<";
            }
        }

        void Apply()
        {
            float t = 1f - Mathf.Pow(1f - _slide, 3f);
            _rt.anchoredPosition = new Vector2((1f - t) * Width, (BottomMargin - TopMargin) * 0.5f);
            bool vis = _slide > 0.001f;
            foreach (Transform c in transform)
            {
                if (c == null) continue;
                if (_toggleTabBtn != null && c == _toggleTabBtn.transform)
                {
                    if (!c.gameObject.activeSelf) c.gameObject.SetActive(true);
                    continue;
                }
                if (_cancelBtn != null && c == _cancelBtn.transform) continue;
                if (c.gameObject.activeSelf != vis) c.gameObject.SetActive(vis);
            }
            if (_cancelBtn != null)
            {
                if (!vis) _cancelBtn.gameObject.SetActive(false);
                else _cancelBtn.gameObject.SetActive(_busy);
            }
            var img = GetComponent<Image>();
            if (img != null) img.raycastTarget = vis;
            UpdateToggleArrowGlyph();
        }

        // ── asking ─────────────────────────────────────────────────────────

        void OnSend()
        {
            if (_busy) return;
            string q = _input.text;
            if (string.IsNullOrWhiteSpace(q)) { SetNotice("Önce bir soru yazın.", Yellow); return; }
            _input.text = "";
            AskAsync(q.Trim());
        }

        void OnSubmitText(string _)
        {
            OnSend();
        }

        async void AskAsync(string question, bool why = false)
        {
            if (_busy) return;
            var slot = GameAuthority.LocalSlot;
            if (slot != PlayerSlot.P1 && slot != PlayerSlot.P2)
            {
                SetNotice("AI komutan yalnızca oyuncular için çalışır.", Red);
                return;
            }

            string snapshot;
            try { snapshot = AiSnapshotBuilder.BuildJson(slot, AiCommanderStats.MatchId); }
            catch (Exception e)
            {
                Debug.LogWarning("[AI] snapshot failed: " + e.Message);
                SetNotice("Oyun durumu okunamadı (snapshot hatası).", Red);
                return;
            }

            AiCommanderStats.Questions++;
            _busy = true;
            _whyAsking = why;
            if (why) RebuildContent();   // NEDEN? button greys out while waiting
            _askStart = Time.unscaledTime;
            if (!why) ShowMcpThinking();
            _cancelBtn.gameObject.SetActive(true);
            _sendBtn.interactable = false;
            _cts = new CancellationTokenSource();
            var cts = _cts;
            if (!why)
            {
                try { _threatCts?.Cancel(); } catch { /* ignore */ }   // the player's own question wins over a threat suggestion
                _threatHeader = null;
                _laya = null; _layaPending = false; _layaReport = null; _layaResultLines.Clear();
                _env = null; _planPending = false; _report = null; _resultLines.Clear(); _notice = null; _whyText = null;
                _llmWaiting = true;
                RebuildContent();
                LayaResult lr;
                try { lr = await _client.AskLaya(question, snapshot, AiCommanderStats.MatchId, cts.Token); }
                catch (Exception e)
                {
                    Debug.LogWarning("[AI] laya failed: " + e.GetType().Name);
                    lr = LayaResult.From(AskResult.Fail(GatewayErrors.BadResponse, "unexpected"));
                }
                if (this == null) return;
                // a failed Laya is not fatal: the LLM call below reports gateway problems the usual way
                if (lr.Ok) ShowLaya(lr.Response);
            }
            AskResult result;
            try { result = await _client.Ask(question, snapshot, AiCommanderStats.MatchId, cts.Token, 0f); }
            catch (Exception e)
            {
                Debug.LogWarning("[AI] ask failed: " + e.GetType().Name);
                result = AskResult.Fail(GatewayErrors.BadResponse, "unexpected");
            }
            if (this == null) return;

            _busy = false;
            _whyAsking = false;
            _llmWaiting = false;
            _cancelBtn.gameObject.SetActive(false);
            _sendBtn.interactable = true;
            if (_cts == cts) _cts = null;
            cts.Dispose();

            if (!result.Ok)
            {
                if (!why) ClearMcpStatus();
                _statusTxt.text = "";
                if (result.Cancelled) SetNotice("İstek iptal edildi.", Dim);
                else SetNotice(FriendlyError(result), Red);
                return;
            }
            if (why)
            {
                // keep the plan card (and Approve/Reject); only attach the explanation to it
                string ex = result.Envelope != null ? result.Envelope.explanation : null;
                _whyText = string.IsNullOrWhiteSpace(ex) ? "(açıklama yok)" : ex.Trim();
                _statusTxt.text = "";
                RebuildContent();
                return;
            }
            ShowAnswer(result.Envelope);
        }

        void OnCancel()
        {
            if (!_busy) return;
            try { _cts?.Cancel(); } catch { /* ignore */ }
        }

        static string FriendlyError(AskResult r)
        {
            switch (r.ErrorCode)
            {
                case GatewayErrors.Offline: return "AI sunucusu kapalı: ai/ klasöründe uvicorn'u başlatın (uvicorn gateway.app:app --port 8765).";
                case GatewayErrors.NoToken: return "Gateway anahtarı yok: GATEWAY_TOKEN ayarlayın (ai/.env).";
                case GatewayErrors.Unauthorized: return "Sunucu anahtarı reddetti: GATEWAY_TOKEN değerini kontrol edin.";
                case GatewayErrors.LlmUnavailable: return "Dil modeli ulaşılamıyor: Ollama'yı başlatın veya Groq anahtarı girin.";
                case GatewayErrors.AgentTimeout: return "AI zamanında cevap veremedi. Daha kısa bir soru deneyin.";
                case GatewayErrors.BadRequest: return "İstek reddedildi: " + (r.Message ?? "");
                case GatewayErrors.BadResponse: return "AI cevabı okunamadı. Tekrar deneyin.";
                case GatewayErrors.ServerError: return "AI sunucusunda hata oluştu. Tekrar deneyin.";
                default: return "AI hatası: " + (r.Message ?? r.ErrorCode);
            }
        }

        // ── answer / plan ──────────────────────────────────────────────────

        static PlanValidationReport Validate(AiEnvelope env) => ValidatePlan(env.plan, env.RawPlanJson);

        static PlanValidationReport ValidatePlan(ActionPlan plan, string rawJson)
        {
            var slot = GameAuthority.LocalSlot;
            if (plan != null) return AiPlanValidator.Validate(plan, slot);
            return AiPlanValidator.ValidateJson(rawJson ?? "{}", slot);
        }

        // -- Laya -----------------------------------------------------------

        void ShowLaya(LayaResponse laya)
        {
            if (laya == null || !laya.IsGameRoute) return;   // blocked / off_topic: no Laya card (the LLM answer still shows)
            _laya = laya;
            _layaResultLines.Clear();
            _layaReport = ValidatePlan(laya.Plan, laya.RawPlanJson);
            _layaSig = Signature(_layaReport);
            _layaPending = laya.Confident && (laya.HasActions || (laya.Plan == null && !string.IsNullOrEmpty(laya.RawPlanJson)));
            _nextLayaRevalidate = Time.unscaledTime + 0.5f;
            RebuildContent();
            if (_scroll != null) _scroll.verticalNormalizedPosition = 1f;
            if (laya.Confident)
                PostToMcp($"Laya: {LayaHeads.Label(laya.Production)}, {LayaHeads.Label(laya.Workers)}, {LayaHeads.Label(laya.Army)}");
        }

        void OnLayaApply()
        {
            if (_laya == null || !_layaPending) return;
            var report = ValidatePlan(_laya.Plan, _laya.RawPlanJson);
            _layaReport = report;
            _layaSig = Signature(report);

            int okCount = 0;
            foreach (var act in report.Actions) if (act.Ok) okCount++;
            if (!report.SchemaOk || okCount == 0)
            {
                // nothing can be sent: say why and keep the card so the player can retry
                _layaResultLines.Clear();
                _layaResultLines.Add(("Laya planı uygulanamadı: gönderilebilecek geçerli eylem yok.", Red));
                if (!report.SchemaOk) _layaResultLines.Add(("[X] Plan şemaya uymuyor.", Red));
                foreach (var i in report.PlanIssues) _layaResultLines.Add(($"[X] {TrReason(i.Code, i.Message)}", Red));
                foreach (var act in report.Actions)
                    if (!act.Ok) _layaResultLines.Add(($"[X] {(act.Action != null ? act.Action.ToString() : "?")}: {TrReason(act.ErrorCode, act.Message)}", Red));
                RebuildContent();
                return;
            }

            // valid actions are sent; the executor skips the invalid ones and reports them below
            PlanExecutionReport exec;
            try { exec = AiPlanExecutor.Execute(_laya.Plan, GameAuthority.LocalSlot); }
            catch (Exception e)
            {
                Debug.LogWarning("[AI] laya execute failed: " + e.Message);
                _layaResultLines.Clear();
                _layaResultLines.Add(("Laya planı uygulanamadı: " + e.Message, Red));
                RebuildContent();
                return;
            }
            AiCommanderStats.Approved++;
            _layaResultLines.Clear();
            int rejected = exec.Actions.Count - exec.SubmittedCount;
            _layaResultLines.Add(($"Laya planı uygulandı: {exec.SubmittedCount}/{exec.Actions.Count} eylem gönderildi" + (rejected > 0 ? $", {rejected} eylem reddedildi." : "."), Gold));
            _awaitHost.Clear();
            foreach (var a in exec.Actions)
            {
                bool ok = a.Submitted && a.HostAccepted != false;
                string what = a.Action != null ? a.Action.ToString() : "?";
                if (ok && a.HostAccepted == null)   // online client: the host has not answered (only rejections come back)
                {
                    _awaitHost.Add((a, _layaResultLines, _layaResultLines.Count, Time.unscaledTime));
                    _layaResultLines.Add(($"[..] {what}: gönderildi, host yanıtı bekleniyor", Gold));
                    continue;
                }
                _layaResultLines.Add((ok ? $"[OK] {what}" : $"[X] {what}: {TrReason(a.ErrorCode, a.Message)}", ok ? Green : Red));
            }
            _layaPending = false;
            _layaReport = null;
            RebuildContent();
        }

        /// <summary>Turkish player-facing reason for a validator/executor error code (falls back to the raw text).</summary>
        static string TrReason(string code, string message)
        {
            string tr;
            switch (code)
            {
                case ErrorCodes.InvalidTarget: tr = "geçersiz hedef (keşfedilmiş uygun hedef yok)"; break;
                case ErrorCodes.TargetNotVisible: tr = "hedef görünmüyor (savaş sisi)"; break;
                case ErrorCodes.InsufficientResources: tr = "yetersiz kaynak"; break;
                case ErrorCodes.PopCapExceeded: tr = "nüfus sınırı dolu"; break;
                case ErrorCodes.BuildingUnderConstruction: tr = "bina henüz inşa halinde"; break;
                case ErrorCodes.MissingBuilding: tr = "gerekli bina yok"; break;
                case ErrorCodes.MissingPrerequisite: tr = "ön koşul eksik"; break;
                case ErrorCodes.TechLocked: tr = "teknoloji kilitli"; break;
                case ErrorCodes.AgeTooLow: tr = "çağ yetersiz"; break;
                case ErrorCodes.InvalidPosition: tr = "geçersiz konum"; break;
                case ErrorCodes.QueueFull: tr = "üretim sırası dolu"; break;
                case ErrorCodes.NoWorker: tr = "işçi yok"; break;
                case ErrorCodes.NoPlacement: tr = "uygun yerleştirme noktası yok"; break;
                case ErrorCodes.NoUnits: tr = "uygun birim yok"; break;
                case ErrorCodes.SchemaInvalid: tr = "plan şemaya uymuyor"; break;
                case ErrorCodes.AlreadyResearched: tr = "zaten araştırıldı / sırada"; break;
                case ErrorCodes.NotOwner: tr = "size ait değil"; break;
                case ErrorCodes.EntityNotFound:
                case ErrorCodes.EntityDead: tr = "birim/bina bulunamadı"; break;
                case ErrorCodes.InvalidCount: tr = "geçersiz sayı"; break;
                case ErrorCodes.InvalidZone: tr = "geçersiz bölge"; break;
                case ErrorCodes.UnknownDefId:
                case ErrorCodes.UnknownAction: tr = "bilinmeyen eylem/tanım"; break;
                default: tr = null; break;
            }
            if (tr == null) return string.IsNullOrWhiteSpace(message) ? (code ?? "hata") : $"{code} {message}";
            return string.IsNullOrWhiteSpace(message) ? tr : $"{tr} <size=85%>({message})</size>";
        }

        /// <summary>Laya head (production / workers / army) that produced this plan action; null when it is not a head
        /// action. BUILD comes from production (BUILD_HOUSE / BUILD_TOWER) except the farm, which the workers head
        /// builds instead of GATHER_FOOD when there is no farm.</summary>
        public static string HeadKeyForAction(AiAction action)
        {
            if (action == null || string.IsNullOrEmpty(action.action_type)) return null;
            switch (action.action_type)
            {
                case AiActionTypes.TrainUnit:
                case AiActionTypes.Research:
                    return LayaHeads.Production;
                case AiActionTypes.Build:
                    return action.building_type == "farm" ? LayaHeads.Workers : LayaHeads.Production;
                case AiActionTypes.GatherResource:
                case AiActionTypes.AssistBuild:
                case AiActionTypes.Garrison:
                case AiActionTypes.Ungarrison:
                case AiActionTypes.ShiftToEconomy:
                    return LayaHeads.Workers;
                case AiActionTypes.DefendBase:
                case AiActionTypes.Scout:
                case AiActionTypes.MoveGroup:
                case AiActionTypes.RaidEnemyVillagers:
                case AiActionTypes.AttackTownCenter:
                case AiActionTypes.ExpandTerritory:
                    return LayaHeads.Army;
                default:
                    return null;
            }
        }

        void BuildLayaCard()
        {
            var l = _laya;
            bool sure = l.Confident;
            Color main = sure ? Color.white : Dim;
            double sec = Math.Max(0.1, l.Ms / 1000.0);
            if (_threatHeader != null)
            {
                Header("AI tehdit önerisi");
                Line($"<b>Tehdit:</b> {_threatHeader}", 16, Red);
            }
            Header($"Laya · {sec.ToString("0.0", CultureInfo.InvariantCulture)} sn");
            if (!sure) Line(_llmWaiting ? "Laya emin değil — LLM düşünüyor…" : "Laya emin değil — ayrıntılı LLM önerisi aşağıda.", 14, _llmWaiting ? Yellow : Dim);

            if (_threatHeader != null) Line("Önerilen plan:", 14, Gold);

            var rep = (_layaPending && _layaReport != null) ? _layaReport : null;
            bool anyOk = false;
            var shownErrorCodes = new HashSet<string>();

            foreach (var key in HeadKeys)
            {
                string reason = l.Reason(key);
                var sb = new StringBuilder();
                sb.Append($"<b>{LayaHeads.HeadTitle(key)}:</b> {LayaHeads.Label(l.Head(key))}");
                if (!string.IsNullOrWhiteSpace(reason))
                {
                    sb.Append($"\n    <size=85%><color=#B5AE9E>{reason}</color></size>");
                }

                // Inline matching validation status right under its own head (no duplicate list below);
                // a head without an action (e.g. Ordu: Pozisyonu koru) gets a neutral marker, never [OK]
                if (rep != null)
                {
                    bool headHasAction = false;
                    foreach (var a in rep.Actions)
                    {
                        if (HeadKeyForAction(a.Action) != key) continue;
                        headHasAction = true;
                        if (a.Ok)
                        {
                            anyOk = true;
                            sb.Append("\n    <size=85%><color=#73E673>[OK] Uygulanabilir</color></size>");
                        }
                        else
                        {
                            if (!string.IsNullOrEmpty(a.ErrorCode)) shownErrorCodes.Add(a.ErrorCode);
                            sb.Append($"\n    <size=85%><color=#FF6659>[X] {TrReason(a.ErrorCode, a.Message)}</color></size>");
                        }
                    }
                    if (!headHasAction) sb.Append("\n    <size=85%><color=#B5AE9E>[-] Eylem yok</color></size>");
                }

                Line(sb.ToString(), 15, main);
            }

            if (rep != null)
            {
                // actions that belong to no head (not a Laya head action): shown once, below the heads
                foreach (var a in rep.Actions)
                {
                    if (HeadKeyForAction(a.Action) != null) continue;
                    string what = a.Action != null ? a.Action.ToString() : "?";
                    if (a.Ok) { anyOk = true; Line($"[OK] {what}", 13, Green); }
                    else
                    {
                        if (!string.IsNullOrEmpty(a.ErrorCode)) shownErrorCodes.Add(a.ErrorCode);
                        Line($"[X] {what}: {TrReason(a.ErrorCode, a.Message)}", 13, Red);
                    }
                }

                // Show plan-level issues only if not already explained by an inline action error
                foreach (var i in rep.PlanIssues)
                {
                    if (!string.IsNullOrEmpty(i.Code) && shownErrorCodes.Contains(i.Code)) continue;
                    Line($"[X] {TrReason(i.Code, i.Message)}", 13, Red);
                }
            }

            Line($"güven: {l.Confidence * 100:0}%   yenilik: {l.Novelty * 100:0}%", 13, Dim);

            if (rep != null && _threatHeader != null)
            {
                // threat suggestion: same validator + executor path as UYGULA, plus explicit reject and why
                var row = new GameObject("ThreatButtons", typeof(RectTransform), typeof(HorizontalLayoutGroup), typeof(LayoutElement));
                row.transform.SetParent(_content, false);
                var h = row.GetComponent<HorizontalLayoutGroup>();
                h.spacing = 8; h.childControlWidth = true; h.childControlHeight = true;
                h.childForceExpandWidth = true; h.childForceExpandHeight = true;
                row.GetComponent<LayoutElement>().preferredHeight = 42;
                var approve = MakeButton(row.transform, "ONAYLA", new Color(0.18f, 0.5f, 0.2f));
                approve.interactable = rep.SchemaOk && anyOk;
                approve.onClick.AddListener(() => { _threatTouched = true; OnLayaApply(); });
                var reject = MakeButton(row.transform, "REDDET", new Color(0.6f, 0.17f, 0.15f));
                reject.onClick.AddListener(OnThreatReject);
                var why = MakeButton(row.transform, "NEDEN?", new Color(0.25f, 0.33f, 0.5f));
                why.interactable = !_busy && !_whyAsking;
                why.onClick.AddListener(OnThreatWhy);
                if (_whyAsking) Line("Neden öneriliyor? Cevap bekleniyor...", 13, Yellow);
                else if (!string.IsNullOrEmpty(_whyText))
                {
                    Header("Neden bu plan?");
                    Line(_whyText, 14, Color.white);
                }
            }
            else if (rep != null)
            {
                var apply = MakeButton(_content, rep.IsValid ? "UYGULA" : "GEÇERLİ OLANLARI UYGULA", new Color(0.55f, 0.16f, 0.14f));
                apply.gameObject.AddComponent<LayoutElement>().preferredHeight = 46;
                apply.interactable = rep.SchemaOk && anyOk;
                apply.onClick.AddListener(OnLayaApply);
            }
            else if (sure && _layaResultLines.Count == 0 && !l.HasActions)
                Line("Laya için uygulanacak bir eylem yok (bekle / yok).", 13, Dim);

            foreach (var (text, color) in _layaResultLines) Line(text, 14, color);
        }

        static string TrCost(ResourceBag c)
        {
            var sb = new StringBuilder();
            void Add(string n, int v) { if (v == 0) return; if (sb.Length > 0) sb.Append(", "); sb.Append(n).Append(": ").Append(v); }
            Add("Odun", c.Wood); Add("Yiyecek", c.Food); Add("Altın", c.Gold); Add("Taş", c.Stone);
            return sb.Length == 0 ? "yok" : sb.ToString();
        }

        static string Signature(PlanValidationReport r)
        {
            var sb = new StringBuilder();
            sb.Append(r.SchemaOk).Append('|').Append(r.PlanIssues.Count);
            foreach (var i in r.PlanIssues) sb.Append(i.Code).Append(i.Message);
            foreach (var a in r.Actions) sb.Append('|').Append(a.Ok).Append(a.ErrorCode).Append(a.Message);
            return sb.ToString();
        }

        void ShowAnswer(AiEnvelope env)
        {
            _env = env;
            _whyText = null;
            _resultLines.Clear();
            _notice = null;
            _statusTxt.text = "";
            _report = Validate(env);
            _reportSig = Signature(_report);
            _planPending = (env.plan != null && env.plan.actions != null && env.plan.actions.Count > 0) || !_report.SchemaOk;
            _nextRevalidate = Time.unscaledTime + 0.5f;
            RebuildContent();
            if (_scroll != null) _scroll.verticalNormalizedPosition = 1f;

            string line = env.plan != null && !string.IsNullOrWhiteSpace(env.plan.summary) ? env.plan.summary : env.explanation;
            PostToMcp(line);
        }

        // 7.7: the portrait strip mirrors the panel: "thinking" while waiting, then the answer is spoken (PostAdvice -> talk burst)
        static void ShowMcpThinking()
        {
            var hud = TacticalHUDController.Instance;
            if (hud != null && hud.McpViewport != null) hud.McpViewport.ShowStatus("AI Komutan", "Düşünüyor...");
        }

        static void ClearMcpStatus()
        {
            var hud = TacticalHUDController.Instance;
            if (hud != null && hud.McpViewport != null) hud.McpViewport.ClearAdvice();
        }

        static void PostToMcp(string text)
        {
            if (string.IsNullOrWhiteSpace(text)) return;
            text = text.Replace('\n', ' ').Trim();
            if (text.Length > 140) text = text.Substring(0, 137) + "...";
            var hud = TacticalHUDController.Instance;
            if (hud != null && hud.McpViewport != null) hud.McpViewport.PostAdvice("AI Komutan", text);
        }

        void OnApprove()
        {
            if (_env == null || !_planPending) return;
            var report = Validate(_env);
            if (!report.IsValid || report.Actions.Count == 0) { _report = report; RebuildContent(); return; }

            string planId = _env.plan_id;
            PlanExecutionReport exec;
            try { exec = AiPlanExecutor.Execute(_env.plan, GameAuthority.LocalSlot); }
            catch (Exception e)
            {
                Debug.LogWarning("[AI] execute failed: " + e.Message);
                SetNotice("Plan uygulanamadı: " + e.Message, Red);
                return;
            }
            _client.SendDecision(planId, true);
            AiCommanderStats.Approved++;

            _resultLines.Clear();
            _resultLines.Add(($"Plan onaylandı: {exec.SubmittedCount}/{exec.Actions.Count} eylem gönderildi.", Gold));
            _awaitHost.Clear();
            foreach (var a in exec.Actions)
            {
                bool ok = a.Submitted && a.HostAccepted != false;
                string what = a.Action != null ? a.Action.ToString() : "?";
                if (ok && a.HostAccepted == null)   // online client: the host has not answered (only rejections come back)
                {
                    _awaitHost.Add((a, _resultLines, _resultLines.Count, Time.unscaledTime));
                    _resultLines.Add(($"[..] {what}: gönderildi, host yanıtı bekleniyor", Gold));
                    continue;
                }
                string txt = ok ? $"[OK] {what}" : $"[X] {what}: {a.ErrorCode} {a.Message}";
                _resultLines.Add((txt, ok ? Green : Red));
            }
            ClearCard();
        }

        void OnReject()
        {
            if (_env == null) return;
            _client.SendDecision(_env.plan_id, false, "player_rejected");
            AiCommanderStats.Rejected++;
            _resultLines.Clear();
            _resultLines.Add(("Plan reddedildi. Hiçbir şey değişmedi.", Dim));
            ClearCard();
        }

        void OnWhy()
        {
            if (_busy || _env == null || !_planPending) return;
            AskAsync(BuildWhyQuestion(_env), true);
        }

        // The gateway contract has no field for the plan (ask = match_id, question, snapshot), so the plan summary
        // and its actions go into the question text itself (question max 500 chars).
        static string BuildWhyQuestion(AiEnvelope env)
        {
            var sb = new StringBuilder("Önerdiğin bu planı neden öneriyorsun? Kısaca açıkla. ");
            var plan = env.plan;
            if (plan != null && !string.IsNullOrWhiteSpace(plan.summary)) sb.Append("Plan: ").Append(plan.summary.Trim()).Append(". ");
            if (plan != null && plan.actions != null && plan.actions.Count > 0)
            {
                sb.Append("Eylemler: ");
                for (int i = 0; i < plan.actions.Count; i++)
                {
                    if (i > 0) sb.Append("; ");
                    sb.Append(plan.actions[i]);
                }
            }
            string q = sb.ToString().Replace("\n", " ");
            return q.Length <= AiGatewayClient.MaxQuestionLength ? q : q.Substring(0, AiGatewayClient.MaxQuestionLength - 3) + "...";
        }

        void ClearCard()
        {
            _planPending = false;
            _whyText = null;
            _report = null;
            RebuildContent();
            _scroll.verticalNormalizedPosition = 1f;
        }

        void SetNotice(string text, Color color)
        {
            _notice = text; _noticeColor = color;
            _statusTxt.text = "";
            RebuildContent();
        }

        // ── content rendering ──────────────────────────────────────────────

        void RebuildContent()
        {
            if (_content == null) return;
            for (int i = _content.childCount - 1; i >= 0; i--) Destroy(_content.GetChild(i).gameObject);

            if (!string.IsNullOrEmpty(_notice)) Line(_notice, 15, _noticeColor);

            if (_laya != null) BuildLayaCard();

            if (_env == null && _laya == null && !_llmWaiting && string.IsNullOrEmpty(_notice) && _resultLines.Count == 0)
            {
                Line("Komutana bir soru sorun. Örnek: \"Ordum yeterli mi?\", \"Ne inşa etmeliyim?\"", 15, Dim);
                Line("AI yalnızca gördüğünüz bilgiyi kullanır (savaş sisi korunur). Hiçbir plan sizin onayınız olmadan çalışmaz.", 13, Dim);
                return;
            }

            if (_env == null && _laya != null && _llmWaiting) Header("LLM ayrıntılı öneri — düşünüyor…");

            if (_env != null)
            {
                var env = _env;
                if (_laya != null) Header("LLM ayrıntılı öneri");
                Header("Açıklama");
                Line(string.IsNullOrWhiteSpace(env.explanation) ? "(açıklama yok)" : env.explanation, 15, Color.white);

                if (env.warnings != null && env.warnings.Count > 0)
                {
                    Header("Uyarılar");
                    foreach (var w in env.warnings) Line("! " + w, 14, Yellow);
                }

                Header("Araç kullanımı");
                if (env.tool_trace == null || env.tool_trace.Count == 0) Line("Araç çağrılmadı.", 13, Dim);
                else
                    foreach (var t in env.tool_trace)
                    {
                        bool ok = string.Equals(t.status, "OK", StringComparison.OrdinalIgnoreCase);
                        Line($"> {t.tool}   {t.duration_ms:0} ms   {t.status}   {t.result_count} sonuç", 13, ok ? Green : Red);
                    }

                if (env.evidence != null && env.evidence.Count > 0)
                {
                    Header("Kaynaklar");
                    var sb = new StringBuilder();
                    foreach (var e in env.evidence) { if (sb.Length > 0) sb.Append(", "); sb.Append(e.source_id); }
                    Line(sb.ToString(), 13, Dim);
                }

                Line($"yol: {env.route}   model: {env.llm}   gecikme: {env.latency_ms / 1000.0:0.0} sn", 12, Dim);

                if (_planPending && _report != null) BuildPlanCard(env);
            }

            if (_resultLines.Count > 0)
            {
                Header("Sonuç");
                foreach (var (text, color) in _resultLines) Line(text, 14, color);
            }
        }

        void BuildPlanCard(AiEnvelope env)
        {
            var rep = _report;
            Header("Önerilen plan");
            var plan = env.plan;
            if (plan != null)
            {
                string conf = plan.confidence.HasValue ? $"   (güven: {plan.confidence.Value * 100:0}%)" : "";
                Line((string.IsNullOrWhiteSpace(plan.summary) ? "(özet yok)" : plan.summary) + conf, 15, Gold);
            }

            if (!rep.SchemaOk) Line("[X] Plan şemaya uymuyor; çalıştırılamaz.", 14, Red);
            foreach (var i in rep.PlanIssues) Line($"[X] {i.Code}: {i.Message}", 14, Red);

            foreach (var a in rep.Actions)
            {
                string what = a.Action != null ? a.Action.ToString() : "?";
                string reason = a.Action != null && !string.IsNullOrWhiteSpace(a.Action.reason) ? $"\n    <size=85%><color=#B5AE9E>{a.Action.reason}</color></size>" : "";
                if (a.Ok) Line($"<color=#73E673>[OK]</color> {what}{reason}", 14, Color.white);
                else Line($"<color=#FF6659>[X] {a.ErrorCode}</color> {what}\n    <color=#FF6659>{a.Message}</color>{reason}", 14, Color.white);
            }

            Line($"Toplam maliyet: {TrCost(rep.TotalCost)}   Nüfus: +{rep.TotalPop}", 13, Dim);

            bool hasActions = rep.Actions.Count > 0;
            bool canApprove = rep.IsValid && hasActions;
            var row = new GameObject("Buttons", typeof(RectTransform), typeof(HorizontalLayoutGroup), typeof(LayoutElement));
            row.transform.SetParent(_content, false);
            var h = row.GetComponent<HorizontalLayoutGroup>();
            h.spacing = 8; h.childControlWidth = true; h.childControlHeight = true;
            h.childForceExpandWidth = true; h.childForceExpandHeight = true;
            row.GetComponent<LayoutElement>().preferredHeight = 42;

            var approve = MakeButton(row.transform, "ONAYLA", new Color(0.18f, 0.5f, 0.2f));
            approve.interactable = canApprove;
            approve.onClick.AddListener(OnApprove);
            var reject = MakeButton(row.transform, "REDDET", new Color(0.6f, 0.17f, 0.15f));
            reject.onClick.AddListener(OnReject);
            var why = MakeButton(row.transform, "NEDEN?", new Color(0.25f, 0.33f, 0.5f));
            why.interactable = !_busy && !_whyAsking;
            why.onClick.AddListener(OnWhy);

            if (_whyAsking) Line("Neden öneriliyor? Cevap bekleniyor...", 13, Yellow);
            else if (!string.IsNullOrEmpty(_whyText))
            {
                Header("Neden bu plan?");
                Line(_whyText, 14, Color.white);
            }

            if (!canApprove)
            {
                string reasonTxt;
                if (!hasActions) reasonTxt = "Onaylanamaz: plan boş, uygulanacak eylem yok.";
                else if (!rep.SchemaOk) reasonTxt = "Onaylanamaz: plan şemaya uymuyor.";
                else if (rep.PlanIssues.Count > 0) reasonTxt = "Onaylanamaz: " + rep.PlanIssues[0].Message;
                else
                {
                    reasonTxt = "Onaylanamaz: en az bir eylem geçersiz.";
                    foreach (var a in rep.Actions) if (!a.Ok) { reasonTxt = $"Onaylanamaz: eylem #{a.Index + 1} geçersiz ({a.ErrorCode})."; break; }
                }
                Line(reasonTxt, 13, Red);
            }
        }

        // ── ui building ────────────────────────────────────────────────────

        TextMeshProUGUI Line(string text, float size, Color color)
        {
            var t = NewText(_content, "Line", size, color, FontStyles.Normal);
            t.text = text;
            t.overflowMode = TextOverflowModes.Overflow;
            t.textWrappingMode = TextWrappingModes.Normal;   // long lines wrap instead of clipping
            return t;
        }

        void Header(string text)
        {
            var t = Line(text.ToUpper(System.Globalization.CultureInfo.GetCultureInfo("tr-TR")), 13, Gold); // Turkish casing: ı→I, i→İ
            t.fontStyle = FontStyles.Bold;
            t.margin = new Vector4(0, 8, 0, 0);
        }

        TextMeshProUGUI NewText(Transform parent, string name, float size, Color color, FontStyles style)
        {
            var go = new GameObject(name, typeof(RectTransform));
            go.transform.SetParent(parent, false);
            var t = go.AddComponent<TextMeshProUGUI>();
            if (_font != null) t.font = _font;
            t.fontSize = size;
            t.color = color;
            t.fontStyle = style;
            t.richText = true;
            t.raycastTarget = false;
            return t;
        }

        Button MakeButton(Transform parent, string label, Color color)
        {
            var go = new GameObject(label + "Btn", typeof(RectTransform), typeof(Image), typeof(Button));
            go.transform.SetParent(parent, false);
            var img = go.GetComponent<Image>();
            img.color = Color.white;
            Color normalTint = color;
            if (_buttonSprite != null)
            {
                img.sprite = _buttonSprite;
                img.type = Image.Type.Sliced;
                img.pixelsPerUnitMultiplier = 1.6f;
                // Keep button2.png vibrant crimson-red (not muddy dark brown)
                float maxCh = Mathf.Max(color.r, Mathf.Max(color.g, color.b));
                if (color.b > color.r * 1.2f && color.b > color.g * 1.1f)
                    normalTint = new Color(0.85f, 0.96f, 1.25f, 1f);      // steel blue (Neden?)
                else if (maxCh < 0.22f)
                    normalTint = new Color(0.95f, 0.88f, 0.85f, 1f);      // toggle arrow tab
                else
                    normalTint = new Color(1.45f, 0.68f, 0.64f, 1f);      // rich medieval crimson (Gönder / Uygula / Onayla / X / İptal)
            }
            var btn = go.GetComponent<Button>();
            btn.targetGraphic = img;
            var cb = btn.colors;
            cb.normalColor = normalTint;
            cb.highlightedColor = new Color(Mathf.Min(1.65f, normalTint.r * 1.18f), Mathf.Min(1.35f, normalTint.g * 1.18f), Mathf.Min(1.35f, normalTint.b * 1.18f), 1f);
            cb.pressedColor = normalTint * 0.78f;
            cb.selectedColor = normalTint;
            cb.disabledColor = new Color(0.45f, 0.45f, 0.45f, 0.65f);
            cb.colorMultiplier = 1f;
            btn.colors = cb;
            var t = NewText(go.transform, "Txt", 13.5f, new Color(1f, 0.96f, 0.88f, 1f), FontStyles.Bold);
            Stretch((RectTransform)t.transform, 14, 7, 14, 7);
            t.alignment = TextAlignmentOptions.Center;
            t.extraPadding = true;
            t.text = label;
            return btn;
        }

        static void Stretch(RectTransform rt, float l, float b, float r, float t)
        {
            rt.anchorMin = Vector2.zero; rt.anchorMax = Vector2.one;
            rt.offsetMin = new Vector2(l, b); rt.offsetMax = new Vector2(-r, -t);
        }

        /// <summary>Full-width strip hanging from the top of its parent.</summary>
        static void Strip(RectTransform rt, float top, float height, float left, float right)
        {
            rt.anchorMin = new Vector2(0, 1); rt.anchorMax = new Vector2(1, 1); rt.pivot = new Vector2(0.5f, 1);
            rt.offsetMin = new Vector2(left, -top - height); rt.offsetMax = new Vector2(-right, -top);
        }

        static void FixedRight(RectTransform rt, float top, float height, float right, float width)
        {
            rt.anchorMin = rt.anchorMax = rt.pivot = new Vector2(1, 1);
            rt.anchoredPosition = new Vector2(-right, -top);
            rt.sizeDelta = new Vector2(width, height);
        }

        void BuildUi()
        {
            _rt.anchorMin = new Vector2(1, 0); _rt.anchorMax = new Vector2(1, 1); _rt.pivot = new Vector2(1, 0.5f);
            _rt.sizeDelta = new Vector2(Width, -(TopMargin + BottomMargin));
            _rt.anchoredPosition = new Vector2(Width, (BottomMargin - TopMargin) * 0.5f);
            var bg = gameObject.AddComponent<Image>();
            StylePanelPlate(bg);

            // Collapsible arrow tab docked on the left outer edge of the panel (always visible on right edge when closed)
            _toggleTabBtn = MakeButton(transform, "<", new Color(0.14f, 0.12f, 0.10f, 0.96f));
            _toggleTabBtn.gameObject.name = "ToggleArrowTab";
            var tabRt = (RectTransform)_toggleTabBtn.transform;
            tabRt.anchorMin = new Vector2(0f, 1f);
            tabRt.anchorMax = new Vector2(0f, 1f);
            tabRt.pivot = new Vector2(1f, 1f);
            tabRt.anchoredPosition = new Vector2(0f, -10f);
            tabRt.sizeDelta = new Vector2(30f, 68f);
            _toggleTabArrow = _toggleTabBtn.GetComponentInChildren<TextMeshProUGUI>(true);
            if (_toggleTabArrow != null)
            {
                _toggleTabArrow.fontSize = 20f;
                _toggleTabArrow.color = Gold;
            }
            _toggleTabBtn.onClick.AddListener(Toggle);

            // Top-left 3D Soldier Portrait Viewport (live RenderTexture shared from McpViewportUI)
            var portFrame = new GameObject("SoldierPortraitFrame", typeof(RectTransform), typeof(Image));
            portFrame.transform.SetParent(transform, false);
            var pfRt = (RectTransform)portFrame.transform;
            pfRt.anchorMin = new Vector2(0f, 1f);
            pfRt.anchorMax = new Vector2(0f, 1f);
            pfRt.pivot = new Vector2(0f, 1f);
            pfRt.anchoredPosition = new Vector2(10f, -8f);
            pfRt.sizeDelta = new Vector2(PortraitWidth, PortraitHeight);
            var pfImg = portFrame.GetComponent<Image>();
            pfImg.color = new Color(0.55f, 0.45f, 0.25f, 0.95f);
            pfImg.raycastTarget = false;

            var portGo = new GameObject("SoldierPortraitRaw", typeof(RectTransform), typeof(RawImage));
            portGo.transform.SetParent(portFrame.transform, false);
            Stretch((RectTransform)portGo.transform, 2f, 2f, 2f, 2f);
            _portraitView = portGo.GetComponent<RawImage>();
            _portraitView.color = new Color(0.12f, 0.14f, 0.12f, 1f);
            _portraitView.raycastTarget = false;

            // Top-right header strip (no "AI KOMUTAN" title — only "[K] kapat" + X button)
            var title = NewText(transform, "Title", 13, Dim, FontStyles.Normal);
            Strip(title.rectTransform, 8, 26, HeaderLeft + 4f, 50);
            title.text = "[K] kapat";
            title.alignment = TextAlignmentOptions.MidlineLeft;
            title.textWrappingMode = TextWrappingModes.NoWrap;

            var closeBtn = MakeButton(transform, "X", new Color(0.35f, 0.15f, 0.12f));
            FixedRight((RectTransform)closeBtn.transform, 8, 28, 10, 34);
            closeBtn.onClick.AddListener(() => { _open = false; UpdateToggleArrowGlyph(); });

            // Compact question input row right next to the 3D soldier portrait (medieval dark framed bar)
            var inGo = new GameObject("Input", typeof(RectTransform), typeof(Image), typeof(TMP_InputField));
            inGo.transform.SetParent(transform, false);
            Strip((RectTransform)inGo.transform, 40, 40, HeaderLeft + 4f, 114);
            var inImg = inGo.GetComponent<Image>();
            if (_barSprite != null)
            {
                inImg.sprite = _barSprite;
                inImg.type = Image.Type.Sliced;
                inImg.pixelsPerUnitMultiplier = 2.0f;
                inImg.color = new Color(0.75f, 0.72f, 0.68f, 1f);
            }
            else
            {
                inImg.color = new Color(0.14f, 0.13f, 0.11f, 1f);
            }
            var area = new GameObject("Area", typeof(RectTransform), typeof(RectMask2D));
            area.transform.SetParent(inGo.transform, false);
            Stretch((RectTransform)area.transform, 10, 4, 10, 4);
            var ph = NewText(area.transform, "Placeholder", 14, Dim, FontStyles.Italic);
            Stretch(ph.rectTransform, 0, 0, 0, 0);
            ph.text = "Sorunuzu yazın...";
            ph.alignment = TextAlignmentOptions.MidlineLeft;
            var tx = NewText(area.transform, "Text", 14, Color.white, FontStyles.Normal);
            Stretch(tx.rectTransform, 0, 0, 0, 0);
            tx.alignment = TextAlignmentOptions.MidlineLeft;
            _input = inGo.GetComponent<TMP_InputField>();
            _input.textViewport = (RectTransform)area.transform;
            _input.textComponent = tx;
            _input.placeholder = ph;
            _input.lineType = TMP_InputField.LineType.SingleLine;
            _input.characterLimit = AiGatewayClient.MaxQuestionLength;
            _input.onSelect.AddListener(_ => { _inputFocused = true; _inputFocusFrame = Time.frameCount; });
            _input.onDeselect.AddListener(_ => { _inputFocused = false; _inputFocusFrame = Time.frameCount; });
            _input.onSubmit.AddListener(OnSubmitText);

            _sendBtn = MakeButton(transform, "GÖNDER", new Color(0.55f, 0.16f, 0.14f));
            FixedRight((RectTransform)_sendBtn.transform, 40, 40, 10, 98);
            _sendBtn.onClick.AddListener(OnSend);

            _statusTxt = NewText(transform, "Status", 13.5f, Yellow, FontStyles.Normal);
            Strip(_statusTxt.rectTransform, 86, 28, HeaderLeft + 4f, 114);
            _statusTxt.alignment = TextAlignmentOptions.MidlineLeft;
            _cancelBtn = MakeButton(transform, "İPTAL", new Color(0.5f, 0.2f, 0.15f));
            FixedRight((RectTransform)_cancelBtn.transform, 86, 30, 10, 98);
            _cancelBtn.onClick.AddListener(OnCancel);
            _cancelBtn.gameObject.SetActive(false);

            var sv = new GameObject("Scroll", typeof(RectTransform), typeof(ScrollRect));
            sv.transform.SetParent(transform, false);
            Stretch((RectTransform)sv.transform, 8, 8, 8, 144);
            var vp = new GameObject("Viewport", typeof(RectTransform), typeof(RectMask2D), typeof(Image));
            vp.transform.SetParent(sv.transform, false);
            Stretch((RectTransform)vp.transform, 0, 0, 0, 0);
            vp.GetComponent<Image>().color = new Color(0, 0, 0, 0.2f);
            var content = new GameObject("Content", typeof(RectTransform), typeof(VerticalLayoutGroup), typeof(ContentSizeFitter));
            content.transform.SetParent(vp.transform, false);
            _content = (RectTransform)content.transform;
            _content.anchorMin = new Vector2(0, 1); _content.anchorMax = new Vector2(1, 1); _content.pivot = new Vector2(0.5f, 1);
            _content.offsetMin = Vector2.zero; _content.offsetMax = Vector2.zero;
            var v = content.GetComponent<VerticalLayoutGroup>();
            v.padding = new RectOffset(8, 8, 6, 10);
            v.spacing = 5;
            v.childControlWidth = true; v.childControlHeight = true;
            v.childForceExpandWidth = true; v.childForceExpandHeight = false;
            content.GetComponent<ContentSizeFitter>().verticalFit = ContentSizeFitter.FitMode.PreferredSize;
            _scroll = sv.GetComponent<ScrollRect>();
            _scroll.viewport = (RectTransform)vp.transform;
            _scroll.content = _content;
            _scroll.horizontal = false;
            _scroll.vertical = true;
            _scroll.movementType = ScrollRect.MovementType.Clamped;
            _scroll.scrollSensitivity = 30f;
            var sbGo = new GameObject("Scrollbar", typeof(RectTransform), typeof(Image), typeof(Scrollbar));
            sbGo.transform.SetParent(sv.transform, false);
            var sbRt = (RectTransform)sbGo.transform;
            sbRt.anchorMin = new Vector2(1, 0); sbRt.anchorMax = new Vector2(1, 1); sbRt.pivot = new Vector2(1, 1);
            sbRt.sizeDelta = new Vector2(6, 0); sbRt.anchoredPosition = Vector2.zero;
            sbGo.GetComponent<Image>().color = new Color(0, 0, 0, 0.35f);
            var handle = new GameObject("Handle", typeof(RectTransform), typeof(Image));
            handle.transform.SetParent(sbGo.transform, false);
            Stretch((RectTransform)handle.transform, 0, 0, 0, 0);
            handle.GetComponent<Image>().color = Gold;
            var bar = sbGo.GetComponent<Scrollbar>();
            bar.handleRect = (RectTransform)handle.transform;
            bar.targetGraphic = handle.GetComponent<Image>();
            bar.direction = Scrollbar.Direction.BottomToTop;
            _scroll.verticalScrollbar = bar;
            _scroll.verticalScrollbarVisibility = ScrollRect.ScrollbarVisibility.Permanent;
        }

        // ── teach panel (key T) ────────────────────────────────────────────

        static T Sized<T>(T comp, float height) where T : Component
        {
            var le = comp.gameObject.GetComponent<LayoutElement>() ?? comp.gameObject.AddComponent<LayoutElement>();
            le.preferredHeight = height;
            return comp;
        }

        void BuildTeachPanel()
        {
            _teachRoot = new GameObject("AiLayaTeachPanel", typeof(RectTransform), typeof(Image), typeof(VerticalLayoutGroup));
            _teachRoot.transform.SetParent(_rt.parent, false);
            var rt = (RectTransform)_teachRoot.transform;
            rt.anchorMin = rt.anchorMax = rt.pivot = new Vector2(0.5f, 0.5f);
            rt.sizeDelta = new Vector2(400f, 330f);
            rt.anchoredPosition = Vector2.zero;
            StylePanelPlate(_teachRoot.GetComponent<Image>());
            var v = _teachRoot.GetComponent<VerticalLayoutGroup>();
            v.padding = new RectOffset(14, 14, 12, 12);
            v.spacing = 8;
            v.childControlWidth = true; v.childControlHeight = true;
            v.childForceExpandWidth = true; v.childForceExpandHeight = false;

            var title = NewText(_teachRoot.transform, "Title", 20, Gold, FontStyles.Bold);
            title.text = "LAYA'YA ÖĞRET   <size=60%><color=#B5AE9E>[T] kapat</color></size>";
            Sized(title, 30);

            for (int i = 0; i < 3; i++)
            {
                int idx = i;
                var b = MakeButton(_teachRoot.transform, "-", new Color(0.25f, 0.22f, 0.16f));
                Sized(b, 38);
                b.onClick.AddListener(() => CycleHead(idx));
                _teachBtns[i] = b;
            }

            var inGo = new GameObject("NoteInput", typeof(RectTransform), typeof(Image), typeof(TMP_InputField));
            inGo.transform.SetParent(_teachRoot.transform, false);
            inGo.GetComponent<Image>().color = new Color(0.16f, 0.15f, 0.13f, 1f);
            Sized(inGo.GetComponent<Image>(), 38);
            var area = new GameObject("Area", typeof(RectTransform), typeof(RectMask2D));
            area.transform.SetParent(inGo.transform, false);
            Stretch((RectTransform)area.transform, 8, 4, 8, 4);
            var ph = NewText(area.transform, "Placeholder", 14, Dim, FontStyles.Italic);
            Stretch(ph.rectTransform, 0, 0, 0, 0);
            ph.text = "Not (isteğe bağlı)...";
            ph.alignment = TextAlignmentOptions.MidlineLeft;
            var tx = NewText(area.transform, "Text", 14, Color.white, FontStyles.Normal);
            Stretch(tx.rectTransform, 0, 0, 0, 0);
            tx.alignment = TextAlignmentOptions.MidlineLeft;
            _teachNote = inGo.GetComponent<TMP_InputField>();
            _teachNote.textViewport = (RectTransform)area.transform;
            _teachNote.textComponent = tx;
            _teachNote.placeholder = ph;
            _teachNote.lineType = TMP_InputField.LineType.SingleLine;
            _teachNote.characterLimit = 200;
            _teachNote.onSelect.AddListener(_ => { _inputFocused = true; _inputFocusFrame = Time.frameCount; });
            _teachNote.onDeselect.AddListener(_ => { _inputFocused = false; _inputFocusFrame = Time.frameCount; });

            var row = new GameObject("Buttons", typeof(RectTransform), typeof(HorizontalLayoutGroup), typeof(LayoutElement));
            row.transform.SetParent(_teachRoot.transform, false);
            var h = row.GetComponent<HorizontalLayoutGroup>();
            h.spacing = 8; h.childControlWidth = true; h.childControlHeight = true;
            h.childForceExpandWidth = true; h.childForceExpandHeight = true;
            row.GetComponent<LayoutElement>().preferredHeight = 40;
            _teachSend = MakeButton(row.transform, "ÖĞRET", new Color(0.18f, 0.5f, 0.2f));
            _teachSend.onClick.AddListener(OnTeachSend);
            var cancel = MakeButton(row.transform, "İPTAL", new Color(0.5f, 0.2f, 0.15f));
            cancel.onClick.AddListener(CloseTeach);

            _teachStatus = NewText(_teachRoot.transform, "Status", 14, Yellow, FontStyles.Normal);
            _teachStatus.text = "";
            Sized(_teachStatus, 24);

            _teachRoot.SetActive(false);
        }

        void ToggleTeach()
        {
            if (_teachOpen) CloseTeach(); else OpenTeach();
        }

        void OpenTeach()
        {
            // prefill from the last Laya answer, otherwise the safe defaults
            string[] cur = _laya != null
                ? new[] { _laya.Production, _laya.Workers, _laya.Army }
                : new[] { LayaHeads.DefaultProduction, LayaHeads.DefaultWorkers, LayaHeads.DefaultArmy };
            for (int i = 0; i < 3; i++)
            {
                int k = Array.IndexOf(LayaHeads.Options(HeadKeys[i]), cur[i]);
                _teachIdx[i] = k < 0 ? 0 : k;
            }
            RefreshTeachButtons();
            _teachNote.text = "";
            _teachStatus.text = "";
            _teachCloseAt = -1f;
            _teachSend.interactable = !_teachBusy;
            _teachOpen = true;
            _teachRoot.SetActive(true);
            _teachRoot.transform.SetAsLastSibling();
        }

        void CloseTeach()
        {
            _teachOpen = false;
            _teachCloseAt = -1f;
            if (_teachRoot != null) _teachRoot.SetActive(false);
            if (_teachNote != null) _teachNote.DeactivateInputField();
            _inputFocused = false;
            _inputFocusFrame = Time.frameCount;
        }

        void CycleHead(int i)
        {
            var opts = LayaHeads.Options(HeadKeys[i]);
            _teachIdx[i] = (_teachIdx[i] + 1) % opts.Length;
            RefreshTeachButtons();
        }

        void RefreshTeachButtons()
        {
            for (int i = 0; i < 3; i++)
            {
                var t = _teachBtns[i].GetComponentInChildren<TextMeshProUGUI>();
                t.text = $"{LayaHeads.HeadTitle(HeadKeys[i])}:  {LayaHeads.Label(LayaHeads.Options(HeadKeys[i])[_teachIdx[i]])}  >";
            }
        }

        async void OnTeachSend()
        {
            if (_teachBusy) return;
            var slot = GameAuthority.LocalSlot;
            if (slot != PlayerSlot.P1 && slot != PlayerSlot.P2)
            {
                _teachStatus.color = Red; _teachStatus.text = "Yalnızca oyuncular öğretebilir.";
                return;
            }
            string snapshot;
            try { snapshot = AiSnapshotBuilder.BuildJson(slot, AiCommanderStats.MatchId); }
            catch (Exception e)
            {
                Debug.LogWarning("[AI] teach snapshot failed: " + e.Message);
                _teachStatus.color = Red; _teachStatus.text = "Oyun durumu okunamadı.";
                return;
            }

            _teachBusy = true;
            _teachSend.interactable = false;
            _teachStatus.color = Yellow; _teachStatus.text = "Öğretiliyor...";
            _teachCts = new CancellationTokenSource();
            var cts = _teachCts;
            AskResult res;
            try
            {
                res = await _client.TeachLaya(snapshot,
                    LayaHeads.ProductionOptions[_teachIdx[0]], LayaHeads.WorkersOptions[_teachIdx[1]], LayaHeads.ArmyOptions[_teachIdx[2]],
                    _teachNote.text, AiCommanderStats.MatchId, cts.Token);
            }
            catch (Exception e)
            {
                Debug.LogWarning("[AI] teach failed: " + e.GetType().Name);
                res = AskResult.Fail(GatewayErrors.BadResponse, "unexpected");
            }
            if (this == null) return;
            _teachBusy = false;
            _teachSend.interactable = true;
            if (_teachCts == cts) _teachCts = null;
            cts.Dispose();

            if (res.Ok)
            {
                _teachStatus.color = Green; _teachStatus.text = "Laya öğrendi";
                _teachCloseAt = Time.unscaledTime + 1.2f;
            }
            else
            {
                _teachStatus.color = Red;
                _teachStatus.text = res.Cancelled ? "İptal edildi." : FriendlyError(res);
            }
        }

        void BuildHint(TacticalHUDController hud)
        {
            Transform parent = hud != null && hud.TopBar != null ? hud.TopBar.transform : transform.parent;
            _hintTxt = NewText(parent, "AiHintLabel", 14, Dim, FontStyles.Bold);
            var rt = _hintTxt.rectTransform;
            rt.anchorMin = rt.anchorMax = rt.pivot = new Vector2(1f, 0.5f);
            rt.anchoredPosition = new Vector2(-440f, 0f);   // left of the surrender button
            rt.sizeDelta = new Vector2(96f, 32f);
            _hintTxt.enableAutoSizing = true; _hintTxt.fontSizeMin = 9f; _hintTxt.fontSizeMax = 14f; _hintTxt.textWrappingMode = TextWrappingModes.NoWrap;
            _hintTxt.alignment = TextAlignmentOptions.Center;
            _hintTxt.text = "[AI: K]";
        }
    }
}
