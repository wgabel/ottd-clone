using System.Collections.Immutable;
using Transport.World;

namespace Transport.Simulation;

// Energy, storages and what the player starts with.
//
// A freight yard on the ground of a place only loads and unloads there. Every other one, also on the ground of the city, is a storage
// and holds goods of the player. The fuel in all storages together is the energy that pays for everything.
public sealed partial class Railway
{
    // Parts of one unit of energy, which is a tonne of coal.
    private const long Unit = Industry.Tonne;
    public const int StoragePrice = 200, StorageHolds = 1000;
    // Metres from the middle of the city within which it takes goods out of storages. It grows when the city becomes a town and an industrial town.
    public int StorageRange => City.Stages[Industry.City?.Stage ?? 0].Reach;
    // Tenths of energy that a kilometre of track uses in a day.
    public const int TrackTenths = 2;
    // Track may lie this far from the land for nothing. Every further metre makes it count as so many percent more track.
    private const long FreeDiggingMm = 1000;
    private const int DiggingPercent = 50;
    // Moved earth counts as track too. A kilometre of it is so many cubic metres.
    public const int EarthPerKilometre = 20_000;

    // Energy in a tonne of a resource, in percent of a tonne of coal. Trains and prices use coal first.
    private static readonly ImmutableArray<(Resource Resource, int Percent)> Fuels = [(Resource.Coal, 100), (Resource.Lumber, 50)];
    public static int EnergyPercent(Resource resource) => Fuels.FirstOrDefault(f => f.Resource == resource).Percent;

    // The place where a yard loads and unloads, or null for a storage.
    public ActorState? PlaceOf(Yard yard) => Industry.At(yard.X, yard.Y) is { Kind: not ActorKind.City } place ? place : null;
    public IEnumerable<Yard> Storages => Yards.Where(y => PlaceOf(y) == null);

    // Whether the city takes goods from a storage.
    public bool InRange(Yard yard) => Industry.CityPlace is { } city && double.Hypot(yard.X - city.X, yard.Y - city.Y) <= ReachOf(yard);
    // Cards add to the reach of the city.
    public int ReachOf(Yard yard) => StorageRange + FartherRange * yard.Farther;

    // Whole tonnes at a yard. On the ground of a place this is what lies there.
    public ImmutableArray<int> GoodsAt(Yard yard) => [.. (PlaceOf(yard)?.Stock ?? yard.Stock).Select(parts => (int)(parts / Industry.Tonne))];

    // Energy ----------------------------------------------------------------------------------------------------------

    private long EnergyParts => Storages.Sum(EnergyIn);
    private static long EnergyIn(Yard yard) => Fuels.Sum(f => yard.Stock[(int)f.Resource] * f.Percent / 100);
    public decimal Energy => EnergyParts / (decimal)Unit;
    // Trains crawl because there is no energy.
    public bool Crawling { get; private set; }

    // Energy that all trains and all track use in a day. Trains use it while they are under way, also when they wait.
    public decimal TrainsUse => trains.Where(t => t.Mode == TrainMode.Running).Sum(t => t.Engine is { } e ? EngineOf(e).UseTenths : 0) / 10m;
    public decimal TrackUse => TrackUseOf(trackWorth + EarthMm);
    // Of so much track, in millimetres.
    public static decimal TrackUseOf(long millimetres) => millimetres * TrackTenths / 10_000_000m;
    // Energy that trains brought to storages today and on the last whole day.
    private long brought, broughtBefore;
    public decimal BroughtLastDay => broughtBefore / (decimal)Unit;

    // Takes energy from the storages, the oldest first. Takes all there is if that is too little.
    private void Use(long parts)
    {
        foreach (var (fuel, percent) in Fuels)
            foreach (var yard in Yards)
            {
                if (parts <= 0) return;
                long have = yard.Stock[(int)fuel];
                if (have == 0 || PlaceOf(yard) != null) continue;
                long taken = Math.Min(have, (parts * 100 + percent - 1) / percent);
                parts -= taken * percent / 100;
                Keep(yard.Id, fuel, have - taken);
            }
    }

    private void Keep(int yard, Resource resource, long parts) =>
        Yards = [.. Yards.Select(y => y.Id == yard ? y with { Stock = y.Stock.SetItem((int)resource, parts) } : y)];

    private string? TooDear(int price) => Rules.Industry && EnergyParts < price * Unit ? $"This costs {price} energy and you have {decimal.Floor(Energy)}." : null;
    private void Pay(int price) { if (Rules.Industry) Use(price * Unit); }

