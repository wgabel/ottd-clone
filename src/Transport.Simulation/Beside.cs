using System.Collections.Immutable;
using Transport.World;

namespace Transport.Simulation;

// Several tracks that are laid together or not at all. Paired tracks run side by side, and the first is the one the player
// draws. Otherwise each continues the one before it. An error belongs to the whole plan.
public sealed record Plan(ImmutableArray<Proposal> Parts, string? Error, bool Paired = false)
{
    public bool Valid => Error is null && !Parts.IsEmpty;
    public long LengthMm => Parts.Sum(p => p.Path!.LengthMm);
    public long EarthworksMm => Parts.Sum(p => p.EarthworksMm);
    public long WorthMm => LengthMm + EarthworksMm;
    public long ClimbMm => Parts.IsEmpty ? 0 : (Paired ? Parts[0] : Parts[^1]).EndHeightMm - Parts[0].StartHeightMm;
    public double Slope => Parts.Select(p => p.Slope).DefaultIfEmpty().Max();
    public long CutMm => Parts.Select(p => p.CutMm).DefaultIfEmpty().Max();
    public long FillMm => Parts.Select(p => p.FillMm).DefaultIfEmpty().Max();
}

// Track beside other track. Everything here lays ordinary track, which knows nothing about its neighbour afterwards.
public sealed partial class Railway
{
    // How far from a track a chosen point still means the place beside it, in metres.
    public int BesideReach => 2 * Rules.Beside;

    // Where new track beside existing track would start or end, or null if no track is near. The height is that of its neighbour.
    public (RailPose Pose, long HeightMm)? PreviewBeside(BuildPoint point)
    {
        if (Neighbour(point) is not { } n) return null;
        var pose = Tracks[n.At.Track].Path.PointAt(n.At.AtMm);
        return (pose.Offset(n.Side * Rules.Beside), Tracks[n.At.Track].HeightMm(n.At.AtMm));
    }

    // Checks new track that keeps the same distance from existing track between two places, on the side where the first one lies.
    // It follows the shortest smooth way between them. Signals do not matter, because only the shape is followed.
    public Plan PlanBeside(BuildPoint from, BuildPoint to)
    {
        Plan Reject(string reason) => new([], reason);
        if (Neighbour(from) is not { } a) return Reject($"No track within {BesideReach} m of the start");
        if (Neighbour(to) is not { } b) return Reject($"No track within {BesideReach} m of the end");
        if (Map.FindRoute(a.At, b.At, signals: false) is not { } way) return Reject("No smooth line leads there. Follow one line");
        if (way.Legs.IsEmpty) return Reject($"Minimum length {Rules.MinTrack} m");

        // Signals, yards and junctions divide a track into legs. Here only its shape matters.
        var legs = new List<(int Track, long From, long To)>();
        foreach (var leg in way.Legs)
            if (legs.Count > 0 && legs[^1] is var last && last.Track == leg.Track && last.To == leg.FromMm) legs[^1] = last with { To = leg.ToMm };
            else legs.Add((leg.Track, leg.FromMm, leg.ToMm));

        var line = new List<RailTrack>();
        foreach (var (track, begin, end) in legs)
        {
            var part = Tracks[track].Part(Math.Min(begin, end), Math.Max(begin, end));
            var next = begin < end ? part : part.Reversed();
            bool level = next.Bends.IsEmpty && next.StartHeightMm == next.EndHeightMm;
            // Level tracks become one, unless their joints are too rough for a single line.
            if (line.Count > 0 && line[^1] is var last && level && last.Bends.IsEmpty && last.StartHeightMm == last.EndHeightMm && next.StartHeightMm == last.EndHeightMm)
            {
                var whole = new RailPath(last.Path.PointAt(0), [.. last.Path.Spans.Concat(next.Path.Spans).Select(s => (s.LengthMm, s.Curvature))]);
                if (RailCurve.Meets(whole.PointAt(whole.LengthMm), next.Path.PointAt(next.Path.LengthMm))) { line[^1] = last with { Path = whole }; continue; }
            }
            line.Add(next);
        }

        // The side belongs to the direction of the track at the start, which the way may leave backward.
        bool along = Math.Cos(line[0].Path.PointAt(0).Angle - Tracks[a.At.Track].Path.PointAt(a.At.AtMm).Angle) > 0;
        return Weigh(Settle(line, (along ? a.Side : -a.Side) * Rules.Beside));
    }

