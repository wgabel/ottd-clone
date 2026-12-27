namespace Transport.World;

// The dirt tracks around the middle of each kind of place, in metres from it before the place is turned. Clients paint them and
// buildings leave them open. Old roads begin where they end.
public static class DirtTracks
{
    public const double HalfWidth = 3;
    // The paint of a dirt track gets thinner from here on, in metres from the middle of the place. A road takes over here.
    public const double End = 88;

    private static readonly Dictionary<string, (double X, double Y)[][]> Lines = new()
    {
        ["CoalMine"] = [[(-108, 34), (-78, 40), (-44, 27), (-34, 22), (-20, 18), (-4, 18), (8, 9), (22, 5)], [(8, 9), (24, 24), (34, 36), (52, 58), (84, 70)]],
        ["IronMine"] = [[(106, 20), (74, 38), (42, 26), (26, 21), (10, 16), (-4, 14), (-12, 16)], [(10, 16), (18, 0), (18, -18), (30, -36), (34, -66), (56, -92)]],
        ["Steelworks"] = [[(108, 34), (74, 18), (44, 25), (28, 23), (12, 22)], [(12, 22), (4, 10), (12, -2), (34, -4), (60, -12), (82, -44)]],
        ["City"] = [[(-108, 18), (-74, -8), (-42, -2), (-20, -3), (0, -6), (18, -9), (38, -4), (66, 6), (106, -10)], [(0, -6), (4, 10), (0, 26), (6, 44), (-8, 74), (6, 106)], [(18, -9), (30, -34), (24, -64), (44, -98)]],
        ["Farm"] = [[(-106, -8), (-74, -12), (-42, -10), (-28, 0), (-8, 1), (10, 1), (28, -1), (44, 10), (74, 12), (106, 32)]],
        ["OwnFarm"] = [[(-90, 16), (-60, 2), (-40, -4), (-20, -1), (0, -1), (14, -2)]],
        ["ScrapPile"] = [[(-106, 24), (-76, 40), (-40, 24), (-18, 10), (0, 2), (18, -8), (40, -20), (72, -34), (104, -30)]],
        ["Wreck"] = [[(92, -40), (60, -34), (40, -26), (22, -20), (6, -18), (-10, -18)]],
        ["Stockpile"] = [[(-106, -20), (-76, -8), (-48, -9), (-28, -9), (-6, -9), (16, -9), (40, -4), (72, 12), (106, 8)]]
    };

    // By the name of the kind, because this project does not know the simulation.
    public static IReadOnlyList<(double X, double Y)[]> Of(string kind) => Lines.TryGetValue(kind, out var lines) ? lines : [];

    // How far a place is turned, in radians.
    public static double Turn(int id) => -0.24 + 0.4 * Math.Sin(id * 2.4);

    // Where the tracks of a place end, looking away from it. Tracks that stop earlier lead nowhere.
    public static IEnumerable<RailPose> Ends(string kind, int id, int x, int y)
    {
        double turn = Turn(id);
        var (sin, cos) = Math.SinCos(turn);
        foreach (var line in Of(kind))
            foreach (var points in new[] { line, [.. line.Reverse()] })
            {
                if (double.Hypot(points[^1].X, points[^1].Y) <= End) continue;
                // Clients draw a smooth curve through the points, so its last stretch is followed here.
                var (p, q, r) = (points[^3], points[^2], points[^1]);
                const int steps = 64;
                for (int i = 1; i <= steps; i++)
                {
                    var (from, to) = (Smooth(p, q, r, (i - 1d) / steps), Smooth(p, q, r, (double)i / steps));
                    if (double.Hypot(to.X, to.Y) < End) continue;
                    yield return new(Math.Round(x + to.X * cos + to.Y * sin, 3), Math.Round(y + to.Y * cos - to.X * sin, 3), Math.Atan2(to.Y - from.Y, to.X - from.X) - turn);
                    break;
                }
            }
    }

    // The last stretch of a curve through three points, from the second to the third.
    private static (double X, double Y) Smooth((double X, double Y) p, (double X, double Y) q, (double X, double Y) r, double t)
    {
        double At(double a, double b, double c) => b + 0.5 * t * (c - a + t * (2 * a - 5 * b + 3 * c + t * (3 * b - a - 2 * c)));
        return (At(p.X, q.X, r.X), At(p.Y, q.Y, r.Y));
    }
}
