import java.io.PrintStream;
import java.lang.reflect.Field;
import java.lang.reflect.Method;
import java.nio.file.Files;
import java.nio.file.Path;
import java.util.ArrayList;
import java.util.HashMap;
import java.util.List;
import java.util.Map;
import java.util.function.Predicate;
import java.util.zip.GZIPOutputStream;
import net.minecraft.SharedConstants;
import net.minecraft.core.BlockPos;
import net.minecraft.core.Holder;
import net.minecraft.core.RegistryAccess;
import net.minecraft.core.registries.Registries;
import net.minecraft.server.Bootstrap;
import net.minecraft.server.level.ServerLevel;
import net.minecraft.sounds.SoundEvent;
import net.minecraft.sounds.SoundSource;
import net.minecraft.util.RandomSource;
import net.minecraft.world.Difficulty;
import net.minecraft.world.InteractionHand;
import net.minecraft.world.damagesource.DamageSource;
import net.minecraft.world.damagesource.DamageSources;
import net.minecraft.world.entity.Entity;
import net.minecraft.world.entity.EntityTypes;
import net.minecraft.world.entity.EquipmentSlot;
import net.minecraft.world.entity.Mob;
import net.minecraft.world.entity.ai.goal.RangedBowAttackGoal;
import net.minecraft.world.entity.decoration.ArmorStand;
import net.minecraft.world.entity.item.ItemEntity;
import net.minecraft.world.entity.monster.skeleton.AbstractSkeleton;
import net.minecraft.world.entity.monster.skeleton.Skeleton;
import net.minecraft.world.entity.monster.zombie.Zombie;
import net.minecraft.world.entity.projectile.Projectile;
import net.minecraft.world.entity.projectile.arrow.AbstractArrow;
import net.minecraft.world.entity.projectile.arrow.Arrow;
import net.minecraft.world.entity.projectile.arrow.ThrownTrident;
import net.minecraft.world.entity.projectile.throwableitemprojectile.Snowball;
import net.minecraft.world.item.BowItem;
import net.minecraft.world.item.ItemStack;
import net.minecraft.world.item.Items;
import net.minecraft.world.level.ClipContext;
import net.minecraft.world.level.block.Blocks;
import net.minecraft.world.level.block.state.BlockState;
import net.minecraft.world.level.chunk.ChunkAccess;
import net.minecraft.world.level.chunk.status.ChunkStatus;
import net.minecraft.world.level.dimension.BuiltinDimensionTypes;
import net.minecraft.world.level.gameevent.GameEvent;
import net.minecraft.world.level.material.FluidState;
import net.minecraft.world.phys.AABB;
import net.minecraft.world.phys.BlockHitResult;
import net.minecraft.world.phys.Vec3;

/**
 * Drives vanilla's projectiles, bow and undead arithmetic and writes what they did, for the tests under
 * ManagedServer.Testing/Projectiles. Every number is written as its raw bits, since what is being pinned
 * is exactly what a client simulating the same entity computes.
 *
 * <p>Nothing here is a world. The level is a {@code ServerLevel} subclass allocated without its
 * constructor, with the handful of methods an arrow's tick reaches overridden: the block at a position
 * comes from the scene, the entities in a box from the scene's list, and sounds, particles and game
 * events go nowhere. Being a {@code ServerLevel} is what makes every {@code instanceof ServerLevel}
 * branch take the server's side, which is the side the port is. The targets are armour stands whose
 * {@code hurtServer} records what it was asked for and answers as the scene says, so a hit and a refusal
 * are both reachable without anything else of a living entity running.
 *
 * <p>Sections: {@code shoot} ({@code Projectile.shoot}'s inaccuracy draws), {@code rotation}
 * ({@code shootFromRotation}), {@code power} ({@code BowItem.getPowerForTime}), {@code mobdamage}
 * ({@code setBaseDamageFromMob}), {@code flight} (an arrow, a trident or a snowball ticked through a scene,
 * every tick's state and every hit), {@code bowgoal} ({@code RangedBowAttackGoal} on a skeleton against a
 * target in sight), {@code sunburn} ({@code Mob.isSunBurnTick} over brightness and seeds), {@code xp}
 * ({@code Mob.getBaseExperienceReward} with equipment) and {@code drops} ({@code Mob.dropCustomDeathLoot}).
 */
public class ProjectileHarness {
    static sun.misc.Unsafe unsafe;
    static RegistryAccess.Frozen registries;
    static PrintStream out;

