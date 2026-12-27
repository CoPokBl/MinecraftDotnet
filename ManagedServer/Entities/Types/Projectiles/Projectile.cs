using ManagedServer.Damage;
using ManagedServer.Projectiles;
using ManagedServer.Worlds;
using Minecraft.Data.Entities;
using Minecraft.Data.Generated;
using Minecraft.Data.Sounds;
using Minecraft.Packets;
using Minecraft.Packets.Play.ClientBound;
using Minecraft.Schemas;
using Minecraft.Schemas.Entities.Meta.Types;
using Minecraft.Schemas.Sound;
using Minecraft.Schemas.Vec;

namespace ManagedServer.Entities.Types.Projectiles;

/// <summary>
/// Vanilla's <c>Projectile</c>: something with an owner that moves itself and hits things. Each
/// subclass's <see cref="ProjectileTick"/> is its own <c>tick</c>, transcribed, and nothing else moves
/// it: <c>PhysicsFeature</c> leaves projectiles alone and <c>ProjectilesFeature</c> is what runs them,
/// so a server without that feature has projectiles that hang where they were spawned.
/// <p/>
/// The rotation is kept as vanilla's two floats rather than through <see cref="Entity.Yaw"/>, because
/// the next tick's rotation is a lerp from this one and an <see cref="Angle"/> holds a double.
/// </summary>
public abstract class Projectile : Entity {
    protected Projectile(IEntityType type, EntityMeta meta) : base(type, meta) {
        Tracker = new ProjectileTracker(this);
    }

    /// <summary>What sends this projectile's movement to its viewers, vanilla's <c>ServerEntity</c> for it.</summary>
    public ProjectileTracker Tracker { get; }

    /// <summary><c>EntityType.updateInterval</c>: ten for most projectiles.</summary>
    public virtual int DefaultUpdateInterval => 10;

    #region owner

    private Entity? _owner;

    /// <summary>
    /// <c>getOwner</c>. Vanilla resolves an <c>EntityReference</c> against the level on every read, so an
    /// owner that left the world reads as null; reading through the same world check does the same here.
    /// <see cref="OwnerUuid"/> is what a loaded projectile knows before its owner is found.
    /// </summary>
    public Entity? Owner {
        get {
            if (_owner != null) {
                // Before it is spawned the projectile has no world to check against, and its spawn packet
                // names the owner it was made with.
                return World == null || _owner.World == World ? _owner : null;
            }

            if (OwnerUuid is { } uuid && World != null) {
                _owner = World.Entities.GetEntities().FirstOrDefault(e => e.Uuid == uuid);
                return _owner;
            }

            return null;
        }
        set {
            _owner = value;
            OwnerUuid = value?.Uuid;
            OnOwnerSet(value);
        }
    }

    public Guid? OwnerUuid { get; set; }

    /// <summary>The hook <c>AbstractArrow.setOwner</c> overrides to make a player's arrow collectable.</summary>
    protected virtual void OnOwnerSet(Entity? owner) { }

    /// <summary><c>getEffectSource</c>: the owner, or the projectile itself when it has none.</summary>
    public Entity EffectSource => Owner ?? this;

    /// <summary>
    /// <c>leftOwner</c>: whether the projectile has been clear of its owner's box. Until then it cannot hit
    /// the owner, which is what stops an arrow hitting the skeleton that drew it.
    /// </summary>
    public bool LeftOwner { get; set; }

    private bool _leftOwnerChecked;

    /// <summary><c>hasBeenShot</c>, which only gates the shoot game event upstream.</summary>
    public bool HasBeenShot { get; set; }

    #endregion

    #region rotation_and_sync

    /// <summary>Vanilla's <c>yRot</c> and <c>xRot</c>, which <see cref="Entity.Yaw"/> and <see cref="Entity.Pitch"/> mirror.</summary>
    public float YRot { get; private set; }

    public float XRot { get; private set; }

    /// <summary><c>setYRot</c>: a non finite value is thrown away.</summary>
    protected void SetYRot(float value) {
        if (!float.IsFinite(value)) {
            return;
        }

        YRot = value;
        Yaw = Angle.FromDegrees(value);
    }

