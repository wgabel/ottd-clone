using System.Collections.Immutable;
using Transport.World;

namespace Transport.Simulation;

// Stopped trains pause at a destination. Held trains were stopped by the player and stay until started again.
public enum TrainState { Stopped, Waiting, Moving, Held }

// Immutable observation of one train. Path covers its current journey, always drawn from the last vehicle to the first,
// so vehicle 0 is nearest the end of the path whichever way the train runs. UntilChange counts ticks and is null
// whenever the next change depends on something else.
public sealed record TrainView(int Id, TrackEnd From, TrackEnd To, TrainState State, RailPath Path, long CentreMm,
    long TargetMm, long StepMm, long? UntilChange, int Trips, bool Jammed, string Reason)
{
    // Exact position part way to the next tick. A moving train is always free to reach its target.
    public long CentreAt(double fraction)
    {
        if (State != TrainState.Moving) return CentreMm;
        long step = Math.Min(Math.Abs(TargetMm - CentreMm), (long)(StepMm * Math.Clamp(fraction, 0, 1)));
        return CentreMm + Math.Sign(TargetMm - CentreMm) * step;
    }
}

public readonly record struct BlockView(string Name, long LengthMm, int Holder);

// The exit of a passing place. Clear means that a train has reserved the track beyond it. Pose faces the way out.
public readonly record struct SignalView(string Block, RailPose Pose, bool Clear);

// Moves every train in the game, one tick at a time. Each tick runs these phases in order.
//   1. Move trains in number order, clipping to the exact stop.
//   2. Release blocks once the last wagon has left them.
//   3. Grant departures by longest wait, then by lowest train number. A train that could leave still gives way
//      to an older waiter that needs the same track, unless that waiter depends on it. See GivesWayTo.
// A train reserves everything up to its next stop at once or nothing. The model visits every train each tick.
// Correctness comes first. Event-driven versions must reproduce this one before they can replace it.
//
// Track that no train stands on or has reserved can be edited at any time. After an edit every train keeps the track
// it holds and plans the rest of its journey again.
public sealed partial class RailTraffic
{
    private sealed class Train
    {
        public required int Id;
        public required int Delay;
        // The two ends that the train runs between, and which one it is heading for.
        public required TrackEnd A, B;
        public required bool ToB;
        // True while the train runs with its first vehicle at the rear.
        public required bool Backward;
        public required TrainPlan Plan;
        public TrainState State;
        // Distances along the plan. Target equals Centre unless the train is moving.
        public long Centre, Target;
        // The tick when a pause ends, then the tick when a wait began.
        public long Since;
        public int Trips;
        public int Component;
        // The blocks that the train touches at each place where it may stop, while it runs back and forth.
        public int[][] Rests = [];
        // Scratch value of the dependency search.
        public int Mark;
        public TrackEnd Destination => ToB ? B : A;
    }

    private readonly RailScenario rules;
    private RailNetwork network = RailNetwork.Empty;
    private int[] holders = [];
    // Blocks that the dependency search last looked at.
    private int[] requested = [];
    private int request;
    private readonly List<Train> trains = [];
    private readonly List<Train> ready = [], search = [];
    private int lastId, mark;

    internal RailTraffic(RailScenario rules) => this.rules = rules;

    private long Half => rules.HalfTrainMm;
    public long Tick { get; private set; }
    public bool IsEmpty => trains.Count == 0;

