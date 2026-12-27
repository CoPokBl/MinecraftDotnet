import java.io.FileOutputStream;
import java.io.OutputStreamWriter;
import java.io.PrintWriter;
import java.lang.reflect.Field;
import java.lang.reflect.Method;
import java.nio.charset.StandardCharsets;
import java.util.ArrayList;
import java.util.LinkedHashMap;
import java.util.List;
import java.util.Map;
import java.util.Random;
import java.util.function.Predicate;
import java.util.zip.GZIPOutputStream;
import net.minecraft.SharedConstants;
import net.minecraft.core.BlockPos;
import net.minecraft.core.Direction;
import net.minecraft.core.Holder;
import net.minecraft.core.Registry;
import net.minecraft.core.RegistryAccess;
import net.minecraft.core.registries.BuiltInRegistries;
import net.minecraft.resources.ResourceKey;
import net.minecraft.server.Bootstrap;
import net.minecraft.server.level.ServerLevel;
import net.minecraft.server.packs.PackType;
import net.minecraft.server.packs.repository.ServerPacksSource;
import net.minecraft.server.packs.resources.MultiPackResourceManager;
import net.minecraft.sounds.SoundEvent;
import net.minecraft.sounds.SoundSource;
import net.minecraft.tags.TagLoader;
import net.minecraft.util.RandomSource;
import net.minecraft.world.entity.Entity;
import net.minecraft.world.level.block.BambooStalkBlock;
import net.minecraft.world.level.block.Block;
import net.minecraft.world.level.block.Blocks;
import net.minecraft.world.level.block.BonemealSource;
import net.minecraft.world.level.block.BonemealableBlock;
import net.minecraft.world.level.block.CocoaBlock;
import net.minecraft.world.level.block.grower.TreeGrower;
import net.minecraft.world.level.block.state.BlockState;
import net.minecraft.world.level.block.state.properties.BambooLeaves;
import net.minecraft.world.level.block.state.properties.BlockStateProperties;
import net.minecraft.world.level.block.state.properties.IntegerProperty;
import net.minecraft.world.level.ChunkPos;
import net.minecraft.world.level.chunk.ChunkAccess;
import net.minecraft.world.level.chunk.LevelChunk;
import net.minecraft.world.level.chunk.PalettedContainerFactory;
import net.minecraft.world.level.chunk.status.ChunkStatus;
import net.minecraft.world.level.gameevent.GameEvent;
import net.minecraft.world.level.material.FluidState;
import net.minecraft.world.phys.AABB;
import net.minecraft.world.phys.Vec3;

/**
 * Runs the real block tick, random tick and bone meal code over generated scenes and writes down every
 * block write each call made, for ManagedServer.Testing/Ticking/GrowthConformanceTest.cs.
 *
 * randomTick, tick and performBonemeal take a ServerLevel, which cannot be built without a running
 * server, so the level is a subclass allocated without running a constructor and overriding what those
 * methods reach: block and fluid reads off a sparse map, writes and destroys recorded rather than
 * cascaded, a constant light level, the sky darkening, and one seeded LegacyRandomSource that is both the
 * random handed in and getRandom(), which is what tickChunk and BoneMealItem.growCrop pass.
 *
 * Writes are not cascaded, so the port replays with its shape updates off and the two compare the
 * rule's own writes. A write of the state already there is not one, as Level.setBlock returns before
 * doing anything. What is not covered: a sapling growing into a tree, grass bone meal and leaf decay,
 * all of which reach the loot tables or the worldgen registries a stub level cannot serve. The tree a
 * sapling picks is pinned on its own by the G and C lines.
 *
 * Format, one scenario after another:
 *   S name call seed sky block darken     call is R (randomTick), T (tick) or M (bone meal, growCrop)
 *   B dx dy dz stateId                     the scene, the block being ticked at 0 0 0
 *   V 0|1                                  for M, whether the block was a valid target
 *   W dx dy dz stateId flags               a setBlock, in order
 *   D dx dy dz drop                        a destroyBlock, in order
 *   E
 *   G sapling seed flowers mega tree       growTree's two picks, mega first, - for none
 *   C sapling seed flowers tree mega       canGrow's two picks, in its own order
 */
