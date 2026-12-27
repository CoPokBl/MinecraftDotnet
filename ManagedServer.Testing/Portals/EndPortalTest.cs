using ManagedServer.Entities.Types;
using ManagedServer.Features.Impl;
using ManagedServer.Portals;
using Minecraft.Data.Generated;
using Minecraft.Data.Generated.BlockTypes;
using Minecraft.Packets.Play.ClientBound;
using Minecraft.Packets.Play.ServerBound;
using Minecraft.Schemas;
using Minecraft.Schemas.Items;
using Minecraft.Schemas.Vec;

namespace ManagedServer.Testing.Portals;

/// <summary>
/// Filling a stronghold's frame ring with eyes, and the trips in and out of the end that an end portal
/// makes, with the scene's world spawn at 8 0 8 on the overworld floor.
/// </summary>
[TestFixture]
public class EndPortalTest {
    private static readonly Vec3<int> Interior = new(20, PortalScene.OverworldFloor + 1, 20);
    private static readonly Vec3<int> Spawn = new(8, PortalScene.OverworldFloor + 1, 8);

    private static PortalScene Scene() {
        PortalScene scene = new();
        scene.Server.FeatureHandler.AddFeature(new EnderEyeFeature());
        scene.Server.FeatureHandler.AddFeature(new EndPortalFeature(scene.End, [scene.Overworld],
            () => new WorldSpawn(scene.Overworld, Spawn)));
        return scene;
    }

    private static void ClickWithEye(Player player, Vec3<int> frame) {
        player.SetItemInHand(Hand.MainHand, new ItemStack(Item.EnderEye, 1));
        player.HandlePacket(new ServerBoundUseItemOnPacket {
            ActiveHand = Hand.MainHand,
            Position = frame,
            Face = BlockFace.PosY,
            CursorPosition = new Vec3<float>(0.5f, 1f, 0.5f),
            InsideBlock = false,
            WorldBorderHit = false,
            Sequence = 1
        });
    }

    private static void BuildRing(PortalScene scene, int eyes) {
        int placed = 0;
        foreach ((Vec3<int> pos, EndPortalFrameBlock frame) in PortalScene.EndFrameRing(Interior)) {
            scene.Overworld.SetBlock(pos, frame with { Eye = placed++ < eyes });
        }
    }

    private static int EndPortalBlocks(PortalScene scene) {
        return PortalScene.CountPortalBlocks(scene.Overworld, Interior - new Vec3<int>(2, 0, 2),
            Interior + new Vec3<int>(4, 0, 4), Block.EndPortal.Identifier);
    }

    [Test]
    public void TheLastEyeOpensThePortalInsideTheRing() {
        PortalScene scene = Scene();
        BuildRing(scene, 11);
        Player player = scene.NewPlayer(scene.Overworld, new Vec3<double>(18.5, 1, 18.5),
            out PortalScene.RecordingConnection connection);
        (Vec3<int> last, _) = PortalScene.EndFrameRing(Interior)[11];

        ClickWithEye(player, last);

        Assert.That(scene.Overworld.GetBlock(last), Is.InstanceOf<EndPortalFrameBlock>()
            .With.Property(nameof(EndPortalFrameBlock.Eye)).True);
        Assert.That(EndPortalBlocks(scene), Is.EqualTo(9));
        for (int x = 0; x < 3; x++) {
            for (int z = 0; z < 3; z++) {
                Assert.That(scene.Overworld.GetBlock(Interior + new Vec3<int>(x, 0, z)), Is.EqualTo(Block.EndPortal));
            }
        }

        lock (connection.Sent) {
            Assert.That(connection.Sent.OfType<ClientBoundWorldEventPacket>()
                .Single(p => p.Event == LevelEvents.SoundEndPortalSpawn).Location, Is.EqualTo(Interior + new Vec3<int>(1, 0, 1)));
        }

        Assert.That(player.GetItemInHand(Hand.MainHand).IsAir(), Is.True);
        scene.Server.Stop();
    }

