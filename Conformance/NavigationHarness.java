import java.io.DataOutputStream;
import java.io.OutputStream;
import java.lang.reflect.Field;
import java.nio.file.Files;
import java.nio.file.Path;
import java.util.ArrayList;
import java.util.HashMap;
import java.util.List;
import java.util.Map;
import java.util.Set;
import java.util.zip.GZIPOutputStream;

import net.minecraft.SharedConstants;
import net.minecraft.core.BlockPos;
import net.minecraft.server.Bootstrap;
import net.minecraft.server.level.ServerLevel;
import net.minecraft.world.entity.Entity;
import net.minecraft.world.entity.EntitySpawnReason;
import net.minecraft.world.entity.EntityType;
import net.minecraft.world.entity.Mob;
import net.minecraft.world.level.BlockGetter;
import net.minecraft.world.level.PathNavigationRegion;
import net.minecraft.world.level.block.Block;
import net.minecraft.world.level.block.Blocks;
import net.minecraft.world.level.block.entity.BlockEntity;
import net.minecraft.world.level.block.state.BlockState;
import net.minecraft.world.level.border.WorldBorder;
import net.minecraft.world.level.material.FluidState;
import net.minecraft.world.level.pathfinder.AmphibiousNodeEvaluator;
import net.minecraft.world.level.pathfinder.FlyNodeEvaluator;
import net.minecraft.world.level.pathfinder.Node;
import net.minecraft.world.level.pathfinder.NodeEvaluator;
import net.minecraft.world.level.pathfinder.PathFinder;
import net.minecraft.world.level.pathfinder.PathType;
import net.minecraft.world.level.pathfinder.SwimNodeEvaluator;
import net.minecraft.world.phys.AABB;
import net.minecraft.world.phys.shapes.VoxelShape;
import org.jspecify.annotations.Nullable;

/**
 * Commits the routes the real {@code PathFinder} finds through {@code SwimNodeEvaluator},
 * {@code FlyNodeEvaluator} and {@code AmphibiousNodeEvaluator} over built scenes, for
 * NavigationConformanceTest to replay against the port.
 * <p>
 * The search runs over a {@code PathNavigationRegion} subclass allocated without its constructor and
 * answering from the scene, and a real mob created on the stub {@code ServerLevel} SpawningHarness
 * builds, so the mob's own pathfinding maluses and box are vanilla's. Each scene also records the
 * mob's malus for every path type before the search, which pins the C# class constructors that set
 * them.
 * <p>
 * Block states are built inside the scene methods, after the bootstrap: a static field holding one
 * would initialise before {@code Bootstrap.bootStrap()} runs.
 */
public final class NavigationHarness {
    private static final int MIN_Y = -64;
    private static final int HEIGHT = 384;

    record Scene(String name, EntityType<?> entity, String evaluator, boolean breach, boolean canFloat,
                 double x, double y, double z, boolean inWater, boolean onGround,
                 BlockPos target, int reach, int maxNodes, float maxLength, Map<BlockPos, BlockState> blocks) { }

