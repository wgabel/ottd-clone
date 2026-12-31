using System.Collections.Immutable;
using Transport.World;

namespace Transport.Simulation;

// Every resource has wagons of its own.
public enum Resource { Food, Lumber, Clay, Coal, Iron, Bricks, Steel }
public enum ActorKind { City, CoalMine, Farm, Sawmill, Quarry, BrickKiln, IronMine, Steelworks }

// What a place makes and how many tonnes of other goods go into one tonne of it. One without them takes everything from its land.
public sealed record Recipe(Resource Gives, ImmutableArray<(Resource Resource, int Tonnes)> Takes)
{
    public bool Raw => Takes.IsEmpty;
}

// Stock is counted in parts of a tonne and listed by resource. Rate is what the place can make in a day of each of its goods, in parts as
// well. Deeper counts cards that let it grow further, and Second says whether a card gave it a second good.
public sealed record ActorState(int Id, ActorKind Kind, int X, int Y, ImmutableArray<long> Stock, long Rate, int Deeper = 0, bool Second = false);

// Full: no room for more of what it makes. Missing: it waits for goods.
public enum PlaceWork { Working, Full, Missing }

// People is counted in thousandths and Top is the most there have ever been. Stage is the last checkpoint that was passed. Cover
// says for each resource how much of its needs the city got in the last days, in parts of City.Whole.
public sealed record CityState(long People, long Top, int Stage, ImmutableArray<long> Cover);

// A checkpoint of the city. Percent are shares of all the goods that people need.
// Reach is how many metres from its middle it takes goods out of storages.
public sealed record CityStage(int People, string Title, int Reach, ImmutableArray<(Resource Resource, int Percent)> Needs);

public sealed record IndustryState(ImmutableArray<ActorState> Actors, CityState? City);

// Places and the city. Knows nothing about track or trains. Everything here happens once a second.
public sealed class Industry
{
    public const int TicksPerDay = 60 * GameTime.TicksPerSecond, StepsPerDay = 60;
    // Parts. Small enough steps, so that rounding never matters.
    public const long Tonne = 120_000;
    public const int WagonLoad = 20;
    // Track keeps this far from the middle of an actor.
    public const int Footprint = 45;
    // Tonnes. What every place makes at first and at least, the most that one can take from its land in a day, and what lies there at the start.
    public const int LeastRate = 40, MostRaw = 100, StartStock = 60;
    // A place holds what it makes in so many days, and at least so many tonnes.
    public const int DaysHeld = 4, LeastHeld = 100;
    // Percent a day at the first rate. Large places grow more slowly.
    private const int Growing = 5, Fading = 1;

    // Keeps a damaged save inside 64-bit arithmetic. No game gets near it.
    internal const long MostStock = 1_000_000_000 * Tonne;

    public static readonly ImmutableArray<Resource> Resources = [.. Enum.GetValues<Resource>()];

    private static readonly ImmutableDictionary<ActorKind, Recipe> Recipes = new Dictionary<ActorKind, Recipe>
    {
        [ActorKind.CoalMine] = new(Resource.Coal, []),
        [ActorKind.Farm] = new(Resource.Food, []),
        [ActorKind.Sawmill] = new(Resource.Lumber, []),
        [ActorKind.Quarry] = new(Resource.Clay, []),
        [ActorKind.IronMine] = new(Resource.Iron, []),
        [ActorKind.BrickKiln] = new(Resource.Bricks, [(Resource.Clay, 2)]),
        [ActorKind.Steelworks] = new(Resource.Steel, [(Resource.Coal, 1), (Resource.Iron, 1)])
    }.ToImmutableDictionary();
    // What a second good is. Mines find the other half of steel.
    private static readonly ImmutableDictionary<ActorKind, Resource> SecondGoods = new Dictionary<ActorKind, Resource>
    {
        [ActorKind.CoalMine] = Resource.Iron,
        [ActorKind.IronMine] = Resource.Coal,
        [ActorKind.Quarry] = Resource.Coal,
        [ActorKind.Farm] = Resource.Lumber,
        [ActorKind.Sawmill] = Resource.Food
    }.ToImmutableDictionary();
    // Null for the city, which makes nothing.
    public static Recipe? RecipeOf(ActorKind kind) => Recipes.GetValueOrDefault(kind);
    // Null for places that a card cannot give one.
    public static Resource? SecondOf(ActorKind kind) => SecondGoods.TryGetValue(kind, out var second) ? second : null;
    // Everything that a place makes, its own good first.
    public static ImmutableArray<Resource> GivesOf(ActorState actor) => RecipeOf(actor.Kind) is not { } recipe ? [] : actor.Second ? [recipe.Gives, SecondGoods[actor.Kind]] : [recipe.Gives];
    // The most that a place which lives from its land can make in a day, in tonnes.
    public static int MostOf(ActorState actor) => MostRaw + Railway.DeeperRate * actor.Deeper;

