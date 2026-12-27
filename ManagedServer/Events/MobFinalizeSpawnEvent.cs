using ManagedServer.Entities.Types;
using ManagedServer.Events.Types;
using ManagedServer.Spawning;
using ManagedServer.Worlds;

namespace ManagedServer.Events;

/// <summary>
/// A chunk has just been given a mob, and <see cref="Spawn"/> is everything its <c>finalizeSpawn</c>
/// decided: a sheep's colour, whether it is a baby, a cow's variant. Raised before the entity enters the
/// world, so a feature modelling one of those fields sets it here and the entity is first sent with it.
/// </summary>
/// <remarks>
/// <c>ChunkGenerationSpawnFeature</c> applies only what the framework's own entity classes keep: the
/// position, the yaw, the hand, the rolled attributes, the follow range bonus, a fox's held item, and on
/// the animal classes the baby age, a sheep's colour and a cow's, pig's or chicken's variant.
/// </remarks>
public class MobFinalizeSpawnEvent : IEntityEvent {
    public required Entity Entity { get; init; }
    public required World World { get; init; }
    public required SpawnedMob Spawn { get; init; }
}
