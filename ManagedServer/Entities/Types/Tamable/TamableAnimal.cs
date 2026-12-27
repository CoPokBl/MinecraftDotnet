using ManagedServer.Ai.Goals.Impl;
using ManagedServer.Entities.Types.Animals;
using ManagedServer.Interaction;
using ManagedServer.Pathfinding;
using ManagedServer.Physics;
using ManagedServer.Worlds;
using Minecraft.Data.Entities;
using Minecraft.Data.Generated;
using Minecraft.Data.Particles;
using Minecraft.Packets.Play.ClientBound;
using Minecraft.Physics;
using Minecraft.Schemas;
using Minecraft.Schemas.Entities.Meta.Types;
using Minecraft.Schemas.Items;
using Minecraft.Schemas.Vec;

namespace ManagedServer.Entities.Types.Tamable;

/// <summary>
/// Vanilla's <c>TamableAnimal</c>: an owner by UUID, the tame and sitting bits of the synched flags, the
/// order to sit (which is saved and is not the pose), and the teleport to the owner a following pet does
/// when it falls twelve blocks behind.
/// </summary>
public abstract class TamableAnimal : Animal {
    private const sbyte FlagSitting = 1;
    private const sbyte FlagTame = 4;

    protected TamableAnimal(IEntityType type, TamableMeta? meta = null)
        : base(type, meta ?? new TamableMeta(TameFlags: 0, Owner: Optional<Guid>.Empty)) { }

    private TamableMeta TameMeta => (TamableMeta)Meta;

    private sbyte Flags => TameMeta.TameFlags ?? 0;

    private void SetFlag(sbyte flag, bool value) {
        sbyte updated = (sbyte)(value ? Flags | flag : Flags & ~flag);
        if (updated != Flags) {
            Meta = TameMeta with { TameFlags = updated };
        }
    }

    public bool IsTame => (Flags & FlagTame) != 0;

    /// <summary><c>setTame</c>; the side effects are a subclass's, a wolf's health and damage.</summary>
    public void SetTame(bool tame, bool includeSideEffects) {
        SetFlag(FlagTame, tame);
        if (includeSideEffects) {
            ApplyTamingSideEffects();
        }
    }

    protected virtual void ApplyTamingSideEffects() { }

    /// <summary><c>isInSittingPose</c>: what the client draws.</summary>
    public bool InSittingPose {
        get => (Flags & FlagSitting) != 0;
        set => SetFlag(FlagSitting, value);
    }

    /// <summary><c>orderedToSit</c>: what the owner asked for, which <c>SitWhenOrderedToGoal</c> turns into the pose.</summary>
    public bool OrderedToSit { get; set; }

    public Guid? OwnerUuid {
        get => TameMeta.Owner is { Present: true } owner ? owner.Value : null;
        set => Meta = TameMeta with { Owner = value is { } id ? new Optional<Guid>(true, id) : Optional<Guid>.Empty };
    }

    /// <summary><c>getOwner</c>: the owner if it is a living entity in this world.</summary>
    public LivingEntity? Owner {
        get {
            if (OwnerUuid is not { } id || World is not { } world) {
                return null;
            }

            foreach (Player player in world.Players) {
                if (player.Uuid == id) {
                    return player;
                }
            }

            return Manager?.GetEntities().OfType<LivingEntity>().FirstOrDefault(e => e.Uuid == id);
        }
    }

    public bool IsOwnedBy(LivingEntity entity) {
        return ReferenceEquals(entity, Owner);
    }

    /// <summary><c>tame</c>: tame, with the side effects, and owned by the player.</summary>
    public virtual void Tame(Player player) {
        SetTame(true, true);
        OwnerUuid = player.Uuid;
    }

    /// <summary><c>TamableAnimal.canAttack</c>: never its owner.</summary>
    public override bool CanAttack(LivingEntity target) {
        return !IsOwnedBy(target) && base.CanAttack(target);
    }

    /// <summary><c>wantsToAttack</c>: whether to help the owner against this target.</summary>
    public virtual bool WantsToAttack(LivingEntity target, LivingEntity owner) {
        return true;
    }

    /// <summary>
    /// <c>unableToMoveToOwner</c>. Nothing rides anything here and there are no leashes, so it is ordered
    /// to sit or an owner in spectator.
    /// </summary>
    public bool UnableToMoveToOwner => OrderedToSit || Owner is Player { GameMode: GameMode.Spectator };

