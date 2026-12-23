using System.Collections.Immutable;
using Transport.World;

namespace Transport.Simulation;

public readonly record struct BuildPoint(int X, int Y);
public readonly record struct Proposal(RailPose Start, RailPath? Path, bool Snapped, string? Error)
{
    public bool Valid => Error is null && Path is not null;
}

// Session-local construction on the Pine Crossing test map. Turnouts attach to interiors of straight spans.
public sealed partial class TrackBuilder
{
    public ImmutableArray<RailPath> Paths { get; private set; } = [];
    // Each placement extends one open end. Chain IDs are indices of the first segment.
    private readonly List<(int Chain, bool Reverse)> links = [];
    public FreightShuttle? Active { get; private set; }
    public const int MinimumRouteMetres = 75;
    private int protectedCount;
    public bool UndoBlocked => protectedCount > 0 && Paths.Length == protectedCount;

    public long DispatchedAtMs { get; private set; }
    public bool Dispatch(long tickMs = 0) => StartService(tickMs, null);

    private bool StartService(long tickMs, LoopInterlocking? control)
    {
        ArgumentOutOfRangeException.ThrowIfNegative(tickMs);
        if (Active != null || LatestLengthMm < MinimumRouteMetres * 1000) return false;
        DispatchedAtMs = tickMs;
        Active = FreightShuttle.OnBuiltLine(SelectedRoute!, tickMs, control);
        protectedCount = Paths.Length;
        return true;
    }

    public void Recall()
    {
        Active = null;
        Opposing = null;
        DispatchedAtMs = 0;
        protectedCount = 0;
    }

    private const double Snap = 4;
    private static bool Inside(double x, double y) => Math.Abs(x) <= PineCrossing.HalfWidth && Math.Abs(y) <= PineCrossing.HalfHeight;

    public (RailPose Pose, int Parent) Anchor(BuildPoint point)
    {
        RailPose best = new(point.X, point.Y, 0);
        int parent = -1;
        double limit = Snap;
        for (int i = 0; i < Paths.Length; i++)
        {
            if (junctions.TryGetValue(i, out var join) && join.RejoinMm.HasValue) continue;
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

    public Proposal Preview(BuildPoint from, BuildPoint to, bool turnout = false)
    {
        var (start, parent) = Anchor(from);
        if (turnout)
        {
            if (Active != null) return new(start, null, false, "Recall the train before adding a turnout");
            if (FindJunction(from, to) is not { } join)
                return new(start, null, false, "Start on a straight, 8 m from either end");
            parent = join.Host;
            start = Paths[parent].PointAt(join.OffsetMm);
            if (join.Backward) start = start with { Angle = start.Angle + Math.PI };
        }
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

        // Shared clearance is allowed only in the first 30 m of a diverging turnout.
        if (turnout && (mm < 30000 || curvature == 0 || Math.Abs((1 - Math.Cos(30 * curvature)) / curvature) < 6.25))
            return Reject("Curve farther away from the straight within 30 m", path);

        return ValidatePath(path, parent, turnout ? 30000 : 7000);
    }

    private Proposal ValidatePath(RailPath path, int parent, long sharedStart, long sharedEnd = 0)
    {
        long mm = path.LengthMm;
        var origin = path.PointAt(0);
        bool snapped = parent >= 0;
        Proposal Reject(string reason, RailPath candidate) => new(origin, candidate, snapped, reason);
        // A 0.5 m sample step plus 0.25 m clearance margin covers gaps between probes.
        for (long d = 0; ; d = Math.Min(mm, d + 500))
        {
            var p = path.PointAt(d);
            if (!Inside(p.X, p.Y)) return Reject("Outside build area", path);
            if (PineCrossing.Line.Within(p.X, p.Y, 11.25))
                return Reject("Keep clear of the shuttle line", path);
            for (int i = 0; i < Paths.Length; i++)
            {
                if (i == parent && (d < sharedStart || mm - d < sharedEnd)) continue;
                if (Paths[i].Within(p.X, p.Y, 6.25)) return Reject("Track overlap", path);
            }
            if (d == mm) break;
        }
        return new(origin, path, snapped, null);
    }

    public bool Place(BuildPoint from, BuildPoint to, bool turnout = false)
    {
        var proposal = Preview(from, to, turnout);
        if (!proposal.Valid) return false;
        var (_, parent) = Anchor(from);
        if (parent < 0 || turnout)
        {
            if (turnout) junctions.Add(Paths.Length, FindJunction(from, to)!.Value);
            roots.Add(Paths.Length);
            links.Add((Paths.Length, false));
        }
        else
        {
            var tip = Paths[parent].PointAt(0);
            bool atStart = tip.X == proposal.Start.X && tip.Y == proposal.Start.Y;
            links.Add((links[parent].Chain, links[parent].Reverse ^ atStart));
        }
        Paths = Paths.Add(proposal.Path!);
        SelectRoute(links.Count == 0 ? -1 : links[^1].Chain);
        return true;
    }

    public bool Undo()
    {
        if (Paths.IsEmpty || UndoBlocked) return false;
        if (links[^1].Chain == Paths.Length - 1)
        {
            junctions.Remove(Paths.Length - 1);
            roots.RemoveAt(roots.Count - 1);
        }
        links.RemoveAt(links.Count - 1);
        Paths = Paths.RemoveAt(Paths.Length - 1);
        SelectRoute(links.Count == 0 ? -1 : links[^1].Chain);
        return true;
    }
}
