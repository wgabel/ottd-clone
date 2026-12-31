using Transport.World;

namespace Transport.Simulation;

// Free track that begins where other track joins can repeat the shape of that track, mirrored across the line, along it or both.
// So all of them have the same length and share one junction. A connection between two parallel tracks can also be repeated
// exactly opposite, which makes an X. The result is ordinary track.
public sealed partial class Railway
{
    // How far from a connection its mirror images are shown, in metres.
    public const int MirrorReach = 50;

    // Images stay the same until the map or the land changes. Trains that claim track are asked again once a second.
    private (RailMap Map, Relief Land, long Second)? imagesOf;
    private readonly Dictionary<(TrackPoint At, bool Crossing, bool Follow), Proposal[]> images = [];

    // All mirror images of connections close to a place, for showing them. Those that complete an X come also if they are
    // not allowed, with the reason. They have no price yet.
    public IReadOnlyList<Proposal> MirrorsNear(BuildPoint point, bool follow = false)
    {
        var now = (Map, Land, this.now / GameTime.TicksPerSecond);
        if (imagesOf != now) images.Clear();
        imagesOf = now;
        Proposal[] Known(TrackPoint at, bool crossing, Func<Proposal[]> find) => images.TryGetValue((at, crossing, follow), out var known) ? known : images[(at, crossing, follow)] = find();
        var found = new List<Proposal>();
        foreach (var joint in Tracks.SelectMany(t => new[] { t.Start, t.End }).OfType<TrackPoint>().Distinct())
            if (PoseAt(joint) is var p && double.Hypot(p.X - point.X, p.Y - point.Y) <= MirrorReach)
                found.AddRange(Known(joint, false, () => [.. Mirrored(joint, null, follow)]));
        for (int i = 0; i < Tracks.Length; i++)
            if (Tracks[i] is { Start: not null, End: not null } && Tracks[i].Path.Within(point.X, point.Y, MirrorReach))
                found.AddRange(Known(new(i, 0), true, () => OppositeOf(i) is { } way ? [Laid(way, follow)] : []));
        return found;
    }

    // The image that completes an X between two chosen places, or null. It starts at the first one.
    private Proposal? Opposite(BuildPoint from, BuildPoint to, bool follow)
    {
        double Off(RailPose p, BuildPoint b) => double.Hypot(p.X - b.X, p.Y - b.Y);
        (double Distance, (TrackPoint, TrackPoint, RailPath) Way)? best = null;
        for (int i = 0; i < Tracks.Length; i++)
        {
            // Finding the track opposite takes longer than looking where the image would be.
            if (Tracks[i] is not { Start: not null, End: not null, Path: var shape }) continue;
            RailPose a = shape.PointAt(0), b = shape.PointAt(shape.LengthMm), a2 = a.Offset(Apart(a, b)), b2 = b.Offset(-Apart(a, b));
            if (Math.Min(Math.Max(Off(a2, from), Off(b2, to)), Math.Max(Off(b2, from), Off(a2, to))) > Rules.Snap + 1) continue;
            if (OppositeOf(i) is not var (start, end, path)) continue;
            foreach (var way in new[] { (start, end, path), (end, start, path.Reversed()) })
            {
                double first = Off(way.Item3.PointAt(0), from), last = Off(way.Item3.PointAt(way.Item3.LengthMm), to);
                if (first <= Rules.Snap && last <= Rules.Snap && (best == null || first + last < best.Value.Distance)) best = (first + last, way);
            }
        }
        return best is { } found ? Laid(found.Way, follow) : null;
    }

    private Proposal Laid((TrackPoint Start, TrackPoint End, RailPath Path) way, bool follow) =>
        Choose(way.Start, way.Path.PointAt(0), way.End, way.Path.PointAt(way.Path.LengthMm), () => [way.Path], null, 0.02, follow: follow) with { Mirrored = true, CompletesX = true };

