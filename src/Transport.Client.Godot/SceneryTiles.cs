using Godot;
using System;
using System.Collections.Generic;
using System.Collections.Immutable;
using System.Diagnostics;
using System.Linq;
using System.Threading.Tasks;
using Transport.Presentation;
using Transport.World;

// Trees and rails around the camera in square tiles. Workers prepare instance data from immutable input and the main
// thread only uploads it, so moving the camera never waits. Tiles are disposable and hold no game state.
internal partial class SceneryTiles : Node3D
{
    private const int Size = 256, Spare = 2, Running = 8;
    private sealed record Content(float[] Boxes, float[] Pines, int Trees);
    private sealed class Tile
    {
        public ImmutableArray<RailPath> Paths;
        public bool Stale;
        public Task<Content>? Work;
        public Node3D? Node;
        public int Trees;
    }

    private readonly Dictionary<(long X, long Y), Tile> tiles = new();
    private readonly BoxMesh box = new() { Material = Painted() };
    // Straight sides need no rings between the ends.
    private readonly CylinderMesh cone = new() { TopRadius = 0, BottomRadius = 1, Height = 1, RadialSegments = 8, Rings = 0, Material = Painted() };
    private Node3D ground = null!;
    private (uint Seed, bool Pine) world;
    private ImmutableArray<RailPath> built = [];
    private (long Left, long Bottom, long Right, long Top) range;

    private static StandardMaterial3D Painted() => new() { VertexColorUseAsAlbedo = true, Roughness = 0.8f };
    private static long Cell(double metres) => (long)Math.Floor(metres / Size);

    public int Trees => tiles.Values.Sum(t => t.Trees);
    public int Count => tiles.Count;
    public int Builds { get; private set; }
    public Transport.World.Window Bounds =>
        new((int)range.Left * Size, (int)range.Bottom * Size, (int)(range.Right + 1) * Size, (int)(range.Top + 1) * Size);

    // One box moves with the camera, so there is ground even where trees are still being prepared.
    public override void _Ready()
    {
        var slab = new Batch();
        slab.Add(new(Basis.FromScale(new(16000, 4, 16000)), Vector3.Zero), new("93bd57"));
        AddChild(ground = Instances(box, slab.ToArray()));
    }

    private static MultiMeshInstance3D Instances(Mesh mesh, float[] buffer) => new() { Multimesh = new MultiMesh
    {
        TransformFormat = MultiMesh.TransformFormatEnum.Transform3D, UseColors = true, Mesh = mesh,
        InstanceCount = buffer.Length / Batch.Stride, Buffer = buffer
    }};

    // Says what should be visible. Keeps every tile whose content is still right.
    public void Aim(uint seed, bool pineForest, ImmutableArray<RailPath> paths, Rect2 view)
    {
        var centre = view.GetCenter();
        ground.Position = new(centre.X, -2, centre.Y);
        var next = (Cell(view.Position.X), Cell(view.Position.Y), Cell(view.End.X), Cell(view.End.Y));
        bool other = world != (seed, pineForest), edited = other || paths != built;
        if (!edited && next == range && tiles.Count > 0) return;
        if (other) foreach (var key in tiles.Keys.ToArray()) Drop(key);
        (world, built, range) = ((seed, pineForest), paths, next);

        // Tiles just outside the view stay for a while, because the camera often turns back.
        foreach (var key in tiles.Keys.Where(k => k.X < range.Left - Spare || k.X > range.Right + Spare ||
                     k.Y < range.Bottom - Spare || k.Y > range.Top + Spare).ToArray()) Drop(key);
        if (edited)
            foreach (var (key, tile) in tiles)
            {
                var near = Near(key);
                if (near.SequenceEqual(tile.Paths)) continue;
                (tile.Paths, tile.Stale) = (near, true);
            }
        for (long y = range.Bottom; y <= range.Top; y++)
            for (long x = range.Left; x <= range.Right; x++)
                // Coordinates of the world are 32-bit.
                if (!tiles.ContainsKey((x, y)) && x * Size >= int.MinValue && (x + 1) * Size <= int.MaxValue &&
                    y * Size >= int.MinValue && (y + 1) * Size <= int.MaxValue)
                    tiles.Add((x, y), new() { Paths = Near((x, y)), Stale = true });
    }

    // Starts missing work and shows what is ready, for at most the given time.
    public void Advance(double milliseconds)
    {
        var clock = Stopwatch.StartNew();
        foreach (var tile in tiles.Values)
        {
            if (tile.Work is not { IsCompleted: true } work) continue;
            tile.Work = null;
            // An edit during the work already asked for a newer version.
            if (!tile.Stale) Show(tile, work.GetAwaiter().GetResult());
            if (clock.Elapsed.TotalMilliseconds >= milliseconds) break;
        }
        int free = Running - tiles.Values.Count(t => t.Work != null);
        if (free <= 0 || !tiles.Values.Any(t => t.Stale)) return;
        double x = (range.Left + range.Right) / 2d, y = (range.Bottom + range.Top) / 2d;
        foreach (var (key, tile) in tiles.Where(t => t.Value is { Stale: true, Work: null })
                     .OrderBy(t => Math.Abs(t.Key.X - x) + Math.Abs(t.Key.Y - y)).Take(free).ToArray())
        {
            var bounds = new Transport.World.Window((int)(key.X * Size), (int)(key.Y * Size), (int)((key.X + 1) * Size), (int)((key.Y + 1) * Size));
            var snapshot = Preview.World(world.Seed, world.Pine, tile.Paths);
            tile.Stale = false;
            tile.Work = Task.Run(() => Generate(snapshot, bounds));
        }
    }

