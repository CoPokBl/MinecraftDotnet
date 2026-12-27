using ManagedServer.Entities.Types;
using ManagedServer.Fluids;
using Minecraft.Data.Blocks;
using Minecraft.Physics;
using Minecraft.Schemas;
using Minecraft.Schemas.Vec;

namespace ManagedServer.Projectiles;

/// <summary>
/// <c>ProjectileUtil</c> and the <c>BlockGetter.clip</c> it calls with <c>ClipContext.Block.COLLIDER</c>
/// and <c>ClipContext.Fluid.NONE</c>: a projectile hits collision shapes and passes through fluids.
/// </summary>
/// <remarks>
/// A collision shape that depends on who is asking (powder snow, scaffolding) is read in its context
/// free form, which is what the stored shape is. Vanilla asks with the projectile as the context; for
/// both of those blocks a projectile gets the same answer as the empty context, so nothing moves.
/// There is no world border, so <c>clipIncludingBorder</c> is <c>clip</c>.
/// </remarks>
public static class ProjectileUtil {
    /// <summary><c>DEFAULT_ENTITY_HIT_RESULT_MARGIN</c>.</summary>
    public const float DefaultEntityHitResultMargin = 0.3f;

    /// <summary>
    /// <c>Entity.getBoundingBox</c> the way vanilla builds it: the half width is a float and only the
    /// sum widens, so a zombie's side is <c>x - 0.3f</c> and not <c>x - 0.3</c>.
    /// </summary>
    public static Box BoxOf(Entity entity) {
        Box local = new(entity.BoundingBox);
        Vec3<double> p = entity.Position;
        return new Box(p.X + (float)local.MinX, p.Y + (float)local.MinY, p.Z + (float)local.MinZ,
            p.X + (float)local.MaxX, p.Y + (float)local.MaxY, p.Z + (float)local.MaxZ);
    }

    /// <summary><c>computeMargin</c>: nothing for the first two ticks, growing to 0.3 by the eighth.</summary>
    public static float ComputeMargin(Entity source) {
        return Math.Max(0.0f, Math.Min(0.3f, (source.TickCount - 2) / 20.0f));
    }

    /// <summary>
    /// <c>getHitResultOnMoveVector</c>: the block the velocity runs into, replaced by the nearest entity
    /// on the segment up to it. The entity margin is <see cref="ComputeMargin"/>.
    /// </summary>
    public static HitResult GetHitResultOnMoveVector(IProjectileLevel level, Entity source, Func<Entity, bool> matching) {
        Vec3<double> movement = source.Velocity;
        Vec3<double> from = source.Position;
        Vec3<double> to = from + movement;

        HitResult hit = Clip(level, from, to);
        if (!hit.IsMiss) {
            to = hit.Location;
        }

        Box search = BoxOf(source).ExpandTowards(movement).Inflate(1.0);
        EntityHitResult? entityHit = GetEntityHitResult(level, source, from, to, search, matching, ComputeMargin(source));
        return entityHit ?? hit;
    }

    /// <summary>
    /// The seven argument <c>getEntityHitResult</c>: the entity whose box, grown by
    /// <paramref name="margin"/>, the segment enters nearest its start. A box the segment starts inside
    /// is not entered, so it is not hit.
    /// </summary>
    public static EntityHitResult? GetEntityHitResult(IProjectileLevel level, Entity source, Vec3<double> from,
        Vec3<double> to, Box search, Func<Entity, bool> matching, float margin) {
        double nearest = double.MaxValue;
        Entity? hitEntity = null;
        Vec3<double> hitLocation = default;

        foreach (Entity entity in level.EntitiesIn(source, search, matching)) {
            Box box = BoxOf(entity).Inflate(margin);
            if (ClipAabb(box, from, to) is not { } location) {
                continue;
            }

            double distance = DistanceSqr(from, location);
            if (distance < nearest) {
                hitEntity = entity;
                nearest = distance;
                hitLocation = location;
            }
        }

        return hitEntity == null ? null : new EntityHitResult(hitEntity, hitLocation);
    }

    /// <summary>
    /// <c>getManyEntityHitResult</c>, every entity the segment passes through, which is what an arrow
    /// that can pierce needs. Entered with the margin, an entity only counts when a second ray from
    /// where the grown box was entered towards the box's centre, stopped at the first block, reaches the
    /// real box: an arrow grazing a mob through a wall misses.
    /// </summary>
    public static List<EntityHitResult> GetManyEntityHitResult(IProjectileLevel level, Entity source,
        Vec3<double> from, Vec3<double> to, Box search, Func<Entity, bool> matching, float margin,
        bool includeFromEntity, bool projectSurfaceHitLocation) {
        List<EntityHitResult> collector = [];

        foreach (Entity entity in level.EntitiesIn(source, search, matching)) {
            Box box = BoxOf(entity);
            if (includeFromEntity && Contains(box, from)) {
                collector.Add(new EntityHitResult(entity, from));
                continue;
            }

            if (ClipAabb(box, from, to) is { } exact) {
                collector.Add(new EntityHitResult(entity, exact));
                continue;
            }

            if (margin <= 0.0f || ClipAabb(box.Inflate(margin), from, to) is not { } outside) {
                continue;
            }

            Vec3<double> towards = Centre(box);
            HitResult blocked = Clip(level, outside, towards);
            if (!blocked.IsMiss) {
                towards = blocked.Location;
            }

            if (ClipAabb(box, outside, towards) is { } surface) {
                collector.Add(new EntityHitResult(entity, projectSurfaceHitLocation ? surface : outside));
            }
        }

        return collector;
    }

