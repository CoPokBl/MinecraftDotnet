using ManagedServer.Entities.Types;
using ManagedServer.Entities.Types.Water;
using Minecraft.Physics;

namespace ManagedServer.Ai.Goals.Impl;

/// <summary>
/// Vanilla's <c>FollowFlockLeaderGoal</c>: a schooling fish with no followers of its own joins a school
/// within eight blocks, or starts one, every ten seconds or so, and then paths to its leader every ten
/// ticks while it is within eleven blocks of it.
/// <p/>
/// The candidates are the fish of the same class, in the order the entity manager returns them; vanilla's
/// order is its entity sections', so which of several leaders a fish joins can differ.
/// </summary>
public class FollowFlockLeaderGoal : Goal {
    private readonly AbstractSchoolingFish _mob;
    private int _timeToRecalcPath;
    private int _nextStartTick;

    public FollowFlockLeaderGoal(AbstractSchoolingFish mob) {
        _mob = mob;
        _nextStartTick = NextStartTick(mob);
    }

    /// <summary>The modulo is upstream: the delay is 200 plus at most 19, halved.</summary>
    protected int NextStartTick(AbstractSchoolingFish mob) {
        return ReducedTickDelay(200 + mob.Random.NextInt(200) % 20);
    }

    public override bool CanUse() {
        if (_mob.HasFollowers) {
            return false;
        }

        if (_mob.IsFollower) {
            return true;
        }

        if (_nextStartTick > 0) {
            _nextStartTick--;
            return false;
        }

        _nextStartTick = NextStartTick(_mob);
        if (_mob.Manager == null) {
            return false;
        }

        Box box = new Box(_mob.BoundingBox).Translate(_mob.Position).Inflate(8.0, 8.0, 8.0);
        List<AbstractSchoolingFish> candidates = [];
        foreach (Entity entity in _mob.Manager.GetEntitiesInBox(box)) {
            if (entity is AbstractSchoolingFish fish && fish.GetType() == _mob.GetType() && (fish.CanBeFollowed || !fish.IsFollower)) {
                candidates.Add(fish);
            }
        }

        AbstractSchoolingFish leader = candidates.FirstOrDefault(f => f.CanBeFollowed) ?? _mob;
        leader.AddFollowers(candidates.Where(f => !f.IsFollower));
        return _mob.IsFollower;
    }

    public override bool CanContinueToUse() {
        return _mob.IsFollower && _mob.InRangeOfLeader;
    }

    public override void Start() {
        _timeToRecalcPath = 0;
    }

    public override void Stop() {
        _mob.StopFollowing();
    }

    public override void Tick() {
        if (--_timeToRecalcPath <= 0) {
            _timeToRecalcPath = AdjustedTickDelay(10);
            _mob.PathToLeader();
        }
    }
}
