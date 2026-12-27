using Minecraft.Data.Entities;
using Minecraft.Data.Items;
using Minecraft.Data.GameTests;
using Minecraft.Data.Generated;
using Minecraft.Physics;
using Minecraft.Schemas;
using Minecraft.Schemas.Entities;
using Minecraft.Schemas.Items;
using Minecraft.Schemas.Vec;
using Attribute = Minecraft.Data.Generated.Attribute;

namespace ManagedServer.Spawning;

/// <summary>
/// <c>finalizeSpawn</c> for the monsters, the water mobs and the bat: equipment and its enchantments by
/// local difficulty, babies and jockeys, a spider's effect, a slime's size, the zombies' attribute rolls.
/// </summary>
/// <remarks>
/// <b>Two randoms.</b> Most of it draws from the level random, in the order the class chain does; a
/// zombie's attribute rolls, a piglin's weapon and a salmon's size draw from the mob's own,
/// <see cref="Context.MobRandom"/>.
/// <p/>
/// <c>random.nextFloat() &lt; 0.05</c> and <c>&lt; 0.05F</c> are both in the jar and are not the same test:
/// the first widens the float and compares against the double, which is the tenth of a percent of cases
/// where they disagree. Each comparison here keeps the literal's type.
/// </remarks>
public static partial class MobFinalizers {
    /// <summary><c>DropChances.withGuaranteedDrop</c>'s chance, over one so the item keeps its damage.</summary>
    public const float GuaranteedDrop = 2.0f;

    /// <summary><c>Zombie.ZombieGroupData</c>.</summary>
    public class ZombieGroupData(bool isBaby, bool canSpawnJockey) : GroupData {
        public bool IsBaby => isBaby;
        public bool CanSpawnJockey => canSpawnJockey;
    }

    /// <summary><c>Husk.HuskGroupData</c>.</summary>
    private sealed class HuskGroupData(ZombieGroupData data) : ZombieGroupData(data.IsBaby, data.CanSpawnJockey) {
        public bool TriedToSpawnCamelHusk { get; set; }
    }

    /// <summary><c>Spider.SpiderEffectsGroupData</c>.</summary>
    private sealed class SpiderEffectsGroupData : GroupData {
        public Identifier? Effect { get; set; }
    }

    /// <summary><c>Axolotl.AxolotlGroupData</c>: two common variants, one picked per axolotl.</summary>
    private sealed class AxolotlGroupData(int[] types) : AgeableGroupData(false) {
        public int Variant(RandomSource random) => types[random.NextInt(types.Length)];
    }

    /// <summary><c>AbstractSchoolingFish.SchoolSpawnGroupData</c>.</summary>
    private class SchoolGroupData(SpawnedMob leader) : GroupData {
        public SpawnedMob Leader => leader;
    }

    /// <summary><c>TropicalFish.TropicalFishGroupData</c>.</summary>
    private sealed class TropicalFishGroupData(SpawnedMob leader, int variant) : SchoolGroupData(leader) {
        public int Variant => variant;
    }

    private static Dictionary<Identifier, Finalizer> WithHostile(Dictionary<Identifier, Finalizer> finalizers) {
        foreach (IEntityType type in new IEntityType[] {
                     EntityType.Creeper, EntityType.Enderman, EntityType.Blaze, EntityType.Ghast, EntityType.Guardian,
                     EntityType.ElderGuardian, EntityType.Bat, EntityType.Pufferfish, EntityType.Endermite,
                     EntityType.Silverfish, EntityType.Phantom, EntityType.Giant, EntityType.Breeze, EntityType.Creaking
                 }) {
            finalizers[type.Identifier] = Mob;
        }

        finalizers[EntityType.Zombie.Identifier] = (c, m, g) => Zombie.Finalize(c, m, g, ZombieKind.Zombie);
        finalizers[EntityType.ZombieVillager.Identifier] = ZombieVillager;
        finalizers[EntityType.ZombifiedPiglin.Identifier] = (c, m, g) => Zombie.Finalize(c, m, g, ZombieKind.ZombifiedPiglin);
        finalizers[EntityType.Husk.Identifier] = Husk;
        finalizers[EntityType.Drowned.Identifier] = Drowned;
        finalizers[EntityType.Skeleton.Identifier] = AbstractSkeleton;
        finalizers[EntityType.Stray.Identifier] = AbstractSkeleton;
        finalizers[EntityType.Bogged.Identifier] = AbstractSkeleton;
        finalizers[EntityType.Parched.Identifier] = AbstractSkeleton;
        finalizers[EntityType.WitherSkeleton.Identifier] = WitherSkeleton;
        finalizers[EntityType.Spider.Identifier] = Spider;
        finalizers[EntityType.CaveSpider.Identifier] = (_, _, g) => new Result(g, false);
        finalizers[EntityType.Slime.Identifier] = CubeMob;
        finalizers[EntityType.MagmaCube.Identifier] = CubeMob;
        finalizers[EntityType.SulfurCube.Identifier] = SulfurCube;
        finalizers[EntityType.Piglin.Identifier] = Piglin;
        finalizers[EntityType.Hoglin.Identifier] = Hoglin;
        finalizers[EntityType.Pillager.Identifier] = Pillager;
        finalizers[EntityType.Witch.Identifier] = (c, m, g) => Raider(c, m, g, canBeLeader: false);
        finalizers[EntityType.ZombieHorse.Identifier] = ZombieHorse;
        finalizers[EntityType.CamelHusk.Identifier] = Ageable;
        finalizers[EntityType.Ocelot.Identifier] = (c, m, g) => Ageable(c, m, g ?? new AgeableGroupData(1.0f));
        finalizers[EntityType.Dolphin.Identifier] = (c, m, g) => Ageable(c, m, g ?? new AgeableGroupData(0.1f));
        finalizers[EntityType.Squid.Identifier] = (c, m, g) => Ageable(c, m, g ?? new AgeableGroupData(0.05f));
        finalizers[EntityType.GlowSquid.Identifier] = (c, m, g) => Ageable(c, m, g ?? new AgeableGroupData(0.05f));
        finalizers[EntityType.Axolotl.Identifier] = Axolotl;
        finalizers[EntityType.Cod.Identifier] = SchoolingFish;
        finalizers[EntityType.Salmon.Identifier] = Salmon;
        finalizers[EntityType.TropicalFish.Identifier] = TropicalFish;
        finalizers[EntityType.Nautilus.Identifier] = Nautilus;
        finalizers[EntityType.ZombieNautilus.Identifier] = ZombieNautilus;
        return finalizers;
    }

