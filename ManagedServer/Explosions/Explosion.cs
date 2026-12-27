using ManagedServer.Damage;
using ManagedServer.Entities.Types;
using ManagedServer.Events;
using ManagedServer.Features.Impl;
using ManagedServer.Terrain.Features;
using ManagedServer.Worlds;
using Minecraft;
using Minecraft.Data.Blocks;
using Minecraft.Data.Generated;
using Minecraft.Fluids;
using Minecraft.Physics;
using Minecraft.Placement.Rules;
using Minecraft.Schemas;
using Minecraft.Schemas.Entities;
using Minecraft.Schemas.Items;
using Minecraft.Schemas.Vec;
using Attribute = Minecraft.Data.Generated.Attribute;

namespace ManagedServer.Explosions;

/// <summary>
/// One explosion, vanilla's <c>ServerExplosion</c>. Build it and call <see cref="Explode"/>, or let
/// <see cref="WorldExplosions.Explode(World,Entity?,Vec3{double},float,ExplosionInteraction,bool,DamageSource?,ExplosionDamageCalculator?,ExplosionEffects?)"/>
/// do both and tell the clients, which is <c>ServerLevel.explode</c>.
/// <p/>
/// Every random it draws is the world's, <c>level.random</c> upstream: one float per ray of the shell,
/// the shuffle of the blocks it hit, a roll per block for fire, and three per stack it drops.
/// </summary>
public sealed class Explosion {
    private static readonly ExplosionDamageCalculator DefaultCalculator = new();

    /// <summary><c>ServerExplosion.LARGE_EXPLOSION_RADIUS</c>.</summary>
    private const float LargeExplosionRadius = 2.0f;

    /// <summary><c>MAX_DROPS_PER_COMBINED_STACK</c>: merged drops stop growing at sixteen.</summary>
    private const int MaxDropsPerCombinedStack = 16;

    public World World { get; }
    public Entity? Source { get; }
    public Vec3<double> Center { get; }
    public float Radius { get; }
    public bool Fire { get; }
    public BlockInteraction BlockInteraction { get; }
    public DamageSource DamageSource { get; }
    public ExplosionDamageCalculator DamageCalculator { get; }

    private readonly Dictionary<Player, Vec3<double>> _hitPlayers = [];

    /// <summary>
    /// The push each player in range was given, which only reaches them through the explode packet:
    /// a player's velocity is their client's, so nothing pushes them here.
    /// </summary>
    public IReadOnlyDictionary<Player, Vec3<double>> HitPlayers => _hitPlayers;

    public Explosion(World world, Entity? source, DamageSource? damageSource, ExplosionDamageCalculator? damageCalculator,
        Vec3<double> center, float radius, bool fire, BlockInteraction blockInteraction) {
        World = world;
        Source = source;
        Radius = radius;
        Center = center;
        Fire = fire;
        BlockInteraction = blockInteraction;
        DamageSource = damageSource ?? DefaultDamageSource(Source, IndirectSourceEntity);
        DamageCalculator = damageCalculator ?? (source == null ? DefaultCalculator : new EntityBasedExplosionDamageCalculator(source));
    }

    /// <summary>
    /// <c>DamageSources.explosion(direct, causing)</c>: <c>player_explosion</c> whenever both are set,
    /// whatever the causing entity is, so a creeper (credited to itself) deals it too.
    /// </summary>
    public static DamageSource DefaultDamageSource(Entity? direct, Entity? causing) {
        return new DamageSource(causing != null && direct != null ? DamageType.PlayerExplosion : DamageType.Explosion) {
            Direct = direct,
            Attacker = causing
        };
    }

    /// <summary><c>Explosion.getDefaultDamageSource(level, source)</c>.</summary>
    public static DamageSource DefaultDamageSource(Entity? source) {
        return DefaultDamageSource(source, GetIndirectSourceEntity(source));
    }

