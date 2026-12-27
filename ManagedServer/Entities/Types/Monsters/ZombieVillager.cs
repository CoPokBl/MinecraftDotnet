using ManagedServer.Worlds;
using Minecraft.Data.Entities;
using Minecraft.Data.Generated;
using Minecraft.Packets.Play.ClientBound;
using Minecraft.Schemas;
using Minecraft.Schemas.Entities.Meta.Types;

namespace ManagedServer.Entities.Types.Monsters;

/// <summary>
/// Vanilla's <c>ZombieVillager</c>: a zombie that can be cured. A golden apple fed to one under weakness
/// starts a three to five minute cure, hastened by iron bars and beds nearby, at the end of which it is a
/// villager again.
/// </summary>
/// <remarks>
/// What it was as a villager (profession, trades, gossip, experience) is not kept, since nothing here
/// ports a villager's data, so a cured one comes back a plain villager. Equipment it picked up is not
/// carried over either.
/// </remarks>
public class ZombieVillager(IEntityType? type = null)
    : Zombie(type ?? EntityType.ZombieVillager, new ZombieVillagerMeta(Converting: false) {
        Baby = false, SpecialType = 0, DrownedConversion = false
    }) {
    public override bool ConvertsInWater => false;

    /// <summary>Ticks left of the cure, or -1, vanilla's <c>ConversionTime</c>.</summary>
    public int VillagerConversionTime { get; set; } = -1;

    /// <summary>Who started the cure, vanilla's <c>ConversionPlayer</c>.</summary>
    public Guid? ConversionStarter { get; set; }

    public bool IsConverting => ((ZombieVillagerMeta)base.Meta).Converting ?? false;

    /// <summary>
    /// <c>startConverting</c>: weakness off, strength on for the length of the cure, and the cure sound
    /// on the client (entity event 16).
    /// </summary>
    public void StartConverting(Guid? player, int time) {
        ConversionStarter = player;
        VillagerConversionTime = time;
        base.Meta = (ZombieVillagerMeta)base.Meta with { Converting = true };
        Effects.Remove(PotionEffectType.Weakness);
        int amplifier = World is { } world ? Math.Min((int)world.Difficulty - 1, 0) : 0;
        Effects.Add(new PotionEffect(PotionEffectType.Strength, amplifier, time, false, true, true));
        SendToViewers(new ClientBoundEntityEventPacket {
            EntityId = NetId,
            Status = (ClientBoundEntityEventPacket.EntityEventType)16
        });
    }

    /// <summary>The cure's half of <c>ZombieVillager.tick</c>.</summary>
    public void TickCure(World world) {
        if (!IsAlive || !IsConverting) {
            return;
        }

        VillagerConversionTime -= ConversionProgress(world);
        if (VillagerConversionTime > 0) {
            return;
        }

        if (ConvertTo(world, EntityType.Villager) is { } villager) {
            villager.Effects.Add(new PotionEffect(PotionEffectType.Nausea, 0, 200, false, true, true));
            if (!(base.Meta.Silent ?? false)) {
                PlayLevelEvent(world, 1027);
            }
        }
    }

    /// <summary>
    /// <c>getConversionProgress</c>: one a tick, and one tick in a hundred a look at the eight by eight by
    /// eight around it, where each of up to fourteen curing blocks adds one with a chance of three in ten.
    /// </summary>
    private int ConversionProgress(World world) {
        int amount = 1;
        if (!(Random.NextFloat() < 0.01f)) {
            return amount;
        }

        Minecraft.Registry.MinecraftRegistry registry = world.Server.Registry;
        int found = 0;
        int x0 = (int)Position.X, y0 = (int)Position.Y, z0 = (int)Position.Z;
        for (int x = x0 - 4; x < x0 + 4 && found < 14; x++) {
            for (int y = y0 - 4; y < y0 + 4 && found < 14; y++) {
                for (int z = z0 - 4; z < z0 + 4 && found < 14; z++) {
                    Identifier block = world.GetBlockOr(new Minecraft.Schemas.Vec.Vec3<int>(x, y, z), Block.Air).Identifier;
                    if (!registry.Blocks.Tags.Contains(registry, SpeedsUpCuring, block)) {
                        continue;
                    }

                    if (Random.NextFloat() < 0.3f) {
                        amount++;
                    }

                    found++;
                }
            }
        }

        return amount;
    }

    private static readonly Identifier SpeedsUpCuring = "minecraft:speeds_up_zombie_villager_curing";
}