    public static void main(String[] args) throws Exception {
        SharedConstants.tryDetectVersion();
        Bootstrap.bootStrap();
        registries = Harness.buildRegistryAccess();
        Field theUnsafe = sun.misc.Unsafe.class.getDeclaredField("theUnsafe");
        theUnsafe.setAccessible(true);
        unsafe = (sun.misc.Unsafe) theUnsafe.get(null);

        Path fixture = Path.of(args[0]);
        Files.createDirectories(fixture.getParent());
        try (PrintStream stream = new PrintStream(new GZIPOutputStream(Files.newOutputStream(fixture)), false, "UTF-8")) {
            out = stream;
            shoot();
            rotation();
            power();
            mobDamage();
            flights();
            bowGoal();
            sunBurn();
            xp();
            drops();
        }
    }

    // ---------------------------------------------------------------------------------------------
    // The level.

    /** A scene: blocks by position, entities by list, everything else empty. */
    public static class HarnessLevel extends ServerLevel {
        Map<BlockPos, BlockState> blocks;
        List<Entity> entities;
        List<Entity> added;
        Difficulty difficulty;
        int nextId;
        int brightness;
        boolean canSeeSky;
        boolean monstersBurn;

        @SuppressWarnings("unused")
        private HarnessLevel() {
            super(null, null, null, null, null, null, false, 0L, null, false);
        }

        @Override public BlockState getBlockState(BlockPos pos) {
            return blocks.getOrDefault(pos, Blocks.AIR.defaultBlockState());
        }

        @Override public FluidState getFluidState(BlockPos pos) {
            return getBlockState(pos).getFluidState();
        }

        @Override public List<Entity> getEntities(Entity except, AABB box, Predicate<? super Entity> predicate) {
            List<Entity> found = new ArrayList<>();
            for (Entity entity : entities) {
                if (entity != except && !entity.isRemoved() && entity.getBoundingBox().intersects(box) && predicate.test(entity)) {
                    found.add(entity);
                }
            }
            return found;
        }

        @Override public BlockHitResult clipIncludingBorder(ClipContext c) {
            return this.clip(c);
        }

        @Override public void gameEvent(Holder<GameEvent> event, Vec3 pos, GameEvent.Context context) { }

        @Override public void playSeededSound(Entity except, double x, double y, double z, Holder<SoundEvent> sound,
            SoundSource source, float volume, float pitch, long seed) { }

        @Override public void playSeededSound(Entity except, Entity sourceEntity, Holder<SoundEvent> sound,
            SoundSource source, float volume, float pitch, long seed) { }

        @Override public void broadcastEntityEvent(Entity entity, byte event) { }

        @Override public void broadcastDamageEvent(Entity entity, DamageSource source) { }

        @Override public void levelEvent(Entity entity, int type, BlockPos pos, int data) { }

        @Override public boolean addFreshEntity(Entity entity) {
            added.add(entity);
            return true;
        }

        @Override public int getNextEntityId() {
            return ++nextId;
        }

        @Override public Difficulty getDifficulty() {
            return difficulty;
        }

        @Override public Entity getEntity(int id) {
            for (Entity entity : entities) {
                if (entity.getId() == id) {
                    return entity;
                }
            }
            return null;
        }

        /**
         * The scene's chunks, built once its blocks are in, so the fluid scan an entity's tick makes
         * (which reads sections rather than {@code getFluidState}) finds the water. Null elsewhere.
         */
        Map<Long, ChunkAccess> chunks;

        void buildChunks() {
            net.minecraft.world.level.LevelHeightAccessor bounds = new net.minecraft.world.level.LevelHeightAccessor() {
                @Override public int getHeight() {
                    return 384;
                }

                @Override public int getMinY() {
                    return -64;
                }
            };
            for (Map.Entry<BlockPos, BlockState> entry : blocks.entrySet()) {
                BlockPos pos = entry.getKey();
                int cx = pos.getX() >> 4, cz = pos.getZ() >> 4;
                ChunkAccess chunk = chunks.computeIfAbsent(net.minecraft.world.level.ChunkPos.pack(cx, cz),
                    key -> new net.minecraft.world.level.chunk.ProtoChunk(new net.minecraft.world.level.ChunkPos(cx, cz),
                        net.minecraft.world.level.chunk.UpgradeData.EMPTY, bounds,
                        net.minecraft.world.level.chunk.PalettedContainerFactory.create(registries), null));
                chunk.setBlockState(pos, entry.getValue(), 0);
            }
        }

