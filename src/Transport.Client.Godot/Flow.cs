using Godot;
using System;
using System.Collections.Generic;
using System.Collections.Immutable;
using System.Linq;

// A point of an outline in percent. Out is the distance from the middle and Up goes from -100 at the bottom to 100 at the top.
public readonly record struct Spot(double Out, double Up);

// A flowing shape: half an outline that is spun around the middle, like clay on a potter's wheel, and then made less regular.
// Lengths here are shares of half the size, so 1 is the edge of the box around the shape.
internal sealed class Flow
{
    public const int Spots = 6;
    // From the top to the bottom. The hat of the mushroom turns back under itself.
    public static readonly (string Name, ImmutableArray<Spot> Outline)[] Starts =
    [
        ("Dome", [new(0, 100), new(45, 88), new(78, 50), new(95, 0), new(100, -60), new(100, -100)]),
        ("Mushroom", [new(0, 100), new(60, 75), new(98, -10), new(90, -70), new(65, -45), new(0, 10)]),
        ("Onion", [new(0, 100), new(8, 60), new(55, 20), new(100, -30), new(85, -80), new(60, -100)]),
        ("Bell", [new(0, 100), new(40, 85), new(50, 20), new(60, -40), new(85, -85), new(100, -100)]),
        ("Tent", [new(0, 100), new(12, 60), new(30, 15), new(55, -30), new(80, -70), new(100, -100)])
    ];

    private readonly Vector2[] path;
    private readonly int sides, lobes;
    private readonly float depth, droop, twist, bend, uneven;
    private readonly float[] phase;

    public Flow(Layer layer)
    {
        var curve = Curve(layer.Outline, (int)layer.Facets);
        // Open ends are closed by a flat plate.
        if (curve[0].X > 1e-4f) curve.Insert(0, new(0, curve[0].Y));
        if (curve[^1].X > 1e-4f) curve.Add(new(0, curve[^1].Y));
        // An outline that was drawn upside down would show its inside.
        float volume = 0;
        for (int i = 0; i + 1 < curve.Count; i++) volume += (curve[i].X * curve[i].X + curve[i].X * curve[i + 1].X + curve[i + 1].X * curve[i + 1].X) * (curve[i].Y - curve[i + 1].Y);
        if (volume < 0) curve.Reverse();
        path = [.. curve];
        (sides, lobes) = (Sides(layer), (int)layer.Lobes);
        (depth, droop, uneven) = ((float)layer.LobeDepth / 100, (float)layer.Droop / 100, (float)layer.Uneven / 100);
        (twist, bend) = (Mathf.DegToRad((float)layer.Twist), (float)layer.Bend / 100 * Mathf.Pi / 2);
        // All copies of a layer are uneven in the same way, so a symmetry stays one.
        var random = new Random(layer.Seed);
        phase = [.. Enumerable.Range(0, 5).Select(_ => random.NextSingle() * Mathf.Tau)];
    }

    // Every lobe has the same number of sides, or lobes would look different from each other.
    private static int Sides(Layer layer)
    {
        int around = 8 + 4 * (int)layer.Facets, lobes = (int)layer.Lobes;
        return lobes == 0 ? around : lobes * Math.Max(4, (around + lobes - 1) / lobes);
    }

    public static int Faces(Layer layer) => 2 * Sides(layer) * ((Spots - 1) * (int)layer.Facets + 1);

    // A smooth curve through all points.
    public static List<Vector2> Curve(ImmutableArray<Spot> outline, int steps)
    {
        Vector2 P(int i) { var spot = outline[Math.Clamp(i, 0, outline.Length - 1)]; return new((float)spot.Out / 100, (float)spot.Up / 100); }
        var curve = new List<Vector2> { P(0) };
        for (int i = 0; i + 1 < outline.Length; i++)
            for (int j = 1; j <= steps; j++)
                curve.Add(P(i).CubicInterpolate(P(i + 1), P(i - 1), P(i + 2), (float)j / steps).Clamp(new(0, -1), Vector2.One));
        return curve;
    }

    // Where a point of the spun outline ends up.
    private Vector3 Shape(float r, float h, float angle, Vector3 half)
    {
        float wave = lobes == 0 ? 0 : (1 - MathF.Cos(lobes * angle)) / 2;
        float across = r * (1 - depth * 0.6f * wave * r), up = h - droop * wave * r * r;
        if (uneven > 0)
        {
            across *= 1 + uneven * 0.35f * (0.5f * MathF.Sin(angle + phase[0]) + 0.3f * MathF.Sin(2 * angle + phase[1] + h * 1.5f) + 0.2f * MathF.Sin(3 * angle + phase[2] - h * 2));
            up += uneven * 0.4f * r * (0.6f * MathF.Sin(angle + phase[3]) + 0.4f * MathF.Sin(2 * angle + phase[4]));
        }
        float turned = angle + Turn(h);
        var p = new Vector3(MathF.Cos(turned) * across, up, MathF.Sin(turned) * across) * half;
        if (Math.Abs(bend) < 1e-3f) return p;
        // The middle line becomes a part of a circle and keeps its length.
        float tall = 2 * half.Y, round = tall / bend, way = bend * (p.Y + half.Y) / tall;
        return new(round * (1 - MathF.Cos(way)) + p.X * MathF.Cos(way), round * MathF.Sin(way) - p.X * MathF.Sin(way) - half.Y, p.Z);
    }

