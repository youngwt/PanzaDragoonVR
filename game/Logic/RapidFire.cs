#nullable enable
using System;

namespace PanzaDragoonVR.Logic;

/// <summary>
/// A bolt in flight: fired from <see cref="Origin"/> along the unit <see cref="Direction"/>, and
/// <see cref="Travelled"/> metres along it so far. In metres in the scene.
/// </summary>
public readonly record struct Bolt(ReticlePoint Origin, ReticlePoint Direction, float Travelled)
{
    /// <summary>Where the bolt's head has reached.</summary>
    public ReticlePoint Head => new(
        Origin.X + Direction.X * Travelled,
        Origin.Y + Direction.Y * Travelled,
        Origin.Z + Direction.Z * Travelled);
}

/// <summary>
/// The gun's rapid fire: when the trigger asks for shots, and the bolts those shots send out. A press fires at once
/// and holding fires on at <see cref="ShotsPerSecond"/>; each bolt flies straight at <see cref="BoltSpeed"/>, is spent
/// <see cref="Range"/> from where it was fired, and the first present cube its path passes within
/// <see cref="HitRadius"/> of is destroyed and spends it. At most <see cref="MaxBolts"/> fly at once. The values are
/// built in, not tuning settings. Engine-free, so it is tested on the PC; the game reads the trigger and the aim,
/// feeds it the cubes each frame, destroys the cubes it reports and draws the bolts.
/// </summary>
public sealed class RapidFire
{
    /// <summary>Shots a second while the trigger is held, the first on the press itself.</summary>
    public const double ShotsPerSecond = 8;

    /// <summary>How fast a bolt flies, in metres a second.</summary>
    public const float BoltSpeed = 60f;

    /// <summary>How far a bolt flies from where it was fired before it is spent, in metres.</summary>
    public const float Range = 20f;

    /// <summary>
    /// How near a cube's centre a bolt's path must pass to hit it, in metres: about the reticle's
    /// <see cref="AimTest.ReachDegrees"/> at the cubes' 6 m to 8 m, so a cube the ring is orange over can be hit.
    /// </summary>
    public const float HitRadius = 0.5f;

    /// <summary>The most bolts in flight at once: the game's pool. A shot fired with this many flying is dropped.</summary>
    public const int MaxBolts = 8;

    private const double Interval = 1 / ShotsPerSecond;

    private readonly Bolt[] _bolts = new Bolt[MaxBolts];
    private int _count;
    private bool _held;
    private double _untilNext;

    /// <summary>How many bolts are in flight.</summary>
    public int Count => _count;

    /// <summary>Bolt <paramref name="index"/> of those in flight, numbered from 0 below <see cref="Count"/>.</summary>
    public Bolt BoltAt(int index)
    {
        if (index < 0 || index >= _count)
        {
            throw new ArgumentOutOfRangeException(nameof(index), index, $"{_count} bolts are in flight, numbered from 0");
        }

        return _bolts[index];
    }

    /// <summary>
    /// One frame of the trigger, <paramref name="seconds"/> long, held or not at its end: how many shots are due.
    /// One at the press, then one each <c>1 / ShotsPerSecond</c> seconds while it stays held. Released, it fires
    /// nothing and the next press fires at once.
    /// </summary>
    public int Trigger(bool held, double seconds)
    {
        if (!held)
        {
            _held = false;
            return 0;
        }

        if (!_held)
        {
            _held = true;
            _untilNext = Interval;
            return 1;
        }

        int shots = 0;
        _untilNext -= Math.Max(0, seconds);
        while (_untilNext <= 1e-9)
        {
            shots++;
            _untilNext += Interval;
        }

        return shots;
    }