    /// <summary>A mob built alongside <paramref name="owner"/>, where it stands and facing as it does.</summary>
    private static SpawnedMob Companion(SpawnedMob owner, IEntityType type, bool faceOwner = true) {
        SpawnedMob companion = new() { Type = type, Position = owner.Position, Yaw = faceOwner ? owner.Yaw : 0.0f };
        owner.Companions.Add(companion);
        return companion;
    }

    private static readonly EquipmentSlot[] PopulationOrder = [EquipmentSlot.Helmet, EquipmentSlot.Chestplate, EquipmentSlot.Leggings, EquipmentSlot.Boots];

    /// <summary><c>EquipmentSlot.VALUES</c> filtered to the humanoid armour, in declaration order.</summary>
    private static readonly EquipmentSlot[] ArmourEnchantOrder = [EquipmentSlot.Boots, EquipmentSlot.Leggings, EquipmentSlot.Chestplate, EquipmentSlot.Helmet];

    private static bool Empty(SpawnedMob mob, EquipmentSlot slot) => !mob.Equipment.TryGetValue(slot, out ItemStack? item) || item.IsAir();

    /// <summary>
    /// <c>Mob.populateDefaultEquipmentSlots</c>: a fifteenth of the special multiplier's chance of armour,
    /// one tier for the whole set, worn from the head down until a slot is skipped.
    /// </summary>
    private static void PopulateArmour(Context context, SpawnedMob mob) {
        RandomSource random = context.Random;
        if (random.NextFloat() >= 0.15f * context.Difficulty.SpecialMultiplier) {
            return;
        }

        int armorType = random.NextInt(3);
        for (int i = 1; i <= 3.0f; i++) {
            if (random.NextFloat() < 0.1087f) {
                armorType++;
            }
        }

        float partialChance = context.Natural.Difficulty == Difficulty.Hard ? 0.1f : 0.25f;
        bool first = true;
        foreach (EquipmentSlot slot in PopulationOrder) {
            if (!first && random.NextFloat() < partialChance) {
                break;
            }

            first = false;
            if (Empty(mob, slot) && EquipmentForSlot(slot, armorType) is { } item) {
                mob.Equipment[slot] = new ItemStack(item);
            }
        }
    }

    /// <summary><c>Mob.getEquipmentForSlot</c>: leather, copper, gold, chainmail, iron, diamond.</summary>
    public static IItem? EquipmentForSlot(EquipmentSlot slot, int type) => (slot, type) switch {
        (EquipmentSlot.Helmet, 0) => Item.LeatherHelmet,
        (EquipmentSlot.Helmet, 1) => Item.CopperHelmet,
        (EquipmentSlot.Helmet, 2) => Item.GoldenHelmet,
        (EquipmentSlot.Helmet, 3) => Item.ChainmailHelmet,
        (EquipmentSlot.Helmet, 4) => Item.IronHelmet,
        (EquipmentSlot.Helmet, 5) => Item.DiamondHelmet,
        (EquipmentSlot.Chestplate, 0) => Item.LeatherChestplate,
        (EquipmentSlot.Chestplate, 1) => Item.CopperChestplate,
        (EquipmentSlot.Chestplate, 2) => Item.GoldenChestplate,
        (EquipmentSlot.Chestplate, 3) => Item.ChainmailChestplate,
        (EquipmentSlot.Chestplate, 4) => Item.IronChestplate,
        (EquipmentSlot.Chestplate, 5) => Item.DiamondChestplate,
        (EquipmentSlot.Leggings, 0) => Item.LeatherLeggings,
        (EquipmentSlot.Leggings, 1) => Item.CopperLeggings,
        (EquipmentSlot.Leggings, 2) => Item.GoldenLeggings,
        (EquipmentSlot.Leggings, 3) => Item.ChainmailLeggings,
        (EquipmentSlot.Leggings, 4) => Item.IronLeggings,
        (EquipmentSlot.Leggings, 5) => Item.DiamondLeggings,
        (EquipmentSlot.Boots, 0) => Item.LeatherBoots,
        (EquipmentSlot.Boots, 1) => Item.CopperBoots,
        (EquipmentSlot.Boots, 2) => Item.GoldenBoots,
        (EquipmentSlot.Boots, 3) => Item.ChainmailBoots,
        (EquipmentSlot.Boots, 4) => Item.IronBoots,
        (EquipmentSlot.Boots, 5) => Item.DiamondBoots,
        _ => null
    };

