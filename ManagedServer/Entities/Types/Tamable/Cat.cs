using ManagedServer.Entities.Types.Animals;
using ManagedServer.Interaction;
using ManagedServer.Worlds;
using Minecraft.Data.CatSoundVariant;
using Minecraft.Data.CatVariant;
using Minecraft.Data.Components;
using Minecraft.Data.Entities;
using Minecraft.Data.Generated;
using Minecraft.Schemas;
using Minecraft.Schemas.Entities.Meta.Types;
using Minecraft.Schemas.Items;
using Attribute = Minecraft.Data.Generated.Attribute;

namespace ManagedServer.Entities.Types.Tamable;

/// <summary>
/// Vanilla's <c>Cat</c>: tamed with raw fish one time in three, then sitting, following, and wearing a
/// collar its owner dyes. Relaxing on its owner's bed, lying on and sitting on blocks, and the morning
/// gift are left out; the village cat spawner does not exist here.
/// </summary>
public class Cat : TamableAnimal {
    public Cat(IEntityType? type = null) : base(type ?? EntityType.Cat, new CatMeta(Lying: false, RelaxStateOne: false,
        CollarColor: (int)DyeColor.Red) { TameFlags = 0, Owner = Optional<Guid>.Empty }) { }

    private CatMeta CatData => (CatMeta)Meta;

    public ICatVariant Variant {
        get;
        set {
            field = value;
            SyncVariants();
        }
    } = CatVariant.Black;

    public ICatSoundVariant SoundVariant {
        get;
        set {
            field = value;
            SyncVariants();
        }
    } = CatSoundVariant.Classic;

    private void SyncVariants() {
        if (World is { } world) {
            Meta = CatData with {
                CatVariant = world.Server.Registry.CatVariants.GetProtocolId(Variant),
                CatSoundVariant = world.Server.Registry.CatSoundVariants.GetProtocolId(SoundVariant)
            };
        }
    }

    protected override void AfterEnteringWorld(World world) {
        base.AfterEnteringWorld(world);
        SyncVariants();
    }

    public DyeColor CollarColor {
        get => (DyeColor)(CatData.CollarColor ?? (int)DyeColor.Red);
        set => Meta = CatData with { CollarColor = (int)value };
    }

    public static readonly Identifier CatFood = "minecraft:cat_food";
    public static readonly Identifier CatCollarDyes = "minecraft:cat_collar_dyes";

    public override bool IsFood(ItemStack stack) => IsIn(stack, CatFood);

    /// <summary><c>Cat.getBreedOffspring</c>: a parent's variant at random, tame like this parent.</summary>
    public override AgeableMob GetBreedOffspring(World world, AgeableMob partner) {
        Cat baby = new(Type);
        if (partner is Cat other) {
            baby.Variant = Random.NextBoolean() ? Variant : other.Variant;
            if (IsTame) {
                baby.OwnerUuid = OwnerUuid;
                baby.SetTame(true, true);
                baby.CollarColor = Random.NextBoolean() ? CollarColor : other.CollarColor;
            }
        }

        return baby;
    }

    /// <summary><c>Cat.mobInteract</c>, the branches this port has.</summary>
    public InteractionResult Interact(Player player, Hand hand) {
        ItemStack stack = player.GetItemInHand(hand);
        if (IsTame) {
            if (!IsOwnedBy(player)) {
                return Feed(player, hand);
            }

            if (IsIn(stack, CatCollarDyes)) {
                if (stack.GetStructOrNull(DataComponent.Dye) is { } color && color != CollarColor) {
                    CollarColor = color;
                    UsePlayerItem(player, hand, stack);
                    return InteractionResult.Success;
                }
            }
            else if (IsFood(stack) && Health < (float)GetAttributeValue(Attribute.MaxHealth)) {
                FeedPet(player, hand, stack, 1.0f, 1.0f);
                return InteractionResult.Success;
            }

            InteractionResult result = Feed(player, hand);
            if (!result.ConsumesAction) {
                OrderedToSit = !OrderedToSit;
                return InteractionResult.Success;
            }

            return result;
        }

        if (IsFood(stack)) {
            UsePlayerItem(player, hand, stack);
            if (Random.NextInt(3) == 0) {
                Tame(player);
                OrderedToSit = true;
                BroadcastTamingResult(true);
            }
            else {
                BroadcastTamingResult(false);
            }

            return InteractionResult.Success;
        }

        return Feed(player, hand);
    }
}
