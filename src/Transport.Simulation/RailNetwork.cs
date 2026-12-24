using System.Collections.Immutable;
using Transport.World;

namespace Transport.Simulation;

// One end of a track. Track numbers are permanent and never reused.
public readonly record struct TrackEnd(int Track, bool AtEnd);

// Attaches the end of one track to another track. With no lead it joins that track's own end. Otherwise it is a switch
// at AtMm that leaves towards the host's end or start. Within the leads, trains on the two tracks could touch.
public readonly record struct TrackLink(int Track, long AtMm, bool ToEnd, long LeadMm, long HostLeadMm)
{
    public bool IsSwitch => LeadMm > 0;
}

// Links point at earlier track. Laying, joining and removing track never moves or renumbers any other track.
public sealed record TrackSegment(int Id, RailPath Path, TrackLink? Start, TrackLink? End)
{
    public TrackLink? Link(bool atEnd) => atEnd ? End : Start;
}

// Travel along one track. Travelling backwards has FromMm above ToMm.
public readonly record struct Leg(int Track, long FromMm, long ToMm)
{
    public long LengthMm => Math.Abs(ToMm - FromMm);
    public bool Forward => ToMm > FromMm;
}

internal readonly record struct BlockSpan(int Block, long FromMm, long ToMm);

// Read-only view of how all tracks connect, rebuilt after every edit.
//
// Sections are the pieces of a track between switches. A state is a section and a direction: section * 2, plus one
// when travelling backwards. Blocks are what trains reserve. Each switch is a block that covers both diverging tracks
// up to their full clearance, and the track between switches forms the other blocks.
internal sealed class RailNetwork
{
    private readonly record struct Switch(long AtMm, bool ToEnd, int Branch);
    private readonly record struct Place(long AtMm, bool Forward);

    public static readonly RailNetwork Empty = new([], new());
    private readonly ImmutableArray<TrackSegment> segments;
    private readonly Dictionary<int, int> index = [];
    // Ends are numbered track position * 2, plus one for the far end. Joined holds the opposite end or -1.
    private readonly int[] joined, component, firstSection;
    private readonly Switch[][] switches;
    private readonly List<BlockSpan>[] blockSpans;
    private readonly List<Place>[] places;
    private readonly (int Track, long From, long To)[] sections;
    private readonly long[] wrongWay;
    private int switchBlocks;
    public List<(string Name, long LengthMm, int Component)> Blocks { get; } = [];

    public RailNetwork(ImmutableArray<TrackSegment> segments, RailScenario rules)
    {
        this.segments = segments;
        int count = segments.Length;
        for (int i = 0; i < count; i++) index.Add(segments[i].Id, i);
        joined = new int[2 * count];
        Array.Fill(joined, -1);
        component = [.. Enumerable.Range(0, count)];
        firstSection = new int[count + 1];
        var found = new List<Switch>[count];
        for (int i = 0; i < count; i++) found[i] = [];
        for (int end = 0; end < 2 * count; end++)
        {
            if (Link(end) is not { } link) continue;
            int host = index[link.Track];
            if (link.IsSwitch) found[host].Add(new(link.AtMm, link.ToEnd, end));
            else (joined[end], joined[2 * host + (link.AtMm > 0 ? 1 : 0)]) = (2 * host + (link.AtMm > 0 ? 1 : 0), end);
            int a = Root(end / 2), b = Root(host);
            component[Math.Max(a, b)] = Math.Min(a, b);
        }
        for (int i = 0; i < count; i++) component[i] = Root(i);
        switches = [.. found.Select(s => s.OrderBy(x => x.AtMm).ToArray())];

        var pieces = new List<(int, long, long)>();
        for (int i = 0; i < count; i++)
        {
            firstSection[i] = pieces.Count;
            long from = 0;
            foreach (var s in switches[i])
            {
                pieces.Add((i, from, s.AtMm));
                from = s.AtMm;
            }
            pieces.Add((i, from, Length(i)));
        }
        firstSection[count] = pieces.Count;
        sections = [.. pieces];

        blockSpans = new List<BlockSpan>[count];
        places = new List<Place>[count];
        for (int i = 0; i < count; i++) (blockSpans[i], places[i]) = ([], []);
        AddBlocks();
        wrongWay = new long[2 * sections.Length];
        AddPassingPlaces(rules);
    }

