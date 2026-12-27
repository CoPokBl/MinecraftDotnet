using ManagedServer.Ai.Control;
using ManagedServer.Ai.Goals;
using ManagedServer.Ai.Goals.Impl;
using ManagedServer.Ai.Util;
using ManagedServer.Entities.Types.Projectiles;
using ManagedServer.Fluids;
using ManagedServer.Projectiles;
using ManagedServer.Worlds;
using Minecraft.Data.Entities;
using Minecraft.Data.Generated;
using Minecraft.Data.Sounds;
using Minecraft.Fluids;
using Minecraft.Packets.Play.ClientBound;
using Minecraft.Schemas;
using Minecraft.Schemas.Items;
using Minecraft.Schemas.Sound;
using Minecraft.Schemas.Vec;
using Attribute = Minecraft.Data.Generated.Attribute;

namespace ManagedServer.Entities.Types.Monsters;

/// <summary>
/// Vanilla's <c>Drowned</c>: a zombie at home in water. It swims after a target that is in the water,
/// throws its trident if it holds one, and by day heads for water.
/// </summary>
/// <remarks>
/// Short of vanilla in two places, both the water movement the framework does not have yet:
/// <c>travelInWater</c> (which a swimming drowned overrides to a slow, drag free swim) and
/// <c>AmphibiousPathNavigation</c>. A drowned paths with the ground navigation and moves through water
/// the way everything does here, so it swims on its move control's pushes alone. <c>DrownedGoToBeachGoal</c>
/// needs <c>MoveToBlockGoal</c>, which is not ported.
/// </remarks>
public class Drowned : Zombie, IRangedAttackMob {
    public Drowned(IEntityType? type = null) : base(type ?? EntityType.Drowned) {
        SetPathfindingMalus(PathType.Water, 0.0f);
    }

    protected override MoveControl CreateMoveControl() => new DrownedMoveControl(this);

    public override bool ConvertsInWater => false;

    /// <summary>
    /// <c>Drowned.populateDefaultEquipmentSlots</c>: one in ten a trident, five times in eight of those, or
    /// a fishing rod. No armour roll.
    /// </summary>
    public override void PopulateDefaultEquipmentSlots(RandomSource random, float specialMultiplier, bool hard) {
        if (random.NextFloat() > 0.9) {
            int rand = random.NextInt(16);
            SetEquipmentItem(Minecraft.Schemas.Entities.EquipmentSlot.MainHand,
                new ItemStack(rand < 10 ? Item.Trident : Item.FishingRod));
        }
    }

    /// <summary>Whether it is heading for the surface, vanilla's <c>searchingForLand</c>.</summary>
    public bool SearchingForLand { get; set; }

    /// <summary>
    /// Overrides <see cref="ProjectileWeapons.RangedAttackUncertainty"/> when non negative, vanilla's
    /// <c>rangedAttackUncertainty</c> field, which a test sets to aim straight.
    /// </summary>
    public float RangedAttackUncertaintyOverride { get; set; } = -1.0f;

    /// <summary><c>okTarget</c>: by night anything, by day only something in the water.</summary>
    public bool OkTarget(LivingEntity? target) {
        return target != null && World is { } world && (!SunGoals.IsBrightOutside(world) || EntityFluids.IsIn(world, target, FluidKind.Water));
    }

    /// <summary><c>wantsToSwim</c>: heading for the surface, or after something in the water.</summary>
    public bool WantsToSwim() {
        if (SearchingForLand) {
            return true;
        }

        return Target is { } target && World is { } world && EntityFluids.IsIn(world, target, FluidKind.Water);
    }

    /// <summary><c>closeToNextPos</c>: within two blocks of where the path ends.</summary>
    public bool CloseToNextPos() {
        if (Navigation.Path is not { } path) {
            return false;
        }

        Vec3<int> pos = path.Target;
        double dx = pos.X - Position.X, dy = pos.Y - Position.Y, dz = pos.Z - Position.Z;
        return dx * dx + dy * dy + dz * dz < 4.0;
    }

