using System.Collections.Immutable;
using Transport.World;

namespace Transport.Simulation;

public enum Resource { Coal, Iron, Steel }
public enum ActorKind { CoalMine, IronMine, Steelworks, City }
public enum CardKind { Track, Locomotive, Wagons, Equipment }

// One run of a recipe turns a tonne of everything it uses into a tonne of what it makes.
public sealed record Recipe(ImmutableArray<Resource> Uses, Resource? Makes, int TonnesPerDay);

// What an actor asks for. It never ends. Once the amount has arrived, the next contract asks for more.
public sealed record Contract(Resource Resource, int Completed, int Delivered)
{
    public int Amount => 40 + 20 * Completed;
}

// Stock is counted in parts of a tonne and listed by resource.
public sealed record ActorState(int Id, ActorKind Kind, int X, int Y, ImmutableArray<long> Stock, int Upgrades, ImmutableArray<Contract> Contracts);

// Three cards of which the player takes one.
public sealed record Offer(ImmutableArray<CardKind> Cards);

// Totals include what is in use. Null means that there is no limit.
public sealed record IndustryState(ImmutableArray<ActorState> Actors, int? TrackMetres, int? Locomotives, int? Wagons,
    ImmutableArray<CardKind> Hand, ImmutableArray<Offer> Offers, int OffersMade, int Delivered, long? FinishedAt);

// Actors, contracts and cards. Knows nothing about track or trains.
public sealed class Industry
{
    public const int TicksPerDay = 60 * GameTime.TicksPerSecond;
    // One percent of a tonne per day is one part per tick, so production is never rounded.
    public const long Tonne = TicksPerDay * 100;
    // An actor stops when it holds this much of what it makes. It takes any amount of what it uses, so a train can
    // always unload.
    public const int Storage = 200;
    // What a mine has made before the player arrives, so that the first train finds something to load.
    public const int StartStock = 60;
    public const int WagonLoad = 20;
    // Track keeps this far from the middle of an actor, and a station serves an actor within reach.
    public const int Footprint = 45, Reach = 120;
    public const int TrackCard = 2000, WagonCard = 2, UpgradePercent = 30;

    // Keeps a damaged save inside 64-bit arithmetic. No game gets near it.
    private const long MostStock = 1_000_000_000;

    private static readonly ImmutableArray<Resource> Resources = [.. Enum.GetValues<Resource>()];

    public static Recipe RecipeOf(ActorKind kind) => kind switch
    {
        ActorKind.CoalMine => new([], Resource.Coal, 20),
        ActorKind.IronMine => new([], Resource.Iron, 20),
        ActorKind.Steelworks => new([Resource.Coal, Resource.Iron], Resource.Steel, 20),
        _ => new([Resource.Steel], null, 40)
    };

    private readonly uint seed;
    private readonly int goal;
    private readonly List<ActorState> actors = [];
    private long settled;

    public ImmutableArray<ActorState> Actors => [.. actors];
    public int? TrackMetres { get; private set; }
    public int? Locomotives { get; private set; }
    public int? Wagons { get; private set; }
    public ImmutableArray<CardKind> Hand { get; private set; } = [];
    public ImmutableArray<Offer> Offers { get; private set; } = [];
    public int OffersMade { get; private set; }
    // Steel that reached cities, in tonnes.
    public int Delivered { get; private set; }
    public long? FinishedAt { get; private set; }

    internal Industry(RailScenario rules, uint seed, Relief land)
    {
        (this.seed, goal) = (seed, rules.SteelGoal);
        (TrackMetres, Locomotives, Wagons) = (rules.StartTrack, rules.StartLocomotives, rules.StartWagons);
        if (rules.Industry) actors.AddRange(Placement.Find(rules, seed, land));
    }

