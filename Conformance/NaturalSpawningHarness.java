import java.io.BufferedOutputStream;
import java.io.ByteArrayOutputStream;
import java.io.DataOutputStream;
import java.io.FileOutputStream;
import java.lang.reflect.Field;
import java.nio.file.Files;
import java.nio.file.Path;
import java.util.ArrayList;
import java.util.HashMap;
import java.util.IdentityHashMap;
import java.util.List;
import java.util.Map;
import java.util.Random;
import java.util.function.Consumer;
import java.util.function.Predicate;
import java.util.zip.GZIPOutputStream;
import net.minecraft.SharedConstants;
import net.minecraft.commands.arguments.blocks.BlockStateParser;
import net.minecraft.core.BlockPos;
import net.minecraft.core.Holder;
import net.minecraft.core.QuartPos;
import net.minecraft.core.RegistryAccess;
import net.minecraft.core.registries.BuiltInRegistries;
import net.minecraft.core.registries.Registries;
import net.minecraft.nbt.CompoundTag;
import net.minecraft.nbt.NbtIo;
import net.minecraft.resources.Identifier;
import net.minecraft.resources.ResourceKey;
import net.minecraft.server.Bootstrap;
import net.minecraft.server.level.ChunkMap;
import net.minecraft.server.level.ServerChunkCache;
import net.minecraft.server.level.ServerLevel;
import net.minecraft.server.level.ServerPlayer;
import net.minecraft.server.level.ServerPlayerGameMode;
import net.minecraft.util.ProblemReporter;
import net.minecraft.util.RandomSource;
import net.minecraft.world.Difficulty;
import net.minecraft.world.DifficultyInstance;
import net.minecraft.world.attribute.EnvironmentAttributeSystem;
import net.minecraft.world.attribute.EnvironmentAttributes;
import net.minecraft.world.entity.Entity;
import net.minecraft.world.entity.EntitySpawnReason;
import net.minecraft.world.entity.EntityType;
import net.minecraft.world.entity.EntityTypes;
import net.minecraft.world.entity.Mob;
import net.minecraft.world.entity.MobCategory;
import net.minecraft.world.entity.SpawnPlacementType;
import net.minecraft.world.entity.SpawnPlacementTypes;
import net.minecraft.world.entity.SpawnPlacements;
import net.minecraft.world.entity.player.Player;
import net.minecraft.world.flag.FeatureFlags;
import net.minecraft.world.level.ChunkPos;
import net.minecraft.world.level.GameType;
import net.minecraft.world.level.LevelHeightAccessor;
import net.minecraft.world.level.LightLayer;
import net.minecraft.world.level.LocalMobCapCalculator;
import net.minecraft.world.level.NaturalSpawner;
import net.minecraft.world.level.StructureManager;
import net.minecraft.world.level.biome.Biome;
import net.minecraft.world.level.biome.BiomeManager;
import net.minecraft.world.level.biome.Biomes;
import net.minecraft.world.level.block.Blocks;
import net.minecraft.world.level.block.state.BlockState;
import net.minecraft.world.level.chunk.ChunkAccess;
import net.minecraft.world.level.chunk.LevelChunk;
import net.minecraft.world.level.chunk.ProtoChunk;
import net.minecraft.world.level.chunk.status.ChunkStatus;
import net.minecraft.world.level.dimension.BuiltinDimensionTypes;
import net.minecraft.world.level.dimension.DimensionType;
import net.minecraft.world.level.entity.EntityTypeTest;
import net.minecraft.world.level.gamerules.GameRules;
import net.minecraft.world.level.levelgen.Heightmap;
import net.minecraft.world.level.levelgen.LegacyRandomSource;
import net.minecraft.world.level.levelgen.structure.BoundingBox;
import net.minecraft.world.level.levelgen.structure.Structure;
import net.minecraft.world.level.levelgen.structure.StructurePiece;
import net.minecraft.world.level.levelgen.structure.StructureStart;
import net.minecraft.world.level.levelgen.structure.pieces.PiecesContainer;
import net.minecraft.world.level.levelgen.structure.pieces.StructurePieceType;
import net.minecraft.world.level.material.FluidState;
import net.minecraft.world.level.storage.LevelData;
import net.minecraft.world.level.storage.TagValueOutput;
import net.minecraft.world.phys.AABB;
import net.minecraft.world.phys.Vec3;

/**
 * Runs the real {@code NaturalSpawner} the way {@code ServerChunkCache.tickChunks} drives it, over built
 * scenes in all three dimensions, and the real {@code Mob.checkDespawn} over a grid of cases, for
 * NaturalSpawningConformanceTest.
 *
 * <p>Usage: {@code java NaturalSpawningHarness <fixture> <seed>}. See Conformance/naturalspawning.sh.
 *
 * <p>A trial is one tick's spawning: {@code createState} over the trial's entities, the filtered
 * categories, and {@code spawnForChunk} for a few chunks in a fixed order, with the level random seeded.
 * The level is a {@code ServerLevel} subclass allocated without its constructor, answering blocks, light,
 * heightmaps, biomes, players, entities and structures from the scene; everything else it reaches is the
 * jar's own code. Mobs are made by {@code EntityType.create}, so every spawn rule, obstruction test and
 * {@code finalizeSpawn} that runs is vanilla's.
 *
 * <p>A mob's own random is seeded the moment it passes {@code isUnobstructed}, which every mob that
 * reaches {@code finalizeSpawn} does last, and the seed is written down beside it. A mob built inside
 * another's {@code finalizeSpawn} (a jockey, a rider) keeps the unseeded random its constructor gave it,
 * so what it draws from its own random is not comparable.
 */
public class NaturalSpawningHarness {
    static RegistryAccess.Frozen registries;
    static sun.misc.Unsafe unsafe;

    /** Bootstraps, binds tags (every spawn rule is a chain of tag tests, all false unbound) and item components. */
    static void setup() throws Exception {
        SharedConstants.tryDetectVersion();
        Bootstrap.bootStrap();
        Field theUnsafe = sun.misc.Unsafe.class.getDeclaredField("theUnsafe");
        theUnsafe.setAccessible(true);
        unsafe = (sun.misc.Unsafe) theUnsafe.get(null);
        var resources = new net.minecraft.server.packs.resources.MultiPackResourceManager(net.minecraft.server.packs.PackType.SERVER_DATA,
            List.of(net.minecraft.server.packs.repository.ServerPacksSource.createVanillaPackSource().fullResources()));
        net.minecraft.tags.TagLoader.loadTagsForExistingRegistries(resources, RegistryAccess.fromRegistryOfRegistries(BuiltInRegistries.REGISTRY))
            .forEach(net.minecraft.core.Registry.PendingTags::apply);
        registries = Harness.buildRegistryAccess();
        BuiltInRegistries.DATA_COMPONENT_INITIALIZERS.build(registries)
            .forEach(net.minecraft.core.component.DataComponentInitializers.PendingComponents::apply);
    }

    public static void main(String[] args) throws Exception {
        setup();

        Path fixture = Path.of(args[0]);
        long seed = Long.parseLong(args[1]);
        ByteArrayOutputStream body = new ByteArrayOutputStream();
        DataOutputStream out = new DataOutputStream(body);

        writeFacts(out);

        List<SceneSpec> specs = specs(seed);
        out.writeInt(specs.size());
        Map<String, Integer> byType = new java.util.TreeMap<>();
        int trials = 0, spawned = 0;
        for (SceneSpec spec : specs) {
            Scene scene = new Scene(spec);
            scene.write(out);
            out.writeInt(spec.trials);
            for (int t = 0; t < spec.trials; t++) {
                Trial trial = new Trial(scene, new Random(spec.seed * 31 + t));
                List<Spawned> result = trial.run();
                trial.write(out, result);
                trials++;
                spawned += result.size();
                for (Spawned s : result) {
                    byType.merge(EntityType.getKey(s.entity.getType()).getPath(), 1, Integer::sum);
                }
            }
        }

        int despawns = writeDespawnCases(out, seed);

        Files.createDirectories(fixture.getParent());
        try (DataOutputStream file = new DataOutputStream(new GZIPOutputStream(new BufferedOutputStream(new FileOutputStream(fixture.toFile()))))) {
            file.write(body.toByteArray());
        }

        System.out.println("=== natural spawning fixture vs " + SharedConstants.getCurrentVersion().name() + " ===");
        System.out.println(specs.size() + " scenes, " + trials + " trials, " + spawned + " entities spawned, " + despawns
            + " despawn cases, " + Files.size(fixture) / 1024 + "KB written to " + fixture);
        System.out.println("By type: " + byType);
    }

