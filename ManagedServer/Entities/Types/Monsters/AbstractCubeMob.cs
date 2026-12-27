using ManagedServer.Ai.Control;
using ManagedServer.Entities.Types.Animals;
using ManagedServer.Fluids;
using ManagedServer.Viewables;
using ManagedServer.Worlds;
using Minecraft.Data.Entities;
using Minecraft.Data.Generated;
using Minecraft.Data.Sounds;
using Minecraft.Fluids;
using Minecraft.Schemas;
using Minecraft.Schemas.Entities.Meta.Types;
using Minecraft.Schemas.Shapes;
using Minecraft.Schemas.Sound;
using Minecraft.Schemas.Vec;
using Attribute = Minecraft.Data.Generated.Attribute;

namespace ManagedServer.Entities.Types.Monsters;

/// <summary>
/// Vanilla's <c>AbstractCubeMob</c>, the slime and the magma cube. Since 26.3 it is an
/// <see cref="AgeableMob"/> that cannot be a baby. The size is the synched field everything else is
/// worked out from: the box, the health, the speed, the damage and the experience.
/// <p/>
/// What a cube does on its own is in its move control, which jumps rather than walks. Splitting on
/// death is <c>SlimeSplitFeature</c> and contact damage is <c>CubeMobContactDamageFeature</c>.
/// </summary>
/// <remarks>
/// The eye height everything here reads is the type's, unscaled, as it is for every entity in this
/// framework; vanilla scales it with the size, so a big slime's sight line starts lower than it should.
/// </remarks>
public abstract class AbstractCubeMob : AgeableMob {
    public const int MinSize = 1;
    public const int MaxSize = 127;

    /// <summary><c>MAX_NATURAL_SIZE</c>.</summary>
    public const int MaxNaturalSize = 4;

    private bool _wasOnGround;

    protected AbstractCubeMob(IEntityType type) : base(type, new CubeMobMeta(Size: 1)) {
        RefreshDimensions();
    }

    protected override MoveControl CreateMoveControl() {
        return new CubeMobMoveControl(this);
    }

    public override bool CanBeABaby => false;

    public override float MaxHeadXRot => 0.0f;

    /// <summary><c>getSize</c>.</summary>
    public int Size => ((CubeMobMeta)Meta).Size ?? 1;

    /// <summary><c>isTiny</c>.</summary>
    public bool IsTiny => Size <= 1;

    /// <summary>
    /// <c>setSize</c>: clamped to [1, 127], then the box, the maximum health and the movement speed, and
    /// the health topped up when <paramref name="updateHealth"/>. A subclass sets its damage on top.
    /// </summary>
    public virtual void SetSize(int size, bool updateHealth) {
        int actualSize = Math.Clamp(size, MinSize, MaxSize);
        bool changed = actualSize != Size;
        Meta = (CubeMobMeta)Meta with { Size = actualSize };
        RefreshDimensions();
        SetAttributeBaseValue(Attribute.MaxHealth, actualSize * actualSize);
        SetAttributeBaseValue(Attribute.MovementSpeed, 0.2f + 0.1f * actualSize);

        if (changed) {
            OnSizeSynced();
        }

        if (updateHealth) {
            Health = (float)GetAttributeValue(Attribute.MaxHealth);
        }
    }

    /// <summary>
    /// <c>onSyncedDataUpdated(ID_SIZE)</c>, which the server runs as well when the value changes: the body
    /// and yaw snap to the head. In water it also draws for a splash, and the splash itself is the
    /// client's.
    /// </summary>
    private void OnSizeSynced() {
        Yaw = HeadYaw;
        BodyYaw = HeadYaw;

        if (World is { } world && EntityFluids.IsIn(world, this, FluidKind.Water)) {
            Random.NextInt(20);
        }
    }

    /// <summary><c>getDefaultDimensions</c>: the type's box scaled by the size, in float.</summary>
    public override float BbWidth => (float)Type.Width * Size;

    public override float BbHeight => (float)Type.Height * Size;

    private void RefreshDimensions() {
        BoundingBox = new Aabb(new Vec3<double>(BbWidth * -0.5, 0.0, BbWidth * -0.5),
            new Vec3<double>(BbWidth, BbHeight, BbWidth));
    }

    protected override void AgeBoundaryReached() {
        RefreshDimensions();
    }

    /// <summary><c>getJumpDelay</c>: ten to twenty nine ticks.</summary>
    public virtual int JumpDelay() {
        return Random.NextInt(20) + 10;
    }

    /// <summary><c>canDealDamage</c>: anything bigger than the smallest, while its AI runs.</summary>
    public virtual bool CanDealDamage => !IsTiny && !NoAi;

    /// <summary><c>getAttackDamage</c>: the attribute, which <see cref="SetSize"/> keeps at the size.</summary>
    public virtual float AttackDamage => (float)GetAttributeValue(Attribute.AttackDamage);

    /// <summary><c>xpReward</c>, which <c>setSize</c> sets to the size.</summary>
    public override int BaseExperienceReward() {
        return Size;
    }

    /// <summary>
    /// <c>AbstractCubeMob.jumpFromGround</c>: the vertical velocity replaced by the jump power, with no
    /// sprint push and no keeping a faster rise.
    /// </summary>
    public override void JumpFromGround(float blockJumpFactor) {
        Velocity = Velocity.WithY(JumpPower(1.0f, blockJumpFactor));
    }

    #region sounds

    public abstract ISoundType JumpSound { get; }
    public abstract ISoundType SquishSound { get; }

    /// <summary><c>getSoundVolume</c>.</summary>
    public float SoundVolume => 0.4f * Size;