    [Test]
    public void AFrameMissingAnEyeOpensNothing() {
        PortalScene scene = Scene();
        BuildRing(scene, 10);
        Player player = scene.NewPlayer(scene.Overworld, new Vec3<double>(18.5, 1, 18.5), out _);

        ClickWithEye(player, PortalScene.EndFrameRing(Interior)[10].Pos);

        Assert.That(EndPortalBlocks(scene), Is.EqualTo(0));
        scene.Server.Stop();
    }

    /// <summary>A frame facing outwards is not the pattern, whatever its eye.</summary>
    [Test]
    public void AFrameFacingTheWrongWayOpensNothing() {
        PortalScene scene = Scene();
        BuildRing(scene, 12);
        (Vec3<int> pos, EndPortalFrameBlock frame) = PortalScene.EndFrameRing(Interior)[0];
        scene.Overworld.SetBlock(pos, frame with { Eye = false, Facing = Minecraft.Schemas.Blocks.BlockEnums.Direction.North });
        Player player = scene.NewPlayer(scene.Overworld, new Vec3<double>(18.5, 1, 18.5), out _);

        ClickWithEye(player, pos);

        Assert.That(EndPortalBlocks(scene), Is.EqualTo(0));
        scene.Server.Stop();
    }

    /// <summary>
    /// Anything that is not a player arrives a block above the platform's obsidian, and the platform is
    /// built as it comes.
    /// </summary>
    [Test]
    public void AMobGoesToThePlatformWhichIsBuiltForIt() {
        PortalScene scene = Scene();
        scene.Overworld.SetBlock(Interior, Block.EndPortal);
        LivingEntity zombie = new(EntityType.Zombie) { Position = new Vec3<double>(20.5, Interior.Y + 0.5, 20.5) };
        zombie.SetWorld(scene.Overworld);

        Assert.That(scene.TickUntil(() => ReferenceEquals(zombie.World, scene.End)), Is.True);

        Assert.That(zombie.Position, Is.EqualTo(new Vec3<double>(100.5, 50, 0.5)));
        Assert.That(zombie.Yaw.DegreesF, Is.EqualTo(90f));
        for (int dx = -2; dx <= 2; dx++) {
            for (int dz = -2; dz <= 2; dz++) {
                Assert.That(scene.End.GetBlock(new Vec3<int>(100 + dx, 48, dz)), Is.EqualTo(Block.Obsidian));
                Assert.That(scene.End.GetBlock(new Vec3<int>(100 + dx, 49, dz)).Air, Is.True);
                Assert.That(scene.End.GetBlock(new Vec3<int>(100 + dx, 51, dz)).Air, Is.True);
            }
        }

        scene.Server.Stop();
    }

    /// <summary>
    /// A portal fires as the entity's box reaches down into its slab, six to twelve pixels up, and not
    /// for an entity standing on the floor beside it a block higher.
    /// </summary>
    [Test]
    public void TheTopOfThePortalCellIsNotThePortal() {
        PortalScene scene = Scene();
        scene.Overworld.SetBlock(Interior, Block.EndPortal);
        LivingEntity zombie = new(EntityType.Zombie) { Position = new Vec3<double>(20.5, Interior.Y + 0.8, 20.5) };
        zombie.SetWorld(scene.Overworld);

        for (int i = 0; i < 10; i++) {
            scene.Tick();
        }

        Assert.That(zombie.World, Is.SameAs(scene.Overworld));
        scene.Server.Stop();
    }