    private static List<SceneSpec> specs(long seed) {
        return List.of(
            new SceneSpec("overworld", BuiltinDimensionTypes.OVERWORLD, -64, 384, 63, 9, seed, 400, false),
            new SceneSpec("overworld-shallow", BuiltinDimensionTypes.OVERWORLD, 56, 48, 63, 9, seed + 4, 600, true),
            new SceneSpec("overworld-ocean", BuiltinDimensionTypes.OVERWORLD, -64, 384, 63, 9, seed + 1, 250, true),
            new SceneSpec("overworld-ocean-shallow", BuiltinDimensionTypes.OVERWORLD, 28, 40, 63, 9, seed + 6, 400, true),
            new SceneSpec("nether", BuiltinDimensionTypes.NETHER, 0, 256, 32, 9, seed + 2, 250, false),
            new SceneSpec("nether-shallow", BuiltinDimensionTypes.NETHER, 30, 40, 32, 9, seed + 5, 300, false),
            new SceneSpec("end", BuiltinDimensionTypes.END, 0, 256, 64, 7, seed + 3, 100, false)
        );
    }

    // ------------------------------------------------------------------------------------------ facts

    /** Every entity type's category, builder flags and spawn placement, which the port keeps as tables. */
    private static void writeFacts(DataOutputStream out) throws Exception {
        List<EntityType<?>> types = new ArrayList<>();
        BuiltInRegistries.ENTITY_TYPE.forEach(types::add);
        out.writeInt(types.size());
        for (EntityType<?> type : types) {
            out.writeUTF(EntityType.getKey(type).toString());
            out.writeUTF(type.getCategory().getSerializedName());
            out.writeBoolean(type.isAllowedInPeaceful());
            out.writeBoolean(type.canSpawnFarFromPlayer());
            out.writeBoolean(type.canSummon());
            Field scale = EntityType.class.getDeclaredField("spawnDimensionsScale");
            scale.setAccessible(true);
            out.writeFloat(scale.getFloat(type));
            SpawnPlacementType placement = SpawnPlacements.getPlacementType(type);
            Field data = SpawnPlacements.class.getDeclaredField("DATA_BY_TYPE");
            data.setAccessible(true);
            boolean registered = ((Map<?, ?>) data.get(null)).containsKey(type);
            out.writeUTF(!registered ? "none"
                : placement == SpawnPlacementTypes.IN_WATER ? "in_water"
                : placement == SpawnPlacementTypes.IN_LAVA ? "in_lava"
                : placement == SpawnPlacementTypes.ON_GROUND ? "on_ground" : "no_restrictions");
            out.writeUTF(SpawnPlacements.getHeightmapType(type).getSerializationKey());
        }
    }

    // ------------------------------------------------------------------------------------------ scenes

    /**
     * One scene. A shallow scene's level reports a narrow height range, which is what
     * {@code getRandomPosWithin} draws the start's height from, so its starts land near the surface or a
     * fortress floor instead of a hundred blocks of stone; {@code night} makes most of its trials dark.
     */
    private record SceneSpec(String name, ResourceKey<DimensionType> dimension, int minY, int height, int seaLevel, int size,
        long seed, int trials, boolean night) {
        boolean nether() { return name.startsWith("nether"); }
        boolean shallow() { return name.endsWith("shallow"); }
    }

    private record Start(Structure structure, Identifier id, int chunkX, int chunkZ, List<BoundingBox> pieces) { }

    /**
     * A square of chunks with a surface, caves, water and lava, light, biomes per chunk and a few
     * structure starts. The outer ring of chunks is never spawned in and holds what a test near the
     * edge reads.
     */
    static final class Scene {
        final SceneSpec spec;
        final int size;
        final BlockState[][] blocks;
        final byte[][] sky;
        final byte[][] blockLight;
        final int[][] surface;
        final Holder<Biome>[][] biomes;
        final List<Start> starts = new ArrayList<>();
        final ProtoChunk[] chunks;
        final List<String> blockPalette = new ArrayList<>();
        final Map<BlockState, Integer> blockIndex = new HashMap<>();
        final List<String> biomePalette = new ArrayList<>();
        final Map<String, Integer> biomeIndex = new HashMap<>();
        final Random random;

        @SuppressWarnings("unchecked")
        Scene(SceneSpec spec) {
            this.spec = spec;
            this.size = spec.size;
            int n = size * size;
            blocks = new BlockState[n][];
            sky = new byte[n][];
            blockLight = new byte[n][];
            surface = new int[n][];
            biomes = new Holder[n][];
            chunks = new ProtoChunk[n];
            random = new Random(spec.seed);
            for (int cz = 0; cz < size; cz++) {
                for (int cx = 0; cx < size; cx++) {
                    build(cx, cz);
                }
            }
            placeStructures();
            for (int i = 0; i < n; i++) {
                light(i);
            }
            buildChunks();
        }

        int index(int x, int y, int z) {
            return ((y - spec.minY) * 16 + (z & 15)) * 16 + (x & 15);
        }

        int chunkIndex(int cx, int cz) {
            return cz * size + cx;
        }

        boolean inScene(int x, int z) {
            return x >= 0 && z >= 0 && x < size * 16 && z < size * 16;
        }

        boolean spawnable(int cx, int cz) {
            return cx >= 1 && cz >= 1 && cx < size - 1 && cz < size - 1;
        }

        BlockState get(int x, int y, int z) {
            if (!inScene(x, z) || y < spec.minY || y >= spec.minY + spec.height) {
                return Blocks.AIR.defaultBlockState();
            }
            return blocks[chunkIndex(x >> 4, z >> 4)][index(x, y, z)];
        }

        void set(int x, int y, int z, BlockState state) {
            if (inScene(x, z) && y >= spec.minY && y < spec.minY + spec.height) {
                blocks[chunkIndex(x >> 4, z >> 4)][index(x, y, z)] = state;
            }
        }

        private Holder<Biome> biome(ResourceKey<Biome> key) {
            return registries.lookupOrThrow(Registries.BIOME).getOrThrow(key);
        }

        private static final List<ResourceKey<Biome>> OVERWORLD_LAND = List.of(Biomes.PLAINS, Biomes.FOREST, Biomes.DESERT, Biomes.SWAMP,
            Biomes.SNOWY_PLAINS, Biomes.BADLANDS, Biomes.JUNGLE, Biomes.DARK_FOREST, Biomes.MUSHROOM_FIELDS, Biomes.TAIGA,
            Biomes.SAVANNA, Biomes.MANGROVE_SWAMP, Biomes.DRIPSTONE_CAVES, Biomes.LUSH_CAVES, Biomes.ICE_SPIKES, Biomes.MEADOW,
            Biomes.DEEP_DARK, Biomes.BIRCH_FOREST, Biomes.FROZEN_PEAKS, Biomes.CHERRY_GROVE);
        private static final List<ResourceKey<Biome>> OVERWORLD_WATER = List.of(Biomes.OCEAN, Biomes.DEEP_OCEAN, Biomes.WARM_OCEAN,
            Biomes.LUKEWARM_OCEAN, Biomes.COLD_OCEAN, Biomes.FROZEN_OCEAN, Biomes.RIVER, Biomes.DEEP_LUKEWARM_OCEAN, Biomes.FROZEN_RIVER,
            Biomes.DEEP_COLD_OCEAN, Biomes.BEACH, Biomes.SWAMP);
        private static final List<ResourceKey<Biome>> NETHER = List.of(Biomes.NETHER_WASTES, Biomes.SOUL_SAND_VALLEY, Biomes.CRIMSON_FOREST,
            Biomes.WARPED_FOREST, Biomes.BASALT_DELTAS);
        private static final List<ResourceKey<Biome>> END = List.of(Biomes.THE_END, Biomes.END_HIGHLANDS, Biomes.END_MIDLANDS,
            Biomes.SMALL_END_ISLANDS, Biomes.END_BARRENS);

