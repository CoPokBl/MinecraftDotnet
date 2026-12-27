using ManagedServer.Entities.Types;
using ManagedServer.Worlds;
using Minecraft.Schemas;
using Minecraft.Schemas.Vec;

namespace ManagedServer.Portals;

/// <summary>
/// <c>TeleportTransition</c>: where a portal sends an entity and what happens once it is there.
/// <p/>
/// <see cref="Relatives"/> is vanilla's <c>Set&lt;Relative&gt;</c>, and a relative component is
/// <b>added</b> to the entity's own value rather than replacing it. A nether portal passes a yaw of 0 or
/// 90 relative, so the entity keeps facing the way it walked in, turned a quarter when the two portals
/// stand across each other; and it passes a zero velocity relative, which keeps the entity's momentum.
/// </summary>
public sealed record TeleportTransition(
    World NewWorld,
    Vec3<double> Position,
    Vec3<double> DeltaMovement,
    float YRot,
    float XRot,
    TeleportFlags Relatives,
    Action<Entity>? PostTeleport = null,
    bool MissingRespawnBlock = false) {

    /// <summary><c>Relative.union(Relative.DELTA, Relative.ROTATION)</c>.</summary>
    public const TeleportFlags DeltaAndRotation = TeleportFlags.RelativeVelocity | TeleportFlags.RelativeRotation;

    /// <summary>
    /// <c>TeleportTransition.PLAY_PORTAL_SOUND</c>: level event 1032, sent to the travelling player alone
    /// and played by its client wherever it is, which is the whoosh on arrival.
    /// </summary>
    public static void PlayPortalSound(Entity entity) {
        if (entity is Player player) {
            player.SendPacket(new Minecraft.Packets.Play.ClientBound.ClientBoundWorldEventPacket {
                Event = LevelEvents.SoundPortalTravel,
                Location = Vec3<int>.Zero,
                Data = 0,
                DisableRelativeVolume = false
            });
        }
    }
}

/// <summary>The <c>LevelEvent</c> ids the portals send. The client plays each from its own table.</summary>
public static class LevelEvents {
    /// <summary><c>LevelEvent.SOUND_PORTAL_TRAVEL</c>.</summary>
    public const int SoundPortalTravel = 1032;

    /// <summary><c>LevelEvent.SOUND_END_PORTAL_SPAWN</c>, sent to every player on the server.</summary>
    public const int SoundEndPortalSpawn = 1038;

    /// <summary><c>LevelEvent.END_PORTAL_FRAME_FILL</c>: the smoke and the sound of an eye going in.</summary>
    public const int EndPortalFrameFill = 1503;
}