    /// <summary>
    /// <c>performRangedAttack</c>: its own trident, or a new one if it is somehow throwing without, aimed a
    /// third of the way up the target and lifted for the drop.
    /// </summary>
    public void PerformRangedAttack(LivingEntity target, float power) {
        World world = World!;
        ItemStack held = GetItemInHand(Hand.MainHand);
        ItemStack trident = held.Type.Identifier == Item.Trident.Identifier ? held : new ItemStack(Item.Trident);
        ThrownTrident thrown = new(trident.WithCount(1)) {
            Position = new Vec3<double>(Position.X, ProjectileWeapons.EyeY(this) - 0.1f, Position.Z)
        };
        thrown.Owner = this;

        double xd = target.Position.X - Position.X;
        double yd = target.Position.Y + target.BbHeight * 0.3333333333333333 - thrown.Position.Y;
        double zd = target.Position.Z - Position.Z;
        double distanceToTarget = Math.Sqrt(xd * xd + zd * zd);
        float uncertainty = RangedAttackUncertaintyOverride < 0.0f
            ? ProjectileWeapons.RangedAttackUncertainty(world.Difficulty)
            : RangedAttackUncertaintyOverride;
        thrown.Shoot(xd, yd + distanceToTarget * 0.2f, zd, 1.6f, uncertainty);
        ProjectileWeapons.Spawn(world, thrown, trident);

        SendToViewers(new ClientBoundSoundEffectPacket(SoundType.DrownedShoot, SoundCategory.Hostile, Position, 1.0f,
            1.0f / (Random.NextFloat() * 0.4f + 0.8f), System.Random.Shared.NextInt64()));
    }
}

/// <summary>
/// <c>Drowned.DrownedMoveControl</c>: swimming toward the wanted position by pushing the velocity, with a
/// little lift when the target is above or it is surfacing; out of the water, an extra pull down and the
/// ordinary walk.
/// </summary>
public class DrownedMoveControl(Drowned drowned) : MoveControl(drowned) {
    public override void Tick() {
        LivingEntity? target = drowned.Target;
        if (drowned.WantsToSwim() && drowned.IsInWater) {
            if (target != null && target.Position.Y > drowned.Position.Y || drowned.SearchingForLand) {
                drowned.Velocity = drowned.Velocity + new Vec3<double>(0.0, 0.002, 0.0);
            }

            if (CurrentOperation != Operation.MoveTo || drowned.Navigation.IsDone) {
                drowned.Speed = 0.0f;
                return;
            }

            double xd = WantedX - drowned.Position.X;
            double yd = WantedY - drowned.Position.Y;
            double zd = WantedZ - drowned.Position.Z;
            double dd = Math.Sqrt(xd * xd + yd * yd + zd * zd);
            yd /= dd;
            float yRotD = (float)(Mth.Atan2(zd, xd) * Mth.RadToDeg) - 90.0f;
            drowned.Yaw = Angle.FromDegrees(RotLerp(drowned.Yaw.DegreesF, yRotD, 90.0f));
            drowned.BodyYaw = drowned.Yaw;
            float targetSpeed = (float)(SpeedModifier * drowned.GetAttributeValue(Attribute.MovementSpeed));
            float newSpeed = Mth.Lerp(0.125f, drowned.Speed, targetSpeed);
            drowned.Speed = newSpeed;
            drowned.Velocity = drowned.Velocity + new Vec3<double>(newSpeed * xd * 0.005, newSpeed * yd * 0.1, newSpeed * zd * 0.005);
            return;
        }

        if (!drowned.OnGround) {
            drowned.Velocity = drowned.Velocity + new Vec3<double>(0.0, -0.008, 0.0);
        }

        base.Tick();
    }
}

/// <summary><c>Drowned.DrownedAttackGoal</c>: the zombie attack, only at a target it is happy to chase.</summary>
public class DrownedAttackGoal(Drowned drowned, double speedModifier, bool trackTarget)
    : ZombieAttackGoal(drowned, speedModifier, trackTarget) {
    public override bool CanUse() => base.CanUse() && drowned.OkTarget(drowned.Target);

    public override bool CanContinueToUse() => base.CanContinueToUse() && drowned.OkTarget(drowned.Target);
}

