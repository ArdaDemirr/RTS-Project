using System.Collections.Generic;
using UnityEngine;
using EntityId = Emberfront.Core.EntityId;

namespace Emberfront.Core
{
    public interface ISpawnService
    {
        GameObject SpawnUnit(string defId, PlayerSlot owner, Vector3 position, Quaternion rotation);
        GameObject SpawnBuilding(string defId, PlayerSlot owner, Vector3 position, Quaternion rotation, bool underConstruction);
        GameObject SpawnResourceNode(string defId, Vector3 position, Quaternion rotation);
        void Despawn(GameObject go);
    }

    public interface ICommandTransport
    {
        void Send(GameCommand cmd);
    }

    public interface IEntityView
    {
        EntityId Id { get; }
        EntityKind Kind { get; }
        string DefId { get; }
        PlayerSlot Owner { get; }
        Vector3 Position { get; }
        bool IsAlive { get; }
        float HealthNormalized { get; }
    }

    public interface IPlayerStateView
    {
        PlayerSlot Slot { get; }
        ResourceBag Resources { get; }
        int Population { get; }
        int PopCap { get; }
        int Age { get; }
        bool HasTech(string techId);
        bool HasRequiredBuilding(string buildingDefId);
        IReadOnlyList<IEntityView> Buildings { get; }
        IReadOnlyList<IEntityView> Units { get; }
    }

    public interface IVisibilityService
    {
        bool IsVisibleTo(PlayerSlot viewer, Vector3 worldPos);
        bool IsEntityVisibleTo(PlayerSlot viewer, IEntityView entity);
        IReadOnlyList<IEntityView> GetVisibleEnemies(PlayerSlot viewer);
        string ZoneOf(Vector3 worldPos);
    }

    public interface IGameQuery
    {
        IPlayerStateView GetPlayer(PlayerSlot slot);
        bool TryGetEntity(EntityId id, out IEntityView view);
    }
}