    /// <summary><c>Explosion.getIndirectSourceEntity</c>.</summary>
    public static LivingEntity? GetIndirectSourceEntity(Entity? source) {
        return source switch {
            LivingEntity living => living,
            IExplosionSource custom => custom.ExplosionOwner,
            _ => null
        };
    }

    public LivingEntity? IndirectSourceEntity => GetIndirectSourceEntity(Source);

    /// <summary><c>isSmall</c>, which picks the small particle over the large one.</summary>
    public bool IsSmall => Radius < LargeExplosionRadius || !InteractsWithBlocks;

    private bool InteractsWithBlocks => BlockInteraction != BlockInteraction.Keep;

    /// <summary>
    /// <c>canTriggerBlocks</c>. A breeze's wind charge needs <c>mob_griefing</c>; that type is tested by
    /// identifier since there is no class for it.
    /// </summary>
    public bool CanTriggerBlocks => BlockInteraction == BlockInteraction.TriggerBlock
                                    && (Source?.Type.Identifier != EntityType.BreezeWindCharge.Identifier
                                        || World.Server.GameRules.MobGriefing);

    /// <summary><c>shouldAffectBlocklikeEntities</c>: whether item entities and the like are hurt.</summary>
    public bool ShouldAffectBlocklikeEntities {
        get {
            Identifier? type = Source?.Type.Identifier;
            bool isNotWindCharge = type == null
                                   || (type != EntityType.BreezeWindCharge.Identifier && type != EntityType.WindCharge.Identifier);
            return World.Server.GameRules.MobGriefing
                ? isNotWindCharge
                : BlockInteraction.ShouldAffectBlocklikeEntities() && isNotWindCharge;
        }
    }

    /// <summary>
    /// <c>ServerExplosion.explode</c>. Returns how many positions the shell reached, air included,
    /// which is what the explode packet carries as its block count.
    /// </summary>
    public int Explode() {
        List<Vec3<int>> toBlow = CalculateExplodedPositions();
        HurtEntities();
        if (InteractsWithBlocks) {
            InteractWithBlocks(toBlow);
        }

        if (Fire) {
            CreateFire(toBlow);
        }

        return toBlow.Count;
    }

    #region blocks

    /// <summary>
    /// <c>calculateExplodedPositions</c>: a ray from the centre through each of the 1352 cells on the
    /// surface of a 16 cubed grid, each with its own random strength, losing power to every block it
    /// passes and to every step. Every position a ray still had power at goes in, air included.
    /// <p/>
    /// The set is a <c>HashSet</c> upstream and the list is made from it, so the order is Java's hash
    /// order. That order is what the shuffle in <see cref="InteractWithBlocks"/> starts from, so it
    /// decides which block each drop and each fire roll lands on.
    /// </summary>
    public List<Vec3<int>> CalculateExplodedPositions() {
        JavaHashSet<Vec3<int>> toBlowSet = FeatureUtil.PositionSet();
        RandomSource random = World.Random;
        Dictionary<uint, IBlock> states = [];

        for (int xx = 0; xx < 16; xx++) {
            for (int yy = 0; yy < 16; yy++) {
                for (int zz = 0; zz < 16; zz++) {
                    if (xx != 0 && xx != 15 && yy != 0 && yy != 15 && zz != 0 && zz != 15) {
                        continue;
                    }

                    // Each component is worked out in float and only then widened.
                    double xd = xx / 15.0f * 2.0f - 1.0f;
                    double yd = yy / 15.0f * 2.0f - 1.0f;
                    double zd = zz / 15.0f * 2.0f - 1.0f;
                    double d = Math.Sqrt(xd * xd + yd * yd + zd * zd);
                    xd /= d;
                    yd /= d;
                    zd /= d;

                    float remainingPower = Radius * (0.7f + random.NextFloat() * 0.6f);
                    double xp = Center.X;
                    double yp = Center.Y;
                    double zp = Center.Z;

                    for (; remainingPower > 0.0f; remainingPower -= 0.22500001f) {
                        Vec3<int> pos = new(Mth.Floor(xp), Mth.Floor(yp), Mth.Floor(zp));
                        if (!IsInWorldBounds(pos)) {
                            break;
                        }

                        IBlock block = StateAt(pos, states);
                        FluidState fluid = FluidState.Of(block);

                        float? resistance = DamageCalculator.GetBlockExplosionResistance(this, World, pos, block, fluid);
                        if (resistance is { } value) {
                            remainingPower -= (value + 0.3f) * 0.3f;
                        }

                        if (remainingPower > 0.0f && DamageCalculator.ShouldBlockExplode(this, World, pos, block, remainingPower)) {
                            toBlowSet.Add(pos);
                        }

                        xp += xd * 0.3f;
                        yp += yd * 0.3f;
                        zp += zd * 0.3f;
                    }
                }
            }
        }

        return [..toBlowSet];
    }

