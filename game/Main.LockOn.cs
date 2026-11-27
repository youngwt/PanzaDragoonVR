#nullable enable
using Godot;
using PanzaDragoonVR.Logic;

namespace PanzaDragoonVR;

/// <summary>
/// The gun's lock-on, in VR only, Rez style, on the left controller's top (index) trigger that also fires the bolts:
/// held past <see cref="LockOn.HoldSeconds"/>, <see cref="LockOn"/> locks each cube the reticle is over, up to
/// <see cref="LockOn.MaxLocks"/>, each marked by the reticle's last frame, red, as the disc draws it (or, with the drawn
/// ring, an orange-red ring like the reticle), that stays on it; released, one
/// homing laser per lock curves out from the left controller's aim point and destroys its cube on arrival. Losing the
/// focus or the left controller's tracking drops the locks without firing. The lasers are drawn from a fixed pool of
/// bright unlit cyan sticks along their curves, the author's own shapes.
/// </summary>
public partial class Main
{
    /// <summary>A laser's width and height, in metres.</summary>
    private const float LaserWidth = 0.05f;

    /// <summary>The sticks a laser's trail is drawn with, head first.</summary>
    private const int LaserTrailSegments = 5;

    /// <summary>How much of its curve a laser's trail covers behind its head, as a share of the whole flight.</summary>
    private const float LaserTrail = 0.15f;

    /// <summary>The lasers' colour: a bright cyan, unlike the bolts' yellow. Built in, not a tuning setting.</summary>
    private static readonly Color LaserColour = new(0.3f, 1f, 1f);

    private readonly LockOn _lockOn = new();

    // The cubes the lasers landed on this frame.
    private readonly bool[] _cubesLanded = new bool[CubeFlight.Count];

    private MeshInstance3D[]? _lockMarks;
    private ShaderMaterial[]? _lockMarkMaterials;
    private MeshInstance3D[]? _laserPool;

    /// <summary>Builds the lock marks and the lasers' pool, all hidden. Called only once OpenXR has started.</summary>
    private void StartLockOn()
    {
        _lockMarks = new MeshInstance3D[LockOn.MaxLocks];
        _lockMarkMaterials = new ShaderMaterial[LockOn.MaxLocks];
        for (int i = 0; i < _lockMarks.Length; i++)
        {
            (_lockMarks[i], _lockMarkMaterials[i]) = BuildRing($"LockMark{i}");
            AddChild(_lockMarks[i]);
        }

        ShowLockMarkLook();

        // A stick one metre long, scaled along its length to each piece of the trail.
        var mesh = new BoxMesh { Size = new Vector3(LaserWidth, LaserWidth, 1) };
        var material = new StandardMaterial3D
        {
            ShadingMode = BaseMaterial3D.ShadingModeEnum.Unshaded,
            AlbedoColor = LaserColour,
        };
        _laserPool = new MeshInstance3D[LockOn.MaxLasers * LaserTrailSegments];
        for (int i = 0; i < _laserPool.Length; i++)
        {
            _laserPool[i] = new MeshInstance3D
            {
                Name = $"Laser{i}",
                Mesh = mesh,
                MaterialOverride = material,
                CastShadow = GeometryInstance3D.ShadowCastingSetting.Off,
                TopLevel = true,
                Visible = false,
            };
            AddChild(_laserPool[i]);
        }
    }

