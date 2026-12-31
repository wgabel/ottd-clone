using System.Collections.Immutable;
using Transport.World;

namespace Transport.Simulation;

// Up is how many metres above the land track in open ground begins or ends there. Track that is joined there keeps its own height.
public readonly record struct BuildPoint(int X, int Y, int Up = 0);
// CutMm and FillMm tell how deep the rails lie below the land and how high above it at most. Only valid track has them.
// Earthworks use as much energy every day as so many millimetres of track. Mirrored track repeats the shape of other track at its junction.
// One that completes an X crosses the connection that it repeats.
public readonly record struct Proposal(RailPath? Path, TrackPoint? Start, TrackPoint? End, string? Error,
    long StartHeightMm = 0, long EndHeightMm = 0, long CutMm = 0, long FillMm = 0, long EarthworksMm = 0, bool Mirrored = false, bool CompletesX = false)
{
    // Where the slope changes between both ends.
    public ImmutableArray<HeightPoint> Bends { get => field.IsDefault ? [] : field; init; }
    // The track that would be laid. Only with a path.
    public RailTrack Laid => new(Path!, Start, End, StartHeightMm, EndHeightMm) { Bends = Bends };
    // Level track that would use as much energy.
    public long WorthMm => (Path?.LengthMm ?? 0) + EarthworksMm;
    // The steepest part in percent, always positive.
    public double Slope => Path is null ? 0 : Laid.Steepest();
    public bool Valid => Error is null && Path is not null;
    // Tightest and widest bend in metres, or null for straight track.
    public (double Least, double Most)? Radii => Path?.Spans.Where(s => s.Curvature != 0).Select(s => Math.Abs(1 / s.Curvature)).ToArray() is { Length: > 0 } r ? (r.Min(), r.Max()) : null;
}

// The lines that guide straight and curved track, in metres. They are whole steps, or reach points of the grid. Side is positive if the curve turns toward greater angles.
// StartUp and EndUp are the heights above the land that the player chose for both ends.
public readonly record struct Guide(TrackPoint? At, RailPose Start, double First, double Second = 0, int Side = 1)
{
    public int StartUp { get; init; }
    public int EndUp { get; init; }
    public RailPose Corner => new(Start.X + First * Math.Cos(Start.Angle), Start.Y + First * Math.Sin(Start.Angle), Start.Angle);
    public RailPose End => Second == 0 ? Corner : Corner with
    {
        X = Corner.X - Side * Second * Math.Sin(Start.Angle), Y = Corner.Y + Side * Second * Math.Cos(Start.Angle), Angle = Start.Angle + Side * Math.PI / 2
    };
}

// The parts of making a new world, in this order. A client can say which one is running. That never changes the result.
public enum WorldStep { Land, Places, Roads }

// The player's railway. It consists of track and signals and nothing else. Junctions, passing loops and
// turning loops are only ways of laying track. Map holds everything derived from the two lists.
public sealed partial class Railway
{
    public RailScenario Rules { get; }
    public ImmutableArray<RailTrack> Tracks { get; private set; } = [];
    public ImmutableArray<RailSignal> Signals { get; private set; } = [];
    public RailMap Map { get; private set; } = new([], []);

    // The land as the player has shaped it. Track never changes it, so the order of building track does not matter. The land
    // under track, yards and places never changes, so what follows from it stays the same.
    public Relief Land { get; private set; }
    // The land before anybody moved earth.
    public Relief Natural => Land.Natural;
    // Places and the city.
    public Industry Industry { get; }
    public Cells Cells { get; private set; } = Cells.None;

    public Railway(RailScenario? rules = null, uint seed = 0, Action<WorldStep>? began = null) : this(rules, seed, land => new(seed, land), began)
    {
        if (!Rules.Industry) return;
        began?.Invoke(WorldStep.Places);
        LayStart(seed);
    }

    private readonly uint seed;

    private Railway(RailScenario? rules, uint seed, Func<Relief, Industry> industry, Action<WorldStep>? began = null, ImmutableArray<Groundwork>? works = null)
    {
        began?.Invoke(WorldStep.Land);
        this.seed = seed;
        Rules = (rules ?? new RailScenario()).Validate();
        Land = new(seed, Rules.Land);
        if (works is { } made) Land = Land.Worked(made);
        Industry = industry(Land);
    }

