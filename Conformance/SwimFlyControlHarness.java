import java.io.DataOutputStream;
import java.io.OutputStream;
import java.lang.reflect.Field;
import java.nio.file.Files;
import java.nio.file.Path;
import java.util.List;
import java.util.Random;
import java.util.zip.GZIPOutputStream;

import net.minecraft.SharedConstants;
import net.minecraft.core.BlockPos;
import net.minecraft.server.Bootstrap;
import net.minecraft.server.level.ServerLevel;
import net.minecraft.world.entity.Entity;
import net.minecraft.world.entity.EntitySpawnReason;
import net.minecraft.world.entity.EntityType;
import net.minecraft.world.entity.EntityTypes;
import net.minecraft.world.entity.Mob;
import net.minecraft.world.entity.ai.control.FlyingMoveControl;
import net.minecraft.world.entity.ai.control.MoveControl;
import net.minecraft.world.entity.ai.control.SmoothSwimmingMoveControl;
import net.minecraft.world.entity.ai.navigation.PathNavigation;
import net.minecraft.world.level.pathfinder.Node;
import net.minecraft.world.phys.Vec3;

/**
 * Commits what vanilla's {@code SmoothSwimmingMoveControl}, {@code FlyingMoveControl} and
 * {@code AbstractFish.FishMoveControl} write in one tick, over seeded random states, for
 * SwimFlyControlConformanceTest to replay.
 * <p>
 * Each control is run on a real mob created on SpawningHarness's stub level, whose navigation is given a
 * one node path so it is not done. The fish's eyes are never in water here (the fluid tracker is empty),
 * so its 0.005 rise is not covered; everything after it is.
 */
public final class SwimFlyControlHarness {
    public static void main(String[] args) throws Exception {
        SharedConstants.tryDetectVersion();
        Bootstrap.bootStrap();
        SpawningHarness.registries = Harness.buildRegistryAccess();
        ServerLevel level = SpawningHarness.serverLevel();

        Random random = new Random(26_3L);
        String[] kinds = {"smooth", "flying", "fish"};
        int perKind = 60;

        try (OutputStream raw = Files.newOutputStream(Path.of(args[0]));
             GZIPOutputStream zipped = new GZIPOutputStream(raw);
             DataOutputStream out = new DataOutputStream(zipped)) {
            out.writeBytes("MCSFC1");
            out.writeInt(kinds.length * perKind);
            for (String kind : kinds) {
                for (int i = 0; i < perKind; i++) {
                    EntityType<?> type = switch (kind) {
                        case "flying" -> EntityTypes.PARROT;
                        case "fish" -> EntityTypes.COD;
                        default -> EntityTypes.DOLPHIN;
                    };
                    Mob mob = (Mob) type.create(level, EntitySpawnReason.NATURAL);
                    MoveControl control = switch (kind) {
                        case "flying" -> new FlyingMoveControl(mob, 10, false);
                        case "fish" -> (MoveControl) fishControl(mob);
                        default -> new SmoothSwimmingMoveControl(mob, 85, 10, 0.02F, 0.1F, true);
                    };

                    double x = random.nextDouble() * 16 - 8, y = random.nextDouble() * 8, z = random.nextDouble() * 16 - 8;
                    float yaw = random.nextFloat() * 720 - 360, pitch = random.nextFloat() * 180 - 90;
                    float speed = random.nextFloat() * 0.3f;
                    double vx = random.nextGaussian() * 0.1, vy = random.nextGaussian() * 0.1, vz = random.nextGaussian() * 0.1;
                    boolean inWater = random.nextBoolean();
                    boolean onGround = random.nextBoolean();
                    double wx = x + random.nextGaussian() * 4, wy = y + random.nextGaussian() * 2, wz = z + random.nextGaussian() * 4;
                    if (i % 10 == 0) {
                        wx = x;
                        wz = z;
                    }
                    if (i % 15 == 0) {
                        wy = y;
                    }
                    double modifier = 0.5 + random.nextDouble();
                    boolean moveTo = i % 7 != 3;

                    mob.setPos(x, y, z);
                    mob.setYRot(yaw);
                    mob.setXRot(pitch);
                    mob.yBodyRot = yaw;
                    mob.yHeadRot = yaw;
                    mob.setSpeed(speed);
                    mob.setDeltaMovement(vx, vy, vz);
                    setField(Entity.class, mob, "wasTouchingWater", inWater);
                    setField(Entity.class, mob, "onGround", onGround);
                    PathNavigation navigation = mob.getNavigation();
                    setField(PathNavigation.class, navigation, "path",
                        new net.minecraft.world.level.pathfinder.Path(List.of(new Node(0, 0, 0)), BlockPos.ZERO, true));
                    if (moveTo) {
                        control.setWantedPosition(wx, wy, wz, modifier);
                    }

                    out.writeUTF(kind);
                    out.writeUTF(EntityType.getKey(type).toString());
                    out.writeDouble(x);
                    out.writeDouble(y);
                    out.writeDouble(z);
                    out.writeFloat(yaw);
                    out.writeFloat(pitch);
                    out.writeFloat(speed);
                    out.writeDouble(vx);
                    out.writeDouble(vy);
                    out.writeDouble(vz);
                    out.writeBoolean(inWater);
                    out.writeBoolean(onGround);
                    out.writeBoolean(moveTo);
                    out.writeDouble(wx);
                    out.writeDouble(wy);
                    out.writeDouble(wz);
                    out.writeDouble(modifier);

                    control.tick();

                    out.writeFloat(mob.getYRot());
                    out.writeFloat(mob.getXRot());
                    out.writeFloat(mob.yBodyRot);
                    out.writeFloat(mob.yHeadRot);
                    out.writeFloat(mob.getSpeed());
                    out.writeFloat(mob.xxa);
                    out.writeFloat(mob.yya);
                    out.writeFloat(mob.zza);
                    Vec3 v = mob.getDeltaMovement();
                    out.writeDouble(v.x);
                    out.writeDouble(v.y);
                    out.writeDouble(v.z);
                    out.writeBoolean(mob.isNoGravity());
                }
            }
        }

        System.out.println("Wrote " + kinds.length * perKind + " control ticks to " + args[0]);
    }

    /** {@code AbstractFish.FishMoveControl} is private; it is the cod's own move control. */
    private static Object fishControl(Mob mob) {
        return mob.getMoveControl();
    }

    private static void setField(Class<?> type, Object on, String name, Object value) throws ReflectiveOperationException {
        Field field = type.getDeclaredField(name);
        field.setAccessible(true);
        field.set(on, value);
    }
}
