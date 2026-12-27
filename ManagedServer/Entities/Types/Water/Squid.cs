using ManagedServer.Ai.Goals;
using ManagedServer.Entities.Types.Animals;
using ManagedServer.Physics;
using ManagedServer.Worlds;
using Minecraft.Data.Entities;
using Minecraft.Data.Generated;
using Minecraft.Data.Particles;
using Minecraft.Data.Sounds;
using Minecraft.Fluids;
using Minecraft.Packets.Play.ClientBound;
using Minecraft.Schemas;
using Minecraft.Schemas.Entities.Meta.Types;
using Minecraft.Schemas.Vec;

namespace ManagedServer.Entities.Types.Water;

/// <summary>
/// Vanilla's <c>Squid</c>. It has no navigation and no move control in use: its goals write a movement
/// vector, and <see cref="AiStepTail"/> sets the velocity to it on the downbeat of each tentacle stroke.
/// The tentacle cycle is the client's animation but it draws from the squid's random and resets the
/// client's with entity event 19, so it is run here as upstream runs it.
/// </summary>
public class Squid : AgeableWaterCreature {
    private float _tentacleMovement;
    private float _tentacleSpeed;
    private float _rotateSpeed;
    private float _xBodyRot, _xBodyRotO, _zBodyRot;

    public Squid(IEntityType? type = null, AgeableMobMeta? meta = null) : base(type ?? EntityType.Squid, meta) {
        _tentacleSpeed = 1.0f / (Random.NextFloat() + 1.0f) * 0.2f;
    }

    /// <summary>What the squid is swimming along, <c>movementVector</c>.</summary>
    public Vec3<double> MovementVector { get; set; } = Vec3<double>.Zero;

    public bool HasMovementVector => MovementVector.X * MovementVector.X + MovementVector.Y * MovementVector.Y
                                     + MovementVector.Z * MovementVector.Z > 1.0E-5f;

    /// <summary><c>Squid.BABY_DIMENSIONS</c>.</summary>
    protected override (float Width, float Height) BabyDimensions => (0.5f, 0.5f);

    protected virtual ISoundType SquirtSound => SoundType.SquidSquirt;

    protected virtual IParticle InkParticle => Particle.SquidInk;

    /// <summary><c>Squid.getBreedOffspring</c>: a squid of the same type, no parent data.</summary>
    public virtual AgeableMob? GetBreedOffspring(World world, AgeableMob partner) {
        return new Squid(Type);
    }

    /// <summary><c>Squid.travel</c>: the velocity the tail of the last tick set, and nothing else.</summary>
    public override void Travel(World world, Vec3<double> input) {
        EntityPhysics.Move(world, this, Velocity);
    }

    /// <summary>The squid half of <c>Squid.aiStep</c>, after <c>super.aiStep()</c>.</summary>
    public override void AiStepTail(World world) {
        base.AiStepTail(world);
        _xBodyRotO = _xBodyRot;
        _tentacleMovement += _tentacleSpeed;
        if (_tentacleMovement > Math.PI * 2) {
            _tentacleMovement -= (float)(Math.PI * 2);
            if (Random.NextInt(10) == 0) {
                _tentacleSpeed = 1.0f / (Random.NextFloat() + 1.0f) * 0.2f;
            }

            BroadcastEntityEvent(ClientBoundEntityEventPacket.EntityEventType.SquidResetRotation);
        }

        if (IsInWater) {
            if (_tentacleMovement < (float)Math.PI) {
                float tentacleScale = _tentacleMovement / (float)Math.PI;
                if (tentacleScale > 0.75) {
                    Velocity = MovementVector;
                    _rotateSpeed = 1.0f;
                }
                else {
                    _rotateSpeed *= 0.8f;
                }
            }
            else {
                Velocity *= 0.9;
                _rotateSpeed *= 0.99f;
            }

            Vec3<double> movement = Velocity;
            double horizontal = Math.Sqrt(movement.X * movement.X + movement.Z * movement.Z);
            float bodyYaw = BodyYaw.DegreesF;
            bodyYaw += (-(float)Mth.Atan2(movement.X, movement.Z) * (180.0f / (float)Math.PI) - bodyYaw) * 0.1f;
            BodyYaw = Angle.FromDegrees(bodyYaw);
            Yaw = BodyYaw;
            _zBodyRot += (float)Math.PI * _rotateSpeed * 1.5f;
            _xBodyRot += (-(float)Mth.Atan2(horizontal, movement.Y) * (180.0f / (float)Math.PI) - _xBodyRot) * 0.1f;
        }
        else {
            double yd = Velocity.Y;
            if (Effects.Get(PotionEffectType.Levitation) is { } levitation) {
                yd = 0.05 * (levitation.Amplifier + 1);
            }
            else if (Meta.NoGravity != true) {
                yd -= 0.08;
            }

            Velocity = new Vec3<double>(0.0, yd * 0.98f, 0.0);
            _xBodyRot += (-90.0f - _xBodyRot) * 0.02f;
        }
    }

