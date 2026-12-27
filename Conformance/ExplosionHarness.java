import java.io.FileOutputStream;
import java.io.OutputStreamWriter;
import java.io.PrintWriter;
import java.lang.reflect.Constructor;
import java.lang.reflect.Field;
import java.lang.reflect.Method;
import java.nio.charset.StandardCharsets;
import java.util.ArrayList;
import java.util.HashMap;
import java.util.List;
import java.util.Map;
import java.util.Random;
import java.util.function.Predicate;
import java.util.zip.GZIPOutputStream;
import net.minecraft.SharedConstants;
import net.minecraft.core.BlockPos;
import net.minecraft.core.Holder;
import net.minecraft.core.HolderLookup;
import net.minecraft.core.particles.ExplosionParticleInfo;
import net.minecraft.core.particles.ParticleOptions;
import net.minecraft.core.registries.BuiltInRegistries;
import net.minecraft.core.registries.Registries;
import net.minecraft.resources.ResourceKey;
import net.minecraft.server.Bootstrap;
import net.minecraft.server.level.ServerLevel;
import net.minecraft.server.packs.PackType;
import net.minecraft.server.packs.repository.ServerPacksSource;
import net.minecraft.server.packs.resources.MultiPackResourceManager;
import net.minecraft.sounds.SoundEvent;
import net.minecraft.sounds.SoundSource;
import net.minecraft.util.RandomSource;
import net.minecraft.util.random.WeightedList;
import net.minecraft.world.damagesource.DamageSource;
import net.minecraft.world.entity.Entity;
import net.minecraft.world.entity.EntityType;
import net.minecraft.world.entity.EntityTypes;
import net.minecraft.world.entity.item.PrimedTnt;
import net.minecraft.world.flag.FeatureFlags;
import net.minecraft.world.item.ItemStack;
import net.minecraft.world.level.BlockGetter;
import net.minecraft.world.level.Explosion;
import net.minecraft.world.level.ExplosionDamageCalculator;
import net.minecraft.world.level.Level;
import net.minecraft.world.level.ServerExplosion;
import net.minecraft.world.level.block.Block;
import net.minecraft.world.level.block.Blocks;
import net.minecraft.world.level.block.state.BlockState;
import net.minecraft.world.level.block.state.properties.BlockStateProperties;
import net.minecraft.world.level.border.WorldBorder;
import net.minecraft.world.level.gameevent.GameEvent;
import net.minecraft.world.level.gamerules.GameRules;
import net.minecraft.world.level.levelgen.LegacyRandomSource;
import net.minecraft.world.level.material.FluidState;
import net.minecraft.world.level.storage.ValueInput;
import net.minecraft.world.level.storage.ValueOutput;
import net.minecraft.world.level.storage.loot.LootContext;
import net.minecraft.world.level.storage.loot.LootParams;
import net.minecraft.world.level.storage.loot.LootTable;
import net.minecraft.world.level.storage.loot.parameters.LootContextParamSets;
import net.minecraft.world.level.storage.loot.parameters.LootContextParams;
import net.minecraft.world.phys.AABB;
import net.minecraft.world.phys.Vec3;

/**
 * Runs the real ServerExplosion, getSeenPercent, PrimedTnt.tick and the block loot tables under an
 * explosion radius, and writes down what each answered, for
 * ManagedServer.Testing/Explosions/ExplosionConformanceTest.cs.
 *
 * Everything here takes a ServerLevel, so the level is a subclass allocated without a constructor that
 * answers what these reach: blocks off a map, the world height, the entities in a box, a random it is
 * handed (set into Level.random, which is what ServerExplosion reads, and returned by getRandom, which
 * is what PrimedTnt's constructor reads), a world border, game rules, and an explode that records its
 * call rather than running it. ServerExplosion itself is allocated the same way with its fields set, and
 * its private calculateExplodedPositions and hurtEntities are called reflectively.
 *
 * What runs is vanilla's own: the ray shell and its HashSet, getSeenPercent's clip against the real
 * collision shapes, hurtEntities with the default calculator, PrimedTnt's tick with the real Entity.move,
 * and the loot tables with every condition and function they use. The entities hurt are Probe, an Entity
 * subclass with the real type's dimensions that records what it was hit for, and a real PrimedTnt; no
 * LivingEntity is built, so explosion_knockback_resistance is not exercised and reads as zero.
 *
 * Line format, all doubles as Double.doubleToRawLongBits and floats as Float.floatToRawIntBits:
 *   B name                                       a scene; its blocks follow, everything else is air
 *   K x y z stateId                              0 takes an earlier block away
 *   X cx cy cz radius seed => next pos...        calculateExplodedPositions in order, then the next nextInt
 *   H cx cy cz radius                            a hurtEntities call; its entities follow
 *   N type x y z => seen damage|- dx dy dz       one entity, its seen percent, the hit and the push
 *   T x y z seed                                 a PrimedTnt lit at the position; its ticks follow
 *   t x y z dx dy dz onGround fuse               after each tick
 *   e cx cy cz power                             the explode it called
 *   L block radius seed => item*count...         the block's table rolled with an explosion radius
 */
