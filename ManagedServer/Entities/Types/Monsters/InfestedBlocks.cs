using Minecraft.Data.Blocks;
using Minecraft.Data.Generated;
using Minecraft.Schemas;

namespace ManagedServer.Entities.Types.Monsters;

/// <summary>
/// <c>InfestedBlock.BLOCK_BY_HOST_BLOCK</c>, the seven host and infested pairs <c>Blocks</c> builds. The
/// host is a constructor argument and so in no dump; <c>InfestedBlocksTest</c> holds this against every
/// block whose class chain names <c>InfestedBlock</c>, so a new one upstream fails there.
/// </summary>
public static class InfestedBlocks {
    private static readonly (IBlock Host, IBlock Infested)[] Pairs = [
        (Block.Stone, Block.InfestedStone),
        (Block.Cobblestone, Block.InfestedCobblestone),
        (Block.StoneBricks, Block.InfestedStoneBricks),
        (Block.MossyStoneBricks, Block.InfestedMossyStoneBricks),
        (Block.CrackedStoneBricks, Block.InfestedCrackedStoneBricks),
        (Block.ChiseledStoneBricks, Block.InfestedChiseledStoneBricks),
        (Block.Deepslate, Block.InfestedDeepslate)
    ];

    private static readonly Dictionary<Identifier, IBlock> InfestedByHost =
        Pairs.ToDictionary(pair => pair.Host.Identifier, pair => pair.Infested);

    private static readonly Dictionary<Identifier, IBlock> HostByInfested =
        Pairs.ToDictionary(pair => pair.Infested.Identifier, pair => pair.Host);

    public static IEnumerable<Identifier> Infested => HostByInfested.Keys;

    /// <summary><c>isCompatibleHostBlock</c>: a block a silverfish can hide in.</summary>
    public static bool IsCompatibleHostBlock(IBlock state) => InfestedByHost.ContainsKey(state.Identifier);

    public static bool IsInfested(IBlock state) => HostByInfested.ContainsKey(state.Identifier);

    /// <summary><c>infestedStateByHost</c>, carrying the state's properties across: deepslate keeps its axis.</summary>
    public static IBlock InfestedStateByHost(IBlock host) => CopyProperties(host, InfestedByHost[host.Identifier]);

    /// <summary><c>hostStateByInfested</c>.</summary>
    public static IBlock HostStateByInfested(IBlock infested) => CopyProperties(infested, HostByInfested[infested.Identifier]);

    private static IBlock CopyProperties(IBlock from, IBlock to) {
        return from.ToStateNbt().ChildCount == 0 ? to : to.WithState(from.ToStateNbt());
    }
}