    // Nothing but the goal and the seed is read from the rules, because the state holds the rest.
    internal Industry(RailScenario rules, uint seed, IndustryState state, long tick)
    {
        void Require(bool valid, string part) { if (!valid) throw new InvalidDataException($"The save is damaged. Invalid {part}."); }
        (this.seed, goal, settled) = (seed, rules.SteelGoal, tick);
        Require(!state.Actors.IsDefault && !state.Hand.IsDefault && !state.Offers.IsDefault, "actor or card list");
        Require(rules.Industry || state.Actors.IsEmpty, "actor list");
        foreach (var a in state.Actors)
        {
            Require(a != null && a.Id == actors.Count + 1 && Enum.IsDefined(a.Kind) && !a.Stock.IsDefault && !a.Contracts.IsDefault, $"actor {actors.Count + 1}");
            var recipe = RecipeOf(a!.Kind);
            Require(a.Stock.Length == Resources.Length && a.Upgrades >= 0 && (a.Upgrades == 0 || recipe.Makes != null) &&
                Resources.All(r => a.Stock[(int)r] >= 0 && a.Stock[(int)r] <= (recipe.Makes == r ? Storage : MostStock) * Tonne && (a.Stock[(int)r] == 0 || recipe.Makes == r || recipe.Uses.Contains(r))) &&
                a.Contracts.Length == recipe.Uses.Length &&
                a.Contracts.Zip(recipe.Uses).All(c => c.First != null && c.First.Resource == c.Second && c.First.Completed is >= 0 and < 1_000_000 && c.First.Delivered >= 0 && c.First.Delivered < c.First.Amount),
                $"actor {a.Id}");
            actors.Add(a);
        }
        Require(state.TrackMetres is null or >= 0 && state.Locomotives is null or >= 0 && state.Wagons is null or >= 0, "supply");
        Require(state.Hand.All(Enum.IsDefined) && state.OffersMade >= state.Offers.Length &&
            state.Offers.All(o => o != null && !o.Cards.IsDefault && o.Cards.Length == 3 && o.Cards.All(Enum.IsDefined)), "cards");
        Require(state.Delivered >= 0 && (state.FinishedAt is not { } at || at >= 0 && at <= tick) && (state.FinishedAt != null) == (state.Delivered >= goal && rules.Industry), "goal");
        (TrackMetres, Locomotives, Wagons, Hand, Offers, OffersMade) = (state.TrackMetres, state.Locomotives, state.Wagons, state.Hand, state.Offers, state.OffersMade);
        (Delivered, FinishedAt) = (state.Delivered, state.FinishedAt);
    }

    internal IndustryState Capture() => new(Actors, TrackMetres, Locomotives, Wagons, Hand, Offers, OffersMade, Delivered, FinishedAt);

    public ActorState? Find(int id) => id > 0 && id <= actors.Count ? actors[id - 1] : null;
    public static long PartsPerTick(ActorState actor) => RecipeOf(actor.Kind).TonnesPerDay * (100L + UpgradePercent * actor.Upgrades);

    // The actor that a station at this place serves. Actors stand too far apart for two to be in reach.
    public ActorState? Near(double x, double y) => actors.Find(a => double.Hypot(a.X - x, a.Y - y) <= Reach);

    // Work between deliveries is even, so any number of ticks takes one step and gives the same as single ticks.
    internal void Settle(long tick)
    {
        long ticks = tick - settled;
        settled = tick;
        if (ticks <= 0) return;
        for (int i = 0; i < actors.Count; i++)
        {
            var (a, recipe) = (actors[i], RecipeOf(actors[i].Kind));
            long most = long.MaxValue;
            foreach (var used in recipe.Uses) most = Math.Min(most, a.Stock[(int)used]);
            if (recipe.Makes is { } made) most = Math.Min(most, Storage * Tonne - a.Stock[(int)made]);
            // Compared this way round, because a very long time would not fit into the product.
            long rate = PartsPerTick(a), work = ticks >= most / rate + 1 ? most : rate * ticks;
            if (work == 0) continue;
            var stock = a.Stock.ToBuilder();
            foreach (var used in recipe.Uses) stock[(int)used] -= work;
            if (recipe.Makes is { } output) stock[(int)output] += work;
            actors[i] = a with { Stock = stock.ToImmutable() };
        }
    }