    /// <summary>
    /// <c>Mob.populateDefaultEquipmentEnchantments</c>: the weapon at a quarter of the special
    /// multiplier, then each armour slot at a half. An empty slot takes no draw.
    /// </summary>
    private static void PopulateEnchantments(Context context, SpawnedMob mob, Action? afterWeapon = null) {
        EnchantSpawnedEquipment(context, mob, EquipmentSlot.MainHand, 0.25f);
        afterWeapon?.Invoke();
        foreach (EquipmentSlot slot in ArmourEnchantOrder) {
            EnchantSpawnedEquipment(context, mob, slot, 0.5f);
        }
    }

    private static void EnchantSpawnedEquipment(Context context, SpawnedMob mob, EquipmentSlot slot, float chance) {
        if (Empty(mob, slot) || context.Random.NextFloat() >= chance * context.Difficulty.SpecialMultiplier) {
            return;
        }

        mob.Equipment[slot] = MobEnchanting.EnchantFromProvider(mob.Equipment[slot], MobEnchanting.MobSpawnEquipment,
            context.Data, context.Difficulty, context.Random);
    }

    /// <summary>
    /// The Halloween pumpkin a zombie or a skeleton may wear, which never drops. On any other day it takes
    /// no draw.
    /// </summary>
    private static void HalloweenPumpkin(Context context, SpawnedMob mob) {
        RandomSource random = context.Random;
        if (Empty(mob, EquipmentSlot.Helmet) && context.Natural.IsHalloween && random.NextFloat() < 0.25f) {
            mob.Equipment[EquipmentSlot.Helmet] = new ItemStack(random.NextFloat() < 0.1f ? Item.JackOLantern : Item.CarvedPumpkin);
            mob.DropChances[EquipmentSlot.Helmet] = 0.0f;
        }
    }

    private enum ZombieKind {
        Zombie,
        ZombifiedPiglin,
        Husk,
        Drowned
    }

    private static class Zombie {
        public static readonly Identifier RandomSpawnBonus = "minecraft:random_spawn_bonus";
        public static readonly Identifier ZombieRandomSpawnBonus = "minecraft:zombie_random_spawn_bonus";
        public static readonly Identifier LeaderZombieBonus = "minecraft:leader_zombie_bonus";

        /// <summary><c>Zombie.getSpawnAsBabyOdds</c>.</summary>
        public static bool SpawnAsBabyOdds(RandomSource random) => random.NextFloat() < 0.05f;

        /// <summary>
        /// <c>Zombie.finalizeSpawn</c>. The group's first zombie decides whether all of them are babies; a
        /// baby may then ride a chicken already within five blocks, or one made for it.
        /// </summary>
        public static Result Finalize(Context context, SpawnedMob mob, GroupData? group, ZombieKind kind) {
            RandomSource random = context.Random;
            Result result = Mob(context, mob, group);
            group = result.Group;
            float difficultyModifier = context.Difficulty.SpecialMultiplier;
            if (context.Reason != EntitySpawnReason.Conversion) {
                mob.CanPickUpLoot = random.NextFloat() < 0.55f * difficultyModifier;
            }

            group ??= new ZombieGroupData(SpawnAsBabyOdds(random), true);

            if (group is ZombieGroupData zombieData) {
                if (zombieData.IsBaby) {
                    mob.Baby = true;
                    if (zombieData.CanSpawnJockey) {
                        Result? jockey = ChickenJockey(context, mob);
                        if (jockey is { Diverged: true }) {
                            return jockey.Value;
                        }
                    }
                }

                mob.CanBreakDoors = random.NextFloat() < difficultyModifier * 0.1f;
                if (context.Reason != EntitySpawnReason.Conversion) {
                    PopulateEquipment(context, mob, kind);
                    PopulateEnchantments(context, mob);
                }
            }

            HalloweenPumpkin(context, mob);
            HandleAttributes(context, mob, difficultyModifier, kind);
            return new Result(group, false);
        }

        /// <summary>
        /// The jockey half of <c>Zombie.finalizeSpawn</c>. The chicken searched for is the first of
        /// <c>getEntitiesOfClass</c> in the baby's box grown by five, three and five, which is the
        /// level's own order.
        /// </summary>
        private static Result? ChickenJockey(Context context, SpawnedMob mob) {
            RandomSource random = context.Random;
            if (random.NextFloat() < 0.05) {
                Box search = BabyBox(mob).Inflate(5.0, 3.0, 5.0);
                foreach (ISpawnEntity entity in context.Natural.EntitiesIn(search)) {
                    if (entity.Type.Identifier == EntityType.Chicken.Identifier && entity.NotBeingRidden) {
                        mob.RidingExisting = entity;
                        break;
                    }
                }

                return null;
            }

            if (random.NextFloat() < 0.05) {
                SpawnedMob chicken = Companion(mob, EntityType.Chicken);
                Result result = MobFinalizers.Finalize(context.ForCompanion(EntitySpawnReason.Jockey), chicken, null);
                chicken.ChickenJockey = true;
                mob.Riding = chicken;
                return result;
            }

            return null;
        }

        /// <summary><c>Zombie.BABY_DIMENSIONS</c>, 0.49 by 0.98, which <c>setBaby</c> has already given it.</summary>
        private static Box BabyBox(SpawnedMob mob) {
            float halfWidth = 0.49f / 2.0f;
            float height = 0.98f;
            return new Box(mob.Position.X - halfWidth, mob.Position.Y, mob.Position.Z - halfWidth,
                mob.Position.X + halfWidth, mob.Position.Y + height, mob.Position.Z + halfWidth);
        }

