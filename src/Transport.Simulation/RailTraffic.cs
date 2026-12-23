using System.Collections.Immutable;
using Transport.World;

namespace Transport.Simulation;

public enum TrainState { Queued, Stopped, Waiting, Moving }

// Immutable observation of one scheduled train. A queued train has no path or position yet.
// UntilChangeMs is null whenever the next change depends on another train.
public sealed record TrainView(int Id, int Line, TrainState State, Terminal Heading, RailPath? Path, long CentreMm,
    int SpeedMmPerSecond, long? UntilChangeMs, Terminal? ClearedExit, int Trips, string Reason);

public readonly record struct BlockView(int Line, string Name, long LengthMm, int Holder);

// By default trains use the straight towards the end and the detour back. Fixed choices serve timetable comparisons.
internal enum TrackChoice { ByDirection, Straight, Loop }

// Fixed-tick reference model for any number of scheduled trains. One tick is one millisecond and speed is an
// integer in mm per tick, so positions need no rounding. Every tick runs these phases in order.
//   1. Move trains in number order, clipping to the exact stop.
//   2. Release blocks once the last wagon has left them.
//   3. Grant departures by longest wait, then by lowest train number.
// A train reserves everything up to its next stop at once or nothing. The model visits every train each tick.
// Correctness comes first. Event-driven versions must reproduce this one before they can replace it.
public sealed partial class RailTraffic
{
    private sealed class Train
    {
        public required int Id;
        public required ServiceLine Line;
        public required int DelayMs;
        public required Passage Outward, Return;
        // Direction of the current trip. A stopped or queued train still points at its terminal.
        public bool ToEnd;
        public TrainState State;
        public int Stop;
        public long Centre, Origin, Target;
        // The due tick while stopped or queued, then the tick when a wait began.
        public long Since;
        public int Trips;
        public Passage Passage => ToEnd ? Outward : Return;
    }

    private readonly TrackBuilder builder;
    private readonly bool releaseWhenParked;
    private readonly List<ServiceLine> lines = [];
    private readonly List<Train> trains = [];
    private readonly List<Train> ready = [];
    private int lastId;

    // Holding track until the other train has parked reproduces LoopInterlocking. Normal traffic releases earlier.
    internal RailTraffic(TrackBuilder builder, bool releaseWhenParked = false)
    {
        this.builder = builder;
        this.releaseWhenParked = releaseWhenParked;
    }

    public long Tick { get; private set; }
    public bool IsEmpty => trains.Count == 0;
    internal bool Uses(int chain) => lines.Any(l => l.Chain == chain);
    public ImmutableArray<TrainView> Trains => [.. trains.Select(View)];
    public ImmutableArray<BlockView> Blocks => [.. lines.OrderBy(line => line.Route).SelectMany(line => line.Holders.Select((holder, block) =>
        new BlockView(line.Route, line.Name(block), Length(line, block), holder)))];

    // Returns an explanation if the train was not added.
    public string? Add(bool atEnd, int delayMs = 0) => Add(atEnd, delayMs, TrackChoice.ByDirection);

    internal string? Add(bool atEnd, int delayMs, TrackChoice choice)
    {
        if (delayMs < 0) return "Use a nonnegative delay.";
        if (Tick > long.MaxValue / 2) return "The clock is too close to its limit for scheduled trains.";
        if (builder.Active != null) return "Recall the dispatched trains first.";
        var plan = builder.CompileLine(out string? error);
        if (plan == null) return error;
        var line = lines.Find(l => l.Chain == plan.Chain) ?? plan;
        var rules = builder.Rules;
        if (choice == TrackChoice.ByDirection && line.Loops > 0 && builder.ShortestTerminalMm(line) < 2 * rules.HalfTrainMm)
            return $"Leave at least {2 * rules.HalfTrainMm / 1000d:g} m between each end of the line and its nearest loop.";
        if (trains.Count(t => t.Line == line) >= line.Capacity)
            return $"This line can keep at most {line.Capacity} trains moving with {line.Loops} passing loops. Another train could block all of them.";
        if (line == plan) lines.Add(line);
        var train = new Train
        {
            Id = checked(++lastId), Line = line, DelayMs = delayMs, ToEnd = atEnd, Since = Tick,
            Outward = choice == TrackChoice.Loop ? line.Detour : line.Straight,
            Return = choice == TrackChoice.Straight ? line.Straight : line.Detour,
            Stop = atEnd ? line.LastStop : 0
        };
        trains.Add(train);
        Grant();
        return null;
    }

    public bool Remove(int id)
    {
        int index = trains.FindIndex(t => t.Id == id);
        if (index < 0) return false;
        var line = trains[index].Line;
        trains.RemoveAt(index);
        for (int b = 0; b < line.Holders.Length; b++)
            if (line.Holders[b] == id) line.Holders[b] = 0;
        if (!trains.Exists(t => t.Line == line)) lines.Remove(line);
        Grant();
        return true;
    }

    public void Clear()
    {
        trains.Clear();
        lines.Clear();
    }

