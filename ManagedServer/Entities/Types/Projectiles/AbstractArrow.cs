using ManagedServer.Damage;
using ManagedServer.Fluids;
using ManagedServer.Loot;
using ManagedServer.Projectiles;
using ManagedServer.Worlds;
using Minecraft.Data.Components.Types;
using Minecraft.Data.Enchantments;
using Minecraft.Data.EnchantmentEffects.Types;
using Minecraft.Data.Entities;
using Minecraft.Data.Generated;
using Minecraft.Data.Loot;
using Minecraft.Data.Sounds;
using Minecraft.Packets.Play.ClientBound;
using Minecraft.Physics;
using Minecraft.Schemas;
using Minecraft.Schemas.Entities;
using Minecraft.Schemas.Entities.Meta.Types;
using Minecraft.Schemas.Items;
using Minecraft.Schemas.Vec;
using Attribute = Minecraft.Data.Generated.Attribute;

namespace ManagedServer.Entities.Types.Projectiles;

/// <summary>
/// Vanilla's <c>AbstractArrow</c>: an arrow or a trident. It does not move through <c>Entity.move</c>;
/// each tick it clips its velocity against collision shapes, steps through whatever entities lie on the
/// segment and stops at the block, and sticks there until the block goes away.
/// </summary>
public abstract class AbstractArrow : Projectile {
    public const int ShakeTime = 7;

    /// <summary><c>Pickup</c>, ordinal for ordinal, which is how a save holds it.</summary>
    public enum PickupRule : sbyte {
        Disallowed,
        Allowed,
        CreativeOnly
    }

    protected AbstractArrow(IEntityType type, AbstractArrowMeta meta, ItemStack? pickupItemStack = null,
        ItemStack? firedFromWeapon = null) : base(type, meta) {
        SoundEvent = DefaultHitGroundSound;
        PickupItemStack = DefaultPickupItem;
        if (pickupItemStack != null) {
            InitialiseFrom(pickupItemStack, firedFromWeapon);
        }
    }

    /// <summary>
    /// The item constructor's tail. The intangible marker is taken off the argument after it was copied,
    /// so the arrow's own stack keeps it and only the pickup rule says what it meant.
    /// </summary>
    private void InitialiseFrom(ItemStack pickupItemStack, ItemStack? firedFromWeapon) {
        PickupItemStack = pickupItemStack;
        if (pickupItemStack.Has(DataComponent.IntangibleProjectile)) {
            Pickup = PickupRule.CreativeOnly;
        }

        if (firedFromWeapon != null && !firedFromWeapon.IsAir()) {
            FiredFromWeapon = firedFromWeapon;
        }
    }

    /// <summary>
    /// What a weapon's Piercing adds, which needs the registry and so waits for the world: vanilla reads it
    /// in the constructor off the server level.
    /// </summary>
    protected override void AfterEnteringWorld(World world) {
        base.AfterEnteringWorld(world);
        if (FiredFromWeapon is { } weapon && !_piercingApplied) {
            _piercingApplied = true;
            int pierce = EnchantmentHelper.GetPiercingCount(weapon, PickupItemStack, world.Random, world.Server.Registry);
            if (pierce > 0) {
                PierceLevel = (sbyte)pierce;
            }
        }
    }

    private bool _piercingApplied;

    public override int DefaultUpdateInterval => 20;

    public new AbstractArrowMeta Meta {
        get => (AbstractArrowMeta)base.Meta;
        set => base.Meta = value;
    }

    #region state

    /// <summary>The state of the block the arrow stuck in, vanilla's <c>lastState</c>. Leaving it falls.</summary>
    public uint? LastState { get; set; }

    public int InGroundTime { get; protected set; }

    public PickupRule Pickup { get; set; } = PickupRule.Disallowed;

    /// <summary>Ticks of the wobble after sticking, vanilla's <c>shakeTime</c>; nobody can pick it up meanwhile.</summary>
    public int Shake { get; set; }

    /// <summary>Ticks spent in the ground, toward the 1200 that despawn it, vanilla's <c>life</c>.</summary>
    public int Life { get; set; }

