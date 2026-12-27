using ManagedServer.Entities.Types;
using ManagedServer.Entities.Types.Monsters;
using ManagedServer.Worlds;
using Minecraft.Data.Blocks;
using Minecraft.Data.Generated;
using Minecraft.Implementations.Storage;
using Minecraft.Registry;
using NBT;
using NBT.Tags;

namespace ManagedServer.Entities.Persistence;

/// <summary>
/// <c>addAdditionalSaveData</c> and <c>readAdditionalSaveData</c> of <c>Enderman</c> (with
/// <c>NeutralMob</c>'s two keys), <c>AbstractCubeMob</c> and <c>Endermite</c>, under vanilla's keys, for
/// <see cref="EntitySerialiser"/>. A spider's climbing flag and a silverfish have nothing saved.
/// </summary>
internal static class MonsterSaveData {
    public static void Save(Entity entity, Dictionary<string, INbtTag> data, MinecraftRegistry registry) {
        switch (entity) {
            case Enderman enderman:
                if (enderman.CarriedBlock is { } carried) {
                    data["carriedBlockState"] = BlockStateNames.ToPaletteTag(carried.StateId, registry);
                }

                data["anger_end_time"] = new LongTag(enderman.PersistentAngerEndTime);
                if (enderman.PersistentAngerTarget is { } target) {
                    data["angry_at"] = new ArrayTag<int>(EntitySerialiser.UuidInts(target.Uuid));
                }

                break;

            case AbstractCubeMob cube:
                data["Size"] = new IntegerTag(cube.Size - 1);
                data["wasOnGround"] = new ByteTag(cube.WasOnGround ? (sbyte)1 : (sbyte)0);
                break;

            case Endermite endermite:
                data["Lifetime"] = new IntegerTag(endermite.Life);
                break;
        }
    }

    /// <summary>
    /// A cube's size goes in without topping its health up, so the saved health stands. An enderman's
    /// carried air reads as nothing, and its old <c>AngerTime</c> countdown is still read when
    /// <c>anger_end_time</c> is absent, as <c>readPersistentAngerSaveData</c> does.
    /// </summary>
    public static void Load(Entity entity, CompoundTag tag, MinecraftRegistry registry) {
        switch (entity) {
            case Enderman enderman:
                if (tag["carriedBlockState"] is { } carried) {
                    IBlock block = registry.Blocks.GetByStateId(BlockStateNames.FromPaletteTag(carried, registry));
                    enderman.CarriedBlock = block.Air ? null : block;
                }

                INeutralMob neutral = enderman;
                if (tag["anger_end_time"] is LongTag end) {
                    enderman.PersistentAngerEndTime = end.Value;
                }
                else if (tag["AngerTime"] is IntegerTag angerTime) {
                    neutral.SetTimeToRemainAngry(angerTime.Value);
                }
                else {
                    enderman.PersistentAngerEndTime = INeutralMob.NoAngerEndTime;
                }

                if (tag["angry_at"] is ArrayTag<int> { Values.Length: 4 } uuid) {
                    enderman.PersistentAngerTarget = new EntityReference(EntitySerialiser.UuidFrom(uuid.Values));
                }

                break;

            case AbstractCubeMob cube:
                cube.SetSize((tag["Size"]?.GetInteger() ?? 0) + 1, false);
                cube.WasOnGround = tag["wasOnGround"] is ByteTag { Value: not 0 };
                break;

            case Endermite endermite:
                endermite.Life = tag["Lifetime"]?.GetInteger() ?? 0;
                break;
        }
    }
}