    private readonly uint seed;
    // The natural land. It changes only while a world is created.
    private Relief land;
    // Follows from the seed and the land, so it is worked out when somebody asks and never saved.
    private readonly Dictionary<int, PlaceGround> grounds = [];
    private readonly List<ActorState> actors = [];

    public ImmutableArray<ActorState> Actors => [.. actors];
    public CityState? City { get; internal set; }
    public ActorState? CityPlace => actors.Find(a => a.Kind == ActorKind.City);
    // The land that the city takes as it grows, or null without a city. It follows from the seed and the natural land.
    private CityFields? fields;
    public CityFields? Fields => fields ??= CityPlace is { } at ? new(seed, land, at.X, at.Y, actors.Where(a => a.Id != at.Id).Select(GroundOf), Simulation.City.MostPeople / Simulation.City.InField) : null;

    internal Industry(uint seed, Relief land) => (this.seed, this.land) = (seed, land);

    // Where the places of a new world stand. The last call counts.
    internal void Place(IEnumerable<ActorState> places, Relief land)
    {
        this.land = land;
        actors.Clear();
        grounds.Clear();
        fields = null;
        actors.AddRange(places);
        City = new(Simulation.City.Stages[0].People * 1000L, Simulation.City.Stages[0].People * 1000L, 0, [.. Resources.Select(_ => 0L)]);
    }

    internal Industry(RailScenario rules, uint seed, Relief land, IndustryState state) : this(seed, land)
    {
        void Require(bool valid, string part) { if (!valid) throw new InvalidDataException($"The save is damaged. Invalid {part}."); }
        Require(!state.Actors.IsDefault && (rules.Industry || state.Actors.IsEmpty), "actor list");
        foreach (var a in state.Actors)
        {
            int before = actors.Count == 0 ? 0 : actors[^1].Id;
            Require(a != null && a.Id > before && Enum.IsDefined(a.Kind) && !a.Stock.IsDefault && a.Stock.Length == Resources.Length, $"actor after {before}");
            Require(a!.Deeper >= 0 && a.Deeper <= Simulation.City.Checkpoints && (a.Deeper == 0 && !a.Second || RecipeOf(a.Kind) is { Raw: true }), $"actor {a.Id}");
            Require(Resources.All(r => a!.Stock[(int)r] >= 0 && a.Stock[(int)r] <= (GivesOf(a).Contains(r) || Takes(a.Kind, r) ? MostStock : 0)) &&
                (a!.Kind == ActorKind.City ? a.Rate == 0 : a.Rate >= LeastRate * Tonne && a.Rate <= MostStock), $"actor {a!.Id}");
            actors.Add(a);
        }
        Require(actors.Count(a => a.Kind == ActorKind.City) == (rules.Industry ? 1 : 0) && (state.City != null) == rules.Industry, "city");
        if (state.City is { } c)
            Require(c.Stage >= 0 && c.Stage < Simulation.City.Stages.Length && c.People >= Simulation.City.Stages[c.Stage].People * 1000L && c.People <= Simulation.City.MostPeople * 1000L && c.Top >= c.People &&
                c.Top <= Simulation.City.MostPeople * 1000L && !c.Cover.IsDefault && c.Cover.Length == Resources.Length && c.Cover.All(s => s is >= 0 and <= Simulation.City.Whole), "city");
        City = state.City;
    }

    internal IndustryState Capture() => new(Actors, City);

    public ActorState? Find(int id) => actors.Find(a => a.Id == id);
    private void Keep(ActorState actor) => actors[actors.FindIndex(a => a.Id == actor.Id)] = actor;

    // Goods -----------------------------------------------------------------------------------------------------------

    public static bool Takes(ActorKind kind, Resource resource) => RecipeOf(kind)?.Takes.Any(t => t.Resource == resource) == true;

    // The most of a resource that a place holds, in parts.
    public static long Holds(ActorState actor, Resource resource) => RecipeOf(actor.Kind) is not { } recipe ? 0 :
        Math.Max(LeastHeld * Tonne, DaysHeld * actor.Rate) * (GivesOf(actor).Contains(resource) ? 1 : recipe.Takes.Where(t => t.Resource == resource).Sum(t => t.Tonnes));

