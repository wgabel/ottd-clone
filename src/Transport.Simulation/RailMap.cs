using System.Collections.Immutable;
using Transport.World;

namespace Transport.Simulation;

// Track numbers are zero-based positions in Railway.Tracks. Distances run from the start of the track.
public readonly record struct TrackPoint(int Track, long AtMm);

// Height of the rails at a distance from the start of a track.
public readonly record struct HeightPoint(long AtMm, long HeightMm);

// Start and End name the earlier track that this one joins there, or null.
// Heights are those of the rails at both ends. Bends are the places between them, in order, where the slope changes. From one of
// all these places to the next track climbs evenly.
public sealed record RailTrack(RailPath Path, TrackPoint? Start, TrackPoint? End, long StartHeightMm = 0, long EndHeightMm = 0)
{
    public ImmutableArray<HeightPoint> Bends { get; init => field = value.IsDefault ? [] : value; } = [];

    public long HeightMm(long at)
    {
        HeightPoint from = new(0, StartHeightMm), to = new(Path.LengthMm, EndHeightMm);
        if (!Bends.IsEmpty)
        {
            // The first bend that does not lie before this place.
            int low = 0, high = Bends.Length;
            while (low < high)
            {
                int middle = (low + high) / 2;
                if (Bends[middle].AtMm < at) low = middle + 1; else high = middle;
            }
            if (low > 0) from = Bends[low - 1];
            if (low < Bends.Length) to = Bends[low];
        }
        return from.HeightMm + (long)Math.Round((decimal)(to.HeightMm - from.HeightMm) * (at - from.AtMm) / (to.AtMm - from.AtMm));
    }

    // The even slopes from the start to the end.
    public IEnumerable<(HeightPoint From, HeightPoint To)> Slopes()
    {
        var from = new HeightPoint(0, StartHeightMm);
        foreach (var bend in Bends)
        {
            yield return (from, bend);
            from = bend;
        }
        yield return (from, new(Path.LengthMm, EndHeightMm));
    }

    // In percent, always positive.
    public double Steepest() => Slopes().Max(s => Math.Abs(s.To.HeightMm - s.From.HeightMm) * 100d / (s.To.AtMm - s.From.AtMm));
    // The same for a train of this length, whose slope is measured from its front to its rear.
    public double SteepestFor(long trainMm)
    {
        if (Bends.IsEmpty) return Steepest();
        long mm = Path.LengthMm;
        if (mm <= trainMm) return Math.Abs(EndHeightMm - StartHeightMm) * 100d / mm;
        // The most is reached where one end of the train stands on a place where the slope changes.
        return Slopes().SelectMany(s => new[] { Math.Min(s.From.AtMm, mm - trainMm), Math.Max(0, s.To.AtMm - trainMm) }).Max(at => Math.Abs(HeightMm(at + trainMm) - HeightMm(at))) * 100d / trainMm;
    }
    public long HighestMm() => Bends.Select(b => b.HeightMm).Append(StartHeightMm).Append(EndHeightMm).Max();
    public long LowestMm() => Bends.Select(b => b.HeightMm).Append(StartHeightMm).Append(EndHeightMm).Min();

    // A stretch of this track, which joins nothing.
    public RailTrack Part(long from, long to) => new(Path.Part(from, to), null, null, HeightMm(from), HeightMm(to))
        { Bends = [.. Bends.Where(b => b.AtMm > from && b.AtMm < to).Select(b => b with { AtMm = b.AtMm - from })] };
    // The same track laid from its end, which joins nothing.
    public RailTrack Reversed() => new(Path.Reversed(), null, null, EndHeightMm, StartHeightMm) { Bends = [.. Bends.Reverse().Select(b => b with { AtMm = Path.LengthMm - b.AtMm })] };
    // Another shape beside this one with the same heights. Places on the inside of a bend are closer together.
    public RailTrack Along(RailPath path) => new(path, null, null, StartHeightMm, EndHeightMm)
        { Bends = [.. Bends.Select(b => b with { AtMm = (long)Math.Round((decimal)b.AtMm * path.LengthMm / Path.LengthMm) })] };
}

