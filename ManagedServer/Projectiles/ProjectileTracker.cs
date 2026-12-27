using ManagedServer.Entities.Types.Projectiles;
using Minecraft.Packets;
using Minecraft.Packets.Play.ClientBound;
using Minecraft.Schemas;
using Minecraft.Schemas.Vec;

namespace ManagedServer.Projectiles;

/// <summary>
/// <c>ServerEntity.sendChanges</c> for one projectile. Every projectile is simulated by the client from
/// the velocity in its spawn packet, so the server stays quiet between its update ticks (every twenty
/// for an arrow or a trident, every ten for a thrown item or a fireball) and on one sends the velocity
/// if it moved and the position as a delta against the last position it sent. Sending every tick, as
/// the framework does for a mob, hands the client a correction it never needed and makes a fast
/// projectile visibly stutter.
/// </summary>
/// <remarks>
/// Entity data is not part of this: <see cref="Minecraft.Schemas.Entities.Meta.Types.EntityMeta"/> goes
/// out as it is set, where vanilla holds it to the same tick.
/// </remarks>
public sealed class ProjectileTracker(Projectile projectile) {
    private const double ToleranceLevelPosition = 7.6293945E-6f;

    private Vec3<double> _base;
    private Vec3<double> _lastSentMovement;
    private sbyte _lastSentYRot, _lastSentXRot;
    private int _tickCount;
    private int _teleportDelay;
    private bool _wasOnGround;

    /// <summary>Vanilla's <c>updateInterval</c> for the type.</summary>
    public int UpdateInterval { get; set; } = projectile.DefaultUpdateInterval;

    /// <summary>
    /// What a new <c>ServerEntity</c> starts from, which is the entity as it is when it is added: its
    /// spawn packet has already told the client all of this.
    /// </summary>
    public void Reset() {
        _base = projectile.Position;
        _lastSentMovement = projectile.Velocity;
        _lastSentYRot = (sbyte)PackDegrees(projectile.YRot);
        _lastSentXRot = (sbyte)PackDegrees(projectile.XRot);
        _wasOnGround = projectile.OnGround;
        _tickCount = 0;
        _teleportDelay = 0;
    }

    /// <summary><c>sendChanges</c>, once a tick, after every projectile has moved.</summary>
    public void SendChanges() {
        if (projectile.NeedsSync || _tickCount % UpdateInterval == 0) {
            sbyte yRot = (sbyte)PackDegrees(projectile.YRot);
            sbyte xRot = (sbyte)PackDegrees(projectile.XRot);
            bool sendRotation = Math.Abs(yRot - _lastSentYRot) >= 1 || Math.Abs(xRot - _lastSentXRot) >= 1;
            _teleportDelay++;

            Vec3<double> current = projectile.Position;
            MinecraftPacket? move;
            if (projectile is AbstractArrow) {
                move = CreateMovePacket(current, yRot, xRot, true, true);
            }
            else {
                bool positionChanged = ProjectileUtil.DistanceSqr(current, _base) >= ToleranceLevelPosition;
                move = CreateMovePacket(current, yRot, xRot, positionChanged || _tickCount % 60 == 0, sendRotation);
            }

            // Every projectile type tracks deltas, so the velocity goes out on every update tick it moved.
            Vec3<double> movement = projectile.Velocity;
            double diff = ProjectileUtil.DistanceSqr(movement, _lastSentMovement);
            double lengthSqr = movement.X * movement.X + movement.Y * movement.Y + movement.Z * movement.Z;
            if (diff > 1.0E-7 || diff > 0.0 && lengthSqr == 0.0) {
                _lastSentMovement = movement;
                ClientBoundSetEntityVelocityPacket velocity = new() {
                    EntityId = projectile.NetId,
                    Velocity = movement
                };

                if (projectile is AbstractHurtingProjectile hurting) {
                    projectile.SendToViewers(velocity, new ClientBoundProjectilePowerPacket {
                        EntityId = projectile.NetId,
                        AccelerationPower = hurting.AccelerationPower
                    });
                }
                else {
                    projectile.SendToViewers(velocity);
                }
            }

            if (move != null) {
                projectile.SendToViewers(move);
                if (move is not ClientBoundUpdateEntityRotationPacket) {
                    _base = current;
                }

                if (move is not ClientBoundUpdateEntityPositionPacket) {
                    _lastSentYRot = yRot;
                    _lastSentXRot = xRot;
                }
            }

            projectile.NeedsSync = false;
        }

        _tickCount++;
    }

    /// <summary>
    /// <c>createMovePacket</c>: a full position when the delta will not fit in a short, every four hundred
    /// sends, or when the on ground flag changed; a relative move otherwise.
    /// </summary>
    private MinecraftPacket? CreateMovePacket(Vec3<double> position, sbyte yRot, sbyte xRot, bool sendPosition, bool sendRotation) {
        if (_teleportDelay > 400 || _wasOnGround != projectile.OnGround) {
            _wasOnGround = projectile.OnGround;
            _teleportDelay = 0;
            return PositionSync(position);
        }

        if (sendPosition) {
            long xa = Encode(position.X) - Encode(_base.X);
            long ya = Encode(position.Y) - Encode(_base.Y);
            long za = Encode(position.Z) - Encode(_base.Z);
            if (xa is < -32768 or > 32767 || ya is < -32768 or > 32767 || za is < -32768 or > 32767) {
                return PositionSync(position);
            }

            // Whole steps of 1/4096 divided by a power of two are exact in a float, so the packet writes
            // back exactly the step counts worked out here.
            Vec3<float> delta = new(xa / 4096.0f, ya / 4096.0f, za / 4096.0f);
            return sendRotation
                ? new ClientBoundUpdateEntityPosAndRotPacket {
                    EntityId = projectile.NetId,
                    Delta = delta,
                    Yaw = Angle.FromByte((byte)yRot),
                    Pitch = Angle.FromByte((byte)xRot),
                    OnGround = projectile.OnGround
                }
                : new ClientBoundUpdateEntityPositionPacket {
                    EntityId = projectile.NetId,
                    Delta = delta,
                    OnGround = projectile.OnGround
                };
        }

        return sendRotation
            ? new ClientBoundUpdateEntityRotationPacket {
                EntityId = projectile.NetId,
                Yaw = Angle.FromByte((byte)yRot),
                Pitch = Angle.FromByte((byte)xRot),
                OnGround = projectile.OnGround
            }
            : null;
    }

    private MinecraftPacket PositionSync(Vec3<double> position) {
        return new ClientBoundTeleportEntityPacket {
            EntityId = projectile.NetId,
            Position = position,
            Yaw = Angle.FromDegrees(projectile.YRot),
            Pitch = Angle.FromDegrees(projectile.XRot),
            OnGround = projectile.OnGround
        };
    }

    /// <summary><c>VecDeltaCodec.encode</c>: Java's <c>Math.round</c> of the coordinate in 1/4096ths.</summary>
    public static long Encode(double value) {
        return Mth.JavaRound(value * 4096.0);
    }

    /// <summary><c>Mth.packDegrees</c>: a 256th of a turn, floored, wrapped into a byte.</summary>
    public static byte PackDegrees(float degrees) {
        return (byte)Mth.Floor(degrees * 256.0f / 360.0f);
    }
}