    // Energy comes back as coal, first where there is room. The rest lies on top in the first storage, so nothing is lost.
    private void Refund(int price)
    {
        if (!Rules.Industry) return;
        long left = price * Unit;
        foreach (var yard in Storages.ToArray())
        {
            long have = yard.Stock[(int)Resource.Coal], put = Math.Clamp(yard.Capacity * Industry.Tonne - have, 0, left);
            left -= put;
            Keep(yard.Id, Resource.Coal, have + put);
        }
        if (left > 0 && Storages.FirstOrDefault() is { } first) Keep(first.Id, Resource.Coal, first.Stock[(int)Resource.Coal] + left);
    }

    // What the track is worth in millimetres of level track. It follows from the track and the land below it.
    private long trackWorth;
    private long EarthMm => moved * CornerArea / (EarthPerKilometre / 1000);

    // Track says how much energy it will use. Refused track has no earthworks.
    private Proposal Weigh(Proposal p) => p.Path is null || p.Error != null ? p : p with { EarthworksMm = EarthworksMm(new(p.Path, p.Start, p.End, p.StartHeightMm, p.EndHeightMm)) };
    private Plan Weigh(Plan plan) => plan.Error != null ? plan : plan with { Parts = [.. plan.Parts.Select(Weigh)] };

    // Time ------------------------------------------------------------------------------------------------------------

    // One second of everything that is no train. Places work first, then energy is used, and last the city takes its goods.
    private void Live()
    {
        if (!Rules.Industry) return;
        Industry.Work();
        Use((trains.Where(t => t.Mode == TrainMode.Running && t.Engine != null).Sum(t => (long)EngineOf(t.Engine!.Value).UseTenths) * (Unit / 10) +
            (long)((Int128)(trackWorth + EarthMm) * TrackTenths * (Unit / 10) / 1_000_000)) / Industry.StepsPerDay);
        Feed();
        Crawling = EnergyParts == 0;
        if (now % Industry.TicksPerDay == 0) (brought, broughtBefore) = (0, brought);
    }

    // The city takes each thing from the storage in reach that has the most of it.
    private void Feed()
    {
        var city = Industry.City!;
        long need = City.NeedPerDay(city) / Industry.StepsPerDay;
        int[] near = [.. Storages.Where(InRange).Select(y => y.Id)];
        var got = new long[Industry.Resources.Length];
        foreach (var (resource, percent) in City.Stages[city.Stage].Needs)
        {
            long want = need * percent / 100, left = want;
            foreach (var yard in near.Select(id => YardWith(id)!).OrderByDescending(y => y.Stock[(int)resource]).ThenBy(y => y.Id).ToArray())
            {
                long taken = Math.Min(left, yard.Stock[(int)resource]);
                if (taken == 0) break;
                left -= taken;
                Keep(yard.Id, resource, yard.Stock[(int)resource] - taken);
            }
            got[(int)resource] = (want - left) * City.Whole / want;
        }
        Industry.City = City.Live(city, got);
    }

    // Trains ----------------------------------------------------------------------------------------------------------

    // First the train unloads what fits and then it loads. What does not fit stays on the train.
    private void Trade(Train t, Stop stop)
    {
        var yard = YardWith(stop.Yard)!;
        var place = PlaceOf(yard);
        foreach (var r in stop.Unload)
        {
            int room = place != null ? Industry.Room(Industry.Find(place.Id)!, r) : (int)Math.Max(0, (yard.Capacity * Industry.Tonne - YardWith(yard.Id)!.Stock[(int)r]) / Industry.Tonne);
            int put = Math.Min(t.Cargo[(int)r], room);
            if (put == 0) continue;
            t.Cargo[(int)r] -= put;
            if (place == null) brought += put * Industry.Tonne * EnergyPercent(r) / 100;
            Move(r, put);
        }
        foreach (var r in stop.Load)
        {
            int ready = place != null ? Industry.Ready(Industry.Find(place.Id)!, r) : (int)(YardWith(yard.Id)!.Stock[(int)r] / Industry.Tonne);
            int taken = Math.Min(Room(t, r), ready);
            if (taken == 0) continue;
            t.Cargo[(int)r] += taken;
            Move(r, -taken);
        }

        void Move(Resource r, int tonnes)
        {
            if (place != null) Industry.Move(place.Id, r, tonnes);
            else Keep(yard.Id, r, YardWith(yard.Id)!.Stock[(int)r] + tonnes * Industry.Tonne);
        }
    }

