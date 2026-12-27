import java.io.OutputStream;
import java.io.PrintStream;
import java.lang.reflect.Field;
import java.lang.reflect.Method;
import java.nio.file.Files;
import java.nio.file.Path;
import java.util.ArrayList;
import java.util.HashMap;
import java.util.List;
import java.util.Map;
import java.util.Optional;
import java.util.Random;
import java.util.zip.GZIPOutputStream;
import net.minecraft.SharedConstants;
import net.minecraft.core.BlockPos;
import net.minecraft.core.Direction;
import net.minecraft.core.Registry;
import net.minecraft.core.RegistryAccess;
import net.minecraft.core.registries.BuiltInRegistries;
import net.minecraft.resources.ResourceKey;
import net.minecraft.server.Bootstrap;
import net.minecraft.server.level.ServerLevel;
import net.minecraft.server.packs.PackType;
import net.minecraft.server.packs.repository.ServerPacksSource;
import net.minecraft.server.packs.resources.MultiPackResourceManager;
import net.minecraft.tags.TagLoader;
import net.minecraft.util.BlockUtil;
import net.minecraft.world.entity.EntityDimensions;
import net.minecraft.world.level.BlockGetter;
import net.minecraft.world.level.Level;
import net.minecraft.world.level.block.BaseFireBlock;
import net.minecraft.world.level.block.Block;
import net.minecraft.world.level.block.Blocks;
import net.minecraft.world.level.block.EndPortalFrameBlock;
import net.minecraft.world.level.block.FireBlock;
import net.minecraft.world.level.block.NetherPortalBlock;
import net.minecraft.world.level.block.SlabBlock;
import net.minecraft.world.level.block.entity.BlockEntity;
import net.minecraft.world.level.block.state.BlockState;
import net.minecraft.world.level.block.state.pattern.BlockPattern;
import net.minecraft.world.level.block.state.properties.SlabType;
import net.minecraft.world.level.border.WorldBorder;
import net.minecraft.world.level.levelgen.Heightmap;
import net.minecraft.world.level.material.FluidState;
import net.minecraft.world.level.portal.PortalForcer;
import net.minecraft.world.level.portal.PortalShape;
import net.minecraft.world.phys.Vec3;
import org.jspecify.annotations.Nullable;

/**
 * Runs the vanilla portal code over generated scenes and writes the scenes and what vanilla decided
 * into the fixture PortalConformanceTest replays: PortalShape.findAnyShape, PortalForcer.createPortal,
 * BlockUtil.getLargestRectangleAround, PortalShape.getRelativePosition and findCollisionFreePosition,
 * the end portal frame BlockPattern, BaseFireBlock.getState and canBePlacedAt, and FireBlock's
 * flammability table for every state.
 *
 * The scenes are written into the fixture rather than rebuilt on the other side, so the C# test builds
 * exactly what vanilla was asked about and nothing has to be generated the same way twice.
 *
 * PortalForcer, canBePlacedAt, findCollisionFreePosition and the pattern want a ServerLevel. That is a
 * subclass allocated without its constructor, answering block reads from the scene, the heightmap by
 * scanning the scene with vanilla's own MOTION_BLOCKING predicate, and recording writes without
 * running any neighbour update. Every chunk is loaded as far as it is concerned, so
 * Level.getHeight's answer for a chunk that is not is not exercised here.
 */
public final class PortalHarness {
    private static final int MIN_Y = 0;
    private static final int HEIGHT = 256;
    private static final int LOGICAL_HEIGHT = 128;

    private static PrintStream out;

    public static void main(String[] args) throws Exception {
        if (args.length != 1) {
            System.err.println("Usage: PortalHarness <output-file>");
            System.exit(1);
        }

        SharedConstants.tryDetectVersion();
        Bootstrap.bootStrap();
        bindTags();

        try (OutputStream raw = Files.newOutputStream(Path.of(args[0]));
             GZIPOutputStream zipped = new GZIPOutputStream(raw);
             PrintStream print = new PrintStream(zipped, false, "UTF-8")) {
            out = print;
            out.println("MCPORTAL1");
            flammability();
            shapes(new Random(26_3_1L));
            fire(new Random(26_3_2L));
            forcer(new Random(26_3_3L));
            rectangles(new Random(26_3_4L));
            relativePositions(new Random(26_3_5L));
            freePositions(new Random(26_3_6L));
            patterns(new Random(26_3_7L));
            out.println("end");
        }
    }

