#nullable enable
using Godot;
using PanzaDragoonVR.Logic;

namespace PanzaDragoonVR;

/// <summary>
/// The aiming reticle, in VR only: the disc's own reticle when the asset folder supplies its four frames
/// (<see cref="AssetIds.HudReticle"/>), else a ring the game draws itself as the placeholder, where the ray from the left
/// controller's aim point along the held gun's barrel leaves a sphere of <see cref="ReticlePlacement.Radius"/> around
/// the head, facing the head and drawn over the scene.
/// It hides while the left controller is not tracked. While its ray is within <see cref="AimTest.ReachDegrees"/> of a
/// present cube, that cube is kept as the one aimed at and the reticle at rest turns orange-red. With the disc's frames,
/// the reticle steps up through frames 1 to 3 while the lock-on is locking and back down after (<see cref="ReticleFrames"/>),
/// those frames untinted, as the disc draws them; the drawn ring does not step.
/// </summary>
public partial class Main
{
    /// <summary>The ring's colour off a target: as drawn, white.</summary>
    private static readonly Color ReticleOffTarget = new(1f, 1f, 1f);

    /// <summary>The ring's colour over a target: a clear orange-red on the white ring. Built in, not a tuning setting.</summary>
    private static readonly Color ReticleOnTarget = new(1f, 0.35f, 0.2f);

    // One shader for every drawn ring and one for every disc frame: the reticle and the lock-on's marks. Made by
    // StartReticle, before the marks.
    private Shader? _ringShader;
    private Shader? _spriteShader;

    // The drawn ring's square quad, and one quad for each disc frame, as wide as the ring and as tall as its aspect gives.
    private QuadMesh? _ringMesh;
    private QuadMesh[]? _frameMeshes;

    // The disc's four frames, or null for the drawn ring. Set by ShowAssets, which can come before StartReticle.
    private ImageTexture[]? _reticleImages;

    private readonly ReticleFrames _reticleSteps = new();

    private MeshInstance3D? _reticle;
    private ShaderMaterial? _reticleMaterial;

    // What the reticle was last drawn as, so its material is only changed when that changes: the frame, or -1 for the
    // drawn ring, and its tint.
    private (int Frame, Color Tint) _reticleLook = (int.MinValue, default);

    /// <summary>
    /// The index of the cube in <see cref="CubeFlock"/> the reticle is over, which sets its colour; null when it is
    /// over none or hidden. The lock-on locks from it; the shots do not read it, each bolt finding its own hit along its
    /// flight.
    /// </summary>
    private int? _aimedCube;

    // The cubes' centres and presence, filled each frame for the aim test, the shots and the lock-on.
    private readonly ReticlePoint[] _cubeCentres = new ReticlePoint[CubeFlight.Count];
    private readonly bool[] _cubesPresent = new bool[CubeFlight.Count];

    /// <summary>Fills the cubes' centres and presence from <paramref name="cubes"/> as they are now.</summary>
    private void FillCubes(CubeFlock cubes)
    {
        for (int i = 0; i < CubeFlight.Count; i++)
        {
            Vector3 centre = cubes.CentreOf(i);
            _cubeCentres[i] = new ReticlePoint(centre.X, centre.Y, centre.Z);
            _cubesPresent[i] = cubes.IsPresent(i);
        }
    }

    /// <summary>
    /// A ring on a quad, unlit and drawn without a depth test so the forest, the dragon and the cubes never hide it.
    /// The frame-rate readout and the tuning list draw over it. <c>tint</c> multiplies the ring's light part only, so
    /// the dark backing stays as it is.
    /// </summary>
    private const string ReticleShader = """
        shader_type spatial;
        render_mode unshaded, depth_test_disabled, cull_disabled, shadows_disabled, blend_mix;

        uniform vec3 tint : source_color = vec3(1.0);

        void fragment() {
            float r = length(UV - vec2(0.5)) * 2.0;
            float edge = fwidth(r);
            float ring = smoothstep(0.62 - edge, 0.62 + edge, r) * (1.0 - smoothstep(0.92 - edge, 0.92 + edge, r));
            float centre = 1.0 - smoothstep(0.12 - edge, 0.12 + edge, r);
            // A dark band behind the white ring keeps it readable against the pale sky.
            float backing = smoothstep(0.52 - edge, 0.52 + edge, r) * (1.0 - smoothstep(1.0 - edge, 1.0, r));
            float shape = max(ring, centre);
            ALBEDO = vec3(shape) * tint;
            ALPHA = max(shape, backing * 0.6);
        }
        """;

