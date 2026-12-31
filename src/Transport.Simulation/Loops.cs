using Transport.World;

namespace Transport.Simulation;

// Turning loops and circles. Both are ordinary track.
public sealed partial class Railway
{
    // The widest loop and circle, in metres.
    public const int WidestLoop = 1000;

    // The open end of track that a point refers to, and the direction in which new track leaves it.
    private (TrackPoint At, RailPose Out)? OpenEnd(BuildPoint point) => OpenEnds.Select(e => (At: e, Out: Headings(e)[0]))
        .Select(e => (e.At, e.Out, Distance: double.Hypot(e.Out.X - point.X, e.Out.Y - point.Y)))
        .Where(e => e.Distance <= Rules.Snap).OrderBy(e => e.Distance).Select(e => ((TrackPoint, RailPose)?)(e.At, e.Out)).FirstOrDefault();

    private int WholeSteps(double metres) => (int)Math.Ceiling(metres / Rules.Step - 1e-6) * Rules.Step;
    // Metres between two parallel tracks. Positive if the second one lies toward greater angles.
    private static double Apart(RailPose a, RailPose b) => (b.Y - a.Y) * Math.Cos(a.Angle) - (b.X - a.X) * Math.Sin(a.Angle);
    private int LeastLoop(double apart) => WholeSteps(Math.Max(2 * Rules.MinRadius, Math.Abs(apart)));

    // How wide a loop is that reaches about as far from two open ends as the pointer.
    public int LoopWidth(BuildPoint first, BuildPoint second, BuildPoint pointer)
    {
        if (OpenEnd(first) is not var (_, a) || OpenEnd(second) is not var (_, b)) return 2 * Rules.MinRadius;
        double far = double.Hypot(pointer.X - (a.X + b.X) / 2, pointer.Y - (a.Y + b.Y) / 2);
        // A large loop is this much longer than wide.
        int wide = (int)Math.Round(Math.Min(far, 2 * WidestLoop) * 2 / (1 + Math.Sqrt(3)) / Rules.Step) * Rules.Step;
        return Math.Max(LeastLoop(Apart(a, b)), Math.Min(WidestLoop, wide));
    }

    // An even loop between the open ends of two parallel tracks. Both tracks bend outward and meet in one large arc, all with the
    // same radius. If one track ends sooner, it goes on straight first. Without a width it is as small as possible.
    public Proposal PreviewLoop(BuildPoint first, BuildPoint second, int? width = null)
    {
        static Proposal Reject(string reason) => new(null, null, null, reason);
        if (OpenEnd(first) is not var (start, a)) return Reject($"No open end of track within {Rules.Snap} m of the start");
        if (OpenEnd(second) is not var (end, b)) return Reject($"No open end of track within {Rules.Snap} m of the end");
        if (start == end) return Reject("Choose the open end of another track beside this one");
        if (Math.Cos(a.Angle - b.Angle) <= MissAngle) return Reject("Both tracks must run beside each other and end on the same side");
        double apart = Apart(a, b), gap = Math.Abs(apart), ahead = (b.X - a.X) * Math.Cos(a.Angle) + (b.Y - a.Y) * Math.Sin(a.Angle);
        if (gap < Rules.TrackSpacing) return Reject("These tracks are too close together");
        int least = LeastLoop(apart), wide = width ?? least;
        if (wide < least || wide > Math.Max(least, WidestLoop) || wide % Rules.Step != 0) return Reject($"This loop can be {least} to {Math.Max(least, WidestLoop)} m wide, in steps of {Rules.Step} m");

        double radius = wide / 2.0, side = Math.Sign(apart), outward = Math.Acos(Math.Min(1, (gap / 2 + radius) / wide));
        var pieces = new List<(long, double)>();
        void Straight(double metres) { if ((long)Math.Round(metres * 1000) is > 0 and var mm) pieces.Add((mm, 0)); }
        // The curvature follows from the whole length, so that the angle is exact.
        void Turn(double angle) { if ((long)Math.Round(Math.Abs(angle) * radius * 1000) is > 0 and var mm) pieces.Add((mm, angle * 1000 / mm)); }
        Straight(ahead);
        Turn(-side * outward);
        // One arc turns by half a circle at most.
        Turn(side * (Math.PI / 2 + outward));
        Turn(side * (Math.PI / 2 + outward));
        Turn(-side * outward);
        Straight(-ahead);
        var path = new RailPath(a, [.. pieces]);
        bool meets = RailCurve.Meets(path.PointAt(path.LengthMm), b.Reversed);
        return Weigh(Choose(start, a, end, b.Reversed, () => meets ? [path] : [], null, 0.02));
    }