    // The mirror image of a connection between two parallel tracks. It starts exactly opposite one end and arrives opposite the other.
    // Null if the track is no such connection, if no track lies there or if the image exists already.
    private (TrackPoint Start, TrackPoint End, RailPath Path)? OppositeOf(int track)
    {
        if (Tracks[track] is not { Start: not null, End: not null, Path: var path }) return null;
        RailPose a = path.PointAt(0), b = path.PointAt(path.LengthMm);
        double apart = Apart(a, b);
        if (Math.Cos(a.Angle - b.Angle) <= MissAngle || Math.Abs(apart) < Rules.TrackSpacing) return null;
        var image = new RailPath(a.Offset(apart), [.. path.Spans.Select(s => (s.LengthMm, -s.Curvature))]);
        RailPose first = image.PointAt(0), last = image.PointAt(image.LengthMm);
        if (Locate(first.X, first.Y, Miss, Tracks[track].StartHeightMm) is not { } start || Locate(last.X, last.Y, Miss, Tracks[track].EndHeightMm) is not { } end) return null;
        if (Tracks.Any(t => t.Start == start && t.End == end || t.Start == end && t.End == start)) return null;
        RailPose? Along(IEnumerable<RailPose> ways, RailPose wanted) => ways.Where(h => Math.Cos(h.Angle - wanted.Angle) > MissAngle).Select(h => (RailPose?)h).FirstOrDefault();
        if (Along(Headings(start), first) is not { } from || Along(Headings(end).Select(h => h.Reversed), last) is not { } to) return null;
        // Other track is rarely placed to the millimetre. Then the curve is fitted to its true place.
        if (RailCurve.Meets(first, from) && RailCurve.Meets(last, to)) return (start, end, image);
        return RailCurve.Between(from, to) is { } fitted ? (start, end, fitted) : null;
    }

    // Every mirror image that could be laid from a place and joins track at its other end. They have no price yet.
    public IReadOnlyList<Proposal> Mirrored(BuildPoint from, bool follow = false) => Locate(from) is { } joint ? [.. Mirrored(joint, null, follow)] : [];

    // With a goal, only those that end within the snap distance of it, the closest first.
    private IEnumerable<Proposal> Mirrored(TrackPoint joint, BuildPoint? goal, bool follow)
    {
        // The tracks that join here, seen from the junction.
        var joined = Tracks.Where(t => t.Start == joint).Select(t => t.Path).Concat(Tracks.Where(t => t.End == joint).Select(t => t.Path.Reversed())).ToArray();
        if (joined.Length == 0) return [];

        // Ends that are taken. Neighbours with the same shape have the same mirror images, so each end counts once.
        var ends = joined.Select(p => p.PointAt(p.LengthMm)).ToList();
        var found = new List<(double Distance, TrackPoint End, RailPath Path)>();
        foreach (var heading in Headings(joint))
            foreach (var shape in joined)
                foreach (int side in new[] { 1, -1 })
                {
                    var path = new RailPath(heading, [.. shape.Spans.Select(s => (s.LengthMm, side * s.Curvature))]);
                    var end = path.PointAt(path.LengthMm);
                    double distance = goal is { } g ? double.Hypot(end.X - g.X, end.Y - g.Y) : 0;
                    if (distance > Rules.Snap || ends.Any(e => double.Hypot(e.X - end.X, e.Y - end.Y) < Miss)) continue;
                    if (Locate(end.X, end.Y, Miss, HeightMm(joint)) is not { } at) continue;
                    var ways = Headings(at).Select(h => h.Reversed).Where(h => Math.Cos(h.Angle - end.Angle) > MissAngle).ToArray();
                    if (ways.Length == 0) continue;
                    // Other track is rarely placed to the millimetre. Then the curve is fitted to its true place.
                    if ((RailCurve.Meets(end, ways[0]) ? path : RailCurve.Between(heading, ways[0])) is not { } fitted) continue;
                    ends.Add(end);
                    found.Add((distance, at, fitted));
                }
        // The same slack as for guided track, because its bends can be repeated too.
        return found.OrderBy(f => f.Distance)
            .Select(f => Choose(joint, f.Path.PointAt(0), f.End, f.Path.PointAt(f.Path.LengthMm), () => [f.Path], null, 0.02, follow: follow) with { Mirrored = true })
            .Where(p => p.Valid);
    }
}
