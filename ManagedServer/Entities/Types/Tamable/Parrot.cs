using ManagedServer.Ai.Control;
using ManagedServer.Ai.Goals.Impl;
using ManagedServer.Ai.Navigation;
using ManagedServer.Damage;
using ManagedServer.Entities.Types.Animals;
using ManagedServer.Viewables;
using ManagedServer.Worlds;
using Minecraft.Data.Entities;
using Minecraft.Data.Generated;
using Minecraft.Data.Sounds;
using Minecraft.Physics;
using Minecraft.Schemas;
using Minecraft.Schemas.Entities.Meta.Types;
using Minecraft.Schemas.Items;
using Minecraft.Schemas.Vec;

namespace ManagedServer.Entities.Types.Tamable;

/// <summary>
/// Vanilla's <c>Parrot</c>, without the shoulder riding (a player here has no shoulder entity data) and
/// without dancing (nothing reports a jukebox playing). It flies through a flying move control and
/// navigation, cannot breed, and imitates nearby mobs on the level's random.
/// </summary>
public class Parrot : TamableAnimal {
    public enum ParrotVariant {
        RedBlue = 0,
        Blue = 1,
        Green = 2,
        YellowBlue = 3,
        Gray = 4
    }

    private float _flapping = 1.0f;

    public Parrot(IEntityType? type = null) : base(type ?? EntityType.Parrot, new ParrotMeta(ParrotVariant: 0) {
        TameFlags = 0, Owner = Optional<Guid>.Empty
    }) {
        SetPathfindingMalus(PathType.FireInNeighbor, -1.0f);
        SetPathfindingMalus(PathType.Fire, -1.0f);
        SetPathfindingMalus(PathType.Cocoa, -1.0f);
    }

    public ParrotVariant Variant {
        get => (ParrotVariant)Math.Clamp(((ParrotMeta)Meta).ParrotVariant ?? 0, 0, 4);
        set => Meta = (ParrotMeta)Meta with { ParrotVariant = (int)value };
    }

    public override bool CanBeABaby => false;

    public bool IsFlying => !OnGround;

    protected override bool CanFlyToOwner => true;

    public override bool IsFood(ItemStack stack) => false;

    public override bool CanMate(Animal partner) => false;

    public override AgeableMob? GetBreedOffspring(World world, AgeableMob partner) => null;

    protected override MoveControl CreateMoveControl() {
        return new FlyingMoveControl(this, 10, false);
    }

    protected override PathNavigation CreateNavigation(World world) {
        FlyingPathNavigation navigation = new(this, world) {
            CanOpenDoors = false,
            CanFloat = true
        };
        return navigation;
    }

    /// <summary><c>Parrot.hurtServer</c> stands it up; here once the invulnerable window lets the hit through.</summary>
    protected override void ActuallyHurt(World world, DamageSource source) {
        OrderedToSit = false;
        base.ActuallyHurt(world, source);
    }

    /// <summary><c>Parrot.finalizeSpawn</c>: a variant from the level's random before the rest.</summary>
    public override void FinalizeSpawn(World world) {
        Variant = (ParrotVariant)world.Random.NextInt(5);
        base.FinalizeSpawn(world);
    }

    /// <summary>The head of <c>Parrot.aiStep</c>: one tick in four hundred of the level's random, imitate.</summary>
    public override void AiStepHead(World world) {
        base.AiStepHead(world);
        if (world.Random.NextInt(400) == 0) {
            ImitateNearbyMobs(world, this);
        }
    }

    /// <summary><c>calculateFlapping</c>'s one effect on the server: a falling parrot falls at six tenths.</summary>
    public override void AiStepTail(World world) {
        base.AiStepTail(world);
        if (!OnGround && _flapping < 1.0f) {
            _flapping = 1.0f;
        }

        _flapping *= 0.9f;
        if (!OnGround && Velocity.Y < 0.0) {
            Velocity = new Vec3<double>(Velocity.X, Velocity.Y * 0.6, Velocity.Z);
        }
    }