    // ---------------------------------------------------------------- flammability

    /** FireBlock.getIgniteOdds and getBurnOdds for every state that has either. */
    private static void flammability() throws Exception {
        FireBlock fire = (FireBlock) Blocks.FIRE;
        Method ignite = FireBlock.class.getDeclaredMethod("getIgniteOdds", BlockState.class);
        Method burn = FireBlock.class.getDeclaredMethod("getBurnOdds", BlockState.class);
        ignite.setAccessible(true);
        burn.setAccessible(true);

        for (int id = 0; id < Block.BLOCK_STATE_REGISTRY.size(); id++) {
            BlockState state = Block.BLOCK_STATE_REGISTRY.byId(id);
            int i = (int) ignite.invoke(fire, state);
            int b = (int) burn.invoke(fire, state);
            if (i != 0 || b != 0) {
                out.println("flam " + id + " " + i + " " + b);
            }
        }
    }

    // ---------------------------------------------------------------- PortalShape

    private static void shapes(Random random) {
        for (int n = 0; n < 160; n++) {
            Scene scene = new Scene();
            Direction.Axis axis = random.nextBoolean() ? Direction.Axis.X : Direction.Axis.Z;
            int width = 1 + random.nextInt(23);
            int height = 2 + random.nextInt(23);
            BlockPos min = new BlockPos(0, 10 + random.nextInt(4), 0);
            frame(scene, min, axis, width, height, random.nextInt(3) != 0);

            // Damage, obstacles, fire, part of a portal, a stray second frame: each sometimes.
            int edits = random.nextInt(4);
            for (int e = 0; e < edits; e++) {
                BlockPos at = along(min, axis, random.nextInt(width + 2) - 1, random.nextInt(height + 2) - 1);
                BlockState state = switch (random.nextInt(6)) {
                    case 0 -> Blocks.AIR.defaultBlockState();
                    case 1 -> Blocks.STONE.defaultBlockState();
                    case 2 -> Blocks.FIRE.defaultBlockState();
                    case 3 -> Blocks.SOUL_FIRE.defaultBlockState();
                    case 4 -> Blocks.NETHER_PORTAL.defaultBlockState().setValue(NetherPortalBlock.AXIS, axis);
                    default -> Blocks.OBSIDIAN.defaultBlockState();
                };
                scene.put(at, state);
            }

            if (random.nextInt(5) == 0) {
                fillPortal(scene, min, axis, width, height);
            }

            if (random.nextInt(6) == 0) {
                frame(scene, min.offset(axis == Direction.Axis.X ? 0 : 3, 0, axis == Direction.Axis.X ? 3 : 0),
                    axis == Direction.Axis.X ? Direction.Axis.Z : Direction.Axis.X, 2 + random.nextInt(3), 3, true);
            }

            scene.write("shapescene");
            for (int q = 0; q < 6; q++) {
                BlockPos at = along(min, axis, random.nextInt(width + 4) - 2, random.nextInt(height + 4) - 2);
                for (Direction.Axis queryAxis : new Direction.Axis[] {Direction.Axis.X, Direction.Axis.Z}) {
                    PortalShape shape = PortalShape.findAnyShape(scene, at, queryAxis);
                    out.println("shape " + pos(at) + " " + queryAxis.getName() + " " + describe(shape));
                }
            }
        }
    }

    private static String describe(PortalShape shape) {
        try {
            int count = (int) field(PortalShape.class, "numPortalBlocks").get(shape);
            BlockPos bottomLeft = (BlockPos) field(PortalShape.class, "bottomLeft").get(shape);
            int width = (int) field(PortalShape.class, "width").get(shape);
            int height = (int) field(PortalShape.class, "height").get(shape);
            return count + " " + pos(bottomLeft) + " " + width + " " + height + " "
                + (shape.isValid() ? 1 : 0) + " " + (shape.isComplete() ? 1 : 0);
        } catch (ReflectiveOperationException e) {
            throw new RuntimeException(e);
        }
    }