    public static void main(String[] args) throws Exception {
        if (args.length != 1) {
            System.err.println("Usage: NavigationHarness <output-file>");
            System.exit(1);
        }

        SharedConstants.tryDetectVersion();
        Bootstrap.bootStrap();
        SpawningHarness.registries = Harness.buildRegistryAccess();
        ServerLevel level = SpawningHarness.serverLevel();

        List<Scene> scenes = scenes();
        int found = 0;
        try (OutputStream raw = Files.newOutputStream(Path.of(args[0]));
             GZIPOutputStream zipped = new GZIPOutputStream(raw);
             DataOutputStream out = new DataOutputStream(zipped)) {
            out.writeBytes("MCNAV1");
            PathType[] types = PathType.values();
            out.writeInt(types.length);
            for (PathType type : types) {
                out.writeUTF(type.name());
            }

            out.writeInt(scenes.size());
            for (Scene scene : scenes) {
                Mob mob = (Mob) scene.entity.create(level, EntitySpawnReason.NATURAL);
                mob.setPos(scene.x, scene.y, scene.z);
                setField(Entity.class, mob, "wasTouchingWater", scene.inWater);
                setField(Entity.class, mob, "onGround", scene.onGround);

                out.writeUTF(scene.name);
                out.writeUTF(EntityType.getKey(scene.entity).toString());
                out.writeUTF(scene.evaluator);
                out.writeBoolean(scene.breach);
                out.writeBoolean(scene.canFloat);
                out.writeDouble(scene.x);
                out.writeDouble(scene.y);
                out.writeDouble(scene.z);
                out.writeBoolean(scene.inWater);
                out.writeBoolean(scene.onGround);
                out.writeInt(scene.target.getX());
                out.writeInt(scene.target.getY());
                out.writeInt(scene.target.getZ());
                out.writeInt(scene.reach);
                out.writeInt(scene.maxNodes);
                out.writeFloat(scene.maxLength);
                out.writeInt(scene.blocks.size());
                for (Map.Entry<BlockPos, BlockState> block : scene.blocks.entrySet()) {
                    out.writeInt(block.getKey().getX());
                    out.writeInt(block.getKey().getY());
                    out.writeInt(block.getKey().getZ());
                    out.writeInt(Block.BLOCK_STATE_REGISTRY.getId(block.getValue()));
                }

                for (PathType type : types) {
                    out.writeFloat(mob.getPathfindingMalus(type));
                }

                NodeEvaluator evaluator = switch (scene.evaluator) {
                    case "swim" -> {
                        SwimNodeEvaluator swim = new SwimNodeEvaluator(scene.breach);
                        swim.setCanPassDoors(false);
                        yield swim;
                    }
                    case "fly" -> new FlyNodeEvaluator();
                    case "amphibious" -> new AmphibiousNodeEvaluator(false);
                    default -> throw new IllegalArgumentException(scene.evaluator);
                };
                evaluator.setCanFloat(scene.canFloat);

                PathFinder finder = new PathFinder(evaluator, scene.maxNodes);
                net.minecraft.world.level.pathfinder.Path path =
                    finder.findPath(region(scene.blocks), mob, Set.of(scene.target), scene.maxLength, scene.reach, 1.0f);

                out.writeBoolean(path != null);
                if (path == null) {
                    continue;
                }

                found++;
                out.writeBoolean(path.canReach());
                out.writeFloat(path.getDistToTarget());
                out.writeInt(path.getNodeCount());
                for (int i = 0; i < path.getNodeCount(); i++) {
                    Node node = path.getNode(i);
                    out.writeInt(node.x);
                    out.writeInt(node.y);
                    out.writeInt(node.z);
                    out.writeUTF(node.type.name());
                    out.writeFloat(node.costMalus);
                    out.writeFloat(node.walkedDistance);
                }
            }
        }

        System.out.println("Wrote " + scenes.size() + " scenes, " + found + " with a path, to " + args[0]);
    }

    /** Fills a box of the scene with one state. */
    private static void fill(Map<BlockPos, BlockState> blocks, int x0, int y0, int z0, int x1, int y1, int z1, BlockState state) {
        for (int x = x0; x <= x1; x++) {
            for (int y = y0; y <= y1; y++) {
                for (int z = z0; z <= z1; z++) {
                    blocks.put(new BlockPos(x, y, z), state);
                }
            }
        }
    }