    /// <summary>
    /// <c>Parrot.imitateNearbyMobs</c>: half the time, a random mob within twenty that a parrot can imitate
    /// is chosen and its sound played at the parrot, all on the level's random.
    /// </summary>
    public static bool ImitateNearbyMobs(World world, LivingEntity entity) {
        RandomSource random = world.Random;
        if (!entity.IsAlive || entity.Meta.Silent == true || random.NextInt(2) != 0 || entity.Manager == null) {
            return false;
        }

        Box box = new Box(entity.BoundingBox).Translate(entity.Position).Inflate(20.0);
        Entity[] mobs = entity.Manager.GetEntitiesInBox(box, e => e is Mob && ImitatedSound(world, e.Type) != null);
        if (mobs.Length == 0) {
            return false;
        }

        Entity mob = mobs[random.NextInt(mobs.Length)];
        if (mob.Meta.Silent == true) {
            return false;
        }

        float pitch = (random.NextFloat() - random.NextFloat()) * 0.2f + 1.0f;
        foreach (Player viewer in world.Players) {
            viewer.PlaySound(ImitatedSound(world, mob.Type)!, entity.Position, Minecraft.Schemas.Sound.SoundCategory.Neutral, 0.7f, pitch);
        }

        return true;
    }

    /// <summary><c>MOB_SOUND_MAP</c>: a cave spider imitates as a spider, which is why this is a table.</summary>
    public static readonly IReadOnlyDictionary<Identifier, ISoundType> MobSounds = new Dictionary<Identifier, ISoundType> {
        [EntityType.Blaze.Identifier] = SoundType.ParrotImitateBlaze,
        [EntityType.Bogged.Identifier] = SoundType.ParrotImitateBogged,
        [EntityType.Breeze.Identifier] = SoundType.ParrotImitateBreeze,
        [EntityType.CamelHusk.Identifier] = SoundType.ParrotImitateCamelHusk,
        [EntityType.CaveSpider.Identifier] = SoundType.ParrotImitateSpider,
        [EntityType.Creaking.Identifier] = SoundType.ParrotImitateCreaking,
        [EntityType.Creeper.Identifier] = SoundType.ParrotImitateCreeper,
        [EntityType.Drowned.Identifier] = SoundType.ParrotImitateDrowned,
        [EntityType.ElderGuardian.Identifier] = SoundType.ParrotImitateElderGuardian,
        [EntityType.EnderDragon.Identifier] = SoundType.ParrotImitateEnderDragon,
        [EntityType.Endermite.Identifier] = SoundType.ParrotImitateEndermite,
        [EntityType.Evoker.Identifier] = SoundType.ParrotImitateEvoker,
        [EntityType.Ghast.Identifier] = SoundType.ParrotImitateGhast,
        [EntityType.Guardian.Identifier] = SoundType.ParrotImitateGuardian,
        [EntityType.Hoglin.Identifier] = SoundType.ParrotImitateHoglin,
        [EntityType.Husk.Identifier] = SoundType.ParrotImitateHusk,
        [EntityType.Illusioner.Identifier] = SoundType.ParrotImitateIllusioner,
        [EntityType.MagmaCube.Identifier] = SoundType.ParrotImitateMagmaCube,
        [EntityType.Parched.Identifier] = SoundType.ParrotImitateParched,
        [EntityType.Phantom.Identifier] = SoundType.ParrotImitatePhantom,
        [EntityType.Piglin.Identifier] = SoundType.ParrotImitatePiglin,
        [EntityType.PiglinBrute.Identifier] = SoundType.ParrotImitatePiglinBrute,
        [EntityType.Pillager.Identifier] = SoundType.ParrotImitatePillager,
        [EntityType.Ravager.Identifier] = SoundType.ParrotImitateRavager,
        [EntityType.Shulker.Identifier] = SoundType.ParrotImitateShulker,
        [EntityType.Silverfish.Identifier] = SoundType.ParrotImitateSilverfish,
        [EntityType.Skeleton.Identifier] = SoundType.ParrotImitateSkeleton,
        [EntityType.Slime.Identifier] = SoundType.ParrotImitateSlime,
        [EntityType.Spider.Identifier] = SoundType.ParrotImitateSpider,
        [EntityType.Stray.Identifier] = SoundType.ParrotImitateStray,
        [EntityType.Vex.Identifier] = SoundType.ParrotImitateVex,
        [EntityType.Vindicator.Identifier] = SoundType.ParrotImitateVindicator,
        [EntityType.Warden.Identifier] = SoundType.ParrotImitateWarden,
        [EntityType.Witch.Identifier] = SoundType.ParrotImitateWitch,
        [EntityType.Wither.Identifier] = SoundType.ParrotImitateWither,
        [EntityType.WitherSkeleton.Identifier] = SoundType.ParrotImitateWitherSkeleton,
        [EntityType.Zoglin.Identifier] = SoundType.ParrotImitateZoglin,
        [EntityType.Zombie.Identifier] = SoundType.ParrotImitateZombie,
        [EntityType.ZombieHorse.Identifier] = SoundType.ParrotImitateZombieHorse,
        [EntityType.ZombieNautilus.Identifier] = SoundType.ParrotImitateZombieNautilus,
        [EntityType.ZombieVillager.Identifier] = SoundType.ParrotImitateZombieVillager,
    };