    /// <summary>
    /// The block at a position, unloaded chunks reading as air. A shell is tens of thousands of reads
    /// over a few dozen states, so each state is materialised once.
    /// </summary>
    private IBlock StateAt(Vec3<int> pos, Dictionary<uint, IBlock> states) {
        uint id = World.GetBlockStateIdOr(pos.X, pos.Y, pos.Z, Block.Air.StateId);
        if (!states.TryGetValue(id, out IBlock? block)) {
            block = World.Server.Registry.Blocks.StatesByStateId.TryGetValue(id, out IBlock? type)
                ? type.WithState(id)
                : Block.Air;
            states[id] = block;
        }

        return block;
    }

    /// <summary>
    /// <c>Level.isInWorldBounds</c>: inside the build height and the thirty million block border.
    /// </summary>
    private bool IsInWorldBounds(Vec3<int> pos) {
        return pos.Y >= World.MinY && pos.Y < World.MaxY
               && pos.X >= -30000000 && pos.Z >= -30000000 && pos.X < 30000000 && pos.Z < 30000000;
    }

    /// <summary>
    /// <c>interactWithBlocks</c>: shuffled with the world's random, then each block's
    /// <c>onExplosionHit</c>, then every merged drop spawned at the position its first stack came from.
    /// </summary>
    private void InteractWithBlocks(List<Vec3<int>> targetBlocks) {
        List<(Vec3<int> Pos, ItemStack Stack)> stacks = [];
        Shuffle(targetBlocks, World.Random);

        foreach (Vec3<int> pos in targetBlocks) {
            if (!World.IsBlockLoaded(pos)) {
                continue;
            }

            IBlock state = World.GetBlock(pos);
            IExplosionHitRule? rule = World.Server.ExplosionHitRules.IsEmpty
                ? null
                : World.Server.ExplosionHitRules.For(state, World);

            Action<ItemStack, Vec3<int>> onHit = (stack, position) => AddOrAppendStack(stacks, stack, position);
            if (rule != null) {
                rule.OnExplosionHit(state, World, pos, this, onHit);
            }
            else {
                DefaultOnExplosionHit(null, state, World, pos, this, onHit);
            }
        }

        foreach ((Vec3<int> pos, ItemStack stack) in stacks) {
            if (World.Server.GameRules.BlockDrops) {
                BlockDropsFeature.PopResource(World, pos, stack);
            }
        }
    }

    /// <summary>
    /// <c>BlockBehaviour.onExplosionHit</c>, the body every block runs unless its class overrides it.
    /// What the block drops is asked of <see cref="ExplosionBlockDropsEvent"/>, so nothing drops unless a
    /// feature answers.
    /// </summary>
    public static void DefaultOnExplosionHit(IExplosionHitRule? rule, IBlock state, World world, Vec3<int> pos,
        Explosion explosion, Action<ItemStack, Vec3<int>> onHit) {
        if (state.Air || explosion.BlockInteraction == BlockInteraction.TriggerBlock) {
            return;
        }

        if (rule?.DropFromExplosion(explosion) ?? true) {
            ExplosionBlockDropsEvent drops = new() {
                World = world,
                Position = pos,
                Block = state,
                Explosion = explosion
            };
            world.Events.CallEvent(drops);

            foreach (ItemStack stack in drops.Drops) {
                onHit(stack, pos);
            }
        }

        world.SetBlock(pos, Block.Air);
        rule?.WasExploded(world, pos, explosion);
    }

