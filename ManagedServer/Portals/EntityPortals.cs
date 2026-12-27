using ManagedServer.Entities.Types;
using ManagedServer.Worlds;
using Minecraft.Implementations.Tags;
using Minecraft.Packets.Play.ClientBound;
using Minecraft.Schemas;
using Minecraft.Schemas.Vec;

namespace ManagedServer.Portals;

/// <summary>An entity's portal bookkeeping, the fields vanilla keeps on <c>Entity</c>.</summary>
public sealed class EntityPortalState {
    /// <summary><c>Entity.portalProcess</c>.</summary>
    public PortalProcessor? Process { get; set; }

    /// <summary><c>Entity.portalCooldown</c>, in ticks.</summary>
    public int Cooldown { get; set; }

    /// <summary>
    /// Set while a destination is being found. Vanilla finds one inside the tick and has no such
    /// state; here the entity waits in place for chunk loads, and this keeps a second trip from being
    /// started underneath the first.
    /// </summary>
    public bool Travelling { get; set; }

    /// <summary>Where the entity was when its blocks were last checked, the start of this tick's movement.</summary>
    public Vec3<double>? LastPosition { get; set; }
}

/// <summary>
/// The portal half of vanilla's <c>Entity</c>: <c>setAsInsidePortal</c>, <c>handlePortal</c>, the
/// cooldown, and <c>teleport</c> across worlds. <see cref="PortalBlocks"/> drives it each tick.
/// </summary>
public static class EntityPortals {
    private static readonly Tag<EntityPortalState> StateTag = new("minecraftdotnet:portal_state");

    public static EntityPortalState StateOf(Entity entity) {
        if (entity.HasTag(StateTag)) {
            return entity.GetTag(StateTag);
        }

        EntityPortalState state = new();
        entity.SetTag(StateTag, state);
        return state;
    }

    /// <summary>
    /// <c>getDimensionChangingDelay</c>: ten ticks for a player, three hundred for anything else. Vanilla
    /// gives a vehicle its first passenger's when that is a player; nothing here rides anything.
    /// </summary>
    public static int DimensionChangingDelay(Entity entity) => entity is Player ? 10 : 300;

    public static bool IsOnPortalCooldown(Entity entity) => StateOf(entity).Cooldown > 0;

    public static void SetPortalCooldown(Entity entity) {
        StateOf(entity).Cooldown = DimensionChangingDelay(entity);
    }

    /// <summary>
    /// <c>canUsePortal</c>: alive and not a passenger. There is no riding here, so the passenger half is
    /// always satisfied.
    /// </summary>
    public static bool CanUsePortal(Entity entity) {
        return entity.World is not null && entity is not LivingEntity { IsAlive: false };
    }

    /// <summary>
    /// <c>setAsInsidePortal</c>. An entity on cooldown only has the cooldown topped back up, which is
    /// what keeps a player who has just arrived from being sent straight back while they stand in the
    /// exit. A second portal block touched in the same tick changes nothing, so the entry position is the
    /// first one found.
    /// </summary>
    public static void SetAsInsidePortal(Entity entity, IPortal portal, Vec3<int> pos) {
        EntityPortalState state = StateOf(entity);
        if (state.Cooldown > 0) {
            SetPortalCooldown(entity);
            return;
        }

        if (state.Process is null || !state.Process.IsSamePortal(portal)) {
            state.Process = new PortalProcessor(portal, pos);
        } else if (!state.Process.InsidePortalThisTick) {
            state.Process.UpdateEntryPosition(pos);
            state.Process.InsidePortalThisTick = true;
        }
    }

    /// <summary>
    /// <c>handlePortal</c>, from the top of <c>baseTick</c>. The cooldown is set before the destination is
    /// asked for, as vanilla sets it, so a destination that takes a while to find does not let the entity
    /// fire again in the meantime.
    /// </summary>
    public static void HandlePortal(World world, Entity entity) {
        EntityPortalState state = StateOf(entity);
        if (state.Cooldown > 0) {
            state.Cooldown--;
        }

        if (state.Process is null) {
            return;
        }

        if (!state.Process.ProcessPortalTeleportation(world, entity, CanUsePortal(entity))) {
            if (state.Process.HasExpired) {
                state.Process = null;
            }

            return;
        }

        SetPortalCooldown(entity);
        if (state.Travelling) {
            return;
        }

        state.Travelling = true;
        Task<TeleportTransition?> pending = state.Process.GetPortalDestination(world, entity);
        if (pending.IsCompleted) {
            Arrive(world, entity, state, pending);
            return;
        }

        pending.ContinueWith(done => world.Server.Scheduler.ScheduleTask(0, () => Arrive(world, entity, state, done)));
    }

