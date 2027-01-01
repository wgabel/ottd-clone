using Godot;
using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Linq;
using System.Threading.Tasks;
using Transport.Presentation;
using Transport.World;

// What the heights of the land in the detail lab depend on.
internal readonly record struct DetailRecipe(uint Seed, double High, double Strength, double Depth, DetailTricks Tricks)
{
    // Where the textures lift the land, noise ends at the level with 0.5 m between corners.
    private const int LastNoise = 10;
    // The seed that shows a noise from the noise node lab where it lies there. Every other one looks so many metres further for each number.
    public const uint Home = 12345;
    private const double Further = 20000;
    // How many metres high 1 is in that noise.
    public const double Top = 1000;
    private static readonly Lazy<NoiseGraph> ridges = new(() => NoiseGraph.Read(RidgesText));
    public static string RidgesText => FileAccess.GetFileAsString("res://noise/ridges.json");
    public static NoiseGraph Ridges => ridges.Value;
    // Whether the graphics card works out the light, if it can.
    public bool OnCard => Tricks.Has(DetailTricks.Card | DetailTricks.Shaded | DetailTricks.Drawn);
    public bool Shaded => Tricks.Has(DetailTricks.Shaded);
    private bool Lifted => Tricks.Has(DetailTricks.Lift);

    public DetailLand Land() => new(Seed, Strength, new(Tricks.Has(DetailTricks.Bent), Tricks.Has(DetailTricks.Ridged), Tricks.Has(DetailTricks.Worn),
        Tricks.Has(DetailTricks.Large), Tricks.Has(DetailTricks.Floors), Tricks.Has(DetailTricks.Gullies), Depth),
        Lifted ? LastNoise : DetailLand.Levels - 1,
        Tricks.Has(DetailTricks.Drawn) ? new(ridges.Value, Top, -Further * ((double)Seed - Home)) : null, High);

    public Func<DetailSpot, double>? Lift() => Lifted ? new DetailLift(Tricks).At : null;
}

// What the tiles of the detail lab depend on besides the camera. Pixels is how wide a triangle may look before it is divided, and Finest
// the last level. Triangles further away than Full metres may look wider.
internal readonly record struct DetailWish(DetailRecipe Recipe, float Pixels, float Full, int Finest, bool Slides);

// Where the camera is. Scale is the height in pixels of something 1 m high that is 1 m away.
internal readonly record struct DetailView(Vector3 Eye, Godot.Plane[] Sides, Vector3 Focus, float Range, float Scale)
{
    public float Away(Aabb box) => Eye.DistanceTo(Eye.Clamp(box.Position, box.End));

    // Tiles just outside the picture count too, so that they are ready when the camera turns.
    public bool InSight(Aabb box)
    {
        box = box.Grow(box.Size.X * 0.25f);
        foreach (var side in Sides) if (side.IsPointOver(box.GetSupport(-side.Normal))) return false;
        return true;
    }
}

// A finished tile, what it was made for and how long a worker needed.
internal sealed record DetailMade(DetailMesh Mesh, DetailRecipe Recipe, double Milliseconds)
{
    public static Task<DetailMade> Start(DetailLand land, DetailRecipe recipe, int level, int x, int y, bool shaded) => Task.Run(() =>
    {
        var clock = Stopwatch.StartNew();
        var mesh = new DetailMesh(land, level, x, y, recipe.Lift(), shaded);
        return new DetailMade(mesh, recipe, clock.Elapsed.TotalMilliseconds);
    });
}

// What the lab shows about the present picture. Made is the time in milliseconds that a worker needed for a tile, on average, and Card that of the
// graphics card, or 0.
internal readonly record struct DetailCount(int Tiles, int Triangles, int Waiting, int Coarsest, int Finest, double Made, double Card, double Stray);

