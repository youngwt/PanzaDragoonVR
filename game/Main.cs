#nullable enable
using System;
using Godot;
using PanzaDragoonVR.Logic;

namespace PanzaDragoonVR;

/// <summary>
/// The scene: a floor, a canopy, six flyers corkscrewing round the player, to look all around at, the dragon the
/// player sits on and the gun in the left hand. Loads what the asset folder supplies for them, dressing the
/// floor and canopy in its images, flying copies of its model in place of the grey cubes, seating the player on its
/// dragon in place of the grey one and putting its gun in the left hand in place of the grey gun, with each
/// one's placeholder for whatever it does not supply; shows what the
/// launch check found on a board in front of the starting view; starts OpenXR, asks the headset for
/// 90 Hz and tells the frame-rate readout the rate it is running at. A disc image in the folder is
/// extracted behind the scene, its progress on the same board, and the folder is read again when it ends.
/// The floor and canopy scroll past as though the player were flying forwards, placed and paced by the
/// asset folder's <c>tuning.json</c> or the built-in values. In VR, a reticle shows where the left controller aims,
/// and turns orange-red over a cube, and each press of the left controller's top trigger fires a bolt along the same ray
/// that destroys the cube it reaches, each sounding from the gun; held, the trigger locks up to four cubes the reticle passes over, each ringed,
/// and released, it sends a homing laser to each that destroys it.
/// This file holds the scene and its assets; the other jobs are in the <c>Main.*.cs</c> files beside it:
/// extraction, the board, the OpenXR session, the refresh rate, the scroll, the tuning, the development
/// mode's tuning list, the reticle, the shots and the lock-on.
/// </summary>
public partial class Main : Node3D
{
    private FrameRateReadout _readout = null!;
    private Shader _tiling = null!;
    private string? _folder;
    private bool _located;

    private MeshInstance3D Ground => GetNode<MeshInstance3D>("Ground");

    private MeshInstance3D Sky => GetNode<MeshInstance3D>("Sky");

    private RiddenDragon Dragon => GetNode<RiddenDragon>("Dragon");

    private CubeFlock Cubes => GetNode<CubeFlock>("Cubes");

    private HeldGun Gun => GetNode<HeldGun>("XROrigin3D/LeftHand/Gun");

    private XRCamera3D Camera => GetNode<XRCamera3D>("XROrigin3D/XRCamera3D");

    private XRController3D LeftHand => GetNode<XRController3D>("XROrigin3D/LeftHand");

    private XRController3D RightHand => GetNode<XRController3D>("XROrigin3D/RightHand");

    public override void _Ready()
    {
        _readout = GetNode<FrameRateReadout>("XROrigin3D/XRCamera3D/FrameRateReadout");

        _tiling = new Shader { Code = TilingShader };
        // The scene starts on what the folder already holds; extraction, if any, runs behind it.
        (ImageTexture? floor, ImageTexture? canopy, Node3D? flyer, Node3D? dragon, Node3D? gun, ImageTexture[]? reticle, AudioStream? gunShot, LaunchReport report) = LoadAssets();
        _extraction = StartExtraction(ref report);
        AssetFolder.LogReport(report);
        ShowAssets(floor, canopy, flyer, dragon, gun, reticle, gunShot, report);
        if (_extraction != null)
        {
            ShowProgress(_extraction.Board);
        }

        StartTuningMenu();
        _openXr = StartOpenXr();
        if (_openXr == null)
        {
            GD.PushWarning("OpenXR is not initialised; showing the scene on a flat screen.");
            _readout.Begin(RefreshRate.NotInVr(DisplayServer.ScreenGetRefreshRate()));
            return;
        }

        ConnectOpenXr(_openXr);
        StartReticle();
        StartShots();
        StartLockOn();
    }

    /// <summary>
    /// Tries each frame to place the board and the dragon's seat until both are placed, the board waiting while the
    /// head looks straight up or down, watches extraction while it runs, drives the development mode's tuning list,
    /// scrolls the floor and canopy and, in VR, places the reticle and finds the cube it is over, then fires and
    /// moves the bolts and destroys the cubes they reach, then locks cubes while the trigger is held, fires the lasers
    /// on its release and destroys the cubes they land on.
    /// </summary>
    public override void _Process(double delta)
    {
        if (_openXr != null && !(_boardPlaced && _seatPlaced))
        {
            PlaceBoardAndSeat();
        }

        WatchExtraction();
        DriveTuningMenu(delta);
        Scroll(delta);
        PlaceReticle();
        DriveShots(delta);
        DriveLockOn(delta);
    }

