using System.Collections.Immutable;
using System.Text.Json.Serialization;
using Transport.World;

namespace Transport.Simulation;

// A level area where trains load and unload. On the ground of a place it holds nothing itself. Elsewhere it is a storage with goods of
// the player, in parts of a tonne by resource, see Economy.cs. Numbers are never used again.
//
// Bigger and Farther count the cards that were used on a storage. They are gone when it is removed.
//
// Its middle lies on the track it was placed beside. Along runs with the track and across away from the goods. Goods lie on one
// long side and the rest is for track. Which tracks it serves follows from the map, see RailMap.YardTracks.
public sealed record Yard(int Id, double X, double Y, double Angle, long HeightMm, ImmutableArray<long> Stock, int Bigger = 0, int Farther = 0)
{
    // Tonnes of every good that a storage holds, and the metres from the middle of the city within which the city takes them.
    [JsonIgnore] public int Capacity => Railway.StorageHolds + Railway.BiggerHolds * Bigger;
    [JsonIgnore] public int Reach => Railway.StorageRange + Railway.FartherRange * Farther;

    // Metres. Three tracks fit beside each other.
    public const int Length = 80, Width = 45;
    // Where the goods begin and end across the yard, and the far edge.
    public const int GoodsFrom = -20, GoodsTo = -5, Edge = GoodsFrom + Width;
    // The middle of a track keeps this far from the goods and from the far edge.
    internal const double GoodsGap = 2.5;
    // How much the land and the rails may differ in height from the yard.
    internal const long LevelMm = 2000;
    // A little more than rounding can move a place.
    private const double Rounding = 0.02;

    public RailPose PlaceAt(double along, double across) => new RailPose(X + along * Math.Cos(Angle), Y + along * Math.Sin(Angle), Angle).Offset(across);
    public (double Along, double Across) Within(double x, double y)
    {
        var (sin, cos) = Math.SinCos(Angle);
        return ((x - X) * cos + (y - Y) * sin, (y - Y) * cos - (x - X) * sin);
    }

    // The outline, one corner after another.
    [JsonIgnore] public ImmutableArray<RailPose> Corners => [PlaceAt(-Length / 2, GoodsFrom), PlaceAt(Length / 2, GoodsFrom), PlaceAt(Length / 2, Edge), PlaceAt(-Length / 2, Edge)];

    // Distance from the whole yard or only its goods, 0 inside.
    internal double From(double x, double y) => Distance(x, y, Edge);
    internal double FromGoods(double x, double y) => Distance(x, y, GoodsTo);
    private double Distance(double x, double y, double edge)
    {
        var (along, across) = Within(x, y);
        return double.Hypot(Math.Max(0, Math.Abs(along) - Length / 2), Math.Max(0, Math.Max(GoodsFrom - across, across - edge)));
    }

    // Whether the middle of a track may run here.
    internal bool Holds(double x, double y) => Within(x, y) is var (along, across) && Math.Abs(along) <= Length / 2 + Rounding && InLane(across);
    private static bool InLane(double across) => across >= GoodsTo + GoodsGap - Rounding && across <= Edge - GoodsGap + Rounding;

    // Whether two yards lie on top of each other. They do unless a side of one separates them.
    internal bool Overlaps(Yard other) => !Apart(this, other) && !Apart(other, this);
    private static bool Apart(Yard a, Yard b)
    {
        var corners = b.Corners.Select(c => a.Within(c.X, c.Y)).ToArray();
        return corners.All(c => c.Along <= -Length / 2) || corners.All(c => c.Along >= Length / 2) || corners.All(c => c.Across <= GoodsFrom) || corners.All(c => c.Across >= Edge);
    }

    // Places where track crosses one short end between the goods and the far edge.
    internal IEnumerable<TrackPoint> Crossings(ImmutableArray<RailTrack> tracks, bool last)
    {
        double end = last ? Length / 2 : -Length / 2;
        var middle = PlaceAt(end, (GoodsTo + Edge) / 2.0);
        for (int i = 0; i < tracks.Length; i++)
        {
            long before = 0;
            foreach (var span in tracks[i].Path.Spans)
            {
                if (span.Within(middle.X, middle.Y, (Edge - GoodsTo) / 2.0 + 1))
                    foreach (double metres in Reaches(span, end))
                    {
                        long mm = Math.Clamp((long)Math.Round(metres * 1000), 0, span.LengthMm);
                        var p = span.At(mm);
                        if (InLane(Within(p.X, p.Y).Across)) yield return new(i, before + mm);
                    }
                before += span.LengthMm;
            }
        }
    }

