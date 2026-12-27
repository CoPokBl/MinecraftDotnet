using ManagedServer.Damage;
using ManagedServer.Entities.Types;
using ManagedServer.Entities.Types.Monsters;
using ManagedServer.Entities.Types.Projectiles;
using ManagedServer.Fluids;
using ManagedServer.Inventories;
using ManagedServer.Items;
using ManagedServer.Loot;
using ManagedServer.Worlds;
using Minecraft.Data.Enchantments;
using Minecraft.Data.EnchantmentEffects.Types;
using Minecraft.Data.GameTests;
using Minecraft.Data.Generated;
using Minecraft.Data.Loot;
using Minecraft.Data.Sounds;
using Minecraft.Packets.Play.ClientBound;
using Minecraft.Registry;
using Minecraft.Schemas;
using Minecraft.Schemas.Items;
using Minecraft.Schemas.Sound;
using Minecraft.Schemas.Vec;

namespace ManagedServer.Projectiles;

/// <summary>
/// <c>BowItem</c>, <c>ProjectileWeaponItem</c> and <c>ArrowItem</c>: what drawing a bow is worth, which
/// ammunition it takes and how much, and the arrows it makes. Shared by the player's bow and a
/// skeleton's.
/// </summary>
public static class ProjectileWeapons {
    /// <summary><c>BowItem.MAX_DRAW_DURATION</c>.</summary>
    public const int MaxDrawDuration = 20;

    /// <summary>
    /// <c>BowItem.getPowerForTime</c>: a quadratic ease that reaches full power at twenty ticks. Float
    /// throughout, so a draw of a whole second is exactly one.
    /// </summary>
    public static float GetPowerForTime(int timeHeld) {
        float pow = timeHeld / 20.0f;
        pow = (pow * pow + pow * 2.0f) / 3.0f;
        if (pow > 1.0f) {
            pow = 1.0f;
        }

        return pow;
    }

    /// <summary><c>ProjectileWeaponItem.ARROW_ONLY</c>: the <c>minecraft:arrows</c> item tag.</summary>
    public static bool IsArrow(Entity entity, ItemStack stack) {
        if (stack.IsAir()) {
            return false;
        }

        MinecraftRegistry registry = entity.Server.Registry;
        return registry.Items.Tags.Contains(registry, MonsterTags.ArrowItems, stack.Type.Identifier);
    }

    /// <summary>
    /// <c>Player.getProjectile</c> for a bow: an arrow in either hand, the off hand first, then the first in
    /// the inventory in vanilla's container order, and in creative a plain arrow from nowhere. The slot is
    /// the stack's place in <see cref="PlayerInventory"/>, or null for the creative arrow.
    /// </summary>
    public static (ItemStack Stack, int? Slot) FindPlayerAmmo(Player player) {
        if (IsArrow(player, player.GetItemInHand(Hand.OffHand))) {
            return (player.GetItemInHand(Hand.OffHand), PlayerInventory.OffhandSlot);
        }

        if (IsArrow(player, player.GetItemInHand(Hand.MainHand))) {
            return (player.GetItemInHand(Hand.MainHand), PlayerInventory.HotbarSlot1 + player.ActiveHotbarSlot);
        }

        foreach (int slot in VanillaContainerOrder) {
            ItemStack stack = player.Inventory[slot];
            if (IsArrow(player, stack)) {
                return (stack, slot);
            }
        }

        return player.GameMode == GameMode.Creative ? (new ItemStack(Item.Arrow), null) : (ItemStack.Air, null);
    }

    /// <summary>
    /// Vanilla's inventory indices 0 to 40 (the hotbar, the main inventory, the armour from the feet up,
    /// the off hand) as this inventory numbers them.
    /// </summary>
    private static readonly int[] VanillaContainerOrder = [
        ..PlayerInventory.HotbarSlots,
        ..Enumerable.Range(PlayerInventory.RegularInventoryStartIndex, 27),
        PlayerInventory.BootsSlot, PlayerInventory.LeggingsSlot, PlayerInventory.ChestplateSlot, PlayerInventory.HelmetSlot,
        PlayerInventory.OffhandSlot
    ];

