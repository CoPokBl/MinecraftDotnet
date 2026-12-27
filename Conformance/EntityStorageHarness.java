import java.io.DataInputStream;
import java.lang.reflect.Field;
import java.lang.reflect.Method;
import java.nio.file.Files;
import java.nio.file.Path;
import java.util.ArrayList;
import java.util.HashMap;
import java.util.List;
import java.util.Map;
import java.util.UUID;
import net.minecraft.SharedConstants;
import net.minecraft.nbt.CompoundTag;
import net.minecraft.nbt.NbtIo;
import net.minecraft.nbt.Tag;
import net.minecraft.server.Bootstrap;
import net.minecraft.server.level.ServerLevel;
import net.minecraft.util.ProblemReporter;
import net.minecraft.world.entity.AgeableMob;
import net.minecraft.world.entity.Entity;
import net.minecraft.world.entity.EntitySpawnReason;
import net.minecraft.world.entity.EntityType;
import net.minecraft.world.entity.ExperienceOrb;
import net.minecraft.world.entity.LivingEntity;
import net.minecraft.world.entity.Mob;
import net.minecraft.world.entity.animal.rabbit.Rabbit;
import net.minecraft.world.entity.animal.sheep.Sheep;
import net.minecraft.world.entity.item.ItemEntity;
import net.minecraft.world.level.ChunkPos;
import net.minecraft.world.level.Level;
import net.minecraft.world.level.chunk.storage.RegionFile;
import net.minecraft.world.level.chunk.storage.RegionStorageInfo;
import net.minecraft.world.level.storage.TagValueInput;

/**
 * Loads the entity chunks EntityStorageSamples wrote, with vanilla's own region reader and
 * {@code EntityType.loadEntityRecursive}, and checks every entity reads back as what was saved.
 *
 * <p>Usage: {@code java EntityStorageHarness <samples dir>}, the directory holding {@code entities/} and
 * {@code expected.txt}. See Conformance/entitystorage.sh.
 *
 * <p>This pins the format, not the behaviour: that each key the port writes is one vanilla reads, under
 * the name and with the type it reads it as. The entities are made against the same constructor-free
 * {@code ServerLevel} SpawningHarness uses.
 */
public class EntityStorageHarness {
    public static void main(String[] args) throws Exception {
        SharedConstants.tryDetectVersion();
        Bootstrap.bootStrap();

        Path samples = Path.of(args[0]);
        Path entities = samples.resolve("entities");
        SpawningHarness.registries = Harness.buildRegistryAccess();
        ServerLevel level = SpawningHarness.serverLevel();
        // EntityType.create asks the difficulty before it builds a monster, which reads the level data.
        Field levelData = net.minecraft.world.level.Level.class.getDeclaredField("levelData");
        levelData.setAccessible(true);
        levelData.set(level, level.getServer().getWorldData().overworldData());

        // A hostile mob's EntityType.create asks the level for its difficulty, which the spawner's level
        // never needed.
        Field levelData = net.minecraft.world.level.Level.class.getDeclaredField("levelData");
        levelData.setAccessible(true);
        levelData.set(level, level.getServer().getWorldData().overworldData());

        Map<UUID, String[]> expected = new HashMap<>();
        for (String line : Files.readAllLines(samples.resolve("expected.txt"))) {
            String[] fields = line.split(" ");
            expected.put(UUID.fromString(fields[0]), fields);
        }

        List<String> failures = new ArrayList<>();
        int read = 0;
        int dataVersion = SharedConstants.getCurrentVersion().dataVersion().version();

        try (var files = Files.list(entities)) {
            for (Path file : files.filter(p -> p.getFileName().toString().endsWith(".mca")).toList()) {
                String[] parts = file.getFileName().toString().split("\\.");
                int regionX = Integer.parseInt(parts[1]);
                int regionZ = Integer.parseInt(parts[2]);

                try (RegionFile region = new RegionFile(new RegionStorageInfo("entitystorage", Level.OVERWORLD, "entities"),
                    file, entities, true)) {

                    for (int x = 0; x < 32; x++) {
                        for (int z = 0; z < 32; z++) {
                            ChunkPos pos = new ChunkPos(regionX * 32 + x, regionZ * 32 + z);
                            CompoundTag chunk;
                            try (DataInputStream stream = region.getChunkDataInputStream(pos)) {
                                if (stream == null) {
                                    continue;
                                }
                                chunk = NbtIo.read(stream);
                            }

                            if (chunk.getIntOr("DataVersion", -1) != dataVersion) {
                                failures.add(pos + ": DataVersion " + chunk.getIntOr("DataVersion", -1) + ", not " + dataVersion);
                            }

                            ChunkPos stored = chunk.read("Position", ChunkPos.CODEC).orElse(null);
                            if (!pos.equals(stored)) {
                                failures.add(pos + ": Position reads as " + stored);
                            }

                            for (Tag tag : chunk.getListOrEmpty("Entities")) {
                                Entity entity = EntityType.loadEntityRecursive(
                                    TagValueInput.create(ProblemReporter.DISCARDING, SpawningHarness.registries, (CompoundTag) tag),
                                    level, EntitySpawnReason.LOAD, e -> e);
                                if (entity == null) {
                                    failures.add(pos + ": vanilla made nothing of " + tag);
                                    continue;
                                }

                                read++;
                                check(entity, expected.remove(entity.getUUID()), failures);
                            }
                        }
                    }
                }
            }
        }

        for (UUID missing : expected.keySet()) {
            failures.add("never read back: " + String.join(" ", expected.get(missing)));
        }

        System.out.println("=== entity storage vs " + SharedConstants.getCurrentVersion().name() + " ===");
        System.out.println(read + " entities read back, " + failures.size() + " differences");
        failures.forEach(f -> System.out.println("  " + f));
        System.exit(failures.isEmpty() ? 0 : 1);
    }