        @SuppressWarnings("unchecked")
        private void build(int cx, int cz) {
            int ci = chunkIndex(cx, cz);
            BlockState[] states = new BlockState[spec.height * 256];
            java.util.Arrays.fill(states, Blocks.AIR.defaultBlockState());
            blocks[ci] = states;
            surface[ci] = new int[256];

            List<ResourceKey<Biome>> choices = spec.nether() ? NETHER : spec.name.equals("end") ? END
                : spec.name.startsWith("overworld-ocean") ? OVERWORLD_WATER : OVERWORLD_LAND;
            Holder<Biome> primary = biome(choices.get(Math.floorMod(cx * 7 + cz * 3 + random.nextInt(3), choices.size())));
            Holder<Biome> secondary = biome(choices.get(random.nextInt(choices.size())));
            int split = random.nextInt(3);
            Holder<Biome>[] cells = new Holder[16];
            for (int i = 0; i < 16; i++) {
                int cellX = i & 3, cellZ = i >> 2;
                boolean second = split == 1 ? cellX >= 2 : split == 2 && cellX + cellZ >= 4;
                cells[i] = second ? secondary : primary;
            }
            biomes[ci] = cells;

            if (spec.nether()) {
                buildNether(cx, cz, states);
            } else if (spec.name.equals("end")) {
                buildEnd(cx, cz, states);
            } else {
                buildOverworld(cx, cz, states, spec.name.startsWith("overworld-ocean"));
            }
        }

        private void put(BlockState[] states, int x, int y, int z, BlockState state) {
            if (y >= spec.minY && y < spec.minY + spec.height) {
                states[index(x, y, z)] = state;
            }
        }

        private void column(BlockState[] states, int x, int z, int fromY, int toY, BlockState state) {
            for (int y = Math.max(fromY, spec.minY); y < Math.min(toY, spec.minY + spec.height); y++) {
                states[index(x, y, z)] = state;
            }
        }

        private static final BlockState[] GROUND = {
            Blocks.GRASS_BLOCK.defaultBlockState(), Blocks.DIRT.defaultBlockState(), Blocks.SAND.defaultBlockState(),
            Blocks.STONE.defaultBlockState(), Blocks.SNOW_BLOCK.defaultBlockState(), Blocks.PODZOL.defaultBlockState(),
            Blocks.MYCELIUM.defaultBlockState(), Blocks.MUD.defaultBlockState(), Blocks.GLASS.defaultBlockState(),
            Blocks.OAK_LEAVES.defaultBlockState().setValue(net.minecraft.world.level.block.LeavesBlock.PERSISTENT, true),
            Blocks.MAGMA_BLOCK.defaultBlockState(), Blocks.MOSS_BLOCK.defaultBlockState(), Blocks.CLAY.defaultBlockState(),
            Blocks.OAK_SLAB.defaultBlockState(), Blocks.BEDROCK.defaultBlockState(), Blocks.ICE.defaultBlockState(),
            Blocks.GRAVEL.defaultBlockState(), Blocks.RED_SAND.defaultBlockState(), Blocks.TERRACOTTA.defaultBlockState()
        };

        private void buildOverworld(int cx, int cz, BlockState[] states, boolean ocean) {
            Random r = new Random(spec.seed ^ (cx * 341873128712L + cz * 132897987541L));
            boolean water = ocean ? r.nextInt(5) != 0 : r.nextInt(6) == 0;
            int floor = water ? 30 + r.nextInt(28) : 0;
            int base = water ? floor : 62 + r.nextInt(8);
            for (int z = 0; z < 16; z++) {
                for (int x = 0; x < 16; x++) {
                    int top = base + (water ? r.nextInt(3) : (int) ((x + z) * 0.15) + (r.nextInt(10) == 0 ? 1 : 0));
                    surface[chunkIndex(cx, cz)][z * 16 + x] = top;
                    column(states, x, z, spec.minY, spec.minY + 1, Blocks.BEDROCK.defaultBlockState());
                    column(states, x, z, spec.minY + 1, 0, Blocks.DEEPSLATE.defaultBlockState());
                    column(states, x, z, 0, top - 3, Blocks.STONE.defaultBlockState());
                    column(states, x, z, top - 3, top, Blocks.DIRT.defaultBlockState());
                    BlockState ground;
                    if (water) {
                        int roll = r.nextInt(10);
                        ground = roll < 5 ? Blocks.SAND.defaultBlockState() : roll < 8 ? Blocks.GRAVEL.defaultBlockState() : Blocks.CLAY.defaultBlockState();
                    } else {
                        int roll = r.nextInt(100);
                        ground = roll < 55 ? Blocks.GRASS_BLOCK.defaultBlockState() : GROUND[r.nextInt(GROUND.length)];
                    }
                    put(states, x, top, z, ground);
                    if (water) {
                        column(states, x, z, top + 1, spec.seaLevel, Blocks.WATER.defaultBlockState());
                        if (r.nextInt(30) == 0) {
                            put(states, x, top + 1, z, Blocks.SEAGRASS.defaultBlockState());
                        }
                    } else {
                        int roll = r.nextInt(100);
                        BlockState on = roll < 10 ? Blocks.SHORT_GRASS.defaultBlockState()
                            : roll < 12 ? Blocks.POWDER_SNOW.defaultBlockState()
                            : roll < 13 ? Blocks.OAK_FENCE.defaultBlockState()
                            : roll < 14 ? Blocks.SNOW.defaultBlockState()
                            : roll < 15 ? Blocks.STONE_PRESSURE_PLATE.defaultBlockState()
                            : roll < 16 ? Blocks.RAIL.defaultBlockState()
                            : roll < 17 ? Blocks.REDSTONE_BLOCK.defaultBlockState()
                            : roll < 18 ? Blocks.COBWEB.defaultBlockState() : null;
                        if (on != null) {
                            put(states, x, top + 1, z, on);
                        }
                    }
                }
            }

            // Roofs over parts of the surface, so it is dark at noon somewhere and the sky is not everywhere.
            if (!water && r.nextInt(3) == 0) {
                int roofY = base + 4 + r.nextInt(3);
                int x0 = r.nextInt(8), z0 = r.nextInt(8);
                for (int z = z0; z < z0 + 8; z++) {
                    for (int x = x0; x < x0 + 8; x++) {
                        put(states, x, roofY, z, r.nextInt(4) == 0 ? Blocks.GLASS.defaultBlockState() : Blocks.OAK_PLANKS.defaultBlockState());
                    }
                }
            }

            if (spec.shallow()) {
                return;
            }

            // Caves: stacked galleries a few blocks tall with floors between them, over most of the chunk,
            // some flooded and some over lava, so a random height lands on a floor often.
            int phase = r.nextInt(5);
            boolean[] cells = new boolean[16];
            for (int i = 0; i < 16; i++) {
                cells[i] = r.nextInt(10) < 7;
            }
            boolean[] open = new boolean[256];
            for (int i = 0; i < 256; i++) {
                open[i] = cells[((i >> 6) << 2) | ((i & 15) >> 2)];
            }
            int floodedLayer = r.nextInt(4) == 0 ? r.nextInt(20) : -1;
            BlockState floorBlock = r.nextInt(4) == 0 ? Blocks.CLAY.defaultBlockState()
                : r.nextInt(3) == 0 ? Blocks.DEEPSLATE.defaultBlockState() : Blocks.STONE.defaultBlockState();
            for (int z = 0; z < 16; z++) {
                for (int x = 0; x < 16; x++) {
                    if (!open[z * 16 + x]) {
                        continue;
                    }
                    int roof = surface[chunkIndex(cx, cz)][z * 16 + x] - 6;
                    for (int y = spec.minY + 2; y < roof; y++) {
                        int layer = Math.floorDiv(y - phase, 5);
                        if (Math.floorMod(y - phase, 5) == 0) {
                            put(states, x, y, z, r.nextInt(12) == 0 ? Blocks.MOSS_BLOCK.defaultBlockState() : floorBlock);
                        } else if (layer == floodedLayer || layer == floodedLayer + 1) {
                            put(states, x, y, z, Blocks.WATER.defaultBlockState());
                        } else if (y < -54 && Math.floorMod(y - phase, 5) == 1) {
                            put(states, x, y, z, Blocks.LAVA.defaultBlockState());
                        } else {
                            put(states, x, y, z, Blocks.AIR.defaultBlockState());
                        }
                    }
                }
            }
        }