    // Returns an explanation if the train was not added.
    internal string? Add(TrackEnd start, TrackEnd destination, int delay)
    {
        if (delay < 0) return "Use a nonnegative delay.";
        if (Tick > long.MaxValue / 2) return "The clock is too close to its limit for more trains.";
        if (network.Route(start, destination, 2 * Half) is not { } legs) return "No train can run between these ends.";
        var plan = new TrainPlan(network, legs, destination, Half);
        if (plan.LengthMm < rules.MinimumRouteMm) return $"Select at least {rules.MinimumRouteMm / 1000d:g} m of track.";
        // Without a place to pass, a second train on the same route could never let the first one by.
        if (trains.Find(t => (t.A, t.B) == (start, destination) || (t.B, t.A) == (start, destination)) is { } other && !plan.HasWaitingPlace)
            return $"Only one train can use this route, and train {other.Id} does. Add a passing loop.";
        foreach (var span in plan.Blocks)
            if (span.FromMm < 2 * Half && holders[span.Block] != 0) return $"Train {holders[span.Block]} is in the way at this end.";
        var train = new Train
        {
            Id = checked(++lastId), Delay = delay, A = start, B = destination, ToB = true, Backward = false, Plan = plan,
            State = TrainState.Stopped, Centre = Half, Target = Half, Since = Tick + delay
        };
        Settle(train);
        trains.Add(train);
        Hold(train);
        Grant();
        return null;
    }

    public bool Remove(int id) => Remove(t => t.Id == id) > 0;
    public int Clear() => Remove(_ => true);
    internal int RemoveNear(int track) => Remove(t => t.Component == network.Component(track));

    private int Remove(Predicate<Train> match)
    {
        int removed = trains.RemoveAll(match);
        if (removed == 0) return 0;
        HoldAll();
        Grant();
        return removed;
    }

    // Stops a train where it stands. It gives back the track ahead, so other trains and construction can use it.
    public bool Stop(int id)
    {
        if (trains.Find(t => t.Id == id) is not { State: not TrainState.Held } train) return false;
        Halt(train);
        HoldAll();
        Grant();
        return true;
    }

    public int StopAll()
    {
        int stopped = 0;
        foreach (var train in trains)
            if (train.State != TrainState.Held) { Halt(train); stopped++; }
        HoldAll();
        return stopped;
    }

    private void Halt(Train train)
    {
        train.State = TrainState.Held;
        train.Target = train.Centre;
        train.Since = Tick;
    }

    public bool Start(int id)
    {
        if (trains.Find(t => t.Id == id) is not { State: TrainState.Held } train) return false;
        (train.State, train.Since) = (TrainState.Waiting, Tick);
        Grant();
        return true;
    }

    public int StartAll()
    {
        int started = 0;
        foreach (var train in trains)
            if (train.State == TrainState.Held) { (train.State, train.Since) = (TrainState.Waiting, Tick); started++; }
        Grant();
        return started;
    }

    // Sends a train to run between two other ends, starting from wherever it is.
    internal string? Assign(int id, TrackEnd a, TrackEnd b)
    {
        if (trains.Find(t => t.Id == id) is not { } train) return "Unknown train. See train list for numbers.";
        if (network.Route(a, b, 2 * Half) is not { } legs || legs.Sum(l => l.LengthMm) < rules.MinimumRouteMm)
            return $"Select at least {rules.MinimumRouteMm / 1000d:g} m of track.";
        // Keep the current destination if the new route shares it. Otherwise prefer the end of the route.
        bool toB = train.Destination != a;
        foreach (bool choice in new[] { toB, !toB })
        {
            var (plan, turned) = Plan(train, choice ? b : a);
            if (!plan.Reaches) continue;
            (train.A, train.B, train.ToB) = (a, b, choice);
            Adopt(train, plan, turned);
            Settle(train);
            HoldAll();
            Grant();
            return null;
        }
        return train.State == TrainState.Moving ? $"Train {id} cannot reach this route from the track it has reserved. Stop it first." :
            $"Train {id} cannot reach this route from where it stands.";
    }

    // Plans the rest of a journey from the track that a train holds. A train that stands still may also turn round.
    // Both ways are compared by length and running straight on wins a tie.
    private (TrainPlan Plan, bool Turned) Plan(Train train, TrackEnd destination)
    {
        var held = train.Plan.Slice(train.Centre - Half, train.Target + Half);
        var ahead = network.Extend(held, destination, 2 * Half);
        bool turned = false;
        if (train.State != TrainState.Moving)
        {
            ImmutableArray<Leg> back = [.. held.Reverse().Select(l => new Leg(l.Track, l.ToMm, l.FromMm))];
            if (network.Extend(back, destination, 2 * Half) is { } other && (ahead is not { } way || other.Cost < way.Cost)) (ahead, turned) = (other, true);
        }
        return (new(network, ahead?.Legs ?? held, destination, Half), turned);
    }

