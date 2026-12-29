using Godot;
using System;
using System.IO;
using System.Linq;
using System.Threading.Tasks;

// Draws a concept from several sides into one picture, for looking at it without opening the models concept tool.
internal static class ConceptSheet
{
    private const int Wide = 640, High = 560;
    private static readonly Color Paper = new("d9d5cd");

    // The way from the model to the camera. The last view shows only the outline.
    private static readonly (string Name, Vector3 From, bool Flat)[] Views =
    [
        ("Front", new(0, 0, 1), false), ("Side", new(1, 0, 0), false), ("Top", new(0, 1, 0), false),
        ("From the right", new(0.75f, 0.55f, 1), false), ("From behind", new(-0.8f, 0.3f, -1), false), ("Outline", new(0.35f, 0.12f, 1), true)
    ];

    public static async Task Draw(Node host, Concept concept, string file)
    {
        var meshes = ConceptMesh.Build(concept).Where(m => m.Points.Count > 0).ToArray();
        if (meshes.Length == 0) throw new InvalidDataException("This concept is empty.");
        var points = meshes.SelectMany(m => m.Points).ToArray();
        var (low, high) = points.Aggregate((points[0], points[0]), (b, p) => (b.Item1.Min(p), b.Item2.Max(p)));
        var size = high - low;

        var sheet = new SubViewport { Size = new(Wide * 3, High * 2 + 40), RenderTargetUpdateMode = SubViewport.UpdateMode.Always };
        host.AddChild(sheet);
        sheet.AddChild(new ColorRect { Color = Ui.Dark, Size = sheet.Size });
        var (shapes, _) = concept.Cost();
        string about = FormattableString.Invariant($"{size.X:0.#} m wide, {size.Y:0.#} m high, {size.Z:0.#} m deep.  {shapes:0} shapes, {points.Length / 3} triangles");
        Write(sheet, about, new(12, High * 2 + 8));
        var colors = ConceptPaint.Colors(concept);
        var layers = concept.All().ToDictionary(l => l.Layer.Id, l => l.Layer);
        for (int i = 0; i < Views.Length; i++)
        {
            var (name, from, flat) = Views[i];
            var at = new Vector2(i % 3 * Wide, i / 3 * High);
            var view = new SubViewport { Size = new(Wide - 4, High - 4), OwnWorld3D = true, Msaa3D = Viewport.Msaa.Msaa4X, RenderTargetUpdateMode = SubViewport.UpdateMode.Always };
            var frame = new SubViewportContainer { Position = at };
            sheet.AddChild(frame);
            frame.AddChild(view);
            Light(view, flat, size.Length());
            foreach (var mesh in meshes) view.AddChild(Solid(mesh, flat, ConceptPaint.Material(colors[mesh.Id], layers[mesh.Id].Light, layers[mesh.Id].Strength)));
            Aim(view, points, from.Normalized(), (low + high) / 2, size.Length());
            Write(sheet, name, at + new Vector2(12, 8));
        }
        // Shadows and nested pictures need a few frames.
        for (int i = 0; i < 6; i++) await host.ToSignal(host.GetTree(), SceneTree.SignalName.ProcessFrame);
        var error = sheet.GetTexture().GetImage().SavePng(file);
        if (error != Error.Ok) throw new IOException($"Could not write {Path.GetFileName(file)}. {error}");
        GD.Print(about);
        var triangles = concept.Triangles();
        foreach (var (layer, level, _) in concept.All())
            GD.Print($"{new string(' ', level * 2)}{layer.Title}{(layer.Name == null ? "" : $" ({layer.Shape.ToLowerInvariant()})")}, about {triangles[layer.Id]:0} triangles");
        sheet.QueueFree();
    }

    private static void Write(Node on, string text, Vector2 at)
    {
        var label = Ui.Label(text, 20);
        (label.Theme, label.Position) = (Ui.Theme, at);
        label.AddThemeConstantOverride("outline_size", 8);
        label.AddThemeColorOverride("font_outline_color", Ui.Dark);
        on.AddChild(label);
    }

    private static void Light(SubViewport view, bool flat, float reach)
    {
        var air = new Godot.Environment
        {
            BackgroundMode = Godot.Environment.BGMode.Color, BackgroundColor = flat ? Paper : new("5d6165"), AmbientLightSource = Godot.Environment.AmbientSource.Color,
            AmbientLightColor = new("aeb9c8"), AmbientLightEnergy = 0.55f, SsaoEnabled = !flat
        };
        if (!flat) ConceptPaint.Halo(air);
        view.AddChild(new WorldEnvironment { Environment = air });
        if (flat) return;
        view.AddChild(new DirectionalLight3D { ShadowEnabled = true, LightEnergy = 1.1f, RotationDegrees = new(-48, 35, 0), DirectionalShadowMode = DirectionalLight3D.ShadowMode.Orthogonal, DirectionalShadowMaxDistance = reach * 3 + 10 });
        view.AddChild(new MeshInstance3D { Mesh = new PlaneMesh { Size = new(4000, 4000) }, Position = new(0, -0.02f, 0), MaterialOverride = new StandardMaterial3D { AlbedoColor = new("6f7376"), Roughness = 1 } });
    }

    private static MeshInstance3D Solid(LayerMesh mesh, bool flat, StandardMaterial3D paint)
    {
        var arrays = new Godot.Collections.Array();
        arrays.Resize((int)Mesh.ArrayType.Max);
        arrays[(int)Mesh.ArrayType.Vertex] = mesh.Points.ToArray();
        arrays[(int)Mesh.ArrayType.Normal] = mesh.Normals.ToArray();
        var made = new ArrayMesh();
        made.AddSurfaceFromArrays(Mesh.PrimitiveType.Triangles, arrays);
        return new()
        {
            Mesh = made, MaterialOverride = flat ? new StandardMaterial3D { AlbedoColor = Ui.Ink, ShadingMode = BaseMaterial3D.ShadingModeEnum.Unshaded } : paint
        };
    }

    // Without perspective, so that sizes can be compared. The model fills the picture except for a margin.
    private static void Aim(SubViewport view, Vector3[] points, Vector3 from, Vector3 middle, float reach)
    {
        var turn = Basis.LookingAt(-from, Math.Abs(from.Y) > 0.99f ? Vector3.Forward : Vector3.Up);
        var seen = points.Select(p => turn.Inverse() * (p - middle)).ToArray();
        float left = seen.Min(p => p.X), right = seen.Max(p => p.X), bottom = seen.Min(p => p.Y), top = seen.Max(p => p.Y);
        var camera = new Camera3D
        {
            Projection = Camera3D.ProjectionType.Orthogonal, Near = 0.05f, Far = reach * 4 + 10, Basis = turn,
            Position = middle + turn * new Vector3((left + right) / 2, (bottom + top) / 2, reach + 1), Size = Math.Max(0.1f, Math.Max(top - bottom, (right - left) * High / Wide) * 1.2f)
        };
        view.AddChild(camera);
        camera.Current = true;
    }
}
