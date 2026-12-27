import java.io.FileOutputStream;
import java.io.OutputStreamWriter;
import java.io.PrintWriter;
import java.lang.reflect.Field;
import java.lang.reflect.Method;
import java.nio.charset.StandardCharsets;
import java.util.ArrayList;
import java.util.HashMap;
import java.util.List;
import java.util.Map;
import java.util.function.Predicate;
import java.util.zip.GZIPOutputStream;
import net.minecraft.SharedConstants;
import net.minecraft.core.BlockPos;
import net.minecraft.core.Holder;
import net.minecraft.core.Registry;
import net.minecraft.core.RegistryAccess;
import net.minecraft.core.registries.BuiltInRegistries;
import net.minecraft.network.syncher.EntityDataAccessor;
import net.minecraft.network.syncher.EntityDataSerializers;
import net.minecraft.server.Bootstrap;
import net.minecraft.server.level.ServerLevel;
import net.minecraft.server.level.ServerPlayer;
import net.minecraft.server.packs.PackType;
import net.minecraft.server.packs.repository.ServerPacksSource;
import net.minecraft.server.packs.resources.MultiPackResourceManager;
import net.minecraft.sounds.SoundEvent;
import net.minecraft.sounds.SoundSource;
import net.minecraft.tags.TagLoader;
import net.minecraft.util.RandomSource;
import net.minecraft.world.entity.Entity;
import net.minecraft.world.entity.EntityTypes;
import net.minecraft.world.entity.EquipmentSlot;
import net.minecraft.world.entity.LivingEntity;
import net.minecraft.world.entity.Mob;
import net.minecraft.world.entity.ai.goal.LeapAtTargetGoal;
import net.minecraft.world.entity.ai.navigation.WallClimberNavigation;
import net.minecraft.world.entity.monster.Enderman;
import net.minecraft.world.entity.monster.cubemob.AbstractCubeMob;
import net.minecraft.world.entity.monster.cubemob.MagmaCube;
import net.minecraft.world.entity.monster.cubemob.Slime;
import net.minecraft.world.entity.monster.spider.CaveSpider;
import net.minecraft.world.entity.monster.spider.Spider;
import net.minecraft.world.item.ItemStack;
import net.minecraft.world.item.Items;
import net.minecraft.world.level.BlockGetter;
import net.minecraft.world.level.block.Blocks;
import net.minecraft.world.level.block.entity.BlockEntity;
import net.minecraft.world.level.block.state.BlockState;
import net.minecraft.world.level.border.WorldBorder;
import net.minecraft.world.level.gameevent.GameEvent;
import net.minecraft.world.level.material.FluidState;
import net.minecraft.world.phys.AABB;
import net.minecraft.world.phys.Vec3;
import net.minecraft.world.scores.Scoreboard;

/**
 * Drives the real Spider, CaveSpider, Slime, MagmaCube and Enderman classes over a built scene and
 * writes what they did, for ManagedServer.Testing/Monsters/HostileConformanceTest.cs.
 * <p>
 * The level is a ServerLevel allocated without a constructor that answers block, fluid and collision
 * reads from a map of positions and swallows everything else (sounds, game events, entity events,
 * new entities, which it records). Entities are constructed for real against it, so their synched
 * data, attributes, goals and controls exist; the goals are cleared where a section wants one rule on
 * its own, and each entity's random is replaced with a seeded LegacyRandomSource so both sides draw
 * the same sequence.
 * <p>
 * Not pinned: anything that needs a player or a server (targeting, natural spawning), fluids in motion,
 * and light: the scene has none, so nothing here reads brightness.
 * <p>
 * Line format, one record per line, every double as its raw bits in hex so nothing is lost to printing:
 *   META class field id serializer
 *   CLIMB scene tick x y z vx vy vz climbing horizontalCollision
 *   LEAP case dx dz vx vy vz => vx vy vz
 *   NAV case kind tx ty tz x y z => wanted|none x y z remembered
 *   CUBE scene tick x y z vx vy vz yaw onGround
 *   SPLIT case kind size seed child x y z yaw childSize, or none
 *   TP random|towards seed ok x y z [target x y z]
 *   STARE case x y z yaw pitch result
 *   GAZE item...
 *   TAKE case x y z seed block|none x,y,z
 *   LEAVE case x y z seed block placed|kept x,y,z|state
 */
public class HostileMobHarness {
    static final Map<BlockPos, BlockState> scene = new HashMap<>();
    static final List<Entity> added = new ArrayList<>();
    static final List<Entity> present = new ArrayList<>();
    static final Map<BlockPos, BlockState> written = new HashMap<>();
    static final Map<Long, net.minecraft.world.level.chunk.LevelChunk> chunks = new HashMap<>();
    static RegistryAccess REGISTRIES;
    static net.minecraft.world.level.chunk.PalettedContainerFactory PALETTES;
    static PrintWriter out;

