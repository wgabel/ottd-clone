using System.Collections.Immutable;
using Transport.World;

namespace Transport.Simulation;

public enum Resource { Coal, Iron, Steel, Food, Scrap, Oil, BlackGlass, ColdLight, Skyiron, Ichor }
public enum ActorKind { CoalMine, IronMine, Steelworks, City, Farm, Homestead, ScrapPile, Wreck, OilWell, EngineWorks, SwiftStation, ChangingStation, LeadenStation, TitanWreck, PortalStation, Wanderer }
public enum WagonKind { Open, Covered, Flat, Tank }
// All of them burn coal. The better ones are made only by the engine works.
public enum EngineKind { Coal, Skyiron, Ichor }
public enum CardKind { Track, Locomotive, Wagons, Equipment, Faster, Longer, People }

// The place takes Pay tonnes and hands over Get tonnes of what it gives.
public sealed record Deal(Resource Takes, int Pay, int Get);

// Tonnes of a resource that a city needs for each step of its growth, once it has grown From times.
public sealed record Need(Resource Resource, int Tonnes, int From);

// All that differs between kinds of places. PerDay is made from nothing. A place that uses supplies makes up to
// FromSupplies more. A tonne of each of its supplies makes Yield tonnes. A place that makes nothing is a deposit and
// disappears once Start has been handed out.
public sealed record Recipe(ImmutableArray<Deal> Deals, Resource? Gives, int PerDay = 0, int FromSupplies = 0, int Start = 0)
{
    // Each supply is one resource or several of which any will do. The first is used first.
    public ImmutableArray<ImmutableArray<Resource>> Supplies { get; init; } = [];
    public int Yield { get; init; } = 1;
    // A place with needs grows. Each step makes one People card.
    public ImmutableArray<Need> Needs { get; init; } = [];
    public bool Grows => !Needs.IsEmpty;
    // Holds goods of the player, without a limit, and asks for nothing. What it makes is the player's at once.
    public bool Stores { get; init; }
    // The station of a Rift. It uses so many tonnes a day for as long as it has any, and takes no more than Industry.StationRoom.
    // The place pays with what it has ready and takes supplies even if it has nothing.
    public int Keeps { get; init; }
    // Holds goods of the player and turns them into locomotives when it is told to.
    public bool Builds { get; init; }
    // Moves from cell to cell.
    public bool Roams { get; init; }
    public bool Lasts => Grows || Stores || PerDay > 0 || Keeps > 0 || Builds;
    // Whether cards improve it, and whether it asks for goods in contracts.
    public bool Improves => Grows || PerDay > 0 && !Roams;
    public bool Asks => Improves && !Stores;
}

// Stock is counted in parts of a tonne and listed by resource. Size is how many times the place has grown. Fed is
// what has arrived for the next step, by resource and in hundredths of a tonne.
public sealed record ActorState(int Id, ActorKind Kind, int X, int Y, ImmutableArray<long> Stock, int Equipment, int People, int Size, ImmutableArray<long> Fed);

// Missing: there is none. Full: the place has no room for more of what it makes. Waiting: another supply is missing.
public enum SupplyUse { Used, Missing, Full, Waiting }
// One supply of a place. Parts lists what is there of each resource in AnyOf. Ticks is how long all of it lasts at work.
public sealed record Supply(ImmutableArray<Resource> AnyOf, ImmutableArray<long> Parts, SupplyUse Use, long Ticks);

public enum ContractStage { Offered, Taken, Completed }
// A place asks for goods. Only what arrives after the player has taken the contract counts. At is the tick of the offer.
public sealed record Contract(int Id, int Actor, Resource Resource, int Amount, int Delivered, ContractStage Stage, long At);

// Three cards of which the player takes one.
public sealed record Offer(ImmutableArray<CardKind> Cards);

// The Wanderer: its actor, the cell where it goes next as a place on the map, when it goes, how often it has moved, and how
// often cold light has held it where it is now.
public sealed record WandererState(int Actor, int NextX, int NextY, long MovesAt, int Moves, int Holds);

// Spare track, locomotives and wagons by kind belong to the player and are used before steel.
public sealed record IndustryState(ImmutableArray<ActorState> Actors, long SpareTrackMm, ImmutableArray<int> SpareEngines, ImmutableArray<int> SpareWagons, int Faster, int Longer,
    ImmutableArray<Contract> Contracts, long NextContract, ImmutableArray<CardKind> Hand, ImmutableArray<Offer> Offers, int OffersMade, long? FinishedAt, int NextActor, WandererState? Wanderer);

// Actors, their trade, contracts and cards. Knows nothing about track or trains.
public sealed class Industry
{
    public const int TicksPerDay = 60 * GameTime.TicksPerSecond;
    // One percent of a tonne per day is one part per tick, so production is never rounded.
    public const long Tonne = TicksPerDay * 100;
    // A place stops when it holds this much of what it makes.
    public const int Storage = 200;
    public const int WagonLoad = 20;
    // Track keeps this far from the middle of an actor.
    public const int Footprint = 45;
    public const int TrackCard = 1000, WagonCard = 2, EquipmentPercent = 30, PeoplePercent = 50, FasterPercent = 15;
    // Ticks between two contracts, how far one may come earlier or later, and how many wait for an answer at most.
    public const int ContractEvery = 10 * TicksPerDay, ContractSpread = 2 * TicksPerDay, MostOffered = 3;

