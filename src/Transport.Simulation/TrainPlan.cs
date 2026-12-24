using System.Collections.Immutable;
using Transport.World;

namespace Transport.Simulation;

// One journey: the track under a train and the way ahead to its destination. Distances start at the first leg.
// Without a way to the destination a plan ends where the track that the train already holds ends.
internal sealed class TrainPlan
{
    private readonly RailNetwork network;
    private RailPath? path, reversed;
    public ImmutableArray<Leg> Legs { get; }
    public long LengthMm { get; }
    public bool Reaches { get; }
    public ImmutableArray<BlockSpan> Blocks { get; }
    public ImmutableArray<long> Stops { get; }

    // The journey after this one and the journey before it, so that a train running back and forth reuses two plans.
    public (TrainPlan Plan, bool Turned)? Next { get; set; }
    public TrainPlan? Previous { get; set; }

    public TrainPlan(RailNetwork network, ImmutableArray<Leg> legs, TrackEnd destination, long halfTrainMm)
    {
        this.network = network;
        Legs = legs;
        LengthMm = legs.Sum(l => l.LengthMm);
        Reaches = network.Arrives(legs[^1], destination);
        (Blocks, var places) = network.Along(legs);
        long end = LengthMm - halfTrainMm;
        Stops = Reaches ? [.. places.Where(p => p < end), end] : [.. places.Where(p => p <= end)];
    }

    // The next place to stop, or null without a way ahead. A train may already stand at its destination.
    public long? NextStop(long centreMm)
    {
        foreach (long stop in Stops)
            if (stop > centreMm) return stop;
        return Reaches && centreMm == Stops[^1] ? centreMm : null;
    }

    public bool IsDestination(long centreMm) => Reaches && centreMm == Stops[^1];
    public bool HasWaitingPlace => Stops.Length > 1;

    public ImmutableArray<Leg> Slice(long from, long to)
    {
        var legs = ImmutableArray.CreateBuilder<Leg>();
        long at = 0;
        foreach (var leg in Legs)
        {
            long a = Math.Max(from, at) - at, b = Math.Min(to, at + leg.LengthMm) - at;
            at += leg.LengthMm;
            int sign = leg.Forward ? 1 : -1;
            if (a < b) legs.Add(new(leg.Track, leg.FromMm + sign * a, leg.FromMm + sign * b));
        }
        return legs.ToImmutable();
    }

    public RailPath Path => path ??= RailPath.Join(Legs.SelectMany(l => network.Segment(l.Track).Path.Slice(l.FromMm, l.ToMm)));
    public RailPath Reversed => reversed ??= Path.Reversed();
}
