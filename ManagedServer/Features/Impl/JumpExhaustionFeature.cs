using ManagedServer.Events;
using ManagedServer.Food;

namespace ManagedServer.Features.Impl;

/// <summary>
/// What a jump costs a player, the exhaustion in <c>ServerPlayer.jumpFromGround</c>: a sprinting jump
/// four times a standing one.
/// <p/>
/// The server has no jump input to read, so a jump is what
/// <c>ServerGamePacketListenerImpl.handlePlayerPositionChange</c> takes for one: a move that leaves the
/// ground going up, where the server had the player on the ground before it.
/// </summary>
public class JumpExhaustionFeature : ScopedFeature {
    public override void Register() {
        AddEventHandler<PlayerMoveFromClientEvent>(e => {
            if (!e.WasOnGround || e.OnGround || e.To.Y - e.From.Y <= 0.0) {
                return;
            }

            e.Player.CauseFoodExhaustion(e.Player.Sprinting
                ? FoodConstants.ExhaustionSprintJump
                : FoodConstants.ExhaustionJump);
        });
    }
}