    private static void frame(Scene scene, BlockPos min, Direction.Axis axis, int width, int height, boolean corners) {
        for (int i = -1; i <= width; i++) {
            for (int j = -1; j <= height; j++) {
                boolean edge = i == -1 || i == width || j == -1 || j == height;
                boolean corner = (i == -1 || i == width) && (j == -1 || j == height);
                if (edge && (corners || !corner)) {
                    scene.put(along(min, axis, i, j), Blocks.OBSIDIAN.defaultBlockState());
                }
            }
        }
    }

    private static void fillPortal(Scene scene, BlockPos min, Direction.Axis axis, int width, int height) {
        BlockState portal = Blocks.NETHER_PORTAL.defaultBlockState().setValue(NetherPortalBlock.AXIS, axis);
        for (int i = 0; i < width; i++) {
            for (int j = 0; j < height; j++) {
                scene.put(along(min, axis, i, j), portal);
            }
        }
    }

    private static BlockPos along(BlockPos min, Direction.Axis axis, int across, int up) {
        return axis == Direction.Axis.X ? min.offset(across, up, 0) : min.offset(0, up, across);
    }

    // ---------------------------------------------------------------- fire

    /**
     * BaseFireBlock.getState and canBePlacedAt over cells beside random flammable, sturdy and soul
     * blocks, and inside frames, in a level that is the overworld (portals open) and one that is the
     * end (they do not).
     */
    private static void fire(Random random) {
        BlockState[] neighbours = {
            Blocks.OAK_PLANKS.defaultBlockState(), Blocks.STONE.defaultBlockState(), Blocks.SOUL_SAND.defaultBlockState(),
            Blocks.SOUL_SOIL.defaultBlockState(), Blocks.OAK_LOG.defaultBlockState(), Blocks.OBSIDIAN.defaultBlockState(),
            Blocks.OAK_LEAVES.defaultBlockState(), Blocks.GLASS.defaultBlockState(), Blocks.NETHERRACK.defaultBlockState(),
            Blocks.STONE_SLAB.defaultBlockState(), Blocks.STONE_SLAB.defaultBlockState().setValue(SlabBlock.TYPE, SlabType.TOP),
            Blocks.OAK_FENCE.defaultBlockState(), Blocks.HAY_BLOCK.defaultBlockState(), Blocks.TNT.defaultBlockState(),
            Blocks.OAK_SLAB.defaultBlockState(), Blocks.AIR.defaultBlockState(), Blocks.AIR.defaultBlockState()
        };

        for (int n = 0; n < 120; n++) {
            Scene scene = new Scene();
            BlockPos center = new BlockPos(0, 20, 0);
            if (random.nextInt(3) == 0) {
                Direction.Axis axis = random.nextBoolean() ? Direction.Axis.X : Direction.Axis.Z;
                frame(scene, center, axis, 2 + random.nextInt(3), 3 + random.nextInt(3), random.nextBoolean());
            }

            for (Direction direction : Direction.values()) {
                if (random.nextInt(3) == 0) {
                    scene.put(center.relative(direction), neighbours[random.nextInt(neighbours.length)]);
                }
            }

            if (random.nextInt(8) == 0) {
                scene.put(center, Blocks.STONE.defaultBlockState());
            }

            scene.write("firescene");
            // The cells above the bottom row of a frame have nothing under them, which is where
            // isPortal rather than canSurvive decides.
            for (BlockPos at : new BlockPos[] {center, center.above(), center.above(2)}) {
                for (boolean portalDimension : new boolean[] {true, false}) {
                    FakeLevel level = FakeLevel.of(scene, portalDimension ? Level.OVERWORLD : Level.END);
                    for (Direction facing : Direction.Plane.HORIZONTAL) {
                        boolean placeable = BaseFireBlock.canBePlacedAt(level, at, facing);
                        int state = Block.getId(BaseFireBlock.getState(scene, at));
                        out.println("fire " + pos(at) + " " + facing.getName() + " " + (portalDimension ? 1 : 0)
                            + " " + (placeable ? 1 : 0) + " " + state);
                    }
                }
            }
        }
    }

    // ---------------------------------------------------------------- PortalForcer

