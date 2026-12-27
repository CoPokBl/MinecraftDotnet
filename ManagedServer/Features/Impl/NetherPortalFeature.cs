using ManagedServer.Events;
using ManagedServer.Portals;
using ManagedServer.Worlds;
using Minecraft.Placement.Rules;
using Minecraft.Schemas.Vec;

namespace ManagedServer.Features.Impl;

/// <summary>
/// Nether portals between the worlds each <see cref="NetherPortalLink"/> pairs: fire in an empty obsidian
/// frame opens one, breaking the frame closes it, and standing in it carries an entity to the same place
/// in the other world, scaled by the two dimension types' coordinate scales, into the nearest portal there
/// or into one built for it.
/// <p/>
/// Register it on the server, not on a world: it listens to block writes in every world it links. It
/// brings three placement rules, scoped to those worlds, and takes them away again with it: the fire and
/// soul fire rules with <c>onPlace</c>'s portal clause switched on, and the portal block's own collapse.
/// Lighting the fire is a separate matter, <see cref="FlintAndSteelFeature"/> and
/// <see cref="FireChargeFeature"/>.
/// <p/>
/// Not ported: the <c>allow_entering_nether_using_portals</c> game rule, the portal chunk ticket, which
/// keeps the arrival area loaded for a while (chunks here live as long as the world keeps them), and
/// zombified piglins spawning from portal blocks, which is a random tick.
/// </summary>
public class NetherPortalFeature : ScopedFeature {
    private readonly NetherPortalLink[] _links;

    public NetherPortalFeature(params NetherPortalLink[] links) {
        HashSet<World> seen = [];
        foreach (NetherPortalLink link in links) {
            if (ReferenceEquals(link.Overworld, link.Nether) || !seen.Add(link.Overworld) || !seen.Add(link.Nether)) {
                throw new ArgumentException("Each world can be in one nether portal link, on one side of it.");
            }
        }

        _links = links;
    }

    /// <summary>The <c>players_nether_portal_default_delay</c> game rule, in ticks.</summary>
    public int PlayerDelay { get; init; } = 80;

    /// <summary>The <c>players_nether_portal_creative_delay</c> game rule, in ticks.</summary>
    public int CreativePlayerDelay { get; init; }

    public override void Register() {
        ManagedMinecraftServer server = Scope.Server;
        Dictionary<World, NetherPortalPoi> pois = [];

        foreach (World world in _links.SelectMany(link => new[] { link.Overworld, link.Nether })) {
            NetherPortalPoi poi = new(world);
            pois[world] = poi;

            EventCancelers.Add(server.BlockPlacementRules.Add(new FirePlacementRule { OpensPortals = true }, world));
            EventCancelers.Add(server.BlockPlacementRules.Add(new SoulFirePlacementRule { OpensPortals = true }, world));
            EventCancelers.Add(server.BlockPlacementRules.Add(new NetherPortalPlacementRule(), world));

            Action<Vec2<int>> scan = chunk => poi.ScanChunk(world, chunk);
            world.ChunkLoaded += scan;
            EventCancelers.Add(() => world.ChunkLoaded -= scan);

            foreach (Vec2<int> chunk in world.LoadedChunks().ToArray()) {
                poi.ScanChunk(world, chunk);
            }
        }

        AddEventHandler<WorldChangeEvent>(e => {
            if (!e.Cancelled && pois.TryGetValue(e.World, out NetherPortalPoi? poi)) {
                poi.BlockChanged(e.Position, e.OldState, e.NewState);
            }
        });

        NetherPortal portal = new(_links, world => pois.GetValueOrDefault(world)) {
            PlayerDelay = PlayerDelay,
            CreativePlayerDelay = CreativePlayerDelay
        };

        foreach (World world in pois.Keys) {
            EventCancelers.Add(server.PortalBlocks.Add(portal, world));
        }
    }
}