        /// <summary>
        /// <c>populateDefaultEquipmentSlots</c> for each zombie: armour then sometimes an iron weapon; a
        /// zombified piglin's golden sword or spear; a drowned's trident or rod.
        /// </summary>
        private static void PopulateEquipment(Context context, SpawnedMob mob, ZombieKind kind) {
            RandomSource random = context.Random;
            switch (kind) {
                case ZombieKind.ZombifiedPiglin:
                    mob.Equipment[EquipmentSlot.MainHand] = new ItemStack(random.NextInt(20) == 0 ? Item.GoldenSpear : Item.GoldenSword);
                    return;
                case ZombieKind.Drowned:
                    if (random.NextFloat() > 0.9) {
                        int roll = random.NextInt(16);
                        mob.Equipment[EquipmentSlot.MainHand] = new ItemStack(roll < 10 ? Item.Trident : Item.FishingRod);
                    }

                    return;
            }

            PopulateArmour(context, mob);
            if (random.NextFloat() < (context.Natural.Difficulty == Difficulty.Hard ? 0.05f : 0.01f)) {
                int rand = random.NextInt(6);
                mob.Equipment[EquipmentSlot.MainHand] = new ItemStack(rand == 0 ? Item.IronSword : rand == 1 ? Item.IronSpear : Item.IronShovel);
            }
        }

        /// <summary>
        /// <c>Zombie.handleAttributes</c>, all from the mob's own random: the reinforcement chance (a
        /// zombified piglin's is zero and takes no draw), a knockback resistance bonus, a follow range
        /// bonus when it comes out over one, and one time in twenty at full difficulty a leader.
        /// </summary>
        private static void HandleAttributes(Context context, SpawnedMob mob, float difficultyModifier, ZombieKind kind) {
            RandomSource random = context.OwnRandom;
            mob.BaseAttributes[Attribute.SpawnReinforcements.Identifier] =
                kind == ZombieKind.ZombifiedPiglin ? 0.0 : random.NextDouble() * (double)0.1f;
            mob.Modifiers.Add(new SpawnedModifier(Attribute.KnockbackResistance.Identifier, RandomSpawnBonus,
                random.NextDouble() * (double)0.05f, AttributeOperation.Add));

            double followRangeModifier = random.NextDouble() * 1.5 * difficultyModifier;
            if (followRangeModifier > 1.0) {
                mob.Modifiers.Add(new SpawnedModifier(Attribute.FollowRange.Identifier, ZombieRandomSpawnBonus,
                    followRangeModifier, AttributeOperation.AddMultipliedTotal));
            }

            if (random.NextFloat() < difficultyModifier * 0.05f) {
                mob.Modifiers.Add(new SpawnedModifier(Attribute.SpawnReinforcements.Identifier, LeaderZombieBonus,
                    random.NextDouble() * 0.25 + 0.5, AttributeOperation.Add));
                mob.Modifiers.Add(new SpawnedModifier(Attribute.MaxHealth.Identifier, LeaderZombieBonus,
                    random.NextDouble() * 3.0 + 1.0, AttributeOperation.AddMultipliedTotal));
                mob.CanBreakDoors = true;
            }
        }
    }

    /// <summary>
    /// <c>ZombieVillager.finalizeSpawn</c>: the villager type of its biome, then a zombie's. Its profession
    /// is decided in the constructor, a pick over the profession registry from the entity's random as it
    /// was before any spawn check, so it is drawn here from a random of its own.
    /// </summary>
    private static Result ZombieVillager(Context context, SpawnedMob mob, GroupData? group) {
        mob.VillagerType = VillagerTypes.ByBiome(context.Level.GetBiome(mob.BlockPosition.X, mob.BlockPosition.Y, mob.BlockPosition.Z));
        // The constructor's draw, from a random that is gone by now; the mob's own is not touched for it.
        mob.VillagerProfession = VillagerTypes.Professions[LegacyRandomSource.Create().NextInt(VillagerTypes.Professions.Length)];

        return Zombie.Finalize(context, mob, group, ZombieKind.Zombie);
    }

    /// <summary>
    /// <c>Husk.finalizeSpawn</c>: a zombie's, a second loot roll, then on a natural spawn with room for a
    /// camel husk one time in ten a spear and a camel husk to ride, with a parched riding behind.
    /// </summary>
    /// <remarks>Each husk wraps the group's data afresh, so every husk of a natural group may try.</remarks>
    private static Result Husk(Context context, SpawnedMob mob, GroupData? group) {
        RandomSource random = context.Random;
        Result zombie = Zombie.Finalize(context, mob, group, ZombieKind.Husk);
        if (zombie.Diverged) {
            return zombie;
        }

        group = zombie.Group;
        float difficultyModifier = context.Difficulty.SpecialMultiplier;
        if (context.Reason != EntitySpawnReason.Conversion) {
            mob.CanPickUpLoot = random.NextFloat() < 0.55f * difficultyModifier;
        }

        if (group is ZombieGroupData zombieData) {
            group = new HuskGroupData(zombieData) { TriedToSpawnCamelHusk = context.Reason != EntitySpawnReason.Natural };
        }

        if (group is HuskGroupData { TriedToSpawnCamelHusk: false } husk) {
            Vec3<int> pos = mob.BlockPosition;
            if (NaturalSpawner.NoCollision(context.Natural, NaturalSpawner.SpawnBox(EntityType.CamelHusk, pos.X + 0.5, pos.Y, pos.Z + 0.5))) {
                husk.TriedToSpawnCamelHusk = true;
                if (random.NextFloat() < 0.1f) {
                    mob.Equipment[EquipmentSlot.MainHand] = new ItemStack(Item.IronSpear);
                    SpawnedMob camel = Companion(mob, EntityType.CamelHusk, faceOwner: false);
                    Result camelResult = Finalize(context.ForCompanion(context.Reason), camel, null);
                    mob.Riding = camel;
                    if (camelResult.Diverged) {
                        return camelResult;
                    }

                    SpawnedMob parched = Companion(mob, EntityType.Parched);
                    Result parchedResult = Finalize(context.ForCompanion(context.Reason), parched, null);
                    parched.Riding = camel;
                    if (parchedResult.Diverged) {
                        return parchedResult;
                    }
                }
            }
        }

        return new Result(group, false);
    }