    public static class Level extends ServerLevel {
        Level() {
            super(null, null, null, null, null, null, false, 0L, null, false);
        }

        @Override
        public BlockState getBlockState(BlockPos pos) {
            return scene.getOrDefault(pos, Blocks.AIR.defaultBlockState());
        }

        @Override
        public FluidState getFluidState(BlockPos pos) {
            return getBlockState(pos).getFluidState();
        }

        @Override
        public BlockEntity getBlockEntity(BlockPos pos) {
            return null;
        }

        @Override
        public BlockGetter getChunkForCollisions(int x, int z) {
            return this;
        }

        @Override
        public net.minecraft.server.MinecraftServer getServer() {
            return SERVER;
        }

        @Override
        public RegistryAccess registryAccess() {
            return REGISTRIES;
        }

        @Override
        public net.minecraft.world.level.chunk.PalettedContainerFactory palettedContainerFactory() {
            return PALETTES;
        }

        /** A chunk holding the scene's blocks, for the section scans (fluids, liquid in a box). */
        @Override
        public net.minecraft.world.level.chunk.ChunkAccess getChunk(int x, int z,
                net.minecraft.world.level.chunk.status.ChunkStatus status, boolean required) {
            return chunks.computeIfAbsent(net.minecraft.world.level.ChunkPos.pack(x, z), key -> {
                net.minecraft.world.level.chunk.LevelChunk chunk = new net.minecraft.world.level.chunk.LevelChunk(
                        this, new net.minecraft.world.level.ChunkPos(x, z));
                for (Map.Entry<BlockPos, BlockState> entry : scene.entrySet()) {
                    BlockPos pos = entry.getKey();
                    if (pos.getX() >> 4 == x && pos.getZ() >> 4 == z) {
                        chunk.getSection(chunk.getSectionIndex(pos.getY()))
                                .setBlockState(pos.getX() & 15, pos.getY() & 15, pos.getZ() & 15, entry.getValue());
                    }
                }

                return chunk;
            });
        }

        /** No weather, as there is none on the other side either. */
        @Override
        public boolean isRainingAt(BlockPos pos) {
            return false;
        }

        @Override
        public net.minecraft.world.damagesource.DamageSources damageSources() {
            return DAMAGE_SOURCES;
        }

        @Override
        public net.minecraft.world.flag.FeatureFlagSet enabledFeatures() {
            return net.minecraft.world.flag.FeatureFlags.DEFAULT_FLAGS;
        }

        @Override
        public net.minecraft.world.Difficulty getDifficulty() {
            return net.minecraft.world.Difficulty.NORMAL;
        }

        @Override
        public boolean hasChunk(int x, int z) {
            return true;
        }

        /** Every scene is dark: brightness is not what this pins. */
        @Override
        public int getMaxLocalRawBrightness(BlockPos pos) {
            return 0;
        }

        @Override
        public float getLightLevelDependentMagicValue(BlockPos pos) {
            return 0.0f;
        }

        @Override
        public WorldBorder getWorldBorder() {
            return BORDER;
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
        public int getNextEntityId() {
            return 0;
        }

        @Override
        public List<Entity> getEntities(Entity except, AABB box, Predicate<? super Entity> selector) {
            List<Entity> found = new ArrayList<>();
            for (Entity entity : present) {
                if (entity != except && entity.getBoundingBox().intersects(box) && (selector == null || selector.test(entity))) {
                    found.add(entity);
                }
            }

            return found;
        }

        @Override
        public <T extends Entity> void getEntities(net.minecraft.world.level.entity.EntityTypeTest<Entity, T> type, AABB box,
                                                   Predicate<? super T> selector, List<? super T> output, int maxResults) {
        }

        @Override
        public List<ServerPlayer> players() {
            return List.of();
        }

        @Override
        public net.minecraft.server.ServerScoreboard getScoreboard() {
            return SCOREBOARD;
        }

        @Override
        public void broadcastEntityEvent(Entity entity, byte event) {
        }

        @Override
        public void levelEvent(Entity source, int type, BlockPos pos, int data) {
        }

        @Override
        public void gameEvent(Holder<GameEvent> event, Vec3 position, GameEvent.Context context) {
        }

        @Override
        public void playSound(Entity except, double x, double y, double z, SoundEvent sound, SoundSource source,
                              float volume, float pitch) {
        }

        @Override
        public void playSound(Entity except, double x, double y, double z, Holder<SoundEvent> sound,
                              SoundSource source, float volume, float pitch) {
        }

        @Override
        public boolean addFreshEntity(Entity entity) {
            added.add(entity);
            return true;
        }

        @Override
        public boolean setBlock(BlockPos pos, BlockState state, int flags, int recursionLeft) {
            written.put(pos, state);
            scene.put(pos, state);
            chunks.clear();
            return true;
        }
    }

