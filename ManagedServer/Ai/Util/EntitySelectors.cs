using ManagedServer.Entities.Types;
using Minecraft.Schemas;

namespace ManagedServer.Ai.Util;

/// <summary>Vanilla's <c>EntitySelector</c> predicates.</summary>
public static class EntitySelectors {
    /// <summary><c>NO_CREATIVE_OR_SPECTATOR</c>.</summary>
    public static readonly Func<Entity, bool> NoCreativeOrSpectator =
        e => e is not Player { GameMode: GameMode.Creative or GameMode.Spectator };

    /// <summary><c>NO_SPECTATORS</c>.</summary>
    public static readonly Func<Entity, bool> NoSpectators = e => e is not Player { GameMode: GameMode.Spectator };

    /// <summary><c>ENTITY_STILL_ALIVE</c>.</summary>
    public static readonly Func<Entity, bool> StillAlive = e => e is not LivingEntity living || living.IsAlive;
}
