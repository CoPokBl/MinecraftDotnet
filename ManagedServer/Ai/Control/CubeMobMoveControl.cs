using ManagedServer.Entities.Types.Monsters;
using Attribute = Minecraft.Data.Generated.Attribute;

namespace ManagedServer.Ai.Control;

/// <summary>
/// <c>AbstractCubeMob.CubeMobMoveControl</c>: a cube turns towards a heading it was given rather than a
/// point, and only moves by jumping. On the ground a move request counts the jump delay down; when it
/// runs out the cube jumps with the speed set, and on every other grounded tick it stands still. In the
/// air it keeps the speed, which is what carries it forwards.
/// </summary>
public class CubeMobMoveControl : MoveControl {
    private readonly AbstractCubeMob _cube;
    private float _yRot;
    private int _jumpDelay;
    private bool _isAggressive;

    /// <summary>
    /// The starting heading is vanilla's <c>180.0F * getYRot() / (float)Math.PI</c>, a conversion the
    /// wrong way round; the yaw is zero when it runs, so it is zero either way.
    /// </summary>
    public CubeMobMoveControl(AbstractCubeMob cube) : base(cube) {
        _cube = cube;
        _yRot = 180.0f * cube.Yaw.DegreesF / (float)Math.PI;
    }

    /// <summary>Ticks left until the next jump, vanilla's <c>jumpDelay</c>.</summary>
    public int JumpDelayLeft => _jumpDelay;

    public float Heading => _yRot;

    public void SetDirection(float yRot, bool isAggressive) {
        _yRot = yRot;
        _isAggressive = isAggressive;
    }

    public void SetWantedMovement(double speedModifier) {
        SpeedModifier = speedModifier;
        CurrentOperation = Operation.MoveTo;
    }

    public override void Tick() {
        _cube.Yaw = Minecraft.Schemas.Angle.FromDegrees(RotLerp(_cube.Yaw.DegreesF, _yRot, 90.0f));
        _cube.HeadYaw = _cube.Yaw;
        _cube.BodyYaw = _cube.Yaw;

        if (CurrentOperation != Operation.MoveTo) {
            _cube.Zza = 0.0f;
            return;
        }

        CurrentOperation = Operation.Wait;
        float speed = (float)(SpeedModifier * _cube.GetAttributeValue(Attribute.MovementSpeed));

        if (!_cube.OnGround) {
            _cube.Speed = speed;
            return;
        }

        _cube.Speed = speed;
        if (_jumpDelay-- <= 0) {
            _jumpDelay = _cube.JumpDelay();
            if (_isAggressive) {
                _jumpDelay /= 3;
            }

            _cube.JumpControl.Jump();
            _cube.PlayCubeSound(_cube.JumpSound, _cube.SoundVolume, _cube.SoundPitch());
        }
        else {
            _cube.Xxa = 0.0f;
            _cube.Zza = 0.0f;
            _cube.Speed = 0.0f;
        }
    }
}
