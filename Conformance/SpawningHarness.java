import java.io.BufferedOutputStream;
import java.io.ByteArrayOutputStream;
import java.io.DataOutputStream;
import java.io.FileOutputStream;
import java.lang.reflect.Field;
import java.nio.file.Files;
import java.nio.file.Path;
import java.util.ArrayList;
import java.util.HashMap;
import java.util.List;
import java.util.Map;
import java.util.Random;
import java.util.function.Predicate;
import java.util.zip.GZIPOutputStream;
import net.minecraft.SharedConstants;
import net.minecraft.commands.arguments.blocks.BlockStateParser;
import net.minecraft.core.BlockPos;
import net.minecraft.core.Holder;
import net.minecraft.core.QuartPos;
import net.minecraft.core.Registry;
import net.minecraft.core.RegistryAccess;
import net.minecraft.core.registries.Registries;
import net.minecraft.nbt.CompoundTag;
import net.minecraft.nbt.NbtIo;
import net.minecraft.resources.Identifier;
import net.minecraft.server.Bootstrap;
import net.minecraft.server.level.ServerLevel;
import net.minecraft.util.ProblemReporter;
import net.minecraft.util.RandomSource;
import net.minecraft.world.Difficulty;
import net.minecraft.world.DifficultyInstance;
import net.minecraft.world.attribute.EnvironmentAttributes;
import net.minecraft.world.entity.Entity;
import net.minecraft.world.entity.EntityType;
import net.minecraft.world.entity.MobCategory;
import net.minecraft.world.flag.FeatureFlags;
import net.minecraft.world.level.ChunkPos;
import net.minecraft.world.level.LightLayer;
import net.minecraft.world.level.NaturalSpawner;
import net.minecraft.world.level.WorldGenLevel;
import net.minecraft.world.level.biome.Biome;
import net.minecraft.world.level.biome.BiomeManager;
import net.minecraft.world.level.block.Block;
import net.minecraft.world.level.block.Blocks;
import net.minecraft.world.level.block.state.BlockState;
import net.minecraft.world.level.border.WorldBorder;
import net.minecraft.world.level.chunk.ChunkAccess;
import net.minecraft.world.level.chunk.status.ChunkStatus;
import net.minecraft.world.level.dimension.BuiltinDimensionTypes;
import net.minecraft.world.level.dimension.DimensionType;
import net.minecraft.world.level.gamerules.GameRules;
import net.minecraft.world.level.levelgen.Heightmap;
import net.minecraft.world.level.levelgen.LegacyRandomSource;
import net.minecraft.world.level.levelgen.NoiseGeneratorSettings;
import net.minecraft.world.level.levelgen.RandomState;
import net.minecraft.world.level.levelgen.WorldgenRandom;
import net.minecraft.world.level.material.FluidState;
import net.minecraft.world.level.storage.TagValueOutput;

/**
 * Runs the real {@code NaturalSpawner.spawnMobsForChunkGeneration} over a grid of built scenes and writes
 * down the scenes and every mob it placed, for ChunkGenerationSpawnConformanceTest.
 *
 * <p>Usage: {@code java SpawningHarness <fixture> <seed> <size>}. See Conformance/spawning.sh.
 *
 * <p>The scenes are built here rather than generated, so the input is chosen for what it exercises: every
 * biome whose creature list is not empty, ground the spawn rules accept and ground they refuse, leaves,
 * water, plants and fences in the way, and light on either side of the thresholds. The port is run over
 * the same blocks, light and biomes, so what is measured is the spawner and the finalizeSpawn methods it
 * reaches, not anybody's terrain.
 *
 * <p>The randoms are the real ones: the spawner's own {@code WorldgenRandom} seeded by
 * {@code setDecorationSeed}, and the level random {@code WorldGenRegion} hands out, which is the world's
 * {@code worldgen_region_random} factory at the chunk's corner. Mobs are created against a
 * {@code ServerLevel} allocated without its constructor and given only its registries, its dimension
 * type and game rules; a constructor or a finalizeSpawn reaching for anything else fails loudly.
 */
public class SpawningHarness {
    private static final int MIN_Y = -64;
    private static final int HEIGHT = 384;
    private static final int SEA_LEVEL = 63;
    private static final int BAND_MARGIN = 4;

    /** How far past the chunk's edge the band is recorded. */
    private static final int RING = 1;

    static RegistryAccess.Frozen registries;
    private static final List<String> blockPalette = new ArrayList<>();
    private static final Map<BlockState, Integer> blockIndices = new HashMap<>();
    private static final List<String> biomePalette = new ArrayList<>();
    private static final Map<String, Integer> biomeIndices = new HashMap<>();

