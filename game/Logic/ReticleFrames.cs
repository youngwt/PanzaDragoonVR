#nullable enable
using System;

namespace PanzaDragoonVR.Logic;

/// <summary>
/// Which of the disc's four reticle frames shows, as the disc's code steps them (a lead, from
/// <c>zwei-disc-formats.md</c>, "The frame list"): frame 0 at rest; while the lock-on is locking (the trigger held past
/// <see cref="LockOn.HoldSeconds"/>) one frame up each <see cref="FrameSeconds"/> to <see cref="Last"/>, where it stays;
/// when locking stops, one frame down each <see cref="FrameSeconds"/> back to 0. The first step after a change of way
/// comes at once, as the disc's update steps on the update that sees it. The rate is built in, not a tuning setting.
/// Engine-free, so it is tested on the PC; the game feeds it the lock-on's state each frame and draws the frame it gives.
/// </summary>
public sealed class ReticleFrames
{
    /// <summary>How long each frame shows while stepping, in seconds: the disc's 30 updates a second.</summary>
    public const double FrameSeconds = 1.0 / 30;

    /// <summary>The frame shown at rest, and the only one the game tints over a cube.</summary>
    public const int Rest = 0;

    /// <summary>The last frame, shown while locking once the steps are done, and on the lock marks.</summary>
    public const int Last = 3;

    private const double Tolerance = 1e-9;

    // Seconds towards the next step; a full step's worth while the frame rests or turns, so the first step comes at once.
    private double _towardsNext = FrameSeconds;

    // The way the last step went: 1 up, -1 down, 0 for none since the frame last rested.
    private int _way;

    /// <summary>The frame to show, from <see cref="Rest"/> to <see cref="Last"/>.</summary>
    public int Frame { get; private set; } = Rest;

    /// <summary>
    /// One game frame of <paramref name="seconds"/> (a negative length counts as none), <paramref name="locking"/> or
    /// not: steps <see cref="Frame"/> towards <see cref="Last"/> while locking, else towards <see cref="Rest"/>, one frame
    /// each <see cref="FrameSeconds"/>. Returns the frame to show.
    /// </summary>
    public int Step(bool locking, double seconds)
    {
        int target = locking ? Last : Rest;
        int way = Math.Sign(target - Frame);
        if (way == 0 || way != _way)
        {
            // At the target, or turning back: the next step comes at once.
            _towardsNext = FrameSeconds;
            _way = way;
            if (way == 0)
            {
                return Frame;
            }
        }
        else
        {
            _towardsNext += Math.Max(0, seconds);
        }

        while (Frame != target && _towardsNext >= FrameSeconds - Tolerance)
        {
            Frame += way;
            _towardsNext -= FrameSeconds;
        }

        return Frame;
    }
}