    /// <summary><c>setXRot</c>: Java's float remainder, then clamped to straight up or down.</summary>
    protected void SetXRot(float value) {
        if (!float.IsFinite(value)) {
            return;
        }

        XRot = Math.Clamp(value % 360.0f, -90.0f, 90.0f);
        Pitch = Angle.FromDegrees(XRot);
    }

    public void SetRotation(float yRot, float xRot) {
        SetYRot(yRot);
        SetXRot(xRot);
    }

    /// <summary>
    /// Vanilla's <c>needsSync</c>: send the position and velocity at the end of this tick whatever the
    /// update interval says. A shot, a hit and a push set it.
    /// </summary>
    public bool NeedsSync { get; set; }

    /// <summary>The server tick the projectile entered its world on. It is not ticked until the next one.</summary>
    internal ulong SpawnTick { get; set; }

    #endregion

    /// <summary>
    /// Vanilla's <c>firstTick</c>, true until the first <c>baseTick</c> has run. Throwables read it for
    /// the bubble column they spawned in.
    /// </summary>
    protected bool FirstTick { get; private set; } = true;

    /// <summary>
    /// <c>wasTouchingWater</c> as the last <c>baseTick</c> left it. <c>isInWater</c> reads this rather than
    /// the level, so a projectile entering water feels it a tick late, as vanilla's does.
    /// </summary>
    public bool InWater { get; protected set; }

    /// <summary>Not a living entity's tick: projectiles are run by <see cref="ProjectileTick"/>.</summary>
    protected override void Tick() { }

    /// <summary>
    /// One tick of the projectile, vanilla's <c>tick</c> for its class. The tick count goes up first, as
    /// <c>ServerLevel.tickNonPassenger</c> does it before calling <c>tick</c>.
    /// </summary>
    public void RunTick(IProjectileLevel level) {
        TickCount++;
        LastTickPosition = Position;
        ProjectileTick(level);
    }

    protected abstract void ProjectileTick(IProjectileLevel level);

    /// <summary>
    /// <c>Projectile.tick</c>, which a subclass calls where it calls <c>super.tick()</c>: the left owner
    /// check and then <c>Entity.tick</c>, which is <see cref="BaseTick"/>.
    /// </summary>
    protected void ProjectileBaseTick(IProjectileLevel level) {
        if (!HasBeenShot) {
            HasBeenShot = true;
        }

        CheckLeftOwner(level);
        BaseTick(level);
        _leftOwnerChecked = false;
    }

    /// <summary>
    /// The parts of <c>Entity.baseTick</c> a projectile needs: whether it is in water, and falling out of
    /// the world. Fire counting down is <c>LavaDamageFeature</c>'s, which runs it for every entity.
    /// </summary>
    protected virtual void BaseTick(IProjectileLevel level) {
        InWater = level.IsInWater(this);
        FirstTick = false;

        if (World is { } world && Position.Y < world.MinY - 64) {
            Discard();
        }
    }

    /// <summary><c>checkLeftOwner</c>, at most once a tick.</summary>
    protected void CheckLeftOwner(IProjectileLevel level) {
        if (!LeftOwner && !_leftOwnerChecked) {
            LeftOwner = IsOutsideOwnerCollisionRange();
            _leftOwnerChecked = true;
        }
    }

    /// <summary>
    /// <c>isOutsideOwnerCollisionRange</c>: the box swept by this tick's velocity, grown by a block, no
    /// longer touches the owner. Nothing rides anything here, so the owner's vehicle and passengers are
    /// the owner alone.
    /// </summary>
    private bool IsOutsideOwnerCollisionRange() {
        if (Owner is not { } owner) {
            return true;
        }

        Minecraft.Physics.Box swept = ProjectileUtil.BoxOf(this).ExpandTowards(Velocity).Inflate(1.0);
        return !(CanBePicked(owner) && swept.Intersects(ProjectileUtil.BoxOf(owner)));
    }

