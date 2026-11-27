#nullable enable
using Godot;
using PanzaDragoonVR.Logic;

namespace PanzaDragoonVR;

/// <summary>
/// The gun's shots, in VR only: each press of the left controller's top (index) trigger has <see cref="RapidFire"/>
/// fire one bolt from the left controller's aim point along the held gun's barrel, the reticle's ray, and each cube a
/// bolt reaches is destroyed. The bolts are drawn from a fixed pool of bright unlit sticks, the author's own shapes.
/// Each bolt fired sounds from the gun, in 3D, so the shot comes from the left hand wherever it is: the asset folder's
/// <see cref="AssetIds.RiderGunShot"/>, or the built-in shot. A shot dropped with the pool full makes no sound.
/// </summary>
public partial class Main
{
    /// <summary>A bolt's width and height, in metres.</summary>
    private const float BoltWidth = 0.03f;

    /// <summary>A bolt's length along its flight, in metres; shorter while its tail would be behind the gun.</summary>
    private const float BoltLength = 0.3f;

    /// <summary>The bolts' colour: a hot pale yellow, bright against the sky and the forest. Built in, not a tuning setting.</summary>
    private static readonly Color BoltColour = new(1f, 0.92f, 0.45f);

    private readonly RapidFire _shots = new();

    // The cubes the bolts hit this frame.
    private readonly bool[] _cubesHit = new bool[CubeFlight.Count];

    /// <summary>The built-in shot, a CC0 sound from Kenney's Sci-Fi Sounds pack; its source and licence are beside it.</summary>
    private const string BuiltInGunShotPath = "res://sounds/laserRetro_000.ogg";

    /// <summary>How many shots can sound at once, so a quick run of bolts overlaps rather than cutting each other off.</summary>
    private const int GunShotVoices = 4;

    private MeshInstance3D[]? _boltPool;

    // The shot's sound: the folder's or the built-in one. Set by ShowAssets, which can come before StartShots.
    private AudioStream? _gunShotSound;

    // The player on the gun, made by StartShots.
    private AudioStreamPlayer3D? _gunShot;

    /// <summary>
    /// Takes <paramref name="sound"/>, the folder's shot, as the shot's sound, or the built-in shot for null; at launch
    /// and again after extraction.
    /// </summary>
    private void UseGunShot(AudioStream? sound)
    {
        _gunShotSound = sound ?? GD.Load<AudioStream>(BuiltInGunShotPath);
        // Set only when it changes: setting it stops any shot sounding.
        if (_gunShot != null && _gunShot.Stream != _gunShotSound)
        {
            _gunShot.Stream = _gunShotSound;
        }
    }

    /// <summary>Builds the bolts' pool, all hidden. Called only once OpenXR has started.</summary>
    private void StartShots()
    {
        var mesh = new BoxMesh { Size = new Vector3(BoltWidth, BoltWidth, BoltLength) };
        var material = new StandardMaterial3D
        {
            ShadingMode = BaseMaterial3D.ShadingModeEnum.Unshaded,
            AlbedoColor = BoltColour,
        };
        _boltPool = new MeshInstance3D[RapidFire.MaxBolts];
        for (int i = 0; i < _boltPool.Length; i++)
        {
            _boltPool[i] = new MeshInstance3D
            {
                Name = $"Bolt{i}",
                Mesh = mesh,
                MaterialOverride = material,
                CastShadow = GeometryInstance3D.ShadowCastingSetting.Off,
                TopLevel = true,
                Visible = false,
            };
            AddChild(_boltPool[i]);
        }

        // On the gun, at its grip, so the sound moves with the left hand.
        _gunShot = new AudioStreamPlayer3D
        {
            Name = "GunShot",
            Stream = _gunShotSound,
            MaxPolyphony = GunShotVoices,
        };
        Gun.AddChild(_gunShot);
    }

    /// <summary>
    /// One frame of the shots: the trigger read, while the session has the focus and the left controller is tracked;
    /// a press's shot fired along the reticle's ray; every bolt moved on, the cubes they reach destroyed; the pool drawn.
    /// </summary>
    private void DriveShots(double delta)
    {
        if (_boltPool == null)
        {
            return;
        }

        XRController3D hand = LeftHand;
        bool held = CanReadLeftHand(hand) && hand.IsButtonPressed("trigger_click");
        int due = _shots.Trigger(held);
        if (due > 0)
        {
            Vector3 origin = hand.GlobalTransform.Origin;
            Vector3 barrel = Gun.Barrel;
            for (int i = 0; i < due; i++)
            {
                // A shot fired with the pool full is dropped, and makes no sound.
                if (_shots.Fire(origin.X, origin.Y, origin.Z, barrel.X, barrel.Y, barrel.Z))
                {
                    _gunShot?.Play();
                }
            }
        }

        CubeFlock cubes = Cubes;
        FillCubes(cubes);
        if (_shots.Advance(delta, _cubeCentres, _cubesPresent, _cubesHit) > 0)
        {
            for (int i = 0; i < CubeFlight.Count; i++)
            {
                if (_cubesHit[i])
                {
                    cubes.Destroy(i);
                }
            }
        }

        DrawBolts();
    }

    /// <summary>
    /// Whether the left controller's buttons and place can be read: the session has the focus, since the runtime gives
    /// the app no input without it, and the controller is tracked.
    /// </summary>
    private bool CanReadLeftHand(XRController3D hand) =>
        _openXr?.GetSessionState() == OpenXRInterface.SessionState.Focused
        && hand.GetIsActive() && hand.GetHasTrackingData();

    /// <summary>Shows a pool stick for each bolt in flight, its head at the bolt's and its tail back along its path, and hides the rest.</summary>
    private void DrawBolts()
    {
        MeshInstance3D[] pool = _boltPool!;
        for (int i = 0; i < pool.Length; i++)
        {
            if (i >= _shots.Count)
            {
                pool[i].Visible = false;
                continue;
            }

            Bolt bolt = _shots.BoltAt(i);
            var direction = new Vector3(bolt.Direction.X, bolt.Direction.Y, bolt.Direction.Z);
            var head = new Vector3(bolt.Head.X, bolt.Head.Y, bolt.Head.Z);
            // Never longer than the way flown, so a new bolt does not reach back through the hand.
            float length = Mathf.Clamp(bolt.Travelled, 0.01f, BoltLength);
            Vector3 up = Mathf.Abs(direction.Y) > 0.99f ? Vector3.Forward : Vector3.Up;
            Basis basis = Basis.LookingAt(direction, up) * Basis.FromScale(new Vector3(1, 1, length / BoltLength));
            pool[i].GlobalTransform = new Transform3D(basis, head - direction * (length / 2));
            pool[i].Visible = true;
        }
    }
}
