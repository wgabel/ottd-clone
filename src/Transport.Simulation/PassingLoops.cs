using Transport.World;

namespace Transport.Simulation;

public sealed partial class TrackBuilder
{
    private const long LoopHalfMm = 105000, BendMm = 32175;
    public const int MinimumLoopMetres = 240;
    private static readonly double BendCurvature = SolveCurvature();
    public FreightShuttle? Opposing { get; private set; }
    public bool IsLoop => IsBranch && junctions[roots[RouteNumber - 1]].RejoinMm.HasValue;

    // Each arc advances exactly 30 m along the main line with an integer arc length.
    // Two opposed arcs shift the parallel straight about 20 m sideways.
    private static double SolveCurvature()
    {
        double low = 0, high = 1;
        for (int i = 0; i < 55; i++)
        {
            double angle = (low + high) / 2;
            if (BendMm * Math.Sin(angle) / angle > 30000) low = angle;
            else high = angle;
        }
        return high * 1000 / BendMm;
    }

    public Proposal PreviewLoop(BuildPoint point) => PlanLoop(point, out _);

    private Proposal PlanLoop(BuildPoint point, out Junction junction)
    {
        junction = default;
        Proposal Reject(string message) => new(new(point.X, point.Y, 0), null, false, message);
        if (Active != null) return Reject("Recall the train with T first");
        if (FindJunction(point, point) is not { } hit || Paths[hit.Host].LengthMm < MinimumLoopMetres * 1000)
            return Reject($"Hover over a straight segment at least {MinimumLoopMetres} m long");
        var host = Paths[hit.Host];
        long middle = host.LengthMm / 2;
        long entry = middle - LoopHalfMm;
        var start = host.PointAt(entry);
        var (sin, cos) = Math.SinCos(start.Angle);
        double lateral = (point.Y - start.Y) * cos - (point.X - start.X) * sin;
        double k = lateral < -0.001 ? -BendCurvature : BendCurvature;
        var path = new RailPath(start, (BendMm, k), (BendMm, -k), (90000, 0),
            (BendMm, -k), (BendMm, k));
        junction = new(hit.Host, entry, false, middle + LoopHalfMm);
        if (junctions.Values.Any(j => j.Host == hit.Host && j.RejoinMm.HasValue))
            return Reject("This straight already has a loop");
        return ValidatePath(path, hit.Host, 30000, 30000);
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
        var control = new LoopInterlocking(SelectedRoute!, main, blueDelayMs);
        if (!StartService(tickMs, control)) return false;
        Opposing = FreightShuttle.OnBuiltLine(main, tickMs, control, blue: true);
        return true;
    }
}
