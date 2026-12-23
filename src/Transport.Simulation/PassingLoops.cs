using Transport.World;

namespace Transport.Simulation;

public sealed partial class TrackBuilder
{
    // Scale a tangent S bend. The original template projects 30 m from a 32.175 m arc.
    private const double ArcRatio = 32175d / 30000;
    private static readonly double BendAngle = SolveAngle(ArcRatio);
    private long MinimumBendM => Rules.FixedLoop ? Rules.PreferredBend :
        (long)Math.Ceiling(Math.Max(Rules.MinRadius * Math.Sin(BendAngle),
            Rules.TrackSpacing / Math.Tan(BendAngle / 2)) + 0.001);
    public long MinimumLoopMm => Rules.RefugeMm + (4 * MinimumBendM + 2L * Rules.EndMargin) * 1000;
    public FreightShuttle? Opposing { get; private set; }
    public bool IsLoop => IsBranch && junctions[roots[RouteNumber - 1]].RejoinMm.HasValue;

    private static double SolveAngle(double ratio)
    {
        double low = 0, high = 1;
        for (int i = 0; i < 55; i++)
        {
            double angle = (low + high) / 2;
            if (ratio * Math.Sin(angle) / angle > 1) low = angle;
            else high = angle;
        }
        return high;
    }

    public Proposal PreviewLoop(BuildPoint point) => PlanLoop(point, out _);

    private Proposal PlanLoop(BuildPoint point, out Junction junction)
    {
        junction = default;
        Proposal Reject(string message) => new(new(point.X, point.Y, 0), null, false, message);
        if (Active != null) return Reject("Recall the train with T first");
        if (FindJunction(point, point) is not { } hit || Paths[hit.Host].LengthMm < MinimumLoopMm)
            return Reject($"Need a straight of {MinimumLoopMm / 1000d:g} m for this train and track profile");
        if (InService(hit.Host)) return Reject("Recall the trains on this line first");
        var host = Paths[hit.Host];
        long middle = host.LengthMm / 2;
        long room = (host.LengthMm - Rules.RefugeMm - 2000L * Rules.EndMargin) / 4;
        long projected = Math.Min(room, 1000L * Math.Max(MinimumBendM, Rules.PreferredBend));
        long bend = (long)Math.Round(projected * ArcRatio);
        long half = 2 * projected + Rules.RefugeMm / 2;
        long entry = middle - half;
        var start = host.PointAt(entry);
        var (sin, cos) = Math.SinCos(start.Angle);
        double lateral = (point.Y - start.Y) * cos - (point.X - start.X) * sin;
        double angle = SolveAngle((double)bend / projected);
        double k = (lateral < -0.001 ? -1 : 1) * angle * 1000 / bend;
        var path = new RailPath(start, (bend, k), (bend, -k), (Rules.RefugeMm, 0),
            (bend, -k), (bend, k));
        junction = new(hit.Host, entry, false, middle + half);
        if (junctions.Values.Any(j => j.Host == hit.Host && j.RejoinMm.HasValue))
            return Reject("This straight already has a loop");
        if (Math.Abs(k) > 1d / Rules.MinRadius) return Reject("Loop exceeds the track curvature limit");
        return ValidatePath(path, hit.Host, bend, bend);
    }

    public bool PlaceLoop(BuildPoint point)
    {
        var proposal = PlanLoop(point, out var junction);
        if (!proposal.Valid) return false;
        int root = Paths.Length;
        junctions.Add(root, junction);
        roots.Add(root);
        links.Add((root, false));
        Paths = Paths.Add(proposal.Path!);
        SelectRoute(root);
        return true;
    }

    // Only a centred loop on an isolated straight guarantees a symmetric meet.
    // The two single-track approaches exchange owners only after both trains reach the refuge.
    public bool CanDispatchPair => IsLoop && Active == null &&
        links.Count(link => link.Chain == links[junctions[roots[RouteNumber - 1]].Host].Chain) == 1;

    public bool DispatchPair(long tickMs = 0, int blueDelayMs = 0)
    {
        if (blueDelayMs < 0 || !CanDispatchPair) return false;
        var main = Paths[junctions[roots[RouteNumber - 1]].Host];
        var control = new LoopInterlocking(SelectedRoute!, main, blueDelayMs, Rules);
        if (!StartService(tickMs, control)) return false;
        Opposing = FreightShuttle.OnBuiltLine(main, tickMs, Rules, control, blue: true);
        return true;
    }
}
