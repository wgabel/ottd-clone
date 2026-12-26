using System.Collections.Immutable;
using Transport.World;

namespace Transport.Simulation;

// What building costs and where the steel comes from, coal for locomotives and what the player starts with.
public sealed partial class Railway
{
    // One tonne of steel makes this much track.
    public const long TrackPerSteel = 100_000;
    // Track may lie this far from the natural land for nothing. Every further metre adds so many percent to its price.
    private const long FreeDiggingMm = 1000;
    private const int DiggingPercent = 50;
    public const int WagonSteel = 5, LocomotiveSteel = 20;
    // How far a locomotive runs on a tonne of coal and with a full tank, in micrometres.
    private const long TonneRange = KilometresPerTonne * 1_000_000_000L;
    public const int TankTonnes = 5, KilometresPerTonne = 3;
    private const long FullTank = TankTonnes * TonneRange;

    // Two trains must not pass through each other within one tick, however many cards make them faster.
    public long TopSpeedUm => Math.Min(Rules.SpeedUm * (100 + (long)Industry.FasterPercent * Industry.Faster) / 100, (Rules.VehicleLength * 1_000_000L - 1) / 2);
    public int WagonLimit => Rules.WagonLimit is { } most ? (int)Math.Min(MaxWagons, (long)most + Industry.Longer) : MaxWagons;

    // The actor that trades at a station. Deposits disappear, so this can change.
    public ActorState? ActorAt(Station station) => PoseAt(station.At) is var p ? Industry.Near(p.X, p.Y) : null;
    private ActorState? OwnFarmAt(Station station) => ActorAt(station) is { Kind: ActorKind.OwnFarm } farm ? farm : null;

    // The player's goods at a station. What the player's own farm has made lies there too.
    public ImmutableArray<int> GoodsAt(Station station)
    {
        if (OwnFarmAt(station) is not { } farm) return station.Stock;
        int food = (int)Industry.RecipeOf(farm.Kind).Gives!;
        return station.Stock.SetItem(food, station.Stock[food] + Industry.Ready(farm));
    }

    // Stations that track leads to from any of these tracks, in the order of their numbers. Direction and signals do not matter.
    private Station[] StationsFrom(IEnumerable<int> tracks)
    {
        var beside = new List<int>[Tracks.Length];
        for (int i = 0; i < beside.Length; i++) beside[i] = [];
        for (int i = 0; i < Tracks.Length; i++)
            foreach (var joint in new[] { Tracks[i].Start, Tracks[i].End })
                if (joint is { } at) { beside[i].Add(at.Track); beside[at.Track].Add(i); }
        var seen = new HashSet<int>(tracks);
        var next = new Queue<int>(seen);
        while (next.TryDequeue(out int track))
            foreach (int other in beside[track]) if (seen.Add(other)) next.Enqueue(other);
        return [.. Stations.Where(s => seen.Contains(s.At.Track))];
    }

    // Steel at all stations that are connected to a track.
    public int SteelFrom(int track) => StationsFrom([track]).Sum(s => s.Stock[(int)Resource.Steel]);

    private void TakeSteel(Station[] stations, int tonnes)
    {
        foreach (var s in stations)
        {
            int taken = Math.Min(tonnes, s.Stock[(int)Resource.Steel]);
            if (taken == 0) continue;
            Stations = Stations.Replace(s, s with { Stock = s.Stock.SetItem((int)Resource.Steel, s.Stock[(int)Resource.Steel] - taken) });
            tonnes -= taken;
        }
    }

    private static string TooDear(int steel, int have) => $"Needs {steel} t of steel. Connected stations have {have} t";

    // Track -----------------------------------------------------------------------------------------------------------

    // The tracks that a new one joins.
    private static IEnumerable<int> Joined(Proposal p) => new[] { p.Start, p.End }.OfType<TrackPoint>().Select(j => j.Track);

    // Adds the price to a proposal and refuses it if steel is missing. Spare track is used first.
    private Proposal Price(Proposal p)
    {
        if (!Rules.Industry || p.Path is null) return p;
        p = p with { EarthworksMm = p.Error == null ? Digging(p) : 0 };
        var (steel, have) = Cost(p.Path.LengthMm + p.EarthworksMm, StationsFrom(Joined(p)));
        return p with { Steel = steel, SteelAtHand = have, Error = p.Error ?? (steel > have ? TooDear(steel, have) : null) };
    }

    // Refused track shows the price of its length alone.
    private long Digging(Proposal p) => EarthworksMm(new(p.Path!, p.Start, p.End, p.StartHeightMm, p.EndHeightMm));

    // The same for tracks that are bought together. Stations count if any of the tracks is connected to them.
    private Plan Price(Plan plan, IEnumerable<int> followed)
    {
        if (!Rules.Industry || plan.Parts.IsEmpty) return plan;
        plan = plan with { Followed = [.. followed] };
        if (plan.Error == null) plan = plan with { Parts = [.. plan.Parts.Select(p => p with { EarthworksMm = Digging(p) })] };
        var (steel, have) = Cost(plan.LengthMm + plan.EarthworksMm, StationsFor(plan));
        return plan with { Steel = steel, SteelAtHand = have, Error = plan.Error ?? (steel > have ? TooDear(steel, have) : null) };
    }

