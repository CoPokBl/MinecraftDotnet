using ManagedServer.Ai.Control;
using ManagedServer.Ai.Navigation;
using ManagedServer.Fluids;
using ManagedServer.Physics;
using ManagedServer.Worlds;
using Minecraft.Data.Entities;
using Minecraft.Data.Sounds;
using Minecraft.Fluids;
using Minecraft.Physics;
using Minecraft.Schemas;
using Minecraft.Schemas.Entities.Meta.Types;
using Minecraft.Schemas.Vec;
using Attribute = Minecraft.Data.Generated.Attribute;

namespace ManagedServer.Entities.Types.Water;

/// <summary>
/// Vanilla's <c>AbstractFish</c>: water bound navigation, its own move control, a slow drag in water and
/// a sink when it has no target, and a flop on land.
/// </summary>
public abstract class AbstractFish : WaterAnimal {
    protected AbstractFish(IEntityType type, FishMeta? meta = null) : base(type, meta ?? new FishMeta(FromBucket: false)) { }

    /// <summary><c>fromBucket</c>: whether a player released it, which keeps it from despawning.</summary>
    public bool FromBucket {
        get => ((FishMeta)Meta).FromBucket ?? false;
        set => Meta = (FishMeta)Meta with { FromBucket = value };
    }

    /// <summary><c>canRandomSwim</c>: a schooling fish following a leader does not wander.</summary>
    public virtual bool CanRandomSwim => true;

    /// <summary><c>getFlopSound</c>.</summary>
    protected abstract ISoundType FlopSound { get; }

    protected override PathNavigation CreateNavigation(World world) {
        return new WaterBoundPathNavigation(this, world);
    }

    protected override MoveControl CreateMoveControl() {
        return new FishMoveControl(this);
    }

    /// <summary><c>AbstractFish.travelInWater</c>.</summary>
    public override void TravelInWater(World world, Vec3<double> input, double baseGravity, bool isFalling, double oldY) {
        EntityPhysics.MoveRelative(this, 0.01f, input);
        EntityPhysics.Move(world, this, Velocity);
        Velocity *= 0.9;
        if (Target == null) {
            Velocity = Velocity.AddY(-0.005);
        }
    }

    /// <summary>
    /// The flop at the head of <c>AbstractFish.aiStep</c>: on the ground out of water it jumps 0.4 with a
    /// random sideways nudge, x drawn before z.
    /// </summary>
    public override void AiStepHead(World world) {
        base.AiStepHead(world);
        if (!IsInWater && OnGround && VerticalCollision) {
            float dx = (Random.NextFloat() * 2.0f - 1.0f) * 0.05f;
            float dz = (Random.NextFloat() * 2.0f - 1.0f) * 0.05f;
            Velocity += new Vec3<double>(dx, 0.4f, dz);
            OnGround = false;
            MakeSound(FlopSound);
        }
    }

    /// <summary>
    /// <c>AbstractFish.FishMoveControl</c>: a fish with its eyes under water rises 0.005 a tick, eases its
    /// speed an eighth of the way to the wanted one, and pushes itself up or down by the slope to the
    /// target rather than pitching.
    /// </summary>
    public class FishMoveControl(Mob mob) : MoveControl(mob) {
        public override void Tick() {
            if (Mob.World is { } world && EntityFluids.IsEyeIn(world, Mob, FluidKind.Water, Mob.ScaledEyeHeight)) {
                Mob.Velocity = Mob.Velocity.AddY(0.005);
            }

            if (CurrentOperation != Operation.MoveTo || Mob.Navigation.IsDone) {
                Mob.Speed = 0.0f;
                return;
            }

            float targetSpeed = (float)(SpeedModifier * Mob.GetAttributeValue(Attribute.MovementSpeed));
            Mob.Speed = Mth.Lerp(0.125f, Mob.Speed, targetSpeed);
            double xd = WantedX - Mob.Position.X;
            double yd = WantedY - Mob.Position.Y;
            double zd = WantedZ - Mob.Position.Z;
            if (yd != 0.0) {
                double dd = Math.Sqrt(xd * xd + yd * yd + zd * zd);
                Mob.Velocity = Mob.Velocity.AddY(Mob.Speed * (yd / dd) * 0.1);
            }

            if (xd != 0.0 || zd != 0.0) {
                float yRotD = (float)(Mth.Atan2(zd, xd) * RadToDeg) - 90.0f;
                Mob.Yaw = Angle.FromDegrees(RotLerp(Mob.Yaw.DegreesF, yRotD, 90.0f));
                Mob.BodyYaw = Mob.Yaw;
            }
        }
    }
}
