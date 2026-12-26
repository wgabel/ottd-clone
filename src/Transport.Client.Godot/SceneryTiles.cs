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
    private const int Size = 256, Spare = 2;
    // Tiles prepared at the same time, one for each thread of the processor.
    private static readonly int Running = Math.Clamp(System.Environment.ProcessorCount, 4, 16);
    // Wider views need no fine rock and no grass, flowers and stones, which are as small as a pixel there, so tiles are ready several times sooner. It is wider
    // than any view that shows them, so they are there in time when the view comes closer.
    private const float Wide = LandTile.Close * 1.3f;
    private const int Pines = 4, Leaves = 3, Grasses = 3, Flowers = 3, Tufts = 2, Rubbles = 2, ReedKinds = 2, LilyKinds = 3;
    // The order of the pieces below and of the batches of a tile.
    private const int Bed = 0, Sleeper = 1, Rail = 2, Pine = 3, Leafy = Pine + Pines, Dead = Leafy + Leaves, Grass = Dead + 1, Fern = Grass + Grasses, Rock = Fern + 1,
        Flower = Rock + 1, Tuft = Flower + Flowers, Rubble = Tuft + Tufts, Reeds = Rubble + Rubbles, WaterReeds = Reeds + ReedKinds, Iris = WaterReeds + ReedKinds, Lily = Iris + 1,
        House = Lily + LilyKinds, Hall = House + RelicModels.Houses, Chimney = Hall + RelicModels.Halls, Car = Chimney + 1, Pylon = Car + RelicModels.Cars, Downed = Pylon + 1, Wire = Downed + 1, Strand = Wire + 1, Kinds = Strand + 1;
    private sealed record Content(float[][] Batches, int Trees, LandTile Land)
    {
        public int Extras => Batches[Flower..Reeds].Sum(b => b.Length) / Batch.Stride;
    }
    private sealed class Tile
    {
        public ImmutableArray<BuiltTrack> Paths;
        public bool Stale;
        // Whether it has everything that close views show.
        public bool Detail;
        public Task<Content>? Work;
        public Node3D? Node;
        public int Trees, Extras;
        public float Top, Low;
    }

    // Paint and ink are drawn separately, because ink disappears from high above. Far is the widest view that still shows it.
    private sealed record Piece(ArrayMesh? Paint, ArrayMesh? Ink, float Far, bool Shadow, bool Patch = false)
    {
        // Remains of the old world have a switch of their own, and their paint disappears in wider views than this.
        public float? Remains { get; init; }
    }
    // Views wider than this show only land, from the narrowest of these that is wide enough. Only the workshop has such views.
    public const float Widest = 1600;
    // Plants in lakes disappear in wider views than this, where waves fade out too.
    private const float Lakeside = 200;
    // Wrecks of cars go first when the view gets wider, then houses and pylons. Roads are painted on the ground and stay.
    private const float Wrecks = 500, Walls = 1100;
    private readonly (float Widest, WideTiles Tiles)[] wide = [(3600, new(16)), (float.PositiveInfinity, new(32))];
    private readonly Node3D close = new();
    // What is in sight. It changes when what the view asks for is ready.
    private Node3D shown;
    private uint wideSeed;
    private WideTiles? Asked => width <= Widest ? null : wide.First(w => width <= w.Widest).Tiles;
    private Piece[] pieces;
    private float width;

    private readonly Dictionary<(long X, long Y), Tile> tiles = new();
    public GroundSheet Ground { get; } = new();
    private (uint Seed, bool Pine, LandShape Land) world;
    private Relief relief = new(0, default);
    private GullyRecipe gullies = GullyRecipe.Game;
    private ImmutableArray<Site> sites = [];
    private Remains? old;
    private ImmutableArray<BuiltTrack> built = [];
    private (long Left, long Bottom, long Right, long Top) range;
    // What is in the picture, in tiles.
    private Rect2 picture;

    private static long Cell(double metres) => (long)Math.Floor(metres / Size);

    public int Trees => tiles.Values.Sum(t => t.Trees);
    public int Count => tiles.Count;
    // The highest land that is loaded, in metres.
    public float Top => shown is WideTiles far ? far.Top : tiles.Count == 0 ? 0 : tiles.Values.Max(t => t.Top);
    public float Low => shown is WideTiles far ? far.Low : tiles.Count == 0 ? 0 : tiles.Values.Min(t => t.Low);
    public bool InWideView => shown != close;
    public int WideTriangles => shown is WideTiles far ? far.Triangles : 0;
    // Flower clumps, edge tufts and rubble in the fullest tile, and how many a tile may have.
    public int Extras => tiles.Values.Max(t => t.Extras);
    public static int MostExtras => Size * Size / 50;
    public int Builds { get; private set; }
    public Transport.World.Window Bounds =>
        new((int)range.Left * Size, (int)range.Bottom * Size, (int)(range.Right + 1) * Size, (int)(range.Top + 1) * Size);

    public SceneryTiles(Palette palette) => (pieces, shown) = (Pieces(palette), close);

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
        Vector3 tree = new(0.035f, 1, 0.002f), crown = new(0.04f, 1, 0.004f), dead = new(0.015f, 1, 0.002f), grass = new(0.45f, 1.5f, 0.09f), fern = new(0.28f, 1.3f, 0.06f),
            flower = new(0.3f, 1.4f, 0.05f), tuft = new(0.2f, 0.9f, 0.05f), reed = new(0.3f, 1.4f, 0.07f);
        return
        [
            Make(Models.Bed(p), 0, false), Make(Models.Sleeper(), 200, false), Make(Models.Rail(), float.PositiveInfinity, true),
            .. Enumerable.Range(0, Pines).Select(i => Make(Models.Pine(p, i), 330, true, tree)),
            .. Enumerable.Range(0, Leaves).Select(i => Make(Models.Leafy(p, i), 330, true, crown)), Make(Models.DeadTree(p), 330, true, dead),
            .. Enumerable.Range(0, Grasses).Select(i => Make(Models.Grass(p, i), 300, false, grass)),
            Make(Models.Fern(p), 200, true, fern), Make(Models.Rock(p), 330, true),
            .. Enumerable.Range(0, Flowers).Select(i => Make(Models.Flowers(p, i), 170, false, flower) with { Patch = true }),
            .. Enumerable.Range(0, Tufts).Select(i => Make(Models.Tuft(p, i), 170, false, tuft) with { Patch = true }),
            .. Enumerable.Range(0, Rubbles).Select(i => Make(Models.Rubble(p, i), 230, true) with { Patch = true }),
            .. Enumerable.Range(0, ReedKinds).Select(i => Make(Models.Reeds(p, i), 300, true, reed)),
            .. Enumerable.Range(0, ReedKinds).Select(i => Make(Models.Reeds(p, ReedKinds + i, true), Lakeside, true, reed) with { Patch = true }),
            Make(Models.Irises(p), Lakeside, true, flower) with { Patch = true },
            .. Enumerable.Range(0, LilyKinds).Select(i => Make(Models.Lilies(p, i), Lakeside, false) with { Patch = true }),
            .. Enumerable.Range(0, RelicModels.Houses).Select(i => Make(RelicModels.House(p, i), 400, true) with { Remains = Walls }),
            .. Enumerable.Range(0, RelicModels.Halls).Select(i => Make(RelicModels.Hall(p, i), 500, true) with { Remains = Walls }),
            Make(RelicModels.Chimney(p), 400, true) with { Remains = Walls },
            .. Enumerable.Range(0, RelicModels.Cars).Select(i => Make(RelicModels.Car(p, i), 300, true) with { Remains = Wrecks }),
            Make(RelicModels.Pylon(p, false), 400, true) with { Remains = Walls }, Make(RelicModels.Pylon(p, true), 400, true) with { Remains = Walls },
            Make(RelicModels.Wire(), 700, false) with { Remains = Walls }, Make(RelicModels.Strand(), 500, false) with { Remains = Walls }
        ];
    }

    public override void _Ready()
    {
        AddChild(Ground);
        AddChild(close);
        foreach (var (_, far) in wide) { far.Hide(); AddChild(far); }
    }

    private void Swap()
    {
        Node3D next = Asked is { } far ? far : close;
        if (next == shown || (next is WideTiles ready ? !ready.Complete : tiles.Any(t => (t.Value.Stale || t.Value.Work != null) && Away(t.Key) == 0))) return;
        shown.Hide();
        // Its tiles are of no use until the view is that wide again.
        if (shown is WideTiles old) old.Clear();
        (shown = next).Show();
    }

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
        foreach (var child in node.GetChildren().OfType<GeometryInstance3D>())
            if (child.HasMeta("far")) child.Visible = width <= (float)child.GetMeta("far") && (!child.HasMeta("near") || width > (float)child.GetMeta("near")) && (Ink.Objects || !child.HasMeta("patch") || !(bool)child.GetMeta("patch")) && (Ink.Remains || !child.HasMeta("remains"));
    }

    // Says what should be visible, and what of it is in the picture and not only throws shadows into it. Keeps every tile whose content is still right.
    public void Aim(uint seed, bool pineForest, Relief land, LandShape shape, ImmutableArray<BuiltTrack> paths, ImmutableArray<Site> places, Rect2 view, Rect2 seen, bool wait, Remains? remains = null, GullyRecipe? carving = null)
    {
        Ground.Aim(seed, land, shape, seen, wait, remains, paths);
        picture = new(seen.Position / Size, seen.Size / Size);
        if (Asked is { } far)
        {
            far.Aim(land, wideSeed != seed, seen);
            wideSeed = seed;
            return;
        }
        // Tiles around the view are prepared before the camera gets there. Wide views move faster.
        bool detail = width <= Wide;
        int ahead = detail ? 1 : 2;
        var next = (Cell(view.Position.X) - ahead, Cell(view.Position.Y) - ahead, Cell(view.End.X) + ahead, Cell(view.End.Y) + ahead);
        // The tile without details stays in sight until the new one is ready.
        if (detail) foreach (var tile in tiles.Values.Where(t => !t.Detail)) tile.Detail = tile.Stale = true;
        bool other = world != (seed, pineForest, shape) || !sites.SequenceEqual(places) || old != remains, edited = other || paths != built;
        // The workshop shapes the same world in another way. Old tiles stay in sight until the new ones are ready.
        bool reshaped = !other && (relief.Recipe != land.Recipe || gullies != (carving ?? GullyRecipe.Game));
        if (reshaped) foreach (var tile in tiles.Values) tile.Stale = true;
        if (!edited && !reshaped && next == range && tiles.Count > 0) return;
        if (other)
            foreach (var key in tiles.Keys.ToArray()) Drop(key);
        old = remains;
        (world, relief, gullies, built, sites, range) = ((seed, pineForest, shape), land, carving ?? GullyRecipe.Game, paths, places, next);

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
                    tiles.Add((x, y), new() { Paths = Near((x, y)), Stale = true, Detail = detail });
    }

    // Starts missing work and shows what is ready, for at most the given time.
    public void Advance(double milliseconds)
    {
        if (Asked is { } far)
        {
            far.Advance(milliseconds);
            Swap();
            return;
        }
        var clock = Stopwatch.StartNew();
        foreach (var tile in tiles.Values)
        {
            if (tile.Work is not { IsCompleted: true } work) continue;
            tile.Work = null;
            // An edit during the work already asked for a newer version.
            if (!tile.Stale) Show(tile, work.GetAwaiter().GetResult());
            if (clock.Elapsed.TotalMilliseconds >= milliseconds) break;
        }
        Swap();
        int free = Running - tiles.Values.Count(t => t.Work != null);
        if (free <= 0 || !tiles.Values.Any(t => t.Stale)) return;
        var middle = picture.GetCenter();
        foreach (var (key, tile) in tiles.Where(t => t.Value is { Stale: true, Work: null })
                     .OrderBy(t => Away(t.Key)).ThenBy(t => Math.Abs(t.Key.X + 0.5f - middle.X) + Math.Abs(t.Key.Y + 0.5f - middle.Y)).Take(free).ToArray())
        {
            var bounds = new Transport.World.Window((int)(key.X * Size), (int)(key.Y * Size), (int)((key.X + 1) * Size), (int)((key.Y + 1) * Size));
            // Remains of a tile next to this one keep trees away here, and ask for the same room.
            const int more = 2 * Remains.Reach;
            var snapshot = Preview.World(world.Seed, world.Pine, tile.Paths, world.Land,
                [.. sites.Where(s => s.X + s.Radius + more >= bounds.Left && s.X - s.Radius - more <= bounds.Right && s.Y + s.Radius + more >= bounds.Bottom && s.Y - s.Radius - more <= bounds.Top)]);
            var (land, carved, detail, remains) = (relief, gullies, tile.Detail, old);
            tile.Stale = false;
            tile.Work = Task.Run(() => Generate(snapshot with { Old = remains?.In(bounds, snapshot.Built, snapshot.Sites) }, land, carved, bounds, detail));
        }
    }

    // How many tiles away from the picture. Those in it come first.
    private float Away((long X, long Y) key) => Math.Max(0, Math.Max(Math.Max(picture.Position.X - key.X - 1, key.X - picture.End.X), Math.Max(picture.Position.Y - key.Y - 1, key.Y - picture.End.Y)));

    // Waits for everything in view. Only for opening a world and for checks.
    public void Finish()
    {
        if (Asked is { } far)
        {
            far.Finish();
            Swap();
            return;
        }
        while (tiles.Values.Any(t => t.Stale || t.Work != null))
        {
            Task.WaitAll(tiles.Values.Select(t => t.Work).OfType<Task>().ToArray());
            Advance(double.PositiveInfinity);
        }
        Swap();
    }

    private void Drop((long, long) key)
    {
        tiles[key].Node?.QueueFree();
        tiles.Remove(key);
    }

    // Track that can draw rails in a tile or clear its trees.
    private ImmutableArray<BuiltTrack> Near((long X, long Y) key)
    {
        // Cuttings and banks reach farther than track.
        double reach = Size * 0.7072 + (relief.IsFlat ? 10 : Earthworks.Reach + 2 * Relief.Cell);
        double x = (key.X + 0.5) * Size, y = (key.Y + 0.5) * Size;
        // Track also makes remains disappear.
        if (old != null && !built.IsEmpty) reach = Math.Max(reach, Size * 0.7072 + (old.HasLine(x, y, Size / 2 + Remains.Reach) ? Remains.LineReach : 2 * Remains.Reach + 10));
        return [.. built.Where(t => t.Path.Within(x, y, reach))];
    }

    private void Show(Tile tile, Content content)
    {
        Builds++;
        tile.Node?.QueueFree();
        close.AddChild(tile.Node = new Node3D());
        (tile.Trees, tile.Extras, tile.Top) = (content.Trees, content.Extras, content.Land.Top);
        tile.Low = content.Land.Low;
        if (content.Land.Plain() is { } plain) tile.Node.AddChild(plain);
        foreach (var (land, from, to) in content.Land.Nodes())
        {
            land.SetMeta("near", from);
            land.SetMeta("far", to);
            tile.Node.AddChild(land);
        }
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
                float far = Math.Min(fades ? piece.Far : float.PositiveInfinity, piece.Remains ?? float.PositiveInfinity);
                if (piece.Remains != null) node.SetMeta("remains", true);
                if (fades || piece.Remains != null)
                {
                    node.SetMeta("far", far);
                    node.SetMeta("patch", piece.Patch);
                }
                tile.Node.AddChild(node);
            }
        }
        Sharpen(tile.Node);
    }

    // Runs on a worker. Uses only its arguments and plain values.
    private static Content Generate(ScenerySnapshot snapshot, Relief land, GullyRecipe gullies, Transport.World.Window bounds, bool detail)
    {
        var shaped = new Earthworks(land, snapshot.Built, gullies);
        var batches = Enumerable.Range(0, Kinds).Select(_ => new Batch()).ToArray();
        int count = 0;
        foreach (var tree in ForestGenerator.Sample(snapshot, bounds, land))
        {
            count++;
            // The tint of a tree chooses its model and how dark it is. A few conifers are bright.
            bool dead = tree.Species == Thing.DeadTree;
            int kind = dead ? Dead : tree.Species == Thing.Leafy ? Leafy + tree.Tint % Leaves : tree.Tint % 14 == 1 ? Pine + Pines - 1 : Pine + tree.Tint % (Pines - 1);
            float h = tree.Height * (dead ? 0.6f : tree.Species == Thing.Leafy ? 0.7f : 0.85f), shade = 0.82f + tree.Tint / 255f * 0.3f;
            batches[kind].Add(Upright(tree.X, tree.Y, h, tree.Rotation), dead ? Colors.White : new(shade, shade, shade));
        }
        if (snapshot.Old is { } old) Remain(old);
        if (!detail) return Done();
        var ground = Surface.Around(snapshot.Seed, land, bounds);
        foreach (var plant in Undergrowth.Sample(snapshot, bounds, ground, land))
        {
            // Clumps of grass lie roughly along one direction, like hatching.
            bool grass = plant.Kind == Thing.Grass;
            int kind = grass ? Grass + plant.Rotation % Grasses : plant.Kind == Thing.Fern ? Fern : plant.Kind == Thing.Reeds ? Reeds + plant.Rotation % ReedKinds : Rock;
            batches[kind].Add(Upright(plant.X, plant.Y, (float)plant.Size, grass ? plant.Rotation % 50 : plant.Rotation), Colors.White);
        }
        foreach (var plant in Undergrowth.InWater(snapshot, bounds, land))
        {
            int kind = plant.Kind switch { Thing.Reeds => WaterReeds + plant.Rotation % ReedKinds, Thing.Irises => Iris, _ => Lily + plant.Rotation % LilyKinds };
            batches[kind].Add(Upright(plant.X, plant.Y, (float)plant.Size, plant.Rotation), Colors.White);
        }
        foreach (var thing in GroundObjects.Sample(snapshot, bounds, ground, land))
        {
            int kind = thing.Kind switch { GroundKind.Flowers => Flower + thing.Look, GroundKind.Tuft => Tuft + thing.Look % Tufts, _ => Rubble + thing.Look % Rubbles };
            batches[kind].Add(new(Lean(thing.X, thing.Y) * new Basis(Vector3.Up, (float)thing.Turn) * Basis.FromScale(Vector3.One * thing.Size), new((float)thing.X, Height(thing.X, thing.Y), (float)thing.Y)), Colors.White);
        }
        return Done();

        void Remain(Standing old)
        {
            foreach (var r in old.Ruins)
            {
                int kind = r.Kind switch { Relic.House => House + r.Look % RelicModels.Houses, Relic.Hall => Hall + r.Look % RelicModels.Halls, Relic.Chimney => Chimney, _ => Car + r.Look % RelicModels.Cars };
                var pose = new Transform3D((r.Kind == Relic.Car ? Lean(r.X, r.Y) : Basis.Identity) * new Basis(Vector3.Up, -(float)r.Turn), new((float)r.X, Height(r.X, r.Y), (float)r.Y));
                batches[kind].Add(pose, Colors.White);
            }
            foreach (var p in old.Pylons) batches[p.Fallen ? Downed : Pylon].Add(Stand(p), Colors.White);
            foreach (var (from, to, look) in old.Spans)
                for (int i = 0; i < RelicModels.Arms.Length; i++)
                {
                    var (up, side) = RelicModels.Arms[i];
                    Vector3 a = Stand(from) * new Vector3(0, up, side), b = Stand(to) * new Vector3(0, up, side), way = b - a;
                    // Half of the wires are still up. Some hang down from one end and the others are gone.
                    uint fate = look >> i * 4 & 15;
                    if (fate < 7) batches[Wire].Add(new(new Basis(way, Vector3.Up, way.Cross(Vector3.Up).Normalized()), a), Colors.White);
                    else if (fate < 13) batches[Strand].Add(new(new Basis(Vector3.Up, (fate % 2 == 0 ? 0 : Mathf.Pi) - (float)from.Turn), fate % 2 == 0 ? a : b), Colors.White);
                }
            Transform3D Stand(Pylon p) => new(new Basis(Vector3.Up, -(float)p.Turn) * new Basis(Vector3.Right, (float)(p.Fallen ? 0 : p.Lean * p.Side)), new((float)p.X, Height(p.X, p.Y), (float)p.Y));
        }
        Content Done()
        {
            foreach (var track in snapshot.Built) Track(batches, track, bounds);
            return new([.. batches.Select(b => b.ToArray())], count, new(shaped, bounds, detail));
        }
        float Height(double x, double y) => (float)shaped.At(x, y).Height;
        // Low things lie along a slope.
        Basis Lean(double x, double y)
        {
            float here = Height(x, y), dx = Height(x + 0.5, y) - here, dz = Height(x, y + 0.5) - here;
            return dx == 0 && dz == 0 ? Basis.Identity : new Basis(new(1, dx * 2, 0), Vector3.Up, new(0, dz * 2, 1));
        }
        Transform3D Upright(double x, double y, float size, int degrees) =>
            new(new Basis(Vector3.Up, Mathf.DegToRad(degrees)) * Basis.FromScale(Vector3.One * size), new((float)x, Height(x, y), (float)y));
    }

    // Every metre of track belongs to the tile that holds its middle.
    private static void Track(Batch[] batches, BuiltTrack track, Transport.World.Window bounds)
    {
        var path = track.Path;
        foreach (long mm in Preview.Samples(path, 1000, (bounds.Left + (double)bounds.Right) / 2,
                     (bounds.Top + (double)bounds.Bottom) / 2, Size / 2 + 2))
        {
            if (mm == path.LengthMm) break;
            long end = Math.Min(mm + 1000, path.LengthMm);
            var p = path.PointAt((mm + end) / 2);
            if (p.X < bounds.Left || p.X >= bounds.Right || p.Y < bounds.Bottom || p.Y >= bounds.Top) continue;
            var frame = new Transform3D(new Basis(Vector3.Up, -(float)p.Angle) * new Basis(Vector3.Back, MathF.Atan((float)track.Slope)), new Vector3((float)p.X, (float)track.Height((mm + end) / 2), (float)p.Y));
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