    private float Turn(float h) => twist * (h + 1) / 2;

    // The same as Body.Skin: the surface of the box goes to the outer surface of the shape, seen from the middle.
    public Vector3 Skin(Vector3 p, Vector3 half)
    {
        var n = p / half;
        float share = Math.Max(Math.Abs(n.X), Math.Max(Math.Abs(n.Y), Math.Abs(n.Z)));
        if (share == 0) return Shape(0, 0, 0, half);
        var way = new Vector2(new Vector2(n.X, n.Z).Length(), n.Y) / share;
        var at = way.X < 1e-4f ? new(0, way.Y > 0 ? path[0].Y : path[^1].Y) : way * Farthest(way);
        at *= share;
        return Shape(at.X, at.Y, MathF.Atan2(n.Z, n.X) - Turn(at.Y), half);
    }

    // How far away the outline is in a direction. The outermost place counts if there are several.
    private float Farthest(Vector2 way)
    {
        float best = 0;
        for (int i = 0; i + 1 < path.Length; i++)
        {
            Vector2 a = path[i], along = path[i + 1] - a;
            float across = way.Cross(along);
            if (Math.Abs(across) < 1e-9f) continue;
            float far = a.Cross(along) / across, share = a.Cross(way) / across;
            if (share is >= -1e-4f and <= 1.0001f) best = Math.Max(best, far);
        }
        return best;
    }

    public List<(Vector3 A, Vector3 B, Vector3 C, Vector3 Normal)> Triangles(Vector3 half)
    {
        List<(Vector3, Vector3, Vector3, Vector3)> all = [];
        var rings = path.Select(p => Enumerable.Range(0, sides).Select(i => Shape(p.X, p.Y, Mathf.Tau * i / sides, half)).ToArray()).ToArray();
        for (int k = 0; k + 1 < rings.Length; k++)
            for (int i = 0; i < sides; i++)
            {
                int next = (i + 1) % sides;
                Triangle(rings[k][i], rings[k][next], rings[k + 1][next]);
                Triangle(rings[k][i], rings[k + 1][next], rings[k + 1][i]);
            }
        return all;

        void Triangle(Vector3 a, Vector3 b, Vector3 c)
        {
            var across = (b - a).Cross(c - a);
            float size = across.Length();
            if (size >= 1e-12f) all.Add((a, c, b, across / size));
        }
    }
}

// Draws the outline of a flowing shape and lets the mouse move its points.
internal partial class OutlineEditor : Control
{
    private const float Handle = 5, Grab = 16;
    public event Action<ImmutableArray<Spot>>? Changed;
    public event Action? Ended;
    private ImmutableArray<Spot> outline = Flow.Starts[0].Outline;
    private int? held;

    public OutlineEditor()
    {
        CustomMinimumSize = new(0, 170);
        SizeFlagsHorizontal = SizeFlags.ExpandFill;
        TooltipText = "Drag the points. The right half is spun around the middle";
    }

    public void Display(ImmutableArray<Spot> now) { if (now != outline) { outline = now; QueueRedraw(); } }

    private Vector2 Middle => Size / 2;
    private Vector2 Reach => new(Size.X / 2 - 12, Size.Y / 2 - 12);
    private Vector2 Pixel(Vector2 share, int side = 1) => Middle + new Vector2(share.X * side, -share.Y) * Reach;
    private Vector2 Pixel(Spot spot) => Pixel(new Vector2((float)spot.Out, (float)spot.Up) / 100);

    public override void _Draw()
    {
        DrawRect(new(Vector2.Zero, Size), Ui.Dark);
        DrawLine(new(Middle.X, 4), new(Middle.X, Size.Y - 4), Ui.Dim);
        var curve = Flow.Curve(outline, 10);
        foreach (int side in new[] { -1, 1 }) DrawPolyline([.. curve.Select(p => Pixel(p, side))], side == 1 ? Ui.Text : Ui.Dim, 2, true);
        for (int i = 0; i < outline.Length; i++) DrawCircle(Pixel(outline[i]), i == held ? Handle + 2 : Handle, Ui.Lit);
    }

    public override void _GuiInput(InputEvent input)
    {
        if (input is InputEventMouseButton { ButtonIndex: MouseButton.Left } button)
        {
            if (button.Pressed)
            {
                int near = Enumerable.Range(0, outline.Length).MinBy(i => Pixel(outline[i]).DistanceTo(button.Position));
                if (Pixel(outline[near]).DistanceTo(button.Position) <= Grab) held = near;
            }
            else if (held != null) { held = null; Ended?.Invoke(); }
            QueueRedraw();
            AcceptEvent();
        }
        else if (input is InputEventMouseMotion motion && held is { } moved)
        {
            var share = (motion.Position - Middle) / Reach;
            Changed?.Invoke(outline.SetItem(moved, new(Math.Round(Math.Clamp(share.X, 0, 1) * 100), Math.Round(Math.Clamp(-share.Y, -1, 1) * 100))));
            AcceptEvent();
        }
    }
}
