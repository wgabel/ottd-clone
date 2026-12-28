namespace Transport.World;

// Numbers of the ravines that lead out of large craters, in metres unless they say otherwise. They begin on the floor of the crater and get
// shallower until they reach the plain. The owner approved these rules on 2026-12-28 as a start for the tear workshop. No game has them.
public sealed record RavineRecipe
{
    public bool Carved { get; init; } = true;
    // Only craters at least this wide have any, and only this share of them.
    public double Smallest { get; init; } = 250;
    public double Chance { get; init; } = 0.6;
    public int Fewest { get; init; } = 2;
    public int Most { get; init; } = 5;

    // Usual length. A deep one gets as long as it must so that track can climb out.
    public double Length { get; init; } = 1000;
    // So much deeper than the crater a ravine gets on its first quarter, before it climbs to the plain.
    public double Deeper { get; init; } = 10;
    public double Floor { get; init; } = 50;
    // Sides rise by so many percent. Too steep ones are rock, where nothing grows.
    public double Sides { get; init; } = 36;
    public double Bend { get; init; } = 100;
    public double Edges { get; init; } = 20;
    public double Forks { get; init; } = 0.4;

    // Some ravines have a wide and level place with room for a freight yard of 80 by 45 m.
    public bool Clearings { get; init; } = true;
    public double ClearingChance { get; init; } = 0.35;
    public double ClearingWidth { get; init; } = 90;

    // How thick plants grow, from 0 to 1.
    public double Growth { get; init; } = 1;
}

// The ravines of all craters. Squares are those in which craters are chosen, with the widest crater of each.
internal sealed class CraterRavines(RavineRecipe recipe, uint seed, (double Widest, double Square, Memory<Crater> Known)[] squares, Func<Crater, double> depth, double deepest, double highest)
{
    private const int Tile = 64;
    // The floor climbs at most by this share, which leaves room below the limit of track.
    private const double Climb = 0.055;
    // The share of the way on which a ravine gets deeper.
    private const double Down = 0.25;
    // Length of a level place, and of the way to its full width at both ends.
    private const double Level = 100, Widen = 25;

    // From the crater at A to the plain at B. Deep is how far A lies below the older land, and More how much
    // deeper it gets. Flat is where the middle of a level
    // place is, in metres from A, or below 0 without one.
    private readonly record struct Ravine(Crater Crater, double Ax, double Ay, double Bx, double By, double Length, double Deep, double More, double Flat);
    private readonly Memory<Ravine[]>[] own = [.. squares.Select((s, n) => new Memory<Ravine[]>(1 << 12, (i, j) => Carve(recipe, seed, depth, s.Known.Get(i, j))))];
    // How far the longest ravine and its forks can reach from the middle of a crater.
    private readonly double reach = 200 + 1.6 * Math.Max(1.35 * recipe.Length, Shortest(recipe, deepest) + Level) + Beside(recipe, deepest, highest);
    private Memory<Ravine[]>? near;

    // So long that the floor nowhere climbs more than it may.
    private static double Shortest(RavineRecipe r, double deep) => Math.Max(r.Deeper / Down, (deep + r.Deeper) / (1 - Down)) / Climb;

    // How far from its middle a ravine changes the land. High is that of the rim, where its sides reach farther up.
    private static double Beside(RavineRecipe r, double deep, double high) =>
        Math.Max(r.Floor, r.Clearings ? r.ClearingWidth : 0) / 2 + (deep + r.Deeper + high + Lines.Round) * 100 / r.Sides + Lines.Bend + r.Bend + 1.5 * r.Edges;

    private static Ravine[] Carve(RavineRecipe recipe, uint seed, Func<Crater, double> depth, Crater? c)
    {
        if (c == null || c.Width < recipe.Smallest) return [];
        var luck = new Luck(Noise.Mix(c.Key ^ seed ^ 0x428a2f98u));
        if (luck.Next() >= recipe.Chance) return [];
        int count = recipe.Fewest + (int)(luck.Next() * (Math.Max(recipe.Fewest, recipe.Most) - recipe.Fewest + 1));
        double turn = luck.Next(), deep = depth(c);
        List<Ravine> all = [];
        for (int k = 0; k < count; k++)
        {
            double way = turn + (k + luck.Between(-0.3, 0.3)) / count, bed = deep * luck.Between(0.85, 1), length = recipe.Length * luck.Between(0.65, 1.35);
            bool level = luck.Next() < recipe.ClearingChance && recipe.Clearings;
            length = Math.Max(length, Shortest(recipe, bed) + (level ? Level : 0));
            double middle = length * luck.Between(0.45, 0.6), fork = luck.Next(), where = luck.Between(0.35, 0.55), aside = luck.Between(0.08, 0.14) * (luck.Next() < 0.5 ? -1 : 1), part = luck.Between(0.35, 0.5);
            // Begins on the floor, well inside the rim.
            var (dx, dy) = Lines.Way(way);
            double ax = c.X + dx * c.Width * 0.25, ay = c.Y + dy * c.Width * 0.25;
            var main = new Ravine(c, ax, ay, ax + dx * length, ay + dy * length, length, bed, recipe.Deeper, level ? middle : -1);
            all.Add(main);
            // A level place needs its room.
            if (fork >= recipe.Forks || level) continue;
            double from = length * where, low = -Bottom(main, from), far = Math.Max(length * part, low / Climb);
            var (fx, fy) = Lines.Way(way + aside);
            all.Add(new(c, ax + dx * from, ay + dy * from, ax + dx * from + fx * far, ay + dy * from + fy * far, far, low, 0, -1));
        }
        return [.. all];
    }

