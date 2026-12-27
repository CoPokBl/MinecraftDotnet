using ManagedServer.Fluids;
using ManagedServer.Physics;
using ManagedServer.Worlds;
using Minecraft.Fluids;
using Minecraft.Schemas.Vec;

namespace ManagedServer.Entities.Types;

/// <summary>
/// The overridable half of <c>LivingEntity.travel</c> and the fluid jump in <c>aiStep</c>. The physics
/// itself is <see cref="EntityPhysics"/>; what a subclass changes is here, as upstream it is a set of
/// virtual methods on the entity.
/// </summary>
public partial class LivingEntity {
    /// <summary>
    /// <c>Entity.isInWater</c>. Vanilla caches it as <c>wasTouchingWater</c> at the top of the tick;
    /// nothing between there and where it is read here moves the entity, so it is worked out live.
    /// </summary>
    public bool IsInWater => World is { } world && EntityFluids.IsIn(world, this, FluidKind.Water);

    /// <summary><c>Entity.isInLava</c>.</summary>
    public bool IsInLava => World is { } world && EntityFluids.IsIn(world, this, FluidKind.Lava);

    public bool IsInLiquid => IsInWater || IsInLava;

    /// <summary><c>Entity.isUnderWater</c>: the eyes as well as the box.</summary>
    public bool IsUnderWater => World is { } world && IsInWater
                                                   && EntityFluids.IsEyeIn(world, this, FluidKind.Water, ScaledEyeHeight);

    /// <summary>
    /// <c>Entity.getEyeHeight</c> for the entity's current size. A baby's eyes are scaled with its box,
    /// as <c>EntityDimensions.scale</c> scales the eye attachment with it.
    /// </summary>
    public virtual double ScaledEyeHeight => Type.EyeHeight * (Type.Height > 0 ? BbHeight / Type.Height : 1.0);

    /// <summary><c>LivingEntity.isAffectedByFluids</c>.</summary>
    public virtual bool IsAffectedByFluids => true;

    /// <summary><c>Entity.getFluidJumpThreshold</c>.</summary>
    public virtual double FluidJumpThreshold => ScaledEyeHeight < 0.4 ? 0.0 : 0.4;

    /// <summary><c>LivingEntity.getWaterSlowDown</c>.</summary>
    public virtual float WaterSlowDown => 0.8f;

    /// <summary><c>LivingEntity.jumpInLiquid</c>: 0.04F, widened, on top of whatever the entity has.</summary>
    public virtual void JumpInLiquid(FluidKind fluid) {
        Velocity = Velocity.AddY(0.04f);
    }

    /// <summary><c>LivingEntity.goDownInWater</c>.</summary>
    public virtual void GoDownInWater() {
        Velocity = Velocity.AddY(-0.04f);
    }

    /// <summary>
    /// <c>LivingEntity.travel</c>: the fluid, then the air branch. The fall flying branch belongs to a
    /// player, which is never simulated here. Fish, squid and the other swimmers override this, as
    /// upstream they override <c>travel</c>.
    /// </summary>
    public virtual void Travel(World world, Vec3<double> input) {
        EntityPhysics.Travel(world, this, input);
    }

    /// <summary>
    /// <c>Entity.setNoGravity</c>. Only a change is written, since every write of the metadata here sends
    /// the whole of it, and a flying move control sets this every tick it moves.
    /// </summary>
    public bool NoGravity {
        get => Meta.NoGravity ?? false;
        set {
            if (NoGravity != value) {
                base.Meta = base.Meta with { NoGravity = value };
            }
        }
    }

    /// <summary>
    /// <c>LivingEntity.travelInWater</c>, which the fish override to swim with their own drag and sink when
    /// they have nothing to chase.
    /// </summary>
    public virtual void TravelInWater(World world, Vec3<double> input, double baseGravity, bool isFalling, double oldY) {
        EntityPhysics.TravelInWater(world, this, input, baseGravity, isFalling, oldY);
    }

    /// <summary>
    /// The start of <c>aiStep</c>, before the jump delay and the AI step. Where a subclass that overrides
    /// <c>aiStep</c> and calls <c>super</c> last puts its own work, and where <c>baseTick</c>'s per entity
    /// additions (a water animal's air) run, since nothing moves the entity between the two.
    /// </summary>
    public virtual void AiStepHead(World world) { }

    /// <summary>The end of <c>aiStep</c>, after the travel: a subclass that calls <c>super.aiStep()</c> first.</summary>
    public virtual void AiStepTail(World world) { }

    /// <summary>The end of <c>tick</c>, after the head turn: a subclass that calls <c>super.tick()</c> first.</summary>
    public virtual void TickTail(World world) { }
}