public class GrowthHarness {
    static final BlockPos ORIGIN = new BlockPos(8, 64, 8);
    static PrintWriter out;
    static RegistryAccess registries;

    public static class Level extends ServerLevel {
        Map<BlockPos, BlockState> blocks;
        Map<Long, LevelChunk> chunks;
        PalettedContainerFactory containers;
        List<String> log;
        RandomSource random;
        int sky;
        int blockLight;
        int darken;

        Level() {
            super(null, null, null, null, null, null, false, 0L, null, false);
        }

        @Override
        public BlockState getBlockState(BlockPos pos) {
            if (isOutsideBuildHeight(pos)) {
                return Blocks.VOID_AIR.defaultBlockState();
            }
            LevelChunk chunk = getChunk(pos.getX() >> 4, pos.getZ() >> 4);
            return chunk.getSection(chunk.getSectionIndex(pos.getY()))
                .getBlockState(pos.getX() & 15, pos.getY() & 15, pos.getZ() & 15);
        }

        /**
         * Chunks rather than a map, because findBlocksIn scans sections and skips one whose palette cannot
         * hold a match.
         */
        @Override
        public LevelChunk getChunk(int x, int z) {
            return chunks.computeIfAbsent(ChunkPos.pack(x, z), key -> new LevelChunk(this, new ChunkPos(x, z)));
        }

        @Override
        public ChunkAccess getChunk(int x, int z, ChunkStatus status, boolean load) {
            return getChunk(x, z);
        }

        @Override
        public PalettedContainerFactory palettedContainerFactory() {
            return containers;
        }

        @Override
        public FluidState getFluidState(BlockPos pos) {
            return getBlockState(pos).getFluidState();
        }

        /** Level.setBlock returns early, with nothing done, when the state is already there. */
        @Override
        public boolean setBlock(BlockPos pos, BlockState state, int flags, int updateLimit) {
            if (getBlockState(pos) == state) {
                return false;
            }
            log.add("W " + rel(pos) + " " + Block.getId(state) + " " + flags);
            put(pos, state);
            return true;
        }

        @Override
        public boolean destroyBlock(BlockPos pos, boolean drop, Entity breaker, int updateLimit) {
            log.add("D " + rel(pos) + " " + (drop ? 1 : 0));
            put(pos, getFluidState(pos).createLegacyBlock());
            return true;
        }

        @Override
        public boolean removeBlock(BlockPos pos, boolean movedByPiston) {
            return setBlock(pos, getFluidState(pos).createLegacyBlock(), 3, 512);
        }

        void put(BlockPos pos, BlockState state) {
            if (state.isAir()) {
                blocks.remove(pos.immutable());
            } else {
                blocks.put(pos.immutable(), state);
            }
            LevelChunk chunk = getChunk(pos.getX() >> 4, pos.getZ() >> 4);
            chunk.getSection(chunk.getSectionIndex(pos.getY()))
                .setBlockState(pos.getX() & 15, pos.getY() & 15, pos.getZ() & 15, state);
        }

        @Override
        public int getRawBrightness(BlockPos pos, int darkening) {
            return Math.max(blockLight, sky - darkening);
        }

        @Override
        public int getSkyDarken() {
            return darken;
        }

        @Override
        public RandomSource getRandom() {
            return random;
        }

        @Override
        public boolean isRainingAt(BlockPos pos) {
            return false;
        }

        @Override
        public int getMinY() {
            return -64;
        }

        @Override
        public int getHeight() {
            return 384;
        }

        @Override
        public long getGameTime() {
            return 0L;
        }

        @Override
        public RegistryAccess registryAccess() {
            return registries;
        }

        @Override
        public List<Entity> getEntities(Entity except, AABB box, Predicate<? super Entity> selector) {
            return List.of();
        }

        @Override
        public void gameEvent(Holder<GameEvent> event, Vec3 pos, GameEvent.Context context) {
        }

        @Override
        public void levelEvent(Entity source, int type, BlockPos pos, int data) {
        }