    // Keeps a damaged save inside 64-bit arithmetic. No game gets near it.
    private const long MostStock = 1_000_000_000;
    private const int MostCards = 1_000_000;
    private const long MostStored = int.MaxValue / 2 * Tonne;

    public static readonly ImmutableArray<Resource> Resources = [.. Enum.GetValues<Resource>()];
    public static readonly ImmutableArray<WagonKind> WagonKinds = [.. Enum.GetValues<WagonKind>()];
    public static readonly ImmutableArray<EngineKind> EngineKinds = [.. Enum.GetValues<EngineKind>()];

    public static WagonKind WagonFor(Resource resource) => resource switch { Resource.Food => WagonKind.Covered, Resource.Steel => WagonKind.Flat, Resource.Oil or Resource.Ichor => WagonKind.Tank, _ => WagonKind.Open };

    private static readonly ImmutableDictionary<ActorKind, Recipe> Recipes = new Dictionary<ActorKind, Recipe>
    {
        [ActorKind.CoalMine] = new([new(Resource.Food, 1, 2)], Resource.Coal, 20, FromSupplies: 20, Start: 100) { Supplies = [[Resource.Food]] },
        [ActorKind.IronMine] = new([new(Resource.Food, 1, 2)], Resource.Iron, 20, FromSupplies: 20, Start: 100) { Supplies = [[Resource.Food]] },
        [ActorKind.Steelworks] = new([new(Resource.Coal, 3, 1), new(Resource.Iron, 3, 1), new(Resource.Scrap, 3, 1)], Resource.Steel, 4, FromSupplies: 20, Start: 40)
            { Supplies = [[Resource.Coal], [Resource.Iron, Resource.Scrap]] },
        [ActorKind.City] = new([], null) { Needs = [new(Resource.Food, 60, 0), new(Resource.Coal, 60, 3), new(Resource.Steel, 20, 6), new(Resource.BlackGlass, 20, 10), new(Resource.ColdLight, 20, 13)] },
        [ActorKind.Farm] = new([new(Resource.Steel, 1, 4)], Resource.Food, 20, FromSupplies: 20, Start: 100) { Supplies = [[Resource.Steel]], Yield = 2 },
        [ActorKind.Homestead] = new([], Resource.Food, 4) { Stores = true },
        [ActorKind.ScrapPile] = new([new(Resource.Food, 1, 2)], Resource.Scrap, Start: 160),
        [ActorKind.Wreck] = new([new(Resource.Food, 1, 2)], Resource.Scrap, Start: 400),
        [ActorKind.OilWell] = new([new(Resource.Food, 1, 2)], Resource.Oil, 20, FromSupplies: 20, Start: 100) { Supplies = [[Resource.Food]] },
        [ActorKind.EngineWorks] = new([new(Resource.Steel, 1, 0), new(Resource.Skyiron, 1, 0), new(Resource.Ichor, 1, 0)], null) { Builds = true, Supplies = [[Resource.Steel], [Resource.Skyiron], [Resource.Ichor]] },
        [ActorKind.SwiftStation] = Station(Resource.Coal),
        [ActorKind.ChangingStation] = Station(Resource.Food),
        [ActorKind.LeadenStation] = Station(Resource.Skyiron),
        [ActorKind.TitanWreck] = new([new(Resource.BlackGlass, 1, 2)], Resource.Ichor) { Keeps = StationUse, Supplies = [[Resource.BlackGlass]], Yield = 2 },
        [ActorKind.PortalStation] = Station(Resource.Ichor),
        [ActorKind.Wanderer] = new([new(Resource.Food, 1, 1), new(Resource.ColdLight, 1, 0)], Resource.Ichor, 10, Start: 50) { Roams = true, Supplies = [[Resource.ColdLight]] }
    }.ToImmutableDictionary();
    // Tonnes that a station uses each day and the most it holds.
    public const int StationUse = 5, StationRoom = 100;
    private static Recipe Station(Resource supply) => new([new(supply, 1, 0)], null) { Keeps = StationUse, Supplies = [[supply]] };
    public static Recipe RecipeOf(ActorKind kind) => Recipes[kind];

    // What a place needs for its next step, and what the step after that adds.
    public static IEnumerable<Need> NeedsOf(ActorState actor) => RecipeOf(actor.Kind).Needs.Where(n => n.From <= actor.Size);
    public static IEnumerable<Need> NextNeedsOf(ActorState actor) => RecipeOf(actor.Kind).Needs.Where(n => n.From == actor.Size + 1);
    // What a place takes now. A city gives nothing at once for what it needs.
    public static IEnumerable<Deal> DealsOf(ActorState actor) => RecipeOf(actor.Kind).Deals.Concat(NeedsOf(actor).Select(n => new Deal(n.Resource, 1, 0)));

    // Whether some place always makes more of it. Contracts ask for nothing else.
    private static bool Endless(Resource resource) => Recipes.Values.Any(r => r.Gives == resource && r.PerDay > 0);
    private static bool Supplies(ActorKind kind, Resource resource) => Recipes[kind].Supplies.Any(s => s.Contains(resource));

