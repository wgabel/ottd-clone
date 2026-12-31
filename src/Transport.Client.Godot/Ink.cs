using Godot;
using System;
using System.Collections.Generic;
using System.Linq;
using Transport.World;

public enum Stuff { Plain, Rust, Wood, Brick, Plaster, Leaf, Bed, Glow, Metal, Glass }

// Materials and the switches of the picture. Everything here is presentation and holds no game state.
internal static class Ink
{
    // Width and opacity of outlines in the comic book. Textured land has none.
    private static readonly Vector2 Pen = new(0.9f, 0.9f);
    private static bool windy = true;
    private static float metres;
    // Direction towards the sun. It stands lower over textured land, for long shadows.
    private static readonly Vector3 high = new Vector3(-0.72f, 0.70f, 0.12f).Normalized(), late = new Vector3(-0.72f, 0.50f, 0.12f).Normalized();
    public static Vector3 Sun => Textured ? late : high;
    // Whether the land has textures. Otherwise it is a comic book.
    public static bool Textured { get; private set; }
    private const float Span = 96, Reach = 9;
    private static ImageTexture? dabs;
    private static readonly ShaderMaterial land = new();
    // Colors of light and shade that all shaders share.
    private static readonly string[] Tones = ["tone_shade", "tone_deep", "tone_corner", "tone_haze", "day_shade", "day_sky", "day_sun"];

    public static ShaderMaterial Paint(bool standing, Vector3 sway = default) => Material("paint", 0, ("standing", standing), ("sway", sway));
    // Paint for things that move. It carries its own ambient occlusion, drawn just before that of the map.
    public static ShaderMaterial Carried()
    {
        var paint = Paint(false);
        paint.NextPass = Material("carried", -9, ("dabs", Dabs()), ("span", Span));
        return paint;
    }

    // Paint for a picture in a window. It has its own sun, and clouds of the map do not darken it.
    public static ShaderMaterial Posed(Vector3 sun) => Material("paint", 0, ("standing", false), ("own_sun", sun), ("posed", true));

    public static ShaderMaterial Strokes(bool standing, Vector3 sway = default) => Material("ink", -4, ("standing", standing), ("sway", sway));
    public static ShaderMaterial Glints() => Material("glint", -3);
    public static ShaderMaterial Ground() => Material(land, "ground", 0, ("dabs", Dabs()), ("span", Span), ("reach", Reach), ("tiles", Terrain.Colors), ("tilts", Terrain.Tilts), ("tile_metres", Terrain.Metres), ("yard_maps", ActorGround.Maps()));
    // Summits above some height are covered with ash. The height depends on the highest land in the world.
    public static void Rock(RockPaint paint, Relief relief)
    {
        int highest = relief.Ashen;
        land.SetShaderParameter("ash_from", paint.Details ? Math.Max(140, 0.378 * highest) * paint.Ash + relief.Rise : 1e6);
        land.SetShaderParameter("rock_look", new Vector3((float)paint.InkWidth, paint.Details ? (float)paint.InkStrength : 0, (float)paint.Contrast));
    }

    // Shows this land as a gray relief, or in color again without any.
    public static void Relief(Relief? relief)
    {
        land.SetShaderParameter("relief", relief == null ? 0 : Math.Max(1, relief.Ashen));
        // Haze would color it.
        if (haze != null) haze.Visible = relief == null && !planned;
    }

    // Shows the land in flat colors for the plan view, without haze and dark corners.
    private static bool planned;
    public static void Plan(bool on)
    {
        planned = on;
        land.SetShaderParameter("planned", on);
        land.SetShaderParameter("plan", new[] { Palette.Paint(PlanColors.Land), Palette.Paint(PlanColors.Water), Palette.Paint(PlanColors.Rock) });
        if (haze != null) haze.Visible = !on;
        ShowCorners();
    }