    private static readonly Identifier MoreFrequentDrownedSpawns = "minecraft:more_frequent_drowned_spawns";

    /// <summary>
    /// <c>Drowned.finalizeSpawn</c>: a zombie's with its own weapon, sometimes a nautilus shell in the
    /// off hand, and outside the drowned rich biomes half the adults with a trident ride a zombie nautilus.
    /// </summary>
    private static Result Drowned(Context context, SpawnedMob mob, GroupData? group) {
        Result zombie = Zombie.Finalize(context, mob, group, ZombieKind.Drowned);
        if (zombie.Diverged) {
            return zombie;
        }

        RandomSource random = context.Random;
        if (Empty(mob, EquipmentSlot.OffHand) && random.NextFloat() < 0.03f) {
            mob.Equipment[EquipmentSlot.OffHand] = new ItemStack(Item.NautilusShell);
            mob.DropChances[EquipmentSlot.OffHand] = GuaranteedDrop;
        }

        if ((context.Reason == EntitySpawnReason.Natural || context.Reason == EntitySpawnReason.Structure)
            && mob.Equipment.TryGetValue(EquipmentSlot.MainHand, out ItemStack? held) && held.Type.Identifier == Item.Trident.Identifier
            && random.NextFloat() < 0.5f
            && !mob.Baby
            && !context.Data.BiomeIn(MoreFrequentDrownedSpawns, context.Level.GetBiome(mob.BlockPosition.X, mob.BlockPosition.Y, mob.BlockPosition.Z))) {
            SpawnedMob nautilus = Companion(mob, EntityType.ZombieNautilus);
            nautilus.PersistenceRequired = context.Reason == EntitySpawnReason.Structure;
            Result result = Finalize(context.ForCompanion(context.Reason), nautilus, null);
            mob.Riding = nautilus;
            if (result.Diverged) {
                return result;
            }
        }

        return zombie;
    }

    /// <summary>
    /// <c>AbstractSkeleton.finalizeSpawn</c>: armour and a bow, their enchantments, a loot roll and the
    /// Halloween pumpkin.
    /// </summary>
    private static Result AbstractSkeleton(Context context, SpawnedMob mob, GroupData? group) {
        Result result = Mob(context, mob, group);
        RandomSource random = context.Random;
        PopulateArmour(context, mob);
        mob.Equipment[EquipmentSlot.MainHand] = new ItemStack(Item.Bow);
        PopulateEnchantments(context, mob);
        mob.CanPickUpLoot = random.NextFloat() < 0.55f * context.Difficulty.SpecialMultiplier;
        HalloweenPumpkin(context, mob);
        return result;
    }

    /// <summary>
    /// <c>WitherSkeleton.finalizeSpawn</c>: a skeleton's, but its equipment is a stone sword and nothing
    /// is enchanted, and its attack damage starts at four.
    /// </summary>
    private static Result WitherSkeleton(Context context, SpawnedMob mob, GroupData? group) {
        Result result = Mob(context, mob, group);
        RandomSource random = context.Random;
        mob.Equipment[EquipmentSlot.MainHand] = new ItemStack(Item.StoneSword);
        mob.CanPickUpLoot = random.NextFloat() < 0.55f * context.Difficulty.SpecialMultiplier;
        HalloweenPumpkin(context, mob);
        mob.BaseAttributes[Attribute.AttackDamage.Identifier] = 4.0;
        return result;
    }

    private static readonly Identifier[] SpiderEffects = [
        PotionEffectType.Speed.Identifier, PotionEffectType.Speed.Identifier, PotionEffectType.Strength.Identifier,
        PotionEffectType.Regeneration.Identifier, PotionEffectType.Invisibility.Identifier
    ];

    /// <summary>
    /// <c>Spider.finalizeSpawn</c>: one in a hundred carries a skeleton; on hard the group's first may roll
    /// one effect for all of them, which lasts forever.
    /// </summary>
    private static Result Spider(Context context, SpawnedMob mob, GroupData? group) {
        Result result = Mob(context, mob, group);
        group = result.Group;
        RandomSource random = context.Random;
        if (random.NextInt(100) == 0) {
            SpawnedMob skeleton = Companion(mob, EntityType.Skeleton);
            Result rider = Finalize(context.ForCompanion(context.Reason), skeleton, null);
            skeleton.Riding = mob;
            if (rider.Diverged) {
                return rider;
            }
        }

        if (group == null) {
            SpiderEffectsGroupData effects = new();
            if (context.Natural.Difficulty == Difficulty.Hard && random.NextFloat() < 0.1f * context.Difficulty.SpecialMultiplier) {
                effects.Effect = SpiderEffects[random.NextInt(5)];
            }

            group = effects;
        }

        if (group is SpiderEffectsGroupData { Effect: { } effect }) {
            mob.Effects.Add(new SpawnedEffect(effect, -1, 0));
        }

        return new Result(group, false);
    }

