using System.Collections.Immutable;
using Transport.World;

namespace Transport.Simulation;

public readonly record struct BuildPoint(int X, int Y);
// CutMm and FillMm tell how deep the rails lie below the land and how high above it at most. Only valid track has them.
public readonly record struct Proposal(RailPath? Path, TrackPoint? Start, TrackPoint? End, string? Error,
    long StartHeightMm = 0, long EndHeightMm = 0, long CutMm = 0, long FillMm = 0)
{
    // In percent, always positive.
    public double Slope => Path is null ? 0 : Math.Abs(EndHeightMm - StartHeightMm) * 100d / Path.LengthMm;
    public bool Valid => Error is null && Path is not null;
}

// The player's railway. It consists of track and signals and nothing else. Junctions, passing loops and
// turning loops are only ways of laying track. Map holds everything derived from the two lists.
public sealed partial class Railway
{
    public RailScenario Rules { get; }
    public ImmutableArray<RailTrack> Tracks { get; private set; } = [];
    public ImmutableArray<RailSignal> Signals { get; private set; } = [];
    public RailMap Map { get; private set; } = new([], []);

    // The natural land. Track never changes it, so the order of building does not matter.
    public Relief Land { get; }
    // Actors, contracts, cards and the player's supplies.
    public Industry Industry { get; }

    public Railway(RailScenario? rules = null, uint seed = 0) : this(rules, seed, land => new((rules ?? new()).Validate(), seed, land)) { }

    private Railway(RailScenario? rules, uint seed, Func<Relief, Industry> industry)
    {
        Rules = (rules ?? new RailScenario()).Validate();
        Land = new(seed, Rules.Land);
        Industry = industry(Land);
    }

    private void Change(ImmutableArray<RailTrack> tracks, ImmutableArray<RailSignal> signals)
    {
        Map = new(tracks, signals, Stations.Select(s => s.At));
        (Tracks, Signals) = (tracks, signals);
        Renumber();
    }

    // Lays the railway of the Pine Crossing world as ordinary track, one segment per span.
    public void LayPineCrossing()
    {
        if (!Tracks.IsEmpty) throw new InvalidOperationException("Lay Pine Crossing in an empty world.");
        var tracks = ImmutableArray.CreateBuilder<RailTrack>();
        foreach (var span in PineCrossing.Line.Spans)
            tracks.Add(new(new RailPath(span.Start, (span.LengthMm, span.Curvature)),
                tracks.Count == 0 ? null : new(tracks.Count - 1, tracks[^1].Path.LengthMm), null));
        Change(tracks.ToImmutable(), []);
    }

    private bool Inside(double x, double y) =>
        (Rules.Width is int w ? Math.Abs(x) <= w / 2d : x is >= int.MinValue and <= int.MaxValue) &&
        (Rules.Height is int h ? Math.Abs(y) <= h / 2d : y is >= int.MinValue and <= int.MaxValue);

    public RailPose PoseAt(TrackPoint point) => Tracks[point.Track].Path.PointAt(point.AtMm);
    public long HeightMm(TrackPoint point) => Tracks[point.Track].HeightMm(point.AtMm);

    // Place on existing track that a chosen point refers to, or null in open ground. Ends and junctions come first.
    public TrackPoint? Locate(BuildPoint point)
    {
        TrackPoint? end = null, inside = null;
        double endLimit = Rules.Snap, insideLimit = Rules.Snap;
        for (int i = 0; i < Tracks.Length; i++)
        {
            var path = Tracks[i].Path;
            foreach (long at in new[] { 0L, path.LengthMm })
            {
                var p = path.PointAt(at);
                double distance = double.Hypot(p.X - point.X, p.Y - point.Y);
                if (distance > endLimit || end != null && distance >= endLimit) continue;
                (end, endLimit) = (RailMap.Resolve(Tracks, new(i, at)), distance);
            }
            var (mm, off) = path.Nearest(point.X, point.Y);
            if (off > insideLimit || inside != null && off >= insideLimit) continue;
            (inside, insideLimit) = (new(i, mm), off);
        }
        return end ?? inside;
    }

    // Headings in which new track may leave a place. A train must be able to reach it from the other side.
    private RailPose[] Headings(TrackPoint at)
    {
        var pose = PoseAt(at);
        var (before, after) = Map.Sides(at) ?? (true, true);
        return [.. new[] { (before, pose), (after, pose.Reversed) }.Where(h => h.Item1).Select(h => h.Item2)];
    }

