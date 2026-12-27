using ManagedServer.Events.Attributes;
using ManagedServer.Events.Types;
using ManagedServer.Explosions;
using ManagedServer.Worlds;
using Minecraft.Data.Blocks;
using Minecraft.Schemas.Items;
using Minecraft.Schemas.Vec;

namespace ManagedServer.Events;

/// <summary>
/// An explosion asking what a block it is destroying drops, the <c>state.getDrops(params)</c> of
/// <c>BlockBehaviour.onExplosionHit</c>. Fired before the block is replaced, so <see cref="Block"/> is
/// still in the world. A listener adds stacks to <see cref="Drops"/>; nothing core does, so with no
/// listener an explosion drops nothing. The explosion merges what every block gave and spawns the
/// result once all of them are gone, as vanilla does.
/// </summary>
[BuiltinEvent]
public class ExplosionBlockDropsEvent : IWorldEvent {
    public required World World { get; init; }
    public required Vec3<int> Position { get; init; }
    public required IBlock Block { get; init; }
    public required Explosion Explosion { get; init; }

    /// <summary>
    /// <c>EXPLOSION_RADIUS</c> for the loot context: the radius when the explosion decays its drops,
    /// otherwise null, which is what makes <c>survives_explosion</c> pass and <c>explosion_decay</c> keep
    /// everything.
    /// </summary>
    public float? ExplosionRadius => Explosion.BlockInteraction == BlockInteraction.DestroyWithDecay
        ? Explosion.Radius
        : null;

    /// <summary>
    /// The <c>doDropExperienceHack</c> handed to <c>spawnAfterBreak</c>: whether the explosion is credited
    /// to a player, which is the only case an ore broken by one gives experience.
    /// </summary>
    public bool CreditedToPlayer => Explosion.IndirectSourceEntity is Entities.Types.Player;

    public List<ItemStack> Drops { get; } = [];
}
