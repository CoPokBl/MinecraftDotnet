using Minecraft.Data.Components;
using Minecraft.Data.Entities;
using Minecraft.Data.Generated;
using Minecraft.Data.Particles;
using Minecraft.Packets.Play.ClientBound;
using ManagedServer.Worlds;
using Minecraft.Schemas;
using Minecraft.Schemas.Entities.Attributes;
using Minecraft.Schemas.Entities.Meta.Types;
using Minecraft.Schemas.Shapes;
using Minecraft.Schemas.Vec;
using Attribute = Minecraft.Data.Generated.Attribute;

namespace ManagedServer.Entities.Types.Animals;

/// <summary>
/// A mob that is born small and grows up, vanilla's <c>AgeableMob</c>. <see cref="Age"/> is negative
/// while a baby and counts up to zero; positive is an adult's breeding cooldown counting down.
/// <p/>
/// The state is core, so a baby is describable whatever is registered; <b>nothing here ticks</b>.
/// <c>MobAgeingFeature</c> runs <see cref="TickAge"/>, the tail of <c>AgeableMob.aiStep</c>, and a
/// server without it has babies that stay babies.
/// </summary>
public class AgeableMob : Mob {
    /// <summary><c>AgeableMob.BABY_START_AGE</c>: twenty minutes of growing.</summary>
    public const int BabyStartAge = -24000;

    /// <summary><c>Animal.PARENT_AGE_AFTER_BREEDING</c>, the five minute cooldown both parents get.</summary>
    public const int ParentAgeAfterBreeding = 6000;

    private int _age;

    public AgeableMob(IEntityType type, AgeableMobMeta? meta = null) : base(type, meta ?? new AgeableMobMeta()) {
        // LivingEntity's constructor ends in setHealth(getMaxHealth()), so a cow starts on ten.
        Health = (float)GetAttributeValue(Attribute.MaxHealth);
    }

    /// <summary>
    /// <c>getAge</c>/<c>setAge</c>. Crossing zero in either direction is what flips the client's baby
    /// flag and the bounding box; a write that stays on one side changes neither.
    /// </summary>
    public int Age {
        get => _age;
        set {
            int old = _age;
            _age = value;

            if ((old < 0 && value >= 0) || (old >= 0 && value < 0)) {
                Meta = (AgeableMobMeta)Meta with { Baby = value < 0 };
                AgeBoundaryReached();
            }
        }
    }

    /// <summary>Growth a player bought with food, vanilla's <c>forcedAge</c>, handed back when the baby grows up.</summary>
    public int ForcedAge { get; set; }

    /// <summary>Ticks of the happy villager particles feeding a baby shows, vanilla's <c>forcedAgeTimer</c>.</summary>
    public int ForcedAgeTimer { get; set; }

    /// <summary>
    /// <c>isAgeLocked</c>, the golden dandelion's lock. Kept because it is synched entity data and
    /// saved state; nothing here applies a dandelion.
    /// </summary>
    public bool AgeLocked {
        get => ((AgeableMobMeta)Meta).AgeLocked ?? false;
        set => Meta = (AgeableMobMeta)Meta with { AgeLocked = value };
    }

    /// <summary><c>canBeABaby</c>.</summary>
    public virtual bool CanBeABaby => true;

    /// <summary><c>getBabyStartAge</c>.</summary>
    protected virtual int BabyStartAgeValue => BabyStartAge;

    public bool IsBaby {
        get => CanBeABaby && Age < 0;
        set {
            if (CanBeABaby) {
                Age = value ? BabyStartAgeValue : 0;
            }
        }
    }

    /// <summary><c>canAgeUp</c>.</summary>
    public bool CanAgeUp => IsBaby && !AgeLocked;

    /// <summary><c>canBreed</c>, false unless a subclass says otherwise.</summary>
    public virtual bool CanBreed => false;

