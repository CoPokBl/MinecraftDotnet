using ManagedServer.Interaction;
using ManagedServer.Viewables;
using ManagedServer.Worlds;
using Minecraft.Data.Components;
using Minecraft.Data.CowVariant;
using Minecraft.Data.Entities;
using Minecraft.Data.Generated;
using Minecraft.Schemas;
using Minecraft.Schemas.Entities.Meta.Types;
using Minecraft.Schemas.Items;
using Minecraft.Schemas.Sound;

namespace ManagedServer.Entities.Types.Animals;

/// <summary>Vanilla's <c>AbstractCow</c> and <c>Cow</c>.</summary>
public class Cow(IEntityType? type = null, AgeableMobMeta? meta = null) : Animal(type ?? EntityType.Cow, meta) {
    /// <summary>The cow's <c>minecraft:cow/variant</c>, temperate unless something chose another.</summary>
    public ICowVariant Variant { get; set; } = CowVariant.Temperate;

    public override bool IsFood(ItemStack stack) {
        return IsIn(stack, AnimalTags.CowFood);
    }

    /// <summary><c>AbstractCow.BABY_DIMENSIONS</c>: the cow's box at half scale.</summary>
    protected override (float Width, float Height) BabyDimensions => ((float)EntityType.Cow.Width * 0.5f, (float)EntityType.Cow.Height * 0.5f);

    /// <summary><c>Cow.getBreedOffspring</c>: a calf takes one parent's variant at random.</summary>
    public override AgeableMob GetBreedOffspring(World world, AgeableMob partner) {
        Cow baby = new(Type);
        if (partner is Cow partnerCow) {
            baby.Variant = Random.NextBoolean() ? Variant : partnerCow.Variant;
        }

        return baby;
    }

    public override object? GetComponent(IDataComponent component) {
        return component.Equals(DataComponent.CowVariant) ? Variant : base.GetComponent(component);
    }

    /// <summary>
    /// The bucket branch of <c>AbstractCow.mobInteract</c>: an adult fills an empty bucket, through
    /// <c>ItemUtils.createFilledResult</c>. Pass for anything else.
    /// </summary>
    public InteractionResult Milk(Player player, Hand hand) {
        ItemStack stack = player.GetItemInHand(hand);
        if (stack.Type.Identifier != Item.Bucket.Identifier || IsBaby) {
            return InteractionResult.Pass;
        }

        // Player.playSound: everyone but the player, whose client already played it.
        if (World is { } world) {
            foreach (Player viewer in world.Players) {
                if (!ReferenceEquals(viewer, player)) {
                    viewer.PlaySound(SoundType.CowMilk, player.Position, SoundCategory.Players);
                }
            }
        }

        player.SetItemInHand(hand, CreateFilledResult(stack, player, new ItemStack(Item.MilkBucket)));
        return InteractionResult.Success;
    }

    /// <summary>
    /// <c>ItemUtils.createFilledResult</c> with the creative stack limit: creative keeps its empty
    /// bucket and gets a filled one only if it has none.
    /// </summary>
    public static ItemStack CreateFilledResult(ItemStack stack, Player player, ItemStack filled) {
        if (player.GameMode == GameMode.Creative) {
            if (!player.Inventory.Items.Any(item => !item.IsAir() && item.Type.Identifier == filled.Type.Identifier)) {
                player.Inventory.AddItem(filled);
            }

            return stack;
        }

        ItemStack left = stack.SubtractCount(1);
        if (left.IsAir()) {
            return filled;
        }

        if (player.Inventory.AddItem(filled) is { } rest && !rest.IsAir() && player.World is { } world) {
            world.DropItem(player.Position, rest);
        }

        return left;
    }
}