    // Height of the floor compared with the older land, so many metres from the crater. It is level at a level place and even elsewhere.
    private static double Bottom(Ravine r, double at)
    {
        double length = r.Length;
        if (r.Flat >= 0)
        {
            double start = r.Flat - Level / 2;
            (at, length) = (Math.Min(at, start) + Math.Max(0, at - start - Level), length - Level);
        }
        double t = at / length;
        if (r.More == 0) return -r.Deep * (1 - t);
        return t < Down ? -r.Deep - r.More * t / Down : -(r.Deep + r.More) * (1 - (t - Down) / (1 - Down));
    }

    private IEnumerable<Ravine> Close(double left, double low, double right, double high, double reach)
    {
        for (int n = 0; n < squares.Length; n++)
        {
            var (widest, square, _) = squares[n];
            if (widest < recipe.Smallest) continue;
            for (long j = (long)Math.Floor((low - reach) / square); j * square <= high + reach; j++)
            for (long i = (long)Math.Floor((left - reach) / square); i * square <= right + reach; i++)
                foreach (var r in own[n].Get(i, j)!) yield return r;
        }
    }

    private Ravine[] Around(long a, long b)
    {
        double left = a * (double)Tile, low = b * (double)Tile;
        return [.. Close(left, low, left + Tile, low + Tile, reach).Where(r =>
            Lines.Distance(left + Tile / 2, low + Tile / 2, r.Ax, r.Ay, r.Bx, r.By, out _) < Beside(recipe, r.Deep, highest) + Tile * 0.7072)];
    }

    // Whether a ravine may change the land within so many metres.
    public bool Torn(double x, double y, double radius) => Close(x, y, x, y, reach + radius).Any(r =>
        Lines.Distance(x, y, r.Ax, r.Ay, r.Bx, r.By, out _) < Beside(recipe, r.Deep, highest) + radius);

    // Height of the lowest ravine at a place, with its sides, or the largest number where none is. Under gives the older land in the middle of a crater.
    public double Bed(double x, double y, Func<Crater, double> under)
    {
        var all = (near ??= new(1 << 12, Around)).Get((long)Math.Floor(x / Tile), (long)Math.Floor(y / Tile))!;
        double least = double.MaxValue;
        if (all.Length == 0) return least;
        double Wave(double size, uint k) => Noise.Smooth(unchecked(seed + 0x3956c25bu + k), x / size, y / size);
        double sx = x + recipe.Bend * Wave(480, 0), sy = y + recipe.Bend * Wave(480, 1), edge = recipe.Edges * (Wave(160, 2) + 0.5 * Wave(72, 3));
        foreach (var r in all)
        {
            double away = Lines.Distance(sx, sy, r.Ax, r.Ay, r.Bx, r.By, out double t), at = t * r.Length, half = recipe.Floor / 2 * (1 - 0.5 * t);
            if (r.Flat >= 0) half += Math.Max(0, recipe.ClearingWidth / 2 - half) * (1 - Lines.Step(Level / 2, Level / 2 + Widen, Math.Abs(at - r.Flat)));
            // The edges are uneven and the floor is not.
            double beside = Math.Max(0, away - half), up = beside + Math.Min(1, beside / 25) * edge;
            least = Math.Min(least, under(r.Crater) + Bottom(r, at) + Lines.Side(up) * recipe.Sides / 100);
        }
        return least;
    }

    // The closest crater with ravines within a few kilometres.
    public (double X, double Y)? Sight(double x, double y)
    {
        (double X, double Y)? best = null;
        double least = double.MaxValue;
        foreach (var r in Close(x, y, x, y, 5000))
        {
            double far = (r.Crater.X - x) * (r.Crater.X - x) + (r.Crater.Y - y) * (r.Crater.Y - y);
            if (far < least) (best, least) = ((r.Crater.X, r.Crater.Y), far);
        }
        return best;
    }
}
