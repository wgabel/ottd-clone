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
    private static readonly (string Name, float Bright, float Soft)[] Glows = [("around lamps", Bright, 0), ("soft light", Bright, 1), ("off", 1, 0)];
    private static int glow;

    public static string NextGlow(Godot.Environment picture, SignalPosts posts)
    {
        glow = (glow + 1) % Glows.Length;
        return Glow(picture, posts);
    }

    public static string Glow(Godot.Environment picture, SignalPosts posts)
    {
        var (name, bright, soft) = Glows[glow];
        picture.GlowEnabled = bright > 1;
        picture.GlowBlendMode = Godot.Environment.GlowBlendModeEnum.Additive;
        // Soft light also spreads a little of the whole picture.
        (picture.GlowIntensity, picture.GlowBloom, picture.GlowHdrThreshold, picture.GlowHdrScale) = (0.7f, soft * 0.05f, 1, 0.2f);
        posts.Shine(bright);
        RenderingServer.GlobalShaderParameterSet("glow", bright);
        RenderingServer.GlobalShaderParameterSet("soft", soft);
        return name;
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
