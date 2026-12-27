using Minecraft.Data.Loot;
using Minecraft.Schemas;
using NBT;
using NBT.Tags;

namespace Minecraft.Data.EnchantmentEffects;

/// <summary>
/// The <c>requirements</c> of an enchantment effect read into the loot conditions <c>LootTableParser</c>
/// builds, cut to what the value effects use: <c>match_tool</c> on an item or a tag, <c>entity_properties</c>
/// on an entity type, and <c>inverted</c>, <c>all_of</c> and <c>any_of</c> over those.
/// <p/>
/// Anything else is refused rather than read as true, since a requirement that silently passes turns
/// Unbreaking's armour chance into its tool chance. The refusal is an
/// <see cref="ArgumentOutOfRangeException"/>, which is what drops one effect from an enchantment at
/// registry load instead of the whole registry.
/// </summary>
public static class EnchantmentRequirements {
    public static ILootCondition Parse(INbtTag tag) {
        if (tag is not CompoundTag condition) {
            throw new ArgumentOutOfRangeException(nameof(tag), "A requirement naming a predicate by id is not supported.");
        }

        Identifier type = condition["type"].ThrowIfNull().GetString();
        return type.ToString() switch {
            "minecraft:match_tool" => new MatchToolCondition(
                condition["predicate"] is CompoundTag predicate ? ItemPredicate(predicate) : null),
            "minecraft:inverted" => new InvertedCondition(Parse(condition["term"].ThrowIfNull())),
            "minecraft:all_of" => new AllOfCondition(Terms(condition)),
            "minecraft:any_of" => new AnyOfCondition(Terms(condition)),
            "minecraft:entity_properties" => EntityProperties(condition),
            _ => throw new ArgumentOutOfRangeException(nameof(tag), "Unsupported enchantment requirement: " + type)
        };
    }

    /// <summary>
    /// <c>entity_properties</c> cut to a predicate on the entity's type alone, which is every one the
    /// damage and knockback effects carry. Any other sub predicate is refused.
    /// </summary>
    private static ILootCondition EntityProperties(CompoundTag condition) {
        string entity = condition["entity"].ThrowIfNull().GetString();
        LootEntityTarget target = entity switch {
            "this" => LootEntityTarget.This,
            "attacker" => LootEntityTarget.Attacker,
            "direct_attacker" => LootEntityTarget.DirectAttacker,
            "attacking_player" => LootEntityTarget.AttackingPlayer,
            _ => throw new ArgumentOutOfRangeException(nameof(condition), "Unsupported entity target: " + entity)
        };

        if (condition["predicate"] is not CompoundTag predicate) {
            return new EntityPropertiesCondition(target, null);
        }

        List<IEntitySubPredicate> parts = [];
        foreach ((string key, INbtTag value) in predicate.Children) {
            if (key != "minecraft:entity_type") {
                throw new ArgumentOutOfRangeException(nameof(condition), "Unsupported entity predicate field: " + key);
            }

            parts.Add(value switch {
                StringTag { Value: var id } when id.StartsWith('#') => new EntityTypeSubPredicate(null, Identifier.Parse(id[1..])),
                StringTag { Value: var id } => new EntityTypeSubPredicate([Identifier.Parse(id)], null),
                _ => new EntityTypeSubPredicate(value.AsList().Select(t => Identifier.Parse(t.GetString())).ToArray(), null)
            });
        }

        return new EntityPropertiesCondition(target, new EntityPredicate(parts.ToArray()));
    }

    private static ILootCondition[] Terms(CompoundTag condition) {
        return condition["terms"].AsList().Select(Parse).ToArray();
    }

    private static ItemPredicate ItemPredicate(CompoundTag predicate) {
        Identifier? item = null;
        Identifier? tag = null;

        foreach ((string key, INbtTag value) in predicate.Children) {
            if (key != "items" || value is not StringTag items) {
                throw new ArgumentOutOfRangeException(nameof(predicate), "Unsupported item predicate field: " + key);
            }

            string id = items.Value;
            if (id.StartsWith('#')) {
                tag = Identifier.Parse(id[1..]);
            } else {
                item = Identifier.Parse(id);
            }
        }

        return new ItemPredicate(item, tag, []);
    }
}