    private void Adopt(Train train, TrainPlan plan, bool turned)
    {
        train.Plan = plan;
        train.Backward ^= turned;
        train.Target = Half + train.Target - train.Centre;
        train.Centre = Half;
    }

    // Facts about a train that only change with the network or its orders.
    private void Settle(Train train)
    {
        train.Component = network.Component(train.Plan.Legs[0].Track);
        IEnumerable<int[]> Rests(TrackEnd from, TrackEnd to)
        {
            if (!network.Has(from.Track) || !network.Has(to.Track) || network.Route(from, to, 0) is not { } legs) return [];
            var plan = new TrainPlan(network, legs, to, Half);
            return plan.Stops.Select(stop => plan.Blocks.Where(b => Touches(b, stop, stop)).Select(b => b.Block).ToArray());
        }
        train.Rests = [.. Rests(train.A, train.B), .. Rests(train.B, train.A)];
    }

    // Takes over an edited network. TrackBuilder has checked that the edit touches no track that a train holds.
    internal void Use(RailNetwork edited)
    {
        network = edited;
        holders = new int[network.Blocks.Count];
        requested = new int[network.Blocks.Count];
        foreach (var train in trains)
        {
            var (plan, turned) = Plan(train, train.Destination);
            Adopt(train, plan, turned);
            Settle(train);
        }
        HoldAll();
        Grant();
    }

    // Removing a switch joins the track on both sides into one block. Explains if two trains hold parts of it.
    internal string? Conflict(RailNetwork edited)
    {
        var held = new Dictionary<int, int>();
        foreach (var train in trains)
        foreach (var span in edited.Along(train.Plan.Slice(train.Centre - Half, train.Target + Half)).Blocks)
            if (!held.TryAdd(span.Block, train.Id) && held[span.Block] != train.Id)
                return $"Without this track nothing would separate trains {held[span.Block]} and {train.Id}. Move or remove one of them first.";
        return null;
    }

    // The first train that stands on part of a track or has reserved it, or 0.
    internal int Occupant(int track, long from, long to)
    {
        foreach (var train in trains)
        foreach (var leg in train.Plan.Slice(train.Centre - Half, train.Target + Half))
            if (leg.Track == track && Math.Max(leg.FromMm, leg.ToMm) > from && Math.Min(leg.FromMm, leg.ToMm) < to) return train.Id;
        return 0;
    }

    public void Run(long ticks)
    {
        ArgumentOutOfRangeException.ThrowIfNegative(ticks);
        long end = checked(Tick + ticks);
        // Nothing changes by itself while every train is held or waits for the player.
        while (Tick < end)
        {
            if (!trains.Exists(static t => t.State is TrainState.Moving or TrainState.Stopped)) { Tick = end; return; }
            Tick++;
            foreach (var train in trains)
                if (train.State == TrainState.Moving) Move(train);
            Grant();
        }
    }

    private void Move(Train train)
    {
        train.Centre = Math.Min(train.Target, train.Centre + rules.StepMm);
        Release(train);
        if (train.Centre != train.Target) return;
        (train.State, train.Since) = (TrainState.Waiting, Tick);
        if (!train.Plan.IsDestination(train.Centre)) return;
        train.Trips++;
        (train.State, train.Since) = (TrainState.Stopped, Tick + rules.DwellTicks + train.Delay);
        Turn(train);
    }

    // Plans the way back as soon as a train arrives.
    private void Turn(Train train)
    {
        train.ToB = !train.ToB;
        var done = train.Plan;
        if (done.Next is not { } next)
        {
            var (plan, turned) = Plan(train, train.Destination);
            if (done.Previous is { } earlier && earlier.Legs.SequenceEqual(plan.Legs)) plan = earlier;
            else plan.Previous = done;
            done.Next = next = (plan, turned);
        }
        Adopt(train, next.Plan, next.Turned);
    }