    static final WorldBorder BORDER = new WorldBorder();
    static net.minecraft.server.ServerScoreboard SCOREBOARD;
    static net.minecraft.server.MinecraftServer SERVER;
    static net.minecraft.world.damagesource.DamageSources DAMAGE_SOURCES;
    static Level level;

    /**
     * The cubes with baseTick taken out. What it does for a mob on dry ground is the ambient sound roll,
     * a nextInt(1000) every tick off the mob's own random, and no mob here rolls it.
     */
    public static class QuietSlime extends Slime {
        QuietSlime() {
            super(EntityTypes.SLIME, level);
        }

        @Override
        public void baseTick() {
        }
    }

    public static class QuietMagmaCube extends MagmaCube {
        QuietMagmaCube() {
            super(EntityTypes.MAGMA_CUBE, level);
        }

        @Override
        public void baseTick() {
        }
    }

    public static void main(String[] args) throws Exception {
        SharedConstants.tryDetectVersion();
        Bootstrap.bootStrap();
        MultiPackResourceManager resources = new MultiPackResourceManager(PackType.SERVER_DATA,
                List.of(ServerPacksSource.createVanillaPackSource().fullResources()));
        TagLoader.loadTagsForExistingRegistries(resources, RegistryAccess.fromRegistryOfRegistries(BuiltInRegistries.REGISTRY))
                .forEach(Registry.PendingTags::apply);

        REGISTRIES = worldRegistries(resources);
        PALETTES = net.minecraft.world.level.chunk.PalettedContainerFactory.create(REGISTRIES);
        DAMAGE_SOURCES = new net.minecraft.world.damagesource.DamageSources(REGISTRIES);
        level = (Level) allocate(Level.class);
        SCOREBOARD = (net.minecraft.server.ServerScoreboard) allocate(net.minecraft.server.ServerScoreboard.class);
        set(Scoreboard.class, SCOREBOARD, "teamsByPlayer", new it.unimi.dsi.fastutil.objects.Object2ObjectOpenHashMap<>());
        SERVER = (net.minecraft.server.MinecraftServer) allocate(net.minecraft.server.dedicated.DedicatedServer.class);
        set(net.minecraft.server.MinecraftServer.class, SERVER, "debugSubscribers",
                new net.minecraft.util.debug.ServerDebugSubscribers(SERVER));

        try (PrintWriter writer = new PrintWriter(new OutputStreamWriter(
                new GZIPOutputStream(new FileOutputStream(args[0])), StandardCharsets.UTF_8))) {
            out = writer;
            meta();
            climb();
            leap();
            nav();
            cube();
            split();
            teleport();
            stare();
            take();
            leave();
        }
    }

    /** The static registries and the datapack ones (damage types among them), as the server loads them. */
    static RegistryAccess worldRegistries(MultiPackResourceManager resources) {
        List<net.minecraft.core.HolderLookup.RegistryLookup<?>> lookups = new ArrayList<>();
        List<Registry<?>> all = new ArrayList<>();
        net.minecraft.server.RegistryLayer.createRegistryAccess().compositeAccess().registries().forEach(entry -> {
            all.add(entry.value());
            lookups.add((net.minecraft.core.HolderLookup.RegistryLookup<?>) entry.value());
        });

        RegistryAccess.Frozen world = net.minecraft.resources.RegistryDataLoader.load(resources, lookups,
                net.minecraft.resources.RegistryDataLoader.WORLD_REGISTRIES, Runnable::run).join();
        world.registries().forEach(entry -> all.add(entry.value()));
        return new RegistryAccess.ImmutableRegistryAccess(all).freeze();
    }

    static void meta() throws Exception {
        accessor(Spider.class, "DATA_FLAGS_ID");
        accessor(Enderman.class, "DATA_CARRY_STATE");
        accessor(Enderman.class, "DATA_CREEPY");
        accessor(Enderman.class, "DATA_STARED_AT");
        accessor(AbstractCubeMob.class, "ID_SIZE");
    }

    static void accessor(Class<?> owner, String name) throws Exception {
        Field field = owner.getDeclaredField(name);
        field.setAccessible(true);
        EntityDataAccessor<?> accessor = (EntityDataAccessor<?>) field.get(null);
        out.println("META " + owner.getSimpleName() + " " + name + " " + accessor.id() + " "
                + EntityDataSerializers.getSerializedId(accessor.serializer()));
    }

