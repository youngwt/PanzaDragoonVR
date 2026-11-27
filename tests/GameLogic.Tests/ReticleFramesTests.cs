using System;
using System.Collections.Generic;
using PanzaDragoonVR.Logic;
using Xunit;

namespace PanzaDragoonVR.Logic.Tests;

/// <summary>Which reticle frame shows: at rest, while locking, after the release, and the lock-on's locking state that drives it.</summary>
public sealed class ReticleFramesTests
{
    private const double Frame = 1.0 / 90;

    /// <summary>The frame shown on each of <paramref name="frames"/> game frames at 90 Hz, <paramref name="locking"/> or not.</summary>
    private static List<int> Run(ReticleFrames reticle, bool locking, int frames)
    {
        var shown = new List<int>();
        for (int i = 0; i < frames; i++)
        {
            shown.Add(reticle.Step(locking, Frame));
        }

        return shown;
    }

    [Fact]
    public void BuiltInValues_AreTheDiscs()
    {
        Assert.Equal(1.0 / 30, ReticleFrames.FrameSeconds);
        Assert.Equal(0, ReticleFrames.Rest);
        Assert.Equal(3, ReticleFrames.Last);
    }

    [Fact]
    public void AtRest_ShowsFrameZero()
    {
        var reticle = new ReticleFrames();

        Assert.Equal(0, reticle.Frame);
        Assert.All(Run(reticle, false, 30), f => Assert.Equal(0, f));
    }

    [Fact]
    public void Locking_StepsUpOneFrameEachThirtiethThenStaysOnThree()
    {
        var reticle = new ReticleFrames();

        // At 90 Hz each frame shows for three game frames, the first step at once.
        Assert.Equal(new[] { 1, 1, 1, 2, 2, 2, 3, 3, 3, 3, 3, 3 }, Run(reticle, true, 12));
    }

    [Fact]
    public void Released_StepsBackDownToZero()
    {
        var reticle = new ReticleFrames();
        Run(reticle, true, 30);

        Assert.Equal(new[] { 2, 2, 2, 1, 1, 1, 0, 0, 0, 0 }, Run(reticle, false, 10));
    }

    [Fact]
    public void ReleasedPartWay_TurnsBackAtOnce()
    {
        var reticle = new ReticleFrames();
        Run(reticle, true, 4);
        Assert.Equal(2, reticle.Frame);

        Assert.Equal(new[] { 1, 1, 1, 0 }, Run(reticle, false, 4));
    }

    [Fact]
    public void LongFrame_StepsAsManyFramesAsItHolds()
    {
        var reticle = new ReticleFrames();
        reticle.Step(true, 0);

        Assert.Equal(3, reticle.Step(true, 2 * ReticleFrames.FrameSeconds));
        Assert.Equal(2, reticle.Step(false, 1));
    }

    [Fact]
    public void NegativeSeconds_CountAsNone()
    {
        var reticle = new ReticleFrames();
        reticle.Step(true, Frame);

        Assert.Equal(1, reticle.Step(true, -1));
        Assert.Equal(1, reticle.Step(true, Frame));
    }

    [Fact]
    public void LockOn_IsLockingOnlyHeldPastTheHold()
    {
        var lockOn = new LockOn();
        var present = new bool[CubeFlight.Count];
        Array.Fill(present, true);

        Assert.False(lockOn.IsLocking);
        lockOn.Trigger(true, Frame, null, present);
        Assert.False(lockOn.IsLocking);
        lockOn.Trigger(true, LockOn.HoldSeconds - Frame, null, present);
        Assert.False(lockOn.IsLocking);
        lockOn.Trigger(true, Frame, null, present);
        Assert.True(lockOn.IsLocking);
        lockOn.Trigger(false, Frame, null, present);
        Assert.False(lockOn.IsLocking);
    }

    [Fact]
    public void LockOn_DroppedIsNotLocking()
    {
        var lockOn = new LockOn();
        var present = new bool[CubeFlight.Count];
        lockOn.Trigger(true, 0, null, present);
        lockOn.Trigger(true, LockOn.HoldSeconds, null, present);
        Assert.True(lockOn.IsLocking);

        lockOn.Drop();

        Assert.False(lockOn.IsLocking);
    }
}
