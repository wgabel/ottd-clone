using Godot;
using System;
using System.Linq;
using Transport.Simulation;
using Resource = Transport.Simulation.Resource;

// Small pictures of goods. The same one stands for a resource in every panel and beside the pointer.
internal static class Goods
{
    private static readonly Color Edge = new("0e1b28");

    // Fills a square with this side around the middle. Shapes differ, so that color is not needed to tell them apart.
    public static void Draw(CanvasItem on, Resource kind, Vector2 middle, float side)
    {
        float unit = side / 20;
        Vector2[] At(float[] p) => [.. p.Chunk(2).Select(q => middle + new Vector2(q[0] - 10, q[1] - 10) * unit)];
        void Shape(string color, params float[] p)
        {
            var points = At(p);
            on.DrawColoredPolygon(points, new(color));
            on.DrawPolyline([.. points, points[0]], Edge, 1.4f * unit, true);
        }
        void Line(string color, float width, params float[] p) => on.DrawPolyline(At(p), new(color), width * unit, true);
        switch (kind)
        {
            case Resource.Coal:
                Shape("5d5668", 3, 17, 1, 11, 6, 7, 11, 10, 12, 17);
                Shape("7a7288", 9, 17, 8, 9, 12, 2, 18, 7, 19, 15, 15, 18);
                Line("b9b3c0", 1.5f, 11, 9, 13, 5, 16, 8);
                break;
            case Resource.Iron:
                foreach (var (x, y, r) in new[] { (6f, 13f, 5f), (14, 13, 5), (10, 6.5f, 5) })
                {
                    on.DrawCircle(At([x, y])[0], (r + 0.8f) * unit, Edge, true, -1, true);
                    on.DrawCircle(At([x, y])[0], r * unit, new("d9794a"), true, -1, true);
                    on.DrawCircle(At([x - 1.4f, y - 1.6f])[0], 1.4f * unit, new("f4b48c"), true, -1, true);
                }
                break;
            case Resource.Steel:
                Shape("a9c3d2", 2, 3, 18, 3, 18, 7, 12.5f, 7, 12.5f, 13, 18, 13, 18, 17, 2, 17, 2, 13, 7.5f, 13, 7.5f, 7, 2, 7);
                Line("e8f4fa", 1.4f, 3.5f, 4.4f, 16.5f, 4.4f);
                break;
            case Resource.Food:
                // An ear of wheat.
                Line("d9a441", 2, 10, 19, 10, 5);
                Shape("f6cf62", 10, 0.5f, 12.5f, 4, 10, 7.5f, 7.5f, 4);
                foreach (float y in new[] { 5f, 9, 13 })
                {
                    Shape("f6cf62", 10, y + 4, 11.5f, y + 0.5f, 17, y - 1, 15.5f, y + 3.5f);
                    Shape("f6cf62", 10, y + 4, 8.5f, y + 0.5f, 3, y - 1, 4.5f, y + 3.5f);
                }
                break;
            default:
                // A broken cog.
                for (int i = 0; i < 6; i++)
                {
                    float a = i * Mathf.Tau / 8 + 0.3f, c = MathF.Cos(a), s = MathF.Sin(a);
                    Line("9b6a50", 4.2f, 10 + c * 5, 10 + s * 5, 10 + c * 9, 10 + s * 9);
                }
                on.DrawArc(At([10, 10])[0], 5 * unit, 0, Mathf.Tau * 0.86f, 24, new("b98468"), 4 * unit, true);
                break;
        }
    }

    public static string Carries(WagonKind kind) => string.Join(", ", Industry.Resources.Where(r => Industry.WagonFor(r) == kind).Select(r => r.Name()));
}

internal partial class GoodsIcon : Control
{
    private readonly Resource kind;
    public GoodsIcon(Resource kind)
    {
        this.kind = kind;
        (CustomMinimumSize, SizeFlagsVertical, TooltipText) = (new(22, 22), SizeFlags.ShrinkCenter, kind.ToString());
    }
    public override void _Draw() => Goods.Draw(this, kind, Size / 2, 20);
}

// Switches one resource on or off for a stop.
internal partial class GoodsButton : Button
{
    private readonly Resource kind;
    public GoodsButton(Resource kind, string verb, bool on, Action toggled)
    {
        this.kind = kind;
        (Name, FocusMode, CustomMinimumSize, TooltipText) = ($"{verb}{kind}", FocusModeEnum.None, new(34, 32), $"{verb} {kind.Name()}: {(on ? "yes" : "no")}");
        foreach (var (state, color) in new[] { ("normal", on ? "ffda66" : "26405a"), ("hover", on ? "ffe694" : "35587a"), ("pressed", "ffda66") })
            AddThemeStyleboxOverride(state, GameBar.Panel(color, 4, 4, 6));
        Pressed += toggled;
    }
    public override void _Draw() => Goods.Draw(this, kind, Size / 2, 20);
}
