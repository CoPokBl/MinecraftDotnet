using ManagedServer.Entities.Types;
using ManagedServer.Entities.Types.Animals;
using ManagedServer.Events;
using ManagedServer.Interaction;
using ManagedServer.Items;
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
/// Shearing a sheep, the shears branch of vanilla's <c>Sheep.mobInteract</c> and <c>Sheep.shear</c>: the
/// <c>shearing/sheep</c> table, each item popped on its own with a small push, and the sheep left
/// bare until it eats grass. Shears that hit a sheep with no wool are consumed with nothing done.
/// </summary>
public class SheepShearingFeature(IEntityLootSource loot) : ScopedFeature {
    /// <summary><c>BuiltInLootTables.SHEAR_SHEEP</c>.</summary>
    public static readonly Identifier ShearSheep = "minecraft:shearing/sheep";

    public override void Register() {
        AddEventHandler<PlayerEntityInteractEvent>(e => {
            if (e.Result.ConsumesAction || !AnimalInteraction.CanInteract(e, out Sheep? sheep)) {
                return;
            }

            ItemStack stack = e.Player.GetItemInHand(e.UsedHand);
            if (stack.Type.Identifier != Item.Shears.Identifier) {
                return;
            }

            if (!sheep.ReadyForShearing) {
                e.Result = InteractionResult.Consume;
                return;
            }

            Shear(e.World, sheep, stack);
            e.Player.HurtAndBreak(e.UsedHand, 1);
            e.Result = InteractionResult.SuccessServer;
        });
    }

    /// <summary><c>Sheep.shear</c>.</summary>
    public void Shear(World world, Sheep sheep, ItemStack tool) {
        world.PlaySound(SoundType.SheepShear, sheep, SoundCategory.Players);

        if (loot.Table(ShearSheep) is { } table) {
            MinecraftRegistry registry = world.Server.Registry;
            LootContext context = new(null, Floor(sheep.Position), world.Random, registry) {
                Tool = tool,
                HasBreaker = true,
                ThisEntity = new LootEntityView(sheep, registry),
                Origin = sheep.Position,
                Tables = loot.Table,
                Smelt = loot.Smelt
            };

            foreach (ItemStack drop in table.GetRandomItems(context)) {
                for (int i = 0; i < drop.Count; i++) {
                    if (EntityDrops.SpawnAtLocation(world, sheep, drop.WithCount(1), 1.0f) is not { } item) {
                        continue;
                    }

                    RandomSource random = sheep.Random;
                    item.Velocity += new Vec3<double>(
                        (random.NextFloat() - random.NextFloat()) * 0.1f,
                        random.NextFloat() * 0.05f,
                        (random.NextFloat() - random.NextFloat()) * 0.1f);
                }
            }
        }

        sheep.Sheared = true;
    }

    private static Vec3<int> Floor(Vec3<double> position) {
        return new Vec3<int>(Mth.Floor(position.X), Mth.Floor(position.Y), Mth.Floor(position.Z));
    }
}
