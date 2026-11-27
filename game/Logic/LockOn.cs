#nullable enable
using System;

namespace PanzaDragoonVR.Logic;

/// <summary>
/// A homing laser in flight at cube <see cref="Cube"/>: a quadratic Bézier from <see cref="Start"/>, the aim point
/// at the release, bent towards <see cref="Control"/>, to the cube's centre as it is now, so it always ends on the
/// cube; <see cref="Elapsed"/> seconds of its <see cref="LockOn.FlightSeconds"/> have run. In metres in the scene.
/// </summary>
public readonly record struct Laser(ReticlePoint Start, ReticlePoint Control, int Cube, double Elapsed)
{
    /// <summary>How far along its curve the laser's head is, from 0 at the release to 1 on landing.</summary>
    public float Progress => (float)Math.Clamp(Elapsed / LockOn.FlightSeconds, 0, 1);

    /// <summary>The point <paramref name="t"/> (clamped to 0 to 1) along the curve that ends at <paramref name="end"/>.</summary>
    public ReticlePoint PointAt(float t, ReticlePoint end)
    {
        t = Math.Clamp(t, 0f, 1f);
        float u = 1 - t;
        float a = u * u;
        float b = 2 * u * t;
        float c = t * t;
        return new ReticlePoint(
            a * Start.X + b * Control.X + c * end.X,
            a * Start.Y + b * Control.Y + c * end.Y,
            a * Start.Z + b * Control.Z + c * end.Z);
    }

    /// <summary>
    /// The way the curve that ends at <paramref name="end"/> runs at <paramref name="t"/> (clamped to 0 to 1), not of
    /// unit length: its derivative.
    /// </summary>
    public ReticlePoint DirectionAt(float t, ReticlePoint end)
    {
        t = Math.Clamp(t, 0f, 1f);
        float u = 1 - t;
        return new ReticlePoint(
            2 * (u * (Control.X - Start.X) + t * (end.X - Control.X)),
            2 * (u * (Control.Y - Start.Y) + t * (end.Y - Control.Y)),
            2 * (u * (Control.Z - Start.Z) + t * (end.Z - Control.Z)));
    }
}

/// <summary>
/// The gun's lock-on, Rez style, on the same trigger as <see cref="RapidFire"/>: held past <see cref="HoldSeconds"/>,
/// each present cube the reticle picks is locked, up to <see cref="MaxLocks"/>, each at most once and none with a
/// laser on its way; a locked cube that is destroyed loses its lock. Releasing the trigger fires one homing
/// <see cref="Laser"/> per lock, fanned out sideways so they are told apart, and each lands on its cube after
/// <see cref="FlightSeconds"/> and destroys it, or is spent without effect if the cube is gone first. The values are
/// built in, not tuning settings. Engine-free, so it is tested on the PC; the game reads the trigger, the pick and the
/// aim, feeds it the cubes each frame, destroys the cubes it reports and draws the marks and the lasers.
/// </summary>
public sealed class LockOn
{
    /// <summary>How long the trigger is held before it starts locking, in seconds; a press released sooner only fired its bolt.</summary>
    public const double HoldSeconds = 0.25;

    /// <summary>The most cubes locked at once; a cube picked while this many are locked is ignored.</summary>
    public const int MaxLocks = 4;

    /// <summary>A laser's flight from the release to landing on its cube, in seconds.</summary>
    public const double FlightSeconds = 0.6;

    /// <summary>How far along the barrel from the aim point a laser's curve is bent towards, in metres.</summary>
    public const float BarrelReach = 3f;

    /// <summary>How far sideways from the barrel each laser's curve is bent, in metres.</summary>
    public const float Fan = 1.5f;

    /// <summary>
    /// The most lasers in flight at once: the game's pool. A cube has at most one laser on its way, so with the six
    /// cubes it is never full; a lock released at the cap is dropped.
    /// </summary>
    public const int MaxLasers = 8;

    // Each fan's share of Fan along the barrel's right and up: up-left, up-right, down-left, down-right.
    private const float Diagonal = 0.70710677f;
    private static readonly (float Right, float Up)[] Fans =
    {
        (-Diagonal, Diagonal), (Diagonal, Diagonal), (-Diagonal, -Diagonal), (Diagonal, -Diagonal),
    };

    private readonly int[] _locks = new int[MaxLocks];
    private readonly Laser[] _lasers = new Laser[MaxLasers];
    private int _lockCount;
    private int _laserCount;
    private bool _held;
    private double _heldFor;