    /// <summary><c>addOrAppendStack</c>: offered to every stack collected so far before it starts its own.</summary>
    private static void AddOrAppendStack(List<(Vec3<int> Pos, ItemStack Stack)> stacks, ItemStack stack, Vec3<int> pos) {
        for (int i = 0; i < stacks.Count; i++) {
            (Vec3<int> at, ItemStack collected) = stacks[i];
            if (AreMergable(collected, stack)) {
                int delta = Math.Min(Math.Min(collected.GetMaxStackSize(), MaxDropsPerCombinedStack) - collected.Count,
                    stack.Count);
                stacks[i] = (at, collected.WithCount(collected.Count + delta));
                stack = stack.WithCount(stack.Count - delta);
            }

            if (IsEmpty(stack)) {
                return;
            }
        }

        stacks.Add((pos, stack));
    }

    /// <summary><c>ItemEntity.areMergable</c>, which refuses rather than splits a merge that would overflow.</summary>
    private static bool AreMergable(ItemStack collected, ItemStack input) {
        if (input.Count + collected.Count > input.GetMaxStackSize()) {
            return false;
        }

        return collected.WithCount(1).Equals(input.WithCount(1));
    }

    private static bool IsEmpty(ItemStack stack) => stack.IsAir() || stack.Count <= 0;

    /// <summary>
    /// <c>createFire</c>. The roll is drawn for every position, air or not, since it comes first in the
    /// condition.
    /// </summary>
    private void CreateFire(List<Vec3<int>> targetBlocks) {
        foreach (Vec3<int> pos in targetBlocks) {
            if (World.Random.NextInt(3) != 0) {
                continue;
            }

            Vec3<int> below = new(pos.X, pos.Y - 1, pos.Z);
            if (!World.IsBlockLoaded(pos) || !World.GetBlockOr(pos, Block.Air).Air
                || (BlockRenderTable.FlagsOf(World.GetBlockOr(below, Block.Air).StateId) & BlockRenderTable.SolidRender) == 0) {
                continue;
            }

            World.SetBlock(pos, BaseFirePlacementRule.GetState(World, pos));
        }
    }

    /// <summary><c>Util.shuffle</c>: Fisher-Yates walking down from the end.</summary>
    private static void Shuffle<T>(List<T> list, RandomSource random) {
        for (int i = list.Count; i > 1; i--) {
            int swap = random.NextInt(i);
            (list[i - 1], list[swap]) = (list[swap], list[i - 1]);
        }
    }

    #endregion

    #region entities

