using ManagedServer.Entities.Types;
using ManagedServer.Events;
using Minecraft.Data.Components.Types;
using Minecraft.Data.Generated;
using Minecraft.Data.Sounds;
using Minecraft.Packets.Play.ClientBound;
using Minecraft.Schemas;
using Minecraft.Schemas.Sound;

namespace ManagedServer.Features.Impl;

/// <summary>
/// Eating restores food, vanilla's <c>FoodProperties.onConsume</c>: the eating sound, the meal, and
/// the burp. It runs on <see cref="PlayerConsumeItemEvent"/>, which <see cref="Basic.ConsumablesFeature"/>
/// calls once a consumable has been used for long enough, and only for an item with a
/// <c>minecraft:food</c> component; a potion or anything else consumable without one is not a meal.
/// </summary>
public class EatingFeature : ScopedFeature {
    public override void Register() {
        AddEventHandler<PlayerConsumeItemEvent>(e => {
            if (e.Cancelled || e.ConsumedAmount <= 0
                || e.Item.GetOrNull(DataComponent.Food) is not { } food) {
                return;
            }

            OnConsume(e.Player, food, e.Item.GetOrNull(DataComponent.Consumable));
        });
    }

    /// <summary>
    /// <c>FoodProperties.onConsume</c>. Both pitches are drawn from the player's own random, the eating
    /// one first, as upstream draws them.
    /// </summary>
    private static void OnConsume(Player player, FoodComponent.Info food, ConsumableComponent.Data? consumable) {
        Or<ISoundType, SoundEvent> sound = consumable?.Sound ?? Or<ISoundType, SoundEvent>.FromValue1(SoundType.GenericEat);
        PlaySound(player, sound, SoundCategory.Neutral, 1.0f, player.Random.Triangle(1.0f, 0.4f));

        player.FoodData.Eat(food);

        PlaySound(player, Or<ISoundType, SoundEvent>.FromValue1(SoundType.PlayerBurp), SoundCategory.Players, 0.5f,
            Mth.RandomBetween(player.Random, 0.9f, 1.0f));
    }

    /// <summary><c>Level.playSound</c> with no player to leave out, so the eater hears it too.</summary>
    private static void PlaySound(Player player, Or<ISoundType, SoundEvent> sound, SoundCategory category,
        float volume, float pitch) {
        long seed = Random.Shared.NextInt64();
        player.SendToSelfAndViewers(sound.IsValue1
            ? new ClientBoundSoundEffectPacket(sound.Value1!, category, player.Position, volume, pitch, seed)
            : new ClientBoundSoundEffectPacket(sound.Value2!, category, player.Position, volume, pitch, seed));
    }
}