    public static void main(String[] args) throws Exception {
        if (args.length < 3) {
            System.err.println("usage: SpawningHarness <fixture> <seed> <size>");
            System.exit(2);
        }

        SharedConstants.tryDetectVersion();
        Bootstrap.bootStrap();

        Path fixture = Path.of(args[0]);
        long seed = Long.parseLong(args[1]);
        int size = Integer.parseInt(args[2]);

        registries = Harness.buildRegistryAccess();
        NoiseGeneratorSettings settings = registries.lookupOrThrow(Registries.NOISE_SETTINGS)
            .getOrThrow(NoiseGeneratorSettings.OVERWORLD).value();
        RandomState randomState = RandomState.create(registries.lookupOrThrow(Registries.NOISE), seed, settings);
        ServerLevel serverLevel = serverLevel();

        Registry<Biome> biomeRegistry = registries.lookupOrThrow(Registries.BIOME);
        List<Holder<Biome>> creatureBiomes = new ArrayList<>();
        List<Holder<Biome>> otherBiomes = new ArrayList<>();
        biomeRegistry.listElements()
            .sorted((a, b) -> a.key().identifier().toString().compareTo(b.key().identifier().toString()))
            .forEach(biome -> {
                String path = biome.key().identifier().getPath();
                if (path.startsWith("end") || path.equals("the_end") || path.equals("small_end_islands")
                    || path.equals("the_void") || path.contains("nether") || path.contains("crimson")
                    || path.contains("warped") || path.contains("soul_sand") || path.contains("basalt")) {
                    return;
                }

                boolean creatures = !biome.value().getAttributes()
                    .applyModifier(EnvironmentAttributes.NATURAL_MOB_SPAWNS, EnvironmentAttributes.NATURAL_MOB_SPAWNS.defaultValue())
                    .getMobsToSpawn(MobCategory.CREATURE).isEmpty();
                (creatures ? creatureBiomes : otherBiomes).add(biome);
            });

        Scene scene = new Scene(seed, size, creatureBiomes, otherBiomes);

        List<ChunkResult> results = new ArrayList<>();
        Map<String, Integer> byType = new java.util.TreeMap<>();
        int mobs = 0;
        for (int chunkX = 0; chunkX < size; chunkX++) {
            for (int chunkZ = 0; chunkZ < size; chunkZ++) {
                ChunkPos pos = new ChunkPos(chunkX, chunkZ);
                RandomSource regionRandom = randomState
                    .getOrCreateRandomFactory(Identifier.withDefaultNamespace("worldgen_region_random"))
                    .at(pos.getWorldPosition());
                SpawnLevel level = new SpawnLevel(scene, serverLevel, regionRandom, seed);

                WorldgenRandom random = new WorldgenRandom(new LegacyRandomSource(0L));
                random.setDecorationSeed(seed, pos.getMinBlockX(), pos.getMinBlockZ());
                BlockPos sourcePos = pos.getWorldPosition().atY(MIN_Y + HEIGHT - 1);
                NaturalSpawner.spawnMobsForChunkGeneration(level, sourcePos, pos, random);

                ChunkResult result = new ChunkResult(chunkX, chunkZ, level.readTerrain, new ArrayList<>());
                for (Entity entity : level.spawned) {
                    TagValueOutput output = TagValueOutput.createWithContext(ProblemReporter.DISCARDING, registries);
                    entity.saveWithoutId(output);
                    CompoundTag tag = output.buildResult();
                    tag.putString("id", EntityType.getKey(entity.getType()).toString());
                    ByteArrayOutputStream bytes = new ByteArrayOutputStream();
                    NbtIo.write(tag, new DataOutputStream(bytes));
                    result.entities.add(bytes.toByteArray());
                    byType.merge(EntityType.getKey(entity.getType()).getPath(), 1, Integer::sum);
                }
                mobs += result.entities.size();
                results.add(result);
            }
        }

        Files.createDirectories(fixture.getParent());
        try (DataOutputStream out = new DataOutputStream(new GZIPOutputStream(
            new BufferedOutputStream(new FileOutputStream(fixture.toFile()))))) {

            out.writeLong(seed);
            out.writeInt(MIN_Y);
            out.writeInt(HEIGHT);

            List<int[]> biomeGrids = new ArrayList<>();
            List<int[][]> chunkData = new ArrayList<>();
            for (int chunkX = -1; chunkX <= size; chunkX++) {
                for (int chunkZ = -1; chunkZ <= size; chunkZ++) {
                    biomeGrids.add(scene.biomeGrid(chunkX, chunkZ));
                }
            }
            for (ChunkResult result : results) {
                chunkData.add(result.terrain ? scene.band(result.x, result.z) : null);
            }

            out.writeInt(blockPalette.size());
            for (String value : blockPalette) {
                out.writeUTF(value);
            }
            out.writeInt(biomePalette.size());
            for (String value : biomePalette) {
                out.writeUTF(value);
            }

            out.writeInt((size + 2) * (size + 2));
            int at = 0;
            for (int chunkX = -1; chunkX <= size; chunkX++) {
                for (int chunkZ = -1; chunkZ <= size; chunkZ++) {
                    out.writeInt(chunkX);
                    out.writeInt(chunkZ);
                    for (int cell : biomeGrids.get(at++)) {
                        out.writeShort(cell);
                    }
                }
            }

            out.writeInt(results.size());
            for (int i = 0; i < results.size(); i++) {
                ChunkResult result = results.get(i);
                int[][] band = chunkData.get(i);
                out.writeInt(result.x);
                out.writeInt(result.z);
                out.writeBoolean(result.terrain);
                if (result.terrain) {
                for (int value : band[0]) {
                    out.writeShort(value);
                }
                for (int value : band[1]) {
                    out.writeShort(value);
                }
                out.writeInt(band[2][0]);
                out.writeInt(band[2][1]);
                writeRuns(out, band[3]);
                writeRuns(out, band[4]);
                writeRuns(out, band[5]);
                }

                out.writeInt(result.entities.size());
                for (byte[] entity : result.entities) {
                    out.writeInt(entity.length);
                    out.write(entity);
                }
            }
        }

        long withMobs = results.stream().filter(r -> !r.entities.isEmpty()).count();
        long withTerrain = results.stream().filter(ChunkResult::terrain).count();
        System.out.println("=== spawning fixture vs " + SharedConstants.getCurrentVersion().name() + " ===");
        System.out.println(results.size() + " chunks, " + withTerrain + " read the level, " + withMobs + " with mobs, " + mobs + " mobs, "
            + creatureBiomes.size() + " creature biomes, " + Files.size(fixture) / 1024 + "KB written to " + fixture);
        System.out.println("By type: " + byType);
    }

