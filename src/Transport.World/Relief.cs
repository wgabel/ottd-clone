using System.Collections.Immutable;

namespace Transport.World;

// How high the mountains of a world are. Chosen once for the whole world.
public enum Mountains { Flat, Low, Medium, Tall }

// Remembers the latest answers to save time. A new one replaces an old one in the same slot, so it never grows. Any thread
// may use it, because an entry never changes once it is there.
internal sealed class Memory<T>(int size, Func<long, long, T?> make) where T : class
{
    private sealed record Entry(long I, long J, T? Value);
    private readonly Entry?[] slots = new Entry?[size];

    public T? Get(long i, long j)
    {
        ref var slot = ref slots[Noise.Mix(unchecked(Noise.Mix((uint)i) + (uint)j)) % (uint)slots.Length];
        var entry = Volatile.Read(ref slot);
        if (entry == null || entry.I != i || entry.J != j) Volatile.Write(ref slot, entry = new(i, j, make(i, j)));
        return entry.Value;
    }
}

// Everything that shapes the land besides the seed. Land turns to rock where it is too steep, and sooner the higher it is. On
// mountains of medium height RockSlope percent is too much at the height of the plain, and at RockHeight metres even level land is rock.
// The older kinds in the workshop have numbers of their own, which change by the same share.
// LandHeight stretches the land, everything above and below the lakes except craters, and 100 percent is the land as it was designed.
public readonly record struct LandShape(Mountains Mountains, int RockHeight = LandShape.DefaultRockHeight, int RockSlope = LandShape.DefaultRockSlope, Lakes Lakes = Lakes.None, CraterAmount Craters = CraterAmount.None, HillAmount Hills = HillAmount.None, RavineAmount Ravines = RavineAmount.None, int LandHeight = 100)
{
    public const int DefaultRockHeight = 290, DefaultRockSlope = 200;
    // The walls of craters and ravines and the sides of gentle hills are rock from 30 degrees on, whatever their height.
    private const double PlainSlope = 58;
    // The slope in percent that counts as hardest to build on.
    internal double HardSlope => 110 * SlopeShare;
    internal double Stretch => LandHeight / 100.0;
    internal double HeightShare => RockHeight / (double)DefaultRockHeight;
    internal double SlopeShare => RockSlope / (double)DefaultRockSlope;
    internal double PlainBareness(double slope) => slope / (PlainSlope * SlopeShare);
    internal double Scale => Mountains switch { Mountains.Low => 0.55, Mountains.Medium => 1, Mountains.Tall => 1.6, _ => 0 };
}

// A way to make land, with its numbers.
public abstract record LandRecipe
{
    // No land rises above this many metres, for medium height.
    internal abstract double Highest { get; }
    // No land lies below this many metres.
    internal virtual double Lowest => 0;
    // What all heights are multiplied with. Land with 0 is flat.
    internal virtual double Scale(LandShape shape) => shape.Scale;
    internal abstract ILandShapes Shapes(uint seed);
    // Height in metres that ash is measured by, for medium height.
    internal virtual double Ashen => Highest;
}

// Height of any place in metres, for medium height.
internal interface ILandShapes
{
    double Height(double x, double y);
    // How bare land is at a height in metres that rises so many percent. Rock begins at 1.
    double Bareness(LandShape shape, double x, double y, double height, double slope) => shape.PlainBareness(slope);
    // Height in metres where the last trees stand, or 0 if height does not matter to them.
    double TreeLine(LandShape shape, double x, double y) => 0;
    RockMix Rocks(double x, double y) => default;
    // How far down a chasm a place is that nobody sees the bottom of, and how thick plants grow in a ravine, both from 0 to 1.
    double Dark(double x, double y) => 0;
    double Wild(double x, double y) => 0;
    // The closest thing that a workshop wants to show, if it looks for one.
    (double X, double Y)? Sight(double x, double y) => null;
}

// Bare reaches 1 where rock begins and passes it inside. Clients draw the same border.
// On a lake the height is that of the water.
public readonly record struct LandPoint(double Height, double Bare, bool Water = false)
{
    public bool Rock => Bare > 1;
    // Nobody can build elsewhere and nothing grows there.
    public bool Usable => !Rock && !Water;
}

// A corner of the land that the player has given another height. It stands at (I * Relief.Cell, J * Relief.Cell).
public readonly record struct MovedCorner(int I, int J, int HeightMm);

