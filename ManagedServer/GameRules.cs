namespace ManagedServer;

/// <summary>
/// The vanilla game rules something here reads, server wide as <c>ServerLevel.getGameRules</c> is. The
/// defaults are vanilla's. A rule only means anything to the feature that reads it: with nothing
/// registered that explodes, none of these is consulted.
/// </summary>
public sealed class GameRules {
    /// <summary>
    /// <c>mob_griefing</c>. Read by explosions so far: a mob's explosion keeps every block, an item
    /// entity is left alone by a mob's damage, and blocklike entities are spared.
    /// </summary>
    public bool MobGriefing { get; set; } = true;

    /// <summary>
    /// <c>tnt_explodes</c>: whether TNT can be primed, and whether a primed one explodes when its fuse
    /// runs out.
    /// </summary>
    public bool TntExplodes { get; set; } = true;

    /// <summary>
    /// <c>block_explosion_drop_decay</c>: whether an explosion a block caused (an end crystal, a bed in
    /// the nether) drops each item of a block with probability one over its radius.
    /// </summary>
    public bool BlockExplosionDropDecay { get; set; } = true;

    /// <summary><c>mob_explosion_drop_decay</c>, the same for a creeper's or a ghast's.</summary>
    public bool MobExplosionDropDecay { get; set; } = true;

    /// <summary><c>tnt_explosion_drop_decay</c>, the same for TNT's. Vanilla's default is false.</summary>
    public bool TntExplosionDropDecay { get; set; }

    /// <summary>
    /// <c>block_drops</c>: whether <c>Block.popResource</c> spawns anything. Only the explosion's own
    /// drops read it here.
    /// </summary>
    public bool BlockDrops { get; set; } = true;
}
