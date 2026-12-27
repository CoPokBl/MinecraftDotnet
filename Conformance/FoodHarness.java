import java.io.FileOutputStream;
import java.io.OutputStreamWriter;
import java.io.PrintWriter;
import java.lang.reflect.Field;
import java.nio.charset.StandardCharsets;
import java.util.Random;
import java.util.zip.GZIPOutputStream;
import net.minecraft.SharedConstants;
import net.minecraft.core.Holder;
import net.minecraft.server.Bootstrap;
import net.minecraft.server.level.ServerLevel;
import net.minecraft.server.level.ServerPlayer;
import net.minecraft.util.Mth;
import net.minecraft.world.Difficulty;
import net.minecraft.world.damagesource.DamageSource;
import net.minecraft.world.damagesource.DamageSources;
import net.minecraft.world.entity.ai.attributes.Attribute;
import net.minecraft.world.flag.FeatureFlags;
import net.minecraft.world.food.FoodData;
import net.minecraft.world.food.FoodProperties;
import net.minecraft.world.level.gamerules.GameRules;

/**
 * Drives the real FoodData through scripted sequences and writes down every state it passes through,
 * for ManagedServer.Testing/Food/FoodDataConformanceTest.cs.
 *
 * FoodData.tick takes a ServerPlayer and reads the difficulty and the natural_health_regeneration rule
 * off its level. Neither can be built without a running server, so both are subclasses allocated without
 * running a constructor, overriding only what tick calls. What runs is vanilla's own: FoodData whole,
 * Player.isHurt, LivingEntity.heal and getMaxHealth. What is stubbed is storage (health is a field rather
 * than synched entity data, set through the same clamp setHealth applies) and the starvation hit, which
 * is counted and taken off as one point of health rather than run through hurtServer: the damage path is
 * not what this pins, and the C# side stubs it the same way.
 *
 * Line format, one scenario after another, all floats as their raw int bits:
 *   scenario name difficulty regen food saturation exhaustion timer health
 *   op args... => food saturation exhaustion timer health starves
 * where op is T (tick), X amount (addExhaustion), E food modifier (eat(int, float)),
 * F nutrition saturation (eat(FoodProperties)), H health, D difficulty, R regen.
 */
public class FoodHarness {
    static Difficulty difficulty = Difficulty.NORMAL;
    static GameRules regenOn;
    static GameRules regenOff;
    static boolean regen = true;

    public static class Level extends ServerLevel {
        Level() {
            super(null, null, null, null, null, null, false, 0L, null, false);
        }

        @Override
        public Difficulty getDifficulty() {
            return difficulty;
        }

        @Override
        public GameRules getGameRules() {
            return regen ? regenOn : regenOff;
        }
    }

    public static class Host extends ServerPlayer {
        float health;
        int starves;
        ServerLevel hostLevel;
        DamageSources sources;

        Host() {
            super(null, null, null, null);
        }

        @Override
        public ServerLevel level() {
            return hostLevel;
        }

        @Override
        public float getHealth() {
            return health;
        }

        @Override
        public void setHealth(float value) {
            health = Mth.clamp(value, 0.0F, this.getMaxHealth());
        }

        @Override
        public double getAttributeValue(Holder<Attribute> attribute) {
            return 20.0;
        }

        @Override
        public DamageSources damageSources() {
            return sources;
        }

        @Override
        public boolean hurtServer(ServerLevel level, DamageSource source, float amount) {
            starves++;
            setHealth(getHealth() - amount);
            return true;
        }
    }

    static Field exhaustionField;
    static Field timerField;
    static PrintWriter out;
    static FoodData food;
    static Host host;

