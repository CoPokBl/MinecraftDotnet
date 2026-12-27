using ManagedServer.Ai.Control;
using ManagedServer.Ai.Goals;
using ManagedServer.Ai.Goals.Impl;
using ManagedServer.Ai.Navigation;
using ManagedServer.Ai.Util;
using ManagedServer.Physics;
using ManagedServer.Worlds;
using Minecraft.Data.Entities;
using Minecraft.Data.Generated;
using Minecraft.Physics;
using Minecraft.Schemas;
using Minecraft.Schemas.Entities.Meta.Types;
using Minecraft.Schemas.Items;
using Minecraft.Schemas.Vec;
using Attribute = Minecraft.Data.Generated.Attribute;

namespace ManagedServer.Entities.Types.Animals;

/// <summary>
/// Vanilla's <c>Turtle</c>: an amphibious navigator with a home beach, which a turtle carrying an egg goes
/// back to and lays on. In water it swims with its own drag; on land it walks at a fraction of its speed.
/// <p/>
/// The scute dropped on growing up is a loot table (<c>gameplay/turtle_grow</c>) and is left to a loot
/// feature; nothing here drops it.
/// </summary>
public class Turtle : Animal {
    public Turtle(IEntityType? type = null) : base(type ?? EntityType.Turtle, new TurtleMeta(HasEgg: false, LayingEgg: false)) {
        SetPathfindingMalus(PathType.Water, 0.0f);
        SetPathfindingMalus(PathType.DoorIronClosed, -1.0f);
        SetPathfindingMalus(PathType.DoorWoodClosed, -1.0f);
        SetPathfindingMalus(PathType.DoorOpen, -1.0f);
    }

    /// <summary><c>BABY_ON_LAND_SELECTOR</c>: what a wolf or a fox hunts.</summary>
    public static readonly Func<LivingEntity, bool> BabyOnLand = target => target is AgeableMob { IsBaby: true } && !target.IsInWater;

    public Vec3<int> HomePos { get; set; } = Vec3<int>.Zero;

    /// <summary><c>travelPos</c>: where a swimming turtle is heading.</summary>
    public Vec3<int>? TravelPos { get; set; }

    public bool GoingHome { get; set; }

    public int LayEggCounter { get; set; }

    public bool HasEgg {
        get => ((TurtleMeta)Meta).HasEgg ?? false;
        set => Meta = (TurtleMeta)Meta with { HasEgg = value };
    }

    public bool IsLayingEgg {
        get => ((TurtleMeta)Meta).LayingEgg ?? false;
        set {
            LayEggCounter = value ? 1 : 0;
            Meta = (TurtleMeta)Meta with { LayingEgg = value };
        }
    }

    public static readonly Identifier TurtleFood = "minecraft:turtle_food";
    public static readonly Identifier SandTag = "minecraft:sand";

    public override bool IsFood(ItemStack stack) => IsIn(stack, TurtleFood);

    public override bool CanFallInLove => base.CanFallInLove && !HasEgg;

    /// <summary><c>BABY_DIMENSIONS</c>: the adult box scaled by 0.3.</summary>
    protected override (float Width, float Height) BabyDimensions => ((float)Type.Width * 0.3f, (float)Type.Height * 0.3f);

    public override AgeableMob GetBreedOffspring(World world, AgeableMob partner) => new Turtle(Type);

    protected override MoveControl CreateMoveControl() => new TurtleMoveControl(this);

    protected override PathNavigation CreateNavigation(World world) => new TurtlePathNavigation(this, world);

    public static bool IsSand(World world, Vec3<int> pos) {
        return world.Server.Registry.Blocks.Tags.Contains(world.Server.Registry, SandTag, world.GetBlockOr(pos, Block.Air).Identifier);
    }

    public static bool OnSand(World world, Vec3<int> pos) => IsSand(world, new Vec3<int>(pos.X, pos.Y - 1, pos.Z));