// Height of the land. The natural land is a formula of the seed, the place and a few ground works, which are saved. The player can move
// single corners, see Moved. Nothing here ever changes: moving earth makes a new Relief that shares the formula with the old one.
//
// The land consists of triangles between corners that stand every 8 m. Corner heights are whole millimetres. The rules and
// every picture read the same triangles, so rock is exactly where it is drawn. Any thread may ask.
public sealed class Relief
{
    public const int Cell = 8;
    // As bare as earth can be without being rock.
    private const double Loose = 0.99;
    // Corners are computed in small squares and kept only to save time.
    private const int Side = 8, Row = Side + 1;
    private sealed record Piece(int[] Heights, double[] Bare);
    private readonly Memory<Piece> pieces;
    private readonly ILandShapes shapes;
    private readonly CraterShapes? craters;
    // Only the land of a game has these two.
    private readonly RangeShapes? ranges;
    private readonly PlainRavines? ravines;
    // Only a world with mountains has gentle ground that rises towards them.
    private const double Climbs = 50;
    private readonly Lowland? lowland;
    private readonly double shore;
    private readonly LandShape shape;
    private readonly double scale;
    // Only shaped land has these: the land as it was, the corners that were moved and the pieces that notice it.
    private readonly Relief? natural;
    private readonly Dictionary<(long I, long J), int> moved = [];
    private readonly HashSet<(long A, long B)> touched = [];
    private readonly int top, bottom;
    // Only a world with ground works has these: the land without them, and the works that each piece notices.
    private readonly Relief? wild;
    private readonly Dictionary<(long A, long B), List<Groundwork>> worked = [];
    private readonly uint key;

    // Only the workshop passes a recipe.
    public Relief(uint seed, LandShape shape, LandRecipe? recipe = null)
    {
        Recipe = recipe ?? RangeRecipe.Of(shape);
        (this.shape, scale, shapes) = (shape, Recipe.Scale(shape), Recipe.Shapes(seed));
        if (recipe == null) ranges = (RangeShapes)shapes;
        bool mountains = ranges != null && shape.Mountains != Mountains.Flat;
        Water = new(seed, shape, mountains ? ranges!.Rise : null);
        key = Noise.Mix(seed ^ 0x6A09E667);
        craters = shapes as CraterShapes;
        if (mountains && shape.Ravines != RavineAmount.None) ravines = new(seed, shape.Ravines, ranges!, Water);
        if (recipe == null && shape.Craters != CraterAmount.None) craters = new(seed, CraterRecipe.Of(shape.Craters), Free);

        // How much of a crater is left at a place, from 0 to 1. Mountains, ravines and lakes take precedence, so craters run out before them.
        double Free(double x, double y)
        {
            double free = ranges!.Plain(x, y);
            if (free > 0 && ravines != null) free *= ravines.Clear(x, y);
            return free == 0 || Water.IsDry ? free : Math.Min(free, Math.Clamp((-0.04 - Water.At(x, y)) / 0.07, 0, 1));
        }
        // The first height above the shore, as a share of the land. The strip up to it is as level as the water.
        if (mountains) (lowland, shore) = (Lowland.Of(seed), Water.Cover + 0.006);
        Growth = new(seed, Uncratered, lowland == null);
        pieces = new(IsFlat ? 1 : 1 << 14, Make);
    }

    private Relief(Relief natural, IEnumerable<MovedCorner> corners)
    {
        this.natural = natural;
        (Recipe, Water, Growth, shape, scale) = (natural.Recipe, natural.Water, natural.Growth, natural.shape, natural.scale);
        (shapes, craters, ranges, ravines, lowland, shore) = (natural.shapes, natural.craters, natural.ranges, natural.ravines, natural.lowland, natural.shore);
        (wild, worked, key, Works) = (natural.wild, natural.worked, natural.key, natural.Works);
        foreach (var c in corners)
        {
            if (c.HeightMm == natural.CornerMm(c.I, c.J)) continue;
            moved.Add((c.I, c.J), c.HeightMm);
            (top, bottom) = (Math.Max(top, c.HeightMm), Math.Min(bottom, c.HeightMm));
            // A piece also reads one corner beyond its border.
            for (long b = (c.J - Side - 1L) >> 3; b <= (c.J + 1L) >> 3; b++)
            for (long a = (c.I - Side - 1L) >> 3; a <= (c.I + 1L) >> 3; a++) touched.Add((a, b));
        }
        pieces = new(1 << 14, Make);
    }