    /** A stone basin with water from y 1 to {@code top}, stone floor at y 0, over x and z 0 to {@code size}. */
    private static Map<BlockPos, BlockState> pool(int size, int top) {
        Map<BlockPos, BlockState> blocks = new HashMap<>();
        fill(blocks, -1, 0, -1, size + 1, 0, size + 1, Blocks.STONE.defaultBlockState());
        fill(blocks, -1, 1, -1, size + 1, top + 1, -1, Blocks.STONE.defaultBlockState());
        fill(blocks, -1, 1, size + 1, size + 1, top + 1, size + 1, Blocks.STONE.defaultBlockState());
        fill(blocks, -1, 1, -1, -1, top + 1, size + 1, Blocks.STONE.defaultBlockState());
        fill(blocks, size + 1, 1, -1, size + 1, top + 1, size + 1, Blocks.STONE.defaultBlockState());
        fill(blocks, 0, 1, 0, size, top, size, Blocks.WATER.defaultBlockState());
        return blocks;
    }

    /** A grass floor at y 0 over x and z -2 to {@code size}. */
    private static Map<BlockPos, BlockState> meadow(int size) {
        Map<BlockPos, BlockState> blocks = new HashMap<>();
        fill(blocks, -2, 0, -2, size, 0, size, Blocks.GRASS_BLOCK.defaultBlockState());
        return blocks;
    }