    /// <summary><c>Turtle.getWalkTargetValue</c>: water unless heading home, then sand, then the light.</summary>
    public override float WalkTargetValue(Vec3<int> pos) {
        if (World is not { } world) {
            return 0.0f;
        }

        if (!GoingHome && EntityPhysics.FluidAt(world, pos) == Minecraft.Fluids.FluidKind.Water) {
            return 10.0f;
        }

        return OnSand(world, pos) ? 10.0f : PathfindingCostFromLightLevels(world, pos);
    }

    /// <summary><c>Turtle.finalizeSpawn</c>: home is where it spawned.</summary>
    public override void FinalizeSpawn(World world) {
        HomePos = Position.ToBlockPos();
        base.FinalizeSpawn(world);
    }

    /// <summary><c>Turtle.travelInWater</c>: a tenth of a block of thrust, and a sink unless heading home.</summary>
    public override void TravelInWater(World world, Vec3<double> input, double baseGravity, bool isFalling, double oldY) {
        EntityPhysics.MoveRelative(this, 0.1f, input);
        EntityPhysics.Move(world, this, Velocity);
        Velocity *= 0.9;
        if (Target == null && (!GoingHome || !CloserToCenterThan(HomePos, Position, 20.0))) {
            Velocity = Velocity.AddY(-0.005);
        }
    }

    /// <summary>The digging the client draws while laying, every fifth tick on sand.</summary>
    public override void AiStepTail(World world) {
        base.AiStepTail(world);
        if (IsAlive && IsLayingEgg && LayEggCounter >= 1 && LayEggCounter % 5 == 0) {
            Vec3<int> pos = Position.ToBlockPos();
            if (OnSand(world, pos)) {
                world.GetAudienceOf(pos).SendPacket(new Minecraft.Packets.Play.ClientBound.ClientBoundWorldEventPacket {
                    Event = 2001, Location = pos, DisableRelativeVolume = false,
                    Data = (int)world.GetBlockOr(new Vec3<int>(pos.X, pos.Y - 1, pos.Z), Block.Air).StateId
                });
            }
        }
    }

    public static bool CloserToCenterThan(Vec3<int> block, Vec3<double> pos, double distance) {
        double dx = block.X + 0.5 - pos.X, dy = block.Y + 0.5 - pos.Y, dz = block.Z + 0.5 - pos.Z;
        return dx * dx + dy * dy + dz * dz < distance * distance;
    }

    /// <summary><c>Turtle.TurtlePathNavigation</c>: a travelling turtle stops only in water.</summary>
    public class TurtlePathNavigation(Turtle turtle, World world) : AmphibiousPathNavigation(turtle, world) {
        public override bool IsStableDestination(Vec3<int> pos) {
            return turtle.TravelPos != null
                ? World.GetBlockOr(pos, Block.Air).Identifier == Block.Water.Identifier
                : !World.GetBlockOr(new Vec3<int>(pos.X, pos.Y - 1, pos.Z), Block.Air).Air;
        }
    }

    /// <summary>
    /// <c>Turtle.TurtleMoveControl</c>: it eases to its speed like a fish and pushes up or down by the slope,
    /// with its speed cut on land, far from home in water, and as a baby.
    /// </summary>
    public class TurtleMoveControl(Turtle turtle) : MoveControl(turtle) {
        private void UpdateSpeed() {
            if (turtle.IsInWater) {
                turtle.Velocity = turtle.Velocity.AddY(0.005);
                if (!CloserToCenterThan(turtle.HomePos, turtle.Position, 16.0)) {
                    turtle.Speed = Math.Max(turtle.Speed / 2.0f, 0.08f);
                }

                if (turtle.IsBaby) {
                    turtle.Speed = Math.Max(turtle.Speed / 3.0f, 0.06f);
                }
            }
            else if (turtle.OnGround) {
                turtle.Speed = Math.Max(turtle.Speed / 2.0f, 0.06f);
            }
        }

