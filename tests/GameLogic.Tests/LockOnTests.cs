using System;
using PanzaDragoonVR.Logic;
using Xunit;

namespace PanzaDragoonVR.Logic.Tests;

/// <summary>When the held trigger locks cubes, and how the lasers it releases fly, land and are spent.</summary>
public sealed class LockOnTests
{
    private const double Frame = 1.0 / 90;

    private static bool[] AllPresent(int count = CubeFlight.Count)
    {
        var present = new bool[count];
        Array.Fill(present, true);
        return present;
    }

    /// <summary>Holds the trigger for <paramref name="seconds"/> in frames, the pick on <paramref name="pick"/>; true if a frame reported a release.</summary>
    private static bool Hold(LockOn lockOn, double seconds, int? pick, bool[] present)
    {
        bool released = lockOn.Trigger(true, Frame, pick, present);
        for (double held = 0; held < seconds - 1e-9; held += Frame)
        {
            released |= lockOn.Trigger(true, Frame, pick, present);
        }

        return released;
    }

    /// <summary>A lock-on held past its delay, with the pick on each of <paramref name="cubes"/> in turn.</summary>
    private static LockOn Locked(bool[] present, params int[] cubes)
    {
        var lockOn = new LockOn();
        Hold(lockOn, LockOn.HoldSeconds, null, present);
        foreach (int cube in cubes)
        {
            lockOn.Trigger(true, Frame, cube, present);
        }

        return lockOn;
    }

    /// <summary>Releases from (0, 1.6, 0) along -Z, the hand's up +Y.</summary>
    private static int ReleaseAhead(LockOn lockOn) => lockOn.Release(0, 1.6f, 0, 0, 0, -1, 0, 1, 0);

    private static bool[] Advance(LockOn lockOn, double seconds, bool[] present)
    {
        var landed = new bool[present.Length];
        lockOn.Advance(seconds, present, landed);
        return landed;
    }

    private static int[] Locks(LockOn lockOn)
    {
        var locks = new int[lockOn.LockCount];
        for (int i = 0; i < locks.Length; i++)
        {
            locks[i] = lockOn.LockAt(i);
        }

        return locks;
    }

    [Fact]
    public void BuiltInValues_AreTheEpics()
    {
        Assert.Equal(0.25, LockOn.HoldSeconds);
        Assert.Equal(4, LockOn.MaxLocks);
        Assert.Equal(0.6, LockOn.FlightSeconds);
        Assert.Equal(1.5f, LockOn.Fan);
        Assert.True(LockOn.MaxLasers >= CubeFlight.Count);
    }

    [Fact]
    public void Tap_LocksNothingAndReleasesNoLasers()
    {
        var lockOn = new LockOn();
        bool[] present = AllPresent();

        Hold(lockOn, 0.1, 2, present);
        Assert.True(lockOn.Trigger(false, Frame, 2, present));

        Assert.Equal(0, lockOn.LockCount);
        Assert.Equal(0, ReleaseAhead(lockOn));
        Assert.Equal(0, lockOn.LaserCount);
    }

    [Fact]
    public void HeldOverNoCube_LocksNothing()
    {
        var lockOn = new LockOn();

        Assert.False(Hold(lockOn, 1, null, AllPresent()));

        Assert.Equal(0, lockOn.LockCount);
    }

    [Fact]
    public void HeldTooBriefly_DoesNotLockYet()
    {
        var lockOn = new LockOn();

        Hold(lockOn, 0.1, 2, AllPresent());

        Assert.Equal(0, lockOn.LockCount);
    }

    [Fact]
    public void HeldPastTheDelay_LocksThePickedCube()
    {
        var lockOn = new LockOn();
        bool[] present = AllPresent();

        Hold(lockOn, 0.1, null, present);
        Assert.Equal(0, lockOn.LockCount);
        Hold(lockOn, 0.2, 2, present);

        Assert.Equal(new[] { 2 }, Locks(lockOn));
    }

