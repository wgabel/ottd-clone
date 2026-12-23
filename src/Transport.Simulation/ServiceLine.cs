using System.Collections.Immutable;
using Transport.World;

namespace Transport.Simulation;

internal readonly record struct BlockSpan(int Block, long FromMm, long ToMm);

// One way through a line. Distances run from the start terminal whichever way a train travels.
// Stop 0 is the start terminal, stop N the centre of loop N and the last stop the end terminal.
internal sealed record Passage(RailPath Path, ImmutableArray<BlockSpan> Spans, ImmutableArray<long> Stops);

// Traffic view of one connected main line. With K loops it has 3K + 1 blocks in this repeating order:
// single track, loop straight, loop detour, single track and so on.
// A single-track block includes the diverging tracks of the turnouts at its ends. Trains standing there on
// different rails could touch, so only the parallel part of a loop is a refuge. This is conservative for the
// current loop shapes, where trains crossing in opposite directions would still clear each other.
internal sealed class ServiceLine(int chain, int route, int loops, Passage straight, Passage detour)
{
    public int Chain => chain;
    public int Route => route;
    public int Loops => loops;
    public Passage Straight => straight;
    public Passage Detour => detour;
    public int[] Holders { get; } = new int[3 * loops + 1];
    public int LastStop => loops + 1;

    // Trains keep to one track per direction, so all of them circulate around a ring of two terminals and
    // two refuges per loop. Trains hold single track only while moving or parked at its terminal, and a
    // moving train always reaches a refuge it already holds. One free place therefore keeps the ring moving.
    public int Capacity => loops == 0 ? 1 : 2 * loops + 1;

    // Single track between a stop and the next stop towards the end.
    public static int SingleTrack(int stop) => 3 * stop;

    public string Name(int block)
    {
        int section = block / 3;
        if (block % 3 != 0) return $"loop{section + 1}-{(block % 3 == 1 ? "straight" : "detour")}";
        if (loops == 0) return "whole-line";
        if (section == 0) return "start-approach";
        return section == loops ? "end-approach" : $"loop{section}-loop{section + 1}";
    }
}

public sealed partial class TrackBuilder
{
    internal ServiceLine? CompileLine(out string? error)
    {
        error = null;
        ServiceLine? Reject(string reason, out string? message) { message = reason; return null; }
        if (RouteNumber == 0) return Reject("Build and select a line first.", out error);
        if (LatestLengthMm < Rules.MinimumRouteMm)
            return Reject($"Select at least {Rules.MinimumRouteMm / 1000d:g} m of track.", out error);
        if (IsBranch && !IsLoop)
            return Reject("Scheduled trains cannot use a branch yet. Select the main line, or use train dispatch.", out error);
        return CompileLine(MainChain(roots[RouteNumber - 1]));
    }

    internal bool IsMainLine(int chain) => roots.Contains(chain) && !junctions.ContainsKey(chain);

    internal ServiceLine CompileLine(int chain)
    {
        var straight = CompilePassage(chain, false, out int loops);
        var detour = CompilePassage(chain, true, out _);
        return new(chain, roots.IndexOf(chain) + 1, loops, straight, detour);
    }

    private int MainChain(int root) =>
        junctions.TryGetValue(root, out var junction) ? links[junction.Host].Chain : root;

    private Passage CompilePassage(int chain, bool useDetours, out int loops)
    {
        RailPose? start = null;
        var pieces = new List<(long, double)>();
        var blocks = ImmutableArray.CreateBuilder<BlockSpan>();
        var stops = ImmutableArray.CreateBuilder<long>();
        stops.Add(Rules.HalfTrainMm);
        long at = 0, blockStart = 0;
        loops = 0;
        foreach (var (index, reverse) in Ordered(chain, false))
        {
            var span = Paths[index].Spans[0];
            var end = span.At(span.LengthMm);
            start ??= reverse ? end with { Angle = end.Angle + Math.PI } : span.Start;
            void Add(long length, double curvature)
            {
                pieces.Add((length, reverse ? -curvature : curvature));
                at += length;
            }
            // At most one loop can stand on each segment.
            int root = roots.FirstOrDefault(r => junctions.TryGetValue(r, out var j) && j.Host == index && j.RejoinMm.HasValue, -1);
            if (root < 0)
            {
                Add(span.LengthMm, span.Curvature);
                continue;
            }
            var junction = junctions[root];
            long rejoin = junction.RejoinMm!.Value;
            Add(reverse ? span.LengthMm - rejoin : junction.OffsetMm, 0);
            var track = Paths[root].Spans;
            // A detour is two bends, the parallel refuge and two mirrored bends.
            long refuge = track[2].LengthMm;
            long lead = useDetours ? track[0].LengthMm + track[1].LengthMm : (rejoin - junction.OffsetMm - refuge) / 2;
            long from = at + lead, to = from + refuge;
            if (useDetours)
                foreach (var piece in reverse ? track.Reverse() : track) Add(piece.LengthMm, piece.Curvature);
            else Add(rejoin - junction.OffsetMm, 0);
            blocks.Add(new(3 * loops, blockStart, from));
            blocks.Add(new(3 * loops + (useDetours ? 2 : 1), from, to));
            stops.Add((from + to) / 2);
            blockStart = to;
            loops++;
            Add(reverse ? junction.OffsetMm : span.LengthMm - rejoin, 0);
        }
        blocks.Add(new(3 * loops, blockStart, at));
        stops.Add(at - Rules.HalfTrainMm);
        return new(new RailPath(start!.Value, pieces.ToArray()), blocks.ToImmutable(), stops.ToImmutable());
    }

    // A train changes track when it reverses, so its whole length must fit between the terminal and the first turnout.
    internal long ShortestTerminalMm(ServiceLine line)
    {
        long shortest = long.MaxValue, at = 0;
        foreach (var (index, reverse) in Ordered(line.Chain, false))
        {
            long length = Paths[index].LengthMm;
            foreach (var j in junctions.Values)
                if (j.Host == index && j.RejoinMm is long rejoin)
                    shortest = Math.Min(shortest, Math.Min(at + (reverse ? length - rejoin : j.OffsetMm),
                        line.Straight.Path.LengthMm - at - (reverse ? length - j.OffsetMm : rejoin)));
            at += length;
        }
        return shortest;
    }

    // Trains in service keep their geometry. Other lines stay editable.
    private bool InService(int path) => Traffic.Uses(MainChain(links[path].Chain));
}
