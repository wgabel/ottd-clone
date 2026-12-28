namespace Transport.World;

// Random numbers from 0 to 1, one after the other.
internal struct Luck(uint key)
{
    private uint taken;
    public double Next() => Noise.Mix(unchecked(key + ++taken)) / 4294967296.0;
    public double Between(double from, double to) => from + (to - from) * Next();
}

internal static class Lines
{
    // How far a place is from a line between two points, and where along it the closest point is, from 0 to 1.
    public static double Distance(double x, double y, double ax, double ay, double bx, double by, out double along)
    {
        double dx = bx - ax, dy = by - ay, u = x - ax, v = y - ay;
        along = Math.Min(1, Math.Max(0, (u * dx + v * dy) / Math.Max(dx * dx + dy * dy, 1e-9)));
        (u, v) = (u - along * dx, v - along * dy);
        return Math.Sqrt(u * u + v * v);
    }

    public static double Step(double from, double to, double v)
    {
        double t = Math.Min(1, Math.Max(0, (v - from) / (to - from)));
        return t * t * (3 - 2 * t);
    }

    // A direction from a number of turns.
    public static (double X, double Y) Way(double turns)
    {
        double x = Sine(turns + 0.25), y = Sine(turns), l = Math.Sqrt(x * x + y * y);
        return (x / l, y / l);
    }

    // Close to the sine. Math.Sin may differ between machines.
    private static double Sine(double turns)
    {
        double t = turns - Math.Floor(turns + 0.5), s = 8 * t - 16 * t * Math.Abs(t);
        return s + 0.225 * (s * Math.Abs(s) - s);
    }
}

// What the ravines at one place do to the land. They have the edges of craters: a low raised rim, and walls that are steepest right below it.
internal struct Cuts(double sides)
{
    // The rim is so high compared with the depth, and slopes away over so many times the depth.
    public const double Rim = 0.1;
    private const double Away = 1.5;
    private double inside = double.MinValue, outside = 0, grown = 0;

    // How far from its floor a ravine of a depth changes the land. Sides is the usual rise of the walls in percent.
    public static double Reach(double deep, double sides) => deep * (100 / sides + Away);

    // Away is the distance to the floor, and deep how far the floor lies below the land here.
    public void Add(double deep, double away) => Add(deep, away, deep * 100 / sides, Rim * deep, 1);

    // The same with walls that are so many metres wide and a rim of its own. Growth is how thick plants grow on the floor.
    public void Add(double deep, double away, double wide, double rim, double growth)
    {
        if (deep <= 0) return;
        double s = Math.Max(0, away) / wide;
        if (s < 1)
        {
            inside = Math.Max(inside, deep - (deep + rim) * s * (0.3 + 0.7 * s));
            // Crowns would hide the walls of a shallow ravine, so trees keep away from them.
            grown = Math.Max(grown, growth * (1 - s - 2.5 / deep));
            return;
        }
        double left = Math.Max(0, 1 - (away - wide) / (Away * 10 * Math.Max(rim, 1e-9)));
        if (rim > 0) outside = Math.Min(outside, -rim * left * left);
    }

    // How many metres the land falls, or rises if less than 0. No rim stands in another ravine.
    public readonly double Fall => inside > double.MinValue ? inside : outside;
    // How thick plants grow, from 0 to 1. They fill the bottom and leave the upper walls bare. Uneven is about from -1 to 1.
    public readonly double Overgrown(double uneven) => grown == 0 ? 0 : Lines.Step(0.3, 0.6, grown + 0.15 * uneven);
}