        /** The cactus's call after it grows, which reaches the new cactus and nothing that answers it. */
        @Override
        public void neighborChanged(BlockState state, BlockPos pos, Block changed,
            net.minecraft.world.level.redstone.Orientation orientation, boolean movedByPiston) {
        }

        @Override
        public void playSound(Entity except, BlockPos pos, SoundEvent sound, SoundSource source, float volume, float pitch) {
        }
    }

    static Level level;

    public static void main(String[] args) throws Exception {
        SharedConstants.tryDetectVersion();
        Bootstrap.bootStrap();
        registries = Harness.buildRegistryAccess();
        level = (Level) allocate(Level.class);
        level.containers = PalettedContainerFactory.create(registries);

        out = new PrintWriter(new OutputStreamWriter(new GZIPOutputStream(new FileOutputStream(args[0])), StandardCharsets.US_ASCII));
        Random random = new Random(20261028L);

        crops(random);
        farmland(random);
        stems(random);
        cane(random, Blocks.SUGAR_CANE);
        cane(random, Blocks.CACTUS);
        simplePlants(random);
        bamboo(random);
        growingPlants(random);
        mushrooms(random);
        saplings(random);
        leaves(random);
        spreading(random);
        treeGrowers();

        out.close();
    }

    // ---------------------------------------------------------------- scenarios

    static void crops(Random random) {
        Block[] crops = {Blocks.WHEAT, Blocks.CARROTS, Blocks.POTATOES, Blocks.BEETROOTS, Blocks.TORCHFLOWER_CROP};
        for (int n = 0; n < 1500; n++) {
            Block crop = crops[random.nextInt(crops.length)];
            IntegerProperty age = ageOf(crop);
            Map<BlockPos, BlockState> scene = new LinkedHashMap<>();
            for (int dx = -1; dx <= 1; dx++) {
                for (int dz = -1; dz <= 1; dz++) {
                    BlockState below = switch (random.nextInt(dx == 0 && dz == 0 ? 2 : 4)) {
                        case 0 -> Blocks.FARMLAND.defaultBlockState().setValue(BlockStateProperties.MOISTURE, random.nextInt(8));
                        case 1 -> Blocks.FARMLAND.defaultBlockState();
                        case 2 -> Blocks.DIRT.defaultBlockState();
                        default -> null;
                    };
                    if (below != null) {
                        scene.put(new BlockPos(dx, -1, dz), below);
                    }
                    if ((dx != 0 || dz != 0) && random.nextInt(3) != 0) {
                        Block neighbour = random.nextInt(3) == 0 ? crops[random.nextInt(crops.length)] : crop;
                        IntegerProperty neighbourAge = ageOf(neighbour);
                        scene.put(new BlockPos(dx, 0, dz), neighbour.defaultBlockState()
                            .setValue(neighbourAge, random.nextInt(maxOf(neighbourAge) + 1)));
                    }
                }
            }
            scene.put(BlockPos.ZERO, crop.defaultBlockState().setValue(age, random.nextInt(maxOf(age) + 1)));
            int sky = new int[]{15, 9, 8, 0}[random.nextInt(4)];
            int light = new int[]{0, 0, 9, 14}[random.nextInt(4)];
            run("crop", random.nextInt(4) == 0 ? 'M' : 'R', random.nextLong(), sky, light, 0, scene);
        }
    }

    static void farmland(Random random) {
        for (int n = 0; n < 400; n++) {
            Map<BlockPos, BlockState> scene = new LinkedHashMap<>();
            int waters = random.nextInt(3);
            for (int i = 0; i < waters; i++) {
                BlockPos at = new BlockPos(random.nextInt(11) - 5, random.nextInt(4) - 1, random.nextInt(11) - 5);
                if (at.equals(BlockPos.ZERO) || at.equals(BlockPos.ZERO.above())) {
                    continue;
                }
                BlockState water = switch (random.nextInt(3)) {
                    case 0 -> Blocks.WATER.defaultBlockState();
                    case 1 -> Blocks.WATER.defaultBlockState().setValue(BlockStateProperties.LEVEL, 1 + random.nextInt(7));
                    default -> Blocks.OAK_SLAB.defaultBlockState().setValue(BlockStateProperties.WATERLOGGED, true);
                };
                scene.put(at, water);
            }
            BlockState above = switch (random.nextInt(5)) {
                case 0 -> Blocks.WHEAT.defaultBlockState();
                case 1 -> Blocks.STONE.defaultBlockState();
                case 2 -> Blocks.PUMPKIN_STEM.defaultBlockState();
                default -> null;
            };
            if (above != null) {
                scene.put(BlockPos.ZERO.above(), above);
            }
            scene.put(BlockPos.ZERO, Blocks.FARMLAND.defaultBlockState().setValue(BlockStateProperties.MOISTURE, random.nextInt(8)));
            run("farmland", random.nextInt(4) == 0 ? 'T' : 'R', random.nextLong(), 15, 0, 0, scene);
        }
    }