    /// <summary>
    /// Shows the launch report on the board, dresses the floor and canopy in their images or placeholders,
    /// flies copies of the model or the grey cubes, seats the player on the dragon's model or the grey dragon, puts the
    /// gun's model or the grey gun in the left hand, draws the reticle and the lock marks from the disc's frames or as
    /// the drawn ring and gives the gun its shot's sound or the built-in one: at launch, and again when the folder is read
    /// after extraction.
    /// </summary>
    private void ShowAssets(ImageTexture? floor, ImageTexture? canopy, Node3D? flyer, Node3D? dragon, Node3D? gun, ImageTexture[]? reticle, AudioStream? gunShot, LaunchReport report)
    {
        _report = report;
        // What the launch check found, readable in the headset; it stays for as long as the app runs.
        // The report is in the log already.
        OnBoard("the launch report", () => Board.Display(report));

        PlacePlanesAndSeat();
        _floorMaterial = Dress(Ground, floor ?? PlaceholderTextures.Ground(), _tuning.FloorTile);
        _canopyMaterial = Dress(Sky, canopy ?? PlaceholderTextures.Sky(), _tuning.CanopyTile);
        // The new images carry on from where the old ones had scrolled to.
        ApplyScroll();
        // Whichever fails, its placeholder shows instead and everything else keeps what it loaded.
        CarryOrPlaceholder(AssetIds.E03Flyer, "flown", flyer, Cubes.Carry);
        CarryOrPlaceholder(AssetIds.DragonRide, "shown", dragon, Dragon.Carry);
        CarryOrPlaceholder(AssetIds.RiderGun, "held", gun, Gun.Carry);
        UseReticleImages(reticle);
        UseGunShot(gunShot);
    }

    /// <summary>
    /// Hands <paramref name="model"/> to <paramref name="carry"/>. If that throws, it warns, naming
    /// <paramref name="id"/> and what could not be done with the model, frees the model and carries the placeholder.
    /// </summary>
    private static void CarryOrPlaceholder(string id, string done, Node3D? model, Action<Node3D?> carry)
    {
        try
        {
            carry(model);
        }
        catch (Exception e)
        {
            GD.PushWarning($"{AssetFolder.LogTag} {id}: the model could not be {done} ({DiscExtraction.Reason(e)}); using the placeholder");
            if (model != null && IsInstanceValid(model))
            {
                model.Free();
            }

            carry(null);
        }
    }

    /// <summary>
    /// The images, models and sound the asset folder supplies, null for each placeholder, the reticle's four frames or null
    /// when any of them is not supplied (see <see cref="ReticleImages"/>), and the launch
    /// report with the tuning file's problems, for the caller to log once it is complete. The folder
    /// is found and the tuning read the first time.
    /// Whatever goes wrong in loading, the scene and OpenXR still start: everything is a placeholder
    /// and the report says loading failed.
    /// </summary>
    private (ImageTexture? Floor, ImageTexture? Canopy, Node3D? Flyer, Node3D? Dragon, Node3D? Gun, ImageTexture[]? Reticle, AudioStream? GunShot, LaunchReport Report) LoadAssets()
    {
        AssetFolder? assets = null;
        ImageTexture? floor = null;
        ImageTexture? canopy = null;
        Node3D? flyer = null;
        Node3D? dragon = null;
        Node3D? gun = null;
        ImageTexture[]? reticle = null;
        AudioStream? gunShot = null;
        LaunchReport report;
        try
        {
            if (!_located)
            {
                _folder = AssetFolder.Locate();
                _located = true;
            }

            assets = AssetFolder.Open(_folder);
            floor = assets.Image(AssetIds.E03Floor);
            canopy = assets.Image(AssetIds.E03Canopy);
            flyer = assets.Model(AssetIds.E03Flyer);
            dragon = assets.Model(AssetIds.DragonRide);
            gun = assets.Model(AssetIds.RiderGun);
            reticle = ReticleImages(assets);
            gunShot = assets.Sound(AssetIds.RiderGunShot);
            assets.LogSummary();
            report = assets.Report();
        }
        catch (Exception e)
        {
            floor = null;
            canopy = null;
            flyer?.Free();
            flyer = null;
            dragon?.Free();
            dragon = null;
            gun?.Free();
            gun = null;
            reticle = null;
            gunShot = null;
            string reason = DiscExtraction.Reason(e);
            GD.PushWarning($"{AssetFolder.LogTag} loading the asset folder failed ({reason}); running on placeholders");
            report = FailedReport(assets, reason);
        }

        // The tuning is read once, from the folder found above (or none); its problems join every report.
        ReadTuning();
        report = report.WithTuningProblems(_tuningProblems);
        return (floor, canopy, flyer, dragon, gun, reticle, gunShot, report);
    }