    /// <summary>
    /// <c>BowItem.releaseUsing</c>: let go after <paramref name="timeHeld"/> ticks. Under a tenth of power it
    /// does nothing; otherwise it draws the ammunition (Multishot's extras are free), fires each arrow
    /// along the player's look, wears the bow a point an arrow, and plays the shot. A full draw is a crit.
    /// Returns whether anything was fired.
    /// </summary>
    public static bool ReleaseBow(Player player, Hand hand, int timeHeld) {
        if (player.World is not { } world) {
            return false;
        }

        ItemStack bow = player.GetItemInHand(hand);
        (ItemStack ammo, int? slot) = FindPlayerAmmo(player);
        if (ammo.IsAir()) {
            return false;
        }

        float pow = GetPowerForTime(timeHeld);
        if (pow < 0.1) {
            return false;
        }

        List<ItemStack> fired = Draw(world, bow, ammo, slot, player);
        if (fired.Count > 0) {
            Shoot(world, player, hand, bow, fired, pow * 3.0f, 1.0f, pow == 1.0f, (arrow, angle, power, uncertainty) =>
                arrow.ShootFromRotation(player.Pitch.DegreesF, player.Yaw.DegreesF + angle, 0.0f, power, uncertainty,
                    PlayerKnownMovement.Of(player), player.OnGround));
        }

        player.SendToSelfAndViewers(new ClientBoundSoundEffectPacket(SoundType.ArrowShoot, SoundCategory.Players,
            player.Position, 1.0f, 1.0f / (world.Random.NextFloat() * 0.4f + 1.2f) + pow * 0.5f, System.Random.Shared.NextInt64()));
        return true;
    }

    /// <summary>
    /// <c>ProjectileWeaponItem.draw</c>: one stack per projectile Multishot asks for, the first spent from
    /// <paramref name="ammo"/> and the rest free copies.
    /// </summary>
    private static List<ItemStack> Draw(World world, ItemStack weapon, ItemStack ammo, int? slot, Player shooter) {
        int count = (int)EnchantmentHelper.ModifyFilteredValue(ConditionalValueEnchantmentEffect.ProjectileCount, weapon,
            EntityContext(world, shooter), 1, shooter.Random);
        List<ItemStack> drawn = new(count);
        for (int i = 0; i < count; i++) {
            ItemStack stack = UseAmmo(world, weapon, ammo, slot, shooter, i > 0);
            if (!stack.IsAir()) {
                drawn.Add(stack);
            }
        }

        return drawn;
    }

    /// <summary>
    /// <c>ProjectileWeaponItem.useAmmo</c>. Infinity, creative and Multishot's extra arrows spend nothing
    /// and fire an intangible copy nobody can pick up; otherwise the arrows come off the stack.
    /// </summary>
    private static ItemStack UseAmmo(World world, ItemStack weapon, ItemStack ammo, int? slot, Player holder, bool forceInfinite) {
        int ammoToUse = !forceInfinite && holder.GameMode != GameMode.Creative
            ? EnchantmentHelper.ProcessAmmoUse(weapon, ammo, 1, world.Random, world.Server.Registry)
            : 0;
        if (ammoToUse > ammo.Count) {
            return ItemStack.Air;
        }

        if (ammoToUse == 0) {
            return ammo.WithCount(1).With(DataComponent.IntangibleProjectile, None.Value);
        }

        if (slot is { } index) {
            holder.Inventory[index] = ammo.SubtractCount(ammoToUse);
        }

        return ammo.WithCount(ammoToUse);
    }

    /// <summary>
    /// <c>ProjectileWeaponItem.shoot</c>: the arrows fanned symmetrically over Multishot's spread, one point
    /// of wear each until the weapon breaks.
    /// </summary>
    private static void Shoot(World world, LivingEntity shooter, Hand hand, ItemStack weapon, List<ItemStack> projectiles,
        float power, float uncertainty, bool isCrit, Action<Projectile, float, float, float> shootProjectile) {
        float maxAngle = EnchantmentHelper.ModifyFilteredValue(ConditionalValueEnchantmentEffect.ProjectileSpread, weapon,
            EntityContext(world, shooter), 0.0f, shooter.Random);
        float angleStep = projectiles.Count == 1 ? 0.0f : 2.0f * maxAngle / (projectiles.Count - 1);
        float angleOffset = (projectiles.Count - 1) % 2 * angleStep / 2.0f;
        float direction = 1.0f;

        for (int i = 0; i < projectiles.Count; i++) {
            ItemStack projectile = projectiles[i];
            float angle = angleOffset + direction * ((i + 1) / 2) * angleStep;
            direction = -direction;

            AbstractArrow arrow = CreateArrow(projectile, shooter, weapon);
            if (isCrit) {
                arrow.CritArrow = true;
            }

            shootProjectile(arrow, angle, power, uncertainty);
            Spawn(world, arrow, projectile);

            if (shooter.HurtAndBreak(hand, 1)) {
                break;
            }
        }
    }

    /// <summary>
    /// <c>ArrowItem.createArrow</c> and its overrides: a spectral arrow for a spectral arrow, an
    /// <see cref="Arrow"/> for anything else, starting a tenth of a block below the shooter's eyes.
    /// </summary>
    public static AbstractArrow CreateArrow(ItemStack ammo, LivingEntity owner, ItemStack? weapon) {
        ItemStack single = ammo.WithCount(1);
        AbstractArrow arrow = ammo.Type.Identifier == Item.SpectralArrow.Identifier
            ? new SpectralArrow(single, weapon)
            : new Arrow(EntityType.Arrow, single, weapon);
        arrow.Position = new Vec3<double>(owner.Position.X, EyeY(owner) - 0.1f, owner.Position.Z);
        arrow.Owner = owner;
        return arrow;
    }

