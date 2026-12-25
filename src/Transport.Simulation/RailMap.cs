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
    // Blocks are numbered from 0 in the order of their first piece.
    public int BlockCount { get; }

    public RailMap(ImmutableArray<RailTrack> tracks, IEnumerable<RailSignal> signals, IEnumerable<TrackPoint>? stations = null)
    {
        this.tracks = tracks;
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
        // A piece ends at a station, so that a way can end there too. The block goes on.
        foreach (var station in stations ?? []) cuts[station.Track].Add(station.AtMm);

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

    // Whether track lies on each side of a joint or end, or null if the point is neither.
    internal (bool Before, bool After)? Sides(TrackPoint point) =>
        nodes.TryGetValue(Resolve(tracks, point), out var node) ? (node.Before.Count > 0, node.After.Count > 0) : null;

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
    // Towards keeps only departures within a right angle of that heading.
    public RailRoute? FindRoute(TrackPoint from, TrackPoint to, double? towards = null)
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
            if (node.Signal is { } way && way != SignalWay.Both && way == (after ? SignalWay.Forward : SignalWay.Backward)) return;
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
        for (int i = firstPiece[leg.Track]; i < firstPiece[leg.Track + 1]; i++)
            if (Pieces[i].FromMm == Math.Min(leg.FromMm, leg.ToMm) && Pieces[i].ToMm == Math.Max(leg.FromMm, leg.ToMm))
                return 2 * i + (leg.FromMm < leg.ToMm ? 0 : 1);
        return null;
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

    // Shortest way from one of the given states to an end of track. With free, the first signal on the way must lead
    // into a block for which it returns true. Ties resolve by the order of pieces.
    // A train that enters a depot can come out again the other way round. Such a way is returned only up to the depot.
    internal List<int>? FindWay(List<int> from, TrackPoint to, IEnumerable<TrackPoint> depots, Func<int, bool>? free = null)
    {
        var goal = nodes[to];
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
            if (FarEnd(state).Node == goal)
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

    // Distance along connected track from a point to the nearest part of each track, in any direction, up to a limit.
    internal Dictionary<int, long> Reach(TrackPoint from, long limitMm)
    {
        var reach = new Dictionary<int, long>();
        var settled = new HashSet<Node>();
        var queue = new PriorityQueue<Node, long>();
        void Visit(int piece, long distance)
        {
            int track = Pieces[piece].Track;
            if (!reach.TryGetValue(track, out long known) || distance < known) reach[track] = distance;
        }
        foreach (var (piece, offset) in At(from))
        {
            Visit(piece, 0);
            queue.Enqueue(starts[piece].Node, offset);
            queue.Enqueue(ends[piece].Node, Pieces[piece].LengthMm - offset);
        }
        while (queue.TryDequeue(out var node, out long distance) && distance <= limitMm)
        {
            if (!settled.Add(node)) continue;
            foreach (var (piece, atEnd) in node.Before.Concat(node.After))
            {
                Visit(piece, distance);
                queue.Enqueue((atEnd ? starts[piece] : ends[piece]).Node, distance + Pieces[piece].LengthMm);
            }
        }
        return reach;
    }
}