    private readonly uint seed;
    private readonly int goal;
    // The natural land. It changes only while a world is created.
    private Relief land;
    // Follows from the seed and the land, so it is worked out when somebody asks and never saved.
    private readonly Dictionary<int, PlaceGround> grounds = [];
    private readonly List<ActorState> actors = [];
    private long settled;

    public ImmutableArray<ActorState> Actors => [.. actors];
    public long SpareTrackMm { get; internal set; }
    // By kind of engine and by kind of wagon.
    public ImmutableArray<int> SpareEngines { get; internal set; }
    public int SpareLocomotives => SpareEngines[(int)EngineKind.Coal];
    public ImmutableArray<int> SpareWagons { get; internal set; }
    // Cards of each kind that were played on all trains.
    public int Faster { get; private set; }
    public int Longer { get; private set; }
    public ImmutableArray<Contract> Contracts { get; private set; } = [];
    private long nextContract;
    public ImmutableArray<CardKind> Hand { get; private set; } = [];
    public ImmutableArray<Offer> Offers { get; private set; } = [];
    public int OffersMade { get; private set; }
    public int PeopleSettled => actors.Sum(a => a.People);
    public long? FinishedAt { get; private set; }

    internal Industry(RailScenario rules, uint seed, Relief land)
    {
        (this.seed, this.land, goal) = (seed, land, rules.PeopleGoal);
        (SpareTrackMm, SpareEngines, SpareWagons) = (rules.StartTrack * 1000L, [rules.StartLocomotives, 0, 0], [.. WagonKinds.Select(_ => rules.StartWagons)]);
    }

    // Where the places of a new world stand. The last call counts.
    internal void Place(IEnumerable<ActorState> places, Relief land)
    {
        this.land = land;
        actors.Clear();
        grounds.Clear();
        actors.AddRange(places);
        nextActor = actors.Count == 0 ? 1 : actors[^1].Id + 1;
    }

    // Nothing but the goal and the seed is read from the rules, because the state holds the rest.
    internal Industry(RailScenario rules, uint seed, Relief land, IndustryState state, long tick)
    {
        void Require(bool valid, string part) { if (!valid) throw new InvalidDataException($"The save is damaged. Invalid {part}."); }
        (this.seed, this.land, goal, settled) = (seed, land, rules.PeopleGoal, tick);
        Require(!state.Actors.IsDefault && !state.Hand.IsDefault && !state.Offers.IsDefault && !state.Contracts.IsDefault && !state.SpareWagons.IsDefault && !state.SpareEngines.IsDefault, "actor, contract or card list");
        Require(rules.Industry || state.Actors.IsEmpty && state.Contracts.IsEmpty && state.Hand.IsEmpty && state.Offers.IsEmpty, "actor list");
        foreach (var a in state.Actors)
        {
            int before = actors.Count == 0 ? 0 : actors[^1].Id;
            Require(a != null && a.Id > before && Enum.IsDefined(a.Kind) && !a.Stock.IsDefault, $"actor after {before}");
            var recipe = RecipeOf(a!.Kind);
            Require(a.Stock.Length == Resources.Length && Resources.All(r => a.Stock[(int)r] >= 0 && a.Stock[(int)r] <= (recipe.Stores ? MostStored : Tonne *
                    (recipe.Gives == r ? recipe.Lasts ? Storage : recipe.Start : Supplies(a.Kind, r) ? MostStored / Tonne : 0))) &&
                (recipe.Lasts || a.Stock[(int)recipe.Gives!] > 0) &&
                a.Equipment is >= 0 and < MostCards && a.People is >= 0 and < MostCards && (recipe.Improves || a.Equipment == 0 && a.People == (recipe.Keeps > 0 ? 1 : 0)) && (recipe.Lasts || a.Equipment + a.People == 0) &&
                a.Size >= 0 && a.Size < (recipe.Grows ? MostCards : 1) && !a.Fed.IsDefault && a.Fed.Length == Resources.Length &&
                Resources.All(r => a.Fed[(int)r] >= 0 && a.Fed[(int)r] <= (NeedsOf(a).Any(n => n.Resource == r) ? MostStock : 0)) &&
                !(recipe.Grows && HasAll(a.Fed, NeedsOf(a))), $"actor {a.Id}");
            actors.Add(a);
        }
        Require(actors.Count(a => RecipeOf(a.Kind).Stores) == (rules.Industry ? 1 : 0), "homestead");
        Require(state.NextActor > (actors.Count == 0 ? 0 : actors[^1].Id), "actor number");
        Require(actors.Count(a => RecipeOf(a.Kind).Roams) == (state.Wanderer == null ? 0 : 1) && (state.Wanderer is not { } w || Find(w.Actor) is { Kind: ActorKind.Wanderer } && w.MovesAt > tick && w.Moves is >= 0 and < MostCards && w.Holds is >= 0 and < MostCards), "Wanderer");
        (nextActor, Wanderer) = (state.NextActor, state.Wanderer);
        Require(state.SpareTrackMm is >= 0 and < long.MaxValue / 4 && state.SpareEngines.Length == EngineKinds.Length && state.SpareEngines.All(e => e is >= 0 and < int.MaxValue / 2) && state.SpareWagons.Length == WagonKinds.Length &&
            state.SpareWagons.All(w => w is >= 0 and < int.MaxValue / 2) && state.Faster is >= 0 and < MostCards && state.Longer is >= 0 and < MostCards, "supply");
        int last = 0;
        foreach (var c in state.Contracts)
        {
            Require(c != null && c.Id > last && Find(c.Actor) is { } giver && Enum.IsDefined(c.Resource) && DealsOf(giver).Any(d => d.Takes == c.Resource) &&
                c.Amount > 0 && c.At > 0 && c.At <= tick && Enum.IsDefined(c.Stage) && (c.Stage switch
                {
                    ContractStage.Offered => c.Delivered == 0, ContractStage.Taken => c.Delivered >= 0 && c.Delivered < c.Amount, _ => c.Delivered == c.Amount
                }), $"contract after {last}");
            last = c!.Id;
        }
        Require(state.NextContract >= last && (!rules.Industry || DueAt(state.NextContract) > tick), "contract number");
        Require(state.Hand.All(Enum.IsDefined) && state.OffersMade >= state.Offers.Length &&
            state.Offers.All(o => o != null && !o.Cards.IsDefault && o.Cards.Length == 3 && o.Cards.All(Enum.IsDefined)), "cards");
        (SpareTrackMm, SpareEngines, SpareWagons, Faster, Longer) = (state.SpareTrackMm, state.SpareEngines, state.SpareWagons, state.Faster, state.Longer);
        (Contracts, nextContract) = (state.Contracts, state.NextContract);
        (Hand, Offers, OffersMade, FinishedAt) = (state.Hand, state.Offers, state.OffersMade, state.FinishedAt);
        Require((FinishedAt is not { } at || at >= 0 && at <= tick) && (FinishedAt != null) == (rules.Industry && PeopleSettled >= goal), "goal");
    }

