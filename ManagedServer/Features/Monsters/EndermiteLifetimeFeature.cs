using ManagedServer.Entities.Types;
using ManagedServer.Entities.Types.Monsters;
using ManagedServer.Events;
using ManagedServer.Worlds;

namespace ManagedServer.Features.Monsters;

/// <summary>
/// An endermite lives two minutes, the end of vanilla's <c>Endermite.aiStep</c>: every tick not
/// persistent counts, and at <see cref="Endermite.MaxLife"/> it is discarded, which drops nothing.
/// </summary>
public class EndermiteLifetimeFeature : ScopedFeature {
    public override void Register() {
        AddEventHandler<ServerTickEvent>(e => {
            foreach (World world in Scope is World scoped ? [scoped] : e.Server.Worlds) {
                foreach (Entity entity in world.Entities.GetEntities()) {
                    if (entity is not Endermite endermite) {
                        continue;
                    }

                    if (!endermite.PersistenceRequired) {
                        endermite.Life++;
                    }

                    if (endermite.Life >= Endermite.MaxLife) {
                        endermite.Despawn();
                    }
                }
            }
        });
    }
}
