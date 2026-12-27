using ManagedServer.Ai.Targeting;
using ManagedServer.Entities.Types;
using Minecraft.Data.Generated;
using Minecraft.Schemas;
using Minecraft.Schemas.Items;
using Attribute = Minecraft.Data.Generated.Attribute;

namespace ManagedServer.Ai.Goals.Impl;

/// <summary>
/// Follow a player holding something tasty, vanilla's <c>TemptGoal</c>: the nearest player within the
/// <c>minecraft:tempt_range</c> attribute with the item in either hand, stopping two and a half blocks
/// short. After it lets go it will not be tempted again for five seconds.
/// </summary>
public class TemptGoal : Goal {
    private const double DefaultStopDistance = 2.5;

    protected readonly Mob Mob;
    protected readonly double SpeedModifier;
    private readonly Func<ItemStack, bool> _items;
    private readonly bool _canScare;
    private readonly double _stopDistance;
    private readonly TargetingConditions _conditions;

    private double _px, _py, _pz;
    private double _pRotX, _pRotY;
    private int _calmDown;

    protected Player? Player;

    public TemptGoal(Mob mob, double speedModifier, Func<ItemStack, bool> items, bool canScare,
        double stopDistance = DefaultStopDistance) {
        Mob = mob;
        SpeedModifier = speedModifier;
        _items = items;
        _canScare = canScare;
        _stopDistance = stopDistance;
        SetFlags(GoalFlag.Move | GoalFlag.Look);
        _conditions = TargetingConditions.ForNonCombat().IgnoreLineOfSight().Selecting(ShouldFollow);
    }

    public bool IsRunning { get; private set; }

    public override bool CanUse() {
        if (_calmDown > 0) {
            _calmDown--;
            return false;
        }

        Player = NearestPlayer(_conditions.WithRange(Mob.GetAttributeValue(Attribute.TemptRange)));
        return Player != null;
    }

    /// <summary>
    /// The selector, behind <c>TargetingConditions.test</c>'s <c>canBeSeenByAnyone</c>, which is what
    /// keeps a spectator from leading a herd; <see cref="TargetingConditions"/> only asks a target to be
    /// alive.
    /// </summary>
    private bool ShouldFollow(LivingEntity target) {
        if (target is Player { GameMode: GameMode.Spectator }) {
            return false;
        }

        return _items(target.GetItemInHand(Hand.MainHand)) || _items(target.GetItemInHand(Hand.OffHand));
    }

    /// <summary><c>Level.getNearestPlayer(TargetingConditions, LivingEntity)</c>: strictly nearer wins.</summary>
    private Player? NearestPlayer(TargetingConditions conditions) {
        if (Mob.World is not { } world) {
            return null;
        }

        Player? nearest = null;
        double best = -1.0;

        foreach (Player player in world.Players.Snapshot) {
            if (!conditions.Test(Mob, player)) {
                continue;
            }

            double distance = BreedGoal.DistanceSqr(player, Mob);
            if (best == -1.0 || distance < best) {
                best = distance;
                nearest = player;
            }
        }

        return nearest;
    }

    public override bool CanContinueToUse() {
        if (_canScare && Player != null) {
            if (BreedGoal.DistanceSqr(Mob, Player) < 36.0) {
                double dx = Player.Position.X - _px, dy = Player.Position.Y - _py, dz = Player.Position.Z - _pz;
                if (dx * dx + dy * dy + dz * dz > 0.010000000000000002) {
                    return false;
                }

                if (Math.Abs(Player.Pitch.Degrees - _pRotX) > 5.0 || Math.Abs(Player.Yaw.Degrees - _pRotY) > 5.0) {
                    return false;
                }
            }
            else {
                _px = Player.Position.X;
                _py = Player.Position.Y;
                _pz = Player.Position.Z;
            }

            _pRotX = Player.Pitch.Degrees;
            _pRotY = Player.Yaw.Degrees;
        }

        return CanUse();
    }

    public override void Start() {
        if (Player != null) {
            _px = Player.Position.X;
            _py = Player.Position.Y;
            _pz = Player.Position.Z;
        }

        IsRunning = true;
    }

    public override void Stop() {
        Player = null;
        Mob.Navigation.Stop();
        _calmDown = ReducedTickDelay(100);
        IsRunning = false;
    }

    public override void Tick() {
        if (Player is not { } player) {
            return;
        }

        Mob.LookControl.SetLookAt(player, Mob.MaxHeadYRot + 20, Mob.MaxHeadXRot);

        if (BreedGoal.DistanceSqr(Mob, player) < _stopDistance * _stopDistance) {
            Mob.Navigation.Stop();
        }
        else {
            Mob.Navigation.MoveTo(player, SpeedModifier);
        }
    }

    /// <summary>A tempt predicate for an item tag, vanilla's <c>i -&gt; i.is(tag)</c>.</summary>
    public static Func<ItemStack, bool> InTag(Mob mob, Identifier tag) {
        return stack => !stack.IsAir() && mob.World is { } world
                                       && world.Server.Registry.Items.Tags.Contains(world.Server.Registry, tag, stack.Type.Identifier);
    }

    /// <summary>A tempt predicate for one item, vanilla's <c>i -&gt; i.is(item)</c>.</summary>
    public static Func<ItemStack, bool> Is(Identifier item) {
        return stack => stack.Type.Identifier == item;
    }
}
