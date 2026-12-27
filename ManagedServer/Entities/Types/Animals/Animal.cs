using ManagedServer.Damage;
using ManagedServer.Interaction;
using ManagedServer.Worlds;
using Minecraft.Data.Entities;
using Minecraft.Data.Generated;
using Minecraft.Packets.Play.ClientBound;
using Minecraft.Schemas;
using Minecraft.Schemas.Entities.Meta.Types;
using Minecraft.Schemas.Items;
using Minecraft.Schemas.Vec;

namespace ManagedServer.Entities.Types.Animals;

/// <summary>
/// A farm animal, vanilla's <c>Animal</c>: something a player can feed into love mode and breed. The
/// methods are vanilla's and do nothing until something calls them; <c>AnimalBreedingFeature</c> is
/// what feeds and counts love down, and <c>BreedGoal</c> is what pairs two up.
/// </summary>
public abstract class Animal : AgeableMob {
    /// <summary><c>setInLove</c>'s thirty seconds.</summary>
    public const int InLoveTicks = 600;

    protected Animal(IEntityType type, AgeableMobMeta? meta = null) : base(type, meta) {
        SetPathfindingMalus(PathType.FireInNeighbor, 16.0f);
        SetPathfindingMalus(PathType.Fire, -1.0f);
    }

    /// <summary>Ticks of love left, vanilla's <c>inLove</c>.</summary>
    public int InLove { get; set; }

    /// <summary>
    /// Who fed it into love, vanilla's <c>loveCause</c>, resolved against the world on read the way
    /// <c>EntityReference.get</c> does. Only an advancement and a statistic read it upstream.
    /// </summary>
    public Player? LoveCause {
        get => field?.World == World ? field : null;
        set;
    }

    public bool IsInLove => InLove > 0;

    /// <summary><c>canFallInLove</c>.</summary>
    public virtual bool CanFallInLove => InLove <= 0;

    /// <summary><c>isFood</c>: whether this item puts the animal in love and speeds a baby up.</summary>
    public abstract bool IsFood(ItemStack stack);

    /// <summary><c>ItemStack.is(TagKey)</c> against the registry of the world the animal is in.</summary>
    protected bool IsIn(ItemStack stack, Identifier tag) {
        return !stack.IsAir() && World is { } world
                              && world.Server.Registry.Items.Tags.Contains(world.Server.Registry, tag, stack.Type.Identifier);
    }

    /// <summary>
    /// <c>Animal.getWalkTargetValue</c>: grass under the block scores ten, anything else by its light, so an
    /// animal strolls towards grass and away from the dark.
    /// </summary>
    public override float WalkTargetValue(Vec3<int> pos) {
        if (World is not { } world) {
            return 0.0f;
        }

        return world.GetBlockOr(new Vec3<int>(pos.X, pos.Y - 1, pos.Z), Block.Air).Identifier == Block.GrassBlock.Identifier
            ? 10.0f
            : PathfindingCostFromLightLevels(world, pos);
    }

    /// <summary><c>Animal.getBaseExperienceReward</c>: one to three, from the animal's own random.</summary>
    public override int BaseExperienceReward() {
        return 1 + Random.NextInt(3);
    }

    /// <summary><c>setInLove</c>, with the hearts the client shows on entity event 18.</summary>
    public void SetInLove(Player? player) {
        InLove = InLoveTicks;
        if (player != null) {
            LoveCause = player;
        }

        BroadcastLoveEvent();
    }

    public void ResetLove() {
        InLove = 0;
    }

    /// <summary>
    /// <c>canMate</c>: never itself, only the same class, and both in love. The class test is the Java
    /// class, so a cow will not breed with a mooshroom.
    /// </summary>
    public virtual bool CanMate(Animal partner) {
        if (ReferenceEquals(partner, this)) {
            return false;
        }

        return partner.GetType() == GetType() && IsInLove && partner.IsInLove;
    }

