using System;
using System.Collections.Generic;
using Emberfront.Core;
using UnityEngine;

namespace Emberfront.AI.Execution
{
    /// <summary>
    /// Online client: the host drops a peer's commands past max_commands_per_second_per_player (20), so a big AI plan is
    /// spaced out instead of fired in one frame. Keeps <see cref="BudgetPerSecond"/> sends per rolling second (room is
    /// left for the player's own orders). Pure and clock-injectable so it is unit-testable.
    /// </summary>
    public sealed class CommandPacer
    {
        public const int BudgetPerSecond = 12;

        readonly Func<double> _clock;
        readonly Action<GameCommand> _send;
        readonly int _budget;
        readonly Queue<double> _sent = new Queue<double>();   // one timestamp per wire part
        readonly Queue<GameCommand> _pending = new Queue<GameCommand>();

        public CommandPacer(Func<double> clock, Action<GameCommand> send, int budget = BudgetPerSecond)
        {
            _clock = clock; _send = send; _budget = Math.Max(1, budget);
        }

        public int Pending => _pending.Count;

        /// <summary>Sends now when the budget allows (and nothing waits ahead of it), else queues. Returns true when sent now.</summary>
        public bool Enqueue(GameCommand cmd)
        {
            if (cmd == null) return true;
            _pending.Enqueue(cmd);
            Pump();
            return _pending.Count == 0 || !_pending.Contains(cmd);
        }

        /// <summary>Sends as many queued commands as the rolling-second budget allows.</summary>
        public void Pump()
        {
            double now = _clock();
            while (_sent.Count > 0 && now - _sent.Peek() > 1.0) _sent.Dequeue();
            while (_pending.Count > 0)
            {
                int parts = 0;
                foreach (var _ in CommandBus.Split(_pending.Peek())) parts++;
                if (parts < 1) parts = 1;
                if (_sent.Count > 0 && _sent.Count + parts > _budget) return;   // an empty window always lets one command through
                var cmd = _pending.Dequeue();
                for (int i = 0; i < parts; i++) _sent.Enqueue(now);
                _send(cmd);
            }
        }

        public void Clear() { _pending.Clear(); _sent.Clear(); }
    }

    /// <summary>Drives the shared client pacer every frame; created on first use, only exists online.</summary>
    sealed class CommandPacerPump : MonoBehaviour
    {
        static CommandPacer _pacer;
        static CommandPacerPump _instance;

        public static CommandPacer Pacer =>
            _pacer ??= new CommandPacer(() => System.Diagnostics.Stopwatch.GetTimestamp() / (double)System.Diagnostics.Stopwatch.Frequency, CommandBus.Submit);

        public static void Ensure()
        {
            if (_instance != null) return;
            var go = new GameObject("AiCommandPacer") { hideFlags = HideFlags.HideAndDontSave };
            _instance = go.AddComponent<CommandPacerPump>();
        }

        void Update()
        {
            if (_pacer == null) return;
            var mc = Emberfront.Gameplay.MatchController.Instance;
            if (mc != null && mc.IsOver) _pacer.Clear();   // match ended: nothing more may be sent
            else _pacer.Pump();
        }

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
        static void ResetStatics()
        {
            _pacer?.Clear(); _pacer = null; _instance = null;
            UnityEngine.SceneManagement.SceneManager.sceneUnloaded -= OnSceneUnloaded;
            UnityEngine.SceneManagement.SceneManager.sceneUnloaded += OnSceneUnloaded;
        }

        static void OnSceneUnloaded(UnityEngine.SceneManagement.Scene _) => _pacer?.Clear();
    }
}