    /** A floor at y -1 and a wall three high at x 3, from z -2 to 2, plus whatever a scene adds. */
    static void wallScene() {
        scene.clear();
        chunks.clear();
        for (int x = -4; x <= 8; x++) {
            for (int z = -4; z <= 4; z++) {
                scene.put(new BlockPos(x, -1, z), Blocks.STONE.defaultBlockState());
            }
        }

        for (int y = 0; y < 3; y++) {
            for (int z = -2; z <= 2; z++) {
                scene.put(new BlockPos(3, y, z), Blocks.STONE.defaultBlockState());
            }
        }
    }

    /**
     * A spider with no goals walks east at a point past the wall: each tick the move control is aimed
     * there, the entity steps, and the climbing flag is set after the move as Spider.tick does.
     */
    static void climb() throws Exception {
        for (String kind : new String[]{"spider", "cave_spider"}) {
            for (double startZ : new double[]{0.5, 0.0, 1.7}) {
                wallScene();
                Spider spider = kind.equals("spider") ? new Spider(EntityTypes.SPIDER, level) : new CaveSpider(EntityTypes.CAVE_SPIDER, level);
                prepare(spider, 0.5, 0.0, startZ, -90.0f, 1L);
                String name = kind + "_" + startZ;

                for (int tick = 0; tick < 60; tick++) {
                    spider.getMoveControl().setWantedPosition(6.5, 3.0, startZ, 1.0);
                    step(spider);
                    spider.setClimbing(spider.horizontalCollision);
                    out.println("CLIMB " + name + " " + tick + " " + vec(spider.position()) + " " + vec(spider.getDeltaMovement())
                            + " " + spider.isClimbing() + " " + spider.horizontalCollision);
                }
            }
        }
    }

    /**
     * LeapAtTargetGoal.start from a spider at the origin moving at a given velocity, towards targets
     * around it, the tiny offsets included.
     */
    static void leap() throws Exception {
        wallScene();
        double[][] offsets = {{3, 0}, {2, 2}, {-1.5, 2.7}, {0.0001, 0}, {0, 0}, {2e-4, -1e-4}, {-3.9, -0.3}};
        double[][] velocities = {{0, 0, 0}, {0.1, -0.08, 0.05}, {-0.3, 0.2, 0.0}};
        int index = 0;
        for (double[] offset : offsets) {
            for (double[] velocity : velocities) {
                Spider spider = new Spider(EntityTypes.SPIDER, level);
                prepare(spider, 0.25, 0.0, -0.75, 0.0f, 1L);
                spider.setDeltaMovement(velocity[0], velocity[1], velocity[2]);
                Spider target = new Spider(EntityTypes.SPIDER, level);
                target.snapTo(0.25 + offset[0], 0.0, -0.75 + offset[1], 0.0f, 0.0f);

                LeapAtTargetGoal goal = new LeapAtTargetGoal(spider, 0.4f);
                set(LeapAtTargetGoal.class, goal, "target", target);
                goal.start();
                out.println("LEAP " + index++ + " " + bits(offset[0]) + " " + bits(offset[1]) + " " + bits(velocity[0]) + " "
                        + bits(velocity[1]) + " " + bits(velocity[2]) + " " + vec(spider.getDeltaMovement()));
            }
        }
    }

    /**
     * WallClimberNavigation.tick with no route and a remembered destination: where it aims the move
     * control, or that it forgot the destination. Spiders of both widths, at, beside, above and below.
     */
    static void nav() throws Exception {
        wallScene();
        BlockPos[] targets = {new BlockPos(2, 0, 0), new BlockPos(0, 0, 0), new BlockPos(5, 3, 1)};
        double[][] positions = {{0.5, 0, 0.5}, {2.5, 0, 0.5}, {2.5, 1.2, 0.5}, {2.9, 0, 0.1}, {5.5, 3.6, 1.5}, {5.2, 2.0, 1.5},
                {0.1, 0.0, 0.9}, {-3.0, 0.0, 2.0}};
        int index = 0;
        for (String kind : new String[]{"spider", "cave_spider"}) {
            for (BlockPos target : targets) {
                for (double[] position : positions) {
                    Spider spider = kind.equals("spider") ? new Spider(EntityTypes.SPIDER, level) : new CaveSpider(EntityTypes.CAVE_SPIDER, level);
                    prepare(spider, position[0], position[1], position[2], 0.0f, 1L);
                    WallClimberNavigation navigation = (WallClimberNavigation) spider.getNavigation();
                    set(WallClimberNavigation.class, navigation, "pathToPosition", target);
                    set(net.minecraft.world.entity.ai.navigation.PathNavigation.class, navigation, "speedModifier", 0.85);
                    navigation.tick();

                    net.minecraft.world.entity.ai.control.MoveControl control = spider.getMoveControl();
                    Object remembered = get(WallClimberNavigation.class, navigation, "pathToPosition");
                    out.println("NAV " + index++ + " " + kind + " " + target.getX() + " " + target.getY() + " " + target.getZ() + " "
                            + bits(position[0]) + " " + bits(position[1]) + " " + bits(position[2]) + " " + (control.hasWanted() ? "wanted" : "none") + " "
                            + bits(control.getWantedX()) + " " + bits(control.getWantedY()) + " " + bits(control.getWantedZ())
                            + " " + (remembered != null));
                }
            }
        }
    }