public class ExplosionHarness {
    static final RandomSource[] RANDOM = new RandomSource[1];
    static final Map<BlockPos, BlockState> BLOCKS = new HashMap<>();
    static final List<Entity> ENTITIES = new ArrayList<>();
    static final List<String> EXPLODES = new ArrayList<>();
    static GameRules rules;
    static WorldBorder border;
    static HolderLookup.Provider lookup;
    static int nextId = 1;
    static net.minecraft.server.MinecraftServer server;

    public static class Stub extends ServerLevel {
        Stub() {
            super(null, null, null, null, null, null, false, 0L, null, false);
        }

        @Override
        public BlockState getBlockState(BlockPos pos) {
            if (isOutsideBuildHeight(pos)) {
                return Blocks.VOID_AIR.defaultBlockState();
            }
            return BLOCKS.getOrDefault(pos, Blocks.AIR.defaultBlockState());
        }

        @Override
        public FluidState getFluidState(BlockPos pos) {
            return getBlockState(pos).getFluidState();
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
        public RandomSource getRandom() {
            return RANDOM[0];
        }

        @Override
        public int getNextEntityId() {
            return nextId++;
        }

        @Override
        public BlockGetter getChunkForCollisions(int chunkX, int chunkZ) {
            return this;
        }

        /** Only for Entity.checkInsideBlocks, which asks it whether anyone is debugging block intersections. */
        @Override
        public net.minecraft.server.MinecraftServer getServer() {
            return server;
        }

        /** No chunk, which EntityFluidInteraction reads as no fluid nearby; the TNT scenes have none. */
        @Override
        public net.minecraft.world.level.chunk.ChunkAccess getChunk(int x, int z,
            net.minecraft.world.level.chunk.status.ChunkStatus status, boolean load) {
            return null;
        }

        @Override
        public net.minecraft.world.flag.FeatureFlagSet enabledFeatures() {
            return FeatureFlags.DEFAULT_FLAGS;
        }

        @Override
        public boolean isLoaded(BlockPos pos) {
            return true;
        }

        @Override
        public boolean isRainingAt(BlockPos pos) {
            return false;
        }

        @Override
        public WorldBorder getWorldBorder() {
            return border;
        }

        @Override
        public GameRules getGameRules() {
            return rules;
        }

        @Override
        public net.minecraft.core.RegistryAccess registryAccess() {
            return (net.minecraft.core.RegistryAccess) lookup;
        }

        @Override
        public List<Entity> getEntities(Entity except, AABB box, Predicate<? super Entity> selector) {
            List<Entity> found = new ArrayList<>();
            for (Entity entity : ENTITIES) {
                if (entity != except && entity.getBoundingBox().intersects(box) && selector.test(entity)) {
                    found.add(entity);
                }
            }
            return found;
        }

        @Override
        public void gameEvent(Holder<GameEvent> event, Vec3 pos, GameEvent.Context context) {
        }

        @Override
        public void gameEvent(Entity source, Holder<GameEvent> event, Vec3 pos) {
        }

        @Override
        public void gameEvent(Entity source, Holder<GameEvent> event, BlockPos pos) {
        }

        @Override
        public void explode(Entity source, DamageSource damageSource, ExplosionDamageCalculator damageCalculator,
                            double x, double y, double z, float r, boolean fire, Level.ExplosionInteraction interactionType,
                            ParticleOptions small, ParticleOptions large, WeightedList<ExplosionParticleInfo> blockParticles,
                            Holder<SoundEvent> explosionSound) {
            EXPLODES.add("e " + d(x) + " " + d(y) + " " + d(z) + " " + f(r));
        }
    }

    /** An entity with a real type's box and eyes, which writes down what it was hit for. */
    public static class Probe extends Entity {
        Float damage;

