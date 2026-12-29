namespace Transport.World;

// How many ravines the plain has. Chosen once for the whole world.
public enum RavineAmount { None, Few, Medium, Many }

// Ravines of the plain: long winding cuts that begin where a mountain ends and lead away from it. They never change a mountain and end
// before lakes. Everything is a formula of the seed and the place, and uses only arithmetic that gives the same result on every machine.
//
// Every square looks for one place at the foot of a mountain. From there a line wanders out in steps and becomes a chain of pieces. The
// land follows from the distance to the closest pieces.
internal sealed class PlainRavines(uint seed, RavineAmount amount, RangeShapes ranges, Water water)
{
    // Metres. Usual depth, width of the floor, unevenness of the edges, and length. Sides is their usual rise in percent.
    private const double Depth = 45, Floor = 50, Edges = 14, Length = 3000, Sides = 110;
    // Grooves run down the walls and notch the rim. They reach this far back in metres, large ones and small ones between them. The land
    // has a corner every 8 m, so anything smaller belongs to the picture, see Earthworks.cs.
    private const double Large = 55, Small = 14;
    // A ravine differs from the usual one by this much at most.
    private const double Largest = 1.2, Longest = 3600;
    public const double Lowest = -Depth * Largest;
    private const double Winding = 0.5, Forks = 0.5;
    // Size of the squares that look for a beginning, and how far apart two beginnings are at least.
    private const double Between = 1050, Apart = 1.35 * Between;
    // Ravines are drawn in straight pieces of this length and listed by squares, so that a place only looks at those around it.
    private const double Pace = 70, Square = 400;
    // How far from its middle a piece changes the land, and how far it keeps craters away.
    private const double Walls = Depth * Largest * 100 / Sides, Beside = 1.6 * (Floor / 2 * Largest + Edges) + Walls + Large + Small + 10 * 1.5 * Cuts.Rim * Depth, Room = Beside + 80;
    // The mountain begins at this height in metres, see RangeShapes.Rise.
    private const double Foot = 1.5;

    // From A to B. Floor is the height compared with the land, and Wide half the width of the floor.
    private readonly record struct Piece(double Ax, double Ay, double Bx, double By, double FloorA, double FloorB, double WideA, double WideB);
    // Rank decides which of two that are too close stays.
    private sealed record Start(double X, double Y, double Rank);
    private sealed record Ravine(Piece[] Pieces);

    private readonly double chance = amount switch { RavineAmount.Few => 0.35, RavineAmount.Medium => 0.7, RavineAmount.Many => 1, _ => 0 };
    private readonly uint key = Noise.Mix(unchecked(seed + 0x7137449bu));
    private Memory<Start>? starts;
    private Memory<Ravine>? ravines;
    private Memory<Piece[]>? squares;
    private Memory<Start> Starts => starts ??= new(1 << 12, Begin);
    private Memory<Ravine> Ravines => ravines ??= new(1 << 12, Carve);
    private Memory<Piece[]> Squares => squares ??= new(1 << 13, Gather);

    // From about -1 to 1. Noise is always 0 at the corners of its grid, so each begins at another place in it.
    private double Wave(double x, double y, double size, uint k)
    {
        uint own = Noise.Mix(unchecked(key + k));
        return 1.6 * Noise.Smooth(own, x / size + Noise.Mix(own ^ 6) / 4294967296.0, y / size + Noise.Mix(own ^ 7) / 4294967296.0);
    }

    // The way out of the mountains, or none far from them.
    private (double X, double Y) Out(double x, double y)
    {
        const double e = 40;
        double here = ranges.Near(x, y), gx = here - ranges.Near(x + e, y), gy = here - ranges.Near(x, y + e), g = Math.Sqrt(gx * gx + gy * gy);
        return g > 1e-9 ? (gx / g, gy / g) : (0, 0);
    }

    private static (double X, double Y) Turned(double x, double y, double turns)
    {
        var (c, s) = Lines.Way(turns);
        return (x * c - y * s, x * s + y * c);
    }

    private Luck LuckOf(long i, long j, uint k) => new(Noise.Mix(unchecked(Noise.Mix(key ^ k ^ (uint)i) + (uint)j)));

