using ManagedServer.Entities.Types;
using ManagedServer.Events;
using ManagedServer.Features;
using ManagedServer.Worlds;
using Minecraft.Packets.Play.ClientBound;
using Minecraft.Packets.Play.ServerBound;
using Minecraft.Schemas;
using Minecraft.Schemas.Vec;

namespace SurvivalServer.Features;

/// <summary>
/// The world spawn: told to each player as they join, which is what a compass points at, and where
/// they come back after dying. Takes the place of <c>RespawnFeature</c>, which brings a player back
/// where they died.
/// </summary>
/// <remarks>
/// Deliberately short of vanilla's <c>ServerPlayer.findRespawnPositionAndUseSpawnBlock</c>: there are
/// no beds or respawn anchors to prefer over the world spawn, and the spawn radius scatter is not done,
/// so everyone comes back on the same block.
/// </remarks>
public class WorldSpawnFeature(World overworld, Func<SpawnPoint> spawn) : ScopedFeature {
    public override void Register() {
        AddEventHandler<PlayerLoginEvent>(e => SendSpawn(e.Player));

        AddEventHandler<PlayerPacketHandleEvent>(e => {
            if (e.Packet is not ServerBoundClientStatusPacket {
                    Action: ServerBoundClientStatusPacket.StatusAction.Respawn
                }) {
                return;
            }

            // handleClientCommand respawns only a dead player this way. A living one asking is back from
            // the end credits, which EndPortalFeature answers.
            Player player = e.Player;
            if (player.Health > 0f) {
                return;
            }

            SpawnPoint at = spawn();
            Vec3<double> position = new(at.X + 0.5, at.Y, at.Z + 0.5);

            if (ReferenceEquals(player.World, overworld)) {
                overworld.RemovePlayer(player);
                player.Heal();
                player.FoodData.Reset();
                player.Position = position;
                player.Respawn();
                overworld.AddPlayer(player);
            } else {
                player.Heal();
                player.FoodData.Reset();
                player.Position = position;
                player.SetWorld(overworld);
                player.Respawn(overworld);
            }
        });
    }

    private void SendSpawn(Player player) {
        SpawnPoint at = spawn();
        player.SendPacket(new ClientBoundSetDefaultSpawnPositionPacket {
            Dimension = overworld.DimensionId,
            Location = new Vec3<int>(at.X, at.Y, at.Z),
            Yaw = Angle.Zero,
            Pitch = Angle.Zero
        });
    }
}
