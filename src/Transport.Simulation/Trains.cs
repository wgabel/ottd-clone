using System.Collections.Immutable;
using System.Runtime.InteropServices;
using Transport.World;

namespace Transport.Simulation;

// Stands at an open end of track. Trains inside occupy nothing. Numbers are never used again.
public sealed record Depot(int Id, TrackPoint At);

// Idle trains are parked or were stopped by the player. Lost trains found no way and wait for the player.
// Crashed trains never move again.
public enum TrainMode { Idle, Running, Lost, Crashed }

// When a train goes on from a stop: after the usual time, once its wagons for what it loads there are full, or after a time of its own.
public enum Departure { Loaded, Full, Timed }

// What a train does at a yard of its route. Seconds counts only for Timed.
public sealed record Stop(int Yard, ImmutableArray<Resource> Unload, ImmutableArray<Resource> Load, Departure Leave = Departure.Loaded, int Seconds = 0)
{
    // Limits of a time of its own.
    public const int LeastSeconds = 10, MostSeconds = 300;
}

// Part of the way of one train, always a whole piece of the map. Runs backward along its track when ToMm is smaller.
// Whole means that the train entered by a block signal or from a depot and keeps all others out of the block.
public readonly record struct TrainLeg(int Track, long FromMm, long ToMm)
{
    public bool Whole { get; init; }
}

// One wagon. It carries only the goods it was made for.
public sealed record WagonView(Resource Kind, int Tonnes)
{
    public int Room => Industry.WagonLoad - Tonnes;
}

// What anyone may see of a train. WaitingBlock is the occupied block that keeps a standing train from moving, or the one
// where its path is not free.
public sealed record TrainView(int Id, EngineKind? Engine, ImmutableArray<int> Cars, long LengthMm, TrainMode Mode, int? Depot, int? Destination,
    long SpeedUm, ImmutableArray<int> Blocks, int? WaitingBlock, long WaitTicks)
{
    public bool Locomotive => Engine != null;
    // It needs only a path through the block it waits for.
    public bool WaitsForPath { get; init; }
    // Yards in the order of travel, again and again. A destination comes first.
    public ImmutableArray<Stop> Route { get; init; } = [];
    // The yard it is heading for or standing at.
    public int? NextYard { get; init; }
    // Position of that yard in the route, which can name a yard more than once.
    public int Next { get; init; }
    public bool AtYard { get; init; }
    // Ticks until the train may leave the yard.
    public long LeavesIn { get; init; }
    // Tonnes in the wagons for what is loaded at the next stop, and the most they hold.
    public (int Filled, int Most) Load
    {
        get
        {
            if (Route.IsEmpty) return (0, 0);
            return (Route[Next].Load.Sum(r => Cargo[(int)r]), Route[Next].Load.Sum(r => Cars[(int)r]) * Industry.WagonLoad);
        }
    }
    // Tonnes by resource.
    public ImmutableArray<int> Cargo { get; init; } = [];
    // Cars counts wagons by resource.
    public int Wagons => Cars.Sum();
    public int Capacity => Wagons * Industry.WagonLoad;
    // The wagons from front to back, in the order of their goods. A train knows only how much it carries of each resource, so they fill from the front.
    public ImmutableArray<WagonView> Contents => [.. Industry.Resources.SelectMany(r => Enumerable.Range(0, Cars[(int)r])
        .Select(i => new WagonView(r, Math.Clamp(Cargo[(int)r] - i * Industry.WagonLoad, 0, Industry.WagonLoad))))];
    // Tonnes of the locomotive, the wagons and the load.
    public int Weight { get; init; }
    // It is slow because there is no energy.
    public bool Crawls { get; init; }
    // How much higher the front is than the rear, in percent of the length. Negative on the way down.
    public double Slope { get; init; }
}

// Trains and depots. Every moving train is visited on every tick, in order of its number.
//
// Distances along the way of a train are whole micrometres and speeds are micrometres per tick, so nothing is rounded.
// The way starts with the piece under the last wagon and ends where the next decision is due, which is a signal,
// a junction, the next stop or a depot. The blocks of these pieces are the blocks the train occupies. Behind a path
// signal the way is a path. It never ends at a junction, and other trains may hold paths in the same block that share no piece
// and no junction with it.
public sealed partial class Railway
{
    // Keeps lengths far inside 64-bit arithmetic.
    public const int MaxWagons = 10000;
    private const long Um = 1000;

    private sealed class Train
    {
        public required int Id { get; init; }
        public EngineKind? Engine;
        public bool Locomotive => Engine != null;
        // By resource.
        public readonly int[] Cars = new int[Industry.Resources.Length];
        public int Wagons => Cars.Sum();
        public TrainMode Mode;
        public int? Depot, Destination;
        public long Speed, Front;
        // Tick at which the train began to stand and wait for a block.
        public long? WaitSince;
        public readonly List<Leg> Way = [];
        public ImmutableArray<Stop> Route = [];
        public int Next;
        // While the train stands at a yard, the tick at which it leaves.
        public long? LeavesAt;
        public readonly int[] Cargo = new int[Industry.Resources.Length];
        // Tonnes that still fit into wagons for this resource.
        public int Room(Resource resource) => Cars[(int)resource] * Industry.WagonLoad - Cargo[(int)resource];