    /**
     * createPortal over terrain with a floor, holes, lava lakes, pillars and overhangs, plus empty space
     * for the platform. Each column is written as runs, since the scenes are forty one blocks square and
     * mostly solid.
     */
    private static void forcer(Random random) {
        for (int n = 0; n < 40; n++) {
            Scene scene = new Scene();
            boolean empty = n % 8 == 7;
            int floor = 20 + random.nextInt(60);
            int ceiling = random.nextInt(3) == 0 ? floor + 4 + random.nextInt(8) : 200;
            int roughness = random.nextInt(4);

            if (!empty) {
                for (int x = -21; x <= 21; x++) {
                    for (int z = -21; z <= 21; z++) {
                        int top = floor + (roughness == 0 ? 0 : random.nextInt(roughness * 2 + 1) - roughness);
                        boolean hole = random.nextInt(40) == 0;
                        for (int y = 0; y <= top; y++) {
                            if (hole && y > top - 6) {
                                continue;
                            }

                            scene.put(new BlockPos(x, y, z), y == 0 ? Blocks.BEDROCK.defaultBlockState()
                                : Blocks.NETHERRACK.defaultBlockState());
                        }

                        if (ceiling < 200) {
                            for (int y = ceiling; y < 128; y++) {
                                scene.put(new BlockPos(x, y, z), Blocks.NETHERRACK.defaultBlockState());
                            }
                        }
                    }
                }

                int lakes = random.nextInt(3);
                for (int l = 0; l < lakes; l++) {
                    int cx = random.nextInt(30) - 15, cz = random.nextInt(30) - 15, r = 2 + random.nextInt(6);
                    BlockState fluid = random.nextBoolean() ? Blocks.LAVA.defaultBlockState() : Blocks.WATER.defaultBlockState();
                    for (int x = cx - r; x <= cx + r; x++) {
                        for (int z = cz - r; z <= cz + r; z++) {
                            scene.put(new BlockPos(x, floor, z), fluid);
                        }
                    }
                }

                int pillars = random.nextInt(12);
                for (int p = 0; p < pillars; p++) {
                    int px = random.nextInt(36) - 18, pz = random.nextInt(36) - 18, h = 1 + random.nextInt(6);
                    for (int y = floor + 1; y <= floor + h; y++) {
                        scene.put(new BlockPos(px, y, pz), Blocks.BASALT.defaultBlockState());
                    }
                }

                int dressing = random.nextInt(20);
                for (int d = 0; d < dressing; d++) {
                    int dx = random.nextInt(40) - 20, dz = random.nextInt(40) - 20;
                    BlockState state = switch (random.nextInt(3)) {
                        case 0 -> Blocks.SHORT_GRASS.defaultBlockState();
                        case 1 -> Blocks.SNOW.defaultBlockState();
                        default -> Blocks.FIRE.defaultBlockState();
                    };
                    scene.put(new BlockPos(dx, scene.top(dx, dz) + 1, dz), state);
                }
            }

            scene.writeColumns("forcerscene", -21, 21);
            for (int q = 0; q < 2; q++) {
                Direction.Axis axis = q == 0 ? Direction.Axis.X : Direction.Axis.Z;
                BlockPos origin = new BlockPos(random.nextInt(9) - 4, random.nextInt(140), random.nextInt(9) - 4);
                FakeLevel level = FakeLevel.of(scene.copy(), Level.NETHER);
                Optional<BlockUtil.FoundRectangle> found = new PortalForcer(level).createPortal(origin, axis);
                StringBuilder line = new StringBuilder("create " + pos(origin) + " " + axis.getName() + " ");
                if (found.isEmpty()) {
                    line.append("none");
                } else {
                    BlockUtil.FoundRectangle rectangle = found.get();
                    line.append(pos(rectangle.minCorner)).append(' ').append(rectangle.axis1Size).append(' ')
                        .append(rectangle.axis2Size);
                }

                out.println(line);
                for (Map.Entry<BlockPos, BlockState> write : level.writes.entrySet()) {
                    out.println("wrote " + pos(write.getKey()) + " " + Block.getId(write.getValue()));
                }
            }
        }
    }

    // ---------------------------------------------------------------- getLargestRectangleAround

