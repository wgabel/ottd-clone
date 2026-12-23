using System.Collections.Immutable;
using Transport.World;

namespace Transport.Simulation;

internal readonly record struct BlockSpan(int Block, long FromMm, long ToMm);

// One way through a route. Distances run from the start of the route whichever way a train travels.
// Stop 0 is the start, the last stop is the end and those between are the loops on the way.
internal sealed record Passage(RailPath Path, ImmutableArray<BlockSpan> Spans, ImmutableArray<long> Stops);

// A main line or a branch reached from one end of it. Exclusive explains why a route takes a single train.
// Section is the single-track section where a branch leaves. FromEnd marks branches reached from the main line's end.
internal sealed record TrainRoute(int Root, int Number, Passage Outward, Passage Return, bool Branch, bool FromEnd, int Section, string? Exclusive)
{
    public int LastStop => Outward.Stops.Length - 1;
}

// Traffic view of one main line with its loops and branches. With K loops it has 3K + 1 main blocks in this
// repeating order: single track, loop straight, loop detour, single track and so on. Each branch adds one block.
// A single-track block includes the diverging tracks of its turnouts. Trains standing there on different rails
// could touch, so trains only park in the parallel part of a loop, at an end of the line or on a branch.
internal sealed class RailNetwork(int chain, int number, int loops, ImmutableArray<TrainRoute> routes)
{
    public int Chain => chain;
    public int Number => number;
    public int Loops => loops;
    public ImmutableArray<TrainRoute> Routes => routes;
    public int[] Holders { get; } = new int[3 * loops + routes.Length];
    public TrainRoute Main => routes[0];

    public string Name(int block)
    {
        if (block > 3 * loops) return $"branch{routes[block - 3 * loops].Number}";
        int section = block / 3;
        if (block % 3 != 0) return $"loop{section + 1}-{(block % 3 == 1 ? "straight" : "detour")}";
        if (loops == 0) return "main-line";
        if (section == 0) return "start-approach";
        return section == loops ? "end-approach" : $"loop{section}-loop{section + 1}";
    }

    // Returns the largest safe number of trains if the given routes cannot run together without risk, or null.
    //
    // Trains keep to one track per direction, so each parking place has one train and a fixed next place. Single
    // track is held only while moving or parked at an end of the line, and a moving train always reaches a place it
    // already holds. A permanent block therefore needs a full circle of places where each train wants the next one.
    // Such a circle turns round at one place on the left and one on the right. With fewer trains than places in every
    // possible circle, one train can always move. Turning on a branch takes two trains of that branch in the circle.
    public int? Limit(IReadOnlyCollection<TrainRoute> trains)
    {
        if (trains.Count > 1 && trains.Any(r => r.Exclusive != null)) return 1;
        var crowded = trains.Where(r => r.Branch).GroupBy(r => r).Where(g => g.Count() > 1).Select(g => g.Key).ToArray();
        int? limit = null;
        void Circle(int left, int right)
        {
            int places = 2 * (right - left) + 2;
            if (trains.Count >= places) limit = Math.Min(limit ?? int.MaxValue, places - 1);
        }
        if (loops > 0) Circle(0, loops);
        foreach (var branch in crowded)
        {
            if (branch.FromEnd) Circle(branch.Section, loops);
            else Circle(0, branch.Section);
            if (!branch.FromEnd) continue;
            foreach (var other in crowded)
                if (!other.FromEnd && other.Section > branch.Section) Circle(branch.Section, other.Section);
        }
        return limit;
    }
}

public sealed partial class TrackBuilder
{
    // Returns the network and route that a train added to the current selection would use.
    internal (RailNetwork Network, TrainRoute Route)? SelectedService(out string? error)
    {
        error = RouteNumber == 0 ? "Build and select a line first." :
            LatestLengthMm < Rules.MinimumRouteMm ? $"Select at least {Rules.MinimumRouteMm / 1000d:g} m of track." : null;
        if (error != null) return null;
        int root = roots[RouteNumber - 1];
        var network = CompileNetwork(MainChain(root));
        return (network, network.Routes.FirstOrDefault(r => r.Root == root) ?? network.Main);
    }

    internal int SelectedChain => RouteNumber == 0 ? -1 : MainChain(roots[RouteNumber - 1]);

    internal int MainChain(int root) =>
        junctions.TryGetValue(root, out var junction) ? links[junction.Host].Chain : root;

    // Trains in service keep their geometry. Other lines stay editable.
    private bool InService(int path) => Traffic.Uses(MainChain(links[path].Chain));