    static void stems(Random random) {
        Block[] stems = {Blocks.PUMPKIN_STEM, Blocks.MELON_STEM};
        Block[] ground = {Blocks.DIRT, Blocks.GRASS_BLOCK, Blocks.FARMLAND, Blocks.SAND, Blocks.STONE, Blocks.MOSS_BLOCK};
        for (int n = 0; n < 600; n++) {
            Block stem = stems[random.nextInt(2)];
            Map<BlockPos, BlockState> scene = new LinkedHashMap<>();
            for (Direction direction : Direction.Plane.HORIZONTAL) {
                BlockPos side = BlockPos.ZERO.relative(direction);
                if (random.nextInt(4) != 0) {
                    scene.put(side.below(), ground[random.nextInt(ground.length)].defaultBlockState());
                }
                if (random.nextInt(5) == 0) {
                    scene.put(side, Blocks.PUMPKIN.defaultBlockState());
                }
            }
            scene.put(BlockPos.ZERO.below(), Blocks.FARMLAND.defaultBlockState().setValue(BlockStateProperties.MOISTURE, random.nextInt(2) * 7));
            int age = random.nextInt(2) == 0 ? 7 : random.nextInt(8);
            scene.put(BlockPos.ZERO, stem.defaultBlockState().setValue(BlockStateProperties.AGE_7, age));
            run("stem", random.nextInt(4) == 0 ? 'M' : 'R', random.nextLong(), random.nextInt(3) == 0 ? 0 : 15, 0, 0, scene);
        }
    }

    static void cane(Random random, Block block) {
        for (int n = 0; n < 300; n++) {
            Map<BlockPos, BlockState> scene = new LinkedHashMap<>();
            int column = 1 + random.nextInt(3);
            int target = random.nextInt(column);
            scene.put(new BlockPos(0, -target - 1, 0), (block == Blocks.CACTUS ? Blocks.SAND : random.nextBoolean() ? Blocks.SAND : Blocks.GRASS_BLOCK).defaultBlockState());
            if (block == Blocks.SUGAR_CANE && random.nextInt(3) != 0) {
                scene.put(new BlockPos(1, -target - 1, 0), Blocks.WATER.defaultBlockState());
            }
            for (int i = 0; i < column; i++) {
                int age = new int[]{0, 5, 7, 8, 14, 15}[random.nextInt(6)];
                scene.put(new BlockPos(0, i - target, 0), block.defaultBlockState().setValue(BlockStateProperties.AGE_15, age));
            }
            if (random.nextInt(5) == 0) {
                scene.put(new BlockPos(0, column - target, 0), Blocks.STONE.defaultBlockState());
            }
            if (random.nextInt(6) == 0) {
                scene.put(new BlockPos(0, 0, 1), Blocks.STONE.defaultBlockState());
            }
            if (random.nextInt(6) == 0) {
                scene.remove(new BlockPos(0, -target - 1, 0));
            }
            run(block == Blocks.CACTUS ? "cactus" : "sugar_cane", random.nextInt(4) == 0 ? 'T' : 'R', random.nextLong(), 15, 0, 0, scene);
        }
    }

