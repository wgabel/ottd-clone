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
public readonly record struct TrainLeg(int Track, long FromMm, long ToMm);

// One wagon with the goods in it, as (resource, tonnes).
public sealed record WagonView(WagonKind Kind, ImmutableArray<(Resource Resource, int Tonnes)> Goods)
{
    public int Tonnes => Goods.Sum(g => g.Tonnes);
    public int Room => Industry.WagonLoad - Tonnes;
}

// What anyone may see of a train. WaitingBlock is the occupied block that keeps a standing train from moving.
public sealed record TrainView(int Id, EngineKind? Engine, ImmutableArray<int> Cars, long LengthMm, TrainMode Mode, int? Depot, int? Destination,
    long SpeedUm, ImmutableArray<int> Blocks, int? WaitingBlock, long WaitTicks)
{
    public bool Locomotive => Engine != null;
    // The Rift without supplies that keeps a standing train from moving, and all Rifts that hold a part of the train.
    public int? WaitingRift { get; init; }
    public ImmutableArray<int> Rifts { get; init; } = [];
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
            var kinds = Route[Next].Load.Select(Industry.WagonFor).Distinct().ToArray();
            return (Industry.Resources.Where(r => kinds.Contains(Industry.WagonFor(r))).Sum(r => Cargo[(int)r]), kinds.Sum(k => Cars[(int)k]) * Industry.WagonLoad);
        }
    }
    // Tonnes by resource.
    public ImmutableArray<int> Cargo { get; init; } = [];
    // Cars counts wagons by kind.
    public int Wagons => Cars.Sum();
    public int Capacity => Wagons * Industry.WagonLoad;
    // The wagons from front to back, in the order of their kinds. A train knows only how much it carries of each resource.
    // Those of one kind fill from the front, one resource after another, so one wagon can hold the end of one and the start of the next.
    public ImmutableArray<WagonView> Contents
    {
        get
        {
            var all = ImmutableArray.CreateBuilder<WagonView>(Wagons);
            foreach (var kind in Industry.WagonKinds)
            {
                var carried = Industry.Resources.Where(r => Industry.WagonFor(r) == kind).ToArray();
                int next = 0, left = Cargo[(int)carried[0]];
                for (int i = 0; i < Cars[(int)kind]; i++)
                {
                    var goods = ImmutableArray.CreateBuilder<(Resource, int)>();
                    for (int room = Industry.WagonLoad; room > 0;)
                    {
                        if (left == 0)
                        {
                            if (++next >= carried.Length) break;
                            left = Cargo[(int)carried[next]];
                            continue;
                        }
                        int put = Math.Min(room, left);
                        goods.Add((carried[next], put));
                        (room, left) = (room - put, left - put);
                    }
                    all.Add(new(kind, goods.ToImmutable()));
                }
            }
            return all.MoveToImmutable();
        }
    }
    // Coal in the locomotive, in tonnes. Without any it crawls.
    public double Coal { get; init; }
    // How much higher the front is than the rear, in percent of the length. Negative on the way down.
    public double Slope { get; init; }
}

