using ManagedServer.Entities.Types.Monsters;
using ManagedServer.Events;
using Minecraft.Data.GameTests;
using Minecraft.Data.Generated;

namespace ManagedServer.Features.Monsters;

/// <summary>
/// A cave spider's bite poisons, vanilla's <c>CaveSpider.doHurtTarget</c>: seven seconds on normal,
/// fifteen on hard, nothing below. It follows a melee hit that landed, which is the only
/// <c>minecraft:mob_attack</c> a cave spider deals with itself as the direct entity.
/// </summary>
/// <param name="difficulty">The world's difficulty, which nothing else here models.</param>
public class CaveSpiderPoisonFeature(Difficulty difficulty = Difficulty.Normal) : ScopedFeature {
    public Difficulty Difficulty { get; set; } = difficulty;

    public override void Register() {
        AddEventHandler<EntityDamagedEvent>(e => {
            if (e.Source.Attacker is not CaveSpider spider || !ReferenceEquals(e.Source.Direct, spider)
                || !e.Source.Type.Identifier.Equals(DamageType.MobAttack.Identifier)) {
                return;
            }

            int poisonTime = Difficulty switch {
                Difficulty.Normal => 7,
                Difficulty.Hard => 15,
                _ => 0
            };

            if (poisonTime > 0) {
                e.LivingEntity.Effects.Add(PotionEffectType.Poison, 0, poisonTime * 20);
            }
        });
    }
}
