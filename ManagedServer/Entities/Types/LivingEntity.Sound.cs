using ManagedServer.Viewables;
using Minecraft.Data.Sounds;
using Minecraft.Packets.Play.ClientBound;
using Minecraft.Schemas.Sound;

namespace ManagedServer.Entities.Types;

public partial class LivingEntity {
    /// <summary><c>LivingEntity.isBaby</c>, false unless the entity ages.</summary>
    public virtual bool IsBabyEntity => false;

    /// <summary><c>Entity.getSoundSource</c>: neutral unless a hostile overrides it.</summary>
    public virtual SoundCategory SoundSource => SoundCategory.Neutral;

    /// <summary>
    /// <c>LivingEntity.getVoicePitch</c>: two draws from the entity's random, half an octave up for a baby.
    /// The draws happen whether or not anybody hears the sound.
    /// </summary>
    public float VoicePitch() {
        return IsBabyEntity
            ? (Random.NextFloat() - Random.NextFloat()) * 0.2f + 1.5f
            : (Random.NextFloat() - Random.NextFloat()) * 0.2f + 1.0f;
    }

    /// <summary><c>Mob.makeSound</c>: the sound at the entity, at its voice pitch, unless it is silent.</summary>
    public void MakeSound(ISoundType? sound) {
        if (sound == null) {
            return;
        }

        PlaySound(sound, 1.0f, VoicePitch());
    }

    /// <summary><c>Entity.playSound</c>: to everyone tracking the entity, unless it is silent.</summary>
    public void PlaySound(ISoundType sound, float volume, float pitch) {
        if (Meta.Silent == true || World is not { } world) {
            return;
        }

        foreach (Player viewer in world.Players) {
            viewer.PlaySound(sound, Position, SoundSource, volume, pitch);
        }
    }

    /// <summary><c>Level.broadcastEntityEvent</c>.</summary>
    public void BroadcastEntityEvent(ClientBoundEntityEventPacket.EntityEventType type) {
        SendToViewers(new ClientBoundEntityEventPacket { EntityId = NetId, Status = type });
    }
}