    [Fact]
    public void HeldOnACubeFromThePress_LocksItOnceTheDelayHasRun()
    {
        var lockOn = new LockOn();
        bool[] present = AllPresent();

        lockOn.Trigger(true, Frame, 2, present);
        for (int frame = 1; frame < 22; frame++)
        {
            lockOn.Trigger(true, Frame, 2, present);
        }

        Assert.Equal(0, lockOn.LockCount);
        for (int frame = 22; frame < 24; frame++)
        {
            lockOn.Trigger(true, Frame, 2, present);
        }

        Assert.Equal(new[] { 2 }, Locks(lockOn));
    }

    [Fact]
    public void APickThatLeavesAndReturns_IsLockedOnce()
    {
        bool[] present = AllPresent();
        LockOn lockOn = Locked(present, 2, 2);

        lockOn.Trigger(true, Frame, null, present);
        lockOn.Trigger(true, Frame, 2, present);

        Assert.Equal(new[] { 2 }, Locks(lockOn));
    }

    [Fact]
    public void FiveCubesCrossed_TheFirstFourAreLocked()
    {
        LockOn lockOn = Locked(AllPresent(), 0, 1, 2, 3, 4);

        Assert.Equal(new[] { 0, 1, 2, 3 }, Locks(lockOn));
    }

    [Fact]
    public void ALockedCubeDestroyed_LosesItsLockAndFreesItsPlace()
    {
        bool[] present = AllPresent();
        LockOn lockOn = Locked(present, 0, 1, 2, 3);

        present[2] = false;
        lockOn.Trigger(true, Frame, null, present);
        Assert.Equal(new[] { 0, 1, 3 }, Locks(lockOn));

        lockOn.Trigger(true, Frame, 4, present);
        Assert.Equal(new[] { 0, 1, 3, 4 }, Locks(lockOn));
    }

    [Fact]
    public void AnAbsentCube_IsNotLocked()
    {
        bool[] present = AllPresent();
        present[2] = false;

        LockOn lockOn = Locked(present, 2);

        Assert.Equal(0, lockOn.LockCount);
    }

    [Fact]
    public void APickWhileReleased_LocksNothing()
    {
        var lockOn = new LockOn();
        bool[] present = AllPresent();

        for (int frame = 0; frame < 90; frame++)
        {
            Assert.False(lockOn.Trigger(false, Frame, 2, present));
        }

        Assert.Equal(0, lockOn.LockCount);
    }

    [Fact]
    public void Release_FiresOneLaserPerLockAndClearsThem()
    {
        bool[] present = AllPresent();
        LockOn lockOn = Locked(present, 1, 3, 5);

        Assert.True(lockOn.Trigger(false, Frame, null, present));
        Assert.Equal(3, ReleaseAhead(lockOn));

        Assert.Equal(0, lockOn.LockCount);
        Assert.Equal(3, lockOn.LaserCount);
        Assert.Equal(new[] { 1, 3, 5 }, new[] { lockOn.LaserAt(0).Cube, lockOn.LaserAt(1).Cube, lockOn.LaserAt(2).Cube });
    }

    [Fact]
    public void Release_OnlyOnTheFrameTheTriggerIsLetGo()
    {
        bool[] present = AllPresent();
        LockOn lockOn = Locked(present, 1);

        Assert.True(lockOn.Trigger(false, Frame, null, present));
        Assert.False(lockOn.Trigger(false, Frame, null, present));
    }

    [Fact]
    public void ReleaseWithNoLocks_FiresNothing()
    {
        LockOn lockOn = Locked(AllPresent());

        Assert.Equal(0, ReleaseAhead(lockOn));
        Assert.Equal(0, lockOn.LaserCount);
    }

    [Fact]
    public void ALaser_LandsWhenItsFlightHasRun()
    {
        bool[] present = AllPresent();
        LockOn lockOn = Locked(present, 2);
        ReleaseAhead(lockOn);

        Assert.False(Advance(lockOn, LockOn.FlightSeconds - 0.01, present)[2]);
        Assert.Equal(1, lockOn.LaserCount);

        bool[] landed = Advance(lockOn, 0.01, present);
        Assert.True(landed[2]);
        Assert.Single(Array.FindAll(landed, l => l));
        Assert.Equal(0, lockOn.LaserCount);
    }

