using ManagedServer.Entities.Types;
using ManagedServer.Entities.Types.Monsters;
using ManagedServer.Events;
using ManagedServer.Worlds;
using Minecraft.Data.Blocks;
using Minecraft.Data.Enchantments;
using Minecraft.Data.Generated;
using Minecraft.Packets.Play.ClientBound;
using Minecraft.Registry;
using Minecraft.Schemas;
using Minecraft.Schemas.Items;
using Minecraft.Schemas.Vec;

namespace ManagedServer.Features.Monsters;

/// <summary>
/// A silverfish comes out of a broken infested block, vanilla's <c>InfestedBlock.spawnAfterBreak</c>:
/// at the bottom middle of the block, facing south, unless the tool carries an enchantment in
/// <c>minecraft:prevents_infested_spawns</c>. Both of <c>BlockDropsFeature</c>'s paths reach it, the
/// player's (which needs the tool to harvest, as <c>playerDestroy</c> does) and a destroy that drops
/// resources, which is how a silverfish waking its friends breaks them open. Like the drops it waits a
/// tick, for the break to be settled.
/// </summary>
public class InfestedBlockFeature : ScopedFeature {
    private readonly Dictionary<(World World, Vec3<int> Position), ulong> _handled = [];

    public override void Register() {
        AddEventHandler<PlayerBreakBlockEvent>(e => {
            if (!InfestedBlocks.IsInfested(e.Block)) {
                return;
            }

            ulong now = Scope.Server.CurrentTick;
            if (_handled.Count > 64) {
                foreach ((World, Vec3<int>) stale in _handled.Where(kvp => kvp.Value != now).Select(kvp => kvp.Key).ToArray()) {
                    _handled.Remove(stale);
                }
            }

            _handled[(e.World, e.Position)] = now;

            Player player = e.Player;
            ItemStack tool = player.HeldItem;
            if (player.GameMode == GameMode.Creative || !BlockUtils.CanHarvest(tool, e.Block, player.Server.Registry)) {
                return;
            }

            World world = e.World;
            Vec3<int> position = e.Position;
            Scope.Server.Scheduler.ScheduleNextTick(() => {
                if (!e.Cancelled) {
                    SpawnAfterBreak(world, position, tool);
                }
            });
        });

        AddEventHandler<WorldChangeEvent>(e => {
            if (e.Cancelled || !e.DropResources || !InfestedBlocks.IsInfested(e.OldState)) {
                return;
            }

            if (_handled.Remove((e.World, e.Position), out ulong tick) && tick == Scope.Server.CurrentTick) {
                return;
            }

            World world = e.World;
            Vec3<int> position = e.Position;
            Scope.Server.Scheduler.ScheduleNextTick(() => {
                if (!e.Cancelled) {
                    SpawnAfterBreak(world, position, ItemStack.Air);
                }
            });
        });
    }

    private static void SpawnAfterBreak(World world, Vec3<int> pos, ItemStack tool) {
        if (PreventsInfestedSpawns(tool, world.Server.Registry)) {
            return;
        }

        Silverfish silverfish = new();
        silverfish.Position = new Vec3<double>(pos.X + 0.5, pos.Y, pos.Z + 0.5);
        silverfish.LastTickPosition = silverfish.Position;
        silverfish.SetWorld(world);
        silverfish.SendToViewers(new ClientBoundEntityEventPacket {
            EntityId = silverfish.NetId,
            Status = ClientBoundEntityEventPacket.EntityEventType.MobPoof
        });
    }

    /// <summary><c>EnchantmentHelper.hasTag</c>: any enchantment on the item in the tag.</summary>
    private static bool PreventsInfestedSpawns(ItemStack tool, MinecraftRegistry registry) {
        foreach ((IEnchantment enchantment, int _) in tool.GetOrDefault(DataComponent.Enchantments, [])) {
            if (registry.Enchantments.Tags.Contains(registry, MonsterTags.PreventsInfestedSpawns, enchantment.Identifier)) {
                return true;
            }
        }

        return false;
    }
}