    // Later pieces of a plan join earlier ones, which are not built yet.
    private Station[] StationsFor(Plan plan) => StationsFrom(plan.Parts.SelectMany(Joined).Where(t => t < Tracks.Length).Concat(plan.Followed));

    private (int Steel, int AtHand) Cost(long worthMm, Station[] stations)
    {
        long missing = Math.Max(0, worthMm - Industry.SpareTrackMm);
        return ((int)Math.Min(int.MaxValue, (missing + TrackPerSteel - 1) / TrackPerSteel), stations.Sum(s => s.Stock[(int)Resource.Steel]));
    }

    // Steel becomes track in whole tonnes. What is left over is spare track for the next piece, so nothing is ever lost.
    private void PayTrack(Station[] stations, int steel, long worthMm)
    {
        if (!Rules.Industry) return;
        TakeSteel(stations, steel);
        Industry.SpareTrackMm += steel * TrackPerSteel - worthMm;
    }

    // Steel that removed track would give back.
    private int SteelFor(int track, long worthMm) => Rules.Industry && StationsFrom([track]).Length > 0 ? (int)(worthMm / TrackPerSteel) : 0;

    // Goes to the first connected station. The rest becomes spare track, or everything if there is no station.
    private void ReturnTrack(int track, long worthMm)
    {
        if (!Rules.Industry) return;
        int steel = SteelFor(track, worthMm);
        Industry.SpareTrackMm += worthMm - steel * TrackPerSteel;
        if (steel > 0) TakeSteelBack(track, steel);
    }

    private void TakeSteelBack(int track, int steel)
    {
        var s = StationsFrom([track])[0];
        Stations = Stations.Replace(s, s with { Stock = s.Stock.SetItem((int)Resource.Steel, s.Stock[(int)Resource.Steel] + steel) });
    }

    // Vehicles --------------------------------------------------------------------------------------------------------

    // Spare vehicles are used first and the others cost steel. Changes nothing if there is too little.
    private string? PayVehicles(int track, int locomotives, WagonKind kind, int wagons)
    {
        if (!Rules.Industry || locomotives + wagons == 0) return null;
        int spareEngines = Math.Min(locomotives, Industry.SpareLocomotives), spareCars = Math.Min(wagons, Industry.SpareWagons[(int)kind]);
        int steel = (locomotives - spareEngines) * LocomotiveSteel + (wagons - spareCars) * WagonSteel;
        var stations = StationsFrom([track]);
        int have = stations.Sum(s => s.Stock[(int)Resource.Steel]);
        if (steel > have) return TooDear(steel, have) + ".";
        TakeSteel(stations, steel);
        AddSpare(-spareEngines, kind, -spareCars);
        return null;
    }

    // The steel goes to the first connected station. Without one the vehicles become spare.
    private void ReturnVehicles(int track, int locomotives, WagonKind kind, int wagons)
    {
        if (!Rules.Industry || locomotives + wagons == 0) return;
        if (StationsFrom([track]).Length > 0) TakeSteelBack(track, locomotives * LocomotiveSteel + wagons * WagonSteel);
        else AddSpare(locomotives, kind, wagons);
    }

    private void AddSpare(int locomotives, WagonKind kind, int wagons)
    {
        Industry.SpareLocomotives += locomotives;
        Industry.SpareWagons = Industry.SpareWagons.SetItem((int)kind, Industry.SpareWagons[(int)kind] + wagons);
    }

    // Start -----------------------------------------------------------------------------------------------------------

    // A short line beside the player's farm that points to the nearest place, with a depot, a station and a train.
    private void LayStart()
    {
        var farm = Industry.Actors.First(a => a.Kind == ActorKind.OwnFarm);
        var goal = Industry.Actors.Where(a => a.Id != farm.Id).MinBy(a => double.Hypot(a.X - farm.X, a.Y - farm.Y))!;
        double towards = Math.Atan2(goal.Y - farm.Y, goal.X - farm.X);
        for (int turn = 0; turn < 36; turn++)
            foreach (int side in new[] { 75, -75 })
            {
                double angle = towards + (turn % 2 == 0 ? turn : -turn - 1) / 2 * Math.PI / 18;
                BuildPoint On(int along) => new((int)Math.Round(farm.X + along * Math.Cos(angle) - side * Math.Sin(angle)), (int)Math.Round(farm.Y + along * Math.Sin(angle) + side * Math.Cos(angle)));
                var (from, to) = (On(-100), On(100));
                var track = new RailTrack(RailCurve.Straight(from.X, from.Y, to.X, to.Y)!, null, null, Land.HeightMm(from.X, from.Y), Land.HeightMm(to.X, to.Y));
                if (!Inside(from.X, from.Y) || !Inside(to.X, to.Y) || Terrain(track, out _, out _) != null) continue;
                Change([track], []);
                AddDepot(from);
                AddStation(On(0));
                var stock = new int[Industry.Resources.Length];
                (stock[(int)Resource.Food], stock[(int)Resource.Coal], stock[(int)Resource.Steel]) = (Rules.StartFood, Rules.StartCoal, Rules.StartSteel);
                Stations = [Stations[0] with { Stock = [.. stock] }];
                CreateTrain(1);
                trains[0].Locomotive = true;
                (trains[0].Cars[(int)WagonKind.Open], trains[0].Cars[(int)WagonKind.Covered]) = (2, 1);
                return;
            }
        throw new ArgumentException("There is no room for the first station on this map. Choose another seed.");
    }
}
