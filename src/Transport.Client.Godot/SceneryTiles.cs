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
        Flower = Rock + 1, Tuft = Flower + Flowers, Rubble = Tuft + Tufts, Reeds = Rubble + Rubbles, WaterReeds = Reeds + ReedKinds, Iris = WaterReeds + ReedKinds, Lily = Iris + 1, Built = Lily + LilyKinds;
    // Last come the buildings around places, in the order of Building, and the rocks of ravines, in the order of CliffPart.
    private static readonly int Cliff = Built + Enum.GetValues<Building>().Length, Deck = Cliff + Enum.GetValues<CliffPart>().Length, Pillar = Deck + 1, Towns = Pillar + 1, Kinds = Towns + TownModels.Count;
    private sealed record Content(float[][] Batches, int Trees, LandTile Land)
    {
        public int Extras => Batches[Flower..Reeds].Sum(b => b.Length) / Batch.Stride;
    }
    private sealed class Tile
    {
        public ImmutableArray<BuiltTrack> Paths;
        public Surroundings Places = Surroundings.None;
        public bool Stale;
        // Whether it has everything that close views show.
        public bool Detail;
        public Task<Content>? Work;
        public Node3D? Node;
        public int Trees, Extras;
        public float Top, Low;
    }

    // Paint and ink are drawn separately, because ink disappears from high above. Far is the widest view that still shows it.
    private sealed record Piece(ArrayMesh? Paint, ArrayMesh? Ink, float Far, bool Shadow, bool Patch = false);
    // Views wider than this show only land, from the narrowest of these that is wide enough. Only the workshop has such views.
    public const float Widest = 1600;
    // Plants in lakes disappear in wider views than this, where waves fade out too.
    private const float Lakeside = 200;
    private readonly (float Widest, WideTiles Tiles)[] wide = [(3600, new(16)), (float.PositiveInfinity, new(32))];
    private readonly Node3D close = new();
    // What is in sight. It changes when what the view asks for is ready.
    private Node3D shown;
    private uint wideSeed;
    private WideTiles? Asked => width <= Widest ? null : wide.First(w => width <= w.Widest).Tiles;
    // None before the first palette.
    private Piece[] pieces = [];
    private float width;

    private readonly Dictionary<(long X, long Y), Tile> tiles = new();
    public GroundSheet Ground { get; } = new();
    private (uint Seed, bool Pine, LandShape Land) world;
    private Relief relief = new(0, default);
    private GullyRecipe gullies = GullyRecipe.Game;
    private Surroundings places = Surroundings.None;
    private ImmutableArray<BuiltTrack> built = [];
    private (long Left, long Bottom, long Right, long Top) range;
    // What is in the picture, in tiles.
    private Rect2 picture;

    // Metres from a corner of the land up to which the picture reads it.
    private const double Noticed = Earthworks.Notice + 2 * Relief.Cell;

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

    // Tiles whose newest version is shown, for the loading screen.
    public (int Ready, int All) Progress => Asked is { } far ? far.Progress : (tiles.Values.Count(t => t is { Stale: false, Work: null }), tiles.Count);

    public SceneryTiles() => shown = close;

    // Puts the same scenery into other colors. Nothing is generated again. It is done in small parts, one for each step of
    // the result, and only finished when all of them were taken.
    public IEnumerable<object?> Wear(Palette palette)
    {
        var made = new List<Piece>();
        foreach (var piece in Pieces(palette)) { made.Add(piece); yield return null; }
        pieces = [.. made];
        foreach (var tile in tiles.Values)
            foreach (var child in tile.Node?.GetChildren().OfType<MultiMeshInstance3D>() ?? [])
            {
                var piece = pieces[(int)child.GetMeta("piece")];
                child.Multimesh.Mesh = (bool)child.GetMeta("ink") ? piece.Ink : piece.Paint;
            }
    }

    // Each piece is drawn when it is asked for.
    private static IEnumerable<Piece> Pieces(Palette p)
    {
        // Sway is described in wind.gdshaderinc. Only plants have it.
        static Piece Make(Sketch s, float far, bool shadow, Vector3 sway = default) =>
            new(s.Painted(Ink.Paint(true, sway)), s.Inked(Ink.Strokes(true, sway)), far, shadow);
        Vector3 tree = new(0.035f, 1, 0.002f), crown = new(0.04f, 1, 0.004f), dead = new(0.015f, 1, 0.002f), grass = new(0.45f, 1.5f, 0.09f), fern = new(0.28f, 1.3f, 0.06f),
            flower = new(0.3f, 1.4f, 0.05f), tuft = new(0.2f, 0.9f, 0.05f), reed = new(0.3f, 1.4f, 0.07f);
        static IEnumerable<Piece> Each(int kinds, Func<int, Piece> make) => Enumerable.Range(0, kinds).Select(make);
        IEnumerable<Piece>[] all =
        [
            Each(1, _ => Make(Models.Bed(p), 0, false)), Each(1, _ => Make(Models.Sleeper(), 200, false)), Each(1, _ => Make(Models.Rail(), float.PositiveInfinity, true)),
            Each(Pines, i => Make(Models.Pine(p, i), 330, true, tree)),
            Each(Leaves, i => Make(Models.Leafy(p, i), 330, true, crown)), Each(1, _ => Make(Models.DeadTree(p), 330, true, dead)),
            Each(Grasses, i => Make(Models.Grass(p, i), 300, false, grass)),
            Each(1, _ => Make(Models.Fern(p), 200, true, fern)), Each(1, _ => Make(Models.Rock(p), 330, true)),
            Each(Flowers, i => Make(Models.Flowers(p, i), 170, false, flower) with { Patch = true }),
            Each(Tufts, i => Make(Models.Tuft(p, i), 170, false, tuft) with { Patch = true }),
            Each(Rubbles, i => Make(Models.Rubble(p, i), 230, true) with { Patch = true }),
            Each(ReedKinds, i => Make(Models.Reeds(p, i), 300, true, reed)),
            Each(ReedKinds, i => Make(Models.Reeds(p, ReedKinds + i, true), Lakeside, true, reed) with { Patch = true }),
            Each(1, _ => Make(Models.Irises(p), Lakeside, true, flower) with { Patch = true }),
            Each(LilyKinds, i => Make(Models.Lilies(p, i), Lakeside, false) with { Patch = true }),
            Enum.GetValues<Building>().Select(b => Make(ActorModels.Outskirt(p, b), 330, true)),
            Cliffs.Rocks().Select(rock => new Piece(rock, null, float.PositiveInfinity, true)),
            Each(1, _ => Make(Models.Deck(p), 500, true)), Each(1, _ => Make(Models.Pillar(p), 500, true)),
            // The buildings of the city, in the order of TownModels.cs.
            TownModels.Drawings(p).Select(s => Make(s, 330, true))
        ];
        return all.SelectMany(kind => kind);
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

    // The plan view shows only the land, without rails, plants and buildings.
    private bool bare;
    public void Plan(bool on)
    {
        bare = on;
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
            if (bare && child.HasMeta("piece")) child.Visible = false;
            else if (!child.HasMeta("far")) child.Visible = true;
            else child.Visible = width <= (float)child.GetMeta("far") && (!child.HasMeta("near") || width > (float)child.GetMeta("near"));
    }

    // Says what should be visible, and what of it is in the picture and not only throws shadows into it. Keeps every tile whose content is still right.
    public void Aim(uint seed, bool pineForest, Relief land, LandShape shape, ImmutableArray<BuiltTrack> paths, Surroundings around, Rect2 view, Rect2 seen, bool wait, GullyRecipe? carving = null)
    {
        Ground.Aim(seed, land, shape, around.Roads, around.Town, seen, wait);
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
        bool other = world != (seed, pineForest, shape), edited = other || paths != built || !ReferenceEquals(places, around);
        // The workshop shapes the same world in another way. Old tiles stay in sight until the new ones are ready.
        bool reshaped = !other && (relief.Recipe != land.Recipe || gullies != (carving ?? GullyRecipe.Game));
        if (reshaped) foreach (var tile in tiles.Values) tile.Stale = true;
        // Earth that the player moved changes the tiles around it. The first hollow or hill of a flat world changes them all.
        bool whole = !other && !reshaped && (relief.IsFlat != land.IsFlat || relief.Lowest < 0 != land.Lowest < 0);
        if (whole) edited = true;
        if (whole) foreach (var tile in tiles.Values) tile.Stale = true;
        if (!other && !reshaped && !whole)
            foreach (var (i, j) in land.Differences(relief))
            {
                double x = i * (double)Relief.Cell, y = j * (double)Relief.Cell;
                for (long b = Cell(y - Noticed); b <= Cell(y + Noticed); b++)
                for (long a = Cell(x - Noticed); a <= Cell(x + Noticed); a++)
                    if (tiles.TryGetValue((a, b), out var tile)) tile.Stale = true;
            }
        if (!edited && !reshaped && next == range && tiles.Count > 0)
        {
            relief = land;
            return;
        }
        if (other)
            foreach (var key in tiles.Keys.ToArray()) Drop(key);
        (world, relief, gullies, built, places, range) = ((seed, pineForest, shape), land, carving ?? GullyRecipe.Game, paths, around, next);

        // Tiles just outside the view stay for a while, because the camera often turns back.
        foreach (var key in tiles.Keys.Where(k => k.X < range.Left - Spare || k.X > range.Right + Spare ||
                     k.Y < range.Bottom - Spare || k.Y > range.Top + Spare).ToArray()) Drop(key);
        if (edited)
            foreach (var (key, tile) in tiles)
            {
                var near = Near(key);
                var here = PlacesNear(key);
                if (near.SequenceEqual(tile.Paths) && here.Same(tile.Places)) continue;
                (tile.Paths, tile.Places, tile.Stale) = (near, here, true);
            }
        for (long y = range.Bottom; y <= range.Top; y++)
            for (long x = range.Left; x <= range.Right; x++)
                // Coordinates of the world are 32-bit.
                if (!tiles.ContainsKey((x, y)) && x * Size >= int.MinValue && (x + 1) * Size <= int.MaxValue &&
                    y * Size >= int.MinValue && (y + 1) * Size <= int.MaxValue)
                    tiles.Add((x, y), new() { Paths = Near((x, y)), Places = PlacesNear((x, y)), Stale = true, Detail = detail });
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
            // An edit during the work already asked for a newer version. This one still shows how far the player got. Otherwise
            // nothing would change for as long as somebody holds the brush.
            Show(tile, work.GetAwaiter().GetResult());
            if (clock.Elapsed.TotalMilliseconds >= milliseconds) break;
        }
        Swap();
        int free = Running - tiles.Values.Count(t => t.Work != null);
        if (free <= 0 || !tiles.Values.Any(t => t.Stale)) return;
        var middle = picture.GetCenter();
        foreach (var (key, tile) in tiles.Where(t => t.Value is { Stale: true, Work: null })
                     .OrderBy(t => Away(t.Key)).ThenBy(t => Math.Abs(t.Key.X + 0.5f - middle.X) + Math.Abs(t.Key.Y + 0.5f - middle.Y)).Take(free).ToArray())
        {
            var bounds = Bound(key);
            var snapshot = Preview.World(world.Seed, world.Pine, tile.Paths, world.Land, tile.Places);
            var (land, carved, detail) = (relief, gullies, tile.Detail);
            tile.Stale = false;
            tile.Work = Task.Run(() => Generate(snapshot, land, carved, bounds, detail));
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

    private static Transport.World.Window Bound((long X, long Y) key) => new((int)(key.X * Size), (int)(key.Y * Size), (int)((key.X + 1) * Size), (int)((key.Y + 1) * Size));
    private Surroundings PlacesNear((long X, long Y) key) => places.Near(Bound(key));

    // Track that can draw rails in a tile or clear its trees and buildings.
    private ImmutableArray<BuiltTrack> Near((long X, long Y) key)
    {
        // Cuttings and banks reach farther than track.
        double reach = Size * 0.7072 + (relief.IsFlat && built.All(t => t.StartHeightMm == 0 && t.EndHeightMm == 0) ? Outskirts.Clearance + 1 : Earthworks.Notice + 2 * Relief.Cell);
        double x = (key.X + 0.5) * Size, y = (key.Y + 0.5) * Size;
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
                if (fades) node.SetMeta("far", piece.Far);
                tile.Node.AddChild(node);
            }
        }
        Sharpen(tile.Node);
    }

    // Runs on a worker. Uses only its arguments and plain values.
    private static Content Generate(ScenerySnapshot snapshot, Relief land, GullyRecipe gullies, Transport.World.Window bounds, bool detail)
    {
        var shaped = new Earthworks(land, snapshot.Built, gullies, snapshot.Places);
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
        foreach (var plot in snapshot.Places.Standing(snapshot.Built))
        {
            if (plot.X < bounds.Left || plot.X >= bounds.Right || plot.Y < bounds.Bottom || plot.Y >= bounds.Top) continue;
            // A wall stands on the lower one of its two rows.
            var (sin, cos) = plot.Between ? Math.SinCos(plot.Turn) : (0, 0);
            float shade = plot.Between ? 1 : 0.86f + plot.Tint / 255f * 0.24f;
            batches[Built + (int)plot.Building].Add(new(new Basis(Vector3.Up, (float)plot.Turn), new((float)plot.X, Height(plot.X + 3 * sin, plot.Y + 3 * cos), (float)plot.Y)), new(shade, shade, shade));
        }
        foreach (var b in snapshot.Places.Town.Buildings)
        {
            if (b.X < bounds.Left || b.X >= bounds.Right || b.Y < bounds.Bottom || b.Y >= bounds.Top || !b.Stands(snapshot.Built, land)) continue;
            if (b.Kind == TownKind.Yard)
                batches[Built + (int)b.Goods].Add(new Transform3D(new Basis(Vector3.Up, (float)b.Turn).Scaled(Vector3.One * (float)(b.Width / TownBuilding.GoodsWidth)), new((float)b.X, Height(b.X, b.Y), (float)b.Y)), Colors.White);
            else if (b.Kind != TownKind.Tree) TownModels.Add(b, Height(b.X, b.Y), (model, pose, shade) => batches[Towns + model].Add(pose, new(shade, shade, shade)));
            else batches[Leafy + b.Tint % Leaves].Add(Upright(b.X, b.Y, b.Height, b.Tint), new(0.95f, 0.95f, 0.95f));
        }
        foreach (var rock in shaped.Cliffs.Rocks(bounds))
        {
            Vector3 along = new((float)rock.AlongX, 0, (float)rock.AlongY), ahead = new(-along.Z, 0, along.X);
            float shade = 0.94f + 0.12f * (float)rock.Tint;
            batches[Cliff + (int)rock.Part].Add(new(new Basis(along * (float)rock.Broad, new(0, (float)rock.High, 0), ahead * (float)rock.Broad), new((float)rock.X, (float)rock.Height, (float)rock.Y)), new(shade, shade, shade));
        }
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

        Content Done()
        {
            foreach (var track in snapshot.Built.Where(t => t.Rails)) Track(batches, track, bounds);
            foreach (var bridge in snapshot.Built.Where(t => t.Bridge)) Pillars(bridge);
            return new([.. batches.Select(b => b.ToArray())], count, new(shaped, bounds, detail));
        }
        // They stand on the land below, but never on other track. Each belongs to the tile where it stands.
        void Pillars(BuiltTrack bridge)
        {
            long mm = bridge.Path.LengthMm, parts = Math.Max(1, (mm + 12_000) / 24_000);
            for (long i = 0; i <= parts; i++)
            {
                long at = mm * i / parts;
                var p = bridge.Path.PointAt(at);
                if (p.X < bounds.Left || p.X >= bounds.Right || p.Y < bounds.Bottom || p.Y >= bounds.Top) continue;
                if (snapshot.Built.Any(t => t.Rails && !t.Bridge && t.Path.Within(p.X, p.Y, 3.4) && t.Height(t.Path.Nearest(p.X, p.Y).Mm) < bridge.Height(at) - 2)) continue;
                float top = (float)bridge.Height(at) - 0.7f, foot = Height(p.X, p.Y) - 1;
                if (top - foot < 1.5f) continue;
                batches[Pillar].Add(new(new Basis(Vector3.Up, -(float)p.Angle) * Basis.FromScale(new Vector3(1.4f, top - foot, 3.4f)), new((float)p.X, (top + foot) / 2, (float)p.Y)), Colors.White);
            }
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
            if (track.Bridge) Box(-0.3f, 0, length + 0.05f, 0.9f, 5.2f, Deck); else Box(0.08f, 0, length + 0.05f, 0.2f, 5.6f, Bed);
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
