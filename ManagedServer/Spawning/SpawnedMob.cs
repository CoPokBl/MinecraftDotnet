using Minecraft.Data.Entities;
using Minecraft.Schemas;
using Minecraft.Schemas.Entities;
using Minecraft.Schemas.Entities.Attributes;
using Minecraft.Schemas.Items;
using Minecraft.Schemas.Vec;

namespace ManagedServer.Spawning;

/// <summary>
/// One mob a spawner placed, with everything its <c>finalizeSpawn</c> decided.
/// </summary>
/// <remarks>
/// Data rather than an entity, so the spawner has no opinion on which class a type is built as or what
/// keeps its colour or age: <c>ChunkGenerationSpawnFeature</c> makes the entity, and
/// <c>MobFinalizeSpawnEvent</c> is where a feature that models one of these fields reads it. A field
/// is null when the type's <c>finalizeSpawn</c> does not set it.
/// </remarks>
public sealed class SpawnedMob {
    public required IEntityType Type { get; init; }

    /// <summary>
    /// Where <c>snapTo</c> put it: for chunk generation the spawn column's corner pulled in from the
    /// chunk's edge, for natural spawning the column's centre.
    /// </summary>
    public required Vec3<double> Position { get; init; }

    public required float Yaw { get; init; }

    /// <summary>
    /// The entity's width and height once <c>finalizeSpawn</c> is done, which is what a mob spawned after it
    /// in the same tick is obstructed by: a cube scaled by its size, a baby of the zombie family or a piglin
    /// at 0.49 by 0.98, any other baby at half the type's, everything else the type's.
    /// </summary>
    public (float Width, float Height) Dimensions {
        get {
            float width = (float)Type.Width, height = (float)Type.Height;
            if (CubeSize is { } size) {
                return (width * size, height * size);
            }

            if (!Baby) {
                return (width, height);
            }

            Identifier id = Type.Identifier;
            if (Minecraft.Data.Generated.EntityClasses.Is(id, Minecraft.Data.Generated.EntityClass.Zombie)
                || id == Minecraft.Data.Generated.EntityType.Piglin.Identifier) {
                return (0.49f, 0.98f);
            }

            return (width * 0.5f, height * 0.5f);
        }
    }

    /// <summary>The entity's box at <see cref="Position"/>, from <see cref="Dimensions"/>.</summary>
    public Minecraft.Physics.Box BoundingBox {
        get {
            (float width, float height) = Dimensions;
            float half = width / 2.0f;
            return new Minecraft.Physics.Box(Position.X - half, Position.Y, Position.Z - half, Position.X + half, Position.Y + height, Position.Z + half);
        }
    }

    /// <summary><c>Entity.blockPosition</c>.</summary>
    public Vec3<int> BlockPosition => new((int)Math.Floor(Position.X), (int)Math.Floor(Position.Y), (int)Math.Floor(Position.Z));

    /// <summary><c>Mob.setLeftHanded</c>.</summary>
    public bool LeftHanded { get; set; }

    /// <summary>
    /// The amount of the <c>minecraft:random_spawn_bonus</c> modifier on <c>follow_range</c>, an
    /// <c>add_multiplied_base</c>.
    /// </summary>
    public double FollowRangeBonus { get; set; }

    /// <summary>Whether <c>AgeableMob.finalizeSpawn</c> made it a baby, at <see cref="BabyStartAge"/>.</summary>
    public bool Baby { get; set; }

    /// <summary><c>AgeableMob.getBabyStartAge</c>.</summary>
    public const int BabyStartAge = -24000;

    /// <summary>A registry variant: <c>cow_variant</c>, <c>pig_variant</c>, <c>chicken_variant</c>, <c>wolf_variant</c> or <c>frog_variant</c>.</summary>
    public Identifier? Variant { get; set; }

    /// <summary>The registry <see cref="Variant"/> is from, by its path.</summary>
    public string? VariantRegistry { get; set; }

    /// <summary>A sound variant, from the registry named in <see cref="SoundVariantRegistry"/>.</summary>
    public Identifier? SoundVariant { get; set; }

    public string? SoundVariantRegistry { get; set; }

    public DyeColor? SheepColor { get; set; }

    /// <summary>
    /// An enum variant's id as vanilla saves it: <c>RabbitType</c>, a horse's packed <c>Variant</c>
    /// (colour in the low byte, markings in the next), a llama's or a parrot's <c>Variant</c>.
    /// </summary>
    public int? VariantId { get; set; }

    /// <summary>A fox's <c>Type</c>, <c>red</c> or <c>snow</c>.</summary>
    public string? FoxType { get; set; }

    public int? LlamaStrength { get; set; }

    /// <summary>A panda's genes, by their serialised names.</summary>
    public string? MainGene { get; set; }

