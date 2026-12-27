using ManagedServer.Events;
using Minecraft.Packets.Play.ServerBound;
using Minecraft.Schemas;

namespace ManagedServer.Features.Basic;

/// <summary>
/// Keeps <see cref="Entities.Types.Entity.Sprinting"/> in step with what the player's client says, the
/// two sprinting cases of <c>ServerGamePacketListenerImpl.handlePlayerCommand</c>. The server takes the
/// client's word: whether the player has the food to sprint is decided by the client alone, and vanilla
/// does not check it again here.
/// <p/>
/// Without this a player is never sprinting as far as the server knows, which leaves a sprint costing
/// no more food than a walk and a sprint jump no more than a jump. Vanilla also gives a sprinting
/// entity a movement speed modifier here; nothing on the server simulates a player's movement, so it
/// is not added.
/// </summary>
public class PlayerSprintFeature : ScopedFeature {
    public override void Register() {
        AddEventHandler<PlayerPacketHandleEvent>(e => {
            if (e.Packet is not ServerBoundPlayerCommandPacket packet) {
                return;
            }

            switch (packet.PlayAction) {
                case PlayerAction.StartSprinting:
                    e.Player.Sprinting = true;
                    break;
                case PlayerAction.StopSprinting:
                    e.Player.Sprinting = false;
                    break;
            }
        });
    }
}
