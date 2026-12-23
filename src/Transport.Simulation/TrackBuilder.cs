using System.Collections.Immutable;
using Transport.World;

namespace Transport.Simulation;

public readonly record struct BuildPoint(int X, int Y);
public readonly record struct Proposal(RailPose Start, RailPath? Path, bool Snapped, string? Error)
{
    public bool Valid => Error is null && Path is not null;
}

// Construction in world coordinates. Turnouts attach to interiors of straight spans.
public sealed partial class TrackBuilder
{
    public ImmutableArray<RailPath> Paths { get; private set; } = [];
    // Each placement extends one open end. Chain IDs are indices of the first segment.
    private readonly List<(int Chain, bool Reverse)> links = [];
    public FreightShuttle? Active { get; private set; }
    public RailScenario Rules { get; }
    public RailTraffic Traffic { get; }
    private readonly RailPath? protectedLine;
    public TrackBuilder(RailScenario? scenario = null)
    {
        Rules = (scenario ?? new RailScenario()).Validate();
        protectedLine = Rules.TimberLine ? PineCrossing.Line : null;
        Traffic = new(this);
    }
    private int protectedCount;
    public bool UndoBlocked => protectedCount > 0 && Paths.Length == protectedCount ||
        !Paths.IsEmpty && InService(Paths.Length - 1);

    public long DispatchedAtMs { get; private set; }
    public bool Dispatch(long tickMs = 0) => StartService(tickMs);
    private int pairDelayMs;

    private bool StartService(long tickMs, RailPath? opposing = null, int blueDelayMs = 0)
    {
        ArgumentOutOfRangeException.ThrowIfNegative(tickMs);
        if (Active != null || !Traffic.IsEmpty || LatestLengthMm < Rules.MinimumRouteMm) return false;
        protectedCount = Paths.Length;
        Run(SelectedRoute!, opposing, tickMs, blueDelayMs);
        return true;
    }

    private void Run(RailPath line, RailPath? opposing, long tickMs, int blueDelayMs)
    {
        var control = opposing == null ? null : new LoopInterlocking(line, opposing, blueDelayMs, Rules);
        DispatchedAtMs = tickMs;
        pairDelayMs = blueDelayMs;
        Active = FreightShuttle.OnBuiltLine(line, tickMs, Rules, control);
        Opposing = opposing == null ? null : FreightShuttle.OnBuiltLine(opposing, tickMs, Rules, control, blue: true);
    }

    public void Recall()
    {
        Active = null;
        Opposing = null;
        DispatchedAtMs = 0;
        pairDelayMs = 0;
        protectedCount = 0;
    }

    private bool Inside(double x, double y) =>
        (Rules.Width is int w ? Math.Abs(x) <= w / 2d : x is >= int.MinValue and <= int.MaxValue) &&
        (Rules.Height is int h ? Math.Abs(y) <= h / 2d : y is >= int.MinValue and <= int.MaxValue);

    public (RailPose Pose, int Parent) Anchor(BuildPoint point)
    {
        RailPose best = new(point.X, point.Y, 0);
        int parent = -1;
        double limit = Rules.Snap;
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
                return new(start, null, false, $"Start on a straight, {Rules.MinTrack} m from either end");
            parent = join.Host;
            start = Paths[parent].PointAt(join.OffsetMm);
            if (join.Backward) start = start with { Angle = start.Angle + Math.PI };
        }
        bool snapped = parent >= 0;
        Proposal Reject(string reason, RailPath? candidate = null) => new(start, candidate, snapped, reason);
        if (snapped && InService(parent)) return Reject("Recall the trains on this line first");
        if (!Inside(start.X, start.Y) || !Inside(to.X, to.Y)) return Reject("Outside build area");
        double dx = to.X - start.X, dy = to.Y - start.Y;
        double chord = double.Hypot(dx, dy);
        if (chord < Rules.MinTrack) return Reject($"Minimum length {Rules.MinTrack} m");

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
        if (Math.Abs(curvature) > 1d / Rules.MinRadius) return Reject($"Minimum radius {Rules.MinRadius} m", path);

        long lead = Rules.JunctionLead * 1000L;
        if (turnout && (mm < lead || curvature == 0 ||
            Math.Abs((1 - Math.Cos(Rules.JunctionLead * curvature)) / curvature) < Rules.TrackSpacing))
            return Reject($"Curve farther from the straight within {Rules.JunctionLead} m", path);

        return ValidatePath(path, parent, turnout ? lead : (Rules.Clearance + 1L) * 1000);
    }

    private Proposal ValidatePath(RailPath path, int parent, long sharedStart, long sharedEnd = 0)
    {
        long mm = path.LengthMm;
        var origin = path.PointAt(0);
        bool snapped = parent >= 0;
        var end = path.PointAt(mm);
        bool straightInside = path.Spans.Length == 1 && path.Spans[0].Curvature == 0 &&
            Inside(origin.X, origin.Y) && Inside(end.X, end.Y);

        // Arc length bounds displacement. Skip a whole interval only if every point is safe.
        // Retain the original half-metre probe grid and endpoint near possible conflicts.
        string? Check(long first, long last)
        {
            long mid = (first + last) / 2;
            var centre = path.PointAt(Math.Min(mm, mid * 500));
            double reach = (last - mid) * 0.5;
            bool safe = straightInside || (Inside(centre.X - reach, centre.Y - reach) &&
                Inside(centre.X + reach, centre.Y + reach));
            if (safe && protectedLine?.Within(centre.X, centre.Y, Rules.TimberClearance + 0.25 + reach) == true)
                safe = false;
            for (int i = 0; safe && i < Paths.Length; i++)
                safe = !Paths[i].Within(centre.X, centre.Y, Rules.TrackSpacing + reach);
            if (safe) return null;
            if (last - first > 32) return Check(first, mid) ?? Check(mid + 1, last);

            for (long index = first; index <= last; index++)
            {
                long d = Math.Min(mm, index * 500);
                var p = path.PointAt(d);
                if (!Inside(p.X, p.Y)) return "Outside build area";
                if (protectedLine?.Within(p.X, p.Y, Rules.TimberClearance + 0.25) == true)
                    return "Keep clear of the shuttle line";
                for (int i = 0; i < Paths.Length; i++)
                {
                    if (i == parent && (d < sharedStart || mm - d < sharedEnd)) continue;
                    if (Paths[i].Within(p.X, p.Y, Rules.TrackSpacing)) return "Track overlap";
                }
            }
            return null;
        }
        return new(origin, path, snapped, Check(0, (mm + 499) / 500));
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