    /// <summary>
    /// One of the disc's reticle frames on a quad, drawn as the ring is: unlit, without a depth test, over the scene.
    /// Index 0 is transparent in the image; a black edge one texel wide is drawn round the coloured parts. <c>tint</c>
    /// multiplies the frame's colours, not the edge: white leaves them as the disc has them.
    /// </summary>
    private const string ReticleSpriteShader = """
        shader_type spatial;
        render_mode unshaded, depth_test_disabled, cull_disabled, shadows_disabled, blend_mix;

        uniform sampler2D frame : source_color, filter_linear_mipmap, repeat_disable;
        uniform vec3 tint : source_color = vec3(1.0);

        void fragment() {
            vec4 colour = texture(frame, UV);
            // A black edge one texel wide round the coloured parts, so the ring reads against the pale sky: the most
            // opaque of the eight neighbours, where this texel is less opaque.
            vec2 texel = 1.0 / vec2(textureSize(frame, 0));
            float near = 0.0;
            for (int x = -1; x <= 1; x++) {
                for (int y = -1; y <= 1; y++) {
                    near = max(near, texture(frame, UV + vec2(float(x), float(y)) * texel).a);
                }
            }
            float edge = max(near - colour.a, 0.0);
            float alpha = max(colour.a, edge);
            ALBEDO = alpha > 0.0 ? colour.rgb * tint * (colour.a / alpha) : vec3(0.0);
            ALPHA = alpha;
        }
        """;

    /// <summary>Builds the reticle, hidden until the left controller is tracked. Called only once OpenXR has started.</summary>
    private void StartReticle()
    {
        _ringShader = new Shader { Code = ReticleShader };
        _spriteShader = new Shader { Code = ReticleSpriteShader };
        _ringMesh = new QuadMesh { Size = new Vector2(ReticlePlacement.Size, ReticlePlacement.Size) };
        (_reticle, _reticleMaterial) = BuildRing("Reticle");
        AddChild(_reticle);
        UseReticleImages(_reticleImages);
    }

    /// <summary>
    /// Draws the reticle and the lock marks from <paramref name="images"/>, the disc's four frames, or as the drawn
    /// ring when it is null: at launch and again when the folder is read after extraction.
    /// </summary>
    private void UseReticleImages(ImageTexture[]? images)
    {
        _reticleImages = images;
        _frameMeshes = images == null ? null : System.Array.ConvertAll(images, image => new QuadMesh
        {
            // Each frame keeps its own aspect: as wide as the ring, centred where the ring is.
            Size = new Vector2(ReticlePlacement.Size, ReticlePlacement.Size * image.GetHeight() / image.GetWidth()),
        });
        _reticleLook = (int.MinValue, default);
        ShowReticleLook();
        ShowLockMarkLook();
    }

    /// <summary>
    /// A hidden quad of the reticle's size with its own material, so its look can be changed alone: the reticle and the
    /// lock-on's marks are each one. <see cref="ShowLook"/> gives it its look.
    /// </summary>
    private (MeshInstance3D Ring, ShaderMaterial Material) BuildRing(string name)
    {
        var material = new ShaderMaterial { Shader = _ringShader, RenderPriority = 5 };
        var ring = new MeshInstance3D
        {
            Name = name,
            Mesh = _ringMesh,
            MaterialOverride = material,
            CastShadow = GeometryInstance3D.ShadowCastingSetting.Off,
            Visible = false,
        };
        return (ring, material);
    }