    public void AdvanceTo(long tick)
    {
        ArgumentOutOfRangeException.ThrowIfLessThan(tick, Tick);
        if (IsEmpty) Tick = tick;
        while (Tick < tick)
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
        int speed = builder.Rules.SpeedMps;
        train.Centre = train.ToEnd ? Math.Min(train.Target, train.Centre + speed) : Math.Max(train.Target, train.Centre - speed);
        if (train.Centre != train.Target) return;
        if (train.Stop == 0 || train.Stop == train.Line.LastStop)
        {
            train.State = TrainState.Stopped;
            train.Since = Tick + builder.Rules.DwellMs + train.DelayMs;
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
        if (releaseWhenParked && train.State == TrainState.Moving) return;
        long half = builder.Rules.HalfTrainMm;
        foreach (var span in train.Passage.Spans)
            if (train.Line.Holders[span.Block] == train.Id &&
                (train.ToEnd ? train.Centre - half >= span.ToMm : train.Centre + half <= span.FromMm))
                train.Line.Holders[span.Block] = 0;
    }

    private void Grant()
    {
        ready.Clear();
        foreach (var train in trains)
        {
            if (train.State == TrainState.Moving || train.Since > Tick) continue;
            ready.Add(train);
        }
        if (ready.Count > 1)
            ready.Sort(static (a, b) => a.Since != b.Since ? a.Since.CompareTo(b.Since) : a.Id.CompareTo(b.Id));
        foreach (var train in ready)
        {
            if (train.State == TrainState.Queued) Enter(train);
            if (train.State != TrainState.Queued && train.Since <= Tick) Depart(train);
        }
    }

    private void Enter(Train train)
    {
        if (Obstacle(train) >= 0) return;
        train.Line.Holders[TerminalBlock(train)] = train.Id;
        train.Centre = train.Origin = train.Target = train.Passage.Stops[train.Stop];
        train.State = TrainState.Stopped;
        train.Since = Tick + train.DelayMs;
    }

    private void Depart(Train train)
    {
        if (train.State == TrainState.Stopped)
        {
            // Trains only stop at terminals, where they reverse. Both passages share the terminal track. Keep the distance to that terminal unchanged.
            var arrived = train.Passage;
            train.ToEnd = !train.ToEnd;
            if (!train.ToEnd) train.Centre += train.Passage.Path.LengthMm - arrived.Path.LengthMm;
        }
        if (Obstacle(train) >= 0)
        {
            // Since still holds the due tick, which is when this wait began.
            train.State = TrainState.Waiting;
            return;
        }
        var (single, refuge) = Needs(train);
        train.Line.Holders[single] = train.Id;
        if (refuge >= 0) train.Line.Holders[refuge] = train.Id;
        train.Origin = train.Centre;
        train.Stop += train.ToEnd ? 1 : -1;
        train.Target = train.Passage.Stops[train.Stop];
        train.State = TrainState.Moving;
    }

    private static int TerminalBlock(Train train) => ServiceLine.SingleTrack(train.Stop == 0 ? 0 : train.Line.Loops);

    // The single track ahead and the refuge beyond it, or -1 when the next stop is a terminal.
    private static (int Single, int Refuge) Needs(Train train)
    {
        int next = train.Stop + (train.ToEnd ? 1 : -1);
        int single = ServiceLine.SingleTrack(Math.Min(train.Stop, next));
        if (next == 0 || next == train.Line.LastStop) return (single, -1);
        return (single, 3 * (next - 1) + (train.Passage == train.Line.Detour ? 2 : 1));
    }

    // First block held by another train that keeps this one where it is, or -1.
    private static int Obstacle(Train train)
    {
        bool Taken(int block) => block >= 0 && train.Line.Holders[block] is var holder && holder != 0 && holder != train.Id;
        if (train.State == TrainState.Queued) return Taken(TerminalBlock(train)) ? TerminalBlock(train) : -1;
        var (single, refuge) = Needs(train);
        return Taken(single) ? single : Taken(refuge) ? refuge : -1;
    }

    private static long Length(ServiceLine line, int block)
    {
        foreach (var span in line.Straight.Spans)
            if (span.Block == block) return span.ToMm - span.FromMm;
        foreach (var span in line.Detour.Spans)
            if (span.Block == block) return span.ToMm - span.FromMm;
        throw new ArgumentOutOfRangeException(nameof(block));
    }

    private TrainView View(Train train)
    {
        var rules = builder.Rules;
        bool queued = train.State == TrainState.Queued, moving = train.State == TrainState.Moving;
        string reason = "";
        if (queued || train.State == TrainState.Waiting)
        {
            int block = Obstacle(train);
            if (block >= 0) reason = $"{train.Line.Name(block)} held by train {train.Line.Holders[block]}";
        }
        long? remaining = moving ? (Math.Abs(train.Target - train.Centre) + rules.SpeedMps - 1) / rules.SpeedMps :
            train.State == TrainState.Stopped ? train.Since - Tick : null;
        // A loop exit returns to stop once the last wagon has passed its post.
        int previous = train.Stop - (train.ToEnd ? 1 : -1);
        bool cleared = moving && previous > 0 && previous < train.Line.LastStop &&
            Math.Abs(train.Centre - train.Origin) < rules.HalfTrainMm + rules.SignalMm;
        var heading = train.ToEnd ? Terminal.End : Terminal.Start;
        return new(train.Id, train.Line.Route, train.State, heading, queued ? null : train.Passage.Path, train.Centre,
            moving ? (train.ToEnd ? 1000 : -1000) * rules.SpeedMps : 0, remaining, cleared ? heading : null, train.Trips, reason);
    }
}