    static void simplePlants(Random random) {
        for (int n = 0; n < 900; n++) {
            Map<BlockPos, BlockState> scene = new LinkedHashMap<>();
            String name;
            switch (random.nextInt(3)) {
                case 0 -> {
                    name = "sweet_berry_bush";
                    scene.put(BlockPos.ZERO.below(), Blocks.GRASS_BLOCK.defaultBlockState());
                    scene.put(BlockPos.ZERO, Blocks.SWEET_BERRY_BUSH.defaultBlockState().setValue(BlockStateProperties.AGE_3, random.nextInt(4)));
                }
                case 1 -> {
                    name = "cocoa";
                    Direction facing = Direction.Plane.HORIZONTAL.getRandomDirection(RandomSource.create(random.nextLong()));
                    scene.put(BlockPos.ZERO.relative(facing), Blocks.JUNGLE_LOG.defaultBlockState());
                    scene.put(BlockPos.ZERO, Blocks.COCOA.defaultBlockState().setValue(CocoaBlock.FACING, facing)
                        .setValue(BlockStateProperties.AGE_2, random.nextInt(3)));
                }
                default -> {
                    name = "nether_wart";
                    scene.put(BlockPos.ZERO.below(), Blocks.SOUL_SAND.defaultBlockState());
                    scene.put(BlockPos.ZERO, Blocks.NETHER_WART.defaultBlockState().setValue(BlockStateProperties.AGE_3, random.nextInt(4)));
                }
            }
            char call = random.nextInt(4) == 0 && !name.equals("nether_wart") ? 'M' : 'R';
            run(name, call, random.nextLong(), new int[]{15, 9, 8}[random.nextInt(3)], 0, 0, scene);
        }
    }

    static void bamboo(Random random) {
        for (int n = 0; n < 600; n++) {
            Map<BlockPos, BlockState> scene = new LinkedHashMap<>();
            scene.put(new BlockPos(0, -1, 0), Blocks.GRASS_BLOCK.defaultBlockState());
            if (random.nextInt(4) == 0) {
                scene.put(BlockPos.ZERO, Blocks.BAMBOO_SAPLING.defaultBlockState());
            } else {
                int height = 1 + random.nextInt(16);
                for (int i = 0; i < height; i++) {
                    BambooLeaves leaves = BambooLeaves.values()[random.nextInt(3)];
                    scene.put(new BlockPos(0, i, 0), Blocks.BAMBOO.defaultBlockState()
                        .setValue(BambooStalkBlock.AGE, random.nextInt(2)).setValue(BambooStalkBlock.LEAVES, leaves)
                        .setValue(BambooStalkBlock.STAGE, random.nextInt(4) == 0 ? 1 : 0));
                }
                int target = random.nextInt(height);
                Map<BlockPos, BlockState> shifted = new LinkedHashMap<>();
                for (Map.Entry<BlockPos, BlockState> entry : scene.entrySet()) {
                    shifted.put(entry.getKey().below(target), entry.getValue());
                }
                scene = shifted;
            }
            run("bamboo", random.nextInt(3) == 0 ? 'M' : 'R', random.nextLong(), new int[]{15, 9, 8}[random.nextInt(3)], 0, 0, scene);
        }
    }

