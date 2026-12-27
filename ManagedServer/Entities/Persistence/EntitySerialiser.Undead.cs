using ManagedServer.Entities.Types;
using ManagedServer.Entities.Types.Monsters;
using ManagedServer.Entities.Types.Projectiles;
using Minecraft;
using Minecraft.Data.Sounds;
using Minecraft.Schemas.Entities;
using Minecraft.Schemas.Items;
using NBT;
using NBT.Tags;

namespace ManagedServer.Entities.Persistence;

public sealed partial class EntitySerialiser {
    /// <summary>
    /// <c>addAdditionalSaveData</c> of <c>Mob</c> (the loot half), the skeletons, the zombies and the
    /// projectiles. An arrow's <c>inBlockState</c> is left out: without it a loaded arrow still in its
    /// block stays stuck, and one whose block went while it was unloaded falls, which is what vanilla
    /// does with the state too.
    /// </summary>
    private void SaveUndead(Entity entity, Dictionary<string, INbtTag> data) {
        if (entity is Mob mob) {
            data["CanPickUpLoot"] = Flag(mob.CanPickUpLoot);
            if (mob.NonDefaultDropChances.Count > 0) {
                data["drop_chances"] = new CompoundTag(mob.NonDefaultDropChances
                    .Select(entry => (SlotName(entry.Key), (INbtTag)new FloatTag(entry.Value))).ToArray());
            }
        }

        switch (entity) {
            case Skeleton skeleton:
                data["StrayConversionTime"] = new IntegerTag(skeleton.StrayConversionTime);
                data["FreezingTime"] = new IntegerTag(skeleton.InPowderSnowTime);
                break;
            case Bogged bogged:
                data["sheared"] = Flag(bogged.Sheared);
                break;
        }

        if (entity is Zombie zombie) {
            data["IsBaby"] = Flag(zombie.IsBaby);
            data["CanBreakDoors"] = Flag(zombie.CanBreakDoors);
            if (zombie.ConvertsInWater) {
                data["DrownedConversionTime"] = new IntegerTag(zombie.IsUnderWaterConverting ? zombie.DrownedConversionTime : -1);
                data["InWaterTime"] = new IntegerTag(zombie.InWaterTime);
            }
        }

        if (entity is ZombieVillager villager) {
            data["ConversionTime"] = new IntegerTag(villager.IsConverting ? villager.VillagerConversionTime : -1);
            if (villager.ConversionStarter is { } starter) {
                data["ConversionPlayer"] = new ArrayTag<int>(UuidInts(starter));
            }
        }

        if (entity is ZombifiedPiglin piglin) {
            data["anger_end_time"] = new LongTag(piglin.PersistentAngerEndTime);
            if (piglin.PersistentAngerTarget is { } angryAt) {
                data["angry_at"] = new ArrayTag<int>(UuidInts(angryAt));
            }
        }

        if (entity is Projectile projectile) {
            SaveProjectile(projectile, data);
        }
    }

    private void SaveProjectile(Projectile projectile, Dictionary<string, INbtTag> data) {
        if (projectile.OwnerUuid is { } owner) {
            data["Owner"] = new ArrayTag<int>(UuidInts(owner));
        }

        if (projectile.LeftOwner) {
            data["LeftOwner"] = Flag(true);
        }

        data["HasBeenShot"] = Flag(projectile.HasBeenShot);
        data["Rotation"] = new ListTag(new FloatTag(projectile.YRot), new FloatTag(projectile.XRot));

        switch (projectile) {
            case AbstractArrow arrow:
                data["life"] = new ShortTag((short)arrow.Life);
                data["shake"] = new ByteTag((sbyte)arrow.Shake);
                data["inGround"] = Flag(arrow.InGround);
                data["pickup"] = new ByteTag((sbyte)arrow.Pickup);
                data["damage"] = new DoubleTag(arrow.BaseDamage);
                data["crit"] = Flag(arrow.CritArrow);
                data["PierceLevel"] = new ByteTag(arrow.PierceLevel);
                data["SoundEvent"] = new StringTag(arrow.SoundEvent.Identifier.ToString());
                data["item"] = arrow.PickupItemStack.ToNbt(registry);
                if (arrow.FiredFromWeapon is { } weapon) {
                    data["weapon"] = weapon.ToNbt(registry);
                }

                if (arrow is ThrownTrident trident) {
                    data["DealtDamage"] = Flag(trident.DealtDamage);
                }

                if (arrow is SpectralArrow spectral) {
                    data["Duration"] = new IntegerTag(spectral.Duration);
                }

                break;
            case ThrowableItemProjectile throwable:
                data["Item"] = throwable.Item.ToNbt(registry);
                break;
            case AbstractHurtingProjectile hurting:
                data["acceleration_power"] = new DoubleTag(hurting.AccelerationPower);
                break;
        }
    }