    /// <summary>
    /// Fires a bolt from (<paramref name="originX"/>, <paramref name="originY"/>, <paramref name="originZ"/>) along
    /// (<paramref name="directionX"/>, <paramref name="directionY"/>, <paramref name="directionZ"/>), of any length
    /// from 0.001 up. False, and nothing fired, when <see cref="MaxBolts"/> are flying already or the direction is
    /// shorter than 0.001.
    /// </summary>
    public bool Fire(
        float originX, float originY, float originZ,
        float directionX, float directionY, float directionZ)
    {
        float directionSquared = directionX * directionX + directionY * directionY + directionZ * directionZ;
        if (_count >= MaxBolts || directionSquared < 1e-6f)
        {
            return false;
        }

        float length = MathF.Sqrt(directionSquared);
        _bolts[_count++] = new Bolt(
            new ReticlePoint(originX, originY, originZ),
            new ReticlePoint(directionX / length, directionY / length, directionZ / length),
            0);
        return true;
    }

    /// <summary>
    /// Moves every bolt on by <paramref name="seconds"/>. Each bolt's whole move is tested against the cubes at
    /// <paramref name="cubes"/> whose entry in <paramref name="present"/> is true: of those it passes within
    /// <see cref="HitRadius"/> of, the one it reaches first is hit, its entry in <paramref name="hit"/> set, and
    /// the bolt is spent; a cube hit is not present to the bolts after it. A bolt that reaches <see cref="Range"/>
    /// is spent there. <paramref name="hit"/> is cleared first; returns how many cubes were hit.
    /// </summary>
    /// <exception cref="ArgumentException"><paramref name="cubes"/>, <paramref name="present"/> and <paramref name="hit"/> differ in length.</exception>
    public int Advance(double seconds, ReadOnlySpan<ReticlePoint> cubes, ReadOnlySpan<bool> present, Span<bool> hit)
    {
        if (cubes.Length != present.Length || cubes.Length != hit.Length)
        {
            throw new ArgumentException(
                $"{cubes.Length} cube positions but {present.Length} presences and {hit.Length} hits", nameof(hit));
        }

        hit.Clear();
        float step = (float)(Math.Max(0, seconds) * BoltSpeed);
        int hits = 0;
        int i = 0;
        while (i < _count)
        {
            Bolt bolt = _bolts[i];
            float move = MathF.Min(step, Range - bolt.Travelled);
            int? cube = FirstReached(bolt.Head, bolt.Direction, move, cubes, present, hit);
            if (cube is { } c)
            {
                hit[c] = true;
                hits++;
                Spend(i);
                continue;
            }

            float travelled = bolt.Travelled + move;
            if (travelled >= Range - 1e-4f)
            {
                Spend(i);
                continue;
            }

            _bolts[i] = bolt with { Travelled = travelled };
            i++;
        }

        return hits;
    }

    /// <summary>
    /// Of the present cubes not hit yet, the one a move of <paramref name="length"/> from <paramref name="from"/>
    /// along the unit <paramref name="direction"/> first comes within <see cref="HitRadius"/> of; null for none.
    /// </summary>
    private static int? FirstReached(
        ReticlePoint from, ReticlePoint direction, float length,
        ReadOnlySpan<ReticlePoint> cubes, ReadOnlySpan<bool> present, ReadOnlySpan<bool> hit)
    {
        int? first = null;
        float firstAt = float.PositiveInfinity;
        for (int c = 0; c < cubes.Length; c++)
        {
            if (!present[c] || hit[c])
            {
                continue;
            }

            float toX = cubes[c].X - from.X;
            float toY = cubes[c].Y - from.Y;
            float toZ = cubes[c].Z - from.Z;
            float along = toX * direction.X + toY * direction.Y + toZ * direction.Z;
            float offSquared = toX * toX + toY * toY + toZ * toZ - along * along;
            float inside = HitRadius * HitRadius - offSquared;
            if (inside < 0)
            {
                continue;
            }

            // Where along the move the bolt enters and leaves the cube's reach; a hit when the two overlap the move.
            float half = MathF.Sqrt(inside);
            float enters = along - half;
            float leaves = along + half;
            if (enters > length || leaves < 0)
            {
                continue;
            }

            float at = MathF.Max(enters, 0);
            if (at < firstAt)
            {
                first = c;
                firstAt = at;
            }
        }

        return first;
    }

    private void Spend(int index)
    {
        _count--;
        _bolts[index] = _bolts[_count];
    }
}