    /// <summary>What the arrow is worth per block a tick of speed, vanilla's <c>baseDamage</c>.</summary>
    public double BaseDamage { get; set; } = 2.0;

    /// <summary>What hitting an entity sounds like, vanilla's <c>soundEvent</c>; a block always sounds like this one too.</summary>
    public ISoundType SoundEvent { get; set; }

    /// <summary>What picking the arrow up gives, vanilla's <c>pickupItemStack</c>.</summary>
    public ItemStack PickupItemStack {
        get;
        set => field = value.IsAir() ? DefaultPickupItem : value.WithCount(1);
    }

    /// <summary>The bow or crossbow the arrow came out of, which is where its enchantments are read from.</summary>
    public ItemStack? FiredFromWeapon { get; set; }

    private HashSet<int>? _piercingIgnoreEntityIds;

    /// <summary>
    /// <c>noPhysics</c>: no clipping, no gravity and no sticking. A returning loyalty trident is the
    /// vanilla user.
    /// </summary>
    public bool NoPhysics {
        get => HasFlag(ArrowFlag.NoClip);
        set => SetFlag(ArrowFlag.NoClip, value);
    }

    public bool CritArrow {
        get => HasFlag(ArrowFlag.Critical);
        set => SetFlag(ArrowFlag.Critical, value);
    }

    public sbyte PierceLevel {
        get => Meta.PiercingLevel ?? 0;
        set {
            if (PierceLevel != value) {
                Meta = Meta with { PiercingLevel = value };
            }
        }
    }

    public bool InGround {
        get => Meta.InGround ?? false;
        set {
            if (InGround != value) {
                Meta = Meta with { InGround = value };
            }
        }
    }

    private bool HasFlag(ArrowFlag flag) => ((Meta.ArrowFlags ?? 0) & flag) != 0;

    private void SetFlag(ArrowFlag flag, bool value) {
        ArrowFlag current = Meta.ArrowFlags ?? 0;
        ArrowFlag updated = value ? current | flag : current & ~flag;
        if (updated != current) {
            Meta = Meta with { ArrowFlags = updated };
        }
    }

    protected abstract ItemStack DefaultPickupItem { get; }

    protected virtual ISoundType DefaultHitGroundSound => SoundType.ArrowHit;

    protected virtual float WaterInertia => 0.6f;

    protected virtual float AirDrag => 0.99f;

    protected virtual double DefaultGravity => 0.05;

    #endregion

    /// <summary><c>shoot</c>, which also restarts the despawn count.</summary>
    public override void Shoot(double xd, double yd, double zd, float pow, float uncertainty) {
        base.Shoot(xd, yd, zd, pow, uncertainty);
        Life = 0;
    }

    /// <summary>
    /// <c>setOwner</c>: a player's arrow can be picked up unless something already said otherwise.
    /// </summary>
    protected override void OnOwnerSet(Entity? owner) {
        if (owner is Player && Pickup == PickupRule.Disallowed) {
            Pickup = PickupRule.Allowed;
        }
    }

    /// <summary>
    /// <c>setBaseDamageFromMob</c>: a mob's arrow is worth twice the bow's power plus a triangle draw
    /// centred on a tenth of the difficulty's id.
    /// </summary>
    public void SetBaseDamageFromMob(float power, Minecraft.Data.GameTests.Difficulty difficulty) {
        BaseDamage = power * 2.0f + Random.Triangle((int)difficulty * 0.11, 0.57425);
    }

