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

    // The marks of a kind of actor by its name, because this project does not know the simulation.
    public static IReadOnlyList<Spot[]> Of(string kind) => Lines.TryGetValue(kind, out var lines) ? lines : [];

    // Where the tracks on the ground of an actor lead away. Old roads begin there. The same places are in ActorGround.cs.
    private static readonly Dictionary<string, (double X, double Y)[]> Ends = new()
    {
        ["CoalMine"] = [(-108, 34), (84, 70)],
        ["IronMine"] = [(106, 20), (56, -92)],
        ["Steelworks"] = [(108, 34), (82, -44)],
        ["City"] = [(-108, 18), (106, -10), (6, 106), (44, -98)],
        ["Farm"] = [(-106, -8), (106, 32)],
        ["OwnFarm"] = [(-90, 16)]
    };
    // A bit short of the end, because the tracks fade out there. A kind without tracks has a road in front.
    public static IEnumerable<(double X, double Y)> Exits(string kind) =>
        (Ends.TryGetValue(kind, out var ends) ? ends : [(0, 100)]).Select(e => (e.X * 0.9, e.Y * 0.9));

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