        @Override public ChunkAccess getChunk(int x, int z, ChunkStatus status, boolean load) {
            return chunks.get(net.minecraft.world.level.ChunkPos.pack(x, z));
        }

        /** A collision query reads blocks through this; the scene is its own block getter. */
        @Override public net.minecraft.world.level.BlockGetter getChunkForCollisions(int x, int z) {
            return this;
        }

        @Override public int getMaxLocalRawBrightness(BlockPos pos) {
            return brightness;
        }

        @Override public boolean hasChunkAt(int x, int z) {
            return true;
        }

        /** Every chunk the scene touches is loaded, which is what lets an entity feel the water it is in. */
        @Override public boolean hasChunk(int x, int z) {
            return true;
        }

        @Override public boolean canSeeSky(BlockPos pos) {
            return canSeeSky;
        }

        @Override public long getGameTime() {
            return 0L;
        }

        /** Monsters burn here: the sun burn section is about the light and the draw, not the clock. */
        @Override public net.minecraft.world.attribute.EnvironmentAttributeSystem environmentAttributes() {
            return net.minecraft.world.attribute.EnvironmentAttributeSystem.builder()
                .addConstantLayer(net.minecraft.world.attribute.EnvironmentAttributes.MONSTERS_BURN, value -> true)
                .build();
        }
    }

    static HarnessLevel level(Difficulty difficulty) throws Exception {
        HarnessLevel level = (HarnessLevel) unsafe.allocateInstance(HarnessLevel.class);
        level.blocks = new HashMap<>();
        level.entities = new ArrayList<>();
        level.added = new ArrayList<>();
        level.chunks = new HashMap<>();
        level.difficulty = difficulty;
        set(level, net.minecraft.world.level.Level.class, "registryAccess", registries);
        set(level, net.minecraft.world.level.Level.class, "dimensionTypeRegistration",
            registries.lookupOrThrow(Registries.DIMENSION_TYPE).getOrThrow(BuiltinDimensionTypes.OVERWORLD));
        set(level, net.minecraft.world.level.Level.class, "damageSources", new DamageSources(registries));
        set(level, net.minecraft.world.level.Level.class, "random", RandomSource.create(0L));
        set(level, net.minecraft.world.level.Level.class, "soundSeedGenerator", RandomSource.create(0L));

        // LivingEntity.startUsingItem tells the trackers about the hand; a chunk map with nobody
        // tracked is somewhere to tell.
        net.minecraft.server.level.ChunkMap map = (net.minecraft.server.level.ChunkMap)
            unsafe.allocateInstance(net.minecraft.server.level.ChunkMap.class);
        set(map, net.minecraft.server.level.ChunkMap.class, "entityMap", new it.unimi.dsi.fastutil.ints.Int2ObjectOpenHashMap<>());
        net.minecraft.server.level.ServerChunkCache cache = (net.minecraft.server.level.ServerChunkCache)
            unsafe.allocateInstance(net.minecraft.server.level.ServerChunkCache.class);
        set(cache, net.minecraft.server.level.ServerChunkCache.class, "chunkMap", map);
        set(level, ServerLevel.class, "chunkSource", cache);

        // Entity.checkInsideBlocks asks the server whether anyone is debugging block intersections.
        net.minecraft.server.dedicated.DedicatedServer server = (net.minecraft.server.dedicated.DedicatedServer)
            unsafe.allocateInstance(net.minecraft.server.dedicated.DedicatedServer.class);
        set(server, net.minecraft.server.MinecraftServer.class, "debugSubscribers",
            new net.minecraft.util.debug.ServerDebugSubscribers(server));
        set(server, net.minecraft.server.MinecraftServer.class, "gameRules",
            new net.minecraft.world.level.gamerules.GameRules(net.minecraft.world.flag.FeatureFlags.DEFAULT_FLAGS));
        set(level, ServerLevel.class, "server", server);
        return level;
    }

    /** An armour stand standing in for a living target: it records every hurt and answers as told. */
    public static class Target extends ArmorStand {
        final boolean accept;
        final List<Float> hurts = new ArrayList<>();

        Target(net.minecraft.world.level.Level level, boolean accept) {
            super(EntityTypes.ARMOR_STAND, level);
            this.accept = accept;
        }

        @Override public boolean hurtServer(ServerLevel level, DamageSource source, float damage) {
            hurts.add(damage);
            return accept;
        }
    }

