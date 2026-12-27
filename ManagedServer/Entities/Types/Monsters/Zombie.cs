using ManagedServer.Fluids;
using ManagedServer.Worlds;
using Minecraft.Data.Entities;
using Minecraft.Data.Generated;
using Minecraft.Packets.Play.ClientBound;
using Minecraft.Schemas;
using Minecraft.Schemas.Entities.Attributes;
using Minecraft.Schemas.Entities.Meta.Types;
using Minecraft.Schemas.Items;
using Minecraft.Schemas.Shapes;
using Minecraft.Schemas.Vec;
using Attribute = Minecraft.Data.Generated.Attribute;

namespace ManagedServer.Entities.Types.Monsters;

/// <summary>
/// Vanilla's <c>Zombie</c>, and through it the husk, the drowned, the zombie villager and the zombified
/// piglin. The state is all here: a baby, whether it breaks doors, how long it has been under water.
/// What acts on that state each tick or on each hit (drowning into a drowned, calling reinforcements)
/// is <c>ZombieBehaviourFeature</c>'s, so a server without it has zombies that do neither.
/// </summary>
/// <remarks>
/// <c>BreakDoorGoal</c>, <c>ZombieAttackTurtleEggGoal</c>, <c>SpearUseGoal</c> and picking up loot are
/// not ported. <see cref="CanBreakDoors"/> is kept, saved, and lets the navigation open doors, which is
/// half of what vanilla's does.
/// </remarks>
public class Zombie : Monster {
    public static readonly Identifier SpeedModifierBabyId = "minecraft:baby";

    /// <summary><c>SPEED_MODIFIER_BABY</c>: half as fast again.</summary>
    private static readonly AttributeModifier SpeedModifierBaby = new(SpeedModifierBabyId, 0.5, AttributeOperation.AddMultipliedBase);

    /// <summary>How long a zombie's eyes are under water before it starts turning, vanilla's thirty seconds.</summary>
    public const int InWaterTimeToConvert = 600;

    /// <summary>How long the turn takes once it has started.</summary>
    public const int ConversionDuration = 300;

    public Zombie(IEntityType? type = null, ZombieMeta? meta = null)
        : base(type ?? EntityType.Zombie, meta ?? new ZombieMeta(Baby: false, SpecialType: 0, DrownedConversion: false)) { }

    public new ZombieMeta Meta {
        get => (ZombieMeta)base.Meta;
        set => base.Meta = value;
    }

    /// <summary>
    /// <c>isBaby</c>/<c>setBaby</c>: a baby is half again as fast and has the baby box. Plain state, so a
    /// spawner can set it before or after the zombie enters a world.
    /// </summary>
    public bool IsBaby {
        get => Meta.Baby ?? false;
        set {
            Meta = Meta with { Baby = value };
            RemoveAttributeModifier(Attribute.MovementSpeed, SpeedModifierBabyId);
            if (value) {
                AddAttributeModifier(Attribute.MovementSpeed, SpeedModifierBaby);
            }

            BoundingBox = new Aabb(new Vec3<double>(BbWidth * -0.5, 0.0, BbWidth * -0.5),
                new Vec3<double>(BbWidth, BbHeight, BbWidth));
        }
    }

    /// <summary><c>BABY_DIMENSIONS</c>: 0.49 by 0.98, the same for every zombie.</summary>
    public override float BbWidth => IsBaby ? 0.49f : base.BbWidth;

    public override float BbHeight => IsBaby ? 0.98f : base.BbHeight;

    /// <summary>
    /// <c>Zombie.populateDefaultEquipmentSlots</c>: the armour roll, then one in a hundred (one in twenty
    /// on hard) a weapon: a sword or a spear one time in six each, a shovel otherwise.
    /// </summary>
    public override void PopulateDefaultEquipmentSlots(RandomSource random, float specialMultiplier, bool hard) {
        base.PopulateDefaultEquipmentSlots(random, specialMultiplier, hard);
        if (random.NextFloat() < (hard ? 0.05f : 0.01f)) {
            int rand = random.NextInt(6);
            Minecraft.Data.Items.IItem weapon = rand == 0 ? Item.IronSword : rand == 1 ? Item.IronSpear : Item.IronShovel;
            SetEquipmentItem(Minecraft.Schemas.Entities.EquipmentSlot.MainHand, new ItemStack(weapon));
        }
    }

