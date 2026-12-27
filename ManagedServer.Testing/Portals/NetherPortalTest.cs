using ManagedServer.Entities.Types;
using ManagedServer.Features.Basic;
using ManagedServer.Features.Impl;
using ManagedServer.Portals;
using Minecraft.Data.Blocks;
using Minecraft.Data.Generated;
using Minecraft.Data.Generated.BlockTypes;
using Minecraft.Packets.Play.ClientBound;
using Minecraft.Packets.Play.ServerBound;
using Minecraft.Placement;
using Minecraft.Schemas;
using Minecraft.Schemas.Items;
using Minecraft.Schemas.Vec;
using Axis = Minecraft.Data.Generated.BlockTypes.NetherPortalBlock.Axis;

namespace ManagedServer.Testing.Portals;

/// <summary>
/// Lighting, collapsing and travelling through a nether portal, with <see cref="NetherPortalFeature"/>
/// linking the scene's overworld and nether.
/// </summary>
[TestFixture]
public class NetherPortalTest {
    /// <summary>
    /// Scaled by eight this is (10, 0), well inside the nether's loaded floor, and the frame's interior
    /// x 80 and 81 straddles nothing.
    /// </summary>
    private static readonly Vec3<int> Interior = new(80, PortalScene.OverworldFloor + 1, 0);

    private static PortalScene Linked(bool emptyNether = false) {
        PortalScene scene = new(emptyNether);
        scene.Server.FeatureHandler.AddFeature(new NetherPortalFeature(new NetherPortalLink(scene.Overworld, scene.Nether)));
        PortalScene.Load(scene.Overworld, 4, 5);
        return scene;
    }

    private static int PortalBlocksAround(PortalScene scene, Vec3<int> interior) {
        return PortalScene.CountPortalBlocks(scene.Overworld, interior - new Vec3<int>(3, 3, 3),
            interior + new Vec3<int>(5, 6, 3), Block.NetherPortal.Identifier);
    }

    [Test]
    public void FireInAFrameOpensIt() {
        PortalScene scene = Linked();
        PortalScene.BuildFrame(scene.Overworld, Interior, Axis.X, 2, 3);

        scene.Overworld.SetBlock(Interior, Block.Fire);

        Assert.That(PortalBlocksAround(scene, Interior), Is.EqualTo(6));
        Assert.That(scene.Overworld.GetBlock(Interior), Is.EqualTo(Block.NetherPortal with { AxisValue = Axis.X }));
        scene.Server.Stop();
    }

    [Test]
    public void FireInAWorldNoLinkHoldsDoesNotOpenIt() {
        PortalScene scene = new();
        scene.Server.FeatureHandler.AddFeature(new VanillaPlacementRulesFeature());
        PortalScene.BuildFrame(scene.Overworld, new Vec3<int>(4, 1, 4), Axis.X, 2, 3);

        scene.Overworld.SetBlock(new Vec3<int>(4, 1, 4), Block.Fire);

        Assert.That(scene.Overworld.GetBlock(new Vec3<int>(4, 1, 4)).Identifier, Is.EqualTo(Block.Fire.Identifier));
        Assert.That(scene.Server.PortalBlocks.IsEmpty, Is.True);
        scene.Server.Stop();
    }

    /// <summary>A bare server has no fire rule and no portal: fire is a block like any other.</summary>
    [Test]
    public void ABareServerHasNoPortals() {
        PortalScene scene = new();
        PortalScene.BuildFrame(scene.Overworld, new Vec3<int>(4, 1, 4), Axis.X, 2, 3);

        scene.Overworld.SetBlock(new Vec3<int>(4, 1, 4), Block.Fire);

        Assert.That(scene.Overworld.GetBlock(new Vec3<int>(4, 1, 4)).Identifier, Is.EqualTo(Block.Fire.Identifier));
        Assert.That(scene.Server.BlockPlacementRules.IsEmpty, Is.True);
        Assert.That(scene.Server.PortalBlocks.IsEmpty, Is.True);
        scene.Server.Stop();
    }

    [Test]
    public void BreakingTheFrameCollapsesThePortal() {
        PortalScene scene = Linked();
        PortalScene.BuildFrame(scene.Overworld, Interior, Axis.X, 2, 3);
        scene.Overworld.SetBlock(Interior, Block.Fire);

        scene.Overworld.SetBlock(new Vec3<int>(Interior.X - 1, Interior.Y + 1, Interior.Z), Block.Air);

        Assert.That(PortalBlocksAround(scene, Interior), Is.EqualTo(0));
        scene.Server.Stop();
    }

    /// <summary>A change across the portal's plane is not a change to the frame and breaks nothing.</summary>
    [Test]
    public void ABlockPlacedAgainstThePortalFaceLeavesItStanding() {
        PortalScene scene = Linked();
        PortalScene.BuildFrame(scene.Overworld, Interior, Axis.X, 2, 3);
        scene.Overworld.SetBlock(Interior, Block.Fire);

        scene.Overworld.SetBlock(new Vec3<int>(Interior.X, Interior.Y, Interior.Z + 1), Block.Stone);

        Assert.That(PortalBlocksAround(scene, Interior), Is.EqualTo(6));
        scene.Server.Stop();
    }

