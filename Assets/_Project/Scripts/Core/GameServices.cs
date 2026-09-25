using System;
using UnityEngine;

namespace Emberfront.Core
{
    public static class GameServices
    {
        public static ISpawnService Spawner { get; set; }
        public static ICommandTransport Commands { get; set; }
        public static IVisibilityService Visibility { get; set; }
        public static IGameClock Clock { get; set; }
        public static IGameQuery Query { get; set; }
        public static EventBus Events { get; set; } = new EventBus();

        public static void Reset()
        {
            Spawner = null;
            Commands = null;
            Visibility = null;
            Clock = null;
            Query = null;
            Events?.Clear();
            Events = new EventBus();
        }
    }

    public static class GameLog
    {
        public static void Info(string category, string message)
        {
            Debug.Log($"[{category}] {message}");
        }

        public static void Warn(string category, string message)
        {
            Debug.LogWarning($"[{category}] {message}");
        }

        public static void Error(string category, string message)
        {
            Debug.LogError($"[{category}] {message}");
        }
    }
}