    // Straight or curved track as the player draws it, with a second one on its left. Trains that keep right use that one to come back.
    public Plan PlanDoubleStraight(BuildPoint from, BuildPoint to, bool grid = false, bool follow = false) => PlanDouble(Aim(from, to, null, grid), follow);
    public Plan PlanDoubleCurve(BuildPoint from, BuildPoint corner, BuildPoint side, bool grid = false, bool follow = false) => PlanDouble(Aim(from, corner, side, grid), follow);

    private Plan PlanDouble(Guide guide, bool follow)
    {
        var drawn = Guided(guide, follow, true);
        if (drawn.Path is null) return new([], drawn.Error, true);
        // The second track is on the left, unless only the right continues a pair.
        double offset = -Rules.Beside;
        if (guide.At != null && Meeting(guide.Start.Offset(offset), drawn.StartHeightMm).At == null && Meeting(guide.Start.Offset(-offset), drawn.StartHeightMm).At != null) offset = -offset;
        var second = Settle([drawn.Laid], offset);
        // Together both tracks can join blocks that neither of them joins alone.
        string? error = drawn.Error ?? second.Error ?? (second.Parts.IsEmpty ? null :
            Meet(BlocksReached([drawn.Laid], drawn.Start, drawn.End), BlocksReached(second.Parts.Select(p => p.Laid), second.Parts[0].Start, second.Parts[^1].End)));
        return Weigh(new Plan([drawn with { Error = null }, .. second.Parts], error, true));
    }

    // The place on track that a point beside it refers to, and the side where the point lies. Side is 1 toward greater angles and -1 toward smaller ones.
    // Near an open end of track that already runs beside other track, it is the place from where that end can go on.
    private (TrackPoint At, int Side)? Neighbour(BuildPoint point)
    {
        static int SideOf(RailPose p, double x, double y) => (y - p.Y) * Math.Cos(p.Angle) - (x - p.X) * Math.Sin(p.Angle) < 0 ? -1 : 1;
        foreach (var end in OpenEnds.Select(e => PoseAt(e)).Select(p => (Pose: p, Distance: double.Hypot(p.X - point.X, p.Y - point.Y)))
            .Where(e => e.Distance <= Rules.Snap).OrderBy(e => e.Distance))
            for (int i = 0; i < Tracks.Length; i++)
            {
                var (mm, distance) = Tracks[i].Path.Nearest(end.Pose.X, end.Pose.Y);
                if (Math.Abs(distance - Rules.Beside) > RailCurve.JoinTolerance) continue;
                var pose = Tracks[i].Path.PointAt(mm);
                if (Math.Abs(Math.Cos(pose.Angle - end.Pose.Angle)) > MissAngle) return (new(i, mm), SideOf(pose, end.Pose.X, end.Pose.Y));
            }

        TrackPoint? found = null;
        double limit = BesideReach;
        for (int i = 0; i < Tracks.Length; i++)
        {
            var (mm, distance) = Tracks[i].Path.Nearest(point.X, point.Y);
            if (distance > limit || found != null && distance >= limit) continue;
            (found, limit) = (new(i, mm), distance);
        }
        if (found is not { } at) return null;
        int side = SideOf(Tracks[at.Track].Path.PointAt(at.AtMm), point.X, point.Y);
        // Whole steps from the beginning of the track, except close to its ends. A rest shorter than the shortest track could not be laid,
        // also when it lies on the inside of a bend.
        long length = Tracks[at.Track].Path.LengthMm, step = Rules.Step * 1000L, rest = Math.Max(Rules.Snap * 1000L, Rules.MinTrack * 4000L / 3);
        long place = Math.Min(at.AtMm, length - at.AtMm) < rest ? at.AtMm * 2 < length ? 0 : length : Math.Min(length, (at.AtMm + step / 2) / step * step);
        return (at with { AtMm = place }, side);
    }

    // The track that new track leaving along a pose would join there. Track that lies there in another way is an error.
    // Track far above or below the height of the new track does not count.
    private (TrackPoint? At, string? Error) Meeting(RailPose leaving, long height) =>
        Locate(leaving.X, leaving.Y, Miss, height) is not { } at ? (null, null) :
        Headings(at).Any(h => RailCurve.Meets(h, leaving)) ? (at, null) : (null, "Track overlap");