    /// <summary>
    /// A player arrives a block lower than a mob, on the obsidian, and their first way out plays the
    /// credits: they are not moved until their client asks to respawn, and then they come home with
    /// everything they carried.
    /// </summary>
    [Test]
    public void APlayerGoesInAndComesOutThroughTheCredits() {
        PortalScene scene = Scene();
        scene.Overworld.SetBlock(Interior, Block.EndPortal);
        Player player = scene.NewPlayer(scene.Overworld, new Vec3<double>(20.5, Interior.Y + 0.5, 20.5),
            out PortalScene.RecordingConnection connection);
        player.Inventory.SetHotbarItem(3, new ItemStack(Item.Diamond, 5));

        Assert.That(scene.TickUntil(() => ReferenceEquals(player.World, scene.End)), Is.True);
        Assert.That(player.Position, Is.EqualTo(new Vec3<double>(100.5, 49, 0.5)));

        PortalScene.Load(scene.End, 6, 6);
        scene.End.SetBlock(new Vec3<int>(102, 49, 2), Block.EndPortal);
        player.Position = new Vec3<double>(102.5, 49.5, 2.5);

        Assert.That(scene.TickUntil(() => {
            lock (connection.Sent) {
                return connection.Sent.OfType<ClientBoundGameEventPacket>().Any(p => p.Event == GameEvent.WinGame);
            }
        }), Is.True);
        for (int i = 0; i < 10; i++) {
            scene.Tick();
        }

        Assert.That(player.World, Is.SameAs(scene.End), "the credits roll before anything moves");
        Assert.That(EndPortal.SeenCredits(player), Is.True);

        player.HandlePacket(new ServerBoundClientStatusPacket { Action = ServerBoundClientStatusPacket.StatusAction.Respawn });

        Assert.That(player.World, Is.SameAs(scene.Overworld));
        Assert.That(player.Position, Is.EqualTo(new Vec3<double>(8.5, 1, 8.5)));
        Assert.That(player.Inventory.GetHotbarItem(3).Count, Is.EqualTo(5));
        lock (connection.Sent) {
            Assert.That(connection.Sent.OfType<ClientBoundRespawnPacket>().Last().DataKept,
                Is.EqualTo(ClientBoundRespawnPacket.DataKeptTypes.Attributes));
        }

        scene.Server.Stop();
    }

    /// <summary>Once the credits have been seen, the exit is an ordinary portal straight to the spawn.</summary>
    [Test]
    public void APlayerWhoHasSeenTheCreditsGoesStraightHome() {
        PortalScene scene = Scene();
        PortalScene.Load(scene.End, 6, 6);
        scene.End.SetBlock(new Vec3<int>(102, 49, 2), Block.EndPortal);
        Player player = scene.NewPlayer(scene.End, new Vec3<double>(102.5, 49.5, 2.5),
            out PortalScene.RecordingConnection connection);
        player.SetTag(EndPortal.SeenCreditsTag, true);

        Assert.That(scene.TickUntil(() => ReferenceEquals(player.World, scene.Overworld)), Is.True);
        Assert.That(player.Position, Is.EqualTo(new Vec3<double>(8.5, 1, 8.5)));
        lock (connection.Sent) {
            Assert.That(connection.Sent.OfType<ClientBoundGameEventPacket>().Any(p => p.Event == GameEvent.WinGame), Is.False);
        }

        scene.Server.Stop();
    }

    /// <summary>
    /// Anything else leaving the end lands on top of the world spawn's column, with the spawn's rotation
    /// added to its own.
    /// </summary>
    [Test]
    public void AMobLeavingTheEndLandsOnTopOfTheSpawn() {
        PortalScene scene = Scene();
        PortalScene.Load(scene.End, 6, 6);
        scene.End.SetBlock(new Vec3<int>(102, 49, 2), Block.EndPortal);
        scene.Overworld.SetBlock(new Vec3<int>(8, 1, 8), Block.Stone);
        LivingEntity zombie = new(EntityType.Zombie) { Position = new Vec3<double>(102.5, 49.5, 2.5) };
        zombie.SetWorld(scene.End);

        Assert.That(scene.TickUntil(() => ReferenceEquals(zombie.World, scene.Overworld)), Is.True);
        Assert.That(zombie.Position, Is.EqualTo(new Vec3<double>(8.5, 2, 8.5)));
        scene.Server.Stop();
    }
}