    // Checks a placement without changing anything. Either end may lie in open ground, at an end of track or anywhere
    // along it. Track in open ground may point in any direction. The shortest track that fits all the rules wins.
    public Proposal Preview(BuildPoint from, BuildPoint to)
    {
        TrackPoint? start = Locate(from), end = Locate(to);
        long startHeight = 0, endHeight = 0;
        Proposal Reject(string reason, RailPath? path = null) => new(path, start, end, reason, startHeight, endHeight);
        foreach (var joint in new[] { start, end })
        {
            if (joint is not { } j) continue;
            if (Signals.Any(s => s.At == j)) return Reject("Remove the signal at this point first");
            if (Stations.Any(s => s.At == j)) return Reject("A station stands here");
            if (Depots.Any(d => d.At == j)) return Reject("A depot stands at this end of track");
            if (Occupied(j)) return Reject(Busy);
        }
        var a = start is { } s0 ? PoseAt(s0) : new RailPose(from.X, from.Y, 0);
        var b = end is { } e0 ? PoseAt(e0) : new RailPose(to.X, to.Y, 0);
        if (!Inside(a.X, a.Y) || !Inside(b.X, b.Y)) return Reject("Outside build area");
        if (double.Hypot(b.X - a.X, b.Y - a.Y) < Rules.MinTrack) return Reject($"Minimum length {Rules.MinTrack} m");
        // Track in open ground begins on the land. A joined end has the height of the other track.
        startHeight = start is { } s1 ? HeightMm(s1) : Land.HeightMm(a.X, a.Y);
        endHeight = end is { } e1 ? HeightMm(e1) : Land.HeightMm(b.X, b.Y);

        IEnumerable<RailPath?> options = (start, end) switch
        {
            (null, null) => [RailCurve.Straight(a.X, a.Y, b.X, b.Y)],
            ({ } s, null) => Headings(s).Select(h => RailCurve.From(h, b.X, b.Y)),
            (null, { } e) => Headings(e).Select(h => RailCurve.From(h, a.X, a.Y)?.Reversed()),
            ({ } s, { } e) => Headings(s).SelectMany(_ => Headings(e), (h, g) => RailCurve.Between(h, g.Reversed))
        };
        var paths = options.OfType<RailPath>().OrderBy(p => p.LengthMm).ToArray();
        if (paths.Length == 0) return Reject("No smooth curve fits here");
        string? reason = null;
        foreach (var path in paths)
        {
            long cut = 0, fill = 0;
            string? error = path.Spans.Any(s => Math.Abs(s.Curvature) > 1d / Rules.MinRadius + 1e-12) ?
                $"Minimum radius {Rules.MinRadius} m" : Obstacle(path, start, end) ?? Terrain(new(path, start, end, startHeight, endHeight), out cut, out fill);
            if (error == null && TrackLeftMm is { } left && path.LengthMm > left)
                error = $"Needs {Math.Ceiling(path.LengthMm / 1000m)} m of track and {left / 1000} m are left";
            if (error == null) return new(path, start, end, null, startHeight, endHeight, cut, fill);
            reason ??= error;
        }
        return Reject(reason!, paths[0]);
    }

