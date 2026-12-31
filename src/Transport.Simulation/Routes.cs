using System.Collections.Immutable;
using Transport.World;

namespace Transport.Simulation;

// A list of stops that trains share. Without a name of its own it is called after its first and last stop. Numbers are never used again.
public sealed record TrainRoute(int Id, string? Name, ImmutableArray<Stop> Stops);

// A stretch of one track on the way of a route, in the direction of travel. AtMm is its distance from the first stop.
public readonly record struct ProfilePart(int Track, long FromMm, long ToMm, long AtMm, long StartHeightMm, long EndHeightMm)
{
    public long LengthMm => Math.Abs(ToMm - FromMm);
    public long EndMm => AtMm + LengthMm;
    // In percent, negative on the way down.
    public double Slope => (EndHeightMm - StartHeightMm) * 100d / LengthMm;
    public double HeightMm(long at) => StartHeightMm + (EndHeightMm - StartHeightMm) * ((at - AtMm) / (double)LengthMm);
}

// The shortest way of a whole round, from the first stop through all others and back to it. Stops and Depots are the places on the way,
// with their distance. The first stop is named again at the end. Problem says why there is no such way, and then it has no parts.
public sealed record RouteProfile(ImmutableArray<ProfilePart> Parts, ImmutableArray<(long AtMm, int Stop)> Stops, ImmutableArray<(long AtMm, int Depot)> Depots, string? Problem)
{
    public long LengthMm => Parts.IsEmpty ? 0 : Parts[^1].EndMm;
    public long ClimbMm => Parts.Sum(p => Math.Max(0, p.EndHeightMm - p.StartHeightMm));
    // The part that climbs most steeply, or null if none climbs.
    public ProfilePart? Steepest => Parts.Any(p => p.Slope > 0) ? Parts.MaxBy(p => p.Slope) : null;

    // The part at a distance from the first stop.
    public ProfilePart? PartAt(long mm)
    {
        if (Parts.IsEmpty) return null;
        int low = 0, high = Parts.Length - 1;
        while (low < high)
        {
            int middle = (low + high) / 2;
            if (Parts[middle].EndMm < mm) low = middle + 1; else high = middle;
        }
        return Parts[low];
    }

    // The steepest climb for a train of this length, in percent. As for a moving train, it is the height of its front above its rear.
    public double SteepestFor(long trainMm)
    {
        if (Parts.IsEmpty || trainMm <= 0) return 0;
        // The height changes evenly within each part, so the most is reached where one end of the train passes from one part to the next.
        double most = 0;
        foreach (var part in Parts)
            most = Math.Max(most, Math.Max(Height(part.EndMm) - Height(part.EndMm - trainMm), Height(part.EndMm + trainMm) - Height(part.EndMm)));
        return most * 100 / trainMm;

        // A round ends where it began.
        double Height(long mm) => (mm % LengthMm + LengthMm) % LengthMm is var at ? PartAt(at)!.Value.HeightMm(at) : 0;
    }
}

// Routes and which trains follow them. A train without a route is unspecified: it has no stops and waits for the player.
public sealed partial class Railway
{
    public const int LongestName = 40;
    public ImmutableArray<TrainRoute> Routes { get; private set; } = [];
    private int nextRoute = 1;

    public TrainRoute? RouteWith(int? id) => Routes.FirstOrDefault(r => r.Id == id);
    private static string NoRoute(int id) => $"There is no route {id}.";

    // What stands where a yard is.
    public string PlaceName(int yard) => YardWith(yard) is not { } y ? $"Yard {yard}" : PlaceOf(y)?.Kind.Title() ?? $"Storage {yard}";

    // Several routes with the same stops at both ends are told apart by their order.
    public string NameOf(TrainRoute route)
    {
        if (route.Name != null) return route.Name;
        string name = Usual(route);
        int before = Routes.TakeWhile(r => r.Id != route.Id).Count(r => r.Name == null && Usual(r) == name);
        return before == 0 ? name : $"{name} {before + 1}";

        string Usual(TrainRoute r) => $"{PlaceName(r.Stops[0].Yard)} > {PlaceName(r.Stops[^1].Yard)}";
    }

    // What a train usually does at a yard. It brings what the place takes and fetches what the place makes. At a storage it leaves everything.
    public Stop UsualStop(int yard) => YardWith(yard) is not { } y ? new(yard, [], []) : PlaceOf(y) is { } place && Industry.RecipeOf(place.Kind) is { } recipe
        ? new(yard, [.. recipe.Takes.Select(t => t.Resource)], Industry.GivesOf(place)) : new(yard, Industry.Resources, []);