    /// <summary>
    /// <c>hurtEntities</c>: everything within twice the radius, hurt and pushed by how far away it is and
    /// how much of it the centre can see.
    /// <p/>
    /// Upstream checks <c>doTeamsAllowDamage</c> before the hit; there are no teams that refuse
    /// friendly fire here, so every hit lands.
    /// </summary>
    private void HurtEntities() {
        if (Radius < 1.0E-5f) {
            return;
        }

        float doubleRadius = Radius * 2.0f;
        int x0 = Mth.Floor(Center.X - doubleRadius - 1.0);
        int x1 = Mth.Floor(Center.X + doubleRadius + 1.0);
        int y0 = Mth.Floor(Center.Y - doubleRadius - 1.0);
        int y1 = Mth.Floor(Center.Y + doubleRadius + 1.0);
        int z0 = Mth.Floor(Center.Z - doubleRadius - 1.0);
        int z1 = Mth.Floor(Center.Z + doubleRadius + 1.0);

        Box area = new(x0, y0, z0, x1, y1, z1);
        Entity[] entities = World.Entities.GetEntitiesInBox(area,
            entity => entity != Source && entity is not Player { GameMode: GameMode.Spectator });

        foreach (Entity entity in entities) {
            if (entity is IExplosionTarget ignoring && ignoring.IgnoreExplosion(this)) {
                continue;
            }

            double dist = Math.Sqrt(DistanceToSqr(entity, Center)) / doubleRadius;
            if (dist > 1.0) {
                continue;
            }

            Vec3<double> entityOrigin = entity is PrimedTnt ? entity.Position : EyePosition(entity);
            Vec3<double> direction = Normalize(entityOrigin - Center);
            bool shouldDamageEntity = DamageCalculator.ShouldDamageEntity(this, entity);
            float knockbackMultiplier = DamageCalculator.GetKnockbackMultiplier(entity);
            float exposure = !shouldDamageEntity && knockbackMultiplier == 0.0f ? 0.0f : GetSeenPercent(Center, entity);

            if (shouldDamageEntity) {
                float amount = DamageCalculator.GetEntityDamageAmount(this, entity, exposure);
                if (entity is LivingEntity living) {
                    living.Damage(DamageSource, amount);
                }
                else if (entity is IExplosionTarget target) {
                    target.HurtByExplosion(World, DamageSource, amount);
                }
            }

            double knockbackResistance = entity is LivingEntity resisting
                ? resisting.GetAttributeValue(Attribute.ExplosionKnockbackResistance)
                : 0.0;
            double knockbackPower = (1.0 - dist) * exposure * knockbackMultiplier * (1.0 - knockbackResistance);
            Vec3<double> knockback = direction * knockbackPower;

            if (entity is Player player) {
                // A projectile on redirectable_projectile has its owner rewritten instead; there are none
                // yet. A creative player who is flying is left out upstream; flying is not tracked.
                if (player.GameMode != GameMode.Spectator) {
                    _hitPlayers[player] = knockback;
                }
            }
            else {
                PushFromExplosion(entity, knockback);
            }

            if (entity is IExplosionTarget hit) {
                hit.OnExplosionHit(Source);
            }
        }
    }

    /// <summary><c>Entity.push(Vec3)</c>, which refuses a non finite impulse.</summary>
    private static void PushFromExplosion(Entity entity, Vec3<double> impulse) {
        if (!double.IsFinite(impulse.X) || !double.IsFinite(impulse.Y) || !double.IsFinite(impulse.Z)) {
            return;
        }

        entity.Velocity += impulse;
    }

    /// <summary><c>Entity.distanceToSqr(Vec3)</c>, from the feet.</summary>
    public static double DistanceToSqr(Entity entity, Vec3<double> pos) {
        double xd = entity.Position.X - pos.X;
        double yd = entity.Position.Y - pos.Y;
        double zd = entity.Position.Z - pos.Z;
        return xd * xd + yd * yd + zd * zd;
    }

    /// <summary><c>Entity.getEyePosition</c>, with the eye height as the float vanilla keeps it.</summary>
    private static Vec3<double> EyePosition(Entity entity) {
        double eyeHeight = entity is Player player ? (float)player.EyeHeight : (float)entity.Type.EyeHeight;
        return entity.Position.WithY(entity.Position.Y + eyeHeight);
    }

    /// <summary><c>Vec3.normalize</c>, which gives zero below a float threshold rather than dividing by it.</summary>
    private static Vec3<double> Normalize(Vec3<double> v) {
        double dist = Math.Sqrt(v.X * v.X + v.Y * v.Y + v.Z * v.Z);
        return dist < 1.0E-5f ? Vec3<double>.Zero : new Vec3<double>(v.X / dist, v.Y / dist, v.Z / dist);
    }