    // Explains what is in the way of new track, or returns null. Track keeps its clearance from all other track,
    // except near a junction, where it may run close to whatever is connected there.
    // It never crosses itself, because its two arcs lie on circles that touch only where the arcs meet.
    private string? Obstacle(RailPath path, TrackPoint? start, TrackPoint? end)
    {
        long mm = path.LengthMm, lead = Rules.JunctionLead * 1000L, slack = (long)(Rules.TrackSpacing * 1000) + 500;
        var none = new Dictionary<int, long>();
        var (near, far) = (start is { } s ? Map.Reach(s, lead + slack) : none, end is { } e ? Map.Reach(e, lead + slack) : none);
        bool Joined(int track, long d) => d < lead && near.TryGetValue(track, out long n) && n <= d + slack ||
            mm - d < lead && far.TryGetValue(track, out long f) && f <= mm - d + slack;

        // Two short tracks joined at both ends could otherwise lie on top of each other.
        if (start != null && end != null && mm < 2 * lead && path.PointAt(mm / 2) is var middle &&
            Tracks.Any(t => t.Path.Within(middle.X, middle.Y, 1))) return "Track overlap";
        // Nor may track cover an open end that lies close to its junction.
        for (int i = 0; i < Tracks.Length; i++)
            foreach (long at in new[] { 0L, Tracks[i].Path.LengthMm })
                if (RailMap.Resolve(Tracks, new(i, at)) is var tip && tip != start && tip != end && Map.Sides(tip) is not (true, true) &&
                    PoseAt(tip) is var p && path.Within(p.X, p.Y, 1)) return "Track overlap";

        if (Industry.Actors.FirstOrDefault(a => path.Within(a.X, a.Y, Industry.Footprint)) is { } actor) return $"{actor.Kind.Title()} {actor.Id} is in the way";

        // Arc length bounds displacement. Skip a whole interval only if every point is safe.
        string? Check(long first, long last)
        {
            long mid = (first + last) / 2;
            var centre = path.PointAt(Math.Min(mm, mid * 500));
            double reach = (last - mid) * 0.5;
            // The build area is convex, so a straight between two inside points stays inside.
            bool safe = path.Spans.Length == 1 && path.Spans[0].Curvature == 0 ||
                Inside(centre.X - reach, centre.Y - reach) && Inside(centre.X + reach, centre.Y + reach);
            for (int i = 0; safe && i < Tracks.Length; i++)
                safe = !Tracks[i].Path.Within(centre.X, centre.Y, Rules.TrackSpacing + reach);
            if (safe) return null;
            if (last - first > 32) return Check(first, mid) ?? Check(mid + 1, last);
            for (long index = first; index <= last; index++)
            {
                long d = Math.Min(mm, index * 500);
                var p = path.PointAt(d);
                if (!Inside(p.X, p.Y)) return "Outside build area";
                bool open = d == 0 && start == null || d == mm && end == null;
                for (int i = 0; i < Tracks.Length; i++)
                    if ((open || !Joined(i, d)) && Tracks[i].Path.Within(p.X, p.Y, Rules.TrackSpacing))
                        return !open && (near.ContainsKey(i) || far.ContainsKey(i)) ?
                            $"Track overlap. Curve away from joined track within {Rules.JunctionLead} m" : "Track overlap";
            }
            return null;
        }
        return Check(0, (mm + 499) / 500);
    }

    // Checks the climb and the land under new track. Mountains stop it, hills are cut or filled as far as the rules allow.
    // Rock comes first, because no other place for the ends would help.
    private string? Terrain(RailTrack track, out long cut, out long fill)
    {
        (cut, fill) = (0, 0);
        long mm = track.Path.LengthMm, climb = Math.Abs(track.EndHeightMm - track.StartHeightMm);
        if (Land.IsFlat && climb == 0 && track.StartHeightMm == 0) return null;
        string? digging = null;
        for (long index = 0; index <= (mm + 999) / 1000; index++)
        {
            long at = Math.Min(mm, index * 1000);
            var p = track.Path.PointAt(at);
            var land = Land.At(p.X, p.Y);
            if (land.Rock) return "Mountain rock. Go around it";
            long above = track.HeightMm(at) - (long)Math.Round(land.Height * 1000);
            (cut, fill) = (Math.Max(cut, -above), Math.Max(fill, above));
            if (Math.Max(cut, fill) > Rules.MaxDigging * 1000L)
                digging ??= $"More than {Rules.MaxDigging} m {(cut > fill ? "below" : "above")} the land. End the track sooner";
        }
        // Rounds up, so the number never looks permitted when it is not.
        if (climb * 100 > Rules.MaxSlope * mm)
            return $"Too steep, {Math.Ceiling(climb * 1000m / mm) / 10:F1}%. The limit is {Rules.MaxSlope}%";
        return digging;
    }

    // Returns an explanation if nothing was placed.
    public string? Place(BuildPoint from, BuildPoint to)
    {
        var plan = Preview(from, to);
        if (!plan.Valid) return plan.Error;
        Change(Tracks.Add(new(plan.Path!, plan.Start, plan.End, plan.StartHeightMm, plan.EndHeightMm)), Signals);
        return null;
    }

    // Removes the latest track. Earlier track never depends on it.
    public string? Undo()
    {
        if (Tracks.IsEmpty) return "Nothing to undo.";
        if (Signals.Any(s => s.At.Track == Tracks.Length - 1)) return "Remove the signals on the latest track first.";
        if (Depots.Any(d => d.At.Track == Tracks.Length - 1)) return "Remove the depot on the latest track first.";
        if (Stations.Any(s => s.At.Track == Tracks.Length - 1)) return "Remove the station on the latest track first.";
        if (Map.Pieces.Any(p => p.Track == Tracks.Length - 1 && !IsFree(p.Block))) return Busy;
        Change(Tracks.RemoveAt(Tracks.Length - 1), Signals);
        return null;
    }