    /// <summary>
    /// The reticle's four frames from <paramref name="assets"/>, in order, or null for the drawn ring when any is not
    /// supplied: they are a set. Each frame missing for a reason other than not being listed has the folder's usual
    /// problem line; a set only partly supplied is also logged, naming the frames missing.
    /// </summary>
    private static ImageTexture[]? ReticleImages(AssetFolder assets)
    {
        var frames = new ImageTexture?[AssetIds.HudReticle.Length];
        var missing = new System.Collections.Generic.List<string>();
        for (int i = 0; i < frames.Length; i++)
        {
            frames[i] = assets.Image(AssetIds.HudReticle[i], fixAlphaEdges: true);
            if (frames[i] == null)
            {
                missing.Add(AssetIds.HudReticle[i]);
            }
        }

        if (missing.Count == 0)
        {
            return System.Array.ConvertAll(frames, f => f!);
        }

        if (missing.Count < frames.Length)
        {
            GD.PushWarning($"{AssetFolder.LogTag} the reticle's frames are used only all together and {string.Join(", ", missing)} " +
                $"{(missing.Count == 1 ? "is" : "are")} not supplied; using the placeholder ring for {string.Join(", ", AssetIds.HudReticle)}");
        }

        return null;
    }

    /// <summary>
    /// The report when loading threw: the folder found and the problems found before the failure are
    /// kept on the board when they can still be had.
    /// </summary>
    private static LaunchReport FailedReport(AssetFolder? assets, string reason)
    {
        if (assets == null)
        {
            return LaunchReport.Failed(null, reason);
        }

        try
        {
            return assets.FailedReport(reason);
        }
        catch (Exception)
        {
            return LaunchReport.Failed(assets.Path, reason);
        }
    }

    /// <summary>
    /// Tiles an image over a flat plane, unlit. The coordinates are wrapped here rather than left
    /// to the texture's repeat mode: on the Quest 3 a repeating texture came out clamped to its
    /// edge on these planes, showing one flat colour. The gradients keep the smaller copies of the
    /// image correct across the wrap. The offset, in tiles, scrolls the image along the plane.
    /// </summary>
    private const string TilingShader = """
        shader_type spatial;
        render_mode unshaded;

        uniform sampler2D image : source_color, filter_nearest_mipmap_anisotropic, repeat_enable;
        uniform vec2 tiles = vec2(1.0);
        uniform vec2 offset = vec2(0.0);

        void fragment() {
            vec2 uv = UV * tiles + offset;
            ALBEDO = textureGrad(image, fract(uv), dFdx(uv), dFdy(uv)).rgb;
        }
        """;

    /// <summary>Gives a flat plane a tiling image that needs no light, and returns its material for the scroll.</summary>
    private ShaderMaterial Dress(MeshInstance3D plane, Texture2D image, float tileMetres)
    {
        var material = new ShaderMaterial { Shader = _tiling };
        material.SetShaderParameter("image", image);
        SetTiles(material, plane, tileMetres);
        plane.MaterialOverride = material;
        return material;
    }

    /// <summary>Sets how many copies of the image a plane shows, one for each <paramref name="tileMetres"/> of it.</summary>
    private static void SetTiles(ShaderMaterial? material, MeshInstance3D plane, float tileMetres)
    {
        Vector2 size = ((PlaneMesh)plane.Mesh).Size;
        material?.SetShaderParameter("tiles", new Vector2(size.X / tileMetres, size.Y / tileMetres));
    }
}
