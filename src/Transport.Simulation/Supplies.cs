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

    // The actor that trades at a yard. Deposits disappear, so this can change.
    public ActorState? ActorAt(Yard yard) => Industry.At(yard.X, yard.Y);
    private ActorState? OwnFarmAt(Yard yard) => ActorAt(yard) is { Kind: ActorKind.OwnFarm } farm ? farm : null;

    // The player's goods at a yard. What the player's own farm has made lies there too.
    public ImmutableArray<int> GoodsAt(Yard yard)
    {
        if (OwnFarmAt(yard) is not { } farm) return yard.Stock;
        int food = (int)Industry.RecipeOf(farm.Kind).Gives!;
        return yard.Stock.SetItem(food, yard.Stock[food] + Industry.Ready(farm));
    }

    // Yards that serve track connected to any of these tracks, in the order of their numbers. Direction and signals do not matter.
    private Yard[] YardsFrom(IEnumerable<int> tracks)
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
        var served = Map.YardTracks.Where(y => y.Legs.Any(l => seen.Contains(l.Track))).Select(y => y.Yard).ToHashSet();
        return [.. Yards.Where(y => served.Contains(y.Id))];
    }

    // Steel at all yards that are connected to a track.
    public int SteelFrom(int track) => YardsFrom([track]).Sum(s => s.Stock[(int)Resource.Steel]);

    private void TakeSteel(Yard[] yards, int tonnes)
    {
        foreach (var s in yards)
        {
            int taken = Math.Min(tonnes, s.Stock[(int)Resource.Steel]);
            if (taken == 0) continue;
            Yards = Yards.Replace(s, s with { Stock = s.Stock.SetItem((int)Resource.Steel, s.Stock[(int)Resource.Steel] - taken) });
            tonnes -= taken;
        }
    }

    private static string TooDear(int steel, int have) => $"Needs {steel} t of steel. Connected yards have {have} t";

    // Track -----------------------------------------------------------------------------------------------------------

    // The tracks that a new one joins.
    private static IEnumerable<int> Joined(Proposal p) => new[] { p.Start, p.End }.OfType<TrackPoint>().Select(j => j.Track);

    // Adds the price to a proposal and refuses it if steel is missing. Spare track is used first.
    private Proposal Price(Proposal p)
    {
        if (!Rules.Industry || p.Path is null) return p;
        p = p with { EarthworksMm = p.Error == null ? Digging(p) : 0 };
        var (steel, have) = Cost(p.Path.LengthMm + p.EarthworksMm, YardsFrom(Joined(p)));
        return p with { Steel = steel, SteelAtHand = have, Error = p.Error ?? (steel > have ? TooDear(steel, have) : null) };
    }

    // Refused track shows the price of its length alone.
    private long Digging(Proposal p) => EarthworksMm(new(p.Path!, p.Start, p.End, p.StartHeightMm, p.EndHeightMm));

    // The same for tracks that are bought together. Yards count if any of the tracks is connected to them.
    private Plan Price(Plan plan, IEnumerable<int> followed)
    {
        if (!Rules.Industry || plan.Parts.IsEmpty) return plan;
        plan = plan with { Followed = [.. followed] };
        if (plan.Error == null) plan = plan with { Parts = [.. plan.Parts.Select(p => p with { EarthworksMm = Digging(p) })] };
        var (steel, have) = Cost(plan.LengthMm + plan.EarthworksMm, YardsFor(plan));
        return plan with { Steel = steel, SteelAtHand = have, Error = plan.Error ?? (steel > have ? TooDear(steel, have) : null) };
    }

    // Later pieces of a plan join earlier ones, which are not built yet.
    private Yard[] YardsFor(Plan plan) => YardsFrom(plan.Parts.SelectMany(Joined).Where(t => t < Tracks.Length).Concat(plan.Followed));

    private (int Steel, int AtHand) Cost(long worthMm, Yard[] yards)
    {
        long missing = Math.Max(0, worthMm - Industry.SpareTrackMm);
        return ((int)Math.Min(int.MaxValue, (missing + TrackPerSteel - 1) / TrackPerSteel), yards.Sum(s => s.Stock[(int)Resource.Steel]));
    }

    // Steel becomes track in whole tonnes. What is left over is spare track for the next piece, so nothing is ever lost.
    private void PayTrack(Yard[] yards, int steel, long worthMm)
    {
        if (!Rules.Industry) return;
        TakeSteel(yards, steel);
        Industry.SpareTrackMm += steel * TrackPerSteel - worthMm;
    }

    // Steel that removed track would give back.
    private int SteelFor(int track, long worthMm) => Rules.Industry && YardsFrom([track]).Length > 0 ? (int)(worthMm / TrackPerSteel) : 0;

    // Goes to the first connected yard. The rest becomes spare track, or everything if there is no yard.
    private void ReturnTrack(int track, long worthMm)
    {
        if (!Rules.Industry) return;
        int steel = SteelFor(track, worthMm);
        Industry.SpareTrackMm += worthMm - steel * TrackPerSteel;
        if (steel > 0) TakeSteelBack(track, steel);
    }

    private void TakeSteelBack(int track, int steel)
    {
        var s = YardsFrom([track])[0];
        Yards = Yards.Replace(s, s with { Stock = s.Stock.SetItem((int)Resource.Steel, s.Stock[(int)Resource.Steel] + steel) });
    }

    // Vehicles --------------------------------------------------------------------------------------------------------

    // Spare vehicles are used first and the others cost steel. Changes nothing if there is too little.
    private string? PayVehicles(int track, int locomotives, WagonKind kind, int wagons)
    {
        if (!Rules.Industry || locomotives + wagons == 0) return null;
        int spareEngines = Math.Min(locomotives, Industry.SpareLocomotives), spareCars = Math.Min(wagons, Industry.SpareWagons[(int)kind]);
        int steel = (locomotives - spareEngines) * LocomotiveSteel + (wagons - spareCars) * WagonSteel;
        var yards = YardsFrom([track]);
        int have = yards.Sum(s => s.Stock[(int)Resource.Steel]);
        if (steel > have) return TooDear(steel, have) + ".";
        TakeSteel(yards, steel);
        AddSpare(-spareEngines, kind, -spareCars);
        return null;
    }

    // The steel goes to the first connected yard. Without one the vehicles become spare.
    private void ReturnVehicles(int track, int locomotives, WagonKind kind, int wagons)
    {
        if (!Rules.Industry || locomotives + wagons == 0) return;
        if (YardsFrom([track]).Length > 0) TakeSteelBack(track, locomotives * LocomotiveSteel + wagons * WagonSteel);
        else AddSpare(locomotives, kind, wagons);
    }

    private void AddSpare(int locomotives, WagonKind kind, int wagons)
    {
        Industry.SpareLocomotives += locomotives;
        Industry.SpareWagons = Industry.SpareWagons.SetItem((int)kind, Industry.SpareWagons[(int)kind] + wagons);
    }

    // Start -----------------------------------------------------------------------------------------------------------

    // A short line beside the player's farm that points to the nearest place, with a depot, a yard and a train.
    private void LayStart()
    {
        var farm = Industry.Actors.First(a => a.Kind == ActorKind.OwnFarm);
        var goal = Industry.Actors.Where(a => a.Id != farm.Id).MinBy(a => double.Hypot(a.X - farm.X, a.Y - farm.Y))!;
        double towards = Math.Atan2(goal.Y - farm.Y, goal.X - farm.X);
        for (int turn = 0; turn < 36; turn++)
            foreach (int side in new[] { 75, -75 })
            {
                double angle = towards + (turn % 2 == 0 ? turn : -turn - 1) / 2 * Math.PI / 18;
                BuildPoint On(int along, int off) => new((int)Math.Round(farm.X + along * Math.Cos(angle) - off * Math.Sin(angle)), (int)Math.Round(farm.Y + along * Math.Sin(angle) + off * Math.Cos(angle)));
                var (from, to) = (On(-100, side), On(100, side));
                var track = new RailTrack(RailCurve.Straight(from.X, from.Y, to.X, to.Y)!, null, null, Land.HeightMm(from.X, from.Y), Land.HeightMm(to.X, to.Y));
                if (!Inside(from.X, from.Y) || !Inside(to.X, to.Y) || Terrain(track, out _, out _) != null) continue;
                Change([track], []);
                // The goods lie between the track and the farm.
                var goods = On(0, side - Math.Sign(side) * 10);
                if (PreviewYard(goods) is not { Error: null, Served.IsEmpty: false } plan || plan.Actor?.Id != farm.Id) { Change([], []); continue; }
                AddDepot(from);
                AddYard(goods);
                var stock = new int[Industry.Resources.Length];
                (stock[(int)Resource.Food], stock[(int)Resource.Coal], stock[(int)Resource.Steel]) = (Rules.StartFood, Rules.StartCoal, Rules.StartSteel);
                Yards = [Yards[0] with { Stock = [.. stock] }];
                CreateTrain(1);
                trains[0].Locomotive = true;
                (trains[0].Cars[(int)WagonKind.Open], trains[0].Cars[(int)WagonKind.Covered]) = (2, 1);
                return;
            }
        throw new ArgumentException("There is no room for the first freight yard on this map. Choose another seed.");
    }
}
