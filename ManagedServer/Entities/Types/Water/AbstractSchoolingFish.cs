using ManagedServer.Worlds;
using Minecraft.Data.Entities;
using Minecraft.Physics;
using Minecraft.Schemas.Entities.Meta.Types;

namespace ManagedServer.Entities.Types.Water;

/// <summary>
/// Vanilla's <c>AbstractSchoolingFish</c>: a leader with up to <see cref="MaxSchoolSize"/> followers, and
/// a follower that paths to its leader instead of wandering.
/// </summary>
public abstract class AbstractSchoolingFish(IEntityType type, FishMeta? meta = null) : AbstractFish(type, meta) {
    private AbstractSchoolingFish? _leader;
    private int _schoolSize = 1;

    /// <summary><c>getMaxSchoolSize</c>: <c>Mob.getMaxSpawnClusterSize</c>'s four unless overridden.</summary>
    public virtual int MaxSchoolSize => 4;

    public override bool CanRandomSwim => !IsFollower;

    public bool IsFollower => _leader is { IsAlive: true };

    public bool HasFollowers => _schoolSize > 1;

    public bool CanBeFollowed => HasFollowers && _schoolSize < MaxSchoolSize;

    public bool InRangeOfLeader {
        get {
            double dx = _leader!.Position.X - Position.X, dy = _leader.Position.Y - Position.Y, dz = _leader.Position.Z - Position.Z;
            return dx * dx + dy * dy + dz * dz <= 121.0;
        }
    }

    public AbstractSchoolingFish StartFollowing(AbstractSchoolingFish leader) {
        _leader = leader;
        leader._schoolSize++;
        return leader;
    }

    public void StopFollowing() {
        _leader!._schoolSize--;
        _leader = null;
    }

    public void PathToLeader() {
        if (IsFollower) {
            Navigation.MoveTo(_leader!, 1.0);
        }
    }

    /// <summary>The limit counts the leader itself if it is among them, and the leader is then skipped.</summary>
    public void AddFollowers(IEnumerable<AbstractSchoolingFish> fish) {
        foreach (AbstractSchoolingFish other in fish.Take(MaxSchoolSize - _schoolSize)) {
            if (!ReferenceEquals(other, this)) {
                other.StartFollowing(this);
            }
        }
    }

    /// <summary>
    /// The tail of <c>AbstractSchoolingFish.tick</c>: one tick in two hundred, from the level's random, a
    /// leader with nothing of its kind within eight blocks forgets its school.
    /// </summary>
    public override void TickTail(World world) {
        base.TickTail(world);
        if (!HasFollowers || world.Random.NextInt(200) != 1 || Manager == null) {
            return;
        }

        Box box = new Box(BoundingBox).Translate(Position).Inflate(8.0, 8.0, 8.0);
        int neighbours = Manager.GetEntitiesInBox(box, e => e.GetType() == GetType()).Length;
        if (neighbours <= 1) {
            _schoolSize = 1;
        }
    }

    /// <summary>The school half of <c>finalizeSpawn</c>: the first of a group leads and the rest follow it.</summary>
    public AbstractSchoolingFish JoinSpawnGroup(AbstractSchoolingFish? groupLeader) {
        if (groupLeader == null) {
            return this;
        }

        StartFollowing(groupLeader);
        return groupLeader;
    }
}