    /**
     * A slime or magma cube of a size with its own goals, on a floor with nothing to target, for 240
     * ticks: the real tick, so the landing draws are in the sequence the jump delays come from, less
     * baseTick (see QuietSlime).
     */
    static void cube() throws Exception {
        String[] kinds = {"slime", "slime", "slime", "magma_cube", "magma_cube"};
        int[] sizes = {1, 2, 4, 1, 3};
        for (int i = 0; i < kinds.length; i++) {
            floorScene();
            AbstractCubeMob cube = kinds[i].equals("slime") ? new QuietSlime() : new QuietMagmaCube();
            cube.setSize(sizes[i], true);
            set(Entity.class, cube, "random", RandomSource.create(7L + i));
            cube.setId(1);
            cube.snapTo(0.5, 0.0, 0.5, 0.0f, 0.0f);
            cube.setYHeadRot(0.0f);
            cube.setYBodyRot(0.0f);
            cube.setOnGround(true);
            set(AbstractCubeMob.class, cube, "wasOnGround", true);
            String name = kinds[i] + "_" + sizes[i];

            for (int tick = 0; tick < 240; tick++) {
                cube.setOldPosAndRot();
                cube.tickCount++;
                cube.tick();
                out.println("CUBE " + name + " " + tick + " " + vec(cube.position()) + " " + vec(cube.getDeltaMovement())
                        + " " + Integer.toHexString(Float.floatToRawIntBits(cube.getYRot())) + " " + cube.onGround());
            }
        }
    }

    /** A flat stone floor at y -1 forty blocks each way. */
    static void floorScene() {
        scene.clear();
        chunks.clear();
        for (int x = -40; x <= 40; x++) {
            for (int z = -40; z <= 40; z++) {
                scene.put(new BlockPos(x, -1, z), Blocks.STONE.defaultBlockState());
            }
        }
    }

    /** AbstractCubeMob.remove on a dead cube: each child's position, yaw and size. */
    static void split() throws Exception {
        floorScene();
        int index = 0;
        for (String kind : new String[]{"slime", "magma_cube"}) {
            for (int size : new int[]{2, 3, 4, 8}) {
                for (long seed = 1; seed <= 4; seed++) {
                    AbstractCubeMob cube = kind.equals("slime") ? new Slime(EntityTypes.SLIME, level) : new MagmaCube(EntityTypes.MAGMA_CUBE, level);
                    cube.setSize(size, true);
                    set(Entity.class, cube, "random", RandomSource.create(seed));
                    cube.setId(1);
                    cube.snapTo(1.3, 0.25, -2.7, 0.0f, 0.0f);
                    cube.setHealth(0.0f);
                    added.clear();
                    try {
                        cube.remove(Entity.RemovalReason.KILLED);
                    } catch (NullPointerException e) {
                        // The split is done by the time super.remove reaches the waypoint manager the stub
                        // has not got; anything else is a real failure.
                        if (java.util.Arrays.stream(e.getStackTrace()).noneMatch(frame -> frame.getMethodName().equals("onRemoval"))) {
                            throw e;
                        }
                    }

                    int child = 0;
                    for (Entity entity : added) {
                        AbstractCubeMob spawned = (AbstractCubeMob) entity;
                        out.println("SPLIT " + index + " " + kind + " " + size + " " + seed + " " + child++ + " " + vec(spawned.position())
                                + " " + Integer.toHexString(Float.floatToRawIntBits(spawned.getYRot())) + " " + spawned.getSize());
                    }

                    if (added.isEmpty()) {
                        out.println("SPLIT " + index + " " + kind + " " + size + " " + seed + " none");
                    }

                    index++;
                }
            }
        }
    }