    static void set(Object on, Class<?> type, String name, Object value) throws ReflectiveOperationException {
        Field field = type.getDeclaredField(name);
        field.setAccessible(true);
        if (java.lang.reflect.Modifier.isFinal(field.getModifiers())) {
            unsafe.putObject(on, unsafe.objectFieldOffset(field), value);
        } else if (value instanceof Boolean b && field.getType() == boolean.class) {
            field.setBoolean(on, b);
        } else {
            field.set(on, value);
        }
    }

    static Object get(Object on, Class<?> type, String name) throws ReflectiveOperationException {
        Field field = type.getDeclaredField(name);
        field.setAccessible(true);
        return field.get(on);
    }

    /** Entity.random is final and drawn from a fresh seed; a test needs a known one. */
    static void seed(Entity entity, long seed) throws ReflectiveOperationException {
        set(entity, Entity.class, "random", RandomSource.create(seed));
    }

    static String d(double v) {
        return Long.toHexString(Double.doubleToRawLongBits(v));
    }

    static String f(float v) {
        return Integer.toHexString(Float.floatToRawIntBits(v));
    }

    static String vec(Vec3 v) {
        return d(v.x) + " " + d(v.y) + " " + d(v.z);
    }

    // ---------------------------------------------------------------------------------------------
    // Arithmetic.

    static final double[][] DIRECTIONS = {
        {1, 0, 0}, {0, 1, 0}, {0, 0, -1}, {1, 1, 1}, {-3.5, 0.25, 7.125}, {0.001, -2, 0.3},
        {12.3, 4.56, -7.89}, {0, 0, 0}, {1e-6, 0, 0}, {-0.6, 0.8, 0}
    };

    static final float[][] POW_UNC = {{1.6f, 14f}, {3.0f, 1f}, {1.5f, 1f}, {0.3f, 0f}, {2.25f, 6f}, {1.6f, 2f}};

    static void shoot() throws Exception {
        HarnessLevel level = level(Difficulty.NORMAL);
        for (long seed = 0; seed < 6; seed++) {
            for (double[] dir : DIRECTIONS) {
                for (float[] pu : POW_UNC) {
                    Arrow arrow = new Arrow(EntityTypes.ARROW, level);
                    seed(arrow, seed * 7919L + 13L);
                    arrow.shoot(dir[0], dir[1], dir[2], pu[0], pu[1]);
                    out.println("shoot " + (seed * 7919L + 13L) + " " + d(dir[0]) + " " + d(dir[1]) + " " + d(dir[2]) + " "
                        + f(pu[0]) + " " + f(pu[1]) + " " + vec(arrow.getDeltaMovement()) + " " + f(arrow.getYRot()) + " "
                        + f(arrow.getXRot()));
                }
            }
        }
    }

    static final float[][] ROTATIONS = {
        {0, 0, 0}, {-90, 0, 0}, {90, 180, 0}, {-17.25f, 33.5f, 0}, {45, -135, 0}, {12.5f, 359.75f, 0}, {-5, 720.5f, 0}
    };

    static final double[][] SOURCE_MOVEMENT = {{0, 0, 0}, {0.13, -0.0784, 0.21}, {-0.3, 0.42, 0}};

    static void rotation() throws Exception {
        HarnessLevel level = level(Difficulty.NORMAL);
        for (long seed = 0; seed < 3; seed++) {
            for (float[] rot : ROTATIONS) {
                for (double[] move : SOURCE_MOVEMENT) {
                    for (int onGround = 0; onGround < 2; onGround++) {
                        Snowball source = new Snowball(EntityTypes.SNOWBALL, level);
                        source.setDeltaMovement(move[0], move[1], move[2]);
                        source.setOnGround(onGround == 1);
                        Snowball snowball = new Snowball(EntityTypes.SNOWBALL, level);
                        seed(snowball, seed + 99L);
                        snowball.shootFromRotation(source, rot[0], rot[1], rot[2], 1.5f, 1.0f);
                        out.println("rotation " + (seed + 99L) + " " + f(rot[0]) + " " + f(rot[1]) + " " + f(rot[2]) + " "
                            + d(move[0]) + " " + d(move[1]) + " " + d(move[2]) + " " + onGround + " "
                            + vec(snowball.getDeltaMovement()) + " " + f(snowball.getYRot()) + " " + f(snowball.getXRot()));
                    }
                }
            }
        }
    }

    static void power() {
        for (int t = -2; t <= 40; t++) {
            out.println("power " + t + " " + f(BowItem.getPowerForTime(t)));
        }
    }

