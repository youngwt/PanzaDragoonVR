using System;
using PanzaDragoonVR.Logic;
using Xunit;

namespace PanzaDragoonVR.Logic.Tests;

/// <summary>Which cube the aim ray picks: the nearest present one within the reach, none behind or out of it.</summary>
public sealed class AimTestTests
{
    /// <summary>A point <paramref name="distance"/> m from (0, 1.6, 0), <paramref name="degrees"/> to the right of straight ahead (-Z).</summary>
    private static ReticlePoint OffAhead(float distance, float degrees)
    {
        float radians = degrees * MathF.PI / 180f;
        return new ReticlePoint(distance * MathF.Sin(radians), 1.6f, -distance * MathF.Cos(radians));
    }

    private static int? PickAhead(ReticlePoint[] cubes, bool[] present) =>
        AimTest.Pick(0, 1.6f, 0, 0, 0, -1, cubes, present);

    [Fact]
    public void Reach_IsFourDegrees()
    {
        Assert.Equal(4f, AimTest.ReachDegrees);
    }

    [Fact]
    public void ACubeOnTheRay_IsPicked()
    {
        ReticlePoint[] cubes = { OffAhead(6, 90), OffAhead(6, 0), OffAhead(8, -90) };

        Assert.Equal(1, PickAhead(cubes, new[] { true, true, true }));
    }

    [Fact]
    public void ACubeJustInsideTheReach_IsPicked()
    {
        Assert.Equal(0, PickAhead(new[] { OffAhead(6, 3.9f) }, new[] { true }));
        Assert.Equal(0, PickAhead(new[] { OffAhead(8, -3.9f) }, new[] { true }));
    }

    [Fact]
    public void ACubeJustOutsideTheReach_IsNotPicked()
    {
        Assert.Null(PickAhead(new[] { OffAhead(6, 4.1f) }, new[] { true }));
        Assert.Null(PickAhead(new[] { OffAhead(8, -4.1f) }, new[] { true }));
    }

    [Fact]
    public void TwoCubesInReach_TheNearerIsPicked()
    {
        // The nearer is the further off the ray, so nearness to the origin decides, not to the ray.
        ReticlePoint[] cubes = { OffAhead(8, 0), OffAhead(6, 3) };

        Assert.Equal(1, PickAhead(cubes, new[] { true, true }));
        Assert.Equal(0, PickAhead(new[] { cubes[1], cubes[0] }, new[] { true, true }));
    }

    [Fact]
    public void ADestroyedCube_IsNotPicked()
    {
        ReticlePoint[] cubes = { OffAhead(6, 0), OffAhead(8, 90) };

        Assert.Null(PickAhead(cubes, new[] { false, true }));
    }

    [Fact]
    public void ADestroyedNearerCube_LeavesTheFartherPicked()
    {
        ReticlePoint[] cubes = { OffAhead(6, 0), OffAhead(8, 1) };

        Assert.Equal(1, PickAhead(cubes, new[] { false, true }));
    }

    [Fact]
    public void ACubeBehindTheOrigin_IsNotPicked()
    {
        Assert.Null(PickAhead(new[] { OffAhead(6, 180) }, new[] { true }));
    }

    [Fact]
    public void ACubeAtTheOrigin_IsNotPicked()
    {
        Assert.Null(PickAhead(new[] { new ReticlePoint(0, 1.6f, 0) }, new[] { true }));
    }

    [Fact]
    public void ATooShortDirection_PicksNone()
    {
        ReticlePoint[] cubes = { OffAhead(6, 0) };

        Assert.Null(AimTest.Pick(0, 1.6f, 0, 0, 0, 0, cubes, new[] { true }));
        Assert.Null(AimTest.Pick(0, 1.6f, 0, 0, 0, -0.0009f, cubes, new[] { true }));
    }

    [Fact]
    public void ANonUnitDirection_PicksAsTheUnitOne()
    {
        ReticlePoint[] cubes = { OffAhead(6, 3.9f), OffAhead(6, 4.1f) };

        Assert.Equal(0, AimTest.Pick(0, 1.6f, 0, 0, 0, -5, cubes, new[] { true, false }));
        Assert.Null(AimTest.Pick(0, 1.6f, 0, 0, 0, -0.002f, cubes, new[] { false, true }));
    }

    [Fact]
    public void AnOriginOffTheHeadAndAPitchedRay_PickAlongTheRay()
    {
        // From a hand at (0.2, 1.2, -0.3), pitched 30 degrees up: a cube 7 m along it is picked, one level ahead is not.
        float up = MathF.Sin(MathF.PI / 6);
        float ahead = MathF.Cos(MathF.PI / 6);
        ReticlePoint along = new(0.2f, 1.2f + 7 * up, -0.3f - 7 * ahead);
        ReticlePoint level = new(0.2f, 1.2f, -0.3f - 6);

        Assert.Equal(0, AimTest.Pick(0.2f, 1.2f, -0.3f, 0, up, -ahead, new[] { along, level }, new[] { true, true }));
        Assert.Null(AimTest.Pick(0.2f, 1.2f, -0.3f, 0, up, -ahead, new[] { level }, new[] { true }));
    }

    [Fact]
    public void NoCubes_PicksNone()
    {
        Assert.Null(PickAhead(Array.Empty<ReticlePoint>(), Array.Empty<bool>()));
    }

    [Fact]
    public void MismatchedLengths_Throw()
    {
        Assert.Throws<ArgumentException>(() => PickAhead(new[] { OffAhead(6, 0) }, new[] { true, true }));
    }
}
