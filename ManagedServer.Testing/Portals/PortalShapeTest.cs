using Minecraft.Data.Generated;
using Minecraft.Portals;
using Minecraft.Schemas.Vec;
using Axis = Minecraft.Data.Generated.BlockTypes.NetherPortalBlock.Axis;

namespace ManagedServer.Testing.Portals;

/// <summary>
/// <c>PortalShape</c> over frames built in a world. What the frame search accepts and refuses, and the
/// bottom left corner it measures from, which is the end of the interior towards east or north because
/// the search walks right as west or south.
/// </summary>
[TestFixture]
public class PortalShapeTest {
    private PortalScene _scene = null!;
    private static readonly Vec3<int> Interior = new(4, PortalScene.OverworldFloor + 2, 4);

    [SetUp]
    public void SetUp() {
        _scene = new PortalScene();
    }

    [TearDown]
    public void TearDown() => _scene.Server.Stop();

    [Test]
    public void TheSmallestFrameIsFoundFromItsEastEnd() {
        PortalScene.BuildFrame(_scene.Overworld, Interior, Axis.X, 2, 3);

        PortalShape? shape = PortalShape.FindEmptyPortalShape(_scene.Overworld, Interior, Axis.X);

        Assert.That(shape, Is.Not.Null);
        Assert.That(shape!.Width, Is.EqualTo(2));
        Assert.That(shape.Height, Is.EqualTo(3));
        Assert.That(shape.BottomLeft, Is.EqualTo(new Vec3<int>(Interior.X + 1, Interior.Y, Interior.Z)));
        Assert.That(shape.Axis, Is.EqualTo(Axis.X));
    }

    [Test]
    public void CornersAreNotPartOfTheFrame() {
        PortalScene.BuildFrame(_scene.Overworld, Interior, Axis.X, 3, 4, corners: false);

        PortalShape? shape = PortalShape.FindEmptyPortalShape(_scene.Overworld, Interior, Axis.X);

        Assert.That(shape?.Width, Is.EqualTo(3));
        Assert.That(shape?.Height, Is.EqualTo(4));
    }

    [Test]
    public void ANarrowFrameIsNotAPortal() {
        PortalScene.BuildFrame(_scene.Overworld, Interior, Axis.X, 1, 3);

        Assert.That(PortalShape.FindEmptyPortalShape(_scene.Overworld, Interior, Axis.X), Is.Null);
    }

    [Test]
    public void AShortFrameIsNotAPortal() {
        PortalScene.BuildFrame(_scene.Overworld, Interior, Axis.X, 2, 2);

        Assert.That(PortalShape.FindEmptyPortalShape(_scene.Overworld, Interior, Axis.X), Is.Null);
    }

    [Test]
    public void TheLargestFrameIsTwentyOneSquare() {
        PortalScene.BuildFrame(_scene.Overworld, Interior, Axis.Z, 21, 21);

        PortalShape? shape = PortalShape.FindEmptyPortalShape(_scene.Overworld, Interior, Axis.Z);

        Assert.That(shape?.Width, Is.EqualTo(21));
        Assert.That(shape?.Height, Is.EqualTo(21));
    }

    [Test]
    public void AFrameTwentyTwoWideIsNotAPortal() {
        PortalScene.BuildFrame(_scene.Overworld, Interior, Axis.X, 22, 3);

        Assert.That(PortalShape.FindEmptyPortalShape(_scene.Overworld, Interior, Axis.X), Is.Null);
    }

    [Test]
    public void ABlockInsideTheFrameStopsIt() {
        PortalScene.BuildFrame(_scene.Overworld, Interior, Axis.X, 2, 3);
        _scene.Overworld.SetBlock(Interior.WithY(Interior.Y + 1), Block.Stone);

        Assert.That(PortalShape.FindEmptyPortalShape(_scene.Overworld, Interior, Axis.X), Is.Null);
    }

    [Test]
    public void FireInsideTheFrameCountsAsEmpty() {
        PortalScene.BuildFrame(_scene.Overworld, Interior, Axis.X, 2, 3);
        _scene.Overworld.SetBlock(Interior.WithY(Interior.Y + 2), Block.Fire);

        Assert.That(PortalShape.FindEmptyPortalShape(_scene.Overworld, Interior, Axis.X), Is.Not.Null);
    }

    [Test]
    public void TheOtherAxisIsTriedWhenThePreferredOneFails() {
        PortalScene.BuildFrame(_scene.Overworld, Interior, Axis.Z, 2, 3);

        PortalShape? shape = PortalShape.FindEmptyPortalShape(_scene.Overworld, Interior, Axis.X);

        Assert.That(shape?.Axis, Is.EqualTo(Axis.Z));
        Assert.That(shape?.BottomLeft, Is.EqualTo(Interior));
    }

    [Test]
    public void AFilledFrameIsCompleteAndNotEmpty() {
        PortalScene.BuildFrame(_scene.Overworld, Interior, Axis.X, 2, 3);
        PortalShape.FindEmptyPortalShape(_scene.Overworld, Interior, Axis.X)!.CreatePortalBlocks(_scene.Overworld);

        Assert.That(PortalShape.FindAnyShape(_scene.Overworld, Interior, Axis.X).IsComplete(), Is.True);
        Assert.That(PortalShape.FindEmptyPortalShape(_scene.Overworld, Interior, Axis.X), Is.Null);
    }

    /// <summary>
    /// <c>getLargestRectangleAround</c> from any cell of a rectangle finds the whole of it, from the
    /// corner of least x and y.
    /// </summary>
    [Test]
    public void TheLargestRectangleIsTheWholePortal() {
        PortalScene.BuildFrame(_scene.Overworld, Interior, Axis.X, 4, 5);
        PortalShape.FindEmptyPortalShape(_scene.Overworld, Interior, Axis.X)!.CreatePortalBlocks(_scene.Overworld);

        uint portal = _scene.Overworld.GetBlock(Interior).StateId;
        FoundRectangle rectangle = BlockUtil.GetLargestRectangleAround(new Vec3<int>(Interior.X + 2, Interior.Y + 3, Interior.Z),
            true, 21, 21, p => _scene.Overworld.GetBlockOr(p, Block.Air).StateId == portal);

        Assert.That(rectangle, Is.EqualTo(new FoundRectangle(Interior, 4, 5)));
    }

    /// <summary>
    /// <c>getRelativePosition</c>: a player at the west edge of a three wide portal is at zero across,
    /// because the room it measures is the width less the player's own.
    /// </summary>
    [Test]
    public void RelativePositionIsMeasuredOverTheRoomLeft() {
        FoundRectangle rectangle = new(new Vec3<int>(0, 10, 5), 3, 3);

        Vec3<double> at = PortalShape.GetRelativePosition(rectangle, Axis.X, new Vec3<double>(0.3, 10.0, 5.5), 0.6f, 1.8f);

        Assert.That(at.X, Is.EqualTo(0.0).Within(1e-9));
        Assert.That(at.Y, Is.EqualTo(0.0));
        Assert.That(at.Z, Is.EqualTo(0.0));
    }
}