    // Occupied track stays held however long the train stands on it.
    private void Release(Train train)
    {
        long tail = train.Centre - Half, step = rules.StepMm;
        foreach (var span in train.Plan.Blocks)
        {
            if (span.FromMm >= tail) return;
            if (span.ToMm > tail || span.ToMm <= tail - step || holders[span.Block] != train.Id) continue;
            // The same switch can lie ahead a second time.
            bool again = false;
            foreach (var other in train.Plan.Blocks) again |= other.Block == span.Block && Touches(other, train.Centre, train.Target);
            if (!again) holders[span.Block] = 0;
        }
    }

    // Trains hold the track under them and everything up to their next stop.
    private void Hold(Train train)
    {
        foreach (var span in train.Plan.Blocks)
            if (Touches(span, train.Centre, train.Target)) holders[span.Block] = train.Id;
    }

    private void HoldAll()
    {
        Array.Clear(holders);
        foreach (var train in trains) Hold(train);
    }

    private void Grant()
    {
        FindReady();
        foreach (var train in ready) train.State = TrainState.Waiting;
        foreach (var train in ready)
        {
            if (!CanGo(train) || GivesWayTo(train) != null) continue;
            train.Target = train.Plan.NextStop(train.Centre)!.Value;
            train.State = TrainState.Moving;
            Hold(train);
        }
    }

    // Trains due to leave, in order of priority.
    private void FindReady()
    {
        ready.Clear();
        foreach (var train in trains)
            if (train.State is TrainState.Waiting or TrainState.Stopped && train.Since <= Tick) ready.Add(train);
        if (ready.Count > 1) ready.Sort(static (a, b) => Older(a, b) ? -1 : Older(b, a) ? 1 : 0);
    }

    private static bool Older(Train a, Train b) => a.Since != b.Since ? a.Since < b.Since : a.Id < b.Id;

    private bool CanGo(Train train) => train.Plan.NextStop(train.Centre) is long next && Obstacle(train, train.Centre, next) < 0;

    // Returns the older waiter that a train must let through first, or null. Needs the current ready list.
    //
    // Reserving all or nothing could otherwise leave a train behind forever while others keep taking parts of
    // what it needs. A waiter never holds back a train that it depends on, nor one that a still older waiter
    // depends on. A waiter that nothing but the player can help holds back nobody.
    private Train? GivesWayTo(Train train)
    {
        foreach (var waiter in ready)
        {
            if (waiter == train) return null;
            if (waiter.Component != train.Component || waiter.State != TrainState.Waiting || CanGo(waiter)) continue;
            var (depends, hopeless, _) = Dependencies(waiter, train);
            if (depends) return null;
            if (!hopeless && Compete(waiter, train)) return waiter;
        }
        return null;
    }

    private bool Compete(Train a, Train b)
    {
        if (a.Plan.NextStop(a.Centre) is not long next || b.Plan.NextStop(b.Centre) is not long otherNext) return false;
        foreach (var span in a.Plan.Blocks)
            if (Touches(span, a.Centre, next))
                foreach (var other in b.Plan.Blocks)
                    if (other.Block == span.Block && Touches(other, b.Centre, otherNext)) return true;
        return false;
    }

    // Follows the holders of requested track from one waiting train to the next. Hopeless means that no train in this
    // chain can ever clear the way by itself. Jammed means that this is not because a train waits for the player.
    private (bool Wanted, bool Hopeless, bool Jammed) Dependencies(Train waiter, Train? wanted)
    {
        mark = unchecked(mark + 1);
        search.Clear();
        search.Add(waiter);
        waiter.Mark = mark;
        bool hopeless = true, jammed = true;
        for (int i = 0; i < search.Count; i++)
        {
            var train = search[i];
            if (train.State is TrainState.Moving or TrainState.Stopped) { hopeless = jammed = false; continue; }
            long? next = train.Plan.NextStop(train.Centre);
            if (train.State == TrainState.Held || next == null) { jammed = false; continue; }
            bool free = true;
            request++;
            foreach (var span in train.Plan.Blocks)
                if (Touches(span, train.Centre, next.Value)) requested[span.Block] = request;
            foreach (var span in train.Plan.Blocks)
            {
                int holder = holders[span.Block];
                if (holder == 0 || holder == train.Id || !Touches(span, train.Centre, next.Value)) continue;
                free = false;
                foreach (var other in trains)
                {
                    if (other.Id != holder || other.Mark == mark) continue;
                    if (other == wanted) return (true, false, false);
                    // There is no point in waiting for a train that is in the way wherever it stops.
                    if (other.State != TrainState.Held && AlwaysInTheWay(other)) continue;
                    other.Mark = mark;
                    search.Add(other);
                }
            }
            if (free) hopeless = jammed = false;
        }
        return (false, hopeless, jammed);
    }

