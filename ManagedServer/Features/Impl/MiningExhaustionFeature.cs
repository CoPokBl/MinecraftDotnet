using ManagedServer.Events;
using ManagedServer.Food;
using Minecraft.Schemas;

namespace ManagedServer.Features.Impl;

/// <summary>
/// What breaking a block costs a player, the exhaustion in <c>Block.playerDestroy</c>. Every override
/// of that method calls through to it, so the cost is the same for every block, but it is only reached
/// for a block that was really removed by a tool able to harvest it: digging dirt by hand costs, and
/// stone by hand does not.
/// <p/>
/// Charged the tick after the break, when no listener can still cancel it, the same wait
/// <see cref="BlockDropsFeature"/> makes for its drops.
/// </summary>
public class MiningExhaustionFeature : ScopedFeature {
    public override void Register() {
        AddEventHandler<PlayerBreakBlockEvent>(e => {
            if (e.Block.Air || e.Player.GameMode == GameMode.Creative
                || !BlockUtils.CanHarvest(e.Player.HeldItem, e.Block, e.Player.Server.Registry)) {
                return;
            }

            Scope.Server.Scheduler.ScheduleNextTick(() => {
                if (!e.Cancelled) {
                    e.Player.CauseFoodExhaustion(FoodConstants.ExhaustionMine);
                }
            });
        });
    }
}
