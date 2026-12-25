using Godot;

// What happens to the finished picture: soft light with a glow around lamps and lit windows, and smoothing of edges.
internal static class Lens
{
    // Light sources are this many times brighter than white paper in soft light. Only what is brighter than white glows.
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
    private static readonly (string Name, bool Soft, bool Moving, bool Rays)[] Lights =
        [("with clouds and rays", true, true, true), ("with moving clouds", true, true, false), ("with still patches", true, false, false), ("off", false, false, false)];
    private static int light;

    public static string NextLight(Godot.Environment picture, SignalPosts posts)
    {
        light = (light + 1) % Lights.Length;
        Light(picture, posts);
        return Lights[light].Name;
    }

    public static void Light(Godot.Environment picture, SignalPosts posts)
    {
        var (_, soft, moving, rays) = Lights[light];
        Sky.Show(moving, rays);
        picture.GlowEnabled = soft;
        picture.GlowBlendMode = Godot.Environment.GlowBlendModeEnum.Additive;
        // Bloom spreads a little of the whole picture, not only of the lamps.
        (picture.GlowIntensity, picture.GlowBloom, picture.GlowHdrThreshold, picture.GlowHdrScale) = (0.7f, 0.05f, 1, 0.2f);
        float bright = soft ? Bright : 1;
        posts.Shine(bright);
        RenderingServer.GlobalShaderParameterSet("glow", bright);
        RenderingServer.GlobalShaderParameterSet("soft", soft ? 1f : 0f);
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