    /// <summary>
    /// <c>EntitySelector.CAN_BE_PICKED</c>, not a spectator and <c>isPickable</c>. Of what lives here only
    /// a living entity is pickable.
    /// </summary>
    public static bool CanBePicked(Entity entity) {
        return entity is LivingEntity && entity is not Player { GameMode: GameMode.Spectator };
    }

    /// <summary><c>Entity.canBeHitByProjectile</c>: alive and pickable.</summary>
    public static bool CanBeHitByProjectile(Entity entity) {
        return entity is LivingEntity { IsAlive: true } && CanBePicked(entity);
    }

    #region shooting

    /// <summary>
    /// <c>getMovementToShoot</c>: the direction normalised, knocked off line by three triangle draws of
    /// <c>0.0172275 * uncertainty</c>, then scaled. The draws come from the projectile's own random.
    /// </summary>
    public Vec3<double> GetMovementToShoot(double xd, double yd, double zd, float pow, float uncertainty) {
        Vec3<double> dir = Normalize(xd, yd, zd);
        double spread = 0.0172275 * uncertainty;
        double x = dir.X + Random.Triangle(0.0, spread);
        double y = dir.Y + Random.Triangle(0.0, spread);
        double z = dir.Z + Random.Triangle(0.0, spread);
        return new Vec3<double>(x * pow, y * pow, z * pow);
    }

    /// <summary><c>shoot</c>: the velocity from <see cref="GetMovementToShoot"/>, and the rotation it points along.</summary>
    public virtual void Shoot(double xd, double yd, double zd, float pow, float uncertainty) {
        Vec3<double> movement = GetMovementToShoot(xd, yd, zd, pow, uncertainty);
        Velocity = movement;
        NeedsSync = true;
        double sd = Math.Sqrt(movement.X * movement.X + movement.Z * movement.Z);
        SetYRot((float)(Mth.Atan2(movement.X, movement.Z) * Mth.RadToDeg));
        SetXRot((float)(Mth.Atan2(movement.Y, sd) * Mth.RadToDeg));
    }

    /// <summary>
    /// <c>shootFromRotation</c>: along the shooter's look, with the shooter's own movement added. Its
    /// vertical movement only counts while it is in the air, so a player jumping as they release throws
    /// higher. <paramref name="sourceMovement"/> is vanilla's <c>getKnownMovement</c>, which for a player is
    /// what their client last reported rather than anything the server simulated.
    /// </summary>
    public void ShootFromRotation(float xRot, float yRot, float yOffset, float pow, float uncertainty,
        Vec3<double> sourceMovement, bool sourceOnGround) {
        const float radians = (float)(Math.PI / 180.0);
        float xd = -Mth.Sin(yRot * radians) * Mth.Cos(xRot * radians);
        float yd = -Mth.Sin((xRot + yOffset) * radians);
        float zd = Mth.Cos(yRot * radians) * Mth.Cos(xRot * radians);
        Shoot(xd, yd, zd, pow, uncertainty);
        Velocity = new Vec3<double>(Velocity.X + sourceMovement.X,
            Velocity.Y + (sourceOnGround ? 0.0 : sourceMovement.Y), Velocity.Z + sourceMovement.Z);
    }

    /// <summary><c>Vec3.normalize</c>, whose threshold is a float literal widened.</summary>
    protected static Vec3<double> Normalize(double x, double y, double z) {
        double length = Math.Sqrt(x * x + y * y + z * z);
        return length < 1.0E-5f ? Vec3<double>.Zero : new Vec3<double>(x / length, y / length, z / length);
    }

    #endregion

    #region hitting

    /// <summary>
    /// <c>hitTargetOrDeflectSelf</c> without the deflection: nothing here deflects projectiles (a breeze
    /// and the <c>minecraft:deflects_projectiles</c> types are not ported), and a block hit on air is
    /// dropped as vanilla drops it.
    /// </summary>
    protected bool HitTargetOrDeflectSelf(IProjectileLevel level, HitResult hit) {
        if (hit is BlockHitResult block && level.BlockAt(block.BlockPos).Air) {
            return false;
        }

        OnHit(level, hit);
        return false;
    }