        private void buildNether(int cx, int cz, BlockState[] states) {
            Random r = new Random(spec.seed ^ (cx * 341873128712L + cz * 132897987541L));
            String biome = biomes[chunkIndex(cx, cz)][0].unwrapKey().orElseThrow().identifier().getPath();
            BlockState ground = switch (biome) {
                case "soul_sand_valley" -> r.nextBoolean() ? Blocks.SOUL_SAND.defaultBlockState() : Blocks.SOUL_SOIL.defaultBlockState();
                case "crimson_forest" -> Blocks.CRIMSON_NYLIUM.defaultBlockState();
                case "warped_forest" -> Blocks.WARPED_NYLIUM.defaultBlockState();
                case "basalt_deltas" -> r.nextBoolean() ? Blocks.BASALT.defaultBlockState() : Blocks.BLACKSTONE.defaultBlockState();
                default -> Blocks.NETHERRACK.defaultBlockState();
            };
            for (int z = 0; z < 16; z++) {
                for (int x = 0; x < 16; x++) {
                    int floor = 31 + r.nextInt(3) + (r.nextInt(3) == 0 ? 8 : 0);
                    int ceiling = 90 + r.nextInt(20);
                    surface[chunkIndex(cx, cz)][z * 16 + x] = floor;
                    column(states, x, z, 0, 1, Blocks.BEDROCK.defaultBlockState());
                    column(states, x, z, 1, floor, Blocks.NETHERRACK.defaultBlockState());
                    put(states, x, floor, z, r.nextInt(8) == 0 ? Blocks.NETHER_WART_BLOCK.defaultBlockState()
                        : r.nextInt(10) == 0 ? Blocks.MAGMA_BLOCK.defaultBlockState() : ground);
                    if (floor <= 32 && r.nextInt(3) == 0) {
                        put(states, x, floor, z, Blocks.LAVA.defaultBlockState());
                        put(states, x, floor - 1, z, Blocks.LAVA.defaultBlockState());
                    }
                    boolean openCavern = (cx + cz) % 3 == 0;
                    for (int shelf = floor + 6 + r.nextInt(3); !openCavern && shelf < ceiling - 3; shelf += 5 + r.nextInt(3)) {
                        if (r.nextInt(3) != 0) {
                            put(states, x, shelf, z, r.nextInt(6) == 0 ? Blocks.SOUL_SAND.defaultBlockState() : ground);
                        }
                    }
                    column(states, x, z, ceiling, 127, Blocks.NETHERRACK.defaultBlockState());
                    column(states, x, z, 127, 128, Blocks.BEDROCK.defaultBlockState());
                    if (r.nextInt(25) == 0) {
                        put(states, x, floor + 1, z, Blocks.CRIMSON_FUNGUS.defaultBlockState());
                    }
                }
            }
        }

        private void buildEnd(int cx, int cz, BlockState[] states) {
            Random r = new Random(spec.seed ^ (cx * 341873128712L + cz * 132897987541L));
            boolean island = r.nextInt(5) != 0;
            for (int z = 0; z < 16; z++) {
                for (int x = 0; x < 16; x++) {
                    int top = 55 + r.nextInt(4);
                    surface[chunkIndex(cx, cz)][z * 16 + x] = island ? top : 0;
                    if (island) {
                        column(states, x, z, 40, top + 1, Blocks.END_STONE.defaultBlockState());
                    }
                }
            }
        }

        /** A fortress over nether bricks, a monument, a swamp hut and an outpost, each a start with pieces. */
        private void placeStructures() {
            if (spec.nether()) {
                int base = 3 * 16, y = 40;
                for (int x = base; x < base + 40; x++) {
                    for (int z = base; z < base + 12; z++) {
                        set(x, y, z, Blocks.NETHER_BRICKS.defaultBlockState());
                        for (int dy = 1; dy <= 4; dy++) {
                            set(x, y + dy, z, Blocks.AIR.defaultBlockState());
                        }
                    }
                }
                addStart("fortress", 3, 3, List.of(new BoundingBox(base, y - 2, base, base + 19, y + 6, base + 11),
                    new BoundingBox(base + 22, y - 2, base, base + 39, y + 6, base + 11)));
            } else if (spec.name.startsWith("overworld-ocean")) {
                addStart("monument", 4, 4, List.of(new BoundingBox(4 * 16 - 12, 39, 4 * 16 - 12, 4 * 16 + 28, 62, 4 * 16 + 28)));
            } else if (spec.name.equals("overworld")) {
                addStart("swamp_hut", 2, 5, List.of(new BoundingBox(2 * 16 + 2, 60, 5 * 16 + 2, 2 * 16 + 9, 80, 5 * 16 + 10)));
                addStart("pillager_outpost", 6, 2, List.of(new BoundingBox(6 * 16, 60, 2 * 16, 6 * 16 + 8, 90, 2 * 16 + 8),
                    new BoundingBox(6 * 16 + 10, 60, 2 * 16 + 4, 6 * 16 + 16, 70, 2 * 16 + 10)));
            }
        }

        private void addStart(String name, int chunkX, int chunkZ, List<BoundingBox> pieces) {
            Identifier id = Identifier.withDefaultNamespace(name);
            Structure structure = registries.lookupOrThrow(Registries.STRUCTURE).getValue(id);
            starts.add(new Start(structure, id, chunkX, chunkZ, pieces));
        }

        /** Sky light down each column, block light from a few sources, a lava glow. Plausible, and the same on both sides. */
        private void light(int ci) {
            BlockState[] states = blocks[ci];
            byte[] skyLevels = new byte[states.length];
            byte[] blockLevels = new byte[states.length];
            boolean hasSky = !spec.nether();
            for (int z = 0; z < 16; z++) {
                for (int x = 0; x < 16; x++) {
                    int level = hasSky ? 15 : 0;
                    for (int y = spec.minY + spec.height - 1; y >= spec.minY; y--) {
                        BlockState state = states[index(x, y, z)];
                        int dampening = state.getLightDampening();
                        if (dampening > 0 || !state.getFluidState().isEmpty()) {
                            level = Math.max(0, level - Math.max(1, dampening));
                        }
                        skyLevels[index(x, y, z)] = (byte) level;
                    }
                }
            }
            for (int i = 0; i < states.length; i++) {
                if (states[i].getLightEmission() > 0) {
                    blockLevels[i] = (byte) states[i].getLightEmission();
                }
            }
            int sources = random.nextInt(5);
            for (int s = 0; s < sources; s++) {
                int sx = random.nextInt(16), sz = random.nextInt(16);
                int sy = spec.minY + random.nextInt(spec.height);
                int strength = 4 + random.nextInt(12);
                for (int y = Math.max(spec.minY, sy - 6); y < Math.min(spec.minY + spec.height, sy + 6); y++) {
                    for (int z = 0; z < 16; z++) {
                        for (int x = 0; x < 16; x++) {
                            int dist = Math.abs(x - sx) + Math.abs(y - sy) + Math.abs(z - sz);
                            int value = strength - dist;
                            if (value > blockLevels[index(x, y, z)] && states[index(x, y, z)].getLightDampening() < 15) {
                                blockLevels[index(x, y, z)] = (byte) value;
                            }
                        }
                    }
                }
            }
            sky[ci] = skyLevels;
            blockLight[ci] = blockLevels;
        }

        int light(LightLayer layer, BlockPos pos) {
            if (!inScene(pos.getX(), pos.getZ())) {
                return layer == LightLayer.SKY && !spec.nether() ? 15 : 0;
            }
            if (pos.getY() < spec.minY) {
                return 0;
            }
            if (pos.getY() >= spec.minY + spec.height) {
                return layer == LightLayer.SKY && !spec.nether() ? 15 : 0;
            }
            byte[] values = (layer == LightLayer.SKY ? sky : blockLight)[chunkIndex(pos.getX() >> 4, pos.getZ() >> 4)];
            return values[index(pos.getX(), pos.getY(), pos.getZ())];
        }

        int height(Heightmap.Types type, int x, int z) {
            for (int y = spec.minY + spec.height - 1; y >= spec.minY; y--) {
                if (type.isOpaque().test(get(x, y, z))) {
                    return y + 1;
                }
            }
            return spec.minY;
        }

        Holder<Biome> noiseBiome(int quartX, int quartY, int quartZ) {
            int cx = Math.floorDiv(quartX, 4), cz = Math.floorDiv(quartZ, 4);
            if (cx < 0 || cz < 0 || cx >= size || cz >= size) {
                return biomes[chunkIndex(Math.clamp(cx, 0, size - 1), Math.clamp(cz, 0, size - 1))][0];
            }
            return biomes[chunkIndex(cx, cz)][(quartZ & 3) * 4 + (quartX & 3)];
        }