    // Where a circle starts. In open ground that is always a point of the grid. The grid only moves a start on track.
    public Guide AimCircle(BuildPoint from, BuildPoint opposite, bool grid = false) =>
        Aim(from, opposite) is { At: null } open ? open : Aim(from, opposite, null, grid);

    // A circle through one place, as two halves. On track it touches that track and lies on the side of the second point.
    // In open ground that point is on its opposite side, in whole steps of the angle.
    public Plan PlanCircle(BuildPoint from, BuildPoint opposite, bool grid = false)
    {
        var guide = AimCircle(from, opposite, grid);
        var pose = guide.At == null ? guide.Start with { Angle = guide.Start.Angle - Math.PI / 2 } : guide.Start;
        double off = guide.At == null ? guide.First : Apart(pose, new(opposite.X, opposite.Y, 0)), side = off < 0 ? -1 : 1;
        int wide = Math.Clamp((int)Math.Round(Math.Min(Math.Abs(off), WidestLoop) / Rules.Step) * Rules.Step, WholeSteps(2 * Rules.MinRadius), WidestLoop);

        long quarter = (long)Math.Round(Math.PI / 2 * wide / 2 * 1000);
        (long, double)[] bends = [(quarter, side * Math.PI / 2 * 1000 / quarter), (quarter, side * Math.PI / 2 * 1000 / quarter)];
        var there = new RailPath(pose, bends);
        var middle = there.PointAt(there.LengthMm);
        var back = new RailPath(middle, bends);

        // The far side can touch other track too. A train has to be able to reach it from the circle and to go on.
        long level = Land.HeightMm(middle.X, middle.Y);
        var (far, farError) = Meeting(middle, level);
        if (far != null && Meeting(middle.Reversed, level) is (null, var other)) farError ??= other;
        long near = guide.At is { } at ? HeightMm(at) : Land.HeightMm(pose.X, pose.Y), high = far is { } f ? HeightMm(f) : level;
        string? error = farError ?? Barred(guide.At) ?? Barred(far);
        var parts = new List<Proposal>();
        foreach (var (path, start, end, low, top) in new[] { (there, guide.At, far, near, high), (back, far, guide.At, high, near) })
        {
            long cut = 0, fill = 0;
            error ??= Obstacle(new(path, start, end, low, top)) ?? Terrain(new(path, null, null, low, top), out cut, out fill);
            // The second half joins the first one, which will be the latest track by then.
            parts.Add(parts.Count == 0 ? new(path, start, end, null, low, top, cut, fill) :
                new(path, start ?? new(Tracks.Length, there.LengthMm), end ?? new(Tracks.Length, 0), null, low, top, cut, fill));
        }
        return Weigh(new Plan([.. parts], error ?? Meet(BlocksReached([new(there, null, null, near, high), new(back, null, null, high, near)], guide.At, far))));
    }

    // Return an explanation if nothing was placed.
    public string? PlaceLoop(BuildPoint first, BuildPoint second, int? width = null) => Place(PreviewLoop(first, second, width));
    public string? PlaceCircle(BuildPoint from, BuildPoint opposite, bool grid = false) => Place(PlanCircle(from, opposite, grid));
}
