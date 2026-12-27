using ManagedServer.Ai.Targeting;
using ManagedServer.Entities.Types;
using ManagedServer.Entities.Types.Animals;
using Minecraft.Physics;

namespace ManagedServer.Ai.Goals.Impl;

/// <summary>
/// Find a partner in love and make a baby, vanilla's <c>BreedGoal</c>. Two animals in love within
/// eight blocks walk together, and once one has spent three seconds of goal ticks within three
/// blocks of the other it breeds.
/// </summary>
public class BreedGoal : Goal {
    private static readonly TargetingConditions PartnerTargeting =
        TargetingConditions.ForNonCombat().WithRange(8.0).IgnoreLineOfSight();

    protected readonly Animal Animal;
    private readonly Type _partnerClass;
    private readonly double _speedModifier;
    protected Animal? Partner;
    private int _loveTime;

    public BreedGoal(Animal animal, double speedModifier) : this(animal, speedModifier, animal.GetType()) { }

    public BreedGoal(Animal animal, double speedModifier, Type partnerClass) {
        Animal = animal;
        _speedModifier = speedModifier;
        _partnerClass = partnerClass;
        SetFlags(GoalFlag.Move | GoalFlag.Look);
    }

    public override bool CanUse() {
        if (!Animal.IsInLove) {
            return false;
        }

        Partner = FreePartner();
        return Partner != null;
    }

    public override bool CanContinueToUse() {
        return Partner is { IsAlive: true, IsInLove: true } partner && _loveTime < 60 && !PanicGoal.IsPanicking(partner);
    }

    public override void Stop() {
        Partner = null;
        _loveTime = 0;
    }

    public override void Tick() {
        if (Partner is not { } partner) {
            return;
        }

        Animal.LookControl.SetLookAt(partner, 10.0f, Animal.MaxHeadXRot);
        Animal.Navigation.MoveTo(partner, _speedModifier);
        _loveTime++;

        if (_loveTime >= AdjustedTickDelay(60) && DistanceSqr(Animal, partner) < 9.0) {
            Breed();
        }
    }

    /// <summary>
    /// <c>getFreePartner</c>: the closest animal of the partner class it can mate with that is not
    /// panicking. Strictly closer wins, so the first of two equally close is kept.
    /// </summary>
    private Animal? FreePartner() {
        if (Animal.Manager == null) {
            return null;
        }

        Box search = new Box(Animal.BoundingBox).Translate(Animal.Position).Inflate(8.0);
        double best = double.MaxValue;
        Animal? partner = null;

        foreach (Entity candidate in Animal.Manager.GetEntitiesInBox(search)) {
            if (candidate is not Animal other || !_partnerClass.IsInstanceOfType(other)
                || !PartnerTargeting.Test(Animal, other)) {
                continue;
            }

            if (Animal.CanMate(other) && !PanicGoal.IsPanicking(other) && DistanceSqr(Animal, other) < best) {
                partner = other;
                best = DistanceSqr(Animal, other);
            }
        }

        return partner;
    }

    protected virtual void Breed() {
        if (Animal.World is { } world && Partner != null) {
            Animal.SpawnChildFromBreeding(world, Partner);
        }
    }

    internal static double DistanceSqr(Entity a, Entity b) {
        double dx = a.Position.X - b.Position.X;
        double dy = a.Position.Y - b.Position.Y;
        double dz = a.Position.Z - b.Position.Z;
        return dx * dx + dy * dy + dz * dz;
    }
}
