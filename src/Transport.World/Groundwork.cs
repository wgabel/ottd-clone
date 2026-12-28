using System.Collections.Immutable;
using System.Text.Json.Serialization;

namespace Transport.World;

public readonly record struct GroundPoint(int X, int Y, int HeightMm);

// Land that was made level when the world was created: the ground below a place around one point, or a pass along a line.
// It belongs to the natural land. Its ground is level within Radius metres of the line, climbs evenly from point to point, and
// eases into the land around it. Its outline and its slopes are uneven, so that it looks like any other land. Nothing changes
// farther than Reach metres away. Water always stays where it is.
public sealed record Groundwork(ImmutableArray<GroundPoint> Line, int Radius, int Reach)
{
    // How much farther than its radius a work can be level, how steep its sides become, and the metres in which they begin.
    private const double Wider = 0.45, Side = 0.4, Ease = 14;
    // Metres in which bare rock turns into earth at the edge.
    private const double Seam = 16;

    [JsonIgnore] public int Left => Line.Min(p => p.X) - Reach;
    [JsonIgnore] public int Right => Line.Max(p => p.X) + Reach;
    [JsonIgnore] public int Bottom => Line.Min(p => p.Y) - Reach;
    [JsonIgnore] public int Top => Line.Max(p => p.Y) + Reach;

    // Beyond this many metres from the line nothing is quite level any more.
    [JsonIgnore] public double Level => Radius * (1 + Wider) + 8;

    // How far a work has to reach if it moves the land by so many metres at most.
    public static int ReachFor(int radius, double most) => (int)Math.Ceiling(Math.Min(400, radius * (1 + Wider) + Ease + 25 + 4.5 * most));

    // The distance to the line and the height there in metres.
    public (double Away, double Height) From(double x, double y)
    {
        var (best, height) = (double.MaxValue, 0d);
        for (int i = 0; i < Line.Length; i++)
        {
            var (a, b) = (Line[i], Line[Math.Min(i + 1, Line.Length - 1)]);
            double dx = b.X - a.X, dy = b.Y - a.Y, length = dx * dx + dy * dy;
            double t = length == 0 ? 0 : Math.Clamp(((x - a.X) * dx + (y - a.Y) * dy) / length, 0, 1);
            double u = a.X + dx * t - x, v = a.Y + dy * t - y, away = u * u + v * v;
            if (away < best) (best, height) = (away, (a.HeightMm + (b.HeightMm - a.HeightMm) * t) / 1000);
        }
        return (Math.Sqrt(best), height);
    }

    // Large bays and small ones, from 0 to 1.
    private double Edge(uint key, double x, double y) => Radius * (1 + Wider * Math.Clamp(0.5 + Noise.Smooth(key, x / 60, y / 60) + 0.5 * Noise.Smooth(key ^ 1, x / 23, y / 23), 0, 1));

    // The height of a place whose height was so many metres before.
    internal double Apply(uint key, double x, double y, double height)
    {
        var (away, level) = From(x, y);
        if (away >= Reach) return height;
        double beyond = Math.Max(0, away - Edge(key, x, y)), moved = level;
        if (beyond > 0)
        {
            // The land may differ more and more from the level ground. It comes close to that limit without a sharp edge.
            double steep = Side * (1 + 0.6 * Noise.Smooth(key ^ 2, x / 45, y / 45)), room = steep * beyond * beyond / (beyond + Ease), over = (height - level) / Math.Max(room, 1e-6);
            moved = level + (height - level) / Math.Sqrt(Math.Sqrt(1 + over * over * over * over));
        }
        double much = Math.Clamp((Reach - away) / (Reach * 0.25), 0, 1);
        return height + (moved - height) * much * much * (3 - 2 * much);
    }

    // Level ground is earth, also where rock was. Slopes that were cut stay as bare as they are steep.
    internal double Bare(uint key, double x, double y, double bare)
    {
        double beyond = From(x, y).Away - Edge(key, x, y);
        return beyond >= Seam ? bare : Math.Min(bare, 0.4 + Math.Max(0, beyond) / Seam * Math.Max(0, bare - 0.4));
    }
}