    static void mobDamage() throws Exception {
        for (Difficulty difficulty : Difficulty.values()) {
            HarnessLevel level = level(difficulty);
            for (long seed = 0; seed < 8; seed++) {
                for (float power : new float[] {0.1f, 0.5f, 0.86666667f, 1.0f}) {
                    Arrow arrow = new Arrow(EntityTypes.ARROW, level);
                    seed(arrow, seed);
                    arrow.setBaseDamageFromMob(power);
                    out.println("mobdamage " + difficulty.getId() + " " + seed + " " + f(power) + " "
                        + d((Double) get(arrow, AbstractArrow.class, "baseDamage")));
                }
            }
        }
    }

    // ---------------------------------------------------------------------------------------------
    // Flight.

    /** A scene's blocks, written as the port builds them: a stone floor at y 63 and whatever else. */
    record Scene(String name, Map<BlockPos, BlockState> blocks) { }

    static Scene scene(String name) {
        Map<BlockPos, BlockState> blocks = new HashMap<>();
        for (int x = -4; x <= 40; x++) {
            for (int z = -16; z <= 16; z++) {
                blocks.put(new BlockPos(x, 63, z), Blocks.STONE.defaultBlockState());
            }
        }

        switch (name) {
            case "wall" -> {
                for (int y = 64; y <= 70; y++) {
                    for (int z = -4; z <= 4; z++) {
                        blocks.put(new BlockPos(14, y, z), Blocks.STONE.defaultBlockState());
                    }
                }
            }
            case "shapes" -> {
                for (int z = -4; z <= 4; z++) {
                    blocks.put(new BlockPos(8, 64, z), Blocks.OAK_FENCE.defaultBlockState());
                    blocks.put(new BlockPos(11, 64, z), Blocks.STONE_SLAB.defaultBlockState());
                    blocks.put(new BlockPos(13, 64, z), Blocks.COBWEB.defaultBlockState());
                    blocks.put(new BlockPos(15, 64, z), Blocks.GLASS_PANE.defaultBlockState());
                    blocks.put(new BlockPos(18, 64, z), Blocks.OAK_STAIRS.defaultBlockState());
                }
            }
            case "pool" -> {
                for (int x = 6; x <= 20; x++) {
                    for (int z = -4; z <= 4; z++) {
                        for (int y = 63; y >= 60; y--) {
                            blocks.put(new BlockPos(x, y, z), Blocks.WATER.defaultBlockState());
                        }
                        blocks.put(new BlockPos(x, 59, z), Blocks.STONE.defaultBlockState());
                    }
                }
            }
            default -> { }
        }

        return new Scene(name, blocks);
    }

    /**
     * kind, scene, seed, start, direction, power, uncertainty, crit, pierce, targets (x, y, z, accept). A
     * target at y 64 stands on the floor.
     */
    record Flight(String kind, String scene, long seed, double[] start, double[] dir, float pow, float unc,
        boolean crit, int pierce, double[][] targets) { }