// The land of the detail lab as a tree of square tiles. All have the same number of vertices. A tile that is too close divides into four of
// half the size, and becomes one again when the camera leaves.
//
// Two rules keep neighbours of different levels together. A vertex lies on the surface of the coarser level at the distance where its level begins, and
// tiles are so small that the coarser neighbour has not begun to slide there. Tiles that are still being prepared break the second
// rule for a moment, so all have flaps below their edges, which reach under the neighbour.
internal sealed partial class DetailTiles : Node3D
{
    // A level begins at least this many times the distance between its old vertices away. The second rule above follows from it: from there to
    // the far corner of a tile it is at most 1.35 times as far. The next coarser level begins at least 1.59 times as far away, see Reach, and
    // slides from 0.85 of that.
    private const float Least = 80;
    // Far triangles never look wider than this many times the usual size.
    private const float Widest = 3;
    private const float SecondsToGrow = 0.25f;
    private const int KeptFrames = 240;
    private static readonly int Running = Mathf.Clamp(System.Environment.ProcessorCount - 1, 2, 12);
    private readonly record struct Key(int Level, int X, int Y);
    private sealed class Tile
    {
        public Task<DetailMade>? Work;
        public DetailMade? Shown;
        public MeshInstance3D? Node;
        public float Grown = 1;
        public bool Divided;
        public ulong Seen;
    }

    private readonly Dictionary<Key, Tile> tiles = [];
    private readonly HashSet<Key> drawn = [], wanted = [];
    private DetailWish wish;
    private DetailLand land = new(0);
    private DetailView view;
    private ulong frame;
    private double spent;
    private int finished;

    public DetailModels Models { get; } = new();

    public override void _ExitTree() => Models.Close();

    // Whether the picture has all the detail that it should have.
    public bool Complete { get; private set; }

    public DetailCount Count => new(drawn.Count, drawn.Count * DetailMesh.Side * DetailMesh.Side * 2, wanted.Count,
        drawn.Select(k => k.Level).DefaultIfEmpty().Min(), drawn.Select(k => k.Level).DefaultIfEmpty().Max(), finished == 0 ? 0 : spent / finished,
        Models.Made, drawn.Select(k => tiles[k].Shown!.Mesh.Stray).DefaultIfEmpty().Max());

    // Shows the land as this camera should see it, with what is ready.
    public void Aim(DetailWish wish, DetailView view, float seconds)
    {
        if (wish.Recipe != this.wish.Recipe)
        {
            (land, spent, finished) = (wish.Recipe.Land(), 0, 0);
            Models.Restart();
        }
        (this.wish, this.view) = (wish, view);
        frame++;
        DetailModels.Look(view.Eye, view.Scale, wish.Slides);
        Receive();
        var before = drawn.ToArray();
        drawn.Clear();
        wanted.Clear();
        float size = (float)DetailMesh.Size(0), high = Mathf.Max(1, (float)wish.Recipe.High);
        for (int y = Mathf.FloorToInt((view.Focus.Z - view.Range) / size); y <= Mathf.FloorToInt((view.Focus.Z + view.Range) / size); y++)
            for (int x = Mathf.FloorToInt((view.Focus.X - view.Range) / size); x <= Mathf.FloorToInt((view.Focus.X + view.Range) / size); x++)
            {
                var key = new Key(0, x, y);
                // Nobody knows its heights yet, and no land is higher than this.
                if (view.InSight(new(new(x * size, -1200 * high, y * size), new(size, 4000 * high, size))) && Ask(key)) Visit(key);
            }
        foreach (var key in before) if (!drawn.Contains(key) && tiles.TryGetValue(key, out var tile)) tile.Node!.Visible = false;
        bool growing = false;
        foreach (var key in drawn) growing |= Draw(key, seconds);
        Complete = wanted.Count == 0 && !growing && drawn.Count > 0;
        Request();
        Forget();
    }

    // Asks for a tile. One of another recipe is shown until the right one is ready.
    private bool Ask(Key key)
    {
        if (!tiles.TryGetValue(key, out var tile)) tiles.Add(key, tile = new());
        tile.Seen = frame;
        if (tile.Shown == null || !Right(tile.Shown)) wanted.Add(key);
        return tile.Shown != null;
    }

    private bool Right(DetailMade made) => made.Recipe == wish.Recipe;

    private void Visit(Key key)
    {
        var tile = tiles[key];
        if (!Divide(key, tile))
        {
            tile.Divided = false;
            drawn.Add(key);
            return;
        }
        var parts = Parts(key);
        if (!tile.Divided)
        {
            tile.Divided = true;
            // They begin with the surface of this tile.
            foreach (var part in parts) tiles[part].Grown = 0;
        }
        foreach (var part in parts) Visit(part);
    }