    // Why these stops cannot be a route, or null.
    public static string? WhyNotRoute(IReadOnlyList<Stop> stops)
    {
        if (stops.Count < 2) return "A route needs at least two yards.";
        if (stops.Zip(stops.Skip(1).Append(stops[0])).Any(p => p.First.Yard == p.Second.Yard)) return "A route cannot name the same yard twice in a row.";
        if (stops.FirstOrDefault(s => s.Leave == Departure.Full && s.Load.IsEmpty) is { } idle) return $"The train loads nothing at yard {idle.Yard}, so it cannot wait there for a full load.";
        if (stops.Any(s => s.Leave == Departure.Timed && s.Seconds is < Stop.LeastSeconds or > Stop.MostSeconds)) return $"A train can wait {Stop.LeastSeconds} to {Stop.MostSeconds} seconds.";
        return null;
    }

    private string? WhyNotStops(Stop[] stops) => stops.FirstOrDefault(s => YardWith(s.Yard) == null) is { } gone ? NoYard(gone.Yard) : WhyNotRoute(stops);

    public string? CreateRoute(Stop[] stops)
    {
        if (WhyNotStops(stops) is { } error) return error;
        Routes = Routes.Add(new(nextRoute++, null, [.. stops]));
        return null;
    }

    // All trains on the route follow the new stops. Each keeps heading for the same yard if the route still has it. Trains that stand or
    // are on their way to a depot go on doing that, and those that found no way try again.
    public string? ChangeRoute(int id, Stop[] stops)
    {
        if (RouteWith(id) is not { } route) return NoRoute(id);
        if (WhyNotStops(stops) is { } error) return error;
        var changed = route with { Stops = [.. stops] };
        Routes = Routes.Replace(route, changed);
        foreach (var t in trains.Where(t => t.RouteId == id))
        {
            Follow(t, changed);
            if (t.Mode == TrainMode.Lost && t.Destination == null) Start(t);
        }
        return null;
    }

    // Nothing brings back the name that follows the stops.
    public string? RenameRoute(int id, string? name)
    {
        if (RouteWith(id) is not { } route) return NoRoute(id);
        name = name?.Trim();
        if (name?.Length > LongestName) return $"A name can have at most {LongestName} characters.";
        if (name != null && name.Any(char.IsControl)) return "A name must fit on one line.";
        Routes = Routes.Replace(route, route with { Name = string.IsNullOrEmpty(name) ? null : name });
        return null;
    }

    // Its trains become unspecified.
    public string? RemoveRoute(int id)
    {
        if (RouteWith(id) is not { } route) return NoRoute(id);
        foreach (var t in trains.Where(t => t.RouteId == id)) Unfollow(t);
        Routes = Routes.Remove(route);
        return null;
    }

    // Gives a train a route, or none. The last order wins, so the train follows its new route at once, even instead of a trip to a depot.
    // Without a locomotive it only remembers the route. Refused if no way leads the train to the stop that it would head for.
    public string? RouteTrain(int id, int? route)
    {
        if (Find(id) is not { } t) return NoTrain(id);
        if (route is not { } wanted) { Unfollow(t); return null; }
        if (RouteWith(wanted) is not { } next) return NoRoute(wanted);
        if (t.Mode == TrainMode.Crashed) return "The train has crashed. Remove it to clear the track.";
        int yard = next.Stops[NextOn(t, next)].Yard;
        var goal = Map.StopsIn(yard);
        if (!(t.Way.Count > 0 && goal.Contains(t.Way[^1].State)) && Map.FindWay(ExitsOf(t), goal, Turns) == null)
            return $"Train {id} cannot take the route {NameOf(next)}. No way leads to {PlaceName(yard)} without reversing.";
        Follow(t, next);
        if (!t.Locomotive) return null;
        t.Destination = null;
        Start(t);
        return null;
    }

    // The stop of a route that a train would head for: the same yard as now if the route has it, or else the first.
    private static int NextOn(Train t, TrainRoute route)
    {
        if (t.Route.IsEmpty) return 0;
        int yard = t.Route[t.Next].Yard;
        return t.Next < route.Stops.Length && route.Stops[t.Next].Yard == yard ? t.Next : Math.Max(0, route.Stops.ToList().FindIndex(s => s.Yard == yard));
    }

    private static void Follow(Train t, TrainRoute route) => (t.Next, t.RouteId, t.Route, t.LeavesAt, t.RefusedAt) = (NextOn(t, route), route.Id, route.Stops, null, -1);

