using System;
using System.Collections.Generic;
using PanzaDragoonVR.Logic;
using Xunit;

namespace PanzaDragoonVR.Logic.Tests;

/// <summary>When the trigger fires, and where the bolts fly, what they hit and when they are spent.</summary>
public sealed class RapidFireTests
{
    private const double Frame = 1.0 / 90;

    /// <summary>Seconds for a bolt to fly <paramref name="metres"/>.</summary>
    private static double Flying(float metres) => metres / RapidFire.BoltSpeed;

    /// <summary>A rapid fire with one bolt fired from (0, 1.6, 0) straight ahead (-Z).</summary>
    private static RapidFire OneAhead()
    {
        var fire = new RapidFire();
        Assert.True(fire.Fire(0, 1.6f, 0, 0, 0, -1));
        return fire;
    }

    /// <summary>A point <paramref name="ahead"/> m ahead of (0, 1.6, 0) and <paramref name="aside"/> m to its right.</summary>
    private static ReticlePoint Ahead(float ahead, float aside = 0) => new(aside, 1.6f, -ahead);

    private static bool[] Advance(RapidFire fire, double seconds, ReticlePoint[] cubes, bool[] present)
    {
        var hit = new bool[cubes.Length];
        fire.Advance(seconds, cubes, present, hit);
        return hit;
    }

    private static void FlyClear(RapidFire fire, double seconds) =>
        Advance(fire, seconds, Array.Empty<ReticlePoint>(), Array.Empty<bool>());

    [Fact]
    public void BuiltInValues_AreTheEpics()
    {
        Assert.Equal(8, RapidFire.ShotsPerSecond);
        Assert.Equal(60f, RapidFire.BoltSpeed);
        Assert.Equal(20f, RapidFire.Range);
        Assert.Equal(0.5f, RapidFire.HitRadius);
    }

    [Fact]
    public void Press_FiresOneShotAtOnce()
    {
        var fire = new RapidFire();

        Assert.Equal(0, fire.Trigger(false, Frame));
        Assert.Equal(1, fire.Trigger(true, Frame));
    }

    [Fact]
    public void HeldForASecond_FiresEightOrNineEvenlySpaced()
    {
        var fire = new RapidFire();
        var times = new List<double>();
        for (int frame = 0; frame <= 90; frame++)
        {
            int shots = fire.Trigger(true, Frame);
            Assert.InRange(shots, 0, 1);
            if (shots == 1)
            {
                times.Add(frame * Frame);
            }
        }

        Assert.InRange(times.Count, 8, 9);
        Assert.Equal(0, times[0]);
        for (int i = 1; i < times.Count; i++)
        {
            // Each a frame at most from the even 1/8 s spacing.
            Assert.InRange(times[i] - i / RapidFire.ShotsPerSecond, -Frame - 1e-9, Frame + 1e-9);
        }
    }

    [Fact]
    public void HeldAtTheShotRate_FiresOneEachFrame()
    {
        var fire = new RapidFire();
        Assert.Equal(1, fire.Trigger(true, 0.125));
        for (int i = 0; i < 8; i++)
        {
            Assert.Equal(1, fire.Trigger(true, 0.125));
        }
    }

    [Fact]
    public void ReleasedAndPressedSoon_FiresAtTheNewPress()
    {
        var fire = new RapidFire();
        Assert.Equal(1, fire.Trigger(true, Frame));

        Assert.Equal(0, fire.Trigger(false, 0.05));
        Assert.Equal(1, fire.Trigger(true, Frame));
    }

    [Fact]
    public void Released_FiresNothing()
    {
        var fire = new RapidFire();
        fire.Trigger(true, Frame);

        for (int frame = 0; frame < 90; frame++)
        {
            Assert.Equal(0, fire.Trigger(false, Frame));
        }
    }

    [Fact]
    public void ABolt_FliesStraightAtItsSpeed()
    {
        RapidFire fire = OneAhead();

        FlyClear(fire, 0.1);

        Bolt bolt = fire.BoltAt(0);
        Assert.Equal(6f, bolt.Travelled, 3);
        Assert.Equal(0f, bolt.Head.X, 4);
        Assert.Equal(1.6f, bolt.Head.Y, 4);
        Assert.Equal(-6f, bolt.Head.Z, 3);
    }

