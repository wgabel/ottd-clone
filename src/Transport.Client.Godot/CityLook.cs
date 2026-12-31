using System;
using System.Collections.Immutable;
using System.Threading.Tasks;
using Transport.Persistence;
using Transport.Presentation;

// Plans how the city looks as it grows. Its buildings leave room for roads, which come from outside.
internal sealed class CityLook(Func<Session> game, ShownRoads roads)
{
    // The buildings of the city of one game, or null without a city.
    internal sealed record CityPlan(Session Game, TownPlan? Town);

    // The city is planned once for each game, because that takes long, and a loading screen does it beforehand.
    private CityPlan? plan;
    public CityPlan? Prepared { private get; set; }
    // The look that people see, and the next one with the number of people that it is for.
    private Town? latest;
    private Task<Town>? growing;
    private long grownFor;

    // Pure work that a worker can do.
    public static CityPlan Plan(Session of, ImmutableArray<RoadPiece> roads)
    {
        var town = of.Railway.Industry.CityPlace is { } city && of.CityFields is { Homes.IsEmpty: false } fields
            ? new TownPlan(of.Seed, of.Railway.Natural, fields, city.Id, roads) : null;
        town?.At(PeopleOf(of));
        return new(of, town);
    }

    private static long PeopleOf(Session game) => (game.Railway.Industry.City?.People ?? 0) / 1000;

    // The city as it looks now, or null without one.
    public Town? Now()
    {
        if (plan == null || !ReferenceEquals(plan.Game, game()))
        {
            plan = ReferenceEquals(Prepared?.Game, game()) ? Prepared! : Plan(game(), roads.Now());
            (Prepared, latest, growing) = (null, null, null);
        }
        if (plan.Town is not { } town) return null;
        long people = PeopleOf(game());
        // A worker plans the next look while people still see the last one.
        if (growing is { IsCompleted: true }) (latest, growing) = (growing.GetAwaiter().GetResult(), null);
        else if (latest == null) (latest, grownFor) = (town.At(people), people);
        if (growing == null && grownFor != people) (growing, grownFor) = (Task.Run(() => town.At(people)), people);
        return latest;
    }
}
