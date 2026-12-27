using ManagedServer.Entities.Types;
using ManagedServer.Entities.Types.Animals;
using ManagedServer.Events;
using ManagedServer.Interaction;
using ManagedServer.Worlds;
using Minecraft.Data.Generated;
using Minecraft.Data.Items;
using Minecraft.Data.Recipes;
using Minecraft.Schemas;
using Minecraft.Schemas.Items;

namespace ManagedServer.Features.Impl;

/// <summary>
/// Feeding animals, vanilla's <c>Animal.mobInteract</c> food branch: an adult with no cooldown goes
/// into love for thirty seconds, a baby grows a tenth of the way up. Also counts love down, and gives
/// sheep the dye recipes that decide a lamb's colour.
/// <p/>
/// Pairing two animals in love is <c>BreedGoal</c>'s, which <c>VanillaMobAiFeature</c> installs; this
/// feature without the goals gives animals that fall in love and never act on it.
/// </summary>
public class AnimalBreedingFeature(ICraftingRecipeSource? recipes = null) : ScopedFeature {
    public override void Register() {
        AddEventHandler<PlayerEntityInteractEvent>(e => {
            if (e.Result.ConsumesAction || !AnimalInteraction.CanInteract(e, out Animal? animal)) {
                return;
            }

            e.Result = animal.Feed(e.Player, e.UsedHand);
        });

        AddEventHandler<ServerTickEvent>(e => {
            foreach (World world in Scope is World scoped ? [scoped] : e.Server.Worlds) {
                foreach (Entity entity in world.Entities.GetEntities()) {
                    if (entity is Animal animal) {
                        animal.TickLove();
                    }
                }
            }
        });

        if (recipes != null) {
            AddEventHandler<EntitySpawnEvent>(e => {
                if (e.Entity is Sheep sheep) {
                    sheep.MixColors = MixColors;
                }
            });
        }
    }

    /// <summary>
    /// <c>DyeColor.findColorMixInRecipes</c>: the first dye of each colour, side by side in a two by one
    /// grid, and the <c>minecraft:dye</c> of whatever that crafts.
    /// </summary>
    private DyeColor? MixColors(DyeColor first, DyeColor second) {
        foreach (IItem left in DyesOf(first)) {
            foreach (IItem right in DyesOf(second)) {
                CraftingInput input = CraftingInput.Of(2, 1, [new ItemStack(left), new ItemStack(right)]);
                if (recipes!.Find(input) is { } recipe && recipe.Assemble(input) is { } result
                    && result.Has(DataComponent.Dye)) {
                    return result.Get(DataComponent.Dye);
                }
            }
        }

        return null;
    }

    /// <summary>Every item whose default <c>minecraft:dye</c> is the colour, in registry order.</summary>
    private IEnumerable<IItem> DyesOf(DyeColor color) {
        return Scope.Server.Registry.Items.All.Where(item =>
            item.DefaultComponents.TryGetValue(DataComponent.Dye, out object? dye) && (DyeColor)dye == color);
    }
}

/// <summary>The checks every entity interaction here starts from.</summary>
internal static class AnimalInteraction {
    /// <summary>
    /// <c>Player.interactOn</c>'s spectator refusal and <c>Mob.interact</c>'s <c>isAlive</c> test, and a
    /// target of the wanted class.
    /// </summary>
    public static bool CanInteract<T>(PlayerEntityInteractEvent e, [System.Diagnostics.CodeAnalysis.NotNullWhen(true)] out T? target)
        where T : LivingEntity {
        target = e.Target as T;
        return target is { IsAlive: true } && e.Player.GameMode != GameMode.Spectator;
    }
}