// Which way trains may pass, relative to the direction in which the track was built.
public enum SignalWay { Both, Forward, Backward }

// A block signal lets a train in when the whole block behind it is empty. A path signal needs only a free path through it.
// Way is the side that a path signal faces, never both. Trains from behind pass it as if it were not there, unless it is one-way.
public enum SignalKind { Block, Path, OneWayPath }
public sealed record RailSignal(TrackPoint At, SignalWay Way, SignalKind Kind = SignalKind.Block)
{
    public bool IsPath => Kind != SignalKind.Block;
}

// Part of a track between two neighbouring joints, signals or ends.
public readonly record struct TrackPiece(int Track, long FromMm, long ToMm, int Block)
{
    public long LengthMm => ToMm - FromMm;
}

// Leg runs backward along its track when ToMm is smaller than FromMm.
public readonly record struct RouteLeg(int Track, long FromMm, long ToMm, int Block);
public sealed record RailRoute(ImmutableArray<RouteLeg> Legs, long LengthMm);

// Track inside a freight yard. Without a problem it runs from one short end to the other and trains stop there with their
// front at either end. Otherwise Problem says why they cannot, and Legs lead from a short end to where that shows.
public sealed record YardTrack(int Yard, ImmutableArray<RouteLeg> Legs, string? Problem);

// What a train meets at the far end of a piece. Through means that there is exactly one way on and no signal.
// The back of a path signal does not count as a signal.
internal enum Ahead { Through, Junction, Signal, End }

// How a train takes the pieces of a way when it goes on. Near is the rest of a block that it holds whole, Next the first
// stretch of another one and Path a path that it shares a block with. None is beyond what it takes now.
internal enum Claim { Near, Next, Path, None }

// Connections and blocks derived from track and signals. Immutable, so any reader may keep it. Never saved.
//
// Every place where pieces meet is a node with two sides. A train that arrives from one side leaves on the other,
// so it never reverses. A junction has several pieces on a side. A signal is a node with one piece on each side.
public sealed class RailMap
{
    private readonly record struct Contact(int Piece, bool AtEnd);
    private sealed class Node
    {
        public readonly List<Contact> Before = [], After = [];
        public SignalWay? Signal;
        public SignalKind Kind;
        // Number of a junction, or -1.
        public int Junction = -1;
        // The same place on tracks that cross here. Trains cannot change between them.
        public readonly List<Node> Across = [];
        // After is the side from which a train arrives, so from there it runs backward.
        public bool Faces(bool after) => Signal is { } way && way != (after ? SignalWay.Forward : SignalWay.Backward);
        public bool Bars(bool after) => Signal != null && Kind != SignalKind.Path && !Faces(after);
        public List<Contact> Side(bool after) => after ? After : Before;
    }

    private readonly ImmutableArray<RailTrack> tracks;
    private readonly Dictionary<TrackPoint, Node> nodes = [];
    // Node and side at both ends of each piece.
    private readonly List<(Node Node, bool After)> starts = [], ends = [];
    private readonly int[] firstPiece;
    // Places on tracks that cross others, each with the same place on an earlier track.
    private readonly Dictionary<TrackPoint, TrackPoint> earlier = [];
    // Where tracks cross.
    public ImmutableArray<(TrackPoint First, TrackPoint Second)> Crossings { get; }
    // Blocks beside a path signal, where trains can hold paths.
    private readonly bool[] shared;

    public ImmutableArray<TrackPiece> Pieces { get; }
    // Where trains can stop in yards, and the track in yards where they cannot.
    public ImmutableArray<YardTrack> YardTracks { get; }
    public ImmutableArray<YardTrack> UnservedTracks { get; }
    // States in which a train arrives at the far end of a yard, by the number of the yard.
    private readonly Dictionary<int, HashSet<int>> stops = [];
    // Blocks are numbered from 0 in the order of their first piece.
    public int BlockCount { get; }