        Probe(EntityType<?> type, Level level) {
            super(type, level);
        }

        @Override
        protected void defineSynchedData(net.minecraft.network.syncher.SynchedEntityData.Builder entityData) {
        }

        @Override
        public boolean hurtServer(ServerLevel level, DamageSource source, float amount) {
            damage = amount;
            return true;
        }

        @Override
        protected void readAdditionalSaveData(ValueInput input) {
        }

        @Override
        protected void addAdditionalSaveData(ValueOutput output) {
        }
    }

    static Stub level;
    static PrintWriter out;

    public static void main(String[] args) throws Exception {
        SharedConstants.tryDetectVersion();
        Bootstrap.bootStrap();
        MultiPackResourceManager resources = new MultiPackResourceManager(PackType.SERVER_DATA,
            List.of(ServerPacksSource.createVanillaPackSource().fullResources()));
        EntityLootHarness.load(resources);
        lookup = EntityLootHarness.lookup;

        rules = new GameRules(FeatureFlags.VANILLA_SET);
        border = new WorldBorder();
        level = (Stub) EntityLootHarness.allocate(Stub.class);
        server = (net.minecraft.server.MinecraftServer) EntityLootHarness.allocate(net.minecraft.server.dedicated.DedicatedServer.class);
        setFinal(net.minecraft.server.MinecraftServer.class, server, "debugSubscribers",
            new net.minecraft.util.debug.ServerDebugSubscribers(server));
        RANDOM[0] = new LegacyRandomSource(0L);
        setFinal(Level.class, level, "damageSources",
            new net.minecraft.world.damagesource.DamageSources((net.minecraft.core.RegistryAccess) lookup));

        out = new PrintWriter(new OutputStreamWriter(new GZIPOutputStream(new FileOutputStream(args[0])), StandardCharsets.US_ASCII));

        floor();
        mixed("mixed", 20261111L, new Vec3(0.3, 0.7, -0.2));
        mixed("mixed2", 7L, new Vec3(0.0, 0.0, 0.0));
        pool();
        low();
        tnt();
        loot();

        out.close();
    }

    // ---------------------------------------------------------------- scenes

    static void scene(String name) {
        BLOCKS.clear();
        out.println("B " + name);
    }

    static void put(int x, int y, int z, BlockState state) {
        if (state.isAir()) {
            return;
        }
        BLOCKS.put(new BlockPos(x, y, z), state);
        out.println("K " + x + " " + y + " " + z + " " + Block.getId(state));
    }

    /** A stone floor at y -1, what TNT lit on the ground and a creeper on it stand on. */
    static void floor() throws Exception {
        scene("floor");
        for (int x = -14; x <= 14; x++) {
            for (int z = -14; z <= 14; z++) {
                put(x, -1, z, Blocks.STONE.defaultBlockState());
                put(x, -2, z, Blocks.DIRT.defaultBlockState());
            }
        }
        put(3, 0, 1, Blocks.OBSIDIAN.defaultBlockState());
        put(3, 1, 1, Blocks.OBSIDIAN.defaultBlockState());
        put(-2, 0, -3, Blocks.OAK_PLANKS.defaultBlockState());

        double tntY = 0.98F * 0.0625;
        for (float radius : new float[]{4.0F, 3.0F, 6.0F}) {
            for (long seed = 1; seed <= 3; seed++) {
                explode(new Vec3(0.5, tntY, 0.5), radius, seed);
            }
        }
        explode(new Vec3(-0.3, 0.0, 2.7), 3.0F, 9L);

        hurt(new Vec3(0.5, tntY, 0.5), 4.0F, new Object[][]{
            {EntityTypes.ZOMBIE, 2.5, 0.0, 0.5}, {EntityTypes.CREEPER, -1.2, 0.0, 3.4}, {EntityTypes.PIG, 4.5, 0.0, 1.5},
            {EntityTypes.PLAYER, 0.5, 0.0, -2.0}, {EntityTypes.CHICKEN, 6.0, 0.0, 6.0}, {EntityTypes.ZOMBIE, 0.5, 0.0, 0.5},
            {EntityTypes.TNT, 1.5, 0.0, 0.5}, {EntityTypes.ZOMBIE, 4.5, 0.0, 1.0}, {EntityTypes.ITEM, -3.0, 0.0, 0.2},
            {EntityTypes.PLAYER, 9.0, 0.0, 0.5}
        });
        hurt(new Vec3(0.2, 0.0, 0.9), 3.0F, new Object[][]{
            {EntityTypes.PLAYER, 1.0, 0.0, 1.0}, {EntityTypes.ZOMBIE, 3.5, 0.0, 1.5}, {EntityTypes.PIG, 5.5, 0.0, 1.5}
        });
    }

