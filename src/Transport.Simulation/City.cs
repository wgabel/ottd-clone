using System.Collections.Immutable;

namespace Transport.Simulation;

// How the city lives. Pure rules, which the railway applies once a second with goods from the storages in reach.
public static class City
{
    public const long Whole = 1_000_000_000;
    // Percent a day. The city grows if it gets more than Enough percent of its needs, fastest with all of them, and otherwise shrinks.
    // It passes a checkpoint only if it gets Passing percent of every single thing.
    private const int Growing = 5, Shrinking = 3, Enough = 70;
    public const int Passing = 80;
    // Days over which supplies are averaged.
    public const int Days = 5;
    // The city cannot grow beyond this yet.
    public const int MostPeople = 20_000;

    // One new good at a time.
    private static readonly ImmutableArray<(Resource, int)> OnlyFood = [(Resource.Food, 100)], AndLumber = [(Resource.Food, 80), (Resource.Lumber, 20)],
        AndBricks = [(Resource.Food, 60), (Resource.Lumber, 20), (Resource.Bricks, 20)], AndSteel = [(Resource.Food, 45), (Resource.Lumber, 15), (Resource.Bricks, 15), (Resource.Steel, 25)];

    public static readonly ImmutableArray<CityStage> Stages =
    [
        new(200, "Village", 800, OnlyFood),
        new(300, "Village", 800, OnlyFood),
        new(450, "Village", 800, AndLumber),
        new(700, "Village", 800, AndLumber),
        new(1000, "Town", 1000, AndBricks),
        new(1500, "Town", 1000, AndBricks),
        new(2200, "Town", 1000, AndBricks),
        new(3300, "Town", 1000, AndBricks),
        new(5000, "Industrial town", 1400, AndSteel),
        new(7000, "Industrial town", 1400, AndSteel),
        new(10_000, "Industrial town", 1400, AndSteel),
        new(14_000, "Industrial town", 1400, AndSteel),
        new(MostPeople, "Industrial town", 1400, AndSteel)
    ];
    // The first entry is the start and no checkpoint.
    public static int Checkpoints => Stages.Length - 1;

    // People in a full field, see CityFields.cs. The last field that the city has begun fills while it grows.
    public const int InField = 200;
    public static int FieldsOf(CityState city) => (int)((city.People + InField * 1000L - 1) / (InField * 1000L));
    // Fields that the city has at its next checkpoint, or at its largest size.
    public static int FieldsNext(CityState city) => (NextPeople(city) + InField - 1) / InField;

    // Tonnes of all goods together that so many people need in a day. Between two entries it follows a straight line.
    private static readonly (int People, int Tonnes)[] Needs = [(200, 15), (1000, 50), (5000, 200), (MostPeople, 500)];

    // Parts a day of everything together.
    public static long NeedPerDay(CityState city)
    {
        int i = 0;
        while (i < Needs.Length - 2 && city.People > Needs[i + 1].People * 1000L) i++;
        var (a, b) = (Needs[i], Needs[i + 1]);
        long people = city.People - a.People * 1000L, span = (b.People - a.People) * 1000L;
        return a.Tonnes * Industry.Tonne + (b.Tonnes - a.Tonnes) * Industry.Tonne / 1000 * people / (span / 1000);
    }

    public static decimal TonnesPerDay(CityState city, int percent) => NeedPerDay(city) * percent / 100 / (decimal)Industry.Tonne;
    public static double CoverOf(CityState city, Resource resource) => city.Cover[(int)resource] / (double)Whole;

    // How much of all needs the city gets, and how many percent its people change in a day.
    public static double Supplied(CityState city) => Got(city) / (double)Whole;
    private static long Got(CityState city) => Stages[city.Stage].Needs.Sum(n => city.Cover[(int)n.Resource] * n.Percent / 100);
    // At its last checkpoint a city does not shrink any more.
    public static double ChangePerDay(CityState city) => Pace(city) is var pace && pace < 0 && city.People <= Stages[city.Stage].People * 1000L ? 0 : pace * 100 / (double)Whole;
    // In parts of Whole.
    private static long Pace(CityState city)
    {
        const long enough = Whole / 100 * Enough;
        long got = Got(city);
        return got >= enough ? (got - enough) * Growing / (100 - Enough) : -((enough - got) * Shrinking / Enough);
    }

    // How many kinds of city it has been, from 1 for a village. Several checkpoints share a level.
    public static int Level(CityState city) => Stages.Take(city.Stage + 1).Select(s => s.Title).Distinct().Count();
    // People at the next checkpoint, or the most there can be after the last one.
    public static int NextPeople(CityState city) => city.Stage + 1 < Stages.Length ? Stages[city.Stage + 1].People : MostPeople;
    // How far the city has come from its last checkpoint to there, from 0 to 1. It is 1 after the last one.
    public static double Progress(CityState city)
    {
        long from = Stages[city.Stage].People * 1000L, to = NextPeople(city) * 1000L;
        return to == from ? 1 : Math.Clamp((city.People - from) / (double)(to - from), 0, 1);
    }

    // What the next checkpoint waits for.
    public static ImmutableArray<Resource> Blocking(CityState city) => [.. Stages[city.Stage].Needs.Where(n => city.Cover[(int)n.Resource] < Whole / 100 * Passing).Select(n => n.Resource)];

    // One second. Got says how much of its need for each resource arrived, in parts of Whole.
    internal static CityState Live(CityState city, IReadOnlyList<long> got)
    {
        city = city with { Cover = [.. city.Cover.Select((c, r) => c + (got[r] - c) / (Days * Industry.StepsPerDay))] };
        long people = city.People + (long)((Int128)city.People * Pace(city) / (Whole * Industry.StepsPerDay));
        int stage = city.Stage;
        if (stage + 1 < Stages.Length && people >= Stages[stage + 1].People * 1000L)
        {
            if (Blocking(city).IsEmpty) stage++;
            else people = Stages[stage + 1].People * 1000L - 1;
        }
        people = Math.Clamp(people, Stages[stage].People * 1000L, MostPeople * 1000L);
        return city with { People = people, Top = Math.Max(city.Top, people), Stage = stage };
    }
}
