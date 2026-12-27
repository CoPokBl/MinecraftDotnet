using ManagedServer.Entities.Types;
using ManagedServer.Events;
using ManagedServer.Food;
using ManagedServer.Worlds;
using Minecraft.Data.GameTests;
using Minecraft.Schemas;

namespace ManagedServer.Features.Impl;

/// <summary>
/// Ticks every player's <see cref="FoodData"/>: exhaustion wearing saturation and then food away,
/// regeneration from a full bar, and starvation from an empty one. That is vanilla's
/// <c>FoodData.tick</c> with <c>ServerPlayer.tickRegeneration</c> ahead of it, as <c>ServerPlayer.doTick</c>
/// runs them, and the health packet the same method ends with.
/// <p/>
/// Nothing here makes a player hungry. Exhaustion comes from the features that charge it
/// (<see cref="MovementExhaustionFeature"/>, <see cref="JumpExhaustionFeature"/>,
/// <see cref="MiningExhaustionFeature"/>, <see cref="AttackExhaustionFeature"/>,
/// <see cref="DamageExhaustionFeature"/>, <see cref="HungerEffectFeature"/>), so with none of them a
/// player only ever spends saturation on healing.
/// <p/>
/// The two settings are vanilla's own switches and are read every tick, so changing one takes effect
/// at once. Regeneration and starvation are one if chain sharing one timer upstream, which is why
/// they are switched by <see cref="NaturalRegeneration"/> and <see cref="Difficulty"/> rather than
/// split into features: with regeneration off, a starving player's timer runs where a healing one's
/// would have.
/// </summary>
public class HungerFeature(Difficulty difficulty = Difficulty.Normal, bool naturalRegeneration = true) : ScopedFeature {
    /// <summary>
    /// Peaceful never takes food for exhaustion and fills the bar back up; easy starves a player down
    /// to five hearts, normal to half a heart, and hard to death.
    /// </summary>
    public Difficulty Difficulty { get; set; } = difficulty;

    /// <summary>The <c>natural_health_regeneration</c> game rule.</summary>
    public bool NaturalRegeneration { get; set; } = naturalRegeneration;

    public override void Register() {
        AddEventHandler<ServerTickEvent>(e => {
            foreach (Player player in ScopedPlayers(e.Server)) {
                Tick(player);
            }
        });
    }

    /// <summary>
    /// A world scoped instance keeps to its own world, since <see cref="ServerTickEvent"/> reaches every
    /// world's node as well as the server's.
    /// </summary>
    private IEnumerable<Player> ScopedPlayers(ManagedMinecraftServer server) {
        return Scope is World world ? world.Players.Snapshot : server.Worlds.SelectMany(w => w.Players.Snapshot);
    }

    private void Tick(Player player) {
        if (player.World == null) {
            return;
        }

        TickRegeneration(player);
        player.FoodData.Tick(new PlayerFood.Owner(player), Difficulty, NaturalRegeneration);
        player.SendHealthUpdateIfChanged();
    }

    /// <summary>
    /// <c>ServerPlayer.tickRegeneration</c>, peaceful's healing and refilling. Upstream runs it from
    /// <c>aiStep</c>, inside the same tick and before <c>FoodData.tick</c>.
    /// </summary>
    private void TickRegeneration(Player player) {
        if (Difficulty != Difficulty.Peaceful || !NaturalRegeneration) {
            return;
        }

        FoodData food = player.FoodData;
        if (player.TickCount % 20 == 0) {
            if (player.Health < (float)player.GetAttributeValue(Minecraft.Data.Generated.Attribute.MaxHealth)) {
                player.HealIfAlive(1.0f);
            }

            float saturation = food.SaturationLevel;
            if (saturation < FoodConstants.MaxSaturation) {
                food.SaturationLevel = saturation + 1.0f;
            }
        }

        if (player.TickCount % 10 == 0 && food.NeedsFood) {
            food.FoodLevel++;
        }
    }
}
