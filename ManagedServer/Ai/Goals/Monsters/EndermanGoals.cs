using ManagedServer.Ai.Goals.Target;
using ManagedServer.Ai.Targeting;
using ManagedServer.Entities.Types;
using ManagedServer.Entities.Types.Monsters;
using ManagedServer.Fluids;
using ManagedServer.Ticking.Rules;
using ManagedServer.Worlds;
using Minecraft.Data.Blocks;
using Minecraft.Data.Generated;
using Minecraft.Fluids;
using Minecraft.Physics;
using Minecraft.Placement;
using Minecraft.Placement.Helpers;
using Minecraft.Registry;
using Minecraft.Schemas;
using Minecraft.Schemas.Vec;

namespace ManagedServer.Ai.Goals.Monsters;

/// <summary>
/// <c>Enderman.EndermanFreezeWhenLookedAt</c>: a player it is fighting who stares at it from within
/// sixteen blocks holds it still and watched.
/// </summary>
public class EndermanFreezeWhenLookedAtGoal : Goal {
    private readonly Enderman _enderman;
    private LivingEntity? _target;

    public EndermanFreezeWhenLookedAtGoal(Enderman enderman) {
        _enderman = enderman;
        SetFlags(GoalFlag.Jump | GoalFlag.Move);
    }

    public override bool CanUse() {
        _target = _enderman.Target;
        if (_target is not Player player) {
            return false;
        }

        return DistanceSqr(_target, _enderman) <= 256.0 && _enderman.IsBeingStaredBy(player);
    }

    public override void Start() {
        _enderman.Navigation.Stop();
    }

    public override void Tick() {
        _enderman.LookControl.SetLookAt(_target!.Position.X, MobGeometry.EyeY(_target), _target.Position.Z);
    }

    internal static double DistanceSqr(Entity a, Entity b) {
        double dx = a.Position.X - b.Position.X;
        double dy = a.Position.Y - b.Position.Y;
        double dz = a.Position.Z - b.Position.Z;
        return dx * dx + dy * dy + dz * dz;
    }
}

/// <summary>
/// <c>Enderman.EndermanLookForPlayerGoal</c>: a player staring at it, or one it holds a grudge against,
/// becomes a pending target; a quarter second later (five ticks through the selector's halving) the
/// fight starts. While it lasts the enderman teleports away from a stare inside four blocks and towards a
/// target more than sixteen away, every fifteen selector ticks.
/// </summary>
public class EndermanLookForPlayerGoal : NearestAttackableTargetGoal {
    private readonly Enderman _enderman;
    private readonly TargetingConditions _startAggroConditions;
    private readonly TargetingConditions _continueAggroConditions = TargetingConditions.ForCombat().IgnoreLineOfSight();
    private readonly Func<LivingEntity, bool> _isAngerInducing;

    private Player? _pendingTarget;
    private int _aggroTime;
    private int _teleportTime;

    public EndermanLookForPlayerGoal(Enderman enderman)
        : base(enderman, NearestAttackableTargetGoal.OnlyPlayers, mustSee: false, mustReach: false, randomInterval: 10,
            selector: target => ((INeutralMob)enderman).IsAngryAt(target)) {
        _enderman = enderman;
        _isAngerInducing = target => target is Player player
                                     && (enderman.IsBeingStaredBy(player) || ((INeutralMob)enderman).IsAngryAt(target));
        _startAggroConditions = TargetingConditions.ForCombat().WithRange(FollowDistance).Selecting(_isAngerInducing);
    }

    /// <summary>
    /// <c>ServerLevel.getNearestPlayer(conditions, enderman)</c>: measured from the feet, the first of a
    /// tie in the world's player order.
    /// </summary>
    public override bool CanUse() {
        _pendingTarget = NearestPlayer(_startAggroConditions.WithRange(FollowDistance));
        return _pendingTarget != null;
    }

    private Player? NearestPlayer(TargetingConditions conditions) {
        if (_enderman.World is not { } world) {
            return null;
        }

        Player? best = null;
        double bestSqr = -1.0;
        foreach (Player player in world.Players.Snapshot) {
            if (!conditions.Test(_enderman, player)) {
                continue;
            }

            double distanceSqr = EndermanFreezeWhenLookedAtGoal.DistanceSqr(player, _enderman);
            if (bestSqr == -1.0 || distanceSqr < bestSqr) {
                bestSqr = distanceSqr;
                best = player;
            }
        }

        return best;
    }

    public override void Start() {
        _aggroTime = AdjustedTickDelay(5);
        _teleportTime = 0;
        _enderman.StaredAt = true;
    }

    public override void Stop() {
        _pendingTarget = null;
        base.Stop();
    }

    public override bool CanContinueToUse() {
        if (_pendingTarget != null) {
            if (!_isAngerInducing(_pendingTarget)) {
                return false;
            }

            Ai.Util.MobRotation.LookAtInstantly(_enderman, _pendingTarget, 10.0f, 10.0f);
            return true;
        }

        if (Candidate != null && _continueAggroConditions.Test(_enderman, Candidate)) {
            return true;
        }

        return base.CanContinueToUse();
    }

    public override void Tick() {
        if (_enderman.Target == null) {
            SetTarget(null);
        }

        if (_pendingTarget != null) {
            if (--_aggroTime <= 0) {
                Candidate = _pendingTarget;
                _pendingTarget = null;
                base.Start();
            }

            return;
        }

        if (Candidate is Player target) {
            if (_enderman.IsBeingStaredBy(target)) {
                if (EndermanFreezeWhenLookedAtGoal.DistanceSqr(target, _enderman) < 16.0) {
                    _enderman.Teleport();
                }

                _teleportTime = 0;
            }
            else if (EndermanFreezeWhenLookedAtGoal.DistanceSqr(target, _enderman) > 256.0
                     && _teleportTime++ >= AdjustedTickDelay(30)
                     && _enderman.TeleportTowards(target)) {
                _teleportTime = 0;
            }
        }
    }
}