    /// <summary>
    /// One frame of the lock-on, after the shots: the lasers moved on and the cubes they land on destroyed; the trigger
    /// read, while the session has the focus and the left controller is tracked, locking from the reticle's pick and,
    /// on its release, firing the lasers, or the locks dropped when it cannot be read; the marks and the lasers drawn.
    /// </summary>
    private void DriveLockOn(double delta)
    {
        if (_lockMarks == null || _laserPool == null)
        {
            return;
        }

        CubeFlock cubes = Cubes;
        FillCubes(cubes);
        if (_lockOn.Advance(delta, _cubesPresent, _cubesLanded) > 0)
        {
            for (int i = 0; i < CubeFlight.Count; i++)
            {
                if (_cubesLanded[i])
                {
                    cubes.Destroy(i);
                    _cubesPresent[i] = false;
                }
            }
        }

        XRController3D hand = LeftHand;
        if (!CanReadLeftHand(hand))
        {
            // The hand's position is stale, so nothing is fired from it.
            _lockOn.Drop();
        }
        else if (_lockOn.Trigger(hand.IsButtonPressed("trigger_click"), delta, _aimedCube, _cubesPresent))
        {
            Transform3D aim = hand.GlobalTransform;
            Vector3 barrel = Gun.Barrel;
            Vector3 up = aim.Basis.Y;
            _lockOn.Release(
                aim.Origin.X, aim.Origin.Y, aim.Origin.Z, barrel.X, barrel.Y, barrel.Z, up.X, up.Y, up.Z);
        }

        StepReticle(delta);
        PlaceLockMarks();
        DrawLasers();
    }

    /// <summary>
    /// Draws every lock mark as the disc's last reticle frame, untinted, or with the drawn ring as an orange-red ring:
    /// when the marks are built and whenever the folder's reticle frames change.
    /// </summary>
    private void ShowLockMarkLook()
    {
        if (_lockMarks == null || _lockMarkMaterials == null)
        {
            return;
        }

        Color tint = _reticleImages == null ? ReticleOnTarget : ReticleOffTarget;
        for (int i = 0; i < _lockMarks.Length; i++)
        {
            ShowLook(_lockMarks[i], _lockMarkMaterials[i], ReticleFrames.Last, tint);
        }
    }

    /// <summary>Shows a mark on each locked cube, at the reticle's distance on the line from the head to it and facing the head, and hides the rest.</summary>
    private void PlaceLockMarks()
    {
        MeshInstance3D[] marks = _lockMarks!;
        Transform3D camera = Camera.GlobalTransform;
        var head = new ReticlePoint(camera.Origin.X, camera.Origin.Y, camera.Origin.Z);
        for (int i = 0; i < marks.Length; i++)
        {
            if (i >= _lockOn.LockCount)
            {
                marks[i].Visible = false;
                continue;
            }

            ReticlePoint at = LockOn.MarkAt(head, _cubeCentres[_lockOn.LockAt(i)]);
            marks[i].GlobalTransform = FacingHead(new Vector3(at.X, at.Y, at.Z), camera);
            marks[i].Visible = true;
        }
    }

    /// <summary>
    /// Shows each laser in flight as a trail of pool sticks along its curve to its cube's centre now, from its head
    /// back <see cref="LaserTrail"/> of the flight (less while it has just left the gun), and hides the rest.
    /// </summary>
    private void DrawLasers()
    {
        MeshInstance3D[] pool = _laserPool!;
        int used = 0;
        for (int l = 0; l < _lockOn.LaserCount; l++)
        {
            Laser laser = _lockOn.LaserAt(l);
            ReticlePoint end = _cubeCentres[laser.Cube];
            float head = laser.Progress;
            float tail = Mathf.Max(0, head - LaserTrail);
            if (head - tail < 1e-4f)
            {
                continue;
            }

            Vector3 from = Point(laser.PointAt(head, end));
            for (int s = 1; s <= LaserTrailSegments; s++)
            {
                Vector3 to = Point(laser.PointAt(head - (head - tail) * s / LaserTrailSegments, end));
                Vector3 along = from - to;
                float length = along.Length();
                if (length < 1e-4f)
                {
                    break;
                }

                Vector3 direction = along / length;
                Vector3 up = Mathf.Abs(direction.Y) > 0.99f ? Vector3.Forward : Vector3.Up;
                Basis basis = Basis.LookingAt(direction, up) * Basis.FromScale(new Vector3(1, 1, length));
                pool[used].GlobalTransform = new Transform3D(basis, (from + to) / 2);
                pool[used].Visible = true;
                used++;
                from = to;
            }
        }

        for (int i = used; i < pool.Length; i++)
        {
            pool[i].Visible = false;
        }
    }

    private static Vector3 Point(ReticlePoint p) => new(p.X, p.Y, p.Z);
}
