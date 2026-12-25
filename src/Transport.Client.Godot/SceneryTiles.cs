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
    private const int Pines = 4, Grasses = 3, Flowers = 3, Tufts = 2, Rubbles = 2;
    // The order of the pieces below and of the batches of a tile.
    private const int Bed = 0, Sleeper = 1, Rail = 2, Pine = 3, Dead = Pine + Pines, Grass = Dead + 1, Fern = Grass + Grasses, Rock = Fern + 1,
        Flower = Rock + 1, Tuft = Flower + Flowers, Rubble = Tuft + Tufts, Kinds = Rubble + Rubbles;
    private sealed record Content(float[][] Batches, int Trees)
    {
        public int Extras => Batches[Flower..].Sum(b => b.Length) / Batch.Stride;
    }
    private sealed class Tile
    {
        public ImmutableArray<RailPath> Paths;
        public bool Stale;
        public Task<Content>? Work;
        public Node3D? Node;
        public int Trees, Extras;
    }

    // Paint and ink are drawn separately, because ink disappears from high above. Far is the widest view that still shows it.
    private sealed record Piece(ArrayMesh? Paint, ArrayMesh? Ink, float Far, bool Shadow, bool Patch = false);
    private Piece[] pieces;
    private float width;

    private readonly Dictionary<(long X, long Y), Tile> tiles = new();
    private Node3D ground = null!;
    private (uint Seed, bool Pine) world;
    private ImmutableArray<RailPath> built = [];
    private (long Left, long Bottom, long Right, long Top) range;

    private static long Cell(double metres) => (long)Math.Floor(metres / Size);

    public int Trees => tiles.Values.Sum(t => t.Trees);
    public int Count => tiles.Count;
    // Flower clumps, edge tufts and rubble in the fullest tile, and how many a tile may have.
    public int Extras => tiles.Values.Max(t => t.Extras);
    public static int MostExtras => Size * Size / 50;
    public int Builds { get; private set; }
    public Transport.World.Window Bounds =>
        new((int)range.Left * Size, (int)range.Bottom * Size, (int)(range.Right + 1) * Size, (int)(range.Top + 1) * Size);

    public SceneryTiles(Palette palette) => pieces = Pieces(palette);

    // Puts the same scenery into other colors. Nothing is generated again.
    public void Wear(Palette palette)
    {
        pieces = Pieces(palette);
        foreach (var tile in tiles.Values)
            foreach (var child in tile.Node?.GetChildren().OfType<MultiMeshInstance3D>() ?? [])
            {
                var piece = pieces[(int)child.GetMeta("piece")];
                child.Multimesh.Mesh = (bool)child.GetMeta("ink") ? piece.Ink : piece.Paint;
            }
    }

    private static Piece[] Pieces(Palette p)
    {
        // Sway is described in wind.gdshaderinc. Only plants have it.
        static Piece Make(Sketch s, float far, bool shadow, Vector3 sway = default) =>
            new(s.Painted(Ink.Paint(true, sway)), s.Inked(Ink.Strokes(true, sway)), far, shadow);
        Vector3 tree = new(0.035f, 1, 0.002f), dead = new(0.015f, 1, 0.002f), grass = new(0.45f, 1.5f, 0.09f), fern = new(0.28f, 1.3f, 0.06f),
            flower = new(0.3f, 1.4f, 0.05f), tuft = new(0.2f, 0.9f, 0.05f);
        return
        [
            Make(Models.Bed(p), 0, false), Make(Models.Sleeper(), 200, false), Make(Models.Rail(), float.PositiveInfinity, true),
            .. Enumerable.Range(0, Pines).Select(i => Make(Models.Pine(p, i), 330, true, tree)), Make(Models.DeadTree(p), 330, true, dead),
            .. Enumerable.Range(0, Grasses).Select(i => Make(Models.Grass(p, i), 300, false, grass)),
            Make(Models.Fern(p), 200, true, fern), Make(Models.Rock(p), 330, true),
            .. Enumerable.Range(0, Flowers).Select(i => Make(Models.Flowers(p, i), 170, false, flower) with { Patch = true }),
            .. Enumerable.Range(0, Tufts).Select(i => Make(Models.Tuft(p, i), 170, false, tuft) with { Patch = true }),
            .. Enumerable.Range(0, Rubbles).Select(i => Make(Models.Rubble(p, i), 230, true) with { Patch = true })
        ];
    }

    // One plane moves with the camera, so there is ground even where trees are still being prepared.
    public override void _Ready() =>
        AddChild(ground = new MeshInstance3D { Mesh = new PlaneMesh { Size = new(16000, 16000), Material = Ink.Ground() }, CastShadow = GeometryInstance3D.ShadowCastingSetting.Off });

    private static MultiMeshInstance3D Instances(Mesh mesh, float[] buffer, bool shadow) => new()
    {
        // Wind bends plants a little past the bounds of the mesh.
        ExtraCullMargin = 1,
        CastShadow = shadow ? GeometryInstance3D.ShadowCastingSetting.On : GeometryInstance3D.ShadowCastingSetting.Off,
        Multimesh = new MultiMesh
        {
            TransformFormat = MultiMesh.TransformFormatEnum.Transform3D, UseColors = true, Mesh = mesh,
            InstanceCount = buffer.Length / Batch.Stride, Buffer = buffer
        }
    };

    // Hides strokes that would be too fine to see. The camera is orthographic, so one height fits the whole picture.
    public void Zoom(float metres)
    {
        if (width == metres) return;
        width = metres;
        Sharpen();
    }

    // Also needed when the kind of ground changes.
    public void Sharpen()
    {
        foreach (var tile in tiles.Values) if (tile.Node != null) Sharpen(tile.Node);
    }

    private void Sharpen(Node3D node)
    {
        foreach (var child in node.GetChildren().OfType<MultiMeshInstance3D>())
            if (child.HasMeta("far")) child.Visible = width <= (float)child.GetMeta("far") && (Ink.Objects || !(bool)child.GetMeta("patch"));
    }

    // Says what should be visible. Keeps every tile whose content is still right.
    public void Aim(uint seed, bool pineForest, ImmutableArray<RailPath> paths, Rect2 view)
    {
        var centre = view.GetCenter();
        ground.Position = new(centre.X, 0, centre.Y);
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
        (tile.Trees, tile.Extras) = (content.Trees, content.Extras);
        for (int i = 0; i < Kinds; i++)
        {
            var (batch, piece) = (content.Batches[i], pieces[i]);
            if (batch.Length == 0) continue;
            // Only trees, rails and stones are painted at any distance.
            if (piece.Paint != null) Put(Instances(piece.Paint, batch, piece.Shadow), piece.Patch, false);
            if (piece.Ink != null) Put(Instances(piece.Ink, batch, false), true, true);

            void Put(MultiMeshInstance3D node, bool fades, bool ink)
            {
                node.SetMeta("piece", i);
                node.SetMeta("ink", ink);
                if (fades)
                {
                    node.SetMeta("far", piece.Far);
                    node.SetMeta("patch", piece.Patch);
                }
                tile.Node.AddChild(node);
            }
        }
        Sharpen(tile.Node);
    }

    // Runs on a worker. Uses only its arguments and plain values.
    private static Content Generate(ScenerySnapshot snapshot, Transport.World.Window bounds)
    {
        var batches = Enumerable.Range(0, Kinds).Select(_ => new Batch()).ToArray();
        int count = 0;
        foreach (var tree in ForestGenerator.Sample(snapshot, bounds))
        {
            count++;
            // A few trees are dead and a few are bright. The tint of a tree chooses its kind and how dark it is.
            bool dead = tree.Tint % 19 == 0, bright = tree.Tint % 14 == 1;
            float h = tree.Height * (dead ? 0.6f : 0.85f), shade = 0.82f + tree.Tint / 255f * 0.3f;
            batches[dead ? Dead : bright ? Pine + Pines - 1 : Pine + tree.Tint % (Pines - 1)].Add(Upright(tree.X, tree.Y, h, tree.Rotation), dead ? Colors.White : new(shade, shade, shade));
        }
        foreach (var plant in Undergrowth.Sample(snapshot, bounds))
        {
            // Clumps of grass lie roughly along one direction, like hatching.
            bool grass = plant.Kind == PlantKind.Grass;
            int kind = grass ? Grass + plant.Rotation % Grasses : plant.Kind == PlantKind.Fern ? Fern : Rock;
            batches[kind].Add(Upright(plant.X, plant.Y, (float)plant.Size, grass ? plant.Rotation % 50 : plant.Rotation), Colors.White);
        }
        Decorate(batches, snapshot, bounds);
        foreach (var path in snapshot.Built) Track(batches, path, bounds);
        return new([.. batches.Select(b => b.ToArray())], count);

        static Transform3D Upright(double x, double y, float size, int degrees) =>
            new(new Basis(Vector3.Up, Mathf.DegToRad(degrees)) * Basis.FromScale(Vector3.One * size), new((float)x, 0, (float)y));
    }

    // At most one flower clump, edge tuft or piece of rubble for every 50 square metres. Each asks what it would stand on.
    private static void Decorate(Batch[] batches, ScenerySnapshot snapshot, Transport.World.Window bounds)
    {
        const double step = 7.1, setback = 4.2;
        for (long j = (long)Math.Floor(bounds.Bottom / step); j * step < bounds.Top; j++)
        for (long i = (long)Math.Floor(bounds.Left / step); i * step < bounds.Right; i++)
        {
            // Depends only on the seed and the cell, so tiles agree along their borders.
            var random = new Random(HashOf(snapshot.Seed, i, j));
            for (int attempt = 0; attempt < 14; attempt++)
            {
                double x = (i + random.NextDouble()) * step, y = (j + random.NextDouble()) * step, chance = random.NextDouble(), turn = random.NextDouble() * Math.Tau;
                float size = 0.8f + random.NextSingle() * 0.5f;
                var (kind, depth) = Land.At((float)x, (float)y);
                int piece;
                if (kind == Land.Kind.Grass)
                {
                    if (Land.Drift((float)x, (float)y) < 0.62f || chance > 0.16) continue;
                    piece = Flower + Land.Bloom((float)x, (float)y);
                }
                else if (depth is > 0.1f and < 0.8f)
                {
                    // Leans from the grass over the splat.
                    float D(double dx, double dy) => Land.At((float)(x + dx), (float)(y + dy)).Depth;
                    turn = -Math.Atan2(D(0, 0.6) - D(0, -0.6), D(0.6, 0) - D(-0.6, 0));
                    piece = Tuft + random.Next(Tufts);
                }
                else if (kind == Land.Kind.Concrete && depth > 1.6f && chance < 0.12) piece = Rubble + random.Next(Rubbles);
                else continue;
                if (x < bounds.Left || y < bounds.Bottom || x >= bounds.Right || y >= bounds.Top) break;
                if (snapshot.Built.Any(p => p.Within(x, y, setback)) || snapshot.Alignment?.Within(x, y, setback) == true) break;
                batches[piece].Add(new(new Basis(Vector3.Up, (float)turn) * Basis.FromScale(Vector3.One * size), new((float)x, 0, (float)y)), Colors.White);
                break;
            }
        }
        static int HashOf(uint seed, long i, long j) => unchecked((int)((seed ^ (uint)i * 0x9e3779b1u) * 0x2c1b3c6du ^ (uint)j * 0x85ebca77u));
    }

    // Every metre of track belongs to the tile that holds its middle.
    private static void Track(Batch[] batches, RailPath path, Transport.World.Window bounds)
    {
        foreach (long mm in Preview.Samples(path, 1000, (bounds.Left + (double)bounds.Right) / 2,
                     (bounds.Top + (double)bounds.Bottom) / 2, Size / 2 + 2))
        {
            if (mm == path.LengthMm) break;
            long end = Math.Min(mm + 1000, path.LengthMm);
            var p = path.PointAt((mm + end) / 2);
            if (p.X < bounds.Left || p.X >= bounds.Right || p.Y < bounds.Bottom || p.Y >= bounds.Top) continue;
            var frame = new Transform3D(new Basis(Vector3.Up, -(float)p.Angle), new Vector3((float)p.X, 0, (float)p.Y));
            float length = (end - mm) / 1000f;
            Box(0.08f, 0, length + 0.05f, 0.2f, 5.6f, Bed);
            Box(0.26f, 0, 0.45f, 0.18f, 3.8f, Sleeper);
            Box(0.44f, -1, length + 0.025f, 0.2f, 0.22f, Rail);
            Box(0.44f, 1, length + 0.025f, 0.2f, 0.22f, Rail);

            void Box(float y, float z, float w, float h, float d, int kind) =>
                batches[kind].Add(frame * new Transform3D(Basis.FromScale(new Vector3(w, h, d)), new Vector3(0, y, z)), Colors.White);
        }
    }

    // Instance data in the layout of MultiMesh.Buffer, three rows of the transform followed by a tint.
    private sealed class Batch
    {
        public const int Stride = 16;
        private readonly List<float> values = new();

        public void Add(Transform3D pose, Color tint)
        {
            var (b, o, c) = (pose.Basis, pose.Origin, tint);
            values.AddRange([b.Row0.X, b.Row0.Y, b.Row0.Z, o.X, b.Row1.X, b.Row1.Y, b.Row1.Z, o.Y,
                b.Row2.X, b.Row2.Y, b.Row2.Z, o.Z, c.R, c.G, c.B, c.A]);
        }

        public float[] ToArray() => values.ToArray();
    }
}