// Trains and depots. Every moving train is visited on every tick, in order of its number.
//
// Distances along the way of a train are whole micrometres and speeds are micrometres per tick, so nothing is rounded.
// The way starts with the piece under the last wagon and ends where the next decision is due, which is a signal,
// a junction, the next stop or a depot. The blocks of these pieces are the blocks the train occupies.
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
        // By kind.
        public readonly int[] Cars = new int[Enum.GetValues<WagonKind>().Length];
        public int Wagons => Cars.Sum();
        // How far the coal in the locomotive still lasts, in micrometres.
        public long Range = FullTank;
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
        public readonly int[] Cargo = new int[Enum.GetValues<Resource>().Length];
        // Tonnes that still fit into wagons for this resource.
        public int Room(WagonKind kind) => Cars[(int)kind] * Industry.WagonLoad - Industry.Resources.Where(r => Industry.WagonFor(r) == kind).Sum(r => Cargo[(int)r]);

        // Derived from the way and never saved.
        public int[] Blocks = [];
        public bool CrossesItself, EndsInDepot;
        public long WayLength;
        // The answer to a question stays the same until a block becomes free or the map changes.
        public long RefusedAt = -1;
        public int RefusedBlock;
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

    // Whether a signal is green for trains that run along its track, or against it.
    public bool IsGreen(RailSignal signal, bool forward) => IsFree(Map.BlockBeside(signal.At, forward));

    private long LengthOf(Train t) => ((t.Locomotive ? 1 : 0) + t.Wagons) * (long)Rules.VehicleLength * 1000 * Um;
    private Train? Find(int id) => trains.Find(t => t.Id == id);
    private Depot? DepotWith(int? id) => Depots.FirstOrDefault(d => d.Id == id);
    private static string NoTrain(int id) => $"There is no train {id}.";
    private static string NoDepot(int id) => $"There is no depot {id}.";

    private TrainView View(Train t)
    {
        int? block = null, rift = t.Mode == TrainMode.Running && t.WaitSince != null && EdgeAhead(t) is var (edge, closed) && edge == t.Front ? closed : null;
        if (rift == null && t.Mode == TrainMode.Running && t.WaitSince != null)
            block = t.RefusedAt == revision ? t.RefusedBlock : Decide(t) is { Verdict: Verdict.Wait } d ? d.Block : null;
        return new(t.Id, t.Engine, [.. t.Cars], LengthOf(t) / Um, t.Mode, t.Depot, t.Destination, t.Speed, [.. t.Blocks],
            block, block != null || rift != null ? now - t.WaitSince!.Value : 0)
        {
            WaitingRift = rift, Rifts = [.. RiftsAround(t).Select(r => r.Id)],
            Route = t.Route, NextYard = t.Route.IsEmpty ? null : t.Route[t.Next].Yard, Next = t.Next, AtYard = t.LeavesAt != null,
            LeavesIn = t.LeavesAt is { } leaves ? Math.Max(0, leaves - now) : 0, Cargo = [.. t.Cargo],
            Coal = t.Range / (double)TonneRange, Slope = LengthOf(t) == 0 ? 0 : RiseMm(t) * 100.0 / (LengthOf(t) / Um)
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
            { WaitingBlock: { } b } => $"waits {t.WaitTicks / GameTime.TicksPerSecond} s for block {b + 1}, occupied by {(others == "" ? "itself" : $"train {others}")}",
            { WaitingRift: { } closed } => $"waits {t.WaitTicks / GameTime.TicksPerSecond} s in front of {RiftWith(closed)!.Kind.Title()} {closed}, which has no supplies",
            { Mode: TrainMode.Running, AtYard: true } => $"loads at yard {t.NextYard}{t.Route[t.Next].Leave switch
            {
                Departure.Full => $" and waits for a full load, {t.Load.Filled} of {t.Load.Most} t",
                Departure.Timed => $" and leaves in {t.LeavesIn / GameTime.TicksPerSecond} s",
                _ => ""
            }}",
            { Mode: TrainMode.Running, Depot: { } d } => $"leaves depot {d} for {goal}{(paused ? " when time runs" : "")}",
            { Mode: TrainMode.Running } => $"{(t.Coal > 0 ? "runs" : "crawls without coal")} to {goal}{string.Concat(t.Rifts.Select(id => RiftWith(id)!).Select(r => $", {(Controlled(r) ? "through" : "held back by")} {r.Kind.Title()} {r.Id}"))}{(paused ? ", time is paused" : "")}",
            { Depot: { } d } => $"is parked in depot {d}{(t.Locomotive ? "" : " without a locomotive")}",
            _ => "was stopped by the player"
        };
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
        return (place, Depots.Any(d => d.At == place) ? "There is already a depot here." : Mouth(PoseAt(place)) != null ? "The portal opens here." : null);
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
    // block yet must not find themselves in the same one, because no signal would stand between them any more.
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
            for (int i = 0; i < inside.Length; i++)
                for (int j = i + 1; j < inside.Length; j++)
                    if (!inside[i].Blocks.Intersect(inside[j].Blocks).Any()) return $"This would put trains {inside[i].Id} and {inside[j].Id} in the same block.";
        }
        return null;
    }

    // Blocks that new track between two places would join.
    private int[] BlocksJoined(TrackPoint? start, TrackPoint? end) => [.. new[] { start, end }.OfType<TrackPoint>().SelectMany(Map.BlocksAt).Distinct()];

    // Player orders --------------------------------------------------------------------------------------------------

    public string? CreateTrain(int depot)
    {
        if (DepotWith(depot) == null) return NoDepot(depot);
        // Comes with a full tank, which stays with the train.
        trains.Add(new() { Id = nextTrain++, Depot = depot });
        return null;
    }

    // Adds or, with negative numbers, takes away vehicles.
    public string? ChangeTrain(int id, int locomotives, WagonKind kind = WagonKind.Open, int wagons = 0, EngineKind engine = EngineKind.Coal)
    {
        if (Find(id) is not { } t) return NoTrain(id);
        if (t.Depot == null || t.Mode == TrainMode.Running) return "A train can be changed only while parked in a depot.";
        long engines = (t.Locomotive ? 1 : 0) + (long)locomotives, cars = t.Cars[(int)kind] + (long)wagons, all = t.Wagons + (long)wagons;
        if (engines is < 0 or > 1) return engines < 0 ? "The train has no locomotive." : "A train can have one locomotive.";
        if (cars < 0) return "The train does not have so many wagons of this kind.";
        var next = engines == 0 ? null : locomotives > 0 ? engine : t.Engine;
        if ((wagons > 0 || locomotives > 0) && all > WagonLimitOf(next)) return $"A train can have at most {WagonLimitOf(next)} wagons{(next == null ? "" : $" with this {next.Value.Title().ToLowerInvariant()}")}.";
        if (PayVehicles(Math.Max(0, locomotives), kind, Math.Max(0, wagons), engine) is { } error) return error;
        ReturnVehicles(locomotives < 0 ? t.Engine : null, Math.Max(0, -wagons));
        (t.Engine, t.Cars[(int)kind]) = (next, (int)cars);
        // What no longer fits is lost.
        foreach (var r in Industry.Resources)
            if (Industry.WagonFor(r) == kind && t.Room(kind) < 0) t.Cargo[(int)r] = Math.Max(0, t.Cargo[(int)r] + t.Room(kind));
        return null;
    }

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

    // What a train usually does at a yard. It brings what the place takes and fetches what the place gives.
    // At the homestead it leaves everything and takes food along. At a yard without a place it only leaves everything.
    public Stop UsualStop(int yard)
    {
        if (YardWith(yard) is not { } s) return new(yard, [], []);
        if (ActorAt(s) is not { } actor) return new(yard, Industry.Resources, []);
        var recipe = Industry.RecipeOf(actor.Kind);
        return new(yard, recipe.Stores ? Industry.Resources : [.. Industry.DealsOf(actor).Select(d => d.Takes)], recipe.Gives is { } gives ? [gives] : []);
    }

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
        ReturnVehicles(t.Engine, t.Wagons);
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
    private readonly record struct Decision(Verdict Verdict, int Block = -1, List<int>? Steps = null);

    // Answers what a train may do at the end of its way. Changes nothing. Force ignores other trains.
    private Decision Decide(Train t, bool force = false)
    {
        if (TargetOf(t) is not { } goal) return new(Verdict.NoWay);
        bool leaving = t.Way.Count == 0;
        var ahead = leaving ? Ahead.Signal : Map.AheadOf(t.Way[^1].State);
        var exits = ExitsOf(t);
        if (Map.FindWay(exits, goal, Turns) is not { } way) return new(Verdict.NoWay);
        // A depot and a signal both lead into a new block.
        if (!force && ahead == Ahead.Signal && Map.BlockOf(way[0]) is var entered && !IsFree(entered)) return new(Verdict.Wait, entered);
        int first = 0;
        if (!force && exits.Count > 1)
        {
            // The shortest way whose next block is free, however long. The train occupies that block together with the
            // choice. Otherwise another train could take it first and leave this one on the wrong track.
            if (Map.FindWay(exits, goal, Turns, IsFree) is not { } open) return new(Verdict.Wait, Map.NextBlock(way));
            way = open;
            first = way.FindIndex(1, Map.StartsAtSignal);
        }
        // A way to a yard ends there, even if no decision is due.
        int last = first < 0 ? -1 : way.FindIndex(first, s => Map.AheadOf(s) != Ahead.Through);
        if (last < 0) last = way.Count - 1;
        return new(Verdict.Go, Steps: way[..(last + 1)]);
    }

    private Leg LegOf(int state)
    {
        var piece = Map.Pieces[state / 2];
        var part = state % 2 == 0 ? new TrainLeg(piece.Track, piece.FromMm, piece.ToMm) : new(piece.Track, piece.ToMm, piece.FromMm);
        return new(state, part, Map.StartsAtSignal(state));
    }

    private void Extend(Train t, List<int> steps)
    {
        foreach (int state in steps) t.Way.Add(LegOf(state));
        // The answer was about the old end. A train that could not stop asks again at the next one.
        t.RefusedAt = -1;
        Hold(t);
    }

    // Makes the occupied blocks match the way.
    private void Hold(Train t)
    {
        int[] next = [.. t.Way.Select(l => Map.BlockOf(l.State)).Distinct().Order()];
        t.WayLength = t.Way.Sum(l => l.Length);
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
    // Both ends of a portal are one place for trains that could collide there.
    private TrackPoint Spot(int track, long mm) => Place(track, mm) is var at && Map.Portal is var (a, b) && at == b ? a : at;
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
            foreach (ref var leg in CollectionsMarshal.AsSpan(t.Way)) leg = LegOf(Map.StateOf(leg.Part) ?? throw new InvalidOperationException("Claimed track changed."));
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

    // A full train loses this share of its top speed for every percent that it climbs, and an empty one half of it. Every train
    // keeps at least the last share. All in percent.
    private const int ClimbLoss = 10, LeastClimb = 10;

    // Top speed of a train where it is now, with its engine, the slope and Rifts that hold any part of it. Several effects multiply.
    private long TopOf(Train t)
    {
        long full = TopSpeedOf(t.Engine), percent = 100, rise = RiseMm(t);
        foreach (var rift in RiftsAround(t))
        {
            bool controlled = Controlled(rift);
            if (rift.Kind == RiftKind.Swift) percent = percent * (controlled ? SwiftControlled : SwiftRaw) / 100;
            if (rift.Kind == RiftKind.Leaden && controlled) rise = 0;
            if (rift.Kind == RiftKind.Leaden && !controlled && t.Cargo.Sum() > 0) percent = percent * LeadenRaw / 100;
        }
        long top = Climbing(rise, LengthOf(t) / Um, t.Cargo.Sum(), t.Wagons * (long)Industry.WagonLoad, full, t.Engine == EngineKind.Skyiron ? ClimbLoss / 2 : ClimbLoss);
        return Math.Clamp(top * percent / 100, full * LeastClimb / 100, FastestUm);
    }

    // Top speed of a train on the way up. Rise and length give the slope, and load and capacity are in tonnes. Rounds down.
    private long Climbing(long riseMm, long lengthMm, long load, long capacity) => Climbing(riseMm, lengthMm, load, capacity, TopSpeedUm, ClimbLoss);
    private static long Climbing(long riseMm, long lengthMm, long load, long capacity, long top, int loss)
    {
        if (riseMm <= 0) return top;
        if (capacity == 0) (load, capacity) = (0, 1);
        // Half of the loss for the train and half for its load.
        var lost = (Int128)top * riseMm * loss * (capacity + load) / ((Int128)lengthMm * 2 * capacity);
        return (long)Int128.Max(top * LeastClimb / 100, top - lost);
    }

    // Speed that a full train can hold on the way up a piece of new track, in micrometres per tick.
    public long FullTrainUm(Proposal p) => p.Path is null ? TopSpeedUm : Climbing(Math.Abs(p.EndHeightMm - p.StartHeightMm), p.Path.LengthMm, 1, 1);
    // The slowest of several tracks.
    public long FullTrainUm(Plan plan) => plan.Parts.Select(FullTrainUm).DefaultIfEmpty(TopSpeedUm).Min();

    // Advances the railway from one tick to a later one. Once nothing moves, nothing will move until the next command.
    public void Run(long from, long ticks)
    {
        for (now = from + 1; now <= from + ticks && Step(); now++) { }
        now = from + ticks;
        Industry.Settle(now);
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
            // A train that waits goes on trading once a second.
            if (stop.Leave != Departure.Loaded && now % GameTime.TicksPerSecond == 0) Trade(t, stop);
            if (now < leaves || stop.Leave == Departure.Full && stop.Load.Any(r => t.Room(Industry.WagonFor(r)) > 0)) return true;
            (t.LeavesAt, t.Next) = (null, (t.Next + 1) % t.Route.Length);
        }

        long room = 0, least = Math.Max(0, t.Speed - Rules.BrakingUm);
        long top = TopOf(t);
        if (t.Range <= 0) top = Math.Min(top, TopSpeedUm / 4);
        // A slope slows a train as gently as it speeds up.
        long wish = Math.Max(least, Math.Min(t.Speed + Rules.AccelerationUm, Math.Max(top, t.Speed - Rules.AccelerationUm)));
        bool limited = true;
        var mode = t.Mode;
        while (true)
        {
            // A Rift without supplies stops trains in front of it. One that can no longer brake drives through.
            if (EdgeAhead(t) is var (edge, _))
            {
                room = edge - t.Front;
                limited = wish + Braking(wish) > room;
                break;
            }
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
        long before = t.Front;
        t.Speed = next;
        t.Front += next;
        if (Rules.Industry) t.Range = Math.Max(0, t.Range - next);

        // Too fast to stop. The train passes the signal or junction whether or not the block is free.
        while (!t.EndsInDepot && t.Front > t.WayLength)
        {
            var d = Decide(t);
            if (d.Verdict == Verdict.Wait) d = Decide(t, true);
            if (d.Verdict == Verdict.Go) { Extend(t, d.Steps!); continue; }
            (t.Front, t.Speed, t.Mode) = (t.WayLength, 0, TrainMode.Lost);
        }

        Transform(t, before);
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
        t.Way.RemoveRange(0, passed);
        Hold(t);
        return true;
    }

    private void Refuse(Train t, Decision d)
    {
        (t.RefusedAt, t.RefusedBlock) = (revision, d.Block);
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

    // First the train unloads, and the place pays with goods for the yard. Then the locomotive takes coal from the
    // yard, and last the train loads from there. A yard on the ground of the homestead uses the goods of the homestead.
    private void Trade(Train t, Stop stop)
    {
        var yard = YardWith(stop.Yard)!;
        // The Wanderer may have come or gone since the last trade.
        Industry.Settle(now);
        bool stores = ActorAt(yard) is { } owner && Industry.RecipeOf(owner.Kind).Stores;
        var stock = (stores ? Industry.Stored : yard.Stock).ToBuilder();
        foreach (var r in stop.Unload)
        {
            ref int cargo = ref t.Cargo[(int)r];
            if (cargo == 0) continue;
            if (ActorAt(yard) is { } actor && Industry.DealsOf(actor).Any(d => d.Takes == r))
            {
                var (taken, given) = Industry.Swap(actor.Id, r, cargo, now);
                cargo -= taken;
                if (Industry.RecipeOf(actor.Kind).Gives is { } gives) stock[(int)gives] += given;
            }
            else (cargo, stock[(int)r]) = (0, stock[(int)r] + cargo);
        }
        if (Rules.Industry)
        {
            int coal = (int)Math.Min(stock[(int)Resource.Coal], (FullTank - t.Range) / TonneRange);
            stock[(int)Resource.Coal] -= coal;
            t.Range += coal * TonneRange;
        }
        foreach (var r in stop.Load)
        {
            int room = t.Room(Industry.WagonFor(r)), taken = Math.Min(room, stock[(int)r]);
            stock[(int)r] -= taken;
            t.Cargo[(int)r] += taken;
        }
        if (stores) Industry.Store(stock.ToImmutable());
        else Yards = Yards.Replace(yard, yard with { Stock = stock.ToImmutable() });
    }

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
        var near = trains.Where(t => t.Blocks.Any(b => holders[b] > 1)).Select(t => (Train: t, Body: Body(t))).ToArray();
        for (int i = 0; i < near.Length; i++)
            for (int j = i + 1; j < near.Length; j++)
            {
                var (a, b) = (near[i], near[j]);
                if (a.Train.Mode == TrainMode.Crashed && b.Train.Mode == TrainMode.Crashed) continue;
                if (a.Body.Places.Intersect(b.Body.Places).Any() || a.Body.Parts.Any(p => b.Body.Parts.Any(q =>
                        p.Track == q.Track && p.From <= q.To && q.From <= p.To)))
                {
                    Crash(a.Train);
                    Crash(b.Train);
                }
            }
    }

    private static void Crash(Train t) => (t.Mode, t.Speed, t.WaitSince) = (TrainMode.Crashed, 0, null);

    // Track under a train in micrometres, and the ends and junctions it covers. Leaves out what is inside a depot.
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