    public static void main(String[] args) throws Exception {
        SharedConstants.tryDetectVersion();
        Bootstrap.bootStrap();

        regenOn = new GameRules(FeatureFlags.VANILLA_SET);
        regenOff = new GameRules(FeatureFlags.VANILLA_SET);
        regenOff.set(GameRules.NATURAL_HEALTH_REGENERATION, false, null);

        exhaustionField = FoodData.class.getDeclaredField("exhaustionLevel");
        exhaustionField.setAccessible(true);
        timerField = FoodData.class.getDeclaredField("tickTimer");
        timerField.setAccessible(true);

        out = new PrintWriter(new OutputStreamWriter(new GZIPOutputStream(new FileOutputStream(args[0])), StandardCharsets.US_ASCII));

        scripted();
        fuzz();

        out.close();
    }

    static void scenario(String name, Difficulty d, boolean r, int foodLevel, float saturation, float exhaustion, int timer, float health) throws Exception {
        difficulty = d;
        regen = r;
        food = new FoodData();
        food.setFoodLevel(foodLevel);
        food.setSaturation(saturation);
        exhaustionField.setFloat(food, exhaustion);
        timerField.setInt(food, timer);
        host = (Host)allocate(Host.class);
        host.hostLevel = (ServerLevel)allocate(Level.class);
        host.sources = (DamageSources)allocate(DamageSources.class);
        host.health = health;
        out.println("scenario " + name + " " + d.getId() + " " + (r ? 1 : 0) + " " + foodLevel + " " + bits(saturation) + " "
            + bits(exhaustion) + " " + timer + " " + bits(health));
    }

    static void ticks(int count) throws Exception {
        for (int i = 0; i < count; i++) {
            food.tick(host);
            record("T");
        }
    }

    static void exhaust(float amount) throws Exception {
        food.addExhaustion(amount);
        record("X " + bits(amount));
    }

    static void eat(int nutrition, float modifier) throws Exception {
        food.eat(nutrition, modifier);
        record("E " + nutrition + " " + bits(modifier));
    }

    static void eatFood(int nutrition, float saturation) throws Exception {
        food.eat(new FoodProperties(nutrition, saturation, false));
        record("F " + nutrition + " " + bits(saturation));
    }

    static void health(float value) throws Exception {
        host.health = value;
        record("H " + bits(value));
    }

    static void setDifficulty(Difficulty d) throws Exception {
        difficulty = d;
        record("D " + d.getId());
    }

    static void setRegen(boolean r) throws Exception {
        regen = r;
        record("R " + (r ? 1 : 0));
    }

    static void record(String op) throws Exception {
        out.println(op + " => " + food.getFoodLevel() + " " + bits(food.getSaturationLevel()) + " "
            + bits(exhaustionField.getFloat(food)) + " " + timerField.getInt(food) + " " + bits(host.health) + " " + host.starves);
    }

