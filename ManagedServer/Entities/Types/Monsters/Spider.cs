using ManagedServer.Ai.Navigation;
using ManagedServer.Entities;
using ManagedServer.Worlds;
using Minecraft.Data.Entities;
using Minecraft.Data.Generated;
using Minecraft.Data.PotionEffectTypes;
using Minecraft.Schemas;
using Minecraft.Schemas.Entities.Meta.Types;
using Attribute = Minecraft.Data.Generated.Attribute;

namespace ManagedServer.Entities.Types.Monsters;

/// <summary>
/// Vanilla's <c>Spider</c>. It climbs by setting a synched flag from its own horizontal collision after
/// each move, and <see cref="OnClimbable"/> answers from the flag, so any wall it walks into is a ladder.
/// Not ported: skeleton jockeys, and walking through a cobweb unslowed, since no block slows anything
/// here.
/// </summary>
public class Spider : Monster {
    public Spider(IEntityType? type = null) : base(type ?? EntityType.Spider, new SpiderMeta(SpiderFlags: 0)) {
        Health = (float)GetAttributeValue(Attribute.MaxHealth);
    }

    private sbyte Flags => ((SpiderMeta)Meta).SpiderFlags ?? 0;

    /// <summary><c>isClimbing</c>/<c>setClimbing</c>, bit one of the flags. Only a change is sent.</summary>
    public bool Climbing {
        get => (Flags & 1) != 0;
        set {
            sbyte flags = (sbyte)(value ? Flags | 1 : Flags & -2);
            if (flags != Flags) {
                Meta = (SpiderMeta)Meta with { SpiderFlags = flags };
            }
        }
    }

    /// <summary>
    /// <c>Spider.tick</c> sets the flag after <c>super.tick()</c> has moved the spider. Read before the
    /// next move either way, so whether this lands before or after the physics step in a server tick
    /// changes nothing the next move sees.
    /// </summary>
    protected override void Tick() {
        base.Tick();
        if (World != null) {
            Climbing = HorizontalCollision;
        }
    }

    public override bool OnClimbable(World world) => Climbing;

    protected override PathNavigation CreateNavigation(World world) {
        return new WallClimberNavigation(this, world);
    }

    public override bool CanBeAffected(PotionEffect effect) {
        return !effect.Type.Identifier.Equals(PotionEffectType.Poison.Identifier) && base.CanBeAffected(effect);
    }

    /// <summary>
    /// The effect <c>finalizeSpawn</c> rolled, vanilla's <c>SpiderEffectsGroupData.effect</c>: set it and
    /// the spider has it at amplifier zero for ever. Natural spawning rolls one on hard difficulty
    /// through <see cref="RandomSpawnEffect"/>; nothing else does.
    /// </summary>
    public IPotionEffectType? SpawnEffect {
        get;
        set {
            field = value;
            if (value != null) {
                Effects.Add(new PotionEffect(value, 0, EntityEffects.InfiniteDuration, false, true, true));
            }
        }
    }

    /// <summary><c>SpiderEffectsGroupData.setRandomEffect</c>: one <c>nextInt(5)</c>, speed twice as likely.</summary>
    public static IPotionEffectType RandomSpawnEffect(RandomSource random) {
        int selection = random.NextInt(5);
        if (selection <= 1) {
            return PotionEffectType.Speed;
        }

        if (selection <= 2) {
            return PotionEffectType.Strength;
        }

        return selection <= 3 ? PotionEffectType.Regeneration : PotionEffectType.Invisibility;
    }

    /// <summary><c>SPIDER_SPECIAL_EFFECT_CHANCE</c>, scaled by the difficulty's special multiplier.</summary>
    public const float SpecialEffectChance = 0.1f;
}

/// <summary>
/// Vanilla's <c>CaveSpider</c>. Its poison is <c>CaveSpiderPoisonFeature</c>, and unlike a spider its
/// <c>finalizeSpawn</c> rolls no effect.
/// </summary>
public class CaveSpider(IEntityType? type = null) : Spider(type ?? EntityType.CaveSpider);
