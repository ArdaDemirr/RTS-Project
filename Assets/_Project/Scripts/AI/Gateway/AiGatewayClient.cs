using System;
using System.Globalization;
using System.Text;
using System.Threading;
using System.Threading.Tasks;
using Newtonsoft.Json;
using Newtonsoft.Json.Linq;
using UnityEngine;
using UnityEngine.Networking;

namespace Emberfront.AI.Gateway
{
    /// <summary>Client-side error codes of the gateway call (shown to the player, never thrown).</summary>
    public static class GatewayErrors
    {
        public const string NoToken = "NO_TOKEN";
        public const string Unauthorized = "UNAUTHORIZED";       // 401
        public const string BadRequest = "BAD_REQUEST";          // 422 / other 4xx
        public const string LlmUnavailable = "LLM_UNAVAILABLE";  // 503
        public const string AgentTimeout = "AGENT_TIMEOUT";      // 504 or our own timeout
        public const string Offline = "GATEWAY_OFFLINE";         // connection refused / DNS / no server
        public const string Cancelled = "CANCELLED";
        public const string BadResponse = "BAD_RESPONSE";        // 2xx but not a readable envelope
        public const string ServerError = "SERVER_ERROR";        // other 5xx
    }

    public class AskResult
    {
        public bool Ok;
        public AiEnvelope Envelope;
        public string ErrorCode;
        public string Message;      // friendly text for the panel
        public long HttpStatus;
        public bool Cancelled => ErrorCode == GatewayErrors.Cancelled;

        public static AskResult Fail(string code, string message, long status = 0) =>
            new AskResult { Ok = false, ErrorCode = code, Message = message, HttpStatus = status };
    }

    public class HealthResult
    {
        public bool Ok;
        public GatewayHealth Health;
        public string ErrorCode;
        public string Message;
    }

    /// <summary>
    /// Talks to the local AI gateway (ai/gateway, FastAPI). Must be used from the Unity main thread.
    /// A new Ask cancels the one still running. Failures come back as results with a friendly message.
    /// </summary>
    public class AiGatewayClient
    {
        public const int MaxQuestionLength = 500;

        readonly GatewaySettings _settings;
        CancellationTokenSource _currentAsk;
        string _lastMatchId;

        public GatewaySettings Settings => _settings;
        public bool IsBusy => _currentAsk != null;

        public AiGatewayClient(GatewaySettings settings = null)
        {
            _settings = settings ?? GatewaySettings.Load();
        }

        /// <summary>POST /v1/ask. snapshotJson is the fog-filtered snapshot from AiSnapshotBuilder.BuildJson.</summary>
        public async Task<AskResult> Ask(string question, string snapshotJson, string matchId, CancellationToken ct = default, float snapshotAgeSeconds = 0f)
        {
            _currentAsk?.Cancel();
            var cts = CancellationTokenSource.CreateLinkedTokenSource(ct);
            _currentAsk = cts;
            try
            {
                if (!_settings.HasToken)
                    return AskResult.Fail(GatewayErrors.NoToken, $"No gateway token. Set {GatewaySettings.TokenEnvVar}, ai/.env or {GatewaySettings.TokenFileName}.");
                question = (question ?? string.Empty).Trim();
                if (question.Length == 0) return AskResult.Fail(GatewayErrors.BadRequest, "Type a question first.");
                if (question.Length > MaxQuestionLength) return AskResult.Fail(GatewayErrors.BadRequest, $"Question is longer than {MaxQuestionLength} characters.");

                JToken snapshot;
                try { snapshot = JToken.Parse(snapshotJson ?? string.Empty); }
                catch (JsonException) { return AskResult.Fail(GatewayErrors.BadRequest, "Could not build the game snapshot."); }

                _lastMatchId = matchId;
                var body = new JObject { ["match_id"] = matchId ?? string.Empty, ["question"] = question, ["snapshot"] = snapshot };

                using (var req = NewRequest("POST", "/v1/ask", body.ToString(Formatting.None), _settings.AskTimeoutSeconds))
                {
                    req.SetRequestHeader("X-Snapshot-Age", Mathf.Max(0f, snapshotAgeSeconds).ToString("0.###", CultureInfo.InvariantCulture));
                    var outcome = await SendAsync(req, cts.Token);
                    if (outcome != null) return outcome;

                    try
                    {
                        var env = AiEnvelope.Parse(req.downloadHandler.text);
                        if (env.plan == null && string.IsNullOrEmpty(env.RawPlanJson))
                            return AskResult.Fail(GatewayErrors.BadResponse, "The AI answer had no plan.", req.responseCode);
                        return new AskResult { Ok = true, Envelope = env, HttpStatus = req.responseCode, ErrorCode = "OK", Message = string.Empty };
                    }
                    catch (Exception e) when (e is JsonException || e is InvalidCastException || e is ArgumentException)
                    {
                        return AskResult.Fail(GatewayErrors.BadResponse, "The AI answer could not be read.", req.responseCode);
                    }
                }
            }
            finally
            {
                if (_currentAsk == cts) _currentAsk = null;
                cts.Dispose();
            }
        }