    public RailMap(ImmutableArray<RailTrack> tracks, IEnumerable<RailSignal> signals, IReadOnlyList<Yard>? yards = null)
    {
        this.tracks = tracks;
        ways = new(FindWays);
        var cuts = tracks.Select(t => new SortedSet<long> { 0, t.Path.LengthMm }).ToArray();
        foreach (var track in tracks)
        {
            if (track.Start is { } a) cuts[a.Track].Add(a.AtMm);
            if (track.End is { } b) cuts[b.Track].Add(b.AtMm);
        }
        foreach (var signal in signals)
        {
            cuts[signal.At.Track].Add(signal.At.AtMm);
            (NodeAt(signal.At).Signal, NodeAt(signal.At).Kind) = (signal.Way, signal.Kind);
        }
        // A piece ends wherever it crosses the short end of a yard, whether or not trains can stop there. So the pieces of a
        // track depend only on the track itself and the yards. The block goes on.
        var crossed = (yards ?? []).Select(y => (Yard: y, First: y.Crossings(tracks, false).ToArray(), Last: y.Crossings(tracks, true).ToArray())).ToArray();
        foreach (var (_, first, last) in crossed)
            foreach (var at in first.Concat(last)) cuts[at.Track].Add(at.AtMm);

        // A piece also ends where another track crosses. The block goes on, over both tracks.
        // No point of a track is farther from its middle than half of its length, so most pairs need no closer look.
        var middles = tracks.Select(t => (At: t.Path.PointAt(t.Path.LengthMm / 2), Reach: t.Path.LengthMm / 2000d + 0.01)).ToArray();
        bool Apart(int i, int j) => middles[i] is var a && middles[j] is var b && double.Hypot(a.At.X - b.At.X, a.At.Y - b.At.Y) > a.Reach + b.Reach;
        var crossings = ImmutableArray.CreateBuilder<(TrackPoint, TrackPoint)>();
        for (int i = 0; i < tracks.Length; i++)
            for (int j = i + 1; j < tracks.Length; j++)
                if (!Apart(i, j)) foreach (var (a, b, _) in RailCrossing.Between(tracks[i].Path, tracks[j].Path))
                {
                    // One of them passes over the other on a bridge.
                    if (!Inside(a, tracks[i].Path) || !Inside(b, tracks[j].Path) || Math.Abs(tracks[i].HeightMm(a) - tracks[j].HeightMm(b)) > Railway.CrossingGapMm) continue;
                    cuts[i].Add(a);
                    cuts[j].Add(b);
                    TrackPoint first = new(i, a), second = new(j, b);
                    crossings.Add((first, second));
                    earlier.TryAdd(second, first);
                    NodeAt(first).Across.Add(NodeAt(second));
                    NodeAt(second).Across.Add(NodeAt(first));
                }
        Crossings = crossings.ToImmutable();

        var pieces = new List<(int Track, long From, long To)>();
        firstPiece = new int[tracks.Length + 1];
        for (int t = 0; t < tracks.Length; t++)
        {
            firstPiece[t] = pieces.Count;
            foreach (var (from, to) in cuts[t].Zip(cuts[t].Skip(1)))
            {
                starts.Add(Attach(new(t, from), pieces.Count, false));
                ends.Add(Attach(new(t, to), pieces.Count, true));
                pieces.Add((t, from, to));
            }
        }
        firstPiece[^1] = pieces.Count;

        // A block is everything connected without passing a signal.
        var blocks = new int[pieces.Count];
        Array.Fill(blocks, -1);
        var open = new Stack<int>();
        for (int i = 0; i < blocks.Length; i++)
        {
            if (blocks[i] >= 0) continue;
            blocks[i] = BlockCount;
            open.Push(i);
            while (open.TryPop(out int piece))
                foreach (var (node, _) in new[] { starts[piece], ends[piece] })
                    if (node.Signal == null)
                        foreach (var next in node.Before.Concat(node.After).Concat(node.Across.SelectMany(n => n.Before.Concat(n.After))))
                            if (blocks[next.Piece] < 0)
                            {
                                blocks[next.Piece] = BlockCount;
                                open.Push(next.Piece);
                            }
            BlockCount++;
        }
        Pieces = [.. pieces.Select((p, i) => new TrackPiece(p.Track, p.From, p.To, blocks[i]))];
        shared = new bool[BlockCount];
        int junctions = 0;
        foreach (var node in nodes.Values)
        {
            if (node.Before.Count + node.After.Count > 2) node.Junction = junctions++;
            if (node.Signal == null || node.Kind == SignalKind.Block) continue;
            foreach (var contact in node.Before.Concat(node.After)) shared[blocks[contact.Piece]] = true;
        }
        // For paths a crossing is a junction. All places that belong to it have one number.
        foreach (var (first, second) in Crossings)
        {
            var (a, b) = (nodes[first], nodes[second]);
            int number = a.Junction >= 0 ? a.Junction : b.Junction >= 0 ? b.Junction : junctions++, old = b.Junction;
            if (old >= 0 && old != number) foreach (var node in nodes.Values) if (node.Junction == old) node.Junction = number;
            (a.Junction, b.Junction) = (number, number);
        }

        var served = ImmutableArray.CreateBuilder<YardTrack>();
        var unserved = ImmutableArray.CreateBuilder<YardTrack>();
        foreach (var (yard, first, last) in crossed)
        {
            // Two tracks can meet exactly at the end.
            Node[] near = [.. first.Select(p => nodes[Resolve(tracks, p)]).Distinct()], far = [.. last.Select(p => nodes[Resolve(tracks, p)]).Distinct()];
            var here = stops[yard.Id] = [];
            foreach (var (from, to) in new[] { (near, far), (far, near) })
                foreach (int state in from.SelectMany(n => Enter([.. n.Before, .. n.After])))
                {
                    if (Through(yard, state, from, to) is not var (way, problem)) continue;
                    var track = new YardTrack(yard.Id, [.. way.Select(LegOf)], problem);
                    if (problem != null) unserved.Add(track);
                    else if (from == near)
                    {
                        served.Add(track);
                        here.Add(way[^1]);
                        here.Add(way[0] ^ 1);
                    }
                }
        }
        (YardTracks, UnservedTracks) = (served.ToImmutable(), unserved.ToImmutable());
    }

