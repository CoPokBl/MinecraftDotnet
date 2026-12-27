using ManagedServer.Entities.Types;
using ManagedServer.Entities.Types.Animals;
using Minecraft.Physics;

namespace ManagedServer.Ai.Goals.Impl;

/// <summary>
/// A baby keeps near the closest grown animal of its kind, vanilla's <c>FollowParentGoal</c>: it sets
/// off when that adult is more than three blocks away and gives up past sixteen.
/// </summary>
public class FollowParentGoal : Goal {
    private readonly Animal _animal;
    private readonly double _speedModifier;
    private Animal? _parent;
    private int _timeToRecalcPath;

    public FollowParentGoal(Animal animal, double speedModifier) {
        _animal = animal;
        _speedModifier = speedModifier;
    }

    /// <summary>
    /// The scan is <c>getEntitiesOfClass</c> over the animal's own class, so subclasses count, and the
    /// comparison is <c>!(d &gt; closest)</c>: of two equally near adults the later one wins.
    /// </summary>
    public override bool CanUse() {
        if (_animal.Age >= 0 || _animal.Manager == null) {
            return false;
        }

        Box search = new Box(_animal.BoundingBox).Translate(_animal.Position).Inflate(8.0, 4.0, 8.0);
        Animal? closest = null;
        double closestDistSqr = double.MaxValue;

        foreach (Entity candidate in _animal.Manager.GetEntitiesInBox(search)) {
            if (candidate is not Animal parent || !_animal.GetType().IsInstanceOfType(parent) || parent.Age < 0) {
                continue;
            }

            double distSqr = BreedGoal.DistanceSqr(_animal, parent);
            if (!(distSqr > closestDistSqr)) {
                closestDistSqr = distSqr;
                closest = parent;
            }
        }

        if (closest == null || closestDistSqr < 9.0) {
            return false;
        }

        _parent = closest;
        return true;
    }

    public override bool CanContinueToUse() {
        if (_animal.Age >= 0 || _parent is not { IsAlive: true } parent) {
            return false;
        }

        double distSqr = BreedGoal.DistanceSqr(_animal, parent);
        return !(distSqr < 9.0) && !(distSqr > 256.0);
    }

    public override void Start() {
        _timeToRecalcPath = 0;
    }

    public override void Stop() {
        _parent = null;
    }

    public override void Tick() {
        if (--_timeToRecalcPath <= 0 && _parent != null) {
            _timeToRecalcPath = AdjustedTickDelay(10);
            _animal.Navigation.MoveTo(_parent, _speedModifier);
        }
    }
}