    // The natural land of a world with ground works.
    private Relief(ImmutableArray<Groundwork> works, Relief wild)
    {
        (this.wild, Works) = (wild, works);
        (Recipe, Water, Growth, shape, scale, key) = (wild.Recipe, wild.Water, wild.Growth, wild.shape, wild.scale, wild.key);
        (shapes, craters, ranges, ravines, lowland, shore) = (wild.shapes, wild.craters, wild.ranges, wild.ravines, wild.lowland, wild.shore);
        foreach (var work in works)
        {
            foreach (var p in work.Line) (top, bottom) = (Math.Max(top, p.HeightMm), Math.Min(bottom, p.HeightMm));
            for (long b = ((long)Math.Floor(work.Bottom / (double)Cell) - Side - 1) >> 3; b <= ((long)Math.Ceiling(work.Top / (double)Cell) + 1) >> 3; b++)
            for (long a = ((long)Math.Floor(work.Left / (double)Cell) - Side - 1) >> 3; a <= ((long)Math.Ceiling(work.Right / (double)Cell) + 1) >> 3; a++)
            {
                // Squares beside a long pass are far from it.
                if (work.From((a * Side + Side / 2) * (double)Cell, (b * Side + Side / 2) * (double)Cell).Away > work.Reach + Side * Cell) continue;
                if (!worked.TryGetValue((a, b), out var here)) worked.Add((a, b), here = []);
                here.Add(work);
            }
        }
        pieces = new(1 << 14, Make);
    }

    // Level ground and passes, in the order in which they were made.
    public ImmutableArray<Groundwork> Works { get; } = [];
    // The same natural land with these works instead of the present ones. Flat land needs none. Corners that the player moved are gone.
    public Relief Worked(ImmutableArray<Groundwork> works)
    {
        var from = Natural.wild ?? Natural;
        return works.IsEmpty || from.IsFlat ? from : new(works, from);
    }
    // Ground works change nothing where the water map is above -0.04, and less than usual where it is above this.
    public const double ShoreAt = -0.11;
    // Whether a corner lies close to a ground work.
    public bool IsWorked(long i, long j) => worked.ContainsKey((i >> 3, j >> 3));

    // The land before anybody moved earth. The same object for as long as nobody did.
    public Relief Natural => natural ?? this;
    // All corners that are not where nature put them, row by row.
    public IEnumerable<MovedCorner> Moved => moved.OrderBy(m => m.Key.J).ThenBy(m => m.Key.I).Select(m => new MovedCorner((int)m.Key.I, (int)m.Key.J, m.Value));
    public int MovedCount => moved.Count;
    // The same land with other heights at some corners.
    public Relief With(IEnumerable<MovedCorner> corners)
    {
        var all = new Dictionary<(long I, long J), int>(moved);
        foreach (var c in corners) all[(c.I, c.J)] = c.HeightMm;
        var next = new Relief(Natural, all.Select(m => new MovedCorner((int)m.Key.I, (int)m.Key.J, m.Value)));
        return next.moved.Count == 0 ? Natural : next;
    }
    // Corners that are higher or lower than in another land of the same world.
    public IEnumerable<(long I, long J)> Differences(Relief other) =>
        ReferenceEquals(this, other) ? [] : moved.Keys.Union(other.moved.Keys).Where(k => CornerMm(k.I, k.J) != other.CornerMm(k.I, k.J));
    // How far a place lies above its natural height, in metres.
    public double Shift(double x, double y) => natural == null || !touched.Contains(((long)Math.Floor(x / Cell) >> 3, (long)Math.Floor(y / Cell) >> 3)) ? 0 : Raised(x, y).Height - natural.Raised(x, y).Height;
    // Whether earth was moved within so many metres of a place, measured along the axes.
    public bool MovedNear(double x, double y, double radius)
    {
        if (natural == null) return false;
        // A corner changes the land up to its neighbours.
        for (long j = (long)Math.Floor((y - radius) / Cell); j <= (long)Math.Ceiling((y + radius) / Cell); j++)
        for (long i = (long)Math.Floor((x - radius) / Cell); i <= (long)Math.Ceiling((x + radius) / Cell); i++)
            if (moved.ContainsKey((i, j))) return true;
        return false;
    }

