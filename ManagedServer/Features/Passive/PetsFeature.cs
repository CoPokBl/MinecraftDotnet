using ManagedServer.Damage;
using ManagedServer.Entities.Types;
using ManagedServer.Entities.Types.Tamable;
using ManagedServer.Events;
using ManagedServer.Interaction;
using Minecraft.Data.Generated;
using Minecraft.Schemas;
using Minecraft.Schemas.Items;

namespace ManagedServer.Features.Passive;

/// <summary>
/// Using items on pets, the pet halves of <c>Wolf.mobInteract</c> and <c>Parrot.mobInteract</c>: taming a
/// wolf with a bone, a parrot with seeds and a cat with fish, earning an ocelot's trust, feeding a hurt wolf, dyeing its collar, telling either to sit
/// or stand, and the cookie that kills a parrot. Also records what a player last hit, which a pet's
/// <c>OwnerHurtTargetGoal</c> reads, as <c>Player.attack</c> does with <c>setLastHurtMob</c>.
/// <p/>
/// Register it ahead of <c>AnimalBreedingFeature</c>: the first interaction handler to consume a use wins,
/// and a hurt tame wolf given meat is fed rather than put in love.
/// </summary>
public class PetsFeature : ScopedFeature {
    public static readonly Identifier ParrotFood = "minecraft:parrot_food";
    public static readonly Identifier ParrotPoisonousFood = "minecraft:parrot_poisonous_food";

    public override void Register() {
        AddEventHandler<PlayerEntityInteractEvent>(e => {
            if (e.Result.ConsumesAction || e.Player.GameMode == GameMode.Spectator || e.Target is not LivingEntity { IsAlive: true }) {
                return;
            }

            e.Result = e.Target switch {
                Wolf wolf => wolf.Interact(e.Player, e.UsedHand),
                Parrot parrot => InteractParrot(parrot, e.Player, e.UsedHand),
                Cat cat => cat.Interact(e.Player, e.UsedHand),
                Entities.Types.Animals.Ocelot ocelot => ocelot.Interact(e.Player, e.UsedHand),
                _ => e.Result
            };
        });

        AddEventHandler<EntityDamagedEvent>(e => {
            if (e.Source.Attacker is Player player && ReferenceEquals(e.Source.Direct, player)) {
                player.LastAttacked = e.LivingEntity;
            }
        });
    }

    /// <summary><c>Parrot.mobInteract</c>.</summary>
    private static InteractionResult InteractParrot(Parrot parrot, Player player, Hand hand) {
        ItemStack stack = player.GetItemInHand(hand);
        if (!parrot.IsTame && InTag(parrot, stack, ParrotFood)) {
            UseItem(player, hand, stack);
            parrot.PlaySound(SoundType.ParrotEat, 1.0f, 1.0f + (parrot.Random.NextFloat() - parrot.Random.NextFloat()) * 0.2f);
            if (parrot.Random.NextInt(10) == 0) {
                parrot.Tame(player);
                parrot.BroadcastTamingResult(true);
            }
            else {
                parrot.BroadcastTamingResult(false);
            }

            return InteractionResult.Success;
        }

        if (!InTag(parrot, stack, ParrotPoisonousFood)) {
            if (!parrot.IsFlying && parrot.IsTame && parrot.IsOwnedBy(player)) {
                parrot.OrderedToSit = !parrot.OrderedToSit;
                return InteractionResult.Success;
            }

            return InteractionResult.Pass;
        }

        UseItem(player, hand, stack);
        parrot.Effects.Add(PotionEffectType.Poison, 0, 900);
        // Vanilla spares an invulnerable parrot unless the player is creative; nothing here is invulnerable.
        parrot.Damage(new DamageSource(DamageType.PlayerAttack) { Attacker = player, Direct = player }, float.MaxValue);

        return InteractionResult.Success;
    }

    private static bool InTag(LivingEntity entity, ItemStack stack, Identifier tag) {
        return !stack.IsAir() && entity.World is { } world
                              && world.Server.Registry.Items.Tags.Contains(world.Server.Registry, tag, stack.Type.Identifier);
    }

    /// <summary><c>Mob.usePlayerItem</c>'s consume, which a creative player is spared.</summary>
    private static void UseItem(Player player, Hand hand, ItemStack stack) {
        if (player.GameMode != GameMode.Creative) {
            player.SetItemInHand(hand, stack.SubtractCount(1));
        }
    }
}