    // Follows track from one short end of a yard to the other. Null if it leads out of the yard at once.
    private (List<int> Way, string? Problem)? Through(Yard yard, int state, Node[] from, Node[] to)
    {
        var way = new List<int>();
        while (true)
        {
            var piece = Pieces[state / 2];
            var track = tracks[piece.Track];
            way.Add(state);
            // Short enough steps to notice every bend. Track that leaves the yard ends the search at once, however long it is.
            long parts = (piece.LengthMm + 999) / 1000;
            for (long i = 0; i < parts; i++)
            {
                long along = piece.LengthMm * (2 * i + 1) / (2 * parts);
                var p = track.Path.PointAt(state % 2 == 0 ? piece.FromMm + along : piece.ToMm - along);
                if (yard.Holds(p.X, p.Y)) continue;
                return way.Count == 1 && i == 0 ? null : (way, "Track must leave the yard at the other end");
            }
            if (new[] { track.HeightMm(piece.FromMm), track.HeightMm(piece.ToMm) }.Concat(track.Bends.Where(b => b.AtMm > piece.FromMm && b.AtMm < piece.ToMm).Select(b => b.HeightMm)).Any(h => Math.Abs(h - yard.HeightMm) > Yard.LevelMm))
                return (way, "Track must lie on the ground of the yard");
            var (node, after) = FarEnd(state);
            if (to.Contains(node)) return (way, null);
            // Two tracks may join within a millimetre of the end. The search from the inner one of the two places counts.
            if (from.Contains(node) && piece.LengthMm < 10) return null;
            if (node.Side(!after).Count == 0) return (way, "Track must leave the yard at the other end");
            if (node.Before.Count + node.After.Count > 2) return (way, "Junctions must be outside the yard");
            if (node.Across.Count > 0) return (way, "Crossings must be outside the yard");
            state = Enter(node.Side(!after))[0];
        }
    }

