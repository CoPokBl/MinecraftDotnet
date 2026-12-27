using ManagedServer.Entities.Types;
using ManagedServer.Events;
using ManagedServer.Ticking.Rules;
using Minecraft.Data.Blocks;
using Minecraft.Data.Generated;

namespace ManagedServer.Features.Impl;

/// <summary>
/// <c>FarmlandBlock.fallOn</c>: a living thing landing on farmland turns it back to dirt, more surely the
/// further it fell, if it is big enough.
/// </summary>
/// <remarks>
/// A player is always allowed to, there being no spawn protection, and a mob only with
/// <c>mob_griefing</c> on.
/// </remarks>
public class FarmlandTrampleFeature : ScopedFeature {
    public override void Register() {
        AddEventHandler<EntityLandEvent>(e => {
            IBlock state = e.World.GetBlockOr(e.LandedOn, Block.Air);
            if (!BlockClasses.Is(state.Identifier, BlockClass.FarmlandBlock)) {
                return;
            }

            if (e.World.Random.NextFloat() < e.FallDistance - 0.5 && e.Entity is LivingEntity living
                && (living is Player || e.World.Server.GameRules.MobGriefing)
                && living.BbWidth * living.BbWidth * living.BbHeight > 0.512F) {
                FarmlandTickRule.TurnToBaseBlock(state, e.World, e.LandedOn);
            }
        });
    }
}
