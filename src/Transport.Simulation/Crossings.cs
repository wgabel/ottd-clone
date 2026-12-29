using Transport.World;

namespace Transport.Simulation;

// Track that crosses other track at the same height. Trains go straight over and cannot turn there. Nothing is stored,
// because RailMap finds every crossing from the shapes of the tracks.
public sealed partial class Railway
{
    // Smallest angle between two tracks that cross, in degrees.
    public const int CrossingDegrees = 30;
    // Heights that differ less than this many millimetres count as the same.
    private const long CrossingGapMm = 200;
    // No signal, junction or end of track is closer to a crossing than this. Otherwise it could fall on the same place by rounding.
    private const long CrossingSignalMm = 1000;
    // How far from a crossing both tracks may be closer than the clearance. At the smallest angle straight tracks need two thirds of it.
    private long CrossingReachMm => (long)(Rules.TrackSpacing * 3000);

    // Where new track would cross existing track. FromMm runs along the new track.
    private readonly record struct Cross(long FromMm, TrackPoint At, double Angle);

    private List<Cross> CrossesOf(RailPath path)
    {
        var found = new List<Cross>();
        for (int i = 0; i < Tracks.Length; i++)
            foreach (var (first, second, angle) in RailCrossing.Between(path, Tracks[i].Path))
                if (RailMap.Inside(first, path) && RailMap.Inside(second, Tracks[i].Path)) found.Add(new(first, new(i, second), angle));
        return found;
    }

    // Why new track cannot cross the others there, or null.
    private string? WhyNotCross(IEnumerable<Cross> crosses, RailPath path, long startHeight, long endHeight)
    {
        var laid = new RailTrack(path, null, null, startHeight, endHeight);
        foreach (var c in crosses)
        {
            double degrees = c.Angle * 180 / Math.PI;
            if (degrees < CrossingDegrees - 0.01) return $"Tracks cross at {CrossingDegrees} degrees or more. Here it would be {Math.Floor(degrees)}";
            if (Math.Min(c.FromMm, path.LengthMm - c.FromMm) < CrossingSignalMm || Joints(c.At.Track).Any(j => Math.Abs(j - c.At.AtMm) < CrossingSignalMm))
                return "Tracks cannot cross on a junction or at the end of track";
            var p = PoseAt(c.At);
            if (Yards.Any(y => y.Holds(p.X, p.Y))) return "Tracks cannot cross in a freight yard";
            long above = laid.HeightMm(c.FromMm) - HeightMm(c.At);
            if (Math.Abs(above) > CrossingGapMm) return $"Tracks cross only at the same height. This one would be {Math.Abs(above) / 1000.0:F1} m {(above < 0 ? "lower" : "higher")}";
            if (Signals.Any(s => s.At.Track == c.At.Track && Math.Abs(s.At.AtMm - c.At.AtMm) < CrossingSignalMm)) return "Remove the signal at the crossing first";
            if (Claimed(c.At) is { } claimed) return claimed;
        }
        return null;
    }

    // Tracks that new track may come close to at a crossing: the one that it crosses and those that join that one nearby.
    private HashSet<int> Crossed(TrackPoint at)
    {
        var found = new HashSet<int> { at.Track };
        bool Near(TrackPoint p) => p.Track == at.Track && Math.Abs(p.AtMm - at.AtMm) <= CrossingReachMm;
        var track = Tracks[at.Track];
        var joints = Tracks.SelectMany(t => new[] { t.Start, t.End }).OfType<TrackPoint>().Where(Near).ToHashSet();
        foreach (long end in new[] { 0, track.Path.LengthMm })
            if (Near(new(at.Track, end))) joints.Add(RailMap.Resolve(Tracks, new(at.Track, end)));
        found.UnionWith(joints.Select(j => j.Track));
        for (int i = 0; i < Tracks.Length; i++)
            if (Tracks[i].Start is { } a && joints.Contains(a) || Tracks[i].End is { } b && joints.Contains(b)) found.Add(i);
        return found;
    }

    // Blocks that new track would join, by its ends and by crossing other track.
    private int[] BlocksReached(IEnumerable<RailPath> paths, params ReadOnlySpan<TrackPoint?> joints)
    {
        var blocks = new HashSet<int>();
        foreach (var joint in joints) if (joint is { } at) blocks.UnionWith(Map.BlocksAt(at));
        foreach (var path in paths) foreach (var c in CrossesOf(path)) blocks.UnionWith(Map.BlocksAt(c.At));
        return [.. blocks];
    }

    // Removing track also changes the track that it crosses.
    private string? ClaimedAcross(TrackPart part)
    {
        bool On(TrackPoint at) => at.Track == part.Track && part.FromMm <= at.AtMm && at.AtMm <= part.ToMm;
        foreach (var (first, second) in Map.Crossings)
        {
            string? claimed = (On(first) ? Claimed(second) : null) ?? (On(second) ? Claimed(first) : null);
            if (claimed != null) return claimed;
        }
        return null;
    }
}
