using Godot;
using System;

// Shadows of clouds that drift over the land. Only a picture. Like wind it ignores pause and the speed of the game.
internal static class Sky
{
    // Metres that the two layers of the texture cover before they repeat: large clouds and small ones. brush.gdshaderinc has
    // the same numbers.
    private const float Large = 2048, Small = 1266;
    private const int Size = 256;
    // Places for rays around the view. Large is a multiple of the pitch, because rays drift with the large clouds.
    private const int Pitch = 32, Side = 26;
    // Metres per second. Layers that part slowly change the shape of the clouds.
    private static readonly Vector2 slow = new Vector2(0.92f, 0.39f) * 6, fast = new Vector2(0.97f, 0.22f) * 8;
    private static Vector2 large, small;
    private static float metres;
    private static bool moving = true, rays = true;

    // Must run before the first material is made.
    public static void Register()
    {
        RenderingServer.GlobalShaderParameterAdd("clouds", RenderingServer.GlobalShaderParameterType.Sampler2D, Clouds());
        RenderingServer.GlobalShaderParameterAdd("drift", RenderingServer.GlobalShaderParameterType.Vec4, Vector4.Zero);
        RenderingServer.GlobalShaderParameterAdd("sky", RenderingServer.GlobalShaderParameterType.Vec2, Vector2.One);
    }

    public static void Show(bool drifting, bool shining)
    {
        (moving, rays) = (drifting, shining);
        Zoom(metres);
    }

    // From high above clouds would hide the regions of the land and rays would be too small.
    public static void Zoom(float height)
    {
        metres = height;
        RenderingServer.GlobalShaderParameterSet("sky", new Vector2(1 - 0.75f * Mathf.SmoothStep(350, 1000, metres), rays ? 1 - Mathf.SmoothStep(220, 420, metres) : 0));
    }

    public static void Drift(float seconds)
    {
        if (!moving) return;
        // Wrapped, so that the numbers stay small and exact.
        large = (large + slow * seconds / Large).PosMod(1);
        small = (small + fast * seconds / Small).PosMod(1);
        RenderingServer.GlobalShaderParameterSet("drift", new Vector4(large.X, large.Y, small.X, small.Y));
    }

    // Has to stand in the middle of the view.
    public static MultiMeshInstance3D Rays()
    {
        var places = new MultiMesh { TransformFormat = MultiMesh.TransformFormatEnum.Transform3D, Mesh = new QuadMesh(), InstanceCount = Side * Side };
        for (int i = 0; i < places.InstanceCount; i++) places.SetInstanceTransform(i, Transform3D.Identity);
        return new()
        {
            CastShadow = GeometryInstance3D.ShadowCastingSetting.Off, MaterialOverride = Ink.Rays(Pitch, Side),
            CustomAabb = new(new(-600, -10, -600), new(1200, 110, 1200)), Multimesh = places
        };
    }

    // Smooth noise that repeats. Cells of 128 and 49 metres.
    private static ImageTexture Clouds()
    {
        var random = new Random(21);
        var data = new byte[Size * Size * 2];
        int layer = 0;
        foreach (int cells in new[] { 16, 26 })
        {
            var corners = new float[cells * cells];
            for (int i = 0; i < corners.Length; i++) corners[i] = random.NextSingle();
            for (int y = 0; y < Size; y++)
                for (int x = 0; x < Size; x++)
                {
                    float u = (x + 0.5f) * cells / Size, v = (y + 0.5f) * cells / Size;
                    int i = (int)u, j = (int)v;
                    (u, v) = (u - i, v - j);
                    (u, v) = (u * u * (3 - 2 * u), v * v * (3 - 2 * v));
                    float At(int a, int b) => corners[(j + b) % cells * cells + (i + a) % cells];
                    data[(y * Size + x) * 2 + layer] = (byte)(Mathf.Lerp(Mathf.Lerp(At(0, 0), At(1, 0), u), Mathf.Lerp(At(0, 1), At(1, 1), u), v) * 255);
                }
            layer++;
        }
        return ImageTexture.CreateFromImage(Image.CreateFromData(Size, Size, false, Image.Format.Rg8, data));
    }
}
