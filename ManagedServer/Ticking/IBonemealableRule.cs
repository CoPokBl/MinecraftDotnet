using ManagedServer.Worlds;
using Minecraft.Data.Blocks;
using Minecraft.Schemas;
using Minecraft.Schemas.Vec;

namespace ManagedServer.Ticking;

/// <summary><c>BonemealableBlock.Type</c>: where the growth particles go.</summary>
public enum BonemealType {
    /// <summary>In the block itself.</summary>
    Grower,

    /// <summary>Spread over the area above it, as grass does.</summary>
    NeighborSpreader
}

/// <summary>
/// <c>BonemealableBlock</c>: what one vanilla block class does when bone meal is used on it. Its own
/// registry rather than part of <see cref="IBlockTickRule"/>, as it is its own interface upstream, so a
/// consumer can keep a crop growing and take bone meal off it.
/// </summary>
public interface IBonemealableRule : IBlockClassRule {
    /// <summary><c>isValidBonemealTarget</c>: whether bone meal is used up on it at all.</summary>
    public bool IsValidBonemealTarget(IBlock state, World world, Vec3<int> pos);

    /// <summary>
    /// <c>isBonemealSuccess</c>: whether this use does anything. Handed the level's own random, which is
    /// what <c>BoneMealItem.growCrop</c> passes, so a rule reading another random is transcribing that.
    /// </summary>
    public bool IsBonemealSuccess(IBlock state, World world, Vec3<int> pos, RandomSource random) => true;

    /// <summary><c>performBonemeal</c>.</summary>
    public void PerformBonemeal(IBlock state, World world, Vec3<int> pos, RandomSource random);

    /// <summary><c>getType</c>.</summary>
    public BonemealType Type => BonemealType.Grower;
}