    public static ISoundType? ImitatedSound(World world, IEntityType type) {
        return MobSounds.GetValueOrDefault(type.Identifier);
    }

    /// <summary><c>Parrot.ParrotWanderGoal</c>: in water head for land; otherwise mostly perch on a tree.</summary>
    public class WanderGoal(Parrot parrot, double speedModifier) : WaterAvoidingRandomFlyingGoal(parrot, speedModifier) {
        protected override Vec3<double>? GetPosition() {
            Vec3<double>? pos = null;
            if (Mob.IsInWater) {
                pos = Ai.Util.LandRandomPos.GetPos(Mob, 15, 15);
            }

            if (Mob.Random.NextFloat() >= ProbabilityValue) {
                pos = TreePos();
            }

            return pos ?? base.GetPosition();
        }

        /// <summary>
        /// <c>getTreePos</c>: the first empty block with an empty block above and leaves or a log below, in a
        /// seven by thirteen by seven box, x fastest, then y, then z, as <c>BlockPos.betweenClosed</c> walks.
        /// </summary>
        private Vec3<double>? TreePos() {
            World world = Mob.World!;
            Vec3<int> mobPos = Mob.Position.ToBlockPos();
            int minX = Mth.Floor(Mob.Position.X - 3.0), minY = Mth.Floor(Mob.Position.Y - 6.0), minZ = Mth.Floor(Mob.Position.Z - 3.0);
            int maxX = Mth.Floor(Mob.Position.X + 3.0), maxY = Mth.Floor(Mob.Position.Y + 6.0), maxZ = Mth.Floor(Mob.Position.Z + 3.0);
            for (int z = minZ; z <= maxZ; z++) {
                for (int y = minY; y <= maxY; y++) {
                    for (int x = minX; x <= maxX; x++) {
                        Vec3<int> pos = new(x, y, z);
                        if (pos.Equals(mobPos)) {
                            continue;
                        }

                        Identifier below = world.GetBlockOr(new Vec3<int>(x, y - 1, z), Block.Air).Identifier;
                        bool canSitOn = BlockClasses.Is(below, BlockClass.LeavesBlock)
                                        || world.Server.Registry.Blocks.Tags.Contains(world.Server.Registry, LogsTag, below);
                        if (canSitOn && world.GetBlockOr(pos, Block.Air).Air && world.GetBlockOr(new Vec3<int>(x, y + 1, z), Block.Air).Air) {
                            return new Vec3<double>(x + 0.5, y, z + 0.5);
                        }
                    }
                }
            }

            return null;
        }

        private static readonly Identifier LogsTag = "minecraft:logs";
    }
}
