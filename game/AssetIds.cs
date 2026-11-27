#nullable enable
using PdzDecoding;

namespace PanzaDragoonVR;

/// <summary>
/// The asset IDs the game asks the asset folder for, grouped by the prefixes of the asset contract's
/// ID table. An ID is a promise: once the game asks for one, the extraction tool keeps writing it.
/// </summary>
public static class AssetIds
{
    /// <summary>Episode 3's floor; its placeholder is the green chequer.</summary>
    public const string E03Floor = Planes.FloorId;

    /// <summary>Episode 3's canopy; its placeholder is the blue chequer.</summary>
    public const string E03Canopy = Planes.CanopyId;

    /// <summary>Episode 3's flying enemy; its placeholder is the grey cube, six of which fly round the player.</summary>
    public const string E03Flyer = "e03.flyer";

    /// <summary>The dragon the player rides; its placeholder is the grey dragon built in <see cref="RiddenDragon"/>.</summary>
    public const string DragonRide = Dragons.RideId;

    /// <summary>The rider's gun, held in the left hand; its placeholder is the grey gun built in <see cref="HeldGun"/>.</summary>
    public const string RiderGun = "rider.gun";

    /// <summary>
    /// The rider's gunshot, played from the gun on each bolt fired; its placeholder is the built-in shot,
    /// <c>res://sounds/laserRetro_000.ogg</c>, a CC0 sound from Kenney's Sci-Fi Sounds pack (author, 2026-11-27).
    /// </summary>
    public const string RiderGunShot = "rider.gun_shot";

    /// <summary>The reticle at rest, frame 0 of the disc's four; with the other three, its placeholder is the ring the game draws.</summary>
    public const string HudReticle0 = "hud.reticle_0";

    /// <summary>The reticle's frame 1, the first step while locking.</summary>
    public const string HudReticle1 = "hud.reticle_1";

    /// <summary>The reticle's frame 2.</summary>
    public const string HudReticle2 = "hud.reticle_2";

    /// <summary>The reticle's frame 3, the last step while locking, and the lock marks.</summary>
    public const string HudReticle3 = "hud.reticle_3";

    /// <summary>The reticle's four frames in order: a set, used all together or not at all.</summary>
    public static readonly string[] HudReticle = { HudReticle0, HudReticle1, HudReticle2, HudReticle3 };
}