    private static void check(Entity entity, String[] fields, List<String> failures) throws Exception {
        String who = EntityType.getKey(entity.getType()) + " " + entity.getUUID();
        if (fields == null) {
            failures.add(who + ": not one that was written");
            return;
        }

        expect(failures, who, "type", fields[1], EntityType.getKey(entity.getType()).toString());
        expect(failures, who, "x", fields[2], Double.toString(entity.getX()));
        expect(failures, who, "y", fields[3], Double.toString(entity.getY()));
        expect(failures, who, "z", fields[4], Double.toString(entity.getZ()));

        for (int i = 5; i < fields.length; i++) {
            String[] pair = fields[i].split("=", 2);
            String actual = switch (pair[0]) {
                case "yaw" -> Float.toString(entity.getYRot());
                case "health" -> Float.toString(((LivingEntity) entity).getHealth());
                case "left" -> Boolean.toString(((Mob) entity).isLeftHanded());
                case "color" -> Integer.toString(((Sheep) entity).getColor().getId());
                case "baby" -> Boolean.toString(((AgeableMob) entity).isBaby());
                case "variant" -> holderId(invoke(entity, "getVariant"));
                case "sound_variant" -> holderId(invoke(entity, "getSoundVariant"));
                case "rabbit_type" -> Integer.toString(((Rabbit) entity).getVariant().id());
                case "item" -> net.minecraft.core.registries.BuiltInRegistries.ITEM.getKey(((ItemEntity) entity).getItem().getItem()).toString();
                case "count" -> Integer.toString(((ItemEntity) entity).getItem().getCount());
                case "age" -> Integer.toString(((ItemEntity) entity).getAge());
                case "pickup_delay" -> Integer.toString(field(entity, ItemEntity.class, "pickupDelay"));
                case "value" -> Integer.toString(((ExperienceOrb) entity).getValue());
                case "powered" -> Boolean.toString(((net.minecraft.world.entity.monster.Creeper) entity).isPowered());
                case "ignited" -> Boolean.toString(((net.minecraft.world.entity.monster.Creeper) entity).isIgnited());
                case "max_swell" -> Integer.toString(field(entity, net.minecraft.world.entity.monster.Creeper.class, "maxSwell"));
                case "explosion_radius" -> Integer.toString(field(entity, net.minecraft.world.entity.monster.Creeper.class, "explosionRadius"));
                case "fuse" -> Integer.toString(((net.minecraft.world.entity.item.PrimedTnt) entity).getFuse());
                case "explosion_power" -> Float.toString(floatField(entity, net.minecraft.world.entity.item.PrimedTnt.class, "explosionPower"));
                case "block_state" -> net.minecraft.core.registries.BuiltInRegistries.BLOCK.getKey(((net.minecraft.world.entity.item.PrimedTnt) entity).getBlockState().getBlock()).toString();
                case "size" -> Integer.toString(((net.minecraft.world.entity.monster.cubemob.AbstractCubeMob) entity).getSize());
                case "was_on_ground" -> Boolean.toString(field(entity, net.minecraft.world.entity.monster.cubemob.AbstractCubeMob.class, "wasOnGround") != 0);
                case "carried" -> net.minecraft.core.registries.BuiltInRegistries.BLOCK.getKey(
                        ((net.minecraft.world.entity.monster.Enderman) entity).getCarriedBlock().getBlock()).toString();
                case "anger_end" -> Long.toString(((net.minecraft.world.entity.monster.Enderman) entity).getPersistentAngerEndTime());
                case "angry_at" -> ((net.minecraft.world.entity.monster.Enderman) entity).getPersistentAngerTarget().getUUID().toString();
                case "lifetime" -> Integer.toString(field(entity, net.minecraft.world.entity.monster.Endermite.class, "life"));
                default -> "unknown key " + pair[0];
            };
            expect(failures, who, pair[0], pair[1], actual);
        }
    }

    private static void expect(List<String> failures, String who, String what, String expected, String actual) {
        boolean same = expected.equals(actual);
        if (!same) {
            try {
                same = Double.parseDouble(expected) == Double.parseDouble(actual);
            } catch (NumberFormatException ignored) {
            }
        }

        if (!same) {
            failures.add(who + ": " + what + " wrote " + expected + ", vanilla read " + actual);
        }
    }

    /** A getter that may be private, found on the entity's class or one above it. */
    private static Object invoke(Object on, String name) throws Exception {
        for (Class<?> type = on.getClass(); type != null; type = type.getSuperclass()) {
            for (Method method : type.getDeclaredMethods()) {
                if (method.getName().equals(name) && method.getParameterCount() == 0) {
                    method.setAccessible(true);
                    return method.invoke(on);
                }
            }
        }

        throw new NoSuchMethodException(on.getClass().getName() + "." + name);
    }

    private static int field(Object on, Class<?> type, String name) throws Exception {
        Field field = type.getDeclaredField(name);
        field.setAccessible(true);
        return field.getType() == boolean.class ? (field.getBoolean(on) ? 1 : 0) : field.getInt(on);
    }

    private static float floatField(Object on, Class<?> type, String name) throws Exception {
        Field field = type.getDeclaredField(name);
        field.setAccessible(true);
        return field.getFloat(on);
    }

    private static String holderId(Object holder) {
        return ((net.minecraft.core.Holder<?>) holder).unwrapKey().map(k -> k.identifier().toString()).orElse("?");
    }
}
