using Godot;
using System;
using System.Collections.Generic;
using System.Collections.Immutable;
using System.Linq;
using System.Threading.Tasks;
using Transport.Persistence;
using Transport.Presentation;
using Transport.Simulation;
using Transport.World;

// The land in the picture with everything on it that changes its shape: track, places and the city. Asks for the game each time, because
// the player can open another one. Gullies are those of the design in a workshop, or null in a game.
internal sealed class ShownLand(Func<Session> game, Func<GullyRecipe?> gullies)
{
    // The main roads and the buildings of the city of one game.
    internal sealed record CityPlan(Session Game, ImmutableArray<RoadPiece> Pieces, TownPlan? Town);

    // The land of a workshop, which it shows in place of that of the rules.
    public Relief? Shaped { get; set; }
    public Relief Land => Shaped ?? Railway.Land;
    public GullyRecipe? Gullies => gullies();
    private Railway Railway => game().Railway;

    // What places put on the land. It changes only when one of them grows or disappears.
    private (Relief? Land, Place[] Places, Surroundings Result) around = (null, [], Surroundings.None);
    // Main roads never change. The city is planned once for each game, because that takes long, and a loading screen does it beforehand.
    private CityPlan? plan;
    public CityPlan? Prepared { private get; set; }
    // The plan that the shown city comes from, and its next look with the number of people that it is for.
    private TownPlan? townOf;
    private Task<Town>? growing;
    private long grownFor;
    private readonly Dictionary<Place, Plot[]> plots = [];

    // Pure work that a worker can do.
    public static CityPlan Plan(Session of)
    {
        var pieces = OldRoads.Pieces(of.Roads, of.CityFields?.Roads);
        var town = of.Railway.Industry.CityPlace is { } city && of.CityFields is { Homes.IsEmpty: false } fields
            ? new TownPlan(of.Seed, of.Railway.Natural, fields, city.Id, pieces) : null;
        town?.At(PeopleOf(of.Railway));
        return new(of, pieces, town);
    }

    private static long PeopleOf(Railway railway) => (railway.Industry.City?.People ?? 0) / 1000;

    public Surroundings Around
    {
        get
        {
            var industry = Railway.Industry;
            Place[] now = [.. industry.Actors.Select(a => new Place(a.Kind.ToString(), a.Id, a.X, a.Y, industry.SizeOf(a), industry.GroundOf(a)))];
            if (plan == null || !ReferenceEquals(plan.Game, game()))
                (plan, Prepared, around.Land) = (ReferenceEquals(Prepared?.Game, game()) ? Prepared! : Plan(game()), null, null);
            // A worker plans the next look of the city while people still see the last one.
            var town = ReferenceEquals(townOf, plan.Town) ? around.Result.Town : null;
            if (plan.Town is { } city && PeopleOf(Railway) is var people)
            {
                if (town == null) growing = null;
                if (growing is { IsCompleted: true }) (town, growing) = (growing.GetAwaiter().GetResult(), null);
                else if (town == null) (town, grownFor) = (city.At(people), people);
                if (growing == null && grownFor != people) (growing, grownFor) = (Task.Run(() => city.At(people)), people);
            }
            townOf = plan.Town;
            if (!ReferenceEquals(around.Land, Land) || !around.Places.SequenceEqual(now) || !ReferenceEquals(around.Result.Town, town ?? Town.None))
            {
                if (around.Land?.Natural != Land.Natural || plots.Count > 1000) plots.Clear();
                around = (Land, now, Surroundings.Of(game().Seed, Land, now, Industry.Footprint, plan.Pieces, plots, town));
            }
            return around.Result;
        }
    }

    // How high the land is at a place, with the cuttings and banks around track.
    public float HeightAt(double x, double y) => (float)new Earthworks(Land,
        [.. Scenery.Of(Railway).Where(t => t.Path.Within(x, y, Earthworks.Notice))], Gullies,
        Around.Near(new((int)x, (int)y, (int)x + 1, (int)y + 1))).At(x, y).Height;

    // Where a line of sight meets the land. Plain is where it comes to the plain and lean how far it goes sideways for every metre that it
    // goes up. It begins at the height from.
    public Vector2 Meet(Vector2 plain, Vector2 lean, float from)
    {
        var start = plain + lean * from;
        // Craters lie below the plain. There the line goes on behind it.
        var line = new Rect2(plain, 0, 0).Expand(start).Expand(plain + lean * Land.Lowest).Grow((float)Earthworks.Notice);
        var near = Scenery.Of(Railway).Where(t => t.Path.Within(line.GetCenter().X, line.GetCenter().Y, line.Size.Length() / 2));
        var things = Around.Near(new((int)line.Position.X, (int)line.Position.Y, (int)line.End.X, (int)line.End.Y));
        var (x, y) = new Earthworks(Land, [.. near], Gullies, things).Hit(start.X, start.Y, from, -lean.X, -lean.Y);
        return new((float)x, (float)y);
    }
}