    // Waits for everything in view. Only for opening a world and for checks.
    public void Finish()
    {
        while (tiles.Values.Any(t => t.Stale || t.Work != null))
        {
            Task.WaitAll(tiles.Values.Select(t => t.Work).OfType<Task>().ToArray());
            Advance(double.PositiveInfinity);
        }
    }

    private void Drop((long, long) key)
    {
        tiles[key].Node?.QueueFree();
        tiles.Remove(key);
    }

    // Track that can draw rails in a tile or clear its trees.
    private ImmutableArray<RailPath> Near((long X, long Y) key)
    {
        const double reach = Size * 0.7072 + 10;
        double x = (key.X + 0.5) * Size, y = (key.Y + 0.5) * Size;
        return [.. built.Where(p => p.Within(x, y, reach))];
    }

    private void Show(Tile tile, Content content)
    {
        Builds++;
        tile.Node?.QueueFree();
        AddChild(tile.Node = new Node3D());
        tile.Trees = content.Trees;
        if (content.Boxes.Length > 0) tile.Node.AddChild(Instances(box, content.Boxes));
        if (content.Pines.Length > 0) tile.Node.AddChild(Instances(cone, content.Pines));
    }

    // Runs on a worker. Uses only its arguments and plain values.
    private static Content Generate(ScenerySnapshot snapshot, Transport.World.Window bounds)
    {
        Batch boxes = new(), pines = new();
        int count = 0;
        Color dark = new("126453"), light = new("61aa55"), trunk = new("754432");
        foreach (var tree in ForestGenerator.Sample(snapshot, bounds))
        {
            count++;
            float h = tree.Height * 0.7f;
            var tint = dark.Lerp(light, tree.Tint / 255f);
            boxes.Add(new(Basis.FromScale(new(0.65f, h * 0.36f, 0.65f)), new(tree.X, h * 0.18f, tree.Y)), trunk);
            for (int layer = 0; layer < 3; layer++)
            {
                float radius = h * (0.25f - layer * 0.043f);
                var basis = Basis.FromScale(new Vector3(radius, h * 0.46f, radius))
                    .Rotated(Vector3.Up, Mathf.DegToRad(tree.Rotation));
                pines.Add(new(basis, new Vector3(tree.X, h * (0.41f + layer * 0.18f), tree.Y)), tint.Lightened(layer * 0.055f));
            }
        }
        foreach (var path in snapshot.Built) Track(boxes, path, bounds);
        return new(boxes.ToArray(), pines.ToArray(), count);
    }

    // Every metre of track belongs to the tile that holds its middle.
    private static void Track(Batch boxes, RailPath path, Transport.World.Window bounds)
    {
        Color ballast = new("998f7d"), sleeper = new("604633"), rail = new("aab4ba");
        foreach (long mm in Preview.Samples(path, 1000, (bounds.Left + (double)bounds.Right) / 2,
                     (bounds.Top + (double)bounds.Bottom) / 2, Size / 2 + 2))
        {
            if (mm == path.LengthMm) break;
            long end = Math.Min(mm + 1000, path.LengthMm);
            var p = path.PointAt((mm + end) / 2);
            if (p.X < bounds.Left || p.X >= bounds.Right || p.Y < bounds.Bottom || p.Y >= bounds.Top) continue;
            var frame = new Transform3D(new Basis(Vector3.Up, -(float)p.Angle), new Vector3((float)p.X, 0, (float)p.Y));
            float length = (end - mm) / 1000f;
            Box(0.08f, 0, length + 0.05f, 0.2f, 5, ballast);
            Box(0.26f, 0, 0.45f, 0.18f, 3.8f, sleeper);
            Box(0.44f, -1, length + 0.025f, 0.2f, 0.2f, rail);
            Box(0.44f, 1, length + 0.025f, 0.2f, 0.2f, rail);

            void Box(float y, float z, float w, float h, float d, Color color) =>
                boxes.Add(frame * new Transform3D(Basis.FromScale(new Vector3(w, h, d)), new Vector3(0, y, z)), color);
        }
    }

    // Instance data in the layout of MultiMesh.Buffer, three rows of the transform followed by a linear color.
    private sealed class Batch
    {
        public const int Stride = 16;
        private readonly List<float> values = new();

        public void Add(Transform3D pose, Color tint)
        {
            var (b, o, c) = (pose.Basis, pose.Origin, tint.SrgbToLinear());
            values.AddRange([b.Row0.X, b.Row0.Y, b.Row0.Z, o.X, b.Row1.X, b.Row1.Y, b.Row1.Z, o.Y,
                b.Row2.X, b.Row2.Y, b.Row2.Z, o.Z, c.R, c.G, c.B, c.A]);
        }

        public float[] ToArray() => values.ToArray();
    }
}