    // Whole tonnes that a train can load or unload here now.
    public static int Ready(ActorState actor, Resource resource) => GivesOf(actor).Contains(resource) ? (int)(actor.Stock[(int)resource] / Tonne) : 0;
    public static int Room(ActorState actor, Resource resource) => Takes(actor.Kind, resource) ? (int)Math.Max(0, (Holds(actor, resource) - actor.Stock[(int)resource]) / Tonne) : 0;

    // Adds tonnes, or takes them away if there are fewer than none.
    internal void Move(int id, Resource resource, int tonnes)
    {
        var a = Find(id)!;
        Keep(a with { Stock = a.Stock.SetItem((int)resource, a.Stock[(int)resource] + tonnes * Tonne) });
    }

    // Uses a card on a place. Its rule was checked before.
    internal void Improve(int id, CardKind card)
    {
        var a = Find(id)!;
        Keep(card == CardKind.SecondGood ? a with { Second = true } : a with { Deeper = a.Deeper + 1 });
    }

    // Tonnes a day that a place can make of each good, and what it does now.
    public static decimal PerDay(ActorState actor) => actor.Rate / (decimal)Tonne;
    public static PlaceWork WorkOf(ActorState actor) => RecipeOf(actor.Kind) is not { } recipe ? PlaceWork.Working :
        GivesOf(actor).All(r => actor.Stock[(int)r] >= Holds(actor, r)) ? PlaceWork.Full : Lacking(actor).Any() ? PlaceWork.Missing : PlaceWork.Working;
    // Goods without which it cannot go on.
    public static IEnumerable<Resource> Lacking(ActorState actor) => RecipeOf(actor.Kind) is { } recipe ? recipe.Takes.Where(t => actor.Stock[(int)t.Resource] < t.Tonnes).Select(t => t.Resource) : [];

    // How large a place looks, from 0. Only the city grows for the eye, up to 9 with all its people.
    public int SizeOf(ActorState actor) => actor.Kind == ActorKind.City && City is { } c ? (int)Math.Sqrt(c.People / 200_000) - 1 : 0;

    // The land that belongs to an actor.
    public PlaceGround GroundOf(ActorState actor)
    {
        if (!grounds.TryGetValue(actor.Id, out var ground)) grounds[actor.Id] = ground = new(seed, land, actor.X, actor.Y);
        return ground;
    }

    // The actor on whose ground a place lies. Actors stand too far apart for two grounds to meet.
    public ActorState? At(double x, double y) =>
        actors.Find(a => Math.Abs(a.X - x) < PlaceGround.Farthest && Math.Abs(a.Y - y) < PlaceGround.Farthest && GroundOf(a).Holds(x, y));

    // Why a place stands where it does, or null for the city, and what the ground of any place holds.
    public string? ReasonFor(ActorState actor) => Siting.Reason(seed, land, actor.Kind, actor.X, actor.Y);
    public string GroundAt(double x, double y) => Siting.Ground(seed, land, x, y);

    // Time ------------------------------------------------------------------------------------------------------------

    // One second of work at every place.
    internal void Work()
    {
        for (int i = 0; i < actors.Count; i++) actors[i] = Work(actors[i]);
    }

    // A place that works well and holds less than it makes in a day grows. One that is full shrinks slowly. With two goods it makes as much of each,
    // grows when trains take away one of them and shrinks only when it is full of both.
    private static ActorState Work(ActorState a)
    {
        if (RecipeOf(a.Kind) is not { } recipe) return a;
        long most = a.Rate / StepsPerDay, rate = a.Rate, holds = Holds(a, recipe.Gives);
        bool wanted = false, full = true, worked = false;
        var stock = a.Stock.ToBuilder();
        foreach (var good in GivesOf(a))
        {
            long made = Math.Min(most, Math.Max(0, holds - stock[(int)good]));
            foreach (var (r, tonnes) in recipe.Takes) made = Math.Min(made, stock[(int)r] / tonnes);
            long left = stock[(int)good] += made;
            foreach (var (r, tonnes) in recipe.Takes) stock[(int)r] -= made * tonnes;
            wanted |= made * 4 >= most * 3 && left < a.Rate;
            full &= left >= holds / 100 * 98;
            worked |= made > 0;
        }
        if (wanted)
        {
            // Square roots are exact in the same way on every machine.
            rate += (long)Math.Sqrt((double)(LeastRate * Tonne) * rate) * Growing / (100 * StepsPerDay);
            if (recipe.Raw) rate = Math.Min(rate, Math.Max(a.Rate, MostOf(a) * Tonne));
        }
        else if (full) rate = Math.Max(LeastRate * Tonne, rate - rate * Fading / (100 * StepsPerDay));
        return worked || rate != a.Rate ? a with { Stock = stock.MoveToImmutable(), Rate = rate } : a;
    }
}