        // Derived from the way and never saved.
        public int[] Blocks = [];
        public bool CrossesItself, EndsInDepot;
        public long WayLength;
        // The answer to a question stays the same until a block becomes free or the map changes.
        public long RefusedAt = -1;
        public int RefusedBlock;
        public bool RefusedPath;
        // The path signals that are green for this train, from the moment it gets its path until its last wagon has passed.
        public TrackPoint[] Opened = [];
    }
    private readonly record struct Leg(int State, TrainLeg Part, bool AfterSignal)
    {
        public long Length => Math.Abs(Part.ToMm - Part.FromMm) * Um;
    }

    private readonly List<Train> trains = [];
    private int nextTrain = 1, nextDepot = 1;
    // Number of trains in each block, and of blocks with more than one train.
    private int[] holders = [];
    private int contested;
    private long revision;

    public ImmutableArray<Depot> Depots { get; private set; } = [];
    public int TrainCount => trains.Count;
    public ImmutableArray<TrainView> Trains => [.. trains.Select(View)];
    public bool IsFree(int block) => holders[block] == 0;

    // Whether a signal is green for trains that run along its track, or against it. A path signal is green only for a train
    // that has its path, and never from behind.
    public bool IsGreen(RailSignal signal, bool forward) => signal.IsPath
        ? forward == (signal.Way == SignalWay.Forward) && trains.Exists(t => t.Opened.Contains(signal.At))
        : IsFree(Map.BlockBeside(signal.At, forward));

    private long LengthOf(Train t) => ((t.Locomotive ? 1 : 0) + t.Wagons) * (long)Rules.VehicleLength * 1000 * Um;
    private Train? Find(int id) => trains.Find(t => t.Id == id);
    private Depot? DepotWith(int? id) => Depots.FirstOrDefault(d => d.Id == id);
    private static string NoTrain(int id) => $"There is no train {id}.";
    private static string NoDepot(int id) => $"There is no depot {id}.";

    private TrainView View(Train t)
    {
        int? block = null;
        bool path = false;
        if (t.Mode == TrainMode.Running && t.WaitSince != null)
        {
            if (t.RefusedAt == revision) (block, path) = (t.RefusedBlock, t.RefusedPath);
            else if (Decide(t) is { Verdict: Verdict.Wait } d) (block, path) = (d.Block, d.Path);
        }
        return new(t.Id, t.Engine, [.. t.Cars], LengthOf(t) / Um, t.Mode, t.Depot, t.Destination, t.Speed, [.. t.Blocks],
            block, block != null ? now - t.WaitSince!.Value : 0)
        {
            WaitsForPath = path, Route = t.Route, NextYard = t.Route.IsEmpty ? null : t.Route[t.Next].Yard, Next = t.Next, AtYard = t.LeavesAt != null,
            LeavesIn = t.LeavesAt is { } leaves ? Math.Max(0, leaves - now) : 0, Cargo = [.. t.Cargo],
            Weight = WeightOf(t), Crawls = Crawling && t.Mode == TrainMode.Running, Slope = LengthOf(t) == 0 ? 0 : RiseMm(t) * 100.0 / (LengthOf(t) / Um)
        };
    }