    /// <summary><c>onHit</c>: to <see cref="OnHitEntity"/> or <see cref="OnHitBlock"/>.</summary>
    protected virtual void OnHit(IProjectileLevel level, HitResult hit) {
        switch (hit) {
            case EntityHitResult entity:
                OnHitEntity(level, entity);
                break;
            case BlockHitResult { Miss: false } block:
                OnHitBlock(level, block);
                break;
        }
    }

    protected virtual void OnHitEntity(IProjectileLevel level, EntityHitResult hit) { }

    /// <summary>
    /// <c>onHitBlock</c>, whose base calls the block's <c>onProjectileHit</c>. No block reacts to a
    /// projectile here yet (targets, bells, chorus flowers, pointed dripstone and the rest are not
    /// ported), so it is empty.
    /// </summary>
    protected virtual void OnHitBlock(IProjectileLevel level, BlockHitResult hit) { }

    /// <summary>
    /// <c>canHitEntity</c>: something a projectile can hit, and not the owner until the projectile has
    /// left it.
    /// </summary>
    protected virtual bool CanHitEntity(Entity entity) {
        if (!CanBeHitByProjectile(entity)) {
            return false;
        }

        Entity? owner = Owner;
        return owner == null || LeftOwner || owner != entity;
    }

    /// <summary>
    /// <c>LivingEntity.dealDefaultKnockback</c> for a hit this projectile dealt. Vanilla runs it inside
    /// <c>hurtServer</c> for every hit that is not in <c>minecraft:no_knockback</c>; the framework's
    /// <c>Damage</c> does not knock back at all, so a projectile does it after a hit lands whole, from its
    /// own velocity as <c>calculateHorizontalHurtKnockbackDirection</c> answers.
    /// </summary>
    protected void DealDefaultKnockback(LivingEntity target, DamageSource source) {
        if (target.World is not { } world || source.IsIn(world.Server.Registry, DamageTypeTags.NoKnockback)) {
            return;
        }

        target.Knockback(0.4f, -Velocity.X, -Velocity.Z);
    }

    #endregion

    /// <summary><c>discard</c>.</summary>
    public void Discard() {
        _discarded = true;
        Despawn();
    }

    private bool _discarded;
    private bool _entered;

    /// <summary>
    /// <c>isRemoved</c>: discarded, or taken out of the world it was in. A projectile that was never in a
    /// world is not removed, which is what lets one be ticked against a scene outside a world.
    /// </summary>
    public bool IsRemoved => _discarded || _entered && World == null;

    /// <summary><c>Entity.playSound</c>: heard by everyone who can see the projectile.</summary>
    protected void PlaySound(ISoundType sound, float volume, float pitch) {
        SendToViewers(new ClientBoundSoundEffectPacket(sound, SoundCategory.Neutral, Position, volume, pitch,
            System.Random.Shared.NextInt64()));
    }

    /// <summary>
    /// <c>ClientboundAddEntityPacket</c> built the way <c>Projectile.getAddEntityPacket</c> builds it: the
    /// owner's id as the data, and the velocity, which the client starts simulating from at once.
    /// </summary>
    public override MinecraftPacket[] GenerateSpawnEntityPackets() {
        return [
            new ClientBoundSpawnEntityPacket {
                EntityType = Type,
                Uuid = Uuid,
                Id = NetId,
                Position = Position,
                Pitch = Angle.FromByte(ProjectileTracker.PackDegrees(XRot)),
                Yaw = Angle.FromByte(ProjectileTracker.PackDegrees(YRot)),
                HeadYaw = Angle.Zero,
                Data = Owner?.NetId ?? 0,
                Velocity = Velocity
            },
            new ClientBoundSetEntityMetadataPacket {
                EntityId = NetId,
                Meta = Meta
            }
        ];
    }

    protected override void AfterEnteringWorld(World world) {
        base.AfterEnteringWorld(world);
        _entered = true;
        SpawnTick = world.Server.CurrentTick;
        Tracker.Reset();
    }
}
