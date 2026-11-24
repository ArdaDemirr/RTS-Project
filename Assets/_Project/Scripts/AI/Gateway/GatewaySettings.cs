using System;
using System.IO;
using UnityEngine;

namespace Emberfront.AI.Gateway
{
    /// <summary>
    /// Where the AI gateway lives and the bearer token to call it. The token is read, in order, from the env var
    /// EMBERFRONT_GATEWAY_TOKEN, (Editor only) GATEWAY_TOKEN in &lt;project&gt;/ai/.env, then gateway_token.txt next to the
    /// build exe (or the project folder in the Editor). The token is never logged or shown; only its source is.
    /// </summary>
    public sealed class GatewaySettings
    {
        public const string DefaultBaseUrl = "http://127.0.0.1:8765";
        public const string TokenEnvVar = "EMBERFRONT_GATEWAY_TOKEN";
        public const string UrlEnvVar = "EMBERFRONT_GATEWAY_URL";
        public const string TokenFileName = "gateway_token.txt";

        public string BaseUrl = DefaultBaseUrl;
        public int AskTimeoutSeconds = 60;      // a local LLM can be slow; the gateway itself gives up at 45 s (504)
        public int HealthTimeoutSeconds = 5;
        public int DecisionTimeoutSeconds = 10;
        public int LayaTimeoutSeconds = 8;      // Laya is a local kNN lookup: it answers fast or not at all

        string _token;

        /// <summary>Where the token came from ("env", "ai/.env", "gateway_token.txt", "none"). Safe to display.</summary>
        public string TokenSource { get; private set; } = "none";
        public bool HasToken => !string.IsNullOrEmpty(_token);
        internal string Token => _token;

        public GatewaySettings() { }

        /// <summary>For tests/tools: explicit url and token.</summary>
        public GatewaySettings(string baseUrl, string token)
        {
            if (!string.IsNullOrWhiteSpace(baseUrl)) BaseUrl = baseUrl.TrimEnd('/');
            _token = token;
            TokenSource = string.IsNullOrEmpty(token) ? "none" : "explicit";
        }

        public static GatewaySettings Load()
        {
            var s = new GatewaySettings();
            string url = Environment.GetEnvironmentVariable(UrlEnvVar);
            if (!string.IsNullOrWhiteSpace(url)) s.BaseUrl = url.Trim().TrimEnd('/');

            string token = Environment.GetEnvironmentVariable(TokenEnvVar);
            if (!string.IsNullOrWhiteSpace(token)) { s._token = token.Trim(); s.TokenSource = "env"; return s; }

            string root = RootFolder();
#if UNITY_EDITOR
            token = ReadDotEnvValue(Path.Combine(root, "ai", ".env"), "GATEWAY_TOKEN");
            if (!string.IsNullOrWhiteSpace(token)) { s._token = token; s.TokenSource = "ai/.env"; return s; }
#endif
            try
            {
                string file = Path.Combine(root, TokenFileName);
                if (File.Exists(file))
                {
                    token = File.ReadAllText(file).Trim();
                    if (!string.IsNullOrEmpty(token)) { s._token = token; s.TokenSource = TokenFileName; }
                }
            }
            catch (Exception e) { Debug.LogWarning($"[AI] could not read {TokenFileName}: {e.GetType().Name}"); }
            return s;
        }

        /// <summary>Editor: the project folder (parent of Assets). Build: the folder of the exe (parent of *_Data).</summary>
        static string RootFolder()
        {
            try { return Path.GetDirectoryName(Application.dataPath) ?? "."; }
            catch { return "."; }
        }

        /// <summary>Minimal KEY=VALUE reader (# comments, optional quotes). Returns null when missing.</summary>
        public static string ReadDotEnvValue(string path, string key)
        {
            try
            {
                if (!File.Exists(path)) return null;
                foreach (var raw in File.ReadAllLines(path))
                {
                    var line = raw.Trim();
                    if (line.Length == 0 || line.StartsWith("#")) continue;
                    if (line.StartsWith("export ")) line = line.Substring(7).TrimStart();
                    int eq = line.IndexOf('=');
                    if (eq <= 0 || line.Substring(0, eq).Trim() != key) continue;
                    var value = line.Substring(eq + 1).Trim();
                    if (value.Length >= 2 && (value[0] == '"' || value[0] == '\'') && value[value.Length - 1] == value[0])
                        value = value.Substring(1, value.Length - 2);
                    return value;
                }
            }
            catch (Exception e) { Debug.LogWarning($"[AI] could not read ai/.env: {e.GetType().Name}"); }
            return null;
        }
    }
}