    // Applies the rules for new track to a line moved sideways. Each piece comes with the heights of its neighbour at both ends.
    private Plan Settle(IReadOnlyList<RailTrack> line, double offset)
    {
        var paths = line.Select(l => l.Path.Beside(offset)).ToArray();
        // The same slack as for guided track, whose arcs only approximate their ellipse.
        double tightest = line.SelectMany(l => l.Path.Spans).Where(s => s.Curvature != 0).Select(s => (1 / s.Curvature - offset) * Math.Sign(s.Curvature)).DefaultIfEmpty(double.PositiveInfinity).Min();
        string? error = tightest * 1.02 + 1e-6 < Rules.MinRadius ? $"The inner track of a bend needs a radius of {Rules.MinRadius} m. Here it would be {Math.Max(0, Math.Floor(tightest))} m" : null;
        if (paths.Any(p => p == null)) return new([], error ?? "No smooth curve fits here");

        var (first, last) = (paths[0]!.PointAt(0), paths[^1]!.PointAt(paths[^1]!.LengthMm));
        var (start, startError) = Meeting(first, line[0].StartHeightMm);
        var (end, endError) = Meeting(last.Reversed, line[^1].EndHeightMm);
        error ??= startError ?? endError ?? Barred(start) ?? Barred(end) ?? Meet(BlocksReached(paths.Select((p, i) => line[i].Along(p!)), start, end)) ?? (Inside(first.X, first.Y) && Inside(last.X, last.Y) ? null : "Outside build area");
        var parts = ImmutableArray.CreateBuilder<Proposal>();
        for (int i = 0; i < paths.Length; i++)
        {
            var path = paths[i]!;
            bool begins = i == 0, ends = i == paths.Length - 1;
            // A joined end has the height of the other track.
            long low = begins && start is { } s ? HeightMm(s) : line[i].StartHeightMm, high = ends && end is { } e ? HeightMm(e) : line[i].EndHeightMm;
            var laid = line[i].Along(path) with { Start = begins ? start : null, End = ends ? end : null, StartHeightMm = low, EndHeightMm = high };
            long cut = 0, fill = 0;
            if (path.LengthMm < Rules.MinTrack * 1000L) error ??= $"Minimum length {Rules.MinTrack} m";
            if (!begins && !RailCurve.Meets(paths[i - 1]!.PointAt(paths[i - 1]!.LengthMm), path.PointAt(0))) error ??= "No smooth curve fits here";
            error ??= Obstacle(laid) ?? Terrain(laid, out cut, out fill);
            // Each piece joins the one before it, which will be the latest track by then.
            parts.Add(new(path, begins ? start : new(Tracks.Length + i - 1, paths[i - 1]!.LengthMm), ends ? end : null, null, low, high, cut, fill) { Bends = laid.Bends });
        }
        if (error == null && Returns([.. paths.SelectMany(p => p!.Spans)])) error = "Track overlap. The new track would come too close to itself";
        return new(parts.ToImmutable(), error);
    }

    // Whether a line comes back to within the clearance of itself. Only one that turns by more than half a circle can.
    private bool Returns(RailSpan[] spans)
    {
        double angle = 0, least = 0, most = 0;
        foreach (var span in spans)
        {
            angle += span.Curvature * span.LengthMm / 1000;
            (least, most) = (Math.Min(least, angle), Math.Max(most, angle));
        }
        if (most - least <= Math.PI) return false;
        // Closer along the line than this, two places are near each other anyway.
        long apart = (long)(Rules.TrackSpacing * 2000);
        for (int i = 0; i < spans.Length; i++)
            for (long mm = 0; mm <= spans[i].LengthMm; mm += 1000)
            {
                var p = spans[i].At(mm);
                long before = -mm;
                for (int k = i; k < spans.Length; before += spans[k++].LengthMm)
                {
                    long skip = Math.Max(0, apart - before);
                    if (skip < spans[k].LengthMm && new RailSpan(spans[k].At(skip), spans[k].LengthMm - skip, spans[k].Curvature).Within(p.X, p.Y, Rules.TrackSpacing)) return true;
                }
            }
        return false;
    }

    // Return an explanation if nothing was placed.
    public string? PlaceBeside(BuildPoint from, BuildPoint to) => Place(PlanBeside(from, to));
    public string? PlaceDoubleStraight(BuildPoint from, BuildPoint to, bool grid = false, bool follow = false) => Place(PlanDoubleStraight(from, to, grid, follow));
    public string? PlaceDoubleCurve(BuildPoint from, BuildPoint corner, BuildPoint side, bool grid = false, bool follow = false) => Place(PlanDoubleCurve(from, corner, side, grid, follow));

    private string? Place(Plan plan)
    {
        if (!plan.Valid) return plan.Error;
        Change(Tracks.AddRange(plan.Parts.Select(p => p.Laid)), Signals);
        return null;
    }
}
