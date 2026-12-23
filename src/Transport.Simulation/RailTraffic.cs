using System.Collections.Immutable;
using Transport.World;

namespace Transport.Simulation;

// Start and End name the two ends of the train's own route.
public enum Terminal { Start, End }
public enum TrainState { Queued, Stopped, Waiting, Moving }

// Immutable observation of one train. A queued train has no path or position yet.
// UntilChange counts ticks and is null whenever the next change depends on another train.
public sealed record TrainView(int Id, int Route, TrainState State, Terminal Heading, RailPath? Path, long CentreMm,
    long TargetMm, long StepMm, long? UntilChange, string? ClearedSignal, int Trips, string Reason)
{
    // Exact position part way to the next tick. A moving train is always free to reach its target.
    public long CentreAt(double fraction)
    {
        if (State != TrainState.Moving) return CentreMm;
        long step = Math.Min(Math.Abs(TargetMm - CentreMm), (long)(StepMm * Math.Clamp(fraction, 0, 1)));
        return CentreMm + Math.Sign(TargetMm - CentreMm) * step;
    }
}

public readonly record struct BlockView(int Line, string Name, long LengthMm, int Holder);

// Each loop track has one exit signal, because trains use it in one direction.
public sealed record SignalView(int Line, string Block, Terminal Exit, RailPath Path, long AtMm, bool Clear);

// Moves every train in the game, one tick at a time. Each tick runs these phases in order.
//   1. Move trains in number order, clipping to the exact stop.
//   2. Release blocks once the last wagon has left them.
//   3. Grant departures by longest wait, then by lowest train number. A train that could leave still gives way
//      to an older waiter that needs the same track, unless that waiter depends on it. See GivesWayTo.
// A train reserves everything up to its next stop at once or nothing. The model visits every train each tick.
// Correctness comes first. Event-driven versions must reproduce this one before they can replace it.
public sealed partial class RailTraffic
{
    private sealed class Train
    {
        public required int Id;
        public required RailNetwork Network;
        public required TrainRoute Route;
        public required int Delay;
        // Direction of the current trip. A stopped or queued train still points at its terminal.
        public bool ToEnd;
        public TrainState State;
        public int Stop;
        public long Centre, Origin, Target;
        // The due tick while stopped or queued, then the tick when a wait began.
        public long Since;
        public int Trips;
        // Scratch value of the dependency search.
        public int Mark;
        public Passage Passage => ToEnd ? Route.Outward : Route.Return;
        public int NextStop => Stop + (ToEnd ? 1 : -1);
    }

    private readonly TrackBuilder builder;
    private readonly List<RailNetwork> networks = [];
    private readonly List<Train> trains = [];
    private readonly List<Train> ready = [], search = [];
    private int lastId, mark;

    internal RailTraffic(TrackBuilder builder) => this.builder = builder;

    public long Tick { get; private set; }
    public bool IsEmpty => trains.Count == 0;
    internal bool Uses(int chain) => networks.Any(n => n.Chain == chain);
    private IEnumerable<RailNetwork> Ordered => networks.OrderBy(n => n.Number);

    // Returns an explanation if the train was not added.
    public string? Add(bool atEnd, int delay = 0)
    {
        if (delay < 0) return "Use a nonnegative delay.";
        if (Tick > long.MaxValue / 2) return "The clock is too close to its limit for more trains.";
        if (builder.SelectedService(out string? error) is not { } service) return error;
        var (network, route) = service;
        if (networks.Find(n => n.Chain == network.Chain) is { } running)
        {
            network = running;
            route = running.Routes.First(r => r.Root == route.Root);
        }
        if (Refusal(network, route) is { } refusal) return refusal;
        if (!networks.Contains(network)) networks.Add(network);
        trains.Add(new Train
        {
            Id = checked(++lastId), Network = network, Route = route, Delay = delay, ToEnd = atEnd, Since = Tick,
            Stop = atEnd ? route.LastStop : 0
        });
        Grant();
        return null;
    }