        /** The chunks as real ones, for the readers that scan sections, and for the structure references. */
        void buildChunks() {
            LevelHeightAccessor bounds = LevelHeightAccessor.create(spec.minY, spec.height);
            for (int cz = 0; cz < size; cz++) {
                for (int cx = 0; cx < size; cx++) {
                    ProtoChunk chunk = new ProtoChunk(new ChunkPos(cx, cz), net.minecraft.world.level.chunk.UpgradeData.EMPTY, bounds,
                        net.minecraft.world.level.chunk.PalettedContainerFactory.create(registries), null);
                    BlockPos.MutableBlockPos pos = new BlockPos.MutableBlockPos();
                    BlockState[] states = blocks[chunkIndex(cx, cz)];
                    for (int y = spec.minY; y < spec.minY + spec.height; y++) {
                        for (int z = 0; z < 16; z++) {
                            for (int x = 0; x < 16; x++) {
                                BlockState state = states[index(x, y, z)];
                                if (!state.isAir()) {
                                    chunk.setBlockState(pos.set((cx << 4) + x, y, (cz << 4) + z), state, 0);
                                }
                            }
                        }
                    }
                    chunks[chunkIndex(cx, cz)] = chunk;
                }
            }
            for (Start start : starts) {
                List<StructurePiece> pieces = new ArrayList<>();
                for (BoundingBox box : start.pieces) {
                    pieces.add(new BoxPiece(box));
                }
                StructureStart structureStart = new StructureStart(start.structure, new ChunkPos(start.chunkX, start.chunkZ), 0,
                    new PiecesContainer(pieces));
                chunks[chunkIndex(start.chunkX, start.chunkZ)].setStartForStructure(start.structure, structureStart);
                BoundingBox box = structureStart.getBoundingBox();
                for (int cz = 0; cz < size; cz++) {
                    for (int cx = 0; cx < size; cx++) {
                        if (box.intersects(cx << 4, cz << 4, (cx << 4) + 15, (cz << 4) + 15)) {
                            chunks[chunkIndex(cx, cz)].addReferenceForStructure(start.structure, ChunkPos.pack(start.chunkX, start.chunkZ));
                        }
                    }
                }
            }
        }

        int blockId(BlockState state) {
            return blockIndex.computeIfAbsent(state, s -> {
                blockPalette.add(BlockStateParser.serialize(s));
                return blockPalette.size() - 1;
            });
        }

        int biomeId(Holder<Biome> biome) {
            return biomeIndex.computeIfAbsent(biome.getRegisteredName(), name -> {
                biomePalette.add(name);
                return biomePalette.size() - 1;
            });
        }

        void write(DataOutputStream out) throws Exception {
            out.writeUTF(spec.name);
            out.writeUTF(spec.dimension.identifier().toString());
            out.writeInt(spec.minY);
            out.writeInt(spec.height);
            out.writeInt(spec.seaLevel);
            out.writeInt(size);
            out.writeLong(spec.seed);

            List<int[]> chunkBlocks = new ArrayList<>();
            for (BlockState[] states : blocks) {
                int[] ids = new int[states.length];
                for (int i = 0; i < states.length; i++) {
                    ids[i] = blockId(states[i]);
                }
                chunkBlocks.add(ids);
            }
            for (Holder<Biome>[] cells : biomes) {
                for (Holder<Biome> cell : cells) {
                    biomeId(cell);
                }
            }
            out.writeInt(blockPalette.size());
            for (String s : blockPalette) {
                out.writeUTF(s);
            }
            out.writeInt(biomePalette.size());
            for (String s : biomePalette) {
                out.writeUTF(s);
            }
            for (int i = 0; i < blocks.length; i++) {
                for (Holder<Biome> cell : biomes[i]) {
                    out.writeShort(biomeId(cell));
                }
                writeRuns(out, chunkBlocks.get(i));
                writeRuns(out, toInts(sky[i]));
                writeRuns(out, toInts(blockLight[i]));
            }
            out.writeInt(starts.size());
            for (Start start : starts) {
                StructureStart real = chunks[chunkIndex(start.chunkX, start.chunkZ)].getStartForStructure(start.structure);
                out.writeUTF(start.id.toString());
                BoundingBox box = real.getBoundingBox();
                writeBox(out, box);
                out.writeInt(start.pieces.size());
                for (BoundingBox piece : start.pieces) {
                    writeBox(out, piece);
                }
            }
        }
    }

    private static int[] toInts(byte[] values) {
        int[] ints = new int[values.length];
        for (int i = 0; i < values.length; i++) {
            ints[i] = values[i];
        }
        return ints;
    }