    // Evenly spaced places on the rails along track in a yard, with both of its ends.
    public ImmutableArray<(RailPose Pose, long HeightMm)> Along(YardTrack yard, int parts)
    {
        long whole = yard.Legs.Sum(l => Math.Abs(l.ToMm - l.FromMm));
        return [.. Enumerable.Range(0, parts + 1).Select(i => Place(whole * i / parts))];

        (RailPose, long) Place(long at)
        {
            foreach (var leg in yard.Legs)
            {
                long length = Math.Abs(leg.ToMm - leg.FromMm);
                if (at > length) { at -= length; continue; }
                bool forward = leg.FromMm < leg.ToMm;
                long mm = forward ? leg.FromMm + at : leg.FromMm - at;
                var pose = tracks[leg.Track].Path.PointAt(mm);
                return (forward ? pose : pose.Reversed, tracks[leg.Track].HeightMm(mm));
            }
            throw new ArgumentOutOfRangeException(nameof(at));
        }
    }

    private RouteLeg LegOf(int state) => Pieces[state / 2] is var p && state % 2 == 0 ? new(p.Track, p.FromMm, p.ToMm, p.Block) : new(p.Track, p.ToMm, p.FromMm, p.Block);

    // Whether a place on a line is not one of its ends.
    internal static bool Inside(long mm, RailPath path) => mm > 0 && mm < path.LengthMm;

    // One name for the place where tracks cross, whichever track it is on. Any other place keeps its own.
    internal TrackPoint Common(TrackPoint at)
    {
        while (earlier.TryGetValue(at, out var first)) at = first;
        return at;
    }

    private Node NodeAt(TrackPoint point)
    {
        if (!nodes.TryGetValue(point, out var node)) nodes.Add(point, node = new());
        return node;
    }

    // The point that owns a place. A joined end belongs to the earlier track.
    public static TrackPoint Resolve(ImmutableArray<RailTrack> tracks, TrackPoint point)
    {
        var track = tracks[point.Track];
        return point.AtMm == 0 && track.Start is { } start ? start :
            point.AtMm == track.Path.LengthMm && track.End is { } end ? end : point;
    }

    // Sides follow the direction of the track that owns the node.
    private (Node, bool) Attach(TrackPoint place, int piece, bool atEnd)
    {
        var owner = Resolve(tracks, place);
        bool after = !atEnd;
        if (owner != place)
        {
            double leaving = tracks[place.Track].Path.PointAt(place.AtMm).Angle + (atEnd ? 0 : Math.PI);
            after = Math.Cos(leaving - tracks[owner.Track].Path.PointAt(owner.AtMm).Angle) < 0;
        }
        var node = NodeAt(owner);
        node.Side(after).Add(new(piece, atEnd));
        return (node, after);
    }

    // Whether track lies on each side of a joint or end, or null if the point is neither. The end of a yard is
    // neither, although pieces meet there.
    internal (bool Before, bool After)? Sides(TrackPoint point) =>
        Resolve(tracks, point) is var at && nodes.TryGetValue(at, out var node) &&
        !(node is { Signal: null, Before.Count: 1, After.Count: 1 } && at.AtMm > 0 && at.AtMm < tracks[at.Track].Path.LengthMm) ? (node.Before.Count > 0, node.After.Count > 0) : null;

    // Pieces that contain a point, with the distance from the start of the piece.
    private IEnumerable<(int Piece, long Offset)> At(TrackPoint point)
    {
        if (nodes.TryGetValue(Resolve(tracks, point), out var node))
            return node.Before.Concat(node.After).Select(c => (c.Piece, c.AtEnd ? Pieces[c.Piece].LengthMm : 0));
        int piece = Enumerable.Range(firstPiece[point.Track], firstPiece[point.Track + 1] - firstPiece[point.Track])
            .First(i => Pieces[i].ToMm >= point.AtMm);
        return [(piece, point.AtMm - Pieces[piece].FromMm)];
    }