/// <summary>
/// <c>Enderman.EndermanTakeBlockGoal</c>: one try in ten selector ticks at a random block within two
/// blocks sideways and three up, taken only if it is <c>minecraft:enderman_holdable</c> and the first
/// thing an outline ray from the enderman's column meets on the way to it.
/// </summary>
/// <param name="mobGriefing">Overrides the <c>mob_griefing</c> game rule, which is read when this is null.</param>
public class EndermanTakeBlockGoal(Enderman enderman, Func<World, bool>? mobGriefing = null) : Goal {
    public override bool CanUse() {
        if (enderman.CarriedBlock != null || enderman.World is not { } world) {
            return false;
        }

        return (mobGriefing?.Invoke(world) ?? world.Server.GameRules.MobGriefing) && enderman.Random.NextInt(ReducedTickDelay(20)) == 0;
    }

    public override void Tick() {
        World world = enderman.World!;
        MinecraftRegistry registry = world.Server.Registry;
        RandomSource random = enderman.Random;

        int xt = Mth.Floor(enderman.Position.X - 2.0 + random.NextDouble() * 4.0);
        int yt = Mth.Floor(enderman.Position.Y + random.NextDouble() * 3.0);
        int zt = Mth.Floor(enderman.Position.Z - 2.0 + random.NextDouble() * 4.0);
        Vec3<int> pos = new(xt, yt, zt);
        IBlock block = world.GetBlockOr(pos, Block.Air);

        Vec3<double> from = new(Mth.Floor(enderman.Position.X) + 0.5, yt + 0.5, Mth.Floor(enderman.Position.Z) + 0.5);
        Vec3<double> to = new(xt + 0.5, yt + 0.5, zt + 0.5);

        // A miss reports the block the ray ended in, which is the target's.
        Vec3<int> hit = FluidRaycast.Clip(p => FluidBlockData.Get(registry, world.GetBlockOr(p, Block.Air)), from, to, false)?.Pos
                        ?? to.ToBlockPos();

        if (hit == pos && registry.Blocks.Tags.Contains(registry, MonsterTags.EndermanHoldable, block.Identifier)) {
            world.SetBlock(pos, FluidState.Of(block).ToBlock());
            enderman.CarriedBlock = registry.Blocks[block.Identifier];
        }
    }
}

/// <summary>
/// <c>Enderman.EndermanLeaveBlockGoal</c>: one try in a thousand selector ticks to set the carried
/// block down in the air within a block of it, on a full collision cube that is not bedrock, where the
/// block can survive and no entity stands.
/// </summary>
/// <param name="mobGriefing">Overrides the <c>mob_griefing</c> game rule, which is read when this is null.</param>
public class EndermanLeaveBlockGoal(Enderman enderman, Func<World, bool>? mobGriefing = null) : Goal {
    public override bool CanUse() {
        if (enderman.CarriedBlock == null || enderman.World is not { } world) {
            return false;
        }

        return (mobGriefing?.Invoke(world) ?? world.Server.GameRules.MobGriefing) && enderman.Random.NextInt(ReducedTickDelay(2000)) == 0;
    }

    public override void Tick() {
        World world = enderman.World!;
        RandomSource random = enderman.Random;

        int xt = Mth.Floor(enderman.Position.X - 1.0 + random.NextDouble() * 2.0);
        int yt = Mth.Floor(enderman.Position.Y + random.NextDouble() * 2.0);
        int zt = Mth.Floor(enderman.Position.Z - 1.0 + random.NextDouble() * 2.0);
        Vec3<int> pos = new(xt, yt, zt);
        IBlock target = world.GetBlockOr(pos, Block.Air);
        Vec3<int> below = new(xt, yt - 1, zt);
        IBlock belowState = world.GetBlockOr(below, Block.Air);

        if (enderman.CarriedBlock is not { } carried) {
            return;
        }

        carried = UpdateFromNeighbourShapes(world, carried, pos);
        if (CanPlaceBlock(world, pos, carried, target, belowState)) {
            world.SetBlock(pos, carried);
            enderman.CarriedBlock = null;
        }
    }

    private bool CanPlaceBlock(World world, Vec3<int> pos, IBlock carried, IBlock target, IBlock below) {
        Box cube = new(pos.X, pos.Y, pos.Z, pos.X + 1, pos.Y + 1, pos.Z + 1);
        return target.Air
               && !below.Air
               && below.Identifier != Block.Bedrock.Identifier
               && ShapeSupport.IsShapeFullBlock(below.CollisionShape)
               && Growth.CanSurvive(world, carried, pos)
               && world.Entities.GetEntitiesInBox(cube, entity => entity != enderman).Length == 0;
    }

    /// <summary><c>Block.updateFromNeighbourShapes</c> through the placement rules, in <c>UPDATE_SHAPE_ORDER</c>.</summary>
    private static IBlock UpdateFromNeighbourShapes(World world, IBlock state, Vec3<int> pos) {
        foreach (BlockFace face in Directions.UpdateShapeOrder) {
            if (world.Server.BlockPlacementRules.For(state, world) is not { } rule) {
                break;
            }

            Vec3<int> neighbourPos = pos.GetBlockTowards(face);
            state = rule.UpdateShape(state, world, pos, face, neighbourPos, world.GetBlockOr(neighbourPos, Block.Air));
        }

        return state;
    }
}