    /// <summary>
    /// <c>AbstractCubeMob.finalizeSpawn</c> and <c>setSpawnSize</c> for a slime and a magma cube: size
    /// one, two or four, a step bigger half the special multiplier's chance.
    /// </summary>
    private static Result CubeMob(Context context, SpawnedMob mob, GroupData? group) {
        group ??= new AgeableGroupData(false);
        Result result = Mob(context, mob, group);
        RandomSource random = context.Random;
        int sizeScale = random.NextInt(3);
        if (sizeScale < 2 && random.NextFloat() < 0.5f * context.Difficulty.SpecialMultiplier) {
            sizeScale++;
        }

        SetCubeSize(mob, 1 << sizeScale);
        return result;
    }

    /// <summary>
    /// <c>AbstractCubeMob.setSize</c>' attribute bases: health the size squared (four times the size for a sulfur cube), speed, and a slime's and a
    /// magma cube's attack, a magma cube's armour. Health is then full.
    /// </summary>
    private static void SetCubeSize(SpawnedMob mob, int size) {
        int actualSize = Math.Clamp(size, 1, 127);
        mob.CubeSize = actualSize;
        mob.BaseAttributes[Attribute.MovementSpeed.Identifier] = 0.2f + 0.1f * actualSize;
        Identifier id = mob.Type.Identifier;
        if (id == EntityType.SulfurCube.Identifier) {
            mob.BaseAttributes[Attribute.MaxHealth.Identifier] = 4 * actualSize;
            return;
        }

        mob.BaseAttributes[Attribute.MaxHealth.Identifier] = actualSize * actualSize;
        mob.BaseAttributes[Attribute.AttackDamage.Identifier] = actualSize;
        if (id == EntityType.MagmaCube.Identifier) {
            mob.BaseAttributes[Attribute.Armor.Identifier] = size * 3;
        }
    }

    /// <summary><c>SulfurCube.setSpawnSize</c>: two, or one for a baby, and no draw.</summary>
    private static Result SulfurCube(Context context, SpawnedMob mob, GroupData? group) {
        Result result = Mob(context, mob, group);
        SetCubeSize(mob, mob.Baby ? 1 : 2);
        return result;
    }

    private static readonly Identifier HuntedRecently = "minecraft:hunted_recently";

    /// <summary>
    /// <c>Piglin.finalizeSpawn</c>: a fifth are babies, the adults get a crossbow or a golden weapon from
    /// their own random, every piglin a hunting cooldown, then each piece of golden armour one in ten.
    /// </summary>
    private static Result Piglin(Context context, SpawnedMob mob, GroupData? group) {
        RandomSource random = context.Random;
        if (context.Reason != EntitySpawnReason.Structure) {
            if (random.NextFloat() < 0.2f) {
                mob.Baby = true;
            } else {
                RandomSource own = context.OwnRandom;
                mob.Equipment[EquipmentSlot.MainHand] = new ItemStack((double)own.NextFloat() < 0.5
                    ? Item.Crossbow
                    : own.NextInt(10) == 0 ? Item.GoldenSpear : Item.GoldenSword);
            }
        }

        mob.Memories[HuntedRecently] = random.NextIntBetweenInclusive(600, 2400);
        if (!mob.Baby) {
            foreach ((EquipmentSlot slot, IItem item) in new (EquipmentSlot, IItem)[] {
                         (EquipmentSlot.Helmet, Item.GoldenHelmet), (EquipmentSlot.Chestplate, Item.GoldenChestplate),
                         (EquipmentSlot.Leggings, Item.GoldenLeggings), (EquipmentSlot.Boots, Item.GoldenBoots)
                     }) {
                if (random.NextFloat() < 0.1f) {
                    mob.Equipment[slot] = new ItemStack(item);
                }
            }
        }

        PopulateEnchantments(context, mob);
        return Mob(context, mob, group);
    }

    /// <summary>
    /// <c>Hoglin.finalizeSpawn</c>: a fifth are babies before an ageable mob's own chance, and
    /// <c>ageBoundaryReached</c> drops a baby's attack damage to half a point.
    /// </summary>
    private static Result Hoglin(Context context, SpawnedMob mob, GroupData? group) {
        if (context.Random.NextFloat() < 0.2f) {
            mob.Baby = true;
        }

        Result result = Ageable(context, mob, group);
        if (mob.Baby) {
            mob.BaseAttributes[Attribute.AttackDamage.Identifier] = 0.5;
        }

        return result;
    }

    /// <summary>
    /// <c>Pillager.finalizeSpawn</c>: a crossbow, its enchantment with one in three hundred a Piercing
    /// crossbow on top, then a raider's.
    /// </summary>
    private static Result Pillager(Context context, SpawnedMob mob, GroupData? group) {
        RandomSource random = context.Random;
        mob.Equipment[EquipmentSlot.MainHand] = new ItemStack(Item.Crossbow);
        PopulateEnchantments(context, mob, () => {
            if (random.NextInt(300) == 0 && mob.Equipment[EquipmentSlot.MainHand].Type.Identifier == Item.Crossbow.Identifier) {
                mob.Equipment[EquipmentSlot.MainHand] = MobEnchanting.EnchantFromProvider(mob.Equipment[EquipmentSlot.MainHand],
                    MobEnchanting.PillagerSpawnCrossbow, context.Data, context.Difficulty, random);
            }
        });
        return Raider(context, mob, group, canBeLeader: true);
    }