    // The worn ground around actors: where each stands, how far it is turned and its kind.
    public static void Yards(Vector4[] places, PlaceGround[] grounds)
    {
        const int most = 32;
        land.SetShaderParameter("yard_count", Math.Min(most, places.Length));
        land.SetShaderParameter("yards", places.Take(most).Concat(Enumerable.Repeat(Vector4.Zero, Math.Max(0, most - places.Length))).ToArray());
        if (grounds.Length > 0) land.SetShaderParameter("grounds", ActorGround.Grounds(grounds.Take(most)));
    }

    // The lines between regions, see RegionLines.cs. A frame with a pitch of 0 draws none.
    public static void RegionFrame(Vector3 cornerAndPitch) => land.SetShaderParameter("region_frame", cornerAndPitch);
    public static void RegionTiles(Texture2D tiles) => land.SetShaderParameter("region_tiles", tiles);
    public static void RegionCells(Texture2D cells) => land.SetShaderParameter("region_cells", cells);
    // The same for the fields of the city, see FieldLines.cs.
    public static void FieldFrame(Vector3 cornerAndPitch) => land.SetShaderParameter("field_frame", cornerAndPitch);
    public static void FieldTiles(Texture2D tiles) => land.SetShaderParameter("field_tiles", tiles);
    public static void FieldCells(Texture2D cells) => land.SetShaderParameter("field_cells", cells);

    // Draws the plain so many metres farther away, behind land that lies below it.
    // With perspective it is as many times as far away instead, metres is where the haze closes, and middle is how far away the
    // middle of the picture is.
    public static void MovePlain(float metres, float times = 1, float middle = 0)
    {
        RenderingServer.GlobalShaderParameterSet("behind", metres);
        RenderingServer.GlobalShaderParameterSet("apart", times);
        RenderingServer.GlobalShaderParameterSet("lens", middle);
    }

    // Changes whenever the colors of the map do, so that pictures of models in windows are drawn again.
    public static int Worn { get; private set; }

    // Gives the ground, light and shade the colors of a map. Models get theirs when they are made.
    public static void Wear(Palette p, bool textured)
    {
        Worn++;
        Textured = textured;
        RenderingServer.GlobalShaderParameterSet("textured", textured);
        RenderingServer.GlobalShaderParameterSet("ink", textured ? Vector2.Zero : Pen);
        RenderingServer.GlobalShaderParameterSet("sun", Sun);
        foreach (var (tone, color) in Tones.Zip([p.Shade, p.Deep, p.Corner, p.Haze, .. p.Daytime])) RenderingServer.GlobalShaderParameterSet(tone, Palette.Paint(color));
        foreach (var (name, colors) in new[] { ("grass", p.Grass), ("earth", p.Earth), ("stone", p.Concrete), ("petals", p.Petals), ("litter", p.Litter), ("cliff", p.Cliff), ("slate", p.Slate), ("ash", p.Ash), ("mesa", p.Mesa), ("pillar", p.Pillar), ("basalt", p.Basalt), ("water", p.Water), ("mud", p.Mud), ("sand", p.Sand), ("asphalt", p.Asphalt), ("places", p.Places), ("daytime", p.Daytime) })
            land.SetShaderParameter(name, Palette.Paint(colors));
        land.SetShaderParameter("crease", Palette.Paint(p.Crease));
        land.SetShaderParameter("ripple", Palette.Paint(p.Ripple));
        land.SetShaderParameter("marking", Palette.Paint(p.Marking));
        // Seen only beyond the edge of the ground.
        RenderingServer.SetDefaultClearColor(new(p.Haze));
    }

    // A sheet over the whole view that darkens places where surfaces meet.
    public static MeshInstance3D Contact() => Cover("contact", -8);
    // Dust in the air, over ink and under lamps.
    public static MeshInstance3D Haze() => haze = Cover("haze", -2);
    private static MeshInstance3D? haze;
    // Lines on the screen that lie over haze and under vehicles and lamps.
    public static MeshInstance3D Lines(Mesh mesh) => new()
    {
        Mesh = mesh, ExtraCullMargin = 16384, CastShadow = GeometryInstance3D.ShadowCastingSetting.Off, MaterialOverride = Material("lines", -1)
    };