    // Where a new signal would stand, or why it cannot. Changes nothing.
    public (TrackPoint? At, string? Error) PreviewSignal(BuildPoint point)
    {
        if (Nearest(point) is not { } at) return (null, $"No track within {Rules.Snap} m.");
        if (Map.Sides(at) != null)
            return (at, Signals.Any(s => s.At == at) ? "There is already a signal here." : Stations.Any(s => s.At == at) ? "A station stands here." : "Place the signal beside the junction or end of track, not on it.");
        return (at, Occupied(at) ? Busy : null);
    }

    // Places a signal at the nearest point of track. Towards makes it one-way, for trains heading to that side.
    public string? AddSignal(BuildPoint point, BuildPoint? towards = null)
    {
        var (place, error) = PreviewSignal(point);
        if (error != null || place is not { } at) return error;
        var way = SignalWay.Both;
        if (towards is { } goal)
        {
            var pose = PoseAt(at);
            double ahead = (goal.X - pose.X) * Math.Cos(pose.Angle) + (goal.Y - pose.Y) * Math.Sin(pose.Angle);
            if (Math.Abs(ahead) < 0.001) return "Choose a point ahead or behind along the track to set the direction.";
            way = ahead > 0 ? SignalWay.Forward : SignalWay.Backward;
        }
        Change(Tracks, Signals.Add(new(at, way)));
        return null;
    }

    // Changes the permitted direction of the nearest signal in place. Two-way, then along the track as it was built,
    // then against it, then two-way again.
    public string? TurnSignal(BuildPoint point)
    {
        int found = SignalNear(point);
        if (found < 0) return $"No signal within {Rules.Snap} m.";
        if (Occupied(Signals[found].At)) return Busy;
        var way = Signals[found].Way switch
        {
            SignalWay.Both => SignalWay.Forward,
            SignalWay.Forward => SignalWay.Backward,
            _ => SignalWay.Both
        };
        Change(Tracks, Signals.SetItem(found, Signals[found] with { Way = way }));
        return null;
    }

    public string? RemoveSignal(BuildPoint point)
    {
        int found = SignalNear(point);
        if (found < 0) return $"No signal within {Rules.Snap} m.";
        if (Occupied(Signals[found].At)) return Busy;
        Change(Tracks, Signals.RemoveAt(found));
        return null;
    }

    // Position in Signals of the signal that a chosen point refers to, or -1.
    public int SignalNear(BuildPoint point)
    {
        int found = -1;
        double limit = Rules.Snap;
        for (int i = 0; i < Signals.Length; i++)
        {
            var p = PoseAt(Signals[i].At);
            double distance = double.Hypot(p.X - point.X, p.Y - point.Y);
            if (distance > limit || found >= 0 && distance >= limit) continue;
            (found, limit) = (i, distance);
        }
        return found;
    }

    // Unlike Locate this never jumps to a nearby end.
    private TrackPoint? Nearest(BuildPoint point)
    {
        TrackPoint? found = null;
        double limit = Rules.Snap;
        for (int i = 0; i < Tracks.Length; i++)
        {
            var (mm, distance) = Tracks[i].Path.Nearest(point.X, point.Y);
            if (distance > limit || found != null && distance >= limit) continue;
            (found, limit) = (new(i, mm), distance);
        }
        return found is { } f ? RailMap.Resolve(Tracks, f) : null;
    }

    // Shortest way between two places. Towards fixes the side to which the train leaves.
    // Returns an explanation if a point is not on track or no way exists.
    public (RailRoute? Route, string? Error) FindRoute(BuildPoint from, BuildPoint to, BuildPoint? towards = null)
    {
        if (Nearest(from) is not { } start) return (null, $"No track within {Rules.Snap} m of the start.");
        if (Nearest(to) is not { } end) return (null, $"No track within {Rules.Snap} m of the destination.");
        var pose = PoseAt(start);
        double? heading = towards is { } t ? Math.Atan2(t.Y - pose.Y, t.X - pose.X) : null;
        return Map.FindRoute(start, end, heading) is { } route ? (route, null) : (null, "No way leads there without reversing.");
    }
}