    /// <summary>
    /// <c>canBreakDoors</c>, which hard difficulty, a leader and one zombie in ten on a hard enough day
    /// get. Only meaningful for a mob that walks, as vanilla's setter checks.
    /// </summary>
    public bool CanBreakDoors {
        get;
        set {
            field = value;
            if (World != null) {
                Navigation.CanOpenDoors = value;
            }
        }
    }

    protected override void AfterEnteringWorld(World world) {
        base.AfterEnteringWorld(world);
        if (CanBreakDoors) {
            Navigation.CanOpenDoors = true;
        }
    }

    /// <summary>
    /// The value of the <c>minecraft:reinforcement_caller_charge</c> modifier, which every call for help
    /// lowers by five points. Kept here because a modifier's value cannot be read back.
    /// </summary>
    public double ReinforcementCallerCharge { get; set; }

    /// <summary>Ticks with its eyes in water, vanilla's <c>InWaterTime</c>.</summary>
    public int InWaterTime { get; set; }

    /// <summary>Ticks left of the turn into a drowned, or -1 while not turning, vanilla's <c>DrownedConversionTime</c>.</summary>
    public int DrownedConversionTime { get; set; } = -1;

    /// <summary><c>isUnderWaterConverting</c>, the flag the client shakes it for.</summary>
    public bool IsUnderWaterConverting => Meta.DrownedConversion ?? false;

    public void SetUnderWaterConverting(bool converting) {
        if (IsUnderWaterConverting != converting) {
            Meta = Meta with { DrownedConversion = converting };
        }
    }

    /// <summary><c>convertsInWater</c>: a zombie and a husk do, the others do not.</summary>
    public virtual bool ConvertsInWater => true;

    /// <summary><c>convertsToWhenDrowning</c>.</summary>
    public virtual IEntityType ConvertsToWhenDrowning => EntityType.Drowned;

    /// <summary><c>getConversionSound</c>, the level event the client plays it with.</summary>
    public virtual int ConversionSound => 1040;

    /// <summary>
    /// <c>getBaseExperienceReward</c>: a baby is worth two and a half times as much. Vanilla scales the
    /// field itself on every call, so a second call compounds; that is kept.
    /// </summary>
    public override int BaseExperienceReward() {
        if (IsBaby) {
            XpReward = (int)(XpReward * 2.5);
        }

        return base.BaseExperienceReward();
    }

    /// <summary>
    /// <c>doHurtTarget</c>: a burning zombie with an empty hand passes the fire on, more often as the local
    /// difficulty climbs, for two seconds a difficulty step.
    /// </summary>
    public override bool DoHurtTarget(World world, LivingEntity target) {
        bool result = base.DoHurtTarget(world, target);
        if (result) {
            float difficulty = Spawning.DifficultyInstance.At(world, Position.ToBlockPos()).EffectiveDifficulty;
            if (GetItemInHand(Hand.MainHand).IsAir() && EntityFluids.FireTicks(this) > 0 && !Type.FireImmune
                && Random.NextFloat() < difficulty * 0.3f) {
                EntityFluids.IgniteForTicks(target, Mth.Floor(2 * (int)difficulty * 20.0f));
            }
        }

        return result;
    }

    /// <summary>
    /// <c>Entity.isEyeInFluid(WATER)</c>: the block at the eyes holds water that reaches above them. A
    /// boat over it does not count upstream; there are no boats here.
    /// </summary>
    public bool IsEyeInWater(World world) {
        double eyeY = Position.Y + (float)Type.EyeHeight;
        Vec3<int> eye = new(Mth.Floor(Position.X), Mth.Floor(eyeY), Mth.Floor(Position.Z));
        FluidBlockData.Entry state = FluidBlockData.Get(world.Server.Registry,
            world.GetBlockStateIdOr(eye.X, eye.Y, eye.Z, Block.Air.StateId));
        if (!state.Fluid.IsSame(Minecraft.Fluids.FluidKind.Water)) {
            return false;
        }

        FluidBlockData.Entry above = FluidBlockData.Get(world.Server.Registry,
            world.GetBlockStateIdOr(eye.X, eye.Y + 1, eye.Z, Block.Air.StateId));
        double height = above.Fluid.IsSame(Minecraft.Fluids.FluidKind.Water) ? 1.0 : state.Fluid.OwnHeight;
        return eye.Y + height > eyeY;
    }