    /// <summary>
    /// <c>Squid.spawnInk</c>, which upstream runs from <c>hurtServer</c> when a hit lands and the squid has
    /// an attacker: the squirt and thirty ink particles along the squid's body axis.
    /// </summary>
    public void SpawnInk() {
        MakeSound(SquirtSound);
        Vec3<double> pos = RotateVector(new Vec3<double>(0.0, -1.0, 0.0)) + Position;
        for (int i = 0; i < 30; i++) {
            Vec3<double> dir = RotateVector(new Vec3<double>(Random.NextFloat() * 0.6 - 0.3, -1.0, Random.NextFloat() * 0.6 - 0.3));
            float scale = IsBaby ? 0.1f : 0.3f;
            Vec3<double> offset = dir * (scale + Random.NextFloat() * 2.0f);
            SendToViewers(new ClientBoundParticlePacket {
                Particle = InkParticle,
                Position = new Vec3<double>(pos.X, pos.Y + 0.5, pos.Z),
                Offset = new Vec3<float>((float)offset.X, (float)offset.Y, (float)offset.Z),
                MaxSpeed = new Vec3<float>(0.1f, 0.1f, 0.1f),
                ParticleCount = 0,
                LongDistance = false,
                AlwaysVisible = false
            });
        }
    }

    /// <summary><c>Vec3.xRot</c> by the old body pitch then <c>yRot</c> by the negated body yaw.</summary>
    private Vec3<double> RotateVector(Vec3<double> v) {
        float xr = _xBodyRotO * (float)(Math.PI / 180.0);
        float cx = Mth.Cos(xr), sx = Mth.Sin(xr);
        Vec3<double> a = new(v.X, v.Y * cx + v.Z * sx, v.Z * cx - v.Y * sx);
        float yr = -BodyYaw.DegreesF * (float)(Math.PI / 180.0);
        float cy = Mth.Cos(yr), sy = Mth.Sin(yr);
        return new Vec3<double>(a.X * cy + a.Z * sy, a.Y, a.Z * cy - a.X * sy);
    }

    /// <summary>
    /// <c>Squid.SquidRandomMovementGoal</c>: after a hundred idle ticks the squid stops; otherwise one tick
    /// in twenty five, or whenever it is out of water or still, it picks a new direction.
    /// </summary>
    public class RandomMovementGoal(Squid squid) : Goal {
        public override bool CanUse() => true;

        public override void Tick() {
            if (squid.NoActionTime > 100) {
                squid.MovementVector = Vec3<double>.Zero;
            }
            else if (squid.Random.NextInt(ReducedTickDelay(50)) == 0 || !squid.IsInWater || !squid.HasMovementVector) {
                float angle = squid.Random.NextFloat() * (float)(Math.PI * 2);
                squid.MovementVector = new Vec3<double>(Mth.Cos(angle) * 0.2f, -0.1f + squid.Random.NextFloat() * 0.2f,
                    Mth.Sin(angle) * 0.2f);
            }
        }
    }

    /// <summary>
    /// <c>Squid.SquidFleeGoal</c>: in water and within ten blocks of whatever last hurt it, the squid swims
    /// directly away, at three blocks a second falling off past five. The normalise upstream discards its
    /// result, so the vector is scaled from its full length; kept, since that is what vanilla swims.
    /// </summary>
    public class FleeGoal(Squid squid) : Goal {
        private int _fleeTicks;

        public override bool CanUse() {
            return squid.IsInWater && squid.LastHurtByMob is { } entity && DistanceSqr(squid.Position, entity.Position) < 100.0;
        }

        public override void Start() {
            _fleeTicks = 0;
        }

        public override bool RequiresUpdateEveryTick => true;

        public override void Tick() {
            _fleeTicks++;
            if (squid.LastHurtByMob is not { } hurtBy || squid.World is not { } world) {
                return;
            }

            Vec3<double> fleeTo = squid.Position - hurtBy.Position;
            Vec3<int> at = (squid.Position + fleeTo).ToBlockPos();
            bool air = world.GetBlockOr(at, Block.Air).Air;
            if (EntityPhysics.FluidAt(world, at) == FluidKind.Water || air) {
                double length = Math.Sqrt(fleeTo.X * fleeTo.X + fleeTo.Y * fleeTo.Y + fleeTo.Z * fleeTo.Z);
                if (length > 0.0) {
                    double avoidSpeed = 3.0;
                    if (length > 5.0) {
                        avoidSpeed -= (length - 5.0) / 5.0;
                    }

                    if (avoidSpeed > 0.0) {
                        fleeTo *= avoidSpeed;
                    }
                }

                if (air) {
                    fleeTo = new Vec3<double>(fleeTo.X, 0.0, fleeTo.Z);
                }

                squid.MovementVector = new Vec3<double>(fleeTo.X / 20.0, fleeTo.Y / 20.0, fleeTo.Z / 20.0);
            }
        }

        private static double DistanceSqr(Vec3<double> a, Vec3<double> b) {
            double dx = a.X - b.X, dy = a.Y - b.Y, dz = a.Z - b.Z;
            return dx * dx + dy * dy + dz * dz;
        }
    }
}