    // Goes from a random place on the lowest slope down to where the mountain ends.
    private Start? Begin(long i, long j)
    {
        var luck = LuckOf(i, j, 0x428a2f98u);
        double rank = luck.Next();
        for (int n = 0; n < 16; n++)
        {
            double x = (i + luck.Next()) * Between, y = (j + luck.Next()) * Between;
            // The first question is quick and leaves out most of the land.
            if (ranges.Near(x, y) < 0.35 || ranges.Rise(x, y) is not (> Foot and < 30)) continue;
            for (int k = 0; k < 10; k++)
            {
                var (dx, dy) = Out(x, y);
                (x, y) = (x + 60 * dx, y + 60 * dy);
                if (ranges.Rise(x, y) <= Foot) return new(x, y, rank);
            }
        }
        return null;
    }

    private Ravine? Carve(long i, long j)
    {
        if (Starts.Get(i, j) is not { } start) return null;
        // A walk to the foot can leave its square, so the search goes further than the distance.
        for (long b = j - 3; b <= j + 3; b++)
        for (long a = i - 3; a <= i + 3; a++)
            if (Starts.Get(a, b) is { } other && other.Rank > start.Rank && (other.X - start.X) * (other.X - start.X) + (other.Y - start.Y) * (other.Y - start.Y) < Apart * Apart) return null;
        var luck = LuckOf(i, j, 0x71374491u);
        // Fewer ravines are some of the many, at the same places.
        if (luck.Next() >= chance) return null;
        double size = luck.Between(0.7, Largest), length = Math.Min(Longest, Length * luck.Between(0.6, 1.3));
        double slant = luck.Between(0.03, 0.17) * (luck.Next() < 0.5 ? -1 : 1), fork = luck.Next(), where = luck.Between(0.3, 0.6), aside = luck.Between(0.07, 0.13) * (luck.Next() < 0.5 ? -1 : 1), part = luck.Between(0.25, 0.5);
        var (ox, oy) = Out(start.X, start.Y);
        var way = Wander(start.X, start.Y, Turned(ox, oy, slant), length);
        int last = way.Count - 1;
        if (last < 12) return null;
        List<Piece> pieces = [];
        double[] floors = new double[last + 1], wides = new double[last + 1];
        for (int k = 0; k <= last; k++)
        {
            // It gets shallow and narrow towards both ends.
            double t = k / (double)last, open = Lines.Step(0, 0.25, t), close = Lines.Step(0, 0.22, 1 - t);
            (floors[k], wides[k]) = (-Depth * size * open * close, Floor / 2 * size * (0.25 + 0.75 * open) * (0.2 + 0.8 * close));
        }
        Join(way, floors, wides, pieces);
        int from = (int)(where * last);
        if (fork < Forks)
        {
            double ax = way[from].X - way[from - 1].X, ay = way[from].Y - way[from - 1].Y, al = Math.Sqrt(ax * ax + ay * ay);
            var branch = Wander(way[from].X, way[from].Y, Turned(ax / al, ay / al, aside), length * part);
            if (branch.Count >= 6)
            {
                double[] f = new double[branch.Count], w = new double[branch.Count];
                for (int k = 0; k < branch.Count; k++)
                {
                    double left = Lines.Step(0, 0.7, 1 - k / (branch.Count - 1.0));
                    (f[k], w[k]) = (floors[from] * left, wides[from] * (0.2 + 0.6 * left));
                }
                Join(branch, f, w, pieces);
            }
        }
        return new([.. pieces]);
    }

    // Goes on in a direction and turns slowly, away from mountains. It ends before the next mountain and before a lake.
    private List<(double X, double Y)> Wander(double x, double y, (double X, double Y) way, double length)
    {
        List<(double X, double Y)> all = [];
        for (int k = 0; k <= length / Pace; k++)
        {
            if (k > 3 && ranges.Rise(x, y) > Foot || !water.IsDry && water.Alone(x, y) > -0.1) break;
            all.Add((x, y));
            var (ox, oy) = Out(x, y);
            double push = 0.12 * Lines.Step(0.1, 0.5, ranges.Near(x, y)), wx = way.X + push * ox, wy = way.Y + push * oy, l = Math.Sqrt(wx * wx + wy * wy);
            way = (wx / l, wy / l);
            var (dx, dy) = Turned(way.X, way.Y, Winding * (0.3 * Wave(x, y, 900, 26) + 0.12 * Wave(x, y, 330, 27)));
            (x, y) = (x + dx * Pace, y + dy * Pace);
        }
        return all;
    }