        public override void Tick() {
            UpdateSpeed();
            if (CurrentOperation != Operation.MoveTo || turtle.Navigation.IsDone) {
                turtle.Speed = 0.0f;
                return;
            }

            double xd = WantedX - turtle.Position.X, yd = WantedY - turtle.Position.Y, zd = WantedZ - turtle.Position.Z;
            double dd = Math.Sqrt(xd * xd + yd * yd + zd * zd);
            if (dd < 1.0E-5f) {
                turtle.Speed = 0.0f;
                return;
            }

            yd /= dd;
            float yRotD = (float)(Mth.Atan2(zd, xd) * RadToDeg) - 90.0f;
            turtle.Yaw = Angle.FromDegrees(RotLerp(turtle.Yaw.DegreesF, yRotD, 90.0f));
            turtle.BodyYaw = turtle.Yaw;
            float targetSpeed = (float)(SpeedModifier * turtle.GetAttributeValue(Attribute.MovementSpeed));
            turtle.Speed = Mth.Lerp(0.125f, turtle.Speed, targetSpeed);
            turtle.Velocity = turtle.Velocity.AddY(turtle.Speed * yd * 0.1);
        }
    }

    /// <summary>
    /// <c>Turtle.TurtlePanicGoal</c>: water within seven is where it panics to, before any random spot.
    /// <b>Approximation:</b> <c>PanicGoal.lookForWater</c> takes the first water of
    /// <c>BlockPos.withinManhattan</c>'s walk; this takes a nearest by Manhattan distance, walked y, x, z,
    /// which picks the same block unless two waters are equally near.
    /// </summary>
    public class TurtlePanicGoal(Turtle turtle, double speedModifier) : PanicGoal(turtle, speedModifier) {
        public override bool CanUse() {
            if (!ShouldPanic()) {
                return false;
            }

            if (LookForWater(turtle, 7) is { } water) {
                _target = new Vec3<double>(water.X, water.Y, water.Z);
                return true;
            }

            return FindRandomPosition();
        }

        /// <summary>
        /// <c>findBlocksInBoxByManhattanDistance(pos, xz, 1)</c> filtered to water, the nearest first, only
        /// when the turtle's own block has no collision.
        /// </summary>
        private static Vec3<int>? LookForWater(Turtle turtle, int xzDist) {
            World world = turtle.World!;
            Vec3<int> pos = turtle.Position.ToBlockPos();
            if (BlockPhysicsData.CollisionBoxesOf(world.GetBlockOr(pos, Block.Air).CollisionShape).Length != 0) {
                return null;
            }

            int maxDistance = xzDist + xzDist + 1;
            for (int distance = 0; distance <= maxDistance; distance++) {
                for (int dy = -1; dy <= 1; dy++) {
                    int remaining = distance - Math.Abs(dy);
                    for (int dx = -xzDist; dx <= xzDist; dx++) {
                        int dzAbs = remaining - Math.Abs(dx);
                        if (dzAbs < 0 || dzAbs > xzDist) {
                            continue;
                        }

                        foreach (int dz in dzAbs == 0 ? new[] { 0 } : new[] { -dzAbs, dzAbs }) {
                            Vec3<int> candidate = new(pos.X + dx, pos.Y + dy, pos.Z + dz);
                            if (EntityPhysics.FluidAt(world, candidate) == Minecraft.Fluids.FluidKind.Water) {
                                return candidate;
                            }
                        }
                    }
                }
            }

            return null;
        }
    }

    /// <summary><c>Turtle.TurtleBreedGoal</c>: breeding gives the turtle an egg instead of a baby.</summary>
    public class TurtleBreedGoal(Turtle turtle, double speedModifier) : BreedGoal(turtle, speedModifier) {
        public override bool CanUse() => base.CanUse() && !turtle.HasEgg;

        protected override void Breed() {
            turtle.HasEgg = true;
            Animal.Age = ParentAgeAfterBreeding;
            Partner!.Age = ParentAgeAfterBreeding;
            Animal.ResetLove();
            Partner.ResetLove();
            ExperienceOrbs.Spawn(turtle.World!, turtle.Position, Animal.Random.NextInt(7) + 1);
        }
    }