    [Fact]
    public void ALaserByFrames_LandsAfterItsFlight()
    {
        bool[] present = AllPresent();
        LockOn lockOn = Locked(present, 2);
        ReleaseAhead(lockOn);

        for (int frame = 0; frame < 53; frame++)
        {
            Assert.False(Advance(lockOn, Frame, present)[2]);
        }

        Assert.True(Advance(lockOn, Frame, present)[2]);
    }

    [Fact]
    public void ALaser_EndsAtItsCubesPositionAsItLands()
    {
        bool[] present = AllPresent();
        LockOn lockOn = Locked(present, 2);
        ReleaseAhead(lockOn);
        Laser laser = lockOn.LaserAt(0);

        // The cube has moved since the release; the curve ends wherever it is now.
        var moved = new ReticlePoint(3, 2, -7);
        ReticlePoint end = laser.PointAt(1, moved);

        Assert.Equal(moved, end);
        Assert.Equal(new ReticlePoint(0, 1.6f, 0), laser.PointAt(0, moved));
    }

    [Fact]
    public void ALaser_HalfwayIsOnTheCurveThroughItsControl()
    {
        var laser = new Laser(new ReticlePoint(0, 0, 0), new ReticlePoint(0, 2, -2), 0, LockOn.FlightSeconds / 2);
        var end = new ReticlePoint(0, 0, -4);

        Assert.Equal(0.5f, laser.Progress, 5);
        ReticlePoint mid = laser.PointAt(laser.Progress, end);
        Assert.Equal(1f, mid.Y, 5);
        Assert.Equal(-2f, mid.Z, 5);
        ReticlePoint direction = laser.DirectionAt(laser.Progress, end);
        Assert.Equal(0f, direction.Y, 5);
        Assert.Equal(-4f, direction.Z, 5);
    }

    [Fact]
    public void Lasers_LeaveAlongTheBarrelFannedApart()
    {
        bool[] present = AllPresent();
        LockOn lockOn = Locked(present, 0, 1, 2, 3);
        ReleaseAhead(lockOn);

        var controls = new ReticlePoint[4];
        for (int i = 0; i < 4; i++)
        {
            controls[i] = lockOn.LaserAt(i).Control;
            // Ahead along the barrel, and the fan's distance to one side of it.
            Assert.Equal(-LockOn.BarrelReach, controls[i].Z, 4);
            float aside = MathF.Sqrt(controls[i].X * controls[i].X + (controls[i].Y - 1.6f) * (controls[i].Y - 1.6f));
            Assert.Equal(LockOn.Fan, aside, 4);
        }

        // Up-left, up-right, down-left, down-right in the hand's frame.
        Assert.True(controls[0].X < 0 && controls[0].Y > 1.6f);
        Assert.True(controls[1].X > 0 && controls[1].Y > 1.6f);
        Assert.True(controls[2].X < 0 && controls[2].Y < 1.6f);
        Assert.True(controls[3].X > 0 && controls[3].Y < 1.6f);
    }

    [Fact]
    public void ABarrelAlongTheUp_StillFansSquareToIt()
    {
        bool[] present = AllPresent();
        LockOn lockOn = Locked(present, 0);

        lockOn.Release(0, 0, 0, 0, 2, 0, 0, 1, 0);

        ReticlePoint control = lockOn.LaserAt(0).Control;
        Assert.Equal(LockOn.BarrelReach, control.Y, 4);
        Assert.Equal(LockOn.Fan, MathF.Sqrt(control.X * control.X + control.Z * control.Z), 4);
    }

    [Fact]
    public void ALaserWhoseCubeIsDestroyedInFlight_IsSpentWithoutEffect()
    {
        bool[] present = AllPresent();
        LockOn lockOn = Locked(present, 2);
        ReleaseAhead(lockOn);
        Advance(lockOn, 0.3, present);

        present[2] = false;
        bool[] landed = Advance(lockOn, LockOn.FlightSeconds, present);

        Assert.False(landed[2]);
        Assert.Equal(0, lockOn.LaserCount);
    }