    private static void Join(List<(double X, double Y)> way, double[] floors, double[] wides, List<Piece> pieces)
    {
        for (int k = 1; k < floors.Length; k++) pieces.Add(new(way[k - 1].X, way[k - 1].Y, way[k].X, way[k].Y, floors[k - 1], floors[k], wides[k - 1], wides[k]));
    }

    private Piece[] Gather(long i, long j)
    {
        // A walk to the foot, the ravine and what it does to the land.
        const double far = 600 + Longest + Room + Square;
        double x = (i + 0.5) * Square, y = (j + 0.5) * Square;
        List<Piece> near = [];
        for (long b = (long)Math.Floor((y - far) / Between); b <= (long)Math.Floor((y + far) / Between); b++)
        for (long a = (long)Math.Floor((x - far) / Between); a <= (long)Math.Floor((x + far) / Between); a++)
        {
            if (Starts.Get(a, b) is not { } s || (s.X - x) * (s.X - x) + (s.Y - y) * (s.Y - y) > (Longest + Room + Square) * (Longest + Room + Square)) continue;
            foreach (var p in Ravines.Get(a, b)?.Pieces ?? [])
                if (Lines.Distance(x, y, p.Ax, p.Ay, p.Bx, p.By, out _) < Room + Square * 0.7072) near.Add(p);
        }
        return [.. near];
    }

    private Piece[] Around(double x, double y) => Squares.Get((long)Math.Floor(x / Square), (long)Math.Floor(y / Square))!;

    // How much of a ravine is left at a place. None is left on a mountain and at a shore.
    private double Free(double x, double y) => ranges.Plain(x, y) * (water.IsDry ? 1 : Math.Clamp((-0.02 - water.Alone(x, y)) / 0.06, 0, 1));

    private Cuts Cut(double x, double y)
    {
        var cuts = new Cuts();
        double edge = 0, uneven = 0;
        foreach (var p in Around(x, y))
        {
            double d = Lines.Distance(x, y, p.Ax, p.Ay, p.Bx, p.By, out double t);
            if (d > Beside) continue;
            if (uneven == 0) (edge, uneven) = (Edges * (Wave(x, y, 230, 50) + 0.5 * Wave(x, y, 100, 51)), 1 + 0.5 * Wave(x, y, 420, 52));
            double wide = p.WideA + (p.WideB - p.WideA) * t, deep = -p.FloorA - (p.FloorB - p.FloorA) * t;
            // Narrow parts have quiet edges, or they would break into pieces.
            double away = d - wide * uneven + edge * Math.Min(1, wide / 12), wall = deep * 100 / Sides;
            // Grooves begin at the floor and are deepest at the rim.
            if (away > 0 && deep > 0) away -= Lines.Step(0, 1, away / wall) * Math.Min(1, deep / Depth) * Groove(x, y, p.Ax + (p.Bx - p.Ax) * t, p.Ay + (p.By - p.Ay) * t, d);
            cuts.Add(deep, away, Sides);
        }
        return cuts;
    }

    // How far a groove cuts back the wall at a place, in metres. All places straight out from one point of the middle ask the noise at the same
    // spot beside it, so grooves run down the wall whichever way the ravine turns. A little bend keeps them from being straight.
    private double Groove(double x, double y, double mx, double my, double d)
    {
        double bend = 9 * Wave(x, y, 60, 54), nx = (x - mx) / d, ny = (y - my) / d, px = mx + 60 * nx - bend * ny, py = my + 60 * ny + bend * nx;
        double strong = Math.Clamp(0.7 + 0.8 * Wave(mx, my, 210, 55), 0.25, 1);
        return strong * (Large * Notch(Wave(px, py, 80, 56), 0.6) + Small * Notch(Wave(px, py, 36, 57), 0.6));

        // Sharp in the bed of a groove and round between two.
        static double Notch(double wave, double wide)
        {
            double t = Math.Max(0, 1 - Math.Abs(wave) / wide);
            return t * (0.3 + 0.7 * t);
        }
    }