    /** A {@code ServerLevel} holding only what creating, finalising and saving a mob reads off it. */
    static ServerLevel serverLevel() throws ReflectiveOperationException {
        Field theUnsafe = sun.misc.Unsafe.class.getDeclaredField("theUnsafe");
        theUnsafe.setAccessible(true);
        sun.misc.Unsafe unsafe = (sun.misc.Unsafe) theUnsafe.get(null);

        net.minecraft.server.dedicated.DedicatedServer server = (net.minecraft.server.dedicated.DedicatedServer)
            unsafe.allocateInstance(net.minecraft.server.dedicated.DedicatedServer.class);
        set(server, net.minecraft.server.MinecraftServer.class, "gameRules", new GameRules(FeatureFlags.DEFAULT_FLAGS));
        set(server, net.minecraft.server.MinecraftServer.class, "worldData", new net.minecraft.world.level.storage.PrimaryLevelData(
            new net.minecraft.world.level.LevelSettings("spawning", net.minecraft.world.level.GameType.SURVIVAL,
                net.minecraft.world.level.LevelSettings.DifficultySettings.DEFAULT, false,
                net.minecraft.world.level.WorldDataConfiguration.DEFAULT),
            net.minecraft.world.level.storage.PrimaryLevelData.SpecialWorldProperty.NONE,
            com.mojang.serialization.Lifecycle.stable()));

        ServerLevel level = (ServerLevel) unsafe.allocateInstance(ServerLevel.class);
        set(level, net.minecraft.world.level.Level.class, "registryAccess", registries);
        set(level, net.minecraft.world.level.Level.class, "dimensionTypeRegistration",
            registries.lookupOrThrow(Registries.DIMENSION_TYPE).getOrThrow(BuiltinDimensionTypes.OVERWORLD));
        set(level, ServerLevel.class, "server", server);

        // Every entity constructor asks for an id the chunk map does not already hold.
        net.minecraft.server.level.ChunkMap map = (net.minecraft.server.level.ChunkMap)
            unsafe.allocateInstance(net.minecraft.server.level.ChunkMap.class);
        set(map, net.minecraft.server.level.ChunkMap.class, "entityMap", new it.unimi.dsi.fastutil.ints.Int2ObjectOpenHashMap<>());
        net.minecraft.server.level.ServerChunkCache cache = (net.minecraft.server.level.ServerChunkCache)
            unsafe.allocateInstance(net.minecraft.server.level.ServerChunkCache.class);
        set(cache, net.minecraft.server.level.ServerChunkCache.class, "chunkMap", map);
        set(level, ServerLevel.class, "chunkSource", cache);
        return level;
    }

    private static void set(Object on, Class<?> type, String name, Object value) throws ReflectiveOperationException {
        Field field = type.getDeclaredField(name);
        field.setAccessible(true);
        field.set(on, value);
    }

    private static int blockIndex(BlockState state) {
        return blockIndices.computeIfAbsent(state, s -> {
            blockPalette.add(BlockStateParser.serialize(s));
            return blockPalette.size() - 1;
        });
    }

    private static int biomeIndex(Holder<Biome> biome) {
        return biomeIndices.computeIfAbsent(biome.getRegisteredName(), name -> {
            biomePalette.add(name);
            return biomePalette.size() - 1;
        });
    }

    private static void writeRuns(DataOutputStream out, int[] cells) throws Exception {
        List<int[]> runs = new ArrayList<>();
        int start = 0;
        for (int i = 1; i <= cells.length; i++) {
            if (i < cells.length && cells[i] == cells[start]) {
                continue;
            }
            runs.add(new int[] { i - start, cells[start] });
            start = i;
        }
        out.writeInt(runs.size());
        for (int[] run : runs) {
            out.writeInt(run[0]);
            out.writeInt(run[1]);
        }
    }

    /**
     * One chunk's outcome. Most chunks never get past the spawner's first draw and read nothing, so only
     * the ones that read the level carry their terrain.
     */
    private record ChunkResult(int x, int z, boolean terrain, List<byte[]> entities) { }

    /**
     * The built world: a grid of chunks, each with a biome layout, a surface and things standing on it,
     * and the light over it. Everything is drawn from a {@link Random} seeded per chunk, so a chunk's
     * scene does not depend on the order chunks are built in.
     */
    private static final class Scene {
        private final long seed;
        private final int size;
        private final List<Holder<Biome>> creatureBiomes;
        private final List<Holder<Biome>> otherBiomes;
        private final Map<Long, BlockState[]> blocks = new HashMap<>();
        private final Map<Long, byte[]> skyLight = new HashMap<>();
        private final Map<Long, byte[]> blockLight = new HashMap<>();
        private final Map<Long, Holder<Biome>[]> biomes = new HashMap<>();