    private int Root(int track)
    {
        while (component[track] != track) track = component[track];
        return track;
    }

    private long Length(int track) => segments[track].Path.LengthMm;
    private TrackLink? Link(int end) => segments[end / 2].Link(end % 2 == 1);
    private TrackLink SwitchLink(int branch) => Link(branch)!.Value;
    private int End(TrackEnd end) => 2 * index[end.Track] + (end.AtEnd ? 1 : 0);
    private TrackEnd Name(int end) => new(segments[end / 2].Id, end % 2 == 1);
    public bool Has(int track) => index.ContainsKey(track);
    public TrackSegment Segment(int track) => segments[index[track]];
    public int Component(int track) => component[index[track]];
    public TrackEnd? JoinedTo(TrackEnd end) => joined[End(end)] is var other && other >= 0 ? Name(other) : null;
    private bool IsOpen(int end) => joined[end] < 0 && Link(end) is not { IsSwitch: true };
    public bool IsOpen(TrackEnd end) => Has(end.Track) && IsOpen(End(end));
    public IEnumerable<TrackEnd> OpenEnds => Enumerable.Range(0, joined.Length).Where(IsOpen).Select(Name);

    private void AddBlocks()
    {
        for (int end = 0; end < joined.Length; end++)
        {
            if (Link(end) is not { IsSwitch: true } link) continue;
            int block = Blocks.Count, track = end / 2, host = index[link.Track];
            long length = Length(track);
            Blocks.Add(($"switch{segments[track].Id}{(end % 2 == 1 ? "-end" : "")}", link.LeadMm + link.HostLeadMm, component[track]));
            blockSpans[track].Add(end % 2 == 0 ? new(block, 0, Math.Min(length, link.LeadMm)) : new(block, Math.Max(0, length - link.LeadMm), length));
            blockSpans[host].Add(link.ToEnd ? new(block, link.AtMm, Math.Min(Length(host), link.AtMm + link.HostLeadMm)) :
                new(block, Math.Max(0, link.AtMm - link.HostLeadMm), link.AtMm));
        }
        switchBlocks = Blocks.Count;
        for (int i = 0; i < segments.Length; i++)
        {
            long at = 0;
            int part = 0;
            void Plain(long to)
            {
                if (to <= at) return;
                part++;
                blockSpans[i].Add(new(Blocks.Count, at, to));
                Blocks.Add(($"track{segments[i].Id}{(part > 1 ? $"-{part}" : "")}", to - at, component[i]));
            }
            foreach (var zone in blockSpans[i].OrderBy(z => z.FromMm).ToArray())
            {
                Plain(zone.FromMm);
                at = Math.Max(at, zone.ToMm);
            }
            Plain(Length(i));
            blockSpans[i].Sort((a, b) => a.FromMm != b.FromMm ? a.FromMm.CompareTo(b.FromMm) : a.Block.CompareTo(b.Block));
        }
    }

    // The state entered from the given end of a track.
    private int Enter(int end) => end % 2 == 0 ? 2 * firstSection[end / 2] : 2 * (firstSection[end / 2 + 1] - 1) + 1;

    // The state entered by a train that leaves a branch onto its host.
    private int Merge(int branch)
    {
        var link = SwitchLink(branch);
        int host = index[link.Track];
        int section = firstSection[host] + Array.FindIndex(switches[host], s => s.Branch == branch);
        return link.ToEnd ? 2 * section + 1 : 2 * (section + 1);
    }

    // The states that follow, straight on first, or -1. Met is the switch at the end of the state or -1.
    private (int Through, int Branch, int Met) Next(int state)
    {
        bool forward = state % 2 == 0;
        int section = state / 2, track = sections[section].Track;
        if (forward ? section + 1 < firstSection[track + 1] : section > firstSection[track])
        {
            var met = switches[track][section - firstSection[track] - (forward ? 0 : 1)];
            return (forward ? state + 2 : state - 2, met.ToEnd == forward ? Enter(met.Branch) : -1, met.Branch);
        }
        int end = 2 * track + (forward ? 1 : 0);
        if (joined[end] >= 0) return (Enter(joined[end]), -1, -1);
        return Link(end) is { IsSwitch: true } ? (Merge(end), -1, end) : (-1, -1, -1);
    }