    /// <summary>
    /// Draws <paramref name="ring"/> as disc frame <paramref name="frame"/>, or as the drawn ring when there are no disc
    /// frames, tinted <paramref name="tint"/>.
    /// </summary>
    private void ShowLook(MeshInstance3D ring, ShaderMaterial material, int frame, Color tint)
    {
        if (_reticleImages == null || _frameMeshes == null)
        {
            material.Shader = _ringShader;
            ring.Mesh = _ringMesh;
        }
        else
        {
            material.Shader = _spriteShader;
            material.SetShaderParameter("frame", _reticleImages[frame]);
            ring.Mesh = _frameMeshes[frame];
        }

        material.SetShaderParameter("tint", tint);
    }

    /// <summary>
    /// Draws the reticle as it should look now, when that has changed: the drawn ring, orange-red over a cube; or the
    /// disc's frame the steps give, frame 0 orange-red over a cube and the others untinted.
    /// </summary>
    private void ShowReticleLook()
    {
        if (_reticle == null || _reticleMaterial == null)
        {
            return;
        }

        bool sprites = _reticleImages != null;
        int frame = sprites ? _reticleSteps.Frame : -1;
        Color tint = frame > ReticleFrames.Rest || _aimedCube == null ? ReticleOffTarget : ReticleOnTarget;
        if ((frame, tint) == _reticleLook)
        {
            return;
        }

        _reticleLook = (frame, tint);
        ShowLook(_reticle, _reticleMaterial, sprites ? frame : ReticleFrames.Rest, tint);
    }

    /// <summary>Steps the reticle's frame by the lock-on's state, after it has read the trigger, and draws it.</summary>
    private void StepReticle(double delta)
    {
        _reticleSteps.Step(_lockOn.IsLocking, delta);
        ShowReticleLook();
    }

    /// <summary>
    /// A ring's place at <paramref name="at"/>: the quad's front (+Z) turned to the head of <paramref name="camera"/>,
    /// kept upright to the head's own up where it can be.
    /// </summary>
    private static Transform3D FacingHead(Vector3 at, Transform3D camera)
    {
        Vector3 z = (camera.Origin - at).Normalized();
        Vector3 x = camera.Basis.Y.Cross(z);
        if (x.LengthSquared() < 1e-6f)
        {
            x = camera.Basis.X;
        }

        x = x.Normalized();
        Vector3 y = z.Cross(x);
        return new Transform3D(new Basis(x, y, z), at);
    }

    /// <summary>
    /// One frame of the reticle: placed from the left hand's aim and the head's position, or hidden; then the cube it
    /// is over found, kept and shown by the ring's colour.
    /// </summary>
    private void PlaceReticle()
    {
        if (_reticle == null)
        {
            return;
        }

        XRController3D hand = LeftHand;
        if (!hand.GetIsActive() || !hand.GetHasTrackingData())
        {
            _reticle.Visible = false;
            Aim(null);
            return;
        }

        Transform3D aim = hand.GlobalTransform;
        // Along the gun's barrel, which is the aim tilted by gun_pitch, so the gun always points at the reticle.
        Vector3 forward = Gun.Barrel;
        Transform3D camera = Camera.GlobalTransform;
        Vector3 head = camera.Origin;
        ReticlePoint? point = ReticlePlacement.OnSphere(
            aim.Origin.X, aim.Origin.Y, aim.Origin.Z, forward.X, forward.Y, forward.Z, head.X, head.Y, head.Z);
        if (point is not { } p)
        {
            _reticle.Visible = false;
            Aim(null);
            return;
        }

        _reticle.GlobalTransform = FacingHead(new Vector3(p.X, p.Y, p.Z), camera);
        _reticle.Visible = true;

        // Along the same ray the reticle sits on.
        FillCubes(Cubes);
        Aim(AimTest.Pick(aim.Origin.X, aim.Origin.Y, aim.Origin.Z, forward.X, forward.Y, forward.Z, _cubeCentres, _cubesPresent));
    }

    /// <summary>Keeps <paramref name="cube"/> as the one aimed at and, when that changes, colours the reticle to match.</summary>
    private void Aim(int? cube)
    {
        if (cube == _aimedCube)
        {
            return;
        }

        _aimedCube = cube;
        ShowReticleLook();
    }
}