    // How far away the closest moved corner is, or the limit if there is none that close.
    public double MovedAway(double x, double y, double limit)
    {
        if (natural == null) return limit;
        double least = limit * limit;
        for (long j = (long)Math.Floor((y - limit) / Cell); j <= (long)Math.Ceiling((y + limit) / Cell); j++)
        for (long i = (long)Math.Floor((x - limit) / Cell); i <= (long)Math.Ceiling((x + limit) / Cell); i++)
            if (moved.ContainsKey((i, j))) least = Math.Min(least, (i * Cell - x) * (i * Cell - x) + (j * Cell - y) * (j * Cell - y));
        return Math.Sqrt(least);
    }

    public LandRecipe Recipe { get; }
    // Height in metres up to which mountains are green, or 0 where there are none.
    public double TreeLine(double x, double y) => IsPlain(x, y) ? 0 : shapes.TreeLine(shape, x, y) * shape.Stretch;
    public RockMix Rocks(double x, double y) => shapes.Rocks(x, y);
    // Height in metres that ash is measured by.
    public int Ashen => (int)Math.Ceiling(Recipe.Ashen * scale * shape.Stretch);
    public Water Water { get; }
    // How wet the natural land is and how much grows there.
    public Growth Growth { get; }
    // Whether no place is higher than another. There can still be lakes.
    public bool IsFlat => scale == 0 && craters == null && moved.Count == 0 && lowland == null;
    // Whether every place is the same open plain.
    public bool IsEmpty => IsFlat && Water.IsDry;
    // No land rises above this many metres.
    public int Highest => (int)Math.Ceiling(Math.Max(top / 1000d, ((craters == shapes ? 0 : Recipe.Highest * scale) + (ravines == null ? 0 : 5) + (lowland == null ? 0 : Climbs)) * shape.Stretch + (craters?.Recipe.Highest ?? 0)));
    // No land lies below this many metres. Only craters, ravines, tears and the player go below the lakes.
    public int Lowest => (int)Math.Floor(Math.Min(bottom / 1000d, Math.Min(craters?.Recipe.Lowest ?? 0, Math.Min(craters == shapes ? 0 : Recipe.Lowest, ravines == null ? 0 : PlainRavines.Lowest) * shape.Stretch)));
    // Chasms are only in the tear workshop, and ravines in games too. See ILandShapes.
    public double Dark(double x, double y) => shapes.Dark(x, y);
    public double Wild(double x, double y) => ravines?.Wild(x, y) ?? shapes.Wild(x, y);
    // Whether a ravine of the plain may lie within so many metres.
    public bool Torn(double x, double y, double radius) => ravines?.Torn(x, y, radius) == true;
    public (double X, double Y)? Sight(double x, double y) => shapes.Sight(x, y);
    // Whether what rises or falls here is a crater or ravine and no mountain or hill.
    public bool Cratered(double x, double y) => craters == shapes || IsPlain(x, y) && (craters?.Height(x, y) is not (null or 0) || InRavine(x, y));
    // How many metres a ravine lies below the land around it. Less than 0 is its raised rim.
    public double Fall(double x, double y) => (ravines?.Fall(x, y) ?? 0) * shape.Stretch;
    public bool InRavine(double x, double y) => ravines?.Fall(x, y) is not (null or 0);
    // Where a game has no mountain.
    private bool IsPlain(double x, double y) => ranges?.Plain(x, y) > 0;
    // What craters did to a place, from 0 to 1. Only a look. Dents are small craters that are painted and not a part of the land.
    public double Scorch(double x, double y) => Cover(x, y).Burnt;
    public (double Burnt, double Grown) Cover(double x, double y) => craters?.Cover(x, y) ?? default;
    public double Dent(double x, double y) => craters?.Dent(x, y) ?? 0;
    public double DentChance(double x, double y) => craters?.DentChance(x, y) ?? 0;
    public uint DentKey => craters?.DentKey ?? 0;

    public LandPoint At(double x, double y)
    {
        var land = Raised(x, y);
        return land.Height == 0 && Water.At(x, y) > 0 ? land with { Water = true } : land;
    }