    static final List<Flight> FLIGHTS = List.of(
        new Flight("arrow", "floor", 1, new double[] {0.5, 65.5, 0.5}, new double[] {1, 0.2, 0}, 3.0f, 0f, false, 0, new double[0][]),
        new Flight("arrow", "floor", 2, new double[] {0.5, 65.5, 0.5}, new double[] {1, 0.6, 0.3}, 3.0f, 1f, true, 0, new double[0][]),
        new Flight("arrow", "floor", 3, new double[] {0.5, 65.5, 0.5}, new double[] {-0.2, 1, 0.1}, 1.6f, 14f, false, 0, new double[0][]),
        new Flight("arrow", "wall", 4, new double[] {0.5, 65.5, 0.5}, new double[] {1, 0.1, 0.05}, 3.0f, 1f, false, 0, new double[0][]),
        new Flight("arrow", "wall", 5, new double[] {0.5, 64.1, 0.5}, new double[] {1, 0.35, -0.2}, 1.2f, 1f, true, 0, new double[0][]),
        new Flight("arrow", "shapes", 6, new double[] {0.5, 65.0, 0.5}, new double[] {1, 0.05, 0}, 1.4f, 1f, false, 0, new double[0][]),
        new Flight("arrow", "shapes", 7, new double[] {0.5, 64.8, 0.2}, new double[] {1, 0.15, 0.01}, 2.2f, 0f, false, 0, new double[0][]),
        new Flight("arrow", "shapes", 8, new double[] {0.5, 64.6, 0.5}, new double[] {1, 0.12, 0}, 2.8f, 0f, false, 0, new double[0][]),
        new Flight("arrow", "pool", 9, new double[] {0.5, 66.5, 0.5}, new double[] {1, -0.15, 0}, 3.0f, 1f, false, 0, new double[0][]),
        new Flight("arrow", "floor", 10, new double[] {0.5, 65.5, 0.5}, new double[] {1, 0.05, 0}, 3.0f, 0f, false, 0,
            new double[][] {{12.5, 64, 0.5, 1}}),
        new Flight("arrow", "floor", 11, new double[] {0.5, 65.5, 0.5}, new double[] {1, 0.05, 0}, 3.0f, 0f, true, 0,
            new double[][] {{12.5, 64, 0.5, 1}}),
        new Flight("arrow", "floor", 12, new double[] {0.5, 65.5, 0.5}, new double[] {1, 0.05, 0}, 1.9f, 0f, false, 0,
            new double[][] {{9.5, 64, 0.5, 0}}),
        new Flight("arrow", "floor", 13, new double[] {0.5, 65.5, 0.5}, new double[] {1, 0.05, 0.045}, 3.0f, 0f, false, 0,
            new double[][] {{12.5, 64, 1.05, 1}}),
        new Flight("arrow", "floor", 14, new double[] {0.5, 65.5, 0.5}, new double[] {1, 0.04, 0}, 3.0f, 0f, false, 2,
            new double[][] {{8.5, 64, 0.5, 1}, {14.5, 64, 0.5, 1}, {20.5, 64, 0.5, 1}}),
        new Flight("arrow", "floor", 15, new double[] {0.5, 65.0, 0.5}, new double[] {1, 0.0, 0}, 0.6f, 0f, false, 0,
            new double[][] {{1.9, 64, 0.5, 1}}),
        new Flight("trident", "floor", 16, new double[] {0.5, 65.0, 0.5}, new double[] {1, 0.0, 0}, 2.5f, 0f, false, 0,
            new double[][] {{10.5, 64, 0.5, 1}}),
        new Flight("trident", "pool", 17, new double[] {0.5, 66.5, 0.5}, new double[] {1, -0.2, 0}, 2.5f, 1f, false, 0, new double[0][]),
        new Flight("snowball", "floor", 18, new double[] {0.5, 65.0, 0.5}, new double[] {1, 0.05, 0}, 1.5f, 0f, false, 0,
            new double[][] {{9.5, 64, 0.5, 1}}),
        new Flight("snowball", "pool", 19, new double[] {0.5, 66.5, 0.5}, new double[] {1, 0.1, 0.2}, 1.5f, 1f, false, 0, new double[0][]),
        new Flight("snowball", "wall", 20, new double[] {0.5, 65.5, 0.5}, new double[] {1, 0.25, 0}, 1.5f, 0f, false, 0, new double[0][])
    );

    static void flights() throws Exception {
        for (Flight flight : FLIGHTS) {
            HarnessLevel level = level(Difficulty.NORMAL);
            level.blocks = scene(flight.scene).blocks;
            level.buildChunks();
            List<Target> targets = new ArrayList<>();
            for (double[] t : flight.targets) {
                Target target = new Target(level, t[3] != 0);
                target.setPos(t[0], t[1], t[2]);
                targets.add(target);
                level.entities.add(target);
            }

            Projectile projectile = switch (flight.kind) {
                case "arrow" -> new Arrow(EntityTypes.ARROW, level);
                case "trident" -> new ThrownTrident(EntityTypes.TRIDENT, level);
                default -> new Snowball(EntityTypes.SNOWBALL, level);
            };
            level.entities.add(projectile);
            seed(projectile, flight.seed);
            // A throwable's first tick looks for a bubble column it spawned in, which scans chunk
            // sections the scene does not have. None of the scenes holds one.
            set(projectile, Entity.class, "firstTick", false);
            projectile.setPos(flight.start[0], flight.start[1], flight.start[2]);
            projectile.shoot(flight.dir[0], flight.dir[1], flight.dir[2], flight.pow, flight.unc);
            if (projectile instanceof AbstractArrow arrow) {
                arrow.setCritArrow(flight.crit);
                if (flight.pierce > 0) {
                    Method pierce = AbstractArrow.class.getDeclaredMethod("setPierceLevel", byte.class);
                    pierce.setAccessible(true);
                    pierce.invoke(arrow, (byte) flight.pierce);
                }
            }

            out.println("flight " + flight.kind + " " + flight.scene + " " + flight.seed + " " + d(flight.start[0]) + " "
                + d(flight.start[1]) + " " + d(flight.start[2]) + " " + d(flight.dir[0]) + " " + d(flight.dir[1]) + " "
                + d(flight.dir[2]) + " " + f(flight.pow) + " " + f(flight.unc) + " " + (flight.crit ? 1 : 0) + " "
                + flight.pierce + " " + flight.targets.length);
            for (double[] t : flight.targets) {
                out.println("target " + d(t[0]) + " " + d(t[1]) + " " + d(t[2]) + " " + (int) t[3]);
            }

            int[] hurtsSeen = new int[targets.size()];
            for (int tick = 1; tick <= 80 && !projectile.isRemoved(); tick++) {
                projectile.setOldPosAndRot();
                projectile.tickCount++;
                projectile.tick();

                boolean inGround = projectile instanceof AbstractArrow arrow && (Boolean) IS_IN_GROUND.invoke(arrow);
                out.println("tick " + tick + " " + vec(projectile.position()) + " " + vec(projectile.getDeltaMovement()) + " "
                    + f(projectile.getYRot()) + " " + f(projectile.getXRot()) + " " + (inGround ? 1 : 0) + " "
                    + (projectile.isRemoved() ? 1 : 0));
                for (int i = 0; i < targets.size(); i++) {
                    List<Float> hurts = targets.get(i).hurts;
                    for (; hurtsSeen[i] < hurts.size(); hurtsSeen[i]++) {
                        out.println("hurt " + tick + " " + i + " " + f(hurts.get(hurtsSeen[i])));
                    }
                }
            }
            out.println("end");
        }
    }