    /**
     * Uneven ground for the teleports: a floor at y -1 with towers, a sunken pool of water, magma and
     * bedrock patches, an overhang and a ceiling over one corner.
     */
    static void roughScene() {
        scene.clear();
        chunks.clear();
        for (int x = -48; x <= 48; x++) {
            for (int z = -48; z <= 48; z++) {
                int h = Math.floorMod(x * 7 + z * 13, 11) == 0 ? 3 : 0;
                for (int y = -1; y < h; y++) {
                    scene.put(new BlockPos(x, y, z), Blocks.STONE.defaultBlockState());
                }

                if (x >= 4 && x <= 12 && z >= -6 && z <= 6) {
                    scene.put(new BlockPos(x, -1, z), Blocks.WATER.defaultBlockState());
                    scene.put(new BlockPos(x, -2, z), Blocks.STONE.defaultBlockState());
                }

                if (x <= -10 && x >= -20 && z >= 0 && z <= 10) {
                    scene.put(new BlockPos(x, -1, z), Blocks.MAGMA_BLOCK.defaultBlockState());
                }

                if (x >= 20 && z >= 20) {
                    scene.put(new BlockPos(x, -1, z), Blocks.BEDROCK.defaultBlockState());
                }

                if (x <= -25 && z <= -25) {
                    scene.put(new BlockPos(x, 2, z), Blocks.STONE.defaultBlockState());
                }
            }
        }
    }

    /** Enderman.teleport() and teleportTowards over the rough scene, seed by seed. */
    static void teleport() throws Exception {
        roughScene();
        for (long seed = 1; seed <= 60; seed++) {
            Enderman enderman = new Enderman(EntityTypes.ENDERMAN, level);
            prepare(enderman, 0.5, 0.0, 0.5, 0.0f, seed);
            boolean ok = (boolean) method(Enderman.class, "teleport").invoke(enderman);
            out.println("TP random " + seed + " " + ok + " " + vec(enderman.position()));
        }

        for (long seed = 1; seed <= 30; seed++) {
            Enderman enderman = new Enderman(EntityTypes.ENDERMAN, level);
            prepare(enderman, 0.5, 0.0, 0.5, 0.0f, seed);
            Spider towards = new Spider(EntityTypes.SPIDER, level);
            towards.snapTo(18.5 + seed, 0.0, -7.5 + seed % 5, 0.0f, 0.0f);
            Method method = Enderman.class.getDeclaredMethod("teleportTowards", Entity.class);
            method.setAccessible(true);
            boolean ok = (boolean) method.invoke(enderman, towards);
            out.println("TP towards " + seed + " " + ok + " " + vec(enderman.position()) + " " + vec(towards.position()));
        }
    }

    /**
     * LivingEntity.isLookingAtMe(looker, 0.025, true, false, eyeY) as isBeingStaredBy asks it, with a
     * zombie as the looker since a player cannot be built here; the eye height is the only part of a
     * player it reads. Then which items the disguise tag holds, the other half of the check.
     */
    static void stare() throws Exception {
        wallScene();
        Enderman enderman = new Enderman(EntityTypes.ENDERMAN, level);
        prepare(enderman, 0.5, 0.0, 0.5, 0.0f, 1L);
        Method looking = LivingEntity.class.getDeclaredMethod("isLookingAtMe", LivingEntity.class, double.class, boolean.class,
                boolean.class, double[].class);
        looking.setAccessible(true);

        int index = 0;
        double[][] lookers = {{0.5, 0, -6.5}, {0.5, 0, -2.5}, {-5.3, 0, 4.1}, {6.5, 0, 0.5}, {0.5, 0, -15.5}, {2.0, 1.5, -1.0},
                {-9.25, 0, -9.75}, {0.5, 0, 2.5}};
        float[] nudges = {-6.0f, -2.0f, -0.7f, -0.25f, 0.0f, 0.25f, 0.7f, 2.0f, 6.0f};
        for (double[] position : lookers) {
            // Aimed at the enderman's eye from the zombie's, then nudged off it on each axis.
            double dx = enderman.getX() - position[0];
            double dz = enderman.getZ() - position[2];
            double dy = enderman.getEyeY() - (position[1] + EntityTypes.ZOMBIE.getDimensions().eyeHeight());
            float aimYaw = (float) (Math.atan2(dz, dx) * 180.0 / Math.PI) - 90.0f;
            float aimPitch = (float) -(Math.atan2(dy, Math.sqrt(dx * dx + dz * dz)) * 180.0 / Math.PI);
            for (float yawNudge : nudges) {
                for (float pitchNudge : nudges) {
                    float yaw = aimYaw + yawNudge;
                    float pitch = aimPitch + pitchNudge;
                    net.minecraft.world.entity.monster.zombie.Zombie zombie = new net.minecraft.world.entity.monster.zombie.Zombie(EntityTypes.ZOMBIE, level);
                    zombie.snapTo(position[0], position[1], position[2], yaw, pitch);
                    zombie.setYHeadRot(yaw);
                    boolean result = (boolean) looking.invoke(enderman, zombie, 0.025, true, false, new double[]{enderman.getEyeY()});
                    out.println("STARE " + index++ + " " + bits(position[0]) + " " + bits(position[1]) + " " + bits(position[2]) + " "
                            + Integer.toHexString(Float.floatToRawIntBits(zombie.getYHeadRot())) + " "
                            + Integer.toHexString(Float.floatToRawIntBits(zombie.getXRot())) + " " + result);
                }
            }
        }

        StringBuilder items = new StringBuilder("GAZE");
        for (net.minecraft.world.item.Item item : BuiltInRegistries.ITEM) {
            if (BuiltInRegistries.ITEM.wrapAsHolder(item).is(net.minecraft.tags.ItemTags.GAZE_DISGUISE_EQUIPMENT)) {
                items.append(' ').append(BuiltInRegistries.ITEM.getKey(item));
            }
        }

        out.println(items);
    }