    // A train on its way to a depot still goes there. Any other brakes to a stop where it is.
    private static void Unfollow(Train t)
    {
        (t.RouteId, t.Route, t.Next, t.LeavesAt, t.RefusedAt) = (null, [], 0, null, -1);
        if (t.Destination == null && t.Mode is TrainMode.Running or TrainMode.Lost) (t.Mode, t.WaitSince) = (TrainMode.Idle, null);
    }

    // The way of a whole round, as trains would take it if nothing stood in their way. Reads only.
    public RouteProfile ProfileOf(TrainRoute route)
    {
        // Trains can reach the first stop from either side, and not every way of standing there leads on.
        RouteProfile? failed = null;
        foreach (int start in Map.StopsIn(route.Stops[0].Yard).Order())
        {
            var round = Round(route, start);
            if (round.Problem == null) return round;
            failed ??= round;
        }
        return failed ?? new([], [], [], $"Trains cannot stop at {PlaceName(route.Stops[0].Yard)}. No track runs through the yard.");
    }

    private RouteProfile Round(TrainRoute route, int start)
    {
        // A round can end the other way round from how it began. It is repeated until it begins and ends alike.
        var seen = new HashSet<int>();
        while (true)
        {
            bool settled = !seen.Add(start);
            var way = new List<int>();
            var stops = ImmutableArray.CreateBuilder<(int Pieces, int Stop)>();
            stops.Add((0, 0));
            int at = start;
            for (int i = 1; i <= route.Stops.Length; i++)
            {
                int stop = i % route.Stops.Length;
                var goal = Map.StopsIn(route.Stops[stop].Yard);
                if (Map.FindWay(Leaving(at), goal, Turns, whole: true) is not { } leg)
                    return new([], [], [], goal.Count == 0 ? $"Trains cannot stop at {PlaceName(route.Stops[stop].Yard)}. No track runs through the yard."
                        : $"No way leads from {PlaceName(route.Stops[i - 1].Yard)} to {PlaceName(route.Stops[stop].Yard)} without reversing.");
                way.AddRange(leg.Select(s => s.State));
                stops.Add((way.Count, stop));
                at = way[^1];
            }
            if (settled || at == start) return Measure(way, stops);
            start = at;
        }
    }

    // Where a train can go after a piece. In a depot it turns round.
    private List<int> Leaving(int state) => DepotAfter(state) != null ? [state ^ 1] : Map.Exits(state);
    private Depot? DepotAfter(int state)
    {
        var piece = Map.Pieces[state / 2];
        var end = Place(piece.Track, state % 2 == 0 ? piece.ToMm : piece.FromMm);
        return Depots.FirstOrDefault(d => d.At == end);
    }

    // Pieces that follow each other on one track become one part where it climbs evenly.
    private RouteProfile Measure(List<int> way, IEnumerable<(int Pieces, int Stop)> stops)
    {
        var parts = ImmutableArray.CreateBuilder<ProfilePart>();
        var depots = ImmutableArray.CreateBuilder<(long, int)>();
        var ends = new List<long> { 0 };
        foreach (int state in way)
        {
            var piece = Map.Pieces[state / 2];
            var (from, to) = state % 2 == 0 ? (piece.FromMm, piece.ToMm) : (piece.ToMm, piece.FromMm);
            var track = Tracks[piece.Track];
            var bends = track.Bends.Select(b => b.AtMm).Where(at => at >= piece.FromMm && at <= piece.ToMm).ToArray();
            var inside = bends.Where(at => at > piece.FromMm && at < piece.ToMm);
            long done = from;
            foreach (long next in (to > from ? inside : inside.Reverse()).Append(to))
            {
                if (parts.Count > 0 && parts[^1] is var last && last.Track == piece.Track && last.ToMm == done && last.ToMm > last.FromMm == next > done && !bends.Contains(done))
                    parts[^1] = last with { ToMm = next, EndHeightMm = track.HeightMm(next) };
                else parts.Add(new(piece.Track, done, next, parts.Count == 0 ? 0 : parts[^1].EndMm, track.HeightMm(done), track.HeightMm(next)));
                done = next;
            }
            ends.Add(parts[^1].EndMm);
            if (DepotAfter(state) is { } depot) depots.Add((ends[^1], depot.Id));
        }
        return new(parts.ToImmutable(), [.. stops.Select(s => (ends[s.Pieces], s.Stop))], depots.ToImmutable(), null);
    }

    // How fast a train would climb the steepest part of a route with all wagons full, or null without a locomotive.
    public long? FullSpeedUm(TrainView t, RouteProfile profile) => t.Engine is { } engine ? SpeedUm(engine, t.Wagons, true, profile.SteepestFor(t.LengthMm)) : null;
}