    /// <summary><c>Turtle.TurtleLayEggGoal</c>: on sand within nine of home, dig for ten seconds and lay one to four eggs.</summary>
    public class TurtleLayEggGoal(Turtle turtle, double speedModifier) : MoveToBlockGoal(turtle, speedModifier, 16) {
        public override bool CanUse() => turtle.HasEgg && CloserToCenterThan(turtle.HomePos, turtle.Position, 9.0) && base.CanUse();

        public override bool CanContinueToUse() {
            return base.CanContinueToUse() && turtle.HasEgg && CloserToCenterThan(turtle.HomePos, turtle.Position, 9.0);
        }

        public override void Tick() {
            base.Tick();
            if (turtle.IsInWater || !IsReachedTarget) {
                return;
            }

            if (turtle.LayEggCounter < 1) {
                turtle.IsLayingEgg = true;
            }
            else if (turtle.LayEggCounter > AdjustedTickDelay(200)) {
                World world = turtle.World!;
                Vec3<int> eggPos = new(BlockPos.X, BlockPos.Y + 1, BlockPos.Z);
                world.SetBlock(eggPos, Block.TurtleEgg with { Eggs = turtle.Random.NextInt(4) + 1 });
                turtle.HasEgg = false;
                turtle.IsLayingEgg = false;
                turtle.InLove = 600;
            }

            if (turtle.IsLayingEgg) {
                turtle.LayEggCounter++;
            }
        }

        protected override bool IsValidTarget(World world, Vec3<int> pos) {
            return world.GetBlockOr(new Vec3<int>(pos.X, pos.Y + 1, pos.Z), Block.Air).Air && IsSand(world, pos);
        }
    }

    /// <summary><c>Turtle.TurtleGoToWaterGoal</c>: a turtle on land that is not going home heads for water.</summary>
    public class TurtleGoToWaterGoal : MoveToBlockGoal {
        private readonly Turtle _turtle;

        public TurtleGoToWaterGoal(Turtle turtle, double speedModifier) : base(turtle, turtle.IsBaby ? 2.0 : speedModifier, 24) {
            _turtle = turtle;
            VerticalSearchStart = -1;
        }

        public override bool CanContinueToUse() {
            return !_turtle.IsInWater && TryTicks <= 1200 && IsValidTarget(_turtle.World!, BlockPos);
        }

        public override bool CanUse() {
            if (_turtle.IsBaby && !_turtle.IsInWater) {
                return base.CanUse();
            }

            return !_turtle.GoingHome && !_turtle.IsInWater && !_turtle.HasEgg && base.CanUse();
        }

        public override bool ShouldRecalculatePath() => TryTicks % 160 == 0;

        protected override bool IsValidTarget(World world, Vec3<int> pos) {
            return world.GetBlockOr(pos, Block.Air).Identifier == Block.Water.Identifier;
        }
    }

    /// <summary>
    /// <c>Turtle.TurtleGoHomeGoal</c>: with an egg, or rarely when more than 64 away, head home in steps of
    /// sixteen towards it, giving up after thirty seconds near it or when no step can be found.
    /// </summary>
    public class TurtleGoHomeGoal(Turtle turtle, double speedModifier) : Goal {
        private bool _stuck;
        private int _closeToHomeTryTicks;

        public override bool CanUse() {
            if (turtle.IsBaby) {
                return false;
            }

            if (turtle.HasEgg) {
                return true;
            }

            return turtle.Random.NextInt(ReducedTickDelay(700)) == 0 && !CloserToCenterThan(turtle.HomePos, turtle.Position, 64.0);
        }

        public override void Start() {
            turtle.GoingHome = true;
            _stuck = false;
            _closeToHomeTryTicks = 0;
        }

        public override void Stop() {
            turtle.GoingHome = false;
        }

        public override bool CanContinueToUse() {
            return !CloserToCenterThan(turtle.HomePos, turtle.Position, 7.0) && !_stuck && _closeToHomeTryTicks <= AdjustedTickDelay(600);
        }