    private string? Refusal(RailNetwork network, TrainRoute added)
    {
        TrainRoute[] routes = [.. trains.Where(t => t.Network == network).Select(t => t.Route), added];
        if (network.Limit(routes) is not { } limit) return null;
        string? reason = routes.Select(r => r.Exclusive).FirstOrDefault(r => r != null);
        return reason != null ? $"Only one train can use this railway because {reason}." :
            $"These routes can take at most {limit} {(limit == 1 ? "train" : "trains")} here. Another could leave every train blocked. Add a passing loop.";
    }

    public bool Remove(int id)
    {
        int index = trains.FindIndex(t => t.Id == id);
        if (index < 0) return false;
        var network = trains[index].Network;
        trains.RemoveAt(index);
        for (int b = 0; b < network.Holders.Length; b++)
            if (network.Holders[b] == id) network.Holders[b] = 0;
        if (!trains.Exists(t => t.Network == network)) networks.Remove(network);
        Grant();
        return true;
    }

    public void Clear()
    {
        trains.Clear();
        networks.Clear();
    }

    // Removes every train on the selected line and its branches. Returns their number.
    public int ClearSelected()
    {
        int removed = trains.RemoveAll(t => t.Network.Chain == builder.SelectedChain);
        networks.RemoveAll(n => n.Chain == builder.SelectedChain);
        return removed;
    }

    public void Run(long ticks)
    {
        ArgumentOutOfRangeException.ThrowIfNegative(ticks);
        long end = checked(Tick + ticks);
        if (IsEmpty) Tick = end;
        while (Tick < end)
        {
            Tick++;
            foreach (var train in trains)
                if (train.State == TrainState.Moving) Move(train);
            foreach (var train in trains)
                if (train.State != TrainState.Queued) Release(train);
            Grant();
        }
    }

    private void Move(Train train)
    {
        long step = builder.Rules.StepMm;
        train.Centre = train.ToEnd ? Math.Min(train.Target, train.Centre + step) : Math.Max(train.Target, train.Centre - step);
        if (train.Centre != train.Target) return;
        if (train.Stop == 0 || train.Stop == train.Route.LastStop)
        {
            train.State = TrainState.Stopped;
            train.Since = Tick + builder.Rules.DwellTicks + train.Delay;
            train.Trips++;
        }
        else
        {
            train.State = TrainState.Waiting;
            train.Since = Tick;
        }
    }

    // Occupied track stays held however long the train stands on it.
    private void Release(Train train)
    {
        long half = builder.Rules.HalfTrainMm;
        foreach (var span in train.Passage.Spans)
            if (train.Network.Holders[span.Block] == train.Id &&
                (train.ToEnd ? train.Centre - half >= span.ToMm : train.Centre + half <= span.FromMm))
                train.Network.Holders[span.Block] = 0;
    }

    private void Grant()
    {
        FindReady();
        foreach (var train in ready) Turn(train);
        foreach (var train in ready)
        {
            if (Blocked(train) || GivesWayTo(train) != null) continue;
            if (train.State == TrainState.Queued)
            {
                Enter(train);
                Turn(train);
                if (train.State != TrainState.Waiting || Blocked(train) || GivesWayTo(train) != null) continue;
            }
            Depart(train);
        }
    }

    // Trains due to do something, in order of priority.
    private void FindReady()
    {
        ready.Clear();
        foreach (var train in trains)
            if (train.State != TrainState.Moving && train.Since <= Tick) ready.Add(train);
        if (ready.Count > 1) ready.Sort(static (a, b) => Older(a, b) ? -1 : Older(b, a) ? 1 : 0);
    }

    private static bool Older(Train a, Train b) => a.Since != b.Since ? a.Since < b.Since : a.Id < b.Id;

