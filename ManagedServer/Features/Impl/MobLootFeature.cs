using ManagedServer.Damage;
using ManagedServer.Entities.Types;
using ManagedServer.Entities.Types.Animals;
using ManagedServer.Events;
using ManagedServer.Loot;
using ManagedServer.Worlds;
using Minecraft.Data.Generated;
using Minecraft.Data.Loot;
using Minecraft.Registry;
using Minecraft.Schemas;
using Minecraft.Schemas.Items;
using Minecraft.Schemas.Vec;
using Attribute = Minecraft.Data.Generated.Attribute;

namespace ManagedServer.Features.Impl;

/// <summary>
/// What a mob leaves behind, the loot table half of vanilla's <c>LivingEntity.dropAllDeathLoot</c>:
/// <c>dropFromLootTable</c> with the entity context. A player's death is not this; it drops an
/// inventory, not a table.
/// <p/>
/// The roll waits a tick for the reason <see cref="BlockDropsFeature"/>'s does: <c>DeathFeature</c>
/// only reads <see cref="EntityDeathEvent.Cancelled"/> once every listener has run. What the roll reads
/// (the killing blow, whether a player gets the credit, where it died) is taken at the event.
/// <p/>
/// Divergences: the roll draws from the world's <see cref="World.Random"/> rather than the level's
/// per table random sequence, so the distribution is vanilla's and the sequence is not; the
/// <c>mob_drops</c> game rule is not modelled and always on; <c>Mob.dropCustomDeathLoot</c>'s equipment
/// drops are left out, since nothing here hands a mob equipment with drop chances.
/// </summary>
public class MobLootFeature(IEntityLootSource loot) : ScopedFeature {
    public override void Register() {
        AddEventHandler<EntityDeathEvent>(e => {
            if (e.LivingEntity is Player) {
                return;
            }

            LivingEntity entity = e.LivingEntity;
            World world = e.World;
            Death death = Death.Of(entity);

            Scope.Server.Scheduler.ScheduleNextTick(() => {
                if (!e.Cancelled) {
                    DropFromLootTable(world, entity, death);
                }
            });
        });
    }

    /// <summary>
    /// <c>shouldDropLoot</c> then <c>dropFromLootTable</c>: a baby drops nothing, and each stack is
    /// <c>spawnAtLocation</c>ed where the entity died.
    /// </summary>
    private void DropFromLootTable(World world, LivingEntity entity, Death death) {
        if (entity is AgeableMob { IsBaby: true } || loot.TableFor(entity.Type) is not { } table) {
            return;
        }

        foreach (ItemStack stack in table.GetRandomItems(death.Context(world, entity, loot))) {
            EntityDrops.SpawnAtLocation(world, death.Position, stack);
        }
    }
}

/// <summary>
/// What a death is rolled against, taken when it is announced: vanilla's <c>die(DamageSource)</c>
/// argument and <c>lastHurtByPlayerMemoryTime &gt; 0</c>.
/// </summary>
public sealed record Death(DamageSource Source, Player? KillerPlayer, bool PlayerKilled, Vec3<double> Position) {
    /// <summary>
    /// The killing blow is the last hit that landed; an entity whose health something set to zero
    /// directly has none, and dies of <c>minecraft:generic</c>.
    /// </summary>
    public static Death Of(LivingEntity entity) {
        DamageSource source = entity.LastDamageSource ?? new DamageSource(DamageType.Generic);
        return new Death(source, entity.LastHurtByPlayer, entity.LastHurtByPlayerMemoryTime > 0, entity.Position);
    }

    /// <summary>
    /// <c>LivingEntity.dropFromLootTable</c>'s <c>LootParams</c>: this entity, the origin, the damage
    /// source and its two entities, and the killer and their luck only for a player kill.
    /// </summary>
    public LootContext Context(World world, LivingEntity entity, IEntityLootSource loot) {
        MinecraftRegistry registry = world.Server.Registry;
        Player? killer = PlayerKilled ? KillerPlayer : null;

        return new LootContext(null, Floor(Position), world.Random, registry) {
            Tool = null,
            HasBreaker = true,
            ThisEntity = new LootEntityView(entity, registry),
            Origin = Position,
            DamageSource = View(Source, registry),
            AttackingEntity = Source.Attacker is { } attacker ? new LootEntityView(attacker, registry) : null,
            DirectAttackingEntity = Source.Direct is { } direct ? new LootEntityView(direct, registry) : null,
            LastDamagePlayer = killer != null ? new LootEntityView(killer, registry) : null,
            Luck = killer != null ? (float)killer.GetAttributeValue(Attribute.Luck) : 0.0f,
            Tables = loot.Table,
            Smelt = loot.Smelt
        };
    }

    public static LootDamageSource View(DamageSource source, MinecraftRegistry registry) {
        return new LootDamageSource(source.Type.Identifier, tag => source.IsIn(registry, tag),
            source.Attacker is { } attacker ? new LootEntityView(attacker, registry) : null,
            source.Direct is { } direct ? new LootEntityView(direct, registry) : null,
            ReferenceEquals(source.Attacker, source.Direct));
    }

    private static Vec3<int> Floor(Vec3<double> position) {
        return new Vec3<int>(Mth.Floor(position.X), Mth.Floor(position.Y), Mth.Floor(position.Z));
    }
}