        /// <summary>POST /v1/laya: the instant decision layer. Does not cancel or replace a running Ask.</summary>
        public async Task<LayaResult> AskLaya(string question, string snapshotJson, string matchId, CancellationToken ct = default)
        {
            if (!_settings.HasToken)
                return LayaResult.From(AskResult.Fail(GatewayErrors.NoToken, $"No gateway token. Set {GatewaySettings.TokenEnvVar}, ai/.env or {GatewaySettings.TokenFileName}."));
            JToken snapshot;
            try { snapshot = JToken.Parse(snapshotJson ?? string.Empty); }
            catch (JsonException) { return LayaResult.From(AskResult.Fail(GatewayErrors.BadRequest, "Could not build the game snapshot.")); }

            var body = new JObject { ["match_id"] = matchId ?? string.Empty, ["question"] = (question ?? string.Empty).Trim(), ["snapshot"] = snapshot };
            using (var req = NewRequest("POST", "/v1/laya", body.ToString(Formatting.None), _settings.LayaTimeoutSeconds))
            {
                var outcome = await SendAsync(req, ct);
                if (outcome != null) return LayaResult.From(outcome);
                try
                {
                    var resp = LayaResponse.Parse(req.downloadHandler.text);
                    if (!resp.HasHeads) return LayaResult.From(AskResult.Fail(GatewayErrors.BadResponse, "Laya answer had no heads.", req.responseCode));
                    return new LayaResult { Ok = true, Response = resp, ErrorCode = "OK", Message = string.Empty };
                }
                catch (Exception e) when (e is JsonException || e is InvalidCastException || e is ArgumentException)
                {
                    return LayaResult.From(AskResult.Fail(GatewayErrors.BadResponse, "Laya answer could not be read.", req.responseCode));
                }
            }
        }

        /// <summary>POST /v1/laya/teach: stores the player's choice of the three heads for this snapshot.</summary>
        public async Task<AskResult> TeachLaya(string snapshotJson, string production, string workers, string army, string note, string matchId, CancellationToken ct = default)
        {
            if (!_settings.HasToken)
                return AskResult.Fail(GatewayErrors.NoToken, $"No gateway token. Set {GatewaySettings.TokenEnvVar}, ai/.env or {GatewaySettings.TokenFileName}.");
            JToken snapshot;
            try { snapshot = JToken.Parse(snapshotJson ?? string.Empty); }
            catch (JsonException) { return AskResult.Fail(GatewayErrors.BadRequest, "Could not build the game snapshot."); }

            note = (note ?? string.Empty).Trim();
            if (note.Length > 300) note = note.Substring(0, 300);
            var body = new JObject
            {
                ["match_id"] = matchId ?? string.Empty,
                ["snapshot"] = snapshot,
                ["heads"] = new JObject { ["production"] = production, ["workers"] = workers, ["army"] = army },
                ["note"] = note
            };
            using (var req = NewRequest("POST", "/v1/laya/teach", body.ToString(Formatting.None), _settings.LayaTimeoutSeconds))
            {
                var outcome = await SendAsync(req, ct);
                if (outcome != null) return outcome;
                return new AskResult { Ok = true, HttpStatus = req.responseCode, ErrorCode = "OK", Message = string.Empty };
            }
        }

        /// <summary>Cancels a running Ask (the panel closes, the match ends...).</summary>
        public void CancelAsk() => _currentAsk?.Cancel();

        /// <summary>GET /v1/health (no token needed).</summary>
        public async Task<HealthResult> Health(CancellationToken ct = default)
        {
            using (var req = NewRequest("GET", "/v1/health", null, _settings.HealthTimeoutSeconds))
            {
                var outcome = await SendAsync(req, ct);
                if (outcome != null) return new HealthResult { Ok = false, ErrorCode = outcome.ErrorCode, Message = outcome.Message };
                try
                {
                    var h = JsonConvert.DeserializeObject<GatewayHealth>(req.downloadHandler.text);
                    bool ok = h != null && h.status == "ok";
                    return new HealthResult { Ok = ok, Health = h, ErrorCode = ok ? "OK" : GatewayErrors.BadResponse, Message = ok ? $"{h.llm}, {h.mcp_tools} tools" : "Gateway is not healthy." };
                }
                catch (JsonException)
                {
                    return new HealthResult { Ok = false, ErrorCode = GatewayErrors.BadResponse, Message = "Health answer could not be read." };
                }
            }
        }

        /// <summary>POST /v1/decision, fire-and-forget (the gateway only logs it). Errors are logged as warnings.</summary>
        public void SendDecision(string planId, bool approved, string reason = null, string matchId = null)
        {
            _ = SendDecisionAsync(planId, approved, reason, matchId ?? _lastMatchId);
        }