    protected override void ProjectileTick(IProjectileLevel level) {
        bool physicsEnabled = !NoPhysics;
        Vec3<double> movement = Velocity;
        Vec3<int> blockPos = BlockPosition;
        FluidBlockData.Entry blockState = level.BlockAt(blockPos);

        if (!blockState.Air && physicsEnabled && blockState.Boxes.Length > 0) {
            foreach (Box box in CollisionBoxesAt(blockState, blockPos)) {
                if (ProjectileUtil.Contains(box, Position)) {
                    Velocity = Vec3<double>.Zero;
                    InGround = true;
                    break;
                }
            }
        }

        if (Shake > 0) {
            Shake--;
        }

        // isInWaterOrRain: there is no weather here, so rain never puts an arrow out.
        if (InWater) {
            EntityFluids.ClearFire(this);
        }

        if (InGround && physicsEnabled) {
            if (LastState != blockState.Block.StateId && ShouldFall(level)) {
                StartFalling();
            }
            else {
                TickDespawn();
            }

            InGroundTime++;
            InGroundTick(level);
            return;
        }

        InGroundTime = 0;
        Vec3<double> originalPosition = Position;
        if (InWater) {
            ApplyInertia(WaterInertia);
        }

        float yRot = !physicsEnabled
            ? (float)(Mth.Atan2(-movement.X, -movement.Z) * Mth.RadToDeg)
            : (float)(Mth.Atan2(movement.X, movement.Z) * Mth.RadToDeg);
        double horizontal = Math.Sqrt(movement.X * movement.X + movement.Z * movement.Z);
        float xRot = (float)(Mth.Atan2(movement.Y, horizontal) * Mth.RadToDeg);
        SetXRot(LerpRotation(XRot, xRot));
        SetYRot(LerpRotation(YRot, yRot));
        CheckLeftOwner(level);

        if (physicsEnabled) {
            BlockHitResult blockHit = ProjectileUtil.Clip(level, originalPosition, originalPosition + movement);
            StepMoveAndHit(level, blockHit);
        }
        else {
            SetPos(originalPosition + movement);
        }

        if (!InWater) {
            ApplyInertia(AirDrag);
        }

        if (physicsEnabled && !InGround && !(Meta.NoGravity ?? false)) {
            // Vec3.add, whose + 0.0 on the flat axes turns a negative zero positive.
            Velocity = new Vec3<double>(Velocity.X + 0.0, Velocity.Y + -DefaultGravity, Velocity.Z + 0.0);
        }

        ProjectileBaseTick(level);
    }

    /// <summary>What a subclass does each tick it spends stuck, after the count: <c>Arrow</c> fades its potion.</summary>
    protected virtual void InGroundTick(IProjectileLevel level) { }

    /// <summary>
    /// <c>stepMoveAndHit</c>: move to the nearest entity on the segment and hit it, or to the block if
    /// there is none. A piercing arrow goes round again from where it hit, and the entities it hit are no
    /// longer candidates.
    /// </summary>
    private void StepMoveAndHit(IProjectileLevel level, BlockHitResult blockHit) {
        while (!IsRemoved) {
            Vec3<double> initialPosition = Position;
            List<EntityHitResult> entitiesHit = FindHitEntities(level, initialPosition, blockHit.Location)
                // List.sort upstream is stable, and so is OrderBy; List.Sort here would not be.
                .OrderBy(hit => ProjectileUtil.DistanceSqr(initialPosition, hit.Entity.Position))
                .ToList();

            Vec3<double> nextLocation = entitiesHit.Count > 0 ? entitiesHit[0].Location : blockHit.Location;
            SetPos(nextLocation);

            if (entitiesHit.Count == 0) {
                if (!IsRemoved && !blockHit.Miss) {
                    HitTargetOrDeflectSelf(level, blockHit);
                    NeedsSync = true;
                }

                break;
            }

            if (!IsRemoved && !NoPhysics) {
                bool deflected = HitTargetsOrDeflectSelf(level, entitiesHit);
                NeedsSync = true;
                if (PierceLevel > 0 && !deflected) {
                    continue;
                }

                break;
            }
        }
    }

    /// <summary><c>hitTargetsOrDeflectSelf</c>: in order, stopping when the arrow is gone or turned back.</summary>
    private bool HitTargetsOrDeflectSelf(IProjectileLevel level, List<EntityHitResult> hits) {
        foreach (EntityHitResult hit in hits) {
            bool deflected = HitTargetOrDeflectSelf(level, hit);
            if (IsRemoved || deflected) {
                return deflected;
            }
        }

        return false;
    }

    /// <summary><c>findHitEntities</c>, over the box at the arrow's position swept by its velocity.</summary>
    protected virtual List<EntityHitResult> FindHitEntities(IProjectileLevel level, Vec3<double> from, Vec3<double> to) {
        Box search = ProjectileUtil.BoxOf(this).ExpandTowards(Velocity).Inflate(1.0);
        return ProjectileUtil.GetManyEntityHitResult(level, this, from, to, search, CanHitEntity,
            ProjectileUtil.ComputeMargin(this), false, false);
    }

