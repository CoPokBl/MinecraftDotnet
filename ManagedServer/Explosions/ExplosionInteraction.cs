namespace ManagedServer.Explosions;

/// <summary>
/// What the caller of an explosion says caused it, vanilla's <c>Level.ExplosionInteraction</c>. It is
/// turned into a <see cref="BlockInteraction"/> against the game rules by
/// <see cref="WorldExplosions"/>, which is the only place the rules are read.
/// </summary>
public enum ExplosionInteraction {
    None,
    Block,
    Mob,
    Tnt,
    Trigger
}

/// <summary>What an explosion does to the blocks it reaches, vanilla's <c>Explosion.BlockInteraction</c>.</summary>
public enum BlockInteraction {
    Keep,
    Destroy,

    /// <summary>Destroys and hands the loot tables an explosion radius, so drops decay.</summary>
    DestroyWithDecay,

    /// <summary>A wind charge: blocks are not destroyed, and an <c>onExplosionHit</c> override may react.</summary>
    TriggerBlock
}

public static class BlockInteractionExtensions {
    /// <summary><c>BlockInteraction.shouldAffectBlocklikeEntities</c>.</summary>
    public static bool ShouldAffectBlocklikeEntities(this BlockInteraction interaction) {
        return interaction is BlockInteraction.Destroy or BlockInteraction.DestroyWithDecay;
    }
}