    /// <summary>How many cubes are locked.</summary>
    public int LockCount => _lockCount;

    /// <summary>How many lasers are in flight.</summary>
    public int LaserCount => _laserCount;

    /// <summary>
    /// Whether the trigger is locking: held, as <see cref="Trigger"/> last read it, for <see cref="HoldSeconds"/> since its
    /// press, whether or not anything is picked or locked. False once it is released or the locks are dropped.
    /// </summary>
    public bool IsLocking => _held && _heldFor >= HoldSeconds - 1e-9;

    /// <summary>The cube of lock <paramref name="index"/>, numbered from 0 below <see cref="LockCount"/> in the order taken.</summary>
    public int LockAt(int index)
    {
        if (index < 0 || index >= _lockCount)
        {
            throw new ArgumentOutOfRangeException(nameof(index), index, $"{_lockCount} cubes are locked, numbered from 0");
        }

        return _locks[index];
    }

    /// <summary>Laser <paramref name="index"/> of those in flight, numbered from 0 below <see cref="LaserCount"/>.</summary>
    public Laser LaserAt(int index)
    {
        if (index < 0 || index >= _laserCount)
        {
            throw new ArgumentOutOfRangeException(nameof(index), index, $"{_laserCount} lasers are in flight, numbered from 0");
        }

        return _lasers[index];
    }

    /// <summary>
    /// One frame of the trigger, <paramref name="seconds"/> long, held or not at its end, while it can be read. Locks
    /// whose cube is no longer in <paramref name="present"/> are lost first. Held for <see cref="HoldSeconds"/> since
    /// its press, the <paramref name="pick"/>ed cube is locked if it is present, not locked, has no laser on its way
    /// and fewer than <see cref="MaxLocks"/> are held. True on the frame the trigger is let go, when the caller
    /// fires the locks with <see cref="Release"/>.
    /// </summary>
    /// <exception cref="ArgumentOutOfRangeException"><paramref name="pick"/> is not a cube in <paramref name="present"/>.</exception>
    public bool Trigger(bool held, double seconds, int? pick, ReadOnlySpan<bool> present)
    {
        if (pick is { } p && (p < 0 || p >= present.Length))
        {
            throw new ArgumentOutOfRangeException(nameof(pick), p, $"{present.Length} cubes, numbered from 0");
        }

        LoseGone(present);
        if (!held)
        {
            bool released = _held;
            _held = false;
            return released;
        }

        if (!_held)
        {
            _held = true;
            _heldFor = 0;
        }
        else
        {
            _heldFor += Math.Max(0, seconds);
        }

        if (_heldFor >= HoldSeconds - 1e-9 && pick is { } cube && present[cube] && _lockCount < MaxLocks
            && !IsLocked(cube) && !IsInFlight(cube))
        {
            _locks[_lockCount++] = cube;
        }

        return false;
    }

    /// <summary>
    /// Fires one laser per lock, all at once, from (<paramref name="originX"/>, <paramref name="originY"/>,
    /// <paramref name="originZ"/>) leaving along the barrel (<paramref name="barrelX"/>, <paramref name="barrelY"/>,
    /// <paramref name="barrelZ"/>), each fanned out <see cref="Fan"/> to one side of it in the frame the hand's up
    /// (<paramref name="upX"/>, <paramref name="upY"/>, <paramref name="upZ"/>) gives; the locks clear. Neither
    /// vector need be of unit length. Returns how many lasers were fired.
    /// </summary>
    public int Release(
        float originX, float originY, float originZ,
        float barrelX, float barrelY, float barrelZ,
        float upX, float upY, float upZ)
    {
        int fired = 0;
        if (_lockCount > 0)
        {
            (float fx, float fy, float fz) = Unit(barrelX, barrelY, barrelZ, 0, 0, -1);
            // Right is the barrel across the up; then the up square to both.
            (float rx, float ry, float rz) = Unit(fy * upZ - fz * upY, fz * upX - fx * upZ, fx * upY - fy * upX, 0, 0, 0);
            if (rx == 0 && ry == 0 && rz == 0)
            {
                // The barrel along the up: any square to it will do.
                (rx, ry, rz) = MathF.Abs(fx) < 0.9f ? Unit(0, fz, -fy, 0, 0, 0) : Unit(-fz, 0, fx, 0, 0, 0);
            }

            float ux = ry * fz - rz * fy;
            float uy = rz * fx - rx * fz;
            float uz = rx * fy - ry * fx;
            var start = new ReticlePoint(originX, originY, originZ);
            for (int k = 0; k < _lockCount && _laserCount < MaxLasers; k++)
            {
                (float right, float up) = Fans[k];
                var control = new ReticlePoint(
                    originX + fx * BarrelReach + (rx * right + ux * up) * Fan,
                    originY + fy * BarrelReach + (ry * right + uy * up) * Fan,
                    originZ + fz * BarrelReach + (rz * right + uz * up) * Fan);
                _lasers[_laserCount++] = new Laser(start, control, _locks[k], 0);
                fired++;
            }
        }

        Drop();
        return fired;
    }

