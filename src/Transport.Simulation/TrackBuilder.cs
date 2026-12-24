using System.Collections.Immutable;
using Transport.World;

namespace Transport.Simulation;

public readonly record struct BuildPoint(int X, int Y);
public readonly record struct Proposal(RailPose Start, RailPath? Path, bool Snapped, string? Error)
{
    public bool Valid => Error is null && Path is not null;
}

// Construction in world coordinates. Both ends of new track can join an open end or merge into a straight, so separate
// lines grow into one network. Trains only protect the track that they stand on or have reserved.
public sealed partial class TrackBuilder
{
    // Where one end of new track attaches. Pose points away from the existing track.
    private readonly record struct Attachment(RailPose Pose, TrackLink Link);

    public ImmutableArray<TrackSegment> Segments { get; private set; } = [];
    public ImmutableArray<RailPath> Paths { get; private set; } = [];
    public RailScenario Rules { get; }
    public RailTraffic Traffic { get; }
    private RailNetwork network = RailNetwork.Empty;
    private int lastTrack;

    public TrackBuilder(RailScenario? scenario = null)
    {
        Rules = (scenario ?? new RailScenario()).Validate();
        Traffic = new(Rules);
    }

    // Lays the railway of the Pine Crossing world as ordinary track, one segment per span.
    public void LayPineCrossing()
    {
        if (!Segments.IsEmpty) throw new InvalidOperationException("Lay Pine Crossing in an empty world.");
        foreach (var span in PineCrossing.Line.Spans)
            Lay(new RailPath(span.Start, (span.LengthMm, span.Curvature)),
                Segments.IsEmpty ? null : new TrackLink(lastTrack, Segments[^1].Path.LengthMm, true, 0, 0), null);
    }

    private void Lay(RailPath path, TrackLink? start, TrackLink? end)
    {
        Commit(Segments.Add(new(checked(++lastTrack), path, start, end)));
        SelectThrough(lastTrack);
    }

    private void Commit(ImmutableArray<TrackSegment> segments)
    {
        Segments = segments;
        Paths = [.. segments.Select(s => s.Path)];
        network = new(segments, Rules);
        routes = null;
        Traffic.Use(network);
    }

    private bool Inside(double x, double y) =>
        (Rules.Width is int w ? Math.Abs(x) <= w / 2d : x is >= int.MinValue and <= int.MaxValue) &&
        (Rules.Height is int h ? Math.Abs(y) <= h / 2d : y is >= int.MinValue and <= int.MaxValue);

    // The nearest open end within reach.
    private Attachment? FindEnd(BuildPoint point)
    {
        Attachment? best = null;
        double limit = Rules.Snap;
        foreach (var end in network.OpenEnds)
        {
            var path = network.Segment(end.Track).Path;
            var p = path.PointAt(end.AtEnd ? path.LengthMm : 0);
            double distance = double.Hypot(p.X - point.X, p.Y - point.Y);
            if (distance > limit || best != null && distance == limit) continue;
            best = new(end.AtEnd ? p : p with { Angle = p.Angle + Math.PI }, new(end.Track, end.AtEnd ? path.LengthMm : 0, end.AtEnd, 0, 0));
            limit = distance;
        }
        return best;
    }

    // The nearest point on a straight where a switch towards the target fits.
    private Attachment? FindSwitch(BuildPoint point, double targetX, double targetY)
    {
        Attachment? best = null;
        double limit = Rules.Snap;
        foreach (var segment in Segments)
        {
            var span = segment.Path.Spans[0];
            if (segment.Path.Spans.Length > 1 || span.Curvature != 0) continue;
            var (sin, cos) = Math.SinCos(span.Start.Angle);
            long mm = (long)Math.Round(1000 * ((point.X - span.Start.X) * cos + (point.Y - span.Start.Y) * sin));
            if (mm < Rules.MinTrack * 1000L || mm > span.LengthMm - Rules.MinTrack * 1000L) continue;
            var pose = span.At(mm);
            double distance = double.Hypot(point.X - pose.X, point.Y - pose.Y);
            if (distance > limit || best != null && distance == limit) continue;
            bool toEnd = (targetX - pose.X) * cos + (targetY - pose.Y) * sin >= 0;
            best = new(toEnd ? pose : pose with { Angle = pose.Angle + Math.PI },
                new(segment.Id, mm, toEnd, Rules.JunctionLead * 1000L, (Rules.JunctionLead + Rules.Clearance) * 1000L));
            limit = distance;
        }
        return best;
    }