    private static List<Scene> scenes() {
        List<Scene> scenes = new ArrayList<>();
        EntityType<?> cod = net.minecraft.world.entity.EntityTypes.COD;
        EntityType<?> pufferfish = net.minecraft.world.entity.EntityTypes.PUFFERFISH;
        EntityType<?> parrot = net.minecraft.world.entity.EntityTypes.PARROT;
        EntityType<?> chicken = net.minecraft.world.entity.EntityTypes.CHICKEN;

        // Swimming.
        scenes.add(new Scene("open water", cod, "swim", false, false, 1.5, 2.0, 1.5, true, false,
            new BlockPos(9, 4, 8), 1, 400, 32.0f, pool(10, 5)));
        scenes.add(new Scene("open water, reach zero", pufferfish, "swim", false, false, 2.5, 1.0, 2.5, true, false,
            new BlockPos(7, 5, 2), 0, 400, 32.0f, pool(10, 5)));

        Map<BlockPos, BlockState> wall = pool(10, 5);
        fill(wall, 5, 1, 0, 5, 5, 8, Blocks.STONE.defaultBlockState());
        scenes.add(new Scene("round a wall", cod, "swim", false, false, 2.5, 2.0, 2.5, true, false,
            new BlockPos(8, 2, 2), 1, 400, 32.0f, wall));

        Map<BlockPos, BlockState> plants = pool(10, 4);
        fill(plants, 3, 1, 0, 3, 1, 10, Blocks.SEAGRASS.defaultBlockState());
        fill(plants, 6, 1, 2, 6, 3, 8, Blocks.KELP_PLANT.defaultBlockState());
        fill(plants, 4, 2, 4, 4, 2, 6, Blocks.OAK_FENCE.defaultBlockState().setValue(
            net.minecraft.world.level.block.FenceBlock.WATERLOGGED, true));
        scenes.add(new Scene("through plants and a waterlogged fence", cod, "swim", false, false, 1.5, 1.0, 5.5, true, false,
            new BlockPos(9, 1, 5), 1, 400, 32.0f, plants));

        Map<BlockPos, BlockState> tunnel = new HashMap<>();
        fill(tunnel, -1, -1, -1, 12, 3, 3, Blocks.STONE.defaultBlockState());
        fill(tunnel, 0, 1, 1, 11, 1, 1, Blocks.WATER.defaultBlockState());
        fill(tunnel, 6, 1, 1, 6, 2, 1, Blocks.WATER.defaultBlockState());
        scenes.add(new Scene("a one wide tunnel", cod, "swim", false, false, 0.5, 1.0, 1.5, true, false,
            new BlockPos(11, 1, 1), 1, 400, 32.0f, tunnel));

        scenes.add(new Scene("to the air above, no breaching", cod, "swim", false, false, 4.5, 2.0, 4.5, true, false,
            new BlockPos(8, 7, 8), 1, 400, 32.0f, pool(10, 4)));
        scenes.add(new Scene("to the air above, breaching", cod, "swim", true, false, 4.5, 2.0, 4.5, true, false,
            new BlockPos(8, 6, 8), 1, 400, 32.0f, pool(10, 4)));

        Map<BlockPos, BlockState> flowing = pool(8, 3);
        fill(flowing, 0, 3, 0, 8, 3, 8, Blocks.WATER.defaultBlockState().setValue(
            net.minecraft.world.level.block.LiquidBlock.LEVEL, 3));
        scenes.add(new Scene("a flowing top layer", cod, "swim", false, false, 1.5, 1.0, 1.5, true, false,
            new BlockPos(7, 3, 7), 1, 400, 32.0f, flowing));

        scenes.add(new Scene("unreachable, out of the water", cod, "swim", false, false, 1.5, 1.0, 1.5, true, false,
            new BlockPos(20, 1, 1), 1, 200, 32.0f, pool(6, 3)));

        Map<BlockPos, BlockState> pillar = pool(10, 9);
        fill(pillar, 5, 1, 3, 5, 9, 5, Blocks.STONE.defaultBlockState());
        scenes.add(new Scene("either side of a pillar", cod, "swim", false, false, 2.5, 5.0, 4.5, true, false,
            new BlockPos(8, 5, 4), 0, 400, 32.0f, pillar));

        Map<BlockPos, BlockState> slab = pool(10, 9);
        fill(slab, 3, 3, 0, 7, 7, 10, Blocks.STONE.defaultBlockState());
        scenes.add(new Scene("over or under a slab", cod, "swim", false, false, 1.5, 5.0, 5.5, true, false,
            new BlockPos(9, 5, 5), 0, 400, 32.0f, slab));

        // Flying.
        scenes.add(new Scene("over a meadow", parrot, "fly", false, true, 0.5, 1.0, 0.5, false, true,
            new BlockPos(9, 4, 7), 1, 600, 32.0f, meadow(12)));

        Map<BlockPos, BlockState> flyWall = meadow(12);
        fill(flyWall, 5, 1, -2, 5, 6, 12, Blocks.STONE.defaultBlockState());
        scenes.add(new Scene("over a wall", parrot, "fly", false, true, 1.5, 1.0, 5.5, false, true,
            new BlockPos(9, 1, 5), 1, 800, 32.0f, flyWall));

        Map<BlockPos, BlockState> hazards = meadow(12);
        fill(hazards, 3, 1, 0, 3, 1, 10, Blocks.OAK_FENCE.defaultBlockState());
        fill(hazards, 6, 1, 0, 6, 1, 10, Blocks.FIRE.defaultBlockState());
        fill(hazards, 8, 0, 0, 8, 0, 10, Blocks.LAVA.defaultBlockState());
        fill(hazards, 10, 1, 4, 10, 3, 6, Blocks.OAK_LEAVES.defaultBlockState()
            .setValue(net.minecraft.world.level.block.LeavesBlock.PERSISTENT, true));
        scenes.add(new Scene("over a fence, fire, lava and leaves", parrot, "fly", false, true, 0.5, 1.0, 5.5, false, true,
            new BlockPos(11, 1, 5), 1, 800, 32.0f, hazards));

        Map<BlockPos, BlockState> perch = meadow(10);
        fill(perch, 0, 1, 0, 0, 1, 0, Blocks.OAK_FENCE.defaultBlockState());
        scenes.add(new Scene("taking off from a fence", parrot, "fly", false, true, 0.5, 1.5, 0.5, false, true,
            new BlockPos(6, 3, 6), 1, 600, 32.0f, perch));

        Map<BlockPos, BlockState> post = meadow(12);
        fill(post, 5, 1, 4, 5, 9, 6, Blocks.STONE.defaultBlockState());
        scenes.add(new Scene("either side of a post", parrot, "fly", false, true, 2.5, 4.0, 5.5, false, false,
            new BlockPos(8, 4, 5), 0, 800, 32.0f, post));

        Map<BlockPos, BlockState> lake = pool(10, 2);
        scenes.add(new Scene("out of the water", parrot, "fly", false, true, 3.5, 1.2, 3.5, true, false,
            new BlockPos(9, 5, 9), 1, 600, 32.0f, lake));

        Map<BlockPos, BlockState> ceiling = meadow(10);
        fill(ceiling, -2, 4, -2, 10, 4, 10, Blocks.STONE.defaultBlockState());
        fill(ceiling, 4, 1, -2, 4, 2, 6, Blocks.STONE.defaultBlockState());
        scenes.add(new Scene("under a ceiling", parrot, "fly", false, true, 0.5, 1.0, 0.5, false, true,
            new BlockPos(8, 3, 2), 1, 600, 32.0f, ceiling));

        // Amphibious.
        Map<BlockPos, BlockState> shore = meadow(14);
        fill(shore, 4, -2, -2, 9, 0, 14, Blocks.STONE.defaultBlockState());
        fill(shore, 5, -1, -2, 8, 0, 14, Blocks.WATER.defaultBlockState());
        scenes.add(new Scene("across a channel", chicken, "amphibious", false, false, 1.5, 1.0, 5.5, false, true,
            new BlockPos(12, 1, 5), 1, 800, 32.0f, shore));
        scenes.add(new Scene("down into the channel", chicken, "amphibious", false, false, 1.5, 1.0, 5.5, false, true,
            new BlockPos(6, -1, 9), 1, 800, 32.0f, shore));
        scenes.add(new Scene("out of the channel", chicken, "amphibious", false, false, 6.5, -1.0, 2.5, true, false,
            new BlockPos(1, 1, 2), 1, 800, 32.0f, shore));

        return scenes;
    }