        private static final BlockState[] GROUND = {
            Blocks.GRASS_BLOCK.defaultBlockState(), Blocks.DIRT.defaultBlockState(), Blocks.SAND.defaultBlockState(),
            Blocks.RED_SAND.defaultBlockState(), Blocks.STONE.defaultBlockState(), Blocks.GRAVEL.defaultBlockState(),
            Blocks.SNOW_BLOCK.defaultBlockState(), Blocks.PODZOL.defaultBlockState(), Blocks.COARSE_DIRT.defaultBlockState(),
            Blocks.MYCELIUM.defaultBlockState(), Blocks.MUD.defaultBlockState(), Blocks.TERRACOTTA.defaultBlockState(),
            Blocks.SMOOTH_SANDSTONE.defaultBlockState(), Blocks.ICE.defaultBlockState(), Blocks.PACKED_ICE.defaultBlockState(),
            Blocks.GLASS.defaultBlockState(), Blocks.OAK_LEAVES.defaultBlockState().setValue(net.minecraft.world.level.block.LeavesBlock.PERSISTENT, true),
            Blocks.MAGMA_BLOCK.defaultBlockState(), Blocks.MOSS_BLOCK.defaultBlockState(), Blocks.CLAY.defaultBlockState(),
            Blocks.DIRT_PATH.defaultBlockState(), Blocks.FARMLAND.defaultBlockState(), Blocks.OAK_SLAB.defaultBlockState(),
            Blocks.MANGROVE_ROOTS.defaultBlockState(), Blocks.MUDDY_MANGROVE_ROOTS.defaultBlockState(),
            Blocks.JACK_O_LANTERN.defaultBlockState(), Blocks.BEDROCK.defaultBlockState(), Blocks.SOUL_SAND.defaultBlockState(),
            Blocks.CALCITE.defaultBlockState(), Blocks.SUSPICIOUS_SAND.defaultBlockState(), Blocks.ROOTED_DIRT.defaultBlockState()
        };

        @SuppressWarnings("unchecked")
        Scene(long seed, int size, List<Holder<Biome>> creatureBiomes, List<Holder<Biome>> otherBiomes) {
            this.seed = seed;
            this.size = size;
            this.creatureBiomes = creatureBiomes;
            this.otherBiomes = otherBiomes;
        }

        private Random randomFor(int chunkX, int chunkZ, long salt) {
            return new Random(seed ^ (chunkX * 341873128712L + chunkZ * 132897987541L + salt));
        }

        private static long key(int chunkX, int chunkZ) {
            return ChunkPos.pack(chunkX, chunkZ);
        }

        @SuppressWarnings("unchecked")
        Holder<Biome>[] biomesOf(int chunkX, int chunkZ) {
            return biomes.computeIfAbsent(key(chunkX, chunkZ), k -> {
                Random random = randomFor(chunkX, chunkZ, 1);
                int index = Math.floorMod(chunkX * 7 + chunkZ * 3, creatureBiomes.size());
                Holder<Biome> primary = creatureBiomes.get(index);
                Holder<Biome> secondary = random.nextInt(4) == 0
                    ? otherBiomes.get(random.nextInt(otherBiomes.size()))
                    : creatureBiomes.get(random.nextInt(creatureBiomes.size()));
                int split = random.nextInt(3);

                Holder<Biome>[] grid = new Holder[(HEIGHT / 4) * 16];
                for (int cellY = 0; cellY < HEIGHT / 4; cellY++) {
                    for (int cellZ = 0; cellZ < 4; cellZ++) {
                        for (int cellX = 0; cellX < 4; cellX++) {
                            boolean second = switch (split) {
                                case 0 -> false;
                                case 1 -> cellX >= 2;
                                default -> cellZ + cellX >= 4;
                            };
                            grid[(cellY * 4 + cellZ) * 4 + cellX] = second ? secondary : primary;
                        }
                    }
                }
                return grid;
            });
        }

        /**
         * One layer of a chunk's biome cells, z then x. Every layer of a scene is the same, so one is
         * written and the fixture's reader stacks it.
         */
        int[] biomeGrid(int chunkX, int chunkZ) {
            Holder<Biome>[] grid = biomesOf(chunkX, chunkZ);
            int[] cells = new int[16];
            for (int i = 0; i < 16; i++) {
                cells[i] = biomeIndex(grid[i]);
            }
            return cells;
        }

        Holder<Biome> noiseBiome(int quartX, int quartY, int quartZ) {
            Holder<Biome>[] grid = biomesOf(Math.floorDiv(quartX, 4), Math.floorDiv(quartZ, 4));
            int cellY = Math.clamp(quartY - QuartPos.fromBlock(MIN_Y), 0, HEIGHT / 4 - 1);
            return grid[(cellY * 4 + (quartZ & 3)) * 4 + (quartX & 3)];
        }

        private static int index(int x, int y, int z) {
            return ((y - MIN_Y) * 16 + (z & 15)) * 16 + (x & 15);
        }

