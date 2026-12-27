using ManagedServer.Entities.Types;
using ManagedServer.Events;
using ManagedServer.Portals;
using ManagedServer.Worlds;
using Minecraft.Packets.Play.ServerBound;

namespace ManagedServer.Features.Impl;

/// <summary>
/// End portals: one in any of <c>entrances</c> leads to the arrival platform in <c>end</c>, built as the
/// entity arrives, and one in the end leads to the world spawn. A player's first way out plays the
/// credits, and the client's request to respawn after them is what carries the player home, keeping
/// everything they had.
/// <p/>
/// Register it on the server, since the respawn request is heard there. Making a portal is
/// <see cref="EnderEyeFeature"/>; this is only the travel.
/// <p/>
/// End gateways are not here. A gateway exists only once the dragon has been killed, it is the dragon
/// fight that places them, and there is no dragon fight. Also not ported: the portal chunk ticket, and
/// <c>PlayerSpawnFinder</c>'s search around the world spawn for somewhere a player fits, which the
/// default respawn replaces with the spawn block itself.
/// </summary>
public class EndPortalFeature : ScopedFeature {
    private readonly World _end;
    private readonly World[] _entrances;
    private readonly Func<WorldSpawn> _worldSpawn;
    private readonly Func<Player, TeleportTransition>? _playerRespawn;

    /// <param name="end">The end.</param>
    /// <param name="entrances">The worlds whose end portals lead into it. Vanilla's is every other dimension.</param>
    /// <param name="worldSpawn">The world spawn, read each time it is needed.</param>
    /// <param name="playerRespawn">
    /// Where a player leaving the end goes, both through the portal and after the credits. Null for the
    /// world spawn. A server with beds would answer the bed here.
    /// </param>
    public EndPortalFeature(World end, IEnumerable<World> entrances, Func<WorldSpawn> worldSpawn,
        Func<Player, TeleportTransition>? playerRespawn = null) {
        _end = end;
        _entrances = entrances.Where(world => !ReferenceEquals(world, end)).Distinct().ToArray();
        _worldSpawn = worldSpawn;
        _playerRespawn = playerRespawn;
    }

    public override void Register() {
        ManagedMinecraftServer server = Scope.Server;
        EndPortal portal = new(_end, _worldSpawn, _playerRespawn);

        foreach (World world in _entrances.Append(_end)) {
            EventCancelers.Add(server.PortalBlocks.Add(portal, world));
        }

        // ServerGamePacketListenerImpl.handleClientCommand's won game branch. A player who is not in the
        // credits is left to whatever handles a respawn after death.
        AddEventHandler<PlayerPacketHandleEvent>(e => {
            if (e.Packet is ServerBoundClientStatusPacket {
                    Action: ServerBoundClientStatusPacket.StatusAction.Respawn
                }) {
                portal.RespawnAfterCredits(e.Player);
            }
        });
    }
}
