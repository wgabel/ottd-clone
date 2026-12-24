using System.Collections.Immutable;
using Transport.World;

namespace Transport.Simulation;

// Track numbers are zero-based positions in Railway.Tracks. Distances run from the start of the track.
public readonly record struct TrackPoint(int Track, long AtMm);

// Start and End name the earlier track that this one joins there, or null.
public sealed record RailTrack(RailPath Path, TrackPoint? Start, TrackPoint? End);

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

    public RailMap(ImmutableArray<RailTrack> tracks, IEnumerable<RailSignal> signals)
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