    /**
     * A grassy patch with dirt, flowers, a slab, a wall of glass that hides some, a log and raised grass
     * blocks within reach, for taking and leaving; bedrock to be refused and snow to make grass snowy.
     */
    static void gardenScene() {
        scene.clear();
        chunks.clear();
        for (int x = -6; x <= 6; x++) {
            for (int z = -6; z <= 6; z++) {
                scene.put(new BlockPos(x, -1, z), (x + z) % 3 == 0 ? Blocks.DIRT.defaultBlockState() : Blocks.GRASS_BLOCK.defaultBlockState());
                scene.put(new BlockPos(x, -2, z), Blocks.DIRT.defaultBlockState());
            }
        }

        for (int x = -2; x <= 2; x++) {
            for (int z = -2; z <= 2; z++) {
                if ((x != 0 || z != 0) && Math.floorMod(x * 5 + z * 3, 3) != 0) {
                    scene.put(new BlockPos(x, Math.floorMod(x - z, 3), z),
                            Math.floorMod(x + z, 2) == 0 ? Blocks.GRASS_BLOCK.defaultBlockState() : Blocks.GRAVEL.defaultBlockState());
                }
            }
        }

        scene.put(new BlockPos(1, 0, 1), Blocks.POPPY.defaultBlockState());
        scene.put(new BlockPos(-1, 0, 0), Blocks.DANDELION.defaultBlockState());
        scene.put(new BlockPos(0, 0, -2), Blocks.STONE_SLAB.defaultBlockState());
        scene.put(new BlockPos(2, 1, 0), Blocks.MELON.defaultBlockState());
        scene.put(new BlockPos(2, 0, 0), Blocks.STONE.defaultBlockState());
        scene.put(new BlockPos(-2, 0, -1), Blocks.OAK_LOG.defaultBlockState());
        scene.put(new BlockPos(-2, 1, -1), Blocks.PUMPKIN.defaultBlockState());
        scene.put(new BlockPos(1, 0, -1), Blocks.BEDROCK.defaultBlockState());
        scene.put(new BlockPos(1, 1, -1), Blocks.SNOW.defaultBlockState());
        scene.put(new BlockPos(-1, 0, 1), Blocks.SAND.defaultBlockState());
        scene.put(new BlockPos(0, -1, 1), Blocks.BEDROCK.defaultBlockState());
        scene.put(new BlockPos(0, 1, -1), Blocks.SNOW.defaultBlockState());
        for (int y = 0; y < 3; y++) {
            scene.put(new BlockPos(0, y, 2), Blocks.GLASS.defaultBlockState());
        }
    }

    static Object innerGoal(String name, Enderman enderman) throws Exception {
        Class<?> type = Class.forName("net.minecraft.world.entity.monster.Enderman$" + name);
        java.lang.reflect.Constructor<?> constructor = type.getDeclaredConstructor(Enderman.class);
        constructor.setAccessible(true);
        return constructor.newInstance(enderman);
    }