    private static MeshInstance3D Cover(string shader, int order) => new()
    {
        Mesh = new QuadMesh { Size = new(2, 2) }, ExtraCullMargin = 16384, CastShadow = GeometryInstance3D.ShadowCastingSetting.Off,
        MaterialOverride = Material(shader, order, ("dabs", Dabs()), ("span", Span))
    };

    // Must run before the first material is made.
    public static void Register()
    {
        RenderingServer.GlobalShaderParameterAdd("layer_contact", RenderingServer.GlobalShaderParameterType.Bool, true);
        RenderingServer.GlobalShaderParameterAdd("textured", RenderingServer.GlobalShaderParameterType.Bool, false);
        RenderingServer.GlobalShaderParameterAdd("sun", RenderingServer.GlobalShaderParameterType.Vec3, Sun);
        RenderingServer.GlobalShaderParameterAdd("distant", RenderingServer.GlobalShaderParameterType.Float, 0f);
        Sky.Register();
        foreach (string tone in Tones) RenderingServer.GlobalShaderParameterAdd(tone, RenderingServer.GlobalShaderParameterType.Vec3, Vector3.Zero);
        RenderingServer.GlobalShaderParameterAdd("ink", RenderingServer.GlobalShaderParameterType.Vec2, Vector2.Zero);
        RenderingServer.GlobalShaderParameterAdd("soft", RenderingServer.GlobalShaderParameterType.Float, 1f);
        RenderingServer.GlobalShaderParameterAdd("wind", RenderingServer.GlobalShaderParameterType.Float, 1f);
        RenderingServer.GlobalShaderParameterAdd("glow", RenderingServer.GlobalShaderParameterType.Float, 1f);
        RenderingServer.GlobalShaderParameterAdd("behind", RenderingServer.GlobalShaderParameterType.Float, 0f);
        RenderingServer.GlobalShaderParameterAdd("apart", RenderingServer.GlobalShaderParameterType.Float, 1f);
        RenderingServer.GlobalShaderParameterAdd("lens", RenderingServer.GlobalShaderParameterType.Float, 0f);
    }

    public static bool Windy => windy;
    // Lines of equal height show while the player builds or shapes land, always or never.
    private static readonly string[] LineTimes = ["while building", "always", "off"];
    private static int lines;
    private static bool? drawn;
    public static string Contours => LineTimes[lines];
    public static void NextContours() => lines = (lines + 1) % LineTimes.Length;
    // Versions for the owner to compare. See contour_look in ground.gdshader for the numbers.
    private static readonly (string Name, Vector4 Look)[] LineLooks =
    [
        ("light", new(0.32f, 0.6f, 0.9f, 0.6f)),
        ("medium", new(0.28f, 0.75f, 1.15f, 0.8f)),
        ("medium, wide", new(0.28f, 0.75f, 1.5f, 1.05f)),
        ("strong", new(0.22f, 0.88f, 1.15f, 0.8f)),
        ("strong, wide", new(0.22f, 0.88f, 1.5f, 1.05f))
    ];
    private static int lineLook = 1;
    public static string ContourLook => $"{lineLook + 1} {LineLooks[lineLook].Name}";
    // Nobody can compare lines that are hidden, so this also shows them.
    public static void NextContourLook()
    {
        if (drawn != true) lines = 1;
        lineLook = (lineLook + 1) % LineLooks.Length;
        land.SetShaderParameter("contour_look", LineLooks[lineLook].Look);
    }
    public static void Contour(bool building)
    {
        bool wanted = lines == 1 || lines == 0 && building;
        if (drawn != wanted) land.SetShaderParameter("contours", (drawn = wanted).Value);
    }
    // Metres between the lines that show where track snaps to, or 0 for none. See gridded in ground.gdshader.
    private static int grid;
    public static void Grid(int step)
    {
        if (grid != step) land.SetShaderParameter("grid_step", (float)(grid = step));
    }
    public static bool Regions { get; private set; } = true;
    public static void ToggleRegions() => land.SetShaderParameter("regions", Regions = !Regions);