    protected override bool CanHitEntity(Entity entity) {
        return base.CanHitEntity(entity) && (_piercingIgnoreEntityIds == null || !_piercingIgnoreEntityIds.Contains(entity.NetId));
    }

    /// <summary><c>shouldFall</c>: stuck, and nothing collides with a 0.06 box around the point.</summary>
    private bool ShouldFall(IProjectileLevel level) {
        Box around = new Box(Position.X, Position.Y, Position.Z, Position.X, Position.Y, Position.Z).Inflate(0.06);
        return InGround && NoBlockCollision(level, around);
    }

    /// <summary>
    /// <c>CollisionGetter.noCollision(AABB)</c> over blocks. One cell of slack each way, since a fence's
    /// shape reaches into the cell beside it.
    /// </summary>
    private static bool NoBlockCollision(IProjectileLevel level, Box box) {
        int minX = Mth.Floor(box.MinX - 1.0E-7) - 1, maxX = Mth.Floor(box.MaxX + 1.0E-7) + 1;
        int minY = Mth.Floor(box.MinY - 1.0E-7) - 1, maxY = Mth.Floor(box.MaxY + 1.0E-7) + 1;
        int minZ = Mth.Floor(box.MinZ - 1.0E-7) - 1, maxZ = Mth.Floor(box.MaxZ + 1.0E-7) + 1;

        for (int x = minX; x <= maxX; x++) {
            for (int y = minY; y <= maxY; y++) {
                for (int z = minZ; z <= maxZ; z++) {
                    Vec3<int> pos = new(x, y, z);
                    FluidBlockData.Entry state = level.BlockAt(pos);
                    foreach (Box collision in CollisionBoxesAt(state, pos)) {
                        if (collision.Intersects(box)) {
                            return false;
                        }
                    }
                }
            }
        }

        return true;
    }

    private static IEnumerable<Box> CollisionBoxesAt(FluidBlockData.Entry state, Vec3<int> pos) {
        Vec3<double> offset = state.Offsets != null && state.Offsets.Offsets(Minecraft.Data.Blocks.BlockShapeOffsets.Collision)
            ? state.Offsets.ShapeOffset(pos)
            : Vec3<double>.Zero;
        foreach (Box box in state.Boxes) {
            yield return box.Translate(pos.X + offset.X, pos.Y + offset.Y, pos.Z + offset.Z);
        }
    }

    /// <summary><c>startFalling</c>: unstuck, with what is left of the velocity scaled down by three draws.</summary>
    private void StartFalling() {
        InGround = false;
        Vec3<double> v = Velocity;
        float x = Random.NextFloat() * 0.2f;
        float y = Random.NextFloat() * 0.2f;
        float z = Random.NextFloat() * 0.2f;
        Velocity = new Vec3<double>(v.X * x, v.Y * y, v.Z * z);
        Life = 0;
    }

    /// <summary><c>tickDespawn</c>: a minute in the ground and the arrow goes.</summary>
    protected virtual void TickDespawn() {
        Life++;
        if (Life >= 1200) {
            Discard();
        }
    }

    private void ApplyInertia(float inertia) {
        Velocity = new Vec3<double>(Velocity.X * inertia, Velocity.Y * inertia, Velocity.Z * inertia);
    }

    /// <summary><c>Projectile.lerpRotation</c>: a fifth of the way there, the short way round.</summary>
    public static float LerpRotation(float rotO, float rot) {
        while (rot - rotO < -180.0f) {
            rotO -= 360.0f;
        }

        while (rot - rotO >= 180.0f) {
            rotO += 360.0f;
        }

        return Mth.Lerp(0.2f, rotO, rot);
    }

    #region hits

