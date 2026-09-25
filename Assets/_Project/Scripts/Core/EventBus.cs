using System;
using System.Collections.Generic;

namespace Emberfront.Core
{
    public readonly struct GameEvent
    {
        public readonly GameEventType Type;
        public readonly PlayerSlot Player;
        public readonly string Zone;
        public readonly string DefId;
        public readonly float Time;

        public GameEvent(GameEventType type, PlayerSlot player, string zone, string defId, float time)
        {
            Type = type;
            Player = player;
            Zone = zone ?? string.Empty;
            DefId = defId ?? string.Empty;
            Time = time;
        }
    }

    public sealed class EventBus
    {
        public event Action<GameEvent> OnEvent;
        private readonly List<GameEvent> _history = new List<GameEvent>();

        public void Publish(GameEvent e)
        {
            _history.Add(e);
            OnEvent?.Invoke(e);
        }

        public IReadOnlyList<GameEvent> Recent(PlayerSlot viewer, float lastSeconds, float currentTime)
        {
            var result = new List<GameEvent>();
            float cutoff = currentTime - lastSeconds;
            for (int i = _history.Count - 1; i >= 0; i--)
            {
                var evt = _history[i];
                if (evt.Time < cutoff) break;
                // Only return events belonging to viewer or general events
                if (evt.Player == viewer || evt.Player == PlayerSlot.None)
                {
                    result.Add(evt);
                }
            }
            result.Reverse();
            return result;
        }

        public void Clear()
        {
            _history.Clear();
            OnEvent = null;
        }
    }
}