    // Whether a train touches the blocks last marked as requested at every place where it stops.
    private bool AlwaysInTheWay(Train train)
    {
        foreach (int[] rest in train.Rests)
        {
            bool touches = false;
            foreach (int block in rest) touches |= requested[block] == request;
            if (!touches) return false;
        }
        return train.Rests.Length > 0;
    }

    // Whether any part of the train touches a block on the way from one position to another.
    private bool Touches(BlockSpan span, long from, long to) => span.ToMm > from - Half && span.FromMm < to + Half;

    // First block in travel order held by another train, or -1.
    private int Obstacle(Train train, long from, long to)
    {
        foreach (var span in train.Plan.Blocks)
            if (holders[span.Block] is var holder && holder != 0 && holder != train.Id && Touches(span, from, to)) return span.Block;
        return -1;
    }

    public ImmutableArray<TrainView> Trains
    {
        get
        {
            FindReady();
            return [.. trains.Select(View)];
        }
    }

    public ImmutableArray<BlockView> Blocks => [.. network.Blocks.Select((b, i) => new BlockView(b.Name, b.LengthMm, holders[i]))];

    // A signal is clear while a train that has reserved the track beyond it has yet to pass.
    public ImmutableArray<SignalView> Signals => [.. network.Places.Select(place =>
    {
        var path = network.Segment(place.Track).Path;
        long at = Math.Clamp(place.AtMm + (place.Forward ? rules.SignalMm : -rules.SignalMm), 0, path.LengthMm);
        var pose = path.PointAt(at);
        bool clear = trains.Exists(t => t.State == TrainState.Moving && t.Plan.Slice(t.Centre + Half, t.Target + Half).Any(l =>
            l.Track == place.Track && l.Forward == place.Forward && Math.Min(l.FromMm, l.ToMm) <= at && Math.Max(l.FromMm, l.ToMm) > at));
        return new SignalView(network.Blocks[place.Block].Name, place.Forward ? pose : pose with { Angle = pose.Angle + Math.PI }, clear);
    })];

    private TrainView View(Train train)
    {
        bool moving = train.State == TrainState.Moving, jammed = false;
        long length = train.Plan.LengthMm;
        string reason = "";
        if (train.State == TrainState.Held) reason = "stopped by you";
        else if (!train.Plan.Reaches && !moving) reason = "no track leads to its destination";
        else if (train.State == TrainState.Waiting && train.Plan.NextStop(train.Centre) is long next)
        {
            int block = Obstacle(train, train.Centre, next);
            jammed = block >= 0 && Dependencies(train, null).Jammed;
            reason = block >= 0 ? $"{network.Blocks[block].Name} held by train {holders[block]}{(jammed ? ", jammed" : "")}" :
                GivesWayTo(train) is { } other ? $"gives way to train {other.Id}" : "";
        }
        long? remaining = moving ? (train.Target - train.Centre + rules.StepMm - 1) / rules.StepMm :
            train.State == TrainState.Stopped ? train.Since - Tick : null;
        long Shown(long mm) => train.Backward ? length - mm : mm;
        return new(train.Id, train.ToB ? train.A : train.B, train.Destination, train.State, train.Backward ? train.Plan.Reversed : train.Plan.Path,
            Shown(train.Centre), Shown(train.Target), moving ? rules.StepMm : 0, remaining, train.Trips, jammed, reason);
    }
}