    /// <summary>
    /// The love half of <c>Animal.aiStep</c> and <c>customServerAiStep</c>: love ends the moment the
    /// animal has an age, and otherwise counts down. The heart vanilla adds every ten ticks is a client
    /// side <c>addParticle</c>, a no-op on the server, but its three gaussians are still drawn from the
    /// animal's random, so they are drawn here.
    /// </summary>
    public void TickLove() {
        if (Age != 0) {
            InLove = 0;
        }

        if (InLove <= 0) {
            return;
        }

        InLove--;
        if (InLove % 10 == 0) {
            Random.NextGaussian();
            Random.NextGaussian();
            Random.NextGaussian();
        }
    }

    /// <summary>
    /// The food branch of <c>Animal.mobInteract</c>. Love only for an adult with no cooldown; otherwise a
    /// baby is fed a tenth of its remaining growth. <see cref="InteractionResult.Pass"/> when the item
    /// is not food or neither applies, so the caller falls through to the item.
    /// </summary>
    public InteractionResult Feed(Player player, Hand hand) {
        ItemStack stack = player.GetItemInHand(hand);
        if (!IsFood(stack)) {
            return InteractionResult.Pass;
        }

        int age = Age;
        if (age == 0 && CanFallInLove) {
            UsePlayerItem(player, hand, stack);
            SetInLove(player);
            return InteractionResult.SuccessServer;
        }

        if (CanAgeUp) {
            UsePlayerItem(player, hand, stack);
            AgeUp(SpeedUpSecondsWhenFeeding(-age), true);
            return InteractionResult.Success;
        }

        return InteractionResult.Pass;
    }

    /// <summary>
    /// <c>Mob.usePlayerItem</c>: <c>consume(1, player)</c>, which takes nothing from a creative player,
    /// then whatever <c>minecraft:use_remainder</c> leaves behind.
    /// </summary>
    protected static void UsePlayerItem(Player player, Hand hand, ItemStack stack) {
        if (player.GameMode == GameMode.Creative) {
            return;
        }

        ItemStack left = stack.SubtractCount(1);
        if (stack.GetOrNull(DataComponent.UseRemainder) is { } remainder) {
            if (left.IsAir()) {
                left = remainder;
            }
            else if (player.Inventory.AddItem(remainder) is { } rest && !rest.IsAir() && player.World is { } world) {
                world.DropItem(player.Position, rest);
            }
        }

        player.SetItemInHand(hand, left);
    }

    /// <summary>
    /// <c>getBreedOffspring</c>: a fresh animal of this kind, not yet in a world, or null for none.
    /// </summary>
    public abstract AgeableMob? GetBreedOffspring(World world, AgeableMob partner);

    /// <summary>
    /// <c>spawnChildFromBreeding</c>: the baby appears at this parent's feet, facing north, and both
    /// parents pay for it.
    /// </summary>
    public void SpawnChildFromBreeding(World world, Animal partner) {
        if (GetBreedOffspring(world, partner) is not { } offspring) {
            return;
        }

        offspring.IsBaby = true;
        offspring.Position = Position;
        offspring.Yaw = Angle.Zero;
        offspring.Pitch = Angle.Zero;
        FinalizeSpawnChildFromBreeding(world, partner);
        offspring.SetWorld(world);
    }

    /// <summary>
    /// <c>finalizeSpawnChildFromBreeding</c>: the cooldown, love spent, hearts, and one to seven
    /// experience. The statistic and the advancement trigger have nothing to report to here. Vanilla
    /// gates the orb on the <c>mob_drops</c> game rule, which is not modelled, so it is always given.
    /// </summary>
    public void FinalizeSpawnChildFromBreeding(World world, Animal partner) {
        Age = ParentAgeAfterBreeding;
        partner.Age = ParentAgeAfterBreeding;
        ResetLove();
        partner.ResetLove();
        BroadcastLoveEvent();

        ExperienceOrbs.Spawn(world, Position, Random.NextInt(7) + 1);
    }

    /// <summary><c>Animal.actuallyHurt</c>: a hit that lands ends love.</summary>
    protected override void ActuallyHurt(World world, DamageSource source) {
        ResetLove();
    }

    private void BroadcastLoveEvent() {
        SendToViewers(new ClientBoundEntityEventPacket {
            EntityId = NetId,
            Status = ClientBoundEntityEventPacket.EntityEventType.AnimalLoveMode
        });
    }
}