/// <summary>
/// <c>Drowned.DrownedGoToWaterGoal</c>: by day, out of the water, path to the first of ten random water
/// blocks within ten across and two up to five down.
/// </summary>
public class DrownedGoToWaterGoal : Goal {
    private readonly Drowned _mob;
    private readonly double _speedModifier;
    private double _wantedX, _wantedY, _wantedZ;

    public DrownedGoToWaterGoal(Drowned mob, double speedModifier) {
        _mob = mob;
        _speedModifier = speedModifier;
        SetFlags(GoalFlag.Move);
    }

    public override bool CanUse() {
        if (_mob.World is not { } world || !SunGoals.IsBrightOutside(world) || _mob.IsInWater) {
            return false;
        }

        RandomSource random = _mob.Random;
        Vec3<int> pos = _mob.Position.ToBlockPos();
        for (int i = 0; i < 10; i++) {
            int x = random.NextInt(20) - 10;
            int y = 2 - random.NextInt(8);
            int z = random.NextInt(20) - 10;
            Vec3<int> candidate = new(pos.X + x, pos.Y + y, pos.Z + z);
            if (world.GetBlockOr(candidate, Block.Air).Identifier == Block.Water.Identifier) {
                _wantedX = candidate.X + 0.5;
                _wantedY = candidate.Y;
                _wantedZ = candidate.Z + 0.5;
                return true;
            }
        }

        return false;
    }

    public override bool CanContinueToUse() => !_mob.Navigation.IsDone;

    public override void Start() {
        _mob.Navigation.MoveTo(_wantedX, _wantedY, _wantedZ, _speedModifier);
    }
}

/// <summary>
/// <c>Drowned.DrownedSwimUpGoal</c>: by night, deep in the water, swim for a spot a block under the sea
/// level, giving up once no spot toward it can be found.
/// </summary>
public class DrownedSwimUpGoal(Drowned drowned, double speedModifier, int seaLevel) : Goal {
    private bool _stuck;

    public override bool CanUse() {
        return drowned.World is { } world && !SunGoals.IsBrightOutside(world) && drowned.IsInWater
               && drowned.Position.Y < seaLevel - 2;
    }

    public override bool CanContinueToUse() => CanUse() && !_stuck;

    public override void Tick() {
        if (drowned.Position.Y < seaLevel - 1 && (drowned.Navigation.IsDone || drowned.CloseToNextPos())) {
            Vec3<double>? next = RandomPos.GetPosTowards(drowned, 4, 8,
                new Vec3<double>(drowned.Position.X, seaLevel - 1, drowned.Position.Z), (float)(Math.PI / 2));
            if (next is not { } pos) {
                _stuck = true;
                return;
            }

            drowned.Navigation.MoveTo(pos.X, pos.Y, pos.Z, speedModifier);
        }
    }

    public override void Start() {
        drowned.SearchingForLand = true;
        _stuck = false;
    }

    public override void Stop() {
        drowned.SearchingForLand = false;
    }
}

/// <summary>
/// <c>Drowned.DrownedTridentAttackGoal</c>: <see cref="RangedAttackGoal"/> while holding a trident, held
/// up the whole time.
/// </summary>
public class DrownedTridentAttackGoal(Drowned drowned, double speedModifier, int attackInterval, float attackRadius)
    : RangedAttackGoal(drowned, drowned, speedModifier, attackInterval, attackInterval, attackRadius) {
    public override bool CanUse() {
        return base.CanUse() && drowned.GetItemInHand(Hand.MainHand).Type.Identifier == Item.Trident.Identifier;
    }

    public override void Start() {
        base.Start();
        drowned.Aggressive = true;
        drowned.StartUsingItem(Hand.MainHand);
    }

    public override void Stop() {
        base.Stop();
        drowned.StopUsingItem();
        drowned.Aggressive = false;
    }
}