    static final Method IS_IN_GROUND;

    static {
        try {
            IS_IN_GROUND = AbstractArrow.class.getDeclaredMethod("isInGround");
            IS_IN_GROUND.setAccessible(true);
        } catch (NoSuchMethodException e) {
            throw new RuntimeException(e);
        }
    }

    // ---------------------------------------------------------------------------------------------
    // The undead.

    /**
     * A skeleton with a bow and its bow goal, fifteen blocks of nothing between it and a target, ticked
     * the way serverAiStep orders it: the use counter, then sensing, then the goal. Each tick's draw state
     * and every arrow it fired.
     */
    static void bowGoal() throws Exception {
        for (Difficulty difficulty : new Difficulty[] {Difficulty.NORMAL, Difficulty.HARD}) {
            for (double distance : new double[] {6.0, 11.0, 14.5}) {
                for (long seed = 1; seed <= 3; seed++) {
                    HarnessLevel level = level(difficulty);
                    Skeleton skeleton = new Skeleton(EntityTypes.SKELETON, level);
                    seed(skeleton, seed);
                    // The constructor turned it by a draw from the random it had before the seed.
                    skeleton.setYRot(0.0f);
                    skeleton.setXRot(0.0f);
                    skeleton.setItemSlot(EquipmentSlot.MAINHAND, new ItemStack(Items.BOW));
                    skeleton.setPos(0.5, 70, 0.5);
                    level.entities.add(skeleton);

                    Target target = new Target(level, true);
                    target.setPos(0.5 + distance, 70, 0.5);
                    level.entities.add(target);
                    skeleton.setTarget(target);

                    @SuppressWarnings("unchecked")
                    RangedBowAttackGoal<AbstractSkeleton> goal =
                        (RangedBowAttackGoal<AbstractSkeleton>) get(skeleton, AbstractSkeleton.class, "bowGoal");
                    Method updatingUsingItem = net.minecraft.world.entity.LivingEntity.class.getDeclaredMethod("updatingUsingItem");
                    updatingUsingItem.setAccessible(true);

                    out.println("bowgoal " + difficulty.getId() + " " + d(distance) + " " + seed);
                    goal.start();
                    int arrows = 0;
                    for (int tick = 1; tick <= 160; tick++) {
                        skeleton.tickCount++;
                        updatingUsingItem.invoke(skeleton);
                        skeleton.getSensing().tick();
                        goal.tick();
                        float forwards = (Float) get(skeleton.getMoveControl(), net.minecraft.world.entity.ai.control.MoveControl.class, "strafeForwards");
                        float right = (Float) get(skeleton.getMoveControl(), net.minecraft.world.entity.ai.control.MoveControl.class, "strafeRight");
                        out.println("bowtick " + tick + " " + (skeleton.isUsingItem() ? 1 : 0) + " " + skeleton.getTicksUsingItem() + " "
                            + f(forwards) + " " + f(right) + " " + f(skeleton.getYRot()) + " " + f(skeleton.getXRot()));
                        for (; arrows < level.added.size(); arrows++) {
                            AbstractArrow arrow = (AbstractArrow) level.added.get(arrows);
                            out.println("fired " + tick + " " + d((Double) get(arrow, AbstractArrow.class, "baseDamage")));
                        }
                    }
                    out.println("end");
                }
            }
        }
    }