    [Fact]
    public void ANonUnitDirection_FliesAsTheUnitOne()
    {
        var fire = new RapidFire();
        Assert.True(fire.Fire(0, 0, 0, 0, 3, -4));

        FlyClear(fire, Flying(5));

        Assert.Equal(3f, fire.BoltAt(0).Head.Y, 3);
        Assert.Equal(-4f, fire.BoltAt(0).Head.Z, 3);
    }

    [Fact]
    public void ATooShortDirection_FiresNothing()
    {
        var fire = new RapidFire();

        Assert.False(fire.Fire(0, 0, 0, 0, 0, 0));
        Assert.False(fire.Fire(0, 0, 0, 0, 0, -0.0009f));
        Assert.Equal(0, fire.Count);
    }

    [Fact]
    public void AMovePassingNearACube_HitsItAndSpendsTheBolt()
    {
        RapidFire fire = OneAhead();
        FlyClear(fire, Flying(5));
        ReticlePoint[] cubes = { Ahead(6, 0.4f) };

        bool[] hit = Advance(fire, Flying(2), cubes, new[] { true });

        Assert.True(hit[0]);
        Assert.Equal(0, fire.Count);
    }

    [Fact]
    public void AMovePassingClearOfEveryCube_HitsNothingAndFliesOn()
    {
        RapidFire fire = OneAhead();
        FlyClear(fire, Flying(5));
        ReticlePoint[] cubes = { Ahead(6, 0.6f), Ahead(6, -0.6f) };

        bool[] hit = Advance(fire, Flying(2), cubes, new[] { true, true });

        Assert.False(hit[0]);
        Assert.False(hit[1]);
        Assert.Equal(1, fire.Count);
        Assert.Equal(7f, fire.BoltAt(0).Travelled, 3);
    }

    [Fact]
    public void AMoveThroughACubeInOneFrame_HitsIt()
    {
        // A 1 m move whose middle is at the cube's centre.
        RapidFire fire = OneAhead();
        FlyClear(fire, Flying(5.5f));

        Assert.True(Advance(fire, Flying(1), new[] { Ahead(6) }, new[] { true })[0]);
    }

    [Fact]
    public void AMoveWhoseEndsAreBothClear_StillHitsACubeItPassesNear()
    {
        // Each end of the 1 m move is about 0.58 m from the cube, its middle 0.3 m.
        RapidFire fire = OneAhead();
        FlyClear(fire, Flying(5.5f));

        Assert.True(Advance(fire, Flying(1), new[] { Ahead(6, 0.3f) }, new[] { true })[0]);
    }

    [Fact]
    public void ACubeBeyondTheMove_IsNotHitYet()
    {
        RapidFire fire = OneAhead();

        Assert.False(Advance(fire, Flying(5), new[] { Ahead(6) }, new[] { true })[0]);
        Assert.Equal(1, fire.Count);
    }

    [Fact]
    public void ACubeBehindTheMove_IsNotHit()
    {
        RapidFire fire = OneAhead();
        FlyClear(fire, Flying(8));

        Assert.False(Advance(fire, Flying(2), new[] { Ahead(6) }, new[] { true })[0]);
        Assert.Equal(1, fire.Count);
    }

    [Fact]
    public void TwoCubesInOneMove_TheNearerAlongItIsHit()
    {
        RapidFire fire = OneAhead();
        FlyClear(fire, Flying(5));
        // The farther along the move is listed first and sits closer to the path.
        ReticlePoint[] cubes = { Ahead(8), Ahead(6, 0.3f) };

        bool[] hit = Advance(fire, Flying(4), cubes, new[] { true, true });

        Assert.False(hit[0]);
        Assert.True(hit[1]);
        Assert.Equal(0, fire.Count);
    }

    [Fact]
    public void ADestroyedCube_IsNotHitAndTheBoltFliesOn()
    {
        RapidFire fire = OneAhead();
        FlyClear(fire, Flying(5));

        bool[] hit = Advance(fire, Flying(2), new[] { Ahead(6) }, new[] { false });

        Assert.False(hit[0]);
        Assert.Equal(1, fire.Count);
    }

