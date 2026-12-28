using System.Collections.Immutable;
using Transport.World;

namespace Transport.Simulation;

// Track numbers are zero-based positions in Railway.Tracks. Distances run from the start of the track.
public readonly record struct TrackPoint(int Track, long AtMm);

// Start and End name the earlier track that this one joins there, or null.
// Heights are those of the rails at both ends. Between them track climbs evenly.
public sealed record RailTrack(RailPath Path, TrackPoint? Start, TrackPoint? End, long StartHeightMm = 0, long EndHeightMm = 0)
{
    public long HeightMm(long at) => StartHeightMm + (long)Math.Round((decimal)(EndHeightMm - StartHeightMm) * at / Path.LengthMm);
}

// Which way trains may pass, relative to the direction in which the track was built.
public enum SignalWay { Both, Forward, Backward }
public sealed record RailSignal(TrackPoint At, SignalWay Way);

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
internal enum Ahead { Through, Junction, Signal, End }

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
        public List<Contact> Side(bool after) => after ? After : Before;
    }

    private readonly ImmutableArray<RailTrack> tracks;
    private readonly Dictionary<TrackPoint, Node> nodes = [];
    // Node and side at both ends of each piece.
    private readonly List<(Node Node, bool After)> starts = [], ends = [];
    private readonly int[] firstPiece;

    public ImmutableArray<TrackPiece> Pieces { get; }
    // Where trains can stop in yards, and the track in yards where they cannot.
    public ImmutableArray<YardTrack> YardTracks { get; }
    public ImmutableArray<YardTrack> UnservedTracks { get; }
    // States in which a train arrives at the far end of a yard, by the number of the yard.
    private readonly Dictionary<int, HashSet<int>> stops = [];
    // Blocks are numbered from 0 in the order of their first piece.
    public int BlockCount { get; }

    // Two open ends of track that meet in one node, although they lie apart. A train that arrives at one goes on from the other.
    public (TrackPoint A, TrackPoint B)? Portal { get; }

    public RailMap(ImmutableArray<RailTrack> tracks, IEnumerable<RailSignal> signals, IReadOnlyList<Yard>? yards = null, (TrackPoint A, TrackPoint B)? portal = null)
    {
        this.tracks = tracks;
        Portal = portal;
        if (portal is var (one, other)) nodes[other] = NodeAt(one);
        var cuts = tracks.Select(t => new SortedSet<long> { 0, t.Path.LengthMm }).ToArray();
        foreach (var track in tracks)
        {
            if (track.Start is { } a) cuts[a.Track].Add(a.AtMm);
            if (track.End is { } b) cuts[b.Track].Add(b.AtMm);
        }
        foreach (var signal in signals)
        {
            cuts[signal.At.Track].Add(signal.At.AtMm);
            NodeAt(signal.At).Signal = signal.Way;
        }
        // A piece ends wherever it crosses the short end of a yard, whether or not trains can stop there. So the pieces of a
        // track depend only on the track itself and the yards. The block goes on.
        var crossed = (yards ?? []).Select(y => (Yard: y, First: y.Crossings(tracks, false).ToArray(), Last: y.Crossings(tracks, true).ToArray())).ToArray();
        foreach (var (_, first, last) in crossed)
            foreach (var at in first.Concat(last)) cuts[at.Track].Add(at.AtMm);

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
                        foreach (var next in node.Before.Concat(node.After))
                            if (blocks[next.Piece] < 0)
                            {
                                blocks[next.Piece] = BlockCount;
                                open.Push(next.Piece);
                            }
            BlockCount++;
        }
        Pieces = [.. pieces.Select((p, i) => new TrackPiece(p.Track, p.From, p.To, blocks[i]))];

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
            if (Math.Max(Math.Abs(track.HeightMm(piece.FromMm) - yard.HeightMm), Math.Abs(track.HeightMm(piece.ToMm) - yard.HeightMm)) > Yard.LevelMm)
                return (way, "Track must lie on the ground of the yard");
            var (node, after) = FarEnd(state);
            if (to.Contains(node)) return (way, null);
            // Two tracks may join within a millimetre of the end. The search from the inner one of the two places counts.
            if (from.Contains(node) && piece.LengthMm < 10) return null;
            if (node.Side(!after).Count == 0) return (way, "Track must leave the yard at the other end");
            if (node.Before.Count + node.After.Count > 2) return (way, "Junctions must be outside the yard");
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
        // The far end of a portal lies on the other side of the node.
        if (Portal is var (one, other) && owner == other) after = one.AtMm != 0;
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
            // A train that arrives from the After side travels backward past a signal.
            if (signals && node.Signal is { } way && way != SignalWay.Both && way == (after ? SignalWay.Forward : SignalWay.Backward)) return;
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

    // The rest serves trains. A state is twice the number of a piece, plus one for travel against its track.

    private (Node Node, bool After) FarEnd(int state) => state % 2 == 0 ? ends[state / 2] : starts[state / 2];
    private static List<int> Enter(List<Contact> contacts) => [.. contacts.Select(c => 2 * c.Piece + (c.AtEnd ? 1 : 0))];

    internal int BlockOf(int state) => Pieces[state / 2].Block;
    internal bool StartsAtSignal(int state) => FarEnd(state ^ 1).Node.Signal != null;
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

    internal Ahead AheadOf(int state)
    {
        var (node, after) = FarEnd(state);
        return node.Signal != null ? Ahead.Signal : node.Side(!after).Count switch { 0 => Ahead.End, 1 => Ahead.Through, _ => Ahead.Junction };
    }

    // States a train may enter after this one, or on leaving an open end of track.
    internal List<int> Exits(int state)
    {
        var (node, after) = FarEnd(state);
        return node.Signal is { } way && way == (after ? SignalWay.Forward : SignalWay.Backward) ? [] : Enter(node.Side(!after));
    }
    internal List<int> Exits(TrackPoint end) => Enter([.. nodes[end].Before, .. nodes[end].After]);

    // States in which a train arrives at an end of track, and those in which it can stop in a yard.
    internal IReadOnlySet<int> Arriving(TrackPoint end) => Exits(end).Select(s => s ^ 1).ToHashSet();
    internal IReadOnlySet<int> StopsIn(int yard) => stops.TryGetValue(yard, out var states) ? states : new HashSet<int>();

    // Shortest way from one of the given states to one of the goals. With free, the first signal on the way must lead
    // into a block for which it returns true. Ties resolve by the order of pieces.
    // A train that enters a depot can come out again the other way round. Such a way is returned only up to the depot.
    internal List<int>? FindWay(List<int> from, IReadOnlySet<int> goals, IEnumerable<TrackPoint> depots, Func<int, bool>? free = null)
    {
        var turns = depots.Select(d => nodes[d]).ToHashSet();
        // Each state counts twice, before and after the first signal.
        var cost = new Dictionary<int, long>();
        var previous = new Dictionary<int, int>();
        var queue = new PriorityQueue<int, (long, int)>();
        void Visit(int state, bool behindSignal, long spent, int origin)
        {
            int key = 2 * state + (behindSignal ? 1 : 0);
            spent += Pieces[state / 2].LengthMm;
            if (cost.TryGetValue(key, out long known) && known <= spent) return;
            (cost[key], previous[key]) = (spent, origin);
            queue.Enqueue(key, (spent, key));
        }
        foreach (int state in from) Visit(state, free == null, 0, -1);
        while (queue.TryDequeue(out int key, out var order))
        {
            if (order.Item1 != cost[key]) continue;
            int state = key / 2;
            if (goals.Contains(state))
            {
                var way = new List<int>();
                for (; key >= 0; key = previous[key]) way.Add(key / 2);
                way.Reverse();
                int turn = Enumerable.Range(1, way.Count - 1).FirstOrDefault(i => way[i] == (way[i - 1] ^ 1));
                return turn == 0 ? way : way[..turn];
            }
            if (turns.Contains(FarEnd(state).Node)) Visit(state ^ 1, true, order.Item1, key);
            bool behind = key % 2 == 1, signal = AheadOf(state) == Ahead.Signal;
            foreach (int next in Exits(state))
                if (behind || !signal || free!(BlockOf(next))) Visit(next, behind || signal, order.Item1, key);
        }
        return null;
    }

    // Block behind the first signal on a way.
    internal int NextBlock(List<int> way) => BlockOf(way.Skip(1).FirstOrDefault(StartsAtSignal, way[^1]));
}