    private static Key[] Parts(Key key)
    {
        var (level, x, y) = (key.Level + 1, key.X * 2, key.Y * 2);
        return [new(level, x, y), new(level, x + 1, y), new(level, x, y + 1), new(level, x + 1, y + 1)];
    }

    private bool Divide(Key key, Tile tile)
    {
        if (key.Level >= wish.Finest) return false;
        var box = Box(key, tile.Shown!.Mesh);
        if (view.Away(box) >= Reach(key.Level + 1) || !view.InSight(box)) return false;
        // All four are asked for at once.
        bool ready = true;
        foreach (var part in Parts(key)) ready &= Ask(part);
        return ready && tile.Grown >= 1;
    }

    // The distance at which a level begins, in metres. There the triangles of the coarser one look as wide as they may.
    private float Reach(int level)
    {
        if (level == 0) return 1e9f;
        float old = (float)DetailLand.Spacing(level - 1), usual = old * view.Scale / wish.Pixels;
        // Beyond the full distance the size grows with the square root of the distance. This is where it meets the size of the old triangles.
        float reach = usual <= wish.Full ? usual : Mathf.Max(usual / Widest, wish.Full * Mathf.Pow(usual / wish.Full, 2 / 3f));
        return Mathf.Max(reach, old * Least);
    }

    // Room for what the next level adds, and the textures.
    private Aabb Box(Key key, DetailMesh mesh)
    {
        float size = (float)DetailMesh.Size(key.Level), more = (float)land.Most(Mathf.Min(key.Level + 1, DetailLand.Levels - 1))
            + (key.Level >= DetailLand.Rules ? 0.6f : 0);
        return new(new(key.X * size, (float)mesh.Low - more, key.Y * size), new(size, (float)(mesh.Top - mesh.Low) + 2 * more, size));
    }

    // Whether the tile still grows.
    private bool Draw(Key key, float seconds)
    {
        var tile = tiles[key];
        tile.Grown = wish.Slides ? Mathf.Min(1, tile.Grown + seconds / SecondsToGrow) : 1;
        tile.Node!.Visible = true;
        DetailModels.Show(tile.Node, Reach(key.Level), Mathf.SmoothStep(0, 1, tile.Grown));
        return tile.Grown < 1;
    }

    // Makes meshes of what workers have finished, for a few milliseconds.
    private void Receive()
    {
        var clock = Stopwatch.StartNew();
        foreach (var (key, tile) in tiles)
        {
            if (tile.Work is not { IsCompleted: true } work) continue;
            tile.Work = null;
            var made = work.GetAwaiter().GetResult();
            if (!Right(made)) continue;
            (spent, finished) = (spent + made.Milliseconds, finished + 1);
            tile.Shown = made;
            tile.Node ??= Place(key);
            Models.Light(tile.Node, land, wish.Recipe, key.Level, key.X, key.Y);
            Models.Fill(tile.Node, key.Level, made.Mesh);
            if (Models.Full || clock.Elapsed.TotalMilliseconds > 4) break;
        }
        Models.Run();
    }

    private MeshInstance3D Place(Key key)
    {
        var node = DetailModels.Tile(key.Level, key.X, key.Y);
        AddChild(node);
        return node;
    }

    // Coarse tiles first, because finer ones wait for them, and then the closest.
    private void Request()
    {
        int free = Running - tiles.Values.Count(t => t.Work != null);
        if (free <= 0) return;
        // A worker does what the card does not.
        bool shaded = wish.Recipe.Shaded && !Models.OnCard(wish.Recipe);
        foreach (var key in wanted.Where(k => tiles[k].Work == null).OrderBy(k => k.Level).ThenBy(Middle).Take(free).ToArray())
            tiles[key].Work = DetailMade.Start(land, wish.Recipe, key.Level, key.X, key.Y, shaded);

        float Middle(Key key)
        {
            float size = (float)DetailMesh.Size(key.Level);
            float x = (key.X + 0.5f) * size - view.Eye.X, y = (key.Y + 0.5f) * size - view.Eye.Z;
            return x * x + y * y;
        }
    }

    // Tiles stay for a while, because the camera often turns back.
    private void Forget()
    {
        foreach (var (key, tile) in tiles.Where(t => t.Value.Work == null && t.Value.Seen + KeptFrames < frame).ToArray())
        {
            if (tile.Node != null) Models.Remove(tile.Node);
            tiles.Remove(key);
        }
    }
}
