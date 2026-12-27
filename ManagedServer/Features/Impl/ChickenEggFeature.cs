using ManagedServer.Entities.Types;
using ManagedServer.Entities.Types.Animals;
using ManagedServer.Events;
using ManagedServer.Loot;
using ManagedServer.Viewables;
using ManagedServer.Worlds;
using Minecraft.Data.Generated;
using Minecraft.Data.Loot;
using Minecraft.Registry;
using Minecraft.Schemas;
using Minecraft.Schemas.Items;
using Minecraft.Schemas.Sound;
using Minecraft.Schemas.Vec;

namespace ManagedServer.Features.Impl;

/// <summary>
/// A chicken laying an egg every five to ten minutes, the end of vanilla's <c>Chicken.aiStep</c>: the
/// <c>gameplay/chicken_lay</c> gift table, which picks the egg by the chicken's variant. Runs on the
/// server tick after the physics, as <see cref="MobAgeingFeature"/> does.
/// </summary>
public class ChickenEggFeature(IEntityLootSource loot) : ScopedFeature {
    /// <summary><c>BuiltInLootTables.CHICKEN_LAY</c>.</summary>
    public static readonly Identifier ChickenLay = "minecraft:gameplay/chicken_lay";

    public override void Register() {
        AddEventHandler<ServerTickEvent>(e => {
            foreach (World world in Scope is World scoped ? [scoped] : e.Server.Worlds) {
                foreach (Entity entity in world.Entities.GetEntities()) {
                    if (entity is Chicken chicken) {
                        Tick(world, chicken);
                    }
                }
            }
        });
    }

    private void Tick(World world, Chicken chicken) {
        if (!chicken.IsAlive || chicken.IsBaby || --chicken.EggTime > 0) {
            return;
        }

        if (DropFromGiftLootTable(world, chicken)) {
            RandomSource random = chicken.Random;
            world.PlaySound(SoundType.ChickenEgg, chicken.Position, SoundCategory.Neutral, 1.0f,
                (random.NextFloat() - random.NextFloat()) * 0.2f + 1.0f);
        }

        chicken.EggTime = chicken.Random.NextInt(6000) + 6000;
    }

    /// <summary><c>LivingEntity.dropFromGiftLootTable</c>: whether anything came out.</summary>
    private bool DropFromGiftLootTable(World world, Chicken chicken) {
        if (loot.Table(ChickenLay) is not { } table) {
            return false;
        }

        MinecraftRegistry registry = world.Server.Registry;
        LootContext context = new(null, Floor(chicken.Position), world.Random, registry) {
            Tool = null,
            HasBreaker = true,
            ThisEntity = new LootEntityView(chicken, registry),
            Origin = chicken.Position,
            Tables = loot.Table,
            Smelt = loot.Smelt
        };

        ItemStack[] drops = table.GetRandomItems(context);
        foreach (ItemStack drop in drops) {
            EntityDrops.SpawnAtLocation(world, chicken, drop);
        }

        return drops.Length > 0;
    }

    private static Vec3<int> Floor(Vec3<double> position) {
        return new Vec3<int>(Mth.Floor(position.X), Mth.Floor(position.Y), Mth.Floor(position.Z));
    }
}