    private long Length(IReadOnlyList<int> states, int count)
    {
        long sum = 0;
        for (int i = 0; i < count; i++) sum += sections[states[i] / 2].To - sections[states[i] / 2].From;
        return sum;
    }

    // Where two tracks of similar length join the same two switches, trains keep right: each track serves one direction.
    // A train may wait on such a track, because trains the other way can still pass. Trains wait nowhere else on their way.
    private void AddPassingPlaces(RailScenario rules)
    {
        var done = new HashSet<(int, int)>();
        for (int from = 0; from < joined.Length; from++)
        {
            if (Link(from) is not { IsSwitch: true } link) continue;
            // Follow both tracks straight on until they meet again.
            int stem = Merge(from) ^ 1;
            var walks = new[] { new List<int> { Next(stem).Through }, new List<int> { Next(stem).Branch } };
            var lengths = new[] { Length(walks[0], 1), Length(walks[1], 1) };
            var ended = new bool[2];
            // Which of its two tracks each walk used to reach a switch, with the number of states up to it.
            var merges = new[] { new Dictionary<int, (bool Branch, int States)>(), new Dictionary<int, (bool Branch, int States)>() };
            int to = -1;
            while (to < 0)
            {
                int side = ended[0] || !ended[1] && lengths[1] < lengths[0] ? 1 : 0;
                if (ended[side] || ended[1 - side] && lengths[side] > 2 * lengths[1 - side]) break;
                int state = walks[side][^1];
                var (through, branch, met) = Next(state);
                if (met >= 0 && branch < 0)
                {
                    bool byBranch = sections[state / 2].Track == met / 2;
                    if (met == from || !merges[side].TryAdd(met, (byBranch, walks[side].Count))) { ended[side] = true; continue; }
                    if (merges[1 - side].TryGetValue(met, out var other) && other.Branch != byBranch) { to = met; break; }
                }
                if (through < 0 || walks[side].Count > 2 * sections.Length) { ended[side] = true; continue; }
                walks[side].Add(through);
                lengths[side] += Length([through], 1);
            }
            if (to < 0 || !done.Add((Math.Min(from, to), Math.Max(from, to)))) continue;
            var straight = walks[0].Take(merges[0][to].States).ToList();
            var detour = walks[1].Take(merges[1][to].States).ToList();
            long a = Length(straight, straight.Count), b = Length(detour, detour.Count);
            if (a > 2 * b || b > 2 * a) continue;
            // Y points south, so positive curvature turns right.
            var spans = segments[from / 2].Path.Spans;
            bool left = from % 2 == 0 ? spans[0].Curvature < 0 : spans[^1].Curvature > 0;
            var (right, returning) = left ? (straight, detour) : (detour, straight);
            wrongWay[returning[0]] += a + b;
            wrongWay[right[^1] ^ 1] += a + b;
            returning = [.. Enumerable.Reverse(returning).Select(s => s ^ 1)];
            foreach (var way in new[] { right, returning }) AddPlace(way, rules);
        }
    }

    // Trains wait in the middle of the longest stretch that no switch reaches.
    private void AddPlace(List<int> way, RailScenario rules)
    {
        var zones = new List<(long From, long To)>();
        long at = 0;
        foreach (int state in way)
        {
            var (track, from, to) = sections[state / 2];
            foreach (var span in blockSpans[track])
                if (span.Block < switchBlocks && span.FromMm < to && span.ToMm > from)
                {
                    long low = Math.Max(from, span.FromMm), high = Math.Min(to, span.ToMm);
                    zones.Add(state % 2 == 0 ? (at + low - from, at + high - from) : (at + to - high, at + to - low));
                }
            at += to - from;
        }
        zones.Add((at, at));
        zones.Sort();
        long clear = 0, best = 0, middle = 0;
        foreach (var (from, to) in zones)
        {
            if (from - clear > best) (best, middle) = (from - clear, (from + clear) / 2);
            clear = Math.Max(clear, to);
        }
        if (best < 2 * rules.SignalMm) return;
        foreach (int state in way)
        {
            var (track, from, to) = sections[state / 2];
            if (middle < to - from)
            {
                long mm = state % 2 == 0 ? from + middle : to - middle;
                if (!places[track].Contains(new(mm, state % 2 == 0))) places[track].Add(new(mm, state % 2 == 0));
                return;
            }
            middle -= to - from;
        }
    }

