using Transport.World;

namespace Transport.Simulation;

public sealed partial class TrackBuilder
{
    // Scale a tangent S bend. The original template projects 30 m from a 32.175 m arc.
    private const double ArcRatio = 32175d / 30000;
    private static readonly double BendAngle = SolveAngle(ArcRatio);
    private long MinimumBendM => (long)Math.Ceiling(Math.Max(Rules.MinRadius * Math.Sin(BendAngle),
            Rules.TrackSpacing / Math.Tan(BendAngle / 2)) + 0.001);
    public long MinimumLoopMm => Rules.RefugeMm + (4 * MinimumBendM + 2L * Rules.EndMargin) * 1000;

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

    public Proposal PreviewLoop(BuildPoint point) => PlanLoop(point, out _, out _);

    // Centres the loop on the chosen point, or as near to it as the straight allows.
    private Proposal PlanLoop(BuildPoint point, out TrackLink entryLink, out TrackLink exitLink)
    {
        entryLink = exitLink = default;
        Proposal Reject(string message) => new(new(point.X, point.Y, 0), null, false, message);
        if (FindSwitch(point, point.X, point.Y) is not { } hit || network.Segment(hit.Link.Track).Path.LengthMm < MinimumLoopMm)
            return Reject($"Need a straight of {MinimumLoopMm / 1000d:g} m for this train and track profile");
        var host = network.Segment(hit.Link.Track).Path;
        long margin = 1000L * Rules.EndMargin;
        long room = (host.LengthMm - Rules.RefugeMm - 2 * margin) / 4;
        long projected = Math.Min(room, 1000L * Math.Max(MinimumBendM, Rules.PreferredBend));
        long bend = (long)Math.Round(projected * ArcRatio);
        long half = 2 * projected + Rules.RefugeMm / 2;
        long middle = Math.Clamp(hit.Link.AtMm, margin + half, Math.Max(margin + half, host.LengthMm - margin - half));
        long entry = middle - half;
        var start = host.PointAt(entry);
        var (sin, cos) = Math.SinCos(start.Angle);
        double lateral = (point.Y - start.Y) * cos - (point.X - start.X) * sin;
        double angle = SolveAngle((double)bend / projected);
        double k = (lateral < -0.001 ? -1 : 1) * angle * 1000 / bend;
        var path = new RailPath(start, (bend, k), (bend, -k), (Rules.RefugeMm, 0),
            (bend, -k), (bend, k));
        entryLink = new(hit.Link.Track, entry, true, 2 * bend, 2 * projected);
        exitLink = new(hit.Link.Track, middle + half, false, 2 * bend, 2 * projected);
        if (Math.Abs(k) > 1d / Rules.MinRadius) return Reject("Loop exceeds the track curvature limit");
        return Check(path, entryLink, exitLink);
    }

    public bool PlaceLoop(BuildPoint point)
    {
        var proposal = PlanLoop(point, out var entry, out var exit);
        if (!proposal.Valid) return false;
        Lay(proposal.Path!, entry, exit);
        return true;
    }
}