    // Shortest way for a train that never reverses. Trains on the way do not matter here.
    // Towards keeps only departures within a right angle of that heading. Without signals one-way signals let everything pass.
    public RailRoute? FindRoute(TrackPoint from, TrackPoint to, double? towards = null, bool signals = true)
    {
        if (Resolve(tracks, from) == Resolve(tracks, to)) return new([], 0);
        var goals = At(to).ToArray();
        // A state is a piece and the direction of travel. Queue ties resolve by state number.
        var cost = new Dictionary<int, long>();
        var previous = new Dictionary<int, int>();
        var queue = new PriorityQueue<int, (long, int)>();
        long best = long.MaxValue;
        List<(int State, long From, long To)>? found = null;
        bool direct = true;

        void Finish(int state, long begin, long spent)
        {
            bool forward = state % 2 == 0;
            foreach (var (piece, offset) in goals)
            {
                long ahead = forward ? offset - begin : begin - offset;
                if (piece != state / 2 || ahead < 0 || spent + ahead >= best) continue;
                best = spent + ahead;
                found = [(state, begin, offset)];
            }
        }
        void Leave(int state, long spent, int origin)
        {
            var (node, after) = state % 2 == 0 ? ends[state / 2] : starts[state / 2];
            if (signals && node.Bars(after)) return;
            foreach (var next in node.Side(!after))
            {
                int entered = 2 * next.Piece + (next.AtEnd ? 1 : 0);
                if (cost.TryGetValue(entered, out long known) && known <= spent) continue;
                cost[entered] = spent;
                previous[entered] = origin;
                queue.Enqueue(entered, (spent, entered));
            }
        }

        var departures = new List<(int State, long Offset)>();
        foreach (var (piece, offset) in At(from))
            foreach (bool forward in new[] { true, false })
            {
                long length = Pieces[piece].LengthMm, ahead = forward ? length - offset : offset;
                if (ahead == 0) continue;
                double heading = tracks[Pieces[piece].Track].Path.PointAt(Pieces[piece].FromMm + offset).Angle + (forward ? 0 : Math.PI);
                if (towards is { } angle && Math.Cos(heading - angle) <= 1e-9) continue;
                departures.Add((2 * piece + (forward ? 0 : 1), offset));
            }
        foreach (var (state, offset) in departures) Finish(state, offset, 0);
        for (int i = 0; i < departures.Count; i++)
        {
            var (state, offset) = departures[i];
            Leave(state, state % 2 == 0 ? Pieces[state / 2].LengthMm - offset : offset, ~i);
        }
        while (queue.TryDequeue(out int state, out var key))
        {
            if (key.Item1 != cost[state]) continue;
            if (key.Item1 >= best) break;
            long before = best;
            Finish(state, state % 2 == 0 ? 0 : Pieces[state / 2].LengthMm, key.Item1);
            if (best < before) direct = false;
            Leave(state, key.Item1 + Pieces[state / 2].LengthMm, state);
        }
        if (found == null) return null;

        // Walk back from the goal. A negative origin is a departure.
        if (!direct)
        {
            int origin = previous[found[0].State];
            for (; origin >= 0; origin = previous[origin])
                found.Add((origin, origin % 2 == 0 ? 0 : Pieces[origin / 2].LengthMm, origin % 2 == 0 ? Pieces[origin / 2].LengthMm : 0));
            var (first, offset) = departures[~origin];
            found.Add((first, offset, first % 2 == 0 ? Pieces[first / 2].LengthMm : 0));
        }
        found.Reverse();
        return new([.. found.Where(f => f.From != f.To).Select(f => (Piece: Pieces[f.State / 2], f.From, f.To))
            .Select(f => new RouteLeg(f.Piece.Track, f.Piece.FromMm + f.From, f.Piece.FromMm + f.To, f.Piece.Block))], best);
    }

    // Which ways trains can take each piece, seen along its track. Only one-way signals close a way. It is closed if every way on,
    // or every way in, leads through the back of one. Open ends and depots close nothing.
    public ImmutableArray<(bool Forward, bool Backward)> Ways => ways.Value;
    private readonly Lazy<ImmutableArray<(bool Forward, bool Backward)>> ways;

