using System.Collections.Immutable;
using Transport.World;

namespace Transport.Simulation;

public readonly record struct BuildPoint(int X, int Y);
public readonly record struct Proposal(RailPose Start, RailPath? Path, bool Snapped, string? Error)
{
    public bool Valid => Error is null && Path is not null;
}

// Session-local construction on the Pine Crossing test map. Only open ends accept extensions.
public sealed class TrackBuilder
{
    public ImmutableArray<RailPath> Paths { get; private set; } = [];
    private const double Snap = 4;
    private static bool Inside(double x, double y) => Math.Abs(x) <= 140 && Math.Abs(y) <= 116;

    public (RailPose Pose, int Parent) Anchor(BuildPoint point)
    {
        RailPose best = new(point.X, point.Y, 0);
        int parent = -1;
        double limit = Snap;
        for (int i = 0; i < Paths.Length; i++)
        {
            var path = Paths[i];
            foreach (long at in new[] { 0L, path.LengthMm })
            {
                var p = path.PointAt(at);
                double distance = double.Hypot(p.X - point.X, p.Y - point.Y);
                if (distance > limit) continue;
                bool joined = false;
                for (int j = 0; j < Paths.Length; j++)
                    if (i != j && Paths[j].Within(p.X, p.Y, 0.001)) { joined = true; break; }
                if (joined) continue;
                best = at == 0 ? p with { Angle = p.Angle + Math.PI } : p;
                parent = i;
                limit = distance;
            }
        }
        return (best, parent);
    }

    public Proposal Preview(BuildPoint from, BuildPoint to)
    {
        var (start, parent) = Anchor(from);
        bool snapped = parent >= 0;
        Proposal Reject(string reason, RailPath? candidate = null) => new(start, candidate, snapped, reason);
        if (!Inside(start.X, start.Y) || !Inside(to.X, to.Y)) return Reject("Outside build area");
        double dx = to.X - start.X, dy = to.Y - start.Y;
        double chord = double.Hypot(dx, dy);
        if (chord < 8) return Reject("Minimum length 8 m");

        // For a circular arc the chord bisects the initial and final tangent angles.
        double heading = Math.Atan2(dy, dx);
        double turn = snapped ? 2 * Math.IEEERemainder(heading - start.Angle, Math.Tau) : 0;
        if (Math.Abs(turn) > Math.PI) return Reject("Extend away from the endpoint");
        double curvature = 2 * Math.Sin(turn / 2) / chord;
        double length = Math.Abs(curvature) < 1e-12 ? chord : turn / curvature;
        long mm = (long)Math.Round(length * 1000);
        if (Math.Abs(curvature) * mm / 1000 > Math.PI) mm--;
        var origin = snapped ? start : start with { Angle = heading };
        var path = new RailPath(origin, (mm, curvature));
        if (Math.Abs(curvature) > 1d / 30) return Reject("Minimum radius 30 m", path);

        // A 0.5 m sample step plus 0.25 m clearance margin covers gaps between probes.
        for (long d = 0; ; d = Math.Min(mm, d + 500))
        {
            var p = path.PointAt(d);
            if (!Inside(p.X, p.Y)) return Reject("Outside build area", path);
            if (PineCrossing.Line.Within(p.X, p.Y, 11.25))
                return Reject("Keep clear of the shuttle line", path);
            for (int i = 0; i < Paths.Length; i++)
            {
                if (i == parent && d < 7000) continue;
                if (Paths[i].Within(p.X, p.Y, 6.25)) return Reject("Track overlap", path);
            }
            if (d == mm) break;
        }
        return new(origin, path, snapped, null);
    }

    public bool Place(BuildPoint from, BuildPoint to)
    {
        var proposal = Preview(from, to);
        if (!proposal.Valid) return false;
        Paths = Paths.Add(proposal.Path!);
        return true;
    }

    public bool Undo()
    {
        if (Paths.IsEmpty) return false;
        Paths = Paths.RemoveAt(Paths.Length - 1);
        return true;
    }
}