    public static bool ToggleWind()
    {
        windy = !windy;
        Zoom(metres);
        return windy;
    }

    // Wind fades out where swaying would be too small to see.
    public static void Zoom(float height)
    {
        metres = height;
        RenderingServer.GlobalShaderParameterSet("distant", Mathf.SmoothStep(180, 900, metres));
        RenderingServer.GlobalShaderParameterSet("wind", windy ? 1 - Mathf.SmoothStep(180, 300, metres) : 0f);
    }

    // Dark corners where surfaces meet.
    public static bool Corners { get; private set; } = true;
    public static void ToggleCorners() { Corners = !Corners; ShowCorners(); }
    private static void ShowCorners() => RenderingServer.GlobalShaderParameterSet("layer_contact", Corners && !planned);

    private static ShaderMaterial Material(string shader, int order, params (string Name, Variant Value)[] values) => Material(new(), shader, order, values);

    private static ShaderMaterial Material(ShaderMaterial material, string shader, int order, params (string Name, Variant Value)[] values)
    {
        (material.Shader, material.RenderPriority) = (GD.Load<Shader>($"res://shaders/{shader}.gdshader"), order);
        foreach (var (name, value) in values) material.SetShaderParameter(name, value);
        return material;
    }

    // Overlapping brush dabs on a repeating square. Red and green lead to the middle of the dab, blue and alpha are random.
    private static ImageTexture Dabs()
    {
        if (dabs != null) return dabs;
        var image = Image.CreateFromData(DabSize, DabSize, false, Image.Format.Rgba8, dabbed.Value);
        image.GenerateMipmaps();
        return dabs = ImageTexture.CreateFromImage(image);
    }

    // Pure numbers that take a while, so a worker can make them before the first use.
    private const int DabSize = 2048;
    private static readonly Lazy<byte[]> dabbed = new(BakeDabs);
    public static void Prepare() => _ = dabbed.Value;

    private static byte[] BakeDabs()
    {
        const int size = DabSize;
        const float scale = size / Span;
        var data = new byte[size * size * 4];
        var random = new Random(3);
        float Next(float a, float b) => a + random.NextSingle() * (b - a);
        foreach (var (count, length, width) in new[] { (3000, 11f, 2.6f), (5200, 6f, 1.2f), (3600, 2.8f, 0.4f) })
            for (int n = 0; n < count; n++)
            {
                float x = Next(0, Span), y = Next(0, Span), l = length * Next(0.5f, 1.2f) / 2, w = width * Next(0.7f, 1.2f) / 2;
                float turn = Next(-0.62f, 0.12f), bend = Next(-0.12f, 0.12f) * l;
                var (sin, cos) = MathF.SinCos(turn);
                var (own, rare) = ((byte)random.Next(256), (byte)random.Next(256));
                // Each hair of the brush starts and stops on its own.
                var hairs = Enumerable.Range(0, 9).Select(_ => (From: -Next(0.6f, 1), To: Next(0.55f, 1))).ToArray();
                float box = MathF.Min(l + w + MathF.Abs(bend), Reach);
                for (int v = (int)((y - box) * scale); v <= (y + box) * scale; v++)
                    for (int u = (int)((x - box) * scale); u <= (x + box) * scale; u++)
                    {
                        float dx = u / scale - x, dy = v / scale - y;
                        float a = (dx * cos + dy * sin) / l, b = (-dx * sin + dy * cos - bend * (1 - a * a)) / w;
                        if (b is <= -1 or >= 1) continue;
                        var hair = hairs[Math.Min(8, (int)((b + 1) * 4.5f))];
                        if (a < hair.From || a > hair.To) continue;
                        int at = ((v % size + size) % size * size + (u % size + size) % size) * 4;
                        data[at] = (byte)Math.Clamp((0.5f - dx / Reach / 2) * 255 + 0.5f, 0, 255);
                        data[at + 1] = (byte)Math.Clamp((0.5f - dy / Reach / 2) * 255 + 0.5f, 0, 255);
                        (data[at + 2], data[at + 3]) = (own, rare);
                    }
            }
        return data;
    }
}