    // The section behind a point, so that a switch exactly at the point is still ahead.
    private int StateAt(int track, long mm, bool forward)
    {
        for (int s = firstSection[track]; s < firstSection[track + 1]; s++)
            if (forward ? mm <= sections[s].To : mm < sections[s].To || s == firstSection[track + 1] - 1) return 2 * s + (forward ? 0 : 1);
        throw new ArgumentOutOfRangeException(nameof(mm));
    }

    // Shortest ways from a point in one direction. Equal costs go to the lower state, so results never depend on order.
    private Dictionary<int, (long Cost, int Previous)> Search(int start, long first, int goal, out int reached)
    {
        var best = new Dictionary<int, (long Cost, int Previous)> { [start] = (first, -1) };
        var queue = new PriorityQueue<int, (long, int)>();
        var closed = new HashSet<int>();
        queue.Enqueue(start, (first, start));
        reached = -1;
        while (queue.TryDequeue(out int state, out _))
        {
            if (!closed.Add(state)) continue;
            int end = EndOf(state);
            if (goal >= 0 && end >= 0 && (end == goal || joined[end] == goal)) { reached = state; break; }
            var (through, branch, _) = Next(state);
            foreach (int next in new[] { through, branch })
            {
                if (next < 0) continue;
                long cost = checked(best[state].Cost + sections[next / 2].To - sections[next / 2].From + wrongWay[next]);
                if (best.TryGetValue(next, out var known) && known.Cost <= cost) continue;
                best[next] = (cost, state);
                queue.Enqueue(next, (cost, next));
            }
        }
        return best;
    }

    // The end of the track that a state arrives at, or -1 at a switch in its middle.
    private int EndOf(int state)
    {
        int section = state / 2, track = sections[section].Track;
        return state % 2 == 0 ? section + 1 == firstSection[track + 1] ? 2 * track + 1 : -1 : section == firstSection[track] ? 2 * track : -1;
    }

    // Extends the given legs to a destination. Returns null if it cannot be reached or a train would run into itself.
    public (ImmutableArray<Leg> Legs, long Cost)? Extend(ImmutableArray<Leg> legs, TrackEnd goal, long trainMm)
    {
        if (!Has(goal.Track)) return null;
        var last = legs[^1];
        return Reach(legs, index[last.Track], last.ToMm, last.Forward, goal, trainMm);
    }

    public ImmutableArray<Leg>? Route(TrackEnd from, TrackEnd to, long trainMm) =>
        Reach([], index[from.Track], from.AtEnd ? Length(index[from.Track]) : 0, !from.AtEnd, to, trainMm)?.Legs;

    private (ImmutableArray<Leg> Legs, long Cost)? Reach(ImmutableArray<Leg> legs, int track, long mm, bool forward, TrackEnd goal, long trainMm)
    {
        if (component[track] != component[index[goal.Track]]) return null;
        int start = StateAt(track, mm, forward);
        long until = forward ? sections[start / 2].To : sections[start / 2].From;
        var best = Search(start, Math.Abs(until - mm), End(goal), out int state);
        if (state < 0) return null;
        long cost = best[state].Cost;
        var states = new List<int>();
        for (; state != start; state = best[state].Previous) states.Add(state);
        var result = legs.ToList();
        void Add(int on, long from, long to)
        {
            if (from == to) return;
            int id = segments[on].Id;
            if (result.Count > 0 && result[^1] is var previous && previous.Track == id && previous.ToMm == from && previous.Forward == to > from)
                result[^1] = previous with { ToMm = to };
            else result.Add(new(id, from, to));
        }
        Add(track, mm, until);
        for (int i = states.Count - 1; i >= 0; i--)
        {
            var (on, from, to) = sections[states[i] / 2];
            if (states[i] % 2 == 0) Add(on, from, to);
            else Add(on, to, from);
        }
        return MeetsItself(result, trainMm) ? null : ([.. result], cost);
    }