    // For testing only. TODO: remove before the final game, together with "debug goods" in Session.cs and CommandHelp.cs and the button in TopBar.cs.
    public const int TestGoods = 100;

    public string? AddTestGoods()
    {
        if (!Rules.Industry) return "Only the complete game has goods. Create a world with --game.";
        if (Storages.FirstOrDefault() is not { } first) return "Build a storage first.";
        foreach (var r in Industry.Resources)
            Keep(first.Id, r, Math.Max(first.Stock[(int)r], Math.Min(first.Capacity * Industry.Tonne, first.Stock[(int)r] + TestGoods * Industry.Tonne)));
        return null;
    }

    // Start -----------------------------------------------------------------------------------------------------------

    // Metres of the old track before and after the first storage, and how far beside the middle of the city it runs.
    private const int TrackBefore = 100, TrackAfter = 200, TrackBeside = 75;
    private const int StartWagons = 3;

    // The places, the city first, and the old track that passes it with a storage and a train.
    private void LayStart(uint seed)
    {
        // Runs until something fits or no layout is left, which is an error of its own.
        foreach (var layout in Layout.All(Rules, seed, Land))
        {
            if (layout.Finish() is not var (cells, places)) continue;
            Land = layout.Land;
            Industry.Place(places, Land);
            var (home, next) = (places[0], places[1]);
            // The track leads to the closest coal mine. If the land does not allow that, directions close to it come first.
            double towards = Math.Atan2(next.Y - home.Y, next.X - home.X);
            for (int turn = 0; turn < 36; turn++)
            {
                double angle = towards + (turn % 2 == 0 ? turn : -turn - 1) / 2 * Math.PI / 18;
                if (!OldTrack(home, angle, TrackBeside) && !OldTrack(home, angle, -TrackBeside)) continue;
                Keep(Yards[0].Id, Resource.Coal, Rules.StartEnergy * Unit);
                CreateTrain(1);
                trains[0].Engine = EngineKind.OldSteam;
                trains[0].Cars[(int)Resource.Coal] = StartWagons;
                Cells = cells;
                return;
            }
        }
    }

    private void Forget()
    {
        (Yards, nextYard, Depots, nextDepot) = ([], 1, [], 1);
        Change([], []);
    }

    // A straight line past the city with a storage there and a depot at each end, where trains turn round. Changes nothing if
    // the land does not allow it.
    private bool OldTrack(ActorState home, double angle, int side)
    {
        BuildPoint On(double along, int off) => new((int)Math.Round(home.X + along * Math.Cos(angle) - off * Math.Sin(angle)), (int)Math.Round(home.Y + along * Math.Sin(angle) + off * Math.Cos(angle)));
        var (from, to) = (On(-TrackBefore, side), On(TrackAfter, side));
        if (!Inside(from.X, from.Y) || !Inside(to.X, to.Y)) return false;
        var whole = RailCurve.Straight(from.X, from.Y, to.X, to.Y)!;
        // Two tracks, so that the slope after the city does not tilt the yard.
        long[] cuts = [0, 2000 * TrackBefore, whole.LengthMm];
        long[] heights = [.. cuts.Select(mm => whole.PointAt(mm)).Select(p => Land.HeightMm(p.X, p.Y))];
        var tracks = new RailTrack[cuts.Length - 1];
        for (int i = 0; i < tracks.Length; i++)
            tracks[i] = new(whole.Part(cuts[i], cuts[i + 1]), i == 0 ? null : new(i - 1, cuts[i] - cuts[i - 1]), null, heights[i], heights[i + 1]);
        if (tracks.Any(t => Terrain(t, out _, out _) != null)) return false;
        Change([.. tracks], []);
        // The goods lie between the track and the city.
        int goods = side - Math.Sign(side) * 10;
        if (Serves(On(0, goods)) && AddDepot(from) == null && AddDepot(to) == null) return true;
        Forget();
        return false;

        bool Serves(BuildPoint at)
        {
            if (PreviewYard(at, free: true) is not { Error: null, Served.IsEmpty: false, Place: null, Yard: { } yard } || !InRange(yard)) return false;
            (Yards, nextYard) = (Yards.Add(yard), nextYard + 1);
            Change(Tracks, Signals);
            return true;
        }
    }
}
