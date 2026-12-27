using ManagedServer.Entities.Types.Animals;
using ManagedServer.Entities.Types.Monsters;
using ManagedServer.Events;
using ManagedServer.Features.Impl;
using ManagedServer.Loot;
using ManagedServer.Worlds;
using Minecraft.Data.Blocks;
using Minecraft.Data.Generated;
using Minecraft.Data.Loot;
using Minecraft.Schemas;
using Minecraft.Schemas.Items;
using Minecraft.Schemas.Vec;

namespace ManagedServer.Features.Monsters;

/// <summary>
/// A dead enderman drops what it carried, vanilla's <c>Enderman.dropCustomDeathLoot</c>: the block's
/// own loot table rolled as if broken with a diamond axe enchanted by <c>enderman_loot_drop</c>, so grass
/// comes back as grass rather than dirt. Waits a tick for the death to be settled, as
/// <see cref="MobLootFeature"/> does.
/// </summary>
/// <param name="tool">
/// The tool the table is rolled with. Null is vanilla's: the <c>enderman_loot_drop</c> enchantment provider
/// is a single silk touch I, and the difficulty it is handed cannot change a single enchantment.
/// </param>
public class EndermanCarriedBlockDropFeature(IBlockLootSource loot, ItemStack? tool = null) : ScopedFeature {
    private readonly ItemStack _tool = tool
                                       ?? new ItemStack(Item.DiamondAxe).With(DataComponent.Enchantments, [(Enchantment.SilkTouch, 1)]);

    public override void Register() {
        AddEventHandler<EntityDeathEvent>(e => {
            if (e.LivingEntity is not Enderman { CarriedBlock: { } carried } enderman) {
                return;
            }

            World world = e.World;
            Vec3<double> position = enderman.Position;
            Scope.Server.Scheduler.ScheduleNextTick(() => {
                if (!e.Cancelled) {
                    Drop(world, enderman, carried, position);
                }
            });
        });
    }

    private void Drop(World world, Enderman enderman, IBlock carried, Vec3<double> position) {
        if (loot.TableFor(carried) is not { } table) {
            return;
        }

        Vec3<int> blockPos = new(Mth.Floor(position.X), Mth.Floor(position.Y), Mth.Floor(position.Z));
        LootContext context = new(carried, blockPos, world.Random, world.Server.Registry) {
            Tool = _tool,
            HasBreaker = true,
            ThisEntity = new LootEntityView(enderman, world.Server.Registry),
            Origin = position,
            BlockAt = pos => world.GetBlockOr(pos, Block.Air)
        };

        foreach (ItemStack stack in table.GetRandomItems(context)) {
            EntityDrops.SpawnAtLocation(world, position, stack);
        }
    }
}