    private static void rectangles(Random random) {
        for (int n = 0; n < 200; n++) {
            Scene scene = new Scene();
            Direction.Axis axis = random.nextBoolean() ? Direction.Axis.X : Direction.Axis.Z;
            BlockState cell = Blocks.NETHER_PORTAL.defaultBlockState().setValue(NetherPortalBlock.AXIS, axis);
            int blobs = 1 + random.nextInt(4);
            for (int b = 0; b < blobs; b++) {
                int w = 1 + random.nextInt(8), h = 1 + random.nextInt(8);
                int sx = random.nextInt(8) - 4, sy = 20 + random.nextInt(8) - 4;
                for (int i = 0; i < w; i++) {
                    for (int j = 0; j < h; j++) {
                        scene.put(along(new BlockPos(sx, sy, 0), axis, i, j), cell);
                    }
                }
            }

            scene.write("rectscene");
            for (int q = 0; q < 4; q++) {
                BlockPos center = along(new BlockPos(0, 20, 0), axis, random.nextInt(9) - 4, random.nextInt(9) - 4);
                if (scene.get(center) != cell) {
                    continue;
                }

                BlockUtil.FoundRectangle found = BlockUtil.getLargestRectangleAround(center, axis, 21, Direction.Axis.Y, 21,
                    p -> scene.get(p) == cell);
                out.println("rect " + pos(center) + " " + axis.getName() + " " + pos(found.minCorner) + " "
                    + found.axis1Size + " " + found.axis2Size);
            }
        }
    }

    // ---------------------------------------------------------------- getRelativePosition

    private static void relativePositions(Random random) {
        for (int n = 0; n < 300; n++) {
            Direction.Axis axis = random.nextBoolean() ? Direction.Axis.X : Direction.Axis.Z;
            BlockPos min = new BlockPos(random.nextInt(200) - 100, random.nextInt(100), random.nextInt(200) - 100);
            BlockUtil.FoundRectangle rectangle = new BlockUtil.FoundRectangle(min, 1 + random.nextInt(21), 1 + random.nextInt(21));
            float width = random.nextInt(4) == 0 ? 0.6f : 0.2f + random.nextFloat() * 3f;
            float height = random.nextInt(4) == 0 ? 1.8f : 0.2f + random.nextFloat() * 4f;
            Vec3 position = new Vec3(min.getX() - 2 + random.nextDouble() * 26, min.getY() - 2 + random.nextDouble() * 26,
                min.getZ() - 2 + random.nextDouble() * 26);
            Vec3 relative = PortalShape.getRelativePosition(rectangle, axis, position, EntityDimensions.scalable(width, height));
            out.println("relpos " + pos(min) + " " + rectangle.axis1Size + " " + rectangle.axis2Size + " " + axis.getName()
                + " " + position.x + " " + position.y + " " + position.z + " " + width + " " + height
                + " " + relative.x + " " + relative.y + " " + relative.z);
        }
    }

    // ---------------------------------------------------------------- findCollisionFreePosition

    private static void freePositions(Random random) {
        BlockState[] solids = {
            Blocks.STONE.defaultBlockState(), Blocks.OBSIDIAN.defaultBlockState(), Blocks.STONE_SLAB.defaultBlockState(),
            Blocks.STONE_SLAB.defaultBlockState().setValue(SlabBlock.TYPE, SlabType.TOP), Blocks.OAK_FENCE.defaultBlockState(),
            Blocks.SNOW.defaultBlockState(), Blocks.OAK_STAIRS.defaultBlockState(), Blocks.NETHER_PORTAL.defaultBlockState()
        };

        for (int n = 0; n < 150; n++) {
            Scene scene = new Scene();
            int blocks = random.nextInt(20);
            for (int b = 0; b < blocks; b++) {
                scene.put(new BlockPos(random.nextInt(5) - 2, 20 + random.nextInt(5) - 2, random.nextInt(5) - 2),
                    solids[random.nextInt(solids.length)]);
            }

            scene.write("freescene");
            FakeLevel level = FakeLevel.of(scene, Level.NETHER);
            for (int q = 0; q < 3; q++) {
                Vec3 bottom = new Vec3(random.nextDouble() * 3 - 1.5, 19 + random.nextDouble() * 3, random.nextDouble() * 3 - 1.5);
                float width = random.nextInt(3) == 0 ? 0.6f : 0.2f + random.nextFloat() * 1.6f;
                float height = random.nextInt(3) == 0 ? 1.8f : 0.2f + random.nextFloat() * 2.5f;
                Vec3 free = PortalShape.findCollisionFreePosition(bottom, level, null, EntityDimensions.scalable(width, height));
                out.println("free " + bottom.x + " " + bottom.y + " " + bottom.z + " " + width + " " + height + " "
                    + free.x + " " + free.y + " " + free.z);
            }
        }
    }