    private static void Arrive(World from, Entity entity, EntityPortalState state, Task<TeleportTransition?> found) {
        state.Travelling = false;
        if (found.IsFaulted) {
            from.Server.HandleError(found.Exception);
            return;
        }

        // The entity may have left the world, by dying or disconnecting, while its exit was found.
        if (found.Result is not { } transition || !ReferenceEquals(entity.World, from) || !CanUsePortal(entity)) {
            return;
        }

        Teleport(entity, transition);
    }

    /// <summary>
    /// <c>Entity.teleport</c> and <c>ServerPlayer.teleport</c>: the relative components resolved against
    /// the entity's own, then the move, then <see cref="TeleportTransition.PostTeleport"/>.
    /// <p/>
    /// An entity crossing worlds is the same object afterwards. Vanilla makes a new one of the same type
    /// and copies the old one's saved data into it; here <see cref="Entity.SetWorld"/> takes the one
    /// object out of one manager and into the other, which keeps everything the copy keeps and also
    /// whatever a feature has hung on it.
    /// </summary>
    public static void Teleport(Entity entity, TeleportTransition transition) {
        TeleportFlags relatives = transition.Relatives;
        Vec3<double> position = new(
            Relative(relatives, TeleportFlags.RelativeX, entity.Position.X, transition.Position.X),
            Relative(relatives, TeleportFlags.RelativeY, entity.Position.Y, transition.Position.Y),
            Relative(relatives, TeleportFlags.RelativeZ, entity.Position.Z, transition.Position.Z));
        float yaw = (relatives & TeleportFlags.RelativeYaw) != 0
            ? entity.Yaw.DegreesF + transition.YRot
            : transition.YRot;
        float pitch = (relatives & TeleportFlags.RelativePitch) != 0
            ? entity.Pitch.DegreesF + transition.XRot
            : transition.XRot;
        Vec3<double> velocity = new(
            Relative(relatives, TeleportFlags.RelativeVelocityX, entity.Velocity.X, transition.DeltaMovement.X),
            Relative(relatives, TeleportFlags.RelativeVelocityY, entity.Velocity.Y, transition.DeltaMovement.Y),
            Relative(relatives, TeleportFlags.RelativeVelocityZ, entity.Velocity.Z, transition.DeltaMovement.Z));

        if (entity is Player player) {
            TeleportPlayer(player, transition, position, yaw, pitch);
        } else {
            TeleportEntity(entity, transition.NewWorld, position, yaw, pitch, velocity);
        }

        transition.PostTeleport?.Invoke(entity);
    }

    /// <summary>
    /// Runs <paramref name="work"/> on the tick: inline when still on it, otherwise on the next one. Each
    /// step that has to wait for a tick is a tick later than vanilla, which does the whole trip inside one.
    /// </summary>
    internal static Task<T> OnTick<T>(World world, bool onTick, Func<T> work) {
        if (onTick) {
            return Task.FromResult(work());
        }

        TaskCompletionSource<T> done = new(TaskCreationOptions.RunContinuationsAsynchronously);
        world.Server.Scheduler.ScheduleTask(0, () => {
            try {
                done.SetResult(work());
            } catch (Exception e) {
                done.SetException(e);
            }
        });
        return done.Task;
    }

    private static double Relative(TeleportFlags relatives, TeleportFlags flag, double current, double value) {
        return (relatives & flag) != 0 ? current + value : value;
    }

