using Godot;
using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Linq;
using System.Threading.Tasks;
using Transport.Presentation;
using Transport.World;

// Land around the camera for views that are too wide for trees and single stones. Its tiles are larger than those of
// SceneryTiles and have a corner of the land only every so many metres.
internal partial class WideTiles : Node3D
{
    private const int Cells = 64;
    // Fewer than all threads, so that the picture stays smooth.
    private static readonly int Running = Math.Clamp(System.Environment.ProcessorCount - 1, 2, 12);
    private readonly int step, size;
    private sealed class Tile
    {
        public Relief? Shown;
        public Relief? Asked;
        public Task<LandTile>? Work;
        public MeshInstance3D? Node;
        public float Top, Low;
    }
    private readonly Dictionary<(int X, int Y), Tile> tiles = new();
    private Relief? land;
    private Rect2 picture;

    public WideTiles(int step) => (this.step, size) = (step, step * Cells);

    public float Top => tiles.Values.Select(t => t.Top).DefaultIfEmpty().Max();
    public float Low => tiles.Values.Select(t => t.Low).DefaultIfEmpty().Min();
    public int Count => tiles.Count;
    public int Triangles => tiles.Values.Sum(t => t.Node?.Mesh is ArrayMesh mesh ? mesh.SurfaceGetArrayIndexLen(0) / 3 : 0);
    // Whether everything in the picture is there.
    public bool Complete => land != null && tiles.All(t => t.Value.Shown == land || !In(t.Key));

    public (int Ready, int All) Progress => (tiles.Values.Count(t => t.Shown == land), tiles.Count);

    private bool In((int X, int Y) key) => picture.Intersects(new(key.X, key.Y, 1, 1));

    // View is what should be visible. Old tiles stay in sight until the new ones are ready, unless they show another world.
    public void Aim(Relief now, bool other, Rect2 view)
    {
        if (other) Clear();
        (land, picture) = (now, new(view.Position / size, view.Size / size));
        int left = Mathf.FloorToInt(picture.Position.X), low = Mathf.FloorToInt(picture.Position.Y), right = Mathf.FloorToInt(picture.End.X), high = Mathf.FloorToInt(picture.End.Y);
        foreach (var key in tiles.Keys.Where(k => k.X < left - 2 || k.X > right + 2 || k.Y < low - 2 || k.Y > high + 2).ToArray()) Drop(key);
        for (int y = low; y <= high; y++)
            for (int x = left; x <= right; x++)
                // Coordinates of the world are 32-bit.
                if (Math.Abs((long)x) * size < int.MaxValue - 2L * size && Math.Abs((long)y) * size < int.MaxValue - 2L * size) tiles.TryAdd((x, y), new());
    }

    // Starts missing work and shows what is ready, for at most the given time.
    public void Advance(double milliseconds)
    {
        var clock = Stopwatch.StartNew();
        foreach (var tile in tiles.Values)
        {
            if (tile.Work is not { IsCompleted: true } work) continue;
            tile.Work = null;
            if (tile.Asked != land) continue;
            var made = work.GetAwaiter().GetResult();
            tile.Node?.QueueFree();
            tile.Node = null;
            (tile.Shown, tile.Top, tile.Low) = (land, made.Top, made.Low);
            foreach (var (node, _, _) in made.Nodes())
            {
                node.CastShadow = GeometryInstance3D.ShadowCastingSetting.Off;
                AddChild(tile.Node = node);
            }
            if (clock.Elapsed.TotalMilliseconds >= milliseconds) break;
        }
        int free = Running - tiles.Values.Count(t => t.Work != null);
        if (free <= 0 || land is not { } relief) return;
        var middle = picture.GetCenter();
        foreach (var (key, tile) in tiles.Where(t => t.Value.Work == null && t.Value.Shown != relief)
                     .OrderBy(t => middle.DistanceSquaredTo(new(t.Key.X + 0.5f, t.Key.Y + 0.5f))).Take(free).ToArray())
        {
            var bounds = new Transport.World.Window(key.X * size, key.Y * size, (key.X + 1) * size, (key.Y + 1) * size);
            tile.Asked = relief;
            tile.Work = Task.Run(() => new LandTile(new WideLand(relief, bounds, step)));
        }
    }

    // Waits for everything in view. Only for opening a world and for checks.
    public void Finish()
    {
        while (tiles.Values.Any(t => t.Shown != land))
        {
            Task.WaitAll(tiles.Values.Select(t => t.Work).OfType<Task>().ToArray());
            Advance(double.PositiveInfinity);
        }
    }

    public void Clear() { foreach (var key in tiles.Keys.ToArray()) Drop(key); }

    private void Drop((int, int) key)
    {
        tiles[key].Node?.QueueFree();
        tiles.Remove(key);
    }
}
