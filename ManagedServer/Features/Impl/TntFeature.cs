using ManagedServer.Entities.Types;
using ManagedServer.Events;
using ManagedServer.Explosions;
using ManagedServer.Interaction;
using ManagedServer.Items;
using ManagedServer.Viewables;
using ManagedServer.Worlds;
using Minecraft.Data.Blocks;
using Minecraft.Data.Generated;
using Minecraft.Data.Generated.BlockTypes;
using Minecraft.Placement;
using Minecraft.Schemas;
using Minecraft.Schemas.Items;
using Minecraft.Schemas.Sound;
using Minecraft.Schemas.Vec;
using Minecraft.Text;

namespace ManagedServer.Features.Impl;

/// <summary>
/// Vanilla's <c>TntBlock</c>: lit by a flint and steel or a fire charge, by an explosion reaching it, and
/// by breaking an unstable one, each time becoming a <see cref="PrimedTnt"/>. The primed entity explodes
/// on its own; this is only what lights it. Breaking an unstable one is read off
/// <c>PlayerBreakBlockEvent</c>, so <c>BlockBreakingFeature</c> has to be registered with it.
/// <p/>
/// Not lit here, though vanilla lights it: by redstone (<c>onPlace</c> and <c>neighborChanged</c> read
/// the neighbour signal, and there is none), by a burning projectile (<c>onProjectileHit</c>, for the
/// projectile's feature to call <see cref="Prime"/>), and by fire spreading into it (<c>FireBlock</c>'s
/// tick, which nothing runs).
/// </summary>
public class TntFeature : ScopedFeature {
    public override void Register() {
        AddInteractionRule(new TntInteractionRule());
        EventCancelers.Add(Scope.Server.ExplosionHitRules.Add(new TntExplosionHitRule(), Scope));

        // TntBlock.playerWillDestroy. Deferred like a drop is, so a break a later listener vetoes lights
        // nothing.
        AddEventHandler<PlayerBreakBlockEvent>(e => {
            if (e.Block is not TntBlock { Unstable: true } || e.Player.GameMode == GameMode.Creative) {
                return;
            }

            Scope.Server.Scheduler.ScheduleNextTick(() => {
                if (!e.Cancelled) {
                    Prime(e.World, e.Position, null);
                }
            });
        });
    }

    /// <summary>
    /// <c>TntBlock.prime</c>: a primed TNT in the middle of the block's floor, the priming sound to
    /// everyone. False, with nothing spawned, while <c>tnt_explodes</c> is off. Removing the block is the
    /// caller's.
    /// <p/>
    /// An adventure mode player can never prime it here. Vanilla lets one whose item's
    /// <c>can_break</c> predicate matches the block, and that component's predicates are not evaluated.
    /// </summary>
    public static bool Prime(World world, Vec3<int> pos, LivingEntity? source) {
        if (!world.Server.GameRules.TntExplodes) {
            return false;
        }

        if (source is Player { GameMode: GameMode.Adventure }) {
            return false;
        }

        PrimedTnt tnt = new(world, new Vec3<double>(pos.X + 0.5, pos.Y, pos.Z + 0.5), source);
        world.Spawn(tnt);
        world.GetAudienceOf(pos).PlaySound(SoundType.TntPrimed, tnt.Position, SoundCategory.Blocks, 1.0f, 1.0f);
        return true;
    }
}

/// <summary><c>TntBlock.useItemOn</c>.</summary>
public sealed class TntInteractionRule : IBlockInteractionRule {
    /// <summary><c>Level.setBlock</c>'s flags in <c>useItemOn</c>, vanilla's literal 11.</summary>
    private const int Flags = BlockUpdateFlags.NeighborUpdates | BlockUpdateFlags.Clients | BlockUpdateFlags.Immediate;

    public BlockClass VanillaClass => BlockClass.TntBlock;

    public InteractionResult UseItemOn(IBlock block, World world, Vec3<int> pos, Player player, Hand hand,
        ItemStack stack, BlockHit hit) {
        bool flintAndSteel = stack.Type.Identifier == Item.FlintAndSteel.Identifier;
        if (!flintAndSteel && stack.Type.Identifier != Item.FireCharge.Identifier) {
            return InteractionResult.TryWithEmptyHand;
        }

        if (TntFeature.Prime(world, pos, player)) {
            world.SetBlock(pos, Block.Air, flags: Flags);
            if (flintAndSteel) {
                player.HurtAndBreak(hand, 1);
            }
            else if (player.GameMode != GameMode.Creative) {
                player.SetItemInHand(hand, stack.SubtractCount(1));
            }
        }
        else if (!world.Server.GameRules.TntExplodes) {
            player.SendActionBar(TextComponent.Translatable("block.minecraft.tnt.disabled"));
            return InteractionResult.Pass;
        }

        return InteractionResult.Success;
    }
}

/// <summary><c>TntBlock.dropFromExplosion</c> and <c>TntBlock.wasExploded</c>.</summary>
public sealed class TntExplosionHitRule : IExplosionHitRule {
    public BlockClass VanillaClass => BlockClass.TntBlock;

    public bool DropFromExplosion(Explosion explosion) => false;

    /// <summary>A primed TNT on a short fuse, credited to whoever the explosion was.</summary>
    public void WasExploded(World world, Vec3<int> pos, Explosion explosion) {
        if (!world.Server.GameRules.TntExplodes) {
            return;
        }

        PrimedTnt primed = new(world, new Vec3<double>(pos.X + 0.5, pos.Y, pos.Z + 0.5), explosion.IndirectSourceEntity);
        primed.Fuse = PrimedTnt.RandomShortFuse(primed.Fuse, world.Random);
        world.Spawn(primed);
    }
}
