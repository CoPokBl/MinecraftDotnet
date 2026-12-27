using System.Collections.Concurrent;
using ManagedServer.Entities.Types;
using ManagedServer.Fluids;
using ManagedServer.Worlds;
using Minecraft.Data.Blocks;
using Minecraft.Data.Generated;
using Minecraft.Fluids;
using Minecraft.Physics;
using Minecraft.Registry;
using Minecraft.Schemas;
using Minecraft.Schemas.Vec;
using Attribute = Minecraft.Data.Generated.Attribute;

namespace ManagedServer.Physics;

/// <summary>
/// <c>LivingEntity.travel</c>'s fluid branches, <c>travelFlying</c>, and the fluid half of the jump in
/// <c>aiStep</c>.
/// <p/>
/// <b>Divergence:</b> the current push of flowing water (<c>EntityFluidInteraction.applyCurrentTo</c>)
/// is not modelled, so an entity in a river is not carried downstream. Still water, which is where
/// almost every mob spends its time in one, is unaffected.
/// </summary>
public static partial class EntityPhysics {
    /// <summary><c>LivingEntity.travel</c>, less the fall flying branch only a player reaches.</summary>
    public static void Travel(World world, LivingEntity entity, Vec3<double> input) {
        if (ShouldTravelInFluid(world, entity)) {
            TravelInFluid(world, entity, input);
        }
        else {
            TravelInAir(world, entity, input);
        }
    }

    /// <summary>
    /// <c>shouldTravelInFluid</c>: in a liquid, affected by it, and not something that stands on the fluid
    /// at its block position.
    /// </summary>
    private static bool ShouldTravelInFluid(World world, LivingEntity entity) {
        if (!entity.IsInLiquid || !entity.IsAffectedByFluids) {
            return false;
        }

        return entity is not Mob mob || !mob.CanStandOnFluid(FluidAt(world, entity.Position.ToBlockPos()));
    }

    /// <summary><c>LivingEntity.travelInFluid</c>. The ridden float at its tail has nothing to ride it.</summary>
    public static void TravelInFluid(World world, LivingEntity entity, Vec3<double> input) {
        bool isFalling = entity.Velocity.Y <= 0.0;
        double oldY = entity.Position.Y;
        double baseGravity = Gravity(entity);

        if (entity.IsInWater) {
            entity.TravelInWater(world, input, baseGravity, isFalling, oldY);
        }
        else {
            TravelInLava(world, entity, input, baseGravity, isFalling, oldY);
        }
    }

    /// <summary>
    /// <c>LivingEntity.travelInWater</c>. Dolphin's grace is read off the effects, which is the only status
    /// effect this method knows.
    /// </summary>
    public static void TravelInWater(World world, LivingEntity entity, Vec3<double> input, double baseGravity,
        bool isFalling, double oldY) {
        float slowDown = entity.Sprinting ? 0.9f : entity.WaterSlowDown;
        float speed = 0.02f;
        float waterWalker = (float)entity.GetAttributeValue(Attribute.WaterMovementEfficiency);
        if (!entity.OnGround) {
            waterWalker *= 0.5f;
        }

        if (waterWalker > 0.0f) {
            slowDown += (0.54600006f - slowDown) * waterWalker;
            speed += (entity.Speed - speed) * waterWalker;
        }

        if (entity.Effects.Has(PotionEffectType.DolphinsGrace)) {
            slowDown = 0.96f;
        }

        MoveRelative(entity, speed, input);
        Move(world, entity, entity.Velocity);

        Vec3<double> movement = entity.Velocity;
        if (entity.HorizontalCollision && OnClimbable(world, entity)) {
            movement = new Vec3<double>(movement.X, 0.2, movement.Z);
        }

        movement = new Vec3<double>(movement.X * slowDown, movement.Y * 0.8f, movement.Z * slowDown);
        entity.Velocity = FluidFallingAdjustedMovement(entity, baseGravity, isFalling, movement);
        JumpOutOfFluid(world, entity, oldY);
    }

    /// <summary><c>LivingEntity.travelInLava</c>.</summary>
    private static void TravelInLava(World world, LivingEntity entity, Vec3<double> input, double baseGravity,
        bool isFalling, double oldY) {
        MoveRelative(entity, 0.02f, input);
        Move(world, entity, entity.Velocity);

        if (IsInShallowFluid(world, entity, FluidKind.Lava)) {
            Vec3<double> v = entity.Velocity;
            entity.Velocity = FluidFallingAdjustedMovement(entity, baseGravity, isFalling,
                new Vec3<double>(v.X * 0.5, v.Y * 0.8f, v.Z * 0.5));
        }
        else {
            entity.Velocity *= 0.5;
        }

        if (baseGravity != 0.0) {
            entity.Velocity = entity.Velocity.AddY(-baseGravity / 4.0);
        }

        JumpOutOfFluid(world, entity, oldY);
    }

    /// <summary>
    /// <c>LivingEntity.travelFlying(input, waterSpeed, lavaSpeed, airSpeed)</c>: what a flyer that ignores
    /// gravity and friction does, a plain drag per medium.
    /// </summary>
    public static void TravelFlying(World world, LivingEntity entity, Vec3<double> input, float waterSpeed,
        float lavaSpeed, float airSpeed) {
        if (entity.IsInWater) {
            MoveRelative(entity, waterSpeed, input);
            Move(world, entity, entity.Velocity);
            entity.Velocity *= 0.8f;
        }
        else if (entity.IsInLava) {
            MoveRelative(entity, lavaSpeed, input);
            Move(world, entity, entity.Velocity);
            entity.Velocity *= 0.5;
        }
        else {
            MoveRelative(entity, airSpeed, input);
            Move(world, entity, entity.Velocity);
            entity.Velocity *= 0.91f;
        }
    }