    // ---------------------------------------------------------------- the end portal frame pattern

    private static void patterns(Random random) {
        BlockPattern pattern = EndPortalFrameBlock.getOrCreatePortalShape();
        for (int n = 0; n < 120; n++) {
            Scene scene = new Scene();
            BlockPos interior = new BlockPos(0, 30, 0);
            int missing = random.nextInt(3) == 0 ? random.nextInt(12) : -1;
            int turned = random.nextInt(4) == 0 ? random.nextInt(12) : -1;
            int index = 0;
            for (int i = 0; i < 3; i++) {
                Object[][] ring = {
                    {interior.offset(i, 0, -1), Direction.SOUTH}, {interior.offset(i, 0, 3), Direction.NORTH},
                    {interior.offset(-1, 0, i), Direction.EAST}, {interior.offset(3, 0, i), Direction.WEST}
                };
                for (Object[] entry : ring) {
                    Direction facing = index == turned ? ((Direction) entry[1]).getClockWise() : (Direction) entry[1];
                    BlockState frame = Blocks.END_PORTAL_FRAME.defaultBlockState()
                        .setValue(EndPortalFrameBlock.FACING, facing)
                        .setValue(EndPortalFrameBlock.HAS_EYE, index != missing);
                    scene.put((BlockPos) entry[0], frame);
                    index++;
                }
            }

            if (random.nextInt(3) == 0) {
                scene.put(interior.offset(1, 0, 1), Blocks.STONE.defaultBlockState());
            }

            scene.write("patternscene");
            FakeLevel level = FakeLevel.of(scene, Level.OVERWORLD);
            for (int q = 0; q < 4; q++) {
                BlockPos click = interior.offset(random.nextInt(7) - 2, random.nextInt(3) - 1, random.nextInt(7) - 2);
                BlockPattern.BlockPatternMatch match = pattern.find(level, click);
                out.println("pattern " + pos(click) + " " + (match == null ? "none" : pos(match.getFrontTopLeft())));
            }
        }
    }

    // ---------------------------------------------------------------- plumbing

    private static String pos(BlockPos pos) {
        return pos.getX() + " " + pos.getY() + " " + pos.getZ();
    }

    private static Field field(Class<?> type, String name) throws NoSuchFieldException {
        Field field = type.getDeclaredField(name);
        field.setAccessible(true);
        return field;
    }

    private static void bindTags() {
        MultiPackResourceManager resources = new MultiPackResourceManager(
                PackType.SERVER_DATA, List.of(ServerPacksSource.createVanillaPackSource().fullResources()));

        TagLoader.loadTagsForExistingRegistries(
                        resources, RegistryAccess.fromRegistryOfRegistries(BuiltInRegistries.REGISTRY))
                .forEach(Registry.PendingTags::apply);
    }

    /** A sparse block map with air everywhere else, which is all PortalShape asks of a level. */
    private static final class Scene implements BlockGetter {
        final Map<BlockPos, BlockState> blocks = new HashMap<>();

        void put(BlockPos pos, BlockState state) {
            if (state.isAir()) {
                this.blocks.remove(pos.immutable());
            } else {
                this.blocks.put(pos.immutable(), state);
            }
        }

        BlockState get(BlockPos pos) {
            return this.blocks.getOrDefault(pos, Blocks.AIR.defaultBlockState());
        }

        int top(int x, int z) {
            for (int y = MIN_Y + HEIGHT - 1; y >= MIN_Y; y--) {
                if (!this.get(new BlockPos(x, y, z)).isAir()) {
                    return y;
                }
            }

            return MIN_Y;
        }