    static void growingPlants(Random random) {
        for (int n = 0; n < 400; n++) {
            Map<BlockPos, BlockState> scene = new LinkedHashMap<>();
            int kind = random.nextInt(4);
            Block head = new Block[]{Blocks.KELP, Blocks.WEEPING_VINES, Blocks.TWISTING_VINES, Blocks.CAVE_VINES}[kind];
            Block body = new Block[]{Blocks.KELP_PLANT, Blocks.WEEPING_VINES_PLANT, Blocks.TWISTING_VINES_PLANT, Blocks.CAVE_VINES_PLANT}[kind];
            int up = kind == 0 || kind == 2 ? 1 : -1;
            int length = 1 + random.nextInt(4);
            scene.put(new BlockPos(0, -up, 0), (kind == 0 ? Blocks.SAND : Blocks.NETHERRACK).defaultBlockState());
            for (int i = 0; i < length; i++) {
                BlockState state = i == length - 1
                    ? head.defaultBlockState().setValue(BlockStateProperties.AGE_25, random.nextInt(4) == 0 ? 25 : random.nextInt(26))
                    : body.defaultBlockState();
                if (kind == 3) {
                    state = state.setValue(BlockStateProperties.BERRIES, random.nextBoolean());
                }
                scene.put(new BlockPos(0, i * up, 0), state);
            }
            int ahead = length;
            for (int i = 0; i < 4; i++) {
                BlockPos at = new BlockPos(0, (ahead + i) * up, 0);
                if (kind == 0) {
                    scene.put(at, random.nextInt(6) == 0 ? Blocks.STONE.defaultBlockState() : Blocks.WATER.defaultBlockState());
                } else if (random.nextInt(6) == 0) {
                    scene.put(at, Blocks.STONE.defaultBlockState());
                }
            }
            int target = random.nextInt(length);
            Map<BlockPos, BlockState> shifted = new LinkedHashMap<>();
            for (Map.Entry<BlockPos, BlockState> entry : scene.entrySet()) {
                shifted.put(entry.getKey().offset(0, -target * up, 0), entry.getValue());
            }
            run("growing_plant", random.nextInt(3) == 0 ? 'M' : 'R', random.nextLong(), 15, 0, 0, shifted);
        }
    }

    static void mushrooms(Random random) {
        Block[] grounds = {Blocks.STONE, Blocks.MYCELIUM, Blocks.PODZOL, Blocks.GLASS, Blocks.DIRT};
        for (int n = 0; n < 1000; n++) {
            Block mushroom = random.nextBoolean() ? Blocks.BROWN_MUSHROOM : Blocks.RED_MUSHROOM;
            Map<BlockPos, BlockState> scene = new LinkedHashMap<>();
            for (int dx = -2; dx <= 2; dx++) {
                for (int dz = -2; dz <= 2; dz++) {
                    for (int dy = -2; dy <= 0; dy++) {
                        if (dy == -1 && random.nextInt(5) != 0) {
                            scene.put(new BlockPos(dx, dy, dz), grounds[random.nextInt(grounds.length)].defaultBlockState());
                        } else if (dy != -1 && random.nextInt(8) == 0) {
                            scene.put(new BlockPos(dx, dy, dz), grounds[random.nextInt(grounds.length)].defaultBlockState());
                        }
                    }
                }
            }
            int others = random.nextInt(6);
            for (int i = 0; i < others; i++) {
                scene.put(new BlockPos(random.nextInt(9) - 4, random.nextInt(3) - 1, random.nextInt(9) - 4), mushroom.defaultBlockState());
            }
            scene.put(BlockPos.ZERO.below(), Blocks.MYCELIUM.defaultBlockState());
            scene.put(BlockPos.ZERO, mushroom.defaultBlockState());
            int sky = new int[]{15, 12, 0}[random.nextInt(3)];
            for (int i = 0; i < 4; i++) {
                run("mushroom", 'R', random.nextLong(), sky, 0, 0, scene);
            }
        }
    }

    static void saplings(Random random) {
        Block[] saplings = {Blocks.OAK_SAPLING, Blocks.SPRUCE_SAPLING, Blocks.BIRCH_SAPLING, Blocks.JUNGLE_SAPLING,
            Blocks.ACACIA_SAPLING, Blocks.CHERRY_SAPLING, Blocks.DARK_OAK_SAPLING, Blocks.PALE_OAK_SAPLING, Blocks.POPLAR_SAPLING};
        for (int n = 0; n < 300; n++) {
            Map<BlockPos, BlockState> scene = new LinkedHashMap<>();
            scene.put(BlockPos.ZERO.below(), Blocks.GRASS_BLOCK.defaultBlockState());
            scene.put(BlockPos.ZERO, saplings[random.nextInt(saplings.length)].defaultBlockState());
            run("sapling", 'R', random.nextLong(), new int[]{15, 9, 8}[random.nextInt(3)], random.nextInt(3) == 0 ? 9 : 0,
                new int[]{0, 0, 4, 11}[random.nextInt(4)], scene);
        }
    }