    // How many metres the land falls. Less than 0 is the raised rim.
    public double Fall(double x, double y) => Around(x, y).Length == 0 || Cut(x, y).Fall is var fall && fall == 0 ? 0 : fall * Free(x, y);

    // Small random nicks along the edge where the drop begins, from 0 to 1. Only a look. Some stretches have many and others few.
    public double Nick(double x, double y)
    {
        if (Around(x, y).Length == 0) return 0;
        double edge = Cut(x, y).Edge;
        return edge == 0 ? 0 : edge * Lines.Step(-0.7, 0, Wave(x, y, 90, 58)) * Lines.Step(-0.1, 0.35, Wave(x, y, 25, 59)) * Free(x, y);
    }

    // How thick plants grow, from 0 to 1.
    public double Wild(double x, double y) => Around(x, y).Length == 0 || Cut(x, y).Overgrown(Wave(x, y, 45, 53)) is var grown && grown == 0 ? 0 : grown * Free(x, y);

    // How much room a ravine leaves for craters, from 0 beside it to 1.
    public double Clear(double x, double y)
    {
        double least = Room;
        foreach (var p in Around(x, y)) least = Math.Min(least, Lines.Distance(x, y, p.Ax, p.Ay, p.Bx, p.By, out _));
        return Math.Clamp((least - Beside) / (Room - Beside), 0, 1);
    }

    // Whether a ravine may lie within so many metres.
    public bool Torn(double x, double y, double radius)
    {
        for (long b = (long)Math.Floor((y - radius) / Square); b <= (long)Math.Floor((y + radius) / Square); b++)
        for (long a = (long)Math.Floor((x - radius) / Square); a <= (long)Math.Floor((x + radius) / Square); a++)
            foreach (var p in Squares.Get(a, b)!)
                if (Lines.Distance(x, y, p.Ax, p.Ay, p.Bx, p.By, out _) < Beside + radius) return true;
        return false;
    }

    // What ravines do to one place. They have the edges of craters: a low raised rim, and walls that are steepest right below it.
    private struct Cuts()
    {
        // The rim is so high compared with the depth.
        public const double Rim = 0.1;
        private double inside = double.MinValue, outside = 0, grown = 0, beyond = double.MaxValue, depth = 0;

        // Away is the distance to the floor, and deep how far the floor lies below the land.
        public void Add(double deep, double away, double sides)
        {
            if (deep <= 0) return;
            double wide = deep * 100 / sides, rim = Rim * Math.Min(deep, Depth), s = Math.Max(0, away) / wide;
            if (away - wide < beyond) (beyond, depth) = (away - wide, deep);
            if (s < 1)
            {
                inside = Math.Max(inside, deep - (deep + rim) * s * (0.3 + 0.7 * s));
                // Crowns would hide the walls of a shallow ravine, so trees keep away from them.
                grown = Math.Max(grown, 1 - s - 2.5 / deep);
                return;
            }
            double left = Math.Max(0, 1 - (away - wide) / (15 * rim));
            outside = Math.Min(outside, -rim * left * left);
        }

        // No rim stands in another ravine.
        public readonly double Fall => inside > double.MinValue ? inside : outside;
        // How close the edge is where the drop begins, from 0 to 1. It counts for 16 m of the plain and 22 m of the wall.
        public readonly double Edge => Math.Min(1, depth / 20) * Math.Max(0, 1 - (beyond > 0 ? beyond / 16 : -beyond / 22));
        // Plants fill the bottom and leave the upper walls bare. Uneven is about from -1 to 1.
        public readonly double Overgrown(double uneven) => grown <= 0 ? 0 : Lines.Step(0.3, 0.6, grown + 0.15 * uneven);
    }
}