    [Fact]
    public void ADestroyedNearerCube_LeavesTheFartherHit()
    {
        RapidFire fire = OneAhead();
        FlyClear(fire, Flying(5));
        ReticlePoint[] cubes = { Ahead(6), Ahead(8) };

        bool[] hit = Advance(fire, Flying(4), cubes, new[] { false, true });

        Assert.False(hit[0]);
        Assert.True(hit[1]);
    }

    [Fact]
    public void TwoBoltsAtOneCubeInOneFrame_TheSecondPassesThrough()
    {
        var fire = new RapidFire();
        fire.Fire(0, 1.6f, 0, 0, 0, -1);
        fire.Fire(0, 1.6f, 0.5f, 0, 0, -1);
        FlyClear(fire, Flying(5));

        bool[] hit = Advance(fire, Flying(2), new[] { Ahead(6) }, new[] { true });

        Assert.True(hit[0]);
        Assert.Equal(1, fire.Count);
    }

    [Fact]
    public void ABoltAtItsRange_IsSpent()
    {
        RapidFire fire = OneAhead();

        FlyClear(fire, Flying(19.9f));
        Assert.Equal(1, fire.Count);

        FlyClear(fire, Flying(0.1f));
        Assert.Equal(0, fire.Count);
    }

    [Fact]
    public void ABoltSpentByFrames_IsSpentAtItsRange()
    {
        RapidFire fire = OneAhead();

        for (int frame = 0; frame < 29; frame++)
        {
            FlyClear(fire, Frame);
        }

        Assert.Equal(1, fire.Count);
        FlyClear(fire, Frame);
        Assert.Equal(0, fire.Count);
    }

    [Fact]
    public void ACubeBeyondTheRange_IsNotHit()
    {
        RapidFire fire = OneAhead();

        Assert.False(Advance(fire, Flying(30), new[] { Ahead(20.6f) }, new[] { true })[0]);
        Assert.Equal(0, fire.Count);
    }

    [Fact]
    public void AShotAtTheCap_IsDroppedAndNoneInFlightLost()
    {
        var fire = new RapidFire();
        for (int i = 0; i < RapidFire.MaxBolts; i++)
        {
            Assert.True(fire.Fire(i, 1.6f, 0, 0, 0, -1));
        }

        Assert.False(fire.Fire(99, 1.6f, 0, 0, 0, -1));

        Assert.Equal(RapidFire.MaxBolts, fire.Count);
        var origins = new HashSet<float>();
        for (int i = 0; i < fire.Count; i++)
        {
            origins.Add(fire.BoltAt(i).Origin.X);
        }

        Assert.Equal(RapidFire.MaxBolts, origins.Count);
        Assert.DoesNotContain(99f, origins);
    }

    [Fact]
    public void ASpentBolt_FreesItsPlace()
    {
        var fire = new RapidFire();
        for (int i = 0; i < RapidFire.MaxBolts; i++)
        {
            fire.Fire(0, 1.6f, 0, 0, 0, -1);
        }

        FlyClear(fire, Flying(RapidFire.Range));

        Assert.Equal(0, fire.Count);
        Assert.True(fire.Fire(0, 1.6f, 0, 0, 0, -1));
    }

    [Fact]
    public void Advance_ClearsTheHitsFirst()
    {
        RapidFire fire = OneAhead();
        var hit = new[] { true };

        fire.Advance(Flying(1), new[] { Ahead(10) }, new[] { true }, hit);

        Assert.False(hit[0]);
    }

    [Fact]
    public void BoltAt_OutOfRangeThrows()
    {
        RapidFire fire = OneAhead();

        Assert.Throws<ArgumentOutOfRangeException>(() => fire.BoltAt(1));
        Assert.Throws<ArgumentOutOfRangeException>(() => fire.BoltAt(-1));
    }

    [Fact]
    public void MismatchedLengths_Throw()
    {
        var fire = new RapidFire();

        Assert.Throws<ArgumentException>(() => fire.Advance(Frame, new[] { Ahead(6) }, new[] { true, true }, new bool[1]));
        Assert.Throws<ArgumentException>(() => fire.Advance(Frame, new[] { Ahead(6) }, new[] { true }, new bool[2]));
    }
}