    /// <summary>Drops every lock without firing and forgets the trigger, as though released; the lasers in flight fly on.</summary>
    public void Drop()
    {
        _lockCount = 0;
        _held = false;
        _heldFor = 0;
    }

    /// <summary>
    /// Moves every laser on by <paramref name="seconds"/>. A laser whose cube is not in <paramref name="present"/> is
    /// spent without effect; one whose flight has run lands, its cube's entry in <paramref name="landed"/> set, and is
    /// spent. <paramref name="landed"/> is cleared first; returns how many cubes were landed on.
    /// </summary>
    /// <exception cref="ArgumentException"><paramref name="present"/> and <paramref name="landed"/> differ in length.</exception>
    public int Advance(double seconds, ReadOnlySpan<bool> present, Span<bool> landed)
    {
        if (present.Length != landed.Length)
        {
            throw new ArgumentException($"{present.Length} presences but {landed.Length} landings", nameof(landed));
        }

        landed.Clear();
        int landings = 0;
        int i = 0;
        while (i < _laserCount)
        {
            Laser laser = _lasers[i];
            int cube = laser.Cube;
            if (cube >= present.Length || !present[cube])
            {
                SpendLaser(i);
                continue;
            }

            double elapsed = laser.Elapsed + Math.Max(0, seconds);
            if (elapsed >= FlightSeconds - 1e-9)
            {
                landed[cube] = true;
                landings++;
                SpendLaser(i);
                continue;
            }

            _lasers[i] = laser with { Elapsed = elapsed };
            i++;
        }

        return landings;
    }

    /// <summary>
    /// Where a lock's mark sits: on the line from <paramref name="head"/> to <paramref name="cube"/>, at
    /// <see cref="ReticlePlacement.Radius"/> from the head, or at the cube if it is nearer, so the mark looks the
    /// reticle's size on the cube.
    /// </summary>
    public static ReticlePoint MarkAt(ReticlePoint head, ReticlePoint cube)
    {
        float dx = cube.X - head.X;
        float dy = cube.Y - head.Y;
        float dz = cube.Z - head.Z;
        float distance = MathF.Sqrt(dx * dx + dy * dy + dz * dz);
        if (distance <= ReticlePlacement.Radius)
        {
            return cube;
        }

        float scale = ReticlePlacement.Radius / distance;
        return new ReticlePoint(head.X + dx * scale, head.Y + dy * scale, head.Z + dz * scale);
    }

    private bool IsLocked(int cube)
    {
        for (int k = 0; k < _lockCount; k++)
        {
            if (_locks[k] == cube)
            {
                return true;
            }
        }

        return false;
    }

    private bool IsInFlight(int cube)
    {
        for (int i = 0; i < _laserCount; i++)
        {
            if (_lasers[i].Cube == cube)
            {
                return true;
            }
        }

        return false;
    }

    /// <summary>Loses the locks whose cube is gone, keeping the rest in the order taken.</summary>
    private void LoseGone(ReadOnlySpan<bool> present)
    {
        int kept = 0;
        for (int k = 0; k < _lockCount; k++)
        {
            int cube = _locks[k];
            if (cube < present.Length && present[cube])
            {
                _locks[kept++] = cube;
            }
        }

        _lockCount = kept;
    }

    private void SpendLaser(int index)
    {
        _laserCount--;
        _lasers[index] = _lasers[_laserCount];
    }

    /// <summary>(<paramref name="x"/>, <paramref name="y"/>, <paramref name="z"/>) made of unit length, or the fallback when it is shorter than 0.001.</summary>
    private static (float X, float Y, float Z) Unit(float x, float y, float z, float fallbackX, float fallbackY, float fallbackZ)
    {
        float lengthSquared = x * x + y * y + z * z;
        if (lengthSquared < 1e-6f)
        {
            return (fallbackX, fallbackY, fallbackZ);
        }

        float length = MathF.Sqrt(lengthSquared);
        return (x / length, y / length, z / length);
    }
}
