using ManagedServer.Entities.Types;
using ManagedServer.Entities.Types.Animals;
using ManagedServer.Events;
using ManagedServer.Worlds;
using Minecraft.Schemas.Vec;

namespace ManagedServer.Features.Impl;

/// <summary>
/// The experience a mob drops, vanilla's <c>LivingEntity.dropExperience</c>: only when a player hurt
/// it within the last five seconds, never for a baby, and as many orbs as
/// <c>ExperienceOrb.award</c> splits <c>getExperienceReward</c> into. Separate from
/// <see cref="MobLootFeature"/> because vanilla gates it separately, as
/// <see cref="BlockExperienceFeature"/> is from the block drops.
/// <p/>
/// <c>getExperienceReward</c> runs the killer's equipment over <c>EnchantmentHelper.processMobExperience</c>;
/// no vanilla enchantment has a <c>mob_experience</c> effect and the effect has no parser here, so the
/// base reward is what is paid. The <c>mob_drops</c> game rule is not modelled and always on. Deferred a
/// tick for the reason <see cref="MobLootFeature"/> is.
/// </summary>
public class MobExperienceFeature : ScopedFeature {
    public override void Register() {
        AddEventHandler<EntityDeathEvent>(e => {
            if (e.LivingEntity is Player) {
                return;
            }

            LivingEntity entity = e.LivingEntity;
            World world = e.World;
            bool playerKilled = entity.LastHurtByPlayerMemoryTime > 0;
            Vec3<double> position = entity.Position;

            Scope.Server.Scheduler.ScheduleNextTick(() => {
                if (e.Cancelled || !playerKilled || entity is AgeableMob { IsBaby: true }) {
                    return;
                }

                ExperienceOrbs.Award(world, position, entity.BaseExperienceReward());
            });
        });
    }
}