    internal IndustryState Capture() => new(Actors, SpareTrackMm, SpareEngines, SpareWagons, Faster, Longer, Contracts, nextContract, Hand, Offers, OffersMade, FinishedAt, nextActor, Wanderer);

    public ActorState? Find(int id) => actors.Find(a => a.Id == id);
    private void Keep(ActorState actor) => actors[actors.FindIndex(a => a.Id == actor.Id)] = actor;

    // How much better than at the start a place works, in percent. 100 without cards.
    public static int WorkPercent(ActorState actor) => !RecipeOf(actor.Kind).Improves ? 100 : 100 + EquipmentPercent * actor.Equipment + PeoplePercent * actor.People;
    // Whole tonnes that are ready to be handed over.
    public static int Ready(ActorState actor) => RecipeOf(actor.Kind).Gives is { } r ? (int)(actor.Stock[(int)r] / Tonne) : 0;

    // A place that is full makes and uses nothing.
    public static bool IsFull(ActorState actor) => RecipeOf(actor.Kind) is { Stores: false, Keeps: 0, Gives: { } r } && actor.Stock[(int)r] >= Storage * Tonne;
    private static long Held(ActorState actor, ImmutableArray<Resource> supply) => supply.Sum(r => actor.Stock[(int)r]);
    // Parts of each supply that a place uses on a tick. Yield divides FromSupplies in every recipe.
    private static long UsedPerTick(ActorState actor) => RecipeOf(actor.Kind) is { Keeps: > 0 and var keeps } ? keeps * 100L : RecipeOf(actor.Kind).FromSupplies / RecipeOf(actor.Kind).Yield * WorkPercent(actor);

    // Whether the station of a Rift still has supplies at a tick that is not earlier than the last delivery.
    internal bool Supplied(int station, long tick) => Find(station) is { } a && a.Stock[(int)RecipeOf(a.Kind).Supplies[0][0]] > UsedPerTick(a) * (tick - settled);

    // What a place has of each of its supplies, and for how long. Empty for a place that uses none each day.
    public static ImmutableArray<Supply> SuppliesOf(ActorState actor)
    {
        var supplies = UsedPerTick(actor) == 0 ? [] : RecipeOf(actor.Kind).Supplies;
        return [.. supplies.Select(s =>
        {
            long held = Held(actor, s), rate = UsedPerTick(actor);
            var use = held == 0 ? SupplyUse.Missing : IsFull(actor) ? SupplyUse.Full : supplies.Any(o => Held(actor, o) == 0) ? SupplyUse.Waiting : SupplyUse.Used;
            return new Supply(s, [.. s.Select(r => actor.Stock[(int)r])], use, (held + rate - 1) / rate);
        })];
    }

    // Whether a place makes more now because it has all of its supplies.
    public static bool IsBoosted(ActorState actor) =>
        RecipeOf(actor.Kind).FromSupplies > 0 && SuppliesOf(actor).All(s => s.Use == SupplyUse.Used);

    // Tonnes a day that a place makes alone, and how many more while it is boosted.
    public static decimal AlonePerDay(ActorState actor) => RecipeOf(actor.Kind).PerDay * WorkPercent(actor) / 100m;
    public static decimal BoostPerDay(ActorState actor) => RecipeOf(actor.Kind).FromSupplies * WorkPercent(actor) / 100m;
    // Tonnes a day that a place makes now.
    public static decimal MakesPerDay(ActorState actor) => IsFull(actor) ? 0 : AlonePerDay(actor) + (IsBoosted(actor) ? BoostPerDay(actor) : 0);