    // Distances along a straight or an arc at which it is so far along the yard. An arc can be there twice.
    private IEnumerable<double> Reaches(RailSpan span, double end)
    {
        double heading = span.Start.Angle - Angle, missing = end - Within(span.Start.X, span.Start.Y).Along, length = span.LengthMm / 1000d;
        if (span.Curvature == 0)
        {
            double at = missing / Math.Cos(heading);
            if (Math.Abs(Math.Cos(heading)) > 1e-9 && at > -0.001 && at < length + 0.001) yield return at;
            yield break;
        }
        double sine = Math.Sin(heading) + span.Curvature * missing;
        if (Math.Abs(sine) > 1) yield break;
        foreach (double angle in new[] { Math.Asin(sine), Math.PI - Math.Asin(sine) })
        {
            double turn = (angle - heading) * Math.Sign(span.Curvature) % Math.Tau;
            if (turn < 0) turn += Math.Tau;
            double at = turn / Math.Abs(span.Curvature), circle = Math.Tau / Math.Abs(span.Curvature);
            if (at > circle - 0.001) at -= circle;
            if (at < length + 0.001) yield return at;
        }
    }

    // Lines along the yard. Clients make the ground level around them.
    [JsonIgnore] public IEnumerable<RailPath> Ground => new[] { -16, -9, 5, 15, 21 }.Select(across => new RailPath(PlaceAt(-Length / 2, across), (Length * 1000L, 0)));
}

// Where a yard would stand, the place and tracks it would serve, and why it cannot stand there. Without a place it is a storage and Price is
// its cost in energy.
public sealed record YardPlan(Yard? Yard, ActorState? Place, int Price, ImmutableArray<YardTrack> Served, ImmutableArray<YardTrack> Unserved, string? Error);

// Freight yards.
public sealed partial class Railway
{
    public ImmutableArray<Yard> Yards { get; private set; } = [];
    private int nextYard = 1;

    public Yard? YardWith(int id) => Yards.FirstOrDefault(y => y.Id == id);
    private static string NoYard(int id) => $"There is no freight yard {id}.";

    // The yard that covers a place.
    public Yard? YardAt(BuildPoint point) => Yards.FirstOrDefault(y => y.From(point.X, point.Y) == 0);

    // How far from track a yard may be placed.
    public int YardReach => BesideReach;

    // The goods lie on the side of the track where the point is.
    public YardPlan PreviewYard(BuildPoint point) => PreviewYard(point, false);
    private YardPlan PreviewYard(BuildPoint point, bool free)
    {
        TrackPoint? found = null;
        double limit = YardReach;
        for (int i = 0; i < Tracks.Length; i++)
        {
            var (mm, distance) = Tracks[i].Path.Nearest(point.X, point.Y);
            if (distance > limit || found != null && distance >= limit) continue;
            (found, limit) = (new(i, mm), distance);
        }
        if (found is not { } at) return new(null, null, 0, [], [], $"No track within {YardReach} m.");
        var pose = PoseAt(at);
        bool left = (point.Y - pose.Y) * Math.Cos(pose.Angle) - (point.X - pose.X) * Math.Sin(pose.Angle) >= 0;
        if (left) pose = pose.Reversed;
        var yard = new Yard(nextYard, pose.X, pose.Y, pose.Angle, HeightMm(at), [.. Industry.Resources.Select(_ => 0L)]);
        var map = new RailMap(Tracks, Signals, [.. Yards, yard]);
        var place = PlaceOf(yard);
        int price = place != null || free || !Rules.Industry ? 0 : StoragePrice;
        return new(yard, place, price, [.. map.YardTracks.Where(t => t.Yard == yard.Id)], [.. map.UnservedTracks.Where(t => t.Yard == yard.Id)], WhyNot(yard) ?? TooDear(price));
    }