    // Where new track would start, and whether it would join an open end.
    public (RailPose Pose, bool Snapped) Anchor(BuildPoint point) =>
        FindEnd(point) is { } end ? (end.Pose, true) : (new(point.X, point.Y, 0), false);

    // The track under a point, or null.
    public int? TrackAt(BuildPoint point) => Segments.FirstOrDefault(s => s.Path.Within(point.X, point.Y, 3))?.Id;

    public RailPose? TurnoutAnchor(BuildPoint point) => FindSwitch(point, point.X, point.Y)?.Pose;

    public Proposal Preview(BuildPoint from, BuildPoint to, bool turnout = false) => Plan(from, to, turnout, out _, out _);

    private Proposal Plan(BuildPoint from, BuildPoint to, bool turnout, out TrackLink? startLink, out TrackLink? endLink)
    {
        var first = turnout ? FindSwitch(from, to.X, to.Y) : FindEnd(from);
        var start = first?.Pose ?? new(from.X, from.Y, 0);
        var last = FindEnd(to) is { } open && open.Link != first?.Link ? open : FindSwitch(to, start.X, start.Y);
        (startLink, endLink) = (first?.Link, last?.Link);
        Proposal Reject(string reason, RailPath? candidate = null) => new(start, candidate, first != null, reason);
        if (turnout && first == null) return Reject($"Start on a straight, {Rules.MinTrack} m from either end");
        var end = last?.Pose ?? new(to.X, to.Y, 0);
        if (!Inside(start.X, start.Y) || !Inside(end.X, end.Y)) return Reject("Outside build area");
        if (double.Hypot(end.X - start.X, end.Y - start.Y) < Rules.MinTrack) return Reject($"Minimum length {Rules.MinTrack} m");

        // Existing track fixes the direction at each end that joins it. One arc is enough unless both are fixed.
        RailPath? path = first == null && last == null ? Straight(start, end) :
            last == null ? Arc(start, end) : first == null ? Arc(end, start)?.Reversed() : TwoArcs(start, end);
        if (path == null) return Reject("Extend away from the endpoint");
        // Two directions that hardly fit together would need an enormous arc.
        if (path.LengthMm > 3000 * double.Hypot(end.X - start.X, end.Y - start.Y)) return Reject("These directions do not meet. Build a curve first");
        if (path.Spans.Any(s => Math.Abs(s.Curvature) > 1d / Rules.MinRadius)) return Reject($"Minimum radius {Rules.MinRadius} m", path);

        long used = 0;
        foreach (bool atEnd in new[] { false, true })
        {
            if ((atEnd ? last : first) is not { Link.IsSwitch: true } join) continue;
            if (MeasureSwitch(path, atEnd, join) is not { } link || (used += link.LeadMm) > path.LengthMm)
                return Reject("Curve farther from the straight", path);
            if (atEnd) endLink = link;
            else startLink = link;
        }
        return Check(path, startLink, endLink);
    }

