#nullable enable
using Godot;
using PanzaDragoonVR.Logic;

namespace PanzaDragoonVR;

/// <summary>
/// The aiming reticle, in VR only: a ring the game draws itself, where the ray from the left controller's aim point
/// along the held gun's barrel leaves a sphere of <see cref="ReticlePlacement.Radius"/> around the head, facing the
/// head and drawn over the scene.
/// It hides while the left controller is not tracked. While its ray is within <see cref="AimTest.ReachDegrees"/> of a
/// present cube, that cube is kept as the one aimed at and the ring turns orange-red.
/// </summary>
public partial class Main
{
    /// <summary>The ring's colour off a target: as drawn, white.</summary>
    private static readonly Color ReticleOffTarget = new(1f, 1f, 1f);

    /// <summary>The ring's colour over a target: a clear orange-red on the white ring. Built in, not a tuning setting.</summary>
    private static readonly Color ReticleOnTarget = new(1f, 0.35f, 0.2f);

    private MeshInstance3D? _reticle;
    private ShaderMaterial? _reticleMaterial;

    /// <summary>
    /// The index of the cube in <see cref="CubeFlock"/> the reticle is over, which sets its colour; null when it is
    /// over none or hidden. The shots do not read it: each bolt finds its own hit along its flight.
    /// </summary>
    private int? _aimedCube;

    // The cubes' centres and presence, filled each frame for the aim test and the shots.
    private readonly ReticlePoint[] _cubeCentres = new ReticlePoint[CubeFlight.Count];
    private readonly bool[] _cubesPresent = new bool[CubeFlight.Count];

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

    /// <summary>Builds the reticle, hidden until the left controller is tracked. Called only once OpenXR has started.</summary>
    private void StartReticle()
    {
        var material = new ShaderMaterial { Shader = new Shader { Code = ReticleShader }, RenderPriority = 5 };
        material.SetShaderParameter("tint", ReticleOffTarget);
        _reticleMaterial = material;
        _reticle = new MeshInstance3D
        {
            Name = "Reticle",
            Mesh = new QuadMesh { Size = new Vector2(ReticlePlacement.Size, ReticlePlacement.Size) },
            MaterialOverride = material,
            CastShadow = GeometryInstance3D.ShadowCastingSetting.Off,
            Visible = false,
        };
        AddChild(_reticle);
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

        var at = new Vector3(p.X, p.Y, p.Z);
        // The quad's front is +Z: turn it to the head, keeping it upright to the head's own up where it can.
        Vector3 z = (head - at).Normalized();
        Vector3 x = camera.Basis.Y.Cross(z);
        if (x.LengthSquared() < 1e-6f)
        {
            x = camera.Basis.X;
        }

        x = x.Normalized();
        Vector3 y = z.Cross(x);
        _reticle.GlobalTransform = new Transform3D(new Basis(x, y, z), at);
        _reticle.Visible = true;

        // Along the same ray the reticle sits on.
        CubeFlock cubes = Cubes;
        for (int i = 0; i < CubeFlight.Count; i++)
        {
            Vector3 centre = cubes.CentreOf(i);
            _cubeCentres[i] = new ReticlePoint(centre.X, centre.Y, centre.Z);
            _cubesPresent[i] = cubes.IsPresent(i);
        }

        Aim(AimTest.Pick(aim.Origin.X, aim.Origin.Y, aim.Origin.Z, forward.X, forward.Y, forward.Z, _cubeCentres, _cubesPresent));
    }

    /// <summary>Keeps <paramref name="cube"/> as the one aimed at and, when that changes, colours the ring to match.</summary>
    private void Aim(int? cube)
    {
        if (cube == _aimedCube)
        {
            return;
        }

        _aimedCube = cube;
        _reticleMaterial?.SetShaderParameter("tint", cube == null ? ReticleOffTarget : ReticleOnTarget);
    }
}
