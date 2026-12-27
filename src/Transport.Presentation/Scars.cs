namespace Transport.Presentation;

// What actors did to the land around them, far beyond their own ground: slag, soot, red mud and the furrow of a wreck. These are
// only pictures. Anybody can build there, but nothing decorative grows. Lines go through places in metres from the middle of an
// actor, each with half the width there. Clients paint them, see ActorGround.cs.
public static class Scars
{
    public readonly record struct Spot(double X, double Y, double R);

    private static readonly Dictionary<string, Spot[][]> Lines = new()
    {
        ["Steelworks"] =
        [
            [new(-17, 2, 5), new(-25, 24, 7), new(-37, 44, 8.5), new(-45, 66, 7), new(-58, 86, 5)],
            [new(-13, 2, 5), new(-15, 28, 8), new(-17, 52, 10), new(-9, 76, 7.5), new(-14, 98, 5.5)],
            [new(0, -2, 4), new(-5, 28, 6), new(7, 50, 7.5), new(15, 68, 5.5), new(27, 84, 4.5)]
        ],
        ["CoalMine"] = [[new(-3, -30, 12), new(-22, -48, 11), new(-44, -58, 13), new(-66, -62, 9)], [new(-28, 18, 8), new(-44, 38, 12), new(-56, 58, 10)]],
        ["IronMine"] = [[new(-25, 21, 11), new(-37, 42, 7), new(-35, 62, 5), new(-48, 94, 1)], [new(-11, 28, 10), new(-5, 50, 6), new(-14, 72, 4.5), new(-9, 98, 1)]],
        ["Wreck"] = [[new(6, 1, 12), new(34, 8, 11), new(58, 18, 9.5), new(82, 32, 7.5), new(100, 47, 5)]]
    };

    // The roads that lead away from each kind of place. Buildings leave them open.
    private static readonly Dictionary<string, Spot[][]> Ways = new()
    {
        ["CoalMine"] = [[new(-108, 34, 3), new(-78, 40, 3), new(-44, 27, 3), new(-34, 22, 3), new(-20, 18, 3), new(-4, 18, 3), new(8, 9, 3), new(22, 5, 3)], [new(8, 9, 3), new(24, 24, 3), new(34, 36, 3), new(52, 58, 3), new(84, 70, 3)]],
        ["IronMine"] = [[new(106, 20, 3), new(74, 38, 3), new(42, 26, 3), new(26, 21, 3), new(10, 16, 3), new(-4, 14, 3), new(-12, 16, 3)], [new(10, 16, 3), new(18, 0, 3), new(18, -18, 3), new(30, -36, 3), new(34, -66, 3), new(56, -92, 3)]],
        ["Steelworks"] = [[new(108, 34, 3), new(74, 18, 3), new(44, 25, 3), new(28, 23, 3), new(12, 22, 3)], [new(12, 22, 3), new(4, 10, 3), new(12, -2, 3), new(34, -4, 3), new(60, -12, 3), new(82, -44, 3)]],
        ["City"] = [[new(-108, 18, 3), new(-74, -8, 3), new(-42, -2, 3), new(-20, -3, 3), new(0, -6, 3), new(18, -9, 3), new(38, -4, 3), new(66, 6, 3), new(106, -10, 3)], [new(0, -6, 3), new(4, 10, 3), new(0, 26, 3), new(6, 44, 3), new(-8, 74, 3), new(6, 106, 3)], [new(18, -9, 3), new(30, -34, 3), new(24, -64, 3), new(44, -98, 3)]],
        ["Farm"] = [[new(-106, -8, 3), new(-74, -12, 3), new(-42, -10, 3), new(-28, 0, 3), new(-8, 1, 3), new(10, 1, 3), new(28, -1, 3), new(44, 10, 3), new(74, 12, 3), new(106, 32, 3)]],
        ["OwnFarm"] = [[new(-90, 16, 3), new(-60, 2, 3), new(-40, -4, 3), new(-20, -1, 3), new(0, -1, 3), new(14, -2, 3)]],
        ["ScrapPile"] = [[new(-106, 24, 3), new(-76, 40, 3), new(-40, 24, 3), new(-18, 10, 3), new(0, 2, 3), new(18, -8, 3), new(40, -20, 3), new(72, -34, 3), new(104, -30, 3)]],
        ["Wreck"] = [[new(92, -40, 3), new(60, -34, 3), new(40, -26, 3), new(22, -20, 3), new(6, -18, 3), new(-10, -18, 3)]],
        ["Stockpile"] = [[new(-106, -20, 3), new(-76, -8, 3), new(-48, -9, 3), new(-28, -9, 3), new(-6, -9, 3), new(16, -9, 3), new(40, -4, 3), new(72, 12, 3), new(106, 8, 3)]]
    };
    public static IReadOnlyList<Spot[]> Roads(string kind) => Ways.TryGetValue(kind, out var lines) ? lines : [];

    // The marks of a kind of actor by its name, because this project does not know the simulation.
    public static IReadOnlyList<Spot[]> Of(string kind) => Lines.TryGetValue(kind, out var lines) ? lines : [];

    // How far an actor is turned, in radians. Its front looks more or less to where the camera stands when a game begins.
    public static double Turn(int id) => -0.24 + 0.4 * Math.Sin(id * 2.4);

    // Round places without plants: the ground of the actor itself and its marks.
    public static IEnumerable<Site> Around(string kind, int id, int x, int y, int radius)
    {
        yield return new(x, y, radius);
        var (sin, cos) = Math.SinCos(Turn(id));
        foreach (var line in Of(kind))
            for (int i = 0; i + 1 < line.Length; i++)
            {
                var (a, b) = (line[i], line[i + 1]);
                int steps = Math.Max(1, (int)(double.Hypot(b.X - a.X, b.Y - a.Y) / 7));
                for (int j = 0; j < steps; j++)
                {
                    double t = (double)j / steps, px = a.X + (b.X - a.X) * t, py = a.Y + (b.Y - a.Y) * t;
                    if (double.Hypot(px, py) > radius - 8) yield return new(x + (int)(px * cos + py * sin), y + (int)(py * cos - px * sin), (int)(a.R + (b.R - a.R) * t) + 2);
                }
            }
    }
}