    private void Enter(Train train)
    {
        train.Centre = train.Origin = train.Target = train.Passage.Stops[train.Stop];
        Hold(train);
        train.State = TrainState.Stopped;
        train.Since = Tick + train.Delay;
    }

    // A stopped train that is due turns round and starts to wait. Since still holds the due tick.
    private void Turn(Train train)
    {
        if (train.State != TrainState.Stopped || train.Since > Tick) return;
        // Trains only stop at the ends of their route. Both passages share the track there.
        // Keep the distance to that end unchanged.
        long arrived = train.Passage.Path.LengthMm;
        train.ToEnd = !train.ToEnd;
        if (!train.ToEnd) train.Centre += train.Passage.Path.LengthMm - arrived;
        train.Origin = train.Target = train.Centre;
        train.State = TrainState.Waiting;
    }

    private void Depart(Train train)
    {
        train.Origin = train.Centre;
        train.Stop = train.NextStop;
        train.Target = train.Passage.Stops[train.Stop];
        train.State = TrainState.Moving;
        Hold(train);
    }

    // The part of the route a waiting or queued train asks for.
    private static (long From, long To) Request(Train train)
    {
        long next = train.Passage.Stops[train.State == TrainState.Queued ? train.Stop : train.NextStop];
        return (train.State == TrainState.Queued ? next : train.Centre, next);
    }

    private bool Blocked(Train train)
    {
        var (from, to) = Request(train);
        return Obstacle(train, from, to) >= 0;
    }

    // Returns the older waiter that a train must let through first, or null. Needs the current ready list.
    //
    // Reserving all or nothing could otherwise leave a train behind forever while others keep taking parts of
    // what it needs. A waiter never holds back a train that it depends on, nor one that a still older waiter
    // depends on. The oldest waiter therefore always has a dependency that is free to go, unless they all block
    // each other, which RailNetwork.Limit rules out.
    private Train? GivesWayTo(Train train)
    {
        foreach (var waiter in ready)
        {
            if (waiter == train) return null;
            if (waiter.Network != train.Network || waiter.State is not (TrainState.Waiting or TrainState.Queued) || !Blocked(waiter)) continue;
            if (DependsOn(waiter, train)) return null;
            if (Compete(waiter, train)) return waiter;
        }
        return null;
    }

    private bool Compete(Train a, Train b)
    {
        var (from, to) = Request(a);
        var (otherFrom, otherTo) = Request(b);
        foreach (var span in a.Passage.Spans)
            if (Touches(span, from, to))
                foreach (var other in b.Passage.Spans)
                    if (other.Block == span.Block && Touches(other, otherFrom, otherTo)) return true;
        return false;
    }

    // Follows the holders of requested track from one waiting train to the next.
    private bool DependsOn(Train waiter, Train wanted)
    {
        mark = unchecked(mark + 1);
        search.Clear();
        search.Add(waiter);
        waiter.Mark = mark;
        for (int i = 0; i < search.Count; i++)
        {
            var train = search[i];
            // Trains that move or pause at an end carry on without anybody's help.
            if (train.State is TrainState.Moving or TrainState.Stopped) continue;
            var (from, to) = Request(train);
            foreach (var span in train.Passage.Spans)
            {
                int holder = train.Network.Holders[span.Block];
                if (holder == 0 || holder == train.Id || !Touches(span, from, to)) continue;
                foreach (var other in trains)
                {
                    if (other.Id != holder || other.Mark == mark) continue;
                    if (other == wanted) return true;
                    other.Mark = mark;
                    search.Add(other);
                }
            }
        }
        return false;
    }

    // Whether any part of the train touches a block on the way from one position to another.
    private bool Touches(BlockSpan span, long from, long to)
    {
        long half = builder.Rules.HalfTrainMm;
        return span.ToMm > Math.Min(from, to) - half && span.FromMm < Math.Max(from, to) + half;
    }