        /**
         * The ground a biome's own creatures want under them, so the rarer spawn rules (a mooshroom's
         * mycelium, a turtle's sand, a camel's) are reached as well as the grass every farm animal takes.
         */
        private static BlockState groundFor(Holder<Biome> biome) {
            String path = biome.unwrapKey().orElseThrow().identifier().getPath();
            if (path.contains("desert") || path.contains("beach")) {
                return Blocks.SAND.defaultBlockState();
            }
            if (path.contains("mushroom")) {
                return Blocks.MYCELIUM.defaultBlockState();
            }
            if (path.contains("badlands")) {
                return Blocks.RED_SAND.defaultBlockState();
            }
            if (path.contains("snowy") || path.contains("ice") || path.contains("frozen") || path.contains("grove")
                || path.contains("slopes")) {
                return Blocks.SNOW_BLOCK.defaultBlockState();
            }
            if (path.contains("peaks") || path.contains("gravelly")) {
                return Blocks.STONE.defaultBlockState();
            }
            if (path.contains("mangrove") || path.contains("swamp")) {
                return Blocks.MUD.defaultBlockState();
            }
            if (path.contains("taiga")) {
                return Blocks.PODZOL.defaultBlockState();
            }
            if (path.contains("savanna")) {
                return Blocks.COARSE_DIRT.defaultBlockState();
            }
            return Blocks.GRASS_BLOCK.defaultBlockState();
        }

        BlockState[] blocksOf(int chunkX, int chunkZ) {
            long key = key(chunkX, chunkZ);
            BlockState[] existing = blocks.get(key);
            if (existing != null) {
                return existing;
            }

            BlockState[] states = new BlockState[HEIGHT * 256];
            java.util.Arrays.fill(states, Blocks.AIR.defaultBlockState());
            Random random = randomFor(chunkX, chunkZ, 2);

            int base = 61 + random.nextInt(10);
            if (random.nextInt(6) == 0) {
                base += 60 + random.nextInt(60);
            }
            boolean cliff = random.nextInt(3) == 0;
            int cliffAt = 4 + random.nextInt(8);
            int cliffHeight = 2 + random.nextInt(5);
            double slopeX = random.nextDouble() * 0.6 - 0.3;
            double slopeZ = random.nextDouble() * 0.6 - 0.3;

            BlockState favoured = random.nextBoolean()
                ? groundFor(biomesOf(chunkX, chunkZ)[0])
                : GROUND[random.nextInt(GROUND.length)];
            int[] surface = new int[256];
            for (int z = 0; z < 16; z++) {
                for (int x = 0; x < 16; x++) {
                    int top = base + (int) Math.floor(slopeX * x + slopeZ * z) + (cliff && x >= cliffAt ? cliffHeight : 0);
                    surface[z * 16 + x] = top;

                    for (int y = MIN_Y; y < top - 3; y++) {
                        states[index(x, y, z)] = Blocks.STONE.defaultBlockState();
                    }
                    for (int y = top - 3; y < top; y++) {
                        states[index(x, y, z)] = Blocks.DIRT.defaultBlockState();
                    }

                    int roll = random.nextInt(100);
                    BlockState ground = roll < 40 ? Blocks.GRASS_BLOCK.defaultBlockState()
                        : roll < 80 ? favoured
                        : GROUND[random.nextInt(GROUND.length)];
                    states[index(x, top, z)] = ground;
                }
            }

            // A pond: water a block deep, which the spawn heightmaps count as ground.
            if (random.nextInt(3) == 0) {
                int pondX = random.nextInt(12);
                int pondZ = random.nextInt(12);
                int radius = 1 + random.nextInt(3);
                for (int z = pondZ; z < Math.min(16, pondZ + radius * 2); z++) {
                    for (int x = pondX; x < Math.min(16, pondX + radius * 2); x++) {
                        states[index(x, surface[z * 16 + x], z)] = Blocks.WATER.defaultBlockState();
                    }
                }
            }

            // Things on the ground.
            for (int z = 0; z < 16; z++) {
                for (int x = 0; x < 16; x++) {
                    int above = surface[z * 16 + x] + 1;
                    BlockState ground = states[index(x, above - 1, z)];
                    if (!ground.getFluidState().isEmpty()) {
                        continue;
                    }

                    int roll = random.nextInt(100);
                    BlockState on = roll < 14 ? Blocks.SHORT_GRASS.defaultBlockState()
                        : roll < 16 ? Blocks.POPPY.defaultBlockState()
                        : roll < 18 ? Blocks.SNOW.defaultBlockState().setValue(net.minecraft.world.level.block.SnowLayerBlock.LAYERS, 1 + random.nextInt(3))
                        : roll < 19 ? Blocks.SWEET_BERRY_BUSH.defaultBlockState()
                        : roll < 20 ? Blocks.CACTUS.defaultBlockState()
                        : roll < 21 ? Blocks.OAK_FENCE.defaultBlockState()
                        : roll < 22 ? Blocks.MOSS_CARPET.defaultBlockState()
                        : roll < 23 ? Blocks.POWDER_SNOW.defaultBlockState()
                        : roll < 24 ? Blocks.TALL_GRASS.defaultBlockState()
                        : roll < 25 ? Blocks.FIRE.defaultBlockState()
                        : roll < 26 ? Blocks.REDSTONE_TORCH.defaultBlockState()
                        : roll < 27 ? Blocks.WITHER_ROSE.defaultBlockState()
                        : roll < 28 ? Blocks.STONE_PRESSURE_PLATE.defaultBlockState()
                        : null;
                    if (on == null) {
                        continue;
                    }

                    states[index(x, above, z)] = on;
                    if (on.is(Blocks.TALL_GRASS)) {
                        states[index(x, above, z)] = on.setValue(net.minecraft.world.level.block.DoublePlantBlock.HALF,
                            net.minecraft.world.level.block.state.properties.DoubleBlockHalf.LOWER);
                        states[index(x, above + 1, z)] = on.setValue(net.minecraft.world.level.block.DoublePlantBlock.HALF,
                            net.minecraft.world.level.block.state.properties.DoubleBlockHalf.UPPER);
                    }
                }
            }

            // Trees: a trunk with a slab of leaves over it, which MOTION_BLOCKING counts and the
            // NO_LEAVES map does not.
            int trees = random.nextInt(4);
            for (int t = 0; t < trees; t++) {
                int treeX = 2 + random.nextInt(12);
                int treeZ = 2 + random.nextInt(12);
                int ground = surface[treeZ * 16 + treeX];
                int height = 4 + random.nextInt(3);
                for (int y = ground + 1; y <= ground + height; y++) {
                    states[index(treeX, y, treeZ)] = Blocks.OAK_LOG.defaultBlockState();
                }
                int radius = 2 + random.nextInt(2);
                for (int dy = height - 1; dy <= height + 1; dy++) {
                    for (int dz = -radius; dz <= radius; dz++) {
                        for (int dx = -radius; dx <= radius; dx++) {
                            int x = treeX + dx;
                            int z = treeZ + dz;
                            if (x < 0 || x > 15 || z < 0 || z > 15 || (dx == 0 && dz == 0 && dy < height)) {
                                continue;
                            }
                            states[index(x, ground + dy, z)] = Blocks.OAK_LEAVES.defaultBlockState()
                                .setValue(net.minecraft.world.level.block.LeavesBlock.PERSISTENT, true);
                        }
                    }
                }
            }

            blocks.put(key, states);
            light(chunkX, chunkZ, states, random);
            return states;
        }