    /// <summary>
    /// <c>Projectile.spawnProjectile</c>'s tail: into the world, then <c>applyOnProjectileSpawned</c>,
    /// which is where Flame sets a bow's arrow alight. The arrow's own enchantments are never read, since
    /// no vanilla arrow can carry any.
    /// </summary>
    public static void Spawn(World world, Projectile projectile, ItemStack pickupItem) {
        world.Spawn(projectile);
        if (projectile is AbstractArrow { FiredFromWeapon: { } weapon } arrow
            && weapon.Type.Identifier != pickupItem.Type.Identifier) {
            float seconds = EnchantmentHelper.ProjectileIgniteSeconds(weapon, EntityContext(world, arrow));
            if (seconds > 0) {
                EntityFluids.IgniteForTicks(arrow, Mth.Floor(seconds * 20.0f));
            }
        }
    }

    /// <summary>
    /// <c>AbstractSkeleton.performRangedAttack</c>: an arrow from the bow hand aimed a third of the way up
    /// the target, lifted by a fifth of the horizontal distance for the drop, at 1.6 with the difficulty's
    /// spread.
    /// </summary>
    public static AbstractArrow PerformMobBowAttack(Monster shooter, LivingEntity target, float power,
        Difficulty difficulty, Func<ItemStack, float, ItemStack, AbstractArrow>? getArrow = null) {
        World world = shooter.World!;
        Hand hand = WeaponHoldingHand(shooter, Item.Bow.Identifier);
        ItemStack bow = shooter.GetItemInHand(hand);
        ItemStack projectile = shooter.GetProjectile(bow);
        AbstractArrow arrow = getArrow != null ? getArrow(projectile, power, bow) : GetMobArrow(shooter, projectile, power, bow, difficulty);

        double xd = target.Position.X - shooter.Position.X;
        double yd = target.Position.Y + target.BbHeight * 0.3333333333333333 - arrow.Position.Y;
        double zd = target.Position.Z - shooter.Position.Z;
        double distanceToTarget = Math.Sqrt(xd * xd + zd * zd);
        arrow.Shoot(xd, yd + distanceToTarget * 0.2f, zd, 1.6f, RangedAttackUncertainty(difficulty));
        Spawn(world, arrow, projectile);

        shooter.SendToViewers(new ClientBoundSoundEffectPacket(SoundType.SkeletonShoot, SoundCategory.Hostile,
            shooter.Position, 1.0f, 1.0f / (shooter.Random.NextFloat() * 0.4f + 0.8f), System.Random.Shared.NextInt64()));
        return arrow;
    }

    /// <summary><c>ProjectileUtil.getMobArrow</c>: the arrow, worth what the draw and the difficulty make it.</summary>
    public static AbstractArrow GetMobArrow(LivingEntity mob, ItemStack projectile, float power, ItemStack? weapon,
        Difficulty difficulty) {
        AbstractArrow arrow = CreateArrow(projectile, mob, weapon);
        arrow.SetBaseDamageFromMob(power, difficulty);
        return arrow;
    }

    /// <summary><c>RangedAttackMob.rangedAttackUncertainty</c>: fourteen less four a difficulty step.</summary>
    public static float RangedAttackUncertainty(Difficulty difficulty) {
        return 14 - (int)difficulty * 4;
    }

    /// <summary><c>ProjectileUtil.getWeaponHoldingHand</c>: the main hand if it holds the weapon, otherwise the off hand.</summary>
    public static Hand WeaponHoldingHand(LivingEntity mob, Identifier weapon) {
        return mob.GetItemInHand(Hand.MainHand).Type.Identifier == weapon ? Hand.MainHand : Hand.OffHand;
    }

    /// <summary><c>Entity.getEyeY</c>: the eye height is a float upstream and only the sum widens.</summary>
    public static double EyeY(Entity entity) {
        float eye = entity is Player player ? (float)player.EyeHeight : (float)entity.Type.EyeHeight;
        return entity.Position.Y + eye;
    }

    /// <summary><c>Enchantment.entityContext</c>: the entity as <c>this</c>, at its own position.</summary>
    private static LootContext EntityContext(World world, Entity entity) {
        MinecraftRegistry registry = world.Server.Registry;
        return new LootContext(null, entity.Position.ToBlockPos(), entity.Random, registry) {
            ThisEntity = new LootEntityView(entity, registry),
            Origin = entity.Position
        };
    }
}