    private void Change(ImmutableArray<RailTrack> tracks, ImmutableArray<RailSignal> signals)
    {
        Map = new(tracks, signals, Yards);
        // Yards and signals change more often than track.
        if (tracks != Tracks) trackWorth = tracks.Sum(WorthMm);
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
    // A point that the player raised lies above track that is far enough below, and does not refer to it.
    public TrackPoint? Locate(BuildPoint point) => Locate(point.X, point.Y, Rules.Snap, point.Up == 0 ? null : GroundMm(point.X, point.Y, point.Up));

    // Height of rails in open ground that the player raised by some metres.
    private long GroundMm(double x, double y, int up) => Land.HeightMm(x, y) + up * 1000L;
    private long HeadroomMm => Rules.Headroom * 1000L;
    // Whether one of two heights is so far above the other that track can pass there.
    private bool Clear(long a, long b) => Math.Abs(a - b) >= HeadroomMm;
    // Whether a place on track counts instead of the one found so far. The closer one does. Where one track lies over another, the upper one does.
    private bool Better(double distance, long height, double least, long? found) => found is not { } h || (Math.Abs(distance - least) < OnTop && Clear(height, h) ? height > h : distance < least);

    // Track that lies far above or below the wanted height does not count. Without one all track does.
    private TrackPoint? Locate(double x, double y, double limit, long? height = null)
    {
        TrackPoint? end = null, inside = null;
        double endLimit = limit, insideLimit = limit;
        long? endHeight = null, insideHeight = null;
        for (int i = 0; i < Tracks.Length; i++)
        {
            var path = Tracks[i].Path;
            foreach (long at in new[] { 0L, path.LengthMm })
            {
                var p = path.PointAt(at);
                double distance = double.Hypot(p.X - x, p.Y - y);
                long here = Tracks[i].HeightMm(at);
                if (distance > limit || height is { } h && Clear(here, h) || !Better(distance, here, endLimit, endHeight)) continue;
                (end, endLimit, endHeight) = (RailMap.Resolve(Tracks, new(i, at)), distance, here);
            }
            var (mm, off) = path.Nearest(x, y);
            long level = Tracks[i].HeightMm(mm);
            if (off > limit || height is { } g && Clear(level, g) || !Better(off, level, insideLimit, insideHeight)) continue;
            (inside, insideLimit, insideHeight) = (new(i, mm), off, level);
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
    // along it. Track in open ground may point in any direction. A mirror image that ends near the chosen place comes first.
    // Otherwise the shortest track that fits all the rules wins. With the grid both ends move to its nearest point, and on existing track to the nearest place where that meets the grid.
    // Track that follows the land takes its height from Follow.
    public Proposal Preview(BuildPoint from, BuildPoint to, bool grid = false, bool follow = false)
    {
        if (grid) (from, to) = (OnGrid(from), OnGrid(to));
        TrackPoint? start = Join(from, grid), end = Join(to, grid);
        if (start is { } joint && Mirrored(joint, to, follow).Select(p => (Proposal?)p).FirstOrDefault() is { } mirrored) return Weigh(mirrored);
        if (Opposite(from, to, follow) is { } opposite) return Weigh(opposite);
        var a = start is { } s0 ? PoseAt(s0) : new RailPose(from.X, from.Y, 0);
        var b = end is { } e0 ? PoseAt(e0) : new RailPose(to.X, to.Y, 0);
        return Weigh(Choose(start, a, end, b, () => (start, end) switch
        {
            (null, null) => [RailCurve.Straight(a.X, a.Y, b.X, b.Y)],
            ({ } s, null) => Headings(s).Select(h => RailCurve.From(h, b.X, b.Y)),
            (null, { } e) => Headings(e).Select(h => RailCurve.From(h, a.X, a.Y)?.Reversed()),
            ({ } s, { } e) => Headings(s).SelectMany(_ => Headings(e), (h, g) => RailCurve.Between(h, g.Reversed))
        }, startUp: from.Up, endUp: to.Up, follow: follow));
    }

    // Where straight or curved track would run if the player points at these places. The same places always give whole steps.
    // The start snaps to track like any other. In open ground it lies on a multiple of the step and points in whole steps of the angle.
    // With the grid it runs along the grid or diagonally, and lines end on points of the grid or at an end of track that lies ahead.
    public Guide Aim(BuildPoint from, BuildPoint corner, BuildPoint? side = null, bool grid = false)
    {
        double Steps(double metres) => Math.Max(1, (int)Math.Round(Math.Min(metres, LongestLine) / Rules.Step)) * Rules.Step;
        double x = Math.Round((double)from.X / Rules.Step) * Rules.Step, y = Math.Round((double)from.Y / Rules.Step) * Rules.Step;
        var at = Anchor(from, grid) ?? Locate(x, y, Miss, from.Up == 0 ? null : GroundMm(x, y, from.Up));
        RailPose start;
        if (at is { } place)
        {
            var pose = PoseAt(place);
            double heading = Math.Atan2(corner.Y - pose.Y, corner.X - pose.X);
            start = Headings(place).OrderByDescending(h => Math.Cos(h.Angle - heading)).First();
        }
        else
        {
            double angle = grid ? GridAngle : Rules.StepAngle * Math.PI / 180;
            start = new(x, y, corner.X == x && corner.Y == y ? 0 : Math.Round(Math.Atan2(corner.Y - y, corner.X - x) / angle) * angle);
        }
        var (sin, cos) = Math.SinCos(start.Angle);
        var guide = new Guide(at, start, Reach(start, corner)) { StartUp = from.Up, EndUp = (side ?? corner).Up };
        if (side is not { } p) return guide;
        int turn = (p.Y - start.Y) * cos - (p.X - start.X) * sin < 0 ? -1 : 1;
        return guide with { Second = Reach(guide.Corner with { Angle = start.Angle + turn * Math.PI / 2 }, p), Side = turn };

        // How long a line that leaves along a pose is if the player points at a place.
        double Reach(RailPose line, BuildPoint to)
        {
            var (s, c) = Math.SinCos(line.Angle);
            double Along(double toX, double toY) => (toX - line.X) * c + (toY - line.Y) * s;
            double wanted = Along(to.X, to.Y);
            if (!grid) return Steps(wanted);
            // An end of track or a junction straight ahead comes before the grid, so that new track can always join it.
            if (Locate(to) is { } joint && Map.Sides(joint) != null && PoseAt(joint) is var pose && Along(pose.X, pose.Y) is var ahead && ahead >= Rules.MinTrack &&
                Math.Abs((pose.Y - line.Y) * c - (pose.X - line.X) * s) < Miss && Math.Abs(Math.Cos(pose.Angle - line.Angle)) > MissAngle) return ahead;
            return AlongGrid(line, wanted) ?? Steps(wanted);
        }
    }

    // The points of the grid lie on multiples of the step in both directions. Only lines along it and its diagonals meet a point every few metres.
    private const double GridAngle = Math.PI / 4;

    private (double X, double Y) GridPoint(double x, double y) => (Math.Round(x / Rules.Step) * Rules.Step, Math.Round(y / Rules.Step) * Rules.Step);

    // Place on existing track where new track would join it, or null in open ground. With the grid it lies where the track meets the grid.
    public TrackPoint? Join(BuildPoint point, bool grid) => Locate(point) is not { } at ? null : grid ? MeetGrid(at) ?? at : at;

    // Where a track meets the grid close to a place on it. Ends and junctions stay where they are. A point of the grid comes first and
    // then the nearest line of the grid that the track crosses. Null if there is neither.
    private TrackPoint? MeetGrid(TrackPoint at)
    {
        if (Map.Sides(at) != null) return at;
        var path = Tracks[at.Track].Path;
        var pose = PoseAt(at);
        var (gridX, gridY) = GridPoint(pose.X, pose.Y);
        if (Locate(gridX, gridY, Miss) is { } point) return point;

        // A line across the track is never farther away than this, unless the track ends or bends away first.
        long reach = Rules.Step * 1000L;
        const long stride = 250;
        for (long away = 0; away < reach; away += stride)
        {
            long? ahead = Crossed(at.AtMm + away, at.AtMm + away + stride), behind = Crossed(at.AtMm - away, at.AtMm - away - stride);
            if (ahead is { } a && (behind is not { } b || a - at.AtMm <= at.AtMm - b)) return RailMap.Resolve(Tracks, at with { AtMm = a });
            if (behind is { } c) return RailMap.Resolve(Tracks, at with { AtMm = c });
        }
        return null;

        // The millimetre between two places at which the track crosses a line of the grid, or null. The one closer to the first place counts.
        long? Crossed(long near, long far)
        {
            (near, far) = (Math.Clamp(near, 0, path.LengthMm), Math.Clamp(far, 0, path.LengthMm));
            RailPose a = path.PointAt(near), b = path.PointAt(far);
            long? found = null;
            foreach (bool across in new[] { true, false })
            {
                // A track that runs along a line does not cross it.
                if (Math.Abs(across ? Math.Cos(a.Angle) : Math.Sin(a.Angle)) < 0.05) continue;
                double Cell(RailPose p) => Math.Floor((across ? p.X : p.Y) / Rules.Step);
                double cell = Cell(a);
                if (cell == Cell(b)) continue;
                long before = near, after = far;
                while (Math.Abs(after - before) > 1)
                {
                    long middle = (before + after) / 2;
                    if (Cell(path.PointAt(middle)) == cell) before = middle; else after = middle;
                }
                if (found is not { } f || Math.Abs(after - near) < Math.Abs(f - near)) found = after;
            }
            return found;
        }
    }

    // The nearest point of the grid. A point near existing track stays, because Join finds its place there.
    public BuildPoint OnGrid(BuildPoint point)
    {
        if (Locate(point) != null) return point;
        var (x, y) = GridPoint(point.X, point.Y);
        return point with { X = (int)x, Y = (int)y };
    }

    // Metres along a line to the point of the grid nearest to the wanted length, but no closer than the shortest track.
    // Null if the line does not run through points of the grid.
    private double? AlongGrid(RailPose line, double wanted)
    {
        double angle = Math.Round(line.Angle / GridAngle) * GridAngle;
        if (Math.Abs(line.Angle - angle) > 0.001) return null;
        // One of these is 0 along the grid. On a diagonal both are 1 or -1.
        double dx = Math.Round(Math.Cos(angle)), dy = Math.Round(Math.Sin(angle)), unit = double.Hypot(dx, dy), step = Rules.Step;
        var (x, y) = GridPoint(line.X, line.Y);
        double first = dx != 0 ? (x - line.X) * dx : (y - line.Y) * dy;
        var (atX, atY) = (line.X + first * dx, line.Y + first * dy);
        (x, y) = GridPoint(atX, atY);
        if (double.Hypot(x - atX, y - atY) > Miss) return null;
        double fewest = Math.Ceiling((Rules.MinTrack / unit - first) / step), steps = Math.Round((Math.Min(wanted, LongestLine) / unit - first) / step);
        return (first + Math.Max(fewest, steps) * step) * unit;
    }

    // Metres. Keeps every length within whole millimetres and steps, however far away a point lies.
    private const double LongestLine = 1e8;

    // Ends and junctions come first. Elsewhere on a track a start lies at a multiple of the step from its beginning,
    // or with the grid where the track meets the grid.
    private TrackPoint? Anchor(BuildPoint point, bool grid)
    {
        var found = Locate(point);
        if (found is not { } at || Map.Sides(at) != null) return found;
        if (grid && MeetGrid(at) is { } there) return there;
        long step = Rules.Step * 1000L;
        return RailMap.Resolve(Tracks, at with { AtMm = Math.Min(Tracks[at.Track].Path.LengthMm, (at.AtMm + step / 2) / step * step) });
    }

    public Proposal PreviewStraight(BuildPoint from, BuildPoint to, bool grid = false, bool follow = false) => Weigh(Guided(Aim(from, to, null, grid), follow));
    public Proposal PreviewCurve(BuildPoint from, BuildPoint corner, BuildPoint side, bool grid = false, bool follow = false) => Weigh(Guided(Aim(from, corner, side, grid), follow));

    // How far the end of guided track may miss other track that it joins, in metres and as the cosine of an angle.
    private const double Miss = 0.1, MissAngle = 1 - 1e-4;

    // Has no price yet. Paired track leaves room for a second one beside it.
    private Proposal Guided(Guide guide, bool follow, bool paired = false)
    {
        var (first, second, end) = (guide.First, guide.Second, guide.End);
        var at = Locate(end.X, end.Y, Miss, guide.EndUp == 0 ? null : GroundMm(end.X, end.Y, guide.EndUp));
        string? refusal = null;
        if (at is { } joint)
        {
            bool Along(RailPose p) => Math.Cos(p.Angle - end.Angle) > MissAngle;
            var pose = PoseAt(joint);
            var ways = Headings(joint).Select(h => h.Reversed).Where(Along).ToArray();
            if (ways.Length > 0) end = ways[0];
            else refusal = Along(pose) || Along(pose.Reversed) ? "Lay the track beyond this point first. Trains could not go on" : "Other track crosses here in another direction";
        }
        double least = Math.Min(first, second) * Math.Min(first, second) / Math.Max(first, second);
        // Lines to points of the grid can miss whole metres by the rounding of the track before them.
        if (second > 0 && least + 0.01 < Rules.MinRadius) refusal ??= $"Minimum radius {Rules.MinRadius} m. Here it would be {Math.Floor(least)} m";
        return Choose(guide.At, guide.Start, at, end, () => [second > 0 ? RailCurve.Bend(guide.Start, end, first, second) :
            at != null ? RailCurve.Between(guide.Start, end) : new(guide.Start, ((long)Math.Round(first * 1000), 0))], refusal, 0.02, guide.StartUp, guide.EndUp, follow, paired);
    }

    // Slack is the share by which arcs may be tighter than the rules, for shapes whose own radius was already checked.
    // Applies the rules for new track to every shape between two places. The shortest one that passes wins.
    private Proposal Choose(TrackPoint? start, RailPose a, TrackPoint? end, RailPose b, Func<IEnumerable<RailPath?>> shapes, string? refusal = null, double slack = 0, int startUp = 0, int endUp = 0, bool follow = false, bool paired = false)
    {
        long startHeight = 0, endHeight = 0;
        RailTrack Shaped(RailPath path) => new RailTrack(path, start, end, startHeight, endHeight) is var even && follow ? Follow(even, paired) : even;
        Proposal Reject(string reason, RailPath? path = null) => new(path, start, end, reason, startHeight, endHeight) { Bends = path == null ? [] : Shaped(path).Bends };
        if ((Barred(start) ?? Barred(end)) is { } barred) return Reject(barred);
        if (!Inside(a.X, a.Y) || !Inside(b.X, b.Y)) return Reject("Outside build area");
        if (double.Hypot(b.X - a.X, b.Y - a.Y) < Rules.MinTrack) return Reject($"Minimum length {Rules.MinTrack} m");
        // Track in open ground begins on the land or as far above it as the player chose. A joined end has the height of the other track.
        startHeight = start is { } s1 ? HeightMm(s1) : GroundMm(a.X, a.Y, startUp);
        endHeight = end is { } e1 ? HeightMm(e1) : GroundMm(b.X, b.Y, endUp);

        var paths = shapes().OfType<RailPath>().OrderBy(p => p.LengthMm).ToArray();
        if (paths.Length == 0) return Reject(refusal ?? "No smooth curve fits here");
        if (refusal != null) return Reject(refusal, paths[0]);
        string? reason = null;
        foreach (var path in paths)
        {
            long cut = 0, fill = 0;
            var laid = Shaped(path);
            string? error = path.Spans.Any(s => Math.Abs(s.Curvature) > (1 + slack) / Rules.MinRadius + 1e-12) ?
                $"Minimum radius {Rules.MinRadius} m" : Obstacle(laid) ?? Meet(BlocksReached([laid], start, end)) ??
                Terrain(laid, out cut, out fill);
            if (error == null) return new(path, start, end, null, startHeight, endHeight, cut, fill) { Bends = laid.Bends };
            reason ??= error;
        }
        return Reject(reason!, paths[0]);
    }

    // Track that follows the land is worked out in steps of this many millimetres. Its slope changes evenly over so many steps to each side
    // of every place, so it never has a corner. Its heights are kept only where they are more than a few millimetres off an even slope.
    private const long FollowMm = 2_500, FollowMissMm = 5;
    private const int Rounding = 8;

    // The same track with the height of the land between its ends. Where the land is steeper than track can climb, it cuts into the top and
    // fills the foot by the same height. It goes on with the slope of the track that it joins, or with that of the land in open ground, where
    // the next piece will go on from it. Near an end that lies elsewhere it leaves the land no farther than it has to. If the ends are too
    // far above each other for that, it stays even.
    private RailTrack Follow(RailTrack even, bool paired)
    {
        long mm = even.Path.LengthMm;
        int parts = (int)Math.Clamp((mm + FollowMm / 2) / FollowMm, 1, 1_000_000);
        long step = mm / parts, start = even.StartHeightMm, end = even.EndHeightMm;
        // The inner one of two tracks is shorter in a bend and climbs as much.
        double share = paired ? even.Path.Spans.Min(s => 1 - Math.Abs(s.Curvature) * Rules.Beside) : 1;
        // How far track climbs in a step at most, a little less than allowed so that rounding never exceeds the limit.
        long most = Math.Max(0, (long)(Rules.MaxSlope * step * Math.Max(0, share) / 100) - 2);
        long At(int i) => (long)((Int128)mm * i / parts);
        long first = Leaning(even.Start, even.Path.PointAt(0)), last = Leaning(even.End, even.Path.PointAt(mm));

        // Track that is short or climbs a lot has less room for rounding.
        for (int half = Math.Min(Rounding, parts / 2); half > 0; half--)
        {
            // Both ends are straight for half of the rounding, which keeps their height and slope.
            long low = start + first * half, high = end - last * half;
            int from = half, to = parts - half;
            if (Math.Abs(high - low) > most * (to - from)) continue;

            // The least and the most that places before and behind demand of each one.
            var (over, under) = (new long[parts + 1], new long[parts + 1]);
            for (int i = from; i <= to; i++)
            {
                var p = even.Path.PointAt(At(i));
                long land = Land.HeightMm(p.X, p.Y);
                (over[i], under[i]) = i == from ? (land, land) : (Math.Max(land, over[i - 1] - most), Math.Min(land, under[i - 1] + most));
            }
            for (int i = to - 1; i >= from; i--) (over[i], under[i]) = (Math.Max(over[i], over[i + 1] - most), Math.Min(under[i], under[i + 1] + most));
            long Rough(int i)
            {
                if (i <= from) return start + first * i;
                if (i >= to) return end - last * (parts - i);
                long before = most * (i - from), behind = most * (to - i);
                return Math.Clamp((over[i] + under[i]) >> 1, Math.Max(low - before, high - behind), Math.Min(low + before, high + behind));
            }

            // The mean of the places around rounds every corner and is never steeper than they are.
            int count = 2 * half + 1;
            long sum = 0;
            for (int i = -half; i <= half; i++) sum += Rough(i);
            var heights = new HeightPoint[parts + 1];
            for (int i = 0; i <= parts; i++)
            {
                heights[i] = new(At(i), (long)Math.Round((decimal)sum / count));
                sum += Rough(i + half + 1) - Rough(i - half);
            }
            return even with { Bends = Needed(heights) };
        }
        return even;

        // How far the rails climb in a step where new track begins or ends, seen along that track.
        long Leaning(TrackPoint? joint, RailPose pose)
        {
            var (sin, cos) = Math.SinCos(pose.Angle);
            double climb;
            if (joint is { } at)
            {
                var (a, b) = Tracks[at.Track].SlopeAt(at.AtMm);
                climb = (b.HeightMm - a.HeightMm) / (double)(b.AtMm - a.AtMm) * (Math.Cos(PoseAt(at).Angle - pose.Angle) < 0 ? -1 : 1);
            }
            else
            {
                double away = Rounding * FollowMm / 1000d;
                climb = (Land.HeightMm(pose.X + cos * away, pose.Y + sin * away) - Land.HeightMm(pose.X - cos * away, pose.Y - sin * away)) / (2000 * away);
            }
            return Math.Clamp((long)Math.Round(climb * step), -most, most);
        }
    }

    // The places between both ends without which some height would be farther off than allowed.
    private static ImmutableArray<HeightPoint> Needed(HeightPoint[] heights)
    {
        var kept = ImmutableArray.CreateBuilder<HeightPoint>();
        var from = heights[0];
        double least = double.NegativeInfinity, most = double.PositiveInfinity;
        for (int i = 1; i < heights.Length; i++)
        {
            double slope = Slope(heights[i].HeightMm);
            if (slope < least || slope > most)
            {
                from = heights[i - 1];
                kept.Add(from);
                (least, most) = (double.NegativeInfinity, double.PositiveInfinity);
            }
            // An even slope that passes this place closely enough lies between these two.
            (least, most) = (Math.Max(least, Slope(heights[i].HeightMm - FollowMissMm)), Math.Min(most, Slope(heights[i].HeightMm + FollowMissMm)));

            double Slope(long height) => (height - from.HeightMm) / (double)(heights[i].AtMm - from.AtMm);
        }
        return kept.ToImmutable();
    }

    // Why new track cannot join a place on existing track, or null. Open ground bars nothing.
    private string? Barred(TrackPoint? joint) => joint is not { } j ? null :
        Signals.Any(s => s.At == j) ? "Remove the signal at this point first" :
        Depots.Any(d => d.At == j) ? "A depot stands at this end of track" :
        Claimed(j, true);

    // Only a bend of hundreds of kilometres needs longer to separate.
    private const long LongestLeaving = 2_000_000, Sample = 500;
    // Rails closer than this many metres lie on top of each other.
    private const double OnTop = 0.3;
    // More than rounding can move a joined end.
    private const double Through = 0.02;

    // Follows the tracks beside new track from a joint until it has separated from all of them. Gives the distance from the
    // joint up to which each track may be close, or null if the new track never separates or lies on top of another for more than half of that way.
    // A track counts from where it lies within the clearance of one that already counted, so that the next piece of a line
    // continues the previous one. A track that the other end arrives at keeps its clearance from those and never counts.
    // Track that it crosses does not count close to the crossing.
    private Dictionary<int, long>? Leave(RailPath path, bool backward, List<Cross> crosses)
    {
        long mm = path.LengthMm, most = Math.Min(mm, LongestLeaving);
        var from = path.PointAt(backward ? mm : 0);
        var beside = new List<(double X, double Y)> { (from.X, from.Y) };
        var close = new Dictionary<int, long>();
        long? off = null;
        for (long d = 0; ; d = Math.Min(most, d + Sample))
        {
            long along = backward ? mm - d : d;
            var p = path.PointAt(along);
            var next = new List<(double X, double Y)>();
            bool covered = false, on = false;
            for (int i = 0; i < Tracks.Length; i++)
            {
                if (!Tracks[i].Path.Within(p.X, p.Y, Rules.TrackSpacing) || crosses.Exists(c => c.At.Track == i && Math.Abs(c.FromMm - along) <= CrossingReachMm)) continue;
                var q = Tracks[i].Path.PointAt(Tracks[i].Path.Nearest(p.X, p.Y).Mm);
                if (!beside.Any(b => double.Hypot(b.X - q.X, b.Y - q.Y) < Rules.TrackSpacing)) continue;
                next.Add((q.X, q.Y));
                close[i] = d;
                // Track that ends at the joint lies behind the new track, not beside it.
                if (double.Hypot(from.X - q.X, from.Y - q.Y) < 0.02) continue;
                covered = true;
                on |= double.Hypot(p.X - q.X, p.Y - q.Y) < OnTop;
            }
            if (!on && d > 0) off ??= d;
            // An arc is this far off its track well before half of the way. Track laid over other track is not.
            if (next.Count == 0 && d > 0 || d == most && !covered) return (off ?? d) * 2 > d + 2 * Sample ? null : close;
            if (d == most) return null;
            beside = next;
        }
    }

    // Explains what is in the way of new track, or returns null. Track keeps its clearance from all other track,
    // except from a junction until it has separated from whatever is connected there, and where it crosses other track.
    // It never crosses itself, because its two arcs lie on circles that touch only where the arcs meet.
    private string? Obstacle(RailTrack laid)
    {
        var (path, start, end) = (laid.Path, laid.Start, laid.End);
        long mm = path.LengthMm;
        var crosses = CrossesOf(laid);
        // Whether the new track passes far above or below a place on other track.
        bool Past(RailPose place, long height) => Clear(laid.HeightMm(path.Nearest(place.X, place.Y).Mm), height);
        if (WhyNotCross(crosses, path) is { } refused) return refused;
        var close = crosses.Select(c => (c.FromMm, Tracks: Crossed(c.At))).ToArray();
        var near = start != null ? Leave(path, false, crosses) : [];
        var far = end != null ? Leave(path, true, crosses) : [];
        if (near == null || far == null) return "Track overlap. Curve away from the joined track";
        bool Joined(int track, long d) => near.TryGetValue(track, out long n) && d <= n + Sample || far.TryGetValue(track, out long f) && mm - d <= f + Sample ||
            close.Any(c => Math.Abs(c.FromMm - d) <= CrossingReachMm && c.Tracks.Contains(track));

        for (int i = 0; i < Tracks.Length; i++)
        {
            TrackPoint first = RailMap.Resolve(Tracks, new(i, 0)), last = RailMap.Resolve(Tracks, new(i, Tracks[i].Path.LengthMm));
            // Track may not cover an open end that lies close to its junction, nor run through a junction that it does not join.
            foreach (var tip in new[] { first, last })
                if (tip != start && tip != end && PoseAt(tip) is var p && path.Within(p.X, p.Y, Map.Sides(tip) is (true, true) ? Through : 1) && !Past(p, HeightMm(tip))) return "Track overlap";
            // A junction needs a place where the tracks beside it have already left the rails.
            foreach (var joint in new[] { start, end }.OfType<TrackPoint>())
                if (joint.Track != i && joint != first && joint != last && PoseAt(joint) is var p && Tracks[i].Path.Within(p.X, p.Y, Through) &&
                    !Clear(Tracks[i].HeightMm(Tracks[i].Path.Nearest(p.X, p.Y).Mm), HeightMm(joint)))
                    return "Too close to another junction";
        }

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
            safe = safe && !Yards.Any(y => y.FromGoods(centre.X, centre.Y) <= Yard.GoodsGap + reach);
            for (int i = 0; safe && i < Tracks.Length; i++)
                safe = !Tracks[i].Path.Within(centre.X, centre.Y, Rules.TrackSpacing + reach);
            if (safe) return null;
            if (last - first > 32) return Check(first, mid) ?? Check(mid + 1, last);
            for (long index = first; index <= last; index++)
            {
                long d = Math.Min(mm, index * 500);
                var p = path.PointAt(d);
                if (!Inside(p.X, p.Y)) return "Outside build area";
                if (Yards.FirstOrDefault(y => y.FromGoods(p.X, p.Y) < Yard.GoodsGap) is { } yard) return $"The goods of freight yard {yard.Id} are in the way";
                bool open = d == 0 && start == null || d == mm && end == null;
                for (int i = 0; i < Tracks.Length; i++)
                    if ((open || !Joined(i, d)) && Tracks[i].Path.Within(p.X, p.Y, Rules.TrackSpacing) &&
                        !Clear(laid.HeightMm(d), Tracks[i].HeightMm(Tracks[i].Path.Nearest(p.X, p.Y).Mm))) return "Track overlap";
            }
            return null;
        }
        return Check(0, (mm + 499) / 500);
    }

    // Checks the climb and the land under new track. Lakes stop it, and so does rock unless the track lies above it. Hills are cut as far as the
    // rules allow. Above the land there is no limit, because high track stands on a bridge.
    // Rock and water come first, because no other place for the ends would help.
    private string? Terrain(RailTrack track, out long cut, out long fill)
    {
        (cut, fill) = (0, 0);
        long mm = track.Path.LengthMm;
        if (Land.IsEmpty && track.HighestMm() == 0 && track.LowestMm() == 0) return null;
        string? digging = null;
        for (long index = 0; index <= (mm + 999) / 1000; index++)
        {
            long at = Math.Min(mm, index * 1000);
            var p = track.Path.PointAt(at);
            var land = Land.At(p.X, p.Y);
            long above = track.HeightMm(at) - (long)Math.Round(land.Height * 1000);
            if (land.Rock && above <= 0) return "Rock. Go around it or pass above it";
            if (land.Water) return "Water. Go around it";
            (cut, fill) = (Math.Max(cut, -above), Math.Max(fill, above));
            // Shaping land first does not let track go deeper.
            if (Land != Natural) above = track.HeightMm(at) - Natural.HeightMm(p.X, p.Y);
            if (above < -Rules.MaxDigging * 1000L) digging ??= $"More than {Rules.MaxDigging} m below the natural land. End the track sooner or higher";
        }
        // Rounds up, so the number never looks permitted when it is not.
        decimal steepest = 0;
        foreach (var (from, to) in track.Slopes())
            if (Math.Abs(to.HeightMm - from.HeightMm) * 100 > Rules.MaxSlope * (to.AtMm - from.AtMm)) steepest = Math.Max(steepest, Math.Abs(to.HeightMm - from.HeightMm) * 1000m / (to.AtMm - from.AtMm));
        if (steepest > 0) return $"Too steep, {Math.Ceiling(steepest) / 10:F1}%. The limit is {Rules.MaxSlope}%";
        return digging;
    }

    // Earthworks use as much energy as this many millimetres of track. Every metre below or above the land adds a share to the
    // track there, but the first one is free. Each metre of track is measured in its middle.
    private long EarthworksMm(RailTrack track)
    {
        if (Land.IsEmpty && track.HighestMm() == 0 && track.LowestMm() == 0) return 0;
        long mm = track.Path.LengthMm, moved = 0;
        for (long from = 0; from < mm; from += 1000)
        {
            long part = Math.Min(1000, mm - from), at = from + part / 2;
            var p = track.Path.PointAt(at);
            moved += Math.Max(0, Math.Abs(track.HeightMm(at) - Land.HeightMm(p.X, p.Y)) - FreeDiggingMm) * part;
        }
        return moved / 1000 * DiggingPercent / 100;
    }

    // Millimetres of level track that would use as much energy. It depends only on the track and the land below it, so nothing is saved.
    private long WorthMm(RailTrack track) => track.Path.LengthMm + EarthworksMm(track);

    // Returns an explanation if nothing was placed.
    public string? Place(BuildPoint from, BuildPoint to, bool grid = false, bool follow = false) => Place(Preview(from, to, grid, follow));
    public string? PlaceStraight(BuildPoint from, BuildPoint to, bool grid = false, bool follow = false) => Place(PreviewStraight(from, to, grid, follow));
    public string? PlaceCurve(BuildPoint from, BuildPoint corner, BuildPoint side, bool grid = false, bool follow = false) => Place(PreviewCurve(from, corner, side, grid, follow));

    private string? Place(Proposal plan)
    {
        if (!plan.Valid) return plan.Error;
        Change(Tracks.Add(plan.Laid), Signals);
        return null;
    }

    // Removes the latest track with its signals. Earlier track never depends on it.
    public string? Undo()
    {
        if (Tracks.IsEmpty) return "Nothing to undo.";
        if (Depots.Any(d => d.At.Track == Tracks.Length - 1)) return "Remove the depot on the latest track first.";
        var latest = new TrackPart(Tracks.Length - 1, 0, Tracks[^1].Path.LengthMm);
        if ((Claimed(latest) ?? ClaimedAcross(latest)) is { } claimed) return claimed;
        Change(Tracks.RemoveAt(Tracks.Length - 1), Signals.RemoveAll(s => s.At.Track == Tracks.Length - 1));
        return null;
    }

    // Where a new signal would stand, or why it cannot. Changes nothing.
    public (TrackPoint? At, string? Error) PreviewSignal(BuildPoint point)
    {
        if (Nearest(point) is not { } at) return (null, $"No track within {Rules.Snap} m.");
        if (Map.Sides(at) != null)
            return (at, Signals.Any(s => s.At == at) ? "There is already a signal here." : "Place the signal beside the junction or end of track, not on it.");
        if (Map.Crossings.Any(c => Near(c.First) || Near(c.Second))) return (at, "Place the signal beside the crossing, not on it.");
        return (at, Claimed(at));

        bool Near(TrackPoint crossing) => crossing.Track == at.Track && Math.Abs(crossing.AtMm - at.AtMm) < CrossingSignalMm;
    }

    // Places a signal at the nearest point of track. Towards makes it one-way, for trains heading to that side.
    // A path signal always faces the trains that head there.
    public string? AddSignal(BuildPoint point, BuildPoint? towards = null, SignalKind kind = SignalKind.Block)
    {
        var (place, error) = PreviewSignal(point);
        if (error != null || place is not { } at) return error;
        if (kind != SignalKind.Block && towards == null) return "Choose which way trains head that this path signal faces.";
        var way = SignalWay.Both;
        if (towards is { } goal)
        {
            var pose = PoseAt(at);
            double ahead = (goal.X - pose.X) * Math.Cos(pose.Angle) + (goal.Y - pose.Y) * Math.Sin(pose.Angle);
            if (Math.Abs(ahead) < 0.001) return "Choose a point ahead or behind along the track to set the direction.";
            way = ahead > 0 ? SignalWay.Forward : SignalWay.Backward;
        }
        Change(Tracks, Signals.Add(new(at, way, kind)));
        return null;
    }

    // Changes the permitted direction of the nearest signal in place. Two-way, then along the track as it was built,
    // then against it, then two-way again. A path signal turns round, then becomes one-way, turns round again and starts over.
    public string? TurnSignal(BuildPoint point)
    {
        int found = SignalNear(point);
        if (found < 0) return $"No signal within {Rules.Snap} m.";
        if (Claimed(Signals[found].At) is { } claimed) return claimed;
        var (way, kind) = (Signals[found].Way, Signals[found].Kind) switch
        {
            (SignalWay.Forward, var same) => (SignalWay.Backward, same),
            (SignalWay.Both, _) => (SignalWay.Forward, SignalKind.Block),
            (_, SignalKind.Block) => (SignalWay.Both, SignalKind.Block),
            (_, SignalKind.Path) => (SignalWay.Forward, SignalKind.OneWayPath),
            _ => (SignalWay.Forward, SignalKind.Path)
        };
        Change(Tracks, Signals.SetItem(found, Signals[found] with { Way = way, Kind = kind }));
        return null;
    }

    public string? RemoveSignal(BuildPoint point)
    {
        int found = SignalNear(point);
        if (found < 0) return $"No signal within {Rules.Snap} m.";
        if ((Claimed(Signals[found].At) ?? Meet([.. Map.BlocksAt(Signals[found].At)])) is { } error) return error;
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
        long? height = null;
        for (int i = 0; i < Tracks.Length; i++)
        {
            var (mm, distance) = Tracks[i].Path.Nearest(point.X, point.Y);
            long here = Tracks[i].HeightMm(mm);
            if (distance > Rules.Snap || !Better(distance, here, limit, height)) continue;
            height = here;
            // Rounding must not separate a place from the end of track where it lies.
            long length = Tracks[i].Path.LengthMm;
            (found, limit) = (new(i, mm < 5 ? 0 : mm > length - 5 ? length : mm), distance);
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