    // Finds how far the tracks of a switch run too close together. A gentle curve needs a longer switch.
    // Null if the new track never gets clear of the straight.
    private TrackLink? MeasureSwitch(RailPath path, bool atEnd, Attachment join)
    {
        var (sin, cos) = Math.SinCos(join.Pose.Angle);
        for (long lead = Rules.JunctionLead * 1000L; lead <= path.LengthMm; lead += 1000)
        {
            var p = path.PointAt(atEnd ? path.LengthMm - lead : lead);
            double x = p.X - join.Pose.X, y = p.Y - join.Pose.Y;
            if (Math.Abs(y * cos - x * sin) >= Rules.TrackSpacing)
                return join.Link with { LeadMm = lead, HostLeadMm = (long)Math.Ceiling(Math.Max(0, x * cos + y * sin) + Rules.Clearance) * 1000 };
        }
        return null;
    }

    private static RailPath Straight(RailPose from, RailPose to) => new(
        new(from.X, from.Y, Math.Atan2(to.Y - from.Y, to.X - from.X)),
        ((long)Math.Round(double.Hypot(to.X - from.X, to.Y - from.Y) * 1000), 0));

    // For a circular arc the chord bisects the initial and final tangent angles. Null if the target lies behind.
    private static RailPath? Arc(RailPose from, RailPose to)
    {
        double dx = to.X - from.X, dy = to.Y - from.Y, chord = double.Hypot(dx, dy);
        double turn = 2 * Math.IEEERemainder(Math.Atan2(dy, dx) - from.Angle, Math.Tau);
        if (Math.Abs(turn) > Math.PI) return null;
        if (Math.Abs(turn) < 1e-9) turn = 0;
        double curvature = 2 * Math.Sin(turn / 2) / chord;
        long mm = (long)Math.Round((turn == 0 ? chord : turn / curvature) * 1000);
        if (Math.Abs(curvature) * mm / 1000 > Math.PI) mm--;
        return mm <= 0 ? null : new(from, (mm, curvature));
    }

    // Joins two fixed directions with two arcs that meet smoothly. Both control distances are equal, which keeps the
    // bends gentle. The pose at the far end points back out of the existing track.
    private static RailPath? TwoArcs(RailPose from, RailPose to)
    {
        var (sin0, cos0) = Math.SinCos(from.Angle);
        var (sin1, cos1) = Math.SinCos(to.Angle + Math.PI);
        double x = to.X - from.X, y = to.Y - from.Y, square = x * x + y * y;
        double ahead = x * (cos0 + cos1) + y * (sin0 + sin1), bend = 2 * (1 - cos0 * cos1 - sin0 * sin1);
        double d = bend < 1e-12 ? square / (2 * ahead) : (Math.Sqrt(ahead * ahead + bend * square) - ahead) / bend;
        if (!double.IsFinite(d) || d <= 0) return null;
        var middle = new RailPose((from.X + to.X + d * (cos0 - cos1)) / 2, (from.Y + to.Y + d * (sin0 - sin1)) / 2, 0);
        if (Arc(from, middle)?.Spans[0] is not { } one || Arc(one.At(one.LengthMm), to)?.Spans[0] is not { } two) return null;
        return one.Curvature == 0 && two.Curvature == 0 ? new(from, (one.LengthMm + two.LengthMm, 0)) :
            new(from, (one.LengthMm, one.Curvature), (two.LengthMm, two.Curvature));
    }

    // Tracks that lie within a short distance along the rails of a joined end. They may be close to the new track there.
    private HashSet<int> Neighbours(TrackLink? link, long shared)
    {
        var found = new HashSet<int>();
        if (link is not { } join) return found;
        found.Add(join.Track);
        if (join.IsSwitch) return found;
        // Follow joined ends only. Beyond a switch the usual spacing applies.
        var end = new TrackEnd(join.Track, join.AtMm > 0);
        for (long at = 0; (at += network.Segment(end.Track).Path.LengthMm) < shared;)
        {
            if (network.JoinedTo(end with { AtEnd = !end.AtEnd }) is not { } next || !found.Add(next.Track)) break;
            end = next;
        }
        return found;
    }