        public override void Tick() {
            Vec3<int> home = turtle.HomePos;
            bool closeToHome = CloserToCenterThan(home, turtle.Position, 16.0);
            if (closeToHome) {
                _closeToHomeTryTicks++;
            }

            if (!turtle.Navigation.IsDone) {
                return;
            }

            Vec3<double> homeVec = new(home.X + 0.5, home.Y, home.Z + 0.5);
            Vec3<double>? next = RandomPos.GetPosTowards(turtle, 16, 3, homeVec, (float)(Math.PI / 10))
                                 ?? RandomPos.GetPosTowards(turtle, 8, 7, homeVec, (float)(Math.PI / 2));
            if (next is { } n && !closeToHome && turtle.World!.GetBlockOr(n.ToBlockPos(), Block.Air).Identifier != Block.Water.Identifier) {
                next = RandomPos.GetPosTowards(turtle, 16, 5, homeVec, (float)(Math.PI / 2));
            }

            if (next is not { } target) {
                _stuck = true;
                return;
            }

            turtle.Navigation.MoveTo(target.X, target.Y, target.Z, speedModifier);
        }
    }

    /// <summary>
    /// <c>Turtle.TurtleTravelGoal</c>: a swimming turtle picks somewhere up to 512 away, no higher than just
    /// under the sea, and swims there in steps.
    /// </summary>
    public class TurtleTravelGoal(Turtle turtle, double speedModifier, int seaLevel = 63) : Goal {
        private bool _stuck;

        public override bool CanUse() => !turtle.GoingHome && !turtle.HasEgg && turtle.IsInWater;

        public override void Start() {
            int xt = turtle.Random.NextInt(1025) - 512;
            int yt = turtle.Random.NextInt(9) - 4;
            int zt = turtle.Random.NextInt(1025) - 512;
            if (yt + turtle.Position.Y > seaLevel - 1) {
                yt = 0;
            }

            turtle.TravelPos = new Vec3<double>(xt + turtle.Position.X, yt + turtle.Position.Y, zt + turtle.Position.Z).ToBlockPos();
            _stuck = false;
        }

        public override void Tick() {
            if (turtle.TravelPos is not { } travel) {
                _stuck = true;
                return;
            }

            if (!turtle.Navigation.IsDone) {
                return;
            }

            Vec3<double> target = new(travel.X + 0.5, travel.Y, travel.Z + 0.5);
            Vec3<double>? next = RandomPos.GetPosTowards(turtle, 16, 3, target, (float)(Math.PI / 10))
                                 ?? RandomPos.GetPosTowards(turtle, 8, 7, target, (float)(Math.PI / 2));
            if (next is { } n) {
                int xc = Mth.Floor(n.X), zc = Mth.Floor(n.Z);
                for (int cx = (xc - 34) >> 4; next != null && cx <= (xc + 34) >> 4; cx++) {
                    for (int cz = (zc - 34) >> 4; cz <= (zc + 34) >> 4; cz++) {
                        if (!turtle.World!.IsChunkLoaded(new Vec2<int>(cx, cz))) {
                            next = null;
                            break;
                        }
                    }
                }
            }

            if (next is not { } go) {
                _stuck = true;
                return;
            }

            turtle.Navigation.MoveTo(go.X, go.Y, go.Z, speedModifier);
        }

        public override bool CanContinueToUse() {
            return !turtle.Navigation.IsDone && !_stuck && !turtle.GoingHome && !turtle.IsInLove && !turtle.HasEgg;
        }

        public override void Stop() {
            turtle.TravelPos = null;
        }
    }

    /// <summary><c>Turtle.TurtleRandomStrollGoal</c>: only on land, and not heading home or carrying an egg.</summary>
    public class TurtleRandomStrollGoal(Turtle turtle, double speedModifier, int interval) : RandomStrollGoal(turtle, speedModifier, interval) {
        public override bool CanUse() => !turtle.IsInWater && !turtle.GoingHome && !turtle.HasEgg && base.CanUse();
    }
}