    /// <summary><c>getSoundPitch</c>: two draws.</summary>
    public float SoundPitch() {
        float adjuster = IsTiny ? 1.4f : 0.8f;
        return ((Random.NextFloat() - Random.NextFloat()) * 0.2f + 1.0f) * adjuster;
    }

    /// <summary><c>Entity.playSound</c> for everyone near, unless silent.</summary>
    public void PlayCubeSound(ISoundType sound, float volume, float pitch) {
        if (Meta.Silent != true && World is { } world) {
            world.PlaySound(sound, Position, SoundCategory.Hostile, volume, pitch);
        }
    }

    #endregion

    /// <summary>
    /// The server half of <c>AbstractCubeMob.tick</c> after <c>super.tick()</c>: landing draws for its
    /// splat of particles (which the client draws itself) and plays the squish. The draws are kept since
    /// they come off the same random the jump delay does.
    /// </summary>
    protected override void Tick() {
        base.Tick();
        if (World == null) {
            return;
        }

        if (OnGround && !_wasOnGround) {
            float size = BbWidth * 2.0f;
            for (int i = 0; i < size * 16.0f; i++) {
                Random.NextFloat();
                Random.NextFloat();
            }

            PlayCubeSound(SquishSound, SoundVolume, ((Random.NextFloat() - Random.NextFloat()) * 0.2f + 1.0f) / 0.8f);
        }

        _wasOnGround = OnGround;
    }

    /// <summary>Vanilla's <c>wasOnGround</c>, saved.</summary>
    public bool WasOnGround {
        get => _wasOnGround;
        set => _wasOnGround = value;
    }

    /// <summary>
    /// <c>setSpawnSize</c>, what <c>finalizeSpawn</c> picks: one, two or four, the larger more likely
    /// the higher the difficulty's special multiplier.
    /// </summary>
    public static int SpawnSize(RandomSource random, float specialMultiplier) {
        int sizeScale = random.NextInt(3);
        if (sizeScale < 2 && random.NextFloat() < 0.5f * specialMultiplier) {
            sizeScale++;
        }

        return 1 << sizeScale;
    }

    /// <summary>
    /// <c>finalizeSpawn</c> for a cube placed by an item or a command: <see cref="AgeableMob"/>'s, then a
    /// spawn size at a special multiplier of zero. <b>Divergence:</b> difficulty is not modelled, and zero
    /// is what normal difficulty's <c>DifficultyInstance</c> gives until a chunk has been lived in or the
    /// days have gone by.
    /// </summary>
    public override void FinalizeSpawn(World world) {
        base.FinalizeSpawn(world);
        SetSize(SpawnSize(world.Random, 0.0f), true);
    }

    /// <summary><c>getSplitCount</c>: two to four.</summary>
    public virtual int SplitCount() {
        return 2 + Random.NextInt(3);
    }

    /// <summary>A new cube of the same class and type, for a split.</summary>
    public abstract AbstractCubeMob CreateSplit();
}

/// <summary>Vanilla's <c>Slime</c>: the damage and the experience are the size.</summary>
public class Slime(IEntityType? type = null) : AbstractCubeMob(type ?? EntityType.Slime) {
    public override void SetSize(int size, bool updateHealth) {
        base.SetSize(size, updateHealth);
        SetAttributeBaseValue(Attribute.AttackDamage, Size);
    }

    public override ISoundType JumpSound => IsTiny ? SoundType.SlimeJumpSmall : SoundType.SlimeJump;
    public override ISoundType SquishSound => IsTiny ? SoundType.SlimeSquishSmall : SoundType.SlimeSquish;

    public override AbstractCubeMob CreateSplit() => new Slime(Type);
}

/// <summary>
/// Vanilla's <c>MagmaCube</c>: armour on top of the size, a jump four times as patient and a little
/// higher, and damage even at its smallest. It is lit by its own light and never burns.
/// </summary>
/// <remarks>
/// <c>jumpInLiquid</c>'s lava branch is <see cref="LavaJumpVelocity"/>; the travel step has no fluid
/// jump or fluid travel, so nothing reaches it yet.
/// </remarks>
public class MagmaCube(IEntityType? type = null) : AbstractCubeMob(type ?? EntityType.MagmaCube) {
    /// <summary>The armour is three a size, from the unclamped argument, as vanilla's is.</summary>
    public override void SetSize(int size, bool updateHealth) {
        base.SetSize(size, updateHealth);
        SetAttributeBaseValue(Attribute.AttackDamage, Size);
        SetAttributeBaseValue(Attribute.Armor, size * 3);
    }

    public override float LightLevelDependentMagicValue => 1.0f;

    public override int JumpDelay() => base.JumpDelay() * 4;

    public override bool CanDealDamage => !NoAi;

    public override float AttackDamage => base.AttackDamage + 2.0f;

    public override void JumpFromGround(float blockJumpFactor) {
        float sizeJumpBoostPower = Size * 0.1f;
        Velocity = Velocity.WithY(JumpPower(1.0f, blockJumpFactor) + sizeJumpBoostPower);
    }

    /// <summary><c>MagmaCube.jumpInLiquid(LAVA)</c>'s upward velocity, in float widened.</summary>
    public double LavaJumpVelocity => 0.22f + Size * 0.05f;

    public override ISoundType JumpSound => SoundType.MagmaCubeJump;
    public override ISoundType SquishSound => IsTiny ? SoundType.MagmaCubeSquishSmall : SoundType.MagmaCubeSquish;

    public override AbstractCubeMob CreateSplit() => new MagmaCube(Type);
}