    static void sunBurn() throws Exception {
        Method isSunBurnTick = Mob.class.getDeclaredMethod("isSunBurnTick");
        isSunBurnTick.setAccessible(true);
        for (int brightness = 0; brightness <= 15; brightness++) {
            for (int sky = 0; sky < 2; sky++) {
                for (long seed = 0; seed < 4; seed++) {
                    HarnessLevel level = level(Difficulty.NORMAL);
                    level.brightness = brightness;
                    level.canSeeSky = sky == 1;
                    Zombie zombie = new Zombie(EntityTypes.ZOMBIE, level);
                    seed(zombie, seed);
                    zombie.setPos(0.5, 70, 0.5);
                    StringBuilder line = new StringBuilder("sunburn " + brightness + " " + sky + " " + seed + " "
                        + f(level.getLightLevelDependentMagicValue(BlockPos.containing(0.5, 71.74, 0.5))) + " ");
                    for (int i = 0; i < 40; i++) {
                        line.append((Boolean) isSunBurnTick.invoke(zombie) ? '1' : '0');
                    }
                    out.println(line);
                }
            }
        }
    }

    /** Every combination of four slots filled, at the default chance, guaranteed, or never. */
    static void xp() throws Exception {
        Method reward = Mob.class.getDeclaredMethod("getBaseExperienceReward", ServerLevel.class);
        reward.setAccessible(true);
        EquipmentSlot[] slots = {EquipmentSlot.MAINHAND, EquipmentSlot.OFFHAND, EquipmentSlot.HEAD, EquipmentSlot.FEET};
        float[] chances = {0.085f, 2.0f, 0.0f};
        for (int mask = 0; mask < 16; mask++) {
            for (int chance = 0; chance < chances.length; chance++) {
                for (int baby = 0; baby < 2; baby++) {
                    for (long seed = 0; seed < 3; seed++) {
                        HarnessLevel level = level(Difficulty.NORMAL);
                        Zombie zombie = new Zombie(EntityTypes.ZOMBIE, level);
                        seed(zombie, seed);
                        zombie.setBaby(baby == 1);
                        for (int i = 0; i < slots.length; i++) {
                            if ((mask & 1 << i) != 0) {
                                zombie.setItemSlot(slots[i], new ItemStack(Items.IRON_SWORD));
                                zombie.setDropChance(slots[i], chances[chance]);
                            }
                        }
                        out.println("xp " + mask + " " + f(chances[chance]) + " " + baby + " " + seed + " " + reward.invoke(zombie, level));
                    }
                }
            }
        }
    }

    static void drops() throws Exception {
        Method dropCustomDeathLoot = Mob.class.getDeclaredMethod("dropCustomDeathLoot", ServerLevel.class, DamageSource.class, boolean.class);
        dropCustomDeathLoot.setAccessible(true);
        float[] chances = {0.085f, 0.5f, 2.0f, 0.0f, 1.0f};
        for (float chance : chances) {
            for (int killedByPlayer = 0; killedByPlayer < 2; killedByPlayer++) {
                for (long seed = 0; seed < 24; seed++) {
                    HarnessLevel level = level(Difficulty.NORMAL);
                    Skeleton skeleton = new Skeleton(EntityTypes.SKELETON, level);
                    seed(skeleton, seed);
                    skeleton.setItemSlot(EquipmentSlot.MAINHAND, new ItemStack(Items.BOW));
                    skeleton.setItemSlot(EquipmentSlot.HEAD, new ItemStack(Items.IRON_HELMET));
                    skeleton.setDropChance(EquipmentSlot.MAINHAND, chance);
                    skeleton.setDropChance(EquipmentSlot.HEAD, chance);
                    dropCustomDeathLoot.invoke(skeleton, level, level.damageSources().generic(), killedByPlayer == 1);
                    StringBuilder line = new StringBuilder("drops " + f(chance) + " " + killedByPlayer + " " + seed);
                    for (Entity entity : level.added) {
                        ItemStack stack = ((ItemEntity) entity).getItem();
                        line.append(" ").append(net.minecraft.core.registries.BuiltInRegistries.ITEM.getKey(stack.getItem()))
                            .append(":").append(stack.getDamageValue());
                    }
                    out.println(line);
                }
            }
        }
    }
}