    [Fact]
    public void ACubeWithALaserOnItsWay_IsNotLocked()
    {
        bool[] present = AllPresent();
        LockOn lockOn = Locked(present, 2);
        ReleaseAhead(lockOn);

        Hold(lockOn, LockOn.HoldSeconds, 2, present);

        Assert.Equal(0, lockOn.LockCount);
    }

    [Fact]
    public void ACubeWhoseLaserHasLanded_CanBeLockedAgainOnceBack()
    {
        bool[] present = AllPresent();
        LockOn lockOn = Locked(present, 2);
        ReleaseAhead(lockOn);
        Assert.True(Advance(lockOn, LockOn.FlightSeconds, present)[2]);

        // Destroyed by its laser: held past the delay, the pick on it, it is not locked while it is gone.
        present[2] = false;
        Hold(lockOn, LockOn.HoldSeconds, 2, present);
        Assert.Equal(0, lockOn.LockCount);

        // Back again, it locks.
        present[2] = true;
        lockOn.Trigger(true, Frame, 2, present);
        Assert.Equal(new[] { 2 }, Locks(lockOn));
    }

    [Fact]
    public void Drop_ClearsTheLocksWithoutFiringAndLeavesLasersFlying()
    {
        bool[] present = AllPresent();
        LockOn lockOn = Locked(present, 0);
        ReleaseAhead(lockOn);
        Hold(lockOn, LockOn.HoldSeconds, 1, present);
        Assert.Equal(1, lockOn.LockCount);

        lockOn.Drop();

        Assert.Equal(0, lockOn.LockCount);
        Assert.Equal(1, lockOn.LaserCount);
        // The trigger is forgotten: no release follows, and a press held again starts its delay afresh.
        Assert.False(lockOn.Trigger(false, Frame, null, present));
        lockOn.Trigger(true, Frame, 1, present);
        Assert.Equal(0, lockOn.LockCount);
    }

    [Fact]
    public void NewLocksWhileLasersFly_FireAlongsideThem()
    {
        bool[] present = AllPresent();
        LockOn lockOn = Locked(present, 0, 1, 2, 3);
        ReleaseAhead(lockOn);
        Advance(lockOn, 0.05, present);

        Hold(lockOn, LockOn.HoldSeconds, null, present);
        lockOn.Trigger(true, Frame, 4, present);
        lockOn.Trigger(true, Frame, 5, present);
        ReleaseAhead(lockOn);

        Assert.Equal(6, lockOn.LaserCount);
    }

    [Fact]
    public void Advance_ClearsTheLandingsFirst()
    {
        var lockOn = new LockOn();
        var landed = new[] { true, true };

        lockOn.Advance(Frame, new[] { true, true }, landed);

        Assert.False(landed[0]);
        Assert.False(landed[1]);
    }

    [Fact]
    public void MarkAt_SitsAtTheReticlesDistanceTowardsAFarCube()
    {
        var head = new ReticlePoint(0, 1.6f, 0);

        ReticlePoint mark = LockOn.MarkAt(head, new ReticlePoint(0, 1.6f, -8));

        Assert.Equal(new ReticlePoint(0, 1.6f, -ReticlePlacement.Radius), mark);
    }

    [Fact]
    public void MarkAt_SitsOnANearCube()
    {
        var head = new ReticlePoint(0, 1.6f, 0);
        var cube = new ReticlePoint(3, 1.6f, -4);

        Assert.Equal(cube, LockOn.MarkAt(head, cube));
    }

    [Fact]
    public void OutOfRange_Throws()
    {
        var lockOn = new LockOn();

        Assert.Throws<ArgumentOutOfRangeException>(() => lockOn.LockAt(0));
        Assert.Throws<ArgumentOutOfRangeException>(() => lockOn.LaserAt(0));
        Assert.Throws<ArgumentOutOfRangeException>(() => lockOn.Trigger(true, Frame, 6, AllPresent()));
        Assert.Throws<ArgumentOutOfRangeException>(() => lockOn.Trigger(true, Frame, -1, AllPresent()));
    }

    [Fact]
    public void MismatchedLengths_Throw()
    {
        var lockOn = new LockOn();

        Assert.Throws<ArgumentException>(() => lockOn.Advance(Frame, new[] { true }, new bool[2]));
    }
}
