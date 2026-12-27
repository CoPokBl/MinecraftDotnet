using Minecraft.Data.Blocks;
using Minecraft.Registry;
using Minecraft.Schemas;
using Minecraft.Schemas.Items;
using Minecraft.Schemas.Vec;
using NBT.Tags;

namespace Minecraft.Data.Loot;

/// <summary>
/// Everything a loot table is allowed to ask about the thing being looted, vanilla's
/// <c>LootContext</c> and the <c>LootContextParams</c> it carries.
/// <p/>
/// This lives in the protocol layer, which cannot see a world or an entity, so what needs one asks
/// through a delegate or an <see cref="ILootEntity"/> instead of the object. A block table asks for
/// little beyond a block state, a tool and a random source; an entity table asks about the entities
/// and the damage source, and leaves <see cref="State"/> null.
/// <p/>
/// A parameter vanilla treats as optional is null here, and the difference between null and a default
/// is load bearing in both directions. <see cref="Tool"/> is <see cref="ItemStack.Air"/> for a bare
/// hand and null only when nothing did the breaking, because <c>ApplyBonusCount</c> skips its whole
/// body on a null tool rather than computing a level of zero.
/// </summary>
public sealed record LootContext(
    IBlock? State,
    Vec3<int> Position,
    RandomSource Random,
    MinecraftRegistry Registry) {

    /// <summary>
    /// <c>LootContextParams.TOOL</c>. <see cref="ItemStack.Air"/> for a bare hand, null when there was
    /// no breaker at all, as <c>Block.dropResources</c> without a tool passes.
    /// </summary>
    public ItemStack? Tool { get; init; } = ItemStack.Air;

    /// <summary>
    /// <c>LootContextParams.EXPLOSION_RADIUS</c>, set only by an explosion that decays its drops. Null
    /// is what makes <c>survives_explosion</c> pass and <c>explosion_decay</c> a no-op, which is every
    /// break that is not one of those.
    /// </summary>
    public float? ExplosionRadius { get; init; }

    /// <summary><c>LootContextParams.BLOCK_ENTITY</c>, for <c>copy_components</c>.</summary>
    public CompoundTag? BlockEntityData { get; init; }

    /// <summary>
    /// The world, for <c>location_check</c> (<c>tall_grass</c> and <c>large_fern</c>, which check what
    /// they are standing on). Null answers the check false.
    /// </summary>
    public Func<Vec3<int>, IBlock>? BlockAt { get; init; }

    /// <summary>
    /// Whether <c>LootContextParams.THIS_ENTITY</c> is set, for <c>entity_properties</c>
    /// (<c>chorus_flower</c> and <c>snow</c>). Both use an empty predicate, so the only question they
    /// ask is whether anything did the breaking; false is vanilla's answer for an absent entity.
    /// </summary>
    public bool HasBreaker { get; init; }


    /// <summary>
    /// <c>LootContext.getLuck</c>. Always zero for a block break: luck is the fishing rod's, and no
    /// block table carries a <c>quality</c> for it to act on. An entity killed by a player carries
    /// that player's <c>minecraft:luck</c>.
    /// </summary>
    public float Luck { get; init; }

    /// <summary><c>LootContextParams.THIS_ENTITY</c>: the entity being looted, for an entity table.</summary>
    public ILootEntity? ThisEntity { get; init; }

    /// <summary><c>ATTACKING_ENTITY</c>, the damage source's causing entity.</summary>
    public ILootEntity? AttackingEntity { get; init; }

    /// <summary><c>DIRECT_ATTACKING_ENTITY</c>, the damage source's direct entity: the arrow, not the archer.</summary>
    public ILootEntity? DirectAttackingEntity { get; init; }

    /// <summary>
    /// <c>LAST_DAMAGE_PLAYER</c>, set only when the entity was killed by a player recently enough to
    /// count. <c>killed_by_player</c> asks nothing else.
    /// </summary>
    public ILootEntity? LastDamagePlayer { get; init; }

    /// <summary><c>DAMAGE_SOURCE</c>, the killing blow.</summary>
    public LootDamageSource? DamageSource { get; init; }

    /// <summary><c>ORIGIN</c>, which <c>damage_source_properties</c> requires to be present.</summary>
    public Vec3<double>? Origin { get; init; }

    /// <summary>
    /// The tables a <c>loot_table</c> entry names, vanilla's resolver. Null resolves nothing, which
    /// drops what a nested table would have given.
    /// </summary>
    public Func<Identifier, LootTable?>? Tables { get; init; }

    /// <summary>
    /// The smelting recipe for a stack, for <c>furnace_smelt</c>: the result of the first recipe that
    /// accepts it, or null. Null leaves the stack raw, which is what vanilla does with no recipe.
    /// </summary>
    public Func<ItemStack, ItemStack?>? Smelt { get; init; }

    public ILootEntity? Entity(LootEntityTarget target) {
        return target switch {
            LootEntityTarget.This => ThisEntity,
            LootEntityTarget.Attacker => AttackingEntity,
            LootEntityTarget.DirectAttacker => DirectAttackingEntity,
            LootEntityTarget.AttackingPlayer => LastDamagePlayer,
            _ => null
        };
    }
}