    // First block in travel order held by another train, or -1.
    private int Obstacle(Train train, long from, long to)
    {
        int found = -1;
        foreach (var span in train.Passage.Spans)
        {
            int holder = train.Network.Holders[span.Block];
            if (holder == 0 || holder == train.Id || !Touches(span, from, to)) continue;
            if (train.ToEnd || train.State == TrainState.Queued) return span.Block;
            found = span.Block;
        }
        return found;
    }

    // A train holds the track under it and everything up to its next stop.
    private void Hold(Train train)
    {
        foreach (var span in train.Passage.Spans)
            if (Touches(span, train.Centre, train.Target)) train.Network.Holders[span.Block] = train.Id;
    }

    public ImmutableArray<TrainView> Trains
    {
        get
        {
            FindReady();
            return [.. trains.Select(View)];
        }
    }

    public ImmutableArray<BlockView> Blocks => [.. Ordered.SelectMany(network => network.Holders.Select((holder, block) =>
        new BlockView(network.Number, network.Name(block), Length(network, block), holder)))];

    public ImmutableArray<SignalView> Signals => [.. Ordered.Where(n => n.Main.Exclusive == null).SelectMany(network =>
        Enumerable.Range(0, 2 * network.Loops).Select(i =>
        {
            int block = 3 * (i / 2) + 1 + i % 2;
            bool towardsEnd = i % 2 == 0;
            var passage = towardsEnd ? network.Main.Outward : network.Main.Return;
            long at = passage.Stops[i / 2 + 1] + (towardsEnd ? 1 : -1) * builder.Rules.SignalMm;
            string name = network.Name(block);
            bool clear = trains.Any(t => t.Network == network && ClearedSignal(t) == name);
            return new SignalView(network.Number, name, towardsEnd ? Terminal.End : Terminal.Start, passage.Path, at, clear);
        }))];

    private static long Length(RailNetwork network, int block)
    {
        // A route that takes a single train has no block boundaries of its own.
        foreach (var route in network.Routes.Where(r => r.Exclusive == null))
        foreach (var passage in new[] { route.Outward, route.Return })
        foreach (var span in passage.Spans)
            if (span.Block == block) return span.ToMm - span.FromMm;
        return network.Routes[Math.Max(0, block - 3 * network.Loops)].Outward.Path.LengthMm;
    }

    // An exit signal returns to stop once the last wagon has passed its post.
    private string? ClearedSignal(Train train)
    {
        int previous = train.Stop - (train.ToEnd ? 1 : -1);
        if (train.State != TrainState.Moving || previous <= 0 || previous >= train.Route.LastStop ||
            Math.Abs(train.Centre - train.Origin) >= builder.Rules.HalfTrainMm + builder.Rules.SignalMm) return null;
        foreach (var span in train.Passage.Spans)
            if (span.FromMm <= train.Origin && span.ToMm >= train.Origin) return train.Network.Name(span.Block);
        return null;
    }

    private TrainView View(Train train)
    {
        long step = builder.Rules.StepMm;
        bool queued = train.State == TrainState.Queued, moving = train.State == TrainState.Moving;
        string reason = "";
        if (queued || train.State == TrainState.Waiting)
        {
            var (from, to) = Request(train);
            int block = Obstacle(train, from, to);
            reason = block >= 0 ? $"{train.Network.Name(block)} held by train {train.Network.Holders[block]}" :
                GivesWayTo(train) is { } other ? $"gives way to train {other.Id}" : "";
        }
        long? remaining = moving ? (Math.Abs(train.Target - train.Centre) + step - 1) / step :
            train.State == TrainState.Stopped ? train.Since - Tick : null;
        return new(train.Id, train.Route.Number, train.State, train.ToEnd ? Terminal.End : Terminal.Start, queued ? null : train.Passage.Path,
            train.Centre, train.Target, moving ? step : 0, remaining, ClearedSignal(train), train.Trips, reason);
    }
}