    public string? HiddenGene { get; set; }

    public bool? ScreamingGoat { get; set; }
    public bool? LeftHorn { get; set; }
    public bool? RightHorn { get; set; }

    /// <summary>Attribute base values <c>finalizeSpawn</c> rolled, by attribute id: a horse's three, a panda's.</summary>
    public Dictionary<Identifier, double> BaseAttributes { get; } = [];

    /// <summary>Brain memories it was given, by memory type, each a tick count: a goat's and a frog's cooldowns.</summary>
    public Dictionary<Identifier, int> Memories { get; } = [];

    /// <summary>What a fox is holding in its mouth, by item id.</summary>
    public Identifier? MainHandItem { get; set; }

    /// <summary>A turtle's home, its own block position.</summary>
    public Vec3<int>? HomePos { get; set; }

    /// <summary>What <c>finalizeSpawn</c> put in each slot, enchantments included.</summary>
    public Dictionary<EquipmentSlot, ItemStack> Equipment { get; } = [];

    /// <summary>
    /// Slots whose drop chance <c>finalizeSpawn</c> changed: zero for a Halloween pumpkin, two (a
    /// guaranteed drop that keeps its damage) for a drowned's shell and a patrol leader's banner.
    /// </summary>
    public Dictionary<EquipmentSlot, float> DropChances { get; } = [];

    /// <summary><c>Mob.setCanPickUpLoot</c>, where <c>finalizeSpawn</c> rolled it.</summary>
    public bool? CanPickUpLoot { get; set; }

    /// <summary><c>Zombie.setCanBreakDoors</c>.</summary>
    public bool? CanBreakDoors { get; set; }

    /// <summary>
    /// Attribute modifiers <c>finalizeSpawn</c> added beyond <see cref="FollowRangeBonus"/>: a zombie's
    /// knockback resistance, follow range and leader bonuses.
    /// </summary>
    public List<SpawnedModifier> Modifiers { get; } = [];

    /// <summary>Status effects it was given: a spider's, which last forever (a duration of -1).</summary>
    public List<SpawnedEffect> Effects { get; } = [];

    /// <summary>A slime's, magma cube's or sulfur cube's size: one, two or four. Vanilla saves one less as <c>Size</c>.</summary>
    public int? CubeSize { get; set; }

    /// <summary>A zombie villager's <c>VillagerData</c> type and profession, by registry id.</summary>
    public Identifier? VillagerType { get; set; }

    public Identifier? VillagerProfession { get; set; }

    /// <summary>A salmon's size, by its serialised name.</summary>
    public string? SalmonType { get; set; }

    /// <summary>A tropical fish's <c>isSchool</c>: false for the rare patterns, which stop their group.</summary>
    public bool? School { get; set; }

    /// <summary>The fish of its group whose school this one follows.</summary>
    public SpawnedMob? SchoolLeader { get; set; }

    /// <summary>
    /// <c>PatrollingMonster.patrolLeader</c>. A leader wears <c>Raid.getOminousBannerInstance</c> on its head,
    /// which is not built here: <see cref="DropChances"/> holds its head slot's chance of two.
    /// </summary>
    public bool? PatrolLeader { get; set; }

    /// <summary><c>Raider.setCanJoinRaid</c>: false only for a witch spawned naturally.</summary>
    public bool? CanJoinRaid { get; set; }

    /// <summary><c>PatrollingMonster.patrolling</c>.</summary>
    public bool? Patrolling { get; set; }

    /// <summary><c>Chicken.isChickenJockey</c>.</summary>
    public bool ChickenJockey { get; set; }

    /// <summary><c>Mob.setPersistenceRequired</c>, called by <c>finalizeSpawn</c>.</summary>
    public bool PersistenceRequired { get; set; }

    /// <summary>A mob made alongside this one that it rides.</summary>
    public SpawnedMob? Riding { get; set; }

    /// <summary>A mob already in the world that it rides: the chicken of a chicken jockey found nearby.</summary>
    public ISpawnEntity? RidingExisting { get; set; }

    /// <summary>
    /// Every other mob this one's <c>finalizeSpawn</c> made, in the order they were made: a jockey's
    /// chicken, a spider's skeleton, a husk's camel and its second rider. Each is put in the world with it.
    /// </summary>
    public List<SpawnedMob> Companions { get; } = [];
}

/// <summary>A permanent attribute modifier a spawn added.</summary>
public sealed record SpawnedModifier(Identifier Attribute, Identifier Id, double Amount, AttributeOperation Operation);

/// <summary>A status effect a spawn gave, by effect id, with a duration of -1 for forever.</summary>
public sealed record SpawnedEffect(Identifier Effect, int Duration, int Amplifier);