    private static void TeleportEntity(Entity entity, World newWorld, Vec3<double> position, float yaw, float pitch,
        Vec3<double> velocity) {
        if (ReferenceEquals(entity.World, newWorld)) {
            entity.Teleport(position, Angle.FromDegrees(yaw), Angle.FromDegrees(pitch));
            entity.Velocity = velocity;
            return;
        }

        entity.Position = position;
        entity.Yaw = Angle.FromDegrees(yaw);
        entity.Pitch = Angle.FromDegrees(pitch);
        entity.Velocity = velocity;
        entity.SetWorld(newWorld);
        StateOf(entity).LastPosition = position;
    }

    /// <summary>
    /// <c>ServerPlayer.teleport</c>. Within a world it is an ordinary teleport; across worlds it is
    /// <see cref="MovePlayer"/> keeping all data, as a dimension change does.
    /// <p/>
    /// The rotation goes out absolute, worked out against the rotation this server last heard, where
    /// vanilla sends the relative flags and lets the client add them. The two agree unless the player
    /// turned in the moment between their last packet and this one. The velocity is not sent at all: the
    /// respawn packet gives the client a new player, which starts still, and that is also what vanilla's
    /// relative zero leaves it with.
    /// </summary>
    private static void TeleportPlayer(Player player, TeleportTransition transition, Vec3<double> position, float yaw,
        float pitch) {
        if (transition.MissingRespawnBlock) {
            player.SendPacket(new ClientBoundGameEventPacket { Event = GameEvent.NoRespawnBlock, Value = 0f });
        }

        MovePlayer(player, transition.NewWorld, position, yaw, pitch, ClientBoundRespawnPacket.DataKeptTypes.All,
            alwaysRespawn: false);
    }

    /// <summary>
    /// A player into a world by way of a respawn packet: the packet first, then the player into the new
    /// world, then everything the client threw away with its old player sent again. Within the same world
    /// it is a plain teleport, unless <paramref name="alwaysRespawn"/> asks for the packet anyway, which
    /// is what a respawn does, and then the world's chunks are streamed to the player afresh.
    /// </summary>
    internal static void MovePlayer(Player player, World newWorld, Vec3<double> position, float yaw, float pitch,
        ClientBoundRespawnPacket.DataKeptTypes kept, bool alwaysRespawn) {
        Angle yawAngle = Angle.FromDegrees(yaw);
        Angle pitchAngle = Angle.FromDegrees(pitch);
        bool sameWorld = ReferenceEquals(player.World, newWorld);

        if (sameWorld && !alwaysRespawn) {
            player.Teleport(position, yawAngle, pitchAngle);
            return;
        }

        // Out of the old world before the respawn packet, so nothing it was still streaming can arrive
        // after the client has been told it is somewhere else.
        if (!sameWorld) {
            player.World?.RemovePlayer(player);
        }

        player.SendPacket(RespawnPacket(player, newWorld, kept));

        // The position first, so the new world streams the chunks around where the player will be.
        player.Position = position;
        player.Yaw = yawAngle;
        player.Pitch = pitchAngle;
        if (sameWorld) {
            newWorld.ResetPlayer(player);
        } else {
            player.SetWorld(newWorld, sendRespawnPacket: false);
        }

        player.Teleport(position, yawAngle, pitchAngle);
        StateOf(player).LastPosition = position;

        // ServerPlayer.teleport ends by forcing health, food and experience to be sent again.
        player.Inventory.SendUpdateTo(player);
        player.Food = player.Food;
        player.Level = player.Level;
    }

    /// <summary>
    /// <c>ClientboundRespawnPacket</c> as <c>createCommonSpawnInfo</c> fills it, with the player's portal
    /// cooldown carried so its client does not start another
    /// portal overlay while it stands in the exit.
    /// </summary>
    private static ClientBoundRespawnPacket RespawnPacket(Player player, World world,
        ClientBoundRespawnPacket.DataKeptTypes kept) {
        return new ClientBoundRespawnPacket {
            DimensionName = world.DimensionId,
            DimensionType = world.Server.Registry.DimensionTypes.GetProtocolId(world.Dimension),
            HashedSeed = 0,
            GameMode = player.GameMode,
            DataKept = kept,
            IsDebug = false,
            IsFlat = false,
            Location = null,
            PortalCooldown = StateOf(player).Cooldown,
            PreviousGameMode = GameMode.Undefined,
            SeaLevel = 64
        };
    }
}