    // Exchanges whole tonnes with a train that stands at the actor. The train gives everything the actor uses and takes
    // what the actor made, if it is wanted elsewhere.
    internal void Serve(int id, int[] cargo, int capacity, Func<Resource, bool> wanted, long tick)
    {
        Settle(tick);
        var actor = actors[id - 1];
        var recipe = RecipeOf(actor.Kind);
        var stock = actor.Stock.ToBuilder();
        var contracts = actor.Contracts.ToBuilder();
        for (int i = 0; i < recipe.Uses.Length; i++)
        {
            int r = (int)recipe.Uses[i], given = cargo[r];
            if (given == 0) continue;
            cargo[r] -= given;
            stock[r] += given * Tonne;
            contracts[i] = Count(contracts[i], given);
            if (actor.Kind == ActorKind.City && recipe.Uses[i] == Resource.Steel)
            {
                Delivered += given;
                if (Delivered >= goal) FinishedAt ??= tick;
            }
        }
        if (recipe.Makes is { } made && wanted(made))
        {
            int taken = (int)Math.Min(stock[(int)made] / Tonne, capacity - cargo.Sum());
            if (taken > 0) { stock[(int)made] -= taken * Tonne; cargo[(int)made] += taken; }
        }
        actors[id - 1] = actor with { Stock = stock.ToImmutable(), Contracts = contracts.ToImmutable() };
    }

    // What exceeds a contract counts for the next one.
    private Contract Count(Contract contract, int tonnes)
    {
        contract = contract with { Delivered = contract.Delivered + tonnes };
        while (contract.Delivered >= contract.Amount)
        {
            contract = contract with { Completed = contract.Completed + 1, Delivered = contract.Delivered - contract.Amount };
            Offers = Offers.Add(Draw());
        }
        return contract;
    }

