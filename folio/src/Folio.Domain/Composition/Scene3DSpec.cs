using Folio.Domain.Common;

namespace Folio.Domain.Composition;

public enum LightKind { Ambient, Directional, Point }

/// <summary>
/// One light in a 3D scene.
///
/// <para>Colour is a role rather than a hex value, so a scene lit under one theme is lit under
/// every theme. A literal colour here would be the one place in the composition system where a
/// design token could be bypassed, and it would be bypassed in the dark.</para>
/// </summary>
public sealed record SceneLight
{
    private SceneLight(LightKind kind, ColorRole colour, decimal intensity, decimal x, decimal y, decimal z)
    {
        Kind = kind;
        Colour = colour;
        Intensity = intensity;
        X = x;
        Y = y;
        Z = z;
    }

    public LightKind Kind { get; }
    public ColorRole Colour { get; }
    public decimal Intensity { get; }

    /// <summary>Position in scene units. Ignored for an ambient light, which has no direction.</summary>
    public decimal X { get; }
    public decimal Y { get; }
    public decimal Z { get; }

    public static Result<SceneLight> Create(
        LightKind kind, ColorRole colour, decimal intensity,
        decimal x = 0m, decimal y = 0m, decimal z = 0m)
    {
        if (intensity is < 0m or > 4m)
            return Result<SceneLight>.Fail(new Error("light.intensity", "Intensity must be within [0,4]."));

        // An ambient light comes from everywhere, so a position for one is a value that will be
        // read by nobody and edited by somebody expecting it to matter.
        if (kind == LightKind.Ambient && (x != 0m || y != 0m || z != 0m))
            return Result<SceneLight>.Fail(new Error("light.ambient_position",
                "An ambient light has no position."));

        foreach (var axis in new[] { x, y, z })
        {
            if (axis is < -100m or > 100m)
                return Result<SceneLight>.Fail(new Error("light.position",
                    "Light positions must be within [-100,100] scene units."));
        }

        return Result<SceneLight>.Ok(new SceneLight(kind, colour, intensity, x, y, z));
    }
}

public sealed record Scene3DSpec
{
    public const int MaxLights = 6;

    private Scene3DSpec(
        int fov, decimal parallaxDepth, int layerCount, decimal cameraDistance,
        IReadOnlyList<SceneLight> lights)
    {
        Fov = fov;
        ParallaxDepth = parallaxDepth;
        LayerCount = layerCount;
        CameraDistance = cameraDistance;
        Lights = lights;
    }

    public int Fov { get; }
    public decimal ParallaxDepth { get; }
    public int LayerCount { get; }
    public decimal CameraDistance { get; }

    /// <summary>
    /// How the scene is lit. Empty means the renderer's default, which is the honest state for a
    /// feature the specification itself defers - the field exists so a scene that is lit can say
    /// so, not to force every scene to describe lighting it does not have.
    /// </summary>
    public IReadOnlyList<SceneLight> Lights { get; }

    public static Result<Scene3DSpec> Create(
        int fov, decimal parallaxDepth, int layerCount, decimal cameraDistance,
        IReadOnlyList<SceneLight>? lights = null)
    {
        if (fov is < 20 or > 120)
            return Result<Scene3DSpec>.Fail(new Error("scene.fov", "FOV must be 20..120."));
        if (parallaxDepth is < 0m or > 1m)
            return Result<Scene3DSpec>.Fail(new Error("scene.parallax", "Parallax depth must be within [0,1]."));
        if (layerCount is < 1 or > 8)
            return Result<Scene3DSpec>.Fail(new Error("scene.layers", "Layer count must be 1..8."));
        if (cameraDistance <= 0m)
            return Result<Scene3DSpec>.Fail(new Error("scene.camera", "Camera distance must be positive."));
        var lit = lights ?? Array.Empty<SceneLight>();
        if (lit.Count > MaxLights)
            return Result<Scene3DSpec>.Fail(new Error("scene.lights", $"At most {MaxLights} lights."));

        // Two ambient lights are one ambient light at twice the intensity, expressed confusingly.
        if (lit.Count(l => l.Kind == LightKind.Ambient) > 1)
            return Result<Scene3DSpec>.Fail(new Error("scene.ambient_duplicate",
                "A scene has at most one ambient light."));

        return Result<Scene3DSpec>.Ok(new Scene3DSpec(fov, parallaxDepth, layerCount, cameraDistance, lit.ToList()));
    }
}