    static BlockState[] mixedPalette() {
        return new BlockState[]{
        Blocks.STONE.defaultBlockState(), Blocks.DIRT.defaultBlockState(), Blocks.OBSIDIAN.defaultBlockState(),
        Blocks.GLASS.defaultBlockState(), Blocks.WATER.defaultBlockState(), Blocks.OAK_PLANKS.defaultBlockState(),
        Blocks.TNT.defaultBlockState(), Blocks.SAND.defaultBlockState(), Blocks.LAVA.defaultBlockState(),
        Blocks.OAK_STAIRS.defaultBlockState().setValue(BlockStateProperties.WATERLOGGED, true),
        Blocks.COBBLESTONE.defaultBlockState(), Blocks.OAK_LEAVES.defaultBlockState(), Blocks.TORCH.defaultBlockState(),
        Blocks.OAK_FENCE.defaultBlockState(), Blocks.ANVIL.defaultBlockState(), Blocks.BEDROCK.defaultBlockState()
        };
    }

    /** A cube of a bit over half air and the rest a mix of resistances, fluids and odd shapes. */
    static void mixed(String name, long sceneSeed, Vec3 center) throws Exception {
        scene(name);
        Random random = new Random(sceneSeed);
        BlockState[] palette = mixedPalette();
        for (int x = -11; x <= 11; x++) {
            for (int y = -11; y <= 11; y++) {
                for (int z = -11; z <= 11; z++) {
                    if (random.nextInt(100) < 55 || (Math.abs(x) <= 1 && Math.abs(y) <= 1 && Math.abs(z) <= 1)) {
                        continue;
                    }
                    put(x, y, z, palette[random.nextInt(palette.length)]);
                }
            }
        }

        for (float radius : new float[]{4.0F, 6.0F, 2.5F}) {
            for (long seed = 1; seed <= 3; seed++) {
                explode(center, radius, seed * 31 + sceneSeed);
            }
        }

        // Enough rays that some end within a float rounding of a block boundary, which is the only place
        // the float constants of the step decide anything.
        Random centers = new Random(sceneSeed + 1);
        for (long seed = 1; seed <= 40; seed++) {
            Vec3 at = center.add(centers.nextDouble() - 0.5, centers.nextDouble() - 0.5, centers.nextDouble() - 0.5);
            explode(at, 3.0F + centers.nextFloat() * 4.0F, seed * 0x9E3779B97F4A7C15L);
        }

        hurt(center, 6.0F, new Object[][]{
            {EntityTypes.ZOMBIE, 2.5, -0.5, 0.5}, {EntityTypes.PLAYER, -1.5, -1.0, 1.25}, {EntityTypes.PIG, 0.75, 0.0, -2.5},
            {EntityTypes.CREEPER, 4.25, 1.0, 3.0}, {EntityTypes.TNT, -2.0, 0.5, -1.0}, {EntityTypes.CHICKEN, 0.1, 0.2, 0.3}
        });
    }

    /** Water from y -3 to 3 over a stone floor, which costs a ray its whole power in one block. */
    static void pool() throws Exception {
        scene("pool");
        for (int x = -12; x <= 12; x++) {
            for (int z = -12; z <= 12; z++) {
                put(x, -4, z, Blocks.STONE.defaultBlockState());
                for (int y = -3; y <= 3; y++) {
                    if (x == 0 && y == 0 && z == 0) {
                        continue;
                    }
                    put(x, y, z, Blocks.WATER.defaultBlockState());
                }
            }
        }
        explode(new Vec3(0.5, 0.5, 0.5), 4.0F, 5L);
        explode(new Vec3(0.5, 4.2, 0.5), 4.0F, 6L);
    }

    /** At the bottom of the world, where a ray stops at the build limit. */
    static void low() throws Exception {
        scene("low");
        for (int x = -6; x <= 6; x++) {
            for (int z = -6; z <= 6; z++) {
                put(x, -64, z, Blocks.BEDROCK.defaultBlockState());
                put(x, -63, z, Blocks.DEEPSLATE.defaultBlockState());
            }
        }
        explode(new Vec3(0.5, -62.0, 0.5), 4.0F, 8L);
        explode(new Vec3(0.5, -63.5, 0.5), 6.0F, 11L);
    }