        Scene copy() {
            Scene copy = new Scene();
            copy.blocks.putAll(this.blocks);
            return copy;
        }

        void write(String kind) {
            out.println(kind + " " + this.blocks.size());
            for (Map.Entry<BlockPos, BlockState> entry : this.blocks.entrySet()) {
                out.println("b " + pos(entry.getKey()) + " " + Block.getId(entry.getValue()));
            }
        }

        /** Every column of the square as runs of one state from the bottom, air runs included. */
        void writeColumns(String kind, int from, int to) {
            out.println(kind + " " + from + " " + to);
            for (int x = from; x <= to; x++) {
                for (int z = from; z <= to; z++) {
                    StringBuilder line = new StringBuilder("c " + x + " " + z);
                    int run = 0;
                    int current = -1;
                    for (int y = MIN_Y; y < MIN_Y + HEIGHT; y++) {
                        int id = Block.getId(this.get(new BlockPos(x, y, z)));
                        if (id != current && run > 0) {
                            line.append(' ').append(current).append(' ').append(run);
                            run = 0;
                        }

                        current = id;
                        run++;
                    }

                    line.append(' ').append(current).append(' ').append(run);
                    out.println(line);
                }
            }
        }

        @Override
        public BlockState getBlockState(BlockPos pos) {
            return this.get(pos);
        }

        @Override
        public FluidState getFluidState(BlockPos pos) {
            return this.get(pos).getFluidState();
        }

        @Override
        public @Nullable BlockEntity getBlockEntity(BlockPos pos) {
            return null;
        }

        @Override
        public int getHeight() {
            return HEIGHT;
        }

        @Override
        public int getMinY() {
            return MIN_Y;
        }
    }

    /**
     * A ServerLevel with no constructor run behind it. Only what the portal code reads is answered;
     * reaching for anything else fails on a null field, which is loud.
     */
    public static class FakeLevel extends ServerLevel {
        Scene scene;
        ResourceKey<Level> key;
        WorldBorder border;
        Map<BlockPos, BlockState> writes;

        @SuppressWarnings("unused")
        private FakeLevel() {
            super(null, null, null, null, null, null, false, 0L, null, false);
            throw new AssertionError();
        }

        static FakeLevel of(Scene scene, ResourceKey<Level> key) {
            try {
                Field theUnsafe = sun.misc.Unsafe.class.getDeclaredField("theUnsafe");
                theUnsafe.setAccessible(true);
                sun.misc.Unsafe unsafe = (sun.misc.Unsafe) theUnsafe.get(null);
                FakeLevel level = (FakeLevel) unsafe.allocateInstance(FakeLevel.class);
                level.scene = scene;
                level.key = key;
                level.border = new WorldBorder();
                level.writes = new java.util.LinkedHashMap<>();
                return level;
            } catch (ReflectiveOperationException e) {
                throw new RuntimeException(e);
            }
        }

        @Override
        public BlockState getBlockState(BlockPos pos) {
            return this.scene.get(pos);
        }

        @Override
        public FluidState getFluidState(BlockPos pos) {
            return this.scene.get(pos).getFluidState();
        }

        @Override
        public boolean setBlock(BlockPos pos, BlockState state, int flags, int updateLimit) {
            this.scene.put(pos, state);
            this.writes.put(pos.immutable(), state);
            return true;
        }

        @Override
        public int getHeight(Heightmap.Types type, int x, int z) {
            for (int y = MIN_Y + HEIGHT - 1; y >= MIN_Y; y--) {
                if (type.isOpaque().test(this.scene.get(new BlockPos(x, y, z)))) {
                    return y + 1;
                }
            }

            return MIN_Y;
        }

        @Override
        public WorldBorder getWorldBorder() {
            return this.border;
        }

        @Override
        public int getLogicalHeight() {
            return LOGICAL_HEIGHT;
        }

        @Override
        public int getHeight() {
            return HEIGHT;
        }

        @Override
        public int getMinY() {
            return MIN_Y;
        }

        @Override
        public ResourceKey<Level> dimension() {
            return this.key;
        }

        @Override
        public boolean hasChunk(int x, int z) {
            return true;
        }

        @Override
        public BlockGetter getChunkForCollisions(int x, int z) {
            return this.scene;
        }
    }
}
