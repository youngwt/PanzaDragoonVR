#nullable enable
using System;

namespace PanzaDragoonVR.Logic;

/// <summary>
/// Finds the cube the player is aimed at: of the cubes present, the nearest to the aim ray's origin whose centre lies
/// within <see cref="ReachDegrees"/> of the ray. The reach is generous, as Rez's is, so a cube can be aimed at without
/// the reticle sitting exactly on it. Engine-free, so it is tested on the PC; the game feeds it the aim and the
/// cubes each frame, and the shots read the pick.
/// </summary>
public static class AimTest
{
    /// <summary>
    /// How far off the ray a cube's centre may be and still be picked, in degrees, measured at the ray's origin. A
    /// grey cube 6 m to 8 m away is about 3.6 to 4.8 degrees across, so this reaches a little beyond its edge.
    /// Built in, not a tuning setting.
    /// </summary>
    public const float ReachDegrees = 4f;

    private static readonly float CosReach = MathF.Cos(ReachDegrees * MathF.PI / 180f);

    /// <summary>
    /// The index of the cube aimed at by the ray from (<paramref name="originX"/>, <paramref name="originY"/>,
    /// <paramref name="originZ"/>) along (<paramref name="directionX"/>, <paramref name="directionY"/>,
    /// <paramref name="directionZ"/>), of any length from 0.001 up: of the cubes at <paramref name="cubes"/> whose
    /// entry in <paramref name="present"/> is true, the nearest to the origin within <see cref="ReachDegrees"/> of
    /// the ray. Null when none is, or the direction is shorter than 0.001. A cube behind the origin, or at it, is
    /// never picked.
    /// </summary>
    /// <exception cref="ArgumentException"><paramref name="cubes"/> and <paramref name="present"/> differ in length.</exception>
    public static int? Pick(
        float originX, float originY, float originZ,
        float directionX, float directionY, float directionZ,
        ReadOnlySpan<ReticlePoint> cubes, ReadOnlySpan<bool> present)
    {
        if (cubes.Length != present.Length)
        {
            throw new ArgumentException(
                $"{cubes.Length} cube positions but {present.Length} presences", nameof(present));
        }

        float directionSquared = directionX * directionX + directionY * directionY + directionZ * directionZ;
        if (directionSquared < 1e-6f)
        {
            return null;
        }

        float directionLength = MathF.Sqrt(directionSquared);
        int? picked = null;
        float pickedSquared = float.PositiveInfinity;
        for (int i = 0; i < cubes.Length; i++)
        {
            if (!present[i])
            {
                continue;
            }

            float toX = cubes[i].X - originX;
            float toY = cubes[i].Y - originY;
            float toZ = cubes[i].Z - originZ;
            float along = toX * directionX + toY * directionY + toZ * directionZ;
            // Behind the origin, or level with it: never aimed at.
            if (along <= 0)
            {
                continue;
            }

            float toSquared = toX * toX + toY * toY + toZ * toZ;
            // Within the reach: the cosine of the angle off the ray is at least the reach's.
            if (along < CosReach * MathF.Sqrt(toSquared) * directionLength)
            {
                continue;
            }

            if (toSquared < pickedSquared)
            {
                picked = i;
                pickedSquared = toSquared;
            }
        }

        return picked;
    }
}