    private string? WhyNot(Yard yard)
    {
        if (yard.Corners.Any(c => !Inside(c.X, c.Y))) return "Outside build area.";
        if (Yards.FirstOrDefault(yard.Overlaps) is { } other) return $"Freight yard {other.Id} is in the way.";
        if (Industry.Actors.FirstOrDefault(a => yard.From(a.X, a.Y) < Industry.Footprint) is { } actor) return $"{actor.Kind.Title()} {actor.Id} is in the way.";
        var goods = yard.PlaceAt(0, (Yard.GoodsFrom + Yard.GoodsTo) / 2.0);
        RailTrack[] near = [.. Tracks.Where(t => t.Path.Within(goods.X, goods.Y, Yard.Length / 2 + Yard.GoodsTo - Yard.GoodsFrom))];
        for (int along = -Yard.Length / 2; along <= Yard.Length / 2; along++)
            for (int across = Yard.GoodsFrom; across <= Yard.GoodsTo; across++)
            {
                var p = yard.PlaceAt(along, across);
                if (near.Any(t => t.Path.Within(p.X, p.Y, Yard.GoodsGap))) return "Other track lies where the goods would be. Point at the other side.";
            }
        for (int along = -Yard.Length / 2; along <= Yard.Length / 2; along += 5)
            for (int across = Yard.GoodsFrom; across <= Yard.Edge; across += 5)
            {
                var p = yard.PlaceAt(along, across);
                var land = Land.At(p.X, p.Y);
                if (!land.Usable) return land.Water ? "Water is in the way." : "Rock is in the way.";
                if (Math.Abs(land.Height * 1000 - yard.HeightMm) > Yard.LevelMm) return $"The ground is not level. A freight yard needs {Yard.Length} by {Yard.Width} m of nearly level land.";
            }
        return ClaimedBeside(yard);
    }

    // Building or removing a yard divides or joins the pieces of track that cross its short ends.
    private string? ClaimedBeside(Yard yard) => yard.Crossings(Tracks, false).Concat(yard.Crossings(Tracks, true)).Select(at => Claimed(at)).FirstOrDefault(c => c != null);

    public string? AddYard(BuildPoint point)
    {
        var plan = PreviewYard(point);
        if (plan.Error != null) return plan.Error;
        Pay(plan.Price);
        Yards = Yards.Add(plan.Yard!);
        nextYard++;
        Change(Tracks, Signals);
        return null;
    }

    public string? RemoveYard(int id)
    {
        if (YardWith(id) is not { } yard) return NoYard(id);
        if (Routes.FirstOrDefault(r => r.Stops.Any(s => s.Yard == id)) is { } user) return $"The route {NameOf(user)} stops here. Change or remove it first.";
        if (yard.Stock.Any(t => t >= Industry.Tonne)) return "Your goods lie here. Take them away or use them first.";
        bool storage = Rules.Industry && PlaceOf(yard) == null;
        if (storage && Storages.Count() == 1) return "This is your last storage. Build another one first.";
        if (ClaimedBeside(yard) is { } claimed) return claimed;
        Yards = Yards.Remove(yard);
        if (storage) Refund(StoragePrice);
        Change(Tracks, Signals);
        return null;
    }

    // What new track would change in the yards it runs through: tracks where trains could stop, and why they could not on others.
    // Map knows the new track.
    public (ImmutableArray<YardTrack> Served, string? Hint, RailMap Map) PreviewYards(params ReadOnlySpan<Proposal> plan)
    {
        var added = ImmutableArray.CreateBuilder<RailTrack>();
        foreach (var p in plan)
        {
            if (!p.Valid) return ([], null, Map);
            added.Add(new(p.Path!, p.Start, p.End, p.StartHeightMm, p.EndHeightMm));
        }
        // Half of the diagonal of a yard, measured from the middle of all of it.
        double reach = double.Hypot(Yard.Length, Yard.Width) / 2;
        Yard[] near = [.. Yards.Where(y => y.PlaceAt(0, (Yard.GoodsFrom + Yard.Edge) / 2.0) is var m && added.Any(t => t.Path.Within(m.X, m.Y, reach)))];
        if (near.Length == 0) return ([], null, Map);
        var map = new RailMap([.. Tracks, .. added], Signals, near);
        var known = Map.YardTracks.Concat(Map.UnservedTracks).Select(Facts).ToHashSet();
        // Of a track with a problem at both ends the first one is enough.
        string? hint = map.UnservedTracks.FirstOrDefault(t => !known.Contains(Facts(t)))?.Problem;
        ImmutableArray<YardTrack> served = [.. map.YardTracks.Where(t => !known.Contains(Facts(t)))];
        if (hint == null && served.IsEmpty && near.Any(y => added.Any(t => y.Holds(t.Path.PointAt(0).X, t.Path.PointAt(0).Y) && y.Holds(t.Path.PointAt(t.Path.LengthMm).X, t.Path.PointAt(t.Path.LengthMm).Y))))
            hint = "Track must run from one end of the yard to the other";
        return (served, hint, map);

        static (int, TrackPoint, string?) Facts(YardTrack t) => (t.Yard, new(t.Legs[0].Track, t.Legs[0].FromMm), t.Problem);
    }
}