    /// <summary>
    /// <c>BlockGetter.clip</c> against collision shapes, fluids ignored: the first block along the
    /// segment whose collision shape it enters, or a miss at <paramref name="to"/>.
    /// </summary>
    public static BlockHitResult Clip(IProjectileLevel level, Vec3<double> from, Vec3<double> to) {
        Found? found = BlockClip.TraverseBlocks(from, to,
            pos => ClipBlock(level.BlockAt(pos), pos, from, to) is { } hit ? new Found(hit) : (Found?)null);
        if (found is { } result) {
            return result.Hit;
        }

        Vec3<double> delta = from - to;
        return BlockHitResult.MissAt(to, BlockClip.ApproximateNearest(delta.X, delta.Y, delta.Z));
    }

    private readonly record struct Found(BlockHitResult Hit);

    /// <summary>
    /// <c>clipWithInteractionOverride</c> over the collision shape. A nearer interaction shape replaces
    /// the face of the hit and nothing else.
    /// </summary>
    private static BlockHitResult? ClipBlock(FluidBlockData.Entry state, Vec3<int> pos, Vec3<double> from, Vec3<double> to) {
        if (ClipShape(Moved(state, state.Boxes, BlockShapeOffsets.Collision, pos), pos, from, to) is not { } hit) {
            return null;
        }

        if (ClipShape(Moved(state, state.InteractionBoxes, BlockShapeOffsets.Interaction, pos), pos, from, to) is { } over
            && DistanceSqr(from, over.Location) < DistanceSqr(from, hit.Location)) {
            return hit with { Direction = over.Direction };
        }

        return hit;
    }

    private static BlockHitResult? ClipShape(Box[] boxes, Vec3<int> pos, Vec3<double> from, Vec3<double> to) {
        if (BlockClip.ClipShape(boxes, pos, from, to) is not { } hit) {
            return null;
        }

        double dx = to.X - from.X, dy = to.Y - from.Y, dz = to.Z - from.Z;
        Vec3<double> location = new(from.X + hit.Scale * dx, from.Y + hit.Scale * dy, from.Z + hit.Scale * dz);
        return new BlockHitResult(location, hit.Face, pos, false, false);
    }

    private static Box[] Moved(FluidBlockData.Entry state, Box[] boxes, BlockShapeOffsets shape, Vec3<int> pos) {
        if (state.Offsets == null || boxes.Length == 0 || !state.Offsets.Offsets(shape)) {
            return boxes;
        }

        Vec3<double> offset = state.Offsets.ShapeOffset(pos);
        Box[] moved = new Box[boxes.Length];
        for (int i = 0; i < boxes.Length; i++) {
            moved[i] = boxes[i].Translate(offset);
        }

        return moved;
    }

    /// <summary><c>AABB.clip(from, to)</c>: where the segment enters the box, if it does.</summary>
    public static Vec3<double>? ClipAabb(Box box, Vec3<double> from, Vec3<double> to) {
        if (BlockClip.ClipAabb(box, from, to) is not { } hit) {
            return null;
        }

        double dx = to.X - from.X, dy = to.Y - from.Y, dz = to.Z - from.Z;
        return new Vec3<double>(from.X + hit.Scale * dx, from.Y + hit.Scale * dy, from.Z + hit.Scale * dz);
    }

    /// <summary><c>AABB.contains</c>: closed below, open above.</summary>
    public static bool Contains(Box box, Vec3<double> point) {
        return point.X >= box.MinX && point.X < box.MaxX
            && point.Y >= box.MinY && point.Y < box.MaxY
            && point.Z >= box.MinZ && point.Z < box.MaxZ;
    }

    /// <summary><c>AABB.getCenter</c>, through <c>Mth.lerp</c>.</summary>
    public static Vec3<double> Centre(Box box) {
        return new Vec3<double>(Mth.Lerp(0.5, box.MinX, box.MaxX), Mth.Lerp(0.5, box.MinY, box.MaxY),
            Mth.Lerp(0.5, box.MinZ, box.MaxZ));
    }

    public static double DistanceSqr(Vec3<double> a, Vec3<double> b) {
        double dx = a.X - b.X, dy = a.Y - b.Y, dz = a.Z - b.Z;
        return dx * dx + dy * dy + dz * dz;
    }
}
