using System.Collections.Immutable;

namespace Transport.Simulation;

public enum CardKind { DeeperShaft, SecondGood, BiggerStorage, LongerReach, BetterBoilers, BiggerWagons }

// What a card is used on. A card for trains improves all of them.
public enum CardTarget { Place, Storage, Trains }

public sealed record Card(string Title, CardTarget Target, string Text);

// Chosen counts the checkpoints whose card was chosen. Hand holds the cards that wait to be used, the oldest first. Boilers and Wagons
// count used cards for trains. Those for places and storages are counted there.
public sealed record CardState(int Chosen, ImmutableArray<CardKind> Hand, int Boilers, int Wagons)
{
    public static readonly CardState None = new(0, [], 0, 0);
}

// Every checkpoint of the city gives one card out of three. Cards wait as long as the player likes, and what they do adds up and stays.
public sealed partial class Railway
{
    // What each card adds: tonnes a day, tonnes of every good, metres, percent of power and tonnes.
    public const int DeeperRate = 100, BiggerHolds = 1000, FartherRange = 400, BoilerPercent = 10, WagonExtra = 2;
    public const int CardsOffered = 3;

    public static readonly ImmutableArray<CardKind> CardKinds = [.. Enum.GetValues<CardKind>()];
    private static readonly ImmutableArray<Card> AllCards =
    [
        new("Deeper shaft", CardTarget.Place, $"A mine, farm, sawmill or quarry can grow by {DeeperRate} t a day more"),
        new("Second good", CardTarget.Place, "A mine, farm, sawmill or quarry makes another good too"),
        new("Bigger storage", CardTarget.Storage, $"A storage holds {BiggerHolds:N0} t more of every good"),
        new("Longer reach", CardTarget.Storage, $"The city takes goods from a storage {FartherRange} m farther away"),
        new("Better boilers", CardTarget.Trains, $"All locomotives get {BoilerPercent}% more power"),
        new("Bigger wagons", CardTarget.Trains, $"All wagons hold {WagonExtra} t more")
    ];
    public static Card CardOf(CardKind kind) => AllCards[(int)kind];

    public CardState Cards { get; private set; } = CardState.None;
    // Checkpoints whose card was not chosen yet. The oldest comes first.
    public int CardsToChoose => (Industry.City?.Stage ?? 0) - Cards.Chosen;
    // The cards to choose from now, or none.
    public ImmutableArray<CardKind> Offer => CardsToChoose > 0 ? Offered(Cards.Chosen + 1) : [];

    // They follow from the seed and the number of the checkpoint, so nothing the player does changes them.
    private ImmutableArray<CardKind> Offered(int checkpoint)
    {
        var random = new Dice(seed, 0xCA2D, checkpoint);
        var left = CardKinds.ToList();
        var offer = ImmutableArray.CreateBuilder<CardKind>();
        while (offer.Count < CardsOffered)
        {
            int at = random.Below(left.Count);
            offer.Add(left[at]);
            left.RemoveAt(at);
        }
        return offer.ToImmutable();
    }

    public string? ChooseCard(CardKind kind)
    {
        if (CardsToChoose <= 0) return "There is no card to choose. The city gives one at every checkpoint.";
        if (!Offer.Contains(kind)) return $"This card is not offered. Choose {string.Join(", ", Offer.Select(k => k.Word()))}.";
        Cards = Cards with { Chosen = Cards.Chosen + 1, Hand = Cards.Hand.Add(kind) };
        return null;
    }

    // Why a card cannot be used, or null. Target is the number of a place or of a freight yard and counts only for cards that need one.
    public string? WhyNotCard(CardKind kind, int? target)
    {
        var card = CardOf(kind);
        if (!Cards.Hand.Contains(kind)) return $"You do not have the card {card.Title}.";
        switch (card.Target)
        {
            case CardTarget.Place:
                if (target is not { } id || Industry.Find(id) is not { } place) return "Choose a mine, a farm, a sawmill or a quarry.";
                if (Industry.RecipeOf(place.Kind) is not { Raw: true }) return "This card works only on a mine, a farm, a sawmill or a quarry.";
                return kind == CardKind.SecondGood && place.Second ? "This place makes a second good already." : null;
            case CardTarget.Storage:
                if (target is not { } number || YardWith(number) is not { } yard) return "Choose a storage.";
                return PlaceOf(yard) != null ? "This freight yard only serves a place. The card needs a storage." : null;
            default: return null;
        }
    }

    public string? UseCard(CardKind kind, int? target)
    {
        if (WhyNotCard(kind, target) is { } error) return error;
        switch (kind)
        {
            case CardKind.DeeperShaft or CardKind.SecondGood: Industry.Improve(target!.Value, kind); break;
            case CardKind.BiggerStorage: Improve(y => y with { Bigger = y.Bigger + 1 }); break;
            case CardKind.LongerReach: Improve(y => y with { Farther = y.Farther + 1 }); break;
            // Speeds of all engines change.
            case CardKind.BetterBoilers: Cards = Cards with { Boilers = Cards.Boilers + 1 }; speeds.Clear(); break;
            case CardKind.BiggerWagons: Cards = Cards with { Wagons = Cards.Wagons + 1 }; break;
        }
        Cards = Cards with { Hand = Cards.Hand.Remove(kind) };
        return null;

        void Improve(Func<Yard, Yard> better) => Yards = [.. Yards.Select(y => y.Id == target ? better(y) : y)];
    }

    // Tonnes that a wagon holds.
    public int WagonLoad => Industry.WagonLoad + WagonExtra * Cards.Wagons;
}
