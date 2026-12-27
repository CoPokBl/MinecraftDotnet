using ManagedServer.Entities.Types;
using ManagedServer.Events.Attributes;
using ManagedServer.Events.Types;
using ManagedServer.Features.Basic;
using ManagedServer.Worlds;
using Minecraft.Schemas;

namespace ManagedServer.Events;

/// <summary>
/// Called by <see cref="EffectsFeature"/> once a tick for every status effect an entity has, before its
/// duration is counted down. It is where vanilla's <c>MobEffectInstance.tickServer</c> asks the effect
/// whether to <c>applyEffectTick</c>, so a feature giving an effect something to do every so many ticks
/// listens here and decides that itself; the duration it sees is the one vanilla tests.
/// </summary>
[NotCalledByDefault]
public class EntityEffectTickEvent : IEntityEvent {
    public required LivingEntity LivingEntity { get; init; }

    public required PotionEffect Effect { get; init; }

    public required World World { get; init; }

    public Entity Entity {
        get => LivingEntity;
        init { }
    }
}