    /** A region answering from the scene alone, everything else air, built without its constructor. */
    private static PathNavigationRegion region(Map<BlockPos, BlockState> blocks) throws ReflectiveOperationException {
        SceneRegion region = (SceneRegion) unsafe().allocateInstance(SceneRegion.class);
        region.scene = blocks;
        region.border = new WorldBorder();
        return region;
    }

    public static final class SceneRegion extends PathNavigationRegion {
        Map<BlockPos, BlockState> scene;
        WorldBorder border;

        private SceneRegion() {
            super(null, BlockPos.ZERO, BlockPos.ZERO);
        }

        @Override
        public BlockState getBlockState(BlockPos pos) {
            if (pos.getY() < MIN_Y || pos.getY() >= MIN_Y + HEIGHT) {
                return Blocks.AIR.defaultBlockState();
            }

            return scene.getOrDefault(pos.immutable(), Blocks.AIR.defaultBlockState());
        }

        @Override
        public FluidState getFluidState(BlockPos pos) {
            return getBlockState(pos).getFluidState();
        }

        @Override
        public int getMinY() {
            return MIN_Y;
        }

        @Override
        public int getHeight() {
            return HEIGHT;
        }

        @Override
        public BlockGetter getChunkForCollisions(int chunkX, int chunkZ) {
            return this;
        }

        @Override
        public WorldBorder getWorldBorder() {
            return border;
        }

        @Override
        public @Nullable BlockEntity getBlockEntity(BlockPos pos) {
            return null;
        }

        @Override
        public List<VoxelShape> getEntityCollisions(@Nullable Entity source, AABB testArea) {
            return List.of();
        }
    }

    private static void setField(Class<?> type, Object on, String name, Object value) throws ReflectiveOperationException {
        Field field = type.getDeclaredField(name);
        field.setAccessible(true);
        field.set(on, value);
    }

    private static sun.misc.Unsafe unsafe() throws ReflectiveOperationException {
        Field field = sun.misc.Unsafe.class.getDeclaredField("theUnsafe");
        field.setAccessible(true);
        return (sun.misc.Unsafe) field.get(null);
    }
}