    /// <summary>
    /// <c>ageUp(int, boolean)</c>. The decompiler names both locals <c>age</c>; the delta is the new age
    /// less the old one, so a forced feed banks exactly what it moved.
    /// </summary>
    public void AgeUp(int seconds, bool forced = false) {
        int oldAge = Age;
        int age = oldAge + seconds * 20;
        if (age > 0) {
            age = 0;
        }

        int delta = age - oldAge;
        Age = age;

        if (forced) {
            ForcedAge += delta;
            if (ForcedAgeTimer == 0) {
                ForcedAgeTimer = 40;
            }
        }

        if (Age == 0) {
            Age = ForcedAge;
        }
    }

    /// <summary><c>getSpeedUpSecondsWhenFeeding</c>: a tenth of what is left, in whole seconds.</summary>
    public static int SpeedUpSecondsWhenFeeding(int ticksUntilAdult) {
        return (int)(ticksUntilAdult / 20 * 0.1f);
    }

    /// <summary>
    /// The tail of <c>AgeableMob.aiStep</c>: the feeding particles, then a baby grows and an adult's
    /// cooldown runs down. Called by <c>MobAgeingFeature</c>.
    /// </summary>
    public void TickAge() {
        if (ForcedAgeTimer > 0) {
            if (ForcedAgeTimer % 4 == 0) {
                SendParticle(Particle.HappyVillager, RandomX(1.0), RandomY() + 0.5, RandomZ(1.0));
            }

            ForcedAgeTimer--;
        }

        if (!IsAlive) {
            return;
        }

        int age = Age;
        if (CanAgeUp) {
            Age = ++age;
        }
        else if (age > 0) {
            Age = --age;
        }
    }

    /// <summary>
    /// <c>ageBoundaryReached</c> and <c>refreshDimensions</c>: the box follows the age. Vanilla's dismount
    /// from a boat that no longer fits is left out, since nothing rides anything here.
    /// </summary>
    protected virtual void AgeBoundaryReached() {
        BoundingBox = new Aabb(new Vec3<double>(BbWidth * -0.5, 0.0, BbWidth * -0.5),
            new Vec3<double>(BbWidth, BbHeight, BbWidth));
    }

    /// <summary>
    /// <c>getDefaultDimensions</c>: a baby is the type's box scaled by <c>getAgeScale</c>'s half unless
    /// the subclass names its own.
    /// </summary>
    protected virtual (float Width, float Height) BabyDimensions => ((float)Type.Width * 0.5f, (float)Type.Height * 0.5f);

    public override float BbWidth => IsBaby ? BabyDimensions.Width : base.BbWidth;
    public override float BbHeight => IsBaby ? BabyDimensions.Height : base.BbHeight;

    /// <summary>
    /// <c>AgeableMob.finalizeSpawn</c> for a single spawn: its baby chance never fires for the first of a
    /// group, so this is <c>Mob</c>'s part alone.
    /// </summary>
    public override void FinalizeSpawn(World world) {
        base.FinalizeSpawn(world);
    }

    /// <summary>
    /// <c>Entity.get(DataComponentType)</c>: what this entity exposes as a data component, for a loot
    /// table's component match. Nothing, unless a subclass has a variant or a colour to give.
    /// </summary>
    public virtual object? GetComponent(IDataComponent component) {
        return null;
    }

    /// <summary><c>Entity.getRandomX</c>.</summary>
    public double RandomX(double spread) {
        return Position.X + BbWidth * (2.0 * Random.NextDouble() - 1.0) * spread;
    }

    /// <summary><c>Entity.getRandomY()</c>.</summary>
    public double RandomY() {
        return Position.Y + BbHeight * Random.NextDouble();
    }

    /// <summary><c>Entity.getRandomZ</c>.</summary>
    public double RandomZ(double spread) {
        return Position.Z + BbWidth * (2.0 * Random.NextDouble() - 1.0) * spread;
    }

    /// <summary><c>ServerLevel.sendParticles</c> with a count of one and no spread.</summary>
    public void SendParticle(IParticle particle, double x, double y, double z) {
        SendToViewers(new ClientBoundParticlePacket {
            Particle = particle,
            Position = new Vec3<double>(x, y, z),
            Offset = Vec3<float>.Zero,
            MaxSpeed = Vec3<float>.Zero,
            ParticleCount = 1,
            LongDistance = false,
            AlwaysVisible = false
        });
    }
}