    private void LoadUndead(Entity entity, CompoundTag tag) {
        if (entity is Mob mob) {
            mob.CanPickUpLoot = IsSet(tag["CanPickUpLoot"]);
            if (tag["drop_chances"] is CompoundTag chances) {
                foreach (EquipmentSlot slot in Enum.GetValues<EquipmentSlot>()) {
                    if (chances[SlotName(slot)] is { } chance) {
                        mob.SetDropChance(slot, Math.Max(0.0f, chance.AsFloat()));
                    }
                }
            }
        }

        switch (entity) {
            case Skeleton skeleton:
                skeleton.StrayConversionTime = tag["StrayConversionTime"]?.AsInt() ?? -1;
                skeleton.InPowderSnowTime = tag["FreezingTime"]?.AsInt() ?? 0;
                break;
            case Bogged bogged:
                bogged.Sheared = IsSet(tag["sheared"]);
                break;
        }

        if (entity is Zombie zombie) {
            zombie.IsBaby = IsSet(tag["IsBaby"]);
            zombie.CanBreakDoors = IsSet(tag["CanBreakDoors"]);
            zombie.InWaterTime = tag["InWaterTime"]?.AsInt() ?? 0;
            int conversion = tag["DrownedConversionTime"]?.AsInt() ?? -1;
            zombie.DrownedConversionTime = conversion;
            zombie.SetUnderWaterConverting(conversion != -1);
        }

        if (entity is ZombieVillager villager) {
            int conversion = tag["ConversionTime"]?.AsInt() ?? -1;
            if (conversion != -1) {
                Guid? starter = tag["ConversionPlayer"] is ArrayTag<int> { Values.Length: 4 } uuid ? UuidFrom(uuid.Values) : null;
                villager.ConversionStarter = starter;
                villager.VillagerConversionTime = conversion;
                villager.Meta = (Minecraft.Schemas.Entities.Meta.Types.ZombieVillagerMeta)villager.Meta with { Converting = true };
            }
        }

        if (entity is ZombifiedPiglin piglin) {
            piglin.PersistentAngerEndTime = tag["anger_end_time"] is LongTag end ? end.Value : -1;
            piglin.PersistentAngerTarget = tag["angry_at"] is ArrayTag<int> { Values.Length: 4 } angry ? UuidFrom(angry.Values) : null;
        }

        if (entity is Projectile projectile) {
            LoadProjectile(projectile, tag);
        }
    }

    private void LoadProjectile(Projectile projectile, CompoundTag tag) {
        projectile.OwnerUuid = tag["Owner"] is ArrayTag<int> { Values.Length: 4 } owner ? UuidFrom(owner.Values) : null;
        projectile.LeftOwner = IsSet(tag["LeftOwner"]);
        projectile.HasBeenShot = IsSet(tag["HasBeenShot"]);
        if (tag["Rotation"] is ListTag { Tags.Length: 2 } rotation) {
            projectile.SetRotation(rotation.Tags[0].AsFloat(), rotation.Tags[1].AsFloat());
        }

        switch (projectile) {
            case AbstractArrow arrow:
                arrow.Life = tag["life"]?.AsInt() ?? 0;
                arrow.Shake = (tag["shake"]?.AsInt() ?? 0) & 255;
                arrow.InGround = IsSet(tag["inGround"]);
                arrow.BaseDamage = tag["damage"] is { } damage ? damage.AsDouble() : 2.0;
                int pickup = tag["pickup"]?.AsInt() ?? 0;
                arrow.Pickup = pickup is < 0 or > 2 ? AbstractArrow.PickupRule.Disallowed : (AbstractArrow.PickupRule)pickup;
                arrow.CritArrow = IsSet(tag["crit"]);
                arrow.PierceLevel = (sbyte)(tag["PierceLevel"]?.AsInt() ?? 0);
                if (tag["SoundEvent"] is StringTag { Value: { } sound } && registry.SoundTypes.Contains(Minecraft.Schemas.Identifier.Parse(sound))) {
                    arrow.SoundEvent = registry.SoundTypes[Minecraft.Schemas.Identifier.Parse(sound)];
                }

                if (tag["item"] is { } item) {
                    arrow.PickupItemStack = ItemStack.FromNbt(item, registry);
                }

                arrow.FiredFromWeapon = tag["weapon"] is { } weapon ? ItemStack.FromNbt(weapon, registry) : null;
                if (arrow is ThrownTrident trident) {
                    trident.DealtDamage = IsSet(tag["DealtDamage"]);
                }

                if (arrow is SpectralArrow spectral) {
                    spectral.Duration = tag["Duration"]?.AsInt() ?? 200;
                }

                break;
            case ThrowableItemProjectile throwable when tag["Item"] is { } thrown:
                throwable.Item = ItemStack.FromNbt(thrown, registry);
                break;
            case AbstractHurtingProjectile hurting:
                hurting.AccelerationPower = tag["acceleration_power"] is { } power ? power.AsDouble() : 0.1;
                break;
        }
    }
}
