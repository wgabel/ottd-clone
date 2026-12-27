using Godot;
using System;
using System.Collections.Generic;
using Transport.World;

// Tells which land around a view is high enough to be seen in it or to throw a shadow into it. The highest summits of a world
// reach a kilometre far, but most views have none near them. Heights are asked every 128 m and kept.
internal sealed class Skyline(Relief land)
{
    private const int Step = 128, Side = 4, Size = Step * Side;
    private readonly Dictionary<(int X, int Y), float> heights = new();
    public Relief Land { get; } = land;

    private float Highest((int X, int Y) key)
    {
        if (heights.TryGetValue(key, out float known)) return known;
        if (heights.Count > 20000) heights.Clear();
        double top = 0;
        for (int j = 0; j <= Side; j++)
        for (int i = 0; i <= Side; i++)
            top = Math.Max(top, Land.Alone(((long)key.X * Side + i) * (Step / Relief.Cell), ((long)key.Y * Side + j) * (Step / Relief.Cell)));
        // Summits lie between the places asked.
        return heights[key] = Math.Min(Land.Highest, (float)(top == 0 ? 0 : top * 1.2 + 40));
    }

    // The view with all land that reaches into it. Lean is how far a metre of height reaches sideways.
    public Rect2 Around(Rect2 view, Vector2 lean)
    {
        Rect2 Reach(float height) => view.Merge(new(view.Position + lean * height, view.Size));
        var most = Reach(Land.Highest);
        var all = view;
        for (int y = Mathf.FloorToInt(most.Position.Y / Size); y <= Mathf.FloorToInt(most.End.Y / Size); y++)
        for (int x = Mathf.FloorToInt(most.Position.X / Size); x <= Mathf.FloorToInt(most.End.X / Size); x++)
        {
            var cell = new Rect2((float)x * Size, (float)y * Size, Size, Size);
            if (all.Encloses(cell.Intersection(most))) continue;
            var part = Reach(Highest((x, y))).Intersection(cell);
            if (part.HasArea()) all = all.Merge(part);
        }
        return all;
    }
}
