using ManagedServer.Entities.Types;
using ManagedServer.Entities.Types.Monsters;
using ManagedServer.Events;
using ManagedServer.Interaction;
using ManagedServer.Items;
using ManagedServer.Viewables;
using Minecraft.Data.Generated;
using Minecraft.Data.Sounds;
using Minecraft.Schemas;
using Minecraft.Schemas.Items;
using Minecraft.Schemas.Sound;

namespace ManagedServer.Features.Impl;

/// <summary>
/// <c>Creeper.mobInteract</c>: an item in <c>minecraft:creeper_igniters</c> lights a creeper, which then
/// swells to the end whatever its target does. The swell and the explosion are the creeper's own.
/// </summary>
public class CreeperIgnitionFeature : ScopedFeature {
    /// <summary><c>ItemTags.CREEPER_IGNITERS</c>.</summary>
    public static readonly Identifier CreeperIgniters = "minecraft:creeper_igniters";

    public override void Register() {
        AddEventHandler<PlayerEntityInteractEvent>(e => {
            if (e.Result.ConsumesAction || !AnimalInteraction.CanInteract(e, out Creeper? creeper)) {
                return;
            }

            Player player = e.Player;
            ItemStack stack = player.GetItemInHand(e.UsedHand);
            if (!e.World.Server.Registry.Items.Tags.Contains(e.World.Server.Registry, CreeperIgniters, stack.Type.Identifier)) {
                return;
            }

            // Sent to everyone but the player, whose client played it already.
            ISoundType sound = stack.Type.Identifier == Item.FireCharge.Identifier ? SoundType.FirechargeUse : SoundType.FlintandsteelUse;
            float pitch = creeper.Random.NextFloat() * 0.4f + 0.8f;
            foreach (Player viewer in e.World.GetViewersOf(creeper.Position)) {
                if (!ReferenceEquals(viewer, player)) {
                    viewer.PlaySound(sound, creeper.Position, SoundCategory.Hostile, 1.0f, pitch);
                }
            }

            creeper.Ignite();
            if (!stack.IsDamageableItem()) {
                if (player.GameMode != GameMode.Creative) {
                    player.SetItemInHand(e.UsedHand, stack.SubtractCount(1));
                }
            }
            else {
                player.HurtAndBreak(e.UsedHand, 1);
            }

            e.Result = InteractionResult.Success;
        });
    }
}