    private Proposal Check(RailPath path, TrackLink? start, TrackLink? end)
    {
        long mm = path.LengthMm, near = (Rules.Clearance + 1L) * 1000;
        long sharedStart = start is { IsSwitch: true } a ? a.LeadMm : near, sharedEnd = end is { IsSwitch: true } b ? b.LeadMm : near;
        var startTracks = Neighbours(start, sharedStart);
        var endTracks = Neighbours(end, sharedEnd);
        var origin = path.PointAt(0);
        var tip = path.PointAt(mm);
        bool straightInside = path.Spans.Length == 1 && path.Spans[0].Curvature == 0 &&
            Inside(origin.X, origin.Y) && Inside(tip.X, tip.Y);

        // Arc length bounds displacement. Skip a whole interval only if every point is safe.
        // Retain the original half-metre probe grid and endpoint near possible conflicts.
        string? Probe(long first, long last)
        {
            long mid = (first + last) / 2;
            var centre = path.PointAt(Math.Min(mm, mid * 500));
            double reach = (last - mid) * 0.5;
            bool safe = straightInside || (Inside(centre.X - reach, centre.Y - reach) &&
                Inside(centre.X + reach, centre.Y + reach));
            for (int i = 0; safe && i < Paths.Length; i++)
                safe = !Paths[i].Within(centre.X, centre.Y, Rules.TrackSpacing + reach);
            if (safe) return null;
            if (last - first > 32) return Probe(first, mid) ?? Probe(mid + 1, last);

            for (long index = first; index <= last; index++)
            {
                long d = Math.Min(mm, index * 500);
                var p = path.PointAt(d);
                if (!Inside(p.X, p.Y)) return "Outside build area";
                foreach (var segment in Segments)
                {
                    if (d < sharedStart && startTracks.Contains(segment.Id) || mm - d < sharedEnd && endTracks.Contains(segment.Id)) continue;
                    if (segment.Path.Within(p.X, p.Y, Rules.TrackSpacing)) return "Track overlap";
                }
            }
            return null;
        }
        return new(origin, path, start != null, Probe(0, (mm + 499) / 500) ?? InTheWay(start) ?? InTheWay(end));
    }

    // A switch cannot be put under a train or into track that a train has reserved.
    private string? InTheWay(TrackLink? link)
    {
        if (link is not { IsSwitch: true } join) return null;
        int train = Traffic.Occupant(join.Track, join.ToEnd ? join.AtMm : join.AtMm - join.HostLeadMm, join.ToEnd ? join.AtMm + join.HostLeadMm : join.AtMm);
        return train == 0 ? null : $"Train {train} is in the way. Stop it before it gets here, or let it pass.";
    }

    public bool Place(BuildPoint from, BuildPoint to, bool turnout = false)
    {
        var proposal = Plan(from, to, turnout, out var start, out var end);
        if (!proposal.Valid) return false;
        Lay(proposal.Path!, start, end);
        return true;
    }

    // Removes one track. Anything that was attached to it stays and gets an open end. Returns an explanation on failure.
    public string? Remove(int track)
    {
        if (!network.Has(track)) return "Unknown track. See track list for numbers.";
        if (Traffic.Occupant(track, 0, long.MaxValue) is var train && train != 0)
            return $"Train {train} is on this track or has reserved it. Stop it elsewhere or remove it first.";
        ImmutableArray<TrackSegment> left = [.. Segments.Where(s => s.Id != track).Select(s => s with
        {
            Start = s.Start?.Track == track ? null : s.Start,
            End = s.End?.Track == track ? null : s.End
        })];
        if (Traffic.Conflict(new(left, Rules)) is { } conflict) return conflict;
        Commit(left);
        SelectThrough(Segments.IsEmpty ? 0 : Segments[^1].Id);
        return null;
    }

    // Removes the newest track that is still there.
    public string? Undo() => Segments.IsEmpty ? "Nothing to undo." : Remove(Segments[^1].Id);
}