    /// <summary><c>shouldTryTeleportToOwner</c>: twelve blocks or further.</summary>
    public bool ShouldTryTeleportToOwner => Owner is { } owner && DistanceSqr(owner.Position, Position) >= 144.0;

    /// <summary><c>canFlyToOwner</c>: a parrot may land on leaves.</summary>
    protected virtual bool CanFlyToOwner => false;

    /// <summary>
    /// <c>tryToTeleportToOwner</c>: ten tries at a block two or three out from the owner's and within one
    /// of its height, each drawing x and z and, only when one of them is far enough, y.
    /// </summary>
    public void TryToTeleportToOwner() {
        if (Owner is not { } owner || World is not { } world) {
            return;
        }

        Vec3<int> target = owner.Position.ToBlockPos();
        for (int attempt = 0; attempt < 10; attempt++) {
            int xd = Random.NextIntBetweenInclusive(-3, 3);
            int zd = Random.NextIntBetweenInclusive(-3, 3);
            if (Math.Abs(xd) < 2 && Math.Abs(zd) < 2) {
                continue;
            }

            int yd = Random.NextIntBetweenInclusive(-1, 1);
            if (MaybeTeleportTo(world, target.X + xd, target.Y + yd, target.Z + zd)) {
                return;
            }
        }
    }

    private bool MaybeTeleportTo(World world, int x, int y, int z) {
        if (!CanTeleportTo(world, new Vec3<int>(x, y, z))) {
            return false;
        }

        Teleport(new Vec3<double>(x + 0.5, y, z + 0.5), Yaw, Pitch);
        Navigation.Stop();
        return true;
    }

    private bool CanTeleportTo(World world, Vec3<int> pos) {
        PathfindingContext context = new(world, this);
        if (WalkNodeEvaluator.GetPathTypeStatic(context, pos.X, pos.Y, pos.Z) != PathType.Walkable) {
            return false;
        }

        Identifier below = world.GetBlockOr(new Vec3<int>(pos.X, pos.Y - 1, pos.Z), Block.Air).Identifier;
        if (!CanFlyToOwner && BlockClasses.Is(below, BlockClass.LeavesBlock)) {
            return false;
        }

        Vec3<int> here = Position.ToBlockPos();
        Box moved = new Box(BoundingBox).Translate(Position).Translate(pos.X - here.X, pos.Y - here.Y, pos.Z - here.Z);
        return !EntityPhysics.HasBlockCollision(world, moved);
    }

    /// <summary>
    /// <c>spawnTamingParticles</c> as the client runs it on entity event 7 or 6: hearts for a success,
    /// smoke for a failure.
    /// </summary>
    public void BroadcastTamingResult(bool success) {
        BroadcastEntityEvent(success
            ? ClientBoundEntityEventPacket.EntityEventType.TameableTamingSuccess
            : ClientBoundEntityEventPacket.EntityEventType.TameableTamingFailed);
    }

    /// <summary>
    /// <c>TamableAnimal.feed</c>: the item is used, and the pet heals by the food's nutrition times the
    /// factor, or by the default for something that is not food.
    /// </summary>
    protected void FeedPet(Player player, Hand hand, ItemStack stack, float healingFactor, float defaultHeal) {
        int? nutrition = stack.GetOrNull(DataComponent.Food)?.Nutrition;
        UsePlayerItem(player, hand, stack);
        Heal(nutrition is { } n ? healingFactor * n : defaultHeal);
    }

    protected static double DistanceSqr(Vec3<double> a, Vec3<double> b) {
        double dx = a.X - b.X, dy = a.Y - b.Y, dz = a.Z - b.Z;
        return dx * dx + dy * dy + dz * dz;
    }

    /// <summary>
    /// <c>TamableAnimal.TamableAnimalPanicGoal</c>: a panic that still pulls the pet to its owner when it has
    /// fallen too far behind.
    /// </summary>
    public class TamablePanicGoal(TamableAnimal animal, double speedModifier) : PanicGoal(animal, speedModifier) {
        public override void Tick() {
            if (!animal.UnableToMoveToOwner && animal.ShouldTryTeleportToOwner) {
                animal.TryToTeleportToOwner();
            }

            base.Tick();
        }
    }
}