    /// <summary>
    /// <c>Mob.convertTo</c> with <c>ConversionParams.single(this, true, true)</c>: a new mob of
    /// <paramref name="type"/> where this one stands, wearing what this one wore with the same drop
    /// chances, the same baby, name and handedness, and this one gone. Null when the type is not a mob
    /// this framework builds.
    /// </summary>
    public Mob? ConvertTo(World world, IEntityType type) {
        if (Animals.Mobs.Create(type) is not Mob converted) {
            return null;
        }

        converted.Position = Position;
        converted.Yaw = Yaw;
        converted.Pitch = Pitch;
        converted.HeadYaw = HeadYaw;
        converted.BodyYaw = BodyYaw;
        converted.LeftHanded = LeftHanded;
        converted.NoAi = NoAi;
        converted.CanPickUpLoot = CanPickUpLoot;
        converted.Meta = converted.Meta with {
            CustomName = base.Meta.CustomName, CustomNameVisible = base.Meta.CustomNameVisible, Silent = base.Meta.Silent
        };

        foreach (Minecraft.Schemas.Entities.EquipmentSlot slot in Enum.GetValues<Minecraft.Schemas.Entities.EquipmentSlot>()) {
            ItemStack item = GetEquipmentItem(slot);
            if (!item.IsAir()) {
                converted.SetEquipmentItem(slot, item);
            }

            converted.SetDropChance(slot, DropChance(slot));
        }

        if (converted is Zombie zombie) {
            zombie.IsBaby = IsBaby;
        }

        Despawn();
        world.Spawn(converted);
        return converted;
    }

    /// <summary>The level event for a conversion sound, at the mob's block.</summary>
    protected void PlayLevelEvent(World world, int levelEvent) {
        world.SendPacket(new ClientBoundWorldEventPacket {
            Event = levelEvent,
            Location = Position.ToBlockPos(),
            Data = 0,
            DisableRelativeVolume = false
        });
    }

    /// <summary>
    /// The drowning half of <c>Zombie.tick</c>, its <c>ConversionTracker</c>: thirty seconds with its eyes
    /// under water starts a fifteen second turn into <see cref="ConvertsToWhenDrowning"/>. Surfacing at
    /// any point, the turn included, calls the whole thing off.
    /// </summary>
    public void TickDrowning(World world) {
        if (!ConvertsInWater || !IsAlive || NoAi) {
            return;
        }

        if (!IsEyeInWater(world)) {
            InWaterTime = -1;
            SetUnderWaterConverting(false);
            return;
        }

        if (IsUnderWaterConverting) {
            DrownedConversionTime--;
            if (DrownedConversionTime < 0 && ConvertTo(world, ConvertsToWhenDrowning) is { } converted
                && !(converted.Meta.Silent ?? false)) {
                PlayLevelEvent(world, ConversionSound);
            }

            return;
        }

        InWaterTime++;
        if (InWaterTime >= InWaterTimeToConvert) {
            DrownedConversionTime = ConversionDuration;
            SetUnderWaterConverting(true);
        }
    }
}

/// <summary>
/// Vanilla's <c>Husk</c>: it does not burn (it is not in <c>minecraft:burn_in_daylight</c>), an empty
/// handed hit leaves the target hungry, and it drowns into a zombie.
/// </summary>
/// <remarks>Its camel and parched rider are a spawn time thing and the spawning port's.</remarks>
public class Husk(IEntityType? type = null) : Zombie(type ?? EntityType.Husk) {
    public override IEntityType ConvertsToWhenDrowning => EntityType.Zombie;

    public override int ConversionSound => 1041;

    /// <summary><c>doHurtTarget</c>: seven seconds of hunger a difficulty step.</summary>
    public override bool DoHurtTarget(World world, LivingEntity target) {
        bool result = base.DoHurtTarget(world, target);
        if (result && GetItemInHand(Hand.MainHand).IsAir()) {
            float difficulty = Spawning.DifficultyInstance.At(world, Position.ToBlockPos()).EffectiveDifficulty;
            if (EffectImmunity.CanBeAffected(target, PotionEffectType.Hunger)) {
                target.Effects.Add(new PotionEffect(PotionEffectType.Hunger, 0, 140 * (int)difficulty, false, true, true));
            }
        }

        return result;
    }
}
