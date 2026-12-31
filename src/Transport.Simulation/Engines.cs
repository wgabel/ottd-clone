using System.Collections.Immutable;
using Transport.World;

namespace Transport.Simulation;

public enum EngineKind { OldSteam, Steam, HeavySteam }

// Weight in tonnes, power in kilowatts, pull in kilonewtons and drag in newtons at 1 m/s. Tenths of energy that it uses in a day, its price
// in energy and the people that the city must have had. Wagons is what it pulls well on level land and no limit.
public sealed record Engine(string Title, int Wagons, int Tonnes, int Power, int Pull, int Drag, int UseTenths, int Price, int People);

// What locomotives are and how fast they pull.
public sealed partial class Railway
{
    public static readonly ImmutableArray<EngineKind> EngineKinds = [.. Enum.GetValues<EngineKind>()];
    private static readonly ImmutableArray<Engine> Engines =
    [
        new("Old steam engine", 3, 45, 150, 100, 60, 12, 40, 0),
        new("Steam engine", 5, 60, 260, 130, 50, 18, 120, 1000),
        new("Heavy steam engine", 8, 100, 500, 200, 70, 30, 250, 5000)
    ];
    public static Engine EngineOf(EngineKind kind) => Engines[(int)kind];
    // Kilowatts with the cards that were used.
    public int PowerOf(EngineKind kind) => EngineOf(kind).Power * (100 + BoilerPercent * Cards.Boilers) / 100;

    // Tonnes of an empty wagon.
    public const int WagonWeight = 8;
    // Rolling resistance in kilograms for each tonne. How much faster than on level land a train runs downhill at most, in percent.
    private const int Rolling = 10, Downhill = 50;
    // A train that is too heavy for a slope still moves at 1 m/s. Trains without energy go at a share of their speed.
    private const long CrawlUm = 1_000_000 / GameTime.TicksPerSecond;
    private const int WithoutEnergy = 4;
    // Slopes are counted in steps of a twentieth of a percent.
    private const int SlopeSteps = 20;

    // Two trains must not pass through each other within one tick.
    private long FastestUm => Math.Min(Rules.SpeedUm, (Rules.VehicleLength * 1_000_000L - 1) / 2);

    // Whether the city has ever been large enough for an engine. Without a city all of them can be used.
    public bool Unlocked(EngineKind kind) => Industry.City is not { } city || city.Top >= EngineOf(kind).People * 1000L;

    private static int WeightOf(Train t) => (t.Engine is { } e ? EngineOf(e).Tonnes : 0) + t.Wagons * WagonWeight + t.Cargo.Sum();

    // Top speed of a train where it is now.
    private long TopOf(Train t)
    {
        long top = SpeedUm(t.Engine!.Value, WeightOf(t), SlopeOf(RiseMm(t), LengthOf(t) / Um));
        return Crawling ? Math.Max(1, top / WithoutEnergy) : top;
    }

    private static int SlopeOf(long riseMm, long lengthMm) => lengthMm == 0 ? 0 : (int)Math.Clamp((riseMm * 100 * SlopeSteps * 2 + Math.Sign(riseMm) * lengthMm) / (2 * lengthMm), -100 * SlopeSteps, 100 * SlopeSteps);

    // The answers for each engine, weight and slope. They never change.
    private readonly Dictionary<(EngineKind, int, int), long> speeds = [];

    // Micrometres a tick at which the pull equals rolling resistance, the slope and the drag of the air.
    private long SpeedUm(EngineKind kind, int tonnes, int slope)
    {
        if (speeds.TryGetValue((kind, tonnes, slope), out long known)) return known;
        long speed = Math.Min(FastestUm, Balance(EngineOf(kind) with { Power = PowerOf(kind) }, tonnes, slope, Rules.SlopeWeight));
        if (slope < 0) speed = Math.Min(speed, SpeedUm(kind, tonnes, 0) * (100 + Downhill) / 100);
        if (speeds.Count > 50_000) speeds.Clear();
        return speeds[(kind, tonnes, slope)] = speed;
    }

    private static long Balance(Engine engine, int tonnes, int slope, int weight)
    {
        // Newtons. The slope gives as many kilograms for each tonne as it has tenths of a percent, or the share of that
        // which trains feel in this world.
        double steady = tonnes * 9.81 * (Rolling + slope * 10.0 / SlopeSteps * weight / 100), low = 0, high = 200;
        // Only basic arithmetic, so every machine gets the same.
        for (int i = 0; i < 40; i++)
        {
            double speed = (low + high) / 2;
            if (Math.Min(engine.Pull * 1000.0, engine.Power * 1000.0 / speed) > steady + engine.Drag * speed * speed) low = speed; else high = speed;
        }
        return Math.Max(CrawlUm, (long)(low * CrawlUm));
    }

    // Speed of an engine with so many wagons, all full or all empty, on a slope in percent.
    public long SpeedUm(EngineKind kind, int wagons, bool full, double slope) =>
        SpeedUm(kind, EngineOf(kind).Tonnes + wagons * (WagonWeight + (full ? WagonLoad : 0)), (int)Math.Round(slope * SlopeSteps));

    // Speed on new track of the best engine that the player can buy, with as many full wagons as it pulls well.
    // The slope is measured over its length.
    private long FullTrainUm(IEnumerable<RailTrack> tracks) => EngineKinds.Last(Unlocked) is var best && EngineOf(best).Wagons is var wagons
        ? SpeedUm(best, wagons, true, tracks.Select(t => t.SteepestFor((wagons + 1) * Rules.VehicleLength * 1000L)).DefaultIfEmpty().Max()) : 0;
    public long FullTrainUm(Proposal p) => FullTrainUm(p.Path == null ? [] : [p.Laid]);
    // The slowest of several tracks.
    public long FullTrainUm(Plan plan) => FullTrainUm(plan.Parts.Select(p => p.Laid));
}