    private static void writeBox(DataOutputStream out, BoundingBox box) throws Exception {
        out.writeInt(box.minX());
        out.writeInt(box.minY());
        out.writeInt(box.minZ());
        out.writeInt(box.maxX());
        out.writeInt(box.maxY());
        out.writeInt(box.maxZ());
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

    /** A structure piece that is only its box, which is all {@code getMobsAt} asks of one. */
    static final class BoxPiece extends StructurePiece {
        BoxPiece(BoundingBox box) {
            super(StructurePieceType.NETHER_FORTRESS_BRIDGE_CROSSING, 0, box);
        }

        @Override
        protected void addAdditionalSaveData(net.minecraft.world.level.levelgen.structure.pieces.StructurePieceSerializationContext context,
            CompoundTag tag) {
        }

        @Override
        public void postProcess(net.minecraft.world.level.WorldGenLevel level, StructureManager structureManager,
            net.minecraft.world.level.chunk.ChunkGenerator generator, RandomSource random, BoundingBox chunkBox, ChunkPos chunkPos,
            BlockPos referencePos) {
        }
    }

    // ------------------------------------------------------------------------------------------ trials

    /** An entity of a trial before any spawning: what it is, where, and whether it is persistent. */
    private record Placed(EntityType<?> type, double x, double y, double z, boolean persistent) { }

    private record PlayerSpec(double x, double y, double z, boolean spectator, boolean creative) { }

    private record Spawned(Entity entity, int vehicle, long seed, boolean seeded) { }

    private static List<EntityType<?>> existing() {
        return List.of(EntityTypes.ZOMBIE, EntityTypes.SKELETON, EntityTypes.CREEPER, EntityTypes.COW,
        EntityTypes.CHICKEN, EntityTypes.SQUID, EntityTypes.COD, EntityTypes.BAT, EntityTypes.OAK_BOAT, EntityTypes.MINECART,
        EntityTypes.ZOMBIFIED_PIGLIN, EntityTypes.ENDERMAN, EntityTypes.MAGMA_CUBE, EntityTypes.SKELETON, EntityTypes.AXOLOTL,
        EntityTypes.GLOW_SQUID, EntityTypes.ITEM_FRAME);
    }

    /** The saved keys a spawn decides; the rest of an entity's save is its constructor's and is left out. */
    private static final List<String> KEPT = List.of("Pos", "Rotation", "LeftHanded", "attributes", "equipment", "drop_chances",
        "active_effects", "Brain", "Age", "IsBaby", "CanBreakDoors", "CanPickUpLoot", "Size", "VillagerData", "Variant", "type", "variant",
        "sound_variant", "PatrolLeader", "Patrolling", "CanJoinRaid", "IsChickenJockey", "PersistenceRequired", "Color", "RabbitType",
        "Strength", "Type", "MainGene", "HiddenGene", "IsScreamingGoat", "HasLeftHorn", "HasRightHorn");

    static final class Trial {
        final Scene scene;
        final long seed;
        Difficulty difficulty;
        final int skyDarken;
        final boolean thundering;
        final long totalTime;
        final long inhabited;
        final float moon;
        final float slimeChance;
        final boolean spawnPersistent;
        final BlockPos respawn;
        final List<PlayerSpec> players = new ArrayList<>();
        final List<Placed> placed = new ArrayList<>();
        final List<ChunkPos> chunks = new ArrayList<>();
        int spawnableCount;
        int[] counts = new int[MobCategory.values().length];

        Trial(Scene scene, Random random) {
            this.scene = scene;
            this.seed = random.nextLong();
            this.difficulty = random.nextInt(12) == 0 ? Difficulty.PEACEFUL : Difficulty.values()[1 + random.nextInt(3)];
            this.skyDarken = scene.spec.night && random.nextInt(10) < 7 ? 11 : random.nextInt(3) == 0 ? 0 : random.nextInt(12);
            this.thundering = random.nextInt(8) == 0;
            this.totalTime = random.nextInt(3) == 0 ? random.nextInt(100000) : random.nextInt(3000000);
            this.inhabited = random.nextInt(3) == 0 ? 0 : random.nextInt(4000000);
            this.moon = new float[] { 1.0F, 0.75F, 0.5F, 0.25F, 0.0F }[random.nextInt(5)];
            this.slimeChance = random.nextInt(3) == 0 ? 0.0F : random.nextFloat();
            this.spawnPersistent = random.nextBoolean();
            int extent = scene.size * 16;
            this.respawn = random.nextInt(3) == 0 ? new BlockPos(random.nextInt(extent), 64, random.nextInt(extent)) : null;
            int playerCount = 1 + (random.nextInt(4) == 0 ? 1 : 0);
            for (int p = 0; p < playerCount; p++) {
                int x = 16 + random.nextInt(extent - 32), z = 16 + random.nextInt(extent - 32);
                int top = scene.surface[scene.chunkIndex(x >> 4, z >> 4)][(z & 15) * 16 + (x & 15)];
                double y = random.nextInt(4) == 0 ? scene.spec.minY + 10 + random.nextInt(60) : top + 1;
                players.add(new PlayerSpec(x + random.nextDouble(), y, z + random.nextDouble(), random.nextInt(10) == 0, random.nextInt(6) == 0));
            }
            int entities = random.nextInt(3) == 0 ? random.nextInt(120) : random.nextInt(20);
            for (int e = 0; e < entities; e++) {
                int x = random.nextInt(extent), z = random.nextInt(extent);
                int top = scene.surface[scene.chunkIndex(x >> 4, z >> 4)][(z & 15) * 16 + (x & 15)];
                EntityType<?> type = existing().get(random.nextInt(existing().size()));
                placed.add(new Placed(type, x + random.nextDouble(), top + 1 + random.nextInt(3) * (random.nextInt(4) == 0 ? -20 : 0),
                    z + random.nextDouble(), random.nextInt(5) == 0));
            }
            int ticked = 6 + random.nextInt(4);
            for (int c = 0; c < ticked; c++) {
                chunks.add(new ChunkPos(1 + random.nextInt(scene.size - 2), 1 + random.nextInt(scene.size - 2)));
            }
        }

        List<Spawned> run() throws Exception {
            SpawnLevel level = SpawnLevel.create(scene, this);
            List<Entity> existing = new ArrayList<>();
            for (Placed p : placed) {
                Entity entity = p.type.create(level, EntitySpawnReason.NATURAL);
                if (entity == null) {
                    continue;
                }
                entity.snapTo(p.x, p.y, p.z, 0.0F, 0.0F);
                if (p.persistent && entity instanceof Mob mob) {
                    mob.setPersistenceRequired();
                }
                existing.add(entity);
            }
            level.entities.addAll(existing);

            spawnableCount = level.spawnableChunkCount();
            NaturalSpawner.SpawnState state = NaturalSpawner.createState(spawnableCount, level, level::fullChunk,
                new LocalMobCapCalculator(level.chunkMap));
            List<MobCategory> categories = NaturalSpawner.getFilteredSpawningCategories(state, difficulty != Difficulty.PEACEFUL, spawnPersistent);
            for (ChunkPos pos : chunks) {
                NaturalSpawner.spawnForChunk(level, level.levelChunk(pos.x(), pos.z()), state, categories);
            }
            for (MobCategory category : MobCategory.values()) {
                counts[category.ordinal()] = state.getMobCategoryCounts().getInt(category);
            }

            List<Spawned> result = new ArrayList<>();
            IdentityHashMap<Entity, Integer> indices = new IdentityHashMap<>();
            for (Entity entity : level.added) {
                indices.put(entity, indices.size());
            }
            for (Entity entity : level.added) {
                Entity vehicle = entity.getVehicle();
                int vehicleIndex = vehicle == null ? -1 : indices.getOrDefault(vehicle, -2);
                Long mobSeed = level.mobSeeds.get(entity);
                result.add(new Spawned(entity, vehicleIndex, mobSeed == null ? 0 : mobSeed, mobSeed != null));
            }
            this.existing = existing;
            return result;
        }

        List<Entity> existing;

        void write(DataOutputStream out, List<Spawned> result) throws Exception {
            out.writeLong(seed);
            out.writeInt(difficulty.getId());
            out.writeInt(skyDarken);
            out.writeBoolean(thundering);
            out.writeLong(totalTime);
            out.writeLong(inhabited);
            out.writeFloat(moon);
            out.writeFloat(slimeChance);
            out.writeBoolean(spawnPersistent);
            out.writeBoolean(respawn != null);
            if (respawn != null) {
                out.writeInt(respawn.getX());
                out.writeInt(respawn.getY());
                out.writeInt(respawn.getZ());
            }
            out.writeInt(players.size());
            for (PlayerSpec p : players) {
                out.writeDouble(p.x);
                out.writeDouble(p.y);
                out.writeDouble(p.z);
                out.writeBoolean(p.spectator);
                out.writeBoolean(p.creative);
            }
            out.writeInt(existing.size());
            for (Entity entity : existing) {
                out.writeUTF(EntityType.getKey(entity.getType()).toString());
                out.writeDouble(entity.getX());
                out.writeDouble(entity.getY());
                out.writeDouble(entity.getZ());
                out.writeBoolean(entity instanceof Mob mob && mob.isPersistenceRequired());
            }
            out.writeInt(chunks.size());
            for (ChunkPos pos : chunks) {
                out.writeInt(pos.x());
                out.writeInt(pos.z());
            }
            out.writeInt(spawnableCount);
            for (int count : counts) {
                out.writeInt(count);
            }
            out.writeInt(result.size());
            for (Spawned s : result) {
                TagValueOutput output = TagValueOutput.createWithContext(ProblemReporter.DISCARDING, registries);
                s.entity.saveWithoutId(output);
                CompoundTag tag = output.buildResult();
                tag.remove("Passengers");
                tag.putString("id", EntityType.getKey(s.entity.getType()).toString());
                ByteArrayOutputStream bytes = new ByteArrayOutputStream();
                NbtIo.write(tag, new DataOutputStream(bytes));
                out.writeInt(bytes.size());
                out.write(bytes.toByteArray());
                out.writeInt(s.vehicle);
                out.writeBoolean(s.seeded);
                out.writeLong(s.seed);
            }
        }
    }

    // ------------------------------------------------------------------------------------------ the level

    private static void set(Object on, Class<?> type, String name, Object value) throws ReflectiveOperationException {
        Field field = type.getDeclaredField(name);
        field.setAccessible(true);
        field.set(on, value);
    }

    /** A chunk whose blocks and heights are the scene's, for {@code getRandomPosWithin} and the start's block. */
    static final class SceneChunk extends LevelChunk {
        Scene scene;

        SceneChunk() {
            super(null, null);
        }

        @Override
        public BlockState getBlockState(BlockPos pos) {
            return scene.get(pos.getX(), pos.getY(), pos.getZ());
        }

        @Override
        public FluidState getFluidState(BlockPos pos) {
            return getBlockState(pos).getFluidState();
        }

        @Override
        public int getHeight(Heightmap.Types type, int x, int z) {
            return scene.height(type, x, z) - 1;
        }
    }

    /** Players close enough to spawn for, as {@code getPlayersCloseForSpawning} finds them. */
    static final class SceneChunkMap extends ChunkMap {
        List<ServerPlayer> players;

        SceneChunkMap() {
            super(null, null, null, null, null, null, null, null, null, null, 0, false);
        }

        @Override
        public List<ServerPlayer> getPlayersCloseForSpawning(ChunkPos pos) {
            boolean near = false;
            for (ServerPlayer player : players) {
                ChunkPos at = ChunkPos.containing(BlockPos.containing(player.position()));
                if (Math.max(Math.abs(at.x() - pos.x()), Math.abs(at.z() - pos.z())) <= 8) {
                    near = true;
                }
            }
            if (!near) {
                return List.of();
            }
            List<ServerPlayer> close = new ArrayList<>();
            for (ServerPlayer player : players) {
                double dx = pos.getMiddleBlockX() - player.getX();
                double dz = pos.getMiddleBlockZ() - player.getZ();
                if (!player.isSpectator() && dx * dx + dz * dz < 16384.0) {
                    close.add(player);
                }
            }
            return close;
        }
    }

    private static final net.minecraft.world.level.border.WorldBorder BORDER = new net.minecraft.world.level.border.WorldBorder();
    private static final net.minecraft.server.waypoints.ServerWaypointManager WAYPOINTS = new net.minecraft.server.waypoints.ServerWaypointManager();

    static final class SpawnLevel extends ServerLevel {
        Scene scene;
        Trial trial;
        BiomeManager biomeManager;
        EnvironmentAttributeSystem attributes;
        DimensionType dimensionType;
        List<ServerPlayer> playerList;
        SceneChunkMap chunkMap;
        // Allocated without a constructor, so these are set in create rather than initialised here.
        List<Entity> entities;
        List<Entity> added;
        IdentityHashMap<Entity, Long> mobSeeds;
        Map<Long, SceneChunk> levelChunks;
        int seeded;

        SpawnLevel() {
            super(null, null, null, null, null, null, false, 0L, null, false);
        }

        static SpawnLevel create(Scene scene, Trial trial) throws Exception {
            SpawnLevel level = (SpawnLevel) unsafe.allocateInstance(SpawnLevel.class);
            level.scene = scene;
            level.trial = trial;
            level.entities = new ArrayList<>();
            level.added = new ArrayList<>();
            level.mobSeeds = new IdentityHashMap<>();
            level.levelChunks = new HashMap<>();
            set(level, net.minecraft.world.level.Level.class, "registryAccess", registries);
            Holder<DimensionType> dimension = registries.lookupOrThrow(Registries.DIMENSION_TYPE).getOrThrow(scene.spec.dimension);
            set(level, net.minecraft.world.level.Level.class, "dimensionTypeRegistration", dimension);
            level.dimensionType = dimension.value();
            set(level, net.minecraft.world.level.Level.class, "random", new LegacyRandomSource(trial.seed));
            set(level, net.minecraft.world.level.Level.class, "skyDarken", trial.skyDarken);
            ResourceKey<net.minecraft.world.level.Level> key = scene.spec.dimension == BuiltinDimensionTypes.NETHER ? net.minecraft.world.level.Level.NETHER
                : scene.spec.dimension == BuiltinDimensionTypes.END ? net.minecraft.world.level.Level.END : net.minecraft.world.level.Level.OVERWORLD;
            set(level, net.minecraft.world.level.Level.class, "dimension", key);

            net.minecraft.server.dedicated.DedicatedServer server = (net.minecraft.server.dedicated.DedicatedServer)
                unsafe.allocateInstance(net.minecraft.server.dedicated.DedicatedServer.class);
            set(server, net.minecraft.server.MinecraftServer.class, "gameRules", new GameRules(FeatureFlags.DEFAULT_FLAGS));
            set(server, net.minecraft.server.MinecraftServer.class, "worldData", new net.minecraft.world.level.storage.PrimaryLevelData(
                new net.minecraft.world.level.LevelSettings("spawning", GameType.SURVIVAL,
                    net.minecraft.world.level.LevelSettings.DifficultySettings.DEFAULT, false,
                    net.minecraft.world.level.WorldDataConfiguration.DEFAULT),
                net.minecraft.world.level.storage.PrimaryLevelData.SpecialWorldProperty.NONE,
                com.mojang.serialization.Lifecycle.stable()));
            set(level, ServerLevel.class, "server", server);

            SceneChunkMap map = (SceneChunkMap) unsafe.allocateInstance(SceneChunkMap.class);
            set(map, ChunkMap.class, "entityMap", new it.unimi.dsi.fastutil.ints.Int2ObjectOpenHashMap<>());
            net.minecraft.world.level.chunk.ChunkGenerator generator = (net.minecraft.world.level.chunk.ChunkGenerator)
                unsafe.allocateInstance(net.minecraft.world.level.levelgen.NoiseBasedChunkGenerator.class);
            set(map, ChunkMap.class, "worldGenContext", new net.minecraft.world.level.chunk.status.WorldGenContext(level, generator, null, null, null, null));
            level.chunkMap = map;
            ServerChunkCache cache = (ServerChunkCache) unsafe.allocateInstance(ServerChunkCache.class);
            set(cache, ServerChunkCache.class, "chunkMap", map);
            set(level, ServerLevel.class, "chunkSource", cache);

            StructureManager structures = (StructureManager) unsafe.allocateInstance(StructureManager.class);
            set(structures, StructureManager.class, "level", level);
            set(level, ServerLevel.class, "structureManager", structures);

            level.biomeManager = new BiomeManager(level, BiomeManager.obfuscateSeed(scene.spec.seed));
            level.attributes = EnvironmentAttributeSystem.builder().addStaticLayers(level)
                .addConstantLayer(EnvironmentAttributes.SURFACE_SLIME_SPAWN_CHANCE, base -> trial.slimeChance)
                .build();

            level.playerList = new ArrayList<>();
            for (PlayerSpec spec : trial.players) {
                ServerPlayer player = (ServerPlayer) unsafe.allocateInstance(ServerPlayer.class);
                set(player, Entity.class, "position", new Vec3(spec.x, spec.y, spec.z));
                player.setId(900000 + level.playerList.size());
                ServerPlayerGameMode gameMode = (ServerPlayerGameMode) unsafe.allocateInstance(ServerPlayerGameMode.class);
                set(gameMode, ServerPlayerGameMode.class, "gameModeForPlayer",
                    spec.spectator ? GameType.SPECTATOR : spec.creative ? GameType.CREATIVE : GameType.SURVIVAL);
                set(player, ServerPlayer.class, "gameMode", gameMode);
                level.playerList.add(player);
            }
            map.players = level.playerList;
            return level;
        }

        SceneChunk levelChunk(int cx, int cz) {
            return levelChunks.computeIfAbsent(ChunkPos.pack(cx, cz), k -> {
                try {
                    SceneChunk chunk = (SceneChunk) unsafe.allocateInstance(SceneChunk.class);
                    chunk.scene = scene;
                    set(chunk, ChunkAccess.class, "chunkPos", new ChunkPos(cx, cz));
                    set(chunk, ChunkAccess.class, "levelHeightAccessor", LevelHeightAccessor.create(scene.spec.minY, scene.spec.height));
                    // The proto chunk's sections and structures, so section scans and structure lookups see the scene.
                    ProtoChunk proto = scene.chunks[scene.chunkIndex(cx, cz)];
                    for (String name : new String[] { "sections", "structureStarts", "structureReferences" }) {
                        Field field = ChunkAccess.class.getDeclaredField(name);
                        field.setAccessible(true);
                        field.set(chunk, field.get(proto));
                    }
                    return chunk;
                } catch (ReflectiveOperationException e) {
                    throw new RuntimeException(e);
                }
            });
        }

        /** {@code getFullChunk}: every chunk of the scene is loaded. */
        void fullChunk(long key, Consumer<LevelChunk> output) {
            ChunkPos pos = ChunkPos.unpack(key);
            if (pos.x() >= 0 && pos.z() >= 0 && pos.x() < scene.size && pos.z() < scene.size) {
                output.accept(levelChunk(pos.x(), pos.z()));
            }
        }

        /** The natural spawn chunk counter: chunks within eight of a player's, square, spectators included. */
        int spawnableChunkCount() {
            java.util.Set<Long> counted = new java.util.HashSet<>();
            for (ServerPlayer player : playerList) {
                ChunkPos at = ChunkPos.containing(BlockPos.containing(player.position()));
                for (int dx = -8; dx <= 8; dx++) {
                    for (int dz = -8; dz <= 8; dz++) {
                        counted.add(ChunkPos.pack(at.x() + dx, at.z() + dz));
                    }
                }
            }
            return counted.size();
        }

        @Override public BlockState getBlockState(BlockPos pos) { return scene.get(pos.getX(), pos.getY(), pos.getZ()); }
        @Override public FluidState getFluidState(BlockPos pos) { return getBlockState(pos).getFluidState(); }
        @Override public int getHeight(Heightmap.Types type, int x, int z) { return scene.height(type, x, z); }
        @Override public int getBrightness(LightLayer layer, BlockPos pos) { return scene.light(layer, pos); }

        @Override
        public int getRawBrightness(BlockPos pos, int darkening) {
            return Math.max(scene.light(LightLayer.SKY, pos) - darkening, scene.light(LightLayer.BLOCK, pos));
        }

        @Override public net.minecraft.world.level.border.WorldBorder getWorldBorder() { return BORDER; }
        @Override public net.minecraft.server.waypoints.ServerWaypointManager getWaypointManager() { return WAYPOINTS; }
        @Override public boolean isThundering() { return trial.thundering; }
        @Override public long getGameTime() { return trial.totalTime; }
        @Override public Difficulty getDifficulty() { return trial.difficulty; }
        @Override public int getSeaLevel() { return scene.spec.seaLevel; }
        @Override public long getSeed() { return scene.spec.seed; }
        @Override public int getMinY() { return scene.spec.minY; }
        @Override public int getHeight() { return scene.spec.height; }
        @Override public DimensionType dimensionType() { return dimensionType; }
        @Override public BiomeManager getBiomeManager() { return biomeManager; }
        @Override public Holder<Biome> getNoiseBiome(int qx, int qy, int qz) { return scene.noiseBiome(qx, qy, qz); }
        @Override public Holder<Biome> getUncachedNoiseBiome(int qx, int qy, int qz) { return scene.noiseBiome(qx, qy, qz); }
        @Override public EnvironmentAttributeSystem environmentAttributes() { return attributes; }
        @Override public List<ServerPlayer> players() { return playerList; }
        @Override public Iterable<Entity> getAllEntities() { return new ArrayList<>(entities); }

        @Override
        public LevelData.RespawnData getRespawnData() {
            if (trial.respawn == null) {
                ResourceKey<net.minecraft.world.level.Level> elsewhere = this.dimension() == net.minecraft.world.level.Level.END
                    ? net.minecraft.world.level.Level.OVERWORLD : net.minecraft.world.level.Level.END;
                return LevelData.RespawnData.of(elsewhere, BlockPos.ZERO, 0.0F, 0.0F);
            }
            return LevelData.RespawnData.of(this.dimension(), trial.respawn, 0.0F, 0.0F);
        }

        @Override
        public boolean canSpawnEntitiesInChunk(ChunkPos pos) {
            return scene.spawnable(pos.x(), pos.z());
        }

        @Override
        public DifficultyInstance getCurrentDifficultyAt(BlockPos pos) {
            return new DifficultyInstance(trial.difficulty, trial.totalTime, trial.inhabited, trial.moon);
        }

        @Override
        public ChunkAccess getChunk(int chunkX, int chunkZ, ChunkStatus status, boolean load) {
            if (chunkX < 0 || chunkZ < 0 || chunkX >= scene.size || chunkZ >= scene.size) {
                throw new IllegalStateException("A read of chunk " + chunkX + "," + chunkZ + ", outside the scene");
            }
            return levelChunk(chunkX, chunkZ);
        }

        @Override
        public net.minecraft.world.level.BlockGetter getChunkForCollisions(int chunkX, int chunkZ) {
            return this;
        }

        @Override
        public List<Entity> getEntities(Entity except, AABB area, Predicate<? super Entity> predicate) {
            List<Entity> found = new ArrayList<>();
            for (Entity entity : entities) {
                if (entity != except && !entity.isRemoved() && entity.getBoundingBox().intersects(area) && predicate.test(entity)) {
                    found.add(entity);
                }
            }
            return found;
        }

        @Override
        @SuppressWarnings("unchecked")
        public <T extends Entity> List<T> getEntities(EntityTypeTest<Entity, T> type, AABB area, Predicate<? super T> predicate) {
            List<T> found = new ArrayList<>();
            for (Entity entity : entities) {
                T cast = type.tryCast(entity);
                if (cast != null && !entity.isRemoved() && entity.getBoundingBox().intersects(area) && predicate.test(cast)) {
                    found.add(cast);
                }
            }
            return found;
        }

        /**
         * Every mob reaching {@code finalizeSpawn} passes here last, so this is where its own random is
         * seeded, from the trial and the count so far.
         */
        @Override
        public boolean isUnobstructed(Entity entity) {
            boolean unobstructed = super.isUnobstructed(entity);
            if (unobstructed && entity instanceof Mob && !mobSeeds.containsKey(entity)) {
                long mobSeed = trial.seed * 1000003L + seeded++;
                try {
                    set(entity, Entity.class, "random", new LegacyRandomSource(mobSeed));
                } catch (ReflectiveOperationException e) {
                    throw new RuntimeException(e);
                }
                mobSeeds.put(entity, mobSeed);
            }
            return unobstructed;
        }

        @Override
        public boolean addFreshEntity(Entity entity) {
            added.add(entity);
            entities.add(entity);
            return true;
        }

        @Override
        public void addFreshEntityWithPassengers(Entity entity) {
            added.add(entity);
            entities.add(entity);
            for (Entity passenger : entity.getIndirectPassengers()) {
                added.add(passenger);
                entities.add(passenger);
            }
        }
    }

    // ------------------------------------------------------------------------------------------ despawning

    private static List<EntityType<?>> despawning() {
        return List.of(EntityTypes.ZOMBIE, EntityTypes.SKELETON, EntityTypes.CREEPER,
        EntityTypes.SPIDER, EntityTypes.COD, EntityTypes.SALMON, EntityTypes.TROPICAL_FISH, EntityTypes.SQUID, EntityTypes.GLOW_SQUID,
        EntityTypes.DOLPHIN, EntityTypes.AXOLOTL, EntityTypes.BAT, EntityTypes.COW, EntityTypes.CHICKEN, EntityTypes.OCELOT,
        EntityTypes.CAT, EntityTypes.PILLAGER, EntityTypes.WITCH, EntityTypes.ZOMBIE_VILLAGER, EntityTypes.ZOMBIE_HORSE,
        EntityTypes.HOGLIN, EntityTypes.PIGLIN, EntityTypes.ENDERMAN, EntityTypes.SLIME, EntityTypes.GHAST, EntityTypes.NAUTILUS,
        EntityTypes.ZOMBIE_NAUTILUS, EntityTypes.CAMEL_HUSK, EntityTypes.IRON_GOLEM, EntityTypes.VILLAGER, EntityTypes.WARDEN,
        EntityTypes.SULFUR_CUBE, EntityTypes.PUFFERFISH, EntityTypes.DROWNED, EntityTypes.WANDERING_TRADER, EntityTypes.STRIDER);
    }

    /**
     * {@code Mob.checkDespawn} over types, distances, idle times, difficulty, persistence and names, each
     * with the mob's random seeded. Written as the case and what vanilla did: removed, and the idle time
     * after.
     */
    private static int writeDespawnCases(DataOutputStream out, long seed) throws Exception {
        Random random = new Random(seed ^ 0x5DEECE66DL);
        Scene scene = new Scene(new SceneSpec("despawn", BuiltinDimensionTypes.OVERWORLD, -64, 384, 63, 3, seed + 9, 0, false));
        int[] distances = { 0, 10, 31, 33, 50, 63, 65, 100, 127, 129, 150, 200 };
        int[] idle = { 0, 600, 601, 5000 };
        int cases = 0;
        ByteArrayOutputStream body = new ByteArrayOutputStream();
        DataOutputStream caseOut = new DataOutputStream(body);
        for (EntityType<?> type : despawning()) {
            for (int c = 0; c < 40; c++) {
                boolean noPlayer = random.nextInt(20) == 0;
                double distance = distances[random.nextInt(distances.length)] + random.nextDouble() * 0.5;
                double angle = random.nextDouble() * Math.PI * 2;
                double dx = Math.cos(angle) * distance, dz = Math.sin(angle) * distance, dy = random.nextInt(5) - 2;
                Difficulty difficulty = random.nextInt(8) == 0 ? Difficulty.PEACEFUL : Difficulty.NORMAL;
                boolean persistent = random.nextInt(6) == 0;
                boolean named = random.nextInt(6) == 0;
                int noActionTime = idle[random.nextInt(idle.length)];
                int tickCount = random.nextBoolean() ? 0 : 3000;
                long mobSeed = random.nextLong();

                Trial trial = new Trial(scene, new Random(mobSeed));
                trial.players.clear();
                if (!noPlayer) {
                    trial.players.add(new PlayerSpec(16.5, 70, 16.5, false, false));
                }
                trial.difficulty = difficulty;
                SpawnLevel level = SpawnLevel.create(scene, trial);
                Entity entity = type.create(level, EntitySpawnReason.NATURAL);
                if (!(entity instanceof Mob mob)) {
                    continue;
                }
                mob.snapTo(16.5 + dx, 70 + dy, 16.5 + dz, 0.0F, 0.0F);
                if (persistent) {
                    mob.setPersistenceRequired();
                }
                if (named) {
                    mob.setCustomName(net.minecraft.network.chat.Component.literal("named"));
                }
                mob.setNoActionTime(noActionTime);
                mob.tickCount = tickCount;
                set(mob, Entity.class, "random", new LegacyRandomSource(mobSeed));
                mob.checkDespawn();

                caseOut.writeUTF(EntityType.getKey(type).toString());
                caseOut.writeDouble(mob.getX());
                caseOut.writeDouble(mob.getY());
                caseOut.writeDouble(mob.getZ());
                caseOut.writeBoolean(!noPlayer);
                caseOut.writeInt(difficulty.getId());
                caseOut.writeBoolean(persistent);
                caseOut.writeBoolean(named);
                caseOut.writeInt(noActionTime);
                caseOut.writeInt(tickCount);
                caseOut.writeLong(mobSeed);
                caseOut.writeBoolean(mob.isRemoved());
                caseOut.writeInt(mob.getNoActionTime());
                cases++;
            }
        }
        out.writeInt(cases);
        out.write(body.toByteArray());
        return cases;
    }
}