    static void leaves(Random random) {
        for (int n = 0; n < 400; n++) {
            Map<BlockPos, BlockState> scene = new LinkedHashMap<>();
            for (Direction direction : Direction.values()) {
                BlockState state = switch (random.nextInt(6)) {
                    case 0 -> Blocks.OAK_LOG.defaultBlockState();
                    case 1, 2 -> Blocks.BIRCH_LEAVES.defaultBlockState().setValue(BlockStateProperties.DISTANCE, 1 + random.nextInt(7));
                    case 3 -> Blocks.SCAFFOLDING.defaultBlockState().setValue(BlockStateProperties.STABILITY_DISTANCE, random.nextInt(8));
                    case 4 -> Blocks.STONE.defaultBlockState();
                    default -> null;
                };
                if (state != null) {
                    scene.put(BlockPos.ZERO.relative(direction), state);
                }
            }
            scene.put(BlockPos.ZERO, Blocks.OAK_LEAVES.defaultBlockState().setValue(BlockStateProperties.DISTANCE, 1 + random.nextInt(7))
                .setValue(BlockStateProperties.PERSISTENT, random.nextBoolean()));
            run("leaves", 'T', random.nextLong(), 15, 0, 0, scene);
        }
    }

    static void spreading(Random random) {
        BlockState[] covers = {
            null, null, Blocks.SNOW.defaultBlockState(), Blocks.SNOW.defaultBlockState().setValue(BlockStateProperties.LAYERS, 2),
            Blocks.STONE.defaultBlockState(), Blocks.WATER.defaultBlockState(), Blocks.GLASS.defaultBlockState(),
            Blocks.OAK_SLAB.defaultBlockState(), Blocks.OAK_LEAVES.defaultBlockState(), Blocks.DIRT_PATH.defaultBlockState()
        };
        for (int n = 0; n < 600; n++) {
            Block self = random.nextInt(4) == 0 ? Blocks.MYCELIUM : Blocks.GRASS_BLOCK;
            Map<BlockPos, BlockState> scene = new LinkedHashMap<>();
            for (int dx = -1; dx <= 1; dx++) {
                for (int dz = -1; dz <= 1; dz++) {
                    for (int dy = -3; dy <= 1; dy++) {
                        int roll = random.nextInt(6);
                        if (roll < 3) {
                            scene.put(new BlockPos(dx, dy, dz), Blocks.DIRT.defaultBlockState());
                            BlockState cover = covers[random.nextInt(covers.length)];
                            if (cover != null && random.nextInt(3) == 0) {
                                scene.put(new BlockPos(dx, dy + 1, dz), cover);
                            }
                        } else if (roll == 3) {
                            scene.put(new BlockPos(dx, dy, dz), Blocks.STONE.defaultBlockState());
                        }
                    }
                }
            }
            scene.put(BlockPos.ZERO, self.defaultBlockState());
            BlockState above = covers[random.nextInt(covers.length)];
            if (above == null) {
                scene.remove(BlockPos.ZERO.above());
            } else {
                scene.put(BlockPos.ZERO.above(), above);
            }
            run("spreading", 'R', random.nextLong(), new int[]{15, 9, 8}[random.nextInt(3)], 0,
                new int[]{0, 0, 4, 11}[random.nextInt(4)], scene);
        }
    }

