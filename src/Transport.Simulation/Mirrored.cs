using Transport.World;

namespace Transport.Simulation;

// Free track that begins where other track joins can repeat the shape of that track, mirrored across the line, along it or both.
// So all of them have the same length and share one junction. The result is ordinary track.
public sealed partial class Railway
{
    // Every mirror image that could be laid from a place and joins track at its other end. They have no price yet.
    public IReadOnlyList<Proposal> Mirrored(BuildPoint from) => Locate(from) is { } joint ? [.. Mirrored(joint, null)] : [];

    // With a goal, only those that end within the snap distance of it, the closest first.
    private IEnumerable<Proposal> Mirrored(TrackPoint joint, BuildPoint? goal)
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
                    if (Locate(end.X, end.Y, Miss) is not { } at) continue;
                    var ways = Headings(at).Select(h => h.Reversed).Where(h => Math.Cos(h.Angle - end.Angle) > MissAngle).ToArray();
                    if (ways.Length == 0) continue;
                    // Other track is rarely placed to the millimetre. Then the curve is fitted to its true place.
                    if ((RailCurve.Meets(end, ways[0]) ? path : RailCurve.Between(heading, ways[0])) is not { } fitted) continue;
                    ends.Add(end);
                    found.Add((distance, at, fitted));
                }
        // The same slack as for guided track, because its bends can be repeated too.
        return found.OrderBy(f => f.Distance)
            .Select(f => Choose(joint, f.Path.PointAt(0), f.End, f.Path.PointAt(f.Path.LengthMm), () => [f.Path], null, 0.02) with { Mirrored = true })
            .Where(p => p.Valid);
    }
}
