using ManagedServer.Portals;
using ManagedServer.Worlds;
using Minecraft.Data.Generated;
using Minecraft.Data.Generated.BlockTypes;
using Minecraft.Portals;
using Minecraft.Schemas.Vec;
using Axis = Minecraft.Data.Generated.BlockTypes.NetherPortalBlock.Axis;

namespace ManagedServer.Testing.Portals;

/// <summary>
/// <c>PortalForcer.createPortal</c> and <c>findClosestPortalPosition</c> in the scene's nether, a
/// netherrack floor whose top is y 64.
/// </summary>
[TestFixture]
public class PortalForcerTest {
    private static IEnumerable<Vec2<int>> All(World world) => world.LoadedChunks().ToArray();

    [Test]
    public void OnFlatGroundThePortalStandsOnTheFloorAtTheOrigin() {
        PortalScene scene = new();
        PortalScene.Load(scene.Nether, -2, 2);

        FoundRectangle? found = new PortalForcer(scene.Nether, new NetherPortalPoi(scene.Nether), All(scene.Nether))
            .CreatePortal(new Vec3<int>(0, 70, 0), Axis.X);

        Assert.That(found, Is.EqualTo(new FoundRectangle(new Vec3<int>(0, 65, 0), 2, 3)));
        Assert.That(scene.Nether.GetBlock(new Vec3<int>(-1, 64, 0)), Is.EqualTo(Block.Obsidian));
        Assert.That(scene.Nether.GetBlock(new Vec3<int>(2, 68, 0)), Is.EqualTo(Block.Obsidian));
        Assert.That(scene.Nether.GetBlock(new Vec3<int>(1, 67, 0)), Is.EqualTo(Block.NetherPortal with { AxisValue = Axis.X }));
        scene.Server.Stop();
    }

    /// <summary>
    /// <c>Level.getHeight</c> of a chunk that is not loaded is the bottom of the world, and the origin's
    /// own column is read through it before any block of that chunk is, so with nothing loaded the
    /// origin column finds only bedrock height and the portal goes one column east.
    /// </summary>
    [Test]
    public void TheFirstColumnOfAChunkThatWasNotLoadedIsPassedOver() {
        PortalScene scene = new();
        PortalScene.Load(scene.Nether, -2, 2);

        FoundRectangle? found = new PortalForcer(scene.Nether, new NetherPortalPoi(scene.Nether), [])
            .CreatePortal(new Vec3<int>(0, 70, 0), Axis.X);

        Assert.That(found?.MinCorner, Is.EqualTo(new Vec3<int>(1, 65, 0)));
        scene.Server.Stop();
    }

    /// <summary>
    /// With nowhere to stand within sixteen blocks, the portal is built in the air at y 70 with an
    /// obsidian platform under it, one block back along its axis.
    /// </summary>
    [Test]
    public void InTheVoidAPlatformIsBuilt() {
        PortalScene scene = new(emptyNether: true);
        PortalScene.Load(scene.Nether, -2, 2);

        FoundRectangle? found = new PortalForcer(scene.Nether, new NetherPortalPoi(scene.Nether), All(scene.Nether))
            .CreatePortal(new Vec3<int>(0, 30, 0), Axis.Z);

        Assert.That(found, Is.EqualTo(new FoundRectangle(new Vec3<int>(0, 70, -1), 2, 3)));
        for (int box = -1; box <= 1; box++) {
            Assert.That(scene.Nether.GetBlock(new Vec3<int>(-box, 69, 0)), Is.EqualTo(Block.Obsidian));
        }

        Assert.That(scene.Nether.GetBlock(new Vec3<int>(0, 70, 0)), Is.EqualTo(Block.NetherPortal with { AxisValue = Axis.Z }));
        scene.Server.Stop();
    }

    [Test]
    public void TheClosestKnownPortalWinsAndTheLowerOneATie() {
        PortalScene scene = new();
        PortalScene.Load(scene.Nether, -2, 2);
        NetherPortalPoi poi = new(scene.Nether);
        Vec3<int> near = new(3, 70, 0), far = new(9, 70, 0), low = new(-3, 66, 0), high = new(-3, 74, 0);
        foreach (Vec3<int> pos in new[] { near, far, low, high }) {
            scene.Nether.SetBlock(pos, Block.NetherPortal);
            poi.BlockChanged(pos, Block.Air, Block.NetherPortal);
        }

        PortalForcer forcer = new(scene.Nether, poi, All(scene.Nether));

        Assert.That(forcer.FindClosestPortalPosition(new Vec3<int>(0, 70, 0), toNether: true), Is.EqualTo(near));
        Assert.That(forcer.FindClosestPortalPosition(new Vec3<int>(-3, 70, 0), toNether: true), Is.EqualTo(low));
        Assert.That(forcer.FindClosestPortalPosition(new Vec3<int>(40, 70, 0), toNether: true), Is.Null,
            "sixteen blocks is the reach going into the nether");
        Assert.That(forcer.FindClosestPortalPosition(new Vec3<int>(40, 70, 0), toNether: false), Is.EqualTo(far));
        scene.Server.Stop();
    }

    /// <summary>The index learns about a chunk's portals when the chunk loads, not only from writes.</summary>
    [Test]
    public void AScannedChunkFindsItsPortals() {
        PortalScene scene = new();
        PortalScene.Load(scene.Nether, 0, 0);
        scene.Nether.SetBlock(new Vec3<int>(5, 70, 5), Block.NetherPortal);

        NetherPortalPoi poi = new(scene.Nether);
        poi.ScanChunk(scene.Nether, new Vec2<int>(0, 0));

        Assert.That(poi.InSquare(new Vec3<int>(0, 0, 0), 16), Is.EqualTo(new[] { new Vec3<int>(5, 70, 5) }));
        scene.Server.Stop();
    }

    [Test]
    public void TheSpiralStartsAtTheCentreAndCoversTheSquare() {
        List<Vec3<int>> spiral = PortalForcer.SpiralAround(Vec3<int>.Zero, 2, Minecraft.Schemas.BlockFace.PosX,
            Minecraft.Schemas.BlockFace.PosZ).ToList();

        Assert.That(spiral[0], Is.EqualTo(Vec3<int>.Zero));
        Assert.That(spiral[1], Is.EqualTo(new Vec3<int>(1, 0, 0)));
        Assert.That(spiral[2], Is.EqualTo(new Vec3<int>(1, 0, 1)));
        Assert.That(spiral.Distinct().Count(), Is.EqualTo(spiral.Count));
        Assert.That(spiral.All(p => Math.Abs(p.X) <= 2 && Math.Abs(p.Z) <= 2), Is.True);
    }
}