    static void treeGrowers() throws Exception {
        Method feature = TreeGrower.class.getDeclaredMethod("getConfiguredFeature", RandomSource.class, boolean.class);
        Method mega = TreeGrower.class.getDeclaredMethod("getConfiguredMegaFeature", RandomSource.class);
        feature.setAccessible(true);
        mega.setAccessible(true);

        Object[][] growers = {
            {"minecraft:oak_sapling", TreeGrower.OAK}, {"minecraft:spruce_sapling", TreeGrower.SPRUCE},
            {"minecraft:birch_sapling", TreeGrower.BIRCH}, {"minecraft:jungle_sapling", TreeGrower.JUNGLE},
            {"minecraft:acacia_sapling", TreeGrower.ACACIA}, {"minecraft:cherry_sapling", TreeGrower.CHERRY},
            {"minecraft:dark_oak_sapling", TreeGrower.DARK_OAK}, {"minecraft:pale_oak_sapling", TreeGrower.PALE_OAK},
            {"minecraft:mangrove_propagule", TreeGrower.MANGROVE}, {"minecraft:poplar_sapling", TreeGrower.POPLAR},
            {"minecraft:azalea", TreeGrower.AZALEA}
        };

        for (Object[] entry : growers) {
            TreeGrower grower = (TreeGrower) entry[1];
            for (long seed = 0; seed < 64; seed++) {
                for (int flowers = 0; flowers <= 1; flowers++) {
                    RandomSource random = RandomSource.create(seed);
                    Object megaKey = mega.invoke(grower, random);
                    Object key = feature.invoke(grower, random, flowers == 1);
                    out.println("G " + entry[0] + " " + seed + " " + flowers + " " + name(megaKey) + " " + name(key));

                    random = RandomSource.create(seed);
                    key = feature.invoke(grower, random, flowers == 1);
                    megaKey = mega.invoke(grower, random);
                    out.println("C " + entry[0] + " " + seed + " " + flowers + " " + name(key) + " " + name(megaKey));
                }
            }
        }
    }

    // ---------------------------------------------------------------- running

    static void run(String name, char call, long seed, int sky, int blockLight, int darken, Map<BlockPos, BlockState> scene) {
        level.blocks = new LinkedHashMap<>();
        level.chunks = new java.util.HashMap<>();
        level.log = new ArrayList<>();
        level.random = RandomSource.create(seed);
        level.sky = sky;
        level.blockLight = blockLight;
        level.darken = darken;

        out.println("S " + name + " " + call + " " + seed + " " + sky + " " + blockLight + " " + darken);
        for (Map.Entry<BlockPos, BlockState> entry : scene.entrySet()) {
            BlockPos at = ORIGIN.offset(entry.getKey());
            level.put(at, entry.getValue());
        }
        for (Map.Entry<BlockPos, BlockState> entry : level.blocks.entrySet()) {
            out.println("B " + rel(entry.getKey()) + " " + Block.getId(entry.getValue()));
        }

        BlockState state = level.getBlockState(ORIGIN);
        switch (call) {
            case 'R' -> {
                if (state.isRandomlyTicking()) {
                    state.randomTick(level, ORIGIN, level.random);
                }
            }
            case 'T' -> state.tick(level, ORIGIN, level.random);
            case 'M' -> {
                boolean valid = state.getBlock() instanceof BonemealableBlock block
                    && block.isValidBonemealTarget(level, ORIGIN, state, BonemealSource.INTERACTION);
                out.println("V " + (valid ? 1 : 0));
                if (valid) {
                    BonemealableBlock block = (BonemealableBlock) state.getBlock();
                    if (block.isBonemealSuccess(level, level.getRandom(), ORIGIN, state, BonemealSource.INTERACTION)) {
                        block.performBonemeal(level, level.getRandom(), ORIGIN, state, BonemealSource.INTERACTION);
                    }
                }
            }
            default -> throw new IllegalArgumentException(String.valueOf(call));
        }

        for (String line : level.log) {
            out.println(line);
        }
        out.println("E");
    }

    static String rel(BlockPos pos) {
        return (pos.getX() - ORIGIN.getX()) + " " + (pos.getY() - ORIGIN.getY()) + " " + (pos.getZ() - ORIGIN.getZ());
    }

    static String name(Object key) {
        return key == null ? "-" : ((ResourceKey<?>) key).identifier().toString();
    }

    static IntegerProperty ageOf(Block crop) {
        return crop == Blocks.BEETROOTS ? BlockStateProperties.AGE_3
            : crop == Blocks.TORCHFLOWER_CROP ? BlockStateProperties.AGE_1 : BlockStateProperties.AGE_7;
    }

    static int maxOf(IntegerProperty property) {
        return property.getPossibleValues().stream().mapToInt(Integer::intValue).max().orElseThrow();
    }

    static Object allocate(Class<?> type) throws Exception {
        Field f = sun.misc.Unsafe.class.getDeclaredField("theUnsafe");
        f.setAccessible(true);
        return ((sun.misc.Unsafe) f.get(null)).allocateInstance(type);
    }
}
