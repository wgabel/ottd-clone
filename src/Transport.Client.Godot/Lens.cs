using Godot;

// What happens to the finished picture: bloom around lamps and lit windows, and smoothing of edges.
internal static class Lens
{
    // Light sources are this many times brighter than white paper while bloom is on. Only what is brighter than white glows.
    private const float Bright = 1.6f;
    private static readonly (string Name, Viewport.Msaa Edges, Viewport.ScreenSpaceAAEnum Picture, float Scale)[] Smoothing =
    [
        ("off", Viewport.Msaa.Disabled, Viewport.ScreenSpaceAAEnum.Disabled, 1),
        ("SMAA", Viewport.Msaa.Disabled, Viewport.ScreenSpaceAAEnum.Smaa, 1),
        ("MSAA 4x", Viewport.Msaa.Msaa4X, Viewport.ScreenSpaceAAEnum.Disabled, 1),
        ("MSAA 4x and SMAA", Viewport.Msaa.Msaa4X, Viewport.ScreenSpaceAAEnum.Smaa, 1),
        ("supersampling 1.5x", Viewport.Msaa.Disabled, Viewport.ScreenSpaceAAEnum.Smaa, 1.5f)
    ];
    private static int smoothing = 3;

    public static bool ToggleBloom(Godot.Environment picture, SignalPosts posts)
    {
        picture.GlowEnabled = !picture.GlowEnabled;
        picture.GlowBlendMode = Godot.Environment.GlowBlendModeEnum.Additive;
        (picture.GlowIntensity, picture.GlowBloom, picture.GlowHdrThreshold, picture.GlowHdrScale) = (0.7f, 0, 1, 0.2f);
        float strength = picture.GlowEnabled ? Bright : 1;
        posts.Shine(strength);
        RenderingServer.GlobalShaderParameterSet("glow", strength);
        return picture.GlowEnabled;
    }

    public static string NextSmoothing(Viewport view)
    {
        smoothing = (smoothing + 1) % Smoothing.Length;
        return Smooth(view);
    }

    public static string Smooth(Viewport view)
    {
        var (name, edges, picture, scale) = Smoothing[smoothing];
        (view.Msaa3D, view.ScreenSpaceAA, view.Scaling3DScale) = (edges, picture, scale);
        return name;
    }
}
