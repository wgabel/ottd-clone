using Godot;

// Fits the shadows of the sun to the picture. The shaders decide the colors of light and shade, and the lamp only tells them where shadows fall.
internal sealed class Sunlight
{
    // Wider views, in metres, have no shadows.
    private const float Widest = 800;

    // One shadow map without splits, except with perspective.
    public DirectionalLight3D Lamp { get; } = new()
    {
        ShadowEnabled = true, DirectionalShadowMode = DirectionalLight3D.ShadowMode.Orthogonal, DirectionalShadowFadeStart = 1
    };

    // Shadows keep their shape only when the map behind them is fine. Without perspective Godot stretches the map from the near to the
    // far plane of the camera.
    public void Fit(WorldCamera camera, bool shadows)
    {
        Lamp.ShadowEnabled = shadows && camera.Zoom <= Widest;
        Lamp.DirectionalShadowMode = camera.Perspective ? DirectionalLight3D.ShadowMode.Parallel4Splits : DirectionalLight3D.ShadowMode.Orthogonal;
        Lamp.DirectionalShadowMaxDistance = camera.Perspective ? Mathf.Min(camera.Reach, 4 * camera.Distance) : camera.Reach;
    }
}