        async Task SendDecisionAsync(string planId, bool approved, string reason, string matchId)
        {
            try
            {
                if (!_settings.HasToken || string.IsNullOrEmpty(planId)) return;
                var body = new JObject { ["match_id"] = matchId ?? string.Empty, ["plan_id"] = planId, ["approved"] = approved };
                if (!string.IsNullOrEmpty(reason)) body["reason"] = reason.Length > 250 ? reason.Substring(0, 250) : reason;
                using (var req = NewRequest("POST", "/v1/decision", body.ToString(Formatting.None), _settings.DecisionTimeoutSeconds))
                {
                    var outcome = await SendAsync(req, CancellationToken.None);
                    if (outcome != null) Debug.LogWarning($"[AI] decision for plan {planId} not delivered: {outcome.ErrorCode}");
                }
            }
            catch (Exception e)
            {
                Debug.LogWarning($"[AI] decision for plan {planId} failed: {e.GetType().Name}");
            }
        }

        // ── plumbing ───────────────────────────────────────────────────────

        UnityWebRequest NewRequest(string method, string path, string jsonBody, int timeoutSeconds)
        {
            var req = new UnityWebRequest(_settings.BaseUrl.TrimEnd('/') + path, method)
            {
                downloadHandler = new DownloadHandlerBuffer(),
                timeout = Mathf.Max(1, timeoutSeconds)
            };
            if (jsonBody != null)
            {
                req.uploadHandler = new UploadHandlerRaw(Encoding.UTF8.GetBytes(jsonBody));
                req.SetRequestHeader("Content-Type", "application/json");
            }
            req.SetRequestHeader("Accept", "application/json");
            if (_settings.HasToken) req.SetRequestHeader("Authorization", "Bearer " + _settings.Token);
            return req;
        }

        /// <summary>Sends and waits. Returns null on HTTP 2xx, otherwise a friendly failure (never throws).</summary>
        static async Task<AskResult> SendAsync(UnityWebRequest req, CancellationToken ct)
        {
            if (ct.IsCancellationRequested) return AskResult.Fail(GatewayErrors.Cancelled, "Cancelled.");
            var tcs = new TaskCompletionSource<bool>();
            var op = req.SendWebRequest();
            if (op.isDone) tcs.TrySetResult(true);
            else op.completed += _ => tcs.TrySetResult(true);

            using (ct.Register(() => { try { req.Abort(); } catch { /* already finished */ } tcs.TrySetResult(true); }))
                await tcs.Task;

            if (ct.IsCancellationRequested) return AskResult.Fail(GatewayErrors.Cancelled, "Cancelled.");

            long status = req.responseCode;
            if (req.result == UnityWebRequest.Result.Success && status >= 200 && status < 300) return null;

            if (req.result == UnityWebRequest.Result.ConnectionError)
            {
                string err = req.error ?? string.Empty;
                if (err.IndexOf("timeout", StringComparison.OrdinalIgnoreCase) >= 0 || err.IndexOf("timed out", StringComparison.OrdinalIgnoreCase) >= 0)
                    return AskResult.Fail(GatewayErrors.AgentTimeout, "The AI took too long to answer. Try a shorter question.", status);
                return AskResult.Fail(GatewayErrors.Offline, "AI gateway is not running (start it from the ai folder).", status);
            }

            switch (status)
            {
                case 401: return AskResult.Fail(GatewayErrors.Unauthorized, "The gateway rejected the token (check GATEWAY_TOKEN).", status);
                case 422: return AskResult.Fail(GatewayErrors.BadRequest, "The gateway rejected the request: " + Detail(req), status);
                case 503: return AskResult.Fail(GatewayErrors.LlmUnavailable, "No language model is reachable (start Ollama or set a Groq key).", status);
                case 504: return AskResult.Fail(GatewayErrors.AgentTimeout, "The AI took too long to answer. Try again.", status);
            }
            if (status >= 500) return AskResult.Fail(GatewayErrors.ServerError, $"AI gateway error ({status}).", status);
            if (status >= 400) return AskResult.Fail(GatewayErrors.BadRequest, $"Request refused ({status}): {Detail(req)}", status);
            return AskResult.Fail(GatewayErrors.Offline, "AI gateway could not be reached.", status);
        }

        /// <summary>Short text from FastAPI's {"detail": ...}; never echoes headers.</summary>
        static string Detail(UnityWebRequest req)
        {
            try
            {
                var text = req.downloadHandler?.text;
                if (string.IsNullOrEmpty(text)) return "no details";
                var detail = JObject.Parse(text)["detail"];
                string s = detail == null ? text : detail.Type == JTokenType.String ? detail.Value<string>() : detail.ToString(Formatting.None);
                return s.Length > 200 ? s.Substring(0, 200) + "…" : s;
            }
            catch (Exception) { return "no details"; }
        }
    }
}