    // Tonnes a day of each supply that a place uses while it is boosted.
    public static decimal NeedsPerDay(ActorState actor) => UsedPerTick(actor) * TicksPerDay / (decimal)Tonne;
    // Tonnes a day of one resource that a place uses now. Of several that will do, it uses up the first one first.
    public static decimal UsesPerDay(ActorState actor, Resource resource) =>
        SuppliesOf(actor).Any(s => s.Use == SupplyUse.Used && s.AnyOf.First(r => actor.Stock[(int)r] > 0 || r == s.AnyOf[^1]) == resource) ? NeedsPerDay(actor) : 0;

    // The land that belongs to an actor. It changes only when the Wanderer moves.
    public PlaceGround GroundOf(ActorState actor)
    {
        if (!grounds.TryGetValue(actor.Id, out var ground)) grounds[actor.Id] = ground = new(seed, land, actor.X, actor.Y);
        return ground;
    }

    // The actor on whose ground a place lies. A yard serves it. Actors stand too far apart for two grounds to meet.
    public ActorState? At(double x, double y) =>
        actors.Find(a => Math.Abs(a.X - x) < PlaceGround.Farthest && Math.Abs(a.Y - y) < PlaceGround.Farthest && GroundOf(a).Holds(x, y));

    // Time ------------------------------------------------------------------------------------------------------------

    // Work between deliveries is even, so any number of ticks takes one step and gives the same as single ticks.
    internal void Settle(long tick)
    {
        if (tick <= settled) return;
        // The Wanderer moves on its own tick, however long the step is.
        while (Wanderer is { } w && w.MovesAt <= tick)
        {
            Pass(w.MovesAt);
            Move();
        }
        Pass(tick);
    }

    private void Pass(long tick)
    {
        long ticks = tick - settled;
        if (ticks <= 0) return;
        settled = tick;
        for (int i = 0; i < actors.Count; i++) actors[i] = Work(actors[i], ticks);
        if (actors.Count > 0) Offered(tick);
    }

    // On every tick a place first makes goods from nothing and then from supplies, until its storage is full.
    // The homestead has room for everything.
    private static ActorState Work(ActorState a, long ticks)
    {
        var recipe = RecipeOf(a.Kind);
        if (recipe.Keeps > 0) return Keeping(a, ticks);
        if (recipe.Gives is not { } made || recipe.PerDay == 0) return a;
        long room = (recipe.Stores ? MostStored : Storage * Tonne) - a.Stock[(int)made];
        if (room <= 0) return a;
        long percent = WorkPercent(a), alone = recipe.PerDay * percent, rate = UsedPerTick(a);
        long supplies = rate == 0 ? 0 : recipe.Supplies.Min(s => Held(a, s));
        // The storage is full after this many ticks at the latest, so nothing below can overflow.
        ticks = Math.Min(ticks, room / alone + 1);
        long Used(long n) => Math.Min(rate * n, supplies);
        long whole = 0, most = ticks;
        while (whole < most)
        {
            long middle = whole + (most - whole + 1) / 2;
            if (alone * middle + Used(middle) * recipe.Yield <= room) whole = middle; else most = middle - 1;
        }
        long nothing = alone * whole, used = Used(whole);
        if (whole < ticks)
        {
            // The tick that fills the storage.
            long first = Math.Min(alone, room - nothing - used * recipe.Yield);
            nothing += first;
            used += Math.Min(Math.Min(rate, supplies - used), (room - nothing - used * recipe.Yield) / recipe.Yield);
        }
        var stock = a.Stock.ToBuilder();
        stock[(int)made] += nothing + used * recipe.Yield;
        foreach (var supply in recipe.Supplies)
        {
            long left = used;
            foreach (var r in supply)
            {
                long part = Math.Min(left, stock[(int)r]);
                stock[(int)r] -= part;
                left -= part;
            }
        }
        return a with { Stock = stock.ToImmutable() };
    }

    // A station uses the same amount on every tick. What it makes of that is lost when its storage is full.
    private static ActorState Keeping(ActorState a, long ticks)
    {
        var recipe = RecipeOf(a.Kind);
        int supply = (int)recipe.Supplies[0][0];
        long used = Math.Min(a.Stock[supply], UsedPerTick(a) * ticks);
        var stock = a.Stock.SetItem(supply, a.Stock[supply] - used);
        return a with { Stock = recipe.Gives is { } made ? stock.SetItem((int)made, Math.Min(Storage * Tonne, stock[(int)made] + used * recipe.Yield)) : stock };
    }

    // Rifts -----------------------------------------------------------------------------------------------------------

    private int nextActor = 1;

    // Plays a People card on a Rift, whose station becomes an actor. The card settles there, so it counts for the goal.
    internal int Found(int card, ActorKind kind, int x, int y)
    {
        actors.Add(Placement.New(nextActor++, kind, x, y) with { People = 1 });
        Hand = Hand.RemoveAt(card - 1);
        if (PeopleSettled >= goal) FinishedAt ??= settled;
        return actors[^1].Id;
    }