    // The map of buildable land, from 0 to 1. Rock and water are 0, and only they are. Level land is 1, and the steeper land is, the
    // lower. The root sets gentle slopes well apart: 0.76 at 8%, 0.34 at 58% and 0.1 from 110% on. It always reads the
    // natural land, also when the player shaped it, and knows nothing that anybody built. It has no direction either, so a way across land also needs the heights along it.
    public double Buildable(double x, double y)
    {
        if (natural != null) return natural.Buildable(x, y);
        if (!At(x, y).Usable) return 0;
        double dx = (Raised(x + Cell, y).Height - Raised(x - Cell, y).Height) / (2 * Cell), dy = (Raised(x, y + Cell).Height - Raised(x, y - Cell).Height) / (2 * Cell);
        return 1 - 0.9 * Math.Sqrt(Math.Min(1, Math.Sqrt(dx * dx + dy * dy) * 100 / shape.HardSlope));
    }

    private LandPoint Raised(double x, double y)
    {
        if (IsFlat) return default;
        double a = Math.Floor(x / Cell), b = Math.Floor(y / Cell), u = x / Cell - a, v = y / Cell - b;
        long i = (long)a, j = (long)b;
        var (piece, k) = Find(i, j);
        double Mix(double p00, double p10, double p01, double p11, bool rising) =>
            rising ? u > v ? p00 + (p10 - p00) * u + (p11 - p10) * v : p00 + (p11 - p01) * u + (p01 - p00) * v
                   : u + v < 1 ? p00 + (p10 - p00) * u + (p01 - p00) * v : p11 + (p01 - p11) * (1 - u) + (p10 - p11) * (1 - v);
        int[] h = piece.Heights;
        double[] r = piece.Bare;
        bool cut = Rising(h[k], h[k + 1], h[k + Row], h[k + Row + 1]);
        return new(Mix(h[k], h[k + 1], h[k + Row], h[k + Row + 1], cut) / 1000, Mix(r[k], r[k + 1], r[k + Row], r[k + Row + 1], cut));
    }

    public long HeightMm(double x, double y) => (long)Math.Round(At(x, y).Height * 1000);

    // One corner of the triangles, at (i * Cell, j * Cell). It does not tell about water.
    public LandPoint Corner(long i, long j)
    {
        if (IsFlat) return default;
        var (piece, k) = Find(i, j);
        return new(piece.Heights[k] / 1000d, piece.Bare[k]);
    }

    // Height of one corner without its neighbours, for clients that show few of them. The same as that of Corner.
    public double Alone(long i, long j) => IsFlat ? 0 : Millimetres(i, j) / 1000d;
    // The same in whole millimetres, for rules that ask for many corners close together.
    public int CornerMm(long i, long j)
    {
        if (IsFlat) return 0;
        var (piece, at) = Find(i, j);
        return piece.Heights[at];
    }
    private int Millimetres(long i, long j)
    {
        if (moved.TryGetValue((i, j), out int given)) return given;
        double x = i * (double)Cell, y = j * (double)Cell;
        if (wild != null)
        {
            int before = wild.Millimetres(i, j);
            if (!worked.TryGetValue((i >> 3, j >> 3), out var works)) return before;
            double height = before / 1000d;
            foreach (var work in works) height = work.Apply(key, x, y, height);
            // Shores keep their land.
            double dry = Water.IsDry ? 1 : Math.Clamp((-0.04 - Water.At(x, y)) / (-0.04 - ShoreAt), 0, 1);
            return (int)Math.Round(before + (height * 1000 - before) * dry);
        }
        // Craters keep their own depth, however high the land is.
        return (int)Math.Round((Uncratered(x, y) * shape.Stretch + (craters?.Height(x, y) ?? 0)) * 1000);
    }

    // Height of the land of the seed without its craters and before it is stretched. Growth reads it, so the same plants grow at every
    // LandHeight. Ravines and craters are cut into hills and end where a mountain begins.
    private double Uncratered(double x, double y)
    {
        double h = scale == 0 || craters == shapes ? 0 : shapes.Height(x, y) * scale;
        if (h != 0 && ranges != null && !Water.IsDry) h *= Keep(x, y);
        return Slab(x, y) + h - (ravines?.Fall(x, y) ?? 0);
    }

    // Height of the plain in metres, without anything that rises from it or is cut into it: 0 at lakes and up to 50 on the highest land,
    // stretched like all land.
    // Rules that ask whether a place is a hill or a mountain count from here.
    public double Plain(double x, double y) => Slab(x, y) * shape.Stretch;
    private double Slab(double x, double y) => lowland == null ? 0 : Climbs * lowland.Height(x, y, shore);
    // Height of the plain below the ranges, in metres.
    public double Rise => lowland == null ? 0 : Climbs * shape.Stretch;
    // How far the natural land rises above the plain at the corner closest to a place, in metres.
    public double Above(double x, double y) => Natural.Alone((long)Math.Round(x / Cell), (long)Math.Round(y / Cell)) - Plain(x, y);

