using ManagedServer.Ai.Goals.Impl;
using ManagedServer.Ai.Navigation;
using ManagedServer.Fluids;
using ManagedServer.Physics;
using ManagedServer.Worlds;
using Minecraft.Data.Entities;
using Minecraft.Data.Generated;
using Minecraft.Fluids;
using Minecraft.Schemas;
using Minecraft.Schemas.Entities.Attributes;
using Minecraft.Schemas.Entities.Meta.Types;
using Minecraft.Schemas.Items;
using Minecraft.Schemas.Vec;
using Attribute = Minecraft.Data.Generated.Attribute;

namespace ManagedServer.Entities.Types.Animals;

/// <summary>
/// Vanilla's <c>Strider</c>, without riding: it stands on lava, is tempted by warped fungus, and goes cold
/// (the synched "suffocating" flag, and a third off its speed) away from lava and warm blocks.
/// </summary>
public class Strider : Animal {
    public Strider(IEntityType? type = null) : base(type ?? EntityType.Strider, new StriderMeta(BoostTime: 0, Suffocating: false)) {
        SetPathfindingMalus(PathType.Water, -1.0f);
        SetPathfindingMalus(PathType.Lava, 0.0f);
        SetPathfindingMalus(PathType.FireInNeighbor, 0.0f);
        SetPathfindingMalus(PathType.Fire, 0.0f);
    }

    public static readonly Identifier StriderFood = "minecraft:strider_food";
    public static readonly Identifier StriderTemptItems = "minecraft:strider_tempt_items";
    public static readonly Identifier StriderWarmBlocks = "minecraft:strider_warm_blocks";
    private static readonly Identifier SuffocatingModifier = "minecraft:suffocating";

    public override bool IsFood(ItemStack stack) => IsIn(stack, StriderFood);

    public override AgeableMob GetBreedOffspring(World world, AgeableMob partner) => new Strider(Type);

    public override bool CanStandOnFluid(FluidKind fluid) => fluid == FluidKind.Lava;

    protected override PathNavigation CreateNavigation(World world) => new StriderPathNavigation(this, world);

    public bool Suffocating {
        get => ((StriderMeta)Meta).Suffocating ?? false;
        set {
            if (value == Suffocating) {
                return;
            }

            Meta = (StriderMeta)Meta with { Suffocating = value };
            RemoveAttributeModifier(Attribute.MovementSpeed, SuffocatingModifier);
            if (value) {
                AddAttributeModifier(Attribute.MovementSpeed, new AttributeModifier(SuffocatingModifier, -0.34f, AttributeOperation.AddMultipliedBase));
            }
        }
    }

    /// <summary><c>Strider.getWalkTargetValue</c>: lava, or nowhere at all once in it.</summary>
    public override float WalkTargetValue(Vec3<int> pos) {
        if (World is not { } world) {
            return 0.0f;
        }

        if (EntityPhysics.FluidAt(world, pos) == FluidKind.Lava) {
            return 10.0f;
        }

        return IsInLava ? float.NegativeInfinity : 0.0f;
    }

    /// <summary>
    /// The head of <c>Strider.tick</c>: cold unless the block it is in or on is warm or it is in lava. The
    /// sounds it makes when tempted or panicking draw from its random, so they are drawn.
    /// </summary>
    public override void AiStepHead(World world) {
        base.AiStepHead(world);
        if (NoAi) {
            return;
        }

        Vec3<int> pos = Position.ToBlockPos();
        Vec3<int> on = new Vec3<double>(Position.X, Position.Y - 0.2, Position.Z).ToBlockPos();
        bool warm = IsWarm(world, pos) || IsWarm(world, on) || EntityFluids.FluidHeight(world, this, FluidKind.Lava) > 0.0;
        Suffocating = !warm;
    }

    private static bool IsWarm(World world, Vec3<int> pos) {
        return world.Server.Registry.Blocks.Tags.Contains(world.Server.Registry, StriderWarmBlocks, world.GetBlockOr(pos, Block.Air).Identifier);
    }

    /// <summary>
    /// <c>floatStrider</c>, twice after the move: in lava below the surface it rises; at the surface it
    /// stands. <b>Approximation:</b> "at the surface" is the lava's own height rather than
    /// <c>CollisionContext.isAbove</c> against the liquid shape, which is the same test for a source.
    /// </summary>
    public override void TickTail(World world) {
        base.TickTail(world);
        for (int i = 0; i < 2; i++) {
            if (!IsInLava) {
                continue;
            }

            Vec3<int> pos = Position.ToBlockPos();
            bool lavaAbove = EntityPhysics.FluidAt(world, new Vec3<int>(pos.X, pos.Y + 1, pos.Z)) == FluidKind.Lava;
            double surface = pos.Y + EntityFluids.FluidHeight(world, this, FluidKind.Lava);
            if (!lavaAbove && Position.Y >= surface - 1.0E-5) {
                OnGround = true;
            }
            else {
                Velocity = Velocity * 0.5 + new Vec3<double>(0.0, 0.05, 0.0);
            }
        }
    }

    /// <summary><c>Strider.StriderPathNavigation</c>: lava is somewhere to stop.</summary>
    public class StriderPathNavigation(Strider strider, World world) : GroundPathNavigation(strider, world) {
        public override bool IsStableDestination(Vec3<int> pos) {
            return World.GetBlockOr(pos, Block.Air).Identifier == Block.Lava.Identifier || base.IsStableDestination(pos);
        }
    }

    /// <summary><c>Strider.StriderGoToLavaGoal</c>: out of lava, head for lava with room above it.</summary>
    public class GoToLavaGoal(Strider strider, double speedModifier) : MoveToBlockGoal(strider, speedModifier, 8, 2) {
        protected override Vec3<int> MoveToTarget => BlockPos;

        public override bool CanContinueToUse() => !strider.IsInLava && IsValidTarget(strider.World!, BlockPos);

        public override bool CanUse() => !strider.IsInLava && base.CanUse();

        public override bool ShouldRecalculatePath() => TryTicks % 20 == 0;

        protected override bool IsValidTarget(World world, Vec3<int> pos) {
            return world.GetBlockOr(pos, Block.Air).Identifier == Block.Lava.Identifier
                   && world.GetBlockOr(new Vec3<int>(pos.X, pos.Y + 1, pos.Z), Block.Air).PathfindableLand;
        }
    }
}
