namespace Emberfront.Core
{
    /// <summary>
    /// Holds current execution authority and local player identity.
    /// In offline sandbox, IsAuthority is true. In online host mode, true only on Host.
    /// </summary>
    public static class GameAuthority
    {
        public static bool IsAuthority { get; set; } = true;
        public static PlayerSlot LocalSlot { get; set; } = PlayerSlot.P1;
        public static bool IsOnline { get; set; } = false;

        public static void Reset()
        {
            IsAuthority = true;
            LocalSlot = PlayerSlot.P1;
            IsOnline = false;
        }
    }

    public interface IGameClock
    {
        float Now { get; }
        uint Tick { get; }
    }
}