    static void scripted() throws Exception {
        // Saturated regeneration: half a heart every ten ticks, paid for out of saturation.
        scenario("saturated-regen", Difficulty.NORMAL, true, 20, 5.0F, 0.0F, 0, 10.0F);
        ticks(400);

        // Below a full bar but at 18 or more: a heart every eighty ticks for six exhaustion.
        scenario("slow-regen", Difficulty.NORMAL, true, 19, 0.0F, 0.0F, 0, 6.5F);
        ticks(1200);

        // A fractional saturation spent on the last heal.
        scenario("fractional-saturation", Difficulty.EASY, true, 20, 2.3F, 3.9F, 7, 19.0F);
        ticks(120);

        for (Difficulty d : Difficulty.values()) {
            scenario("starve-" + d.getSerializedName(), d, true, 0, 0.0F, 0.0F, 0, 20.0F);
            ticks(2000);
        }

        scenario("starve-regen-off", Difficulty.HARD, false, 0, 0.0F, 0.0F, 0, 4.0F);
        ticks(500);

        // Regeneration off with a full bar: the timer is reset rather than counted.
        scenario("regen-off-full", Difficulty.NORMAL, false, 20, 5.0F, 0.0F, 33, 10.0F);
        ticks(30);
        setRegen(true);
        ticks(30);

        // Exhaustion at exactly the drop does nothing; just over it takes saturation, then food.
        scenario("exhaustion-edges", Difficulty.NORMAL, true, 20, 1.0F, 0.0F, 0, 20.0F);
        exhaust(4.0F);
        ticks(1);
        exhaust(Math.ulp(4.0F));
        ticks(1);
        exhaust(4.0001F);
        ticks(1);
        exhaust(4.5F);
        ticks(1);
        exhaust(39.9F);
        exhaust(1.0F);
        ticks(12);

        // Peaceful never takes food for exhaustion.
        scenario("peaceful-drain", Difficulty.PEACEFUL, true, 10, 0.0F, 0.0F, 0, 20.0F);
        for (int i = 0; i < 10; i++) {
            exhaust(4.5F);
            ticks(1);
        }
        setDifficulty(Difficulty.EASY);
        exhaust(4.5F);
        ticks(1);

        // Eating clamps the food at twenty and the saturation at the food level it ends at.
        scenario("eat-clamps", Difficulty.NORMAL, true, 15, 2.0F, 0.0F, 0, 20.0F);
        eat(4, 0.3F);
        eat(8, 0.8F);
        eat(2, 1.2F);
        eatFood(5, 6.0F);
        eatFood(1, 0.6F);
        scenario("eat-from-empty", Difficulty.NORMAL, true, 0, 0.0F, 0.0F, 0, 20.0F);
        eat(1, 0.1F);
        eat(3, 1.0F);
        eatFood(4, 2.4F);
        eatFood(8, 12.8F);
        eatFood(20, 0.0F);
        eat(0, 0.6F);

        // A dead player is not hurt and does not heal.
        scenario("dead", Difficulty.HARD, true, 0, 0.0F, 0.0F, 0, 0.0F);
        ticks(200);
        scenario("dead-full", Difficulty.HARD, true, 20, 5.0F, 0.0F, 0, 0.0F);
        ticks(30);
    }

    static final Difficulty[] DIFFICULTIES = Difficulty.values();

    /** Random walks through every operation, so the branches meet each other in orders nobody wrote. */
    static void fuzz() throws Exception {
        Random random = new Random(0x46_6F_6F_64L);
        for (int s = 0; s < 60; s++) {
            scenario("fuzz-" + s, DIFFICULTIES[random.nextInt(4)], random.nextInt(4) != 0, random.nextInt(21),
                random.nextInt(3) == 0 ? 0.0F : random.nextFloat() * 20.0F, random.nextFloat() * 8.0F, random.nextInt(90),
                random.nextInt(5) == 0 ? 20.0F : random.nextInt(41) * 0.5F);
            int ops = 200 + random.nextInt(800);
            for (int i = 0; i < ops; i++) {
                int pick = random.nextInt(100);
                if (pick < 70) {
                    ticks(1);
                } else if (pick < 85) {
                    exhaust(random.nextInt(4) == 0 ? random.nextFloat() * 10.0F : random.nextFloat() * 0.3F);
                } else if (pick < 89) {
                    eat(random.nextInt(9), new float[]{0.1F, 0.3F, 0.6F, 0.8F, 1.0F, 1.2F}[random.nextInt(6)]);
                } else if (pick < 93) {
                    int nutrition = random.nextInt(11);
                    eatFood(nutrition, nutrition * random.nextFloat() * 2.4F);
                } else if (pick < 97) {
                    health(random.nextInt(41) * 0.5F + (random.nextInt(4) == 0 ? random.nextFloat() : 0.0F));
                } else if (pick < 99) {
                    setDifficulty(DIFFICULTIES[random.nextInt(4)]);
                } else {
                    setRegen(random.nextBoolean());
                }
            }
        }
    }

    static int bits(float value) {
        return Float.floatToRawIntBits(value);
    }

    static Object allocate(Class<?> type) throws Exception {
        Field f = sun.misc.Unsafe.class.getDeclaredField("theUnsafe");
        f.setAccessible(true);
        return ((sun.misc.Unsafe)f.get(null)).allocateInstance(type);
    }
}
