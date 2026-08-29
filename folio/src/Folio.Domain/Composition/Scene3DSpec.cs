using Folio.Domain.Common;

namespace Folio.Domain.Composition;

public sealed record Scene3DSpec
{
    private Scene3DSpec(int fov, decimal parallaxDepth, int layerCount, decimal cameraDistance)
    {
        Fov = fov;
        ParallaxDepth = parallaxDepth;
        LayerCount = layerCount;
        CameraDistance = cameraDistance;
    }

    public int Fov { get; }
    public decimal ParallaxDepth { get; }
    public int LayerCount { get; }
    public decimal CameraDistance { get; }

    public static Result<Scene3DSpec> Create(int fov, decimal parallaxDepth, int layerCount, decimal cameraDistance)
    {
        if (fov is < 20 or > 120)
            return Result<Scene3DSpec>.Fail(new Error("scene.fov", "FOV must be 20..120."));
        if (parallaxDepth is < 0m or > 1m)
            return Result<Scene3DSpec>.Fail(new Error("scene.parallax", "Parallax depth must be within [0,1]."));
        if (layerCount is < 1 or > 8)
            return Result<Scene3DSpec>.Fail(new Error("scene.layers", "Layer count must be 1..8."));
        if (cameraDistance <= 0m)
            return Result<Scene3DSpec>.Fail(new Error("scene.camera", "Camera distance must be positive."));
        return Result<Scene3DSpec>.Ok(new Scene3DSpec(fov, parallaxDepth, layerCount, cameraDistance));
    }
}