    // ---------------------------------------------------------------- calls

    static ServerExplosion explosion(Vec3 center, float radius) throws Exception {
        ServerExplosion explosion = (ServerExplosion) EntityLootHarness.allocate(ServerExplosion.class);
        setFinal(ServerExplosion.class, explosion, "level", level);
        setFinal(ServerExplosion.class, explosion, "center", center);
        setFinal(ServerExplosion.class, explosion, "radius", radius);
        setFinal(ServerExplosion.class, explosion, "damageCalculator", new ExplosionDamageCalculator());
        setFinal(ServerExplosion.class, explosion, "blockInteraction", Explosion.BlockInteraction.DESTROY);
        setFinal(ServerExplosion.class, explosion, "hitPlayers", new HashMap<>());
        return explosion;
    }

    @SuppressWarnings("unchecked")
    static void explode(Vec3 center, float radius, long seed) throws Exception {
        RANDOM[0] = new LegacyRandomSource(seed);
        setFinal(Level.class, level, "random", RANDOM[0]);
        ServerExplosion explosion = explosion(center, radius);
        Method calculate = ServerExplosion.class.getDeclaredMethod("calculateExplodedPositions");
        calculate.setAccessible(true);
        List<BlockPos> positions = (List<BlockPos>) calculate.invoke(explosion);
        StringBuilder line = new StringBuilder("X " + d(center.x) + " " + d(center.y) + " " + d(center.z) + " "
            + f(radius) + " " + seed + " => " + RANDOM[0].nextInt());
        for (BlockPos pos : positions) {
            line.append(' ').append(pos.getX()).append(',').append(pos.getY()).append(',').append(pos.getZ());
        }
        out.println(line);
    }

    static void hurt(Vec3 center, float radius, Object[][] entities) throws Exception {
        ENTITIES.clear();
        RANDOM[0] = new LegacyRandomSource(1L);
        setFinal(Level.class, level, "random", RANDOM[0]);
        for (Object[] spec : entities) {
            EntityType<?> type = (EntityType<?>) spec[0];
            double x = (Double) spec[1], y = (Double) spec[2], z = (Double) spec[3];
            Entity entity;
            if (type == EntityTypes.TNT) {
                entity = new PrimedTnt(level, x, y, z, null);
                entity.setDeltaMovement(Vec3.ZERO);
            } else {
                entity = new Probe(type, level);
                entity.setPos(x, y, z);
            }
            ENTITIES.add(entity);
        }

        ServerExplosion explosion = explosion(center, radius);
        Method hurt = ServerExplosion.class.getDeclaredMethod("hurtEntities");
        hurt.setAccessible(true);
        hurt.invoke(explosion);

        out.println("H " + d(center.x) + " " + d(center.y) + " " + d(center.z) + " " + f(radius));
        for (Entity entity : ENTITIES) {
            Float damage = entity instanceof Probe probe ? probe.damage : null;
            Vec3 push = entity.getDeltaMovement();
            out.println("N " + EntityType.getKey(entity.getType()) + " " + d(entity.getX()) + " " + d(entity.getY()) + " "
                + d(entity.getZ()) + " => " + f(ServerExplosion.getSeenPercent(center, entity)) + " "
                + (damage == null ? "-" : Integer.toString(Float.floatToRawIntBits(damage))) + " "
                + d(push.x) + " " + d(push.y) + " " + d(push.z));
        }
        ENTITIES.clear();
    }