    // The Wanderer stays so many days, and its next cell can be seen so many days before it goes. Cold light holds it for longer,
    // and each time costs as much more as the first. All that changes when it moves.
    public const int WandererDays = 60, WandererSeen = 10, HoldDays = 30, HoldPrice = 20;
    public WandererState? Wanderer { get; private set; }
    // Empty cells that the Wanderer can visit.
    internal ImmutableArray<(int X, int Y)> Haunts { get; set; } = [];
    internal bool WandererFits => Wanderer is not { } w || Find(w.Actor) is { } a && Haunts.Contains((a.X, a.Y)) && Haunts.Contains((w.NextX, w.NextY));
    // Tonnes of cold light for the next time.
    public int HoldCost => HoldPrice * (1 + (Wanderer?.Holds ?? 0));
    // Where the Wanderer goes next, once that can be seen.
    public (int X, int Y)? WandererNext => Wanderer is { } w && w.MovesAt - settled <= WandererSeen * TicksPerDay ? (w.NextX, w.NextY) : null;
    public long WandererLeavesIn => Wanderer is { } w ? w.MovesAt - settled : 0;

    // It appears once, when a Silent Rift gets its first supplies, in an empty cell close to it.
    private void Awake(ActorState wreck)
    {
        if (Wanderer != null || Near(wreck.X, wreck.Y, 0) is not { } first || Near(first.X, first.Y, 1) is not { } next) return;
        actors.Add(Placement.New(nextActor++, ActorKind.Wanderer, first.X, first.Y));
        Wanderer = new(actors[^1].Id, next.X, next.Y, settled + WandererDays * TicksPerDay, 0, 0);
    }

    private void Move()
    {
        var w = Wanderer!;
        Keep(Find(w.Actor)! with { X = w.NextX, Y = w.NextY });
        grounds.Remove(w.Actor);
        // With nowhere else to go it stays.
        var next = Near(w.NextX, w.NextY, w.Moves + 2) ?? (w.NextX, w.NextY);
        Wanderer = w with { NextX = next.X, NextY = next.Y, MovesAt = w.MovesAt + WandererDays * TicksPerDay, Moves = w.Moves + 1, Holds = 0 };
    }

    // One of the four closest empty cells that nobody uses.
    private (int X, int Y)? Near(int x, int y, int number)
    {
        (int X, int Y)[] close = [.. Haunts.Where(c => c != (x, y) && actors.All(a => (a.X, a.Y) != c)).OrderBy(c => double.Hypot(c.X - x, c.Y - y)).ThenBy(c => c.X).ThenBy(c => c.Y).Take(4)];
        return close.Length == 0 ? null : close[new Dice(seed, 0x3A2D, number).Below(close.Length)];
    }

    // Places of the player ----------------------------------------------------------------------------------------------

    // What the player can build in an empty cell, with its price in steel. It works like every other place of its kind.
    public static readonly ImmutableArray<(ActorKind Kind, int Steel)> Plans =
        [(ActorKind.Farm, 60), (ActorKind.CoalMine, 100), (ActorKind.IronMine, 100), (ActorKind.OilWell, 120), (ActorKind.Steelworks, 250)];

    // Why a place stands where it does, or null for kinds that take any land, and what the ground of any place holds.
    public string? ReasonFor(ActorState actor) => Siting.Reason(seed, land, actor.Kind, actor.X, actor.Y);
    public string GroundAt(double x, double y) => Siting.Ground(seed, land, x, y);
    internal string? Lacks(ActorKind kind, int x, int y) => Siting.Lacks(seed, kind, x, y);

    internal void Build(ActorKind kind, int x, int y, int steel)
    {
        Store(Resource.Steel, -steel);
        actors.Add(Placement.New(nextActor++, kind, x, y));
    }

    // Locomotives -----------------------------------------------------------------------------------------------------

    // Tonnes by resource that the engine works turns into a locomotive.
    public static ImmutableArray<(Resource Resource, int Tonnes)> PriceOf(EngineKind kind) => kind switch
    {
        EngineKind.Skyiron => [(Resource.Steel, 30), (Resource.Skyiron, 30)], EngineKind.Ichor => [(Resource.Skyiron, 30), (Resource.Ichor, 20)], _ => []
    };

    public string? WhyNotEngine(EngineKind kind) => PriceOf(kind) is { IsEmpty: true } ? "The engine works builds only better locomotives." :
        actors.Find(a => RecipeOf(a.Kind).Builds) is not { } works ? "There is no engine works on this map." :
        PriceOf(kind).Where(p => works.Stock[(int)p.Resource] < p.Tonnes * Tonne).Select(p => $"The engine works needs {p.Tonnes} t of {p.Resource.Name()} and has {works.Stock[(int)p.Resource] / Tonne} t.").FirstOrDefault();

    internal string? BuildEngine(EngineKind kind)
    {
        if (WhyNotEngine(kind) is { } error) return error;
        var works = actors.Find(a => RecipeOf(a.Kind).Builds)!;
        var stock = works.Stock.ToBuilder();
        foreach (var (resource, tonnes) in PriceOf(kind)) stock[(int)resource] -= tonnes * Tonne;
        Keep(works with { Stock = stock.ToImmutable() });
        SpareEngines = SpareEngines.SetItem((int)kind, SpareEngines[(int)kind] + 1);
        return null;
    }