    protected override void OnHitEntity(IProjectileLevel level, EntityHitResult hit) {
        Entity entity = hit.Entity;
        World? world = World;
        float pow = (float)Math.Sqrt(Velocity.X * Velocity.X + Velocity.Y * Velocity.Y + Velocity.Z * Velocity.Z);
        double arrowDamage = BaseDamage;
        Entity? owner = Owner;
        DamageSource source = new(DamageType) {
            Attacker = owner ?? this,
            Direct = this,
            Weapon = FiredFromWeapon
        };

        if (FiredFromWeapon is { } weapon && world != null && entity is LivingEntity victim) {
            arrowDamage = EnchantmentHelper.ModifyFilteredValue(ConditionalValueEnchantmentEffect.Damage, weapon,
                DamageContext(world, victim, source), (float)arrowDamage, victim.Random);
        }

        int damage = Mth.Ceil(Math.Clamp(pow * arrowDamage, 0.0, 2.147483647E9));
        if (PierceLevel > 0) {
            _piercingIgnoreEntityIds ??= [];
            if (_piercingIgnoreEntityIds.Count >= PierceLevel + 1) {
                Discard();
                return;
            }

            _piercingIgnoreEntityIds.Add(entity.NetId);
        }

        if (CritArrow) {
            long increase = Random.NextInt(damage / 2 + 2);
            damage = (int)Math.Min(increase + damage, int.MaxValue);
        }

        if (owner is Mob mobOwner && entity is LivingEntity hurtMob) {
            mobOwner.LastHurtMob = hurtMob;
        }

        int remainingFireTicks = EntityFluids.FireTicks(entity);
        if (EntityFluids.FireTicks(this) > 0) {
            EntityFluids.IgniteForTicks(entity, 5 * 20);
        }

        if (entity is LivingEntity living && living.Damage(source, damage)) {
            if (PierceLevel <= 0) {
                living.Meta = living.Meta with { ArrowsInEntity = (living.Meta.ArrowsInEntity ?? 0) + 1 };
            }

            DealDefaultKnockback(living, source);
            DoKnockback(world, living, source);
            DoPostHurtEffects(living);

            if (living is Player && owner is Player ownerPlayer && living != ownerPlayer && !(base.Meta.Silent ?? false)) {
                ownerPlayer.SendPacket(new ClientBoundGameEventPacket {
                    Event = GameEvent.ArrowHitPlayer,
                    Value = 0.0f
                });
            }

            PlaySound(SoundEvent, 1.0f, 1.2f / (Random.NextFloat() * 0.2f + 0.9f));
            if (PierceLevel <= 0) {
                Discard();
            }

            return;
        }

        // A hit that did not land, from the invulnerable window, a shield or an immune target, turns
        // the arrow back rather than through it. projectileReceivesSideEffectsOnHit is true for every
        // entity that exists here.
        EntityFluids.SetFireTicks(entity, remainingFireTicks);
        DeflectReverse(0.2);
        if (Velocity.X * Velocity.X + Velocity.Y * Velocity.Y + Velocity.Z * Velocity.Z < 1.0E-7) {
            if (Pickup == PickupRule.Allowed && world != null) {
                Animals.EntityDrops.SpawnAtLocation(world, this, GetPickupItem(), 0.1f);
            }

            Discard();
        }
    }

    /// <summary>The damage type an arrow deals, <c>damageSources().arrow</c>; a trident says otherwise.</summary>
    protected virtual Minecraft.Data.DamageType.IDamageType DamageType => Minecraft.Data.Generated.DamageType.Arrow;

    /// <summary>
    /// <c>ProjectileDeflection.REVERSE</c> with an even power: back the way it came at half the power,
    /// turned by 170 to 190 degrees.
    /// </summary>
    protected void DeflectReverse(double power) {
        float rotation = 170.0f + Random.NextFloat() * 20.0f;
        Velocity = new Vec3<double>(Velocity.X * (-power * 0.5), Velocity.Y * (-power * 0.5), Velocity.Z * (-power * 0.5));
        SetYRot(YRot + rotation);
        NeedsSync = true;
    }

