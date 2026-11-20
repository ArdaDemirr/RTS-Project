namespace Emberfront.Core
{
    public enum PlayerSlot : byte
    {
        P1 = 0,
        P2 = 1,
        None = 255
    }

    public enum EntityKind : byte
    {
        Unit = 1,
        Building = 2,
        ResourceNode = 3
    }

    public enum ResourceType : byte
    {
        Wood = 0,
        Food = 1,
        Gold = 2,
        Stone = 3
    }

    public enum ArmorClass : byte
    {
        Worker = 0,
        Infantry = 1,
        Ranged = 2,
        Cavalry = 3,
        Building = 4
    }

    public enum UnitState : byte
    {
        Idle = 0,
        Moving = 1,
        Gathering = 2,
        Constructing = 3,
        Attacking = 4,
        Dead = 5
    }

    public enum BuildingState : byte
    {
        UnderConstruction = 0,
        Active = 1,
        Destroyed = 2
    }

    public enum GameEventType : byte
    {
        UnderAttack,
        UnitLost,
        BuildingLost,
        BuildingCompleted,
        TrainingCompleted,
        ResearchCompleted,
        ResourceDepleted,
        EnemySpotted,
        PopCapReached,
        MatchEnded
    }
}