    /** EndermanTakeBlockGoal.tick from three standing points, seed by seed: what it took and from where. */
    static void take() throws Exception {
        double[][] points = {{0.5, 0.0, 0.5}, {-0.7, 0.0, 1.2}, {0.3, 1.0, -0.4}};
        int index = 0;
        for (double[] point : points) {
            for (long seed = 1; seed <= 120; seed++) {
                gardenScene();
                written.clear();
                Enderman enderman = new Enderman(EntityTypes.ENDERMAN, level);
                prepare(enderman, point[0], point[1], point[2], 0.0f, seed);
                Object goal = innerGoal("EndermanTakeBlockGoal", enderman);
                method(goal.getClass(), "tick").invoke(goal);

                BlockState carried = enderman.getCarriedBlock();
                BlockPos taken = written.keySet().stream().findFirst().orElse(null);
                out.println("TAKE " + index++ + " " + bits(point[0]) + " " + bits(point[1]) + " " + bits(point[2]) + " " + seed + " "
                        + (carried == null ? "none" : BuiltInRegistries.BLOCK.getKey(carried.getBlock()))
                        + " " + (taken == null ? "-" : taken.getX() + "," + taken.getY() + "," + taken.getZ()));
            }
        }
    }

    /** EndermanLeaveBlockGoal.tick carrying a block from three standing points, seed by seed. */
    static void leave() throws Exception {
        BlockState[] carried = {Blocks.GRASS_BLOCK.defaultBlockState(), Blocks.POPPY.defaultBlockState(), Blocks.PUMPKIN.defaultBlockState()};
        double[][] points = {{0.5, 0.0, 0.5}, {1.5, 0.0, -0.5}, {-0.5, 0.0, 1.6}};
        int index = 0;
        for (BlockState block : carried) {
            for (double[] point : points) {
                for (long seed = 1; seed <= 40; seed++) {
                    gardenScene();
                    written.clear();
                    Enderman enderman = new Enderman(EntityTypes.ENDERMAN, level);
                    prepare(enderman, point[0], point[1], point[2], 0.0f, seed);
                    enderman.setCarriedBlock(block);
                    Object goal = innerGoal("EndermanLeaveBlockGoal", enderman);
                    method(goal.getClass(), "tick").invoke(goal);

                    String placed = "-";
                    for (Map.Entry<BlockPos, BlockState> entry : written.entrySet()) {
                        BlockPos pos = entry.getKey();
                        placed = pos.getX() + "," + pos.getY() + "," + pos.getZ() + " "
                                + net.minecraft.world.level.block.state.BlockState.CODEC.encodeStart(com.mojang.serialization.JsonOps.INSTANCE, entry.getValue()).getOrThrow();
                    }

                    out.println("LEAVE " + index++ + " " + bits(point[0]) + " " + bits(point[1]) + " " + bits(point[2]) + " " + seed + " "
                            + BuiltInRegistries.BLOCK.getKey(block.getBlock()) + " "
                            + (enderman.getCarriedBlock() == null ? "placed" : "kept") + " " + placed.replace(' ', '|'));
                }
            }
        }
    }

    static Method method(Class<?> owner, String name) throws Exception {
        Method method = owner.getDeclaredMethod(name);
        method.setAccessible(true);
        return method;
    }

    /**
     * The part of LivingEntity.tick that moves the entity: setOldPosAndRot, as ServerLevel.tickNonPassenger
     * runs, then aiStep. baseTick's fire, fluid and portal handling has nothing to do in a dry scene and
     * wants a chunk source the stub has not got, so it is skipped; the tickCount it would bump is bumped.
     */
    static void step(Mob mob) {
        mob.setOldPosAndRot();
        mob.tickCount++;
        mob.aiStep();
    }

    static void prepare(Mob mob, double x, double y, double z, float yaw, long seed) throws Exception {
        ((net.minecraft.world.entity.ai.goal.GoalSelector) get(Mob.class, mob, "goalSelector")).removeAllGoals(goal -> true);
        ((net.minecraft.world.entity.ai.goal.GoalSelector) get(Mob.class, mob, "targetSelector")).removeAllGoals(goal -> true);
        set(Entity.class, mob, "random", RandomSource.create(seed));
        mob.setId(1);
        mob.snapTo(x, y, z, yaw, 0.0f);
        mob.setYHeadRot(yaw);
        mob.setYBodyRot(yaw);
        mob.setOnGround(true);
    }

    static String vec(Vec3 v) {
        return bits(v.x) + " " + bits(v.y) + " " + bits(v.z);
    }

    static String bits(double value) {
        return Long.toHexString(Double.doubleToRawLongBits(value));
    }

    static void set(Class<?> owner, Object target, String name, Object value) throws Exception {
        Field field = owner.getDeclaredField(name);
        field.setAccessible(true);
        field.set(target, value);
    }

    static Object get(Class<?> owner, Object target, String name) throws Exception {
        Field field = owner.getDeclaredField(name);
        field.setAccessible(true);
        return field.get(target);
    }

    static Object allocate(Class<?> type) throws Exception {
        Field f = sun.misc.Unsafe.class.getDeclaredField("theUnsafe");
        f.setAccessible(true);
        return ((sun.misc.Unsafe) f.get(null)).allocateInstance(type);
    }
}