    /// <summary>
    /// <c>doKnockback</c>: Punch, as a push along the arrow's horizontal direction scaled by what the target
    /// does not resist.
    /// </summary>
    private void DoKnockback(World? world, LivingEntity mob, DamageSource source) {
        if (FiredFromWeapon is not { } weapon || world == null) {
            return;
        }

        double knockback = EnchantmentHelper.ModifyFilteredValue(ConditionalValueEnchantmentEffect.Knockback, weapon,
            DamageContext(world, mob, source), 0.0f, mob.Random);
        if (knockback <= 0.0) {
            return;
        }

        double resistance = Math.Max(0.0, 1.0 - mob.GetAttributeValue(Attribute.KnockbackResistance));
        Vec3<double> flat = Normalize(Velocity.X, 0.0, Velocity.Z);
        double scale = knockback * 0.6 * resistance;
        Vec3<double> push = new(flat.X * scale, flat.Y * scale, flat.Z * scale);
        if (push.X * push.X + push.Y * push.Y + push.Z * push.Z > 0.0) {
            mob.Velocity = new Vec3<double>(mob.Velocity.X + push.X, mob.Velocity.Y + 0.1, mob.Velocity.Z + push.Z);
        }
    }

    /// <summary>
    /// <c>Enchantment.damageContext</c>: the victim as <c>this</c> at its own position, and the source's
    /// two entities.
    /// </summary>
    protected static LootContext DamageContext(World world, LivingEntity victim, DamageSource source) {
        Minecraft.Registry.MinecraftRegistry registry = world.Server.Registry;
        return new LootContext(null, victim.Position.ToBlockPos(), victim.Random, registry) {
            ThisEntity = new LootEntityView(victim, registry),
            Origin = victim.Position,
            DamageSource = Features.Impl.Death.View(source, registry),
            AttackingEntity = source.Attacker is { } attacker ? new LootEntityView(attacker, registry) : null,
            DirectAttackingEntity = source.Direct is { } direct ? new LootEntityView(direct, registry) : null
        };
    }

    /// <summary><c>doPostHurtEffects</c>, which a tipped arrow fills.</summary>
    protected virtual void DoPostHurtEffects(LivingEntity mob) { }

    /// <summary>
    /// <c>onHitBlock</c>: back off a twentieth of a block along each moving axis, stop, and stick. The crit
    /// and the pierce go with the hit, and from now on hitting anything sounds like hitting a block.
    /// </summary>
    protected override void OnHitBlock(IProjectileLevel level, BlockHitResult hit) {
        LastState = level.BlockAt(hit.BlockPos).Block.StateId;
        base.OnHitBlock(level, hit);

        Vec3<double> movement = Velocity;
        Vec3<double> offset = new(Math.Sign(movement.X) * (double)0.05f, Math.Sign(movement.Y) * (double)0.05f,
            Math.Sign(movement.Z) * (double)0.05f);
        SetPos(Position - offset);
        Velocity = Vec3<double>.Zero;
        PlaySound(SoundEvent, 1.0f, 1.2f / (Random.NextFloat() * 0.2f + 0.9f));
        InGround = true;
        Shake = ShakeTime;
        CritArrow = false;
        PierceLevel = 0;
        SoundEvent = SoundType.ArrowHit;
        _piercingIgnoreEntityIds?.Clear();
    }

    #endregion

    #region pickup

    /// <summary>
    /// <c>playerTouch</c>'s test: stuck (or passing through things) and done shaking, and the pickup rule
    /// allows this player. Whether the item fits is the caller's to ask.
    /// </summary>
    public bool CanBePickedUpBy(Player player) {
        if (!(InGround || NoPhysics) || Shake > 0) {
            return false;
        }

        return Pickup switch {
            PickupRule.Allowed => true,
            PickupRule.CreativeOnly => player.GameMode == GameMode.Creative,
            _ => false
        };
    }

    /// <summary><c>getPickupItem</c>.</summary>
    public virtual ItemStack GetPickupItem() => PickupItemStack;

    #endregion

    /// <summary><c>Entity.blockPosition</c>.</summary>
    protected Vec3<int> BlockPosition => new(Mth.Floor(Position.X), Mth.Floor(Position.Y), Mth.Floor(Position.Z));

    /// <summary><c>setPos</c>, which here also keeps the world's index of where the arrow is.</summary>
    protected void SetPos(Vec3<double> position) {
        if (Manager is { } manager) {
            manager.RelocateEntity(this, position);
        }
        else {
            Position = position;
        }
    }
}