    private ImmutableArray<(bool Forward, bool Backward)> FindWays()
    {
        bool[] ahead = Closed(false), behind = Closed(true);
        // Where a train comes from is the way that it would take in the other direction.
        bool Free(int state) => !ahead[state] && !behind[state ^ 1];
        return [.. Pieces.Select((_, i) => (Free(2 * i), Free(2 * i + 1)))];
    }

    // States from which every way on ends at a one-way signal. Backward the signals count for trains that come toward the piece.
    private bool[] Closed(bool backward)
    {
        var closed = new bool[2 * Pieces.Length];
        var open = new Stack<int>();
        void Close(int state)
        {
            if (closed[state]) return;
            closed[state] = true;
            open.Push(state);
        }
        bool Barred(Node node, bool after) => node.Bars(after != backward) && node.Side(!after).Count > 0;
        for (int state = 0; state < closed.Length; state++)
            if (FarEnd(state) is var (node, after) && Barred(node, after)) Close(state);
        while (open.TryPop(out int state))
        {
            // Everything that leads into this piece.
            var (node, after) = FarEnd(state ^ 1);
            if (!Enter(node.Side(after)).All(s => closed[s])) continue;
            foreach (int before in Enter(node.Side(!after))) Close(before ^ 1);
        }
        return closed;
    }

    // The rest serves trains. A state is twice the number of a piece, plus one for travel against its track.

    private (Node Node, bool After) FarEnd(int state) => state % 2 == 0 ? ends[state / 2] : starts[state / 2];
    private static List<int> Enter(List<Contact> contacts) => [.. contacts.Select(c => 2 * c.Piece + (c.AtEnd ? 1 : 0))];

    internal int BlockOf(int state) => Pieces[state / 2].Block;
    internal bool Shared(int block) => shared[block];
    internal bool HasSignal(TrackPoint at) => nodes.TryGetValue(at, out var node) && node.Signal != null;
    // The signal that a train passes from its front when it enters a piece, or null.
    internal SignalKind? SignalBefore(int state) => FarEnd(state ^ 1) is var (node, after) && node.Faces(!after) ? node.Kind : null;
    // Numbers of the junctions where a train enters and leaves a piece, or -1.
    internal (int From, int To) Junctions(int state) => (FarEnd(state ^ 1).Node.Junction, FarEnd(state).Node.Junction);
    internal IEnumerable<int> BlocksAt(TrackPoint point) => At(point).Select(p => Pieces[p.Piece].Block).Distinct();
    internal int BlockBeside(TrackPoint signal, bool after) => Pieces[nodes[signal].Side(after)[0].Piece].Block;

    internal int? StateOf(TrainLeg leg)
    {
        if (leg.Track < 0 || leg.Track >= tracks.Length) return null;
        int? found = null;
        // The end of a yard can move by a millimetre when a track is cut, because its distances begin elsewhere.
        long least = 5;
        for (int i = firstPiece[leg.Track]; i < firstPiece[leg.Track + 1]; i++)
        {
            long off = Math.Abs(Pieces[i].FromMm - Math.Min(leg.FromMm, leg.ToMm)) + Math.Abs(Pieces[i].ToMm - Math.Max(leg.FromMm, leg.ToMm));
            if (off < least) (found, least) = (2 * i + (leg.FromMm < leg.ToMm ? 0 : 1), off);
        }
        return found;
    }

    // The pieces that a stretch of track consists of now, in the direction of travel, or null. An older save can have
    // fewer pieces, because it knew nothing of crossings.
    internal List<int>? StatesOf(TrainLeg leg)
    {
        if (leg.Track < 0 || leg.Track >= tracks.Length) return null;
        long from = Math.Min(leg.FromMm, leg.ToMm), to = Math.Max(leg.FromMm, leg.ToMm);
        var found = new List<int>();
        for (int i = firstPiece[leg.Track]; i < firstPiece[leg.Track + 1]; i++)
            if (Pieces[i].FromMm > from - 5 && Pieces[i].ToMm < to + 5) found.Add(2 * i + (leg.FromMm < leg.ToMm ? 0 : 1));
        if (found.Count == 0 || Pieces[found[0] / 2].FromMm >= from + 5 || Pieces[found[^1] / 2].ToMm <= to - 5) return null;
        if (leg.FromMm > leg.ToMm) found.Reverse();
        return found;
    }

