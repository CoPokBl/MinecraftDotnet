using ManagedServer.Entities.Types.Monsters;
using ManagedServer.Events;
using ManagedServer.Interaction;
using Minecraft.Data.Generated;
using Minecraft.Schemas;
using Minecraft.Schemas.Items;

namespace ManagedServer.Features.Undead;

/// <summary>
/// <c>ZombieVillager.mobInteract</c>: a golden apple fed to a weakened zombie villager starts its cure,
/// three to five minutes long. Without weakness the apple is refused and kept.
/// </summary>
public class ZombieVillagerCuringFeature : ScopedFeature {
    public override void Register() {
        AddEventHandler<PlayerEntityInteractEvent>(e => {
            if (e.Result.ConsumesAction || e.Target is not ZombieVillager villager) {
                return;
            }

            ItemStack stack = e.Player.GetItemInHand(e.UsedHand);
            if (stack.Type.Identifier != Item.GoldenApple.Identifier) {
                return;
            }

            if (villager.Effects.AmplifierOf(PotionEffectType.Weakness) == null) {
                e.Result = InteractionResult.Consume;
                return;
            }

            if (e.Player.GameMode != GameMode.Creative) {
                e.Player.SetItemInHand(e.UsedHand, stack.SubtractCount(1));
            }

            villager.StartConverting(e.Player.Uuid, villager.Random.NextInt(2401) + 3600);
            e.Result = InteractionResult.SuccessServer;
        });
    }
}