    // What a train is doing and, if it stands, why.
    public string Explain(TrainView t, bool paused = false)
    {
        string goal = t.Destination is { } depot ? $"depot {depot}" : t.NextYard is { } next ? $"yard {next}" : "nowhere";
        string others = t.WaitingBlock is not { } block ? "" : string.Join(", ", trains.Where(o => o.Id != t.Id && o.Blocks.Contains(block)).Select(o => o.Id));
        return t switch
        {
            { Mode: TrainMode.Crashed } => "crashed",
            { Mode: TrainMode.Lost } => $"found no way to {goal}",
            { WaitingBlock: { } b } => $"waits {t.WaitTicks / GameTime.TicksPerSecond} s for {(t.WaitsForPath ? "a path through " : "")}block {b + 1}, occupied by {(others == "" ? "itself" : $"train {others}")}",
            { Mode: TrainMode.Running, AtYard: true } => $"loads at yard {t.NextYard}{t.Route[t.Next].Leave switch
            {
                Departure.Full => $" and waits for a full load, {t.Load.Filled} of {t.Load.Most} t",
                Departure.Timed => $" and leaves in {t.LeavesIn / GameTime.TicksPerSecond} s",
                _ => ""
            }}",
            { Mode: TrainMode.Running, Depot: { } d } => $"leaves depot {d} for {goal}{(paused ? " when time runs" : "")}",
            { Mode: TrainMode.Running } => $"{(t.Crawls ? "crawls without energy" : "runs")} to {goal}{(paused ? ", time is paused" : "")}",
            { Depot: { } d } => $"is parked in depot {d}{(t.Locomotive ? "" : " without a locomotive")}",
            _ => "was stopped by the player"
        };
    }

    // The track that a train has claimed ahead of its front, in the order of travel. It ends where the next decision is due.
    public ImmutableArray<TrainLeg> ClaimedAhead(int id)
    {
        if (Find(id) is not { } t) return [];
        var ahead = ImmutableArray.CreateBuilder<TrainLeg>();
        long at = Math.Max(0, t.Front / Um);
        foreach (var leg in t.Way)
        {
            var (track, from, to) = leg.Part;
            long length = Math.Abs(to - from);
            if (at >= length) { at -= length; continue; }
            ahead.Add(leg.Part with { FromMm = from < to ? from + at : from - at });
            at = 0;
        }
        return ahead.ToImmutable();
    }

    // Point on the track under a train, measured back from its front, or null inside a depot. Faces the direction of travel.
    // Just behind the last wagon the track may no longer be known, so it continues straight.
    public RailPose? PoseInTrain(int id, long behindMm) => PlaceInTrain(id, behindMm)?.Pose;

    // The same with the height of the rails.
    public (RailPose Pose, long HeightMm)? PlaceInTrain(int id, long behindMm)
    {
        if (Find(id) is not { Way.Count: > 0 } t) return null;
        long at = t.Front / Um - behindMm;
        if (at < 0)
        {
            var (first, start, next) = t.Way[0].Part;
            var origin = Place(first, start);
            if (Depots.Any(d => d.At == origin)) return null;
            var p = PoseAt(new(first, start));
            if (start > next) p = p.Reversed;
            return (new(p.X + Math.Cos(p.Angle) * at / 1000, p.Y + Math.Sin(p.Angle) * at / 1000, p.Angle), HeightMm(new(first, start)));
        }
        foreach (var leg in t.Way)
        {
            var (track, from, to) = leg.Part;
            long length = Math.Abs(to - from);
            if (at <= length)
            {
                var place = new TrackPoint(track, from < to ? from + at : from - at);
                return (from < to ? PoseAt(place) : PoseAt(place).Reversed, HeightMm(place));
            }
            at -= length;
        }
        return null;
    }

    // Depots ---------------------------------------------------------------------------------------------------------

    // Depot within snapping distance, or null.
    public Depot? DepotNear(BuildPoint point) => Depots
        .Select(d => (Depot: d, Pose: PoseAt(d.At)))
        .Select(d => (d.Depot, Distance: double.Hypot(d.Pose.X - point.X, d.Pose.Y - point.Y)))
        .Where(d => d.Distance <= Rules.Snap).OrderBy(d => d.Distance).Select(d => d.Depot).FirstOrDefault();

    // Ends of track that join nothing, in the order of tracks. A depot may already stand there.
    public IEnumerable<TrackPoint> OpenEnds => Tracks
        .SelectMany((t, i) => new TrackPoint[] { new(i, 0), new(i, t.Path.LengthMm) })
        .Select(at => RailMap.Resolve(Tracks, at)).Where(IsOpenEnd);

    // Where a depot would stand, and why it cannot.
    public (TrackPoint? At, string? Error) PreviewDepot(BuildPoint point)
    {
        TrackPoint? found = null;
        double limit = Rules.Snap;
        foreach (var at in OpenEnds)
        {
            var p = PoseAt(at);
            double distance = double.Hypot(p.X - point.X, p.Y - point.Y);
            if (distance > limit || found != null && distance >= limit) continue;
            (found, limit) = (at, distance);
        }
        if (found is not { } place) return (null, $"No open end of track within {Rules.Snap} m.");
        return (place, Depots.Any(d => d.At == place) ? "There is already a depot here." : null);
    }

    public string? AddDepot(BuildPoint point)
    {
        var (at, error) = PreviewDepot(point);
        if (error != null) return error;
        Depots = Depots.Add(new(nextDepot++, at!.Value));
        revision++;
        return null;
    }

    private bool IsOpenEnd(TrackPoint at) => Map.Sides(at) is { } sides && sides.Before != sides.After;

    public string? RemoveDepot(int id)
    {
        if (DepotWith(id) is not { } depot) return NoDepot(id);
        if (trains.Any(t => t.Depot == id)) return "There are trains in this depot.";
        // A train may be on its way in and unable to stop.
        if (Claimed(depot.At) is { } claimed) return claimed;
        Depots = Depots.Remove(depot);
        revision++;
        return null;
    }

    // Changes under way ----------------------------------------------------------------------------------------------

    // Why a change that touches this track must wait, or null. A train has claimed its whole way, with the junctions and
    // signals along it and at both ends. The rest of its blocks may change.
    // New track may join the far end of a way, because this changes no piece on it.
    private string? Claimed(TrackPart part, bool joining = false)
    {
        TrackPoint from = Place(part.Track, part.FromMm), to = Place(part.Track, part.ToMm);
        bool On(TrackPoint node) => node == from || node == to || node.Track == part.Track && part.FromMm <= node.AtMm && node.AtMm <= part.ToMm;
        foreach (var t in trains)
            for (int i = 0; i < t.Way.Count; i++)
            {
                var (track, start, end) = t.Way[i].Part;
                var last = Place(track, end);
                bool open = joining && i == t.Way.Count - 1 && last == from;
                if (On(Place(track, start)) || !open && (On(last) ||
                    track == part.Track && Math.Min(start, end) <= part.ToMm && part.FromMm <= Math.Max(start, end))) return $"Train {t.Id} is using this track.";
            }
        return null;
    }
    private string? Claimed(TrackPoint at, bool joining = false) => Claimed(new TrackPart(at.Track, at.AtMm, at.AtMm), joining);

    // Why blocks cannot become one, or null. Each set of blocks is joined by one change. Two trains that do not share a
    // block yet must not find themselves in the same one, because no signal would stand between them any more. The same is true
    // if one of them holds a block whole that the other is not in.
    private string? Meet(params ReadOnlySpan<int[]> joined)
    {
        var groups = new List<HashSet<int>>();
        foreach (int[] blocks in joined)
        {
            var group = blocks.ToHashSet();
            foreach (var other in groups.Where(g => g.Overlaps(group)).ToArray())
            {
                group.UnionWith(other);
                groups.Remove(other);
            }
            groups.Add(group);
        }
        foreach (var group in groups)
        {
            var inside = trains.Where(t => t.Blocks.Any(group.Contains)).ToArray();
            bool Alone(Train one, Train other) => one.Way.Any(l => l.Part.Whole && Map.BlockOf(l.State) is var b && group.Contains(b) && !other.Blocks.Contains(b));
            for (int i = 0; i < inside.Length; i++)
                for (int j = i + 1; j < inside.Length; j++)
                    if (!inside[i].Blocks.Intersect(inside[j].Blocks).Any() || Alone(inside[i], inside[j]) || Alone(inside[j], inside[i])) return $"This would put trains {inside[i].Id} and {inside[j].Id} in the same block.";
        }
        return null;
    }

    // Player orders --------------------------------------------------------------------------------------------------

    public string? CreateTrain(int depot)
    {
        if (DepotWith(depot) == null) return NoDepot(depot);
        trains.Add(new() { Id = nextTrain++, Depot = depot });
        return null;
    }

    // Buys a locomotive or takes it off for its full price. Another one replaces it.
    public string? ChangeEngine(int id, EngineKind? engine)
    {
        if (Find(id) is not { } t) return NoTrain(id);
        if (InDepot(t) is { } error) return error;
        if (t.Engine == engine) return engine == null ? "The train has no locomotive." : "The train has this locomotive already.";
        if (engine is { } kind)
        {
            var wanted = EngineOf(kind);
            if (!Unlocked(kind)) return $"{wanted.Title} comes when the city has {wanted.People} people.";
            if (TooDear(wanted.Price - (t.Engine is { } old ? EngineOf(old).Price : 0)) is { } dear) return dear;
        }
        // The old one is sold first, so its price helps to pay for the new one.
        if (t.Engine is { } sold) Refund(EngineOf(sold).Price);
        if (engine is { } bought) Pay(EngineOf(bought).Price);
        t.Engine = engine;
        return null;
    }

    // Adds or, with a negative number, takes away wagons for one resource. They cost nothing.
    public string? ChangeWagons(int id, Resource resource, int wagons)
    {
        if (Find(id) is not { } t) return NoTrain(id);
        if (InDepot(t) is { } error) return error;
        if (t.Cars[(int)resource] + (long)wagons < 0) return $"The train does not have so many wagons for {resource.Name()}.";
        if (t.Wagons + (long)wagons > MaxWagons) return $"A train can have at most {MaxWagons} wagons.";
        t.Cars[(int)resource] += wagons;
        // What no longer fits is lost.
        t.Cargo[(int)resource] = Math.Min(t.Cargo[(int)resource], t.Cars[(int)resource] * Industry.WagonLoad);
        return null;
    }

    private static string? InDepot(Train t) => t.Depot == null || t.Mode == TrainMode.Running ? "A train can be changed only while parked in a depot." : null;

    public string? SendTrain(int id, int depot)
    {
        if (Find(id) is not { } t) return NoTrain(id);
        if (t.Mode == TrainMode.Crashed) return "The train has crashed. Remove it to clear the track.";
        if (!t.Locomotive) return "A train cannot leave without a locomotive.";
        if (DepotWith(depot) is not { } goal) return NoDepot(depot);
        if (t.Depot == depot)
        {
            if (t.Mode != TrainMode.Running) return "The train is already in this depot.";
            (t.Mode, t.Destination, t.WaitSince) = (TrainMode.Idle, null, null);
            return null;
        }
        if (!(t.Way.Count > 0 && EndOf(t) == goal.At) && Map.FindWay(ExitsOf(t), Map.Arriving(goal.At), Turns) == null) return "No way leads there without reversing.";
        (t.Destination, t.LeavesAt) = (depot, null);
        Start(t);
        return null;
    }

    // What a train usually does at a yard. It brings what the place takes and fetches what the place makes. At a storage it leaves everything.
    public Stop UsualStop(int yard) => YardWith(yard) is not { } y ? new(yard, [], []) : PlaceOf(y) is { } place && Industry.RecipeOf(place.Kind) is { } recipe
        ? new(yard, [.. recipe.Takes.Select(t => t.Resource)], [recipe.Gives]) : new(yard, Industry.Resources, []);

    // Why no train can have this route, or null.
    public static string? WhyNotRoute(IReadOnlyList<Stop> stops)
    {
        if (stops.Count == 1) return "A route needs at least two yards.";
        if (RepeatsYard(stops)) return "A route cannot name the same yard twice in a row.";
        if (stops.FirstOrDefault(s => s.Leave == Departure.Full && s.Load.IsEmpty) is { } idle) return $"The train loads nothing at yard {idle.Yard}, so it cannot wait there for a full load.";
        if (stops.Any(s => s.Leave == Departure.Timed && s.Seconds is < Stop.LeastSeconds or > Stop.MostSeconds)) return $"A train can wait {Stop.LeastSeconds} to {Stop.MostSeconds} seconds.";
        return null;
    }

    // Yards that the train visits one after another, again and again. The last order wins, so the train follows its
    // new route at once, even instead of a trip to a depot. It keeps heading for the same yard if the new route has it.
    public string? RouteTrain(int id, Stop[] stops)
    {
        if (Find(id) is not { } t) return NoTrain(id);
        foreach (var stop in stops) if (YardWith(stop.Yard) == null) return NoYard(stop.Yard);
        if (WhyNotRoute(stops) is { } error) return error;
        if (stops.Length == 0 && t.Mode == TrainMode.Running && t.Destination == null) return "Stop the train or send it to a depot first.";
        int next = 0;
        if (!t.Route.IsEmpty)
        {
            int yard = t.Route[t.Next].Yard;
            next = t.Next < stops.Length && stops[t.Next].Yard == yard ? t.Next : Math.Max(0, Array.FindIndex(stops, s => s.Yard == yard));
        }
        (t.Route, t.Next, t.LeavesAt, t.RefusedAt) = ([.. stops], next, null, -1);
        // Without a locomotive the train only remembers its route.
        if (stops.Length == 0 || !t.Locomotive || t.Mode == TrainMode.Crashed) return null;
        t.Destination = null;
        Start(t);
        return null;
    }

    private static bool RepeatsYard(IReadOnlyList<Stop> stops) => stops.Count > 0 && stops.Zip(stops.Skip(1).Append(stops[0])).Any(p => p.First.Yard == p.Second.Yard);

    public string? StopTrain(int id)
    {
        if (Find(id) is not { } t) return NoTrain(id);
        if (t.Mode != TrainMode.Running) return "The train is not running.";
        (t.Mode, t.WaitSince) = (TrainMode.Idle, null);
        return null;
    }

    // Follows the route, even instead of a trip to a depot. Without a route the train goes on to its depot.
    public string? StartTrain(int id)
    {
        if (Find(id) is not { } t) return NoTrain(id);
        if (t.Mode == TrainMode.Crashed) return "The train has crashed. Remove it to clear the track.";
        // A trip to a depot has put the route on hold.
        bool resumes = t.Destination != null && !t.Route.IsEmpty;
        if (t.Mode == TrainMode.Running && !resumes) return "The train is already running.";
        if (!t.Locomotive) return "A train cannot leave without a locomotive.";
        if ((resumes ? RouteTarget(t) : TargetOf(t)) is not { } goal) return "Give the train a route or send it to a depot first.";
        if (t.Depot != null && Map.FindWay(ExitsOf(t), goal, Turns) == null) return "No way leads there without reversing.";
        if (resumes) t.Destination = null;
        Start(t);
        return null;
    }

    private static void Start(Train t) => (t.Mode, t.RefusedAt) = (TrainMode.Running, -1);

    // Takes a train off the map wherever it is. A temporary answer to trains that block each other.
    public string? RemoveTrain(int id)
    {
        if (Find(id) is not { } t) return NoTrain(id);
        if (t.Engine is { } engine) Refund(EngineOf(engine).Price);
        t.Way.Clear();
        Hold(t);
        trains.Remove(t);
        return null;
    }

    // Decisions ------------------------------------------------------------------------------------------------------

    // Where a train is going next. A destination comes before the route.
    // In a yard any track will do. The states are those in which the train arrives.
    private IReadOnlySet<int>? TargetOf(Train t) => t.Destination != null ? DepotWith(t.Destination) is { } depot ? Map.Arriving(depot.At) : null : RouteTarget(t);
    private IReadOnlySet<int>? RouteTarget(Train t) => t.Route.IsEmpty ? null : Map.StopsIn(t.Route[t.Next].Yard);
    // Trains that enter a depot leave it front first, so every depot is a place to turn round.
    private IEnumerable<TrackPoint> Turns => Depots.Select(d => d.At);
    private List<int> ExitsOf(Train t) => t.Way.Count == 0 ? Map.Exits(DepotWith(t.Depot)!.At) : t.EndsInDepot ? Map.Exits(EndOf(t)) : Map.Exits(t.Way[^1].State);
    private TrackPoint EndOf(Train t) => Place(t.Way[^1].Part.Track, t.Way[^1].Part.ToMm);
    private bool StopsAhead(Train t) => t.Destination == null && t.Way.Count > 0 && TargetOf(t)?.Contains(t.Way[^1].State) == true;

    private enum Verdict { Go, Wait, NoWay }
    // Path tells whether a train that waits needs only a path through the block.
    private readonly record struct Decision(Verdict Verdict, int Block = -1, List<(int State, Claim Claim)>? Steps = null, bool Path = false);

    // What all trains hold: pieces, junctions and whole blocks.
    private sealed class Held(RailMap map)
    {
        private readonly HashSet<int> pieces = [], junctions = [], whole = [];

        // A train is in its own way too, for example with its last wagons in a loop, but not at the place where it goes on.
        public void Add(Train t, bool own)
        {
            for (int i = 0; i < t.Way.Count; i++)
            {
                int state = t.Way[i].State, block = map.BlockOf(state);
                pieces.Add(state / 2);
                if (t.Way[i].Part.Whole && !own) whole.Add(block);
                var (from, to) = map.Junctions(state);
                junctions.Add(from);
                if (!own || i < t.Way.Count - 1) junctions.Add(to);
            }
            // Most places are no junction.
            junctions.Remove(-1);
        }

        public bool Free(int state) => !pieces.Contains(state / 2) && !whole.Contains(map.BlockOf(state)) &&
            map.Junctions(state) is var (from, to) && !junctions.Contains(from) && !junctions.Contains(to);
    }

    // Answers what a train may do at the end of its way. Changes nothing. Force ignores other trains.
    private Decision Decide(Train t, bool force = false)
    {
        if (TargetOf(t) is not { } goal) return new(Verdict.NoWay);
        bool leaving = t.Way.Count == 0;
        var ahead = leaving ? Ahead.Signal : Map.AheadOf(t.Way[^1].State);
        var exits = ExitsOf(t);
        if (exits.Count == 0) return new(Verdict.NoWay);
        // A depot and a signal both lead into a new block. Anywhere else the train goes on as it came.
        bool path = !leaving && (ahead == Ahead.Signal ? Map.SignalBefore(exits[0]) is not (null or SignalKind.Block) : !t.Way[^1].Part.Whole);
        var start = path ? Claim.Path : ahead != Ahead.Signal && exits.Count > 1 && !force ? Claim.Near : Claim.Next;
        int entered = Map.BlockOf(exits[0]);
        bool closed = !force && !path && ahead == Ahead.Signal && !IsFree(entered);

        // The shortest way that is free as far as the train takes it, however long.
        Held? held = null;
        if (!closed && Map.FindWay(exits, goal, Turns, start, force ? null : Free) is { } open)
            return new(Verdict.Go, Steps: [.. open.TakeWhile(s => s.Claim != Claim.None)]);
        if (Map.FindWay(exits, goal, Turns, start) is not { } way) return new(Verdict.NoWay);
        if (closed) return new(Verdict.Wait, entered);
        // The first obstacle on the shortest way.
        for (int i = 0; i < way.Count; i++)
        {
            var (state, claim) = way[i];
            if ((claim == Claim.Path || claim == Claim.Next && i > 0 && way[i - 1].Claim == Claim.Near) && !Free(state, claim))
                return new(Verdict.Wait, Map.BlockOf(state), Path: claim == Claim.Path);
        }
        return new(Verdict.Wait, entered, Path: path);

        bool Free(int state, Claim claim)
        {
            if (claim != Claim.Path) return IsFree(Map.BlockOf(state));
            if (held == null)
            {
                held = new(Map);
                foreach (var other in trains) held.Add(other, other == t);
            }
            return held.Free(state);
        }
    }

    private Leg LegOf(int state, bool whole)
    {
        var piece = Map.Pieces[state / 2];
        var part = state % 2 == 0 ? new TrainLeg(piece.Track, piece.FromMm, piece.ToMm) : new(piece.Track, piece.ToMm, piece.FromMm);
        return new(state, part with { Whole = whole }, Map.SignalBefore(state) != null);
    }

    private void Extend(Train t, List<(int State, Claim Claim)> steps)
    {
        foreach (var (state, claim) in steps) t.Way.Add(LegOf(state, claim != Claim.Path));
        // The answer was about the old end. A train that could not stop asks again at the next one.
        t.RefusedAt = -1;
        Hold(t);
    }

    // Makes the occupied blocks match the way.
    private void Hold(Train t)
    {
        int[] next = [.. t.Way.Select(l => Map.BlockOf(l.State)).Distinct().Order()];
        t.WayLength = t.Way.Sum(l => l.Length);
        t.Opened = [.. t.Way.Skip(1).Where(l => l.AfterSignal && Map.SignalBefore(l.State) != SignalKind.Block).Select(l => Place(l.Part.Track, l.Part.FromMm))];
        t.EndsInDepot = t.Way.Count > 0 && EndOf(t) is var end && Depots.Any(d => d.At == end);
        t.CrossesItself = t.Way.Count > 2 && Nodes(t.Way).GroupBy(n => n).Any(g => g.Count() > 1);
        if (next.AsSpan().SequenceEqual(t.Blocks)) return;
        foreach (int block in next.Except(t.Blocks)) if (++holders[block] == 2) contested++;
        foreach (int block in t.Blocks.Except(next))
        {
            if (--holders[block] == 1) contested--;
            revision++;
        }
        t.Blocks = next;
    }

    // Places where the parts of a way meet, and both of its ends.
    private IEnumerable<TrackPoint> Nodes(List<Leg> way) =>
        way.Select(l => Spot(l.Part.Track, l.Part.FromMm)).Append(Spot(way[^1].Part.Track, way[^1].Part.ToMm));
    // A place, which is the same one on all tracks that cross there.
    private TrackPoint Spot(int track, long mm) => Map.Common(Place(track, mm));
    private TrackPoint Place(int track, long mm) => RailMap.Resolve(Tracks, new(track, mm));

    // Claimed track never changes, so every way keeps its shape. Only the numbers of pieces and blocks may differ.
    private void Renumber()
    {
        holders = new int[Map.BlockCount];
        contested = 0;
        revision++;
        foreach (var t in trains)
        {
            t.Blocks = [];
            bool atEnd = t.Way.Count > 0 && t.Front == t.WayLength;
            foreach (ref var leg in CollectionsMarshal.AsSpan(t.Way)) leg = LegOf(Map.StateOf(leg.Part) ?? throw new InvalidOperationException("Claimed track changed."), leg.Part.Whole);
            if (t.Way.Count == 0) continue;
            Hold(t);
            // The end of a yard may have moved by a millimetre.
            if (atEnd || !t.EndsInDepot && t.Front > t.WayLength) t.Front = t.WayLength;
        }
    }

    // Movement -------------------------------------------------------------------------------------------------------

    private long now;

    // Distance covered from a speed until standing, when braking begins on the next tick.
    private long Braking(long speed)
    {
        long n = speed / Rules.BrakingUm;
        return n * speed - Rules.BrakingUm * n * (n + 1) / 2;
    }

    // How much higher the front of a train is than its rear. What is still in a depot counts as standing at its gate.
    private long RiseMm(Train t)
    {
        // Each part of the way counts for itself, because a portal joins places at different heights.
        long rise = 0, start = 0, tail = Math.Max(0, t.Front - LengthOf(t));
        foreach (var leg in t.Way)
        {
            var (track, from, to) = leg.Part;
            long first = Math.Max(0, tail - start) / Um, last = Math.Min(leg.Length, t.Front - start) / Um;
            start += leg.Length;
            if (first >= last) continue;
            rise += Tracks[track].HeightMm(from < to ? from + last : from - last) - Tracks[track].HeightMm(from < to ? from + first : from - first);
        }
        return rise;
    }

    // Advances the railway from one tick to a later one. Trains move first, and once a second everything else lives on. Nothing there
    // makes a standing train move, so once no train moves only whole seconds count.
    public void Run(long from, long ticks)
    {
        long end = from + ticks;
        bool busy = true;
        for (now = from + 1; now <= end; now++)
        {
            if (busy) busy = Step();
            if (now % GameTime.TicksPerSecond == 0) Live();
            if (busy) continue;
            if (!Rules.Industry) break;
            now += GameTime.TicksPerSecond - 1 - now % GameTime.TicksPerSecond;
        }
        now = end;
    }

    // Advances every train by one tick. Returns false if nothing changed, so that nothing can change later either.
    private bool Step()
    {
        bool busy = false;
        for (int i = 0; i < trains.Count; i++) busy |= Move(trains[i]);
        if (busy) Collide();
        return busy;
    }

    private bool Move(Train t)
    {
        if (t.Depot != null)
        {
            if (t.Mode != TrainMode.Running || t.RefusedAt == revision) return false;
            var d = Decide(t);
            if (d.Verdict != Verdict.Go) { Refuse(t, d); return true; }
            (t.Depot, t.Front, t.WaitSince) = (null, 0, null);
            Extend(t, d.Steps!);
        }
        if (t.Speed == 0 && t.Mode != TrainMode.Running) return false;
        if (t.LeavesAt is { } leaves)
        {
            var stop = t.Route[t.Next];
            // A train that waits goes on loading and unloading once a second.
            if (stop.Leave != Departure.Loaded && now % GameTime.TicksPerSecond == 0) Trade(t, stop);
            if (now < leaves || stop.Leave == Departure.Full && stop.Load.Any(r => t.Room(r) > 0)) return true;
            (t.LeavesAt, t.Next) = (null, (t.Next + 1) % t.Route.Length);
        }

        long room = 0, least = Math.Max(0, t.Speed - Rules.BrakingUm), top = TopOf(t);
        // A slope slows a train as gently as it speeds up.
        long wish = Math.Max(least, Math.Min(t.Speed + Rules.AccelerationUm, Math.Max(top, t.Speed - Rules.AccelerationUm)));
        bool limited = true;
        var mode = t.Mode;
        while (true)
        {
            // A train looks no further than the next signal, even if it already occupies the block behind it.
            // Trains drive into a depot without braking.
            bool stops = StopsAhead(t);
            if (t.EndsInDepot || !stops && SignalAhead(t)) { limited = false; break; }
            room = t.WayLength - t.Front;
            if (wish + Braking(wish) <= room) { limited = false; break; }
            // The last moment at which it can still stop. Ask now, and again whenever the answer may have changed.
            if (stops || t.Mode != TrainMode.Running || t.RefusedAt == revision) break;
            var d = Decide(t);
            if (d.Verdict != Verdict.Go) { Refuse(t, d); break; }
            Extend(t, d.Steps!);
        }
        long next = t.Mode != TrainMode.Running ? least : limited ? Fit(room, least, wish) : wish;
        if (next == 0 && t.Speed == 0)
        {
            if (t.Mode == TrainMode.Running && t.Front == t.WayLength && StopsAhead(t)) { Arrive(t); return true; }
            if (t.Mode == TrainMode.Running && t.WaitSince == null) { t.WaitSince = now; return true; }
            return t.Mode != mode;
        }
        t.WaitSince = next == 0 && t.Mode == TrainMode.Running ? now : null;
        t.Speed = next;
        t.Front += next;

        // Too fast to stop. The train passes the signal or junction whether or not the block is free.
        while (!t.EndsInDepot && t.Front > t.WayLength)
        {
            var d = Decide(t);
            if (d.Verdict == Verdict.Wait) d = Decide(t, true);
            if (d.Verdict == Verdict.Go) { Extend(t, d.Steps!); continue; }
            (t.Front, t.Speed, t.Mode) = (t.WayLength, 0, TrainMode.Lost);
        }

        int passed = 0;
        for (long tail = t.Front - LengthOf(t); passed < t.Way.Count && t.Way[passed].Length <= tail; passed++)
        {
            tail -= t.Way[passed].Length;
            t.Front -= t.Way[passed].Length;
        }
        if (passed == 0) return true;
        if (passed == t.Way.Count)
        {
            // Inside a depot. A train on a route comes out again as soon as it can.
            var place = EndOf(t);
            (t.Depot, t.Speed, t.Front, t.WaitSince, t.RefusedAt) = (Depots.First(d => d.At == place).Id, 0, 0, null, -1);
            if (t.Depot == t.Destination) (t.Destination, t.Mode) = (null, TrainMode.Idle);
        }
        // In a block with paths each piece becomes free on its own, although the train may still be in the block.
        for (int i = 0; i < passed; i++)
            if (Map.BlockOf(t.Way[i].State) is var block && (Map.Shared(block) || holders[block] > 1)) { revision++; break; }
        t.Way.RemoveRange(0, passed);
        Hold(t);
        return true;
    }

    private void Refuse(Train t, Decision d)
    {
        (t.RefusedAt, t.RefusedBlock, t.RefusedPath) = (revision, d.Block, d.Path);
        if (d.Verdict == Verdict.NoWay) (t.Mode, t.WaitSince) = (TrainMode.Lost, null);
        else if (t.Depot != null) t.WaitSince ??= now;
    }

    private void Arrive(Train t)
    {
        var stop = t.Route[t.Next];
        Trade(t, stop);
        (t.LeavesAt, t.WaitSince) = (now + StandsFor(stop, Rules), null);
    }

    // The least time at a stop, in ticks.
    private static long StandsFor(Stop stop, RailScenario rules) => (stop.Leave == Departure.Timed ? stop.Seconds : rules.StopTime) * GameTime.TicksPerSecond;

    private static bool SignalAhead(Train t)
    {
        long at = 0;
        foreach (var leg in t.Way)
        {
            if (leg.AfterSignal && at > t.Front) return true;
            at += leg.Length;
        }
        return false;
    }

    // Highest speed for this tick that still lets the train stop within the room, or full braking if none does.
    private long Fit(long room, long least, long most)
    {
        while (least < most)
        {
            long middle = least + (most - least + 1) / 2;
            if (middle + Braking(middle) <= room) least = middle; else most = middle - 1;
        }
        return least;
    }

    // Collisions -----------------------------------------------------------------------------------------------------

    // Trains can meet only in a block with two of them, or by running into their own wagons.
    private void Collide()
    {
        foreach (var t in trains)
            if (t is { CrossesItself: true, Mode: not TrainMode.Crashed } && Body(t).Places is var own && own.Distinct().Count() < own.Count)
                Crash(t);
        if (contested == 0) return;
        var near = trains.Where(t => t.Blocks.Any(b => holders[b] > 1)).ToArray();
        var bodies = new (List<(int Track, long From, long To)> Parts, List<TrackPoint> Places)?[near.Length];
        for (int i = 0; i < near.Length; i++)
            for (int j = i + 1; j < near.Length; j++)
            {
                var (a, b) = (near[i], near[j]);
                if (a.Mode == TrainMode.Crashed && b.Mode == TrainMode.Crashed || !a.Blocks.AsSpan().ContainsAny(b.Blocks)) continue;
                var (one, other) = (bodies[i] ??= Body(a), bodies[j] ??= Body(b));
                if (!one.Places.Intersect(other.Places).Any(p => !Map.HasSignal(p)) &&
                    !one.Parts.Any(p => other.Parts.Any(q => p.Track == q.Track && Meets(p.Track, Math.Max(p.From, q.From), Math.Min(p.To, q.To))))) continue;
                Crash(a);
                Crash(b);
            }

        // Two trains may stand on both sides of a signal and touch it.
        bool Meets(int track, long from, long to) => from < to || from == to && !(from % Um == 0 && Map.HasSignal(new(track, from / Um)));
    }

    private static void Crash(Train t) => (t.Mode, t.Speed, t.WaitSince) = (TrainMode.Crashed, 0, null);

    // Track under a train in micrometres, and the ends, junctions and crossings it covers. Leaves out what is inside a depot.
    private (List<(int Track, long From, long To)> Parts, List<TrackPoint> Places) Body(Train t)
    {
        var parts = new List<(int, long, long)>();
        var places = new List<TrackPoint>();
        long start = 0, tail = t.Front - LengthOf(t);
        foreach (var leg in t.Way)
        {
            long first = Math.Max(0, tail - start), last = Math.Min(leg.Length, t.Front - start);
            var (track, from, to) = leg.Part;
            if (tail <= start && start <= t.Front) places.Add(Spot(track, from));
            if (first <= last) parts.Add(from < to ? (track, from * Um + first, from * Um + last) : (track, from * Um - last, from * Um - first));
            start += leg.Length;
        }
        if (tail <= start && start <= t.Front) places.Add(Spot(t.Way[^1].Part.Track, t.Way[^1].Part.ToMm));
        return (parts, places);
    }
}