        /**
         * Sky light straight down each column, losing what each block it passes through takes, and dimmed
         * at random under a canopy for the light horizontal spread would bring; block light at random
         * near the ground. It only has to be the same on both sides, so plausible is enough.
         */
        private void light(int chunkX, int chunkZ, BlockState[] states, Random random) {
            byte[] sky = new byte[states.length];
            byte[] block = new byte[states.length];
            for (int z = 0; z < 16; z++) {
                for (int x = 0; x < 16; x++) {
                    int level = 15;
                    int shade = random.nextInt(5);
                    for (int y = MIN_Y + HEIGHT - 1; y >= MIN_Y; y--) {
                        BlockState state = states[index(x, y, z)];
                        int dampening = state.getLightDampening();
                        if (dampening > 0 || !state.getFluidState().isEmpty()) {
                            level = Math.max(0, level - Math.max(1, dampening) - (level == 15 ? shade : 0));
                        }
                        sky[index(x, y, z)] = (byte) level;
                    }

                    // A light source somewhere near: the same block light over the first few air
                    // blocks of the column, which is where the spawner reads it.
                    if (random.nextInt(12) == 0) {
                        byte value = (byte) random.nextInt(16);
                        int top = MIN_Y + HEIGHT - 1;
                        while (top > MIN_Y && states[index(x, top, z)].isAir()) {
                            top--;
                        }
                        for (int y = top + 1; y <= Math.min(MIN_Y + HEIGHT - 1, top + 3); y++) {
                            block[index(x, y, z)] = value;
                        }
                    }
                }
            }
            skyLight.put(key(chunkX, chunkZ), sky);
            blockLight.put(key(chunkX, chunkZ), block);
        }

        private final Map<Long, net.minecraft.world.level.chunk.ProtoChunk> chunks = new HashMap<>();

        /**
         * The blocks as a real chunk, for the readers that scan sections rather than ask for a block:
         * {@code containsAnyLiquid} goes through {@code BlockScanUtils}, which skips a section whose
         * palette cannot hold a match.
         */
        net.minecraft.world.level.chunk.ProtoChunk chunk(int chunkX, int chunkZ) {
            return chunks.computeIfAbsent(key(chunkX, chunkZ), k -> {
                net.minecraft.world.level.LevelHeightAccessor bounds = net.minecraft.world.level.LevelHeightAccessor.create(MIN_Y, HEIGHT);
                net.minecraft.world.level.chunk.ProtoChunk chunk = new net.minecraft.world.level.chunk.ProtoChunk(
                    new ChunkPos(chunkX, chunkZ), net.minecraft.world.level.chunk.UpgradeData.EMPTY, bounds,
                    net.minecraft.world.level.chunk.PalettedContainerFactory.create(registries), null);
                BlockState[] states = blocksOf(chunkX, chunkZ);
                BlockPos.MutableBlockPos pos = new BlockPos.MutableBlockPos();
                for (int y = MIN_Y; y < MIN_Y + HEIGHT; y++) {
                    for (int z = 0; z < 16; z++) {
                        for (int x = 0; x < 16; x++) {
                            BlockState state = states[index(x, y, z)];
                            if (!state.isAir()) {
                                chunk.setBlockState(pos.set((chunkX << 4) + x, y, (chunkZ << 4) + z), state, 0);
                            }
                        }
                    }
                }
                return chunk;
            });
        }

        BlockState getBlockState(BlockPos pos) {
            if (pos.getY() < MIN_Y || pos.getY() >= MIN_Y + HEIGHT) {
                return Blocks.AIR.defaultBlockState();
            }
            return blocksOf(pos.getX() >> 4, pos.getZ() >> 4)[index(pos.getX(), pos.getY(), pos.getZ())];
        }

