using ManagedServer.Entities.Types.Animals;
using ManagedServer.Events;

namespace ManagedServer.Features.Impl;

/// <summary>Filling a bucket from a cow, the bucket branch of vanilla's <c>AbstractCow.mobInteract</c>.</summary>
public class CowMilkingFeature : ScopedFeature {
    public override void Register() {
        AddEventHandler<PlayerEntityInteractEvent>(e => {
            if (e.Result.ConsumesAction || !AnimalInteraction.CanInteract(e, out Cow? cow)) {
                return;
            }

            e.Result = cow.Milk(e.Player, e.UsedHand);
        });
    }
}