    /// <summary>
    /// <c>Raider.finalizeSpawn</c> and <c>PatrollingMonster.finalizeSpawn</c>: a natural witch never joins
    /// a raid; outside a patrol, an event or a structure six in a hundred are patrol leaders, wearing the
    /// ominous banner, if the type can lead (a witch cannot, though it still draws).
    /// </summary>
    private static Result Raider(Context context, SpawnedMob mob, GroupData? group, bool canBeLeader) {
        mob.CanJoinRaid = mob.Type.Identifier != EntityType.Witch.Identifier || context.Reason != EntitySpawnReason.Natural;
        EntitySpawnReason reason = context.Reason;
        if (reason != EntitySpawnReason.Patrol && reason != EntitySpawnReason.Event && reason != EntitySpawnReason.Structure
            && context.Random.NextFloat() < 0.06f && canBeLeader) {
            mob.PatrolLeader = true;
            mob.DropChances[EquipmentSlot.Helmet] = 2.0f;
        }

        if (reason == EntitySpawnReason.Patrol) {
            mob.Patrolling = true;
        }

        return Mob(context, mob, group);
    }

    /// <summary>
    /// <c>ZombieHorse.finalizeSpawn</c>: a natural one carries a zombie holding an iron spear, then a
    /// horse's, with a zombie horse's own speed and jump.
    /// </summary>
    private static Result ZombieHorse(Context context, SpawnedMob mob, GroupData? group) {
        if (context.Reason == EntitySpawnReason.Natural) {
            SpawnedMob zombie = Companion(mob, EntityType.Zombie);
            Result rider = Zombie.Finalize(context.ForCompanion(context.Reason), zombie, null, ZombieKind.Zombie);
            zombie.Equipment[EquipmentSlot.MainHand] = new ItemStack(Item.IronSpear);
            zombie.Riding = mob;
            if (rider.Diverged) {
                return rider;
            }
        }

        group ??= new AgeableGroupData(0.2f);
        RandomSource random = context.Random;
        mob.BaseAttributes[Attribute.JumpStrength.Identifier] = 0.5 + random.NextDouble() * 0.06666666666666667
                                                                + random.NextDouble() * 0.06666666666666667
                                                                + random.NextDouble() * 0.06666666666666667;
        mob.BaseAttributes[Attribute.MovementSpeed.Identifier] =
            (9.0 + random.NextDouble() * 1.0 + random.NextDouble() * 1.0 + random.NextDouble() * 1.0) / 42.16f;
        return Ageable(context, mob, group);
    }

    /// <summary>
    /// <c>Axolotl.finalizeSpawn</c>: the group's first rolls two of the common variants and each picks one;
    /// from the third on they are babies.
    /// </summary>
    private static Result Axolotl(Context context, SpawnedMob mob, GroupData? group) {
        RandomSource random = context.Random;
        bool isBaby = false;
        if (group is AxolotlGroupData axolotls) {
            if (axolotls.GroupSize >= 2) {
                isBaby = true;
            }
        } else {
            group = new AxolotlGroupData([CommonAxolotlVariants[random.NextInt(4)], CommonAxolotlVariants[random.NextInt(4)]]);
        }

        mob.VariantId = ((AxolotlGroupData)group).Variant(random);
        if (isBaby) {
            mob.Baby = true;
        }

        return Ageable(context, mob, group);
    }

    /// <summary><c>Axolotl.Variant</c>'s common ones by id: lucy, wild, gold, cyan. Blue is the rare one.</summary>
    private static readonly int[] CommonAxolotlVariants = [0, 1, 2, 3];

    /// <summary><c>AbstractSchoolingFish.finalizeSpawn</c>: the first fish leads, the rest follow it.</summary>
    private static Result SchoolingFish(Context context, SpawnedMob mob, GroupData? group) {
        Mob(context, mob, group);
        if (group == null) {
            group = new SchoolGroupData(mob);
        } else if (group is SchoolGroupData school) {
            mob.SchoolLeader = school.Leader;
        }

        return new Result(group, false);
    }

    private static readonly (string Name, int Weight)[] SalmonSizes = [("small", 30), ("medium", 50), ("large", 15)];

    /// <summary><c>Salmon.finalizeSpawn</c>: a size by weight from the mob's own random, then a schooling fish's.</summary>
    private static Result Salmon(Context context, SpawnedMob mob, GroupData? group) {
        int selection = context.OwnRandom.NextInt(95);
        foreach ((string name, int weight) in SalmonSizes) {
            selection -= weight;
            if (selection < 0) {
                mob.SalmonType = name;
                break;
            }
        }

        return SchoolingFish(context, mob, group);
    }

    /// <summary>
    /// <c>TropicalFish.finalizeSpawn</c>: the group's first fish is one of the 22 common variants nine
    /// times in ten, shared by the school, and otherwise a random pattern and colours, which is no school.
    /// </summary>
    private static Result TropicalFish(Context context, SpawnedMob mob, GroupData? group) {
        group = SchoolingFish(context, mob, group).Group;
        RandomSource random = context.Random;
        int variant;
        if (group is TropicalFishGroupData school) {
            variant = school.Variant;
        } else if ((double)random.NextFloat() < 0.9) {
            variant = TropicalFishVariants.Common[random.NextInt(TropicalFishVariants.Common.Length)];
            group = new TropicalFishGroupData(mob, variant);
        } else {
            mob.School = false;
            int pattern = TropicalFishVariants.Patterns[random.NextInt(TropicalFishVariants.Patterns.Length)];
            int baseColor = random.NextInt(16);
            int patternColor = random.NextInt(16);
            variant = TropicalFishVariants.Pack(pattern, baseColor, patternColor);
        }

        mob.VariantId = variant;
        return new Result(group, false);
    }

    private static readonly Identifier AttackTargetCooldown = "minecraft:attack_target_cooldown";

    /// <summary><c>AbstractNautilus.finalizeSpawn</c>: <c>NautilusAi.initMemories</c>' attack cooldown, then an animal's.</summary>
    private static Result Nautilus(Context context, SpawnedMob mob, GroupData? group) {
        mob.Memories[AttackTargetCooldown] = context.Random.NextIntBetweenInclusive(2400, 3600);
        return Ageable(context, mob, group);
    }