        int light(LightLayer layer, BlockPos pos) {
            if (pos.getY() < MIN_Y) {
                return 0;
            }
            if (pos.getY() >= MIN_Y + HEIGHT) {
                return layer == LightLayer.SKY ? 15 : 0;
            }
            blocksOf(pos.getX() >> 4, pos.getZ() >> 4);
            byte[] values = (layer == LightLayer.SKY ? skyLight : blockLight).get(key(pos.getX() >> 4, pos.getZ() >> 4));
            return values[index(pos.getX(), pos.getY(), pos.getZ())];
        }

        /** One above the highest block the heightmap's predicate matches. */
        int height(Heightmap.Types type, int x, int z) {
            BlockState[] states = blocksOf(x >> 4, z >> 4);
            for (int y = MIN_Y + HEIGHT - 1; y >= MIN_Y; y--) {
                if (type.isOpaque().test(states[index(x, y, z)])) {
                    return y + 1;
                }
            }
            return MIN_Y;
        }

        /**
         * The chunk as the fixture holds it: the two heightmaps, the band of heights around them, and
         * the blocks, sky light and block light over that band.
         */
        int[][] band(int chunkX, int chunkZ) {
            int[] motionBlocking = new int[256];
            int[] noLeaves = new int[256];
            int lowest = Integer.MAX_VALUE;
            int highest = Integer.MIN_VALUE;
            for (int z = 0; z < 16; z++) {
                for (int x = 0; x < 16; x++) {
                    int blockX = (chunkX << 4) + x;
                    int blockZ = (chunkZ << 4) + z;
                    motionBlocking[z * 16 + x] = height(Heightmap.Types.MOTION_BLOCKING, blockX, blockZ);
                    noLeaves[z * 16 + x] = height(Heightmap.Types.MOTION_BLOCKING_NO_LEAVES, blockX, blockZ);
                    lowest = Math.min(lowest, Math.min(motionBlocking[z * 16 + x], noLeaves[z * 16 + x]));
                    highest = Math.max(highest, Math.max(motionBlocking[z * 16 + x], noLeaves[z * 16 + x]));
                }
            }

            int bandMin = Math.max(MIN_Y, lowest - BAND_MARGIN);
            int bandHeight = Math.min(MIN_Y + HEIGHT, highest + BAND_MARGIN) - bandMin;
            // A block's ring round the chunk as well: the collision walk visits a shell one block out
            // from the box it tests, and a fence or a wall in the neighbour reaches in from there.
            int side = 16 + 2 * RING;
            int[] blockCells = new int[bandHeight * side * side];
            int[] skyCells = new int[bandHeight * side * side];
            int[] blockLightCells = new int[bandHeight * side * side];
            BlockPos.MutableBlockPos at = new BlockPos.MutableBlockPos();
            for (int y = 0; y < bandHeight; y++) {
                for (int z = -RING; z < 16 + RING; z++) {
                    for (int x = -RING; x < 16 + RING; x++) {
                        at.set((chunkX << 4) + x, bandMin + y, (chunkZ << 4) + z);
                        int to = (y * side + z + RING) * side + x + RING;
                        blockCells[to] = blockIndex(getBlockState(at));
                        skyCells[to] = light(LightLayer.SKY, at);
                        blockLightCells[to] = light(LightLayer.BLOCK, at);
                    }
                }
            }
            return new int[][] { motionBlocking, noLeaves, { bandMin, bandHeight }, blockCells, skyCells, blockLightCells };
        }
    }

    /**
     * {@code WorldGenRegion} as the spawner reads it: blocks, heightmaps, light, biomes, the level
     * random and somewhere to put a mob. Everything else throws.
     */
    private static final class SpawnLevel implements WorldGenLevel {
        private final Scene scene;
        private final ServerLevel serverLevel;
        private final RandomSource random;
        private final long seed;
        private final BiomeManager biomeManager;
        private final WorldBorder border = new WorldBorder();
        private net.minecraft.world.attribute.EnvironmentAttributeSystem environment;
        final List<Entity> spawned = new ArrayList<>();
        boolean readTerrain;

        SpawnLevel(Scene scene, ServerLevel serverLevel, RandomSource random, long seed) {
            this.scene = scene;
            this.serverLevel = serverLevel;
            this.random = random;
            this.seed = seed;
            this.biomeManager = new BiomeManager(this, BiomeManager.obfuscateSeed(seed));
        }

        @Override public BlockState getBlockState(BlockPos pos) { readTerrain = true; return scene.getBlockState(pos); }
        @Override public FluidState getFluidState(BlockPos pos) { return getBlockState(pos).getFluidState(); }
        @Override public int getHeight(Heightmap.Types type, int x, int z) { readTerrain = true; return scene.height(type, x, z); }
        @Override public Holder<Biome> getNoiseBiome(int quartX, int quartY, int quartZ) { return scene.noiseBiome(quartX, quartY, quartZ); }
        @Override public Holder<Biome> getUncachedNoiseBiome(int quartX, int quartY, int quartZ) { return scene.noiseBiome(quartX, quartY, quartZ); }
        @Override public BiomeManager getBiomeManager() { return biomeManager; }
        @Override public RegistryAccess registryAccess() { return registries; }
        @Override public RandomSource getRandom() { return random; }
        @Override public int getMinY() { return MIN_Y; }
        @Override public int getHeight() { return HEIGHT; }
        @Override public long getSeed() { return seed; }
        @Override public int getSeaLevel() { return SEA_LEVEL; }
        @Override public int getSkyDarken() { return 0; }
        @Override public ServerLevel getLevel() { return serverLevel; }
        @Override public WorldBorder getWorldBorder() { return border; }
        @Override public boolean isClientSide() { return false; }
        @Override public net.minecraft.world.flag.FeatureFlagSet enabledFeatures() { return FeatureFlags.DEFAULT_FLAGS; }