    // Contracts -------------------------------------------------------------------------------------------------------

    // The tick of a contract depends on nothing but its place in the sequence.
    private long DueAt(long contract)
    {
        var random = new Dice(seed, 0xC0A7, unchecked((int)contract));
        return ContractEvery / 2 + contract * ContractEvery + random.Below(2 * ContractSpread + 1) - ContractSpread;
    }

    private void Offered(long tick)
    {
        while (DueAt(nextContract) <= tick)
        {
            // Nobody else asks while enough contracts wait for an answer. Only the player can change that, so the rest of the time is skipped.
            if (Contracts.Count(c => c.Stage == ContractStage.Offered) >= MostOffered)
            {
                nextContract = Math.Max(nextContract, (tick - ContractEvery / 2 - ContractSpread) / ContractEvery);
                while (DueAt(nextContract) <= tick) nextContract++;
                return;
            }
            var random = new Dice(seed, 0xA5C0, unchecked((int)nextContract));
            var asks = actors.Where(a => RecipeOf(a.Kind).Asks).SelectMany(a => DealsOf(a).Where(d => Endless(d.Takes)).Select(d => (a.Id, d.Takes))).ToArray();
            var (giver, resource) = asks[random.Below(asks.Length)];
            Contracts = Contracts.Add(new(Contracts.IsEmpty ? 1 : Contracts[^1].Id + 1, giver, resource, 60 + 20 * random.Below(4), 0, ContractStage.Offered, DueAt(nextContract)));
            nextContract++;
        }
    }

    internal string? Accept(int id)
    {
        int at = Contracts.ToList().FindIndex(c => c.Id == id);
        if (at < 0) return $"There is no contract {id}.";
        if (Contracts[at].Stage != ContractStage.Offered) return "You have already taken this contract.";
        Contracts = Contracts.SetItem(at, Contracts[at] with { Stage = ContractStage.Taken });
        return null;
    }

    // Every tonne counts for one contract, the oldest first.
    private void Count(int actor, Resource resource, int tonnes)
    {
        for (int i = 0; i < Contracts.Length && tonnes > 0; i++)
        {
            var c = Contracts[i];
            if (c.Stage != ContractStage.Taken || c.Actor != actor || c.Resource != resource) continue;
            int counted = Math.Min(tonnes, c.Amount - c.Delivered);
            tonnes -= counted;
            bool done = c.Delivered + counted == c.Amount;
            Contracts = Contracts.SetItem(i, c with { Delivered = c.Delivered + counted, Stage = done ? ContractStage.Completed : ContractStage.Taken });
            if (done) Offers = Offers.Add(Draw());
        }
    }

    // Trade -----------------------------------------------------------------------------------------------------------

    // Swaps goods with the place, as much as it can pay for. Returns what it took and what it gave.
    internal (int Taken, int Given) Swap(int id, Resource resource, int offered, long tick)
    {
        Settle(tick);
        var actor = Find(id)!;
        var recipe = RecipeOf(actor.Kind);
        if (DealsOf(actor).FirstOrDefault(d => d.Takes == resource) is not { } deal) return (0, 0);
        int times = offered / deal.Pay;
        if (recipe.Keeps > 0) times = Math.Min(times, (int)((StationRoom * Tonne - actor.Stock[(int)resource]) / Tonne));
        else if (deal.Get > 0) times = Math.Min(times, Ready(actor) / deal.Get);
        if (times <= 0) return (0, 0);
        var (taken, given) = (times * deal.Pay, Math.Min(Ready(actor), times * deal.Get));
        var stock = actor.Stock.ToBuilder();
        if (recipe.Gives is { } gives) stock[(int)gives] -= given * Tonne;
        if (Supplies(actor.Kind, resource)) stock[(int)resource] += taken * Tonne;
        actor = actor with { Stock = stock.ToImmutable() };
        Keep(recipe.Grows ? Grow(actor with { Fed = actor.Fed.SetItem((int)resource, actor.Fed[(int)resource] + (long)taken * WorkPercent(actor)) }) : actor);
        Count(id, resource, taken);
        if (actor.Kind == ActorKind.TitanWreck) Awake(actor);
        if (recipe.Roams && resource == Resource.ColdLight) Hold(actor);
        // An empty deposit disappears.
        if (!recipe.Lasts && stock[(int)recipe.Gives!] == 0) actors.RemoveAll(a => a.Id == id);
        return (taken, given);
    }

    // Every time enough cold light has arrived, the Wanderer stays longer.
    private void Hold(ActorState a)
    {
        const int cold = (int)Resource.ColdLight;
        while (a.Stock[cold] >= HoldCost * Tonne)
        {
            a = a with { Stock = a.Stock.SetItem(cold, a.Stock[cold] - HoldCost * Tonne) };
            Wanderer = Wanderer! with { MovesAt = Wanderer.MovesAt + HoldDays * TicksPerDay, Holds = Wanderer.Holds + 1 };
        }
        Keep(a);
    }