    // How much of the land is left beside a lake, from 0 on the shore to 1. Hills run out before it, and mountains stay as they are.
    private double Keep(double x, double y)
    {
        double free = Fade(Math.Clamp((-0.03 - Water.Level(x, y)) / 0.35, 0, 1));
        return free == 1 ? 1 : 1 - (1 - free) * (1 - Fade(Math.Clamp((ranges!.Rise(x, y) - 2) / 10, 0, 1)));

        // Even in between and level at both ends, so that no crease shows where hills begin to run out.
        static double Fade(double t) => t < 0.2 ? t * t / 0.32 : t > 0.8 ? 1 - (1 - t) * (1 - t) / 0.32 : (t - 0.1) / 0.8;
    }

    // Whether a corner is rock, from few heights close to it. For rules that ask about corners far apart.
    public bool Stony(long i, long j) => !IsFlat && (IsWorked(i, j) || moved.Count > 0 ? Corner(i, j).Rock :
        Bareness(i * (double)Cell, j * (double)Cell, Alone(i, j), (Alone(i + 1, j) - Alone(i - 1, j)) / (2 * Cell), (Alone(i, j + 1) - Alone(i, j - 1)) / (2 * Cell)) > 1);

    // How bare land of a height in metres is that rises by so much on every metre. Slopes count as they are. The height above which all is
    // rock is stretched with the land.
    public double Bareness(double x, double y, double height, double dx, double dy)
    {
        double slope = Math.Sqrt(dx * dx + dy * dy) * 100;
        return IsPlain(x, y) ? shape.PlainBareness(slope) : shapes.Bareness(shape, x, y, (height - Plain(x, y)) / shape.Stretch, slope);
    }

    // Each square is cut along the higher diagonal, so the cut follows ridges. Rising means from its lower left corner.
    public static bool Rising(double p00, double p10, double p01, double p11) => p00 + p11 > p10 + p01;

    private (Piece, int) Find(long i, long j)
    {
        long a = i >> 3, b = j >> 3;
        return (pieces.Get(a, b)!, (int)(j - b * Side) * Row + (int)(i - a * Side));
    }

    private Piece Make(long a, long b)
    {
        if (natural != null && !touched.Contains((a, b))) return natural.pieces.Get(a, b)!;
        var works = worked.GetValueOrDefault((a, b));
        if (natural == null && wild != null && works == null) return wild.pieces.Get(a, b)!;
        long left = a * Side, low = b * Side;
        // One more corner on every side tells how steep the border is.
        const int wide = Row + 2;
        var all = new int[wide * wide];
        for (int j = 0; j < wide; j++)
        for (int i = 0; i < wide; i++)
            all[j * wide + i] = Millimetres(left + i - 1, low + j - 1);
        var heights = new int[Row * Row];
        var bare = new double[Row * Row];
        for (int j = 0; j < Row; j++)
        for (int i = 0; i < Row; i++)
        {
            int at = (j + 1) * wide + i + 1, k = j * Row + i;
            double dx = (all[at + 1] - all[at - 1]) / (2000d * Cell), dy = (all[at + wide] - all[at - wide]) / (2000d * Cell);
            heights[k] = all[at];
            // Ground works keep what grew there, also on their slopes, so nothing but the shape of the land tells of them.
            bool grown = works != null && !Shifted(left + i, low + j);
            bare[k] = grown ? wild!.Corner(left + i, low + j).Bare : Bareness((left + i) * (double)Cell, (low + j) * (double)Cell, all[at] / 1000d, dx, dy);
            if (grown) foreach (var work in works!) bare[k] = work.Bare(key, (left + i) * (double)Cell, (low + j) * (double)Cell, bare[k]);
            // Moving earth neither makes rock nor takes it away.
            if (natural != null) bare[k] = natural.Corner(left + i, low + j).Bare is > 1 and var stone ? stone : Math.Min(Loose, bare[k]);
        }
        return new(heights, bare);
    }

    // Whether the player moved a corner or one beside it.
    private bool Shifted(long i, long j) => natural != null && (moved.ContainsKey((i, j)) || moved.ContainsKey((i + 1, j)) || moved.ContainsKey((i - 1, j)) || moved.ContainsKey((i, j + 1)) || moved.ContainsKey((i, j - 1)));
}