    [Test]
    public void FlintAndSteelOnTheFrameFloorLightsIt() {
        PortalScene scene = Linked();
        scene.Server.FeatureHandler.AddFeature(new FlintAndSteelFeature());
        PortalScene.BuildFrame(scene.Overworld, Interior, Axis.X, 2, 3);
        Player player = scene.NewPlayer(scene.Overworld, new Vec3<double>(80.5, 1, 3.5), out _);
        player.Yaw = Angle.FromDegrees(180);
        player.SetItemInHand(Hand.MainHand, new ItemStack(Item.FlintAndSteel, 1));

        player.HandlePacket(new ServerBoundUseItemOnPacket {
            ActiveHand = Hand.MainHand,
            Position = Interior.WithY(Interior.Y - 1),
            Face = BlockFace.PosY,
            CursorPosition = new Vec3<float>(0.5f, 1f, 0.5f),
            InsideBlock = false,
            WorldBorderHit = false,
            Sequence = 1
        });

        Assert.That(PortalBlocksAround(scene, Interior), Is.EqualTo(6));
        Assert.That(player.GetItemInHand(Hand.MainHand).GetStructOrNull(DataComponent.Damage), Is.EqualTo(1));
        scene.Server.Stop();
    }

    /// <summary>
    /// A mob goes through on the tick after it touches the portal, comes out in a portal built for it at
    /// an eighth of the distance, and is then on a three hundred tick cooldown that standing in the exit
    /// keeps topping up.
    /// </summary>
    [Test]
    public void AMobTravelsToTheNetherIntoABuiltPortalAndBack() {
        PortalScene scene = Linked();
        PortalScene.BuildFrame(scene.Overworld, Interior, Axis.X, 2, 3);
        scene.Overworld.SetBlock(Interior, Block.Fire);

        LivingEntity zombie = new(EntityType.Zombie) { Position = new Vec3<double>(81.0, Interior.Y, 0.5) };
        zombie.SetWorld(scene.Overworld);

        Assert.That(scene.TickUntil(() => ReferenceEquals(zombie.World, scene.Nether)), Is.True);

        // In a portal in the nether, near an eighth of the way.
        Vec3<int> arrived = zombie.Position.ToBlockPos();
        Assert.That(scene.Nether.GetBlock(arrived), Is.InstanceOf<NetherPortalBlock>());
        Assert.That(Math.Abs(arrived.X - 10), Is.LessThanOrEqualTo(2));
        Assert.That(arrived.Y, Is.EqualTo(PortalScene.NetherFloor + 1));

        // Standing in the exit holds the cooldown up indefinitely.
        for (int i = 0; i < 320; i++) {
            scene.Tick();
        }

        Assert.That(zombie.World, Is.SameAs(scene.Nether));

        // Out of the portal for the cooldown, then back in, and home to the portal it left by.
        Vec3<double> inside = zombie.Position;
        zombie.Position = new Vec3<double>(inside.X, inside.Y, inside.Z + 4);
        for (int i = 0; i < 302; i++) {
            scene.Tick();
        }

        zombie.Position = inside;
        Assert.That(scene.TickUntil(() => ReferenceEquals(zombie.World, scene.Overworld)), Is.True);
        Assert.That(scene.Overworld.GetBlock(zombie.Position.ToBlockPos()), Is.InstanceOf<NetherPortalBlock>());
        Assert.That(PortalBlocksAround(scene, Interior), Is.EqualTo(6));
        Assert.That(PortalScene.CountPortalBlocks(scene.Nether, new Vec3<int>(-10, 60, -10), new Vec3<int>(30, 75, 10),
            Block.NetherPortal.Identifier), Is.EqualTo(6));
        scene.Server.Stop();
    }

    /// <summary>
    /// A player waits the eighty ticks, is sent a respawn packet into the nether, hears the travel sound,
    /// and keeps facing the way they walked in when the exit stands along the same axis.
    /// </summary>
    [Test]
    public void APlayerWaitsEightyTicksAndIsRespawnedIntoTheNether() {
        PortalScene scene = Linked();
        PortalScene.BuildFrame(scene.Overworld, Interior, Axis.X, 2, 3);
        scene.Overworld.SetBlock(Interior, Block.Fire);
        Player player = scene.NewPlayer(scene.Overworld, new Vec3<double>(81.0, Interior.Y, 0.5),
            out PortalScene.RecordingConnection connection);
        player.Yaw = Angle.FromDegrees(30);

        for (int i = 0; i < 81; i++) {
            scene.Tick();
        }

        Assert.That(player.World, Is.SameAs(scene.Overworld), "a player waits the whole delay");
        Assert.That(scene.TickUntil(() => ReferenceEquals(player.World, scene.Nether)), Is.True);

        lock (connection.Sent) {
            Assert.That(connection.Sent.OfType<ClientBoundRespawnPacket>().Single().DimensionName,
                Is.EqualTo((Identifier)"minecraft:the_nether"));
            Assert.That(connection.Sent.OfType<ClientBoundWorldEventPacket>().Count(p => p.Event == LevelEvents.SoundPortalTravel),
                Is.EqualTo(1));
        }

        Assert.That(player.Yaw.DegreesF, Is.EqualTo(30f).Within(1e-3));
        scene.Server.Stop();
    }

    /// <summary>A spectator never touches blocks, so a portal does nothing for one.</summary>
    [Test]
    public void ASpectatorIsNotCarried() {
        PortalScene scene = Linked();
        PortalScene.BuildFrame(scene.Overworld, Interior, Axis.X, 2, 3);
        scene.Overworld.SetBlock(Interior, Block.Fire);
        Player player = scene.NewPlayer(scene.Overworld, new Vec3<double>(81.0, Interior.Y, 0.5), out _);
        player.GameMode = GameMode.Spectator;

        for (int i = 0; i < 20; i++) {
            scene.Tick();
        }

        Assert.That(player.World, Is.SameAs(scene.Overworld));
        scene.Server.Stop();
    }
}