    // Three different cards in random order.
    private Offer Draw()
    {
        var random = new Dice(seed, 0xCA4D, OffersMade++);
        var cards = Enum.GetValues<CardKind>().ToList();
        var drawn = ImmutableArray.CreateBuilder<CardKind>();
        while (drawn.Count < 3)
        {
            int pick = random.Below(cards.Count);
            drawn.Add(cards[pick]);
            cards.RemoveAt(pick);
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

    private string? Holds(int card) => card >= 1 && card <= Hand.Length ? null : $"There is no card {card} in your hand.";

    public string? WhyNotOnDepot(int card) => Holds(card) ?? (Hand[card - 1] == CardKind.Equipment ? "Drop this card on an actor." : null);
    public string? WhyNotOnActor(int card, int actor) => Holds(card) ??
        (Hand[card - 1] != CardKind.Equipment ? "Drop this card on a depot." : Find(actor) is not { } a ? $"There is no actor {actor}." :
            RecipeOf(a.Kind).Makes == null ? "This actor makes nothing that could be improved." : null);

    internal string? PlayOnDepot(int card)
    {
        if (WhyNotOnDepot(card) is { } error) return error;
        switch (Hand[card - 1])
        {
            case CardKind.Track: TrackMetres += TrackCard; break;
            case CardKind.Locomotive: Locomotives += 1; break;
            case CardKind.Wagons: Wagons += WagonCard; break;
        }
        Hand = Hand.RemoveAt(card - 1);
        return null;
    }

    internal string? PlayOnActor(int card, int actor)
    {
        if (WhyNotOnActor(card, actor) is { } error) return error;
        actors[actor - 1] = actors[actor - 1] with { Upgrades = actors[actor - 1].Upgrades + 1 };
        Hand = Hand.RemoveAt(card - 1);
        return null;
    }
}

// Reproducible random numbers. Every purpose has its own stream, so that one never shifts another.
internal struct Dice(uint seed, int purpose, int number)
{
    private ulong state = ((ulong)seed << 32) ^ ((ulong)(uint)purpose * 0x9E3779B1) ^ ((ulong)(uint)number * 0xD6E8FEB86659FD93);

    public int Below(int limit)
    {
        state += 0x9E3779B97F4A7C15;
        ulong z = state;
        z = (z ^ (z >> 30)) * 0xBF58476D1CE4E5B9;
        z = (z ^ (z >> 27)) * 0x94D049BB133111EB;
        return (int)((z ^ (z >> 31)) % (ulong)limit);
    }
}

// Decides where actors stand when a world is created.
internal static class Placement
{
    // Side of the square that holds all actors, and the least distance between two of them.
    private const int Region = 5000, Spacing = 900;
    private static readonly ActorKind[] Kinds =
        [ActorKind.City, ActorKind.Steelworks, ActorKind.Steelworks, ActorKind.CoalMine, ActorKind.CoalMine, ActorKind.CoalMine, ActorKind.IronMine, ActorKind.IronMine, ActorKind.IronMine];

    // Tries one layout after another until one has flat ground everywhere and a first chain in reach.
    // The square moves away from the origin if mountains cover the land there.
    public static List<ActorState> Find(RailScenario rules, uint seed, Relief land)
    {
        for (int attempt = 0; attempt < 4000; attempt++)
        {
            var random = new Dice(seed, 0xAC70, attempt);
            int away = attempt / 40 * 250, half = Region / 2;
            int cx = away == 0 ? 0 : random.Below(2 * away) - away, cy = away == 0 ? 0 : random.Below(2 * away) - away;
            var places = new List<(int X, int Y)>();
            for (int tries = 0; tries < 200 && places.Count < Kinds.Length; tries++)
            {
                var (x, y) = (cx + random.Below(Region / 10) * 10 - half, cy + random.Below(Region / 10) * 10 - half);
                bool inside = (rules.Width is not { } w || Math.Abs(x) + Industry.Reach <= w / 2) && (rules.Height is not { } h || Math.Abs(y) + Industry.Reach <= h / 2);
                if (inside && places.All(p => double.Hypot(p.X - x, p.Y - y) >= Spacing) && Flat(land, x, y)) places.Add((x, y));
            }
            if (places.Count < Kinds.Length || !Playable(land, places)) continue;
            return [.. places.Select((p, i) => new ActorState(i + 1, Kinds[i], p.X, p.Y, [.. Enum.GetValues<Resource>().Select(r => Industry.RecipeOf(Kinds[i]).Makes == r && Industry.RecipeOf(Kinds[i]).Uses.IsEmpty ? Industry.StartStock * Industry.Tonne : 0)], 0,
                [.. Industry.RecipeOf(Kinds[i]).Uses.Select(r => new Contract(r, 0, 0))]))];
        }
        throw new ArgumentException("There is no room for the actors on this map. Choose another seed or a larger map.");
    }

    private static bool Flat(Relief land, int x, int y)
    {
        if (land.IsFlat) return true;
        for (int i = 0; i < 16; i++)
        {
            double angle = i * Math.PI / 4, far = i < 8 ? Industry.Reach : Industry.Footprint;
            if (land.At(x + Math.Cos(angle) * far, y + Math.Sin(angle) * far) is { Rock: true } or { Height: > 2 }) return false;
        }
        return true;
    }

    // The track of the start is long enough for coal or iron, and nothing high stands between the first actors.
    private static bool Playable(Relief land, List<(int X, int Y)> places)
    {
        bool Near(int a, int b, int limit)
        {
            var (p, q) = (places[a], places[b]);
            double length = double.Hypot(p.X - q.X, p.Y - q.Y);
            if (length > limit) return false;
            for (double at = 0; !land.IsFlat && at < length; at += 25)
                if (land.At(p.X + (q.X - p.X) * at / length, p.Y + (q.Y - p.Y) * at / length) is { Rock: true } or { Height: > 6 }) return false;
            return true;
        }
        bool Any(int works, ActorKind kind, int limit) => Kinds.Index().Any(k => k.Item == kind && Near(works, k.Index, limit));
        return Kinds.Index().Any(k => k.Item == ActorKind.Steelworks && Any(k.Index, ActorKind.CoalMine, 1500) &&
            Any(k.Index, ActorKind.IronMine, 2000) && Any(k.Index, ActorKind.City, 3000));
    }
}