        @Override
        public int getBrightness(LightLayer layer, BlockPos pos) {
            return scene.light(layer, pos);
        }

        @Override
        public int getRawBrightness(BlockPos pos, int skyDarken) {
            return Math.max(scene.light(LightLayer.SKY, pos) - skyDarken, scene.light(LightLayer.BLOCK, pos));
        }

        @Override
        public DimensionType dimensionType() {
            return registries.lookupOrThrow(Registries.DIMENSION_TYPE).getOrThrow(BuiltinDimensionTypes.OVERWORLD).value();
        }

        @Override
        public net.minecraft.world.attribute.EnvironmentAttributeReader environmentAttributes() {
            if (environment == null) {
                environment = net.minecraft.world.attribute.EnvironmentAttributeSystem.builder().addStaticLayers(this).build();
            }
            return environment;
        }

        @Override
        public DifficultyInstance getCurrentDifficultyAt(BlockPos pos) {
            return new DifficultyInstance(Difficulty.NORMAL, 0L, 0L, 0.0F);
        }

        @Override
        public boolean addFreshEntity(Entity entity) {
            spawned.add(entity);
            return true;
        }

        @Override
        public net.minecraft.world.level.BlockGetter getChunkForCollisions(int chunkX, int chunkZ) {
            return this;
        }

        @Override
        public List<net.minecraft.world.phys.shapes.VoxelShape> getEntityCollisions(Entity source, net.minecraft.world.phys.AABB area) {
            return List.of();
        }

        @Override
        public List<Entity> getEntities(Entity except, net.minecraft.world.phys.AABB area, Predicate<? super Entity> predicate) {
            return List.of();
        }

        @Override
        public <T extends Entity> List<T> getEntities(net.minecraft.world.level.entity.EntityTypeTest<Entity, T> type,
            net.minecraft.world.phys.AABB area, Predicate<? super T> predicate) {
            return List.of();
        }

        @Override public boolean isStateAtPosition(BlockPos pos, Predicate<BlockState> predicate) { return predicate.test(getBlockState(pos)); }
        @Override public boolean isFluidAtPosition(BlockPos pos, Predicate<FluidState> predicate) { return predicate.test(getFluidState(pos)); }
        @Override public ChunkAccess getChunk(int chunkX, int chunkZ, ChunkStatus status, boolean load) { return scene.chunk(chunkX, chunkZ); }
        @Override public boolean hasChunk(int chunkX, int chunkZ) { return true; }
        @Override public boolean setBlock(BlockPos pos, BlockState state, int flags, int recursionLeft) { throw new UnsupportedOperationException("setBlock"); }
        @Override public boolean removeBlock(BlockPos pos, boolean isMoving) { throw new UnsupportedOperationException("removeBlock"); }
        @Override public boolean destroyBlock(BlockPos pos, boolean dropBlock, Entity entity, int recursionLeft) { throw new UnsupportedOperationException("destroyBlock"); }
        @Override public void addParticle(net.minecraft.core.particles.ParticleOptions p0, double p1, double p2, double p3, double p4, double p5, double p6) { }
        @Override public <T> net.minecraft.world.ticks.ScheduledTick<T> createTick(BlockPos p0, T p1, int p2) { throw new UnsupportedOperationException("createTick"); }
        @Override public <T> net.minecraft.world.ticks.ScheduledTick<T> createTick(BlockPos p0, T p1, int p2, net.minecraft.world.ticks.TickPriority p3) { throw new UnsupportedOperationException("createTick"); }
        @Override public void gameEvent(Holder<net.minecraft.world.level.gameevent.GameEvent> p0, net.minecraft.world.phys.Vec3 p1, net.minecraft.world.level.gameevent.GameEvent.Context p2) { }
        @Override public net.minecraft.world.level.block.entity.BlockEntity getBlockEntity(BlockPos p0) { return null; }
        @Override public net.minecraft.world.ticks.LevelTickAccess<Block> getBlockTicks() { throw new UnsupportedOperationException("getBlockTicks"); }
        @Override public net.minecraft.world.ticks.LevelTickAccess<net.minecraft.world.level.material.Fluid> getFluidTicks() { throw new UnsupportedOperationException("getFluidTicks"); }
        @Override public net.minecraft.world.level.chunk.ChunkSource getChunkSource() { throw new UnsupportedOperationException("getChunkSource"); }
        @Override public net.minecraft.world.level.storage.LevelData getLevelData() { throw new UnsupportedOperationException("getLevelData"); }
        @Override public net.minecraft.world.level.lighting.LevelLightEngine getLightEngine() { throw new UnsupportedOperationException("getLightEngine"); }
        @Override public net.minecraft.server.MinecraftServer getServer() { throw new UnsupportedOperationException("getServer"); }
        @Override public void levelEvent(Entity p0, int p1, BlockPos p2, int p3) { }
        @Override public long nextSubTickCount() { throw new UnsupportedOperationException("nextSubTickCount"); }
        @Override public void playSound(Entity p0, BlockPos p1, net.minecraft.sounds.SoundEvent p2, net.minecraft.sounds.SoundSource p3, float p4, float p5) { }
        @Override public List<? extends net.minecraft.world.entity.player.Player> players() { return List.of(); }
    }
}