    private static bool HasAll(ImmutableArray<long> fed, IEnumerable<Need> needs) => needs.All(n => fed[(int)n.Resource] >= n.Tonnes * 100);

    // Takes a step each time everything for it has arrived. What is left over counts for the next one.
    private ActorState Grow(ActorState a)
    {
        while (HasAll(a.Fed, NeedsOf(a)))
        {
            var fed = a.Fed.ToBuilder();
            foreach (var n in NeedsOf(a)) fed[(int)n.Resource] -= n.Tonnes * 100;
            a = a with { Size = a.Size + 1, Fed = fed.ToImmutable() };
            Hand = Hand.Add(CardKind.People);
        }
        return a;
    }

    // Homestead -------------------------------------------------------------------------------------------------------

    public ActorState? Homestead => actors.Find(a => RecipeOf(a.Kind).Stores);
    // Whole tonnes by resource. All that the player builds is paid from here.
    public ImmutableArray<int> Stored => Homestead is { } s ? [.. s.Stock.Select(parts => (int)(parts / Tonne))] : [.. Resources.Select(_ => 0)];
    // Started tonnes stay, or food that is still growing would be lost with every trade.
    internal void Store(ImmutableArray<int> tonnes) => Keep(Homestead! with { Stock = [.. Homestead!.Stock.Select((parts, r) => parts % Tonne + tonnes[r] * Tonne)] });
    internal void Store(Resource resource, int more) => Store(Stored.SetItem((int)resource, Stored[(int)resource] + more));

    // Cards -----------------------------------------------------------------------------------------------------------

    // How often each card is drawn. People come from cities and never from here.
    private static readonly (CardKind Kind, int Weight)[] Deck =
        [(CardKind.Track, 4), (CardKind.Wagons, 4), (CardKind.Locomotive, 2), (CardKind.Equipment, 2), (CardKind.Faster, 1), (CardKind.Longer, 1)];

    // Three different cards.
    private Offer Draw()
    {
        var random = new Dice(seed, 0xCA4D, OffersMade++);
        var cards = Deck.ToList();
        var drawn = ImmutableArray.CreateBuilder<CardKind>();
        while (drawn.Count < 3)
        {
            int at = 0;
            for (int roll = random.Below(cards.Sum(c => c.Weight)); roll >= cards[at].Weight; at++) roll -= cards[at].Weight;
            drawn.Add(cards[at].Kind);
            cards.RemoveAt(at);
        }
        return new(drawn.ToImmutable());
    }

    // Takes a card from the oldest offer. Cards are numbered from 1.
    internal string? Take(int card)
    {
        if (Offers.IsEmpty) return "There are no cards to choose from. Complete a contract first.";
        if (card < 1 || card > Offers[0].Cards.Length) return $"Choose a card from 1 to {Offers[0].Cards.Length}.";
        Hand = Hand.Add(Offers[0].Cards[card - 1]);
        Offers = Offers.RemoveAt(0);
        return null;
    }

    public static bool GoesOnPlace(CardKind card) => card is CardKind.Equipment or CardKind.People;
    internal string? Holds(int card) => card >= 1 && card <= Hand.Length ? null : $"There is no card {card} in your hand.";

    public string? WhyNotOnDepot(int card) => Holds(card) ?? (GoesOnPlace(Hand[card - 1]) ? "Drop this card on a place." : null);
    public string? WhyNotOnActor(int card, int actor) => Holds(card) ??
        (!GoesOnPlace(Hand[card - 1]) ? "Drop this card on a depot." : Find(actor) is not { } a ? $"There is no actor {actor}." :
            RecipeOf(a.Kind) is { Improves: false } ? "This place makes nothing that could be improved." : null);

    // Wagons come in the kind that the player chooses while playing the card.
    internal string? PlayOnDepot(int card, WagonKind? wagons)
    {
        if (WhyNotOnDepot(card) is { } error) return error;
        var kind = Hand[card - 1];
        if (kind == CardKind.Wagons && wagons == null) return "Choose open, covered, flat or tank wagons.";
        if (kind != CardKind.Wagons && wagons != null) return "Only the card for wagons has a kind.";
        switch (kind)
        {
            case CardKind.Track: SpareTrackMm += TrackCard * 1000L; break;
            case CardKind.Locomotive: SpareEngines = SpareEngines.SetItem((int)EngineKind.Coal, SpareLocomotives + 1); break;
            case CardKind.Wagons: SpareWagons = SpareWagons.SetItem((int)wagons!, SpareWagons[(int)wagons] + WagonCard); break;
            case CardKind.Faster: Faster++; break;
            case CardKind.Longer: Longer++; break;
        }
        Hand = Hand.RemoveAt(card - 1);
        return null;
    }

    internal string? PlayOnActor(int card, int actor)
    {
        if (WhyNotOnActor(card, actor) is { } error) return error;
        var a = Find(actor)!;
        Keep(Hand[card - 1] == CardKind.People ? a with { People = a.People + 1 } : a with { Equipment = a.Equipment + 1 });
        Hand = Hand.RemoveAt(card - 1);
        if (PeopleSettled >= goal) FinishedAt ??= settled;
        return null;
    }
}