    /// <summary><c>ZombieNautilus.finalizeSpawn</c>: a variant by spawn condition, then a nautilus's.</summary>
    private static Result ZombieNautilus(Context context, SpawnedMob mob, GroupData? group) {
        if (SelectVariantToSpawn(context, mob, "zombie_nautilus_variant") is { } variant) {
            mob.Variant = variant;
            mob.VariantRegistry = "zombie_nautilus_variant";
        }

        return Nautilus(context, mob, group);
    }
}

/// <summary><c>TropicalFish.COMMON_VARIANTS</c> and <c>TropicalFish.Pattern</c>, as packed ids.</summary>
public static class TropicalFishVariants {
    /// <summary><c>Pattern.getPackedId</c> in declaration order: kob to spotty small, flopper to clayfish large.</summary>
    public static readonly int[] Patterns = [0, 256, 512, 768, 1024, 1280, 1, 257, 513, 769, 1025, 1281];

    private const int Kob = 0, Sunstreak = 256, Snooper = 512, Dasher = 768, Brinely = 1024, Spotty = 1280;
    private const int Flopper = 1, Stripey = 257, Glitter = 513, Blockfish = 769, Betty = 1025, Clayfish = 1281;

    /// <summary><c>TropicalFish.packVariant</c>: the pattern in the low half, the base colour, then the pattern colour.</summary>
    public static int Pack(int pattern, int baseColor, int patternColor) {
        return (pattern & 65535) | (baseColor & 0xFF) << 16 | (patternColor & 0xFF) << 24;
    }

    private static int Of(int pattern, DyeColor baseColor, DyeColor patternColor) => Pack(pattern, (int)baseColor, (int)patternColor);

    public static readonly int[] Common = [
        Of(Stripey, DyeColor.Orange, DyeColor.Gray),
        Of(Flopper, DyeColor.Gray, DyeColor.Gray),
        Of(Flopper, DyeColor.Gray, DyeColor.Blue),
        Of(Clayfish, DyeColor.White, DyeColor.Gray),
        Of(Sunstreak, DyeColor.Blue, DyeColor.Gray),
        Of(Kob, DyeColor.Orange, DyeColor.White),
        Of(Spotty, DyeColor.Pink, DyeColor.LightBlue),
        Of(Blockfish, DyeColor.Purple, DyeColor.Yellow),
        Of(Clayfish, DyeColor.White, DyeColor.Red),
        Of(Spotty, DyeColor.White, DyeColor.Yellow),
        Of(Glitter, DyeColor.White, DyeColor.Gray),
        Of(Clayfish, DyeColor.White, DyeColor.Orange),
        Of(Dasher, DyeColor.Cyan, DyeColor.Pink),
        Of(Brinely, DyeColor.Lime, DyeColor.LightBlue),
        Of(Betty, DyeColor.Red, DyeColor.White),
        Of(Snooper, DyeColor.Gray, DyeColor.Red),
        Of(Blockfish, DyeColor.Red, DyeColor.White),
        Of(Flopper, DyeColor.White, DyeColor.Yellow),
        Of(Kob, DyeColor.Red, DyeColor.White),
        Of(Sunstreak, DyeColor.Gray, DyeColor.White),
        Of(Dasher, DyeColor.Cyan, DyeColor.Yellow),
        Of(Flopper, DyeColor.Yellow, DyeColor.Yellow)
    ];
}

/// <summary>
/// <c>VillagerType.byBiome</c>: the villager type a biome's villagers are, plains where it names none.
/// The table is code upstream, not data.
/// </summary>
public static class VillagerTypes {
    private static readonly Dictionary<Identifier, Identifier> ByBiomeTable = Build();

    private static Dictionary<Identifier, Identifier> Build() {
        Dictionary<Identifier, Identifier> table = [];
        void Map(string type, params string[] biomes) {
            foreach (string biome in biomes) {
                table[Identifier.Parse("minecraft:" + biome)] = Identifier.Parse("minecraft:" + type);
            }
        }

        Map("desert", "badlands", "desert", "eroded_badlands", "wooded_badlands");
        Map("jungle", "bamboo_jungle", "jungle", "sparse_jungle");
        Map("savanna", "savanna_plateau", "savanna", "windswept_savanna");
        Map("snow", "deep_frozen_ocean", "frozen_ocean", "frozen_river", "ice_spikes", "snowy_beach", "snowy_taiga",
            "snowy_plains", "grove", "snowy_slopes", "frozen_peaks", "jagged_peaks");
        Map("swamp", "swamp", "mangrove_swamp");
        Map("taiga", "old_growth_spruce_taiga", "old_growth_pine_taiga", "windswept_gravelly_hills", "windswept_hills",
            "taiga", "windswept_forest");
        return table;
    }

    private static readonly Identifier Plains = "minecraft:plains";

    public static Identifier ByBiome(Identifier biome) => ByBiomeTable.GetValueOrDefault(biome, Plains);

    /// <summary><c>BuiltInRegistries.VILLAGER_PROFESSION</c> in registration order, which <c>getRandom</c> indexes.</summary>
    public static readonly Identifier[] Professions = new[] {
        "none", "armorer", "butcher", "cartographer", "cleric", "farmer", "fisherman", "fletcher", "leatherworker",
        "librarian", "mason", "nitwit", "shepherd", "toolsmith", "weaponsmith"
    }.Select(name => Identifier.Parse("minecraft:" + name)).ToArray();
}