    internal Ahead AheadOf(int state)
    {
        var (node, after) = FarEnd(state);
        return node.Faces(after) || node.Bars(after) ? Ahead.Signal : node.Side(!after).Count switch { 0 => Ahead.End, 1 => Ahead.Through, _ => Ahead.Junction };
    }

    // States a train may enter after this one, or on leaving an open end of track.
    internal List<int> Exits(int state)
    {
        var (node, after) = FarEnd(state);
        return node.Bars(after) ? [] : Enter(node.Side(!after));
    }
    internal List<int> Exits(TrackPoint end) => Enter([.. nodes[end].Before, .. nodes[end].After]);

    // States in which a train arrives at an end of track, and those in which it can stop in a yard.
    internal IReadOnlySet<int> Arriving(TrackPoint end) => Exits(end).Select(s => s ^ 1).ToHashSet();
    internal IReadOnlySet<int> StopsIn(int yard) => stops.TryGetValue(yard, out var states) ? states : new HashSet<int>();

    // Shortest way from one of the given states to one of the goals, with how the train takes each piece. Ties resolve by
    // the order of pieces. Start says how it takes the first one. Free decides about each piece of a path and about the
    // first piece behind a block signal that ends the rest of its own block. Without free everything is.
    // A train that enters a depot can come out again the other way round. Such a way is returned only up to the depot,
    // unless the whole of it is wanted.
    internal List<(int State, Claim Claim)>? FindWay(List<int> from, IReadOnlySet<int> goals, IEnumerable<TrackPoint> depots,
        Claim start = Claim.None, Func<int, Claim, bool>? free = null, bool whole = false)
    {
        var turns = depots.Select(d => nodes[d]).ToHashSet();
        // Each state counts once for every claim.
        var cost = new Dictionary<int, long>();
        var previous = new Dictionary<int, int>();
        var queue = new PriorityQueue<int, (long, int)>();
        void Visit(int state, Claim claim, bool ask, long spent, int origin)
        {
            int key = 4 * state + (int)claim;
            spent += Pieces[state / 2].LengthMm;
            if (cost.TryGetValue(key, out long known) && known <= spent) return;
            if (ask && free != null && !free(state, claim)) return;
            (cost[key], previous[key]) = (spent, origin);
            queue.Enqueue(key, (spent, key));
        }
        foreach (int state in from) Visit(state, start, start == Claim.Path, 0, -1);
        while (queue.TryDequeue(out int key, out var order))
        {
            if (order.Item1 != cost[key]) continue;
            int state = key / 4;
            var claim = (Claim)(key % 4);
            if (goals.Contains(state))
            {
                var way = new List<(int State, Claim Claim)>();
                for (; key >= 0; key = previous[key]) way.Add((key / 4, (Claim)(key % 4)));
                way.Reverse();
                int turn = Enumerable.Range(1, way.Count - 1).FirstOrDefault(i => way[i].State == (way[i - 1].State ^ 1));
                return turn == 0 || whole ? way : way[..turn];
            }
            var (node, _) = FarEnd(state);
            if (turns.Contains(node)) Visit(state ^ 1, Claim.None, false, order.Item1, key);
            var ahead = AheadOf(state);
            foreach (int next in Exits(state))
            {
                var then = claim switch
                {
                    Claim.None => Claim.None,
                    // A signal ends what a train takes, except that it takes the next block together with the choice at a junction.
                    // Otherwise another train could take that block first and leave this one on the wrong track.
                    _ when ahead == Ahead.Signal => claim == Claim.Near && node.Kind == SignalKind.Block ? Claim.Next : Claim.None,
                    // From behind, a path signal does not stop the train, so its path has to be free up to where it can stop.
                    _ when node.Signal != null => Claim.Path,
                    Claim.Next when ahead != Ahead.Through => Claim.None,
                    _ => claim
                };
                Visit(next, then, then == Claim.Path || then == Claim.Next && claim == Claim.Near, order.Item1, key);
            }
        }
        return null;
    }
}