    /** Primed TNT on the floor, in the air, against a wall and in a pit, ticked until it goes. */
    static void tnt() throws Exception {
        scene("tnt");
        for (int x = -10; x <= 10; x++) {
            for (int z = -10; z <= 10; z++) {
                put(x, -1, z, Blocks.STONE.defaultBlockState());
            }
        }
        for (int y = 0; y <= 3; y++) {
            for (int z = -2; z <= 2; z++) {
                put(4, y, z, Blocks.STONE.defaultBlockState());
            }
        }
        for (int x = -5; x <= -3; x++) {
            for (int z = -5; z <= -3; z++) {
                BLOCKS.remove(new BlockPos(x, -1, z));
                out.println("K " + x + " -1 " + z + " 0");
                put(x, -3, z, Blocks.ICE.defaultBlockState());
            }
        }
        put(6, -1, 6, Blocks.SLIME_BLOCK.defaultBlockState());

        double[][] starts = {{0.5, 0.0, 0.5}, {0.5, 5.25, 0.5}, {3.4, 0.0, 0.5}, {-3.5, 0.0, -3.5}, {6.5, 3.0, 6.5}};
        for (double[] start : starts) {
            for (long seed = 1; seed <= 2; seed++) {
                EXPLODES.clear();
                RANDOM[0] = new LegacyRandomSource(seed);
                setFinal(Level.class, level, "random", RANDOM[0]);
                PrimedTnt tnt = new PrimedTnt(level, start[0], start[1], start[2], null);
                out.println("T " + d(start[0]) + " " + d(start[1]) + " " + d(start[2]) + " " + seed);
                for (int i = 0; i < 100 && !tnt.isRemoved(); i++) {
                    tnt.tick();
                    Vec3 v = tnt.getDeltaMovement();
                    out.println("t " + d(tnt.getX()) + " " + d(tnt.getY()) + " " + d(tnt.getZ()) + " " + d(v.x) + " "
                        + d(v.y) + " " + d(v.z) + " " + (tnt.onGround() ? 1 : 0) + " " + tnt.getFuse());
                }
                EXPLODES.forEach(out::println);
            }
        }
    }

    static void loot() throws Exception {
        BLOCKS.clear();
        int rolls = 0;
        for (Block block : BuiltInRegistries.BLOCK) {
            if (block.getLootTable().isEmpty()) {
                continue;
            }
            ResourceKey<LootTable> key = block.getLootTable().get();
            LootTable table = lookup.lookupOrThrow(Registries.LOOT_TABLE).get(key).map(Holder::value).orElse(null);
            if (table == null) {
                continue;
            }
            BlockState state = block.defaultBlockState();
            for (float radius : new float[]{1.0F, 3.0F, 6.0F}) {
                for (long n = 1; n <= 4; n++) {
                    // Spread, since the first float of a small seed is near 0.73 whatever the seed.
                    long seed = n * 0x9E3779B97F4A7C15L;
                    LootParams params = new LootParams.Builder(level)
                        .withParameter(LootContextParams.ORIGIN, Vec3.atCenterOf(BlockPos.ZERO))
                        .withParameter(LootContextParams.TOOL, ItemStack.EMPTY)
                        .withParameter(LootContextParams.BLOCK_STATE, state)
                        .withParameter(LootContextParams.EXPLOSION_RADIUS, radius)
                        .create(LootContextParamSets.BLOCK);
                    Constructor<LootContext> constructor = LootContext.class.getDeclaredConstructor(
                        LootParams.class, RandomSource.class, net.minecraft.core.HolderGetter.Provider.class);
                    constructor.setAccessible(true);
                    LootContext context = constructor.newInstance(params, RandomSource.create(seed), lookup);
                    List<ItemStack> drops = new ArrayList<>();
                    table.getRandomItems(context, drops::add);
                    StringBuilder line = new StringBuilder("L " + BuiltInRegistries.BLOCK.getKey(block) + " " + f(radius) + " " + seed + " =>");
                    for (ItemStack drop : drops) {
                        line.append(' ').append(BuiltInRegistries.ITEM.getKey(drop.getItem())).append('*').append(drop.getCount());
                    }
                    out.println(line);
                    rolls++;
                }
            }
        }
        System.out.println("explosion loot: " + rolls + " rolls");
    }

    // ---------------------------------------------------------------- plumbing

    static String d(double value) {
        return Long.toString(Double.doubleToRawLongBits(value));
    }

    static String f(float value) {
        return Integer.toString(Float.floatToRawIntBits(value));
    }

    static void setFinal(Class<?> owner, Object target, String name, Object value) throws Exception {
        Field field = owner.getDeclaredField(name);
        Field f = sun.misc.Unsafe.class.getDeclaredField("theUnsafe");
        f.setAccessible(true);
        sun.misc.Unsafe unsafe = (sun.misc.Unsafe) f.get(null);
        long offset = unsafe.objectFieldOffset(field);
        if (field.getType() == float.class) {
            unsafe.putFloat(target, offset, (Float) value);
        } else if (field.getType() == boolean.class) {
            unsafe.putBoolean(target, offset, (Boolean) value);
        } else {
            unsafe.putObject(target, offset, value);
        }
    }
}