    internal RailNetwork CompileNetwork(int chain)
    {
        var branches = roots.Where(r => junctions.TryGetValue(r, out var j) && !j.RejoinMm.HasValue && links[j.Host].Chain == chain).ToArray();
        var loopHosts = junctions.Values.Where(j => j.RejoinMm.HasValue && links[j.Host].Chain == chain).Select(j => j.Host).ToHashSet();
        int loops = loopHosts.Count, blocks = 3 * loops + 1 + branches.Length;
        var routes = ImmutableArray.CreateBuilder<TrainRoute>(1 + branches.Length);
        routes.Add(CompileRoute(chain, 0));
        for (int i = 0; i < branches.Length; i++) routes.Add(CompileRoute(branches[i], 3 * loops + 1 + i));
        return new(chain, roots.IndexOf(chain) + 1, loops, routes.MoveToImmutable());

        TrainRoute CompileRoute(int root, int block)
        {
            bool branch = root != chain;
            bool fromEnd = branch && junctions[root].Backward ^ links[junctions[root].Host].Reverse;
            string? exclusive = !branch && loops == 0 ? "the line has no passing loop" : null;
            // Trains bound for the main line's end use the straight. The others use the detour.
            Passage? outward = null, back = null;
            int section = 0;
            if (exclusive == null)
            {
                outward = CompilePassage(chain, root, block, loops, fromEnd, fromEnd, out section, out exclusive);
                if (exclusive == null) back = CompilePassage(chain, root, block, loops, fromEnd, !fromEnd, out _, out exclusive);
            }
            if (exclusive != null)
            {
                // Without room to pass or change tracks a train runs straight through and holds the whole network.
                var path = BuildRoute(root);
                var spans = Enumerable.Range(0, blocks).Select(b => new BlockSpan(b, 0, path.LengthMm));
                outward = back = new(path, [.. spans], [Rules.HalfTrainMm, path.LengthMm - Rules.HalfTrainMm]);
            }
            return new(root, roots.IndexOf(root) + 1, outward!, back!, branch, fromEnd, section, exclusive);
        }
    }

    private Passage? CompilePassage(int chain, int root, int branchBlock, int loops, bool fromEnd, bool useDetours, out int section, out string? exclusive)
    {
        RailPose? start = null;
        var pieces = new List<(long, double)>();
        var spans = ImmutableArray.CreateBuilder<BlockSpan>();
        var stops = ImmutableArray.CreateBuilder<long>();
        stops.Add(Rules.HalfTrainMm);
        long at = 0, blockStart = 0, train = 2 * Rules.HalfTrainMm, lastExit = 0;
        int passed = 0;
        string cramped = $"a loop is closer than a train length ({train / 1000d:g} m) to an end of the line";
        exclusive = null;
        section = 0;
        Junction? junction = root == chain ? null : junctions[root];
        int Section() => fromEnd ? loops - passed : passed;
        void Add(long length, double curvature)
        {
            if (length == 0) return;
            pieces.Add((length, curvature));
            at += length;
        }

        foreach (var (index, reverse) in Ordered(chain, fromEnd))
        {
            var span = Paths[index].Spans[0];
            var end = span.At(span.LengthMm);
            start ??= reverse ? end with { Angle = end.Angle + Math.PI } : span.Start;
            long Along(long mm) => reverse ? span.LengthMm - mm : mm;
            bool last = junction?.Host == index;
            long until = last ? Along(junction!.Value.OffsetMm) : span.LengthMm;
            long done = 0;
            // At most one loop can stand on each segment, and only on a straight one.
            int loop = roots.FirstOrDefault(r => junctions.TryGetValue(r, out var j) && j.Host == index && j.RejoinMm.HasValue, -1);
            if (loop >= 0)
            {
                long a = Along(junctions[loop].OffsetMm), b = Along(junctions[loop].RejoinMm!.Value);
                var (entry, exit) = (Math.Min(a, b), Math.Max(a, b));
                if (until > entry && until < exit)
                {
                    exclusive = "the branch leaves inside a passing loop";
                    return null;
                }
                if (until >= exit)
                {
                    Add(entry, 0);
                    if (passed == 0 && at < train) exclusive = cramped;
                    var track = Paths[loop].Spans;
                    // A detour is two bends, the parallel refuge and two mirrored bends.
                    long refuge = track[2].LengthMm;
                    long lead = useDetours ? track[0].LengthMm + track[1].LengthMm : (exit - entry - refuge) / 2;
                    long from = at + lead, to = from + refuge;
                    if (!useDetours) Add(exit - entry, 0);
                    else foreach (var piece in reverse ? track.Reverse() : track) Add(piece.LengthMm, reverse ? -piece.Curvature : piece.Curvature);
                    int number = fromEnd ? loops - 1 - passed : passed;
                    spans.Add(new(3 * Section(), blockStart, from));
                    spans.Add(new(3 * number + (useDetours ? 2 : 1), from, to));
                    stops.Add((from + to) / 2);
                    blockStart = to;
                    lastExit = at;
                    passed++;
                    done = exit;
                }
            }
            Add(until - done, reverse ? -span.Curvature : span.Curvature);
            if (last) break;
        }

        section = Section();
        if (junction == null)
        {
            if (at - lastExit < train) exclusive ??= cramped;
        }
        else
        {
            // The branch is clear of the main line after the turnout's lead.
            long clear = at + Rules.JunctionLead * 1000L;
            foreach (var (index, reverse) in Ordered(root, false))
                Add(Paths[index].LengthMm, reverse ? -Paths[index].Spans[0].Curvature : Paths[index].Spans[0].Curvature);
            if (at - clear < train)
            {
                exclusive ??= $"the branch is shorter than {(train / 1000d) + Rules.JunctionLead:g} m";
                return null;
            }
            spans.Add(new(3 * section, blockStart, clear));
            blockStart = clear;
        }
        spans.Add(new(junction == null ? 3 * loops : branchBlock, blockStart, at));
        stops.Add(at - Rules.HalfTrainMm);
        return new(new RailPath(start!.Value, pieces.ToArray()), spans.ToImmutable(), stops.ToImmutable());
    }
}