    /// <summary><c>LivingEntity.getFluidFallingAdjustedMovement</c>.</summary>
    public static Vec3<double> FluidFallingAdjustedMovement(LivingEntity entity, double baseGravity, bool isFalling,
        Vec3<double> movement) {
        if (baseGravity == 0.0 || entity.Sprinting) {
            return movement;
        }

        double yd = isFalling && Math.Abs(movement.Y - 0.005) >= 0.003 && Math.Abs(movement.Y - baseGravity / 16.0) < 0.003
            ? -0.003
            : movement.Y - baseGravity / 16.0;
        return new Vec3<double>(movement.X, yd, movement.Z);
    }

    /// <summary>
    /// <c>LivingEntity.jumpOutOfFluid</c>: a swimmer pressed against a wall that would be free 0.6 above
    /// where it started the tick climbs out at 0.3.
    /// </summary>
    private static void JumpOutOfFluid(World world, LivingEntity entity, double oldY) {
        Vec3<double> movement = entity.Velocity;
        if (entity.HorizontalCollision && IsFree(world, entity, movement.X, movement.Y + 0.6f - entity.Position.Y + oldY, movement.Z)) {
            entity.Velocity = new Vec3<double>(movement.X, 0.3f, movement.Z);
        }
    }

    /// <summary><c>Entity.isFree</c>: no block collision and no liquid in the box moved by the offset.</summary>
    public static bool IsFree(World world, Entity entity, double dx, double dy, double dz) {
        Box box = BoundingBoxOf(entity).Translate(new Vec3<double>(dx, dy, dz));
        return !HasBlockCollision(world, box) && !ContainsAnyLiquid(world, box);
    }

    /// <summary><c>BlockGetter.containsAnyLiquid</c>: any non empty fluid state in a block the box touches.</summary>
    public static bool ContainsAnyLiquid(World world, Box box) {
        int minX = Mth.Floor(box.MinX), maxX = Mth.Ceil(box.MaxX);
        int minY = Mth.Floor(box.MinY), maxY = Mth.Ceil(box.MaxY);
        int minZ = Mth.Floor(box.MinZ), maxZ = Mth.Ceil(box.MaxZ);
        for (int x = minX; x < maxX; x++) {
            for (int y = minY; y < maxY; y++) {
                for (int z = minZ; z < maxZ; z++) {
                    if (FluidAt(world, new Vec3<int>(x, y, z)) != FluidKind.Empty) {
                        return true;
                    }
                }
            }
        }

        return false;
    }

    /// <summary><c>LivingEntity.isInShallowFluid</c>.</summary>
    private static bool IsInShallowFluid(World world, LivingEntity entity, FluidKind kind) {
        return EntityFluids.FluidHeight(world, entity, kind) <= entity.FluidJumpThreshold;
    }

    /// <summary>
    /// The jump branch of <c>LivingEntity.aiStep</c>, entered with <c>jumping &amp;&amp; isAffectedByFluids</c>.
    /// A swimmer deeper than its threshold rises at 0.04 a tick rather than jumping, which is what a
    /// <c>FloatGoal</c> keeps it doing.
    /// </summary>
    private static void Jump(World world, LivingEntity entity) {
        bool inLava = entity.IsInLava;
        bool inWater = entity.IsInWater;
        double fluidHeight = EntityFluids.FluidHeight(world, entity, inLava ? FluidKind.Lava : FluidKind.Water);
        bool inWaterAndHasFluidHeight = inWater && fluidHeight > 0.0;
        double threshold = entity.FluidJumpThreshold;

        if (inWaterAndHasFluidHeight && (!entity.OnGround || fluidHeight > threshold)) {
            entity.JumpInLiquid(FluidKind.Water);
        }
        else if (inLava && (!entity.OnGround || !IsInShallowFluid(world, entity, FluidKind.Lava))) {
            entity.JumpInLiquid(FluidKind.Lava);
        }
        else if ((entity.OnGround || (inWaterAndHasFluidHeight && fluidHeight <= threshold)) && entity.NoJumpDelay == 0) {
            entity.JumpFromGround(BlockJumpFactor(world, entity));
            entity.NoJumpDelay = 10;
        }
    }

    private static readonly Identifier ClimbableTag = "minecraft:climbable";
    private static readonly ConcurrentDictionary<uint, bool> ClimbableStates = new();

    /// <summary>
    /// <c>LivingEntity.onClimbable</c> for a non player: the block at the feet in <c>minecraft:climbable</c>.
    /// The trapdoor over a ladder case is left out; a mob swimming against one is the only reader here.
    /// </summary>
    private static bool OnClimbable(World world, LivingEntity entity) {
        Vec3<int> pos = entity.Position.ToBlockPos();
        uint state = world.GetBlockStateIdOr(pos.X, pos.Y, pos.Z, Block.Air.StateId);
        MinecraftRegistry registry = world.Server.Registry;
        return ClimbableStates.GetOrAdd(state, static (id, reg) =>
            reg.Blocks.StatesByStateId.TryGetValue(id, out IBlock? block) && reg.Blocks.Tags.Contains(ClimbableTag)
            && reg.Blocks.Tags[ClimbableTag].GetValueIds(reg).Contains(block.Identifier), registry);
    }

    /// <summary>The kind of fluid in a block, empty for none.</summary>
    public static FluidKind FluidAt(World world, Vec3<int> pos) {
        return FluidBlockData.Get(world.Server.Registry, world.GetBlockStateIdOr(pos.X, pos.Y, pos.Z, Block.Air.StateId)).Fluid.Kind;
    }
}