    /// <summary>
    /// <c>EntityDimensions.makeBoundingBox</c>: the half width is halved in float and both it and the
    /// height widen only at the end, so a 0.6 wide entity is 0.30000001192 either side of its centre.
    /// </summary>
    public static Box VanillaBoundingBox(Entity entity) {
        float halfWidth = entity.BbWidth / 2.0f;
        float height = entity.BbHeight;
        Vec3<double> pos = entity.Position;
        return new Box(pos.X - halfWidth, pos.Y, pos.Z - halfWidth, pos.X + halfWidth, pos.Y + height, pos.Z + halfWidth);
    }

    /// <summary>
    /// <c>ServerExplosion.getSeenPercent</c>: the share of a grid of points over the entity's box that
    /// have a clear line to the centre.
    /// <p/>
    /// The clip is <c>ClipContext.Block.COLLIDER</c> with no fluid, against each block's collision
    /// shape. Vanilla asks for the shape in the context of the entity being tested; the shape used here
    /// is the context free one, which differs for scaffolding (solid only from above) and powder snow
    /// (solid only to some entities), so a ray through either can disagree.
    /// </summary>
    public static float GetSeenPercent(Vec3<double> center, Entity entity) {
        World world = entity.World.ThrowIfNull();
        Box bb = VanillaBoundingBox(entity);
        return GetSeenPercent(center, bb, (from, to) => ClipMisses(world, from, to));
    }

    /// <summary>The arithmetic of <see cref="GetSeenPercent(Vec3{double},Entity)"/>, with the clip supplied.</summary>
    public static float GetSeenPercent(Vec3<double> center, Box bb, Func<Vec3<double>, Vec3<double>, bool> misses) {
        double xs = 1.0 / ((bb.MaxX - bb.MinX) * 2.0 + 1.0);
        double ys = 1.0 / ((bb.MaxY - bb.MinY) * 2.0 + 1.0);
        double zs = 1.0 / ((bb.MaxZ - bb.MinZ) * 2.0 + 1.0);
        double xOffset = (1.0 - Math.Floor(1.0 / xs) * xs) / 2.0;
        double zOffset = (1.0 - Math.Floor(1.0 / zs) * zs) / 2.0;
        if (xs < 0.0 || ys < 0.0 || zs < 0.0) {
            return 0.0f;
        }

        int hits = 0;
        int count = 0;

        for (double xx = 0.0; xx <= 1.0; xx += xs) {
            for (double yy = 0.0; yy <= 1.0; yy += ys) {
                for (double zz = 0.0; zz <= 1.0; zz += zs) {
                    double x = Mth.Lerp(xx, bb.MinX, bb.MaxX);
                    double y = Mth.Lerp(yy, bb.MinY, bb.MaxY);
                    double z = Mth.Lerp(zz, bb.MinZ, bb.MaxZ);
                    Vec3<double> from = new(x + xOffset, y, z + zOffset);
                    if (misses(from, center)) {
                        hits++;
                    }

                    count++;
                }
            }
        }

        return (float)hits / count;
    }

    /// <summary>Whether <c>BlockGetter.clip</c> with the collision shapes and no fluid misses.</summary>
    public static bool ClipMisses(World world, Vec3<double> from, Vec3<double> to) {
        Minecraft.Registry.MinecraftRegistry registry = world.Server.Registry;
        BlockClip.ShapeHit? hit = BlockClip.TraverseBlocks(from, to, pos => {
            uint state = world.GetBlockStateIdOr(pos.X, pos.Y, pos.Z, Block.Air.StateId);
            if (state == Block.Air.StateId) {
                return null;
            }

            BlockPhysicsData.Entry data = BlockPhysicsData.Get(registry, state);
            if (data.Collision.Length == 0) {
                return null;
            }

            Box[] boxes = data.Collision;
            if (data.Offsets != null) {
                Vec3<double> offset = data.Offsets.ShapeOffset(pos);
                boxes = [..boxes.Select(box => box.Translate(offset))];
            }

            return BlockClip.ClipShape(boxes, pos, from, to);
        });

        return hit == null;
    }

    #endregion
}