    private static bool MeetsItself(List<Leg> legs, long trainMm)
    {
        long at = 0;
        var seen = new Dictionary<int, List<(Leg Leg, long At)>>();
        foreach (var leg in legs)
        {
            if (!seen.TryGetValue(leg.Track, out var earlier)) seen.Add(leg.Track, earlier = []);
            foreach (var (old, start) in earlier)
            {
                if (Math.Max(Math.Min(old.FromMm, old.ToMm), Math.Min(leg.FromMm, leg.ToMm)) >=
                    Math.Min(Math.Max(old.FromMm, old.ToMm), Math.Max(leg.FromMm, leg.ToMm))) continue;
                long lap = leg.Forward ? at - leg.FromMm - (start - old.FromMm) : at + leg.FromMm - (start + old.FromMm);
                if (old.Forward != leg.Forward || lap < trainMm) return true;
            }
            earlier.Add((leg, at));
            at += leg.LengthMm;
        }
        return false;
    }

    // Pairs of open ends in one connected network that a train can run between both ways, in a fixed order.
    public IEnumerable<(TrackEnd From, TrackEnd To)> Routes(int? only = null)
    {
        for (int from = 0; from < joined.Length; from++)
        {
            if (!IsOpen(from) || only is int wanted && component[from / 2] != wanted) continue;
            int start = Enter(from);
            var ends = Search(start, 0, -1, out _).Keys.Select(EndOf).Where(e => e > from && IsOpen(e)).Order();
            foreach (int to in ends)
                if (Route(Name(from), Name(to), 0) != null && Route(Name(to), Name(from), 0) != null) yield return (Name(from), Name(to));
        }
    }

    public bool Arrives(Leg leg, TrackEnd goal)
    {
        if (!Has(goal.Track) || leg.ToMm != (leg.Forward ? Segment(leg.Track).Path.LengthMm : 0)) return false;
        int end = 2 * index[leg.Track] + (leg.Forward ? 1 : 0);
        return end == End(goal) || joined[end] == End(goal);
    }

    // Whether a train can run straight from the end of one leg into the next.
    public bool Connected(Leg a, Leg b)
    {
        int state = StateAt(index[a.Track], a.ToMm, a.Forward);
        if (a.ToMm != (a.Forward ? sections[state / 2].To : sections[state / 2].From)) return false;
        var (through, branch, _) = Next(state);
        return Starts(through) || Starts(branch);
        bool Starts(int next) => next >= 0 && sections[next / 2].Track == index[b.Track] && next % 2 == 0 == b.Forward &&
            b.FromMm == (b.Forward ? sections[next / 2].From : sections[next / 2].To);
    }

    // Blocks and waiting places along a journey, as distances from its start.
    public (ImmutableArray<BlockSpan> Blocks, ImmutableArray<long> Places) Along(ImmutableArray<Leg> legs)
    {
        var blocks = ImmutableArray.CreateBuilder<BlockSpan>();
        var stops = new List<long>();
        long at = 0;
        foreach (var leg in legs)
        {
            int track = index[leg.Track];
            long low = Math.Min(leg.FromMm, leg.ToMm), high = Math.Max(leg.FromMm, leg.ToMm), start = at;
            long Distance(long mm) => start + Math.Abs(mm - leg.FromMm);
            foreach (var span in blockSpans[track])
            {
                long a = Math.Max(low, span.FromMm), b = Math.Min(high, span.ToMm);
                if (a < b) blocks.Add(new(span.Block, Math.Min(Distance(a), Distance(b)), Math.Max(Distance(a), Distance(b))));
            }
            foreach (var place in places[track])
                if (place.Forward == leg.Forward && place.AtMm > low && place.AtMm < high) stops.Add(Distance(place.AtMm));
            at += leg.LengthMm;
        }
        blocks.Sort((a, b) => a.FromMm != b.FromMm ? a.FromMm.CompareTo(b.FromMm) : a.Block.CompareTo(b.Block));
        stops.Sort();
        return (blocks.ToImmutable(), [.. stops]);
    }

    // Every waiting place with the block it stands in.
    public IEnumerable<(int Track, long AtMm, bool Forward, int Block)> Places =>
        from i in Enumerable.Range(0, segments.Length)
        from place in places[i]
        select (segments[i].Id, place.AtMm, place.Forward, blockSpans[i].First(s => s.FromMm <= place.AtMm && s.ToMm >= place.AtMm).Block);
}
